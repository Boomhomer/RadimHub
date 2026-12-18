using ImageMagick;
using RadimHub.ImageProcessing;
using static IccGeometryTests;
using static Program;

/// <summary>IC-C: crop, automatic crop, canvas and border steps of the editing pipeline (RH-006, RH-028).</summary>
internal static class IccOperationTests
{
    private static readonly ImageProcessor Processor = new();
    private static readonly ImageConversionOptions Png = new() { Format = ImageFileFormat.Png };
    private static ImageInformation Info(int w, int h) => new(ImageFileFormat.Png, w, h, 8, false, 1, "sRGB", false);
    private static CropOperation Crop() => new(Guid.NewGuid());
    private static CanvasOperation Canvas() => new(Guid.NewGuid());

    /// <summary>Converts and checks that the prediction (when known) equals the real size.</summary>
    private static async Task<MagickImage> Checked(string path, int w, int h, params ImageEditOperation[] steps)
    {
        var image = await Converted(path, steps);
        if (Processor.PredictSize(Info(w, h), Png, new(steps)) is { } predicted)
            Check(predicted == ((int)image.Width, (int)image.Height), $"Prediction {predicted} ≠ {image.Width}×{image.Height}");
        return image;
    }

    private static async Task<ImageProcessingError?> Fails(string path, params ImageEditOperation[] steps) => (await Execute(path, new(steps))).Result.Error;

    internal static async Task Run(Func<string, Func<Task>, Task> test)
    {
        await test("IC-C RH-006 manual crop: margins, rectangle and ratio in px and %, origin top left", async () =>
        {
            using var t = new TestDirectory();
            // 200 × 100 blue with a red 50 × 20 block at 60, 30.
            string source = Solid(t, "s.png", 200, 100, "#ff0000", "#0000ff", (60, 30, 50, 20));
            using (var image = await Checked(source, 200, 100, Crop() with { Margins = new(60, 30, 90, 50) }))
                Check(image.Width == 50 && image.Height == 20 && Content(image, Red) == (0, 0, 50, 20), "Margins px: " + Content(image, Red));
            using (var image = await Checked(source, 200, 100, Crop() with { Mode = CropMode.Rectangle, X = 60, Y = 30, Width = 50, Height = 20 }))
                Check(image.Width == 50 && image.Height == 20 && Content(image, Red) == (0, 0, 50, 20), "Rectangle px");
            // Percent: horizontal of the width, vertical of the height, rounded half away from zero (30 % of 200 = 60, 30 % of 100 = 30).
            using (var image = await Checked(source, 200, 100, Crop() with { Mode = CropMode.Rectangle, Unit = GeometryUnit.Percent, X = 30, Y = 30, Width = 25, Height = 20 }))
                Check(image.Width == 50 && image.Height == 20 && Content(image, Red) == (0, 0, 50, 20), "Rectangle %");
            using (var image = await Checked(source, 200, 100, Crop() with { Unit = GeometryUnit.Percent, Margins = new(30, 30, 45, 50) }))
                Check(image.Width == 50 && image.Height == 20, "Margins %");
            // 0.25 % of 200 = 0.5 px → 1 px (half away from zero).
            using (var image = await Checked(source, 200, 100, Crop() with { Unit = GeometryUnit.Percent, Margins = new(0.25, 0, 0, 0) }))
                Check(image.Width == 199, "Percent rounding " + image.Width);
            using (var image = await Checked(source, 200, 100, Crop() with { Mode = CropMode.AspectRatio, Ratio = new(1, 1), Anchor = CropAnchor.Left }))
                Check(image.Width == 100 && image.Height == 100 && Content(image, Red) == (60, 30, 40, 20), "Ratio left: " + Content(image, Red));
            using (var image = await Checked(source, 200, 100, Crop() with { Mode = CropMode.AspectRatio, Ratio = new(1, 1), Anchor = CropAnchor.Right }))
                Check(image.Width == 100 && Content(image, Red) == (0, 30, 10, 20), "Ratio right: " + Content(image, Red));
        });

        await test("IC-C RH-006 manual crop: outside the image or leaving nothing fails; invalid values are refused even when disabled", async () =>
        {
            using var t = new TestDirectory();
            string source = Solid(t, "s.png", 200, 100, "#336699");
            foreach (var step in new ImageEditOperation[]
            {
                Crop() with { Mode = CropMode.Rectangle, X = 150, Y = 0, Width = 60, Height = 10 },
                Crop() with { Margins = new(100, 0, 100, 0) },
                Crop() with { Mode = CropMode.Rectangle, X = 0, Y = 90, Width = 10, Height = 20 },
            })
            {
                var error = await Fails(source, step);
                Check(error is { Code: ImageErrorCode.InvalidOptions }, "Not refused: " + step);
                Check(Processor.PredictSize(Info(200, 100), Png, new([step])) is null, "Predicted an invalid crop");
            }
            foreach (var step in new CropOperation[]
            {
                Crop() with { Margins = new(-1, 0, 0, 0) }, Crop() with { Margins = new(1.5, 0, 0, 0) }, Crop() with { Margins = new(double.NaN, 0, 0, 0) },
                Crop() with { Unit = GeometryUnit.Percent, Margins = new(50, 0, 50, 0) }, Crop() with { Unit = GeometryUnit.Percent, Margins = new(101, 0, 0, 0) },
                Crop() with { Mode = CropMode.Rectangle, Width = 0, Height = 5 }, Crop() with { Mode = CropMode.Rectangle, Unit = GeometryUnit.Percent, X = 60, Width = 50, Height = 10 },
                Crop() with { Mode = CropMode.Rectangle, Width = 5, Height = 5, Margins = new(1, 0, 0, 0) }, Crop() with { Mode = CropMode.AspectRatio },
                Crop() with { Mode = CropMode.AspectRatio, Ratio = new(1, 1), Unit = GeometryUnit.Percent }, Crop() with { Anchor = CropAnchor.Top },
                Crop() with { Mode = (CropMode)7 }, Crop() with { Margins = new(1, 0, 0, 0), Enabled = false, Unit = (GeometryUnit)5 },
            })
                Check(new ImageEditPipeline([step]).Problems().Count == 1, "Accepted: " + step);
        });

        await test("IC-C RH-006 automatic crop: legacy white trim unchanged, colour, tolerance, padding and transparent borders", async () =>
        {
            using var t = new TestDirectory();
            string white = Solid(t, "white.png", 120, 80, "#ff0000", "#ffffff", (20, 10, 40, 30));
            // The historical white trim and the new reference-colour mode agree on a pure white border.
            using (var legacy = await Converted(white, new WhiteBorderTrimOperation(Guid.NewGuid(), true, 250, 0)))
            using (var auto = await Converted(white, new AutoCropOperation(Guid.NewGuid()) { Mode = AutoCropMode.ReferenceColor, Color = RgbaColor.White, Tolerance = 5 }))
                Check(legacy.Compare(auto, ErrorMetric.Absolute) == 0 && auto.Width == 40 && auto.Height == 30, "White border differs");
            // Uniform colour from the top left pixel, with padding limited by the image.
            string green = Solid(t, "green.png", 120, 80, "#ff0000", "#10a020", (20, 10, 40, 30));
            using (var image = await Converted(green, new AutoCropOperation(Guid.NewGuid()) { Padding = 5 }))
                Check(image.Width == 50 && image.Height == 40 && Content(image, Red) == (5, 5, 40, 30), "Uniform: " + Content(image, Red));
            using (var image = await Converted(green, new AutoCropOperation(Guid.NewGuid()) { Padding = 500 }))
                Check(image.Width == 120 && image.Height == 80, "Padding beyond the image");
            // Tolerance: a slightly different border (#18a828) counts as border only within the tolerance.
            string noisy = Solid(t, "noisy.png", 120, 80, "#ff0000", "#10a020", (20, 10, 40, 30));
            using (var image = new MagickImage(noisy)) { image.Draw(new ImageMagick.Drawing.Drawables().FillColor(new MagickColor("#18a828")).Rectangle(0, 79, 119, 79)); image.Write(noisy); }
            using (var image = await Converted(noisy, new AutoCropOperation(Guid.NewGuid()) { Tolerance = 4 }))
                Check(image.Height == 70, "Tolerance 4 crossed an 8-level difference: " + image.Height);
            using (var image = await Converted(noisy, new AutoCropOperation(Guid.NewGuid()) { Tolerance = 8 }))
                Check(image.Height == 30, "Tolerance 8: " + image.Height);
            // Transparent border: cropped by the transparent mode; a white-reference crop keeps it, as transparency is not white.
            string clear = Solid(t, "clear.png", 100, 60, "#ff0000", "#00000000", (30, 20, 10, 10));
            using (var image = await Converted(clear, new AutoCropOperation(Guid.NewGuid()) { Mode = AutoCropMode.Transparent, Tolerance = 0 }))
                Check(image.Width == 10 && image.Height == 10, "Transparent crop");
            using (var image = await Converted(clear, new AutoCropOperation(Guid.NewGuid()) { Mode = AutoCropMode.ReferenceColor, Color = RgbaColor.White, Tolerance = 10 }))
                Check(image.Width == 100 && image.Height == 60, "Transparency treated as white");
        });

        await test("IC-C RH-006 automatic crop: uniform and fully transparent images stay unchanged with a warning, never zero size", async () =>
        {
            using var t = new TestDirectory();
            foreach (var (name, color, mode) in new[] { ("solid.png", "#336699", AutoCropMode.UniformColor), ("empty.png", "#00000000", AutoCropMode.Transparent) })
            {
                string path = Solid(t, name, 64, 48, color);
                var (result, image) = await Execute(path, new([new AutoCropOperation(Guid.NewGuid()) { Mode = mode }]));
                using (image)
                    Check(result.Succeeded && image!.Width == 64 && image.Height == 48 && result.Image!.Warnings.Count(w => w.Contains("Automatický ořez")) == 1,
                        $"{name}: {result.Error} {string.Join("|", result.Image?.Warnings ?? [])}");
                Check(Processor.PredictSize(Info(64, 48), Png, new([new AutoCropOperation(Guid.NewGuid())])) is null, "Automatic crop predicted");
            }
            Check(new ImageEditPipeline([new AutoCropOperation(Guid.NewGuid()) { Color = RgbaColor.White }]).Problems().Count == 1, "Colour accepted outside the reference mode");
            Check(new ImageEditPipeline([new AutoCropOperation(Guid.NewGuid()) { Padding = -1, Enabled = false }]).Problems().Count == 1, "Negative padding accepted");
        });

        await test("IC-C RH-028 canvas: exact, relative, percent and ratio with nine anchors; smaller canvas crops or is refused", async () =>
        {
            using var t = new TestDirectory();
            string source = Solid(t, "red.png", 40, 20, "#ff0000");
            foreach (var anchor in Enum.GetValues<CropAnchor>())
            {
                using var image = await Checked(source, 40, 20, Canvas() with { Width = 60, Height = 50, Anchor = anchor });
                var (x, y) = Expected(anchor, 20, 30);
                Check(Content(image, Red) == (x, y, 40, 20) && Pixel(image, x == 0 ? 59 : 0, y == 0 ? 49 : 0).A == 0, $"{anchor}: {Content(image, Red)}");
            }
            using (var image = await Checked(source, 40, 20, Canvas() with { Mode = CanvasMode.Relative, Width = 10, Height = -4, Shrink = CanvasShrink.Crop }))
                Check(image.Width == 50 && image.Height == 16 && Content(image, Red) == (5, 0, 40, 16), "Relative: " + Content(image, Red));
            using (var image = await Checked(source, 40, 20, Canvas() with { Mode = CanvasMode.Percent, Width = 150, Height = 150, Anchor = CropAnchor.TopLeft }))
                Check(image.Width == 60 && image.Height == 30 && Content(image, Red) == (0, 0, 40, 20), "Percent");
            using (var image = await Checked(source, 40, 20, Canvas() with { Mode = CanvasMode.AspectRatio, Ratio = new(1, 1) }))
                Check(image.Width == 40 && image.Height == 40 && Content(image, Red) == (0, 10, 40, 20), "Ratio canvas");
            var refused = await Fails(source, Canvas() with { Width = 30, Height = 30 });
            Check(refused is { Code: ImageErrorCode.InvalidOptions } && refused.Message.Contains("menší"), "Smaller canvas not refused: " + refused);
            using (var image = await Checked(source, 40, 20, Canvas() with { Width = 30, Height = 30, Shrink = CanvasShrink.Crop, Anchor = CropAnchor.Right }))
                Check(image.Width == 30 && image.Height == 30 && Content(image, Red) == (0, 5, 30, 20), "Cropping canvas: " + Content(image, Red));
            // Limits are checked before allocation, the enlargement of a canvas needs no upscale permission.
            // A fixed over-limit size is refused by the validation of the steps, before any decoding.
            Check(await Fails(source, Canvas() with { Width = 16_000, Height = 16_000 }) is { Code: ImageErrorCode.InvalidOptions } e && e.Message.Contains("limit"), "Over-limit canvas");
            Check(await Fails(source, Canvas() with { Mode = CanvasMode.Relative, Width = ImageProcessingLimits.DefaultMaxDimension, Height = 0 }) is { Code: ImageErrorCode.ResourceLimit }, "Over-limit relative canvas");
            Check(new ImageEditPipeline([Canvas() with { Width = ImageProcessingLimits.DefaultMaxDimension + 1, Height = 10, Enabled = false }]).Problems().Count == 1, "Disabled over-limit canvas accepted");
            foreach (var step in new CanvasOperation[]
            {
                Canvas(), Canvas() with { Width = 10.5, Height = 10 }, Canvas() with { Mode = CanvasMode.Percent, Width = 0, Height = 10 },
                Canvas() with { Mode = CanvasMode.AspectRatio, Width = 10, Height = 10, Ratio = new(1, 1) }, Canvas() with { Mode = CanvasMode.AspectRatio },
                Canvas() with { Width = 10, Height = 10, Ratio = new(1, 1) }, Canvas() with { Width = 10, Height = 10, Shrink = (CanvasShrink)3 },
                Canvas() with { Mode = CanvasMode.Relative, Width = double.PositiveInfinity },
            })
                Check(new ImageEditPipeline([step]).Problems().Count == 1, "Accepted: " + step);
        });

        await test("IC-C RH-028 border and fill: four sides in px and %, transparent, black, white and custom colours keep alpha until encoding", async () =>
        {
            using var t = new TestDirectory();
            string source = Solid(t, "red.png", 40, 20, "#ff0000");
            var custom = new RgbaColor(10, 200, 30, 128);
            using (var image = await Checked(source, 40, 20, new BorderOperation(Guid.NewGuid()) { Edges = new(1, 2, 3, 4), Fill = custom }))
            {
                Check(image.Width == 44 && image.Height == 26 && Content(image, Red) == (1, 2, 40, 20), "Border px: " + Content(image, Red));
                var corner = Pixel(image, 0, 0);
                Check(corner.R == 10 && corner.G == 200 && corner.B == 30 && corner.A == 128, "Custom fill lost: " + corner);
            }
            // 10 % of the width on the sides (4 px), 50 % of the height on top and bottom (10 px).
            using (var image = await Checked(source, 40, 20, new BorderOperation(Guid.NewGuid()) { Unit = GeometryUnit.Percent, Edges = new(10, 50, 10, 50), Fill = new(0, 0, 0) }))
                Check(image.Width == 48 && image.Height == 40 && Pixel(image, 0, 0) is { R: 0, G: 0, B: 0, A: 255 }, "Border %");
            // JPEG composes transparency on the JPEG background (a format setting, default white).
            var (jpeg, encoded) = await Execute(source, new([new BorderOperation(Guid.NewGuid()) { Edges = new(5, 5, 5, 5), Fill = RgbaColor.Transparent }]),
                new ImageConversionOptions { Format = ImageFileFormat.Jpeg, Quality = 100 });
            using (encoded)
                Check(jpeg.Succeeded && Pixel(encoded!, 0, 0) is { R: > 250, G: > 250, B: > 250 }, "JPEG background");
            var (black, blackJpeg) = await Execute(source, new([new BorderOperation(Guid.NewGuid()) { Edges = new(5, 5, 5, 5), Fill = RgbaColor.Transparent }]),
                new ImageConversionOptions { Format = ImageFileFormat.Jpeg, Quality = 100, JpegBackground = new(0, 0, 0) });
            using (blackJpeg)
                Check(black.Succeeded && Pixel(blackJpeg!, 0, 0) is { R: < 5, G: < 5, B: < 5 }, "JPEG black background");
            // WebP and TIFF keep the alpha of a transparent border.
            foreach (var format in new[] { ImageFileFormat.WebP, ImageFileFormat.Tiff })
            {
                var (kept, image) = await Execute(source, new([new BorderOperation(Guid.NewGuid()) { Edges = new(5, 5, 5, 5), Fill = RgbaColor.Transparent }]),
                    new ImageConversionOptions { Format = format, WebPLossless = format == ImageFileFormat.WebP });
                using (image) Check(kept.Succeeded && Pixel(image!, 0, 0).A == 0, format + " lost alpha");
            }
            // Canvas and border keep the content and its alpha; Pad composes transparent content over its fill as it always did.
            string hole = Solid(t, "hole.png", 20, 10, "#ff0000", "#00000000", (0, 0, 5, 10));
            using (var image = await Converted(hole, new BorderOperation(Guid.NewGuid()) { Edges = new(5, 5, 5, 5), Fill = RgbaColor.White }))
                Check(Pixel(image, 20, 10).A == 0 && Pixel(image, 0, 0) is { R: 255, G: 255, B: 255, A: 255 }, "Border filled transparent content");
            using (var image = await Converted(hole, Canvas() with { Width = 30, Height = 30, Fill = RgbaColor.White }))
                Check(Pixel(image, 20, 15).A == 0 && Pixel(image, 0, 0).A == 255, "Canvas filled transparent content");
            foreach (var anchor in new[] { CropAnchor.Center, CropAnchor.TopLeft })
                using (var image = await Converted(hole, Step(new() { Mode = ImageResizeMode.Pad, Width = 30, Height = 30, PaddingColor = RgbaColor.White }) with { PadAnchor = anchor }))
                    Check(Pixel(image, anchor == CropAnchor.Center ? 20 : 15, anchor == CropAnchor.Center ? 15 : 5) is { R: 255, G: 255, B: 255, A: 255 }, anchor + ": Pad changed its composition");
            Check(new ImageEditPipeline([new BorderOperation(Guid.NewGuid()) { Edges = new(0, 0, 101, 0), Unit = GeometryUnit.Percent }]).Problems().Count == 1);
            Check(await Fails(source, new BorderOperation(Guid.NewGuid()) { Edges = new(ImageProcessingLimits.DefaultMaxDimension, 0, 0, 0) }) is { Code: ImageErrorCode.ResourceLimit }, "Border limit");
        });

        await test("IC-C pipeline of geometry steps through the batch engine with repetition and prediction", async () =>
        {
            using var t = new TestDirectory();
            string a = Solid(t, "a.png", 300, 200, "#ff0000", "#ffffff", (50, 40, 100, 60));
            var steps = new ImageEditOperation[]
            {
                new AutoCropOperation(Guid.NewGuid()) { Mode = AutoCropMode.ReferenceColor, Color = RgbaColor.White, Tolerance = 2 },
                new BorderOperation(Guid.NewGuid()) { Edges = new(10, 10, 10, 10), Fill = new(0, 0, 0) },
                new CanvasOperation(Guid.NewGuid()) { Mode = CanvasMode.AspectRatio, Ratio = new(1, 1), Fill = RgbaColor.White },
                new ResizeOperation(Guid.NewGuid(), new() { Mode = ImageResizeMode.Fit, Width = 60, Height = 60 }) { Filter = ResampleFilter.Mitchell },
                new BorderOperation(Guid.NewGuid()) { Edges = new(2, 2, 2, 2), Fill = new(0, 0, 255) },
            };
            var request = t.Request([new(a)], new ImageBatchSettings { OutputDirectory = t.PathOf("out"), Conversion = Png, Pipeline = new(steps) });
            var result = await new ImageBatchEngine().RunAsync(request);
            Check(result.Error is null && result.Items[0].State == BatchItemState.Completed, System.Text.Json.JsonSerializer.Serialize(result));
            using var image = new MagickImage(result.Items[0].Image!.OutputPath!);
            // 100 × 60 + border 10 = 120 × 80 → square 120 × 120 → fit 60 × 60 → border 2 = 64 × 64.
            Check(image.Width == 64 && image.Height == 64 && Pixel(image, 0, 0) is { B: 255, R: 0 }, $"{image.Width}×{image.Height}");
            Check(new ImageEditPipeline(steps).Describe().Contains("Automatický ořez ReferenceColor #FFFFFFFF"), new ImageEditPipeline(steps).Describe());
        });
    }
}
