using System.Globalization;
using System.Runtime.InteropServices;
using PdfDesk.Core.Model;
using PdfDesk.Core.Pdfium;

namespace PdfDesk.Core.Saving;

public sealed class PdfSaveException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Builds the output PDF from the sources and a <see cref="DocumentState"/> with PDFium (PRD §7.4).
/// <list type="bullet">
/// <item>All pages from one source, no duplicates: the source is edited in place, so form fields,
/// bookmarks and metadata survive. An encrypted source is saved without its encryption.</item>
/// <item>Otherwise pages are imported into a new document. Form fields keep their filled-in look
/// but are no longer interactive.</item>
/// </list>
/// The file is written to a temp file next to the target and then moved over it.
/// </summary>
public static class PdfExporter
{
    /// <summary>Line height as a multiple of the font size (Arial's natural line spacing).</summary>
    public const double LineSpacing = 1.15;

    public static void Save(IReadOnlyList<SourceFile> sources, DocumentState state, string path)
    {
        if (state.Pages.Count == 0)
        {
            throw new PdfSaveException("The document has no pages.");
        }

        var temp = path + ".pdfdesk-tmp";
        try
        {
            var used = state.Pages.Select(p => p.SourceId).Distinct().Select(id => sources.First(s => s.Id == id)).ToList();
            var inPlace = used.Count == 1 && state.Pages.Select(p => p.PageIndex).Distinct().Count() == state.Pages.Count;
            using var output = PdfiumThread.Invoke(() => Build(sources, used, state, inPlace)).GetAwaiter().GetResult();
            File.WriteAllBytes(temp, output.ToArray());
            File.Move(temp, path, overwrite: true);
            Log.Info($"Saved {path} ({state.Pages.Count} pages, {(inPlace ? "in place" : "imported")})");
        }
        catch (Exception ex)
        {
            TryDelete(temp);
            Log.Error($"Saving {path} failed", ex);
            throw ex is PdfSaveException ? ex : new PdfSaveException(Describe(ex), ex);
        }
    }

    private static MemoryStream Build(IReadOnlyList<SourceFile> sources, List<SourceFile> used, DocumentState state, bool inPlace)
    {
        var loaded = new Dictionary<int, (nint Data, nint Document)>();
        nint output = 0;
        try
        {
            foreach (var source in used)
            {
                loaded[source.Id] = PdfiumDocument.Load(source.Bytes, source.Password);
                FillForm(loaded[source.Id].Document, source, state);
            }

            var info = new Dictionary<string, string>
            {
                ["Creator"] = "PdfDesk",
                ["Producer"] = "PdfDesk",
                ["ModDate"] = PdfInfoWriter.Date(DateTimeOffset.Now),
            };

            if (inPlace)
            {
                output = loaded[used[0].Id].Document; // closed with the other loaded documents
                Rearrange(output, state.Pages.Select(p => p.PageIndex).ToList());
            }
            else
            {
                output = PdfiumNative.FPDF_CreateNewDocument();
                for (var i = 0; i < state.Pages.Count; i++)
                {
                    var item = state.Pages[i];
                    if (!PdfiumNative.FPDF_ImportPagesByIndex(output, loaded[item.SourceId].Document, [item.PageIndex], 1, i))
                    {
                        throw new PdfSaveException($"Page {item.PageIndex + 1} of {sources.First(s => s.Id == item.SourceId).FileName} could not be copied.");
                    }
                }

                var title = PdfiumNative.GetString((b, n) => PdfiumNative.FPDF_GetMetaText(loaded[state.Pages[0].SourceId].Document, "Title", b, n));
                if (title.Length > 0)
                {
                    info["Title"] = title;
                }

                info["CreationDate"] = info["ModDate"];
            }

            for (var i = 0; i < state.Pages.Count; i++)
            {
                var item = state.Pages[i];
                var geometry = sources.First(s => s.Id == item.SourceId).Geometry[item.PageIndex];
                EditPage(output, i, geometry, item);
            }

            var flags = PdfiumNative.SaveNoIncremental | (inPlace && used[0].IsEncrypted ? PdfiumNative.SaveRemoveSecurity : 0);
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
            if (output != 0 && !inPlace)
            {
                PdfiumNative.FPDF_CloseDocument(output);
            }

            foreach (var (data, document) in loaded.Values)
            {
                PdfiumNative.FPDF_CloseDocument(document);
                Marshal.FreeHGlobal(data);
            }
        }
    }

    /// <summary>Deletes the pages not in <paramref name="order"/> (original indices) and puts the rest in that order.</summary>
    private static void Rearrange(nint document, List<int> order)
    {
        var keep = order.ToHashSet();
        var remaining = new List<int>();
        for (var i = PdfiumNative.FPDF_GetPageCount(document) - 1; i >= 0; i--)
        {
            if (keep.Contains(i))
            {
                remaining.Insert(0, i);
            }
            else
            {
                PdfiumNative.FPDFPage_Delete(document, i);
            }
        }

        // remaining[k] = original index of the page now at k.
        var wanted = order.Select(i => remaining.IndexOf(i)).ToArray();
        if (!wanted.SequenceEqual(Enumerable.Range(0, wanted.Length))
            && !PdfiumNative.FPDF_MovePages(document, wanted, (uint)wanted.Length, 0))
        {
            throw new PdfSaveException("The pages could not be reordered.");
        }
    }

    private static void FillForm(nint document, SourceFile source, DocumentState state)
    {
        var values = state.FormValues.Where(kv => kv.Key.SourceId == source.Id).ToDictionary(kv => kv.Key.Name, kv => kv.Value);
        if (values.Count == 0)
        {
            return;
        }

        using var form = PdfiumForm.Create(document) ?? throw new PdfSaveException("The form could not be filled.");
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
            throw new PdfSaveException($"Page {index + 1} could not be loaded.");
        }

        try
        {
            var flattened = item.Overlays.Where(o => o.Kind == TextKind.Flattened && o.Text.Length > 0).ToList();
            if (flattened.Count > 0)
            {
                foreach (var overlay in flattened)
                {
                    AddFlattened(document, page, geometry, overlay);
                }

                if (!PdfiumNative.FPDFPage_GenerateContent(page))
                {
                    throw new PdfSaveException($"The text on page {index + 1} could not be written.");
                }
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
            throw new PdfSaveException("The font for the text could not be loaded.");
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

                    throw new PdfSaveException("The text could not be written.");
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

        var annot = PdfiumNative.FPDFPage_CreateAnnot(page, PdfiumNative.AnnotFreeText);
        if (annot == 0)
        {
            throw new PdfSaveException("The text annotation could not be created.");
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
                && PdfiumNative.FPDFAnnot_SetStringValue(annot, "M", PdfInfoWriter.Date(DateTimeOffset.Now))
                && PdfiumNative.FPDFAnnot_SetFlags(annot, 4) // print
                && PdfiumNative.FPDFAnnot_SetBorder(annot, 0, 0, 0)

                // PDFium sets the appearance's /BBox to /Rect, in user space: draw in user space.
                && PdfiumNative.FPDFAnnot_SetAP(annot, 0, TextLayout.OutlineContent(overlay, geometry.BoxToUser(overlay.X, overlay.Y, overlay.Rotation), color));
            if (!ok)
            {
                throw new PdfSaveException("The text annotation could not be written.");
            }
        }
        finally
        {
            PdfiumNative.FPDFPage_CloseAnnot(annot);
        }
    }

    private static (byte R, byte G, byte B) ParseColor(string color)
    {
        var hex = color.TrimStart('#');
        return hex.Length == 6 && uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)
            ? ((byte)(v >> 16), (byte)(v >> 8), (byte)v)
            : ((byte)0, (byte)0, (byte)0);
    }

    private static string Describe(Exception ex) => ex switch
    {
        UnauthorizedAccessException => "Access denied. Choose another folder or check the file is not read-only.",
        IOException => "The file could not be written. It may be open in another program.\n\n" + ex.Message,
        _ => "The PDF could not be saved: " + ex.Message,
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
