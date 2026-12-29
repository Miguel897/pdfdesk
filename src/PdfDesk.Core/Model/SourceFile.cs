using PdfDesk.Core.Images;
using PdfDesk.Core.Localization;
using PdfDesk.Core.Pdfium;

namespace PdfDesk.Core.Model;

public enum SourceKind
{
    /// <summary>A PDF file.</summary>
    Pdf,

    /// <summary>An image file, turned into a one-page PDF in memory.</summary>
    Image,

    /// <summary>A blank page created in memory.</summary>
    Blank,
}

/// <summary>
/// A file the working document takes pages from. The file is read once into memory, so it is never
/// locked and can be overwritten by Save; saving always uses these bytes, not the file on disk. Images
/// and blank pages are one-page PDFs built in memory, so the rest of the app treats them like PDFs.
/// </summary>
public sealed class SourceFile : IDisposable
{
    private SourceFile(int id, SourceKind kind, string path, byte[] bytes, string? password, PdfiumDocument pdfium, PdfStructure structure)
    {
        Id = id;
        Kind = kind;
        Path = path;
        Bytes = bytes;
        Password = password;
        Pdfium = pdfium;
        Geometry = structure.Geometry;
        Links = structure.Links;
        Outline = structure.Outline;
        Info = structure.Info;
        OwnAnnotations = structure.OwnAnnotations;
        try
        {
            FormFields = FormFieldReader.Read(structure.Widgets, structure.Geometry);
        }
        catch (Exception ex)
        {
            Log.Error("Reading form fields failed", ex);
            FormFields = [];
        }
    }

    public int Id { get; }

    public SourceKind Kind { get; }

    /// <summary>The file's path; empty for a blank page.</summary>
    public string Path { get; }

    public string FileName => Kind == SourceKind.Blank ? L.T("Blank page") : System.IO.Path.GetFileName(Path);

    public byte[] Bytes { get; }

    public string? Password { get; }

    public bool IsEncrypted => Password is not null;

    public PdfiumDocument Pdfium { get; }

    public int PageCount => Pdfium.PageCount;

    public IReadOnlyList<PageGeometry> Geometry { get; }

    public IReadOnlyList<FormField> FormFields { get; }

    public IReadOnlyList<PdfLink> Links { get; }

    public IReadOnlyList<PdfBookmark> Outline { get; }

    public DocumentInfo Info { get; }

    /// <summary>Editable text and marks saved by PdfDesk; <see cref="Bytes"/> still contains them.</summary>
    public IReadOnlyList<OwnPageAnnotations> OwnAnnotations { get; }

    /// <summary>
    /// Opens a PDF or an image (see <see cref="ImageFile.Extensions"/>). Throws <see cref="PdfOpenException"/>
    /// (password, corrupt), <see cref="NotSupportedException"/> (unreadable image) or IO exceptions.
    /// </summary>
    public static async Task<SourceFile> OpenAsync(int id, string path, string? password = null)
    {
        byte[] bytes;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            bytes = new byte[stream.Length];
            await stream.ReadExactlyAsync(bytes);
        }

        if (ImageFile.IsImagePath(path))
        {
            var image = await Task.Run(() => ImageFile.FromBytes(System.IO.Path.GetFileName(path), bytes));
            return await FromBytesAsync(id, SourceKind.Image, path, await PdfPages.FromImageAsync(image), null);
        }

        return await FromBytesAsync(id, SourceKind.Pdf, path, bytes, password);
    }

    /// <summary>A source with one blank page of the given size in points.</summary>
    public static async Task<SourceFile> CreateBlankAsync(int id, double width, double height) =>
        await FromBytesAsync(id, SourceKind.Blank, "", await PdfPages.BlankAsync(width, height), null);

    public void Dispose() => Pdfium.Dispose();

    private static async Task<SourceFile> FromBytesAsync(int id, SourceKind kind, string path, byte[] bytes, string? password)
    {
        var pdfium = await PdfiumDocument.OpenAsync(bytes, password);
        try
        {
            return new SourceFile(id, kind, path, bytes, password, pdfium, await pdfium.ReadStructureAsync());
        }
        catch
        {
            pdfium.Dispose();
            throw;
        }
    }
}
