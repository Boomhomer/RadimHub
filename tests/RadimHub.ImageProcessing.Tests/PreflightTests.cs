using System.Buffers.Binary;
using ImageMagick;
using RadimHub.ImageProcessing;
using Fixtures = RadimHub.ImageEngine.Probe.Fixtures;
using static Program;

internal static class PreflightTests
{
    internal static async Task Run(Suite suite)
    {
        foreach (ImageFileFormat format in Enum.GetValues<ImageFileFormat>())
            await suite.Run("B1 valid signature, dimensions and native ping: " + format, async () =>
            {
                using var input = System.IO.File.OpenRead(FilePath("input." + format));
                var result = await Processor.InspectAsync(input);
                Require(result.Succeeded && result.Image?.Format == format && result.Image.Width == 192 && result.Image.Height == 128, result.ToString());
                Require(input.CanRead);
            });
        await suite.Run("B1 relative stream offset", async () =>
        {
            using var input = new MemoryStream(); input.Write(new byte[37]);
            input.Write(System.IO.File.ReadAllBytes(FilePath("input.Png"))); input.Position = 37;
            Require((await Processor.InspectAsync(input)).Succeeded);
            Require(input.CanRead);
        });
        await suite.Run("B1 independent 16-bit PNG is reduced to 8 bits, with a transparent color it is refused", async () =>
        {
            string path = FilePath("16bit.png"); Fixtures.Png(path, 17, 11, sixteenBit: true);
            var read = await Processor.InspectFileAsync(path);
            Require(read is { Succeeded: true, Image: { BitDepth: 16, Width: 17, Height: 11 } }, read.ToString());
            byte[] source = System.IO.File.ReadAllBytes(path);
            Require((await Processor.ValidateRasterOriginalAsync(new MemoryStream(source))).Image is not null, "Original");
            Require((await ImageAsset.LoadAsync(source)).Succeeded, "Asset");
            using var expected = new MagickImage(source);
            foreach (var format in new[] { ImageFileFormat.Png, ImageFileFormat.Jpeg })
            {
                using var output = new MemoryStream();
                var converted = await Processor.ConvertAsync(new MemoryStream(source), output, new() { Format = format, Quality = 100 });
                Require(converted.Succeeded, converted.ToString());
                using var image = new MagickImage(output.ToArray());
                Require(image.Depth == 8 && image.Width == 17 && image.Height == 11, $"{format} {image.Depth}");
                if (format == ImageFileFormat.Png) Require(image.Compare(expected, ErrorMetric.Absolute) == 0, "Pixels");
            }
            // tRNS right after IHDR: six bytes for a true color picture.
            byte[] chunk = [0, 0, 0, 6, .. "tRNS"u8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
            uint crc = uint.MaxValue;
            foreach (byte value in chunk.AsSpan(4, 10))
            {
                crc ^= value;
                for (int bit = 0; bit < 8; bit++) crc = (crc & 1) == 0 ? crc >> 1 : crc >> 1 ^ 0xEDB88320;
            }
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(14), ~crc);
            byte[] keyed = [.. source[..33], .. chunk, .. source[33..]];
            Error(await Processor.InspectAsync(new MemoryStream(keyed)), ImageErrorCode.UnsupportedBitDepth);
        });
        await suite.Run("B1 APNG rejected despite reader first-image behavior", async () =>
        {
            string path = FilePath("animation.png"); Fixtures.Png(path, 32, 24, animated: true);
            Error(await Processor.InspectFileAsync(path), ImageErrorCode.UnsupportedAnimation);
        });
        await suite.Run("B1 WebP animation flag and frames rejected", async () =>
        {
            string path = FilePath("animation.webp");
            using (var frames = Frames()) frames.Write(path, MagickFormat.WebP);
            Error(await Processor.InspectFileAsync(path), ImageErrorCode.UnsupportedAnimation);
        });
        await suite.Run("B1 AVIF sequence and primary-still variant rejected", async () =>
        {
            string path = FilePath("animation.avif");
            using (var frames = Frames()) frames.Write(path, MagickFormat.Avif);
            Error(await Processor.InspectFileAsync(path), ImageErrorCode.UnsupportedAnimation);
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Write)) { file.Position = 8; file.Write("avif"u8); }
            Error(await Processor.InspectFileAsync(path), ImageErrorCode.UnsupportedAnimation);
        });
        await suite.Run("B1 high-depth AVIF rejected", async () =>
        {
            string path = FilePath("depth.avif");
            using (var image = Fixtures.Patches(64, 48))
            {
                image.Depth = 12; image.Settings.SetDefine(MagickFormat.Heic, "speed", "8"); image.Write(path, MagickFormat.Avif);
            }
            Error(await Processor.InspectFileAsync(path), ImageErrorCode.UnsupportedBitDepth);
        });
        await suite.Run("B1 own dimension and input-byte limits", async () =>
        {
            var restricted = new ImageProcessor(new() { MaxPixels = 100 });
            Error(await restricted.InspectFileAsync(FilePath("input.Png")), ImageErrorCode.ResourceLimit);
            var small = new ImageProcessor(new() { MaxInputBytes = 16 });
            Error(await small.InspectFileAsync(FilePath("input.Png")), ImageErrorCode.ResourceLimit);
        });
        await suite.Run("B1 PNG CRC and trailing bytes rejected", async () =>
        {
            byte[] png = System.IO.File.ReadAllBytes(FilePath("input.Png")); png[29] ^= 1;
            using (var bad = new MemoryStream(png)) Error(await Processor.InspectAsync(bad), ImageErrorCode.InvalidImage);
            using var trailing = new MemoryStream(); trailing.Write(System.IO.File.ReadAllBytes(FilePath("input.Png"))); trailing.WriteByte(1); trailing.Position = 0;
            Error(await Processor.InspectAsync(trailing), ImageErrorCode.InvalidImage);
        });
        await suite.Run("B1 JPEG with data after its end is read, a cut one is not", async () =>
        {
            byte[] jpeg = System.IO.File.ReadAllBytes(FilePath("input.Jpeg"));
            foreach (byte[] extra in new[] { new byte[] { 0 }, new byte[4096], "PK\u0003\u0004"u8.ToArray(), jpeg })
            {
                using var longer = new MemoryStream([.. jpeg, .. extra]);
                var info = await Processor.InspectAsync(longer);
                Require(info.Succeeded, info.Error?.ToString() ?? "");
                longer.Position = 0;
                using var output = new MemoryStream();
                var converted = await Processor.ConvertAsync(longer, output, new());
                Require(converted.Succeeded, converted.Error?.ToString() ?? "");
            }
            using var cut = new MemoryStream(jpeg[..^2]);
            Error(await Processor.InspectAsync(cut), ImageErrorCode.InvalidImage);
        });
        await suite.Run("B1 overflowing AVIF box rejected", async () =>
        {
            byte[] bytes = System.IO.File.ReadAllBytes(FilePath("input.Avif")); BinaryPrimitives.WriteUInt32BigEndian(bytes, uint.MaxValue);
            using var input = new MemoryStream(bytes); Error(await Processor.InspectAsync(input), ImageErrorCode.InvalidImage);
        });
        await suite.Run("B1 already canceled token, caller stream remains open", async () =>
        {
            using var input = System.IO.File.OpenRead(FilePath("input.Png")); using var cancel = new CancellationTokenSource(); cancel.Cancel();
            try { await Processor.InspectAsync(input, cancel.Token); throw new InvalidOperationException("Cancellation ignored"); }
            catch (OperationCanceledException e) { Require(e.CancellationToken == cancel.Token && input.CanRead); }
        });
    }
    internal static MagickImageCollection Frames()
    {
        var frames = new MagickImageCollection();
        frames.Add(Fixtures.Patches(64, 48)); frames.Add(new MagickImage(MagickColors.Blue, 64, 48));
        foreach (var frame in frames) { frame.AnimationDelay = 10; frame.Settings.SetDefine(MagickFormat.Heic, "speed", "8"); }
        return frames;
    }
}
