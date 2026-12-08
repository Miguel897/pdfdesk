using System.Runtime.InteropServices;
using PdfDesk.Core.Images;

namespace PdfDesk.Core.Pdfium;

/// <summary>
/// Creates small PDFs with PDFium: a page showing an image (opened or inserted as a page) and a blank
/// page. They become ordinary in-memory sources, so viewing, reordering and saving treat them like any
/// other PDF page.
/// </summary>
public static class PdfPages
{
    public static Task<byte[]> FromImageAsync(ImageFile image)
    {
        if (!image.IsJpeg)
        {
            image.DecodeBgra(); // decode here, not on the PDFium thread
        }

        return PdfiumThread.Invoke(() =>
        {
            var (width, height) = image.PageSize();
            return Build(width, height, image.QuarterTurns, (document, page) =>
                AddImage(document, page, image, (width, 0, 0, height, 0, 0)));
        });
    }

    public static Task<byte[]> BlankAsync(double width, double height) =>
        PdfiumThread.Invoke(() => Build(width, height, 0, (_, _) => { }));

    /// <summary>
    /// Adds <paramref name="image"/> to a loaded page, drawn with matrix <paramref name="m"/> (the image
    /// is the unit square). JPEG data is embedded as is. Call <c>FPDFPage_GenerateContent</c> afterwards.
    /// PDFium thread only.
    /// </summary>
    internal static void AddImage(nint document, nint page, ImageFile image, (double A, double B, double C, double D, double E, double F) m)
    {
        var obj = PdfiumNative.FPDFPageObj_NewImageObj(document);
        if (obj == 0)
        {
            throw new InvalidOperationException("The image object could not be created.");
        }

        var loaded = image.IsJpeg ? PdfiumNative.LoadJpeg(obj, image.Bytes) : SetBitmap(obj, image);
        if (!loaded || !PdfiumNative.FPDFImageObj_SetMatrix(obj, m.A, m.B, m.C, m.D, m.E, m.F))
        {
            PdfiumNative.FPDFPageObj_Destroy(obj);
            throw new InvalidOperationException($"{image.FileName}: the image could not be added.");
        }

        PdfiumNative.FPDFPage_InsertObject(page, obj);
    }

    private static bool SetBitmap(nint obj, ImageFile image)
    {
        var (pixels, stride) = image.DecodeBgra();
        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            var bitmap = PdfiumNative.FPDFBitmap_CreateEx(image.PixelWidth, image.PixelHeight, PdfiumNative.BitmapBgra, handle.AddrOfPinnedObject(), stride);
            if (bitmap == 0)
            {
                return false;
            }

            try
            {
                return PdfiumNative.FPDFImageObj_SetBitmap(0, 0, obj, bitmap); // copies the pixels
            }
            finally
            {
                PdfiumNative.FPDFBitmap_Destroy(bitmap);
            }
        }
        finally
        {
            handle.Free();
        }
    }

    private static byte[] Build(double width, double height, int quarterTurns, Action<nint, nint> fill)
    {
        var document = PdfiumNative.FPDF_CreateNewDocument();
        try
        {
            var page = PdfiumNative.FPDFPage_New(document, 0, width, height);
            if (page == 0)
            {
                throw new InvalidOperationException("The page could not be created.");
            }

            try
            {
                fill(document, page);
                PdfiumNative.FPDFPage_GenerateContent(page);
                PdfiumNative.FPDFPage_SetRotation(page, quarterTurns);
            }
            finally
            {
                PdfiumNative.FPDF_ClosePage(page);
            }

            using var stream = new MemoryStream();
            if (!PdfiumNative.SaveTo(document, stream, PdfiumNative.SaveNoIncremental))
            {
                throw new InvalidOperationException("The page could not be written.");
            }

            return stream.ToArray();
        }
        finally
        {
            PdfiumNative.FPDF_CloseDocument(document);
        }
    }
}
