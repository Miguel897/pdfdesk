using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfDesk.App.Views;
using PdfDesk.Core.Localization;
using PdfDesk.Core;
using PdfDesk.Core.Settings;

namespace PdfDesk.App;

/// <summary>
/// No single-instance lock: every "Open with" starts its own window (PRD Q3). Windows of one
/// process share the settings object.
/// </summary>
public partial class App : Application
{
    public static SettingsStore SettingsStore { get; } = new();

    public static AppSettings Settings { get; private set; } = new();

    /// <summary>The largest image of the icon; an Image control would scale up the first, small one.</summary>
    public static ImageSource Logo { get; } = BitmapDecoder.Create(new Uri("pack://application:,,,/PdfDesk;component/Assets/PdfDesk.ico"),
        BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.MaxBy(f => f.PixelWidth)!;

    public static void SaveSettings() => SettingsStore.Save(Settings);

    /// <summary>Follows the language of Windows unless the user chose one. Dates and numbers keep the regional format.</summary>
    private static void ApplyLanguage()
    {
        L.Use(Settings.Language, CultureInfo.CurrentUICulture);
        if (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != L.Language)
        {
            // So the framework's own texts (error messages, Cut/Copy/Paste) match.
            CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(L.Language);
        }
    }

    public static void ApplyTheme() => Current.ThemeMode = Settings.Theme switch
    {
        "light" => ThemeMode.Light,
        "dark" => ThemeMode.Dark,
        _ => ThemeMode.System,
    };

    /// <summary>Opens a new main window, optionally loading files (one file = open, several = combine).</summary>
    public static MainWindow OpenWindow(IReadOnlyList<string>? files = null, bool combine = false)
    {
        var window = new MainWindow();
        window.Show();
        if (files is { Count: > 0 })
        {
            _ = window.ViewModel.LoadAsync(files, combine);
        }

        return window;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Log.Cleanup();
        Log.Info($"Start {Environment.ProcessPath} args={e.Args.Length}");
        Settings = SettingsStore.Load();
        ApplyLanguage();
        ApplyTheme();

        DispatcherUnhandledException += (_, args) =>
        {
            Log.Error("Unhandled UI exception", args.Exception);
            MessageBox.Show(L.T("Unexpected error:\n\n{0}\n\nDetails are in the log ({1}).", args.Exception.Message, Log.Folder),
                "PdfDesk", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error("Unobserved task exception", args.Exception);
            args.SetObserved();
        };

        var files = e.Args.Where(a => !a.StartsWith('-')).ToList();
        if (files.Count == 0)
        {
            OpenWindow();
        }
        else
        {
            // Explorer may pass several files: one window each.
            foreach (var file in files)
            {
                OpenWindow([file]);
            }
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SaveSettings();
        base.OnExit(e);
    }
}
