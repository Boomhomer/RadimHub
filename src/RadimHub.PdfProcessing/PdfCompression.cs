using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using RadimHub.ImageProcessing;

namespace RadimHub.PdfProcessing;

/// <summary>Target quality/size profile for PDF compression (Scribe 0.4.0).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PdfCompressionPreset>))]
public enum PdfCompressionPreset { Email, Reading, Print }

public sealed record PdfCompressionOptions
{
    public PdfCompressionPreset Preset { get; init; } = PdfCompressionPreset.Reading;
    /// <summary>Optional in-memory passwords keyed by file path; never persisted.</summary>
    public IReadOnlyDictionary<string, string>? Passwords { get; init; }

    internal (int MaxDpi, int JpegQuality) Settings() => Preset switch
    {
        PdfCompressionPreset.Email => (96, 65),
        PdfCompressionPreset.Print => (220, 88),
        _ => (150, 78)
    };

    internal void Validate()
    {
        if (!Enum.IsDefined(Preset))
            throw new ArgumentOutOfRangeException(nameof(Preset), Preset, "Neznámý profil zmenšení PDF.");
    }
}

/// <summary>
/// Scribe 0.4.0: compresses embedded opaque images inside PDF files according to the chosen preset (Email / Reading / Print).
/// Images with transparency are skipped so transparency is never broken. When the result is not smaller than the original,
/// an exact copy of the original is kept and reported clearly.
/// </summary>
public static class PdfCompression
{
    private const int ImageObject = 3, MinSidePx = 32, HeaderBytes = 54;
    private static readonly CultureInfo Czech = CultureInfo.GetCultureInfo("cs-CZ");

    public static Task<PdfBatchResult> RunAsync(IReadOnlyList<string> sources, string folder, PdfCompressionOptions options,
        IProgress<PdfBatchProgress>? progress = null, CancellationToken cancellation = default)
    {
        options.Validate();
        return Task.Run(async () =>
        {
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var results = new List<PdfFileResult>(sources.Count);
            var processor = new ImageProcessor();
            for (int i = 0; i < sources.Count; i++)
                results.Add(await CompressFileAsync(i, sources[i], folder, options, processor, taken, progress, cancellation));
            return new PdfBatchResult(folder, results.Any(f => f.State == PdfFileState.Canceled), results);
        }, CancellationToken.None);
    }

    public static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{(bytes / 1024d).ToString("0.#", Czech)} kB",
        _ => $"{(bytes / (1024d * 1024)).ToString("0.00", Czech)} MB"
    };

    private static async Task<PdfFileResult> CompressFileAsync(int index, string source, string folder, PdfCompressionOptions options,
        ImageProcessor processor, HashSet<string> taken, IProgress<PdfBatchProgress>? progress, CancellationToken cancellation)
    {
        int pages = 0, done = 0, recompressed = 0, skippedTransparent = 0;
        var state = PdfFileState.Completed;
        PdfException? failure = null;
        string? note = null;
        var outputs = new List<string>();

        try
        {
            if (cancellation.IsCancellationRequested)
            {
                state = PdfFileState.Canceled;
            }
            else
            {
                long originalBytes = new FileInfo(source).Length;
                string? pwd = null;
                options.Passwords?.TryGetValue(source, out pwd);
                using var src = new PdfDocument(source, pwd);
                pages = src.PageCount;
                bool unlocked = src.WasPasswordProtected;
                progress?.Report(new(index, PdfFileState.Running, 0, pages));

                var (maxDpi, quality) = options.Settings();
                nint workDoc;
                lock (Pdfium.Gate) workDoc = Pdfium.FPDF_CreateNewDocument();
                if (workDoc == 0) throw new PdfException(PdfErrorCode.Unexpected, "Nové PDF nelze vytvořit.");
                byte[] candidateBytes;
                try
                {
                    src.ImportInto(workDoc, 0);
                    for (int p = 0; p < pages; p++)
                    {
                        if (cancellation.IsCancellationRequested) { state = PdfFileState.Canceled; break; }
                        var (changed, skippedAlpha) = await CompressPageAsync(workDoc, p, maxDpi, quality, processor, cancellation);
                        recompressed += changed;
                        skippedTransparent += skippedAlpha;
                        done = p + 1;
                        progress?.Report(new(index, PdfFileState.Running, done, pages));
                    }
                    if (state != PdfFileState.Canceled)
                    {
                        using var ms = new MemoryStream();
                        if (recompressed > 0)
                        {
                            // Re-importing into a clean document drops replaced/orphaned image streams from the output PDF.
                            nint cleanDoc;
                            lock (Pdfium.Gate) cleanDoc = Pdfium.FPDF_CreateNewDocument();
                            if (cleanDoc == 0) throw new PdfException(PdfErrorCode.Unexpected, "Nové PDF nelze vytvořit.");
                            try
                            {
                                lock (Pdfium.Gate)
                                {
                                    if (Pdfium.FPDF_ImportPagesByIndex(cleanDoc, workDoc, null, 0, 0) == 0)
                                        throw new PdfException(PdfErrorCode.Page, "Stránky PDF nelze převzít.");
                                }
                                PdfDocument.SaveCopy(cleanDoc, ms);
                            }
                            finally
                            {
                                lock (Pdfium.Gate) Pdfium.FPDF_CloseDocument(cleanDoc);
                            }
                        }
                        else
                        {
                            PdfDocument.SaveCopy(workDoc, ms);
                        }
                        candidateBytes = ms.ToArray();
                    }
                    else candidateBytes = [];
                }
                finally
                {
                    lock (Pdfium.Gate) Pdfium.FPDF_CloseDocument(workDoc);
                }

                if (state == PdfFileState.Completed)
                {
                    string target = Path.Combine(folder, OutputFile.Unique(Path.GetFileNameWithoutExtension(source), ".pdf", taken));
                    long savedBytes = candidateBytes.Length;
                    bool smaller = recompressed > 0 && savedBytes < originalBytes;
                    if (smaller || unlocked)
                    {
                        await OutputFile.WriteAsync(target, "PDF", output =>
                        {
                            output.Write(candidateBytes);
                            return Task.CompletedTask;
                        });
                        if (smaller)
                        {
                            int pct = (int)Math.Round((1d - (double)savedBytes / originalBytes) * 100);
                            note = $"{FormatSize(originalBytes)} → {FormatSize(savedBytes)} (−{Math.Max(1, pct)} %)";
                        }
                        else
                        {
                            note = $"{FormatSize(originalBytes)} → {FormatSize(savedBytes)} (uloženo bez hesla)";
                        }
                    }
                    else
                    {
                        await OutputFile.WriteAsync(target, "PDF", async output =>
                        {
                            await using var input = File.OpenRead(source);
                            await input.CopyToAsync(output, cancellation);
                        });
                        note = $"{FormatSize(originalBytes)} (bez úspory, ponechán originál)";
                    }
                    if (skippedTransparent > 0)
                        note += $", průhledných obrázků vynecháno: {skippedTransparent}";
                    outputs.Add(target);
                }
            }
        }
        catch (OperationCanceledException) { state = PdfFileState.Canceled; }
        catch (Exception e) { failure = PdfException.From(e); state = PdfFileState.Failed; }

        progress?.Report(new(index, state, done, pages, failure?.Message, outputs.Count, note));
        return new(source, state, pages, outputs, failure?.Code, failure?.Message, note);
    }

    private static async Task<(int Changed, int SkippedTransparent)> CompressPageAsync(nint doc, int pageIndex, int maxDpi, int quality,
        ImageProcessor processor, CancellationToken cancellation)
    {
        int changed = 0, skippedTransparent = 0;
        var candidates = new List<(nint ImageObj, byte[] Bmp, int TargetW, int TargetH)>();

        nint page;
        lock (Pdfium.Gate) page = Pdfium.FPDF_LoadPage(doc, pageIndex);
        if (page == 0) return (0, 0);
        try
        {
            lock (Pdfium.Gate)
            {
                int count = Pdfium.FPDFPage_CountObjects(page);
                for (int i = 0; i < count; i++)
                {
                    nint item = Pdfium.FPDFPage_GetObject(page, i);
                    if (item == 0 || Pdfium.FPDFPageObj_GetType(item) != ImageObject) continue;
                    if (Pdfium.FPDFImageObj_GetImagePixelSize(item, out uint natW, out uint natH) == 0) continue;
                    if (natW < MinSidePx || natH < MinSidePx) continue;
                    if (natW > 16384 || natH > 16384 || (long)natW * natH * 4 > PdfLimits.MaxPageBytes) continue;

                    // Compute target pixel dimensions from the image's placed bounds on the page first.
                    int targetW = (int)natW, targetH = (int)natH;
                    if (Pdfium.FPDFPageObj_GetBounds(item, out float left, out float bottom, out float right, out float top) != 0)
                    {
                        float ptW = Math.Abs(right - left), ptH = Math.Abs(top - bottom);
                        if (ptW > 2 && ptH > 2)
                        {
                            int dpiW = Math.Max(MinSidePx, (int)Math.Round(ptW * maxDpi / 72d));
                            int dpiH = Math.Max(MinSidePx, (int)Math.Round(ptH * maxDpi / 72d));
                            targetW = Math.Min((int)natW, dpiW);
                            targetH = Math.Min((int)natH, dpiH);
                        }
                    }

                    // Temporarily render upright at natural pixel size so Reading (150 DPI) and Print (220 DPI) keep full detail, then restore the exact matrix.
                    bool hasMatrix = Pdfium.FPDFPageObj_GetMatrix(item, out Pdfium.Matrix savedMatrix) != 0;
                    nint bitmap = 0;
                    try
                    {
                        if (hasMatrix)
                        {
                            var upright = new Pdfium.Matrix { A = natW, D = natH };
                            Pdfium.FPDFPageObj_SetMatrix(item, ref upright);
                        }
                        bitmap = Pdfium.FPDFImageObj_GetRenderedBitmap(doc, page, item);
                    }
                    finally
                    {
                        if (hasMatrix) Pdfium.FPDFPageObj_SetMatrix(item, ref savedMatrix);
                    }
                    if (bitmap == 0) continue;
                    try
                    {
                        byte[]? bmp = ExtractOpaqueBmp(bitmap, out int bw, out int bh, out bool transparent);
                        if (transparent) { skippedTransparent++; continue; }
                        if (bmp is null || bw < MinSidePx || bh < MinSidePx) continue;
                        candidates.Add((item, bmp, Math.Min(bw, targetW), Math.Min(bh, targetH)));
                    }
                    finally { Pdfium.FPDFBitmap_Destroy(bitmap); }
                }
            }

            bool modified = false;
            foreach (var (imageObj, bmp, targetW, targetH) in candidates)
            {
                cancellation.ThrowIfCancellationRequested();
                var opts = new ImageConversionOptions
                {
                    Format = ImageFileFormat.Jpeg,
                    Quality = quality,
                    JpegProgressive = false,
                    Resize = new ImageResizeOptions
                    {
                        Mode = ImageResizeMode.Fit,
                        Width = targetW,
                        Height = targetH,
                        AllowUpscale = false
                    }
                };
                using var jpegStream = new MemoryStream();
                var res = await processor.ConvertAsync(new MemoryStream(bmp, false), jpegStream, opts, cancellation).ConfigureAwait(false);
                if (!res.Succeeded) continue;
                byte[] jpeg = jpegStream.ToArray();
                if (jpeg.Length < 4 || jpeg[0] != 0xFF || jpeg[1] != 0xD8) continue;

                lock (Pdfium.Gate)
                {
                    if (ReplaceImageWithJpeg(page, imageObj, jpeg))
                    {
                        changed++;
                        modified = true;
                    }
                }
            }

            if (modified)
            {
                lock (Pdfium.Gate) Pdfium.FPDFPage_GenerateContent(page);
            }
        }
        finally
        {
            lock (Pdfium.Gate) Pdfium.FPDF_ClosePage(page);
        }
        return (changed, skippedTransparent);
    }

    private static bool ReplaceImageWithJpeg(nint page, nint imageObj, byte[] jpeg)
    {
        Pdfium.GetBlock read = (_, position, buffer, size) =>
        {
            if ((long)position + size > jpeg.Length) return 0;
            Marshal.Copy(jpeg, (int)position, buffer, (int)size);
            return 1;
        };
        nint access = Marshal.AllocHGlobal(Marshal.SizeOf<Pdfium.FileAccess>());
        try
        {
            Marshal.StructureToPtr(new Pdfium.FileAccess { Length = (uint)jpeg.Length, GetBlock = Marshal.GetFunctionPointerForDelegate(read) }, access, false);
            return Pdfium.FPDFImageObj_LoadJpegFileInline(ref page, 1, imageObj, access) != 0;
        }
        finally { Marshal.FreeHGlobal(access); GC.KeepAlive(read); }
    }

    private static byte[]? ExtractOpaqueBmp(nint bitmap, out int width, out int height, out bool transparent)
    {
        transparent = false;
        const int bgr = 2, bgrx = 3, bgra = 4;
        int format = Pdfium.FPDFBitmap_GetFormat(bitmap);
        int stride = Pdfium.FPDFBitmap_GetStride(bitmap);
        nint buffer = Pdfium.FPDFBitmap_GetBuffer(bitmap);
        width = Pdfium.FPDFBitmap_GetWidth(bitmap);
        height = Pdfium.FPDFBitmap_GetHeight(bitmap);
        if (format is not (bgr or bgrx or bgra) || buffer == 0 || width < 1 || height < 1) return null;

        int dstStride = (int)PdfDocument.Stride(width);
        byte[] bmp = GC.AllocateUninitializedArray<byte>(checked(HeaderBytes + dstStride * height));
        bmp.AsSpan(0, HeaderBytes).Clear();
        bmp[0] = (byte)'B'; bmp[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(2), bmp.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(10), HeaderBytes);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(18), width);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(22), -height);
        bmp[26] = 1; bmp[28] = 24;

        byte[] row = new byte[stride];
        int pxSize = format == bgr ? 3 : 4;
        for (int y = 0; y < height; y++)
        {
            Marshal.Copy(buffer + (nint)y * stride, row, 0, stride);
            int dstOff = HeaderBytes + y * dstStride;
            for (int x = 0, srcOff = 0; x < width; x++, srcOff += pxSize, dstOff += 3)
            {
                if (format == bgra && row[srcOff + 3] != 255)
                {
                    transparent = true;
                    return null;
                }
                bmp[dstOff] = row[srcOff];
                bmp[dstOff + 1] = row[srcOff + 1];
                bmp[dstOff + 2] = row[srcOff + 2];
            }
        }
        return bmp;
    }
}
