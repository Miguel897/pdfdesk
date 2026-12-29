using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PdfDesk.App.ViewModels;
using PdfDesk.Core.Model;

namespace PdfDesk.App.Views;

/// <summary>Mouse handling for selecting text, drawing, and moving drawings.</summary>
public partial class MainWindow
{
    private enum PageDrag
    {
        None,
        SelectText,
        Draw,
        MoveMarkup,
    }

    private PageDrag _pageDrag;
    private FrameworkElement? _dragRoot;
    private Point _dragOrigin;
    private bool _dragMoved;
    private List<MarkupPoint> _drawn = [];
    private DispatcherTimer? _autoScroll;

    /// <summary>Starts a drag on a page, for every tool except the typing ones.</summary>
    private void BeginPageDrag(FrameworkElement root, PageViewModel page, MouseButtonEventArgs e)
    {
        var p = e.GetPosition(root);
        (_dragRoot, _dragOrigin, _dragMoved) = (root, p, false);
        ViewModel.SelectOverlay(null);
        Viewer.Focus();
        if (ViewModel.IsDrawingTool)
        {
            ViewModel.SelectMarkup(null, null);
            _drawn = [new(p.X, p.Y)];
            _pageDrag = PageDrag.Draw;
            UpdateDraft(page);
        }
        else if (ViewModel.Tool == ToolMode.None && page.MarkupAt(p.X, p.Y, HitTolerance(page)) is { IsTextMark: false } drawing)
        {
            ViewModel.SelectMarkup(page, drawing);
            _pageDrag = PageDrag.MoveMarkup;
        }
        else
        {
            _pageDrag = PageDrag.SelectText;
            if (e.ClickCount >= 2)
            {
                _dragMoved = true; // the release must not clear it
                if (e.ClickCount == 2)
                {
                    ViewModel.SelectWord(page, p.X, p.Y);
                }
                else
                {
                    ViewModel.SelectLine(page, p.X, p.Y);
                }
            }
            else if (Keyboard.Modifiers == ModifierKeys.Shift && ViewModel.HasTextSelection)
            {
                _dragMoved = true;
                ViewModel.ExtendSelection(page, p.X, p.Y);
            }
            else
            {
                ViewModel.BeginSelection(page, p.X, p.Y);
            }
        }

        root.CaptureMouse();
    }

    private void Page_MouseMove(object sender, MouseEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: PageViewModel page } root)
        {
            return;
        }

        var p = e.GetPosition(root);
        if (_pageDrag == PageDrag.None || !root.IsMouseCaptured)
        {
            root.Cursor = ViewModel.Tool switch
            {
                ToolMode.Pen => Cursors.Pen,
                ToolMode.Rectangle or ToolMode.Arrow => Cursors.Cross,
                ToolMode.Text or ToolMode.EditableText => Cursors.IBeam,
                ToolMode.None when page.MarkupAt(p.X, p.Y, HitTolerance(page)) is { IsTextMark: false } => Cursors.SizeAll,
                _ => page.Text?.IsOverText(p.X, p.Y) == true ? Cursors.IBeam : null,
            };
            return;
        }

        if (!_dragMoved && (p - _dragOrigin).Length * page.Scale < 3)
        {
            return;
        }

        _dragMoved = true;
        switch (_pageDrag)
        {
            case PageDrag.SelectText:
                ExtendToMouse();
                StartAutoScroll();
                break;
            case PageDrag.Draw:
                _drawn.Add(new(Math.Clamp(p.X, 0, page.BaseWidth), Math.Clamp(p.Y, 0, page.BaseHeight)));
                UpdateDraft(page);
                break;
            case PageDrag.MoveMarkup when page.SelectedMarkup is { } markup:
                page.Draft = markup.Translate(p.X - _dragOrigin.X, p.Y - _dragOrigin.Y);
                break;
        }
    }

    private void Page_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_pageDrag != PageDrag.None && sender is FrameworkElement { IsMouseCaptured: true } root)
        {
            e.Handled = true;
            FinishPageDrag(root, commit: true);
        }
    }

    /// <summary>The capture was taken away (e.g. a dialog or Alt+Tab): drop what was not finished.</summary>
    private void Page_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (_pageDrag != PageDrag.None && sender == _dragRoot)
        {
            FinishPageDrag(_dragRoot, commit: false);
        }
    }

    private void FinishPageDrag(FrameworkElement root, bool commit)
    {
        var drag = _pageDrag;
        _pageDrag = PageDrag.None; // before releasing the capture, which raises LostMouseCapture
        _autoScroll?.Stop();
        root.ReleaseMouseCapture();
        if (root.DataContext is not PageViewModel page)
        {
            return;
        }

        var draft = page.Draft;
        page.Draft = null;
        switch (drag)
        {
            case PageDrag.Draw when commit && ViewModel.CreateDrawing(_drawn, finished: true) is { } drawing:
                ViewModel.AddDrawing(page, drawing);
                break;
            case PageDrag.MoveMarkup when commit && draft is not null:
                ViewModel.CommitMarkup(page, draft);
                break;
            case PageDrag.SelectText when !_dragMoved:
                ViewModel.ClearSelection();
                var mark = page.MarkupAt(_dragOrigin.X, _dragOrigin.Y, HitTolerance(page));
                ViewModel.SelectMarkup(page, mark);
                break;
            case PageDrag.SelectText when ViewModel.HasTextSelection && ViewModel.Tool == ToolMode.Highlight:
                ViewModel.HighlightCommand.Execute(null);
                break;
            case PageDrag.SelectText when !ViewModel.HasTextSelection:
                ViewModel.ReportNoText(page);
                break;
        }
    }

    private void UpdateDraft(PageViewModel page) => page.Draft = ViewModel.CreateDrawing(_drawn, finished: false);

    /// <summary>About 5 pixels, in points.</summary>
    private static double HitTolerance(PageViewModel page) => 5 / page.Scale;

    /// <summary>Extends the selection to the text nearest the mouse, on whichever page it is over.</summary>
    private void ExtendToMouse()
    {
        var y = Math.Clamp(Mouse.GetPosition(Viewer).Y, 0, Viewer.ViewportHeight);
        var index = PageAt(Viewer.VerticalOffset + y);
        if (PageContainer(index) is { } container && FindDescendant(container, "PageRoot") is { DataContext: PageViewModel page } root)
        {
            var p = Mouse.GetPosition(root);
            ViewModel.ExtendSelection(page, p.X, p.Y);
        }
    }

    /// <summary>Scrolls while text is being selected and the mouse is above or below the viewer.</summary>
    private void StartAutoScroll()
    {
        if (_autoScroll is null)
        {
            _autoScroll = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(40) };
            _autoScroll.Tick += (_, _) =>
            {
                var y = Mouse.GetPosition(Viewer).Y;
                var beyond = y < 0 ? y : Math.Max(0, y - Viewer.ViewportHeight);
                if (beyond != 0)
                {
                    Viewer.ScrollToVerticalOffset(Viewer.VerticalOffset + Math.Clamp(beyond * 0.6, -80, 80));
                    ExtendToMouse();
                }
            };
        }

        _autoScroll.Start();
    }

    private static FrameworkElement? FindDescendant(DependencyObject parent, string name)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is FrameworkElement element && element.Name == name)
            {
                return element;
            }

            if (FindDescendant(child, name) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private void Annotation_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: AnnotationViewModel item })
        {
            ViewModel.GoToAnnotation(item);
        }
    }

    private void NoteBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Escape)
        {
            Viewer.Focus(); // writes the note
            e.Handled = true;
        }
    }
}
