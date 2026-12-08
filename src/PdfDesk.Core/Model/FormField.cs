using PdfDesk.Core.Pdfium;

namespace PdfDesk.Core.Model;

public enum FormFieldKind
{
    Text,
    CheckBox,
}

/// <summary>
/// One widget of a fillable field (a field may have several widgets sharing the value).
/// <see cref="X"/>/<see cref="Y"/>/<see cref="Width"/>/<see cref="Height"/> are in the page's base frame.
/// Checkbox values are "true"/"false". <see cref="Alignment"/> is the field's /Q: 0 left, 1 centre, 2 right.
/// </summary>
public sealed record FormField(
    string Name,
    FormFieldKind Kind,
    int PageIndex,
    double X,
    double Y,
    double Width,
    double Height,
    string Value,
    bool MultiLine,
    double FontSize,
    bool ReadOnly,
    int Alignment = 0);

/// <summary>Text fields and checkboxes of a PDF's AcroForm (low-hanging fruit only, PRD F28).</summary>
internal static class FormFieldReader
{
    private const int FlagReadOnly = 1 << 0;
    private const int FlagMultiline = 1 << 12;
    private const int FlagPassword = 1 << 13;

    public static IReadOnlyList<FormField> Read(IReadOnlyList<PdfWidget> widgets, IReadOnlyList<PageGeometry> geometry)
    {
        var result = new List<FormField>();
        foreach (var w in widgets)
        {
            var kind = w.FieldType switch
            {
                PdfiumNative.FieldText when (w.Flags & FlagPassword) == 0 => FormFieldKind.Text,
                PdfiumNative.FieldCheckBox => FormFieldKind.CheckBox,
                _ => (FormFieldKind?)null,
            };
            if (kind is null || w.PageIndex >= geometry.Count)
            {
                continue;
            }

            var g = geometry[w.PageIndex];
            var (ax, ay) = g.UserToBase(w.Rect.X0, w.Rect.Y0);
            var (bx, by) = g.UserToBase(w.Rect.X1, w.Rect.Y1);
            result.Add(new FormField(
                w.Name,
                kind.Value,
                w.PageIndex,
                Math.Min(ax, bx),
                Math.Min(ay, by),
                Math.Abs(bx - ax),
                Math.Abs(by - ay),
                kind == FormFieldKind.Text ? w.Value : w.Checked ? "true" : "false",
                (w.Flags & FlagMultiline) != 0,
                w.FontSize,
                (w.Flags & FlagReadOnly) != 0,
                Math.Clamp(w.Alignment, 0, 2)));
        }

        return result;
    }
}
