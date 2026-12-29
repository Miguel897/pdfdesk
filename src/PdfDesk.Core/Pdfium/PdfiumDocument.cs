using System.Runtime.InteropServices;
using PdfDesk.Core.Localization;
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

/// <summary>A link area on a page: <see cref="Rect"/> in user space; either a page in the same file or a URI.</summary>
public sealed record PdfLink(int PageIndex, PdfBox Rect, int? TargetPageIndex, string? Uri);

/// <summary>An outline entry; <see cref="PageIndex"/> is -1 when it does not point to a page of this file.</summary>
public sealed record PdfBookmark(string Title, int PageIndex, IReadOnlyList<PdfBookmark> Children);

/// <summary>Everything read from a file when it is opened.</summary>
public sealed record PdfStructure(
    IReadOnlyList<PageGeometry> Geometry,
    IReadOnlyList<PdfWidget> Widgets,
    IReadOnlyList<PdfLink> Links,
    IReadOnlyList<PdfBookmark> Outline,
    DocumentInfo Info,
    IReadOnlyList<OwnPageAnnotations> OwnAnnotations);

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
                password is null ? L.T("The file is password protected.") : L.T("The password is incorrect.")),
            5 => new PdfOpenException(PdfOpenError.Unsupported, L.T("The file uses an unsupported security scheme.")),
            _ => new PdfOpenException(PdfOpenError.Corrupt, L.T("The file is not a valid PDF or is damaged.")),
        };
    }

    /// <summary>
    /// Reads each page's geometry (/Rotate and visible box), the text and checkbox widgets of its form,
    /// its links, the outline and the document information. Loads every page once. Annotations written by
    /// PdfDesk are returned and no longer drawn: the app shows them as editable objects.
    /// </summary>
    public Task<PdfStructure> ReadStructureAsync() => PdfiumThread.Invoke(() =>
    {
        ObjectDisposedException.ThrowIf(_document == 0, this);
        var geometry = new PageGeometry[PageCount];
        var widgets = new List<PdfWidget>();
        var links = new List<PdfLink>();
        var own = new List<OwnPageAnnotations>();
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
                if (OwnAnnotations.Take(page, i, geometry[i]) is { } taken)
                {
                    own.Add(taken);
                }

                if (_form is not null)
                {
                    // Font sizes come from the form's widgets, which exist only while the page is loaded in the form.
                    _form.OnAfterLoadPage(page);
                    widgets.AddRange(_form.ReadWidgets(page, i));
                    _form.OnBeforeClosePage(page);
                }

                ReadLinks(page, i, links);
            }
            finally
            {
                PdfiumNative.FPDF_ClosePage(page);
            }
        }

        string Meta(string key) => PdfiumNative.GetString((b, n) => PdfiumNative.FPDF_GetMetaText(_document, key, b, n));
        var info = new DocumentInfo(Meta("Title"), Meta("Author"), Meta("Subject"), Meta("Keywords"));
        var budget = 5000; // malformed outlines can be huge or cyclic
        return new PdfStructure(geometry, widgets, links, ReadOutline(0, 0, ref budget), info, own);
    });

    /// <summary>
    /// Finds <paramref name="query"/> on a page. Each hit is one or more rectangles (one per line) in user space.
    /// </summary>
    public Task<IReadOnlyList<IReadOnlyList<PdfBox>>> SearchAsync(int pageIndex, string query, bool matchCase, bool wholeWord, CancellationToken cancel = default) => PdfiumThread.Invoke(() =>
    {
        cancel.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(_document == 0, this);
        var hits = new List<IReadOnlyList<PdfBox>>();
        var page = PdfiumNative.FPDF_LoadPage(_document, pageIndex);
        if (page == 0)
        {
            return (IReadOnlyList<IReadOnlyList<PdfBox>>)hits;
        }

        var text = PdfiumNative.FPDFText_LoadPage(page);
        try
        {
            if (text == 0)
            {
                return hits;
            }

            var flags = (matchCase ? PdfiumNative.MatchCase : 0) | (wholeWord ? PdfiumNative.MatchWholeWord : 0);
            var search = PdfiumNative.FPDFText_FindStart(text, query, flags, 0);
            try
            {
                while (search != 0 && PdfiumNative.FPDFText_FindNext(search))
                {
                    var start = PdfiumNative.FPDFText_GetSchResultIndex(search);
                    var count = PdfiumNative.FPDFText_GetSchCount(search);
                    var rects = new List<PdfBox>();
                    var n = PdfiumNative.FPDFText_CountRects(text, start, count);
                    for (var r = 0; r < n; r++)
                    {
                        if (PdfiumNative.FPDFText_GetRect(text, r, out var left, out var top, out var right, out var bottom))
                        {
                            rects.Add(PdfBox.Normalized(left, bottom, right, top));
                        }
                    }

                    if (rects.Count > 0)
                    {
                        hits.Add(rects);
                    }
                }
            }
            finally
            {
                if (search != 0)
                {
                    PdfiumNative.FPDFText_FindClose(search);
                }
            }
        }
        finally
        {
            if (text != 0)
            {
                PdfiumNative.FPDFText_ClosePage(text);
            }

            PdfiumNative.FPDF_ClosePage(page);
        }

        return hits;
    });

    /// <summary>Reads the characters of a page with their positions.</summary>
    public Task<PageText> ReadTextAsync(int pageIndex, PageGeometry geometry) => PdfiumThread.Invoke(() =>
    {
        ObjectDisposedException.ThrowIf(_document == 0, this);
        var page = PdfiumNative.FPDF_LoadPage(_document, pageIndex);
        var text = page == 0 ? 0 : PdfiumNative.FPDFText_LoadPage(page);
        try
        {
            var chars = new PageChar[text == 0 ? 0 : Math.Max(0, PdfiumNative.FPDFText_CountChars(text))];
            for (var i = 0; i < chars.Length; i++)
            {
                PdfBox? box = null;
                if (PdfiumNative.FPDFText_IsGenerated(text, i) != 1 && PdfiumNative.FPDFText_GetLooseCharBox(text, i, out var r))
                {
                    var (ax, ay) = geometry.UserToBase(r.Left, r.Bottom);
                    var (bx, by) = geometry.UserToBase(r.Right, r.Top);
                    box = PdfBox.Normalized(ax, ay, bx, by);
                }

                chars[i] = new PageChar((int)PdfiumNative.FPDFText_GetUnicode(text, i), box);
            }

            return new PageText(chars);
        }
        finally
        {
            if (text != 0)
            {
                PdfiumNative.FPDFText_ClosePage(text);
            }

            if (page != 0)
            {
                PdfiumNative.FPDF_ClosePage(page);
            }
        }
    });

    private void ReadLinks(nint page, int pageIndex, List<PdfLink> links)
    {
        var position = 0;
        while (links.Count < 10_000 && PdfiumNative.FPDFLink_Enumerate(page, ref position, out var link))
        {
            if (!PdfiumNative.FPDFLink_GetAnnotRect(link, out var r))
            {
                continue;
            }

            var rect = PdfBox.Normalized(r.Left, r.Bottom, r.Right, r.Top);
            var dest = PdfiumNative.FPDFLink_GetDest(_document, link);
            string? uri = null;
            if (dest == 0 && PdfiumNative.FPDFLink_GetAction(link) is var action and not 0)
            {
                switch (PdfiumNative.FPDFAction_GetType(action))
                {
                    case PdfiumNative.ActionGoTo:
                        dest = PdfiumNative.FPDFAction_GetDest(_document, action);
                        break;
                    case PdfiumNative.ActionUri:
                        uri = PdfiumNative.GetByteString((b, n) => PdfiumNative.FPDFAction_GetURIPath(_document, action, b, n));
                        break;
                }
            }

            var target = dest == 0 ? -1 : PdfiumNative.FPDFDest_GetDestPageIndex(_document, dest);
            if (target >= 0 || !string.IsNullOrWhiteSpace(uri))
            {
                links.Add(new PdfLink(pageIndex, rect, target >= 0 ? target : null, string.IsNullOrWhiteSpace(uri) ? null : uri));
            }
        }
    }

    private List<PdfBookmark> ReadOutline(nint parent, int depth, ref int budget)
    {
        var result = new List<PdfBookmark>();
        if (depth > 32)
        {
            return result;
        }

        for (var item = PdfiumNative.FPDFBookmark_GetFirstChild(_document, parent);
             item != 0 && budget-- > 0;
             item = PdfiumNative.FPDFBookmark_GetNextSibling(_document, item))
        {
            var title = PdfiumNative.GetString((b, n) => PdfiumNative.FPDFBookmark_GetTitle(item, b, n));
            var dest = PdfiumNative.FPDFBookmark_GetDest(_document, item);
            if (dest == 0 && PdfiumNative.FPDFBookmark_GetAction(item) is var action and not 0
                && PdfiumNative.FPDFAction_GetType(action) == PdfiumNative.ActionGoTo)
            {
                dest = PdfiumNative.FPDFAction_GetDest(_document, action);
            }

            var pageIndex = dest == 0 ? -1 : PdfiumNative.FPDFDest_GetDestPageIndex(_document, dest);
            result.Add(new PdfBookmark(title.Trim(), pageIndex, ReadOutline(item, depth + 1, ref budget)));
        }

        return result;
    }

    /// <summary>
    /// Renders a page. <paramref name="quarterTurns"/> is extra clockwise rotation (0–3). A request
    /// cancelled before PDFium gets to it is skipped (fast scrolling queues many renders).
    /// </summary>
    public Task<RenderedBitmap> RenderAsync(int pageIndex, int quarterTurns, double pixelsPerPoint, CancellationToken cancel = default, bool printing = false) => PdfiumThread.Invoke(() =>
    {
        cancel.ThrowIfCancellationRequested(); // skip requests that went stale while queued
        var flags = PdfiumNative.RenderAnnotations | (printing ? PdfiumNative.RenderPrinting : 0);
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
            PdfiumNative.FPDF_RenderPageBitmap(bitmap, page, 0, 0, width, height, quarterTurns & 3, flags);
            if (_form is not null)
            {
                PdfiumNative.FPDF_FFLDraw(_form.Handle, bitmap, page, 0, 0, width, height, quarterTurns & 3, flags);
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
