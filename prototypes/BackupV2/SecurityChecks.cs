using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace BackupV2;

internal static class SecurityChecks
{
    private const string DataName = "data/00000001";
    private static readonly byte[] Payload = "{}"u8.ToArray();
    private static readonly Manifest Valid = new(Manifest.FormatId, 2, Guid.Parse("f927f98f-b411-4e00-8293-b45e5f048275"),
        new(2026, 12, 11, 0, 0, 0, TimeSpan.Zero), "manual", "custom", [new("Example", 1, DataName, [])],
        [new(DataName, Payload.Length, Hash(Payload), "store")], []);

    public static async Task RunAsync(string root)
    {
        await RejectAsync("missing manifest", Fixture(includeManifest: false), "Missing manifest");
        await RejectAsync("invalid manifest", Fixture(manifestJson: "{"u8.ToArray()), "Invalid manifest JSON");
        await RejectAsync("invalid UTF-8", Fixture(manifestJson: [0xff]), "Invalid manifest JSON");
        await RejectAsync("duplicate JSON field", Fixture(manifestJson: Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(Valid, Manifest.Json).Insert(1, "\"version\":2,"))), "Invalid manifest JSON");
        await RejectAsync("unsupported version", Fixture(Valid with { Version = 3 }), "Unsupported manifest");
        await RejectAsync("duplicate physical name", Fixture(extraName: DataName), "Duplicate entry");
        await RejectAsync("case collision", Fixture(extraName: "DATA/00000001"), "Invalid physical entry name");
        foreach (string name in new[] { "../escape.bin", "C:/escape.bin", "/absolute.bin", "dir\\child.bin",
            "CON", "data/00000001.", "data/file:ads", "data/00000000" })
            await RejectAsync("unsafe name " + name, Fixture(extraName: name), "");
        await RejectAsync("link attributes", Fixture(attributes: unchecked((int)0xa0000000)), "Non-file attributes");
        await RejectAsync("missing data", Fixture(includePayload: false), "Missing or undeclared entry");
        await RejectAsync("undeclared data", Fixture(extraName: "data/00000002"), "Missing or undeclared entry");
        await RejectAsync("orphaned declaration", Fixture(Valid with { Components = [new("Example", 1, "data/00000002", [])] }),
            "Missing or oversized payload reference");
        await RejectAsync("duplicate component", Fixture(Valid with { Components = [Valid.Components[0],
            Valid.Components[0] with { Id = "example" }] }), "Invalid or duplicate component");
        await RejectAsync("size mismatch", Fixture(WithEntry(Valid.Entries[0] with { Size = 3 })), "Invalid size or compression");
        await RejectAsync("hash mismatch", Fixture(WithEntry(Valid.Entries[0] with { Sha256 = new('0', 64) })), "SHA-256 mismatch");
        await RejectAsync("truncated archive", Fixture()[..^1], "ZIP end record");
        var dataCorrupt = Fixture();
        dataCorrupt[30 + DataName.Length] ^= 1;
        await RejectAsync("corrupt data", dataCorrupt, "SHA-256 mismatch");
        var metadataCorrupt = Fixture();
        metadataCorrupt[30 + DataName.Length + Payload.Length + 30 + Manifest.EntryName.Length] ^= 1;
        await RejectAsync("corrupt manifest", metadataCorrupt, "Manifest CRC");
        var crc = Fixture();
        ChangeHeaders(crc, 14, 16, 0);
        await RejectAsync("wrong CRC with valid SHA-256", crc, "Data CRC mismatch.");
        var crcHeaders = Fixture();
        crcHeaders[14] ^= 1;
        await RejectAsync("mismatched CRC metadata", crcHeaders, "Local size or CRC mismatch.");
        var method = Fixture();
        ChangeHeaders(method, 8, 10, 9);
        await RejectAsync("unsupported method (Deflate64)", method, "Flags or compression method");
        var conflict = Fixture();
        conflict[30 + DataName.Length - 1] = (byte)'2';
        await RejectAsync("local/central name disagreement", conflict, "Local name mismatch");
        await RejectAsync("entry budget", Fixture(), "Entry count budget", Budgets.Qualification with { DataEntries = 0 });
        await RejectAsync("central metadata budget", Fixture(), "Central directory size or budget",
            Budgets.Qualification with { DirectoryBytes = 32 });
        await RejectAsync("manifest byte budget", Fixture(), "Manifest compression or byte budget",
            Budgets.Qualification with { ManifestBytes = 8 });
        await RejectAsync("total expanded byte budget", Fixture(), "Expanded byte budget",
            Budgets.Qualification with { ExpandedBytes = ManifestBytes(Valid).LongLength + Payload.Length - 1 });

        byte[] deflated = Encoding.UTF8.GetBytes("{\"value\":\"" + new string('a', 8192) + "\"}");
        var excess = Fixture(WithEntry(new(DataName, 2, Hash(Payload), "deflate")),
            payload: deflated, compression: CompressionLevel.Fastest);
        ChangeHeaders(excess, 22, 24, 2);
        await RejectAsync("actual inflated bytes exceed declaration", excess, "More bytes than declared.");

        VerifyStage(root);
    }

    private static void VerifyStage(string root)
    {
        string path;
        using (var stage = new OwnedStage(root))
        {
            path = stage.DirectoryPath;
            using (var file = stage.Create("Owned.bin"))
                file.WriteByte(42);
            bool collisionRejected = false;
            try
            {
                using var collision = stage.Create("owned.bin");
            }
            catch (IOException)
            {
                collisionRejected = true;
            }
            Container.Require(collisionRejected && File.ReadAllBytes(Path.Combine(path, "Owned.bin")).SequenceEqual(new byte[] { 42 }),
                "Staging did not protect the owned file.");

            using var adjacent = new OwnedStage(root);
            string link = Path.Combine(path, "link");
            Directory.CreateSymbolicLink(link, adjacent.DirectoryPath);
            try
            {
                bool rejected = false;
                try
                {
                    using var forbidden = new OwnedStage(link);
                }
                catch (IOException error) when (error.Message.Contains("Reparse point", StringComparison.Ordinal))
                {
                    rejected = true;
                }
                Container.Require(rejected && !Directory.EnumerateFileSystemEntries(adjacent.DirectoryPath).Any(),
                    "Reparse workspace was not blocked.");
            }
            finally
            {
                // Remove the test link itself without recursion.
                Directory.Delete(link);
            }
        }
        Container.Require(!Directory.Exists(path), "Owned stage was not cleaned.");
        Console.WriteLine("PASS owned staging, case collision and reparse ancestor");
    }

    private static Manifest WithEntry(Entry entry) => Valid with { Entries = [entry] };
    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static byte[] ManifestBytes(Manifest manifest) => JsonSerializer.SerializeToUtf8Bytes(manifest, Manifest.Json);

    private static byte[] Fixture(Manifest? manifest = null, byte[]? manifestJson = null, bool includeManifest = true,
        bool includePayload = true, string? extraName = null, int attributes = 0, byte[]? payload = null,
        CompressionLevel compression = CompressionLevel.NoCompression)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            if (includePayload)
                Add(DataName, payload ?? Payload, compression, attributes);
            if (extraName is not null)
                Add(extraName, [], CompressionLevel.NoCompression, 0);
            if (includeManifest)
                Add(Manifest.EntryName, manifestJson ?? ManifestBytes(manifest ?? Valid), CompressionLevel.NoCompression, 0);

            void Add(string name, byte[] bytes, CompressionLevel level, int flags)
            {
                var entry = zip.CreateEntry(name, level);
                entry.ExternalAttributes = flags;
                using var data = entry.Open();
                data.Write(bytes);
            }
        }
        return output.ToArray();
    }

    // Fixtures mutate only the first member of our own small, in-memory ZIP.
    private static void ChangeHeaders(byte[] bytes, int localField, int centralField, uint value)
    {
        int directory = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(bytes.Length - 6));
        if (localField == 8)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(localField), checked((ushort)value));
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(directory + centralField), checked((ushort)value));
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(localField), value);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(directory + centralField), value);
        }
    }

    private static async Task RejectAsync(string scenario, byte[] bytes, string message, Budgets? budgets = null)
    {
        await using var archive = new MemoryStream(bytes, writable: false);
        try
        {
            await Container.VerifyAsync(archive, budgets ?? Budgets.Qualification, null, CancellationToken.None);
        }
        catch (InvalidDataException error) when (error.Message.Contains(message, StringComparison.Ordinal))
        {
            Console.WriteLine($"PASS reject {scenario}");
            return;
        }
        throw new InvalidOperationException($"Expected to reject {scenario}.");
    }
}
