using System.Security.Cryptography;

namespace RadimHub.PdfProcessing;

public sealed record PdfExtractionOptions
{
    public const int LargestMinSize = 10_000;
    /// <summary>Images with a side shorter than this many pixels are skipped; 1 keeps all.</summary>
    public int MinSize { get; init; } = 100;
    /// <summary>Optional in-memory passwords keyed by file path; never persisted.</summary>
    public IReadOnlyDictionary<string, string>? Passwords { get; init; }

    internal void Validate()
    {
        if (MinSize is < 1 or > LargestMinSize) throw new ArgumentOutOfRangeException(nameof(MinSize), MinSize, $"Nejmenší velikost musí být 1 až {LargestMinSize} px.");
    }
}

/// <summary>
/// Saves the images stored in PDF files: a JPEG with its original bytes, everything else as PNG. An image used repeatedly in
/// one PDF is saved once. The rules of <see cref="PdfBatch"/> apply to failures, cancellation, progress and existing files.
/// </summary>
public static class PdfExtraction
{
    public static Task<PdfBatchResult> RunAsync(IReadOnlyList<string> sources, string folder, PdfExtractionOptions options,
        IProgress<PdfBatchProgress>? progress = null, CancellationToken cancellation = default)
    {
        options.Validate();
        return Task.Run(async () =>
        {
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var results = new List<PdfFileResult>(sources.Count);
            for (int i = 0; i < sources.Count; i++) results.Add(await FileAsync(i, sources[i], folder, options, taken, progress, cancellation));
            return new PdfBatchResult(folder, results.Any(f => f.State == PdfFileState.Canceled), results);
        }, CancellationToken.None);
    }

    private static async Task<PdfFileResult> FileAsync(int index, string source, string folder, PdfExtractionOptions options, HashSet<string> taken,
        IProgress<PdfBatchProgress>? progress, CancellationToken cancellation)
    {
        var outputs = new List<string>();
        var seen = new HashSet<string>();
        int pages = 0, done = 0, small = 0, unreadable = 0;
        var state = PdfFileState.Completed;
        PdfException? failure = null;
        string stem = Path.GetFileNameWithoutExtension(source);
        try
        {
            if (cancellation.IsCancellationRequested) state = PdfFileState.Canceled;
            else
            {
                string? pwd = null;
                options.Passwords?.TryGetValue(source, out pwd);
                using var pdf = new PdfDocument(source, pwd);
                pages = pdf.PageCount;
                Report(PdfFileState.Running);
                for (; done < pages && state == PdfFileState.Completed; done++, Report(PdfFileState.Running))
                {
                    using var images = pdf.OpenImages(done);
                    for (int n = 0; n < images.Count; n++)
                    {
                        if (cancellation.IsCancellationRequested) { state = PdfFileState.Canceled; break; }
                        var (width, height) = images.Size(n);
                        if (width > 0 && height > 0 && Math.Min(width, height) < options.MinSize) { small++; continue; }
                        if (images.Read(n) is not { } picture) { unreadable++; continue; }
                        if (!seen.Add($"{picture.Width}x{picture.Height}:{Convert.ToHexString(SHA256.HashData(picture.Jpeg ?? picture.Pixels))}")) continue;
                        string target = Path.Combine(folder, OutputFile.Unique($"{stem}_{outputs.Count + 1}", picture.Jpeg is null ? ".png" : ".jpg", taken));
                        await OutputFile.WriteAsync(target, "Obrázek", output =>
                        {
                            if (picture.Jpeg is { } jpeg) output.Write(jpeg);
                            else PngWriter.Write(output, picture.Pixels, picture.Width, picture.Height, picture.Transparent);
                            return Task.CompletedTask;
                        });
                        outputs.Add(target);
                    }
                }
            }
            // One bad image does not lose the others, but the file must not look complete.
            if (unreadable > 0) throw new PdfException(PdfErrorCode.Page, $"Obrázky, které nelze přečíst: {unreadable}.");
        }
        catch (Exception e) { failure = PdfException.From(e); state = PdfFileState.Failed; }
        string? note = small > 0 ? $"menších než {options.MinSize} px vynecháno: {small}" : null;
        Report(state);
        return new(source, state, pages, outputs, failure?.Code, failure?.Message, note);

        void Report(PdfFileState current) => progress?.Report(new(index, current, done, pages, failure?.Message, outputs.Count,
            current == PdfFileState.Running ? null : small > 0 ? $"menších než {options.MinSize} px vynecháno: {small}" : null));
    }
}
