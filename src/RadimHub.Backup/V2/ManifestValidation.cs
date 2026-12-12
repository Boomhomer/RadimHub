using static RadimHub.Backup.V2.V2ReadRules;

namespace RadimHub.Backup.V2;

internal static class ManifestValidation
{
    public static void Check(Manifest manifest, Dictionary<string, ZipPreflight.Member> members, Budgets limits)
    {
        Require(manifest.Format == Manifest.FormatId, "Unknown backup manifest.", BackupReadIssue.UnknownFormat);
        Require(manifest.Version == Manifest.FormatVersion, "Unsupported backup version.", BackupReadIssue.Unsupported);
        Require(manifest.BackupId != Guid.Empty && IsUtc(manifest.CreatedUtc)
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
                throw new BackupReadException(BackupReadIssue.Structure, "Missing declared data entry.");
            Require(entry.Size >= 0 && entry.Size == member.Size && entry.Compression == member.Compression,
                "Invalid size or compression declaration.");
            Require(entry.Size <= remaining, "Expanded byte budget.", BackupReadIssue.Limit);
            remaining -= entry.Size;
            Require(entry.Sha256 is { Length: 64 } && entry.Sha256.All(c => char.IsAsciiHexDigitLower(c)),
                "Invalid SHA-256 declaration.");
        }

        var components = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var component in manifest.Components)
        {
            Require(component is not null && BackupAdapter.IsComponentId(component.Id) && components.Add(component.Id) && component.PayloadVersion > 0,
                "Invalid or duplicate component.");
            Require(unbound.Remove(component!.Payload), "Missing payload reference.");
            Require(members[component.Payload].Size <= limits.PayloadBytes, "Payload byte budget.", BackupReadIssue.Limit);

            var logicalIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in component.Files)
                Require(file is not null && BackupAdapter.IsComponentId(file.Id) && logicalIds.Add(file.Id) && unbound.Remove(file.Entry),
                    "Invalid or duplicate file reference.");
        }

        Require(unbound.Count == 0, "Unbound physical entry.");
        foreach (var warning in manifest.Warnings)
            Require(warning is not null && components.Contains(warning.ComponentId)
                && IsDottedId(warning.Code) && (warning.TargetId is null || IsDottedId(warning.TargetId)),
                "Invalid structured warning.");
    }

    public static bool IsUtc(string? time) => time is not null
        && (time.EndsWith('Z') || time.EndsWith("+00:00", StringComparison.Ordinal))
        && DateTimeOffset.TryParseExact(time, ["yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"],
            System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var value)
        && value != default && value.Offset == TimeSpan.Zero;

    internal static bool IsDottedId(string? id) => id is { Length: > 0 and <= 128 } && id.Split('.').All(BackupAdapter.IsComponentId);
}
