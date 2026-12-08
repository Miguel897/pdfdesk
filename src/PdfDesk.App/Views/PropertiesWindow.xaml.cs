using System.Windows;
using PdfDesk.Core.Model;

namespace PdfDesk.App.Views;

public partial class PropertiesWindow : Window
{
    public PropertiesWindow(DocumentInfo current)
    {
        InitializeComponent();
        (TitleBox.Text, AuthorBox.Text, SubjectBox.Text, KeywordsBox.Text) = (current.Title, current.Author, current.Subject, current.Keywords);
        Loaded += (_, _) => TitleBox.Focus();
    }

    public DocumentInfo? Info { get; private set; }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        Info = new DocumentInfo(TitleBox.Text.Trim(), AuthorBox.Text.Trim(), SubjectBox.Text.Trim(), KeywordsBox.Text.Trim());
        DialogResult = true;
    }
}
