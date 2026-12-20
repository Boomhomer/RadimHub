using System.Buffers.Binary;
namespace RadimHub.ArchiveProcessing;

// Adapted from Backup.V2.ZipPreflight. The central directory is never decoded a second time.
internal sealed class Preflight(Stream source, Limits limits, int? page, CancellationToken token)
{
    private readonly long length = source.Length;
    private long metadata;
    private static ushort U16(ReadOnlySpan<byte> b, int p) => BinaryPrimitives.ReadUInt16LittleEndian(b[p..]);
    private static uint U32(ReadOnlySpan<byte> b, int p) => BinaryPrimitives.ReadUInt32LittleEndian(b[p..]);
    private static long U64(ReadOnlySpan<byte> b, int p)
    {
        long value = BinaryPrimitives.ReadInt64LittleEndian(b[p..]);
        Require(value >= 0, "Unsigned ZIP64 range.");
        return value;
    }
    private byte[] At(long position, int count)
    {
        token.ThrowIfCancellationRequested();
        Require(position >= 0 && position <= length - count, "Record outside archive.");
        source.Position = position;
        var bytes = new byte[count];
        source.ReadExactly(bytes);
        return bytes;
    }
    private void Charge(long size)
    {
        Budget(size >= 0 && size <= limits.Metadata - metadata);
        metadata += size;
    }

    private (long Start, long End, int Count) Directory()
    {
        Budget(limits.Input >= length && limits.Metadata >= 22 && limits.Entry >= 0 && limits.Total >= 0);
        var tail = At(Math.Max(0, length - 65557), (int)Math.Min(length, 65557));
        int index = -1;
        for (int i = tail.Length - 22; i >= 0; i--)
            if (U32(tail, i) == 0x06054b50 && i + 22 + U16(tail, i+20) == tail.Length)
            {
                Require(index == -1, "Ambiguous EOCD.");
                index = i;
            }
        Require(index >= 0, "Missing ZIP end.", tail.AsSpan().StartsWith("PK"u8) ? Problem.Corrupt : Problem.Unsupported);
        var e = tail.AsSpan(index);
        long end = length - e.Length;
        Charge(e.Length);
        Require(U32(e,4) == 0 && U16(e,8) == U16(e,10), "Multipart.", Problem.Unsupported);
        long count = U16(e,10), size = U32(e,12), start = U32(e,16);
        if (end >= 20 && U32(At(end-20,4),0) == 0x07064b50)
        {
            var locator = At(end-20,20);
            Require(U32(locator,4) == 0 && U32(locator,16) == 1, "Multipart ZIP64.", Problem.Unsupported);
            long pos = U64(locator,8);
            Require(pos == end - 76, "ZIP64 locator.");
            var z = At(pos,56);
            Require(U32(z,0) == 0x06064b50 && U64(z,4) == 44, "ZIP64 EOCD.");
            Require(U32(z,16) == 0 && U32(z,20) == 0 && U64(z,24) == U64(z,32), "Multipart.", Problem.Unsupported);
            Require((count == ushort.MaxValue || count == U64(z,32)) &&
                (size == uint.MaxValue || size == U64(z,40)) && (start == uint.MaxValue || start == U64(z,48)),
                "Inconsistent ZIP64 directory.");
            count = U64(z,32);
            size = U64(z,40);
            start = U64(z,48);
            end = pos;
            Charge(76);
        }
        else Require(count != ushort.MaxValue && size != uint.MaxValue && start != uint.MaxValue, "Missing locator.");
        Require(start <= end && size == end - start && count <= size / 46, "Directory bounds.");
        Budget(count <= limits.Entries);
        Charge(size);
        return (start, end, (int)count);
    }

    private sealed class Fields
    {
        internal long Size, Packed, Offset;
        internal string? Unicode;
        internal DateTime? Ntfs, Extended;
    }

    private static string Decode(Encoding encoding, ReadOnlySpan<byte> data)
    {
        try { return encoding.GetString(data); }
        catch (DecoderFallbackException) { throw new ArchiveError(Problem.Corrupt, "Invalid name encoding."); }
    }

    private static long Expand(uint raw, ref ReadOnlySpan<byte> zip)
    {
        if (raw != uint.MaxValue) return raw;
        Require(zip.Length >= 8, "Missing ZIP64 field.");
        long n = U64(zip,0);
        zip = zip[8..];
        return n;
    }

    private static Fields Extra(ReadOnlySpan<byte> b, ReadOnlySpan<byte> raw, uint size, uint packed, uint offset)
    {
        var fields = new Fields();
        ReadOnlySpan<byte> zip = default;
        HashSet<int> seen = [];
        while (!b.IsEmpty)
        {
            Require(b.Length >= 4, "Extra header.");
            int tag = U16(b,0), n = U16(b,2);
            Require(n <= b.Length - 4 && seen.Add(tag), "Extra length or duplicate.");
            var value = b.Slice(4,n);
            switch (tag)
            {
                case 1: zip = value; break;
                case 0x7075:
                    if (n >= 5 && value[0] == 1 && U32(value,1) == Checksum.Of(raw))
                        fields.Unicode = Decode(Utf8,value[5..]);
                    break;
                case 0x5455:
                    Require(n >= 1, "Extended time.");
                    if ((value[0] & 1) != 0)
                    {
                        Require(n >= 5, "Extended mtime.");
                        fields.Extended = DateTimeOffset.FromUnixTimeSeconds((int)U32(value,1)).UtcDateTime;
                    }
                    break;
                case 0x000a:
                    Require(n >= 4, "NTFS.");
                    var tags = value[4..];
                    while (!tags.IsEmpty)
                    {
                        Require(tags.Length >= 4 && U16(tags,2) <= tags.Length - 4, "NTFS tag.");
                        if (U16(tags,0) == 1)
                        {
                            Require(U16(tags,2) == 24 && fields.Ntfs == null, "NTFS timestamps.");
                            try { fields.Ntfs = DateTime.FromFileTimeUtc(U64(tags,4)); }
                            catch (ArgumentOutOfRangeException) { throw new ArchiveError(Problem.Corrupt, "Invalid FILETIME."); }
                        }
                        tags = tags[(4 + U16(tags,2))..];
                    }
                    break;
                case 0x9901: case 0x0017: throw new ArchiveError(Problem.Encrypted, "Encrypted ZIP.");
                case 0x7875: case 0x7855: case 0x6375: case 0xCAFE: case 0xffff: break;
                default: throw new ArchiveError(Problem.Unsupported, $"Unsupported extra {tag:X4}.");
            }
            b = b[(4+n)..];
        }
        fields.Size = Expand(size,ref zip);
        fields.Packed = Expand(packed,ref zip);
        fields.Offset = Expand(offset,ref zip);
        Require(zip.IsEmpty, "Unexplained ZIP64 values.");
        return fields;
    }

    private string Name(byte[] raw, int flags, string? unicode)
    {
        string name;
        if ((flags & 2048) != 0 || raw.All(c => c < 128)) name = Decode(Utf8,raw);
        else if (unicode != null) name = unicode;
        else
        {
            Require(page is 437 or 852, "Explicit CP852 or CP437 required.", Problem.EncodingRequired);
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            name = Decode(Encoding.GetEncoding(page.GetValueOrDefault(), EncoderFallback.ExceptionFallback,
                DecoderFallback.ExceptionFallback), raw);
        }
        Require(unicode == null || name == unicode, "Conflicting Unicode name.");
        return name;
    }

    private static DateTime? Dos(uint stamp)
    {
        int date = (int)(stamp >> 16);
        try { return new DateTime(1980 + (date >> 9), (date >> 5) & 15, date & 31,
            (int)(stamp >> 11) & 31, (int)(stamp >> 5) & 63, (int)(stamp & 31)*2, DateTimeKind.Local).ToUniversalTime(); }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    private static void Supported(int flags, int method)
    {
        Require((flags & 0x2041) == 0 && method != 99, "Encrypted ZIP.", Problem.Encrypted);
        Require(method is 0 or 8 && (flags & ~(method == 8 ? 0x80e : 0x808)) == 0, "Flags or method.", Problem.Unsupported);
    }

    internal ImmutableArray<Member> Read()
    {
        var (start, end, count) = Directory();
        var index = ImmutableArray.CreateBuilder<Member>(count);
        var ranges = new List<(long Start,long End)>(count);
        var names = new Names();
        long cursor = start, total = 0;
        for (int id = 0; id < count; id++)
        {
            Require(cursor <= end-46, "Missing central entry.");
            var c = At(cursor,46);
            Require(U32(c,0) == 0x02014b50, "Central header.");
            int flags = U16(c,8), method = U16(c,10), n = U16(c,28), x = U16(c,30);
            Supported(flags,method);
            Require(U16(c,34) == 0, "Multipart.", Problem.Unsupported);
            int record = 46+n+x+U16(c,32);
            Require(cursor <= end-record && n > 0, "Central lengths.");
            var raw = At(cursor+46,n);
            var f = Extra(At(cursor+46+n,x),raw,U32(c,24),U32(c,20),U32(c,42));
            cursor += record;
            Budget(f.Size <= limits.Entry && f.Packed <= limits.Input && f.Packed <= limits.PackedEntry && f.Size <= limits.Total-total);
            total += f.Size;
            uint crc = U32(c,16);
            Require(f.Offset <= start-30 && (method != 0 || f.Size == f.Packed), "Local offset or stored size.");
            var h = At(f.Offset,30);
            Require(U32(h,0) == 0x04034b50, "Local header.");
            Supported(U16(h,6),U16(h,8));
            Require(U16(h,6) == flags && U16(h,8) == method && U16(h,26) == n, "Local flags, method or name length.");
            int extra = U16(h,28);
            Charge(30+n+extra);
            Require(f.Offset <= start-30-n-extra && raw.AsSpan().SequenceEqual(At(f.Offset+30,n)), "Local name.");
            var local = Extra(At(f.Offset+30+n,extra),raw,U32(h,22),U32(h,18),0);
            Require(local.Unicode == null || f.Unicode == null || local.Unicode == f.Unicode, "Unicode disagreement.");
            string name = Name(raw,flags,f.Unicode ?? local.Unicode);
            bool dir = name.EndsWith('/');
            uint attrs = U32(c,38), type = attrs >> 28;
            Require((attrs & 0x448) == 0 && (type == 0 || type == (dir ? 4u : 8u)) &&
                (dir || (attrs & 16) == 0), "Special entry.", Problem.Unsupported);
            Require(!dir || f.Size == 0, "Directory data.");
            if (dir) name = name[..^1];
            names.Add(name,dir);
            bool descriptor = (flags & 8) != 0;
            Require((local.Size == f.Size || descriptor && local.Size == 0) &&
                (local.Packed == f.Packed || descriptor && local.Packed == 0) &&
                (U32(h,14) == crc || descriptor && U32(h,14) == 0), "Local size or CRC.");
            long data = f.Offset + 30+n+extra;
            Require(f.Packed <= start-data, "Compressed range.");
            long next = data + f.Packed;
            if (descriptor)
            {
                bool wide = U32(c,20) == uint.MaxValue || U32(c,24) == uint.MaxValue ||
                    U32(h,18) == uint.MaxValue || U32(h,22) == uint.MaxValue;
                int skip = U32(At(next,4),0) == 0x08074b50 ? 4 : 0;
                int bytes = skip + (wide ? 20 : 12);
                Charge(bytes);
                Require(next <= start-bytes, "Descriptor bounds.");
                var d = At(next,bytes);
                Require(U32(d,skip) == crc && (wide
                    ? U64(d,skip+4) == f.Packed && U64(d,skip+12) == f.Size
                    : U32(d,skip+4) == f.Packed && U32(d,skip+8) == f.Size), "Descriptor.");
                next += bytes;
            }
            ranges.Add((f.Offset,next));
            index.Add(new(id,name,dir,f.Size,f.Packed,method,crc,
                f.Ntfs ?? local.Ntfs ?? f.Extended ?? local.Extended ?? Dos(U32(c,12)),data));
        }
        Require(cursor == end, "Extra directory records.");
        long expected = 0;
        foreach (var range in ranges.OrderBy(r => r.Start))
        {
            token.ThrowIfCancellationRequested();
            Require(range.Start == expected, "Prefix, gap or overlap.");
            expected = range.End;
        }
        Require(expected == start, "Trailing local data.");
        return index.MoveToImmutable();
    }
}
