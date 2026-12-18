using System.Collections.Immutable;
using ImageMagick;
using RadimHub.ImageProcessing;
using static Program;

/// <summary>IC-D D1: graphic assets and the Insert graphic step of the engine.</summary>
internal static class IcdOverlayTests
{
    private static readonly ImageProcessor Processor = new();
    private static readonly ImageConversionOptions Png = new() { Format = ImageFileFormat.Png };
    private static readonly ImageProcessingLimits Limits = new();

    internal static byte[] Encode(MagickImage image, MagickFormat format)
    {
        using var stream = new MemoryStream();
        image.Write(stream, format);
        return stream.ToArray();
    }

    /// <summary>A solid asset; alpha below 255 makes it translucent.</summary>
    internal static byte[] Solid(int width, int height, byte r, byte g, byte b, byte a = 255)
    {
        using var image = new MagickImage(new MagickColor(r, g, b, a), (uint)width, (uint)height);
        if (a < 255) image.Alpha(AlphaAction.Set);
        return Encode(image, MagickFormat.Png);
    }

    private static byte[] Noise(int width, int height, int seed)
    {
        using var image = new MagickImage(MagickColors.Black, (uint)width, (uint)height);
        var random = new Random(seed);
        using (var pixels = image.GetPixels())
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                pixels.SetPixel(x, y, [(byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256)]);
        return Encode(image, MagickFormat.Png);
    }

    internal static async Task<ImageAsset> Asset(byte[] content)
    {
        var result = await ImageAsset.LoadAsync(content);
        Check(result.Succeeded, result.Error?.ToString() ?? "");
        return result.Asset!;
    }

    private static byte[] Canvas(int width, int height, MagickColor color, bool alpha = false)
    {
        using var image = new MagickImage(color, (uint)width, (uint)height);
        if (alpha) image.Alpha(AlphaAction.Set);
        return Encode(image, MagickFormat.Png);
    }

    private static readonly Guid AssetId = Guid.Parse("6b7f4c2e-1111-4a55-9c3d-0d1e2f3a4b5c");

    private static OverlayOperation Step(Guid? asset = null) => new(Guid.NewGuid(), asset ?? AssetId);

    /// <summary>Converts through a pipeline; returns the decoded PNG or the error.</summary>
    private static async Task<(MagickImage? Image, ImageProcessingError? Error)> Run(byte[] source, ImageEditPipeline pipeline, CancellationToken token = default)
    {
        using var input = new MemoryStream(source, writable: false);
        using var output = new MemoryStream();
        var result = await Processor.ConvertAsync(input, output, Png, pipeline, token);
        if (!result.Succeeded) return (null, result.Error);
        output.Position = 0;
        return (new MagickImage(output), null);
    }

    private static async Task<MagickImage> Convert(byte[] source, ImageAsset asset, params ImageEditOperation[] steps)
    {
        var (image, error) = await Run(source, new ImageEditPipeline(steps).WithAssets(new Dictionary<Guid, ImageAsset> { [AssetId] = asset }));
        Check(image is not null, "Conversion failed: " + error);
        return image!;
    }

    private static byte[] Rgba(MagickImage image)
    {
        using var pixels = image.GetPixelsUnsafe();
        return pixels.ToByteArray(PixelMapping.RGBA)!;
    }

    /// <summary>Bounding box of pixels matching the predicate, or null.</summary>
    private static (int X, int Y, int Width, int Height, int Count)? Box(MagickImage image, Func<byte, byte, byte, byte, bool> match)
    {
        var data = Rgba(image); int w = (int)image.Width, h = (int)image.Height;
        int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1, count = 0;
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            int i = (y * w + x) * 4;
            if (!match(data[i], data[i + 1], data[i + 2], data[i + 3])) continue;
            count++; minX = Math.Min(minX, x); minY = Math.Min(minY, y); maxX = Math.Max(maxX, x); maxY = Math.Max(maxY, y);
        }
        return count == 0 ? null : (minX, minY, maxX - minX + 1, maxY - minY + 1, count);
    }

    private static bool Red(byte r, byte g, byte b, byte a) => r > 200 && g < 60 && b < 60 && a > 200;

    private static (byte R, byte G, byte B, byte A) Pixel(MagickImage image, int x, int y)
    {
        var data = Rgba(image); int i = (y * (int)image.Width + x) * 4;
        return (data[i], data[i + 1], data[i + 2], data[i + 3]);
    }

    private static bool Near(int value, int expected, int tolerance = 1) => Math.Abs(value - expected) <= tolerance;

    internal static async Task Run(Func<string, Func<Task>, Task> test)
    {
        await test("IC-D D1: asset loading – identity, format, size, transparency, orientation, own copy of the buffer", async () =>
        {
            byte[] png = Solid(40, 20, 255, 0, 0, 128);
            var asset = await Asset(png);
            Check(asset.Sha256 == ImageAsset.HashOf(png) && asset.Sha256.Length == 64 && asset.Sha256 == asset.Sha256.ToLowerInvariant(), "hash");
            Check(asset.Format == ImageFileFormat.Png && asset.Width == 40 && asset.Height == 20 && asset.HasTransparency && asset.EncodedBytes == png.Length, "png facts");
            using (var opaque = new MagickImage(MagickColors.Blue, 30, 10))
            {
                var jpeg = await Asset(Encode(opaque, MagickFormat.Jpeg));
                Check(jpeg.Format == ImageFileFormat.Jpeg && !jpeg.HasTransparency, "jpeg facts");
                var webp = await Asset(Encode(opaque, MagickFormat.WebP));
                Check(webp.Format == ImageFileFormat.WebP && webp.Width == 30, "webp facts");
                // EXIF orientation 6 (rotate 90°): the asset has the oriented size, like a converted image.
                var profile = new ExifProfile(); profile.SetValue(ExifTag.Orientation, (ushort)6);
                opaque.SetProfile(profile); opaque.Orientation = ImageMagick.Orientation.RightTop;
                var rotated = await Asset(Encode(opaque, MagickFormat.Jpeg));
                Check(rotated.Width == 10 && rotated.Height == 30, $"orientation {rotated.Width}×{rotated.Height}");
            }
            // The caller's buffer may change after loading; the asset keeps its pixels.
            byte[] mutable = Solid(8, 8, 0, 255, 0);
            var copy = await Asset(mutable);
            Array.Clear(mutable);
            using var result = await Convert(Canvas(8, 8, MagickColors.White), copy, Step());
            Check(Pixel(result, 4, 4) == (0, 255, 0, 255), "asset pixels changed with the caller buffer");
        });

        await test("IC-D D1: asset loading refuses invalid, animated, multi-page, oversized and unsupported content", async () =>
        {
            async Task Refused(byte[] content, ImageErrorCode code, string name, ImageAssetLimits? limits = null)
            {
                var result = await ImageAsset.LoadAsync(content, limits);
                Check(!result.Succeeded && result.Asset is null && result.Error?.Code == code, $"{name}: {result.Error}");
            }
            await Refused([], ImageErrorCode.InvalidImage, "empty");
            await Refused("not an image at all, just text"u8.ToArray(), ImageErrorCode.UnsupportedFormat, "text");
            byte[] png = Solid(20, 20, 1, 2, 3);
            await Refused(png[..(png.Length / 2)], ImageErrorCode.InvalidImage, "truncated");
            await Refused(Solid(4097, 1, 0, 0, 0), ImageErrorCode.ResourceLimit, "too wide");
            await Refused(png, ImageErrorCode.ResourceLimit, "too many bytes", new() { MaxEncodedBytes = png.Length - 1 });
            await Refused(png, ImageErrorCode.ResourceLimit, "too many pixels", new() { MaxPixels = 399 });
            using (var frames = new MagickImageCollection())
            {
                frames.Add(new MagickImage(MagickColors.Red, 8, 8)); frames.Add(new MagickImage(MagickColors.Blue, 8, 8));
                foreach (var frame in frames) frame.AnimationDelay = 10;
                using var gif = new MemoryStream(); frames.Write(gif, MagickFormat.Gif);
                await Refused(gif.ToArray(), ImageErrorCode.UnsupportedAnimation, "animated gif");
                using var tiff = new MemoryStream(); frames.Write(tiff, MagickFormat.Tiff);
                await Refused(tiff.ToArray(), ImageErrorCode.UnsupportedFeature, "multi-page tiff");
            }
            bool widened = false;
            try { await ImageAsset.LoadAsync(png, new() { MaxDimension = 8192 }); } catch (ArgumentOutOfRangeException) { widened = true; }
            Check(widened, "asset limits can be widened");
            bool cancelled = false;
            try { await ImageAsset.LoadAsync(png, cancellationToken: new CancellationToken(true)); } catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled, "cancelled load did not throw");
        });

        await test("IC-D D1: size modes keep the asset ratio – original, pixels, percent of image and of asset", () =>
        {
            OverlayOperation S(OverlaySizeMode mode) => Step() with { SizeMode = mode };
            var cases = new (string Name, OverlayOperation Step, int W, int H, int Aw, int Ah, (int, int) Expected)[]
            {
                ("original", S(OverlaySizeMode.Original), 1000, 500, 400, 100, (400, 100)),
                ("width only", S(OverlaySizeMode.Pixels) with { Width = 200 }, 1000, 500, 400, 100, (200, 50)),
                ("height only", S(OverlaySizeMode.Pixels) with { Height = 25 }, 1000, 500, 400, 100, (100, 25)),
                ("box wider than ratio", S(OverlaySizeMode.Pixels) with { Width = 300, Height = 50 }, 1000, 500, 400, 100, (200, 50)),
                ("box taller than ratio", S(OverlaySizeMode.Pixels) with { Width = 100, Height = 90 }, 1000, 500, 400, 100, (100, 25)),
                ("width rounding", S(OverlaySizeMode.Pixels) with { Width = 3 }, 1000, 500, 400, 100, (3, 1)),
                ("minimum 1 px", S(OverlaySizeMode.Pixels) with { Width = 1 }, 1000, 500, 400, 100, (1, 1)),
                ("% image width", S(OverlaySizeMode.PercentOfImage) with { Percent = 30 }, 1000, 500, 400, 100, (300, 75)),
                ("% image height", S(OverlaySizeMode.PercentOfImage) with { Percent = 30, Reference = OverlayReference.ImageHeight }, 1000, 500, 400, 100, (150, 38)),
                ("% shorter side, landscape", S(OverlaySizeMode.PercentOfImage) with { Percent = 30, Reference = OverlayReference.ShorterSide }, 1000, 500, 400, 100, (150, 38)),
                ("% shorter side, portrait", S(OverlaySizeMode.PercentOfImage) with { Percent = 30, Reference = OverlayReference.ShorterSide }, 500, 1000, 400, 100, (150, 38)),
                ("% longer side", S(OverlaySizeMode.PercentOfImage) with { Percent = 10, Reference = OverlayReference.LongerSide }, 500, 1000, 400, 100, (100, 25)),
                ("% measured height", S(OverlaySizeMode.PercentOfImage) with { Percent = 10, Reference = OverlayReference.ImageHeight, Measured = OverlayDimension.Height }, 1000, 500, 400, 100, (200, 50)),
                ("% of asset", S(OverlaySizeMode.PercentOfAsset) with { Percent = 50 }, 10, 10, 401, 101, (201, 51)),
                ("% of asset enlarge", S(OverlaySizeMode.PercentOfAsset) with { Percent = 250 }, 10, 10, 40, 10, (100, 25)),
            };
            var wrong = cases.Where(c => c.Step.Size(c.W, c.H, c.Aw, c.Ah, Limits) != c.Expected)
                .Select(c => $"{c.Name}: {c.Step.Size(c.W, c.H, c.Aw, c.Ah, Limits)} expected {c.Expected}").ToList();
            Check(wrong.Count == 0, string.Join("; ", wrong));
            // No distortion: for every size the ratio differs from the asset ratio by at most the rounding of one pixel.
            int checkedCases = 0;
            foreach (var (aw, ah) in new[] { (400, 100), (100, 400), (37, 23), (1, 1), (4096, 1) })
            foreach (var p in new[] { 0.5, 1, 7.5, 30, 100, 333 })
            foreach (var reference in Enum.GetValues<OverlayReference>())
            foreach (var measured in Enum.GetValues<OverlayDimension>())
            {
                var step = S(OverlaySizeMode.PercentOfImage) with { Percent = p, Reference = reference, Measured = measured };
                try
                {
                    var (w, h) = step.Size(1920, 1080, aw, ah, Limits);
                    double expectedOther = measured == OverlayDimension.Width ? w * ah / (double)aw : h * aw / (double)ah;
                    int other = measured == OverlayDimension.Width ? h : w;
                    Check(Math.Abs(other - Math.Max(1, expectedOther)) <= 0.5 + 1e-9, $"distorted {aw}×{ah} {p} {reference} {measured}: {w}×{h}");
                    checkedCases++;
                }
                catch (InvalidOperationException) { throw; }
                catch (Exception) { /* a size over the limits is rejected, not distorted */ }
            }
            Check(checkedCases > 200, "too few ratio cases");
            Evidence.Add(new { test = "icd-d1-size", table = cases.Length, ratioCases = checkedCases });
            return Task.CompletedTask;
        });

        await test("IC-D D1: nine anchors, offsets in px and % (matching side and shorter side), centre axis, direction", () =>
        {
            int W = 200, H = 100, w = 20, h = 10;
            (int, int) Expected(CropAnchor anchor, int dx, int dy)
            {
                int x = anchor switch
                {
                    CropAnchor.TopLeft or CropAnchor.Left or CropAnchor.BottomLeft => dx,
                    CropAnchor.TopRight or CropAnchor.Right or CropAnchor.BottomRight => W - w - dx,
                    _ => (W - w) / 2 + dx,
                };
                int y = anchor switch
                {
                    CropAnchor.TopLeft or CropAnchor.Top or CropAnchor.TopRight => dy,
                    CropAnchor.BottomLeft or CropAnchor.Bottom or CropAnchor.BottomRight => H - h - dy,
                    _ => (H - h) / 2 + dy,
                };
                return (x, y);
            }
            var failures = new List<string>();
            foreach (var anchor in Enum.GetValues<CropAnchor>())
            {
                void Expect(OverlayOperation step, int dx, int dy, string label)
                {
                    var got = step.Position(W, H, w, h);
                    if (got != Expected(anchor, dx, dy)) failures.Add($"{anchor} {label}: {got} expected {Expected(anchor, dx, dy)}");
                }
                var s = Step() with { Anchor = anchor };
                Expect(s, 0, 0, "zero");
                Expect(s with { OffsetX = 7, OffsetY = 3 }, 7, 3, "px");
                Expect(s with { OffsetX = -7, OffsetY = -3 }, -7, -3, "negative px");
                // 5 % of the width 200 = 10, 5 % of the height 100 = 5; of the shorter side 100 = 5 for both.
                Expect(s with { OffsetUnit = GeometryUnit.Percent, OffsetX = 5, OffsetY = 5 }, 10, 5, "% matching");
                Expect(s with { OffsetUnit = GeometryUnit.Percent, OffsetX = 5, OffsetY = 5, OffsetReference = OverlayOffsetReference.ShorterSide }, 5, 5, "% shorter");
                // 2.5 % of 100 = 2.5 → 3 (away from zero), −2.5 → −3.
                Expect(s with { OffsetUnit = GeometryUnit.Percent, OffsetX = 2.5, OffsetY = -2.5, OffsetReference = OverlayOffsetReference.ShorterSide }, 3, -3, "% rounding");
            }
            Check(failures.Count == 0, string.Join("; ", failures));
            return Task.CompletedTask;
        });

        await test("IC-D D1: pixels – nine anchors with offsets place the exact rectangle, the rest of the image is unchanged", async () =>
        {
            var asset = await Asset(Solid(12, 8, 255, 0, 0));
            byte[] source = Canvas(101, 67, MagickColors.Blue);
            foreach (var anchor in Enum.GetValues<CropAnchor>())
            {
                var step = Step() with { Anchor = anchor, OffsetX = 5, OffsetY = 4 };
                using var image = await Convert(source, asset, step);
                var (x, y) = step.Position(101, 67, 12, 8);
                var box = Box(image, Red);
                Check(box == (x, y, 12, 8, 96), $"{anchor}: {box} expected at {x},{y}");
                Check(image.Width == 101 && image.Height == 67, "canvas changed");
                var blue = Box(image, (r, g, b, a) => b > 200 && r < 60);
                Check(blue?.Count == 101 * 67 - 96, $"{anchor}: background changed");
            }
        });

        await test("IC-D D1: original size copies the asset pixels exactly; a changed size uses the step filter", async () =>
        {
            byte[] noise = Noise(16, 9, 42);
            var asset = await Asset(noise);
            using var image = await Convert(Canvas(50, 40, MagickColors.White), asset, Step() with { Anchor = CropAnchor.TopLeft, OffsetX = 3, OffsetY = 2 });
            using var expected = new MagickImage(noise);
            using var region = (MagickImage)image.Clone();
            region.Crop(new MagickGeometry(3, 2, 16, 9)); region.ResetPage();
            Check(region.Compare(expected, ErrorMetric.Absolute) == 0, "original size is not an exact copy");
            using var lanczos = await Convert(Canvas(50, 40, MagickColors.White), asset, Step() with { SizeMode = OverlaySizeMode.PercentOfAsset, Percent = 230 });
            using var nearest = await Convert(Canvas(50, 40, MagickColors.White), asset, Step() with { SizeMode = OverlaySizeMode.PercentOfAsset, Percent = 230, Filter = ResampleFilter.NearestNeighbor });
            Check(lanczos.Compare(nearest, ErrorMetric.Absolute) > 0, "the filter has no effect");
        });

        await test("IC-D D1: Black Friday – bottom left, width 30 % of the shorter side, offset 3 % of the shorter side, on every orientation", async () =>
        {
            var asset = await Asset(Solid(400, 100, 255, 0, 0));
            var step = Step() with
            {
                SizeMode = OverlaySizeMode.PercentOfImage, Percent = 30, Reference = OverlayReference.ShorterSide, Measured = OverlayDimension.Width,
                Anchor = CropAnchor.BottomLeft, OffsetUnit = GeometryUnit.Percent, OffsetX = 3, OffsetY = 3, OffsetReference = OverlayOffsetReference.ShorterSide,
            };
            var rows = new List<object>();
            foreach (var (W, H) in new[] { (1000, 1000), (800, 1200), (1920, 1080), (1080, 1920), (301, 199), (4000, 3000), (64, 64) })
            {
                int s = Math.Min(W, H);
                int w = (int)Math.Round(0.3 * s, MidpointRounding.AwayFromZero), h = Math.Max(1, (int)Math.Round(w / 4.0, MidpointRounding.AwayFromZero));
                int offset = (int)Math.Round(0.03 * s, MidpointRounding.AwayFromZero);
                using var image = await Convert(Canvas(W, H, MagickColors.White), asset, step);
                var box = Box(image, Red);
                Check(box is not null && box.Value.X == offset && box.Value.Y == H - h - offset && box.Value.Width == w && box.Value.Height == h,
                    $"{W}×{H}: {box} expected {offset},{H - h - offset} {w}×{h}");
                rows.Add(new { imageWidth = W, imageHeight = H, graphicWidth = w, graphicHeight = h, offset });
            }
            Evidence.Add(new { test = "icd-d1-black-friday", rows });
        });

        await test("IC-D D1: opacity multiplies alpha, transparent parts stay transparent, Over composition with transparent images", async () =>
        {
            var red = await Asset(Solid(10, 10, 255, 0, 0));
            byte[] white = Canvas(20, 20, MagickColors.White);
            using (var half = await Convert(white, red, Step() with { Opacity = 50 }))
            {
                var p = Pixel(half, 10, 10);
                Check(p.R == 255 && Near(p.G, 128, 2) && Near(p.B, 128, 2) && p.A == 255, $"50 % over white: {p}");
            }
            using (var none = await Convert(white, red, Step() with { Opacity = 0 }))
            using (var original = new MagickImage(white))
                Check(none.Compare(original, ErrorMetric.Absolute) == 0, "opacity 0 changed the image");
            // Translucent asset (alpha 128) at 50 %: effective alpha ≈ 64 over black.
            var translucent = await Asset(Solid(10, 10, 255, 255, 255, 128));
            using (var quarter = await Convert(Canvas(20, 20, MagickColors.Black), translucent, Step() with { Opacity = 50 }))
            {
                var p = Pixel(quarter, 10, 10);
                Check(Near(p.R, 64, 2) && p.R == p.G && p.G == p.B && p.A == 255, $"translucent 50 %: {p}");
            }
            // Fully transparent parts of an asset leave the image unchanged; opaque parts cover it.
            using (var holed = new MagickImage(MagickColors.Transparent, 10, 10))
            {
                using (var pixels = holed.GetPixels()) for (int x = 0; x < 5; x++) for (int y = 0; y < 10; y++) pixels.SetPixel(x, y, [255, 0, 0, 255]);
                var asset = await Asset(Encode(holed, MagickFormat.Png));
                Check(asset.HasTransparency, "transparency flag");
                using var image = await Convert(Canvas(10, 10, MagickColors.Blue), asset, Step());
                Check(Pixel(image, 2, 5) == (255, 0, 0, 255) && Pixel(image, 7, 5) == (0, 0, 255, 255), "transparent part changed the image");
            }
            // A transparent image: the result alpha follows Over; untouched pixels stay transparent.
            using (var image = await Convert(Canvas(20, 20, MagickColors.Transparent, alpha: true), translucent, Step() with { Anchor = CropAnchor.TopLeft }))
            {
                var inside = Pixel(image, 5, 5); var outside = Pixel(image, 15, 15);
                Check(Near(inside.A, 128, 1) && inside.R == 255 && outside.A == 0, $"over transparent: {inside} / {outside}");
            }
            // An opaque image stays opaque.
            using (var image = await Convert(white, translucent))
                Check(Box(image, (r, g, b, a) => a != 255) is null, "an opaque image got transparency");
        });

        await test("IC-D D1: overflow – rejected by default with an explanation, clipped only when chosen", async () =>
        {
            var asset = await Asset(Solid(20, 20, 255, 0, 0));
            byte[] source = Canvas(50, 30, MagickColors.White);
            var outside = Step() with { Anchor = CropAnchor.TopLeft, OffsetX = -10, OffsetY = -10 };
            var pipeline = new ImageEditPipeline([outside]).WithAssets(new Dictionary<Guid, ImageAsset> { [AssetId] = asset });
            var (image, error) = await Run(source, pipeline);
            Check(image is null && error?.Code == ImageErrorCode.InvalidOptions && error.Message.Contains("přesahuje"), "overflow not rejected: " + error);
            var (tooLarge, largeError) = await Run(source, new ImageEditPipeline([Step() with { SizeMode = OverlaySizeMode.Pixels, Width = 40 }])
                .WithAssets(new Dictionary<Guid, ImageAsset> { [AssetId] = asset }));
            Check(tooLarge is null && largeError?.Code == ImageErrorCode.InvalidOptions, "a graphic larger than the image was accepted");
            using var clipped = await Convert(source, asset, outside with { Overflow = OverlayOverflow.Clip });
            Check(Box(clipped, Red) == (0, 0, 10, 10, 100) && clipped.Width == 50 && clipped.Height == 30, "clip " + Box(clipped, Red));
            using var right = await Convert(source, asset, Step() with { Anchor = CropAnchor.BottomRight, OffsetX = -15, Overflow = OverlayOverflow.Clip });
            Check(Box(right, Red) == (45, 10, 5, 20, 100), "clip right " + Box(right, Red));
            using var gone = await Convert(source, asset, outside with { OffsetX = -100, Overflow = OverlayOverflow.Clip });
            Check(Box(gone, Red) is null, "fully outside graphic is visible");
            using (var input = new MemoryStream(source, writable: false))
            using (var output = new MemoryStream())
            {
                var result = await Processor.ConvertAsync(input, output, Png, new ImageEditPipeline([outside with { OffsetX = -100, Overflow = OverlayOverflow.Clip }])
                    .WithAssets(new Dictionary<Guid, ImageAsset> { [AssetId] = asset }));
                Check(result.Succeeded && result.Image!.Warnings.Any(w => w.Contains("celá mimo obrázek")), "no warning for an invisible graphic");
            }
        });

        await test("IC-D D1: several graphics compose in step order, between other steps, a repeated asset and disabled steps", async () =>
        {
            var red = await Asset(Solid(10, 10, 255, 0, 0));
            var green = await Asset(Solid(10, 10, 0, 255, 0));
            var greenId = Guid.NewGuid();
            var assets = new Dictionary<Guid, ImageAsset> { [AssetId] = red, [greenId] = green };
            ImageEditPipeline P(params ImageEditOperation[] steps) => new ImageEditPipeline(steps).WithAssets(assets);
            byte[] source = Canvas(30, 20, MagickColors.White);
            var first = Step() with { Anchor = CropAnchor.TopLeft };
            var second = Step(greenId) with { Anchor = CropAnchor.TopLeft, OffsetX = 5 };
            var (a, _) = await Run(source, P(first, second));
            var (b, _) = await Run(source, P(second, first));
            using (a) using (b)
            {
                Check(Pixel(a!, 7, 5) == (0, 255, 0, 255) && Pixel(b!, 7, 5) == (255, 0, 0, 255), "order is not composition order");
                Check(Pixel(a!, 2, 5) == (255, 0, 0, 255) && Pixel(a!, 12, 5) == (0, 255, 0, 255), "parts lost");
            }
            // The same asset twice, and a graphic after a border step uses the bordered size.
            var border = new BorderOperation(Guid.NewGuid()) { Edges = new(10, 10, 10, 10), Fill = new RgbaColor(0, 0, 255, 255) };
            var (c, _) = await Run(source, P(Step() with { Anchor = CropAnchor.TopLeft }, border, Step() with { Anchor = CropAnchor.BottomRight }));
            using (c)
            {
                Check(c!.Width == 50 && c.Height == 40, "border size");
                Check(Pixel(c, 12, 12) == (255, 0, 0, 255) && Pixel(c, 45, 35) == (255, 0, 0, 255) && Pixel(c, 5, 5) == (0, 0, 255, 255), "steps around the border");
            }
            // A disabled overlay needs no asset and does nothing.
            var (d, error) = await Run(source, new ImageEditPipeline([Step(Guid.NewGuid()) with { Enabled = false }]));
            using (d) Check(d is not null && Box(d, Red) is null, "disabled step: " + error);
        });

        await test("IC-D D1: contract – a missing asset stops the conversion, validation, equality, description, prediction", async () =>
        {
            byte[] source = Canvas(30, 20, MagickColors.White);
            var step = Step();
            var bare = new ImageEditPipeline([step]);
            var (image, error) = await Run(source, bare);
            Check(image is null && error?.Code == ImageErrorCode.InvalidOptions && error.Message.Contains("podklad"), "missing asset: " + error);
            var asset = await Asset(Solid(4, 4, 255, 0, 0));
            var resolved = bare.WithAssets(new Dictionary<Guid, ImageAsset> { [AssetId] = asset, [Guid.NewGuid()] = asset });
            Check(resolved.Equals(bare) && resolved.GetHashCode() == bare.GetHashCode(), "assets changed equality");
            Check(resolved.Assets.Count == 1 && resolved.RequiredAssets().SequenceEqual([AssetId]), "unused asset kept");
            Check(bare.Problems().Count == 0, "a valid step without asset has problems: " + string.Join("; ", bare.Problems()));
            Check(Processor.ValidateOptions(Png, bare) is null, "options validation needs assets");
            Check(Processor.PredictSize(new(ImageFileFormat.Png, 30, 20, 8, false, 1, "sRGB", false), Png, bare) == (30, 20), "prediction");
            Check(bare.Describe().StartsWith("1. Grafika " + AssetId.ToString("D") + ", původní velikost, ukotvení Center, odsazení 0/0 px, krytí 100 %"), bare.Describe());
            var invalid = new (string Name, OverlayOperation Step)[]
            {
                ("empty asset", new OverlayOperation(Guid.NewGuid(), Guid.Empty)),
                ("pixels without size", step with { SizeMode = OverlaySizeMode.Pixels }),
                ("pixels zero", step with { SizeMode = OverlaySizeMode.Pixels, Width = 0 }),
                ("pixels too large", step with { SizeMode = OverlaySizeMode.Pixels, Width = ImageProcessingLimits.DefaultMaxDimension + 1 }),
                ("size outside pixel mode", step with { Width = 10 }),
                ("percent zero", step with { SizeMode = OverlaySizeMode.PercentOfImage }),
                ("percent too large", step with { SizeMode = OverlaySizeMode.PercentOfAsset, Percent = 1001 }),
                ("percent NaN", step with { SizeMode = OverlaySizeMode.PercentOfAsset, Percent = double.NaN }),
                ("percent outside mode", step with { Percent = 10 }),
                ("reference outside mode", step with { Reference = OverlayReference.ShorterSide }),
                ("opacity", step with { Opacity = 101 }),
                ("negative opacity", step with { Opacity = -1 }),
                ("fractional px offset", step with { OffsetX = 1.5 }),
                ("percent offset", step with { OffsetUnit = GeometryUnit.Percent, OffsetY = 100.5 }),
                ("offset reference with px", step with { OffsetReference = OverlayOffsetReference.ShorterSide }),
                ("unknown anchor", step with { Anchor = (CropAnchor)99 }),
                ("unknown mode", step with { SizeMode = (OverlaySizeMode)9 }),
            };
            var accepted = invalid.Where(c => new ImageEditPipeline([c.Step]).Problems().Count == 0).Select(c => c.Name).ToList();
            Check(accepted.Count == 0, "accepted: " + string.Join(", ", accepted));
            // A disabled invalid step is still reported, like other steps.
            Check(new ImageEditPipeline([step with { Enabled = false, Opacity = 200 }]).Problems().Count == 1, "disabled step not validated");
        });

        await test("IC-D D1: one asset shared by parallel conversions and a batch – identical results, no shared native state", async () =>
        {
            var asset = await Asset(Noise(64, 32, 7));
            var pipeline = new ImageEditPipeline([Step() with
            {
                SizeMode = OverlaySizeMode.PercentOfImage, Percent = 30, Reference = OverlayReference.ShorterSide,
                Anchor = CropAnchor.BottomLeft, OffsetUnit = GeometryUnit.Percent, OffsetX = 3, OffsetY = 3, OffsetReference = OverlayOffsetReference.ShorterSide,
            }]).WithAssets(new Dictionary<Guid, ImageAsset> { [AssetId] = asset });
            var sizes = new[] { (300, 300), (200, 400), (640, 360), (123, 457), (999, 101), (256, 256) };
            var sources = sizes.Select(s => Noise(s.Item1, s.Item2, s.Item1 + s.Item2)).ToArray();
            var sequential = new List<byte[]>();
            foreach (var source in sources) { var (image, error) = await Run(source, pipeline); using (image) { Check(image is not null, "" + error); sequential.Add(Rgba(image!)); } }
            var parallel = await Task.WhenAll(Enumerable.Range(0, 24).Select(async i =>
            {
                var (image, error) = await Run(sources[i % sources.Length], pipeline);
                using (image) { Check(image is not null, "" + error); return (i, Rgba(image!)); }
            }));
            foreach (var (i, pixels) in parallel) Check(pixels.AsSpan().SequenceEqual(sequential[i % sources.Length]), $"parallel result {i} differs");

            using var t = new TestDirectory();
            var inputs = new List<ImageBatchInput>();
            for (int i = 0; i < sources.Length; i++) { string path = t.PathOf($"in/{i}.png"); Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllBytes(path, sources[i]); inputs.Add(new(path)); }
            var settings = new ImageBatchSettings { OutputDirectory = t.PathOf("out"), Conversion = Png, Pipeline = pipeline, Workers = 4 };
            var result = await new ImageBatchEngine().RunAsync(t.Request(inputs, settings));
            Check(result.Error is null && result.Items.All(item => item.State == BatchItemState.Completed), "batch " + result.Error);
            for (int i = 0; i < sources.Length; i++)
            {
                using var output = new MagickImage(t.PathOf($"out/{i}.png"));
                Check(Rgba(output).AsSpan().SequenceEqual(sequential[i]), $"batch output {i} differs");
            }
            // A batch whose pipeline lacks the asset is refused before any item runs.
            var missing = await new ImageBatchEngine().RunAsync(t.Request(inputs, settings with { Pipeline = new ImageEditPipeline(pipeline.Operations), OutputDirectory = t.PathOf("out2") }));
            Check(missing.Error?.Code == ImageErrorCode.InvalidOptions && missing.Items.Length == 0 && !Directory.Exists(t.PathOf("out2")),
                "batch without asset: " + missing.Error);
            t.CleanTemps();
            Evidence.Add(new { test = "icd-d1-parallel", conversions = parallel.Length, batchItems = sources.Length });
        });

        await test("IC-D D1: cancellation of a conversion with a graphic", async () =>
        {
            var asset = await Asset(Solid(50, 50, 255, 0, 0));
            var pipeline = new ImageEditPipeline([Step() with { SizeMode = OverlaySizeMode.PercentOfImage, Percent = 50 }])
                .WithAssets(new Dictionary<Guid, ImageAsset> { [AssetId] = asset });
            bool cancelled = false;
            try { await Run(Canvas(500, 500, MagickColors.White), pipeline, new CancellationToken(true)); }
            catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled, "a cancelled conversion completed");
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(30));
            try { var (image, _) = await Run(Noise(2000, 1500, 3), pipeline, cts.Token); image?.Dispose(); }
            catch (OperationCanceledException) { }
            // The asset stays usable after a cancelled run.
            using var after = await Convert(Canvas(20, 20, MagickColors.White), asset, Step() with { SizeMode = OverlaySizeMode.Pixels, Width = 10 });
            Check(Box(after, Red)?.Count == 100, "asset unusable after cancellation");
        });
    }
}
