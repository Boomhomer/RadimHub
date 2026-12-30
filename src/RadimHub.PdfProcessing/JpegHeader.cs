using System.Buffers.Binary;

namespace RadimHub.PdfProcessing;

/// <summary>What decides whether a JPEG can be placed in a PDF with its original bytes.</summary>
internal sealed record JpegHeader(int Width, int Height, int Components, int Precision, int Orientation, double Dpi, bool ForeignProfile)
{
    /// <summary>8-bit RGB or gray in sRGB; a PDF viewer would show anything else in other colours.</summary>
    public bool CanEmbed => Precision == 8 && Components is 1 or 3 && !ForeignProfile;

    /// <summary>Null when the data is not a complete JPEG.</summary>
    public static JpegHeader? Read(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8) return null;
        int width = 0, height = 0, components = 0, precision = 0, orientation = 1;
        double jfif = 0, exif = 0;
        bool profile = false, srgb = false;
        for (int at = 2; at + 4 <= data.Length;)
        {
            if (data[at] != 0xFF) return null;
            int marker = data[at + 1];
            if (marker == 0xFF) { at++; continue; }
            int length = BinaryPrimitives.ReadUInt16BigEndian(data[(at + 2)..]);
            if (length < 2 || at + 2 + length > data.Length) return null;
            var body = data.Slice(at + 4, length - 2);
            at += 2 + length;
            if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                if (marker is not (0xC0 or 0xC1 or 0xC2) || body.Length < 6) return null; // lossless, hierarchical and arithmetic coding
                precision = body[0];
                height = BinaryPrimitives.ReadUInt16BigEndian(body[1..]);
                width = BinaryPrimitives.ReadUInt16BigEndian(body[3..]);
                components = body[5];
            }
            else if (marker == 0xE0 && body.Length >= 12 && body.StartsWith("JFIF\0"u8))
                jfif = Density(body[7] switch { 1 => 1, 2 => 2.54, _ => 0 }, BinaryPrimitives.ReadUInt16BigEndian(body[8..]));
            else if (marker == 0xE1 && body.StartsWith("Exif\0\0"u8)) Exif(body[6..], ref orientation, ref exif);
            else if (marker == 0xE2 && body.StartsWith("ICC_PROFILE\0"u8))
            {
                profile = true;
                srgb |= body.IndexOf("sRGB"u8) >= 0 || body.IndexOf("s\0R\0G\0B"u8) >= 0;
            }
            else if (marker == 0xDA)
                // A cut file has no end marker; without the check the rest of the picture would silently be gray.
                return width < 1 || height < 1 || data[at..].LastIndexOf([(byte)0xFF, (byte)0xD9]) < 0 ? null
                    : new(width, height, components, precision, orientation, jfif > 0 ? jfif : exif, profile && !srgb);
        }
        return null;
    }

    private static double Density(double toInch, double value) => toInch * value;

    private static void Exif(ReadOnlySpan<byte> tiff, ref int orientation, ref double dpi)
    {
        if (tiff.Length < 8) return;
        bool little = tiff[0] == 'I';
        int Short(ReadOnlySpan<byte> d, int at) => at < 0 || at + 2 > d.Length ? 0 : little ? BinaryPrimitives.ReadUInt16LittleEndian(d[at..]) : BinaryPrimitives.ReadUInt16BigEndian(d[at..]);
        uint Long(ReadOnlySpan<byte> d, long at) => at < 0 || at + 4 > d.Length ? 0 : little ? BinaryPrimitives.ReadUInt32LittleEndian(d[(int)at..]) : BinaryPrimitives.ReadUInt32BigEndian(d[(int)at..]);
        long directory = Long(tiff, 4);
        if (directory < 8 || directory > tiff.Length - 2) return;
        int count = Short(tiff, (int)directory), unit = 2;
        double resolution = 0;
        for (int i = 0; i < count; i++)
        {
            int entry = (int)directory + 2 + i * 12;
            if (entry + 12 > tiff.Length) break;
            int tag = Short(tiff, entry), value = Short(tiff, entry + 8);
            if (tag == 0x112 && value is >= 1 and <= 8) orientation = value;
            else if (tag == 0x128) unit = value;
            else if (tag == 0x11A && Long(tiff, (long)Long(tiff, entry + 8) + 4) is > 0 and var below) resolution = (double)Long(tiff, Long(tiff, entry + 8)) / below;
        }
        dpi = Density(unit switch { 2 => 1, 3 => 2.54, _ => 0 }, resolution);
    }
}
