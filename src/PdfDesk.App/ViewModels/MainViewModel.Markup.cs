using System.Collections.ObjectModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PdfDesk.Core;
using PdfDesk.Core.Images;
using PdfDesk.Core.Localization;
using PdfDesk.Core.Model;

namespace PdfDesk.App.ViewModels;

/// <summary>A color button; <see cref="IsCurrent"/> draws a ring around it.</summary>
public sealed record ColorSwatch(string Value, string Name, bool IsCurrent);

/// <summary>A row of the annotations tab.</summary>
public sealed record AnnotationViewModel(PageViewModel Page, Markup Markup)
{
    public string Title => Markup.Kind switch
    {
        MarkupKind.Highlight => L.T("Highlighted text"),
        MarkupKind.Underline => L.T("Underlined text"),
        MarkupKind.StrikeOut => L.T("Struck-through text"),
        MarkupKind.Ink => L.T("Drawing"),
        MarkupKind.Rectangle => L.T("Rectangle"),
        _ => L.T("Arrow"),
    };

    public string Heading => L.T("{0} · page {1}", Title, Page.Number);

    public string Snippet => string.Join(' ', Markup.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public string Note => Markup.Note;

    public string Spoken => $"{Heading}. {Snippet} {Note}";
}

/// <summary>Selecting and copying text, marking it, drawing on pages, and the list of annotations.</summary>
public sealed partial class MainViewModel
{
    /// <summary>Strokes drawn within this time are one drawing (a signature is moved or deleted as a whole).</summary>
    private static readonly TimeSpan SameDrawing = TimeSpan.FromSeconds(1.5);

    private (PageViewModel Page, int Caret)? _anchor;
    private (PageViewModel Page, int Caret)? _focus;

    /// <summary>After a double or triple click: the word or line clicked, and how to find the one under the mouse.</summary>
    private (PageViewModel Page, int Start, int End, Func<PageText, double, double, (int Start, int End)> At)? _unit;
    private (Guid Id, DateTime At)? _lastInk;
    private PageViewModel? _markupPage;

    // ---------------------------------------------------------------- tools

    public bool IsHighlightTool
    {
        get => Tool == ToolMode.Highlight;
        set => Tool = value ? ToolMode.Highlight : ToolMode.None;
    }

    public bool IsPenTool
    {
        get => Tool == ToolMode.Pen;
        set => Tool = value ? ToolMode.Pen : ToolMode.None;
    }

    public bool IsRectangleTool
    {
        get => Tool == ToolMode.Rectangle;
        set => Tool = value ? ToolMode.Rectangle : ToolMode.None;
    }

    public bool IsArrowTool
    {
        get => Tool == ToolMode.Arrow;
        set => Tool = value ? ToolMode.Arrow : ToolMode.None;
    }

    private bool IsTypingTool => Tool is ToolMode.Text or ToolMode.EditableText;

    public bool IsDrawingTool => Tool is ToolMode.Pen or ToolMode.Rectangle or ToolMode.Arrow;

    /// <summary>Only one of the three floating bars is shown: text box, selected text, or marks.</summary>
    public bool ShowSelectionBar => HasTextSelection && !ShowTextStyle && !ShowMarkupBar;

    public bool ShowMarkupBar => (IsDrawingTool || Tool == ToolMode.Highlight || HasSelectedMarkup) && !ShowTextStyle;

    // ---------------------------------------------------------------- text selection

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSelectionBar))]
    public partial bool HasTextSelection { get; private set; }

    public void BeginSelection(PageViewModel page, double x, double y)
    {
        ClearSelection();
        if (page.Text is { HasText: true } text)
        {
            _anchor = _focus = (page, text.CaretAt(x, y));
        }
    }

    public void ExtendSelection(PageViewModel page, double x, double y)
    {
        if (_anchor is null || page.Text is not { HasText: true } text)
        {
            return;
        }

        if (_unit is { } unit)
        {
            // Whole words or lines, always including the first one.
            var (start, end) = unit.At(text, x, y);
            var (from, to) = (Pages.IndexOf(unit.Page), Pages.IndexOf(page));
            if (to < from || (to == from && start < unit.Start))
            {
                SetSelection((unit.Page, unit.End), (page, start));
            }
            else
            {
                SetSelection((unit.Page, unit.Start), (page, to == from ? Math.Max(end, unit.End) : end));
            }
        }
        else
        {
            SetSelection(_anchor.Value, (page, text.CaretAt(x, y)));
        }
    }

    public void SelectWord(PageViewModel page, double x, double y) => SelectUnit(page, x, y, (t, px, py) => t.WordAt(px, py));

    public void SelectLine(PageViewModel page, double x, double y) => SelectUnit(page, x, y, (t, px, py) => t.LineAt(px, py));

    private void SelectUnit(PageViewModel page, double x, double y, Func<PageText, double, double, (int Start, int End)> at)
    {
        if (page.Text is { HasText: true } text)
        {
            var (start, end) = at(text, x, y);
            _unit = (page, start, end, at);
            SetSelection((page, start), (page, end));
        }
    }

    [RelayCommand]
    private async Task SelectAllTextAsync()
    {
        var pages = Pages.ToList();
        await Task.WhenAll(pages.Select(p => p.EnsureTextAsync()));
        if (!pages.SequenceEqual(Pages) || pages.FirstOrDefault(p => p.Text is { HasText: true }) is not { } first)
        {
            Status = L.T("No text in this document");
            return;
        }

        _unit = null;
        var last = pages.Last(p => p.Text is { HasText: true });
        SetSelection((first, 0), (last, last.Text!.Length));
    }

    /// <summary>Explains why dragging over a scanned page selects nothing.</summary>
    public void ReportNoText(PageViewModel page)
    {
        if (page.Text is { HasText: false })
        {
            Status = L.T("This page has no text to select: it is probably a scan");
        }
    }

    public void ClearSelection()
    {
        _unit = null;
        _anchor = _focus = null;
        foreach (var page in Pages)
        {
            page.SelectionBoxes = [];
        }

        HasTextSelection = false;
    }

    private void SetSelection((PageViewModel Page, int Caret) anchor, (PageViewModel Page, int Caret) focus)
    {
        (_anchor, _focus) = (anchor, focus);
        var ranges = SelectedRanges().ToDictionary(r => r.Page, r => (r.Start, r.End));
        foreach (var page in Pages)
        {
            page.SelectionBoxes = ranges.TryGetValue(page, out var r) ? page.Text!.GetBoxes(r.Start, r.End) : [];
        }

        HasTextSelection = Pages.Any(p => p.SelectionBoxes.Count > 0);
        if (HasTextSelection)
        {
            SelectMarkup(null, null);
        }
    }

    /// <summary>The selected caret range of each page, in document order.</summary>
    private IEnumerable<(PageViewModel Page, int Start, int End)> SelectedRanges()
    {
        if (_anchor is not { } a || _focus is not { } f)
        {
            yield break;
        }

        var (first, last) = (Pages.IndexOf(a.Page), Pages.IndexOf(f.Page));
        if (first < 0 || last < 0)
        {
            yield break;
        }

        var (start, end) = (a.Caret, f.Caret);
        if (first > last || (first == last && start > end))
        {
            (first, last, start, end) = (last, first, end, start);
        }

        for (var i = first; i <= last; i++)
        {
            if (Pages[i].Text is { HasText: true } text)
            {
                yield return (Pages[i], i == first ? start : 0, i == last ? end : text.Length);
            }
        }
    }

    [RelayCommand]
    private void CopyText()
    {
        if (HasTextSelection)
        {
            Copy(string.Join(Environment.NewLine, SelectedRanges().Select(r => r.Page.Text!.GetText(r.Start, r.End))));
        }
        else if (SelectedMarkup is { Text.Length: > 0 } markup)
        {
            Copy(markup.Text);
        }
    }

    private void Copy(string text)
    {
        try
        {
            Clipboard.SetDataObject(text, copy: true);
            Status = L.T("Text copied");
        }
        catch (ExternalException ex) // another program is holding the clipboard
        {
            Log.Error("Copying failed", ex);
            Status = L.T("The clipboard is in use by another program. Try again.");
        }
    }

    // ---------------------------------------------------------------- marks on text

    [RelayCommand]
    private void Highlight(string? color)
    {
        if (color is not null)
        {
            App.Settings.HighlightColor = color;
        }

        MarkSelection(MarkupKind.Highlight, App.Settings.HighlightColor);
    }

    [RelayCommand]
    private void Underline() => MarkSelection(MarkupKind.Underline, App.Settings.UnderlineColor);

    [RelayCommand]
    private void StrikeOut() => MarkSelection(MarkupKind.StrikeOut, App.Settings.UnderlineColor);

    /// <summary>Turns the selected text into one mark per page, in one undo step.</summary>
    private void MarkSelection(MarkupKind kind, string color)
    {
        var marks = SelectedRanges()
            .Select(r => (PageId: r.Page.Id, Markup: new Markup(Guid.NewGuid(), kind, color, 0)
            {
                Boxes = [.. r.Page.Text!.GetBoxes(r.Start, r.End)],
                Quarters = r.Page.Text.Quarters,
                Text = r.Page.Text.GetText(r.Start, r.End).Trim(),
            }))
            .Where(m => m.Markup.Boxes.Count > 0).ToList();
        ClearSelection();
        _document.Apply(s => PageOperations.AddMarkups(s, marks));
    }

    /// <summary>Highlights every search result.</summary>
    [RelayCommand]
    private void HighlightMatches()
    {
        var marks = Pages.SelectMany(p => p.Highlights.GroupBy(h => h.Match).Select(g => (PageId: p.Id,
            Markup: new Markup(Guid.NewGuid(), MarkupKind.Highlight, App.Settings.HighlightColor, 0)
            {
                Boxes = [.. g.Select(h => new PdfBox(h.X, h.Y, h.X + h.Width, h.Y + h.Height))],
                Text = SearchText.Trim(),
            }))).ToList();
        if (marks.Count > 0)
        {
            _document.Apply(s => PageOperations.AddMarkups(s, marks));
            Status = L.N(marks.Count, "Highlighted {0} result — Ctrl+Z to undo", "Highlighted {0} results — Ctrl+Z to undo");
        }
    }

    // ---------------------------------------------------------------- drawing

    /// <summary>The drawing in progress from the points of the mouse; null when it is too small to keep.</summary>
    public Markup? CreateDrawing(IReadOnlyList<MarkupPoint> points, bool finished)
    {
        var (first, last) = (points[0], points[^1]);
        var markup = new Markup(Guid.NewGuid(), Tool switch
        {
            ToolMode.Pen => MarkupKind.Ink,
            ToolMode.Rectangle => MarkupKind.Rectangle,
            _ => MarkupKind.Arrow,
        }, App.Settings.PenColor, App.Settings.PenWidth);
        if (Tool == ToolMode.Pen)
        {
            return markup with { Strokes = [finished ? InkPath.Simplify(points, 0.25) : [.. points]] };
        }

        if (Math.Abs(first.X - last.X) + Math.Abs(first.Y - last.Y) < 4)
        {
            return null;
        }

        return Tool == ToolMode.Rectangle
            ? markup with { Boxes = [PdfBox.Normalized(first.X, first.Y, last.X, last.Y)] }
            : markup with { Strokes = [[first, last]] };
    }

    public void AddDrawing(PageViewModel page, Markup drawing)
    {
        if (drawing.Kind == MarkupKind.Ink && _lastInk is { } last && DateTime.UtcNow - last.At < SameDrawing
            && page.Markups.FirstOrDefault(m => m.Id == last.Id) is { } previous
            && previous.Color == drawing.Color && previous.Thickness == drawing.Thickness)
        {
            drawing = previous with { Strokes = previous.Strokes.AddRange(drawing.Strokes) };
            _document.Apply(s => PageOperations.UpdateMarkup(s, page.Id, drawing));
        }
        else
        {
            _document.Apply(s => PageOperations.AddMarkups(s, [(page.Id, drawing)]));
        }

        _lastInk = drawing.Kind == MarkupKind.Ink ? (drawing.Id, DateTime.UtcNow) : null;
    }

    // ---------------------------------------------------------------- the selected mark

    public Markup? SelectedMarkup => _markupPage?.SelectedMarkup;

    public bool HasSelectedMarkup => SelectedMarkup is not null;

    public void SelectMarkup(PageViewModel? page, Markup? markup)
    {
        if (_markupPage == page && SelectedMarkup?.Id == markup?.Id)
        {
            return;
        }

        if (_markupPage is not null)
        {
            _markupPage.SelectedMarkup = null;
        }

        _markupPage = markup is null ? null : page;
        if (_markupPage is not null)
        {
            _markupPage.SelectedMarkup = markup;
            ClearSelection();
            SelectOverlay(null);
            SelectImage(null);
        }

        NotifyMarkup();
    }

    public void CommitMarkup(PageViewModel page, Markup markup) => _document.Apply(s => PageOperations.UpdateMarkup(s, page.Id, markup));

    [RelayCommand]
    private void DeleteMarkup()
    {
        if (_markupPage is { } page && SelectedMarkup is { } markup)
        {
            SelectMarkup(null, null);
            _document.Apply(s => PageOperations.RemoveMarkup(s, page.Id, markup.Id));
        }
    }

    /// <summary>The comment on the selected mark; written when the text box loses focus.</summary>
    public string SelectedNote
    {
        get => SelectedMarkup?.Note ?? "";
        set
        {
            if (_markupPage is { } page && SelectedMarkup is { } markup && markup.Note != value.Trim())
            {
                CommitMarkup(page, markup with { Note = value.Trim() });
            }
        }
    }

    public bool HasSelectedMarkupText => SelectedMarkup is { Text.Length: > 0 };

    /// <summary>Line width applies to drawings, not to marks on text.</summary>
    public bool ShowMarkupWidth => SelectedMarkup is { } m ? !m.IsTextMark : IsDrawingTool;

    public IReadOnlyList<double> MarkupWidths { get; } = [0.5, 1, 1.5, 2, 3, 4, 6, 8, 12];

    public double CurrentMarkupWidth
    {
        get => SelectedMarkup is { IsTextMark: false } m ? m.Thickness : App.Settings.PenWidth;
        set
        {
            App.Settings.PenWidth = value;
            if (_markupPage is { } page && SelectedMarkup is { IsTextMark: false } markup && markup.Thickness != value)
            {
                CommitMarkup(page, markup with { Thickness = value });
            }

            OnPropertyChanged();
        }
    }

    /// <summary>Highlight colors for the bar shown with a text selection.</summary>
    public IReadOnlyList<ColorSwatch> HighlightSwatches => Swatches(highlight: true, App.Settings.HighlightColor);

    /// <summary>Colors for the selected mark or the active tool.</summary>
    public IReadOnlyList<ColorSwatch> MarkupSwatches =>
        SelectedMarkup is { } m ? Swatches(m.Kind == MarkupKind.Highlight, m.Color)
        : Tool == ToolMode.Highlight ? HighlightSwatches
        : Swatches(highlight: false, App.Settings.PenColor);

    [RelayCommand]
    private void SetMarkupColor(string color)
    {
        if (_markupPage is { } page && SelectedMarkup is { } markup)
        {
            CommitMarkup(page, markup with { Color = color });
        }

        switch (SelectedMarkup?.Kind ?? (Tool == ToolMode.Highlight ? MarkupKind.Highlight : MarkupKind.Ink))
        {
            case MarkupKind.Highlight:
                App.Settings.HighlightColor = color;
                break;
            case MarkupKind.Underline or MarkupKind.StrikeOut:
                App.Settings.UnderlineColor = color;
                break;
            default:
                App.Settings.PenColor = color;
                break;
        }

        NotifyMarkup();
    }

    private static IReadOnlyList<ColorSwatch> Swatches(bool highlight, string current)
    {
        (string Value, string Name)[] colors = highlight
            ? [("#FFE14D", L.T("Yellow")), ("#9BE58B", L.T("Green")), ("#8CCBFF", L.T("Blue")), ("#FFA3CF", L.T("Pink"))]
            : [("#000000", L.T("Black")), ("#0033CC", L.T("Blue")), ("#CC0000", L.T("Red")), ("#1E8E3E", L.T("Green"))];
        return [.. colors.Select(c => new ColorSwatch(c.Value, c.Name, string.Equals(c.Value, current, StringComparison.OrdinalIgnoreCase)))];
    }

    private void NotifyMarkup()
    {
        OnPropertyChanged(nameof(SelectedMarkup));
        OnPropertyChanged(nameof(HasSelectedMarkup));
        OnPropertyChanged(nameof(HasSelectedMarkupText));
        OnPropertyChanged(nameof(SelectedNote));
        OnPropertyChanged(nameof(ShowMarkupBar));
        OnPropertyChanged(nameof(ShowSelectionBar));
        OnPropertyChanged(nameof(ShowMarkupWidth));
        OnPropertyChanged(nameof(CurrentMarkupWidth));
        OnPropertyChanged(nameof(MarkupSwatches));
        OnPropertyChanged(nameof(HighlightSwatches));
    }

    // ---------------------------------------------------------------- list of annotations

    public ObservableCollection<AnnotationViewModel> Annotations { get; } = [];

    public bool HasAnnotations => Annotations.Count > 0;

    /// <summary>Called after every change of the document state.</summary>
    private void RefreshMarkup()
    {
        if (_markupPage is { } page && (page.SelectedMarkup is null || !Pages.Contains(page)))
        {
            page.SelectedMarkup = null;
            _markupPage = null;
        }

        var items = Pages.SelectMany(p => p.Markups
            .OrderBy(m => Math.Round(m.Bounds.Y0 / 5)).ThenBy(m => m.Bounds.X0)
            .Select(m => new AnnotationViewModel(p, m))).ToList();
        Annotations.Clear();
        items.ForEach(Annotations.Add);
        OnPropertyChanged(nameof(HasAnnotations));
        NotifyMarkup();
    }

    public void GoToAnnotation(AnnotationViewModel item)
    {
        var index = Pages.IndexOf(item.Page);
        if (index >= 0)
        {
            CurrentPageIndex = index;
            UpdateCurrentFlags();
            Tool = ToolMode.None;
            SelectMarkup(item.Page, item.Markup);
            ScrollToPointRequested?.Invoke(this, (index, item.Markup.Bounds.X0, item.Markup.Bounds.Y0));
        }
    }

    /// <summary>Copies the marked texts and notes of the whole document, e.g. as study notes.</summary>
    [RelayCommand]
    private void CopyAnnotations()
    {
        var text = new StringBuilder();
        foreach (var item in Annotations.Where(a => a.Snippet.Length > 0 || a.Note.Length > 0))
        {
            text.Append(L.T("Page {0}", item.Page.Number)).Append(": ").AppendLine(item.Snippet.Length > 0 ? item.Snippet : item.Title);
            if (item.Note.Length > 0)
            {
                text.Append("    ").AppendLine(item.Note);
            }
        }

        if (text.Length > 0)
        {
            Copy(text.ToString());
        }
    }

    // ---------------------------------------------------------------- pasting

    /// <summary>Places an image from the clipboard (a screenshot, a copied signature) on the current page.</summary>
    [RelayCommand]
    private void Paste()
    {
        if (Pages.ElementAtOrDefault(CurrentPageIndex) is not { } page)
        {
            return;
        }

        try
        {
            if (!Clipboard.ContainsImage() || Clipboard.GetImage() is not { } bitmap)
            {
                return;
            }

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = new MemoryStream();
            encoder.Save(stream);
            PlaceImage(page, ImageFile.FromBytes("clipboard.png", stream.ToArray()));
        }
        catch (Exception ex) when (ex is ExternalException or NotSupportedException or InvalidOperationException)
        {
            Log.Error("Pasting failed", ex);
            _dialogs.ShowError(L.T("The image could not be pasted: {0}", ex.Message));
        }
    }
}
