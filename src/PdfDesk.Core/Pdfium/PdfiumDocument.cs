using System.Runtime.InteropServices;
using PdfDesk.Core.Model;

namespace PdfDesk.Core.Pdfium;

/// <summary>A 32-bit BGRA bitmap rendered by PDFium on an opaque white background.</summary>
public sealed record RenderedBitmap(int Width, int Height, int Stride, byte[] Pixels);

public enum PdfOpenError
{
    PasswordRequired,
    Corrupt,
    Unsupported,
}

public sealed class PdfOpenException(PdfOpenError error, string message) : Exception(message)
{
    public PdfOpenError Error { get; } = error;
}

/// <summary>
/// One widget of a form field as PDFium reports it. <see cref="Rect"/> is in user space;
/// <see cref="Alignment"/> is the widget's own /Q (0 when only a parent field sets it).
/// </summary>
public sealed record PdfWidget(
    int PageIndex,
    string Name,
    int FieldType,
    int Flags,
    string Value,
    bool Checked,
    PdfBox Rect,
    double FontSize,
    int Alignment);

/// <summary>
/// A PDF loaded into PDFium from an in-memory copy of the file (the file itself is not kept open,
/// so it can be overwritten on save). Page sizes are in points and already include the page's own
/// <c>/Rotate</c>.
/// </summary>
public sealed class PdfiumDocument : IDisposable
{
    private nint _data;
    private nint _document;
    private PdfiumForm? _form;

    private PdfiumDocument(nint data, nint document, IReadOnlyList<(double Width, double Height)> pageSizes)
    {
        _data = data;
        _document = document;
        PageSizes = pageSizes;
    }

    public IReadOnlyList<(double Width, double Height)> PageSizes { get; }

    public int PageCount => PageSizes.Count;

    public static Task<PdfiumDocument> OpenAsync(byte[] bytes, string? password = null) => PdfiumThread.Invoke(() =>
    {
        var (data, document) = Load(bytes, password);
        var count = PdfiumNative.FPDF_GetPageCount(document);
        var sizes = new (double, double)[count];
        for (var i = 0; i < count; i++)
        {
            PdfiumNative.FPDF_GetPageSizeByIndexF(document, i, out var size);
            sizes[i] = (size.Width, size.Height);
        }

        return new PdfiumDocument(data, document, sizes) { _form = PdfiumForm.Create(document) };
    });

    /// <summary>
    /// Loads <paramref name="bytes"/> into PDFium. The returned buffer must outlive the document and
    /// be freed with <see cref="Marshal.FreeHGlobal"/> after <c>FPDF_CloseDocument</c>. PDFium thread only.
    /// </summary>
    internal static (nint Data, nint Document) Load(byte[] bytes, string? password)
    {
        var data = Marshal.AllocHGlobal(bytes.Length);
        Marshal.Copy(bytes, 0, data, bytes.Length);
        var document = PdfiumNative.FPDF_LoadMemDocument64(data, (nuint)bytes.Length, password);
        if (document != 0)
        {
            return (data, document);
        }

        var error = PdfiumNative.FPDF_GetLastError();
        Marshal.FreeHGlobal(data);
        throw error switch
        {
            PdfiumNative.ErrPassword => new PdfOpenException(PdfOpenError.PasswordRequired,
                password is null ? "The file is password protected." : "The password is incorrect."),
            5 => new PdfOpenException(PdfOpenError.Unsupported, "The file uses an unsupported security scheme."),
            _ => new PdfOpenException(PdfOpenError.Corrupt, "The file is not a valid PDF or is damaged."),
        };
    }

    /// <summary>
    /// Reads each page's geometry (/Rotate and visible box) and the text and checkbox widgets of
    /// its form. Loads every page once.
    /// </summary>
    public Task<(IReadOnlyList<PageGeometry> Geometry, IReadOnlyList<PdfWidget> Widgets)> ReadStructureAsync() => PdfiumThread.Invoke(() =>
    {
        ObjectDisposedException.ThrowIf(_document == 0, this);
        var geometry = new PageGeometry[PageCount];
        var widgets = new List<PdfWidget>();
        for (var i = 0; i < PageCount; i++)
        {
            var page = PdfiumNative.FPDF_LoadPage(_document, i);
            if (page == 0)
            {
                var (w, h) = PageSizes[i];
                geometry[i] = PageGeometry.Simple(w, h);
                continue;
            }

            try
            {
                PdfiumNative.FPDF_GetPageBoundingBox(page, out var box);
                geometry[i] = new PageGeometry(PdfiumNative.FPDFPage_GetRotation(page) * 90,
                    PdfBox.Normalized(box.Left, box.Bottom, box.Right, box.Top));
                if (_form is not null)
                {
                    // Font sizes come from the form's widgets, which exist only while the page is loaded in the form.
                    _form.OnAfterLoadPage(page);
                    widgets.AddRange(_form.ReadWidgets(page, i));
                    _form.OnBeforeClosePage(page);
                }
            }
            finally
            {
                PdfiumNative.FPDF_ClosePage(page);
            }
        }

        return ((IReadOnlyList<PageGeometry>)geometry, (IReadOnlyList<PdfWidget>)widgets);
    });

    /// <summary>
    /// Renders a page. <paramref name="quarterTurns"/> is extra clockwise rotation (0–3). A request
    /// cancelled before PDFium gets to it is skipped (fast scrolling queues many renders).
    /// </summary>
    public Task<RenderedBitmap> RenderAsync(int pageIndex, int quarterTurns, double pixelsPerPoint, CancellationToken cancel = default) => PdfiumThread.Invoke(() =>
    {
        cancel.ThrowIfCancellationRequested(); // skip requests that went stale while queued
        ObjectDisposedException.ThrowIf(_document == 0, this);
        var (w, h) = PageSizes[pageIndex];
        if (quarterTurns % 2 == 1)
        {
            (w, h) = (h, w);
        }

        var width = Math.Max(1, (int)Math.Round(w * pixelsPerPoint));
        var height = Math.Max(1, (int)Math.Round(h * pixelsPerPoint));
        var stride = width * 4;
        var pixels = new byte[stride * height];

        var page = PdfiumNative.FPDF_LoadPage(_document, pageIndex);
        if (page == 0)
        {
            throw new InvalidOperationException($"Page {pageIndex + 1} could not be loaded.");
        }

        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            _form?.OnAfterLoadPage(page);
            var bitmap = PdfiumNative.FPDFBitmap_CreateEx(width, height, PdfiumNative.BitmapBgra, handle.AddrOfPinnedObject(), stride);
            PdfiumNative.FPDFBitmap_FillRect(bitmap, 0, 0, width, height, 0xFFFFFFFF);
            PdfiumNative.FPDF_RenderPageBitmap(bitmap, page, 0, 0, width, height, quarterTurns & 3, PdfiumNative.RenderAnnotations);
            if (_form is not null)
            {
                PdfiumNative.FPDF_FFLDraw(_form.Handle, bitmap, page, 0, 0, width, height, quarterTurns & 3, PdfiumNative.RenderAnnotations);
                _form.OnBeforeClosePage(page);
            }

            PdfiumNative.FPDFBitmap_Destroy(bitmap);
        }
        finally
        {
            handle.Free();
            PdfiumNative.FPDF_ClosePage(page);
        }

        return new RenderedBitmap(width, height, stride, pixels);
    });

    public void Dispose()
    {
        if (_document == 0)
        {
            return;
        }

        PdfiumThread.Invoke(() =>
        {
            _form?.Dispose();
            _form = null;
            PdfiumNative.FPDF_CloseDocument(_document);
            _document = 0;
            Marshal.FreeHGlobal(_data);
            _data = 0;
        }).GetAwaiter().GetResult();
    }
}
