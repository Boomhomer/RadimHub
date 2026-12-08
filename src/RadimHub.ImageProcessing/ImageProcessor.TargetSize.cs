using System.Globalization;
using ImageMagick;

namespace RadimHub.ImageProcessing;

public sealed partial class ImageProcessor
{
    private sealed record TargetAttempt(byte[] Bytes, int Quality, int Width, int Height, double Scale)
    {
        internal long Size => Bytes.LongLength;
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
            using (var limitedBuffer = new LimitedOutput(buffer, _limits.MaxOutputBytes, token))
            {
                try { copy.Write(limitedBuffer, NativeFormat(options.Format)); }
                catch (MagickException) when (limitedBuffer.Failure is not null)
                { throw new ProcessingFailure(limitedBuffer.Failure.Code, limitedBuffer.Failure.Message, limitedBuffer.Failure.Detail); }
                if (limitedBuffer.Failure is { } failed) throw new ProcessingFailure(failed.Code, failed.Message, failed.Detail);
            }
            token.ThrowIfCancellationRequested();
            var result = new TargetAttempt(buffer.ToArray(), quality, w, h, scale);
            // The smallest result so far; on equal size the earlier (higher quality or larger scale) one stays.
            if (smallest is null || result.Size < smallest.Size) smallest = result;
            return result;
        }

        bool Fits(TargetAttempt? attempt) => attempt is not null && attempt.Size <= target.MaxBytes;

        // The highest fitting quality at one scale: start quality, then the minimum, then halving the interval between them.
        // Every result is compared on its own; nothing assumes that the size falls monotonically with the quality.
        (TargetAttempt? Best, TargetAttempt? AtMinimum) Search(double scale)
        {
            int high = target.StartQuality(options), low = target.MinQuality;
            var first = Attempt(high, scale);
            if (first is null || Fits(first) || high == low) return (Fits(first) ? first : null, first);
            var minimum = Attempt(low, scale);
            if (!Fits(minimum)) return (null, minimum);
            var best = minimum!;
            int lo = low + 1, hi = high - 1;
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
        var saved = chosen ?? smallest ?? throw new ProcessingFailure(ImageErrorCode.InvalidOptions, "Cílovou kompresi nelze provést.");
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
        output.Write(saved.Bytes);
        return report;
    }
}
