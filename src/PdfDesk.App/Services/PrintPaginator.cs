using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Xps;
using PdfDesk.App.ViewModels;
using PdfDesk.Core.Pdfium;

namespace PdfDesk.App.Services;

/// <summary>
/// Prints a PDF one page per sheet: at its real size, or shrunk when it is larger than the paper,
/// centred, and turned when page and paper have different orientations. Pages are rendered one at a
/// time, so long documents need no more memory than short ones.
/// </summary>
public sealed class PrintPaginator(PdfiumDocument document, Size sheet, double dpi) : DocumentPaginator
{
    private const double MaxDpi = 300;

    /// <summary>Caps one page bitmap at ~160 MB for large-format paper.</summary>
    private const double MaxPixels = 40_000_000;

    public override bool IsPageCountValid => true;

    public override int PageCount => document.PageCount;

    public override Size PageSize { get; set; } = sheet;

    public override IDocumentPaginatorSource? Source => null;

    /// <summary>Spools without blocking the window; completes when the job has been handed to the spooler.</summary>
    public static Task PrintAsync(PrintDialog dialog, PdfiumDocument document, string jobName)
    {
        var ticket = dialog.PrintTicket;
        dialog.PrintQueue.CurrentJobSettings.Description = jobName;
        return WriteAsync(PrintQueue.CreateXpsDocumentWriter(dialog.PrintQueue), ticket,
            new PrintPaginator(document, new Size(dialog.PrintableAreaWidth, dialog.PrintableAreaHeight),
                ticket.PageResolution?.X ?? MaxDpi));
    }

    public static async Task WriteAsync(XpsDocumentWriter writer, PrintTicket ticket, PrintPaginator paginator)
    {
        var done = new TaskCompletionSource();
        writer.WritingCompleted += (_, e) =>
        {
            if (e.Error is not null)
            {
                done.TrySetException(e.Error);
            }
            else
            {
                done.TrySetResult();
            }
        };
        writer.WriteAsync(paginator, ticket);
        await done.Task;
    }

    public override DocumentPage GetPage(int pageNumber)
    {
        var (width, height) = document.PageSizes[pageNumber];
        var turn = width > height != PageSize.Width > PageSize.Height;
        if (turn)
        {
            (width, height) = (height, width);
        }

        var scale = MainViewModel.PointsToDips
            * Math.Min(1, Math.Min(PageSize.Width / (width * MainViewModel.PointsToDips), PageSize.Height / (height * MainViewModel.PointsToDips)));
        var pixelsPerPoint = Math.Min(scale * Math.Clamp(dpi, 96, MaxDpi) / 96, Math.Sqrt(MaxPixels / (width * height)));

        // Rendered on the PDFium thread, which never waits for this one.
        var bitmap = document.RenderAsync(pageNumber, turn ? 3 : 0, pixelsPerPoint, printing: true).GetAwaiter().GetResult();
        var image = BitmapSource.Create(bitmap.Width, bitmap.Height, 96, 96, PixelFormats.Bgr32, null, bitmap.Pixels, bitmap.Stride);
        image.Freeze();

        var size = new Size(width * scale, height * scale);
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawImage(image, new Rect(new Point((PageSize.Width - size.Width) / 2, (PageSize.Height - size.Height) / 2), size));
        }

        return new DocumentPage(visual, PageSize, new Rect(PageSize), new Rect(PageSize));
    }
}
