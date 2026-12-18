using System.Collections.Immutable;
using System.Security.Cryptography;
using ImageMagick;
using RadimHub.ImageProcessing;
using static Program;

/// <summary>IC-B B3: the orderable editing pipeline of the shared engine.</summary>
internal static class IcbPipelineTests
{
    private static readonly ImageProcessor Processor = new();

    private static async Task<byte[]> Convert(string path, ImageConversionOptions options, ImageEditPipeline? pipeline = null)
    {
        await using var input = File.OpenRead(path);
        using var output = new MemoryStream();
        var result = pipeline is null ? await Processor.ConvertAsync(input, output, options) : await Processor.ConvertAsync(input, output, options, pipeline);
        Check(result.Succeeded, result.Error?.ToString() ?? "");
        return output.ToArray();
    }

    private static ImageConversionOptions Fixed(ImageConversionOptions options) => options with { Resize = new(), WhiteBorderTrim = new() };

    private static string Bordered(TestDirectory t, string name, int width, int height, int border, MagickFormat format = MagickFormat.Png)
    {
        string path = t.PathOf(name);
        using var image = new MagickImage(new MagickColor("#ffffff"), (uint)width, (uint)height);
        image.Draw(new ImageMagick.Drawing.Drawables().FillColor(new MagickColor("#2c7fa1")).Rectangle(border, border, width - border - 1, height - border - 1));
        if (format == MagickFormat.Jpeg) { image.Quality = 92; var exif = new ExifProfile(); exif.SetValue(ExifTag.Orientation, (ushort)6); image.SetProfile(exif); image.Orientation = ImageMagick.Orientation.RightTop; }
        image.Write(path, format);
        return path;
    }

    internal static async Task Run(Func<string, Func<Task>, Task> test)
    {
        await test("IC-B B3 pipeline from options gives bit-identical output for deterministic encoders", async () =>
        {
            using var t = new TestDirectory();
            string png = Bordered(t, "a.png", 300, 200, 30), jpeg = Bordered(t, "b.jpg", 240, 160, 20, MagickFormat.Jpeg);
            var resizes = new ImageResizeOptions[]
            {
                new(), new() { Mode = ImageResizeMode.Fit, Width = 120, Height = 120 }, new() { Mode = ImageResizeMode.Width, Width = 97 },
                new() { Mode = ImageResizeMode.Percentage, Percent = 37.5 }, new() { Mode = ImageResizeMode.Pad, Width = 150, Height = 90, PaddingColor = new(10, 20, 30, 255) },
                new() { Mode = ImageResizeMode.FillCrop, Width = 80, Height = 80, Anchor = CropAnchor.TopLeft }
            };
            int compared = 0;
            foreach (string source in new[] { png, jpeg })
            foreach (var format in new[] { ImageFileFormat.Png, ImageFileFormat.Jpeg, ImageFileFormat.Bmp, ImageFileFormat.Tiff })
            foreach (bool trim in new[] { false, true })
            foreach (var resize in resizes)
            {
                var options = new ImageConversionOptions { Format = format, Resize = resize, WhiteBorderTrim = new() { Enabled = trim, Threshold = 240, Padding = 3 } };
                byte[] v1 = await Convert(source, options);
                byte[] v2 = await Convert(source, Fixed(options), ImageEditPipeline.FromOptions(options, Guid.NewGuid(), Guid.NewGuid()));
                Check(v1.AsSpan().SequenceEqual(v2), $"Different output: {Path.GetFileName(source)} {format} trim={trim} {resize.Mode}");
                compared++;
            }
            Evidence.Add(new { test = "icb-b3-equivalence", compared, formats = "PNG, JPEG, BMP, TIFF" });
        });

        await test("IC-B B3 order, repetition and disabled steps are applied as configured", async () =>
        {
            using var t = new TestDirectory(); string png = Bordered(t, "a.png", 300, 200, 30);
            var fixedOptions = new ImageConversionOptions { Format = ImageFileFormat.Png };
            var trim = new WhiteBorderTrimOperation(Guid.NewGuid(), threshold: 240, padding: 0);
            var pad = new ResizeOperation(Guid.NewGuid(), new() { Mode = ImageResizeMode.Pad, Width = 400, Height = 400 });
            async Task<(uint, uint)> Size(params ImageEditOperation[] steps)
            {
                using var image = new MagickImage(await Convert(png, fixedOptions, new(steps)));
                return (image.Width, image.Height);
            }
            Check(await Size(trim, pad) == (400, 400), "Trim then pad");
            Check(await Size(pad, trim) == (240, 140), "Pad then trim must remove the white padding again");
            Check(await Size(new ResizeOperation(Guid.NewGuid(), new() { Mode = ImageResizeMode.Width, Width = 150 }),
                new ResizeOperation(Guid.NewGuid(), new() { Mode = ImageResizeMode.Width, Width = 60 })) == (60, 40), "Repeated resize");
            Check(await Size(trim with { Enabled = false }, pad with { Enabled = false }) == (300, 200), "Disabled steps were applied");
            ImageInformation info;
            await using (var stream = File.OpenRead(png)) info = (await Processor.InspectAsync(stream)).Image!;
            Check(Processor.PredictSize(info, fixedOptions, new([pad, new ResizeOperation(Guid.NewGuid(), new() { Mode = ImageResizeMode.Percentage, Percent = 50 })])) == (200, 200));
            Check(Processor.PredictSize(info, fixedOptions, new([trim, pad])) is null, "Trim result is content dependent");
        });

        await test("IC-B B3 invalid sequences, limits and ambiguous options are refused", async () =>
        {
            using var t = new TestDirectory(); string png = Bordered(t, "a.png", 300, 200, 30);
            var fixedOptions = new ImageConversionOptions { Format = ImageFileFormat.Png };
            var id = Guid.NewGuid();
            var cases = new (string Name, ImageEditPipeline Pipeline, ImageConversionOptions Options)[]
            {
                ("too many", new(Enumerable.Range(0, ImageEditPipeline.MaxOperations + 1).Select(_ => new ResizeOperation(Guid.NewGuid(), new())).ToArray()), fixedOptions),
                ("duplicate id", new([new ResizeOperation(id, new()), new WhiteBorderTrimOperation(id)]), fixedOptions),
                ("empty id", new([new ResizeOperation(Guid.Empty, new())]), fixedOptions),
                ("invalid resize", new([new ResizeOperation(Guid.NewGuid(), new() { Mode = ImageResizeMode.Fit, Width = 10 })]), fixedOptions),
                ("invalid trim", new([new WhiteBorderTrimOperation(Guid.NewGuid(), padding: -1)]), fixedOptions),
                ("options and pipeline", ImageEditPipeline.CreateDefault(), fixedOptions with { Resize = new() { Mode = ImageResizeMode.Width, Width = 10 } }),
            };
            foreach (var (name, pipeline, options) in cases)
            {
                Check(Processor.ValidateOptions(options, pipeline) is not null, "Accepted: " + name);
                await using var input = File.OpenRead(png); using var output = new MemoryStream();
                var result = await Processor.ConvertAsync(input, output, options, pipeline);
                Check(!result.Succeeded && result.Error!.Code is ImageErrorCode.InvalidOptions or ImageErrorCode.ResourceLimit && output.Length == 0, "Converted: " + name);
            }
            // Intermediate results are limited like the final image (300x200 * 120x = 36000x24000 > 32768 px & 250 Mpx).
            var grow = new ImageEditPipeline([new ResizeOperation(Guid.NewGuid(), new() { Mode = ImageResizeMode.Percentage, Percent = 12000, AllowUpscale = true }),
                new ResizeOperation(Guid.NewGuid(), new() { Mode = ImageResizeMode.Percentage, Percent = 1 })]);
            await using (var input = File.OpenRead(png))
            {
                var result = await Processor.ConvertAsync(input, new MemoryStream(), fixedOptions, grow);
                Check(!result.Succeeded && result.Error!.Code == ImageErrorCode.ResourceLimit, "Oversized intermediate image was accepted");
            }
            Check(ImageEditPipeline.CreateDefault().Problems().Count == 0 && ImageEditPipeline.CreateDefault().Operations.Select(o => o.Type)
                .SequenceEqual([ImageEditOperationType.WhiteBorderTrim, ImageEditOperationType.Resize]) && !ImageEditPipeline.CreateDefault().Operations[0].Enabled);
        });
    }
}
