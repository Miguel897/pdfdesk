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

    /// <summary>
    /// Two 400×400 pages: page 1 says "Hello world" at (50, 300) and "hello again" at (50, 200) and has a
    /// link to page 2 over the first line and a URI link over the second; an outline "Chapter 1" → page 1,
    /// with child "Section" → page 2.
    /// </summary>
    public static string WithTextLinksOutline(string dir, string name)
    {
        var pdf = new RawPdf();
        var catalog = pdf.Reserve();
        var tree = pdf.Reserve();
        var page1 = pdf.Reserve();
        var page2 = pdf.Reserve();
        var font = pdf.Add(HelveticaFont);
        var content = pdf.AddStream("<<>>", "BT /F1 20 Tf 50 300 Td (Hello world) Tj ET BT /F1 20 Tf 50 200 Td (hello again) Tj ET");
        var goTo = pdf.Add($"<</Type /Annot /Subtype /Link /Rect [50 295 160 320] /Border [0 0 0] /Dest [{page2} 0 R /Fit]>>");
        var uri = pdf.Add("<</Type /Annot /Subtype /Link /Rect [50 195 160 220] /Border [0 0 0] /A <</S /URI /URI (https://example.com/)>>>>");
        pdf.Set(page1, $"<</Type /Page /Parent {tree} 0 R /MediaBox [0 0 400 400] /Resources <</Font <</F1 {font} 0 R>>>> "
            + $"/Contents {content} 0 R /Annots [{goTo} 0 R {uri} 0 R]>>");
        pdf.Set(page2, $"<</Type /Page /Parent {tree} 0 R /MediaBox [0 0 400 400] /Resources <<>>>>");
        pdf.Set(tree, $"<</Type /Pages /Kids [{page1} 0 R {page2} 0 R] /Count 2>>");

        var outlines = pdf.Reserve();
        var chapter = pdf.Reserve();
        var section = pdf.Add($"<</Title (Section) /Parent {chapter} 0 R /Dest [{page2} 0 R /Fit]>>");
        pdf.Set(chapter, $"<</Title (Chapter 1) /Parent {outlines} 0 R /Dest [{page1} 0 R /Fit] /First {section} 0 R /Last {section} 0 R /Count 1>>");
        pdf.Set(outlines, $"<</Type /Outlines /First {chapter} 0 R /Last {chapter} 0 R /Count 2>>");
        pdf.Set(catalog, $"<</Type /Catalog /Pages {tree} 0 R /Outlines {outlines} 0 R>>");
        var path = Path.Combine(dir, name);
        pdf.Save(path, catalog);
        return path;
    }

    /// <summary>A red image with a transparent right half, as PNG; or opaque red as JPEG (with an EXIF orientation).</summary>
    public static string Image(string dir, string name, int width, int height, double dpi = 96, ushort? orientation = null)
    {
        var jpeg = name.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase);
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var i = ((y * width) + x) * 4;
                var opaque = jpeg || x < width / 2;
                (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = ((byte)0, (byte)0, (byte)255, (byte)(opaque ? 255 : 0));
            }
        }

        var bitmap = System.Windows.Media.Imaging.BitmapSource.Create(width, height, dpi, dpi,
            System.Windows.Media.PixelFormats.Bgra32, null, pixels, width * 4);
        System.Windows.Media.Imaging.BitmapEncoder encoder;
        if (jpeg)
        {
            System.Windows.Media.Imaging.BitmapMetadata? metadata = null;
            if (orientation is { } o)
            {
                metadata = new System.Windows.Media.Imaging.BitmapMetadata("jpg");
                metadata.SetQuery("/app1/ifd/{ushort=274}", o);
            }

            var opaque = new System.Windows.Media.Imaging.FormatConvertedBitmap(bitmap, System.Windows.Media.PixelFormats.Bgr24, null, 0);
            encoder = new System.Windows.Media.Imaging.JpegBitmapEncoder { QualityLevel = 90 };
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(opaque, null, metadata, null));
        }
        else
        {
            encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        }

        var path = Path.Combine(dir, name);
        using var stream = File.Create(path);
        encoder.Save(stream);
        return path;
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
        return RedBounds(await document.RenderAsync(pageIndex, 0, 1.0));
    }

    public static (int Left, int Top, int Right, int Bottom)? RedBounds(RenderedBitmap bitmap)
    {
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
