using System.Windows;
using System.Windows.Media;
using PdfDesk.Core.Model;

namespace PdfDesk.App.Views;

/// <summary>
/// Draws the marks of a page, the one being drawn, and the selected text, in base-frame points. A
/// single element per page: hundreds of marks cost no controls. Hit testing is done by <see cref="Markup.Hit"/>.
/// </summary>
public sealed class MarkupLayer : FrameworkElement
{
    public static readonly DependencyProperty MarkupsProperty = Register<IReadOnlyList<Markup>>(nameof(Markups));
    public static readonly DependencyProperty SelectedProperty = Register<Markup>(nameof(Selected));
    public static readonly DependencyProperty DraftProperty = Register<Markup>(nameof(Draft));
    public static readonly DependencyProperty SelectionProperty = Register<IReadOnlyList<PdfBox>>(nameof(Selection));

    private static readonly Brush SelectionBrush = Frozen(new SolidColorBrush(Color.FromArgb(0x66, 0x33, 0x99, 0xFF)));
    private static readonly Pen FramePen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x00, 0x67, 0xC0)), 0.75) { DashStyle = new DashStyle([3, 2], 0) });

    public MarkupLayer() => IsHitTestVisible = false;

    public IReadOnlyList<Markup>? Markups
    {
        get => (IReadOnlyList<Markup>?)GetValue(MarkupsProperty);
        set => SetValue(MarkupsProperty, value);
    }

    public Markup? Selected
    {
        get => (Markup?)GetValue(SelectedProperty);
        set => SetValue(SelectedProperty, value);
    }

    /// <summary>A mark being drawn, or the moved version of the mark with the same id.</summary>
    public Markup? Draft
    {
        get => (Markup?)GetValue(DraftProperty);
        set => SetValue(DraftProperty, value);
    }

    public IReadOnlyList<PdfBox>? Selection
    {
        get => (IReadOnlyList<PdfBox>?)GetValue(SelectionProperty);
        set => SetValue(SelectionProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        foreach (var markup in Markups ?? [])
        {
            if (markup.Id != Draft?.Id)
            {
                Draw(drawingContext, markup);
            }
        }

        if (Draft is { } draft)
        {
            Draw(drawingContext, draft);
        }

        foreach (var box in Selection ?? [])
        {
            drawingContext.DrawRectangle(SelectionBrush, null, ToRect(box));
        }

        if ((Draft?.Id == Selected?.Id ? Draft : Selected) is { } selected)
        {
            var frame = ToRect(selected.Bounds);
            frame.Inflate(3 + (selected.Thickness / 2), 3 + (selected.Thickness / 2));
            drawingContext.DrawRectangle(null, FramePen, frame);
        }
    }

    private static void Draw(DrawingContext context, Markup markup)
    {
        var color = (Color)ColorConverter.ConvertFromString(markup.Color);
        if (markup.Kind == MarkupKind.Highlight)
        {
            // The saved highlight is multiplied with the page; WPF cannot, so use a translucent color.
            var fill = Frozen(new SolidColorBrush(color) { Opacity = 0.45 });
            foreach (var box in markup.Boxes)
            {
                context.DrawRectangle(fill, null, ToRect(box));
            }

            return;
        }

        var brush = Frozen(new SolidColorBrush(color));
        if (markup.Kind == MarkupKind.Ink)
        {
            var geometry = new StreamGeometry();
            using (var g = geometry.Open())
            {
                foreach (var stroke in markup.Strokes.Where(s => s.Count > 0))
                {
                    g.BeginFigure(ToPoint(stroke[0]), isFilled: false, isClosed: false);
                    if (stroke.Count == 1)
                    {
                        g.LineTo(new Point(stroke[0].X + 0.01, stroke[0].Y), true, true);
                    }

                    foreach (var (c1, c2, end) in InkPath.Curve(stroke))
                    {
                        g.BezierTo(ToPoint(c1), ToPoint(c2), ToPoint(end), true, true);
                    }
                }
            }

            geometry.Freeze();
            context.DrawGeometry(null, RoundPen(brush, markup.Thickness), geometry);
            return;
        }

        foreach (var (points, thickness) in markup.Lines())
        {
            var geometry = new StreamGeometry();
            using (var g = geometry.Open())
            {
                g.BeginFigure(ToPoint(points[0]), isFilled: false, isClosed: false);
                g.PolyLineTo([.. points.Skip(1).Select(ToPoint)], true, true);
            }

            geometry.Freeze();
            context.DrawGeometry(null, RoundPen(brush, thickness), geometry);
        }
    }

    private static Pen RoundPen(Brush brush, double thickness) => Frozen(new Pen(brush, thickness)
    {
        StartLineCap = PenLineCap.Round,
        EndLineCap = PenLineCap.Round,
        LineJoin = PenLineJoin.Round,
    });

    private static Point ToPoint(MarkupPoint p) => new(p.X, p.Y);

    private static Rect ToRect(PdfBox b) => new(b.X0, b.Y0, b.Width, b.Height);

    private static T Frozen<T>(T value)
        where T : Freezable
    {
        value.Freeze();
        return value;
    }

    private static DependencyProperty Register<T>(string name) => DependencyProperty.Register(name, typeof(T), typeof(MarkupLayer),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
}
