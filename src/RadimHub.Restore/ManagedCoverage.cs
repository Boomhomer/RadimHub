using RadimHub.Backup;

namespace RadimHub.Restore;

// Session-only evidence. Only a full, successfully applied Replace on an isolated target qualifies.
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal sealed class ManagedCoverage : IManagedCoverage
{
    private readonly HashSet<V2SourceSeal> _restored = [];

    internal void Qualify(RestoreCoordinator coordinator, V2RestorePreview preview)
    {
        if (preview.Incomplete || preview.Omitted.Count != 0 || preview.Warnings.Count != 0 ||
            preview.LegacyProjection.Mode != RestoreMode.Replace ||
            !preview.SelectedComponents.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(preview.Components.Select(c => c.Id)))
            throw new InvalidDataException("A whole supported archive is required.");
        var result = coordinator.ApplyV2(preview, preview.ConfirmationHash);
        if (result.Transaction.Outcome != RestoreOutcome.Committed || result.Incomplete ||
            result.Omitted.Count != 0 || result.Warnings.Count != 0)
            throw new InvalidDataException("Isolated restore did not qualify.", result.Transaction.Failure);
        _restored.Add(preview.Source);
    }

    public bool Covers(ManagedArtifact item) => item.Complete &&
        _restored.Contains(new(item.Id, item.Identity, item.Size, item.Sha256));
}
