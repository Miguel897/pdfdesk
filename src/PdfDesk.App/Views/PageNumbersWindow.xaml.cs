using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PdfDesk.Core.Localization;
using PdfDesk.Core.Model;

namespace PdfDesk.App.Views;

public partial class PageNumbersWindow : Window
{
    private readonly string _color;

    public PageNumbersWindow(double fontSize, string color)
    {
        InitializeComponent();
        _color = color;
        Position.ItemsSource = new Dictionary<NumberPosition, string>
        {
            [NumberPosition.BottomCenter] = L.T("Bottom centre"),
            [NumberPosition.BottomRight] = L.T("Bottom right"),
            [NumberPosition.BottomLeft] = L.T("Bottom left"),
            [NumberPosition.TopCenter] = L.T("Top centre"),
            [NumberPosition.TopRight] = L.T("Top right"),
            [NumberPosition.TopLeft] = L.T("Top left"),
        };
        var saved = App.Settings.PageNumbers;
        Position.SelectedValue = Enum.TryParse<NumberPosition>(saved.Position, out var position) ? position : NumberPosition.BottomCenter;
        Format.ItemsSource = new[] { "{n}", L.T("Page {n}"), L.T("Page {n} of {N}"), "{n} / {N}", "- {n} -" };
        Format.Text = saved.Format;
        Start.Text = "1";
        double[] sizes = [8, 9, 10, 11, 12, 14];
        Size.ItemsSource = sizes;
        Size.SelectedItem = sizes.Contains(fontSize) ? fontSize : 10d;
        Format.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => UpdatePreview()));
        Start.TextChanged += (_, _) => UpdatePreview();
        Loaded += (_, _) => UpdatePreview();
    }

    public PageNumberOptions? Options { get; private set; }

    private void UpdatePreview()
    {
        var start = int.TryParse(Start.Text, out var n) ? n : 1;
        Preview.Text = L.T("First page: {0}   (e.g. with 10 pages)", PageNumbering.Format(Format.Text, start, start + 9));
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(Start.Text, out var start) || start is < 0 or > 99999)
        {
            Error.Visibility = Visibility.Visible;
            return;
        }

        var format = string.IsNullOrWhiteSpace(Format.Text) ? "{n}" : Format.Text;
        var position = (NumberPosition)Position.SelectedValue;
        App.Settings.PageNumbers.Position = position.ToString();
        App.Settings.PageNumbers.Format = format;
        Options = new PageNumberOptions(position, format, start, (double)Size.SelectedItem, _color);
        DialogResult = true;
    }
}
