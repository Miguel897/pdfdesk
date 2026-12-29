using System.Globalization;
using System.Runtime.InteropServices;
using PdfDesk.Core.Localization;
using PdfDesk.Core.Model;
using PdfDesk.Core.Pdfium;

namespace PdfDesk.Core.Saving;

public sealed class PdfSaveException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Builds the output PDF from the sources and a <see cref="DocumentState"/> with PDFium (PRD §7.4).
/// The source with the most pages is edited in place, so its form fields, bookmarks and metadata
/// survive (an encrypted one is saved without its encryption). Pages from other sources, and repeated
/// pages, are imported into it: their form fields keep their filled-in look but are no longer interactive.
/// The file is written to a temp file next to the target and then moved over it.
/// </summary>
public static class PdfExporter
{
    /// <summary>Line height as a multiple of the font size (Arial's natural line spacing).</summary>
    public const double LineSpacing = 1.15;

    /// <summary>Width in points of a single line of text as the app lays it out (Arial).</summary>
    public static double MeasureText(string text, double fontSize) =>
        PdfiumThread.Invoke(() => TextLayout.Measure(new TextOverlay(Guid.Empty, TextKind.Flattened, 0, 0, 0, text, fontSize, "#000000")).Width)
            .GetAwaiter().GetResult();

    public static void Save(IReadOnlyList<SourceFile> sources, DocumentState state, string path)
    {
        if (state.Pages.Count == 0)
        {
            throw new PdfSaveException(L.T("The document has no pages."));
        }

        var temp = path + ".pdfdesk-tmp";
        try
        {
            File.WriteAllBytes(temp, BuildCore(sources, state, out var inPlace));
            File.Move(temp, path, overwrite: true);
            Log.Info($"Saved {path} ({state.Pages.Count} pages, {(inPlace ? "in place" : "with imported pages")})");
        }
        catch (Exception ex)
        {
            TryDelete(temp);
            Log.Error($"Saving {path} failed", ex);
            throw ex is PdfSaveException ? ex : new PdfSaveException(Describe(ex), ex);
        }
    }

    /// <summary>The PDF that <see cref="Save"/> would write, in memory (e.g. to render it as images).</summary>
    public static byte[] Build(IReadOnlyList<SourceFile> sources, DocumentState state)
    {
        if (state.Pages.Count == 0)
        {
            throw new PdfSaveException(L.T("The document has no pages."));
        }

        try
        {
            return BuildCore(sources, state, out _);
        }
        catch (Exception ex) when (ex is not PdfSaveException)
        {
            Log.Error("Building the PDF failed", ex);
            throw new PdfSaveException(Describe(ex), ex);
        }
    }

    private static byte[] BuildCore(IReadOnlyList<SourceFile> sources, DocumentState state, out bool inPlace)
    {
        // The base document is edited in place: its form fields, bookmarks and metadata survive. Pages of
        // other sources (and duplicates) are imported into it.
        var main = MainSource(sources, state);
        inPlace = state.Pages.All(p => p.SourceId == main.Id) && state.Pages.Select(p => p.PageIndex).Distinct().Count() == state.Pages.Count;

        // Decode stamped images here: WIC must not run on the PDFium thread.
        foreach (var image in state.Pages.SelectMany(p => p.Images).Select(i => i.Image).Where(i => !i.IsJpeg).Distinct())
        {
            image.DecodeBgra();
        }

        using var output = PdfiumThread.Invoke(() => Build(sources, main, state)).GetAwaiter().GetResult();
        return output.ToArray();
    }

    /// <summary>The source with the most pages in the document (the first one on a tie).</summary>
    private static SourceFile MainSource(IReadOnlyList<SourceFile> sources, DocumentState state)
    {
        var id = state.Pages.GroupBy(p => p.SourceId)
            .OrderByDescending(g => g.Select(p => p.PageIndex).Distinct().Count())
            .ThenBy(g => state.Pages.FindIndex(p => p.SourceId == g.Key))
            .First().Key;
        return sources.First(s => s.Id == id);
    }

    private static MemoryStream Build(IReadOnlyList<SourceFile> sources, SourceFile main, DocumentState state)
    {
        var loaded = new Dictionary<int, (nint Data, nint Document)>();
        (nint Data, nint Document) mainCopy = default; // second copy of the base document, for duplicated pages
        try
        {
            foreach (var source in state.Pages.Select(p => p.SourceId).Distinct().Select(id => sources.First(s => s.Id == id)))
            {
                loaded[source.Id] = PdfiumDocument.Load(source.Bytes, source.Password);
                RemoveOwnAnnotations(loaded[source.Id].Document, source);
                FillForm(loaded[source.Id].Document, source, state);
            }

            var output = loaded[main.Id].Document;
            Assemble(output, main, state, sources, sourceId =>
            {
                if (sourceId != main.Id)
                {
                    return loaded[sourceId].Document;
                }

                if (mainCopy.Document == 0)
                {
                    mainCopy = PdfiumDocument.Load(main.Bytes, main.Password);
                    RemoveOwnAnnotations(mainCopy.Document, main);
                    FillForm(mainCopy.Document, main, state);
                }

                return mainCopy.Document;
            });

            var info = new Dictionary<string, string>
            {
                ["Creator"] = "PdfDesk",
                ["Producer"] = "PdfDesk",
                ["ModDate"] = PdfInfoWriter.Date(DateTimeOffset.Now),
            };

            // A combined document is named after its first file.
            var first = state.Pages[0].SourceId;
            if (first != main.Id)
            {
                var title = PdfiumNative.GetString((b, n) => PdfiumNative.FPDF_GetMetaText(loaded[first].Document, "Title", b, n));
                if (title.Length > 0)
                {
                    info["Title"] = title;
                }
            }

            if (state.Info is { } edited)
            {
                (info["Title"], info["Author"], info["Subject"], info["Keywords"]) = (edited.Title, edited.Author, edited.Subject, edited.Keywords);
            }

            // Before adding PdfDesk's own annotations: those stay editable.
            if (state.FlattenForms)
            {
                FlattenPages(output);
            }

            for (var i = 0; i < state.Pages.Count; i++)
            {
                var item = state.Pages[i];
                var geometry = sources.First(s => s.Id == item.SourceId).Geometry[item.PageIndex];
                EditPage(output, i, geometry, item);
            }

            var flags = PdfiumNative.SaveNoIncremental | (main.IsEncrypted ? PdfiumNative.SaveRemoveSecurity : 0);
            var stream = new MemoryStream();
            if (!PdfiumNative.SaveTo(output, stream, flags))
            {
                throw new PdfSaveException("PDFium could not write the document.");
            }

            try
            {
                PdfInfoWriter.Apply(stream, info);
            }
            catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or FormatException)
            {
                Log.Error("Setting document information failed; saved without it", ex);
            }

            return stream;
        }
        finally
        {
            foreach (var (data, document) in loaded.Values.Append(mainCopy).Where(d => d.Document != 0))
            {
                PdfiumNative.FPDF_CloseDocument(document);
                Marshal.FreeHGlobal(data);
            }
        }
    }

    /// <summary>
    /// Turns the base document into the pages of <paramref name="state"/>, in order: its unused pages
    /// are deleted, pages from other sources (or repeated pages) are imported at the end, then everything
    /// is put in order with one <c>FPDF_MovePages</c>.
    /// </summary>
    private static void Assemble(nint output, SourceFile main, DocumentState state, IReadOnlyList<SourceFile> sources, Func<int, nint> importFrom)
    {
        // The first use of each page of the base document keeps the original page.
        var kept = new Dictionary<int, int>(); // original page index -> position in the document
        for (var i = 0; i < state.Pages.Count; i++)
        {
            if (state.Pages[i].SourceId == main.Id)
            {
                kept.TryAdd(state.Pages[i].PageIndex, i);
            }
        }

        var positions = new List<int>(); // positions[k] = document position of the page now at k
        for (var i = PdfiumNative.FPDF_GetPageCount(output) - 1; i >= 0; i--)
        {
            if (kept.TryGetValue(i, out var position))
            {
                positions.Insert(0, position);
            }
            else
            {
                PdfiumNative.FPDFPage_Delete(output, i);
            }
        }

        var keptPositions = kept.Values.ToHashSet();
        for (var i = 0; i < state.Pages.Count; i++)
        {
            if (keptPositions.Contains(i))
            {
                continue;
            }

            var item = state.Pages[i];
            if (!PdfiumNative.FPDF_ImportPagesByIndex(output, importFrom(item.SourceId), [item.PageIndex], 1, positions.Count))
            {
                throw new PdfSaveException(L.T("Page {0} of {1} could not be copied.", item.PageIndex + 1, sources.First(s => s.Id == item.SourceId).FileName));
            }

            positions.Add(i);
        }

        var wanted = Enumerable.Range(0, positions.Count).Select(t => positions.IndexOf(t)).ToArray();
        if (!wanted.SequenceEqual(Enumerable.Range(0, wanted.Length))
            && !PdfiumNative.FPDF_MovePages(output, wanted, (uint)wanted.Length, 0))
        {
            throw new PdfSaveException(L.T("The pages could not be reordered."));
        }
    }

    /// <summary>Drops the annotations that the document state holds as editable objects; <see cref="EditPage"/> writes them again.</summary>
    private static void RemoveOwnAnnotations(nint document, SourceFile source)
    {
        foreach (var pageIndex in source.OwnAnnotations.Select(a => a.PageIndex))
        {
            var page = PdfiumNative.FPDF_LoadPage(document, pageIndex);
            if (page != 0)
            {
                OwnAnnotations.Take(page, pageIndex, source.Geometry[pageIndex]);
                PdfiumNative.FPDF_ClosePage(page);
            }
        }
    }

    private static void FillForm(nint document, SourceFile source, DocumentState state)
    {
        var values = state.FormValues.Where(kv => kv.Key.SourceId == source.Id).ToDictionary(kv => kv.Key.Name, kv => kv.Value);
        if (values.Count == 0)
        {
            return;
        }

        using var form = PdfiumForm.Create(document) ?? throw new PdfSaveException(L.T("The form could not be filled."));
        var found = new HashSet<string>();
        foreach (var pageIndex in source.FormFields.Where(f => values.ContainsKey(f.Name)).Select(f => f.PageIndex).Distinct())
        {
            var page = PdfiumNative.FPDF_LoadPage(document, pageIndex);
            if (page == 0)
            {
                continue;
            }

            try
            {
                found.UnionWith(form.Fill(page, values));
            }
            finally
            {
                PdfiumNative.FPDF_ClosePage(page);
            }
        }

        foreach (var missing in values.Keys.Except(found))
        {
            Log.Info($"Form field not found or unsupported: {missing}");
        }
    }

    private static void EditPage(nint document, int index, PageGeometry geometry, PageItem item)
    {
        var page = PdfiumNative.FPDF_LoadPage(document, index);
        if (page == 0)
        {
            throw new PdfSaveException(L.T("Page {0} could not be loaded.", index + 1));
        }

        try
        {
            var flattened = item.Overlays.Where(o => o.Kind == TextKind.Flattened && o.Text.Length > 0).ToList();
            if (flattened.Count > 0 || item.Images.Count > 0)
            {
                foreach (var image in item.Images)
                {
                    AddImage(document, page, geometry, image);
                }

                foreach (var overlay in flattened)
                {
                    AddFlattened(document, page, geometry, overlay);
                }

                if (!PdfiumNative.FPDFPage_GenerateContent(page))
                {
                    throw new PdfSaveException(L.T("The text or images on page {0} could not be written.", index + 1));
                }
            }

            foreach (var markup in item.Markups)
            {
                OwnAnnotations.Write(page, geometry, markup);
            }

            if (item.Markups.Any(m => m.Kind == MarkupKind.Highlight))
            {
                OwnAnnotations.GenerateAppearances(page);
            }

            foreach (var overlay in item.Overlays.Where(o => o.Kind == TextKind.Annotation && o.Text.Length > 0))
            {
                AddFreeText(page, geometry, overlay);
            }

            PdfiumNative.FPDFPage_SetRotation(page, (geometry.Quarters + item.Rotation) % 4);
        }
        finally
        {
            PdfiumNative.FPDF_ClosePage(page);
        }
    }

    /// <summary>Form fields and annotations of every page become page content (printable ones only).</summary>
    private static void FlattenPages(nint document)
    {
        for (var i = PdfiumNative.FPDF_GetPageCount(document) - 1; i >= 0; i--)
        {
            var page = PdfiumNative.FPDF_LoadPage(document, i);
            if (page == 0)
            {
                continue;
            }

            try
            {
                PdfiumNative.FPDFPage_Flatten(page, PdfiumNative.FlattenPrint);
            }
            finally
            {
                PdfiumNative.FPDF_ClosePage(page);
            }
        }
    }

    /// <summary>An image drawn into the page content, in the box given by the overlay (see <see cref="PageGeometry.BoxToUser"/>).</summary>
    private static void AddImage(nint document, nint page, PageGeometry geometry, ImageOverlay image)
    {
        // The image is the unit square, y up: map it onto the box (0, -height)..(width, 0) of the box frame.
        var (a, b, c, d, e, f) = geometry.BoxToUser(image.X, image.Y, image.Rotation);
        var (w, h) = (image.Width, image.Height);
        try
        {
            PdfPages.AddImage(document, page, image.Image, (w * a, w * b, h * c, h * d, e - (h * c), f - (h * d)));
        }
        catch (InvalidOperationException ex)
        {
            throw new PdfSaveException(ex.Message, ex);
        }
    }

    /// <summary>
    /// Text drawn into the page content, one text object per line. Helvetica (a standard font, not
    /// embedded, same widths as Arial) when the text fits its encoding; otherwise Arial, embedded.
    /// </summary>
    private static void AddFlattened(nint document, nint page, PageGeometry geometry, TextOverlay overlay)
    {
        var arial = !TextLayout.IsWinAnsi(overlay.Text) && TextLayout.ArialBytes is { } bytes ? bytes : null;
        var font = arial is null
            ? PdfiumNative.FPDFText_LoadStandardFont(document, "Helvetica")
            : TextLayout.LoadTrueType(document, arial);
        if (font == 0)
        {
            throw new PdfSaveException(L.T("The font for the text could not be loaded."));
        }

        try
        {
            var (a, b, c, d, e, f) = geometry.BoxToUser(overlay.X, overlay.Y, overlay.Rotation);
            var (r, g, bl) = ParseColor(overlay.Color);
            var lines = TextLayout.SplitLines(overlay.Text);
            var baselines = TextLayout.Baselines(lines.Length, overlay.FontSize);
            for (var i = 0; i < lines.Length; i++)
            {
                if (lines[i].Length == 0)
                {
                    continue;
                }

                var text = PdfiumNative.FPDFPageObj_CreateTextObj(document, font, (float)overlay.FontSize);
                if (text == 0 || !PdfiumNative.FPDFText_SetText(text, lines[i]))
                {
                    if (text != 0)
                    {
                        PdfiumNative.FPDFPageObj_Destroy(text);
                    }

                    throw new PdfSaveException(L.T("The text could not be written."));
                }

                PdfiumNative.FPDFPageObj_SetFillColor(text, r, g, bl, 255);

                // The baseline is baselines[i] below the top of the box: box point (0, -baseline).
                PdfiumNative.FPDFPageObj_Transform(text, a, b, c, d, e - (c * baselines[i]), f - (d * baselines[i]));
                PdfiumNative.FPDFPage_InsertObject(page, text);
            }
        }
        finally
        {
            PdfiumNative.FPDFFont_Close(font);
        }
    }

    /// <summary>
    /// A FreeText annotation that other viewers can edit. Its appearance is the text's glyph
    /// outlines, so it looks the same everywhere and needs no font resources.
    /// </summary>
    private static void AddFreeText(nint page, PageGeometry geometry, TextOverlay overlay)
    {
        var (width, height) = TextLayout.Measure(overlay);
        var box = geometry.RotatedBaseRectToUser(overlay.X, overlay.Y, width, height, overlay.Rotation);
        var color = ParseColor(overlay.Color);
        var size = overlay.FontSize.ToString("0.##", CultureInfo.InvariantCulture);

        var date = PdfInfoWriter.Date(DateTimeOffset.Now);
        var annot = PdfiumNative.FPDFPage_CreateAnnot(page, PdfiumNative.AnnotFreeText);
        if (annot == 0)
        {
            throw new PdfSaveException(L.T("The text annotation could not be created."));
        }

        try
        {
            var rect = new PdfiumNative.RectF { Left = (float)box.X0, Bottom = (float)box.Y0, Right = (float)box.X1, Top = (float)box.Y1 };
            var ok = PdfiumNative.FPDFAnnot_SetRect(annot, rect)
                && PdfiumNative.FPDFAnnot_SetStringValue(annot, "Contents", overlay.Text)
                && PdfiumNative.FPDFAnnot_SetStringValue(annot, "NM", $"PdfDesk-{overlay.Id:N}")
                && PdfiumNative.FPDFAnnot_SetStringValue(annot, "DA", string.Create(CultureInfo.InvariantCulture,
                    $"/Helv {size} Tf {color.R / 255.0:0.###} {color.G / 255.0:0.###} {color.B / 255.0:0.###} rg"))
                && PdfiumNative.FPDFAnnot_SetStringValue(annot, "DS", $"font: Helvetica,sans-serif {size}pt; color:{overlay.Color}")
                && PdfiumNative.FPDFAnnot_SetStringValue(annot, "M", date)
                && OwnAnnotations.Remember(annot, geometry, overlay, box, date)
                && PdfiumNative.FPDFAnnot_SetFlags(annot, 4) // print
                && PdfiumNative.FPDFAnnot_SetBorder(annot, 0, 0, 0)

                // PDFium sets the appearance's /BBox to /Rect, in user space: draw in user space.
                && PdfiumNative.FPDFAnnot_SetAP(annot, 0, TextLayout.OutlineContent(overlay, geometry.BoxToUser(overlay.X, overlay.Y, overlay.Rotation), color));
            if (!ok)
            {
                throw new PdfSaveException(L.T("The text annotation could not be written."));
            }
        }
        finally
        {
            PdfiumNative.FPDFPage_CloseAnnot(annot);
        }
    }

    internal static (byte R, byte G, byte B) ParseColor(string color)
    {
        var hex = color.TrimStart('#');
        return hex.Length == 6 && uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)
            ? ((byte)(v >> 16), (byte)(v >> 8), (byte)v)
            : ((byte)0, (byte)0, (byte)0);
    }

    private static string Describe(Exception ex) => ex switch
    {
        UnauthorizedAccessException => L.T("Access denied. Choose another folder or check the file is not read-only."),
        IOException => L.T("The file could not be written. It may be open in another program.\n\n{0}", ex.Message),
        _ => L.T("The PDF could not be saved: {0}", ex.Message),
    };

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort.
        }
    }
}
