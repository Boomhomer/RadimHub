using System.IO.Compression;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using static V2ReaderTests;

internal static class BinaryCaptureTests
{
    private static readonly CancellationToken Token = CancellationToken.None;

    public static Task RunAsync(string root)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException();
        return RunWindowsAsync(root);
    }

    [SupportedOSPlatform("windows")]
    private static async Task RunWindowsAsync(string work)
    {
        work = Path.GetFullPath(work);
        string source = Path.Combine(work, "source"), target = Path.Combine(work, "target");
        V2PublicationTests.CreatePrivate(source);
        V2PublicationTests.CreatePrivate(target);
        string first = Path.Combine(source, "binary.dat"), text = Path.Combine(source, "text.dat"), empty = Path.Combine(source, "empty.dat");
        byte[] binaryBytes = new byte[8 * 1024 * 1024];
        new Random(12).NextBytes(binaryBytes);
        byte[] textBytes = Enumerable.Repeat((byte)'c', 32_000).ToArray();
        File.WriteAllBytes(first, binaryBytes);
        File.WriteAllBytes(text, textBytes);
        File.WriteAllBytes(empty, []);
        string sentinel = Path.Combine(target, "sentinel.bin");
        File.WriteAllBytes(sentinel, [42]);
        var files = new[] { Describe(first, "document"), Describe(text, "description", true), Describe(empty, "zero") };
        var current = true;
        int leases = 0, closed = 0;
        var adapter = BackupAdapter.Create("Fixture", 1, _ => ValueTask.FromResult(new Fixture("v1", [])))
            .WithFiles(_ =>
            {
                leases++;
                return ValueTask.FromResult(BinaryBackupSnapshot.Create(source,
                    JsonSerializer.SerializeToElement(new { revision = "published", resources = files.Select(file => file.Id) }),
                    files, [new("fixture.partial")], new Release(() => closed++), () => current));
            });
        var registry = new BackupRegistry([adapter, BackupAdapter.Create("Other", 1, _ => ValueTask.FromResult(new Fixture("json", [])))]);
        var engine = new BackupEngine(registry);
        string path = Path.Combine(target, "published.rhbackup");
        V2BackupResult output = await engine.ExportV2InternalAsync(path, Guid.NewGuid());
        Ensure(output.Local.State == V2PublicationState.Verified && output.Local.Archive is { IsIncomplete: true } && leases == 1 && closed == 1);
        var verified = await engine.ReadInternalAsync(path, "Fixture");
        Ensure(verified.Components.Count == 2 && verified.SelectedPayload!.Payload.GetProperty("revision").GetString() == "published");
        var opaque = verified.Components.Single(c => c.Id == "Fixture").Files;
        Ensure(opaque.Count == 3 && verified.Data.Single(item => item.Name == opaque[2].Entry).Size == 0);
        using (var zip = ZipFile.OpenRead(path))
        {
            foreach (var reference in opaque)
            {
                var expected = files.Single(file => file.Id == reference.Id);
                using var member = zip.GetEntry(reference.Entry)!.Open();
                Ensure(Convert.ToHexStringLower(SHA256.HashData(member)) == expected.Sha256);
                Ensure(verified.Data.Single(item => item.Name == reference.Entry).Compression == (expected.Deflate ? "deflate" : "store"));
            }
        }
        byte[] publishedHash = SHA256.HashData(File.ReadAllBytes(path));
        var legacy = await engine.ExportManualAsync(Path.Combine(target, "legacy.json"));
        Ensure(engine.ValidateFile(legacy.FilePath).Components.Single(c => c.Id == "Fixture").Payload.GetProperty("revision").GetString() == "v1"
            && leases == 1);

        string fail = Path.Combine(target, "failed.rhbackup");
        var original = files;
        await FailAsync(() => files = [original[0], original[0] with { Id = "DOCUMENT" }], () => files = original);
        await FailAsync(() => files = [original[0] with { FileName = "../binary.dat" }], () => files = original);
        await FailAsync(() => current = false, () => current = true);
        await FailAsync(() => File.WriteAllBytes(first, binaryBytes[..1]), () => File.WriteAllBytes(first, binaryBytes));
        await FailAsync(() =>
        {
            binaryBytes[0] ^= 1;
            File.WriteAllBytes(first, binaryBytes);
        }, () =>
        {
            binaryBytes[0] ^= 1;
            File.WriteAllBytes(first, binaryBytes);
        });
        string displaced = first + ".old";
        await FailAsync(() => File.Move(first, displaced), () => File.Move(displaced, first));
        await FailAsync(() =>
        {
            File.Move(first, displaced);
            File.WriteAllBytes(first, binaryBytes);
        }, () =>
        {
            File.Delete(first);
            File.Move(displaced, first);
        });
        using (var locked = new FileStream(first, FileMode.Open, FileAccess.Read, FileShare.None))
            await FailAsync(() => { }, () => { });
        File.Move(first, displaced);
        File.CreateSymbolicLink(first, displaced);
        await FailAsync(() => { }, () =>
        {
            File.Delete(first);
            File.Move(displaced, first);
        });

        using (var capture = new MemoryStream())
        {
            bool denied = false;
            using var cancel = new CancellationTokenSource();
            try
            {
                await engine.WriteV2CandidateAsync(capture, ["Fixture"], cancel.Token, count =>
                {
                    if (count < V2Reader.BufferSize)
                        return;
                    try { using var writer = new FileStream(first, FileMode.Open, FileAccess.Write, FileShare.Read); }
                    catch (IOException) { denied = true; }
                    cancel.Cancel();
                });
                throw new Exception("Expected cancelled capture.");
            }
            catch (OperationCanceledException) { }
            Ensure(denied && leases == closed);
        }
        using (var released = new FileStream(first, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Ensure(released.Length == binaryBytes.Length);

        using (var capture = new MemoryStream())
        {
            await Reject(() => engine.WriteV2CandidateAsync(capture, ["Fixture"], Token, count =>
            {
                if (count >= V2Reader.BufferSize)
                    current = false;
            }), BackupReadIssue.Integrity);
            current = true;
        }
        Ensure(leases == closed && File.ReadAllBytes(sentinel).SequenceEqual(new byte[] { 42 }) &&
            SHA256.HashData(File.ReadAllBytes(path)).SequenceEqual(publishedHash) && !File.Exists(fail));
        Console.WriteLine($"04A mixed V1/V2 capture and failures passed; {leases} snapshot leases released.");

        async Task FailAsync(Action arrange, Action restore)
        {
            arrange();
            try
            {
                Ensure((await engine.ExportV2InternalAsync(fail, Guid.NewGuid())).Local.State == V2PublicationState.Failed
                    && leases == closed && !File.Exists(fail));
            }
            finally { restore(); }
        }
    }

    internal static BinaryBackupFile Describe(string path, string id, bool deflate = false)
    {
        using var file = File.OpenRead(path);
        return new(id, Path.GetFileName(path), file.Length, LocalBackupFile.Identify(file.SafeFileHandle, path),
            Convert.ToHexStringLower(SHA256.HashData(file)), deflate);
    }

    private sealed record Fixture(string Revision, string[] Resources);
    private sealed class Release(Action release) : IDisposable
    {
        public void Dispose() => release();
    }
}
