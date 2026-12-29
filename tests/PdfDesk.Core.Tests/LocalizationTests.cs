using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using PdfDesk.Core.Localization;
using PdfDesk.Core.Model;

namespace PdfDesk.Core.Tests;

/// <summary>Reads the texts from the sources, so a new or changed one cannot be left without translation.</summary>
[Collection(nameof(LocalizationTests))]
public sealed partial class LocalizationTests
{
    private const string Literal = @"""((?:[^""\\]|\\.)*)""";

    [GeneratedRegex(@"\bL\.T\(" + Literal)]
    private static partial Regex SingleText { get; }

    [GeneratedRegex(@"\bL\.N\([^""]*?" + Literal + @",\s*" + Literal)]
    private static partial Regex PluralText { get; }

    [GeneratedRegex(@"\{l:T '((?:[^'\\]|\\.)*)'\}")]
    private static partial Regex XamlText { get; }

    /// <summary>An attribute shown to the user that holds a plain word instead of {l:T …} or a binding.</summary>
    [GeneratedRegex(@"\s(?:Text|Content|ToolTip|Header|Title|Tag|AutomationProperties\.Name)=""(?!PdfDesk""|English""|Español"")(?:\{\})?\p{L}[^""]*""")]
    private static partial Regex UntranslatedXaml { get; }

    [GeneratedRegex(@"\{\w+(?::[^}]*)?\}")]
    private static partial Regex Placeholder { get; }

    [Fact]
    public void EveryText_HasASpanishTranslation_AndNoneIsLeftOver()
    {
        var used = Sources("*.cs").SelectMany(f => SingleText.Matches(f.Text).Select(m => m.Groups[1].Value)
                .Concat(PluralText.Matches(f.Text).SelectMany(m => new[] { m.Groups[1].Value, m.Groups[2].Value })))
            .Select(Regex.Unescape)
            .Concat(Sources("*.xaml").SelectMany(f => XamlText.Matches(f.Text)).Select(m => WebUtility.HtmlDecode(m.Groups[1].Value).Replace("\\'", "'")))
            .ToHashSet();

        Assert.True(used.Count > 200, $"only {used.Count} texts found");
        Assert.Empty(used.Except(Spanish.Texts.Keys));
        Assert.Empty(Spanish.Texts.Keys.Except(used));
    }

    [Fact]
    public void Translations_KeepThePlaceholders() =>
        Assert.All(Spanish.Texts, t => Assert.Equal(
            Placeholder.Matches(t.Key).Select(m => m.Value).Order(StringComparer.Ordinal),
            Placeholder.Matches(t.Value).Select(m => m.Value).Order(StringComparer.Ordinal)));

    [Fact]
    public void Xaml_HasNoUntranslatedText() =>
        Assert.Empty(Sources("*.xaml").SelectMany(f => UntranslatedXaml.Matches(f.Text).Select(m => $"{Path.GetFileName(f.Path)}:{m.Value}")));

    [Theory]
    [InlineData("auto", "es-ES", "es")]
    [InlineData("auto", "es-MX", "es")]
    [InlineData("auto", "en-GB", "en")]
    [InlineData("auto", "de-DE", "en")]
    [InlineData("en", "es-ES", "en")]
    [InlineData("es", "en-US", "es")]
    [InlineData(null, "es-ES", "es")]
    public void Use_FollowsWindows_UnlessTheUserChose(string? choice, string windows, string expected)
    {
        try
        {
            L.Use(choice, CultureInfo.GetCultureInfo(windows));
            Assert.Equal(expected, L.Language);
            Assert.Equal(expected == "es" ? "Informe (página 3).pdf" : "Informe (page 3).pdf", PageRanges.ExtractFileName("Informe", [3]));
        }
        finally
        {
            L.Use("en", CultureInfo.InvariantCulture);
        }
    }

    private static IEnumerable<(string Path, string Text)> Sources(string pattern)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "PdfDesk.slnx")))
        {
            root = root.Parent ?? throw new DirectoryNotFoundException("Repository root not found.");
        }

        return Directory.EnumerateFiles(Path.Combine(root.FullName, "src"), pattern, SearchOption.AllDirectories)
            .Where(f => !f.Contains(@"\obj\") && !f.Contains(@"\bin\") && !f.Contains(@"\Localization\"))
            .Select(f => (f, File.ReadAllText(f)));
    }
}

/// <summary>The language is global: these tests must not run while others read messages or file names.</summary>
[CollectionDefinition(nameof(LocalizationTests), DisableParallelization = true)]
public sealed class LocalizationCollection;
