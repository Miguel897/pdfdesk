using System.Runtime.InteropServices;

namespace PdfDesk.Core.Pdfium;

/// <summary>Minimal P/Invoke surface of pdfium.dll (bblanchon.PDFium.Win32). Call only from <see cref="PdfiumThread"/>.</summary>
internal static unsafe partial class PdfiumNative
{
    private const string Lib = "pdfium";

    public const int BitmapBgra = 4;

    public const int RenderAnnotations = 0x01;
    public const int RenderLcdText = 0x02;
    public const int RenderPrinting = 0x800;

    public const uint ErrPassword = 4;

    // FPDF_SaveAsCopy flags.
    public const uint SaveNoIncremental = 1 << 1;
    public const uint SaveRemoveSecurity = 1 << 2;

    // Annotation subtypes.
    public const int AnnotFreeText = 3;
    public const int AnnotSquare = 5;
    public const int AnnotHighlight = 9;
    public const int AnnotUnderline = 10;
    public const int AnnotStrikeOut = 12;
    public const int AnnotInk = 15;
    public const int AnnotWidget = 20;

    // Form field types (FPDF_FORMFIELD_*).
    public const int FieldCheckBox = 2;
    public const int FieldText = 6;

    // Page object types and path segment types.
    public const int SegmentLineTo = 0;
    public const int SegmentBezierTo = 1;
    public const int SegmentMoveTo = 2;

    [StructLayout(LayoutKind.Sequential)]
    public struct SizeF
    {
        public float Width;
        public float Height;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RectF
    {
        public float Left;
        public float Top;
        public float Right;
        public float Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PointF
    {
        public float X;
        public float Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct QuadPoints
    {
        public float X1, Y1, X2, Y2, X3, Y3, X4, Y4;
    }

    /// <summary>FPDF_FILEWRITE (version 1) followed by a GC handle to the target stream.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct FileWrite
    {
        public int Version;
        public delegate* unmanaged<FileWrite*, byte*, uint, int> WriteBlock; // size is a C "unsigned long": 32-bit on Windows
        public nint Stream;
    }

    [LibraryImport(Lib)]
    public static partial void FPDF_InitLibrary();

    // Documents.
    [LibraryImport(Lib)]
    public static partial nint FPDF_LoadMemDocument64(nint data, nuint size, [MarshalAs(UnmanagedType.LPUTF8Str)] string? password);

    [LibraryImport(Lib)]
    public static partial nint FPDF_CreateNewDocument();

    [LibraryImport(Lib)]
    public static partial uint FPDF_GetLastError();

    [LibraryImport(Lib)]
    public static partial void FPDF_CloseDocument(nint document);

    [LibraryImport(Lib)]
    public static partial int FPDF_GetPageCount(nint document);

    [LibraryImport(Lib)]
    public static partial int FPDF_GetPageSizeByIndexF(nint document, int pageIndex, out SizeF size);

    [LibraryImport(Lib)]
    public static partial uint FPDF_GetMetaText(nint document, [MarshalAs(UnmanagedType.LPStr)] string tag, nint buffer, uint length);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDF_ImportPagesByIndex(nint dest, nint source, int[] indices, uint length, int index);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDF_MovePages(nint document, int[] indices, uint length, int destIndex);

    [LibraryImport(Lib)]
    public static partial void FPDFPage_Delete(nint document, int pageIndex);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDF_SaveAsCopy(nint document, FileWrite* fileWrite, uint flags);

    // Pages.
    [LibraryImport(Lib)]
    public static partial nint FPDF_LoadPage(nint document, int pageIndex);

    [LibraryImport(Lib)]
    public static partial void FPDF_ClosePage(nint page);

    [LibraryImport(Lib)]
    public static partial int FPDFPage_GetRotation(nint page);

    [LibraryImport(Lib)]
    public static partial void FPDFPage_SetRotation(nint page, int rotate);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDF_GetPageBoundingBox(nint page, out RectF rect);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFPage_GenerateContent(nint page);

    // Rendering.
    [LibraryImport(Lib)]
    public static partial nint FPDFBitmap_CreateEx(int width, int height, int format, nint firstScan, int stride);

    [LibraryImport(Lib)]
    public static partial int FPDFBitmap_FillRect(nint bitmap, int left, int top, int width, int height, uint color);

    [LibraryImport(Lib)]
    public static partial void FPDFBitmap_Destroy(nint bitmap);

    [LibraryImport(Lib)]
    public static partial void FPDF_RenderPageBitmap(nint bitmap, nint page, int startX, int startY, int sizeX, int sizeY, int rotate, int flags);

    // Text objects and fonts.
    [LibraryImport(Lib)]
    public static partial nint FPDFText_LoadFont(nint document, byte* data, uint size, int fontType, [MarshalAs(UnmanagedType.Bool)] bool cid);

    [LibraryImport(Lib)]
    public static partial nint FPDFText_LoadStandardFont(nint document, [MarshalAs(UnmanagedType.LPStr)] string font);

    [LibraryImport(Lib)]
    public static partial void FPDFFont_Close(nint font);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFFont_GetAscent(nint font, float size, out float ascent);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFFont_GetDescent(nint font, float size, out float descent);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFFont_GetGlyphWidth(nint font, uint glyph, float size, out float width);

    [LibraryImport(Lib)]
    public static partial nint FPDFFont_GetGlyphPath(nint font, uint glyph, float size);

    [LibraryImport(Lib)]
    public static partial int FPDFGlyphPath_CountGlyphSegments(nint path);

    [LibraryImport(Lib)]
    public static partial nint FPDFGlyphPath_GetGlyphPathSegment(nint path, int index);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFPathSegment_GetPoint(nint segment, out float x, out float y);

    [LibraryImport(Lib)]
    public static partial int FPDFPathSegment_GetType(nint segment);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFPathSegment_GetClose(nint segment);

    [LibraryImport(Lib)]
    public static partial nint FPDFPageObj_CreateTextObj(nint document, nint font, float size);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFText_SetText(nint textObject, string text);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFPageObj_SetFillColor(nint pageObject, uint r, uint g, uint b, uint a);

    [LibraryImport(Lib)]
    public static partial void FPDFPageObj_Transform(nint pageObject, double a, double b, double c, double d, double e, double f);

    [LibraryImport(Lib)]
    public static partial void FPDFPage_InsertObject(nint page, nint pageObject);

    [LibraryImport(Lib)]
    public static partial void FPDFPageObj_Destroy(nint pageObject);

    // Annotations.
    [LibraryImport(Lib)]
    public static partial int FPDFPage_GetAnnotCount(nint page);

    [LibraryImport(Lib)]
    public static partial nint FPDFPage_GetAnnot(nint page, int index);

    [LibraryImport(Lib)]
    public static partial nint FPDFPage_CreateAnnot(nint page, int subtype);

    [LibraryImport(Lib)]
    public static partial void FPDFPage_CloseAnnot(nint annot);

    [LibraryImport(Lib)]
    public static partial int FPDFAnnot_GetSubtype(nint annot);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFAnnot_GetRect(nint annot, out RectF rect);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFAnnot_SetRect(nint annot, in RectF rect);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFAnnot_SetFlags(nint annot, int flags);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFAnnot_SetBorder(nint annot, float horizontalRadius, float verticalRadius, float borderWidth);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFAnnot_SetStringValue(nint annot, [MarshalAs(UnmanagedType.LPStr)] string key, string value);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFAnnot_GetNumberValue(nint annot, [MarshalAs(UnmanagedType.LPStr)] string key, out float value);

    [LibraryImport(Lib)]
    public static partial nint FPDFAnnot_GetLinkedAnnot(nint annot, [MarshalAs(UnmanagedType.LPStr)] string key);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFAnnot_SetAP(nint annot, int appearanceMode, string? value);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFPage_RemoveAnnot(nint page, int index);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFAnnot_SetColor(nint annot, int colorType, uint r, uint g, uint b, uint a);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFAnnot_AppendAttachmentPoints(nint annot, in QuadPoints quad);

    [LibraryImport(Lib)]
    public static partial int FPDFAnnot_AddInkStroke(nint annot, PointF[] points, nuint count);

    [LibraryImport(Lib)]
    public static partial uint FPDFAnnot_GetStringValue(nint annot, [MarshalAs(UnmanagedType.LPStr)] string key, nint buffer, uint length);

    // Forms.
    [LibraryImport(Lib)]
    public static partial nint FPDFDOC_InitFormFillEnvironment(nint document, nint formInfo);

    [LibraryImport(Lib)]
    public static partial void FPDFDOC_ExitFormFillEnvironment(nint form);

    [LibraryImport(Lib)]
    public static partial void FORM_OnAfterLoadPage(nint page, nint form);

    [LibraryImport(Lib)]
    public static partial void FORM_OnBeforeClosePage(nint page, nint form);

    [LibraryImport(Lib)]
    public static partial void FPDF_FFLDraw(nint form, nint bitmap, nint page, int startX, int startY, int sizeX, int sizeY, int rotate, int flags);

    [LibraryImport(Lib)]
    public static partial int FPDFAnnot_GetFormFieldType(nint form, nint annot);

    [LibraryImport(Lib)]
    public static partial int FPDFAnnot_GetFormFieldFlags(nint form, nint annot);

    [LibraryImport(Lib)]
    public static partial uint FPDFAnnot_GetFormFieldName(nint form, nint annot, nint buffer, uint length);

    [LibraryImport(Lib)]
    public static partial uint FPDFAnnot_GetFormFieldValue(nint form, nint annot, nint buffer, uint length);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFAnnot_IsChecked(nint form, nint annot);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFAnnot_GetFontSize(nint form, nint annot, out float size);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FORM_SetFocusedAnnot(nint form, nint annot);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FORM_SelectAllText(nint form, nint page);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf16)]
    public static partial void FORM_ReplaceSelection(nint form, nint page, string text);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FORM_OnChar(nint form, nint page, int character, int modifier);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FORM_ForceToKillFocus(nint form);

    // Page creation, images.
    public const int FlattenPrint = 1;

    // Text search flags.
    public const uint MatchCase = 0x1;
    public const uint MatchWholeWord = 0x2;

    // Action types.
    public const uint ActionGoTo = 1;
    public const uint ActionUri = 3;

    /// <summary>FPDF_FILEACCESS: file length, GetBlock callback, user parameter.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct FileAccess
    {
        public uint FileLength; // C "unsigned long": 32-bit on Windows
        public delegate* unmanaged<nint, uint, byte*, uint, int> GetBlock;
        public nint Param;
    }

    [LibraryImport(Lib)]
    public static partial nint FPDFPage_New(nint document, int pageIndex, double width, double height);

    [LibraryImport(Lib)]
    public static partial int FPDFPage_Flatten(nint page, int flags);

    [LibraryImport(Lib)]
    public static partial nint FPDFPageObj_NewImageObj(nint document);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFImageObj_LoadJpegFileInline(nint pages, int count, nint imageObject, FileAccess* fileAccess);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFImageObj_SetBitmap(nint pages, int count, nint imageObject, nint bitmap);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFImageObj_SetMatrix(nint imageObject, double a, double b, double c, double d, double e, double f);

    // Text pages and search.
    [LibraryImport(Lib)]
    public static partial nint FPDFText_LoadPage(nint page);

    [LibraryImport(Lib)]
    public static partial void FPDFText_ClosePage(nint textPage);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint FPDFText_FindStart(nint textPage, string findWhat, uint flags, int startIndex);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFText_FindNext(nint search);

    [LibraryImport(Lib)]
    public static partial int FPDFText_GetSchResultIndex(nint search);

    [LibraryImport(Lib)]
    public static partial int FPDFText_GetSchCount(nint search);

    [LibraryImport(Lib)]
    public static partial void FPDFText_FindClose(nint search);

    [LibraryImport(Lib)]
    public static partial int FPDFText_CountRects(nint textPage, int startIndex, int count);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFText_GetRect(nint textPage, int rectIndex, out double left, out double top, out double right, out double bottom);

    [LibraryImport(Lib)]
    public static partial int FPDFText_CountChars(nint textPage);

    [LibraryImport(Lib)]
    public static partial uint FPDFText_GetUnicode(nint textPage, int index);

    [LibraryImport(Lib)]
    public static partial int FPDFText_IsGenerated(nint textPage, int index);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFText_GetLooseCharBox(nint textPage, int index, out RectF rect);

    // Bookmarks, links, actions.
    [LibraryImport(Lib)]
    public static partial nint FPDFBookmark_GetFirstChild(nint document, nint bookmark);

    [LibraryImport(Lib)]
    public static partial nint FPDFBookmark_GetNextSibling(nint document, nint bookmark);

    [LibraryImport(Lib)]
    public static partial uint FPDFBookmark_GetTitle(nint bookmark, nint buffer, uint length);

    [LibraryImport(Lib)]
    public static partial nint FPDFBookmark_GetDest(nint document, nint bookmark);

    [LibraryImport(Lib)]
    public static partial nint FPDFBookmark_GetAction(nint bookmark);

    [LibraryImport(Lib)]
    public static partial int FPDFDest_GetDestPageIndex(nint document, nint dest);

    [LibraryImport(Lib)]
    public static partial uint FPDFAction_GetType(nint action);

    [LibraryImport(Lib)]
    public static partial nint FPDFAction_GetDest(nint document, nint action);

    [LibraryImport(Lib)]
    public static partial uint FPDFAction_GetURIPath(nint document, nint action, nint buffer, uint length);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFLink_Enumerate(nint page, ref int startPos, out nint link);

    [LibraryImport(Lib)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FPDFLink_GetAnnotRect(nint link, out RectF rect);

    [LibraryImport(Lib)]
    public static partial nint FPDFLink_GetDest(nint document, nint link);

    [LibraryImport(Lib)]
    public static partial nint FPDFLink_GetAction(nint link);

    /// <summary>Loads JPEG bytes into an image object as is (DCT data kept, no re-encoding).</summary>
    public static bool LoadJpeg(nint imageObject, byte[] jpeg)
    {
        fixed (byte* data = jpeg)
        {
            var access = new FileAccess { FileLength = (uint)jpeg.Length, GetBlock = &GetBlock, Param = (nint)data };
            return FPDFImageObj_LoadJpegFileInline(0, 0, imageObject, &access);
        }
    }

    [UnmanagedCallersOnly]
    private static int GetBlock(nint param, uint position, byte* buffer, uint size)
    {
        Buffer.MemoryCopy((byte*)param + position, buffer, size, size);
        return 1;
    }

    /// <summary>Reads a byte string (ASCII/UTF-8, NUL-terminated) from a PDFium getter.</summary>
    public static string GetByteString(Func<nint, uint, uint> call)
    {
        var bytes = call(0, 0);
        if (bytes <= 1)
        {
            return "";
        }

        var buffer = Marshal.AllocHGlobal((int)bytes);
        try
        {
            call(buffer, bytes);
            return Marshal.PtrToStringUTF8(buffer) ?? "";
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>Reads a UTF-16LE string from a PDFium "buffer, length → bytes needed" getter.</summary>
    public static string GetString(Func<nint, uint, uint> call)
    {
        var bytes = call(0, 0);
        if (bytes <= 2)
        {
            return "";
        }

        var buffer = Marshal.AllocHGlobal((int)bytes);
        try
        {
            call(buffer, bytes);
            return Marshal.PtrToStringUni(buffer) ?? "";
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>Writes the document to <paramref name="target"/> with FPDF_SaveAsCopy.</summary>
    public static bool SaveTo(nint document, Stream target, uint flags)
    {
        var handle = GCHandle.Alloc(target);
        try
        {
            var fileWrite = new FileWrite { Version = 1, WriteBlock = &WriteBlock, Stream = GCHandle.ToIntPtr(handle) };
            return FPDF_SaveAsCopy(document, &fileWrite, flags);
        }
        finally
        {
            handle.Free();
        }
    }

    [UnmanagedCallersOnly]
    private static int WriteBlock(FileWrite* self, byte* data, uint size)
    {
        try
        {
            var stream = (Stream)GCHandle.FromIntPtr(self->Stream).Target!;
            stream.Write(new ReadOnlySpan<byte>(data, checked((int)size)));
            return 1;
        }
        catch (Exception)
        {
            return 0; // exceptions must not cross into native code
        }
    }
}
