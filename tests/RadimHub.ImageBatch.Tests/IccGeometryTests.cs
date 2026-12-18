using ImageMagick;
using RadimHub.ImageProcessing;
using static Program;

/// <summary>IC-C: geometry of the editing pipeline – resize modes, anchors, filters (RH-005, RH-051, RH-028, F-10).</summary>
internal static class IccGeometryTests
{
    private static readonly ImageProcessor Processor = new();
    private static readonly ImageConversionOptions Png = new() { Format = ImageFileFormat.Png };
    private static readonly CropAnchor[] Anchors = Enum.GetValues<CropAnchor>();

    internal static async Task<(ImageConversionResult Result, MagickImage? Image)> Execute(string path, ImageEditPipeline pipeline, ImageConversionOptions? options = null)
    {
        await using var input = File.OpenRead(path);
        using var output = new MemoryStream();
        var result = await Processor.ConvertAsync(input, output, options ?? Png, pipeline);
        return (result, result.Succeeded ? new MagickImage(output.ToArray()) : null);
    }

    internal static async Task<MagickImage> Converted(string path, params ImageEditOperation[] steps)
    {
        var (result, image) = await Execute(path, new(steps));
        Check(result.Succeeded, result.Error?.ToString() ?? "");
        return image!;
    }

    internal static ResizeOperation Step(ImageResizeOptions resize) => new(Guid.NewGuid(), resize);

    /// <summary>A solid image, optionally with a transparent background and a coloured rectangle.</summary>
    internal static string Solid(TestDirectory t, string name, int width, int height, string color, string? background = null, (int X, int Y, int W, int H)? rect = null)
    {
        using var image = new MagickImage(new MagickColor(background ?? color), (uint)width, (uint)height);
        if (rect is { } r)
            image.Draw(new ImageMagick.Drawing.Drawables().FillColor(new MagickColor(color)).Rectangle(r.X, r.Y, r.X + r.W - 1, r.Y + r.H - 1));
        string path = t.PathOf(name);
        image.Write(path, MagickFormat.Png);
        return path;
    }

    /// <summary>Bounding box of pixels whose alpha is above zero and whose colour differs from <paramref name="background"/>.</summary>
    internal static (int X, int Y, int W, int H) Content(MagickImage image, Func<IMagickColor<byte>, bool> isContent)
    {
        int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
        using var pixels = image.GetPixels();
        for (int y = 0; y < image.Height; y++)
        for (int x = 0; x < image.Width; x++)
        {
            if (!isContent(pixels.GetPixel(x, y).ToColor()!)) continue;
            left = Math.Min(left, x); top = Math.Min(top, y); right = Math.Max(right, x); bottom = Math.Max(bottom, y);
        }
        return right < 0 ? (0, 0, 0, 0) : (left, top, right - left + 1, bottom - top + 1);
    }

    internal static bool Red(IMagickColor<byte> c) => c.A > 128 && c.R > 200 && c.G < 60 && c.B < 60;
    internal static IMagickColor<byte> Pixel(MagickImage image, int x, int y) { using var p = image.GetPixels(); return p.GetPixel(x, y).ToColor()!; }

    internal static (int X, int Y) Expected(CropAnchor anchor, int excessX, int excessY)
    {
        string name = anchor.ToString();
        int x = name.EndsWith("Left") ? 0 : name.EndsWith("Right") ? excessX : excessX / 2;
        int y = name.StartsWith("Top") ? 0 : name.StartsWith("Bottom") ? excessY : excessY / 2;
        return (x, y);
    }

    internal static async Task Run(Func<string, Func<Task>, Task> test)
    {
        await test("IC-C F-10: Pad in a pipeline step places the content by each of the nine anchors", async () =>
        {
            using var t = new TestDirectory();
            string source = Solid(t, "red.png", 40, 20, "#ff0000");
            var placements = new List<string>();
            foreach (var anchor in Anchors)
            {
                // No upscale: the 40 × 20 content stays and the 60 × 50 canvas is filled transparently around it.
                using var image = await Converted(source, Step(new() { Mode = ImageResizeMode.Pad, Width = 60, Height = 50, PaddingColor = RgbaColor.Transparent }) with { PadAnchor = anchor });
                var (x, y) = Expected(anchor, 20, 30);
                var box = Content(image, Red);
                Check(image.Width == 60 && image.Height == 50 && box == (x, y, 40, 20), $"{anchor}: {box}");
                Check(Pixel(image, x == 0 ? 59 : 0, y == 0 ? 49 : 0).A == 0, $"{anchor}: the fill is not transparent");
                placements.Add($"{anchor}={box.X},{box.Y}");
            }
            Evidence.Add(new { test = "icc-f10-pad-anchors", placements });
        });

        await test("IC-C F-10: fixed options keep the centred Pad and refuse the new modes and anchors (Synapse unchanged)", async () =>
        {
            using var t = new TestDirectory();
            string source = Solid(t, "red.png", 40, 20, "#ff0000");
            await using (var input = File.OpenRead(source))
            {
                using var output = new MemoryStream();
                var fixedPad = await Processor.ConvertAsync(input, output, Png with { Resize = new() { Mode = ImageResizeMode.Pad, Width = 60, Height = 50, Anchor = CropAnchor.BottomRight, PaddingColor = RgbaColor.Transparent } });
                Check(fixedPad.Succeeded, fixedPad.Error?.ToString() ?? "");
                using var image = new MagickImage(output.ToArray());
                Check(Content(image, Red) == (10, 15, 40, 20), "Fixed Pad left the centre: " + Content(image, Red));
            }
            foreach (var resize in new ImageResizeOptions[]
            {
                new() { Mode = ImageResizeMode.Cover, Width = 10, Height = 10 }, new() { Mode = ImageResizeMode.Stretch, Width = 10, Height = 10 },
                new() { Mode = ImageResizeMode.AspectRatio }, new() { Mode = ImageResizeMode.FillCrop, Width = 10, Height = 10, Anchor = CropAnchor.Top },
                new() { Mode = ImageResizeMode.Fit, Width = 10, Height = 10, Anchor = CropAnchor.Bottom },
            })
                Check(Processor.ValidateOptions(Png with { Resize = resize }) is { Code: ImageErrorCode.InvalidOptions }, "Fixed options accepted " + resize);
        });

        await test("IC-C FillCrop: the nine anchors choose the cut-out, the legacy three stay as before", async () =>
        {
            using var t = new TestDirectory();
            // A 90 × 30 strip with a red middle third and a 30 × 90 strip likewise: FillCrop 30 × 30 keeps scale 1 and
            // cuts one third, so the red block shows exactly when the anchor is centred on that axis.
            string wide = Solid(t, "wide.png", 90, 30, "#ff0000", "#0000ff", (30, 0, 30, 30));
            string tall = Solid(t, "tall.png", 30, 90, "#ff0000", "#0000ff", (0, 30, 30, 30));
            var cut = new List<string>();
            foreach (var anchor in Anchors)
            {
                var (x, y) = Expected(anchor, 60, 60);
                foreach (var (source, centred) in new[] { (wide, x == 30), (tall, y == 30) })
                {
                    using var image = await Converted(source, Step(new() { Mode = ImageResizeMode.FillCrop, Width = 30, Height = 30, Anchor = anchor }));
                    var box = Content(image, Red);
                    Check(image.Width == 30 && image.Height == 30 && box == (centred ? (0, 0, 30, 30) : (0, 0, 0, 0)), $"{anchor} {Path.GetFileName(source)}: {box}");
                    // Left/top shows blue at its start, right/bottom ends with blue as well; the corner tells which third.
                    if (!centred) cut.Add($"{anchor}:{Path.GetFileName(source)}");
                }
            }
            // Outer thirds: left/top vs right/bottom are told apart by a marker in the first third.
            string marked = Solid(t, "marked.png", 90, 30, "#00ff00", "#0000ff", (0, 0, 30, 30));
            foreach (var anchor in Anchors)
            {
                using var image = await Converted(marked, Step(new() { Mode = ImageResizeMode.FillCrop, Width = 30, Height = 30, Anchor = anchor }));
                bool green = Pixel(image, 15, 15).G > 200;
                Check(green == anchor.ToString().EndsWith("Left"), $"{anchor}: first third {(green ? "" : "not ")}taken");
            }
            Evidence.Add(new { test = "icc-fillcrop-anchors", outerCuts = cut.Count });
        });

        await test("IC-C RH-005: Cover (shortest side), Stretch and the no-upscale rule", async () =>
        {
            using var t = new TestDirectory();
            string big = Solid(t, "big.png", 300, 200, "#336699"), small = Solid(t, "small.png", 50, 40, "#336699");
            using (var image = await Converted(big, Step(new() { Mode = ImageResizeMode.Cover, Width = 100, Height = 100 })))
                Check(image.Width == 150 && image.Height == 100, $"Cover {image.Width}×{image.Height}");
            using (var image = await Converted(small, Step(new() { Mode = ImageResizeMode.Cover, Width = 100, Height = 100 })))
                Check(image.Width == 50 && image.Height == 40, "Cover enlarged without permission");
            using (var image = await Converted(small, Step(new() { Mode = ImageResizeMode.Cover, Width = 100, Height = 100, AllowUpscale = true })))
                Check(image.Width == 125 && image.Height == 100, $"Cover upscale {image.Width}×{image.Height}");
            using (var image = await Converted(big, Step(new() { Mode = ImageResizeMode.Stretch, Width = 100, Height = 100 })))
                Check(image.Width == 100 && image.Height == 100, "Stretch");
            var (refused, _) = await Execute(small, new([Step(new() { Mode = ImageResizeMode.Stretch, Width = 60, Height = 30 })]));
            Check(refused.Error is { Code: ImageErrorCode.InvalidOptions }, "Stretch enlarged a side without permission");
            using (var image = await Converted(small, Step(new() { Mode = ImageResizeMode.Stretch, Width = 60, Height = 30, AllowUpscale = true })))
                Check(image.Width == 60 && image.Height == 30, "Stretch upscale");
            // Odd sizes: the defining side matches the box, the other is rounded half away from zero and never below it.
            string odd = Solid(t, "odd.png", 101, 67, "#336699");
            using (var image = await Converted(odd, Step(new() { Mode = ImageResizeMode.Cover, Width = 50, Height = 50 })))
                Check(image.Width == 75 && image.Height == 50, $"Cover rounding {image.Width}×{image.Height}");
        });

        await test("IC-C RH-005: target aspect ratio with and without a target size, all strategies", async () =>
        {
            using var t = new TestDirectory();
            string source = Solid(t, "wide.png", 300, 200, "#ff0000");
            var cases = new (AspectRatio Ratio, AspectFit Fit, int? Width, int? Height, int W, int H)[]
            {
                (new(1, 1), AspectFit.Crop, null, null, 200, 200), (new(1, 1), AspectFit.Pad, null, null, 300, 300),
                (new(1, 1), AspectFit.Stretch, null, null, 200, 200), (new(16, 9), AspectFit.Crop, 160, null, 160, 90),
                (new(16, 9), AspectFit.Contain, 160, null, 135, 90), (new(16, 9), AspectFit.Pad, null, 90, 160, 90),
                (new(16, 9), AspectFit.Stretch, 160, null, 160, 90), (new(3, 2), AspectFit.Crop, null, null, 300, 200),
                (new(9, 16), AspectFit.Crop, null, null, 113, 200), (new(9, 16), AspectFit.Pad, null, null, 300, 533),
                (new(2.5, 1), AspectFit.Crop, null, null, 300, 120),
            };
            var results = new List<string>();
            foreach (var c in cases)
            {
                var step = Step(new() { Mode = ImageResizeMode.AspectRatio, Width = c.Width, Height = c.Height, PaddingColor = RgbaColor.Transparent }) with { Ratio = c.Ratio, Fit = c.Fit };
                using var image = await Converted(source, step);
                Check(image.Width == c.W && image.Height == c.H, $"{c.Ratio} {c.Fit} {c.Width}/{c.Height}: {image.Width}×{image.Height}");
                var info = new ImageInformation(ImageFileFormat.Png, 300, 200, 8, false, 1, "sRGB", false);
                Check(Processor.PredictSize(info, Png, new([step])) == (c.W, c.H), "Prediction differs for " + c);
                results.Add($"{c.Ratio.Width}:{c.Ratio.Height} {c.Fit} → {image.Width}×{image.Height}");
            }
            // Pad without a target keeps the content at scale 1 and fills by the anchor (bottom: content at the end).
            var bottom = Step(new() { Mode = ImageResizeMode.AspectRatio, Anchor = CropAnchor.Bottom, PaddingColor = RgbaColor.Transparent }) with { Ratio = new(1, 1), Fit = AspectFit.Pad };
            using (var image = await Converted(source, bottom))
                Check(Content(image, Red) == (0, 100, 300, 200), "Aspect pad anchor: " + Content(image, Red));
            Evidence.Add(new { test = "icc-aspect-ratio", results });
        });

        await test("IC-C RH-005: invalid ratio, Contain without a size and limits are refused before allocation, also when disabled", async () =>
        {
            using var t = new TestDirectory();
            string source = Solid(t, "square.png", 400, 400, "#ff0000");
            ResizeOperation Aspect(AspectRatio? ratio, AspectFit fit, bool enabled = true) =>
                Step(new() { Mode = ImageResizeMode.AspectRatio }) with { Ratio = ratio, Fit = fit, Enabled = enabled };
            foreach (var step in new[]
            {
                Aspect(new(0, 1), AspectFit.Crop), Aspect(new(double.NaN, 1), AspectFit.Crop), Aspect(new(101, 1), AspectFit.Crop),
                Aspect(null, AspectFit.Crop), Aspect(new(1, 1), AspectFit.Contain), Aspect(new(1, 1), (AspectFit)9), Aspect(new(1, 0), AspectFit.Pad, enabled: false),
                Step(new() { Mode = ImageResizeMode.Fit, Width = 10, Height = 10 }) with { Ratio = new(1, 1) },
                Step(new() { Mode = ImageResizeMode.Fit, Width = 10, Height = 10 }) with { Fit = AspectFit.Pad },
                Step(new() { Mode = ImageResizeMode.Fit, Width = 10, Height = 10 }) with { Filter = (ResampleFilter)7 },
                Step(new() { Mode = ImageResizeMode.AspectRatio, Width = 10, Height = 10 }) with { Ratio = new(1, 1) },
                Step(new() { Mode = ImageResizeMode.Fit, Width = 10, Height = 10 }) with { PadAnchor = CropAnchor.Top },
                Step(new() { Mode = ImageResizeMode.Pad, Width = 10, Height = 10 }) with { PadAnchor = (CropAnchor)42, Enabled = false },
            })
                Check(new ImageEditPipeline([step]).Problems().Count == 1, "Accepted: " + step);
            // 100 : 1 padding of a 400 × 400 image needs 40 000 px (> 32 768 px): refused as a resource limit, nothing allocated.
            var (result, _) = await Execute(source, new([Aspect(new(100, 1), AspectFit.Pad)]));
            Check(result.Error is { Code: ImageErrorCode.ResourceLimit }, "Limit: " + result.Error);
            var info = new ImageInformation(ImageFileFormat.Png, 400, 400, 8, false, 1, "sRGB", false);
            Check(Processor.PredictSize(info, Png, new([Aspect(new(100, 1), AspectFit.Pad)])) is null, "Prediction of an over-limit box");
        });

        await test("IC-C RH-051: every filter resizes; Lanczos is the default and nearest neighbour keeps pixel art colours", async () =>
        {
            using var t = new TestDirectory();
            string checker = t.PathOf("checker.png");
            using (var image = new MagickImage(new MagickColor("#000000"), 8, 8))
            {
                for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++)
                    if ((x + y) % 2 == 0) image.Draw(new ImageMagick.Drawing.Drawables().FillColor(new MagickColor("#ffffff")).Point(x, y));
                image.Write(checker, MagickFormat.Png);
            }
            var hashes = new Dictionary<ResampleFilter, string>();
            foreach (var filter in Enum.GetValues<ResampleFilter>())
            {
                var step = Step(new() { Mode = ImageResizeMode.Width, Width = 20, AllowUpscale = true }) with { Filter = filter };
                using var image = await Converted(checker, step);
                Check(image.Width == 20 && image.Height == 20, $"{filter} size");
                hashes[filter] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(image.ToByteArray(MagickFormat.Rgba)));
                if (filter == ResampleFilter.NearestNeighbor)
                {
                    using var pixels = image.GetPixels();
                    for (int y = 0; y < 20; y++) for (int x = 0; x < 20; x++)
                    { var c = pixels.GetPixel(x, y).ToColor()!; Check(c.R is 0 or 255 && c.R == c.G && c.G == c.B, $"Nearest neighbour blended at {x},{y}: {c}"); }
                }
            }
            Check(hashes.Values.Distinct().Count() == hashes.Count, "Two filters gave the same pixels");
            Check(new ResizeOperation(Guid.NewGuid(), new()).Filter == ResampleFilter.Lanczos, "Default filter");
            // The default filter of a step gives the bytes of the fixed options (which always use Lanczos).
            string photo = Solid(t, "photo.png", 300, 200, "#ff0000", "#3366aa", (20, 30, 150, 90));
            var fit = new ImageResizeOptions { Mode = ImageResizeMode.Fit, Width = 97, Height = 97 };
            await using var input = File.OpenRead(photo);
            using var fixedOutput = new MemoryStream();
            Check((await Processor.ConvertAsync(input, fixedOutput, Png with { Resize = fit })).Succeeded);
            using var stepImage = await Converted(photo, Step(fit));
            using var fixedImage = new MagickImage(fixedOutput.ToArray());
            Check(stepImage.Compare(fixedImage, ErrorMetric.Absolute) == 0, "Lanczos step differs from fixed options");
            Evidence.Add(new { test = "icc-filters", filters = hashes.Keys.Select(k => k.ToString()).ToArray() });
        });

        await test("IC-C descriptions of existing steps are unchanged; new values are described", () =>
        {
            var id = Guid.NewGuid();
            string legacy = new ImageEditPipeline([
                new WhiteBorderTrimOperation(id, true, 240, 3),
                new ResizeOperation(Guid.NewGuid(), new() { Mode = ImageResizeMode.Pad, Width = 10, Height = 20, PaddingColor = RgbaColor.White }),
                new ResizeOperation(Guid.NewGuid(), new() { Mode = ImageResizeMode.FillCrop, Width = 5, Height = 6, Anchor = CropAnchor.TopLeft, AllowUpscale = true }),
            ]).Describe();
            Check(legacy == "1. Bílý ořez (práh 240, padding 3); 2. Resize Pad 10×20, barva #FFFFFFFF; 3. Resize FillCrop 5×6, zvětšování, ukotvení TopLeft", legacy);
            string added = new ImageEditPipeline([
                Step(new() { Mode = ImageResizeMode.Pad, Width = 10, Height = 20 }) with { Filter = ResampleFilter.Mitchell, PadAnchor = CropAnchor.Bottom },
                Step(new() { Mode = ImageResizeMode.AspectRatio, Width = 160 }) with { Ratio = new(16, 9), Fit = AspectFit.Crop },
            ]).Describe();
            Check(added == "1. Resize Pad 10×20, barva #FFFFFFFF, ukotvení Bottom, filtr Mitchell; 2. Resize AspectRatio šířka 160, poměr 16:9 Crop, ukotvení Center", added);
            return Task.CompletedTask;
        });
    }
}
