using System.Runtime.InteropServices;

// pdfium.dll is never looked up in the current directory or PATH.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]

namespace RadimHub.PdfProcessing;

/// <summary>The few PDFium functions the library needs. PDFium is not thread-safe: every call goes through <see cref="Gate"/>.</summary>
internal static class Pdfium
{
    private const string Library = "pdfium";
    internal static readonly Lock Gate = new();
    private static bool _initialized;

    internal static void EnsureInitialized()
    {
        lock (Gate)
        {
            if (_initialized) return;
            var config = new LibraryConfig { Version = 2 };
            FPDF_InitLibraryWithConfig(ref config);
            _initialized = true;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct LibraryConfig { public int Version; public nint UserFontPaths, Isolate; public uint EmbedderSlot; }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int GetBlock(nint parameter, uint position, nint buffer, uint size);
    /// <summary>FPDF_FILEACCESS; unsigned long has 32 bits on Windows, so a document is limited to 4 GiB.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct FileAccess { public uint Length; public nint GetBlock, Parameter; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct SizeF { public float Width, Height; }

    [DllImport(Library)] private static extern void FPDF_InitLibraryWithConfig(ref LibraryConfig config);
    [DllImport(Library)] internal static extern nint FPDF_LoadCustomDocument(nint access, nint password);
    [DllImport(Library)] internal static extern void FPDF_CloseDocument(nint document);
    [DllImport(Library)] internal static extern uint FPDF_GetLastError();
    [DllImport(Library)] internal static extern int FPDF_GetPageCount(nint document);
    [DllImport(Library)] internal static extern int FPDF_GetPageSizeByIndexF(nint document, int index, out SizeF size);
    [DllImport(Library)] internal static extern nint FPDF_LoadPage(nint document, int index);
    [DllImport(Library)] internal static extern void FPDF_ClosePage(nint page);
    [DllImport(Library)] internal static extern int FPDFPage_GetRotation(nint page);
    [DllImport(Library)] internal static extern void FPDFPage_SetRotation(nint page, int rotate);
    [DllImport(Library)] internal static extern int FPDFPageObj_GetBounds(nint item, out float left, out float bottom, out float right, out float top);
    [DllImport(Library)] internal static extern nint FPDFText_LoadPage(nint page);
    [DllImport(Library)] internal static extern void FPDFText_ClosePage(nint textPage);
    [DllImport(Library)] internal static extern int FPDFText_CountChars(nint textPage);
    [DllImport(Library)] internal static extern int FPDFText_GetText(nint textPage, int startIndex, int count, [Out] ushort[] result);
    [DllImport(Library)] internal static extern nint FPDFBitmap_CreateEx(int width, int height, int format, nint scan, int stride);
    [DllImport(Library)] internal static extern int FPDFBitmap_FillRect(nint bitmap, int left, int top, int width, int height, uint color);
    [DllImport(Library)] internal static extern void FPDFBitmap_Destroy(nint bitmap);
    [DllImport(Library)] internal static extern void FPDF_RenderPageBitmap(nint bitmap, nint page, int x, int y, int width, int height, int rotate, int flags);
    [DllImport(Library)] internal static extern nint FPDFDOC_InitFormFillEnvironment(nint document, nint info);
    [DllImport(Library)] internal static extern void FPDFDOC_ExitFormFillEnvironment(nint form);
    [DllImport(Library)] internal static extern void FPDF_SetFormFieldHighlightAlpha(nint form, byte alpha);
    [StructLayout(LayoutKind.Sequential)]
    internal struct Matrix { public float A, B, C, D, E, F; }
    /// <summary>FPDF_FILEWRITE version 1.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct FileWrite { public int Version; public nint WriteBlock; }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int WriteBlock(nint self, nint data, uint size);

    [DllImport(Library)] internal static extern int FPDF_GetFormType(nint document);
    [DllImport(Library)] internal static extern nint FPDFBookmark_GetFirstChild(nint document, nint bookmark);
    [DllImport(Library)] internal static extern void FORM_OnAfterLoadPage(nint page, nint form);
    [DllImport(Library)] internal static extern void FORM_OnBeforeClosePage(nint page, nint form);
    [DllImport(Library)] internal static extern int FPDFPage_Flatten(nint page, int flag);
    [DllImport(Library)] internal static extern nint FPDF_CreateNewDocument();
    [DllImport(Library)] internal static extern int FPDF_ImportPagesByIndex(nint target, nint source, int[]? pages, uint length, int index);
    [DllImport(Library)] internal static extern int FPDF_SaveAsCopy(nint document, ref FileWrite file, uint flags);
    [DllImport(Library)] internal static extern nint FPDFPage_New(nint document, int index, double width, double height);
    [DllImport(Library)] internal static extern int FPDFPage_InsertObject(nint page, nint item);
    [DllImport(Library)] internal static extern int FPDFPage_GenerateContent(nint page);
    [DllImport(Library)] internal static extern int FPDFPage_CountObjects(nint page);
    [DllImport(Library)] internal static extern nint FPDFPage_GetObject(nint page, int index);
    [DllImport(Library)] internal static extern int FPDFPageObj_GetType(nint item);
    [DllImport(Library)] internal static extern void FPDFPageObj_Destroy(nint item);
    [DllImport(Library)] internal static extern int FPDFPageObj_GetMatrix(nint item, out Matrix matrix);
    [DllImport(Library)] internal static extern int FPDFPageObj_SetMatrix(nint item, ref Matrix matrix);
    [DllImport(Library)] internal static extern int FPDFFormObj_CountObjects(nint form);
    [DllImport(Library)] internal static extern nint FPDFFormObj_GetObject(nint form, uint index);
    [DllImport(Library)] internal static extern nint FPDFPageObj_NewImageObj(nint document);
    [DllImport(Library)] internal static extern int FPDFImageObj_LoadJpegFileInline(nint pages, int count, nint image, nint access);
    [DllImport(Library)] internal static extern int FPDFImageObj_LoadJpegFileInline(ref nint pages, int count, nint image, nint access);
    [DllImport(Library)] internal static extern int FPDFImageObj_SetBitmap(nint pages, int count, nint image, nint bitmap);
    [DllImport(Library)] internal static extern int FPDFImageObj_GetImagePixelSize(nint image, out uint width, out uint height);
    [DllImport(Library)] internal static extern int FPDFImageObj_GetImageFilterCount(nint image);
    [DllImport(Library)] internal static extern uint FPDFImageObj_GetImageFilter(nint image, int index, byte[]? buffer, uint length);
    [DllImport(Library)] internal static extern uint FPDFImageObj_GetImageDataDecoded(nint image, byte[]? buffer, uint length);
    [DllImport(Library)] internal static extern nint FPDFImageObj_GetRenderedBitmap(nint document, nint page, nint image);
    [DllImport(Library)] internal static extern nint FPDFBitmap_GetBuffer(nint bitmap);
    [DllImport(Library)] internal static extern int FPDFBitmap_GetWidth(nint bitmap);
    [DllImport(Library)] internal static extern int FPDFBitmap_GetHeight(nint bitmap);
    [DllImport(Library)] internal static extern int FPDFBitmap_GetStride(nint bitmap);
    [DllImport(Library)] internal static extern int FPDFBitmap_GetFormat(nint bitmap);
    [DllImport(Library)] internal static extern void FPDF_FFLDraw(nint form, nint bitmap, nint page, int x, int y, int width, int height, int rotate, int flags);
}
