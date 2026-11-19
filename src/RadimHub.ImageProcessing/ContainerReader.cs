using System.Buffers.Binary;
using System.Text;

namespace RadimHub.ImageProcessing;

internal sealed class ContainerReader(Stream stream, ImageProcessingLimits limits, CancellationToken token)
{
    internal Stream Stream { get; } = stream;
    internal ImageProcessingLimits Limits { get; } = limits;
    internal CancellationToken Token { get; } = token;
    internal long Length => Stream.Length;
    private int _entries;
    internal void Entry()
    {
        Token.ThrowIfCancellationRequested();
        Validation.Require(++_entries <= Limits.MaxContainerEntries, ImageErrorCode.ResourceLimit, "Kontejner obsahuje příliš mnoho položek.");
    }
    internal byte U8() { Span<byte> b = stackalloc byte[1]; Read(b); return b[0]; }
    internal ushort U16() { Span<byte> b = stackalloc byte[2]; Read(b); return BinaryPrimitives.ReadUInt16BigEndian(b); }
    internal uint U24() => (uint)(U8() << 16 | U8() << 8 | U8());
    internal uint U32() { Span<byte> b = stackalloc byte[4]; Read(b); return BinaryPrimitives.ReadUInt32BigEndian(b); }
    internal uint L32() { Span<byte> b = stackalloc byte[4]; Read(b); return BinaryPrimitives.ReadUInt32LittleEndian(b); }
    internal ulong U64() { Span<byte> b = stackalloc byte[8]; Read(b); return BinaryPrimitives.ReadUInt64BigEndian(b); }
    internal string FourCC() { Span<byte> b = stackalloc byte[4]; Read(b); return Encoding.ASCII.GetString(b); }
    internal void Read(Span<byte> bytes)
    {
        Token.ThrowIfCancellationRequested();
        Validation.Require(bytes.Length <= Length - Stream.Position, ImageErrorCode.InvalidImage, "Obrazový kontejner je zkrácený.");
        Stream.ReadExactly(bytes);
    }
    internal byte[] Bytes(int count)
    {
        Validation.Require(count >= 0 && count <= Limits.MaxMetadataBytes, ImageErrorCode.ResourceLimit, "Metadata překračují limit.");
        byte[] bytes = new byte[count]; Read(bytes); return bytes;
    }
    internal void Seek(long position)
    {
        Token.ThrowIfCancellationRequested();
        Validation.Require(position >= 0 && position <= Length, ImageErrorCode.InvalidImage, "Neplatný offset obrazového kontejneru.");
        Stream.Position = position;
    }
    internal string CString(long end, int maximum = 1024)
    {
        var bytes = new List<byte>();
        while (Stream.Position < end)
        {
            byte b = U8(); if (b == 0) return Encoding.ASCII.GetString(bytes.ToArray());
            Validation.Require(bytes.Count < maximum, ImageErrorCode.ResourceLimit, "Textové pole kontejneru je příliš dlouhé.");
            bytes.Add(b);
        }
        throw new ProcessingFailure(ImageErrorCode.InvalidImage, "Chybí ukončení textového pole.");
    }
}

internal sealed record ContainerInfo(ImageFileFormat Format, int Width, int Height, int Depth, bool HasAlpha = false, int Pages = 1);
