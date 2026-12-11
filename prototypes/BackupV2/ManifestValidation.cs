using static BackupV2.Container;

namespace BackupV2;

internal static class ManifestValidation
{
    public static HashSet<string> Check(Manifest manifest, Dictionary<string, ZipPreflight.Member> members, Budgets limits)
    {
        Require(manifest.Format == Manifest.FormatId && manifest.Version == Manifest.FormatVersion, "Unsupported manifest.");
        Require(manifest.BackupId != Guid.Empty && manifest.CreatedUtc != default && manifest.CreatedUtc.Offset == TimeSpan.Zero
            && manifest.Kind is "manual" or "scheduled" && manifest.Scope is "configuration" or "complete" or "custom",
            "Invalid manifest identity.");
        Require(manifest.Entries.Length == members.Count - 1 && manifest.Entries.Length <= limits.DataEntries,
            "Missing or undeclared entry.");
        Require(manifest.Components.Length is > 0 and <= 64 && manifest.Warnings.Length <= 1024, "Component or warning budget.");
        var unbound = new HashSet<string>(StringComparer.Ordinal);
        long remaining = limits.ExpandedBytes - members[Manifest.EntryName].Size;
        foreach (var entry in manifest.Entries)
        {
            Require(entry is not null && ZipPreflight.IsDataName(entry.Name) && unbound.Add(entry.Name),
                "Missing or duplicate entry declaration.");
            if (!members.TryGetValue(entry!.Name, out var member))
                throw new InvalidDataException("Missing declared data entry.");
            Require(entry.Size >= 0 && entry.Size == member.Size && entry.Compression == member.Compression,
                "Invalid size or compression declaration.");
            Require(entry.Size <= remaining, "Expanded byte budget.");
            remaining -= entry.Size;
            Require(entry.Sha256 is { Length: 64 } && entry.Sha256.All(c => char.IsAsciiHexDigitLower(c)),
                "Invalid SHA-256 declaration.");
        }

        var components = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var payloads = new HashSet<string>(StringComparer.Ordinal);
        foreach (var component in manifest.Components)
        {
            Require(component is not null && IsId(component.Id) && components.Add(component.Id) && component.PayloadVersion > 0,
                "Invalid or duplicate component.");
            Require(unbound.Remove(component!.Payload) && members[component.Payload].Size <= limits.PayloadBytes,
                "Missing or oversized payload reference.");
            payloads.Add(component.Payload);

            var logicalIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in component.Files)
                Require(file is not null && IsId(file.Id) && logicalIds.Add(file.Id) && unbound.Remove(file.Entry),
                    "Invalid or duplicate file reference.");
        }

        Require(unbound.Count == 0, "Unbound physical entry.");
        foreach (var warning in manifest.Warnings)
            Require(warning is not null && components.Contains(warning.ComponentId)
                && IsDottedId(warning.Code) && (warning.TargetId is null || IsDottedId(warning.TargetId)),
                "Invalid structured warning.");
        return payloads;
    }

    private static bool IsId(string? id) => id is { Length: > 0 and <= 64 } && char.IsAsciiLetterOrDigit(id[0])
        && id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

    private static bool IsDottedId(string? id) => id is { Length: > 0 and <= 128 } && id.Split('.').All(IsId);
}
