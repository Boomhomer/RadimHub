using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Backup.V2;

internal static class V2ReaderTests
{
    private static readonly CancellationToken Token = CancellationToken.None;
    internal static readonly byte[] Payload = "{\"mode\":\"synthetic\"}"u8.ToArray();
    internal const string JsonName = "data/00000001", BinaryName = "data/00000002";
    internal static readonly Manifest Document = new(Manifest.FormatId, 2,
        Guid.Parse("df2a7753-88dc-4db4-b359-79e4c605f3e7"), "2026-12-11T00:00:00Z", "manual", "custom",
        [new("Synthetic", 1, JsonName, [new("empty", BinaryName)])],
        [new(JsonName, Payload.Length, Hash(Payload), "deflate"), new(BinaryName, 0, Hash([]), "store")],
        [new("Synthetic", "backup.partial")]);

    public static async Task Routing(string root)
    {
        var adapter = BackupAdapter.Create("Synthetic", 1, _ => ValueTask.FromResult(new JsonObjectFixture("synthetic")));
        var engine = new BackupEngine(new([adapter]));
        string v1 = Path.Combine(root, "legacy.rhbackup");
        await engine.ExportManualAsync(v1);
        var legacy = await engine.ReadInternalAsync(v1, "synthetic");
        Ensure(legacy.FormatVersion == 1 && legacy.SelectedPayload?.Payload.GetProperty("mode").GetString() == "synthetic");
        string v2 = Path.Combine(root, "archive.json");
        await File.WriteAllBytesAsync(v2, Fixture());
        var archive = await engine.ReadInternalAsync(v2, "SYNTHETIC");
        Ensure(archive.FormatVersion == 2 && archive.Components.Single().Status == BackupComponentStatus.Supported
            && archive.IsIncomplete && archive.Data.Count == 2 && archive.SelectedPayload?.Payload.GetProperty("mode").GetString() == "synthetic");
        try { engine.ValidateFile(v2); throw new Exception("Public V1 accepted the internal archive."); }
        catch (InvalidDataException) { }
        await ReadBadFileAsync("unknown", "unknown"u8.ToArray(), BackupReadIssue.UnknownFormat);
        await ReadBadFileAsync("v1future", """{"format":"radimhub-backup","formatVersion":8}"""u8.ToArray(), BackupReadIssue.Unsupported);
        await ReadBadFileAsync("v2future", Fixture(Document with { Version = 3 }), BackupReadIssue.Unsupported);
        await ReadBadFileAsync("corrupt", Fixture()[..^1], BackupReadIssue.Structure);

        using (var locked = new FileStream(v2, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            try { await engine.ReadInternalAsync(v2); throw new Exception("Locked source accepted."); }
            catch (IOException) { }
        }
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        try { await engine.ReadInternalAsync(v2, token: cancel.Token); throw new Exception("Expected cancellation."); }
        catch (OperationCanceledException) { }
        using var afterRead = new FileStream(v2, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        async Task ReadBadFileAsync(string name, byte[] bytes, BackupReadIssue issue)
        {
            string path = Path.Combine(root, name);
            await File.WriteAllBytesAsync(path, bytes);
            await Reject(() => engine.ReadInternalAsync(path), issue);
            using var afterReject = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
    }

    public static async Task Structure(string root)
    {
        byte[] valid = Fixture();
        var index = ZipPreflight.Read(new MemoryStream(valid), Budgets.Internal, Token);
        var exact = new Budgets(2, DirectoryLength(valid), (int)index.Members[Manifest.EntryName].Size, Payload.Length,
            index.Members.Values.Sum(entry => entry.Size), valid.Length);
        await Read(valid, exact);
        await Reject(() => Read(valid, exact with { ArchiveBytes = valid.Length - 1 }), BackupReadIssue.Limit);
        await Reject(() => Read(valid, exact with { DataEntries = 1 }), BackupReadIssue.Limit);
        await Reject(() => Read(valid, exact with { DirectoryBytes = exact.DirectoryBytes - 1 }), BackupReadIssue.Limit);
        await Reject(() => Read(valid, exact with { ManifestBytes = exact.ManifestBytes - 1 }), BackupReadIssue.Limit);
        await Reject(() => Read(valid, exact with { PayloadBytes = exact.PayloadBytes - 1 }), BackupReadIssue.Limit);
        await Reject(() => Read(valid, exact with { ExpandedBytes = exact.ExpandedBytes - 1 }), BackupReadIssue.Limit);
        await Reject(() => Read(Fixture(Document with { CreatedUtc = "2026-12-11T00:00:00" })), BackupReadIssue.Structure);
        await Reject(() => Read(Fixture(manifestBytes: [0xff])), BackupReadIssue.Structure);
        byte[] duplicate = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(Document, Manifest.Json).Insert(1, "\"version\":2,"));
        await Reject(() => Read(Fixture(manifestBytes: duplicate)), BackupReadIssue.Structure);
        await Reject(() => Read(Fixture(Document with { Entries = [Document.Entries[0]] })), BackupReadIssue.Structure);
        await Reject(() => Read(Fixture(Document with { Entries = [Document.Entries[0], Document.Entries[1] with { Sha256 = new('0', 64) }] })),
            BackupReadIssue.Integrity);
        await Reject(() => Read(Fixture(Document with { Entries = [Document.Entries[0] with { Size = Payload.Length + 1 }, Document.Entries[1]] })),
            BackupReadIssue.Structure);
        await Reject(() => Read(Fixture(firstName: "data/../test1")), BackupReadIssue.Structure);
        // SPB-R07-F01: logical IDs compare case-insensitively, so case-only pairs collide; ZIP member names stay strict.
        await Reject(() => Read(Fixture(Document with { Components = [Document.Components[0] with { Files = [] },
            new("SYNTHETIC", 1, BinaryName, [])] })), BackupReadIssue.Structure);
        await Reject(() => Read(Fixture(Document with { Components = [Document.Components[0] with { Files =
            [new("empty", BinaryName), new("EMPTY", BinaryName)] }] })), BackupReadIssue.Structure);
        await Reject(() => Read(Fixture(firstName: "DATA/00000001")), BackupReadIssue.Structure);

        // OBS-04: the Deflate wrapper has no synchronous decode path; both async overloads decode the same bytes.
        using (var input = new MemoryStream(valid, writable: false))
        {
            var member = index.Members[JsonName];
            Ensure(member.Method == 8);
            await using (var sync = member.Open(input))
            {
                try { _ = sync.Read(new byte[16], 0, 16); throw new Exception("Synchronous Deflate read accepted."); }
                catch (NotSupportedException) { }
            }
            await using (var array = member.Open(input))
            {
                var decoded = new MemoryStream();
                byte[] chunk = new byte[7];
                for (int read; (read = await array.ReadAsync(chunk, 0, chunk.Length, Token)) > 0;)
                    decoded.Write(chunk, 0, read);
                Ensure(decoded.ToArray().SequenceEqual(Payload));
            }
        }

        byte[] crc = valid.ToArray();
        Put32(crc, 14, 0);
        Put32(crc, DirectoryStart(crc) + 16, 0);
        await Reject(() => Read(crc), BackupReadIssue.Integrity);
        byte[] localCrc = valid.ToArray();
        localCrc[14] ^= 1;
        await Reject(() => Read(localCrc), BackupReadIssue.Structure);
        byte[] overlap = valid.ToArray();
        Put32(overlap, DirectoryStart(overlap) + 59 + 42, 0);
        await Reject(() => Read(overlap), BackupReadIssue.Structure);
        byte[] unsupported = valid.ToArray();
        Put16(unsupported, 8, 9);
        Put16(unsupported, DirectoryStart(unsupported) + 10, 9);
        await Reject(() => Read(unsupported), BackupReadIssue.Unsupported);
        byte[] zip64 = WithZip64Footer(valid, DirectoryStart(valid));
        Ensure((await Read(zip64)).UsesZip64);
        await Reject(() => Read(WithZip64Footer(valid, long.MaxValue)), BackupReadIssue.Structure);
        await Reject(() => Read(WithZip64Footer(valid, long.MinValue)), BackupReadIssue.Structure);
        await Reject(() => Read(ChangeDeflateSize(valid, -1)), BackupReadIssue.Integrity);
        await Reject(() => Read(ChangeDeflateSize(valid, 1)), BackupReadIssue.Integrity);

        var shorter = Document with { Entries = [Document.Entries[0] with { Size = 2 }, Document.Entries[1]] };
        byte[] forged = Fixture(shorter);
        Put32(forged, 22, 2);
        Put32(forged, DirectoryStart(forged) + 24, 2);
        await Reject(() => Read(forged), BackupReadIssue.Integrity);
        using (var cancellation = new CancellationTokenSource())
        {
            try
            {
                await new V2Reader(new([])).VerifyAsync(new MemoryStream(valid), "Synthetic", cancellation.Token,
                    _ => cancellation.Cancel());
                throw new Exception("Verification returned a partly verified result after cancellation.");
            }
            catch (OperationCanceledException) { }
        }

        var accepted = 0;
        var rejected = 0;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        foreach (int seed in new[] { 20261211, 19227, 504032 })
        {
            var random = new Random(seed);
            for (int iteration = 0; iteration < 256; iteration++)
            {
                timeout.Token.ThrowIfCancellationRequested();
                byte[] candidate = valid.ToArray();
                for (int i = 0, n = random.Next(1, 4); i < n; i++)
                    candidate[random.Next(candidate.Length)] ^= (byte)(1 << random.Next(8));
                try
                {
                    var value = await Read(candidate, token: timeout.Token);
                    Ensure(value.BackupId == Document.BackupId && value.Data.SequenceEqual(Document.Entries)
                        && value.Warnings.SequenceEqual(Document.Warnings) &&
                        value.SelectedPayload?.Payload.GetProperty("mode").GetString() == "synthetic");
                    accepted++;
                }
                catch (BackupReadException) { rejected++; }
                catch (Exception error)
                {
                    throw new Exception($"seed={seed} iteration={iteration} fixture={Convert.ToHexString(candidate)}", error);
                }
            }
        }
        Console.WriteLine($"V2 mutations accepted={accepted} rejected={rejected}");
    }

    public static async Task Writer(string root)
    {
        using var output = new MemoryStream();
        await WriteAsync(output, Token);
        var archive = await new BackupContentReader(new([])).ReadStableAsync(output, "Synthetic", Token);
        Ensure(archive.Data is [{ Compression: "deflate" }, { Size: 0, Compression: "store" }, { Size: 3, Compression: "store" }]);
        using var cancelled = new CancellationTokenSource();
        using var incomplete = new MemoryStream();
        try { await WriteAsync(incomplete, cancelled.Token, _ => cancelled.Cancel()); }
        catch (OperationCanceledException) { return; }
        throw new Exception("Writer did not honor cancellation.");

        static Task<Manifest> WriteAsync(Stream output, CancellationToken token, Action<long>? progress = null) =>
            V2Writer.WriteAsync(output, Guid.NewGuid(), DateTimeOffset.UtcNow, [_ => ValueTask.FromResult(new V2Capture(
                "Synthetic", 1, new(Payload.Length, () => new MemoryStream(Payload), true),
                [new("empty", new(0, () => new MemoryStream(), true)),
                    new("opaque", new(3, () => new MemoryStream(new byte[] { 1, 2, 3 }), false))], []))],
                token, progress);
    }

    internal static byte[] Fixture(Manifest? manifest = null, byte[]? manifestBytes = null, string firstName = JsonName)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(firstName, Payload, CompressionLevel.Fastest);
            Add(BinaryName, [], CompressionLevel.NoCompression);
            Add(Manifest.EntryName, manifestBytes ?? JsonSerializer.SerializeToUtf8Bytes(manifest ?? Document, Manifest.Json),
                CompressionLevel.NoCompression);

            void Add(string name, byte[] bytes, CompressionLevel level)
            {
                var member = zip.CreateEntry(name, level);
                member.LastWriteTime = new DateTimeOffset(2026, 12, 11, 0, 0, 0, TimeSpan.Zero);
                using var content = member.Open();
                content.Write(bytes);
            }
        }
        return output.ToArray();
    }

    internal static Task<VerifiedBackup> Read(byte[] archive, Budgets? budgets = null, CancellationToken token = default) =>
        new V2Reader(new([])).VerifyAsync(new MemoryStream(archive, writable: false), "Synthetic", token, budgets: budgets);

    private static byte[] WithZip64Footer(byte[] classic, long offset)
    {
        int end = classic.Length - 22;
        byte[] bytes = [.. classic[..end], .. new byte[76], .. classic[end..]];
        Put32(bytes, end, 0x06064b50);
        Put64(bytes, end + 4, 44);
        Put16(bytes, end + 12, 45);
        Put16(bytes, end + 14, 45);
        Put64(bytes, end + 24, 3);
        Put64(bytes, end + 32, 3);
        Put64(bytes, end + 40, DirectoryLength(classic));
        Put64(bytes, end + 48, offset);
        Put32(bytes, end + 56, 0x07064b50);
        Put64(bytes, end + 64, end);
        Put32(bytes, end + 72, 1);
        Put32(bytes, bytes.Length - 6, uint.MaxValue);
        return bytes;
    }

    private static byte[] ChangeDeflateSize(byte[] original, int delta)
    {
        int compressed = BinaryPrimitives.ReadInt32LittleEndian(original.AsSpan(18));
        int end = 43 + compressed;
        byte[] bytes = delta == -1 ? [.. original[..(end - 1)], .. original[end..]] : [.. original[..end], 127, .. original[end..]];
        int directory = DirectoryStart(original) + delta;
        Put32(bytes, 18, (uint)(compressed + delta));
        Put32(bytes, directory + 20, (uint)(compressed + delta));
        for (int record = 59; record <= 118; record += 59)
        {
            int offset = BinaryPrimitives.ReadInt32LittleEndian(original.AsSpan(DirectoryStart(original) + record + 42));
            Put32(bytes, directory + record + 42, (uint)(offset + delta));
        }
        Put32(bytes, bytes.Length - 6, (uint)directory);
        return bytes;
    }

    internal static async Task Reject(Func<Task> action, BackupReadIssue issue)
    {
        try { await action(); }
        catch (BackupReadException error) when (error.Issue == issue) { return; }
        throw new Exception($"Expected {issue}.");
    }

    internal static void Ensure(bool condition)
    {
        if (!condition)
            throw new Exception("V2 assertion failed.");
    }

    internal static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static int DirectoryStart(byte[] bytes) => BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(bytes.Length - 6));
    private static int DirectoryLength(byte[] bytes) => BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(bytes.Length - 10));
    private static void Put16(byte[] bytes, int position, ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(position), value);
    private static void Put32(byte[] bytes, int position, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(position), value);
    private static void Put64(byte[] bytes, int position, long value) => BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(position), value);
    private sealed record JsonObjectFixture(string Mode);
}
