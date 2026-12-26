using System.Buffers.Binary;
using System.Runtime.InteropServices;
using RadimHub.ImageProcessing;

namespace RadimHub.PdfEngine.Probe;

/// <summary>One open PDF. The source is only read and stays locked against writing until disposal.</summary>
internal sealed class PdfFile : IDisposable
{
    public const long MaxFileBytes = 1L << 30;
    public const int MaxPages = 5000;
    private const int BitmapBgr = 2, RenderAnnotations = 1, HeaderBytes = 54;
    private readonly FileStream _stream;
    private readonly Pdfium.GetBlock _read;
    private nint _access, _formInfo, _form, _document;

    public int PageCount { get; }

    public PdfFile(string path)
    {
        Pdfium.EnsureInitialized();
        _stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        _read = Read;
        try
        {
            if (_stream.Length == 0) throw new PdfException(PdfErrorCode.NotPdf, "Soubor je prázdný.");
            if (_stream.Length > MaxFileBytes) throw new PdfException(PdfErrorCode.TooLarge, "Soubor je větší než 1 GB, to je nad limitem.");
            _access = Marshal.AllocHGlobal(Marshal.SizeOf<Pdfium.FileAccess>());
            Marshal.StructureToPtr(new Pdfium.FileAccess { Length = (uint)_stream.Length, GetBlock = Marshal.GetFunctionPointerForDelegate(_read) }, _access, false);
            lock (Pdfium.Gate)
            {
                _document = Pdfium.FPDF_LoadCustomDocument(_access, 0);
                if (_document == 0) throw Failure(Pdfium.FPDF_GetLastError());
                PageCount = Pdfium.FPDF_GetPageCount(_document);
                // Checked before the caller plans one name per page.
                if (PageCount > MaxPages) throw new PdfException(PdfErrorCode.TooLarge, $"PDF má {PageCount} stran, limit je {MaxPages}.");
                // Form fields are drawn by the form environment. Version 1 without callbacks: no actions or scripts run.
                _formInfo = Marshal.AllocHGlobal(512);
                Marshal.Copy(new byte[512], 0, _formInfo, 512);
                Marshal.WriteInt32(_formInfo, 1);
                _form = Pdfium.FPDFDOC_InitFormFillEnvironment(_document, _formInfo);
                if (_form != 0) Pdfium.FPDF_SetFormFieldHighlightAlpha(_form, 0);
            }
            if (PageCount < 1) throw new PdfException(PdfErrorCode.NotPdf, "PDF nemá žádnou stránku.");
        }
        catch { Dispose(); throw; }
    }

    /// <summary>Renders one page on white paper as a complete 24-bit BMP file in memory, the input of ImageProcessing.</summary>
    public byte[] RenderBmp(int index, int dpi)
    {
        lock (Pdfium.Gate)
        {
            if (Pdfium.FPDF_GetPageSizeByIndexF(_document, index, out Pdfium.SizeF size) == 0 || !(size.Width > 0 && size.Height > 0))
                throw new PdfException(PdfErrorCode.Page, $"Stránku {index + 1} nelze načíst.");
            // The size is checked before anything is allocated.
            double exactWidth = Math.Round(size.Width * dpi / 72d), exactHeight = Math.Round(size.Height * dpi / 72d);
            if (exactWidth > ImageProcessingLimits.DefaultMaxDimension || exactHeight > ImageProcessingLimits.DefaultMaxDimension ||
                exactWidth * exactHeight > ImageProcessingLimits.DefaultMaxPixels)
                throw new PdfException(PdfErrorCode.TooLarge, $"Stránka {index + 1} by měla {exactWidth:0} × {exactHeight:0} px, to je nad limitem. Snižte DPI.");
            int width = Math.Max(1, (int)exactWidth), height = Math.Max(1, (int)exactHeight), stride = (width * 3 + 3) & ~3;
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
                if (_form != 0) Pdfium.FPDF_FFLDraw(_form, bitmap, page, 0, 0, width, height, 0, RenderAnnotations);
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

    private static PdfException Failure(uint error) => error switch
    {
        2 => new(PdfErrorCode.File, "Soubor nelze přečíst."),
        4 => new(PdfErrorCode.Password, "PDF je chráněné heslem. Scribe hesla nepodporuje."),
        5 => new(PdfErrorCode.UnsupportedSecurity, "PDF používá nepodporované zabezpečení."),
        _ => new(PdfErrorCode.NotPdf, "Soubor není platné PDF nebo je poškozený."),
    };

    public void Dispose()
    {
        lock (Pdfium.Gate)
        {
            if (_form != 0) Pdfium.FPDFDOC_ExitFormFillEnvironment(_form);
            if (_document != 0) Pdfium.FPDF_CloseDocument(_document);
            _form = _document = 0;
        }
        Marshal.FreeHGlobal(_formInfo); Marshal.FreeHGlobal(_access);
        _formInfo = _access = 0;
        _stream.Dispose();
        GC.KeepAlive(_read);
    }
}
