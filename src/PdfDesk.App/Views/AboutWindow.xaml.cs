using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Navigation;
using PdfDesk.Core.Localization;

namespace PdfDesk.App.Views;

public partial class AboutWindow : Window
{
    /// <summary>Embedded text shown in NoticesBox, or null while it is collapsed.</summary>
    private string? _shown;

    public AboutWindow()
    {
        InitializeComponent();
        var assembly = Assembly.GetExecutingAssembly();
        VersionText.Text = L.T("Version {0}", DisplayVersion(assembly));
        CopyrightText.Text = $"{assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright}. " +
            L.T("Free to use, also commercially. The code may not be modified or reused.");
    }

    /// <summary>"0.1.1+78fcba9d9b…" (informational version with commit) → "0.1.1 (78fcba9)".</summary>
    private static string DisplayVersion(Assembly assembly)
    {
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "?";
        var plus = version.IndexOf('+');
        return plus < 0 ? version : $"{version[..plus]} ({version[(plus + 1)..Math.Min(version.Length, plus + 8)]})";
    }

    private void Link_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }

    private void License_Click(object sender, RoutedEventArgs e) => Toggle("LICENSE");

    private void Notices_Click(object sender, RoutedEventArgs e) => Toggle("THIRD-PARTY-NOTICES.txt");

    /// <summary>Shows an embedded text; a second click on the same link hides it.</summary>
    private void Toggle(string resource)
    {
        if (_shown == resource)
        {
            _shown = null;
            NoticesBox.Visibility = Visibility.Collapsed;
            return;
        }

        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource);
        NoticesBox.Text = stream is null ? L.T("Notices not found.") : new StreamReader(stream).ReadToEnd();
        NoticesBox.ScrollToHome();
        NoticesBox.Visibility = Visibility.Visible;
        _shown = resource;
    }
}
