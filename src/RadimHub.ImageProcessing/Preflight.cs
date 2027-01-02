using System.Buffers.Binary;
using System.IO.Compression;

namespace RadimHub.ImageProcessing;

internal static class Preflight
{
    internal static ContainerInfo Inspect(Stream stream, ImageProcessingLimits limits, CancellationToken token, bool preserveGif = false)
    {
        var r = new ContainerReader(stream, limits, token);
        Span<byte> signature = stackalloc byte[12];
        Validation.Require(r.Length >= 12, ImageErrorCode.InvalidImage, "Soubor je příliš krátký.");
        r.Read(signature); r.Seek(0);
        ContainerInfo info;
        if (signature[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) info = Png(r);
        else if (signature[..2].SequenceEqual(new byte[] { 255, 216 })) info = Jpeg(r);
        else if (signature[..4].SequenceEqual("RIFF"u8) && signature[8..].SequenceEqual("WEBP"u8)) info = WebP(r);
        else if (signature[4..8].SequenceEqual("ftyp"u8)) info = AvifPreflight.Inspect(r);
        else if (signature[..2].SequenceEqual("II"u8) || signature[..2].SequenceEqual("MM"u8)) info = RasterPreflight.Tiff(r);
        else if (signature[..2].SequenceEqual("BM"u8)) info = RasterPreflight.Bmp(r);
        else if (signature[..6].SequenceEqual("GIF87a"u8) || signature[..6].SequenceEqual("GIF89a"u8)) info = RasterPreflight.Gif(r, preserveGif);
        else throw new ProcessingFailure(ImageErrorCode.UnsupportedFormat, "Nerozpoznaný formát obrázku.");
        Validation.Dimensions(info.Width, info.Height, limits);
        Validation.Depth(info, (uint)info.Depth, "Vyšší než 8bitová obrazová data nejsou podporována.");
        r.Seek(0);
        return info;
    }

    private static ContainerInfo Jpeg(ContainerReader r)
    {
        r.Seek(2);
        long metadata = 0, iccBytes = 0;
        ContainerInfo? info = null;
        byte? pending = null;
        while (pending.HasValue || r.Stream.Position < r.Length)
        {
            r.Entry();
            byte marker;
            if (pending is { } next) { marker = next; pending = null; }
            else
            {
                Validation.Require(r.U8() == 255, ImageErrorCode.InvalidImage, "Neplatná JPEG značka.");
                do { marker = r.U8(); } while (marker == 255);
            }
            Validation.Require(marker != 0 && marker != 216 && marker is not (>= 208 and <= 215),
                ImageErrorCode.InvalidImage, "Neočekávaná JPEG značka.");
            if (marker == 217)
            {
                // Cameras and web editors append their own data. Decoders ignore them too, so only a complete picture before the end is required.
                Validation.Require(info is not null, ImageErrorCode.InvalidImage, "JPEG neobsahuje úplná obrazová data.");
                return info;
            }
            int length = r.U16() - 2;
            Validation.Require(length >= 0 && length <= r.Length - r.Stream.Position, ImageErrorCode.InvalidImage, "Neplatná JPEG délka.");
            long end = r.Stream.Position + length;
            if (marker == 218)
            {
                Validation.Require(info is not null && length >= 6, ImageErrorCode.InvalidImage, "JPEG nemá hlavičku obrazu.");
                r.Seek(end);
                pending = JpegEntropyMarker(r);
                continue;
            }
            if (marker is >= 192 and <= 207 && marker is not (196 or 200 or 204))
            {
                Validation.Require(info is null && length >= 6, ImageErrorCode.InvalidImage, "Neplatná JPEG hlavička obrazu.");
                int depth = r.U8(), height = r.U16(), width = r.U16(), components = r.U8();
                Validation.Require(depth == 8, ImageErrorCode.UnsupportedBitDepth, "JPEG má nepodporovanou bitovou hloubku.");
                Validation.Require(marker is 192 or 193 or 194 && components is 1 or 3 or 4,
                    ImageErrorCode.UnsupportedFeature, "Nepodporovaný režim JPEG.");
                Validation.Require(length == 6 + 3 * components, ImageErrorCode.InvalidImage, "Neplatná délka JPEG komponent.");
                Validation.Dimensions(width, height, r.Limits);
                info = new(ImageFileFormat.Jpeg, width, height, depth);
            }
            if (marker is >= 224 and <= 239 or 254)
            {
                metadata += length;
                Validation.Require(metadata <= r.Limits.MaxMetadataBytes, ImageErrorCode.ResourceLimit, "JPEG metadata překračují limit.");
                if (marker == 226 && length >= 4)
                {
                    byte[] name = r.Bytes(Math.Min(12, length));
                    Validation.Require(!name.AsSpan(0, 4).SequenceEqual("MPF\0"u8), ImageErrorCode.UnsupportedAnimation, "Víceobrazový JPEG/MPO není podporován.");
                    if (name.AsSpan().SequenceEqual("ICC_PROFILE\0"u8))
                    {
                        iccBytes += length - 12;
                        Validation.Require(iccBytes <= r.Limits.MaxProfileBytes, ImageErrorCode.ResourceLimit, "JPEG ICC profil překračuje limit.");
                    }
                }
            }
            r.Seek(end);
        }
        throw new ProcessingFailure(ImageErrorCode.InvalidImage, "JPEG neobsahuje úplná obrazová data.");
    }

    private static byte JpegEntropyMarker(ContainerReader r)
    {
        byte[] buffer = new byte[32768]; bool prefix = false;
        while (r.Stream.Position < r.Length)
        {
            long start = r.Stream.Position;
            int count = (int)Math.Min(buffer.Length, r.Length - start);
            r.Read(buffer.AsSpan(0, count));
            for (int i = 0; i < count; i++)
            {
                byte b = buffer[i];
                if (!prefix) { prefix = b == 255; continue; }
                if (b == 255) continue;
                prefix = false;
                if (b == 0 || b is >= 208 and <= 215) continue;
                r.Seek(start + i + 1); return b;
            }
        }
        throw new ProcessingFailure(ImageErrorCode.InvalidImage, "JPEG scan nemá ukončovací značku.");
    }

    private static ContainerInfo Png(ContainerReader r)
    {
        r.Seek(8);
        ContainerInfo? info = null;
        long metadata = 0;
        bool data = false, dataEnded = false, palette = false, icc = false, srgb = false;
        int color = -1, paletteEntries = 0;
        byte[] scratch = new byte[32768];
        while (r.Stream.Position < r.Length)
        {
            r.Entry();
            uint length = r.U32(); string type = r.FourCC();
            Validation.Require(length <= r.Length - r.Stream.Position - 4, ImageErrorCode.InvalidImage, "PNG chunk přesahuje soubor.");
            Validation.Require(type.All(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z') && char.IsUpper(type[2]),
                ImageErrorCode.InvalidImage, "Neplatný název PNG chunku.");
            Validation.Require(info is not null || type == "IHDR", ImageErrorCode.InvalidImage, "PNG nezačíná IHDR.");
            Validation.Require(type is not ("acTL" or "fcTL" or "fdAT"), ImageErrorCode.UnsupportedAnimation, "Animovaný PNG není podporován.");
            long position = r.Stream.Position;
            // Validate CRC streaming; compressed pixels never need to be buffered.
            uint crc = uint.MaxValue;
            foreach (char c in type) crc = Crc(crc, (byte)c);
            for (long remaining = length; remaining > 0;)
            {
                int count = (int)Math.Min(scratch.Length, remaining);
                r.Read(scratch.AsSpan(0, count));
                for (int i = 0; i < count; i++) crc = Crc(crc, scratch[i]);
                remaining -= count;
            }
            Validation.Require(r.U32() == ~crc, ImageErrorCode.InvalidImage, "PNG má neplatný kontrolní součet.");
            long end = r.Stream.Position;
            r.Seek(position);
            if (type == "IHDR")
            {
                Validation.Require(info is null && length == 13, ImageErrorCode.InvalidImage, "Neplatný nebo duplicitní IHDR.");
                uint width = r.U32(), height = r.U32(); int depth = r.U8(); color = r.U8();
                Validation.Require(color switch { 0 => depth is 1 or 2 or 4 or 8 or 16, 2 or 4 or 6 => depth is 8 or 16,
                    3 => depth is 1 or 2 or 4 or 8, _ => false }, ImageErrorCode.InvalidImage, "Neplatný barevný typ PNG.");
                Validation.Require(r.U8() == 0 && r.U8() == 0 && r.U8() <= 1, ImageErrorCode.InvalidImage, "Neplatná komprese/filter/interlace PNG.");
                Validation.Dimensions(width, height, r.Limits);
                info = new(ImageFileFormat.Png, (int)width, (int)height, depth, color is 4 or 6);
            }
            else if (type == "IDAT")
            {
                Validation.Require(!dataEnded && (color != 3 || palette), ImageErrorCode.InvalidImage, "Neplatné pořadí PNG dat nebo palety.");
                data = true;
            }
            else if (type == "IEND")
            {
                Validation.Require(data && length == 0 && end == r.Length, ImageErrorCode.InvalidImage, "PNG není kompletní nebo obsahuje data za IEND.");
                return info!;
            }
            else
            {
                if (data) dataEnded = true;
                metadata += length;
                Validation.Require(metadata <= r.Limits.MaxMetadataBytes, ImageErrorCode.ResourceLimit, "PNG metadata překračují limit.");
                if (type == "PLTE")
                {
                    Validation.Require(!data && !palette && length is >= 3 and <= 768 && length % 3 == 0 && color is not (0 or 4),
                        ImageErrorCode.InvalidImage, "Neplatná PNG paleta.");
                    palette = true; paletteEntries = (int)length / 3;
                    Validation.Require(color != 3 || paletteEntries <= 1 << info!.Depth, ImageErrorCode.InvalidImage, "PNG paleta překračuje bitovou hloubku.");
                }
                else if (type == "tRNS")
                {
                    Validation.Require(!data && (color switch { 0 => length == 2, 2 => length == 6,
                        3 => palette && length > 0 && length <= paletteEntries, _ => false }), ImageErrorCode.InvalidImage, "Neplatná PNG průhlednost.");
                    // In 8 bits the transparent color would also hide its close shades.
                    Validation.Require(info!.Depth <= 8, ImageErrorCode.UnsupportedBitDepth, "16bitové PNG s průhlednou barvou není podporováno.");
                    info = info with { HasAlpha = true };
                }
                else if (type is "iCCP" or "zTXt" or "iTXt")
                {
                    byte[] bytes = r.Bytes(checked((int)length));
                    int zero = Array.IndexOf(bytes, (byte)0);
                    Validation.Require(zero is >= 1 and <= 79, ImageErrorCode.InvalidImage, "Neplatný klíč PNG metadat.");
                    if (type == "iCCP")
                    {
                        Validation.Require(!icc && !srgb && !data && zero + 2 < bytes.Length && bytes[zero + 1] == 0,
                            ImageErrorCode.InvalidImage, "Neplatný nebo duplicitní ICC profil PNG.");
                        metadata += Inflate(bytes.AsSpan(zero + 2), r.Limits.MaxProfileBytes, r.Token);
                        icc = true;
                    }
                    else if (type == "zTXt")
                    {
                        Validation.Require(zero + 2 < bytes.Length && bytes[zero + 1] == 0, ImageErrorCode.InvalidImage, "Neplatný zTXt.");
                        metadata += Inflate(bytes.AsSpan(zero + 2), r.Limits.MaxMetadataBytes - metadata, r.Token);
                    }
                    else
                    {
                        int index = zero + 1;
                        Validation.Require(index + 2 <= bytes.Length && bytes[index] <= 1 && bytes[index + 1] == 0,
                            ImageErrorCode.InvalidImage, "Neplatný iTXt.");
                        bool compressed = bytes[index] == 1; index += 2;
                        for (int field = 0; field < 2; field++)
                        {
                            int next = Array.IndexOf(bytes, (byte)0, index);
                            Validation.Require(next >= index, ImageErrorCode.InvalidImage, "Neplatné textové pole iTXt.");
                            index = next + 1;
                        }
                        if (compressed) metadata += Inflate(bytes.AsSpan(index), r.Limits.MaxMetadataBytes - metadata, r.Token);
                    }
                    Validation.Require(metadata <= r.Limits.MaxMetadataBytes, ImageErrorCode.ResourceLimit, "Rozbalená PNG metadata překračují limit.");
                }
                else if (type == "sRGB")
                {
                    Validation.Require(!icc && !srgb && !data && length == 1 && r.U8() <= 3, ImageErrorCode.InvalidImage, "Neplatný PNG sRGB chunk.");
                    srgb = true;
                }
                else Validation.Require(!char.IsUpper(type[0]), ImageErrorCode.UnsupportedFeature, "Nepodporovaný kritický PNG chunk: " + type);
            }
            r.Seek(end);
        }
        throw new ProcessingFailure(ImageErrorCode.InvalidImage, "PNG nemá ukončení IEND.");
    }

    private static long Inflate(ReadOnlySpan<byte> compressed, long limit, CancellationToken token)
    {
        using var input = new MemoryStream(compressed.ToArray(), writable: false);
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        byte[] buffer = new byte[32768]; long total = 0; int read;
        while ((read = zlib.Read(buffer)) > 0)
        {
            token.ThrowIfCancellationRequested();
            total += read;
            Validation.Require(total <= limit, ImageErrorCode.ResourceLimit, "Rozbalená metadata překračují limit.");
        }
        return total;
    }

    private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(value =>
    {
        uint crc = (uint)value;
        for (int i = 0; i < 8; i++) crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0 : 0xEDB88320);
        return crc;
    }).ToArray();
    private static uint Crc(uint crc, byte value) => CrcTable[(crc ^ value) & 255] ^ (crc >> 8);

    private static ContainerInfo WebP(ContainerReader r)
    {
        r.Seek(4); uint size = r.L32(); r.Seek(12);
        Validation.Require(size + 8L == r.Length, ImageErrorCode.InvalidImage, "Neplatná délka RIFF/WebP.");
        ContainerInfo? extended = null, image = null;
        long metadata = 0;
        var seen = new HashSet<string>();
        while (r.Stream.Position < r.Length)
        {
            r.Entry(); string type = r.FourCC(); uint length = r.L32();
            Validation.Require(length <= r.Length - r.Stream.Position, ImageErrorCode.InvalidImage, "WebP chunk přesahuje soubor.");
            long end = r.Stream.Position + length + (length & 1);
            Validation.Require(end <= r.Length, ImageErrorCode.InvalidImage, "Chybí zarovnání WebP chunku.");
            Validation.Require(type is not ("ANIM" or "ANMF"), ImageErrorCode.UnsupportedAnimation, "Animovaný WebP není podporován.");
            if (type == "VP8X")
            {
                Validation.Require(seen.Count == 0 && length == 10, ImageErrorCode.InvalidImage, "Neplatný VP8X.");
                byte flags = r.U8();
                Validation.Require((flags & 2) == 0, ImageErrorCode.UnsupportedAnimation, "WebP má zapnutou animaci.");
                Validation.Require((flags & 0xC1) == 0 && r.U24() == 0, ImageErrorCode.InvalidImage, "Neplatné rezervované bity VP8X.");
                byte[] dimensions = r.Bytes(6);
                int width = 1 + dimensions[0] + (dimensions[1] << 8) + (dimensions[2] << 16);
                int height = 1 + dimensions[3] + (dimensions[4] << 8) + (dimensions[5] << 16);
                Validation.Dimensions(width, height, r.Limits);
                extended = new(ImageFileFormat.WebP, width, height, 8, (flags & 16) != 0);
            }
            else if (type == "VP8 ")
            {
                Validation.Require(image is null && length >= 10, ImageErrorCode.InvalidImage, "Neplatný nebo duplicitní VP8.");
                byte[] b = r.Bytes(10);
                Validation.Require((b[0] & 1) == 0 && b.AsSpan(3, 3).SequenceEqual(new byte[] { 0x9D, 1, 0x2A }),
                    ImageErrorCode.InvalidImage, "Neplatná klíčová VP8 hlavička.");
                image = new(ImageFileFormat.WebP, BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(6)) & 16383,
                    BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(8)) & 16383, 8, seen.Contains("ALPH"));
            }
            else if (type == "VP8L")
            {
                Validation.Require(image is null && length >= 5 && r.U8() == 0x2F, ImageErrorCode.InvalidImage, "Neplatný nebo duplicitní VP8L.");
                uint bits = r.L32();
                Validation.Require((bits >> 29) == 0, ImageErrorCode.UnsupportedFeature, "Nepodporovaná verze VP8L.");
                Validation.Require(!seen.Contains("ALPH"), ImageErrorCode.InvalidImage, "VP8L nesmí obsahovat samostatný ALPH chunk.");
                image = new(ImageFileFormat.WebP, (int)(bits & 16383) + 1, (int)((bits >> 14) & 16383) + 1, 8, (bits & (1u << 28)) != 0);
            }
            else if (type == "ALPH")
            {
                Validation.Require(extended is not null && image is null && !seen.Contains(type) && length > 0,
                    ImageErrorCode.InvalidImage, "Neplatný WebP alfa chunk.");
            }
            else
            {
                metadata += length;
                Validation.Require(metadata <= r.Limits.MaxMetadataBytes, ImageErrorCode.ResourceLimit, "WebP metadata překračují limit.");
                if (type == "ICCP") Validation.Require(length <= r.Limits.MaxProfileBytes, ImageErrorCode.ResourceLimit, "WebP ICC profil překračuje limit.");
            }
            if (image is not null) Validation.Dimensions(image.Width, image.Height, r.Limits);
            Validation.Require(type is "VP8 " or "VP8L" || seen.Add(type), ImageErrorCode.InvalidImage, "Duplicitní WebP chunk.");
            if ((length & 1) != 0)
            {
                r.Seek(end - 1); Validation.Require(r.U8() == 0, ImageErrorCode.InvalidImage, "Neplatný WebP padding.");
            }
            r.Seek(end);
        }
        Validation.Require(image is not null, ImageErrorCode.InvalidImage, "WebP nemá obrazová data.");
        Validation.Require(extended is null || extended.Width == image!.Width && extended.Height == image.Height,
            ImageErrorCode.InvalidImage, "WebP má rozporné rozměry.");
        return extended ?? image!;
    }
}
