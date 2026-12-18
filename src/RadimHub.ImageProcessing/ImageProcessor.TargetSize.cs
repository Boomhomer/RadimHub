using System.Globalization;
using ImageMagick;

namespace RadimHub.ImageProcessing;

public sealed partial class ImageProcessor
{
    /// <summary>One spooled encoding attempt. <see cref="File"/> is null when it exceeded the output limit and was discarded.</summary>
    private sealed class TargetAttempt(TemporaryFile? file, long size, int quality, int width, int height, double scale)
    {
        internal TemporaryFile? File { get; set; } = file;
        internal long Size { get; } = size;
        internal int Quality { get; } = quality;
        internal int Width { get; } = width;
        internal int Height { get; } = height;
        internal double Scale { get; } = scale;
        internal bool OverLimit => File is null;
        internal void ReleaseFile() { File?.Dispose(); File = null; }
    }

    /// <summary>Test hook: called with the quality and scale of every encoding attempt.</summary>
    internal Action<int, double>? TargetAttemptForTest { get; init; }

    /// <summary>
    /// Encodes the finished image to the target size (see <see cref="ImageTargetSize"/>) and writes only the chosen result
    /// to <paramref name="output"/>. Every attempt spools to a temporary file (no full-file RAM copy) and cleans up on exit.
    /// </summary>
    private ImageTargetSizeReport EncodeToTarget(IMagickImage<byte> image, ImageConversionOptions options, ImageTargetSize target, Stream output,
        List<string> warnings, Action nativeWarning, EventHandler<ProgressEventArgs> progress, CancellationToken token)
    {
        int width = (int)image.Width, height = (int)image.Height;
        int attempts = 0;
        var ownedFiles = new List<TemporaryFile>();
        TargetAttempt? smallest = null;
        TargetAttempt? currentBest = null;

        void CleanupUnneeded()
        {
            TemporaryFile? keepSmallest = smallest?.File;
            TemporaryFile? keepBest = currentBest?.File;
            for (int i = ownedFiles.Count - 1; i >= 0; i--)
            {
                TemporaryFile f = ownedFiles[i];
                if (!ReferenceEquals(f, keepSmallest) && !ReferenceEquals(f, keepBest))
                {
                    f.Dispose();
                    ownedFiles.RemoveAt(i);
                }
            }
        }

        try
        {
            TargetAttempt? Attempt(int quality, double scale)
            {
                if (attempts >= ImageTargetSize.MaxAttempts) return null;
                token.ThrowIfCancellationRequested();
                attempts++;
                TargetAttemptForTest?.Invoke(quality, scale);
                using var copy = (MagickImage)image.Clone();
                copy.Warning += (_, warning) => { if (NativeWarnings.Counts(warning)) nativeWarning(); };
                copy.Progress += progress;
                int w = width, h = height;
                if (scale < 1)
                {
                    w = (int)Math.Max(1, Math.Round(width * scale, MidpointRounding.AwayFromZero));
                    h = (int)Math.Max(1, Math.Round(height * scale, MidpointRounding.AwayFromZero));
                    copy.FilterType = FilterType.Lanczos;
                    copy.Resize(new MagickGeometry((uint)w, (uint)h) { IgnoreAspectRatio = true });
                    token.ThrowIfCancellationRequested();
                }
                ImageTransforms.ConfigureEncoding(copy, options with { Quality = quality });
                var temp = new TemporaryFile();
                bool overLimit = false;
                try
                {
                    using (var limitedBuffer = new LimitedOutput(temp.Stream, _limits.MaxOutputBytes, token))
                    {
                        try { copy.Write(limitedBuffer, NativeFormat(options.Format)); }
                        catch (Exception) when (limitedBuffer.Failure is { Code: ImageErrorCode.ResourceLimit } && !token.IsCancellationRequested)
                        { overLimit = true; }
                        catch (MagickException) when (limitedBuffer.Failure is not null)
                        { throw new ProcessingFailure(limitedBuffer.Failure.Code, limitedBuffer.Failure.Message, limitedBuffer.Failure.Detail); }
                        if (!overLimit && limitedBuffer.Failure is { } failed) throw new ProcessingFailure(failed.Code, failed.Message, failed.Detail);
                    }
                    token.ThrowIfCancellationRequested();
                    if (overLimit)
                    {
                        temp.Dispose();
                        return new TargetAttempt(null, _limits.MaxOutputBytes + 1, quality, w, h, scale);
                    }
                    long length = temp.Stream.Length;
                    ownedFiles.Add(temp);
                    var result = new TargetAttempt(temp, length, quality, w, h, scale);
                    if (smallest is null || result.Size < smallest.Size)
                    {
                        smallest = result;
                        CleanupUnneeded();
                    }
                    return result;
                }
                catch
                {
                    temp.Dispose();
                    throw;
                }
            }

            bool Fits(TargetAttempt? attempt) => attempt is not null && !attempt.OverLimit && attempt.Size <= target.MaxBytes;

            (TargetAttempt? Best, TargetAttempt? AtMinimum) Search(double scale)
            {
                int high = target.StartQuality(options), low = target.MinQuality;
                var first = Attempt(high, scale);
                if (first is null || Fits(first) || high == low)
                {
                    if (Fits(first)) currentBest = first;
                    CleanupUnneeded();
                    return (Fits(first) ? first : null, first);
                }
                var minimum = Attempt(low, scale);
                if (minimum is null) return (null, null);
                TargetAttempt? best = Fits(minimum) ? minimum : null;
                if (best is not null) currentBest = best;
                CleanupUnneeded();
                if (best is null && !minimum.OverLimit && minimum.Size <= target.MaxBytes * (1 + ImageTargetSize.SupplementBand))
                    foreach (int quality in ImageTargetSize.Supplement(low, high))
                    {
                        var attempt = Attempt(quality, scale);
                        if (attempt is null) break;
                        if (Fits(attempt)) { best = attempt; currentBest = best; CleanupUnneeded(); break; }
                        CleanupUnneeded();
                    }
                if (best is null) return (null, minimum);
                int lo = best.Quality + 1, hi = high - 1;
                while (lo <= hi)
                {
                    int mid = lo + (hi - lo + 1) / 2;
                    var attempt = Attempt(mid, scale);
                    if (attempt is null) break;
                    if (Fits(attempt))
                    {
                        if (attempt.Quality > best.Quality) { best = attempt; currentBest = best; }
                        lo = mid + 1;
                    }
                    else hi = mid - 1;
                    CleanupUnneeded();
                }
                return (best, minimum);
            }

            var (chosen, reference) = Search(1);
            if (chosen is null && target.AllowDownscale && reference is not null)
            {
                double scale = 1, minimum = target.MinScalePercent / 100.0;
                while (chosen is null && scale > minimum && attempts < ImageTargetSize.MaxAttempts && reference is not null)
                {
                    double estimate = scale * Math.Sqrt(target.MaxBytes / (double)reference.Size) * 0.95;
                    double next = Math.Max(minimum, Math.Min(estimate, scale * 0.9));
                    if (Math.Round(width * next) >= Math.Round(width * scale) && Math.Round(height * next) >= Math.Round(height * scale)) break;
                    scale = next;
                    (chosen, var atMinimum) = Search(scale);
                    reference = atMinimum ?? reference;
                }
            }

            bool met = chosen is not null;
            var saved = chosen ?? smallest ?? throw new ProcessingFailure(ImageErrorCode.ResourceLimit,
                $"Cílovou velikost nelze dosáhnout: každý z {attempts} pokusů překročil velikostní limit výstupu {Validation.FormatBytes(_limits.MaxOutputBytes)}. Soubor nebyl uložen.");
            var report = new ImageTargetSizeReport(target.MaxBytes, saved.Size, saved.Quality, saved.Width, saved.Height, attempts, saved.Scale, met);
            var culture = CultureInfo.GetCultureInfo("cs-CZ");
            string Size(long bytes) => bytes.ToString("N0", culture) + " B";
            if (!met)
            {
                string message = $"Cílová velikost {Size(target.MaxBytes)} nebyla dosažena. Nejmenší výsledek má {Size(saved.Size)} " +
                    $"(kvalita {saved.Quality}, {saved.Width} × {saved.Height} px, počet pokusů {attempts}).";
                if (target.Policy == TargetSizePolicy.Fail) throw new ProcessingFailure(ImageErrorCode.TargetSizeNotMet, message + " Soubor nebyl uložen.");
                warnings.Add(message + " Uložen nejmenší výsledek.");
            }
            if (saved.Scale < 1)
                warnings.Add($"Kvůli cílové velikosti byl obrázek zmenšen z {width} × {height} px na {saved.Width} × {saved.Height} px.");
            saved.File!.Stream.Position = 0;
            saved.File.Stream.CopyTo(output, 65536);
            return report;
        }
        finally
        {
            foreach (TemporaryFile f in ownedFiles) f.Dispose();
        }
    }
}
