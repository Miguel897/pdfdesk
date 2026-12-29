using System.Text;

namespace PdfDesk.Core.Model;

/// <summary>One character as PDFium reports it. <see cref="Box"/> is in the base frame, or null for generated line breaks and spaces.</summary>
public readonly record struct PageChar(int CodePoint, PdfBox? Box);

/// <summary>
/// The text of a page with the position of every character, for selecting with the mouse. A caret is
/// a position between characters: 0 is before the first, <see cref="Length"/> after the last.
/// </summary>
public sealed class PageText
{
    private readonly IReadOnlyList<PageChar> _chars;
    private readonly PdfBox?[] _boxes; // in the text's own frame: reads left to right
    private readonly List<Line> _lines = [];

    public PageText(IReadOnlyList<PageChar> chars)
    {
        _chars = chars;
        Quarters = Direction(chars);
        _boxes = [.. chars.Select(c => c.Box is { } b ? QuarterFrame.ToFrame(b, Quarters) : (PdfBox?)null)];
        BuildLines();
    }

    private readonly record struct Line(int Start, int End, PdfBox Box);

    public int Length => _chars.Count;

    /// <summary>Direction most of the text runs in, in clockwise quarter turns.</summary>
    public int Quarters { get; }

    public bool HasText => _lines.Count > 0;

    /// <summary>True when the point is on (or very close to) text.</summary>
    public bool IsOverText(double x, double y)
    {
        var p = QuarterFrame.ToFrame(x, y, Quarters);
        return _lines.Any(l => p.X >= l.Box.X0 - 2 && p.X <= l.Box.X1 + 2 && p.Y >= l.Box.Y0 - 1 && p.Y <= l.Box.Y1 + 1);
    }

    /// <summary>The caret closest to a point.</summary>
    public int CaretAt(double x, double y)
    {
        if (_lines.Count == 0)
        {
            return 0;
        }

        var p = QuarterFrame.ToFrame(x, y, Quarters);

        // Vertical distance counts more, so that the space beside a short line still belongs to it.
        var line = _lines.MinBy(l => (Outside(p.Y, l.Box.Y0, l.Box.Y1) * 4) + Outside(p.X, l.Box.X0, l.Box.X1));
        for (var i = line.Start; i < line.End; i++)
        {
            if (_boxes[i] is { } b && p.X < (b.X0 + b.X1) / 2)
            {
                return i;
            }
        }

        return line.End;
    }

    /// <summary>The word around a point, as a caret range.</summary>
    public (int Start, int End) WordAt(double x, double y)
    {
        var index = CharAt(x, y);
        if (index < 0)
        {
            return (0, 0);
        }

        var (start, end) = (index, index + 1);
        if (IsWord(index))
        {
            while (start > 0 && IsWord(start - 1))
            {
                start--;
            }

            while (end < Length && IsWord(end))
            {
                end++;
            }
        }

        return (start, end);
    }

    /// <summary>The line around a point, as a caret range.</summary>
    public (int Start, int End) LineAt(double x, double y)
    {
        var index = CharAt(x, y);
        var line = _lines.FirstOrDefault(l => index >= l.Start && index < l.End);
        return (line.Start, line.End);
    }

    public string GetText(int start, int end)
    {
        var text = new StringBuilder();
        for (var i = Math.Max(0, start); i < Math.Min(Length, end); i++)
        {
            // U+FFFE marks a hyphen at the end of a line that joins with the next one.
            var c = _chars[i].CodePoint;
            if (c != 0 && c != 0xFFFE && Rune.IsValid(c))
            {
                text.Append(new Rune(c).ToString());
            }
        }

        return text.ToString();
    }

    /// <summary>Base-frame boxes covering a caret range, one per line.</summary>
    public IReadOnlyList<PdfBox> GetBoxes(int start, int end)
    {
        var result = new List<PdfBox>();
        foreach (var line in _lines)
        {
            PdfBox? box = null;
            for (var i = Math.Max(start, line.Start); i < Math.Min(end, line.End); i++)
            {
                if (_boxes[i] is { } b)
                {
                    box = box is { } u ? Union(u, b) : b;
                }
            }

            if (box is { Width: > 0 } found)
            {
                // The height of the whole line, so that marks do not jump between words.
                result.Add(QuarterFrame.FromFrame(new PdfBox(found.X0, line.Box.Y0, found.X1, line.Box.Y1), Quarters));
            }
        }

        return result;
    }

    private int CharAt(double x, double y)
    {
        var caret = CaretAt(x, y);
        var p = QuarterFrame.ToFrame(x, y, Quarters);
        return caret > 0 && _boxes[caret - 1] is { } before && p.X <= before.X1 ? caret - 1 : Math.Min(caret, Length - 1);
    }

    private bool IsWord(int index) =>
        _chars[index].CodePoint is var c && Rune.IsValid(c) && _boxes[index] is not null
        && (Rune.IsLetterOrDigit(new Rune(c)) || c is '_' or '\'' or '’' or '-' or 0xFFFE || Rune.GetUnicodeCategory(new Rune(c)) == System.Globalization.UnicodeCategory.NonSpacingMark);

    private void BuildLines()
    {
        var start = -1;
        PdfBox box = default;
        void Close(int end)
        {
            if (start >= 0)
            {
                _lines.Add(new Line(start, end, box));
            }

            start = -1;
        }

        for (var i = 0; i < Length; i++)
        {
            if (_chars[i].CodePoint is '\r' or '\n')
            {
                Close(i);
                continue;
            }

            if (_boxes[i] is not { } b)
            {
                continue;
            }

            if (start >= 0)
            {
                // Another line, or another column at the same height.
                var overlap = Math.Min(box.Y1, b.Y1) - Math.Max(box.Y0, b.Y0);
                if (overlap < 0.4 * Math.Min(box.Height, b.Height) || b.X0 > box.X1 + (3 * box.Height) || b.X1 < box.X0 - box.Height)
                {
                    Close(i);
                }
            }

            box = start < 0 ? b : Union(box, b);
            start = start < 0 ? i : start;
        }

        Close(Length);
    }

    private static int Direction(IReadOnlyList<PageChar> chars)
    {
        var votes = new int[4];
        for (var i = 1; i < chars.Count; i++)
        {
            if (chars[i - 1].Box is not { } a || chars[i].Box is not { } b)
            {
                continue;
            }

            var (dx, dy) = ((b.X0 + b.X1 - a.X0 - a.X1) / 2, (b.Y0 + b.Y1 - a.Y0 - a.Y1) / 2);
            if (Math.Max(Math.Abs(dx), Math.Abs(dy)) is > 0.1 and var step && step < 3 * Math.Max(a.Width + a.Height, 1))
            {
                votes[Math.Abs(dx) >= Math.Abs(dy) ? (dx > 0 ? 0 : 2) : (dy > 0 ? 1 : 3)]++;
            }
        }

        return Array.IndexOf(votes, votes.Max());
    }

    private static double Outside(double value, double min, double max) => value < min ? min - value : value > max ? value - max : 0;

    private static PdfBox Union(PdfBox a, PdfBox b) =>
        new(Math.Min(a.X0, b.X0), Math.Min(a.Y0, b.Y0), Math.Max(a.X1, b.X1), Math.Max(a.Y1, b.Y1));
}
