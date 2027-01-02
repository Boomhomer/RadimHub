using System.Buffers.Binary;
using System.IO.Compression;
using ImageMagick;
using RadimHub.ImageProcessing;
using static Program;

internal static class BoundaryTests
{
    internal static async Task Run(Suite suite)
    {
        await suite.Run("B3 bounded header mutation/truncation corpus without native decode", () =>
        {
            var random = new Random(7319);
            foreach (var format in Enum.GetValues<ImageFileFormat>())
            {
                byte[] source = System.IO.File.ReadAllBytes(FilePath("input." + format));
                for (int i = 0; i < 256; i++)
                {
                    byte[] sample = (byte[])source.Clone();
                    if (i % 4 == 0) Array.Resize(ref sample, random.Next(sample.Length));
                    else sample[random.Next(sample.Length)] ^= (byte)(1 << random.Next(8));
                    try { using var stream = new MemoryStream(sample); Preflight.Inspect(stream, new(), CancellationToken.None); }
                    catch (Exception e) when (e is ProcessingFailure or InvalidDataException or EndOfStreamException) { }
                }
            }
            return Task.CompletedTask;
        });

        foreach (var format in Enum.GetValues<ImageFileFormat>())
            await suite.Run("B3 public conversion refuses truncated payload: " + format, async () =>
            {
                byte[] source = System.IO.File.ReadAllBytes(FilePath("input." + format));
                using var input = new MemoryStream(source.AsSpan(0, source.Length / 2).ToArray()); using var output = new MemoryStream();
                var result = await Processor.ConvertAsync(input, output, new());
                Require(!result.Succeeded && output.Length == 0, result.ToString());
            });

        await suite.Run("B3 JPEG complete marker plus corrupt entropy is not a successful conversion", async () =>
        {
            byte[] source = System.IO.File.ReadAllBytes(FilePath("input.Jpeg"));
            using var input = new MemoryStream(); input.Write(source.AsSpan(0, source.Length - 100)); input.Write(new byte[] { 255,217 }); input.Position = 0;
            using var output = new MemoryStream(); var result = await Processor.ConvertAsync(input, output, new());
            Require(!result.Succeeded && output.Length == 0, result.ToString());
        });
        await suite.Run("B3 concatenated JPEG gives only the first picture", async () =>
        {
            byte[] source = System.IO.File.ReadAllBytes(FilePath("input.Jpeg"));
            byte[] other; using (var small = new MagickImage(MagickColors.Red, 7, 5)) other = small.ToByteArray(MagickFormat.Jpeg);
            using var alone = new MemoryStream(source); using var expected = new MemoryStream(); Require((await Processor.ConvertAsync(alone, expected, new())).Succeeded);
            using var input = new MemoryStream(); input.Write(source); input.Write(other); input.Position = 0;
            using var output = new MemoryStream(); var result = await Processor.ConvertAsync(input, output, new());
            Require(result.Succeeded && output.ToArray().AsSpan().SequenceEqual(expected.ToArray()), result.ToString());
        });
        await suite.Run("B3 progressive JPEG remains supported", async () =>
        {
            string path=FilePath("progressive.jpg");
            using (var image=new MagickImage(FilePath("input.Jpeg"))) { image.Settings.Interlace=Interlace.Plane; image.Write(path,MagickFormat.Jpeg); }
            using var output=await ConversionTests.Convert(new() { Format=ImageFileFormat.Png },path); Require(output.Width==192);
        });
        await suite.Run("B3 compressed PNG ICC expansion bounded before native ping", async () =>
        {
            byte[] original=System.IO.File.ReadAllBytes(FilePath("input.Png"));
            byte[] payload;
            using (var buffer=new MemoryStream())
            {
                buffer.Write("icc\0\0"u8);
                using (var zip=new ZLibStream(buffer,CompressionLevel.SmallestSize,leaveOpen:true)) zip.Write(new byte[4096]);
                payload=buffer.ToArray();
            }
            using var input=InsertPng(original,"iCCP",payload);
            var processor=new ImageProcessor(new() { MaxProfileBytes=128 });
            Error(await processor.InspectAsync(input),ImageErrorCode.ResourceLimit);
        });
        await suite.Run("B3 compressed PNG text expansion bounded", async () =>
        {
            byte[] original=System.IO.File.ReadAllBytes(FilePath("input.Png"));
            using var payload=new MemoryStream(); payload.Write("text\0\0"u8);
            using (var zip=new ZLibStream(payload,CompressionLevel.SmallestSize,leaveOpen:true)) zip.Write(new byte[4096]);
            using var input=InsertPng(original,"zTXt",payload.ToArray());
            var processor=new ImageProcessor(new() { MaxProfileBytes=128,MaxMetadataBytes=512 });
            Error(await processor.InspectAsync(input),ImageErrorCode.ResourceLimit);
        });
        await suite.Run("B3 container entry budget", async () =>
        {
            var processor=new ImageProcessor(new() { MaxContainerEntries=2 });
            Error(await processor.InspectFileAsync(FilePath("input.Png")),ImageErrorCode.ResourceLimit);
            Error(await processor.InspectFileAsync(FilePath("input.Avif")),ImageErrorCode.ResourceLimit);
        });
        foreach (string property in new[] { "ispe", "av1C", "iloc", "ipma" })
            await suite.Run("B3 malformed AVIF property/offset structure: " + property, async () =>
            {
                byte[] bytes=System.IO.File.ReadAllBytes(FilePath("input.Avif")); int at=Find(bytes,property); Require(at>=4);
                BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(at-4),uint.MaxValue);
                using var input=new MemoryStream(bytes); Error(await Processor.InspectAsync(input),ImageErrorCode.InvalidImage);
            });
        await suite.Run("B3 unknown essential AVIF property fails closed", async () =>
        {
            byte[] bytes=System.IO.File.ReadAllBytes(FilePath("input.Avif")); int at=Find(bytes,"av1C"); Require(at>=4);
            "junk"u8.CopyTo(bytes.AsSpan(at));
            using var input=new MemoryStream(bytes); var result=await Processor.InspectAsync(input);
            Require(!result.Succeeded && result.Error?.Code is ImageErrorCode.InvalidImage or ImageErrorCode.UnsupportedFeature,result.ToString());
        });
        await suite.Run("B3 AVIF HDR transfer rejected before decode", async () =>
        {
            byte[] bytes=AvifHdrFixture(System.IO.File.ReadAllBytes(FilePath("input.Avif")));
            using var input=new MemoryStream(bytes); Error(await Processor.InspectAsync(input),ImageErrorCode.UnsupportedColorSpace);
        });
        await suite.Run("B3 non-image input including PDF refused", async () =>
        {
            foreach (byte[] bytes in new[] { "%PDF-1.7\nnot-an-image"u8.ToArray(), "https://example.test/img"u8.ToArray(), "<svg width='2'/>"u8.ToArray() })
            { using var stream=new MemoryStream(bytes); Error(await Processor.InspectAsync(stream),ImageErrorCode.UnsupportedFormat); }
        });
        await suite.Run("B3 maximum output size is enforced and no final file published", async () =>
        {
            var processor=new ImageProcessor(new() { MaxOutputBytes=16 }); string output=FilePath("too-small.png");
            var result=await processor.ConvertFileAsync(FilePath("input.Png"),output,new() { Format=ImageFileFormat.Png });
            Require(!result.Succeeded && !System.IO.File.Exists(output),result.ToString());
            Require(result.Error?.Code==ImageErrorCode.ResourceLimit,result.ToString());
            Require(!Directory.EnumerateFiles(Root,".radimhub-image-*.tmp").Any());
        });
        foreach (ImageConversionOptions options in new ImageConversionOptions[]
        {
            new() { Quality=0 }, new() { Quality=101 }, new() { PngCompression=10 }, new() { WebPLossless=true },
            new() { PreserveGps=true }, new() { JpegBackground=new(0,0,0,0) }, new() { Format=(ImageFileFormat)99 },
            new() { Resize=new() { Mode=ImageResizeMode.Percentage,Percent=double.NaN } },
            new() { Resize=new() { Mode=ImageResizeMode.Fit,Width=0,Height=90 } },
            new() { WhiteBorderTrim=new() { Enabled=true,Padding=-1 } },
        })
            await suite.Run("B3 options validation " + options,async () =>
            {
                using var input=System.IO.File.OpenRead(FilePath("input.Png")); using var output=new MemoryStream();
                var result=await Processor.ConvertAsync(input,output,options);
                Require(result.Error?.Code==ImageErrorCode.InvalidOptions && output.Length==0,result.ToString());
            });
    }
    internal static int Find(byte[] data,string text) => data.AsSpan().IndexOf(System.Text.Encoding.ASCII.GetBytes(text));
    private static byte[] AvifHdrFixture(byte[] source)
    {
        // Add a genuinely associated nclx property to the still-image fixture.
        // Rebase file extents and ancestor sizes; do not rely on native writer defines.
        byte[] b=(byte[])source.Clone();
        int meta=Find(b,"meta")-4,iprp=Find(b,"iprp")-4,ipco=Find(b,"ipco")-4,ipma=Find(b,"ipma")-4;
        Require(meta>=0 && iprp>=0 && ipco>=0 && ipma>=0);
        uint Read(int at)=>BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at));
        void Put(int at,uint value)=>BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(at),value);
        int propertyEnd=ipco+(int)Read(ipco),index=1;
        for(int at=ipco+8;at<propertyEnd;at+=(int)Read(at)) index++;
        int version=b[ipma+8],flags=(int)(Read(ipma+8)&0xffffff),associationWidth=(flags&1)==0?1:2;
        int position=ipma+16+(version==0?2:4),count=b[position];
        int associationEnd=position+1+count*associationWidth;
        Require(associationEnd<=ipma+(int)Read(ipma) && index<128);
        b[position]++;
        int delta=19+associationWidth;
        int iloc=Find(b,"iloc")-4,iv=b[iloc+8],size=b[iloc+12],size2=b[iloc+13];
        int offsetSize=size>>4,lengthSize=size&15,baseSize=size2>>4,indexSize=size2&15,p=iloc+14;
        ulong Sized(int width)
        {
            ulong value=width==0?0:width==4?Read(p):BinaryPrimitives.ReadUInt64BigEndian(b.AsSpan(p));p+=width;return value;
        }
        void Shift(int at,int width)
        {
            if(width==4) Put(at,checked(Read(at)+(uint)delta));
            else if(width==8) BinaryPrimitives.WriteUInt64BigEndian(b.AsSpan(at),checked(BinaryPrimitives.ReadUInt64BigEndian(b.AsSpan(at))+(uint)delta));
        }
        int entries=iv<2?BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(p)):(int)Read(p);p+=iv<2?2:4;
        for(int i=0;i<entries;i++)
        {
            p+=iv<2?2:4; int method=0;if(iv!=0){method=BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(p));p+=2;}
            p+=2;int baseAt=p;Sized(baseSize);int n=BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(p));p+=2;
            if(method==0 && baseSize!=0) Shift(baseAt,baseSize);
            for(int j=0;j<n;j++)
            {
                if(iv!=0) Sized(indexSize);int offsetAt=p;Sized(offsetSize);Sized(lengthSize);
                if(method==0 && baseSize==0) Shift(offsetAt,offsetSize);
            }
        }
        Put(ipco,Read(ipco)+19);Put(ipma,Read(ipma)+(uint)associationWidth);Put(iprp,Read(iprp)+(uint)delta);Put(meta,Read(meta)+(uint)delta);
        using var output=new MemoryStream();output.Write(b.AsSpan(0,propertyEnd));
        output.Write(new byte[]{0,0,0,19,(byte)'c',(byte)'o',(byte)'l',(byte)'r',(byte)'n',(byte)'c',(byte)'l',(byte)'x',0,1,0,16,0,1,128});
        output.Write(b.AsSpan(propertyEnd,associationEnd-propertyEnd));
        if(associationWidth==2)output.WriteByte(0);output.WriteByte((byte)index);
        output.Write(b.AsSpan(associationEnd));return output.ToArray();
    }
    internal static MemoryStream InsertPng(byte[] source,string type,byte[] payload)
    {
        var output=new MemoryStream(); output.Write(source.AsSpan(0,33));
        Span<byte> number=stackalloc byte[4]; BinaryPrimitives.WriteInt32BigEndian(number,payload.Length); output.Write(number);
        byte[] name=System.Text.Encoding.ASCII.GetBytes(type); output.Write(name); output.Write(payload);
        uint crc=uint.MaxValue;
        foreach (byte b in name.Concat(payload))
        {
            crc^=b; for (int bit=0;bit<8;bit++) crc=(crc>>1)^((crc&1)==0?0:0xEDB88320);
        }
        BinaryPrimitives.WriteUInt32BigEndian(number,~crc); output.Write(number); output.Write(source.AsSpan(33)); output.Position=0; return output;
    }
}
