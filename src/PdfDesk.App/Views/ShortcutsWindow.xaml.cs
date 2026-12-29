using System.Windows;
using PdfDesk.Core.Localization;

namespace PdfDesk.App.Views;

/// <summary>Lists the keyboard and mouse shortcuts (F1). Keep in sync with MainWindow's key handling.</summary>
public partial class ShortcutsWindow : Window
{
    /// <summary>Each entry of <paramref name="Keys"/> is one key combination; alternatives are separate entries.</summary>
    public sealed record Shortcut(string[] Keys, string Action)
    {
        public string Spoken => $"{string.Join(L.T(" or "), Keys)}: {Action}";
    }

    public sealed record Section(string Title, Shortcut[] Items);

    public static IReadOnlyList<Section> All { get; } =
    [
        new(L.T("File"),
        [
            new(["Ctrl+O"], L.T("Open a PDF or image (or drop it on the window)")),
            new(["Ctrl+S"], L.T("Save")),
            new([L.T("Ctrl+Shift+S")], L.T("Save as a copy")),
            new(["Ctrl+P"], L.T("Print")),
        ]),
        new(L.T("Pages"),
        [
            new(["Ctrl+Z"], L.T("Undo")),
            new(["Ctrl+Y", L.T("Ctrl+Shift+Z")], L.T("Redo")),
            new(["Ctrl+A"], L.T("Select all pages (in the thumbnail strip)")),
            new([L.T("Ctrl+Click"), L.T("Shift+Click")], L.T("Select several pages")),
            new(["Alt+↑", "Alt+↓"], L.T("Move the selected pages up or down")),
            new(["Ctrl+D"], L.T("Duplicate the selected pages")),
            new([L.T("Drag")], L.T("Move pages by dragging their thumbnails")),
            new([L.T("Del")], L.T("Delete the selected pages (or the selected text box or image)")),
        ]),
        new(L.T("Text"),
        [
            new(["T"], L.T("Text tool: click on a page and type")),
            new([L.T("Shift+T")], L.T("Editable text tool")),
            new(["Esc"], L.T("Finish typing / leave the tool")),
        ]),
        new(L.T("Selecting and marking"),
        [
            new([L.T("Double-click"), L.T("Triple-click")], L.T("Select a word / a line")),
            new(["Ctrl+A"], L.T("Select all the text")),
            new(["Ctrl+C"], L.T("Copy the selected text")),
            new(["H"], L.T("Highlight the selection, or the highlighter tool")),
            new(["U", "K"], L.T("Underline / strike through the selection")),
            new(["P"], L.T("Pen: draw on the page")),
            new(["Ctrl+V"], L.T("Paste an image onto the page")),
        ]),
        new(L.T("Find"),
        [
            new(["Ctrl+F"], L.T("Find text")),
            new([L.T("Enter"), "F3"], L.T("Next match")),
            new([L.T("Shift+Enter"), L.T("Shift+F3")], L.T("Previous match")),
            new(["Esc"], L.T("Close the find bar")),
        ]),
        new(L.T("Navigation and zoom"),
        [
            new([L.T("PgUp"), L.T("PgDn")], L.T("Previous / next page")),
            new([L.T("Home"), L.T("End")], L.T("First / last page")),
            new([L.T("Ctrl+Wheel")], L.T("Zoom")),
            new(["Ctrl++", "Ctrl+−"], L.T("Zoom in / out")),
            new(["Ctrl+0"], L.T("Actual size")),
            new(["F1"], L.T("This list")),
        ]),
    ];

    public ShortcutsWindow()
    {
        InitializeComponent();
        MaxHeight = SystemParameters.WorkArea.Height - 40; // scroll only on small screens
        Sections.ItemsSource = All;
    }
}
