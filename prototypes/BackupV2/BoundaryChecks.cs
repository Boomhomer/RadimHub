using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using static BackupV2.Container;

namespace BackupV2;

internal static class BoundaryChecks
{
    private static readonly byte[] JsonPayload = "{}"u8.ToArray();
    private const int IterationsPerSeed = 256;
    private static readonly int[] Seeds = [20261211, 19227, 504032];

    public static async Task RunAsync()
    {
        byte[] fixture = await MakeArchiveAsync(false);
        var index = ZipPreflight.Read(new MemoryStream(fixture), Budgets.Qualification, CancellationToken.None);
        var loaded = await ReadAsync(fixture, Budgets.Qualification, CancellationToken.None);
        var exact = new Budgets(loaded.Entries.Length, DirectoryLength(fixture), (int)index.Members[Manifest.EntryName].Size,
            JsonPayload.Length, index.Members.Values.Sum(entry => entry.Size), fixture.LongLength);
        await ReadAsync(fixture, exact, CancellationToken.None);
        var below = new (string Label, Budgets Limits)[]
        {
            ("archive bytes", exact with { ArchiveBytes = exact.ArchiveBytes - 1 }),
            ("entry count", exact with { DataEntries = exact.DataEntries - 1 }),
            ("central bytes", exact with { DirectoryBytes = exact.DirectoryBytes - 1 }),
            ("manifest bytes", exact with { ManifestBytes = exact.ManifestBytes - 1 }),
            ("JSON bytes", exact with { PayloadBytes = exact.PayloadBytes - 1 }),
            ("expanded bytes", exact with { ExpandedBytes = exact.ExpandedBytes - 1 })
        };
        foreach (var (label, limits) in below)
            await RejectAsync(label, fixture, limits);

        await RejectAsync("duplicate and overlapping local range", Changed(fixture, (bytes, directory) =>
            Put32(bytes, directory + 59 + 42, 0)));
        await RejectAsync("gap before local range", Changed(fixture, (bytes, directory) => Put32(bytes, directory + 42, 1)));
        await RejectAsync("unrepresented central member", Changed(fixture, (bytes, _) =>
        {
            Put16(bytes, bytes.Length - 14, 2);
            Put16(bytes, bytes.Length - 12, 2);
        }));
        await RejectAsync("encrypted flag", Changed(fixture, (bytes, directory) => Put16(bytes, directory + 8, 1)));
        await RejectAsync("duplicate manifest", Changed(fixture, (bytes, directory) =>
            "manifest.json"u8.CopyTo(bytes.AsSpan(directory + 59 + 46))));
        await RejectAsync("negative ZIP64 location", Zip64Footer(fixture, long.MinValue));
        await RejectAsync("ZIP64 location exceeds Int64 range of the file", Zip64Footer(fixture, long.MaxValue));
        byte[] zip64 = Zip64Footer(fixture, DirectoryStart(fixture));
        await ReadAsync(zip64, Budgets.Qualification, CancellationToken.None);
        zip64[^10] ^= 1;
        await RejectAsync("disagreeing ZIP64 footer", zip64);

        await RejectAsync("logical IDs compare without case", await MakeArchiveAsync(false, duplicateLogicalId: true));
        await MutateAsync(fixture, await MakeArchiveAsync(true));
    }

    private static async Task MutateAsync(byte[] stored, byte[] deflated)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        long baseline = process.PeakWorkingSet64;
        var stopwatch = Stopwatch.StartNew();
        byte[][] sources = [stored, deflated];
        string[] manifests = new string[sources.Length];
        for (int i = 0; i < sources.Length; i++)
            manifests[i] = JsonSerializer.Serialize(await ReadAsync(sources[i], Budgets.Qualification, limit.Token), Manifest.Json);
        int accepted = 0, rejected = 0;
        foreach (int seed in Seeds)
        {
            var random = new Random(seed);
            for (int iteration = 0; iteration < IterationsPerSeed; iteration++)
            {
                limit.Token.ThrowIfCancellationRequested();
                int source = iteration % sources.Length;
                byte[] bytes = sources[source].ToArray();
                Require(bytes.Length <= 8192, "Mutation corpus exceeds its fixed input limit.");
                int flips = random.Next(1, 4);
                for (int i = 0; i < flips; i++)
                    bytes[random.Next(bytes.Length)] ^= (byte)(1 << random.Next(8));
                try
                {
                    var manifest = await ReadAsync(bytes, Budgets.Qualification, limit.Token);
                    if (JsonSerializer.Serialize(manifest, Manifest.Json) != manifests[source])
                        throw new InvalidOperationException("Accepted mutation changed the verified manifest.");
                    accepted++;
                }
                catch (InvalidDataException)
                {
                    rejected++;
                }
                catch (Exception error)
                {
                    throw new InvalidOperationException(
                        $"Mutation seed={seed}, iteration={iteration}, variant={source}, mutated ZIP={Convert.ToHexString(bytes)}", error);
                }
            }
        }
        process.Refresh();
        long peakDelta = process.PeakWorkingSet64 - baseline;
        Require(peakDelta <= 64L * 1024 * 1024, "Mutation test RSS bound exceeded.");
        Console.WriteLine(FormattableString.Invariant(
            $"PASS boundaries and mutations seeds={string.Join(',', Seeds)} accepted={accepted} rejected={rejected} unexpected=0 seconds={stopwatch.Elapsed.TotalSeconds:F3} extraPeakBytes={peakDelta}"));
    }

    private static async Task<byte[]> MakeArchiveAsync(bool compress, bool duplicateLogicalId = false)
    {
        using var output = new MemoryStream();
        byte[] blob = Encoding.UTF8.GetBytes(new string('t', 512));
        const string payloadName = "data/00000001", blobName = "data/00000002", duplicateName = "data/00000003";
        var timestamp = new DateTimeOffset(2026, 12, 11, 0, 0, 0, TimeSpan.Zero);
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entries = new List<Entry>();
            var files = new List<FileReference> { new("asset", blobName) };
            await AddAsync(payloadName, JsonPayload, false);
            await AddAsync(blobName, blob, compress);
            if (duplicateLogicalId)
            {
                files.Add(new("Asset", duplicateName));
                await AddAsync(duplicateName, blob, compress);
            }
            var manifest = new Manifest(Manifest.FormatId, 2, Guid.Parse("511fedf1-08d0-468c-a271-3910ee173469"), timestamp,
                "manual", "custom", [new("Example", 1, payloadName, files.ToArray())], entries.ToArray(), []);
            await AddAsync(Manifest.EntryName, JsonSerializer.SerializeToUtf8Bytes(manifest, Manifest.Json), false);

            async Task AddAsync(string name, byte[] bytes, bool deflate)
            {
                var member = zip.CreateEntry(name, deflate ? CompressionLevel.Fastest : CompressionLevel.NoCompression);
                member.LastWriteTime = timestamp;
                await using var target = member.Open();
                await target.WriteAsync(bytes);
                entries.Add(new(name, bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes)), deflate ? "deflate" : "store"));
            }
        }
        return output.ToArray();
    }

    private static Task<Manifest> ReadAsync(byte[] bytes, Budgets budgets, CancellationToken token) =>
        VerifyAsync(new MemoryStream(bytes, writable: false), budgets, null, token);

    private static async Task RejectAsync(string label, byte[] bytes, Budgets? budgets = null)
    {
        try { await ReadAsync(bytes, budgets ?? Budgets.Qualification, CancellationToken.None); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException($"Expected boundary rejection: {label}");
    }

    private static byte[] Changed(byte[] fixture, Action<byte[], int> change)
    {
        byte[] bytes = fixture.ToArray();
        change(bytes, DirectoryStart(bytes));
        return bytes;
    }

    // Install a tiny valid ZIP64 footer around an ordinary fixture, then vary footer values in memory.
    private static byte[] Zip64Footer(byte[] classic, long offset)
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

    private static int DirectoryStart(byte[] bytes) => BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(bytes.Length - 6));
    private static int DirectoryLength(byte[] bytes) => BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(bytes.Length - 10));
    private static void Put16(byte[] bytes, int position, ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(position), value);
    private static void Put32(byte[] bytes, int position, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(position), value);
    private static void Put64(byte[] bytes, int position, long value) => BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(position), value);
}
