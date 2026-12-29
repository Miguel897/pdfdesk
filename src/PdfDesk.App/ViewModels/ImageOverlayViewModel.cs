using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using PdfDesk.Core.Images;
using PdfDesk.Core.Localization;
using PdfDesk.Core.Model;

namespace PdfDesk.App.ViewModels;

/// <summary>
/// An image (signature, stamp) on a page. Moving and resizing change this view model; the document
/// state is updated when the mouse is released (one undo step).
/// </summary>
public sealed partial class ImageOverlayViewModel(PageViewModel page, ImageOverlay model) : ObservableObject
{
    private static readonly ConditionalWeakTable<ImageFile, ImageSource> Previews = [];

    public PageViewModel Page { get; } = page;

    public Guid Id => Committed.Id;

    public ImageOverlay Committed { get; private set; } = model;

    /// <summary>Preview bitmap, decoded once per image file at a modest size.</summary>
    public ImageSource Source => Previews.GetValue(Committed.Image, Decode);

    [ObservableProperty]
    public partial double X { get; set; } = model.X;

    [ObservableProperty]
    public partial double Y { get; set; } = model.Y;

    [ObservableProperty]
    public partial double Width { get; set; } = model.Width;

    [ObservableProperty]
    public partial double Height { get; set; } = model.Height;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Angle))]
    public partial int Rotation { get; set; } = model.Rotation;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public double Angle => Rotation * 90;

    public ImageOverlay ToModel() => Committed with { X = X, Y = Y, Width = Width, Height = Height, Rotation = Rotation };

    public void Load(ImageOverlay model)
    {
        Committed = model;
        (X, Y, Width, Height, Rotation) = (model.X, model.Y, model.Width, model.Height, model.Rotation);
    }

    private static ImageSource Decode(ImageFile image)
    {
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = new MemoryStream(image.Bytes, writable: false);
        bitmap.DecodePixelWidth = Math.Min(image.PixelWidth, 1200);
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }
}

/// <summary>A clickable link area over a page (base-frame points).</summary>
public sealed record LinkViewModel(double X, double Y, double Width, double Height, int? TargetPageIndex, string? Uri)
{
    public string ToolTip => Uri ?? L.T("Go to page {0} of the file", TargetPageIndex + 1);
}

/// <summary>A search hit rectangle over a page (base-frame points).</summary>
public sealed partial class HighlightViewModel(double x, double y, double width, double height, int match) : ObservableObject
{
    public double X { get; } = x;

    public double Y { get; } = y;

    public double Width { get; } = width;

    public double Height { get; } = height;

    /// <summary>Index of the match this rectangle belongs to (a match can span several lines).</summary>
    public int Match { get; } = match;

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }
}

/// <summary>An outline entry; <see cref="PageNumber"/> is null when its page is not in the document.</summary>
public sealed record BookmarkViewModel(string Title, int? PageNumber, IReadOnlyList<BookmarkViewModel> Children)
{
    public bool IsEnabled => PageNumber is not null || Children.Count > 0;

    public string ToolTip => PageNumber is { } n ? L.T("Page {0}", n) : L.T("This page is not in the document");
}
