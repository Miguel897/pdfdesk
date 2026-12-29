using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PdfDesk.App.Services;
using PdfDesk.Core;
using PdfDesk.Core.Images;
using PdfDesk.Core.Localization;
using PdfDesk.Core.Model;
using PdfDesk.Core.Pdfium;
using PdfDesk.Core.Saving;

namespace PdfDesk.App.ViewModels;

/// <summary>Search, bookmarks and links, images on pages, blank pages, page numbers, export as images, document properties.</summary>
public sealed partial class MainViewModel
{
    /// <summary>Resolution of "Export pages as images".</summary>
    public const double ExportDpi = 150;

    private const double DefaultImageWidth = 150;

    private readonly List<(int Page, PdfBox Box)> _matches = [];
    private CancellationTokenSource? _search;

    /// <summary>Asks the view to scroll so that a base-frame point of a page is in view.</summary>
    public event EventHandler<(int Page, double X, double Y)>? ScrollToPointRequested;

    public ObservableCollection<BookmarkViewModel> Bookmarks { get; } = [];

    public bool HasBookmarks => Bookmarks.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedImage))]
    public partial ImageOverlayViewModel? SelectedImage { get; set; }

    public bool HasSelectedImage => SelectedImage is not null;

    public bool FlattenForms
    {
        get => _document.State.FlattenForms;
        set
        {
            Apply(s => PageOperations.SetFlattenForms(s, value));
            Status = value
                ? L.T("Form fields and comments will be turned into plain page content when saving")
                : L.T("Form fields stay fillable when saving");
        }
    }

    // ---------------------------------------------------------------- search

    [ObservableProperty]
    public partial bool IsSearchOpen { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    public partial bool SearchMatchCase { get; set; }

    [ObservableProperty]
    public partial string SearchStatus { get; set; } = "";

    public int CurrentMatch { get; private set; } = -1;

    partial void OnSearchTextChanged(string value) => _ = RunSearchAsync();

    partial void OnSearchMatchCaseChanged(bool value) => _ = RunSearchAsync();

    [RelayCommand]
    private void OpenSearch()
    {
        if (HasDocument)
        {
            IsSearchOpen = true;
        }
    }

    [RelayCommand]
    private void CloseSearch()
    {
        IsSearchOpen = false;
        _search?.Cancel();
        _matches.Clear();
        CurrentMatch = -1;
        SearchStatus = "";
        foreach (var page in Pages)
        {
            page.Highlights.Clear();
        }
    }

    [RelayCommand]
    private void NextMatch() => GoToMatch(CurrentMatch + 1);

    [RelayCommand]
    private void PreviousMatch() => GoToMatch(CurrentMatch - 1);

    /// <summary>Searches every page in document order; matches appear as they are found.</summary>
    private async Task RunSearchAsync()
    {
        _search?.Cancel();
        var cancel = new CancellationTokenSource();
        _search = cancel;
        _matches.Clear();
        CurrentMatch = -1;
        foreach (var page in Pages)
        {
            page.Highlights.Clear();
        }

        var query = SearchText.Trim();
        if (!IsSearchOpen || query.Length == 0 || !HasDocument)
        {
            SearchStatus = "";
            return;
        }

        SearchStatus = L.T("Searching…");
        try
        {
            await Task.Delay(250, cancel.Token); // wait for the user to stop typing
            var pages = Pages.ToList();
            for (var i = 0; i < pages.Count; i++)
            {
                var page = pages[i];
                var hits = await page.Source.Pdfium.SearchAsync(page.Item.PageIndex, query, SearchMatchCase, wholeWord: false, cancel.Token);
                if (cancel.IsCancellationRequested)
                {
                    return;
                }

                var geometry = page.Source.Geometry[page.Item.PageIndex];
                foreach (var hit in hits)
                {
                    var match = _matches.Count;
                    var boxes = hit.Select(r => PageViewModel.ToBase(geometry, r)).ToList();
                    _matches.Add((i, boxes[0]));
                    foreach (var box in boxes)
                    {
                        page.Highlights.Add(new HighlightViewModel(box.X0, box.Y0, box.Width, box.Height, match));
                    }
                }

                if (CurrentMatch < 0 && _matches.Count > 0)
                {
                    GoToMatch(FirstMatchFrom(CurrentPageIndex));
                }

                SearchStatus = CurrentMatch < 0 ? L.T("Searching…") : MatchText();
            }

            SearchStatus = _matches.Count == 0 ? (DocumentHasText() ? L.T("No results") : L.T("No text in this document")) : MatchText();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Log.Error("Search failed", ex);
            SearchStatus = L.T("Search failed");
        }
    }

    private int FirstMatchFrom(int pageIndex)
    {
        var index = _matches.FindIndex(m => m.Page >= pageIndex);
        return index < 0 ? 0 : index;
    }

    private string MatchText() => L.T("{0} of {1}", CurrentMatch + 1, _matches.Count);

    private bool DocumentHasText() => Pages.Any(p => p.Source.Kind == SourceKind.Pdf);

    private void GoToMatch(int index)
    {
        if (_matches.Count == 0)
        {
            return;
        }

        CurrentMatch = ((index % _matches.Count) + _matches.Count) % _matches.Count;
        foreach (var page in Pages)
        {
            foreach (var highlight in page.Highlights)
            {
                highlight.IsCurrent = highlight.Match == CurrentMatch;
            }
        }

        var (pageIndex, box) = _matches[CurrentMatch];
        CurrentPageIndex = pageIndex;
        UpdateCurrentFlags();
        ScrollToPointRequested?.Invoke(this, (pageIndex, box.X0, box.Y0));
        SearchStatus = MatchText();
    }

    // ---------------------------------------------------------------- bookmarks and links

    private void RebuildBookmarks()
    {
        var state = _document.State;
        var position = new Dictionary<(int Source, int Page), int>();
        for (var i = state.Pages.Count - 1; i >= 0; i--)
        {
            position[(state.Pages[i].SourceId, state.Pages[i].PageIndex)] = i + 1;
        }

        var sources = state.Pages.Select(p => p.SourceId).Distinct().Select(_document.GetSource)
            .Where(s => s.Outline.Count > 0).ToList();

        BookmarkViewModel Map(SourceFile source, PdfBookmark b) =>
            new(b.Title.Length > 0 ? b.Title : L.T("(untitled)"),
                b.PageIndex >= 0 && position.TryGetValue((source.Id, b.PageIndex), out var n) ? n : null,
                [.. b.Children.Select(c => Map(source, c))]);

        Bookmarks.Clear();
        foreach (var source in sources)
        {
            var items = source.Outline.Select(b => Map(source, b)).ToList();
            if (sources.Count == 1)
            {
                items.ForEach(Bookmarks.Add);
            }
            else
            {
                var first = state.Pages.Select((p, i) => (p, i)).First(x => x.p.SourceId == source.Id).i + 1;
                Bookmarks.Add(new BookmarkViewModel(source.FileName, first, items));
            }
        }

        OnPropertyChanged(nameof(HasBookmarks));
    }

    public void GoToBookmark(BookmarkViewModel bookmark)
    {
        if (bookmark.PageNumber is { } number)
        {
            ScrollToPage(number - 1);
        }
    }

    /// <summary>Follows a link: a page of the same file, or a web address after asking.</summary>
    public void FollowLink(PageViewModel page, LinkViewModel link)
    {
        if (link.TargetPageIndex is { } target)
        {
            var index = Pages.Select((p, i) => (p, i))
                .FirstOrDefault(x => x.p.Source == page.Source && x.p.Item.PageIndex == target, (null!, -1)).Item2;
            if (index < 0)
            {
                Status = L.T("That page is not in this document");
                return;
            }

            ScrollToPage(index);
        }
        else if (link.Uri is { } uri)
        {
            if (!Uri.TryCreate(uri, UriKind.Absolute, out var parsed) || parsed.Scheme is not ("http" or "https" or "mailto"))
            {
                _dialogs.ShowInfo(L.T("PdfDesk only opens web and e-mail links.\n\n{0}", uri));
                return;
            }

            if (_dialogs.Confirm(L.T("Open this link?\n\n{0}", parsed.AbsoluteUri)))
            {
                Process.Start(new ProcessStartInfo(parsed.AbsoluteUri) { UseShellExecute = true });
            }
        }
    }

    // ---------------------------------------------------------------- images on pages

    [RelayCommand]
    private async Task AddImageAsync()
    {
        if (!HasDocument || Pages.ElementAtOrDefault(CurrentPageIndex) is not { } page
            || _dialogs.AskImagePath(App.Settings.LastImageFolder ?? App.Settings.LastFolder) is not { } path)
        {
            return;
        }

        ImageFile image;
        try
        {
            image = await Task.Run(() => ImageFile.Load(path));
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or UnauthorizedAccessException)
        {
            _dialogs.ShowError(ex.Message);
            return;
        }

        App.Settings.LastImageFolder = Path.GetDirectoryName(path);
        PlaceImage(page, image);
    }

    private void PlaceImage(PageViewModel page, ImageFile image)
    {
        FlushEdits?.Invoke();

        // Upright on screen, centred on the page as displayed, at most 150 pt wide (or its natural size).
        var (natural, naturalHeight) = image.PageSize();
        var width = Math.Min(DefaultImageWidth, natural);
        var height = width * naturalHeight / natural;
        var rotation = (4 - page.Item.Rotation) % 4;
        var (dw, dh) = (page.RotatedWidth, page.RotatedHeight);
        var (x, y) = PageNumbering.DisplayedToBase(page.BaseWidth, page.BaseHeight, page.Item.Rotation, (dw - width) / 2, (dh - height) / 2);
        var model = new ImageOverlay(Guid.NewGuid(), x, y, width, height, rotation, image);
        _document.Apply(s => PageOperations.AddImage(s, page.Id, model));
        SelectImage(page.Images.FirstOrDefault(i => i.Id == model.Id));
        Status = L.T("Drag the image to move it, or its corner to resize it. Del removes it.");
    }

    public void SelectImage(ImageOverlayViewModel? image)
    {
        if (SelectedImage is { } previous && previous != image)
        {
            previous.IsSelected = false;
        }

        if (image is not null)
        {
            image.IsSelected = true;
            SelectOverlay(null);
            SelectMarkup(null, null);
            ClearSelection();
        }

        SelectedImage = image;
    }

    public void CommitImage(ImageOverlayViewModel image) =>
        _document.Apply(s => PageOperations.UpdateImage(s, image.Page.Id, image.ToModel()));

    [RelayCommand]
    private void DeleteImage()
    {
        if (SelectedImage is { } image)
        {
            SelectImage(null);
            _document.Apply(s => PageOperations.RemoveImage(s, image.Page.Id, image.Id));
        }
    }

    // ---------------------------------------------------------------- pages: blank, numbers, export as images

    [RelayCommand]
    private async Task InsertBlankPageAsync()
    {
        if (Pages.ElementAtOrDefault(CurrentPageIndex) is not { } current)
        {
            return;
        }

        FlushEdits?.Invoke();
        var at = SelectedIndices().DefaultIfEmpty(CurrentPageIndex).Max() + 1;
        var blank = await _document.AddBlankPageAsync(current.RotatedWidth, current.RotatedHeight);
        _document.Apply(s => PageOperations.Insert(s, at, [blank]));
        ScrollToPage(at);
        Status = L.T("Inserted a blank page");
    }

    [RelayCommand]
    private void AddPageNumbers()
    {
        if (!HasDocument || _dialogs.AskPageNumbers(App.Settings.DefaultFontSize, App.Settings.DefaultColor) is not { } options)
        {
            return;
        }

        Apply(s => PageNumbering.Apply(s, options,
            item => _document.GetSource(item.SourceId).Pdfium.PageSizes[item.PageIndex],
            PdfExporter.MeasureText));
        Status = L.N(Pages.Count, "Added page numbers to {0} page — they are normal text boxes; Ctrl+Z to undo", "Added page numbers to {0} pages — they are normal text boxes; Ctrl+Z to undo");
    }

    [RelayCommand]
    private async Task ExportImagesAsync()
    {
        var targets = Targets();
        if (targets.Count == 0)
        {
            return;
        }

        FlushEdits?.Invoke();
        var numbers = Pages.Select((p, i) => (p, i)).Where(x => targets.Contains(x.p.Id)).Select(x => x.i + 1).ToList();
        var suggested = numbers.Count == 1 ? L.T("{0}_page{1}", OutputBaseName(), numbers[0]) + ".png" : $"{OutputBaseName()}.png";
        if (_dialogs.AskImageSavePath(OutputFolder(), suggested) is not { } target)
        {
            return;
        }

        var jpeg = Path.GetExtension(target).ToLowerInvariant() is ".jpg" or ".jpeg";
        var files = numbers.Count == 1
            ? [target]
            : numbers.Select(n => Path.Combine(Path.GetDirectoryName(target)!, L.T("{0}_page{1}", Path.GetFileNameWithoutExtension(target), n) + Path.GetExtension(target))).ToList();
        var existing = numbers.Count > 1 ? files.Count(File.Exists) : 0;
        if (existing > 0 && !_dialogs.Confirm(L.T("{0} of the {1} image files already exist. Replace them?", existing, files.Count)))
        {
            return;
        }

        var sources = _document.Sources.ToList();
        var state = PageOperations.Keep(_document.State, targets);
        IsBusy = true;
        try
        {
            await Task.Run(async () =>
            {
                using var built = await PdfiumDocument.OpenAsync(PdfExporter.Build(sources, state));
                for (var i = 0; i < built.PageCount; i++)
                {
                    var bitmap = await built.RenderAsync(i, 0, ExportDpi / 72);
                    var source = BitmapSource.Create(bitmap.Width, bitmap.Height, ExportDpi, ExportDpi, PixelFormats.Bgr32, null, bitmap.Pixels, bitmap.Stride);
                    BitmapEncoder encoder = jpeg ? new JpegBitmapEncoder { QualityLevel = 90 } : new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(source));
                    var temp = files[i] + ".pdfdesk-tmp";
                    using (var stream = File.Create(temp))
                    {
                        encoder.Save(stream);
                    }

                    File.Move(temp, files[i], overwrite: true);
                }
            });
            Status = numbers.Count == 1 ? L.T("Saved {0}", Path.GetFileName(target)) : L.T("Saved {0} images to {1}", files.Count, Path.GetFileName(Path.GetDirectoryName(target)));
        }
        catch (Exception ex) when (ex is PdfSaveException or IOException or UnauthorizedAccessException)
        {
            Log.Error("Export as images failed", ex);
            _dialogs.ShowError(L.T("The images could not be saved: {0}", ex.Message));
        }
        finally
        {
            IsBusy = false;
        }
    }

    // ---------------------------------------------------------------- printing

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanPrint))]
    public partial bool IsPrinting { get; set; }

    public bool CanPrint => HasDocument && !IsPrinting;

    /// <summary>Prints the document as it is on screen, unsaved changes included.</summary>
    [RelayCommand]
    private async Task PrintAsync()
    {
        if (!CanPrint)
        {
            return;
        }

        FlushEdits?.Invoke();
        if (_dialogs.AskPrint(Pages.Count, SelectedIds.Count > 0) is not { } dialog)
        {
            return;
        }

        HashSet<Guid> ids = dialog.PageRangeSelection switch
        {
            PageRangeSelection.SelectedPages => [.. SelectedIds],
            PageRangeSelection.CurrentPage => [Pages[CurrentPageIndex].Id],
            PageRangeSelection.UserPages => [.. Pages.Take(dialog.PageRange.PageTo).Skip(dialog.PageRange.PageFrom - 1).Select(p => p.Id)],
            _ => [.. Pages.Select(p => p.Id)],
        };
        var state = PageOperations.Keep(_document.State, ids);
        if (state.Pages.Count == 0)
        {
            return;
        }

        var sources = _document.Sources.ToList();
        IsPrinting = IsBusy = true;
        Status = L.T("Sending to the printer…");
        try
        {
            using var built = await PdfiumDocument.OpenAsync(await Task.Run(() => PdfExporter.Build(sources, state)));
            await PrintPaginator.PrintAsync(dialog, built, DocumentName);
            Status = L.N(built.PageCount, "Sent {0} page to {1}", "Sent {0} pages to {1}", dialog.PrintQueue.Name);
        }
        catch (Exception ex) // printer drivers and the spooler fail in many ways
        {
            Log.Error("Printing failed", ex);
            Status = "";
            _dialogs.ShowError(L.T("The document could not be printed: {0}", ex.Message));
        }
        finally
        {
            IsPrinting = IsBusy = false;
        }
    }

    // ---------------------------------------------------------------- document properties

    [RelayCommand]
    private void EditProperties()
    {
        if (!HasDocument)
        {
            return;
        }

        var current = _document.State.Info ?? _document.GetSource(_document.State.Pages[0].SourceId).Info;
        if (_dialogs.AskProperties(current) is { } edited && edited != current)
        {
            Apply(s => PageOperations.SetInfo(s, edited));
            Status = L.T("Document properties will be saved with the document");
        }
    }
}
