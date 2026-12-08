using System.Globalization;
using PdfDesk.Core.Pdfium;

namespace PdfDesk.Core.Tests;

/// <summary>Generates small PDFs for tests (no binary fixtures in the repo).</summary>
internal static class TestPdfs
{
    private const string HelveticaFont = "<</Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding>>";

    public static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "PdfDeskTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>Pages with distinct widths (300, 310, 320…) so their order can be checked after saving.</summary>
    public static string Numbered(string dir, string name, int pages, int rotate = 0, int widthBase = 300, string? password = null, string? title = null)
    {
        var pdf = new RawPdf();
        if (title is not null)
        {
            pdf.Info = $"<</Title {TextHex(title)} /Creator (Test)>>";
        }

        var catalog = pdf.Reserve();
        var tree = pdf.Reserve();
        var font = pdf.Add(HelveticaFont);
        var kids = new List<int>();
        for (var i = 0; i < pages; i++)
        {
            var content = pdf.AddStream("<<>>", $"BT /F1 40 Tf 50 400 Td ({i + 1}) Tj ET");
            kids.Add(pdf.Add($"<</Type /Page /Parent {tree} 0 R /MediaBox [0 0 {widthBase + (i * 10)} 500] /Rotate {rotate} "
                + $"/Resources <</Font <</F1 {font} 0 R>>>> /Contents {content} 0 R>>"));
        }

        pdf.Set(tree, $"<</Type /Pages /Kids [{string.Join(' ', kids.Select(k => $"{k} 0 R"))}] /Count {pages}>>");
        pdf.Set(catalog, $"<</Type /Catalog /Pages {tree} 0 R>>");
        var path = Path.Combine(dir, name);
        pdf.Save(path, catalog, password);
        return path;
    }

    /// <summary>One blank page with an explicit media box (user space) and /Rotate.</summary>
    public static string Blank(string dir, string name, double x0, double y0, double x1, double y1, int rotate)
    {
        var pdf = new RawPdf();
        var catalog = pdf.Reserve();
        var tree = pdf.Reserve();
        var page = pdf.Add(string.Create(CultureInfo.InvariantCulture,
            $"<</Type /Page /Parent {tree} 0 R /MediaBox [{x0} {y0} {x1} {y1}] /Rotate {rotate} /Resources <<>>>>"));
        pdf.Set(tree, $"<</Type /Pages /Kids [{page} 0 R] /Count 1>>");
        pdf.Set(catalog, $"<</Type /Catalog /Pages {tree} 0 R>>");
        var path = Path.Combine(dir, name);
        pdf.Save(path, catalog);
        return path;
    }

    /// <summary>Two pages, AES-256 encrypted with <paramref name="password"/>; also writes an unencrypted "plain-" copy.</summary>
    public static string Encrypted(string dir, string name, string password)
    {
        Numbered(dir, "plain-" + name, 2);
        return Numbered(dir, name, 2, password: password);
    }

    /// <summary>A page with an AcroForm text field "person.name" and a checkbox "agree", then a second page.</summary>
    public static string Form(string dir, string name)
    {
        var pdf = new RawPdf();
        var catalog = pdf.Reserve();
        var tree = pdf.Reserve();
        var page1 = pdf.Reserve();
        var page2 = pdf.Reserve(); // second page so reordering can be tested
        var helv = pdf.Add(HelveticaFont);

        // Parent "person" with a terminal child "name" that is also its widget.
        var parent = pdf.Reserve();
        var text = pdf.Add($"<</Type /Annot /Subtype /Widget /Rect [50 300 250 320] /F 4 /P {page1} 0 R "
            + $"/FT /Tx /T (name) /DA (/Helv 12 Tf 0 g) /Parent {parent} 0 R>>");
        pdf.Set(parent, $"<</T (person) /Kids [{text} 0 R]>>");

        var on = pdf.AddStream("<</Type /XObject /Subtype /Form /BBox [0 0 14 14]>>", "0 g 2 2 10 10 re f");
        var off = pdf.AddStream("<</Type /XObject /Subtype /Form /BBox [0 0 14 14]>>", "");
        var box = pdf.Add($"<</Type /Annot /Subtype /Widget /Rect [50 250 64 264] /F 4 /P {page1} 0 R "
            + $"/FT /Btn /T (agree) /V /Off /AS /Off /AP <</N <</Yes {on} 0 R /Off {off} 0 R>>>>>>");

        var form = pdf.Add($"<</Fields [{parent} 0 R {box} 0 R] /DR <</Font <</Helv {helv} 0 R>>>> /DA (/Helv 0 Tf 0 g)>>");
        pdf.Set(page1, $"<</Type /Page /Parent {tree} 0 R /MediaBox [0 0 400 400] /Resources <<>> /Annots [{text} 0 R {box} 0 R]>>");
        pdf.Set(page2, $"<</Type /Page /Parent {tree} 0 R /MediaBox [0 0 595 842] /Resources <<>>>>");
        pdf.Set(tree, $"<</Type /Pages /Kids [{page1} 0 R {page2} 0 R] /Count 2>>");
        pdf.Set(catalog, $"<</Type /Catalog /Pages {tree} 0 R /AcroForm {form} 0 R>>");
        var path = Path.Combine(dir, name);
        pdf.Save(path, catalog);
        return path;
    }

    /// <summary>A PDF text string as UTF-16BE hex, as PdfDesk writes document information.</summary>
    public static string TextHex(string value) =>
        "<FEFF" + Convert.ToHexString(System.Text.Encoding.BigEndianUnicode.GetBytes(value)) + ">";

    /// <summary>Pixels darker than mid-grey in a base-frame rectangle of a page rendered at 1 px/pt.</summary>
    public static async Task<int> CountDarkPixelsAsync(string path, int pageIndex, int left, int top, int right, int bottom)
    {
        using var document = await PdfiumDocument.OpenAsync(File.ReadAllBytes(path));
        var bitmap = await document.RenderAsync(pageIndex, 0, 1.0);
        var count = 0;
        for (var y = top; y < bottom; y++)
        {
            for (var x = left; x < right; x++)
            {
                var i = (y * bitmap.Stride) + (x * 4);
                if (bitmap.Pixels[i] + bitmap.Pixels[i + 1] + bitmap.Pixels[i + 2] < 3 * 128)
                {
                    count++;
                }
            }
        }

        return count;
    }

    public static async Task<IReadOnlyList<(double Width, double Height)>> PageSizesAsync(string path, string? password = null)
    {
        using var document = await PdfiumDocument.OpenAsync(File.ReadAllBytes(path), password);
        return document.PageSizes;
    }

    /// <summary>Bounding box (pixels at 1 px/pt, base frame) of clearly red pixels on a rendered page.</summary>
    public static async Task<(int Left, int Top, int Right, int Bottom)?> RedBoundsAsync(string path, int pageIndex = 0)
    {
        using var document = await PdfiumDocument.OpenAsync(File.ReadAllBytes(path));
        var bitmap = await document.RenderAsync(pageIndex, 0, 1.0);
        int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                var i = (y * bitmap.Stride) + (x * 4);
                var (b, g, r) = (bitmap.Pixels[i], bitmap.Pixels[i + 1], bitmap.Pixels[i + 2]);
                if (r > 180 && g < 100 && b < 100)
                {
                    (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
                }
            }
        }

        return right < 0 ? null : (left, top, right, bottom);
    }
}
