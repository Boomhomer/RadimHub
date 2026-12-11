using System.Buffers.Binary;
using System.Text;
using static RadimHub.Backup.V2.V2ReadRules;

namespace RadimHub.Backup.V2;

// Accept the ZIP subset emitted by the seekable writer. Bound all metadata before indexing it.
internal sealed class ZipPreflight
{
    internal sealed record Member(string Name, long Offset, long Compressed, long Size, uint Crc, int Method,
        int Flags, bool Zip64Sizes)
    {
        public long DataOffset { get; set; }
        public string Compression => Method == 0 ? "store" : "deflate";

        public Stream Open(Stream input)
        {
            input.Position = DataOffset;
            var slice = new EntryRange(input, Compressed);
            return Method == 0 ? slice : new DeflateMember(slice);
        }
    }

    public required Dictionary<string, Member> Members { get; init; }
    public bool Zip64Directory { get; init; }
    private const int DescriptorFlag = 8;
    private const int Utf8Flag = 0x800;

    public static ZipPreflight Read(Stream input, Budgets limits, CancellationToken token)
    {
        Require(input.CanSeek && input.Length >= 22, "Archive size or stream.");
        Require(input.Length <= limits.ArchiveBytes, "Archive byte budget.", BackupReadIssue.Limit);
        var (count, size, offset, end, zip64) = DirectoryLocation(input);
        Require(count > 0, "Invalid archive entry count.");
        Require(count <= limits.DataEntries + 1L, "Entry count budget.", BackupReadIssue.Limit);
        Require(size <= limits.DirectoryBytes, "Central directory byte budget.", BackupReadIssue.Limit);
        Require(size >= 46 * count && offset >= 0 && offset == end - size, "Central directory range.");
        byte[] directory = new byte[(int)size];
        input.Position = offset;
        input.ReadExactly(directory);
        var members = new Dictionary<string, Member>((int)count, StringComparer.OrdinalIgnoreCase);
        ReadOnlySpan<byte> rest = directory;
        for (int i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            Require(rest.Length >= 46 && U32(rest) == 0x02014b50, "Central directory header.");
            int name = U16(rest[28..]), extra = U16(rest[30..]), length = 46 + name + extra;
            Require(rest.Length >= length && name == 13 && extra <= 28 && U16(rest[32..]) == 0
                && U16(rest[34..]) == 0, "Central directory metadata.");
            string filename = ReadName(rest.Slice(46, name));
            uint attributes = U32(rest[38..]);
            uint unixType = (attributes >> 16) & 0xF000;
            Require((attributes & 0x410) == 0 && unixType is 0 or 0x8000, "Non-file attributes.");
            int flags = U16(rest[8..]), method = U16(rest[10..]);
            int allowedFlags = DescriptorFlag | Utf8Flag | (method == 8 ? 6 : 0);
            Require((flags & ~allowedFlags) == 0 && method is 0 or 8, "Flags or compression method.", BackupReadIssue.Unsupported);
            uint rawOffset = U32(rest[42..]), rawCompressed = U32(rest[20..]), rawSize = U32(rest[24..]);
            var (decodedSize, compressed, local) = Sizes(rest.Slice(46 + name, extra), rawSize, rawCompressed, rawOffset);
            Require(decodedSize <= limits.ExpandedBytes, "Expanded entry byte budget.", BackupReadIssue.Limit);
            Require(local < offset && compressed <= offset
                && (method != 0 || decodedSize == compressed), "Entry size or position.");
            bool zip64Sizes = rawSize == uint.MaxValue || rawCompressed == uint.MaxValue;
            Require(members.TryAdd(filename, new(filename, local, compressed, decodedSize, U32(rest[16..]),
                method, flags, zip64Sizes)), "Duplicate entry.");
            rest = rest[length..];
        }
        Require(rest.IsEmpty, "Unexpected central directory records.");
        long next = 0;
        foreach (var member in members.Values.OrderBy(member => member.Offset))
        {
            token.ThrowIfCancellationRequested();
            Require(next == member.Offset, "Local entry gap or overlap.");
            next = CheckLocal(input, member, offset);
        }
        Require(next == offset, "Unexpected local records.");
        input.Position = 0;
        return new() { Members = members, Zip64Directory = zip64 };
    }

    private static (long Count, long Size, long Offset, long End, bool Zip64) DirectoryLocation(Stream input)
    {
        long end = input.Length - 22;
        Span<byte> classic = stackalloc byte[22];
        input.Position = end;
        input.ReadExactly(classic);
        Require(U32(classic) == 0x06054b50 && U32(classic[4..]) == 0 && U16(classic[20..]) == 0
            && U16(classic[8..]) == U16(classic[10..]), "ZIP end record.");
        int count = U16(classic[10..]);
        uint size = U32(classic[12..]), offset = U32(classic[16..]);
        if (count != ushort.MaxValue && size != uint.MaxValue && offset != uint.MaxValue)
            return (count, size, offset, end, false);

        long zip64End = end - 20 - 56;
        Require(zip64End >= 0, "Missing ZIP64 directory.");
        Span<byte> footer = stackalloc byte[76];
        input.Position = zip64End;
        input.ReadExactly(footer);
        Require(U32(footer) == 0x06064b50 && I64(footer[4..]) == 44 && I64(footer[16..]) == 0
            && I64(footer[24..]) == I64(footer[32..]) && U32(footer[56..]) == 0x07064b50
            && U32(footer[60..]) == 0 && I64(footer[64..]) == zip64End && U32(footer[72..]) == 1, "ZIP64 end records.");
        long count64 = I64(footer[32..]), size64 = I64(footer[40..]), offset64 = I64(footer[48..]);
        Require((count == ushort.MaxValue || count == count64) && (size == uint.MaxValue || size == size64)
            && (offset == uint.MaxValue || offset == offset64), "ZIP64 directory disagreement.");
        return (count64, size64, offset64, zip64End, true);
    }

    private static long CheckLocal(Stream input, Member member, long directoryOffset)
    {
        Span<byte> header = stackalloc byte[30];
        Require(member.Offset <= directoryOffset - header.Length, "Local header position.");
        input.Position = member.Offset;
        input.ReadExactly(header);
        int name = U16(header[26..]), extra = U16(header[28..]);
        Require(U32(header) == 0x04034b50 && U16(header[6..]) == member.Flags && U16(header[8..]) == member.Method
            && name == 13 && extra <= 20 && input.Position <= directoryOffset - name - extra, "Local header mismatch.");
        Span<byte> metadata = stackalloc byte[name + extra];
        input.ReadExactly(metadata);
        Require(ReadName(metadata[..name]) == member.Name, "Local name mismatch.");
        member.DataOffset = input.Position;
        Require(member.DataOffset <= directoryOffset - member.Compressed, "Compressed data crosses archive directory.");
        long end = member.DataOffset + member.Compressed;
        uint crc = U32(header[14..]), compressed = U32(header[18..]), size = U32(header[22..]);
        if ((member.Flags & DescriptorFlag) == 0)
        {
            var (size64, compressed64, _) = Sizes(metadata[name..], size, compressed, 0);
            Require(crc == member.Crc && compressed64 == member.Compressed && size64 == member.Size, "Local size or CRC mismatch.");
            return end;
        }

        // .NET's seekable writer emits this unsigned ZIP64 descriptor if it outgrows the original local header.
        Span<byte> descriptor = stackalloc byte[20];
        Require(member.Zip64Sizes && extra == 0 && crc == 0 && compressed == 0 && size == 0
            && end <= directoryOffset - descriptor.Length, "Unsupported data descriptor.");
        input.Position = end;
        input.ReadExactly(descriptor);
        Require(U32(descriptor) == member.Crc && I64(descriptor[4..]) == member.Compressed
            && I64(descriptor[12..]) == member.Size, "Data descriptor mismatch.");
        return end + descriptor.Length;
    }

    private static (long Size, long Compressed, long Offset) Sizes(ReadOnlySpan<byte> extra, uint size, uint compressed, uint offset)
    {
        int needed = (size == uint.MaxValue ? 8 : 0) + (compressed == uint.MaxValue ? 8 : 0) + (offset == uint.MaxValue ? 8 : 0);
        Require(needed == 0 ? extra.IsEmpty : extra.Length == needed + 4 && U16(extra) == 1 && U16(extra[2..]) == needed,
            "Unsupported or malformed ZIP64 extra field.");
        if (needed == 0)
            return (size, compressed, offset);
        extra = extra[4..];
        long actualSize = ReadSize(ref extra, size), actualCompressed = ReadSize(ref extra, compressed);
        return (actualSize, actualCompressed, ReadSize(ref extra, offset));
    }

    private static long ReadSize(ref ReadOnlySpan<byte> extra, uint value)
    {
        if (value != uint.MaxValue)
            return value;
        long result = I64(extra);
        extra = extra[8..];
        Require(result >= 0, "Negative ZIP64 field.");
        return result;
    }

    private static string ReadName(ReadOnlySpan<byte> bytes)
    {
        foreach (byte value in bytes)
            Require(value < 128, "Non-ASCII physical entry name.");
        string name = Encoding.ASCII.GetString(bytes);
        Require(name == Manifest.EntryName || IsDataName(name), "Invalid physical entry name.");
        return name;
    }

    public static bool IsDataName(string? name) => name is { Length: 13 } && name.StartsWith("data/", StringComparison.Ordinal)
        && name.AsSpan(5).ContainsAnyExceptInRange('0', '9') == false && name != "data/00000000";

    private static ushort U16(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadUInt16LittleEndian(data);
    private static uint U32(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadUInt32LittleEndian(data);
    private static long I64(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadInt64LittleEndian(data);
}
