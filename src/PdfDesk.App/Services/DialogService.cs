using System.Windows;
using Microsoft.Win32;
using PdfDesk.App.Views;
using PdfDesk.Core.Model;

namespace PdfDesk.App.Services;

public enum SaveChoice
{
    Save,
    Discard,
    Cancel,
}

public interface IDialogService
{
    void ShowError(string message);

    void ShowInfo(string message);

    bool Confirm(string message);

    SaveChoice AskSaveChanges(string documentName);

    /// <summary>Returns the chosen files, or an empty list if the user cancelled.</summary>
    IReadOnlyList<string> AskOpenPaths(string? folder, bool multiple);

    /// <summary>Returns the chosen path, or null if the user cancelled.</summary>
    string? AskSavePath(string? folder, string fileName);

    /// <summary>Returns the chosen folder, or null if the user cancelled.</summary>
    string? AskFolder(string? folder);

    /// <summary>Returns the password, or null if the user cancelled.</summary>
    string? AskPassword(string fileName, bool retry);

    /// <summary>Shows the Combine dialog; returns the ordered files, or null if cancelled.</summary>
    IReadOnlyList<string>? AskCombine();

    /// <summary>Asks for one image file to place on a page; null if cancelled.</summary>
    string? AskImagePath(string? folder);

    /// <summary>Asks where to save page images (.png or .jpg); null if cancelled.</summary>
    string? AskImageSavePath(string? folder, string fileName);

    /// <summary>Shows the page number options; null if cancelled.</summary>
    PageNumberOptions? AskPageNumbers(double fontSize, string color);

    /// <summary>Shows the document properties for editing; null if cancelled.</summary>
    DocumentInfo? AskProperties(DocumentInfo current);

    void ShowAbout();

    void ShowShortcuts();
}

public sealed class DialogService(Window owner) : IDialogService
{
    private const string AppName = "PdfDesk";
    private const string PdfFilter = "PDF files (*.pdf)|*.pdf";
    private const string ImagePatterns = "*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff";
    private const string OpenFilter = $"PDF and image files|*.pdf;{ImagePatterns}|PDF files (*.pdf)|*.pdf|Images|{ImagePatterns}";

    public void ShowError(string message) =>
        MessageBox.Show(owner, message, AppName, MessageBoxButton.OK, MessageBoxImage.Warning);

    public void ShowInfo(string message) =>
        MessageBox.Show(owner, message, AppName, MessageBoxButton.OK, MessageBoxImage.Information);

    public bool Confirm(string message) =>
        MessageBox.Show(owner, message, AppName, MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK;

    public SaveChoice AskSaveChanges(string documentName) =>
        MessageBox.Show(owner, $"Save changes to {documentName}?", AppName, MessageBoxButton.YesNoCancel, MessageBoxImage.Question) switch
        {
            MessageBoxResult.Yes => SaveChoice.Save,
            MessageBoxResult.No => SaveChoice.Discard,
            _ => SaveChoice.Cancel,
        };

    public IReadOnlyList<string> AskOpenPaths(string? folder, bool multiple)
    {
        var dialog = new OpenFileDialog { Filter = OpenFilter, Multiselect = multiple, InitialDirectory = folder ?? "" };
        return dialog.ShowDialog(owner) == true ? dialog.FileNames : [];
    }

    public string? AskSavePath(string? folder, string fileName)
    {
        var dialog = new SaveFileDialog
        {
            InitialDirectory = folder ?? "",
            FileName = fileName,
            Filter = PdfFilter,
            AddExtension = true,
            DefaultExt = ".pdf",
            OverwritePrompt = true,
        };
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }

    public string? AskFolder(string? folder)
    {
        var dialog = new OpenFolderDialog { InitialDirectory = folder ?? "", Title = "Choose a folder for the pages" };
        return dialog.ShowDialog(owner) == true ? dialog.FolderName : null;
    }

    public string? AskPassword(string fileName, bool retry)
    {
        var dialog = new PasswordWindow(fileName, retry) { Owner = owner };
        return dialog.ShowDialog() == true ? dialog.Password : null;
    }

    public IReadOnlyList<string>? AskCombine()
    {
        var dialog = new CombineWindow { Owner = owner };
        return dialog.ShowDialog() == true ? dialog.ViewModel.Result : null;
    }

    public string? AskImagePath(string? folder)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose an image to place on the page (e.g. a scanned signature)",
            Filter = $"Images|{ImagePatterns}",
            InitialDirectory = folder ?? "",
        };
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }

    public string? AskImageSavePath(string? folder, string fileName)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export pages as images",
            InitialDirectory = folder ?? "",
            FileName = fileName,
            Filter = "PNG image (*.png)|*.png|JPEG image (*.jpg)|*.jpg",
            AddExtension = true,
            DefaultExt = ".png",
            OverwritePrompt = true,
        };
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }

    public PageNumberOptions? AskPageNumbers(double fontSize, string color)
    {
        var dialog = new PageNumbersWindow(fontSize, color) { Owner = owner };
        return dialog.ShowDialog() == true ? dialog.Options : null;
    }

    public DocumentInfo? AskProperties(DocumentInfo current)
    {
        var dialog = new PropertiesWindow(current) { Owner = owner };
        return dialog.ShowDialog() == true ? dialog.Info : null;
    }

    public void ShowAbout() => new AboutWindow { Owner = owner }.ShowDialog();

    public void ShowShortcuts() => new ShortcutsWindow { Owner = owner }.ShowDialog();
}
