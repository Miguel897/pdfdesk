using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PdfDesk.Core.Localization;
using PdfDesk.Core.Model;
using PdfDesk.Core.Saving;

namespace PdfDesk.Core.Pdfium;

/// <summary>What was read back from the annotations PdfDesk wrote on one page.</summary>
public sealed record OwnPageAnnotations(int PageIndex, ImmutableList<TextOverlay> Texts, ImmutableList<Markup> Markups);

/// <summary>
/// Writes marks as standard PDF annotations and reads them back. Next to the standard entries, each
/// annotation gets a private one (<see cref="Key"/>) with what is needed to edit it again after
/// reopening the file. When another program has changed the annotation since, that entry is ignored
/// and it is treated like any foreign annotation. Data is in user space, so it stays right if the
/// page is rotated in the meantime. PDFium thread only.
/// </summary>
internal static class OwnAnnotations
{
    private const string Key = "PdfDesk_Data";

    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // shorter; never goes into HTML
    };

    /// <param name="Kind">A <see cref="MarkupKind"/> name, or "Text".</param>
    /// <param name="Quarters">Direction relative to the page without its /Rotate.</param>
    /// <param name="Rect">The /Rect written, to notice changes by others.</param>
    /// <param name="Date">The /M written, for the same reason.</param>
    /// <param name="Boxes">x0, y0, x1, y1 of each box. For a text: x, y of its corner.</param>
    private sealed record Data(string Kind, string Color, double Size, int Quarters, string Text, double[] Rect, string Date, double[][]? Boxes, double[][]? Strokes);

    public static void Write(nint page, PageGeometry geometry, Markup markup)
    {
        var subtype = markup.Kind switch
        {
            MarkupKind.Highlight => PdfiumNative.AnnotHighlight,
            MarkupKind.Underline => PdfiumNative.AnnotUnderline,
            MarkupKind.StrikeOut => PdfiumNative.AnnotStrikeOut,
            MarkupKind.Rectangle => PdfiumNative.AnnotSquare,
            _ => PdfiumNative.AnnotInk, // PDFium cannot create line annotations
        };
        var annot = PdfiumNative.FPDFPage_CreateAnnot(page, subtype);
        if (annot == 0)
        {
            throw new PdfSaveException(L.T("An annotation could not be written."));
        }

        try
        {
            var bounds = UserBox(geometry, markup.Bounds);
            var pad = markup.IsTextMark ? 0 : (markup.Thickness / 2) + 1 + (markup.Kind == MarkupKind.Arrow ? 6 + (markup.Thickness * 3) : markup.Kind == MarkupKind.Ink ? 3 : 0);
            var rect = new PdfBox(bounds.X0 - pad, bounds.Y0 - pad, bounds.X1 + pad, bounds.Y1 + pad);
            var (r, g, b) = PdfExporter.ParseColor(markup.Color);
            var date = PdfInfoWriter.Date(DateTimeOffset.Now);
            var ok = SetRect(annot, rect)
                && PdfiumNative.FPDFAnnot_SetFlags(annot, 4) // print
                && PdfiumNative.FPDFAnnot_SetColor(annot, 0, r, g, b, 255)
                && PdfiumNative.FPDFAnnot_SetStringValue(annot, "Contents", markup.Note)
                && PdfiumNative.FPDFAnnot_SetStringValue(annot, "NM", $"PdfDesk-{markup.Id:N}")
                && PdfiumNative.FPDFAnnot_SetStringValue(annot, "M", date);
            if (markup.IsTextMark)
            {
                foreach (var box in markup.Boxes)
                {
                    ok &= AppendQuad(annot, geometry, box, markup.Quarters);
                }
            }
            else
            {
                ok &= PdfiumNative.FPDFAnnot_SetBorder(annot, 0, 0, (float)markup.Thickness);
                var strokes = markup.Kind == MarkupKind.Ink ? markup.Strokes : markup.Kind == MarkupKind.Arrow ? markup.Lines().Select(l => l.Points) : [];
                foreach (var stroke in strokes)
                {
                    var points = stroke.Select(p => geometry.BaseToUser(p.X, p.Y)).Select(p => new PdfiumNative.PointF { X = (float)p.X, Y = (float)p.Y }).ToArray();
                    ok &= PdfiumNative.FPDFAnnot_AddInkStroke(annot, points, (nuint)points.Length) >= 0;
                }
            }

            // Highlights: see GenerateAppearances.
            if (markup.Kind != MarkupKind.Highlight)
            {
                ok &= PdfiumNative.FPDFAnnot_SetAP(annot, 0, Appearance(markup, geometry, (r, g, b)));
            }

            ok &= Remember(annot, new Data(markup.Kind.ToString(), markup.Color, markup.Thickness, (markup.Quarters - geometry.Quarters) & 3, markup.Text, Numbers(rect), date,
                [.. markup.Boxes.Select(x => Numbers(UserBox(geometry, x)))],
                [.. markup.Strokes.Select(s => s.SelectMany(p => { var u = geometry.BaseToUser(p.X, p.Y); return new[] { Round(u.X), Round(u.Y) }; }).ToArray())]));
            if (!ok)
            {
                throw new PdfSaveException(L.T("An annotation could not be written."));
            }
        }
        finally
        {
            PdfiumNative.FPDFPage_CloseAnnot(annot);
        }
    }

    /// <summary>
    /// Makes PDFium create the missing appearances (highlights: the color multiplied with the page),
    /// which it does the first time a page is drawn. Viewers that do not draw highlights on their own need them.
    /// </summary>
    public static void GenerateAppearances(nint page)
    {
        var bitmap = PdfiumNative.FPDFBitmap_CreateEx(1, 1, PdfiumNative.BitmapBgra, 0, 0);
        PdfiumNative.FPDF_RenderPageBitmap(bitmap, page, 0, 0, 1, 1, 0, PdfiumNative.RenderAnnotations);
        PdfiumNative.FPDFBitmap_Destroy(bitmap);
    }

    /// <summary>Adds the private entry to the annotation of an editable text box.</summary>
    public static bool Remember(nint annot, PageGeometry geometry, TextOverlay text, PdfBox rect, string date)
    {
        var (x, y) = geometry.BaseToUser(text.X, text.Y);
        return Remember(annot, new Data("Text", text.Color, text.FontSize, (text.Rotation - geometry.Quarters) & 3, text.Text, Numbers(rect), date, [[Round(x), Round(y)]], null));
    }

    /// <summary>Reads PdfDesk's own annotations of a page and removes them from it: from then on they are part of the document state.</summary>
    public static OwnPageAnnotations? Take(nint page, int pageIndex, PageGeometry geometry)
    {
        var texts = ImmutableList<TextOverlay>.Empty;
        var markups = ImmutableList<Markup>.Empty;
        for (var i = PdfiumNative.FPDFPage_GetAnnotCount(page) - 1; i >= 0; i--)
        {
            if (Read(page, i) is not var (data, note))
            {
                continue;
            }

            try
            {
                var quarters = (data.Quarters + geometry.Quarters) & 3;
                if (data.Kind == "Text")
                {
                    var (x, y) = geometry.UserToBase(data.Boxes![0][0], data.Boxes[0][1]);
                    texts = texts.Insert(0, new TextOverlay(Guid.NewGuid(), TextKind.Annotation, x, y, quarters, data.Text, data.Size, data.Color));
                }
                else
                {
                    markups = markups.Insert(0, new Markup(Guid.NewGuid(), Enum.Parse<MarkupKind>(data.Kind), data.Color, data.Size)
                    {
                        Quarters = quarters,
                        Text = data.Text,
                        Note = note,
                        Boxes = [.. (data.Boxes ?? []).Select(b => BaseBox(geometry, b))],
                        Strokes = [.. (data.Strokes ?? []).Select(s => s.Chunk(2).Select(p => geometry.UserToBase(p[0], p[1])).Select(p => new MarkupPoint(p.X, p.Y)).ToImmutableList())],
                    });
                }
            }
            catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or NullReferenceException)
            {
                Log.Error("Unreadable PdfDesk annotation, left as it is", ex);
                continue;
            }

            PdfiumNative.FPDFPage_RemoveAnnot(page, i);
        }

        return texts.IsEmpty && markups.IsEmpty ? null : new OwnPageAnnotations(pageIndex, texts, markups);
    }

    /// <summary>The private data and the note, or null for annotations of (or changed by) other programs.</summary>
    private static (Data Data, string Note)? Read(nint page, int index)
    {
        var annot = PdfiumNative.FPDFPage_GetAnnot(page, index);
        if (annot == 0)
        {
            return null;
        }

        try
        {
            string Text(string key) => PdfiumNative.GetString((b, n) => PdfiumNative.FPDFAnnot_GetStringValue(annot, key, b, n));
            var json = Text(Key);
            if (json.Length == 0 || JsonSerializer.Deserialize<Data>(json, Json) is not { Rect.Length: 4, Color: not null, Text: not null } data
                || !PdfiumNative.FPDFAnnot_GetRect(annot, out var r))
            {
                return null;
            }

            var contents = Text("Contents").ReplaceLineEndings("\n");
            var same = Text("M") == data.Date
                && data.Rect.Zip([r.Left, Math.Min(r.Bottom, r.Top), r.Right, Math.Max(r.Bottom, r.Top)]).All(p => Math.Abs(p.First - p.Second) < 0.1)
                && (data.Kind != "Text" || contents == data.Text.ReplaceLineEndings("\n"));
            return same ? (data, contents) : null;
        }
        catch (JsonException)
        {
            return null;
        }
        finally
        {
            PdfiumNative.FPDFPage_CloseAnnot(annot);
        }
    }

    private static bool Remember(nint annot, Data data) => PdfiumNative.FPDFAnnot_SetStringValue(annot, Key, JsonSerializer.Serialize(data, Json));

    /// <summary>PDF drawing of the mark, in user space (PDFium sets the appearance's /BBox to /Rect).</summary>
    private static string Appearance(Markup markup, PageGeometry geometry, (byte R, byte G, byte B) color)
    {
        var content = new StringBuilder();
        void Add(FormattableString s) => content.Append(s.ToString(CultureInfo.InvariantCulture));
        (double X, double Y) User(MarkupPoint p) => geometry.BaseToUser(p.X, p.Y);
        Add($"q {color.R / 255.0:0.###} {color.G / 255.0:0.###} {color.B / 255.0:0.###} RG 1 J 1 j\n");
        if (markup.Kind == MarkupKind.Ink)
        {
            Add($"{markup.Thickness:0.##} w\n");
            foreach (var stroke in markup.Strokes.Where(s => s.Count > 0))
            {
                var start = User(stroke[0]);
                Add($"{start.X:0.##} {start.Y:0.##} m\n");
                if (stroke.Count == 1)
                {
                    Add($"{start.X + 0.01:0.##} {start.Y:0.##} l\n"); // a dot: the round line caps
                }

                foreach (var (c1, c2, end) in InkPath.Curve(stroke))
                {
                    var (p1, p2, p3) = (User(c1), User(c2), User(end));
                    Add($"{p1.X:0.##} {p1.Y:0.##} {p2.X:0.##} {p2.Y:0.##} {p3.X:0.##} {p3.Y:0.##} c\n");
                }

                content.Append("S\n");
            }
        }

        foreach (var (points, thickness) in markup.Lines())
        {
            Add($"{thickness:0.##} w\n");
            for (var i = 0; i < points.Count; i++)
            {
                var p = User(points[i]);
                Add($"{p.X:0.##} {p.Y:0.##} {(i == 0 ? "m" : "l")}\n");
            }

            content.Append("S\n");
        }

        return content.Append('Q').ToString();
    }

    /// <summary>Corners in the order viewers expect: top-left, top-right, bottom-left, bottom-right of the text.</summary>
    private static bool AppendQuad(nint annot, PageGeometry geometry, PdfBox box, int quarters)
    {
        var f = QuarterFrame.ToFrame(box, quarters);
        (float X, float Y) User(double x, double y)
        {
            var p = QuarterFrame.FromFrame(x, y, quarters);
            var u = geometry.BaseToUser(p.X, p.Y);
            return ((float)u.X, (float)u.Y);
        }

        var (tl, tr, bl, br) = (User(f.X0, f.Y0), User(f.X1, f.Y0), User(f.X0, f.Y1), User(f.X1, f.Y1));
        return PdfiumNative.FPDFAnnot_AppendAttachmentPoints(annot, new PdfiumNative.QuadPoints
        {
            X1 = tl.X, Y1 = tl.Y, X2 = tr.X, Y2 = tr.Y, X3 = bl.X, Y3 = bl.Y, X4 = br.X, Y4 = br.Y,
        });
    }

    private static bool SetRect(nint annot, PdfBox box) =>
        PdfiumNative.FPDFAnnot_SetRect(annot, new PdfiumNative.RectF { Left = (float)box.X0, Bottom = (float)box.Y0, Right = (float)box.X1, Top = (float)box.Y1 });

    private static PdfBox UserBox(PageGeometry geometry, PdfBox box)
    {
        var (a, b) = (geometry.BaseToUser(box.X0, box.Y0), geometry.BaseToUser(box.X1, box.Y1));
        return PdfBox.Normalized(a.X, a.Y, b.X, b.Y);
    }

    private static PdfBox BaseBox(PageGeometry geometry, double[] box)
    {
        var (a, b) = (geometry.UserToBase(box[0], box[1]), geometry.UserToBase(box[2], box[3]));
        return PdfBox.Normalized(a.X, a.Y, b.X, b.Y);
    }

    private static double[] Numbers(PdfBox box) => [Round(box.X0), Round(box.Y0), Round(box.X1), Round(box.Y1)];

    private static double Round(double value) => Math.Round(value, 2);
}
