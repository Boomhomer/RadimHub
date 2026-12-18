using System.Buffers.Binary;

namespace RadimHub.ImageProcessing;

internal static class RasterPreflight
{
    private static void Require(bool condition, string message) => Validation.Require(condition, ImageErrorCode.InvalidImage, message);
    private static void Supported(bool condition, string message) => Validation.Require(condition, ImageErrorCode.UnsupportedFeature, message);

    internal static ContainerInfo Bmp(ContainerReader r)
    {
        r.Seek(2);
        Require(r.L32() == r.Length, "Nesouhlasí délka BMP souboru.");
        r.Seek(10);
        uint pixels = r.L32(), header = r.L32();
        Supported(header is 40 or 52 or 56 or 108 or 124, "Nepodporovaná hlavička BMP.");
        Require(pixels >= 14 + header && pixels < r.Length, "Neplatný začátek pixelů BMP.");
        int rawWidth = unchecked((int)r.L32()), rawHeight = unchecked((int)r.L32());
        Require(rawWidth > 0 && rawHeight != 0 && rawHeight != int.MinValue, "Neplatné rozměry BMP.");
        int width = rawWidth, height = Math.Abs(rawHeight);
        var planesAndDepth = r.L32();
        Supported((planesAndDepth & 65535) == 1 && (planesAndDepth >> 16) is 1 or 4 or 8 or 16 or 24 or 32, "Nepodporovaný BMP pixel.");
        Supported(r.L32() is 0 or 1 or 2 or 3 or 6, "Nepodporovaná komprese BMP.");
        return new(ImageFileFormat.Bmp, width, height, 8);
    }

    internal static ContainerInfo Gif(ContainerReader r, bool preserveAnimation = false)
    {
        int Short() => r.U8() | r.U8() << 8;
        void Palette(int packed)
        {
            if ((packed & 128) != 0) r.Seek(r.Stream.Position + (6 << (packed & 7)));
        }
        r.Seek(6);
        int width = Short(), height = Short(), flags = r.U8();
        Validation.Dimensions(width, height, r.Limits);
        r.Seek(13); Palette(flags);
        int images = 0;
        while (true)
        {
            r.Entry();
            int marker = r.U8();
            if (marker == 0x3b) break;
            if (marker == 0x2c)
            {
                images++;
                Validation.Require(preserveAnimation || images == 1, ImageErrorCode.UnsupportedAnimation, "Animovaný GIF není podporován.");
                Validation.Require(images <= ImageProcessingLimits.DefaultMaxFrames, ImageErrorCode.ResourceLimit,
                    $"GIF překračuje limit {ImageProcessingLimits.DefaultMaxFrames} snímků.");
                long framePixels = checked((long)images * width * height);
                Validation.Require(framePixels <= r.Limits.MaxPixels, ImageErrorCode.ResourceLimit,
                    $"Snímky GIF ({Validation.FormatMpx(framePixels)}) překračují pixelový limit {Validation.FormatMpx(r.Limits.MaxPixels)}.");
                int left = Short(), top = Short(), w = Short(), h = Short();
                Require(w > 0 && h > 0 && left + w <= width && top + h <= height, "Neplatné rozměry snímku GIF.");
                Palette(r.U8()); Require(r.U8() is >= 2 and <= 8, "Neplatná velikost GIF LZW kódu.");
            }
            else { Require(marker == 0x21, "Neplatný blok GIF."); r.U8(); }
            int count;
            while ((count = r.U8()) != 0) r.Seek(r.Stream.Position + count);
        }
        Require(images > 0 && r.Stream.Position == r.Length, "Neúplný GIF.");
        return new(ImageFileFormat.Gif, width, height, 8, Pages: images);
    }

    internal static ContainerInfo Tiff(ContainerReader r)
    {
        bool little = r.U8() == 'I';
        ushort Short()
        {
            ushort value = r.U16();
            return little ? BinaryPrimitives.ReverseEndianness(value) : value;
        }
        uint Long() => little ? r.L32() : r.U32();
        r.Seek(2);
        ushort version = Short();
        Supported(version != 43, "BigTIFF není podporován.");
        Require(version == 42, "Neplatná verze TIFF.");
        var visited = new HashSet<uint>();
        long totalPixels = 0;
        ContainerInfo? first = null;
        for (uint pointer = Long(); pointer != 0; pointer = Long())
        {
            Require(visited.Add(pointer), "Opakovaný adresář TIFF.");
            Validation.Require(visited.Count <= ImageProcessingLimits.DefaultMaxFrames, ImageErrorCode.ResourceLimit,
                $"TIFF překračuje limit {ImageProcessingLimits.DefaultMaxFrames} stránek.");
            r.Seek(pointer);
            int entries = Short(), width = 0, height = 0, depth = 1;
            for (int i = 0; i < entries; i++)
            {
                r.Entry();
                ushort tag = Short(), type = Short();
                uint count = Long();
                long slot = r.Stream.Position;
                if (tag is 256 or 257 or 258 or 339)
                {
                    Require(type is 3 or 4 && count is > 0 and <= 8, "Neplatné rozměry nebo vzorky v TIFF.");
                    if (count * (type == 3 ? 2 : 4) > 4) r.Seek(Long());
                    for (int n = 0; n < count; n++)
                    {
                        int value = checked((int)(type == 3 ? Short() : Long()));
                        if (tag == 256) width = value;
                        if (tag == 257) height = value;
                        if (tag == 258) depth = Math.Max(depth, value);
                        if (tag == 339) Supported(value == 1, "Podporovány jsou nezáporné celočíselné vzorky TIFF.");
                    }
                }
                Supported(tag != 330, "TIFF s vnořenými obrazovými adresáři není podporován.");
                r.Seek(slot + 4);
            }
            Validation.Dimensions(width, height, r.Limits);
            Validation.Require(depth <= 8, ImageErrorCode.UnsupportedBitDepth, "TIFF nad 8 bitů na kanál nelze v enginu Q8 převést bez ztráty přesnosti.");
            totalPixels = checked(totalPixels + (long)width * height);
            Validation.Require(totalPixels <= r.Limits.MaxPixels, ImageErrorCode.ResourceLimit,
                $"Součet pixelů stránek TIFF ({Validation.FormatMpx(totalPixels)}) překračuje limit {Validation.FormatMpx(r.Limits.MaxPixels)}.");
            first ??= new(ImageFileFormat.Tiff, width, height, depth);
        }
        Require(first is not null, "TIFF neobsahuje žádnou stránku.");
        return first! with { Pages = visited.Count };
    }
}
