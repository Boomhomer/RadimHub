using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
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
        var created = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var manifest = new Manifest(Manifest.FormatId, Manifest.FormatVersion, Guid.NewGuid(), created,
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
        var index = ZipPreflight.Read(input, limits, token);
        using var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        Require(zip.Entries.Count == index.Members.Count, "ZIP index disagreement.");
        if (!index.Members.TryGetValue(Manifest.EntryName, out var manifestEntry))
            throw new InvalidDataException("Missing manifest.");
        Require(manifestEntry.Method == 0 && manifestEntry.Size > 0 && manifestEntry.Size <= limits.ManifestBytes,
            "Manifest compression or byte budget.");
        byte[] manifestBytes = new byte[(int)manifestEntry.Size];
        await using (var metadata = manifestEntry.Open(input))
            await metadata.ReadExactlyAsync(manifestBytes, token);
        Require(Crc32(manifestBytes) == manifestEntry.Crc, "Manifest CRC mismatch.");
        Manifest manifest;
        try
        {
            _ = StrictUtf8.GetCharCount(manifestBytes);
            manifest = JsonSerializer.Deserialize<Manifest>(manifestBytes, Manifest.Json)
                ?? throw new InvalidDataException("Missing manifest object.");
        }
        catch (Exception error) when (error is JsonException or DecoderFallbackException)
        {
            throw new InvalidDataException("Invalid manifest JSON.", error);
        }
        var payloads = ManifestValidation.Check(manifest, index.Members, limits);

        byte[] buffer = new byte[BufferSize];
        foreach (var item in manifest.Entries)
        {
            token.ThrowIfCancellationRequested();
            var entry = index.Members[item.Name];
            var zipEntry = zip.GetEntry(item.Name);
            Require(zipEntry is not null && zipEntry.Length == entry.Size && zipEntry.CompressedLength == entry.Compressed
                && zipEntry.Crc32 == entry.Crc, "ZIP index disagreement.");
            // Use raw bounded data for the DeflateStream so a declared size cannot cap decoder output.
            await using var data = entry.Open(input);
            await using var payload = payloads.Contains(item.Name) ? new MemoryStream((int)item.Size) : null;
            await using var destination = stage?.Invoke(item);
            string hash = await TransferAsync(data, payload ?? destination, buffer, item.Size, token, progress);
            Require(hash == item.Sha256, "SHA-256 mismatch.");
            if (payload is not null)
            {
                var json = payload.GetBuffer().AsMemory(0, (int)payload.Length);
                try
                {
                    _ = StrictUtf8.GetCharCount(json.Span);
                    using var document = JsonDocument.Parse(json, new() { MaxDepth = 48 });
                    Require(document.RootElement.ValueKind == JsonValueKind.Object, "Expected JSON payload object.");
                }
                catch (Exception error) when (error is JsonException or DecoderFallbackException)
                {
                    throw new InvalidDataException("Invalid payload JSON.", error);
                }
                if (destination is not null)
                    await destination.WriteAsync(json, token);
            }
        }
        return manifest;
    }

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    private static uint Crc32(ReadOnlySpan<byte> bytes)
    {
        uint crc = uint.MaxValue;
        foreach (byte value in bytes)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
                crc = (crc >> 1) ^ ((crc & 1) == 1 ? 0xedb88320u : 0);
        }
        return ~crc;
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
