using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using ImageMagick;
using ImageMagick.Drawing;

namespace RadimHub.ImageEngine.Probe;

/// <summary>Synthetic fixtures only. PNG headers, samples and APNG chunks are
/// written independently of Magick.NET so Q8 cannot silently truncate the fixture.</summary>
internal static class Fixtures
{
    internal static IReadOnlyList<string> PngChunkTypes(string path)
    {
        using var file = File.OpenRead(path);
        file.Position = 8;
        var types = new List<string>();
        Span<byte> prefix = stackalloc byte[8];
        while (file.Position < file.Length)
        {
            file.ReadExactly(prefix);
            uint length = BinaryPrimitives.ReadUInt32BigEndian(prefix);
            types.Add(Encoding.ASCII.GetString(prefix[4..]));
            file.Seek(length + 4L, SeekOrigin.Current);
        }
        return types;
    }

    internal static MagickImage Patches(uint width = 192, uint height = 128, bool alpha = false)
    {
        var image = new MagickImage(alpha ? MagickColors.Transparent : MagickColors.White, width, height);
        new Drawables()
            .FillColor(new MagickColor(210, 45, 60)).Rectangle(0, 0, width / 2 - 1, height / 2 - 1)
            .FillColor(new MagickColor(35, 180, 80)).Rectangle(width / 2, 0, width - 1, height / 2 - 1)
            .FillColor(new MagickColor(40, 80, 210)).Rectangle(0, height / 2, width / 2 - 1, height - 1)
            .Draw(image);
        if (alpha)
        {
            new Drawables().FillColor(new MagickColor(120, 60, 180, 128))
                .Rectangle(width * 3 / 4, height / 2, width - 1, height - 1).Draw(image);
            using var pixels = image.GetPixels();
            pixels.SetPixel((int)(width * 5 / 8), (int)(height * 3 / 4), new byte[] { 77, 93, 119, 0 });
        }
        image.Depth = 8;
        return image;
    }

    internal static void Png(string path, int width, int height, bool sixteenBit = false, bool animated = false)
    {
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        file.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = sixteenBit ? (byte)16 : (byte)8;
        header[9] = 2;
        Chunk(file, "IHDR", header);
        if (animated)
        {
            byte[] actl = new byte[8];
            BinaryPrimitives.WriteInt32BigEndian(actl, 2);
            Chunk(file, "acTL", actl);
            FrameControl(file, 0, width, height);
        }
        // Large fixture compression uses 64 KiB IDAT chunks and one scanline.
        using (var chunks = new IdatStream(file))
        using (var zlib = new ZLibStream(chunks, CompressionLevel.Fastest, leaveOpen: true))
            Samples(zlib, width, height, sixteenBit, frame: 0);
        if (animated)
        {
            FrameControl(file, 1, width, height);
            using var compressed = new MemoryStream();
            compressed.Write(new byte[] { 0, 0, 0, 2 });
            using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
                Samples(zlib, width, height, sixteenBit, frame: 1);
            Chunk(file, "fdAT", compressed.ToArray());
        }
        Chunk(file, "IEND", []);
    }

    private static void Samples(Stream stream, int width, int height, bool sixteenBit, int frame)
    {
        byte[] row = new byte[checked(1 + width * 3 * (sixteenBit ? 2 : 1))];
        uint state = 0x1234ABCD;
        for (int y = 0; y < height; y++)
        {
            row[0] = 0;
            for (int x = 0; x < width; x++)
                for (int channel = 0; channel < 3; channel++)
                {
                    state = unchecked(state * 1664525 + 1013904223);
                    int value = (x * 199 / Math.Max(1, width - 1) + y * 87 / Math.Max(1, height - 1) +
                        channel * 43 + frame * 70 + (int)(state >> 28)) & 255;
                    int offset = 1 + (x * 3 + channel) * (sixteenBit ? 2 : 1);
                    row[offset] = (byte)value;
                    if (sixteenBit) row[offset + 1] = (byte)(state >> 16);
                }
            stream.Write(row);
        }
    }

    private static void FrameControl(Stream stream, uint sequence, int width, int height)
    {
        byte[] data = new byte[26];
        BinaryPrimitives.WriteUInt32BigEndian(data, sequence);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(4), width);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(8), height);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(20), 1);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(22), 10);
        Chunk(stream, "fcTL", data);
    }

    private static void Chunk(Stream stream, string type, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        stream.Write(number);
        byte[] name = Encoding.ASCII.GetBytes(type);
        stream.Write(name);
        stream.Write(data);
        uint crc = uint.MaxValue;
        foreach (byte value in name) crc = Update(crc, value);
        foreach (byte value in data) crc = Update(crc, value);
        BinaryPrimitives.WriteUInt32BigEndian(number, ~crc);
        stream.Write(number);
    }
    private static uint Update(uint crc, byte value)
    {
        crc ^= value;
        for (int bit = 0; bit < 8; bit++) crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0 : 0xEDB88320);
        return crc;
    }

    private sealed class IdatStream(Stream output) : Stream
    {
        private readonly byte[] _buffer = new byte[65536];
        private int _count;
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            while (!buffer.IsEmpty)
            {
                int count = Math.Min(_buffer.Length - _count, buffer.Length);
                buffer[..count].CopyTo(_buffer.AsSpan(_count));
                _count += count;
                buffer = buffer[count..];
                if (_count == _buffer.Length) Flush();
            }
        }
        public override void Flush()
        {
            if (_count == 0) return;
            Chunk(output, "IDAT", _buffer.AsSpan(0, _count));
            _count = 0;
        }
        protected override void Dispose(bool disposing) { if (disposing) Flush(); base.Dispose(disposing); }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
