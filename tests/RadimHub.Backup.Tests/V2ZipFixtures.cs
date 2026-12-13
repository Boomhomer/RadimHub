using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using static V2ReaderTests;

// GAP-05: small hand-built ZIP64 records and exact Deflate framing. The large qualification remains the
// only end-to-end proof of the writer's real ZIP64 output; these fixtures pin each accepted record form.
internal static class V2ZipFixtures
{
    internal enum Layout { Classic, Zip64Sizes, Zip64Offset, Descriptor, ClassicDescriptor }

    private sealed record Part(string Name, byte[] Data, bool Deflate, Layout Layout)
    {
        public long Size { get; init; } = Data.Length;
    }

    private sealed class Built
    {
        public required byte[] Bytes;
        public readonly Dictionary<string, (int Local, int Data, int Descriptor, int Central, int CentralExtra)> At = [];
    }

    public static async Task Run(string root)
    {
        // Positive controls: every accepted record form for each member, including the manifest.
        foreach (var payload in Enum.GetValues<Layout>().Where(l => l != Layout.ClassicDescriptor))
            foreach (var binary in Enum.GetValues<Layout>().Where(l => l != Layout.ClassicDescriptor))
                foreach (var manifest in new[] { Layout.Classic, Layout.Zip64Sizes, Layout.Zip64Offset })
                {
                    var result = await Read(Build(payload, binary, manifest).Bytes);
                    Ensure(result.SelectedPayload?.Payload.GetProperty("mode").GetString() == "synthetic"
                        && result.Data.SequenceEqual(Document.Entries));
                }

        const string extraField = "Unsupported or malformed ZIP64 extra field.", local = "Local size or CRC mismatch.",
            descriptor = "Data descriptor mismatch.", unsupported = "Unsupported data descriptor.";
        // ZIP64 extra fields: wrong header, wrong length and negative values.
        await Mutated(Layout.Zip64Sizes, (b, at) => Put16(b, at.CentralExtra, 2), BackupReadIssue.Structure, extraField);
        await Mutated(Layout.Zip64Sizes, (b, at) => Put16(b, at.CentralExtra + 2, 24), BackupReadIssue.Structure, extraField);
        await Mutated(Layout.Zip64Sizes, (b, at) => Put64(b, at.CentralExtra + 4, -1), BackupReadIssue.Structure, "Negative ZIP64 field.");
        await Mutated(Layout.Zip64Offset, (b, at) => Put64(b, at.CentralExtra + 4, 1), BackupReadIssue.Structure, "Local entry gap or overlap.");
        // Local and central ZIP64 sizes must agree exactly.
        await Mutated(Layout.Zip64Sizes, (b, at) => Put64(b, at.Local + 30 + 13 + 4, Payload.Length + 1L), BackupReadIssue.Structure, local);
        await Mutated(Layout.Zip64Sizes, (b, at) => Put64(b, at.Local + 30 + 13 + 12, at.Descriptor - at.Data + 1L), BackupReadIssue.Structure, local);

        // Unsigned ZIP64 descriptor: CRC, compressed and decoded sizes must match the central record.
        await Mutated(Layout.Descriptor, (b, at) => b[at.Descriptor] ^= 1, BackupReadIssue.Structure, descriptor);
        await Mutated(Layout.Descriptor, (b, at) => Put64(b, at.Descriptor + 4, at.Descriptor - at.Data + 1L), BackupReadIssue.Structure, descriptor);
        await Mutated(Layout.Descriptor, (b, at) => Put64(b, at.Descriptor + 12, Payload.Length - 1L), BackupReadIssue.Structure, descriptor);
        // A descriptor needs ZIP64 sizes and a header without values.
        await Expect(Build(Layout.ClassicDescriptor, Layout.Classic, Layout.Classic), BackupReadIssue.Structure, unsupported);
        await Mutated(Layout.Descriptor, (b, at) => b[at.Local + 14] = 1, BackupReadIssue.Structure, unsupported);

        // Exact Deflate framing with every record consistent: declared length one byte longer or shorter than the stream.
        await Expect(Build(Layout.Classic, Layout.Classic, Layout.Classic, declared: Payload.Length + 1),
            BackupReadIssue.Integrity, "Fewer bytes than declared.");
        await Expect(Build(Layout.Descriptor, Layout.Classic, Layout.Classic, declared: Payload.Length + 1),
            BackupReadIssue.Integrity, "Fewer bytes than declared.");
        await Expect(Build(Layout.Classic, Layout.Classic, Layout.Classic, declared: Payload.Length - 1),
            BackupReadIssue.Integrity, "More bytes than declared.");
        // Data CRC consistent in every record, but wrong.
        await Mutated(Layout.Descriptor, (b, at) =>
        {
            b[at.Descriptor] ^= 1;
            b[at.Central + 16] ^= 1;
        }, BackupReadIssue.Integrity, "Data CRC mismatch.");
        // A second complete Deflate stream inside the declared compressed range.
        await Expect(Build(Layout.Classic, Layout.Classic, Layout.Classic, appendStream: true),
            BackupReadIssue.Integrity, "Unexpected bytes after the Deflate stream.");
        Console.WriteLine("V2 ZIP64 and Deflate framing fixtures: 48 accepted forms, 16 rejected mutations");

        async Task Mutated(Layout payload, Action<byte[], (int Local, int Data, int Descriptor, int Central, int CentralExtra)> change,
            BackupReadIssue issue, string reason)
        {
            var built = Build(payload, Layout.Classic, Layout.Classic);
            change(built.Bytes, built.At[JsonName]);
            await Expect(built, issue, reason);
        }

        static async Task Expect(Built built, BackupReadIssue issue, string reason)
        {
            try { await Read(built.Bytes); }
            catch (BackupReadException error) when (error.Issue == issue && error.Message == reason) { return; }
            catch (BackupReadException error) { throw new Exception($"Expected {issue} '{reason}', got {error.Issue} '{error.Message}'."); }
            throw new Exception($"Expected {issue} '{reason}', archive accepted.");
        }
    }

    private static Built Build(Layout payload, Layout binary, Layout manifest, long? declared = null, bool appendStream = false)
    {
        var document = declared is { } size ? Document with { Entries = [Document.Entries[0] with { Size = size }, Document.Entries[1]] } : Document;
        Part[] parts =
        [
            new(JsonName, Payload, true, payload) { Size = declared ?? Payload.Length },
            new(BinaryName, [], false, binary),
            new(Manifest.EntryName, JsonSerializer.SerializeToUtf8Bytes(document, Manifest.Json), false, manifest)
        ];
        var output = new MemoryStream();
        var records = new List<(Part Part, byte[] Stored, uint Crc, int Local, int Extra)>();
        var built = new Built { Bytes = [] };
        foreach (var part in parts)
        {
            byte[] stored = part.Deflate ? Compress(part.Data, appendStream) : part.Data;
            uint crc = Crc(part.Data);
            int local = (int)output.Position;
            bool descriptor = part.Layout is Layout.Descriptor or Layout.ClassicDescriptor;
            bool localZip64 = part.Layout == Layout.Zip64Sizes;
            var header = new byte[30];
            Put32(header, 0, 0x04034b50);
            Put16(header, 4, 45);
            Put16(header, 6, (ushort)(descriptor ? 8 : 0));
            Put16(header, 8, (ushort)(part.Deflate ? 8 : 0));
            Put32(header, 14, descriptor ? 0 : crc);
            Put32(header, 18, descriptor ? 0 : localZip64 ? uint.MaxValue : (uint)stored.Length);
            Put32(header, 22, descriptor ? 0 : localZip64 ? uint.MaxValue : (uint)part.Size);
            Put16(header, 26, 13);
            Put16(header, 28, (ushort)(localZip64 ? 20 : 0));
            output.Write(header);
            output.Write(System.Text.Encoding.ASCII.GetBytes(part.Name));
            if (localZip64)
                output.Write(Extra(part.Size, stored.Length));
            int data = (int)output.Position;
            output.Write(stored);
            int descriptorAt = (int)output.Position;
            if (descriptor)
            {
                var tail = new byte[20];
                Put32(tail, 0, crc);
                Put64(tail, 4, stored.Length);
                Put64(tail, 12, part.Size);
                output.Write(tail);
            }
            records.Add((part, stored, crc, local, 0));
            built.At[part.Name] = (local, data, descriptorAt, 0, 0);
        }

        int directory = (int)output.Position;
        foreach (var (part, stored, crc, local, _) in records)
        {
            bool sizes = part.Layout is Layout.Zip64Sizes or Layout.Descriptor;
            bool offset = part.Layout == Layout.Zip64Offset;
            byte[] extra = sizes ? Extra(part.Size, stored.Length) : offset ? Extra(local) : [];
            var central = new byte[46];
            Put32(central, 0, 0x02014b50);
            Put16(central, 4, 45);
            Put16(central, 6, 45);
            Put16(central, 8, (ushort)(part.Layout is Layout.Descriptor or Layout.ClassicDescriptor ? 8 : 0));
            Put16(central, 10, (ushort)(part.Deflate ? 8 : 0));
            Put32(central, 16, crc);
            Put32(central, 20, sizes ? uint.MaxValue : (uint)stored.Length);
            Put32(central, 24, sizes ? uint.MaxValue : (uint)part.Size);
            Put16(central, 28, 13);
            Put16(central, 30, (ushort)extra.Length);
            Put32(central, 42, offset ? uint.MaxValue : (uint)local);
            int at = (int)output.Position;
            output.Write(central);
            output.Write(System.Text.Encoding.ASCII.GetBytes(part.Name));
            output.Write(extra);
            var previous = built.At[part.Name];
            built.At[part.Name] = (previous.Local, previous.Data, previous.Descriptor, at, at + 46 + 13);
        }

        int end = (int)output.Position;
        var footer = new byte[22];
        Put32(footer, 0, 0x06054b50);
        Put16(footer, 8, (ushort)parts.Length);
        Put16(footer, 10, (ushort)parts.Length);
        Put32(footer, 12, (uint)(end - directory));
        Put32(footer, 16, (uint)directory);
        output.Write(footer);
        built.Bytes = output.ToArray();
        return built;
    }

    private static byte[] Extra(params long[] values)
    {
        var extra = new byte[4 + 8 * values.Length];
        Put16(extra, 0, 1);
        Put16(extra, 2, (ushort)(8 * values.Length));
        for (int i = 0; i < values.Length; i++)
            Put64(extra, 4 + 8 * i, values[i]);
        return extra;
    }

    private static byte[] Compress(byte[] data, bool twice)
    {
        var output = new MemoryStream();
        for (int i = 0; i < (twice ? 2 : 1); i++)
            using (var deflate = new DeflateStream(output, CompressionLevel.Optimal, leaveOpen: true))
                deflate.Write(i == 0 ? data : "{}"u8.ToArray());
        return output.ToArray();
    }

    private static uint Crc(byte[] data)
    {
        uint crc = uint.MaxValue;
        foreach (byte value in data)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
                crc = (crc >> 1) ^ (0xEDB88320u & (uint)-(int)(crc & 1));
        }
        return ~crc;
    }

    private static void Put16(byte[] bytes, int position, ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(position), value);
    private static void Put32(byte[] bytes, int position, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(position), value);
    private static void Put64(byte[] bytes, int position, long value) => BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(position), value);
}
