using System.Runtime.InteropServices;
using PdfDesk.Core.Model;

namespace PdfDesk.Core.Pdfium;

/// <summary>
/// PDFium's form-fill environment for one document: reads widgets and sets field values the way a
/// user typing in a viewer would, so PDFium regenerates the field appearances. PDFium thread only.
/// </summary>
internal sealed class PdfiumForm : IDisposable
{
    // FPDF_FORMFILLINFO version 2, no callbacks. Generously sized; PDFium only reads known fields.
    private const int FormFillInfoSize = 512;

    private nint _info;

    private PdfiumForm(nint info, nint handle)
    {
        _info = info;
        Handle = handle;
    }

    public nint Handle { get; private set; }

    /// <summary>Null when the document has no form (PDFium still returns a handle in that case).</summary>
    public static PdfiumForm? Create(nint document)
    {
        var info = Marshal.AllocHGlobal(FormFillInfoSize);
        unsafe
        {
            new Span<byte>((void*)info, FormFillInfoSize).Clear();
        }

        Marshal.WriteInt32(info, 2); // version
        var handle = PdfiumNative.FPDFDOC_InitFormFillEnvironment(document, info);
        if (handle == 0)
        {
            Marshal.FreeHGlobal(info);
            return null;
        }

        return new PdfiumForm(info, handle);
    }

    public void OnAfterLoadPage(nint page) => PdfiumNative.FORM_OnAfterLoadPage(page, Handle);

    public void OnBeforeClosePage(nint page) => PdfiumNative.FORM_OnBeforeClosePage(page, Handle);

    /// <summary>Text fields and checkboxes on a loaded page.</summary>
    public List<PdfWidget> ReadWidgets(nint page, int pageIndex)
    {
        var result = new List<PdfWidget>();
        ForEachWidget(page, annot =>
        {
            var type = PdfiumNative.FPDFAnnot_GetFormFieldType(Handle, annot);
            if (type is not (PdfiumNative.FieldText or PdfiumNative.FieldCheckBox)
                || !PdfiumNative.FPDFAnnot_GetRect(annot, out var r))
            {
                return;
            }

            var name = PdfiumNative.GetString((b, n) => PdfiumNative.FPDFAnnot_GetFormFieldName(Handle, annot, b, n));
            if (name.Length == 0)
            {
                return;
            }

            PdfiumNative.FPDFAnnot_GetFontSize(Handle, annot, out var fontSize);
            var alignment = PdfiumNative.FPDFAnnot_GetNumberValue(annot, "Q", out var q) ? (int)q : 0;
            result.Add(new PdfWidget(
                pageIndex,
                name,
                type,
                PdfiumNative.FPDFAnnot_GetFormFieldFlags(Handle, annot),
                PdfiumNative.GetString((b, n) => PdfiumNative.FPDFAnnot_GetFormFieldValue(Handle, annot, b, n)),
                PdfiumNative.FPDFAnnot_IsChecked(Handle, annot),
                PdfBox.Normalized(r.Left, r.Bottom, r.Right, r.Top),
                fontSize,
                alignment));
        });
        return result;
    }

    /// <summary>
    /// Sets text and checkbox values (checkbox values are "true"/"false") on every widget of the
    /// page whose field is in <paramref name="values"/>. Returns the names that were found.
    /// </summary>
    public HashSet<string> Fill(nint page, IReadOnlyDictionary<string, string> values)
    {
        var found = new HashSet<string>();
        OnAfterLoadPage(page);
        try
        {
            ForEachWidget(page, annot =>
            {
                var name = PdfiumNative.GetString((b, n) => PdfiumNative.FPDFAnnot_GetFormFieldName(Handle, annot, b, n));
                if (!values.TryGetValue(name, out var value))
                {
                    return;
                }

                switch (PdfiumNative.FPDFAnnot_GetFormFieldType(Handle, annot))
                {
                    case PdfiumNative.FieldText:
                        found.Add(name);
                        var current = PdfiumNative.GetString((b, n) => PdfiumNative.FPDFAnnot_GetFormFieldValue(Handle, annot, b, n));
                        if (current != value && PdfiumNative.FORM_SetFocusedAnnot(Handle, annot))
                        {
                            PdfiumNative.FORM_SelectAllText(Handle, page);
                            PdfiumNative.FORM_ReplaceSelection(Handle, page, value);
                            PdfiumNative.FORM_ForceToKillFocus(Handle);
                        }

                        break;
                    case PdfiumNative.FieldCheckBox:
                        found.Add(name);
                        // Widgets of one field share the state: toggle only when it differs.
                        if (PdfiumNative.FPDFAnnot_IsChecked(Handle, annot) != (value == "true")
                            && PdfiumNative.FORM_SetFocusedAnnot(Handle, annot))
                        {
                            PdfiumNative.FORM_OnChar(Handle, page, ' ', 0);
                            PdfiumNative.FORM_ForceToKillFocus(Handle);
                        }

                        break;
                }
            });
        }
        finally
        {
            OnBeforeClosePage(page);
        }

        return found;
    }

    public void Dispose()
    {
        if (Handle != 0)
        {
            PdfiumNative.FPDFDOC_ExitFormFillEnvironment(Handle);
            Handle = 0;
        }

        Marshal.FreeHGlobal(_info);
        _info = 0;
    }

    private static void ForEachWidget(nint page, Action<nint> action)
    {
        var count = PdfiumNative.FPDFPage_GetAnnotCount(page);
        for (var i = 0; i < count; i++)
        {
            var annot = PdfiumNative.FPDFPage_GetAnnot(page, i);
            if (annot == 0)
            {
                continue;
            }

            try
            {
                if (PdfiumNative.FPDFAnnot_GetSubtype(annot) == PdfiumNative.AnnotWidget)
                {
                    action(annot);
                }
            }
            finally
            {
                PdfiumNative.FPDFPage_CloseAnnot(annot);
            }
        }
    }
}
