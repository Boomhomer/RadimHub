using RadimHub.Backup;

namespace RadimHub.Restore;

// Session-only evidence. Only a full, successfully applied Replace inside a QualificationWorkspace qualifies.
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal sealed class ManagedCoverage : IManagedCoverage
{
    private readonly HashSet<V2SourceSeal> _restored = [];

    // R13-E: every root and target is checked against the workspace before anything is claimed or applied. Targets of
    // any other type than a document or a transactional disk target are refused.
    internal void Qualify(RestoreCoordinator coordinator, V2RestorePreview preview, QualificationWorkspace workspace, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        if (preview.Owner != coordinator.Planner) throw new InvalidDataException("Preview belongs to another planner.");
        workspace.RequireSource(preview.Source);
        workspace.RequireRoot(coordinator.RecoveryRoot, workspace.Recovery);
        workspace.RequireRoot(preview.RecoveryRoot, workspace.Recovery);
        workspace.RequireRoot(preview.StagingRoot, workspace.Staging);
        foreach (var step in preview.LegacyProjection.Steps)
            workspace.RequireTarget(step.Target is DocumentRestoreTarget document ? document.FilePath
                : throw new InvalidDataException("Qualification supports document and disk targets only."));
        foreach (var step in preview.Disk)
            workspace.RequireTarget(step.Target is IDiskTransactionTarget disk ? disk.LivePath
                : throw new InvalidDataException("Qualification supports document and disk targets only."));
        if (preview.Incomplete || preview.Omitted.Count != 0 || preview.Warnings.Count != 0 ||
            preview.LegacyProjection.Mode != RestoreMode.Replace ||
            !preview.SelectedComponents.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(preview.Components.Select(c => c.Id)))
            throw new InvalidDataException("A whole supported archive is required.");
        var result = coordinator.ApplyV2(preview, preview.ConfirmationHash, token);
        if (result.Transaction.Outcome != RestoreOutcome.Committed || result.Incomplete ||
            result.Omitted.Count != 0 || result.Warnings.Count != 0)
            throw new InvalidDataException("Isolated restore did not qualify.", result.Transaction.Failure);
        _restored.Add(preview.Source);
    }

    public bool Covers(ManagedArtifact item) => item.Complete &&
        _restored.Contains(new(item.Id, item.Identity, item.Size, item.Sha256));
}
