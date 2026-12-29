using System.Collections.Immutable;

namespace PdfDesk.Core.Model;

public enum MarkupKind
{
    Highlight,
    Underline,
    StrikeOut,

    /// <summary>Freehand drawing.</summary>
    Ink,
    Rectangle,
    Arrow,
}

/// <summary>A point in the base frame (or in user space where stated).</summary>
public readonly record struct MarkupPoint(double X, double Y);

/// <summary>
/// A mark on a page, saved as a standard PDF annotation. Coordinates are base-frame points, y down
/// (see <see cref="TextOverlay"/>), so <see cref="PdfBox.Y0"/> is the top of a box here.
/// </summary>
public sealed record Markup(Guid Id, MarkupKind Kind, string Color, double Thickness)
{
    /// <summary>Text marks: one box per line of text. Rectangle: the rectangle.</summary>
    public ImmutableList<PdfBox> Boxes { get; init; } = [];

    /// <summary>Ink: one list of points per stroke. Arrow: tail and tip.</summary>
    public ImmutableList<ImmutableList<MarkupPoint>> Strokes { get; init; } = [];

    /// <summary>Direction of the marked text in clockwise quarter turns: tells where the underline goes.</summary>
    public int Quarters { get; init; }

    /// <summary>The marked text, shown in the list of annotations.</summary>
    public string Text { get; init; } = "";

    /// <summary>The user's comment.</summary>
    public string Note { get; init; } = "";

    public bool IsTextMark => Kind is MarkupKind.Highlight or MarkupKind.Underline or MarkupKind.StrikeOut;

    /// <summary>The box around the geometry, without the line thickness.</summary>
    public PdfBox Bounds
    {
        get
        {
            var points = Boxes.SelectMany(b => new[] { new MarkupPoint(b.X0, b.Y0), new MarkupPoint(b.X1, b.Y1) }).Concat(Strokes.SelectMany(s => s)).ToList();
            return points.Count == 0 ? default
                : new PdfBox(points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X), points.Max(p => p.Y));
        }
    }

    /// <summary>
    /// The straight lines to draw, as polylines, with their thickness: underlines and strike-outs along
    /// the text, an arrow's shaft and head, a rectangle's outline (closed). Empty for highlights and ink.
    /// </summary>
    public IEnumerable<(IReadOnlyList<MarkupPoint> Points, double Thickness)> Lines()
    {
        switch (Kind)
        {
            case MarkupKind.Underline or MarkupKind.StrikeOut:
                foreach (var box in Boxes)
                {
                    var f = QuarterFrame.ToFrame(box, Quarters);
                    var y = Kind == MarkupKind.Underline ? f.Y1 - (f.Height * 0.08) : f.Y0 + (f.Height * 0.56);
                    yield return ([QuarterFrame.FromFrame(f.X0, y, Quarters), QuarterFrame.FromFrame(f.X1, y, Quarters)], Math.Max(0.6, f.Height * 0.07));
                }

                break;
            case MarkupKind.Rectangle when Boxes.Count > 0:
                var r = Boxes[0];
                yield return ([new(r.X0, r.Y0), new(r.X1, r.Y0), new(r.X1, r.Y1), new(r.X0, r.Y1), new(r.X0, r.Y0)], Thickness);
                break;
            case MarkupKind.Arrow when Strokes is [[var tail, .., var tip], ..]:
                yield return ([tail, tip], Thickness);
                var angle = Math.Atan2(tip.Y - tail.Y, tip.X - tail.X);
                var length = Math.Min(6 + (Thickness * 3), Distance(tail, tip) * 0.6);
                MarkupPoint Barb(double turn) => new(tip.X - (length * Math.Cos(angle + turn)), tip.Y - (length * Math.Sin(angle + turn)));
                yield return ([Barb(0.45), tip, Barb(-0.45)], Thickness);
                break;
        }
    }

    public Markup Translate(double dx, double dy) => this with
    {
        Boxes = [.. Boxes.Select(b => new PdfBox(b.X0 + dx, b.Y0 + dy, b.X1 + dx, b.Y1 + dy))],
        Strokes = [.. Strokes.Select(s => s.Select(p => new MarkupPoint(p.X + dx, p.Y + dy)).ToImmutableList())],
    };

    /// <summary>True when a point is on the mark: inside a text mark, or near a line of a drawing.</summary>
    public bool Hit(double x, double y, double tolerance)
    {
        if (IsTextMark)
        {
            return Boxes.Any(b => x >= b.X0 && x <= b.X1 && y >= b.Y0 && y <= b.Y1);
        }

        var reach = tolerance + (Thickness / 2);
        var p = new MarkupPoint(x, y);
        return (Kind == MarkupKind.Ink ? Strokes : Lines().Select(l => l.Points)).Any(line =>
            line.Count == 1 ? Distance(line[0], p) <= reach : line.Zip(line.Skip(1)).Any(s => SegmentDistance(p, s.First, s.Second) <= reach));
    }

    private static double Distance(MarkupPoint a, MarkupPoint b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));

    private static double SegmentDistance(MarkupPoint p, MarkupPoint a, MarkupPoint b)
    {
        var (dx, dy) = (b.X - a.X, b.Y - a.Y);
        var squared = (dx * dx) + (dy * dy);
        var t = squared == 0 ? 0 : Math.Clamp((((p.X - a.X) * dx) + ((p.Y - a.Y) * dy)) / squared, 0, 1);
        return Distance(p, new MarkupPoint(a.X + (t * dx), a.Y + (t * dy)));
    }
}

/// <summary>Coordinates turned so that text running in a direction of n clockwise quarter turns runs left to right.</summary>
public static class QuarterFrame
{
    public static MarkupPoint ToFrame(double x, double y, int quarters) => (quarters & 3) switch
    {
        0 => new(x, y),
        1 => new(y, -x),
        2 => new(-x, -y),
        _ => new(-y, x),
    };

    public static MarkupPoint FromFrame(double x, double y, int quarters) => ToFrame(x, y, 4 - (quarters & 3));

    public static PdfBox ToFrame(PdfBox box, int quarters)
    {
        var (a, b) = (ToFrame(box.X0, box.Y0, quarters), ToFrame(box.X1, box.Y1, quarters));
        return PdfBox.Normalized(a.X, a.Y, b.X, b.Y);
    }

    public static PdfBox FromFrame(PdfBox box, int quarters) => ToFrame(box, 4 - (quarters & 3));
}

/// <summary>Freehand strokes: fewer points than the mouse sends, and a smooth curve through them.</summary>
public static class InkPath
{
    /// <summary>Drops points that are within <paramref name="tolerance"/> of the line between their neighbours (Ramer–Douglas–Peucker).</summary>
    public static ImmutableList<MarkupPoint> Simplify(IReadOnlyList<MarkupPoint> points, double tolerance)
    {
        if (points.Count < 3)
        {
            return [.. points];
        }

        var keep = new bool[points.Count];
        keep[0] = keep[^1] = true;
        var ranges = new Stack<(int First, int Last)>([(0, points.Count - 1)]);
        while (ranges.TryPop(out var range))
        {
            var (a, b) = (points[range.First], points[range.Last]);
            var (farthest, index) = (tolerance, -1);
            for (var i = range.First + 1; i < range.Last; i++)
            {
                var (dx, dy) = (b.X - a.X, b.Y - a.Y);
                var length = Math.Sqrt((dx * dx) + (dy * dy));
                var (px, py) = (points[i].X - a.X, points[i].Y - a.Y);
                var distance = length < 1e-9 ? Math.Sqrt((px * px) + (py * py)) : Math.Abs((dx * py) - (dy * px)) / length;
                if (distance > farthest)
                {
                    (farthest, index) = (distance, i);
                }
            }

            if (index > 0)
            {
                keep[index] = true;
                ranges.Push((range.First, index));
                ranges.Push((index, range.Last));
            }
        }

        return [.. points.Where((_, i) => keep[i])];
    }

    /// <summary>Bézier segments (two control points and the end) of a smooth curve from the first point through the others.</summary>
    public static IEnumerable<(MarkupPoint C1, MarkupPoint C2, MarkupPoint End)> Curve(IReadOnlyList<MarkupPoint> points)
    {
        for (var i = 0; i + 1 < points.Count; i++)
        {
            var (before, a, b, after) = (points[Math.Max(0, i - 1)], points[i], points[i + 1], points[Math.Min(points.Count - 1, i + 2)]);
            yield return (new(a.X + ((b.X - before.X) / 6), a.Y + ((b.Y - before.Y) / 6)),
                new(b.X - ((after.X - a.X) / 6), b.Y - ((after.Y - a.Y) / 6)), b);
        }
    }
}
