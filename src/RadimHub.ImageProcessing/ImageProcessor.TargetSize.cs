using System.Globalization;
using ImageMagick;

namespace RadimHub.ImageProcessing;

public sealed partial class ImageProcessor
{
    /// <summary>One encoding. <see cref="Bytes"/> is null when it exceeded the output limit of the engine and was discarded.</summary>
    private sealed record TargetAttempt(byte[]? Bytes, long Size, int Quality, int Width, int Height, double Scale)
    {
        internal bool OverLimit => Bytes is null;
    }

    /// <summary>Test hook: called with the quality and scale of every encoding attempt.</summary>
    internal Action<int, double>? TargetAttemptForTest { get; init; }

    /// <summary>
    /// Encodes the finished image to the target size (see <see cref="ImageTargetSize"/>) and writes only the chosen result
    /// to <paramref name="output"/>. Every attempt encodes its own copy of <paramref name="image"/>, which stays unchanged.
    /// </summary>
    private ImageTargetSizeReport EncodeToTarget(IMagickImage<byte> image, ImageConversionOptions options, ImageTargetSize target, Stream output,
        List<string> warnings, Action nativeWarning, EventHandler<ProgressEventArgs> progress, CancellationToken token)
    {
        int width = (int)image.Width, height = (int)image.Height;
        int attempts = 0;
        TargetAttempt? smallest = null;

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
            using var buffer = new MemoryStream();
            bool overLimit = false;
            using (var limitedBuffer = new LimitedOutput(buffer, _limits.MaxOutputBytes, token))
            {
                // Only the size limit of this attempt is a result (too large); a codec, I/O or other failure and a
                // cancellation still end the conversion. The global limit is never exceeded: the buffer refuses the bytes.
                try { copy.Write(limitedBuffer, NativeFormat(options.Format)); }
                catch (Exception) when (limitedBuffer.Failure is { Code: ImageErrorCode.ResourceLimit } && !token.IsCancellationRequested)
                { overLimit = true; }
                catch (MagickException) when (limitedBuffer.Failure is not null)
                { throw new ProcessingFailure(limitedBuffer.Failure.Code, limitedBuffer.Failure.Message, limitedBuffer.Failure.Detail); }
                if (!overLimit && limitedBuffer.Failure is { } failed) throw new ProcessingFailure(failed.Code, failed.Message, failed.Detail);
            }
            token.ThrowIfCancellationRequested();
            if (overLimit) return new TargetAttempt(null, _limits.MaxOutputBytes + 1, quality, w, h, scale);
            var result = new TargetAttempt(buffer.ToArray(), buffer.Length, quality, w, h, scale);
            // The smallest result so far; on equal size the earlier (higher quality or larger scale) one stays.
            if (smallest is null || result.Size < smallest.Size) smallest = result;
            return result;
        }

        bool Fits(TargetAttempt? attempt) => attempt is not null && attempt.Size <= target.MaxBytes;

        // A high fitting quality at one scale: start quality, then the minimum, then halving the interval between them.
        // Every saved result is a measured encoding that fits; the halving itself assumes that the size grows with the
        // quality, so with a non-monotonic encoder it may stop below the highest fitting quality (see ImageTargetSize).
        (TargetAttempt? Best, TargetAttempt? AtMinimum) Search(double scale)
        {
            int high = target.StartQuality(options), low = target.MinQuality;
            var first = Attempt(high, scale);
            if (first is null || Fits(first) || high == low) return (Fits(first) ? first : null, first);
            var minimum = Attempt(low, scale);
            if (minimum is null) return (null, null);
            TargetAttempt? best = Fits(minimum) ? minimum : null;
            // The minimum is only slightly too large: a non-monotonic encoder can make a quality just above it smaller.
            if (best is null && !minimum.OverLimit && minimum.Size <= target.MaxBytes * (1 + ImageTargetSize.SupplementBand))
                foreach (int quality in ImageTargetSize.Supplement(low, high))
                {
                    var attempt = Attempt(quality, scale);
                    if (attempt is null) break;
                    if (Fits(attempt)) { best = attempt; break; }
                }
            if (best is null) return (null, minimum);
            int lo = best.Quality + 1, hi = high - 1;
            while (lo <= hi)
            {
                int mid = lo + (hi - lo + 1) / 2;
                var attempt = Attempt(mid, scale);
                if (attempt is null) break;
                if (Fits(attempt)) { if (attempt.Quality > best.Quality) best = attempt; lo = mid + 1; }
                else hi = mid - 1;
            }
            return (best, minimum);
        }

        var (chosen, reference) = Search(1);
        // Without a measured size the downscale estimate has nothing to start from.
        if (chosen is null && target.AllowDownscale && reference is not null)
        {
            double scale = 1, minimum = target.MinScalePercent / 100.0;
            while (chosen is null && scale > minimum && attempts < ImageTargetSize.MaxAttempts && reference is not null)
            {
                // The size of an image falls roughly with its area: estimate the scale from the measured size at the minimum
                // quality, with a margin, and always reduce by at least 10 % per step.
                double estimate = scale * Math.Sqrt(target.MaxBytes / (double)reference.Size) * 0.95;
                double next = Math.Max(minimum, Math.Min(estimate, scale * 0.9));
                if (Math.Round(width * next) >= Math.Round(width * scale) && Math.Round(height * next) >= Math.Round(height * scale)) break;
                scale = next;
                (chosen, var atMinimum) = Search(scale);
                reference = atMinimum ?? reference;
            }
        }

        bool met = chosen is not null;
        // Every attempt exceeded the output limit of the engine: there is nothing that could be saved under either policy.
        var saved = chosen ?? smallest ?? throw new ProcessingFailure(ImageErrorCode.ResourceLimit,
            $"Cílovou velikost nelze dosáhnout: každý z {attempts} pokusů překročil velikostní limit výstupu {_limits.MaxOutputBytes.ToString("N0", CultureInfo.GetCultureInfo("cs-CZ"))} B. Soubor nebyl uložen.");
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
        output.Write(saved.Bytes!);
        return report;
    }
}
