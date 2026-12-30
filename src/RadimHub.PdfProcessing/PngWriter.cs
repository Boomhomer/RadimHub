using System.Buffers.Binary;
using System.IO.Compression;

namespace RadimHub.PdfProcessing;

/// <summary>Writes a rendered BGRA bitmap as PNG: RGB, or RGBA when a pixel is transparent.</summary>
internal static class PngWriter
{
    private static readonly uint[] Table = [.. Enumerable.Range(0, 256).Select(n =>
    {
        uint c = (uint)n;
        for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        return c;
    })];

    public static void Write(Stream output, byte[] bgra, int width, int height, bool alpha)
    {
        output.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10]);
        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8; header[9] = (byte)(alpha ? 6 : 2);
        Chunk(output, "IHDR"u8, header);
        using (var data = new IdatStream(output))
        {
            using var zlib = new ZLibStream(data, CompressionLevel.Optimal, leaveOpen: true);
            int size = alpha ? 4 : 3;
            byte[] row = new byte[1 + width * size], above = new byte[width * size], line = new byte[width * size];
            row[0] = 2; // filter Up
            for (int y = 0; y < height; y++)
            {
                for (int x = 0, from = y * width * 4, to = 0; x < width; x++, from += 4, to += size)
                {
                    line[to] = bgra[from + 2]; line[to + 1] = bgra[from + 1]; line[to + 2] = bgra[from];
                    if (alpha) line[to + 3] = bgra[from + 3];
                }
                for (int i = 0; i < line.Length; i++) row[i + 1] = (byte)(line[i] - above[i]);
                zlib.Write(row);
                (line, above) = (above, line);
            }
        }
        Chunk(output, "IEND"u8, []);
    }

    private static void Chunk(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        output.Write(number); output.Write(type); output.Write(data);
        uint crc = Crc(Crc(uint.MaxValue, type), data) ^ uint.MaxValue;
        BinaryPrimitives.WriteUInt32BigEndian(number, crc);
        output.Write(number);
    }

    private static uint Crc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (byte value in data) crc = Table[(crc ^ value) & 255] ^ (crc >> 8);
        return crc;
    }

    /// <summary>Splits the compressed data into IDAT chunks, so its size need not be known ahead.</summary>
    private sealed class IdatStream(Stream output) : MemoryStream
    {
        private const int Part = 1 << 20;
        // A derived MemoryStream sends writes of spans here too.
        public override void Write(byte[] buffer, int offset, int count) { base.Write(buffer, offset, count); if (Length >= Part) Emit(); }
        private void Emit() { Chunk(output, "IDAT"u8, GetBuffer().AsSpan(0, (int)Length)); SetLength(0); }
        protected override void Dispose(bool disposing) { if (disposing && CanWrite && Length > 0) Emit(); base.Dispose(disposing); }
    }
}
