using ImageMagick;
using ImageMagick.Drawing;
using RadimHub.ImageProcessing;
using Fixtures = RadimHub.ImageEngine.Probe.Fixtures;
using static Program;

internal static class ImageDataTests
{
    internal static async Task Run(Suite suite)
    {
        string[] topLeft = ["red","green","white","blue","red","blue","white","green"];
        for (ushort orientation=1;orientation<=8;orientation++)
        {
            ushort value=orientation;
            await suite.Run("B3 EXIF orientation content and geometry " + value,async () =>
            {
                string path=FilePath("orientation-"+value+".jpg");
                using (var source=Fixtures.Patches(80,40))
                {
                    var profile=new ExifProfile();profile.SetValue(ExifTag.Orientation,value);source.SetProfile(profile);
                    source.Orientation=(Orientation)value;source.Quality=100;source.Write(path,MagickFormat.Jpeg);
                }
                byte[] before=System.IO.File.ReadAllBytes(path);
                using var output=await ConversionTests.Convert(new() { Format=ImageFileFormat.Png },path);
                Require(output.Width==(value<=4?80:40) && output.Height==(value<=4?40:80));
                var p=Pixel(output,5,5);
                Require(topLeft[value-1] switch { "red"=>p.R>190&&p.G<65, "green"=>p.G>160&&p.R<65,
                    "blue"=>p.B>190&&p.R<65, _=>p.R>245&&p.G>245&&p.B>245 },p.ToString());
                Require(before.SequenceEqual(System.IO.File.ReadAllBytes(path)));
            });
        }
        foreach(var format in new[] { ImageFileFormat.Png,ImageFileFormat.WebP,ImageFileFormat.Avif })
            await suite.Run("B3 orientation normalized exactly once for " + format,async () =>
            {
                string path=FilePath("orientation-source."+format);
                using(var source=Fixtures.Patches(80,40))
                {
                    var exif=new ExifProfile();exif.SetValue(ExifTag.Orientation,(ushort)6);source.SetProfile(exif);source.Orientation=Orientation.RightTop;
                    source.Settings.SetDefine(MagickFormat.Heic,"speed","8");source.Write(path,ImageProcessor.NativeFormat(format));
                }
                using var output=await ConversionTests.Convert(new() { Format=ImageFileFormat.Png },path);
                Require(output.Width==40&&output.Height==80,$"{output.Width}x{output.Height}");
                var p=Pixel(output,5,5);Require(p.B>190&&p.R<65,p.ToString());
            });
        await suite.Run("B3 grayscale samples become neutral sRGB",async () =>
        {
            string path=FilePath("gray.png");
            using(var source=new MagickImage(new MagickColor(128,128,128),32,24))
            { source.ColorType=ColorType.Grayscale;source.Depth=8;source.Write(path,MagickFormat.Png); }
            using var output=await ConversionTests.Convert(new() { Format=ImageFileFormat.Png },path);var p=Pixel(output,5,5);
            Require(Math.Abs(p.R-128)<=1&&p.R==p.G&&p.G==p.B,p.ToString());
        });
        await suite.Run("B3 transparent padding and central fill/crop anchor",async () =>
        {
            using var padded=await ConversionTests.Convert(new() { Format=ImageFileFormat.Png,
                Resize=new() { Mode=ImageResizeMode.Pad,Width=300,Height=300,PaddingColor=RgbaColor.Transparent } });
            Require(padded.HasAlpha && Pixel(padded,0,0).A==0 && Pixel(padded,60,100).A==255);
            string path=FilePath("stripes.png");
            using (var source=new MagickImage(MagickColors.Blue,300,100))
            {
                new Drawables().FillColor(MagickColors.Red).Rectangle(0,0,99,99)
                    .FillColor(new MagickColor(0,255,0)).Rectangle(100,0,199,99).Draw(source);source.Write(path,MagickFormat.Png);
            }
            using var cropped=await ConversionTests.Convert(new() { Format=ImageFileFormat.Png,
                Resize=new() { Mode=ImageResizeMode.FillCrop,Width=100,Height=100 } },path);
            Require(Pixel(cropped,2,2).G>245&&Pixel(cropped,97,97).G>245);
            foreach (var anchor in new[] { CropAnchor.TopLeft, CropAnchor.BottomRight })
            {
                using var edge = await ConversionTests.Convert(new() { Format = ImageFileFormat.Png,
                    Resize = new() { Mode = ImageResizeMode.FillCrop, Width = 100, Height = 100, Anchor = anchor } }, path);
                var pixel = Pixel(edge, 50, 50);
                Require(anchor == CropAnchor.TopLeft ? pixel.R > 245 && pixel.B < 10 : pixel.B > 245 && pixel.R < 10);
            }
        });
        await suite.Run("B3 alpha-aware resize has no hidden-blue halo",async () =>
        {
            string path=FilePath("halo.png");
            using (var source=new MagickImage(new MagickColor(0,0,255,0),64,64))
            { new Drawables().FillColor(MagickColors.Red).Rectangle(16,16,47,47).Draw(source);source.Write(path,MagickFormat.Png); }
            using var output=await ConversionTests.Convert(new() { Format=ImageFileFormat.Png,
                Resize=new() { Mode=ImageResizeMode.Width,Width=32 } },path);
            int edges=0;
            for(int y=0;y<32;y++)for(int x=0;x<32;x++)
            {
                var p=Pixel(output,x,y);if(p.A is <=10 or >=245)continue;
                edges++;Require(p.R>=245&&p.B<=5&&p.G<=5,p.ToString());
            }
            Require(edges>0);
        });
        foreach (var format in new[] { ImageFileFormat.Png,ImageFileFormat.WebP })
            await suite.Run("B3 public lossless exact RGBA including hidden color: " + format,async () =>
            {
                string path=FilePath("alpha.png");
                using var source=new MagickImage(path);using var output=await ConversionTests.Convert(new() { Format=format,WebPLossless=format==ImageFileFormat.WebP },path);
                using var a=source.GetPixels();using var b=output.GetPixels();
                Require(a.ToByteArray(PixelMapping.RGBA)!.SequenceEqual(b.ToByteArray(PixelMapping.RGBA)!));
            });
        await suite.Run("B3 PNG compression changes bytes without changing pixels",async () =>
        {
            string path=FilePath("compression.png");Fixtures.Png(path,256,128);
            var a=await Encoded(new() { Format=ImageFileFormat.Png,PngCompression=0 },path);
            var b=await Encoded(new() { Format=ImageFileFormat.Png,PngCompression=9 },path);
            Require(a.Length>b.Length,$"{a.Length}/{b.Length}");
            using var original=new MagickImage(path);using var output=new MagickImage(b);using var p=original.GetPixels();using var q=output.GetPixels();
            Require(p.ToByteArray(PixelMapping.RGB)!.SequenceEqual(q.ToByteArray(PixelMapping.RGB)!));
        });
        foreach (var format in new[] { ImageFileFormat.Jpeg,ImageFileFormat.WebP,ImageFileFormat.Avif })
            await suite.Run("B3 lossy quality controls real encoding: " + format,async () =>
            {
                string path=FilePath("compression.png");
                byte[] low=await Encoded(new() { Format=format,Quality=20 },path),high=await Encoded(new() { Format=format,Quality=95 },path);
                Require(high.Length>low.Length,$"quality bytes {low.Length}/{high.Length}");
                using var original=new MagickImage(path);using var l=new MagickImage(low);using var h=new MagickImage(high);
                Require(Mse(original,h)<=Mse(original,l),"Higher quality worsened mean sample error");
            });
        await suite.Run("B3 trim threshold, zero padding, transparent and single-pixel protection",async () =>
        {
            string path=FilePath("threshold.png");
            using (var source=new MagickImage(new MagickColor(249,249,249),80,60))
            { new Drawables().FillColor(MagickColors.Red).Rectangle(20,20,39,29).Draw(source);source.Write(path,MagickFormat.Png); }
            using var conservative=await ConversionTests.Convert(new() { Format=ImageFileFormat.Png,WhiteBorderTrim=new() { Enabled=true,Threshold=250,Padding=0 } },path);
            using var trimmed=await ConversionTests.Convert(new() { Format=ImageFileFormat.Png,WhiteBorderTrim=new() { Enabled=true,Threshold=248,Padding=0 } },path);
            Require(conservative.Width==80&&conservative.Height==60&&trimmed.Width==20&&trimmed.Height==10);
            string transparentPath = FilePath("transparent.png");
            using (var source = new MagickImage(new MagickColor(255, 255, 255, 0), 80, 60))
            {
                using var pixels = source.GetPixels();
                pixels.SetPixel(30, 30, new byte[] { 255, 255, 255, 128 });
                source.Write(transparentPath, MagickFormat.Png);
            }
            var trim = new ImageConversionOptions { Format = ImageFileFormat.Png, WhiteBorderTrim = new() { Enabled = true } };
            using var translucent = await ConversionTests.Convert(trim, transparentPath);
            Require(translucent.Width == 5 && translucent.Height == 5);
            using var trimmedPixels = translucent.GetPixels();
            Require(trimmedPixels.GetPixel(2, 2).ToColor()!.A == 128);
            using (var source=new MagickImage(MagickColors.White,80,60))
            { using var p=source.GetPixels();p.SetPixel(30,30,new byte[]{0,0,0});source.Write(FilePath("one-pixel.png"),MagickFormat.Png); }
            using var single=await ConversionTests.Convert(new() { Format=ImageFileFormat.Png,WhiteBorderTrim=new() { Enabled=true } },FilePath("one-pixel.png"));
            Require(single.Width==5&&single.Height==5);
        });
        await suite.Run("B3 explicit metadata/GPS opt-in and stale XMP geometry removal",async () =>
        {
            string path=FilePath("metadata.jpg");
            using (var source=new MagickImage(FilePath("exif.jpg")))
            {
                var iptc=new IptcProfile();iptc.SetValue(IptcTag.Caption,"metadata-test");iptc.SetValue(IptcTag.ImageOrientation,"L");source.SetProfile(iptc);
                source.SetProfile(new XmpProfile(System.Text.Encoding.UTF8.GetBytes("<x:xmpmeta xmlns:x='adobe:ns:meta/' xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#' xmlns:tiff='http://ns.adobe.com/tiff/1.0/' xmlns:exif='http://ns.adobe.com/exif/1.0/'><rdf:RDF><rdf:Description tiff:Orientation='6' exif:GPSLatitude='50,0,0N' exif:PixelXDimension='80'/></rdf:RDF></x:xmpmeta>")));
                source.Write(path,MagickFormat.Jpeg);
            }
            using var output=await ConversionTests.Convert(new() { Format=ImageFileFormat.Jpeg,Metadata=ImageMetadataMode.Preserve,PreserveGps=true,
                Resize=new() { Mode=ImageResizeMode.Width,Width=20 } },path);
            Require(output.GetExifProfile()?.GetValue(ExifTag.GPSLatitudeRef)?.Value=="N");
            Require(output.GetIptcProfile()?.Values.Any(v=>v.Tag==IptcTag.Caption&&v.Value=="metadata-test")==true);
            Require(output.GetIptcProfile()?.Values.All(v=>v.Tag!=IptcTag.ImageOrientation)==true);
            string xmp=System.Text.Encoding.UTF8.GetString(output.GetXmpProfile()!.ToByteArray());
            Require(xmp.Contains("GPSLatitude",StringComparison.Ordinal)&&!xmp.Contains("Orientation=\"6\"",StringComparison.Ordinal)&&!xmp.Contains("PixelXDimension=\"80\"",StringComparison.Ordinal));
            using var input=System.IO.File.OpenRead(path);using var sink=new MemoryStream();
            var safe=await Processor.ConvertAsync(input,sink,new() { Metadata=ImageMetadataMode.Preserve });Require(safe.Succeeded&&safe.Image!.Warnings.Length>0);
            sink.Position=0;using var decoded=new MagickImage(sink);Require(decoded.GetXmpProfile() is null&&decoded.GetExifProfile()?.GetValue(ExifTag.GPSLatitudeRef) is null);
        });
        await suite.Run("B3 downloader presets: product photo and unchanged-size label",async () =>
        {
            string path=FilePath("product.png");
            using (var source=new MagickImage(MagickColors.White,1400,900))
            { new Drawables().FillColor(MagickColors.Red).Rectangle(100,100,1299,799).Draw(source);source.Write(path,MagickFormat.Png); }
            using var product=await ConversionTests.Convert(ImageConversionPresets.ProductPhoto,path);
            using var label=await ConversionTests.Convert(ImageConversionPresets.EnergyLabel,path);
            Require(product.Width==1000&&product.Height==585&&product.Format==MagickFormat.Jpeg);
            Require(label.Width==1400&&label.Height==900&&label.Format==MagickFormat.Jpeg);
        });
        await suite.Run("B3 24 MP production conversion stays bounded and source unchanged",async () =>
        {
            string path=FilePath("large.png");
            using (var source=Fixtures.Patches(6000,4000)) source.Write(path,MagickFormat.Png);
            byte[] before;
            using (var input=System.IO.File.OpenRead(path)) before=System.Security.Cryptography.SHA256.HashData(input);
            using var output=await ConversionTests.Convert(new() { Format=ImageFileFormat.WebP,
                Resize=new() { Mode=ImageResizeMode.Fit,Width=1600,Height=1600 } },path);
            using var after=System.IO.File.OpenRead(path);
            Require(output.Width==1600&&output.Height==1067&&before.SequenceEqual(System.Security.Cryptography.SHA256.HashData(after)));
        });
    }
    private static MagickColor Pixel(IMagickImage<byte> image,int x,int y)
    { using var pixels=image.GetPixels();return new(pixels.GetPixel(x,y).ToColor()!); }
    private static async Task<byte[]> Encoded(ImageConversionOptions options,string path)
    {
        using var input=System.IO.File.OpenRead(path);using var output=new MemoryStream();
        var result=await Processor.ConvertAsync(input,output,options);Require(result.Succeeded,result.ToString());return output.ToArray();
    }
    private static double Mse(IMagickImage<byte> a,IMagickImage<byte> b)
    {
        using var p=a.GetPixels();using var q=b.GetPixels();byte[] x=p.ToByteArray(PixelMapping.RGB)!,y=q.ToByteArray(PixelMapping.RGB)!;
        return x.Zip(y,(u,v)=>(double)(u-v)*(u-v)).Average();
    }
}
