using System.Runtime.InteropServices;
using RadimHub.ImageProcessing;

namespace RadimHub.PdfProcessing;

/// <summary>ByImage: the page is as large as the image. A4: the image is centered inside the margins, the page is turned by the image.</summary>
public enum PdfPageSize { ByImage, A4 }

public sealed record PdfCompositionOptions
{
    public const int MaxMargin = 50;
    /// <summary>True puts all sources in one PDF, false makes one PDF of each.</summary>
    public bool OnePdf { get; init; } = true;
    public PdfPageSize PageSize { get; init; } = PdfPageSize.A4;
    /// <summary>Margin of an A4 page in millimetres.</summary>
    public int Margin { get; init; } = 10;
    /// <summary>File name of the common PDF without the extension; null takes the name of the first source.</summary>
    public string? Name { get; init; }
    /// <summary>Optional in-memory passwords keyed by file path; never persisted.</summary>
    public IReadOnlyDictionary<string, string>? Passwords { get; init; }

    internal void Validate()
    {
        if (Margin is < 0 or > MaxMargin) throw new ArgumentOutOfRangeException(nameof(Margin), Margin, $"Okraj musí být 0 až {MaxMargin} mm.");
        if (Name is not null && !IsName(Name)) throw new ArgumentException("Název PDF obsahuje nepovolené znaky.", nameof(Name));
    }

    public static bool IsName(string name)
    {
        string trimmed = name.Trim();
        return trimmed.Length is > 0 and <= 120 && !trimmed.EndsWith('.') && trimmed.IndexOfAny(['\\', '/', ':', '*', '?', '"', '<', '>', '|']) < 0 && !trimmed.Any(char.IsControl);
    }
}

/// <summary>
/// Joins images and PDF files in the given order. Pages of a PDF are copied as they are; an RGB or gray JPEG keeps its original
/// bytes. When one source fails, no common PDF is created, so nothing can be missing in it unnoticed.
/// </summary>
public static class PdfComposition
{
    private static readonly string[] ImageExtensions = [".jpg", ".jpeg", ".jpe", ".jfif", ".png", ".webp", ".avif", ".tif", ".tiff", ".bmp", ".gif"];

    /// <summary>Usable image files as a filter of a file dialog.</summary>
    public static string ImagePattern { get; } = string.Join(';', ImageExtensions.Select(extension => "*" + extension));
    public static bool IsPdf(string path) => Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase);
    public static bool IsImage(string path) => ImageExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>The number of pages and a short description of a source, checked without composing it.</summary>
    /// <exception cref="PdfException">The file cannot be used.</exception>
    public static (int Pages, string Details) Inspect(string path, string? password = null)
    {
        if (IsPdf(path))
        {
            using var pdf = new PdfDocument(path, password);
            return (pdf.PageCount, Note(pdf) ?? "");
        }
        var image = SourceImage.Load(path, decode: false).GetAwaiter().GetResult();
        return (1, $"{image.Width} × {image.Height} px{(image.Note is null ? "" : ", " + image.Note)}");
    }

    public static Task<PdfBatchResult> RunAsync(IReadOnlyList<string> sources, string folder, PdfCompositionOptions options,
        IProgress<PdfBatchProgress>? progress = null, CancellationToken cancellation = default)
    {
        options.Validate();
        return Task.Run(() => new Run(sources, folder, options, progress, cancellation).ExecuteAsync(), CancellationToken.None);
    }

    private static string? Note(PdfDocument pdf)
    {
        string text = string.Join(", ", new[] { pdf.HasForm ? "pole formuláře už nepůjdou upravit" : null, pdf.HasBookmarks ? "bez záložek" : null }.OfType<string>());
        return text.Length > 0 ? text : null;
    }

    private sealed class Run(IReadOnlyList<string> sources, string folder, PdfCompositionOptions options, IProgress<PdfBatchProgress>? progress, CancellationToken cancellation)
    {
        private readonly PdfFileResult[] _results = [.. sources.Select(s => new PdfFileResult(s, PdfFileState.Canceled, 0, []))];
        private readonly HashSet<string> _taken = new(StringComparer.OrdinalIgnoreCase);

        public async Task<PdfBatchResult> ExecuteAsync()
        {
            if (options.OnePdf) await OneAsync(); else await EachAsync();
            for (int i = 0; i < _results.Length; i++) Report(i, _results[i].State, _results[i].PageCount);
            return new(folder, _results.Any(f => f.State == PdfFileState.Canceled), _results);
        }

        private async Task OneAsync()
        {
            if (sources.Count == 0) return;
            string target = Path.Combine(folder, OutputFile.Unique(options.Name?.Trim() ?? Path.GetFileNameWithoutExtension(sources[0]), ".pdf", _taken));
            using var output = new NewDocument();
            long bytes = 0;
            for (int i = 0; i < sources.Count; i++)
            {
                if (cancellation.IsCancellationRequested) { SetAll(PdfFileState.Canceled); return; }
                await AppendAsync(output, i);
                // The pages stay in memory until the file is saved.
                if (_results[i].State != PdfFileState.Failed && (bytes += new FileInfo(sources[i]).Length) > PdfLimits.MaxFileBytes)
                    Set(i, PdfFileState.Failed, new(PdfErrorCode.TooLarge, "Soubory mají dohromady víc než 1 GB, to je nad limitem jednoho PDF."));
            }
            if (cancellation.IsCancellationRequested) { SetAll(PdfFileState.Canceled); return; }
            if (_results.Any(r => r.State == PdfFileState.Failed)) { SetAll(PdfFileState.Skipped); return; }
            try { await SaveAsync(output, target); }
            catch (Exception error)
            {
                var known = PdfException.From(error);
                for (int i = 0; i < _results.Length; i++) Set(i, PdfFileState.Failed, known);
                return;
            }
            for (int i = 0; i < _results.Length; i++) _results[i] = _results[i] with { State = PdfFileState.Completed, Outputs = [target] };
        }

        private void SetAll(PdfFileState state)
        {
            for (int i = 0; i < _results.Length; i++) if (_results[i].State != PdfFileState.Failed) _results[i] = _results[i] with { State = state };
        }

        private async Task EachAsync()
        {
            for (int i = 0; i < sources.Count && !cancellation.IsCancellationRequested; i++)
            {
                string source = sources[i], target = Path.Combine(folder, OutputFile.Unique(Path.GetFileNameWithoutExtension(source), ".pdf", _taken));
                try
                {
                    if (IsPdf(source))
                    {
                        string? pwd = null;
                        options.Passwords?.TryGetValue(source, out pwd);
                        int pages;
                        using (var pdf = new PdfDocument(source, pwd)) pages = pdf.PageCount;
                        Report(i, PdfFileState.Running, pages);
                        if (string.IsNullOrEmpty(pwd))
                        {
                            await OutputFile.WriteAsync(target, "PDF", async output => { await using var input = File.OpenRead(source); await input.CopyToAsync(output); });
                            _results[i] = new(source, PdfFileState.Completed, pages, [target], Note: "zkopírováno beze změny");
                        }
                        else
                        {
                            using var unlocked = new NewDocument();
                            using (var pdf = new PdfDocument(source, pwd)) unlocked.Append(pdf);
                            await SaveAsync(unlocked, target);
                            _results[i] = new(source, PdfFileState.Completed, pages, [target], Note: "uloženo bez hesla");
                        }
                    }
                    else
                    {
                        using var output = new NewDocument();
                        await AppendAsync(output, i);
                        if (_results[i].State == PdfFileState.Failed) continue;
                        await SaveAsync(output, target);
                        _results[i] = _results[i] with { State = PdfFileState.Completed, Outputs = [target] };
                    }
                    Report(i, PdfFileState.Completed, _results[i].PageCount);
                }
                catch (Exception error) { Set(i, PdfFileState.Failed, PdfException.From(error)); }
            }
        }

        /// <summary>Adds the pages of one source; a failure is written to its result.</summary>
        private async Task AppendAsync(NewDocument output, int index)
        {
            string source = sources[index];
            try
            {
                Report(index, PdfFileState.Running, 0);
                if (IsPdf(source))
                {
                    string? pwd = null;
                    options.Passwords?.TryGetValue(source, out pwd);
                    using var pdf = new PdfDocument(source, pwd);
                    output.Append(pdf);
                    _results[index] = new(source, PdfFileState.Running, pdf.PageCount, [], Note: Note(pdf));
                }
                else
                {
                    var image = await SourceImage.Load(source, decode: true);
                    output.Append(image, options);
                    _results[index] = new(source, PdfFileState.Running, 1, [], Note: image.Note);
                }
                Report(index, PdfFileState.Running, _results[index].PageCount);
            }
            catch (Exception error) { Set(index, PdfFileState.Failed, PdfException.From(error)); }
        }

        private static Task SaveAsync(NewDocument output, string target) => OutputFile.WriteAsync(target, "PDF", file =>
        {
            output.Save(file);
            return Task.CompletedTask;
        });

        private void Set(int index, PdfFileState state, PdfException error)
        {
            _results[index] = _results[index] with { State = state, Code = error.Code, Error = error.Message, Outputs = [] };
            Report(index, state, _results[index].PageCount);
        }

        private void Report(int index, PdfFileState state, int pages) =>
            progress?.Report(new(index, state, _results[index].State == PdfFileState.Canceled ? 0 : pages, pages, _results[index].Error, 0, _results[index].Note));
    }

    /// <summary>The new PDF in memory.</summary>
    private sealed class NewDocument : IDisposable
    {
        private const double Millimetre = 72 / 25.4, LargestPage = 14400, SmallestPage = 3;
        private nint _document;
        private int _pages;

        public NewDocument()
        {
            Pdfium.EnsureInitialized();
            lock (Pdfium.Gate) _document = Pdfium.FPDF_CreateNewDocument();
            if (_document == 0) throw new PdfException(PdfErrorCode.Unexpected, "Nové PDF nelze vytvořit.");
        }

        private void Reserve(int pages)
        {
            if (_pages + pages > PdfLimits.MaxPages) throw new PdfException(PdfErrorCode.TooLarge, $"Výsledné PDF by mělo víc než {PdfLimits.MaxPages} stran, to je nad limitem.");
        }

        public void Append(PdfDocument source)
        {
            Reserve(source.PageCount);
            source.ImportInto(_document, _pages);
            _pages += source.PageCount;
        }

        public void Append(SourceImage image, PdfCompositionOptions options)
        {
            Reserve(1);
            bool turned = image.Orientation >= 5;
            double w = turned ? image.Height : image.Width, h = turned ? image.Width : image.Height; // as seen
            double pageWidth, pageHeight, scale, left = 0, bottom = 0;
            if (options.PageSize == PdfPageSize.ByImage)
            {
                // A real resolution of a scan gives its real size; screen values such as 72 or 96 say nothing about it.
                scale = 72 / (image.Dpi is >= 100 and <= 2400 ? image.Dpi : 150);
                scale = Math.Min(scale, LargestPage / Math.Max(w, h));
                scale = Math.Max(scale, SmallestPage / Math.Min(w, h));
                (pageWidth, pageHeight) = (w * scale, h * scale);
                if (Math.Max(pageWidth, pageHeight) > LargestPage + 1) throw new PdfException(PdfErrorCode.TooLarge, "Obrázek je na stránku PDF příliš úzký a dlouhý.");
            }
            else
            {
                (pageWidth, pageHeight) = w > h ? (297 * Millimetre, 210 * Millimetre) : (210 * Millimetre, 297 * Millimetre);
                double margin = options.Margin * Millimetre;
                // A small image is not enlarged over 96 DPI, where it would only get blurred.
                scale = Math.Min(.75, Math.Min((pageWidth - 2 * margin) / w, (pageHeight - 2 * margin) / h));
                (left, bottom) = ((pageWidth - w * scale) / 2, (pageHeight - h * scale) / 2);
            }
            w *= scale; h *= scale;
            // The unit square of the image, turned and mirrored by its EXIF orientation, on the page.
            var (a, b, c, d, e, f) = image.Orientation switch
            {
                2 => (-w, 0d, 0d, h, w, 0d),
                3 => (-w, 0d, 0d, -h, w, h),
                4 => (w, 0d, 0d, -h, 0d, h),
                5 => (0d, -h, -w, 0d, w, h),
                6 => (0d, -h, w, 0d, 0d, h),
                7 => (0d, h, w, 0d, 0d, 0d),
                8 => (0d, h, -w, 0d, w, 0d),
                _ => (w, 0d, 0d, h, 0d, 0d)
            };
            var matrix = new Pdfium.Matrix { A = (float)a, B = (float)b, C = (float)c, D = (float)d, E = (float)(e + left), F = (float)(f + bottom) };
            lock (Pdfium.Gate)
            {
                nint page = Pdfium.FPDFPage_New(_document, _pages, pageWidth, pageHeight), item = 0;
                if (page == 0) throw new PdfException(PdfErrorCode.Unexpected, "Stránku pro obrázek nelze vytvořit.");
                try
                {
                    item = Pdfium.FPDFPageObj_NewImageObj(_document);
                    if (item == 0 || !image.PlaceIn(item) || Pdfium.FPDFPageObj_SetMatrix(item, ref matrix) == 0)
                        throw new PdfException(PdfErrorCode.Unexpected, "Obrázek nelze vložit do PDF.");
                    nint inserted = item;
                    item = 0; // the page owns it, also after a failure
                    if (Pdfium.FPDFPage_InsertObject(page, inserted) == 0 || Pdfium.FPDFPage_GenerateContent(page) == 0)
                        throw new PdfException(PdfErrorCode.Unexpected, "Obrázek nelze vložit do PDF.");
                }
                finally
                {
                    if (item != 0) Pdfium.FPDFPageObj_Destroy(item);
                    Pdfium.FPDF_ClosePage(page);
                }
            }
            _pages++;
        }

        public void Save(FileStream output)
        {
            Exception? failure = null;
            Pdfium.WriteBlock write = (_, data, size) =>
            {
                // An exception must not cross native frames.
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
            lock (Pdfium.Gate) saved = Pdfium.FPDF_SaveAsCopy(_document, ref file, 2);
            GC.KeepAlive(write);
            if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            if (saved == 0) throw new PdfException(PdfErrorCode.Write, "Výsledné PDF nelze zapsat.");
        }

        public void Dispose()
        {
            lock (Pdfium.Gate)
            {
                if (_document != 0) Pdfium.FPDF_CloseDocument(_document);
                _document = 0;
            }
        }
    }

    /// <summary>One image prepared for a page: the original JPEG, or pixels.</summary>
    internal sealed record SourceImage(byte[]? Jpeg, Bitmap24? Bitmap, int Width, int Height, int Orientation, double Dpi, string? Note)
    {
        private const long MaxImageBytes = 512L << 20;

        /// <param name="decode">False only checks the file and reads its size.</param>
        public static async Task<SourceImage> Load(string path, bool decode)
        {
            byte[] data;
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (stream.Length == 0) throw new PdfException(PdfErrorCode.Read, "Soubor je prázdný.");
                if (stream.Length > MaxImageBytes) throw new PdfException(PdfErrorCode.TooLarge, "Obrázek je větší než 512 MB, to je nad limitem.");
                data = new byte[stream.Length];
                await stream.ReadExactlyAsync(data);
            }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { throw new PdfException(PdfErrorCode.Read, "Soubor neexistuje.", e); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new PdfException(PdfErrorCode.Read, "Soubor nelze otevřít. Nejspíš ho používá jiný program nebo k němu chybí oprávnění.", e); }

            if (JpegHeader.Read(data) is { CanEmbed: true } jpeg)
                return new(data, null, jpeg.Width, jpeg.Height, jpeg.Orientation, jpeg.Dpi, null);

            string? note = null;
            if (Bitmap24.FirstGifFrame(data) is { } frame) { data = frame; note = "jen první snímek"; }
            var processor = new ImageProcessor();
            var inspection = await processor.InspectAsync(new MemoryStream(data, false));
            if (inspection.Image is not { } info) throw Invalid(inspection.Error!);
            if (info.FrameCount > 1) note = "jen první stránka";
            if (info.HasAlpha && info.Format != ImageFileFormat.Bmp) note = note is null ? "průhledné na bílé" : note + ", průhledné na bílé";
            if (PdfDocument.Stride(info.OrientedWidth) * info.OrientedHeight > PdfLimits.MaxPageBytes)
                throw new PdfException(PdfErrorCode.TooLarge, $"Obrázek má {info.Width} × {info.Height} px, to je nad limitem.");
            if (!decode) return new(null, null, info.OrientedWidth, info.OrientedHeight, 1, 0, note);

            if (info.FrameCount > 1)
            {
                // The conversion refuses several pages in one BMP; the preview gives the first one without loss.
                var first = await new ImagePreviewRenderer(new()).RenderAsync(path, new(ImagePreviewKind.Original) { MaxDisplayPixels = 64_000_000 });
                if (first.Png is not { } png) throw Invalid(first.Error!);
                data = png;
            }
            using var bmp = new MemoryStream();
            var result = await processor.ConvertAsync(new MemoryStream(data, false), bmp, new() { Format = ImageFileFormat.Bmp });
            if (!result.Succeeded) throw Invalid(result.Error!);
            var bitmap = Bitmap24.FromBmp(bmp.ToArray());
            return new(null, bitmap, bitmap.Width, bitmap.Height, 1, bitmap.Dpi, note);
        }

        private static PdfException Invalid(ImageProcessingError error) => new(PdfErrorCode.Read, error.Message);

        /// <summary>Gives the picture to an image object. PDFium copies the data.</summary>
        internal bool PlaceIn(nint item)
        {
            if (Jpeg is { } jpeg)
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
                    return Pdfium.FPDFImageObj_LoadJpegFileInline(0, 0, item, access) != 0;
                }
                finally { Marshal.FreeHGlobal(access); GC.KeepAlive(read); }
            }
            nint bitmap = Pdfium.FPDFBitmap_CreateEx(Width, Height, 2, Marshal.UnsafeAddrOfPinnedArrayElement(Bitmap!.Pixels, 0), (int)PdfDocument.Stride(Width));
            if (bitmap == 0) return false;
            try { return Pdfium.FPDFImageObj_SetBitmap(0, 0, item, bitmap) != 0; }
            finally { Pdfium.FPDFBitmap_Destroy(bitmap); GC.KeepAlive(Bitmap); }
        }
    }
}
