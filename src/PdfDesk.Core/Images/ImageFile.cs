using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfDesk.Core.Localization;

namespace PdfDesk.Core.Images;

/// <summary>
/// A JPG, PNG, BMP, GIF or TIFF image read with the Windows codecs (WIC). JPEG data is kept as is so it
/// can be embedded without re-encoding; other formats are decoded to BGRA when needed.
/// </summary>
public sealed class ImageFile
{
    public static readonly IReadOnlyList<string> Extensions = [".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff"];

    /// <summary>A4 in points: image pages are scaled down to fit it (a 4000 px photo at 72 dpi would be 1.4 m wide).</summary>
    private const double A4Short = 595.28;
    private const double A4Long = 841.89;

    private byte[]? _pixels;

    private ImageFile(string fileName, byte[] bytes, bool isJpeg, int pixelWidth, int pixelHeight, double dpiX, double dpiY, int quarterTurns)
    {
        FileName = fileName;
        Bytes = bytes;
        IsJpeg = isJpeg;
        PixelWidth = pixelWidth;
        PixelHeight = pixelHeight;
        DpiX = dpiX;
        DpiY = dpiY;
        QuarterTurns = quarterTurns;
    }

    public string FileName { get; }

    public byte[] Bytes { get; }

    public bool IsJpeg { get; }

    public int PixelWidth { get; }

    public int PixelHeight { get; }

    public double DpiX { get; }

    public double DpiY { get; }

    /// <summary>Clockwise quarter turns from the EXIF orientation that show the photo upright.</summary>
    public int QuarterTurns { get; }

    public static bool IsImagePath(string path) =>
        Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>Reads an image. Throws <see cref="NotSupportedException"/> when it cannot be decoded.</summary>
    public static ImageFile Load(string path) => FromBytes(Path.GetFileName(path), File.ReadAllBytes(path));

    public static ImageFile FromBytes(string fileName, byte[] bytes)
    {
        try
        {
            var frame = Decode(bytes);
            var isJpeg = bytes.Length > 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF
                && frame.Format != PixelFormats.Cmyk32; // CMYK JPEGs are re-encoded through the decoder
            var orientation = 1;
            try
            {
                if (frame.Metadata is BitmapMetadata metadata && metadata.GetQuery("/app1/ifd/{ushort=274}") is ushort value)
                {
                    orientation = value;
                }
            }
            catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or ArgumentException)
            {
                // No EXIF block.
            }

            var turns = orientation switch
            {
                3 => 2,
                6 => 1,
                8 => 3,
                _ => 0,
            };
            return new ImageFile(fileName, bytes, isJpeg, frame.PixelWidth, frame.PixelHeight, Dpi(frame.DpiX), Dpi(frame.DpiY), turns);
        }
        catch (Exception ex) when (ex is FileFormatException or NotSupportedException or ArgumentException or InvalidOperationException
            or System.Runtime.InteropServices.COMException or OverflowException)
        {
            throw new NotSupportedException(L.T("{0}: the image could not be read.", fileName), ex);
        }
    }

    /// <summary>Page size in points (before <see cref="QuarterTurns"/>): the image's own resolution, scaled down to fit A4.</summary>
    public (double Width, double Height) PageSize()
    {
        var width = PixelWidth * 72.0 / DpiX;
        var height = PixelHeight * 72.0 / DpiY;
        var (shortSide, longSide) = width <= height ? (width, height) : (height, width);
        var scale = Math.Min(1, Math.Min(A4Short / shortSide, A4Long / longSide));
        return (width * scale, height * scale);
    }

    /// <summary>
    /// Straight (not premultiplied) BGRA pixels, top row first. Decoded once and cached; call it off the
    /// PDFium thread first (WIC objects create a dispatcher on the calling thread).
    /// </summary>
    public (byte[] Pixels, int Stride) DecodeBgra()
    {
        if (_pixels is null)
        {
            var converted = new FormatConvertedBitmap(Decode(Bytes), PixelFormats.Bgra32, null, 0);
            var stride = PixelWidth * 4;
            var pixels = new byte[stride * PixelHeight];
            converted.CopyPixels(pixels, stride, 0);
            _pixels = pixels;
        }

        return (_pixels, PixelWidth * 4);
    }

    private static BitmapFrame Decode(byte[] bytes)
    {
        var decoder = BitmapDecoder.Create(new MemoryStream(bytes, writable: false),
            BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
        return decoder.Frames[0];
    }

    private static double Dpi(double value) => value is > 1 and < 10_000 ? value : 96;
}
