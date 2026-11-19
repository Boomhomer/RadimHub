using ImageMagick;
using ImageMagick.Drawing;
using RadimHub.ImageProcessing;
using Fixtures = RadimHub.ImageEngine.Probe.Fixtures;
using static Program;

internal static class ConversionTests
{
    internal static async Task<MagickImage> Convert(ImageConversionOptions options, string? path = null, ImageProcessor? processor = null)
    {
        using var input = System.IO.File.OpenRead(path ?? FilePath("input.Png"));
        using var output = new MemoryStream();
        var result = await (processor ?? Processor).ConvertAsync(input, output, options);
        Require(result.Succeeded, result.ToString());
        Require(output.Length == result.Image!.BytesWritten && input.CanRead && output.CanWrite);
        output.Position = 0; return new MagickImage(output);
    }
    internal static async Task Run(Suite suite)
    {
        foreach (ImageFileFormat source in Enum.GetValues<ImageFileFormat>())
            foreach (ImageFileFormat target in Enum.GetValues<ImageFileFormat>())
                await suite.Run($"B2 public conversion matrix {source} -> {target}", async () =>
                {
                    using var decoded = await Convert(new() { Format = target }, FilePath("input." + source));
                    Require(decoded.Width == 192 && decoded.Height == 128);
                    using var pixels = decoded.GetPixels(); var p = pixels.GetPixel(20, 20).ToColor()!;
                    Require(Math.Abs(p.R - 210) <= 12 && Math.Abs(p.G - 45) <= 12 && Math.Abs(p.B - 60) <= 12, p.ToString());
                    Require(decoded.GetColorProfile() is not null || target == ImageFileFormat.Png);
                });

        var sizes = new (string Name, ImageResizeOptions Resize, int W, int H)[]
        {
            ("none", new(), 192,128),
            ("fit",new() { Mode=ImageResizeMode.Fit, Width=90, Height=90 },90,60),
            ("width",new() { Mode=ImageResizeMode.Width, Width=60 },60,40),
            ("height",new() { Mode=ImageResizeMode.Height, Height=60 },90,60),
            ("percent",new() { Mode=ImageResizeMode.Percentage, Percent=50 },96,64),
            ("pad",new() { Mode=ImageResizeMode.Pad, Width=90, Height=90, PaddingColor=new(10,20,30) },90,90),
            ("crop",new() { Mode=ImageResizeMode.FillCrop, Width=60, Height=60 },60,60),
            ("fit-no-upscale",new() { Mode=ImageResizeMode.Fit, Width=300, Height=300 },192,128),
            ("pad-no-upscale",new() { Mode=ImageResizeMode.Pad, Width=300, Height=300 },300,300),
            ("width-explicit-upscale",new() { Mode=ImageResizeMode.Width, Width=384, AllowUpscale=true },384,256),
        };
        foreach (var size in sizes)
            await suite.Run("B2 exact dimensions: " + size.Name, async () =>
            {
                using var image = await Convert(new() { Format=ImageFileFormat.Png, Resize=size.Resize });
                Require(image.Width==size.W && image.Height==size.H, $"{image.Width}x{image.Height}");
                if (size.Name=="pad")
                {
                    using var pixels=image.GetPixels(); var color=pixels.GetPixel(0,0).ToColor()!;
                    Require(color.R==10 && color.G==20 && color.B==30);
                }
            });

        foreach (var resize in new ImageResizeOptions[]
        {
            new() { Mode=ImageResizeMode.Width, Width=384 },
            new() { Mode=ImageResizeMode.Height, Height=256 },
            new() { Mode=ImageResizeMode.Percentage, Percent=200 },
            new() { Mode=ImageResizeMode.FillCrop, Width=300, Height=300 },
            new() { Mode=ImageResizeMode.None, Width=20 },
            new() { Mode=ImageResizeMode.Width, Width=60, Height=40 },
        })
            await suite.Run("B2 refuse conflicting/upscale options: " + resize, async () =>
            {
                using var input=System.IO.File.OpenRead(FilePath("input.Png")); using var output=new MemoryStream();
                var result=await Processor.ConvertAsync(input,output,new() { Resize=resize });
                Require(result.Error?.Code==ImageErrorCode.InvalidOptions && output.Length==0, result.ToString());
            });

        string alpha=FilePath("alpha.png");
        using (var image=Fixtures.Patches(alpha:true)) image.Write(alpha,MagickFormat.Png);
        foreach (var format in Enum.GetValues<ImageFileFormat>())
            await suite.Run("B2 alpha/white composite: " + format, async () =>
            {
                using var output=await Convert(new() { Format=format, WebPLossless=format==ImageFileFormat.WebP },alpha);
                using var pixels=output.GetPixels();
                var clear=pixels.GetPixel(120,100).ToColor()!; var half=pixels.GetPixel(170,100).ToColor()!;
                if (format==ImageFileFormat.Jpeg) Require(!output.HasAlpha && clear.R>=253 && clear.G>=253 && clear.B>=253);
                else if (format == ImageFileFormat.Gif) Require(output.HasAlpha && clear.A == 0 && half.A is 0 or 255);
                else Require(output.HasAlpha && clear.A==0 && Math.Abs(half.A-128)<=1);
            });

        await suite.Run("B2 EXIF orientation before width resize and GPS stripping", async () =>
        {
            string path=FilePath("exif.jpg");
            using (var image=Fixtures.Patches(80,40))
            {
                var exif=new ExifProfile(); exif.SetValue(ExifTag.Orientation,(ushort)6);
                exif.SetValue(ExifTag.Artist,"RadimHub synthetic test"); exif.SetValue(ExifTag.GPSLatitudeRef,"N");
                image.SetProfile(exif); image.Orientation=Orientation.RightTop; image.Write(path,MagickFormat.Jpeg);
            }
            using var output=await Convert(new() { Format=ImageFileFormat.Png,
                Resize=new() { Mode=ImageResizeMode.Width, Width=20 } },path);
            Require(output.Width==20 && output.Height==40 && output.GetExifProfile() is null);
            using var preserved=await Convert(new() { Format=ImageFileFormat.Jpeg, Metadata=ImageMetadataMode.Preserve },path);
            var profile=preserved.GetExifProfile(); Require(profile?.GetValue(ExifTag.Artist)?.Value=="RadimHub synthetic test");
            Require(profile.GetValue(ExifTag.GPSLatitudeRef) is null && preserved.Width==40 && preserved.Height==80);
        });

        await suite.Run("B2 ICC AdobeRGB -> sRGB transforms samples", async () =>
        {
            string path=FilePath("adobe.png");
            using (var source=new MagickImage(new MagickColor(128,80,180),64,48))
            { source.SetProfile(ColorProfiles.AdobeRGB1998); source.Write(path,MagickFormat.Png); }
            using var output=await Convert(new() { Format=ImageFileFormat.Png },path);
            using var pixels=output.GetPixels(); var p=pixels.GetPixel(20,20).ToColor()!;
            Require(p.R==143 && p.G==79 && p.B==184,p.ToString());
        });

        await suite.Run("B2 profiled CMYK and refusal without profile", async () =>
        {
            string path=FilePath("cmyk.jpg");
            using (var source=Fixtures.Patches())
            {
                source.SetProfile(ColorProfiles.SRGB); source.TransformColorSpace(ColorProfiles.USWebCoatedSWOP); source.Write(path,MagickFormat.Jpeg);
                using var output=await Convert(new() { Format=ImageFileFormat.Png },path); Require(output.ColorSpace==ColorSpace.sRGB);
                source.RemoveProfile("icc"); source.Write(FilePath("unprofiled.jpg"),MagickFormat.Jpeg);
            }
            using var input=System.IO.File.OpenRead(FilePath("unprofiled.jpg")); using var target=new MemoryStream();
            var result=await Processor.ConvertAsync(input,target,new()); Require(result.Error?.Code==ImageErrorCode.MissingColorProfile && target.Length==0,result.ToString());
        });

        await suite.Run("B2 optional white trim, padding and all-white protection", async () =>
        {
            string path=FilePath("white.png");
            using (var source=new MagickImage(MagickColors.White,100,80))
            {
                new Drawables().FillColor(MagickColors.Red).Rectangle(20,10,79,69).Draw(source); source.Write(path,MagickFormat.Png);
            }
            using var trimmed=await Convert(new() { Format=ImageFileFormat.Png, WhiteBorderTrim=new() { Enabled=true } },path);
            Require(trimmed.Width==64 && trimmed.Height==64,$"{trimmed.Width}x{trimmed.Height}");
            using var unchanged=await Convert(new() { Format=ImageFileFormat.Png },path); Require(unchanged.Width==100 && unchanged.Height==80);
            using (var source=new MagickImage(MagickColors.White,100,80)) source.Write(FilePath("uniform.png"),MagickFormat.Png);
            using var uniform=await Convert(new() { Format=ImageFileFormat.Png, WhiteBorderTrim=new() { Enabled=true } },FilePath("uniform.png"));
            Require(uniform.Width==100 && uniform.Height==80);
        });

        await suite.Run("B2 safe file create, collision and source refusal", async () =>
        {
            string source=FilePath("input.Png"), target=FilePath("safe.webp");
            byte[] original=System.IO.File.ReadAllBytes(source);
            var result=await Processor.ConvertFileAsync(source,target,new() { Format=ImageFileFormat.WebP }); Require(result.Succeeded,result.ToString());
            byte[] before=System.IO.File.ReadAllBytes(target);
            var collision=await Processor.ConvertFileAsync(source,target,new()); Require(collision.Error?.Code==ImageErrorCode.Collision);
            var same=await Processor.ConvertFileAsync(source,source,new()); Require(same.Error?.Code==ImageErrorCode.SourceDestinationConflict);
            Require(original.SequenceEqual(System.IO.File.ReadAllBytes(source)) && before.SequenceEqual(System.IO.File.ReadAllBytes(target)));
            Require(!Directory.EnumerateFiles(Root,".radimhub-image-*.tmp").Any());
        });
    }
}
