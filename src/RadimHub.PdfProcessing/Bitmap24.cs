using System.Buffers.Binary;

namespace RadimHub.PdfProcessing;

/// <summary>Pixels of a BMP written by ImageProcessing as top-down 24-bit rows; transparent places become white.</summary>
internal sealed record Bitmap24(byte[] Pixels, int Width, int Height, double Dpi)
{
    public static Bitmap24 FromBmp(byte[] bmp)
    {
        int start = Int(10), header = Int(14), width = Int(18), height = Math.Abs(Int(22)), bits = bmp[28] | bmp[29] << 8, compression = Int(30), colors = Int(46);
        if (compression is not (0 or 3) || bits is not (1 or 4 or 8 or 24 or 32)) throw new InvalidDataException($"BMP {bits} b, komprese {compression}.");
        bool down = Int(22) < 0;
        int from = (int)(((long)width * bits + 31) / 32 * 4), to = checked((int)PdfDocument.Stride(width));
        byte[] pixels = GC.AllocateArray<byte>(checked(to * height), pinned: true);
        int palette = 14 + header;
        if (colors == 0 && bits <= 8) colors = 1 << bits;
        for (int y = 0; y < height; y++)
        {
            var source = bmp.AsSpan(start + (down ? y : height - 1 - y) * from, from);
            var target = pixels.AsSpan(y * to, to);
            if (bits == 24) { source[..(width * 3)].CopyTo(target); continue; }
            for (int x = 0; x < width; x++)
            {
                if (bits == 32)
                {
                    int alpha = source[x * 4 + 3];
                    for (int c = 0; c < 3; c++) target[x * 3 + c] = (byte)((source[x * 4 + c] * alpha + 255 * (255 - alpha) + 127) / 255);
                    continue;
                }
                int index = bits == 8 ? source[x] : bits == 4 ? source[x / 2] >> (x % 2 == 0 ? 4 : 0) & 15 : source[x / 8] >> (7 - x % 8) & 1;
                bmp.AsSpan(palette + Math.Min(index, colors - 1) * 4, 3).CopyTo(target[(x * 3)..]);
            }
        }
        return new(pixels, width, height, Int(38) * .0254);
        int Int(int at) => BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(at));
    }

    /// <summary>The GIF cut after its first picture, because ImageProcessing refuses animations. Null when there is only one or the data is damaged.</summary>
    public static byte[]? FirstGifFrame(byte[] gif)
    {
        if (gif.Length < 14 || !gif.AsSpan().StartsWith("GIF8"u8)) return null;
        int at = 13 + Palette(gif[10]);
        try
        {
            for (bool found = false; gif[at] != 0x3B;)
            {
                if (gif[at] == 0x2C)
                {
                    if (found) return [.. gif.AsSpan(0, at), 0x3B];
                    found = true;
                    at += 10 + Palette(gif[at + 9]) + 1;
                }
                else if (gif[at] == 0x21)
                {
                    if (found && gif[at + 1] == 0xF9) return [.. gif.AsSpan(0, at), 0x3B];
                    at += 2;
                }
                else return null;
                while (gif[at] != 0) at += gif[at] + 1;
                at++;
            }
        }
        catch (IndexOutOfRangeException) { }
        return null;
        static int Palette(int packed) => (packed & 128) != 0 ? 6 << (packed & 7) : 0;
    }
}
