using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using static RadimHub.Backup.V2.V2ReadRules;

namespace RadimHub.Backup.V2;

internal sealed record V2Source(long Length, Func<Stream> Open, bool Deflate, string? ExpectedSha256 = null);
internal sealed record V2FileSource(string Id, V2Source Source);
internal sealed record V2Capture(string Id, int Version, V2Source Payload, IReadOnlyList<V2FileSource> Files,
    IReadOnlyList<BackupCaptureWarning> Warnings, BinaryBackupSnapshot? Snapshot = null);

internal static class V2Writer
{
    internal static async Task<Manifest> WriteAsync(Stream output, Guid id, DateTimeOffset createdUtc,
        IEnumerable<Func<CancellationToken, ValueTask<V2Capture>>> sources, CancellationToken token,
        Action<long>? progress = null, Budgets? budgets = null, Action? beforeArchiveCompletion = null,
        ManagedMode? scheduled = null)
    {
        var limits = budgets ?? Budgets.Internal;
        if (!output.CanWrite || !output.CanSeek || output.Position != 0 || output.Length != 0)
            throw new ArgumentException("Expected a new seekable output.", nameof(output));
        using var bounded = new BoundedArchive(output, limits.ArchiveBytes);
        using var zip = new ZipArchive(bounded, ZipArchiveMode.Create, leaveOpen: true);
        var components = new List<Component>();
        var entries = new List<Entry>();
        var warnings = new List<Warning>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        byte[] buffer = new byte[V2Reader.BufferSize];
        long remaining = limits.ExpandedBytes;
        foreach (var source in sources)
        {
            token.ThrowIfCancellationRequested();
            Require(components.Count < BackupLimits.ComponentCount, "Component count budget.", BackupReadIssue.Limit);
            var capture = await source(token).ConfigureAwait(false);
            using var snapshot = capture.Snapshot;
            Require(BackupAdapter.IsComponentId(capture.Id) && ids.Add(capture.Id) && capture.Version > 0, "Invalid captured component.");
            Require(capture.Payload.Length >= 0 && capture.Payload.Length <= limits.PayloadBytes,
                "Payload byte budget.", BackupReadIssue.Limit);
            Require(capture.Files.Count < limits.DataEntries - entries.Count, "Entry count budget.", BackupReadIssue.Limit);
            long unused = remaining - capture.Payload.Length;
            var fileIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in capture.Files)
            {
                Require(BackupAdapter.IsComponentId(file.Id) && fileIds.Add(file.Id), "Invalid binary identity.");
                Require(file.Source.Length >= 0 && file.Source.Length <= unused, "Expanded byte budget.", BackupReadIssue.Limit);
                unused -= file.Source.Length;
            }
            string payload = await WriteItemAsync(capture.Payload).ConfigureAwait(false);
            var binaries = new List<FileReference>();
            foreach (var file in capture.Files)
                binaries.Add(new(file.Id, await WriteItemAsync(file.Source).ConfigureAwait(false)));
            snapshot?.RequireCurrent();
            components.Add(new(capture.Id, capture.Version, payload, binaries.ToArray()));
            foreach (var warning in capture.Warnings)
            {
                Require(warnings.Count < 1024, "Warning count budget.", BackupReadIssue.Limit);
                Require(ManifestValidation.IsDottedId(warning.Code) &&
                    (warning.TargetId is null || ManifestValidation.IsDottedId(warning.TargetId)), "Invalid warning code or target.");
                warnings.Add(new(capture.Id, warning.Code, warning.TargetId));
            }
        }

        token.ThrowIfCancellationRequested();
        Require(components.Count > 0 && id != Guid.Empty && createdUtc != default, "Invalid backup identity.");
        string timestamp = createdUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
        var manifest = new Manifest(Manifest.FormatId, Manifest.FormatVersion, id, timestamp,
            scheduled == null ? "manual" : "scheduled", scheduled?.ToString().ToLowerInvariant() ?? "custom",
            components.ToArray(), entries.ToArray(), warnings.ToArray());
        using var manifestBytes = new MemoryStream();
        using (var limit = new BoundedArchive(manifestBytes, Math.Min(limits.ManifestBytes, remaining)))
            await JsonSerializer.SerializeAsync(limit, manifest, Manifest.Json, token).ConfigureAwait(false);
        var manifestEntry = zip.CreateEntry(Manifest.EntryName, CompressionLevel.NoCompression);
        await using (var metadata = manifestEntry.Open())
            await metadata.WriteAsync(manifestBytes.GetBuffer().AsMemory(0, (int)manifestBytes.Length), token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        beforeArchiveCompletion?.Invoke();
        return manifest;

        async Task<string> WriteItemAsync(V2Source item)
        {
            token.ThrowIfCancellationRequested();
            Require(entries.Count < limits.DataEntries, "Entry count budget.", BackupReadIssue.Limit);
            Require(item.Length >= 0 && item.Length <= remaining, "Expanded byte budget.", BackupReadIssue.Limit);
            string name = FormattableString.Invariant($"data/{entries.Count + 1:D8}");
            bool deflate = item.Deflate && item.Length > 0;
            await using var target = zip.CreateEntry(name, deflate ? CompressionLevel.Fastest : CompressionLevel.NoCompression).Open();
            await using var content = item.Open();
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long count = 0;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                long left = item.Length - count;
                int request = left >= buffer.Length ? buffer.Length : (int)left + 1;
                int read = await content.ReadAsync(buffer.AsMemory(0, request), token).ConfigureAwait(false);
                if (read == 0)
                    break;
                Require(read <= left, "Source exceeded its declared length.", BackupReadIssue.Integrity);
                await target.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                sha.AppendData(buffer.AsSpan(0, read));
                count += read;
                progress?.Invoke(read);
            }
            Require(count == item.Length, "Source ended before its declared length.", BackupReadIssue.Integrity);
            remaining -= count;
            string digest = Convert.ToHexStringLower(sha.GetHashAndReset());
            Require(item.ExpectedSha256 is null || item.ExpectedSha256 == digest, "The published binary digest changed.",
                BackupReadIssue.Integrity);
            entries.Add(new(name, count, digest, deflate ? "deflate" : "store"));
            return name;
        }
    }

    internal static V2Source Json(JsonElement value)
    {
        Require(value.ValueKind == JsonValueKind.Object, "Expected a JSON payload object.");
        var memory = new MemoryStream();
        using (var bounded = new BoundedArchive(memory, Budgets.Internal.PayloadBytes))
        using (var json = new Utf8JsonWriter(bounded))
            value.WriteTo(json);

        byte[] bytes = memory.GetBuffer();
        int length = (int)memory.Length;
        memory.Dispose();
        return new(length, () => new MemoryStream(bytes, 0, length, writable: false), true);
    }
}
