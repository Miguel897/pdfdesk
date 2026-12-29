using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;

namespace PdfDesk.App.Views;

/// <summary>Shows the file name or the folder of a path (recent files list).</summary>
public sealed class PathPartConverter : IValueConverter
{
    public string Part { get; set; } = "FileName";

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is string path
            ? (Part == "Folder" ? Path.GetDirectoryName(path) : Path.GetFileName(path)) ?? ""
            : "";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>True when the value equals the parameter (check mark of the chosen menu option).</summary>
public sealed class IsEqualConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => Equals(value, parameter);

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Hides an element whose text is empty.</summary>
public sealed class HasTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        string.IsNullOrEmpty(value as string) ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
