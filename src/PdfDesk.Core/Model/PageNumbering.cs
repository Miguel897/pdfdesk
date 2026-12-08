using System.Globalization;
using PdfDesk.Core.Saving;

namespace PdfDesk.Core.Model;

public enum NumberPosition
{
    BottomLeft,
    BottomCenter,
    BottomRight,
    TopLeft,
    TopCenter,
    TopRight,
}

/// <summary>
/// Page number stamp. <see cref="Format"/> uses <c>{n}</c> for the page number and <c>{N}</c> for the
/// last number, e.g. "Page {n} of {N}". <see cref="Margin"/> is the distance from the page edge in points.
/// </summary>
public sealed record PageNumberOptions(
    NumberPosition Position,
    string Format,
    int Start,
    double FontSize,
    string Color,
    double Margin = 28);

/// <summary>
/// Adds page numbers as ordinary flattened text boxes, one per page, in a single undoable step. They
/// stay upright and in place as the user sees the page (its own and the user's rotation included), and
/// can be moved, edited or deleted like any other text box.
/// </summary>
public static class PageNumbering
{
    /// <param name="baseSize">Base-frame size in points of a page (as PDFium shows it without the user's rotation).</param>
    /// <param name="measure">Width in points of a single-line text at a font size.</param>
    public static DocumentState Apply(
        DocumentState state,
        PageNumberOptions options,
        Func<PageItem, (double Width, double Height)> baseSize,
        Func<string, double, double> measure)
    {
        if (state.Pages.Count == 0)
        {
            return state;
        }

        var last = options.Start + state.Pages.Count - 1;
        var height = options.FontSize * PdfExporter.LineSpacing;
        var pages = state.Pages.Select((page, i) =>
        {
            var text = Format(options.Format, options.Start + i, last);
            var width = measure(text, options.FontSize);
            var (w, h) = baseSize(page);
            var (dw, dh) = page.Rotation % 2 == 0 ? (w, h) : (h, w); // as displayed
            var x = options.Position switch
            {
                NumberPosition.BottomLeft or NumberPosition.TopLeft => options.Margin,
                NumberPosition.BottomCenter or NumberPosition.TopCenter => (dw - width) / 2,
                _ => dw - options.Margin - width,
            };
            var top = options.Position is NumberPosition.TopLeft or NumberPosition.TopCenter or NumberPosition.TopRight;
            var y = top ? options.Margin - (height / 2) : dh - options.Margin - (height / 2);
            var (bx, by) = DisplayedToBase(w, h, page.Rotation, x, y);
            var overlay = new TextOverlay(Guid.NewGuid(), TextKind.Flattened, bx, by, (4 - page.Rotation) % 4, text, options.FontSize, options.Color);
            return page with { Overlays = page.Overlays.Add(overlay) };
        });
        return state with { Pages = [.. pages] };
    }

    public static string Format(string format, int number, int last) =>
        format.Replace("{n}", number.ToString(CultureInfo.CurrentCulture), StringComparison.Ordinal)
            .Replace("{N}", last.ToString(CultureInfo.CurrentCulture), StringComparison.Ordinal);

    /// <summary>
    /// Base-frame point of a point on the page as displayed after the user's clockwise rotation by
    /// <paramref name="quarters"/> (base page <paramref name="width"/> × <paramref name="height"/>).
    /// </summary>
    public static (double X, double Y) DisplayedToBase(double width, double height, int quarters, double x, double y) =>
        (((quarters % 4) + 4) % 4) switch
        {
            0 => (x, y),
            1 => (y, height - x),
            2 => (width - x, height - y),
            _ => (width - y, x),
        };
}
