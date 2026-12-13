using RadimHub.Backup;
using RadimHub.Restore;
using RadimHub.Contracts;
using RadimHub.Core;
using static RadimHub.Backup.AutomaticEvidence;

namespace RadimHub.Shell.BackupV2;

internal enum ManagedAction
{
    Initialize, Save, Now, Cycle, Clock, Pin, Unpin, Reconcile, Retain, Qualify, Revoke,
    Mirror, Retry, Acknowledge, LocalOnly, Remove, Recover
}

internal sealed record ManagedRequest(ManagedAction Action, long Revision, Guid Id = default,
    Guid Operation = default, ManagedPlan? Draft = null, bool Copy = false, string? Seal = null);

/// <summary>CLOSE (FIN-7): the budget hold before any reservation; nothing was written.</summary>
internal sealed class ManagedSpaceException() : IOException("Insufficient space for the operation budget and the reserve.");

internal sealed record ManagedView(ManagedIndex? Index, PhysicalInventory? Inventory, RetentionProposal? Proposal,
    HashSet<Guid> Covered, string Seal, int Files);

internal sealed partial class V2Context
{
    // CLOSE (FIN-7): seams of the synthetic tests only (simulated long I/O at a managed step, simulated free space). The
    // window never sets them; the engine applies its own checks and the 2 GiB reserve to the value either way.
    internal Action<ManagedPoint>? ManagedCheckpoint { get; set; }
    internal Func<string, long>? ManagedAvailable { get; set; }

    private protected override AutomaticBackups ManagedOwner()
    {
        Check();
        if (SampleEvidence) throw new InvalidDataException();
        return new(Engine, Managed) { Checkpoint = ManagedCheckpoint, Available = ManagedAvailable };
    }

    private protected override string[] ManagedWork => [Recovery, Stage, Archives];
    private protected override string? MirrorDirectory => Archives;
    private protected override bool Fixtures => Grant.Fixtures;
    internal override bool CanQualify => true;

    private protected override Task<(ManagedIndex Index, bool Residue)> QualifyAsync(long revision, Guid id, CancellationToken token) =>
        QualifyShellAsync(revision, id, token);
}
