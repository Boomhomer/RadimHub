using ImageMagick;

namespace RadimHub.ImageEngine.Probe;

internal static class CodecTests
{
    internal static readonly MagickFormat[] Formats = [MagickFormat.Jpeg, MagickFormat.Png, MagickFormat.WebP, MagickFormat.Avif];
    internal static string Extension(MagickFormat format) => format switch
    {
        MagickFormat.Jpeg => "jpg", MagickFormat.Png => "png", MagickFormat.WebP => "webp", MagickFormat.Avif => "avif",
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };

    internal static void Encode(IMagickImage<byte> image, string path, MagickFormat format, bool lossless = false)
    {
        image.Quality = 85;
        if (format == MagickFormat.Jpeg)
        {
            image.BackgroundColor = MagickColors.White;
            image.Alpha(AlphaAction.Remove);
        }
        if (format == MagickFormat.WebP)
        {
            image.Settings.SetDefine(MagickFormat.WebP, "lossless", lossless);
            image.Settings.SetDefine(MagickFormat.WebP, "exact", true);
            image.Settings.SetDefine(MagickFormat.WebP, "thread-level", false);
        }
        if (format == MagickFormat.Avif)
        {
            image.Settings.SetDefine(MagickFormat.Heic, "speed", "8");
            if (lossless)
            {
                image.Quality = 100;
                image.Settings.SetDefine(MagickFormat.Heic, "lossless", true);
                image.Settings.SetDefine(MagickFormat.Heic, "chroma", "444");
            }
        }
        image.Write(path, format);
    }

    internal static async Task Register(ProbeSuite tests, string root)
    {
        foreach (MagickFormat source in Formats)
        {
            await tests.Run($"codec: real {source} encode and decode", () =>
            {
                string file = Path.Combine(root, "input." + Extension(source));
                using var original = Fixtures.Patches();
                Encode(original, file, source);
                using var decoded = new MagickImage(file);
                Check.Dimensions(decoded, 192, 128);
                Check.That(decoded.Format == source || source == MagickFormat.Avif && decoded.Format == MagickFormat.Heic,
                    "Unexpected detected format " + decoded.Format);
                int delta = Check.Delta(original, decoded, 20, 20);
                Check.That(delta < 12, "Incorrect decoded patch: max RGB delta " + delta);
                return new { bytes = new FileInfo(file).Length, detectedFormat = decoded.Format.ToString(), maxPatchDelta = delta };
            });
        }

        foreach (MagickFormat source in Formats)
            foreach (MagickFormat target in Formats)
                await tests.Run($"matrix: {source} -> {target} with decoded pixel verification", () =>
                {
                    using var input = new MagickImage(Path.Combine(root, "input." + Extension(source)));
                    string path = Path.Combine(root, $"matrix-{source}-{target}." + Extension(target));
                    Encode(input, path, target);
                    using var output = new MagickImage(path);
                    Check.Dimensions(output, input.Width, input.Height);
                    int delta = Check.Delta(input, output, 20, 20);
                    Check.That(delta < 12, "Matrix patch mismatch " + delta);
                    return new { bytes = new FileInfo(path).Length, maxPatchDelta = delta };
                });

        using (var transparent = Fixtures.Patches(alpha: true))
            transparent.Write(Path.Combine(root, "transparent.png"), MagickFormat.Png);
        foreach (MagickFormat target in Formats)
            await tests.Run($"alpha: PNG -> {target}, empty and half-transparent regions", () =>
            {
                using var image = new MagickImage(Path.Combine(root, "transparent.png"));
                Check.That(Check.Pixel(image, 120, 100).A == 0 && Math.Abs(Check.Pixel(image, 170, 100).A - 128) <= 1,
                    "Invalid alpha fixture");
                string path = Path.Combine(root, "alpha." + Extension(target));
                Encode(image, path, target, lossless: target == MagickFormat.WebP);
                using var output = new MagickImage(path);
                MagickColor clear = Check.Pixel(output, 120, 100), half = Check.Pixel(output, 170, 100);
                if (target == MagickFormat.Jpeg)
                {
                    Check.That(!output.HasAlpha && clear.R >= 253 && clear.G >= 253 && clear.B >= 253,
                        "Transparent JPEG background is not white");
                    Check.That(Math.Abs(half.R - 187) < 7 && Math.Abs(half.G - 157) < 7 && Math.Abs(half.B - 217) < 7,
                        "Half-transparent JPEG composite is incorrect: " + half);
                }
                else
                    Check.That(output.HasAlpha && clear.A == 0 && Math.Abs(half.A - 128) <= 1,
                        "Alpha not retained: " + clear + " / " + half);
                return new { clear = clear.ToString(), half = half.ToString(), output.HasAlpha };
            });

        await tests.Run("orientation: EXIF RightTop, rotate before resize, persist normalized orientation", () =>
        {
            string file = Path.Combine(root, "orientation.jpg");
            using (var fixture = Fixtures.Patches(80, 40))
            {
                var exif = new ExifProfile();
                exif.SetValue(ExifTag.Orientation, (ushort)6);
                fixture.SetProfile(exif);
                fixture.Orientation = Orientation.RightTop;
                fixture.Quality = 100;
                fixture.Write(file, MagickFormat.Jpeg);
            }
            using var image = new MagickImage(file);
            Check.That(image.Orientation == Orientation.RightTop, "EXIF fixture orientation missing");
            image.AutoOrient();
            Check.Dimensions(image, 40, 80);
            var topRight = Check.Pixel(image, 30, 10);
            Check.That(topRight.R > 190 && topRight.G < 65, "Rotation direction is wrong");
            image.Resize(20, 40);
            string output = Path.Combine(root, "oriented.png");
            image.Write(output, MagickFormat.Png);
            using var reread = new MagickImage(output);
            Check.Dimensions(reread, 20, 40);
            Check.That(reread.Orientation is Orientation.TopLeft or Orientation.Undefined,
                "Normalized file would be rotated twice");
            return new { width = reread.Width, height = reread.Height, orientation = reread.Orientation.ToString() };
        });

        await tests.Run("ICC: Adobe RGB to sRGB changes pixel values and persists target profile", () =>
        {
            string file = Path.Combine(root, "adobe-rgb.png");
            using (var fixture = new MagickImage(new MagickColor(128, 80, 180), 64, 48))
            {
                fixture.SetProfile(ColorProfiles.AdobeRGB1998);
                fixture.Write(file, MagickFormat.Png);
            }
            using var image = new MagickImage(file);
            Check.That(image.GetColorProfile()!.ToByteArray().SequenceEqual(ColorProfiles.AdobeRGB1998.ToByteArray()),
                "Source ICC was lost");
            var before = Check.Pixel(image, 20, 20);
            Check.That(image.TransformColorSpace(ColorProfiles.SRGB), "ICC transform failed");
            var after = Check.Pixel(image, 20, 20);
            Check.That(before.R != after.R || before.G != after.G || before.B != after.B, "Only relabeled ICC, no color transform");
            var containers = new List<object>();
            foreach (MagickFormat format in Formats)
            {
                using var copy = image.Clone();
                string output = Path.Combine(root, "srgb." + Extension(format));
                Encode(copy, output, format);
                using var decoded = new MagickImage(output);
                bool exactIcc = decoded.GetColorProfile()?.ToByteArray().SequenceEqual(ColorProfiles.SRGB.ToByteArray()) == true;
                bool pngSrgb = format == MagickFormat.Png && Fixtures.PngChunkTypes(output).Contains("sRGB");
                Check.That(exactIcc || pngSrgb, "sRGB color information missing after " + format);
                Check.That(Check.Delta(image, decoded, 20, 20) <= 6, "sRGB pixels changed excessively in " + format);
                containers.Add(new { format = format.ToString(), exactIcc, pngSrgb });
            }
            return new { sourcePixel = before.ToString(), targetPixel = after.ToString(),
                targetProfileBytes = ColorProfiles.SRGB.ToByteArray().Length, containers };
        });

        await tests.Run("CMYK: profiled JPEG decodes and transforms with ICC to sRGB", () =>
        {
            string file = Path.Combine(root, "cmyk.jpg");
            using var reference = Fixtures.Patches();
            using (var cmyk = reference.Clone())
            {
                cmyk.SetProfile(ColorProfiles.SRGB);
                Check.That(cmyk.TransformColorSpace(ColorProfiles.USWebCoatedSWOP), "CMYK fixture transform failed");
                Check.That(cmyk.ColorSpace == ColorSpace.CMYK, "Fixture was not CMYK");
                cmyk.Quality = 100;
                cmyk.Write(file, MagickFormat.Jpeg);
            }
            using var image = new MagickImage(file);
            Check.That(image.ColorSpace == ColorSpace.CMYK && image.GetColorProfile() is not null, "CMYK JPEG/profile not decoded");
            Check.That(image.TransformColorSpace(ColorProfiles.SRGB), "CMYK to sRGB transform failed");
            Check.That(image.ColorSpace == ColorSpace.sRGB, "CMYK image only relabeled");
            int delta = Check.Delta(reference, image, 20, 20);
            Check.That(delta <= 25, "CMYK round trip patch is outside tolerance: " + delta);
            string output = Path.Combine(root, "cmyk-converted.png");
            image.Write(output, MagickFormat.Png);
            using var reread = new MagickImage(output);
            Check.That(reread.ColorSpace == ColorSpace.sRGB &&
                (reread.GetColorProfile() is not null || Fixtures.PngChunkTypes(output).Contains("sRGB")),
                "CMYK output missing color info");
            return new { maxPatchDelta = delta, targetColorSpace = reread.ColorSpace.ToString() };
        });

        await tests.Run("ICC: explicit PNG profile preservation when required", () =>
        {
            using var original = Fixtures.Patches();
            original.SetProfile(ColorProfiles.SRGB);
            original.Settings.SetDefine(MagickFormat.Png, "preserve-iCCP", true);
            string path = Path.Combine(root, "explicit-icc.png");
            original.Write(path, MagickFormat.Png);
            var settings = new MagickReadSettings();
            settings.SetDefine(MagickFormat.Png, "preserve-iCCP", true);
            using var decoded = new MagickImage(path, settings);
            Check.That(Fixtures.PngChunkTypes(path).Contains("iCCP") &&
                decoded.GetColorProfile()?.ToByteArray().SequenceEqual(ColorProfiles.SRGB.ToByteArray()) == true,
                "Explicit PNG ICC preservation failed");
            return new { explicitIcc = true, chunks = Fixtures.PngChunkTypes(path) };
        });

        foreach (MagickFormat format in Formats)
            await tests.Run($"resize: decode {format}, fit 192x128 into 90x90, encode and reread", () =>
            {
                using var image = new MagickImage(Path.Combine(root, "input." + Extension(format)));
                image.Resize(new MagickGeometry(90, 90));
                Check.Dimensions(image, 90, 60);
                string output = Path.Combine(root, "resized." + Extension(format));
                Encode(image, output, format);
                using var reread = new MagickImage(output);
                Check.Dimensions(reread, 90, 60);
                return new { width = reread.Width, height = reread.Height };
            });

        foreach (MagickFormat format in new[] { MagickFormat.Png, MagickFormat.WebP })
            await tests.Run($"lossless: {format}, exact RGBA samples including transparent RGB", () =>
            {
                using var original = Fixtures.Patches(alpha: true);
                string file = Path.Combine(root, "lossless." + Extension(format));
                Encode(original, file, format, lossless: true);
                using var decoded = new MagickImage(file);
                using var sourcePixels = original.GetPixels();
                using var targetPixels = decoded.GetPixels();
                Check.That(sourcePixels.ToByteArray(PixelMapping.RGBA)!.SequenceEqual(targetPixels.ToByteArray(PixelMapping.RGBA)!),
                    "Lossless RGBA pixels changed");
                return new { bytes = new FileInfo(file).Length, exactRgba = true };
            });

        await tests.Run("AVIF lossless claim: measure RGB error with quality 100 / lossless / 4:4:4", () =>
        {
            using var original = Fixtures.Patches();
            string file = Path.Combine(root, "avif-lossless.avif");
            Encode(original, file, MagickFormat.Avif, lossless: true);
            using var decoded = new MagickImage(file);
            Check.Dimensions(decoded, original.Width, original.Height);
            using var sourcePixels = original.GetPixels();
            using var targetPixels = decoded.GetPixels();
            byte[] a = sourcePixels.ToByteArray(PixelMapping.RGB)!;
            byte[] b = targetPixels.ToByteArray(PixelMapping.RGB)!;
            int max = a.Zip(b, (x, y) => Math.Abs(x - y)).Max();
            // This is characterization, not an assertion that RGB is mathematically lossless.
            Check.That(max <= 3, "Unexpectedly large AVIF lossless-mode error: " + max);
            return new { exactRgb = max == 0, maxRgbChannelError = max, bytes = new FileInfo(file).Length,
                note = "Do not advertise RGB losslessness solely from encoder lossless mode; inspect measured error." };
        });

        await tests.Run("streams: file-backed input/output, async encode/decode leave caller streams open", async () =>
        {
            using var source = File.OpenRead(Path.Combine(root, "input.png"));
            using var image = new MagickImage();
            await image.ReadAsync(source, CancellationToken.None);
            Check.That(source.CanRead, "Library closed caller input stream");
            string path = Path.Combine(root, "stream.webp");
            using var target = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            await image.WriteAsync(target, MagickFormat.WebP, CancellationToken.None);
            Check.That(target.CanWrite, "Library closed caller output stream");
            target.Position = 0;
            using var decoded = new MagickImage(target);
            Check.Dimensions(decoded, 192, 128);
            return (object)new { inputStillOpen = source.CanRead, outputStillOpen = target.CanWrite, bytes = target.Length };
        });
    }
}
