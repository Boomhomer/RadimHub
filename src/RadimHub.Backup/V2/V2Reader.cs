using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ICSharpCode.SharpZipLib.Checksum;
using static RadimHub.Backup.V2.V2ReadRules;

namespace RadimHub.Backup.V2;

internal sealed record VerifiedComponent(string Id, int PayloadVersion, BackupComponentStatus Status,
    Entry? Payload, IReadOnlyList<FileReference> Files);
internal sealed record VerifiedBackup(Guid BackupId, DateTimeOffset CreatedUtc, BackupKind Kind, int FormatVersion,
    IReadOnlyList<VerifiedComponent> Components, IReadOnlyList<Entry> Data, IReadOnlyList<Warning> Warnings,
    BackupComponent? SelectedPayload, bool UsesZip64 = false, string? Scope = null)
{
    public bool IsIncomplete => Warnings.Count != 0 || Components.Any(component => component.Status != BackupComponentStatus.Supported);
}

// Sinks are private provisional staging. Nothing they receive becomes a candidate until VerifyAsync succeeds.
internal sealed record V2ReadSelection(IReadOnlySet<string> Components, Action<Manifest> Prepare,
    Action<BackupComponent> ReceivePayload, Func<string, string, Entry, Stream> StageFile);

internal sealed class V2Reader(BackupRegistry registry)
{
    internal const int BufferSize = 128 * 1024;

    // Borrows an exclusive reader/stream for the duration of this operation. Components and the optional JSON
    // payload are returned only after all physical members pass verification, including unused binary members.
    public async Task<VerifiedBackup> VerifyAsync(Stream input, string? selectPayload, CancellationToken token,
        Action<long>? progress = null, Budgets? budgets = null, V2ReadSelection? selection = null)
    {
        var limits = budgets ?? Budgets.Internal;
        token.ThrowIfCancellationRequested();
        var index = ZipPreflight.Read(input, limits, token);
        if (!index.Members.TryGetValue(Manifest.EntryName, out var metadata))
            throw new BackupReadException(BackupReadIssue.UnknownFormat, "Missing backup manifest.");
        Require(metadata.Method == 0 && metadata.Size > 0, "Invalid manifest entry.");
        Require(metadata.Size <= limits.ManifestBytes && metadata.Size <= limits.ExpandedBytes,
            "Manifest byte budget.", BackupReadIssue.Limit);

        byte[] manifestBytes = new byte[(int)metadata.Size];
        await using (var source = metadata.Open(input))
            await source.ReadExactlyAsync(manifestBytes, token).ConfigureAwait(false);
        var crc = new Crc32();
        crc.Update(manifestBytes);
        Require(crc.Value == metadata.Crc, "Manifest CRC mismatch.", BackupReadIssue.Integrity);
        Manifest manifest;
        try
        {
            _ = StrictUtf8.GetCharCount(manifestBytes);
            manifest = JsonSerializer.Deserialize<Manifest>(manifestBytes, Manifest.Json) ??
                throw new BackupReadException(BackupReadIssue.Structure, "Missing manifest object.");
        }
        catch (Exception error) when (error is JsonException or DecoderFallbackException)
        {
            throw new BackupReadException(BackupReadIssue.Structure, "Invalid backup manifest JSON.");
        }

        ManifestValidation.Check(manifest, index.Members, limits);
        selection?.Prepare(manifest);
        var selectedFiles = selection is null ? null : manifest.Components
            .Where(component => selection.Components.Contains(component.Id))
            .SelectMany(component => component.Files.Select(file =>
                (Component: registry.Find(component.Id)?.Id ?? component.Id, file.Id, file.Entry)))
            .ToDictionary(file => file.Entry, StringComparer.Ordinal);
        var payloads = manifest.Components.ToDictionary(component => component.Payload, StringComparer.Ordinal);
        var components = new List<VerifiedComponent>(payloads.Count);
        byte[] buffer = new byte[BufferSize];
        BackupComponent? selected = null;
        long remaining = limits.ExpandedBytes - metadata.Size;
        foreach (var entry in manifest.Entries)
        {
            token.ThrowIfCancellationRequested();
            var member = index.Members[entry.Name];
            payloads.TryGetValue(entry.Name, out var component);
            // ManifestValidation established the per-payload allocation bound.
            byte[]? jsonBytes = component is not null ? new byte[(int)entry.Size] : null;
            await using var source = member.Open(input);
            await using var staged = selection is not null && selectedFiles!.TryGetValue(entry.Name, out var file)
                ? selection.StageFile(file.Component, file.Id, entry) : null;
            remaining -= await VerifyContentAsync(source, member, entry, remaining, jsonBytes, buffer, token, progress, staged)
                .ConfigureAwait(false);
            if (component is null)
                continue;

            JsonElement payload = JsonPayload(jsonBytes!);
            var adapter = registry.Find(component.Id);
            var status = adapter is null ? BackupComponentStatus.UnknownComponent
                : adapter.Supports(component.PayloadVersion) ? BackupComponentStatus.Supported
                : BackupComponentStatus.UnsupportedPayloadVersion;
            if (status == BackupComponentStatus.Supported)
            {
                try { adapter!.Validate(component.PayloadVersion, payload); }
                catch (Exception error) when (error is JsonException or InvalidDataException or FormatException or OverflowException
                    or ArgumentException and not ArgumentNullException)
                {
                    throw new BackupReadException(BackupReadIssue.Domain, "A backup payload failed component validation.");
                }
            }

            components.Add(new(component.Id, component.PayloadVersion, status, entry,
                Array.AsReadOnly(component.Files)));
            if (component.Id.Equals(selectPayload, StringComparison.OrdinalIgnoreCase))
                selected = new(component.Id, component.PayloadVersion, payload, status);
            if (selection?.Components.Contains(component.Id) == true)
                selection.ReceivePayload(new(adapter?.Id ?? component.Id, component.PayloadVersion, payload, status));
        }

        return new(manifest.BackupId, Timestamp(manifest), manifest.Kind == "manual" ? BackupKind.Manual : BackupKind.Scheduled,
            Manifest.FormatVersion, components.AsReadOnly(), Array.AsReadOnly(manifest.Entries),
            Array.AsReadOnly(manifest.Warnings), selected, index.Zip64Directory || index.Members.Values.Any(m => m.Zip64Sizes), manifest.Scope);
    }

    private static async Task<long> VerifyContentAsync(Stream source, ZipPreflight.Member member, Entry declared, long remaining,
        byte[]? capture, byte[] buffer, CancellationToken token, Action<long>? progress, Stream? stage)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var crc = new Crc32();
        long total = 0;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            long left = Math.Min(declared.Size, remaining) - total;
            int request = left >= buffer.Length ? buffer.Length : (int)left + 1;
            int count = await source.ReadAsync(buffer.AsMemory(0, request), token).ConfigureAwait(false);
            if (count == 0)
                break;
            Require(count <= remaining - total, "Expanded byte budget.", BackupReadIssue.Limit);
            Require(count <= declared.Size - total, "More bytes than declared.", BackupReadIssue.Integrity);
            sha.AppendData(buffer.AsSpan(0, count));
            crc.Update(new ArraySegment<byte>(buffer, 0, count));
            if (capture is not null)
                buffer.AsSpan(0, count).CopyTo(capture.AsSpan((int)total));
            if (stage is not null)
                await stage.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
            total += count;
            progress?.Invoke(count);
        }
        Require(total == declared.Size, "Fewer bytes than declared.", BackupReadIssue.Integrity);
        Require(crc.Value == member.Crc, "Data CRC mismatch.", BackupReadIssue.Integrity);
        Require(Convert.ToHexStringLower(sha.GetHashAndReset()) == declared.Sha256, "Data SHA-256 mismatch.", BackupReadIssue.Integrity);
        if (stage is not null)
            await stage.FlushAsync(token).ConfigureAwait(false);
        return total;
    }
}
