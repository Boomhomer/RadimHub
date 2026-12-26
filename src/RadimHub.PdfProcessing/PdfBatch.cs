using RadimHub.ImageProcessing;

namespace RadimHub.PdfProcessing;

/// <summary>
/// Converts PDF files to JPEG, one image per page. Pages are rendered one after another, because PDFium allows a single
/// call at a time; at most two images are encoded meanwhile. Sources are only read and no existing file is overwritten.
/// </summary>
public static class PdfBatch
{
    private const int Encoders = 2;
    /// <summary>A larger page bitmap takes both encoder slots, so two huge ones never meet in memory.</summary>
    private const long LargePageBytes = 120L << 20;

    /// <summary>Creates a new folder "Scribe_yyyy-MM-dd_HH-mm-ss" in <paramref name="parent"/>.</summary>
    public static string CreateOutputFolder(string parent, DateTime now)
    {
        string name = Path.Combine(parent, $"Scribe_{now:yyyy-MM-dd_HH-mm-ss}"), folder = name;
        for (int i = 2; Directory.Exists(folder) || File.Exists(folder); i++) folder = $"{name} ({i})";
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>
    /// A failure ends only its own file. Cancellation takes effect between pages: pages in progress are finished
    /// and the result is returned, not thrown. <paramref name="progress"/> is called from worker threads, one call at a time.
    /// </summary>
    public static Task<PdfBatchResult> RunAsync(IReadOnlyList<string> sources, string folder, PdfConversionOptions options,
        IProgress<PdfBatchProgress>? progress = null, CancellationToken cancellation = default)
    {
        options.Validate();
        return Task.Run(() => new Run(sources, folder, options, progress, cancellation).ExecuteAsync(), CancellationToken.None);
    }

    /// <summary>base.jpg, base_2.jpg, …; a name already planned in this batch gets " (2)", " (3)", …</summary>
    internal static string[] PlanNames(string source, int pages, HashSet<string> taken)
    {
        string stem = Path.GetFileNameWithoutExtension(source);
        return Enumerable.Range(1, pages).Select(page =>
        {
            string wanted = page == 1 ? stem : $"{stem}_{page}", name = wanted + ".jpg";
            for (int i = 2; !taken.Add(name); i++) name = $"{wanted} ({i}).jpg";
            return name;
        }).ToArray();
    }

    private sealed class FileRun(int index, string source)
    {
        public readonly int Index = index;
        public readonly string Source = source;
        public readonly List<Task> Pages = [];
        public string?[] Outputs = [];
        public int Done;
        public bool Canceled;
        public volatile PdfException? Error;
    }

    private sealed class Run(IReadOnlyList<string> sources, string folder, PdfConversionOptions options,
        IProgress<PdfBatchProgress>? progress, CancellationToken cancellation)
    {
        private readonly ImageProcessor _processor = new();
        private readonly ImageConversionOptions _jpeg = new() { Format = ImageFileFormat.Jpeg, Quality = options.Quality, JpegProgressive = true };
        private readonly HashSet<string> _taken = new(StringComparer.OrdinalIgnoreCase);
        private readonly SemaphoreSlim _slots = new(Encoders, Encoders);
        private readonly Lock _state = new();

        public async Task<PdfBatchResult> ExecuteAsync()
        {
            var files = new List<Task<PdfFileResult>>(sources.Count);
            try
            {
                for (int i = 0; i < sources.Count; i++)
                {
                    var file = new FileRun(i, sources[i]);
                    try { await RenderAsync(file); }
                    catch (Exception e) { Fail(file, e); }
                    finally { files.Add(FinishAsync(file)); }
                }
            }
            finally { await Task.WhenAll(files); }
            PdfFileResult[] results = files.Select(f => f.Result).ToArray();
            return new(folder, results.Any(f => f.State == PdfFileState.Canceled), results);
        }

        private async Task RenderAsync(FileRun file)
        {
            if (cancellation.IsCancellationRequested) { file.Canceled = true; return; }
            using var pdf = new PdfDocument(file.Source);
            string[] names = PlanNames(file.Source, pdf.PageCount, _taken);
            file.Outputs = new string?[names.Length];
            Report(file, PdfFileState.Running);
            for (int page = 0; page < names.Length && file.Error is null; page++)
            {
                var (width, height) = pdf.PixelSize(page, options.Dpi);
                int slots = PdfDocument.Stride(width) * height > LargePageBytes ? Encoders : 1, held = 0;
                try
                {
                    // Only this loop takes slots, so waiting for the second one cannot deadlock.
                    for (; held < slots; held++) await _slots.WaitAsync();
                    if (cancellation.IsCancellationRequested) { file.Canceled = true; return; }
                    byte[] bmp = pdf.RenderBmp(page, options.Dpi);
                    int number = page, taken = held;
                    file.Pages.Add(Task.Run(() => EncodeAsync(file, number, bmp, Path.Combine(folder, names[number]), taken)));
                    held = 0; // released by EncodeAsync
                }
                finally { if (held > 0) _slots.Release(held); }
            }
        }

        private async Task EncodeAsync(FileRun file, int page, byte[] bmp, string target, int slots)
        {
            try
            {
                await WriteAsync(bmp, target);
                lock (_state)
                {
                    file.Outputs[page] = target;
                    file.Done++;
                    Report(file, PdfFileState.Running);
                }
            }
            catch (Exception e) { Fail(file, e); }
            finally { _slots.Release(slots); }
        }

        private async Task WriteAsync(byte[] bmp, string target)
        {
            string temp = Path.Combine(folder, $"{Guid.NewGuid():N}.tmp");
            try
            {
                try
                {
                    await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        ImageConversionResult result = await _processor.ConvertAsync(new MemoryStream(bmp, false), output, _jpeg);
                        if (!result.Succeeded) throw new PdfException(PdfErrorCode.Write, $"Obrázek {Path.GetFileName(target)} nelze uložit. {result.Error!.Message}");
                        output.Flush(true);
                    }
                    File.Move(temp, target, overwrite: false);
                }
                finally { File.Delete(temp); }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                throw new PdfException(PdfErrorCode.Write, $"Obrázek {Path.GetFileName(target)} nelze uložit. {Reason(e, target)}", e);
            }
        }

        private static string Reason(Exception e, string target) => e switch
        {
            DirectoryNotFoundException => "Výstupní složka neexistuje.",
            UnauthorizedAccessException => "Do výstupní složky nelze zapisovat.",
            { HResult: unchecked((int)0x80070070) or unchecked((int)0x80070027) } => "Na disku došlo místo.",
            _ when File.Exists(target) => "Soubor s tímto názvem už existuje.",
            _ => e.Message
        };

        private async Task<PdfFileResult> FinishAsync(FileRun file)
        {
            await Task.WhenAll(file.Pages);
            PdfFileState state = file.Error is not null ? PdfFileState.Failed : file.Canceled ? PdfFileState.Canceled : PdfFileState.Completed;
            Report(file, state);
            return new(file.Source, state, file.Outputs.Length, file.Outputs.OfType<string>().ToArray(), file.Error?.Code, file.Error?.Message);
        }

        /// <summary>Any exception ends only its own file, the batch goes on.</summary>
        private void Fail(FileRun file, Exception error)
        {
            PdfException known = error switch
            {
                PdfException e => e,
                OutOfMemoryException => new(PdfErrorCode.TooLarge, "Na převod nestačí paměť. Snižte DPI nebo zavřete jiné programy.", error),
                _ => new(PdfErrorCode.Unexpected, $"Neočekávaná chyba: {error.Message}", error)
            };
            lock (_state) file.Error ??= known;
        }

        private void Report(FileRun file, PdfFileState state)
        {
            lock (_state) progress?.Report(new(file.Index, state, file.Done, file.Outputs.Length, file.Error?.Message));
        }
    }
}
