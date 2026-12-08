using ImageMagick;
using RadimHub.ImageProcessing;
using static Program;

/// <summary>
/// IC-E2: the geometry of the graphic crop editor is the geometry of the engine. Every area in whole pixels converts to the
/// values of the step (margins or rectangle, px or %) that the conversion cuts back to exactly that area, including odd,
/// tiny and very large inputs, and a real conversion with the stored crop cuts exactly the area of the step input.
/// </summary>
internal static class IceCropTests
{
    private static int Places(double value)
    {
        decimal d = (decimal)value; int places = 0;
        while (d != Math.Truncate(d) && places < 10) { d *= 10; places++; }
        return places;
    }

    internal static async Task Run(Func<string, Func<Task>, Task> test)
    {
        await test("IC-E2 every pixel area converts to margins and rectangles in px and % that the engine cuts back exactly", () =>
        {
            var random = new Random(20261208);
            (int W, int H)[] sizes = [(1, 1), (2, 3), (3, 5), (7, 7), (101, 37), (640, 427), (9_999, 3), (10_001, 17), (16_384, 16_384), (16_383, 9)];
            int checkedAreas = 0, maxPlaces = 0;
            foreach (var (w, h) in sizes)
            {
                var areas = new List<ImageCropArea> { new(0, 0, w, h), new(w - 1, h - 1, 1, 1), new(0, 0, 1, 1) };
                for (int i = 0; i < 60; i++)
                {
                    int x = random.Next(w), y = random.Next(h);
                    areas.Add(new(x, y, 1 + random.Next(w - x), 1 + random.Next(h - y)));
                }
                foreach (var area in areas)
                foreach (var mode in new[] { CropMode.Margins, CropMode.Rectangle })
                foreach (var unit in new[] { GeometryUnit.Pixels, GeometryUnit.Percent })
                {
                    var id = Guid.NewGuid();
                    var stored = CropGeometry.FromArea(new CropOperation(id, enabled: false) { Mode = mode, Unit = unit }, area, w, h);
                    Check(stored is not null, $"{mode} {unit} {area} of {w}×{h} not representable");
                    Check(stored!.Id == id && !stored.Enabled && stored.Mode == mode && stored.Unit == unit, "identity, state, mode or unit changed");
                    var back = CropGeometry.Area(stored, w, h, out var problem);
                    Check(back == area, $"{mode} {unit} {area} of {w}×{h} cut as {back} ({problem?.Message})");
                    double[] values = [.. stored.Margins.All, stored.X, stored.Y, stored.Width, stored.Height];
                    if (unit == GeometryUnit.Pixels) Check(values.All(v => v == Math.Floor(v)), "px values are whole");
                    else
                    {
                        int places = values.Max(Places);
                        Check(places <= 6, "too many decimals " + places);
                        // Up to 10 000 px, two decimals are always enough (one hundredth of a percent is at most one pixel).
                        if (w <= 10_000 && h <= 10_000) Check(places <= 2, $"{area} of {w}×{h} needed {places} decimals");
                        maxPlaces = Math.Max(maxPlaces, places);
                    }
                    checkedAreas++;
                }
            }
            Evidence.Add($"{checkedAreas} areas round-tripped, at most {maxPlaces} decimals of a percentage");
            return Task.CompletedTask;
        });

        await test("IC-E2 ratio crops have no free area, areas outside the input are refused, invalid steps report the reason", () =>
        {
            var ratio = new CropOperation(Guid.NewGuid()) { Mode = CropMode.AspectRatio, Ratio = new(4, 3), Anchor = CropAnchor.Top };
            Check(CropGeometry.FromArea(ratio, new(0, 0, 10, 10), 100, 100) is null, "ratio crop got a free area");
            Check(CropGeometry.Area(ratio, 100, 60, out _) == new ImageCropArea(10, 0, 80, 60), "ratio crop area");
            var rect = new CropOperation(Guid.NewGuid()) { Mode = CropMode.Rectangle };
            foreach (var outside in new ImageCropArea[] { new(-1, 0, 5, 5), new(0, 0, 0, 5), new(96, 0, 5, 5), new(0, 0, 100, 101) })
                Check(CropGeometry.FromArea(rect, outside, 100, 100) is null, "outside area accepted " + outside);
            var tooLarge = new CropOperation(Guid.NewGuid()) { Mode = CropMode.Rectangle, X = 50, Y = 0, Width = 60, Height = 10 };
            Check(CropGeometry.Area(tooLarge, 100, 100, out var problem) is null && problem is { Code: ImageErrorCode.InvalidOptions } &&
                problem.Message.Contains("přesahuje"), "out of bounds step: " + problem?.Message);
            var nothing = new CropOperation(Guid.NewGuid()) { Mode = CropMode.Margins, Margins = new(50, 0, 50, 0) };
            Check(CropGeometry.Area(nothing, 100, 100, out problem) is null && problem is not null, "empty margins accepted");
            Check(CropGeometry.Area(rect with { Width = 10, Height = 10 }, 0, 10, out problem) is null && problem is not null, "empty input accepted");
            return Task.CompletedTask;
        });

        await test("IC-E2 a conversion with the stored crop cuts exactly that area of the step input (odd size, percent, after a resize)", async () =>
        {
            using var t = new TestDirectory();
            string source = t.PathOf("photo.png");
            await File.WriteAllBytesAsync(source, IcdTargetMeasure.Photo(333, 211, 7));
            var renderer = new ImagePreviewRenderer();
            var cropId = Guid.NewGuid();
            var resize = new ResizeOperation(Guid.NewGuid(), new() { Mode = ImageResizeMode.Percentage, Percent = 61 });
            foreach (var unit in new[] { GeometryUnit.Pixels, GeometryUnit.Percent })
            foreach (var mode in new[] { CropMode.Margins, CropMode.Rectangle })
            {
                var pipeline = new ImageEditPipeline([resize, new CropOperation(cropId) { Mode = mode, Unit = unit }]);
                var input = await renderer.RenderAsync(source, new(ImagePreviewKind.StepInput) { Pipeline = pipeline, StepId = cropId });
                Check(input.Succeeded && !input.Reduced, "step input: " + input.Error?.Message);
                var area = new ImageCropArea(input.Width / 3 + 1, 5, input.Width / 2 - 1, input.Height - 11);
                var crop = CropGeometry.FromArea(new CropOperation(cropId) { Mode = mode, Unit = unit }, area, input.Width, input.Height)!;
                var full = new ImageEditPipeline([resize, crop]);
                var result = await renderer.RenderAsync(source, new(ImagePreviewKind.Result) { Conversion = new() { Format = ImageFileFormat.Png }, Pipeline = full });
                Check(result.Succeeded && result.Width == area.Width && result.Height == area.Height, $"{mode} {unit}: {result.Width}×{result.Height} for {area}");
                using var expected = new MagickImage(input.Png!);
                expected.Crop(new MagickGeometry(area.X, area.Y, (uint)area.Width, (uint)area.Height));
                expected.ResetPage();
                using var actual = new MagickImage(result.Png!);
                Check(expected.Compare(actual, ErrorMetric.Absolute) == 0, $"{mode} {unit}: pixels differ from the area of the step input");
            }
            Evidence.Add("step input 203×129 (61 % of 333×211): margins and rectangle in px and % cut identical pixels");
        });
    }
}
