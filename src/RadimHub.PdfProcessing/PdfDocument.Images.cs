using System.Runtime.InteropServices;
using System.Text;

namespace RadimHub.PdfProcessing;

public sealed partial class PdfDocument
{
    private const int ImageObject = 3, FormObject = 5, MaxNesting = 8;

    private bool _flattened;

    /// <summary>
    /// Copies all pages to another document. Copied form fields would lose their values, so a form is first turned into
    /// ordinary page content. The change stays in memory; after this call the document can only be closed.
    /// </summary>
    internal void ImportInto(nint target, int position) => ImportPagesInto(target, null, position);

    /// <summary>
    /// Copies the specified 0-based pages (or all pages when <paramref name="indices"/> is null) into <paramref name="target"/>.
    /// </summary>
    internal void ImportPagesInto(nint target, int[]? indices, int position)
    {
        lock (Pdfium.Gate)
        {
            ObjectDisposedException.ThrowIf(_document == 0, this);
            if (HasForm && !_flattened)
            {
                for (int i = 0; i < PageCount; i++)
                {
                    nint page = Pdfium.FPDF_LoadPage(_document, i);
                    if (page == 0) throw new PdfException(PdfErrorCode.Page, $"Stránku {i + 1} nelze načíst.");
                    // The form environment first draws the fields that have no stored appearance.
                    Pdfium.FORM_OnAfterLoadPage(page, _form);
                    try { if (Pdfium.FPDFPage_Flatten(page, 0) == 0) throw new PdfException(PdfErrorCode.Page, $"Pole formuláře na stránce {i + 1} nelze převést na obsah stránky."); }
                    finally { Pdfium.FORM_OnBeforeClosePage(page, _form); Pdfium.FPDF_ClosePage(page); }
                }
                _flattened = true;
            }
            if (Pdfium.FPDF_ImportPagesByIndex(target, _document, indices, (uint)(indices?.Length ?? 0), position) == 0)
                throw new PdfException(PdfErrorCode.Page, "Stránky PDF nelze převzít.");
        }
    }

    /// <summary>Opens one page to read the pictures placed on it, also inside its form objects.</summary>
    internal PageImages OpenImages(int index) => new(this, index);

    /// <summary>One picture: a complete JPEG file, or BGRA pixels when Jpeg is null.</summary>
    internal sealed record Picture(byte[]? Jpeg, byte[] Pixels, int Width, int Height, bool Transparent);

    internal sealed class PageImages : IDisposable
    {
        private readonly PdfDocument _owner;
        private readonly List<nint> _images = [];
        private nint _page;

        public PageImages(PdfDocument owner, int index)
        {
            _owner = owner;
            lock (Pdfium.Gate)
            {
                ObjectDisposedException.ThrowIf(owner._document == 0, owner);
                _page = Pdfium.FPDF_LoadPage(owner._document, index);
                if (_page == 0) throw new PdfException(PdfErrorCode.Page, $"Stránku {index + 1} nelze načíst.");
                int count = Pdfium.FPDFPage_CountObjects(_page);
                for (int i = 0; i < count; i++) Collect(Pdfium.FPDFPage_GetObject(_page, i), 0);
            }
        }

        public int Count => _images.Count;

        private void Collect(nint item, int depth)
        {
            if (item == 0) return;
            int type = Pdfium.FPDFPageObj_GetType(item);
            if (type == ImageObject) _images.Add(item);
            if (type != FormObject || depth == MaxNesting) return;
            int count = Pdfium.FPDFFormObj_CountObjects(item);
            for (int i = 0; i < count; i++) Collect(Pdfium.FPDFFormObj_GetObject(item, (uint)i), depth + 1);
        }

        /// <summary>Size in pixels; zero for an image without data.</summary>
        public (int Width, int Height) Size(int number)
        {
            lock (Pdfium.Gate)
                return Pdfium.FPDFImageObj_GetImagePixelSize(_images[number], out uint width, out uint height) != 0 ? ((int)width, (int)height) : (0, 0);
        }

        /// <summary>The picture in its own size, or null when PDFium cannot read it. A JPEG without a mask is returned as it is stored.</summary>
        public Picture? Read(int number)
        {
            var (width, height) = Size(number);
            if (width < 1 || height < 1) return null;
            lock (Pdfium.Gate)
            {
                nint image = _images[number];
                byte[]? jpeg = StoredJpeg(image);
                bool fits = width <= 32768 && height <= 32768 && (long)width * height * 4 <= PdfLimits.MaxPageBytes;
                if (!fits) return jpeg is null ? null : new(jpeg, [], width, height, false);
                // The image is drawn alone and upright in its own size, with its mask and colour space. The page is only in memory.
                var upright = new Pdfium.Matrix { A = width, D = height };
                nint bitmap = Pdfium.FPDFPageObj_SetMatrix(image, ref upright) == 0 ? 0 : Pdfium.FPDFImageObj_GetRenderedBitmap(_owner._document, _page, image);
                if (bitmap == 0) return jpeg is null ? null : new(jpeg, [], width, height, false);
                try
                {
                    byte[]? pixels = Pixels(bitmap, width, height, out bool transparent);
                    if (jpeg is not null && !transparent) return new(jpeg, [], width, height, false);
                    return pixels is null ? null : new(null, pixels, width, height, transparent);
                }
                finally { Pdfium.FPDFBitmap_Destroy(bitmap); }
            }
        }

        private static byte[]? StoredJpeg(nint image)
        {
            int filters = Pdfium.FPDFImageObj_GetImageFilterCount(image);
            if (filters < 1) return null;
            byte[] name = new byte[32];
            uint length = Pdfium.FPDFImageObj_GetImageFilter(image, filters - 1, name, (uint)name.Length);
            if (length is 0 or > 32 || Encoding.ASCII.GetString(name, 0, (int)length - 1) is not ("DCTDecode" or "DCT")) return null;
            // "Decoded" removes only the lossless filters around the JPEG.
            uint size = Pdfium.FPDFImageObj_GetImageDataDecoded(image, null, 0);
            if (size is < 4 or > int.MaxValue) return null;
            byte[] data = new byte[size];
            if (Pdfium.FPDFImageObj_GetImageDataDecoded(image, data, size) != size) return null;
            return data[0] == 0xFF && data[1] == 0xD8 ? data : null;
        }

        private static byte[]? Pixels(nint bitmap, int width, int height, out bool transparent)
        {
            transparent = false;
            const int bgr = 2, bgrx = 3, bgra = 4;
            int format = Pdfium.FPDFBitmap_GetFormat(bitmap), stride = Pdfium.FPDFBitmap_GetStride(bitmap);
            nint buffer = Pdfium.FPDFBitmap_GetBuffer(bitmap);
            if (format is not (bgr or bgrx or bgra) || buffer == 0 ||
                Pdfium.FPDFBitmap_GetWidth(bitmap) != width || Pdfium.FPDFBitmap_GetHeight(bitmap) != height) return null;
            byte[] pixels = GC.AllocateUninitializedArray<byte>(width * height * 4), row = new byte[stride];
            int size = format == bgr ? 3 : 4;
            for (int y = 0; y < height; y++)
            {
                Marshal.Copy(buffer + (nint)y * stride, row, 0, stride);
                for (int x = 0, from = 0, to = y * width * 4; x < width; x++, from += size, to += 4)
                {
                    byte alpha = format == bgra ? row[from + 3] : (byte)255;
                    (pixels[to], pixels[to + 1], pixels[to + 2], pixels[to + 3]) = (row[from], row[from + 1], row[from + 2], alpha);
                    transparent |= alpha != 255;
                }
            }
            return pixels;
        }

        public void Dispose()
        {
            lock (Pdfium.Gate)
            {
                if (_page != 0) Pdfium.FPDF_ClosePage(_page);
                _page = 0;
            }
        }
    }
}
