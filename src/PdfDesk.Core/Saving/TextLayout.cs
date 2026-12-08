using System.Globalization;
using System.Text;
using PdfDesk.Core.Model;
using PdfDesk.Core.Pdfium;

namespace PdfDesk.Core.Saving;

/// <summary>
/// Lays text boxes out the way the app shows them (Arial, <see cref="PdfExporter.LineSpacing"/>) and
/// turns them into PDF drawing. Arial is loaded into a scratch document that is never saved and is
/// used for metrics and glyph outlines. PDFium thread only.
/// </summary>
internal static class TextLayout
{
    private static readonly Encoding WinAnsi = CodePagesEncodingProvider.Instance.GetEncoding(
        1252, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)!;

    private static readonly Lazy<byte[]?> ArialFile = new(() =>
    {
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf");
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    });

    private static nint _metricsFont;

    /// <summary>Arial's bytes, or null if the font is not installed.</summary>
    public static byte[]? ArialBytes => ArialFile.Value;

    /// <summary>Arial (or Helvetica if Arial is missing), for measuring and glyph outlines.</summary>
    private static nint MetricsFont
    {
        get
        {
            if (_metricsFont == 0)
            {
                var scratch = PdfiumNative.FPDF_CreateNewDocument();
                _metricsFont = ArialBytes is { } bytes ? LoadTrueType(scratch, bytes) : 0;
                if (_metricsFont == 0)
                {
                    _metricsFont = PdfiumNative.FPDFText_LoadStandardFont(scratch, "Helvetica");
                }
            }

            return _metricsFont;
        }
    }

    /// <summary>True if Helvetica's standard (WinAnsi) encoding can show every character.</summary>
    public static bool IsWinAnsi(string text)
    {
        try
        {
            WinAnsi.GetBytes(text);
            return true;
        }
        catch (EncoderFallbackException)
        {
            return false;
        }
    }

    /// <summary>Loads a TrueType font into <paramref name="document"/> (embedded in full, Unicode CID font).</summary>
    public static unsafe nint LoadTrueType(nint document, byte[] bytes)
    {
        fixed (byte* p = bytes)
        {
            return PdfiumNative.FPDFText_LoadFont(document, p, (uint)bytes.Length, 2 /* TrueType */, cid: true);
        }
    }

    public static string[] SplitLines(string text) => text.Replace("\r\n", "\n").Split('\n');

    /// <summary>Width and height in points of the text box.</summary>
    public static (double Width, double Height) Measure(TextOverlay overlay)
    {
        var size = (float)overlay.FontSize;
        var lines = SplitLines(overlay.Text);
        var width = lines.Max(l => LineWidth(l.Length == 0 ? " " : l, size));
        return (Math.Max(1, width), lines.Length * overlay.FontSize * PdfExporter.LineSpacing);
    }

    /// <summary>
    /// Baselines of the lines, as distances down from the top of the box: the font's own height is
    /// centred in each line box, as WPF does.
    /// </summary>
    public static double[] Baselines(int lineCount, double fontSize)
    {
        var size = (float)fontSize;
        PdfiumNative.FPDFFont_GetAscent(MetricsFont, size, out var ascent);
        PdfiumNative.FPDFFont_GetDescent(MetricsFont, size, out var descent);
        var lineHeight = fontSize * PdfExporter.LineSpacing;
        var result = new double[lineCount];
        for (var i = 0; i < lineCount; i++)
        {
            result[i] = (i * lineHeight) + ((lineHeight - (ascent - descent)) / 2) + ascent;
        }

        return result;
    }

    /// <summary>
    /// Content stream that fills the text's glyph outlines, drawn with the box matrix
    /// <paramref name="m"/> (see <see cref="PageGeometry.BoxToUser"/>). Needs no font resources.
    /// </summary>
    public static string OutlineContent(TextOverlay overlay, (double A, double B, double C, double D, double E, double F) m, (byte R, byte G, byte B) color)
    {
        var size = (float)overlay.FontSize;
        var lines = SplitLines(overlay.Text);
        var baselines = Baselines(lines.Length, overlay.FontSize);
        var ap = new StringBuilder();
        ap.Append(CultureInfo.InvariantCulture, $"{N(m.A)} {N(m.B)} {N(m.C)} {N(m.D)} {N(m.E)} {N(m.F)} cm ");
        ap.Append(CultureInfo.InvariantCulture, $"{N(color.R / 255.0)} {N(color.G / 255.0)} {N(color.B / 255.0)} rg\n");
        for (var i = 0; i < lines.Length; i++)
        {
            double pen = 0;
            foreach (var rune in lines[i].EnumerateRunes())
            {
                AppendGlyph(ap, (uint)rune.Value, size, pen, -baselines[i]);
                pen += GlyphWidth((uint)rune.Value, size);
            }
        }

        ap.Append("f\n");
        return ap.ToString();
    }

    private static double LineWidth(string line, float size) =>
        line.EnumerateRunes().Sum(r => GlyphWidth((uint)r.Value, size));

    private static double GlyphWidth(uint codePoint, float size) =>
        PdfiumNative.FPDFFont_GetGlyphWidth(MetricsFont, codePoint, size, out var width) ? width : 0;

    private static void AppendGlyph(StringBuilder ap, uint codePoint, float size, double dx, double dy)
    {
        var path = PdfiumNative.FPDFFont_GetGlyphPath(MetricsFont, codePoint, size);
        var count = path == 0 ? 0 : PdfiumNative.FPDFGlyphPath_CountGlyphSegments(path);
        var pending = 0;
        for (var s = 0; s < count; s++)
        {
            var segment = PdfiumNative.FPDFGlyphPath_GetGlyphPathSegment(path, s);
            PdfiumNative.FPDFPathSegment_GetPoint(segment, out var px, out var py);

            // Outline points are in em units: font_size is ignored for paths, unlike glyph widths.
            ap.Append(N((px * size) + dx)).Append(' ').Append(N((py * size) + dy));
            switch (PdfiumNative.FPDFPathSegment_GetType(segment))
            {
                case PdfiumNative.SegmentMoveTo:
                    ap.Append(" m\n");
                    break;
                case PdfiumNative.SegmentLineTo:
                    ap.Append(" l\n");
                    break;
                case PdfiumNative.SegmentBezierTo:
                    // Three points per cubic curve: "x1 y1 x2 y2 x3 y3 c".
                    pending++;
                    ap.Append(pending == 3 ? " c\n" : " ");
                    pending %= 3;
                    break;
            }

            if (PdfiumNative.FPDFPathSegment_GetClose(segment))
            {
                ap.Append("h\n");
            }
        }
    }

    private static string N(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}
