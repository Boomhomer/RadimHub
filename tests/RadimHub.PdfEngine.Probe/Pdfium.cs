using System.Runtime.InteropServices;

namespace RadimHub.PdfEngine.Probe;

internal enum PdfErrorCode { NotPdf, Password, UnsupportedSecurity, File, Page, TooLarge }

internal sealed class PdfException(PdfErrorCode code, string message) : Exception(message)
{
    public PdfErrorCode Code { get; } = code;
}

/// <summary>The few PDFium functions the probe needs. PDFium is not thread-safe: every call goes through <see cref="Gate"/>.</summary>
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
    [DllImport(Library)] internal static extern nint FPDFBitmap_CreateEx(int width, int height, int format, nint scan, int stride);
    [DllImport(Library)] internal static extern int FPDFBitmap_FillRect(nint bitmap, int left, int top, int width, int height, uint color);
    [DllImport(Library)] internal static extern void FPDFBitmap_Destroy(nint bitmap);
    [DllImport(Library)] internal static extern void FPDF_RenderPageBitmap(nint bitmap, nint page, int x, int y, int width, int height, int rotate, int flags);
    [DllImport(Library)] internal static extern nint FPDFDOC_InitFormFillEnvironment(nint document, nint info);
    [DllImport(Library)] internal static extern void FPDFDOC_ExitFormFillEnvironment(nint form);
    [DllImport(Library)] internal static extern void FPDF_SetFormFieldHighlightAlpha(nint form, byte alpha);
    [DllImport(Library)] internal static extern void FPDF_FFLDraw(nint form, nint bitmap, nint page, int x, int y, int width, int height, int rotate, int flags);
}
