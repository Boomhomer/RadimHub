using ImageMagick;
using ImageMagick.Drawing;
using RadimHub.ImageProcessing;
using static Program;

/// <summary>
/// IC-D7 (review P3-01): measurement of the size of JPEG, WebP and AVIF over the whole quality range for photo-like,
/// graphic and noise images, and an offline replay of the target search over the measured sizes. Not part of any suite;
/// run with <c>--icd-target-measure</c>. The replay needs no further encoding: it reads the measured table.
/// </summary>
internal static class IcdTargetMeasure
{
    internal static byte[] Photo(int width, int height, ulong seed)
    {
        MagickNET.SetRandomSeed(seed);
        using var image = new MagickImage("plasma:fractal", (uint)width, (uint)height);
        image.Blur(0, 1.2);
        return IcdOverlayTests.Encode(image, MagickFormat.Png);
    }

    internal static byte[] Graphic(int width, int height)
    {
        using var image = new MagickImage("gradient:#1d4e89-#f4d35e", (uint)width, (uint)height);
        new Drawables().FillColor(MagickColors.White).Rectangle(40, 40, width / 2, height / 2)
            .FillColor(new MagickColor("#c0392b")).Circle(width * 0.7, height * 0.6, width * 0.7 + 80, height * 0.6)
            .FillColor(MagickColors.Black).FontPointSize(36).Text(60, height - 60, "Black Friday -50 %").Draw(image);
        return IcdOverlayTests.Encode(image, MagickFormat.Png);
    }

    internal static byte[] Noise(int width, int height, int seed)
    {
        using var image = new MagickImage(MagickColors.Black, (uint)width, (uint)height);
        var random = new Random(seed);
        using (var pixels = image.GetPixels())
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                pixels.SetPixel(x, y, [(byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256)]);
        return IcdOverlayTests.Encode(image, MagickFormat.Png);
    }

    /// <summary>The search of <c>EncodeToTarget</c> at one scale, replayed over measured sizes. Returns the chosen quality and the attempts.</summary>
    internal static (int? Chosen, int Attempts) Replay(IReadOnlyDictionary<int, long> size, int start, int min, long max, bool supplement)
    {
        int attempts = 0;
        bool Fits(int q) { attempts++; return size[q] <= max; }
        if (Fits(start)) return (start, attempts);
        if (start == min) return (null, attempts);
        if (!Fits(min))
        {
            if (!supplement || size[min] > max * (1 + ImageTargetSize.SupplementBand)) return (null, attempts);
            int? found = null;
            foreach (int q in ImageTargetSize.Supplement(min, start))
                if (Fits(q)) { found = q; break; }
            if (found is null) return (null, attempts);
            min = found.Value;
        }
        int best = min, lo = min + 1, hi = start - 1;
        while (lo <= hi)
        {
            int mid = lo + (hi - lo + 1) / 2;
            if (Fits(mid)) { best = mid; lo = mid + 1; } else hi = mid - 1;
        }
        return (best, attempts);
    }

    internal static async Task Run(Func<string, Func<Task>, Task> test)
    {
        var images = new (string Name, byte[] Content)[]
        {
            ("photo-640x480", Photo(640, 480, 7)), ("photo-1024x768", Photo(1024, 768, 21)),
            ("graphic-640x480", Graphic(640, 480)), ("noise-320x240", Noise(320, 240, 11)),
        };
        var formats = new (string Name, ImageConversionOptions Options, int Start)[]
        {
            ("jpeg", new() { Format = ImageFileFormat.Jpeg }, 90), ("webp", new() { Format = ImageFileFormat.WebP }, 90),
            ("avif", new() { Format = ImageFileFormat.Avif }, 80),
        };
        await test("IC-D7 P3-01 measurement: size over quality 1–100 and replay of the target search", async () =>
        {
            var rows = new List<object>();
            foreach (var (imageName, content) in images)
            foreach (var (formatName, options, start) in formats)
            {
                var size = new Dictionary<int, long>();
                for (int q = 1; q <= 100; q++)
                {
                    using var input = new MemoryStream(content, writable: false);
                    using var output = new MemoryStream();
                    var result = await new ImageProcessor().ConvertAsync(input, output, options with { Quality = q });
                    Check(result.Succeeded, $"{imageName} {formatName} q{q}: {result.Error}");
                    size[q] = output.Length;
                }
                // Inversions: a higher quality that is smaller than a lower one.
                int inversions = 0; double worst = 0; var worstPair = (0, 0);
                for (int a = 1; a <= 100; a++)
                for (int b = a + 1; b <= 100; b++)
                    if (size[b] < size[a])
                    {
                        inversions++;
                        double relative = (size[a] - size[b]) / (double)size[a];
                        if (relative > worst) { worst = relative; worstPair = (a, b); }
                    }
                int adjacent = Enumerable.Range(1, 99).Count(q => size[q + 1] < size[q]);
                // Replay over every threshold that matters: each measured size and one byte below it.
                foreach (int min in new[] { 20, 40, 60 })
                {
                    var limits = Enumerable.Range(min, start - min + 1).SelectMany(q => new[] { size[q], size[q] - 1 }).Distinct().ToArray();
                    int missed = 0, suboptimal = 0, rescued = 0, worstGap = 0, maxAttempts = 0, maxSupplementAttempts = 0;
                    foreach (long max in limits)
                    {
                        int? optimum = Enumerable.Range(min, start - min + 1).Where(q => size[q] <= max).Select(q => (int?)q).Max();
                        var (chosen, attempts) = Replay(size, start, min, max, supplement: false);
                        var (withSupplement, supplementAttempts) = Replay(size, start, min, max, supplement: true);
                        maxAttempts = Math.Max(maxAttempts, attempts); maxSupplementAttempts = Math.Max(maxSupplementAttempts, supplementAttempts);
                        if (optimum is not null && chosen is null) { missed++; if (withSupplement is not null) rescued++; }
                        if (optimum is not null && chosen is not null && chosen < optimum) { suboptimal++; worstGap = Math.Max(worstGap, optimum.Value - chosen.Value); }
                    }
                    rows.Add(new
                    {
                        image = imageName, format = formatName, start, min, thresholds = limits.Length, missed, rescued, suboptimal, worstGap,
                        maxAttempts, maxSupplementAttempts, inversions, adjacentInversions = adjacent, worstInversion = Math.Round(worst * 100, 3),
                        worstPair = $"{worstPair.Item1}->{worstPair.Item2}", sizeAtMin = size[min], sizeAtStart = size[start],
                    });
                    Console.WriteLine($"{imageName,-16} {formatName,-5} min {min,2}: missed {missed}, rescued {rescued}, suboptimal {suboptimal} (gap ≤ {worstGap}), " +
                        $"attempts ≤ {maxAttempts}/{maxSupplementAttempts}, inversions {inversions} (adjacent {adjacent}, worst {worst * 100:0.###} % {worstPair.Item1}->{worstPair.Item2})");
                }
                Evidence.Add(new { test = "icd7-target-sizes", image = imageName, format = formatName, sizes = size.OrderBy(p => p.Key).Select(p => p.Value).ToArray() });
            }
            Evidence.Add(new { test = "icd7-target-replay", rows });
        });
    }
}
