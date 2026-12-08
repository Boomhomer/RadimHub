using ImageMagick;
using RadimHub.ImageProcessing;
using static IccGeometryTests;
using static Program;

/// <summary>IC-C5: regression checks of the independent review findings P3-01 and P3-02.</summary>
internal static class IccReviewTests
{
    private static readonly ImageProcessor Processor = new();
    private static readonly ImageConversionOptions Png = new() { Format = ImageFileFormat.Png };
    private static readonly ImageProcessingLimits Limits = new();

    private static readonly AspectRatio[] Ratios =
    [
        new(1, 1), new(4, 3), new(3, 2), new(16, 9), new(5, 4), new(2, 3), new(3, 4), new(9, 16),
        new(1, 100), new(100, 1), new(2.5, 1), new(1.618, 1), new(7, 5), new(1, 3.3),
    ];

    /// <summary>An image of distinct pixels, so that any resampling or shift changes the comparison.</summary>
    private static string Noise(TestDirectory t, int width, int height)
    {
        using var image = new MagickImage(MagickColors.Black, (uint)width, (uint)height);
        var random = new Random(width * 7919 + height);
        using (var pixels = image.GetPixels())
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                pixels.SetPixel(x, y, [(byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256)]);
        string path = t.PathOf($"noise-{width}x{height}.png");
        image.Write(path, MagickFormat.Png);
        return path;
    }

    private static ResizeOperation AspectCrop(AspectRatio ratio, CropAnchor anchor) =>
        new ResizeOperation(Guid.NewGuid(), new() { Mode = ImageResizeMode.AspectRatio, Anchor = anchor }) { Ratio = ratio, Fit = AspectFit.Crop };

    internal static async Task Run(Func<string, Func<Task>, Task> test)
    {
        await test("IC-C5 P3-01: a ratio crop without a target size resolves to scale 1 for every size 1–80 px and every ratio", () =>
        {
            int checkedCases = 0;
            var failures = new List<string>();
            foreach (var ratio in Ratios)
            for (int w = 1; w <= 80; w++)
            for (int h = 1; h <= 80; h++)
            {
                var step = AspectCrop(ratio, CropAnchor.Center);
                var resolved = step.For(w, h, Limits);
                var inner = ImageGeometry.InnerBox(w, h, ratio.Value);
                var scaled = ImageTransforms.ScaledSize(w, h, resolved, Limits);
                var predicted = Processor.PredictSize(new(ImageFileFormat.Png, w, h, 8, false, 1, "sRGB", false), Png, new([step]));
                checkedCases++;
                if (resolved.Width > w || resolved.Height > h || (resolved.Width, resolved.Height) != inner || scaled != (w, h) || predicted != inner)
                    failures.Add($"{w}×{h} {ratio.Width}:{ratio.Height} → box {resolved.Width}×{resolved.Height}, scaled {scaled}, predicted {predicted}");
            }
            Check(failures.Count == 0, string.Join("; ", failures.Take(10)));
            Evidence.Add(new { test = "icc5-p3-01-sweep", checkedCases, failures = failures.Count });
            return Task.CompletedTask;
        });

        await test("IC-C5 P3-01: the ratio crop keeps the original pixels – identical to the direct crop, odd and tiny sizes, nine anchors", async () =>
        {
            using var t = new TestDirectory();
            var sizes = new (int W, int H, bool AllAnchors)[]
            {
                (1, 1, false), (2, 1, false), (1, 2, false), (3, 2, false), (7, 3, true), (5, 9, true), (101, 67, true), (67, 101, false), (333, 1, false), (1, 257, false),
            };
            int compared = 0;
            foreach (var (w, h, all) in sizes)
            {
                string source = Noise(t, w, h);
                using var original = new MagickImage(source);
                foreach (var ratio in Ratios)
                foreach (var anchor in all ? Enum.GetValues<CropAnchor>() : [CropAnchor.Center, CropAnchor.BottomRight])
                {
                    var (cw, ch) = ImageGeometry.InnerBox(w, h, ratio.Value);
                    var (x, y) = Expected(anchor, w - cw, h - ch);
                    using var expected = (MagickImage)original.Clone();
                    expected.Crop(new MagickGeometry(x, y, (uint)cw, (uint)ch)); expected.ResetPage();
                    using var resized = await Converted(source, AspectCrop(ratio, anchor));
                    using var direct = await Converted(source, new CropOperation(Guid.NewGuid()) { Mode = CropMode.AspectRatio, Ratio = ratio, Anchor = anchor });
                    string label = $"{w}×{h} {ratio.Width}:{ratio.Height} {anchor}";
                    Check(resized.Width == cw && resized.Height == ch, $"{label}: {resized.Width}×{resized.Height}, expected {cw}×{ch}");
                    Check(resized.Compare(expected, ErrorMetric.Absolute) == 0, $"{label}: pixels differ from the direct cut of the source");
                    Check(resized.Compare(direct, ErrorMetric.Absolute) == 0, $"{label}: resize step differs from the crop step");
                    compared++;
                }
            }
            Evidence.Add(new { test = "icc5-p3-01-pixels", compared });
        });

        await test("IC-C5 P3-02: colour border – a fully transparent pixel is never a visible colour, its hidden RGB never matters", () =>
        {
            var white = RgbaColor.White;
            var translucentWhite = new RgbaColor(255, 255, 255, 128);
            var cases = new (string Name, IBorderTest Test, byte R, byte G, byte B, byte A, bool Border)[]
            {
                // Opaque reference with the highest tolerance: transparency is not white.
                ("opaque white, tol 255, transparent hidden white", new ColorBorder(white, 255), 255, 255, 255, 0, false),
                ("opaque white, tol 255, transparent hidden black", new ColorBorder(white, 255), 0, 0, 0, 0, false),
                // Translucent reference: the result does not depend on the hidden RGB of a transparent pixel.
                ("alpha 128 ref, tol 130, transparent hidden white", new ColorBorder(translucentWhite, 130), 255, 255, 255, 0, false),
                ("alpha 128 ref, tol 130, transparent hidden black", new ColorBorder(translucentWhite, 130), 0, 0, 0, 0, false),
                ("alpha 128 ref, tol 130, visible near pixel", new ColorBorder(translucentWhite, 130), 250, 250, 250, 200, true),
                // Two fully transparent pixels are equal whatever their hidden colour (also the uniform-colour corner).
                ("transparent ref, tol 0, transparent other RGB", new ColorBorder(new RgbaColor(200, 10, 10, 0), 0), 0, 0, 0, 0, true),
                ("transparent ref, tol 0, barely visible", new ColorBorder(RgbaColor.Transparent, 0), 0, 0, 0, 1, false),
                // A transparent reference compares alpha only, like the transparent mode.
                ("transparent ref, tol 10, alpha 5 hidden red", new ColorBorder(RgbaColor.Transparent, 10), 255, 0, 0, 5, true),
                ("transparent ref, tol 10, alpha 11", new ColorBorder(RgbaColor.Transparent, 10), 0, 0, 0, 11, false),
                // Opaque comparisons are unchanged.
                ("opaque white, tol 5, 250 grey", new ColorBorder(white, 5), 250, 250, 250, 255, true),
                ("opaque white, tol 5, 249 grey", new ColorBorder(white, 5), 249, 250, 250, 255, false),
                ("opaque white, tol 5, alpha 250", new ColorBorder(white, 5), 255, 255, 255, 250, true),
                ("opaque white, tol 5, alpha 249", new ColorBorder(white, 5), 255, 255, 255, 249, false),
                // The legacy white trim and the separate transparent mode keep their meaning.
                ("legacy white, transparent", new WhiteBorder(250), 0, 0, 0, 0, true),
                ("legacy white, translucent white", new WhiteBorder(250), 255, 255, 255, 254, false),
                ("legacy white, opaque 250", new WhiteBorder(250), 250, 250, 250, 255, true),
                ("transparent mode, tol 0, hidden white", new TransparentBorder(0), 255, 255, 255, 0, true),
                ("transparent mode, tol 0, alpha 1", new TransparentBorder(0), 255, 255, 255, 1, false),
            };
            var wrong = cases.Where(c => c.Test.IsBorder(c.R, c.G, c.B, c.A) != c.Border).Select(c => c.Name).ToList();
            Check(wrong.Count == 0, "Wrong border test: " + string.Join("; ", wrong));
            Evidence.Add(new { test = "icc5-p3-02-table", cases = cases.Length });
            return Task.CompletedTask;
        });

        await test("IC-C5 P3-02: automatic crop of transparent borders does not depend on the hidden RGB", () =>
        {
            // 20 × 10 transparent with hidden colour, opaque red 4 × 2 at (8, 4), optionally a halo of alpha 5 around it.
            MagickImage Image((byte R, byte G, byte B) hidden, bool halo = false, (byte R, byte G, byte B, byte A)? corner = null)
            {
                var image = new MagickImage(MagickColors.Transparent, 20, 10);
                using var pixels = image.GetPixels();
                for (int y = 0; y < 10; y++)
                for (int x = 0; x < 20; x++)
                {
                    bool content = x is >= 8 and < 12 && y is >= 4 and < 6;
                    bool ring = halo && x is >= 7 and < 13 && y is >= 3 and < 7;
                    byte[] value = content ? [255, 0, 0, 255] : ring ? [255, 0, 0, 5] : [hidden.R, hidden.G, hidden.B, 0];
                    pixels.SetPixel(x, y, value);
                }
                if (corner is { } c) pixels.SetPixel(0, 0, [c.R, c.G, c.B, c.A]);
                return image;
            }
            (uint, uint) Crop(MagickImage image, AutoCropOperation operation)
            {
                using (image) { ImageTransforms.AutoCrop(image, operation, CancellationToken.None); return (image.Width, image.Height); }
            }
            var translucent = new AutoCropOperation(Guid.NewGuid()) { Mode = AutoCropMode.ReferenceColor, Color = new(255, 255, 255, 128), Tolerance = 130 };
            var hiddenWhite = Crop(Image((255, 255, 255)), translucent);
            var hiddenBlack = Crop(Image((0, 0, 0)), translucent);
            Check(hiddenWhite == hiddenBlack && hiddenWhite == (20u, 10u), $"Hidden RGB decided the crop: white {hiddenWhite}, black {hiddenBlack}");
            var opaqueMax = new AutoCropOperation(Guid.NewGuid()) { Mode = AutoCropMode.ReferenceColor, Color = RgbaColor.White, Tolerance = 255 };
            Check(Crop(Image((255, 255, 255)), opaqueMax) == (20u, 10u), "Transparent border treated as white");
            // Uniform colour with a transparent corner of another hidden colour: the whole transparent border goes.
            var uniform = new AutoCropOperation(Guid.NewGuid());
            Check(Crop(Image((0, 0, 0), corner: (255, 255, 255, 0)), uniform) == (4u, 2u), "Transparent corner of another hidden colour");
            // A transparent reference with tolerance behaves like the transparent mode: the faint halo is border too.
            var clear = new AutoCropOperation(Guid.NewGuid()) { Mode = AutoCropMode.ReferenceColor, Color = RgbaColor.Transparent, Tolerance = 10 };
            var asTransparent = new AutoCropOperation(Guid.NewGuid()) { Mode = AutoCropMode.Transparent, Tolerance = 10 };
            var byReference = Crop(Image((0, 0, 0), halo: true), clear);
            Check(byReference == (4u, 2u) && byReference == Crop(Image((0, 0, 0), halo: true), asTransparent), "Transparent reference differs from transparent mode: " + byReference);
            return Task.CompletedTask;
        });
    }
}
