using System.Windows.Markup;
using PdfDesk.Core.Localization;

namespace PdfDesk.App;

/// <summary>Translated text in XAML: <c>Text="{l:T 'Open'}"</c> (see <see cref="L"/>).</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TExtension(string text) : MarkupExtension
{
    [ConstructorArgument("text")]
    public string Text { get; set; } = text;

    public override object ProvideValue(IServiceProvider serviceProvider) => L.T(Text);
}
