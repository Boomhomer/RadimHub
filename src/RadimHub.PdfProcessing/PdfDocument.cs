using System.Buffers.Binary;
using System.Runtime.InteropServices;
using RadimHub.ImageProcessing;

namespace RadimHub.PdfProcessing;

/// <summary>One open PDF. The source is only read and stays locked against writing until disposal.</summary>
public sealed partial class PdfDocument : IDisposable
{
    private const int BitmapBgr = 2, RenderAnnotations = 1, HeaderBytes = 54;
    private readonly FileStream _stream;
    private readonly Pdfium.GetBlock _read;
    private nint _access, _formInfo, _form, _document;

    public int PageCount { get; }
    public bool HasForm { get; }
    public bool HasBookmarks { get; }
    public bool WasPasswordProtected { get; }

    /// <exception cref="PdfException">The file cannot be read, is not a usable PDF or is over the limits.</exception>
    public PdfDocument(string path, string? password = null)
    {
        Pdfium.EnsureInitialized();
        try { _stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { throw new PdfException(PdfErrorCode.Read, "Soubor neexistuje.", e); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new PdfException(PdfErrorCode.Read, "Soubor nelze otevřít. Nejspíš ho používá jiný program nebo k němu chybí oprávnění.", e); }
        _read = Read;
        try
        {
            if (_stream.Length == 0) throw new PdfException(PdfErrorCode.NotPdf, "Soubor je prázdný.");
            if (_stream.Length > PdfLimits.MaxFileBytes) throw new PdfException(PdfErrorCode.TooLarge, "Soubor je větší než 1 GB, to je nad limitem.");
            _access = Marshal.AllocHGlobal(Marshal.SizeOf<Pdfium.FileAccess>());
            Marshal.StructureToPtr(new Pdfium.FileAccess { Length = (uint)_stream.Length, GetBlock = Marshal.GetFunctionPointerForDelegate(_read) }, _access, false);
            lock (Pdfium.Gate)
            {
                nint pwd = string.IsNullOrEmpty(password) ? 0 : Marshal.StringToCoTaskMemUTF8(password);
                try
                {
                    _document = Pdfium.FPDF_LoadCustomDocument(_access, pwd);
                    if (_document == 0) throw Failure(Pdfium.FPDF_GetLastError(), hasPassword: pwd != 0);
                    WasPasswordProtected = pwd != 0;
                }
                finally { if (pwd != 0) Marshal.ZeroFreeCoTaskMemUTF8(pwd); }
                PageCount = Pdfium.FPDF_GetPageCount(_document);
                HasForm = Pdfium.FPDF_GetFormType(_document) != 0;
                HasBookmarks = Pdfium.FPDFBookmark_GetFirstChild(_document, 0) != 0;
                // Checked before the caller plans one name per page.
                if (PageCount > PdfLimits.MaxPages) throw new PdfException(PdfErrorCode.TooLarge, $"PDF má {PageCount} stran, limit je {PdfLimits.MaxPages}.");
                // Form fields are drawn by the form environment. Without it their values would be missing in the image.
                _formInfo = FormCallbacks.Allocate();
                _form = Pdfium.FPDFDOC_InitFormFillEnvironment(_document, _formInfo);
                if (_form == 0) throw new PdfException(PdfErrorCode.Unexpected, "Formulářová pole v PDF nelze připravit k vykreslení.");
                Pdfium.FPDF_SetFormFieldHighlightAlpha(_form, 0);
            }
            if (PageCount < 1) throw new PdfException(PdfErrorCode.NotPdf, "PDF nemá žádnou stránku.");
        }
        catch { Dispose(); throw; }
    }

    /// <summary>Pixel size of a page; fails for a page over the ImageProcessing limits before anything is allocated.</summary>
    internal (int Width, int Height) PixelSize(int index, int dpi)
    {
        lock (Pdfium.Gate)
        {
            ObjectDisposedException.ThrowIf(_document == 0, this);
            if (Pdfium.FPDF_GetPageSizeByIndexF(_document, index, out Pdfium.SizeF size) == 0 || !(size.Width > 0 && size.Height > 0))
                throw new PdfException(PdfErrorCode.Page, $"Stránku {index + 1} nelze načíst.");
            double width = Math.Round(size.Width * dpi / 72d), height = Math.Round(size.Height * dpi / 72d);
            if (width > ImageProcessingLimits.DefaultMaxDimension || height > ImageProcessingLimits.DefaultMaxDimension ||
                width * height > ImageProcessingLimits.DefaultMaxPixels || Stride(width) * height > PdfLimits.MaxPageBytes)
                throw new PdfException(PdfErrorCode.TooLarge, $"Stránka {index + 1} by měla {width:0} × {height:0} px, to je nad limitem. Snižte DPI.");
            return (Math.Max(1, (int)width), Math.Max(1, (int)height));
        }
    }

    internal static long Stride(double width) => ((long)width * 3 + 3) & ~3L;

    /// <summary>Renders one page on white paper as a complete 24-bit BMP file in memory, the input of ImageProcessing.</summary>
    internal byte[] RenderBmp(int index, int dpi)
    {
        lock (Pdfium.Gate)
        {
            var (width, height) = PixelSize(index, dpi);
            int stride = (int)Stride(width);
            byte[] bmp = GC.AllocateUninitializedArray<byte>(checked(HeaderBytes + stride * height), pinned: true);
            WriteHeader(bmp, width, height, dpi);
            nint page = Pdfium.FPDF_LoadPage(_document, index), bitmap = 0;
            if (page == 0) throw new PdfException(PdfErrorCode.Page, $"Stránku {index + 1} nelze načíst.");
            try
            {
                bitmap = Pdfium.FPDFBitmap_CreateEx(width, height, BitmapBgr, Marshal.UnsafeAddrOfPinnedArrayElement(bmp, HeaderBytes), stride);
                if (bitmap == 0) throw new PdfException(PdfErrorCode.Page, $"Pro stránku {index + 1} nelze vytvořit bitmapu.");
                Pdfium.FPDFBitmap_FillRect(bitmap, 0, 0, width, height, 0xFFFFFFFF);
                Pdfium.FPDF_RenderPageBitmap(bitmap, page, 0, 0, width, height, 0, RenderAnnotations);
                Pdfium.FPDF_FFLDraw(_form, bitmap, page, 0, 0, width, height, 0, RenderAnnotations);
            }
            finally
            {
                if (bitmap != 0) Pdfium.FPDFBitmap_Destroy(bitmap);
                Pdfium.FPDF_ClosePage(page);
            }
            return bmp;
        }
    }

    private static void WriteHeader(Span<byte> bmp, int width, int height, int dpi)
    {
        bmp[..HeaderBytes].Clear();
        bmp[0] = (byte)'B'; bmp[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(bmp[2..], bmp.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bmp[10..], HeaderBytes);
        BinaryPrimitives.WriteInt32LittleEndian(bmp[14..], 40);
        BinaryPrimitives.WriteInt32LittleEndian(bmp[18..], width);
        BinaryPrimitives.WriteInt32LittleEndian(bmp[22..], -height); // top-down, as PDFium draws
        bmp[26] = 1; bmp[28] = 24;
        int perMetre = (int)Math.Round(dpi / .0254);
        BinaryPrimitives.WriteInt32LittleEndian(bmp[38..], perMetre);
        BinaryPrimitives.WriteInt32LittleEndian(bmp[42..], perMetre);
    }

    private int Read(nint parameter, uint position, nint buffer, uint size)
    {
        // An exception must not cross native frames; PDFium treats zero as a read error.
        try
        {
            byte[] block = new byte[size];
            _stream.Position = position;
            _stream.ReadExactly(block);
            Marshal.Copy(block, 0, buffer, block.Length);
            return 1;
        }
        catch { return 0; }
    }

    /// <summary>Page size in PDF points (1/72 inch).</summary>
    public (float WidthPt, float HeightPt) PageSizePt(int index)
    {
        lock (Pdfium.Gate)
        {
            ObjectDisposedException.ThrowIf(_document == 0, this);
            if (Pdfium.FPDF_GetPageSizeByIndexF(_document, index, out Pdfium.SizeF size) == 0 || !(size.Width > 0 && size.Height > 0))
                throw new PdfException(PdfErrorCode.Page, $"Stránku {index + 1} nelze načíst.");
            return (size.Width, size.Height);
        }
    }

    /// <summary>Stored page rotation in 90-degree clockwise steps (0..3).</summary>
    public int GetPageRotation(int index)
    {
        lock (Pdfium.Gate)
        {
            ObjectDisposedException.ThrowIf(_document == 0, this);
            nint page = Pdfium.FPDF_LoadPage(_document, index);
            if (page == 0) throw new PdfException(PdfErrorCode.Page, $"Stránku {index + 1} nelze načíst.");
            try { return Pdfium.FPDFPage_GetRotation(page) & 3; }
            finally { Pdfium.FPDF_ClosePage(page); }
        }
    }

    /// <summary>Renders a small 24-bit BMP thumbnail fitting inside <paramref name="maxSidePx"/>.</summary>
    public byte[] RenderThumbnailBmp(int index, int maxSidePx = 220)
    {
        maxSidePx = Math.Clamp(maxSidePx, 32, 800);
        lock (Pdfium.Gate)
        {
            var (ptW, ptH) = PageSizePt(index);
            double scale = maxSidePx / Math.Max(ptW, ptH);
            int width = Math.Max(1, (int)Math.Round(ptW * scale));
            int height = Math.Max(1, (int)Math.Round(ptH * scale));
            int stride = (int)Stride(width);
            byte[] bmp = GC.AllocateUninitializedArray<byte>(checked(HeaderBytes + stride * height), pinned: true);
            WriteHeader(bmp, width, height, 96);
            nint page = Pdfium.FPDF_LoadPage(_document, index), bitmap = 0;
            if (page == 0) throw new PdfException(PdfErrorCode.Page, $"Stránku {index + 1} nelze načíst.");
            try
            {
                bitmap = Pdfium.FPDFBitmap_CreateEx(width, height, BitmapBgr, Marshal.UnsafeAddrOfPinnedArrayElement(bmp, HeaderBytes), stride);
                if (bitmap == 0) throw new PdfException(PdfErrorCode.Page, $"Pro stránku {index + 1} nelze vytvořit náhled.");
                Pdfium.FPDFBitmap_FillRect(bitmap, 0, 0, width, height, 0xFFFFFFFF);
                Pdfium.FPDF_RenderPageBitmap(bitmap, page, 0, 0, width, height, 0, RenderAnnotations);
                Pdfium.FPDF_FFLDraw(_form, bitmap, page, 0, 0, width, height, 0, RenderAnnotations);
            }
            finally
            {
                if (bitmap != 0) Pdfium.FPDFBitmap_Destroy(bitmap);
                Pdfium.FPDF_ClosePage(page);
            }
            return bmp;
        }
    }

    /// <summary>Extracts Unicode text from one page (preserving Czech diacritics).</summary>
    public string ExtractPageText(int index)
    {
        lock (Pdfium.Gate)
        {
            ObjectDisposedException.ThrowIf(_document == 0, this);
            nint page = Pdfium.FPDF_LoadPage(_document, index);
            if (page == 0) throw new PdfException(PdfErrorCode.Page, $"Stránku {index + 1} nelze načíst.");
            nint textPage = 0;
            try
            {
                textPage = Pdfium.FPDFText_LoadPage(page);
                if (textPage == 0) return "";
                int count = Pdfium.FPDFText_CountChars(textPage);
                if (count <= 0) return "";
                var buffer = new ushort[count + 1];
                int written = Pdfium.FPDFText_GetText(textPage, 0, count, buffer);
                if (written <= 1) return "";
                int len = written - 1; // exclude trailing NUL
                while (len > 0 && buffer[len - 1] == 0) len--;
                return new string(MemoryMarshal.Cast<ushort, char>(buffer.AsSpan(0, len)));
            }
            finally
            {
                if (textPage != 0) Pdfium.FPDFText_ClosePage(textPage);
                Pdfium.FPDF_ClosePage(page);
            }
        }
    }

    /// <summary>Writes a PDFium document as a clean non-incremental PDF copy (also removes password protection).</summary>
    internal static void SaveCopy(nint document, Stream output)
    {
        Exception? failure = null;
        Pdfium.WriteBlock write = (_, data, size) =>
        {
            try
            {
                if (output.Length + size > PdfLimits.MaxFileBytes) throw new PdfException(PdfErrorCode.TooLarge, "Výsledné PDF by mělo víc než 1 GB, to je nad limitem.");
                byte[] block = new byte[size];
                Marshal.Copy(data, block, 0, block.Length);
                output.Write(block);
                return 1;
            }
            catch (Exception e) { failure ??= e; return 0; }
        };
        var file = new Pdfium.FileWrite { Version = 1, WriteBlock = Marshal.GetFunctionPointerForDelegate(write) };
        int saved;
        lock (Pdfium.Gate) saved = Pdfium.FPDF_SaveAsCopy(document, ref file, 2);
        GC.KeepAlive(write);
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        if (saved == 0) throw new PdfException(PdfErrorCode.Write, "Výsledné PDF nelze zapsat.");
    }

    private static PdfException Failure(uint error, bool hasPassword) => error switch
    {
        2 => new(PdfErrorCode.Read, "Soubor nelze přečíst."),
        4 => new(PdfErrorCode.Password, hasPassword ? "Zadané heslo pro PDF není správné." : "PDF je chráněné heslem. Zadejte heslo k otevření."),
        5 => new(PdfErrorCode.UnsupportedSecurity, "PDF používá nepodporované zabezpečení."),
        _ => new(PdfErrorCode.NotPdf, "Soubor není platné PDF nebo je poškozený."),
    };

    public void Dispose()
    {
        lock (Pdfium.Gate)
        {
            if (_form != 0) Pdfium.FPDFDOC_ExitFormFillEnvironment(_form);
            if (_document != 0) Pdfium.FPDF_CloseDocument(_document);
            Marshal.FreeHGlobal(_formInfo); Marshal.FreeHGlobal(_access);
            _form = _document = _formInfo = _access = 0;
        }
        _stream.Dispose();
        GC.KeepAlive(_read);
    }
}
