using System.Buffers.Binary;
using System.Drawing.Imaging;
using RadimHub.XmlFeeds;

namespace RadimHub.Modules.XmlFeedExplorer;

internal static class SearchImage
{
    // Header dimensions are checked before invoking the native decoder.
    internal static Bitmap Decode(byte[] bytes)
    {
        if (bytes.Length>ProductImageSource.MaximumBytes) throw new InvalidDataException("ImageSize");
        var (width,height,png)=Dimensions(bytes);
        if (width<1 || height<1 || width>4096 || height>4096 || (long)width*height>8_000_000)
            throw new InvalidDataException("ImageDimensions");
        using var input=new MemoryStream(bytes,false);
        using var image=Image.FromStream(input,useEmbeddedColorManagement:false,validateImageData:true);
        if (image.Width!=width || image.Height!=height || image.RawFormat.Guid!=(png?ImageFormat.Png:ImageFormat.Jpeg).Guid)
            throw new InvalidDataException("ImageFormat");
        var cache=new Bitmap(width,height,PixelFormat.Format32bppPArgb);
        try
        {
            using var graphics=Graphics.FromImage(cache);
            graphics.DrawImage(image,new Rectangle(0,0,width,height));
            return cache;
        }
        catch { cache.Dispose(); throw; }
    }

    private static (int Width,int Height,bool Png) Dimensions(ReadOnlySpan<byte> data)
    {
        if (data.Length>=33 && data[..8].SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}) &&
            BinaryPrimitives.ReadInt32BigEndian(data[8..])==13 && data[12..16].SequenceEqual("IHDR"u8))
        {
            for(int offset=33;offset<=data.Length-12;)
            {
                int size=BinaryPrimitives.ReadInt32BigEndian(data[offset..]);
                if(size<0 || size>data.Length-offset-12) break;
                var type=data.Slice(offset+4,4);
                if(type.SequenceEqual("IEND"u8) && size==0 && offset+12==data.Length)
                    return (BinaryPrimitives.ReadInt32BigEndian(data[16..]),BinaryPrimitives.ReadInt32BigEndian(data[20..]),true);
                if(type.SequenceEqual("zTXt"u8) || type.SequenceEqual("iTXt"u8) || type.SequenceEqual("iCCP"u8) ||
                    type.SequenceEqual("acTL"u8) || type.SequenceEqual("IHDR"u8)) break;
                offset+=size+12;
            }
            throw new InvalidDataException("ImageFormat");
        }
        if (data.Length>=4 && data[0]==255 && data[1]==216)
        {
            for(int i=2;i+3<data.Length;)
            {
                if(data[i++]!=255) break;
                while(i<data.Length && data[i]==255) i++;
                if(i+2>=data.Length) break;
                int marker=data[i++];
                if(marker is 0xda or 0xd9) break;
                int length=BinaryPrimitives.ReadUInt16BigEndian(data[i..]);
                if(length<2 || length>data.Length-i) break;
                if(marker is 0xc0 or 0xc1 or 0xc2 && length>=8)
                    return (BinaryPrimitives.ReadUInt16BigEndian(data[(i+5)..]),BinaryPrimitives.ReadUInt16BigEndian(data[(i+3)..]),false);
                i+=length;
            }
        }
        throw new InvalidDataException("ImageFormat");
    }
}
