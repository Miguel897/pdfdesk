using System.Globalization;

namespace PdfDesk.Core.Localization;

/// <summary>
/// User-visible texts. The English text in the code is the key; <see cref="Spanish"/> holds the
/// translations and anything missing falls back to English. English until <see cref="Use"/> is called.
/// <para>Always pass literals, <c>L.T("…")</c> or <c>{l:T '…'}</c> in XAML: a unit test reads them from
/// the sources and fails when a translation is missing.</para>
/// </summary>
public static class L
{
    private static IReadOnlyDictionary<string, string>? _table;

    /// <summary>"en" or "es".</summary>
    public static string Language => _table is null ? "en" : "es";

    /// <summary>
    /// Picks the language: the user's choice ("en", "es"), otherwise Spanish when Windows is shown in
    /// Spanish and English for everything else.
    /// </summary>
    public static void Use(string? choice, CultureInfo windows)
    {
        var language = choice is "en" or "es" ? choice : windows.TwoLetterISOLanguageName;
        _table = language == "es" ? Spanish.Texts : null;
    }

    public static string T(string text) => _table?.GetValueOrDefault(text) ?? text;

    public static string T(string text, params object?[] args) => string.Format(CultureInfo.CurrentCulture, T(text), args);

    /// <summary>Singular or plural by <paramref name="count"/>, which is <c>{0}</c>; <paramref name="more"/> follow as {1}, {2}…</summary>
    public static string N(int count, string one, string many, params object?[] more) =>
        T(count == 1 ? one : many, [count, .. more]);
}
