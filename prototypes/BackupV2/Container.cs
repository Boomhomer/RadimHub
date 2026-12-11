using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace BackupV2;

internal static class Container
{
    public const int BufferSize = 128 * 1024;

    public static async Task<Manifest> WriteAsync(Stream output, CaptureComponent[] components, Warning[] warnings,
        CancellationToken token, Action<long>? progress = null)
    {
        using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        var storedComponents = new List<Component>();
        var entries = new List<Entry>();
        byte[] buffer = new byte[BufferSize];
        foreach (var component in components)
        {
            string payload = await WriteItemAsync(component.Payload);
            var files = new List<FileReference>();
            foreach (var item in component.Files)
                files.Add(new(item.LogicalId ?? throw new InvalidDataException("Missing logical ID."), await WriteItemAsync(item)));
            storedComponents.Add(new(component.Id, component.PayloadVersion, payload, files.ToArray()));
        }

        token.ThrowIfCancellationRequested();
        var manifest = new Manifest(Manifest.FormatId, Manifest.FormatVersion, Guid.NewGuid(), DateTimeOffset.UtcNow,
            "manual", "custom", storedComponents.ToArray(), entries.ToArray(), warnings);
        await using var metadata = zip.CreateEntry(Manifest.EntryName, CompressionLevel.NoCompression).Open();
        await JsonSerializer.SerializeAsync(metadata, manifest, Manifest.Json, token);
        return manifest;

        async Task<string> WriteItemAsync(CaptureItem item)
        {
            token.ThrowIfCancellationRequested();
            string name = FormattableString.Invariant($"data/{entries.Count + 1:D8}");
            CompressionLevel level = item.Compress && item.Size > 0 ? CompressionLevel.Fastest : CompressionLevel.NoCompression;
            await using var entry = zip.CreateEntry(name, level).Open();
            await using var source = item.Open();
            string hash = await TransferAsync(source, entry, buffer, item.Size, token, progress);
            entries.Add(new(name, item.Size, hash, level == CompressionLevel.NoCompression ? "store" : "deflate"));
            return name;
        }
    }

    public static async Task<Manifest> VerifyAsync(Stream input, Budgets limits, Func<Entry, Stream?>? stage,
        CancellationToken token, Action<long>? progress = null)
    {
        input.Position = 0;
        using var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        var manifestEntry = zip.GetEntry(Manifest.EntryName) ?? throw new InvalidDataException("Missing manifest.");
        Manifest manifest;
        await using (var metadata = manifestEntry.Open())
        {
            manifest = await JsonSerializer.DeserializeAsync<Manifest>(metadata, Manifest.Json, token)
                ?? throw new InvalidDataException("Missing manifest object.");
        }
        Require(manifest.Format == Manifest.FormatId && manifest.Version == Manifest.FormatVersion,
            "Unsupported manifest.");
        byte[] buffer = new byte[BufferSize];
        long remaining = limits.ExpandedBytes;
        foreach (var item in manifest.Entries)
        {
            token.ThrowIfCancellationRequested();
            var entry = zip.GetEntry(item.Name) ?? throw new InvalidDataException("Missing data entry.");
            Require(item.Size >= 0 && item.Size <= remaining && entry.Length == item.Size, "Size mismatch.");
            remaining -= item.Size;
            await using var destination = stage?.Invoke(item);
            await using var data = entry.Open();
            string hash = await TransferAsync(data, destination, buffer, item.Size, token, progress);
            Require(hash == item.Sha256, "SHA-256 mismatch.");
        }
        return manifest;
    }

    private static async Task<string> TransferAsync(Stream source, Stream? destination, byte[] buffer, long expected,
        CancellationToken token, Action<long>? progress)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long total = 0;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            // The one-byte lookahead detects excess input even when the declared size has been reached.
            int request = expected - total >= buffer.Length ? buffer.Length : checked((int)(expected - total) + 1);
            int read = await source.ReadAsync(buffer.AsMemory(0, request), token);
            if (read == 0)
                break;
            Require(read <= expected - total, "More bytes than declared.");
            total += read;
            hash.AppendData(buffer.AsSpan(0, read));
            if (destination is not null)
                await destination.WriteAsync(buffer.AsMemory(0, read), token);
            progress?.Invoke(read);
        }
        Require(total == expected, "Fewer bytes than declared.");
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    internal static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidDataException(message);
    }
}
