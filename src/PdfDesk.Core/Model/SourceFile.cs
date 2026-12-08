using PdfDesk.Core.Pdfium;

namespace PdfDesk.Core.Model;

/// <summary>
/// A PDF file the working document takes pages from. The file is read once into memory, so it is
/// never locked and can be overwritten by Save; saving always uses these bytes, not the file on disk.
/// </summary>
public sealed class SourceFile : IDisposable
{
    private SourceFile(int id, string path, byte[] bytes, string? password, PdfiumDocument pdfium,
        IReadOnlyList<PageGeometry> geometry, IReadOnlyList<FormField> formFields)
    {
        Id = id;
        Path = path;
        Bytes = bytes;
        Password = password;
        Pdfium = pdfium;
        Geometry = geometry;
        FormFields = formFields;
    }

    public int Id { get; }

    public string Path { get; }

    public string FileName => System.IO.Path.GetFileName(Path);

    public byte[] Bytes { get; }

    public string? Password { get; }

    public bool IsEncrypted => Password is not null;

    public PdfiumDocument Pdfium { get; }

    public int PageCount => Pdfium.PageCount;

    public IReadOnlyList<PageGeometry> Geometry { get; }

    public IReadOnlyList<FormField> FormFields { get; }

    /// <summary>Opens a PDF. Throws <see cref="PdfOpenException"/> (password, corrupt) or IO exceptions.</summary>
    public static async Task<SourceFile> OpenAsync(int id, string path, string? password = null)
    {
        byte[] bytes;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            bytes = new byte[stream.Length];
            await stream.ReadExactlyAsync(bytes);
        }

        var pdfium = await PdfiumDocument.OpenAsync(bytes, password);
        try
        {
            var (geometry, widgets) = await pdfium.ReadStructureAsync();
            IReadOnlyList<FormField> fields;
            try
            {
                fields = FormFieldReader.Read(widgets, geometry);
            }
            catch (Exception ex)
            {
                Log.Error("Reading form fields failed", ex);
                fields = [];
            }

            return new SourceFile(id, path, bytes, password, pdfium, geometry, fields);
        }
        catch
        {
            pdfium.Dispose();
            throw;
        }
    }

    public void Dispose() => Pdfium.Dispose();
}
