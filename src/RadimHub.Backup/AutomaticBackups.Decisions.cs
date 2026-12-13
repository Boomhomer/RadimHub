using System.Runtime.Versioning;
using System.Text.Json;
using static RadimHub.Backup.AutomaticEvidence;

namespace RadimHub.Backup;

internal static partial class BackupFiles
{
    // Called under the destination operation lease. Never publish, discard staging or close a remote operation.
    [SupportedOSPlatform("windows")]
    internal static async Task<V2PublicationResult> ObserveMirrorAsync(string path, Guid op, ManagedArtifact item,
        BackupRegistry registry, CancellationToken token)
    {
        var unknown = new V2PublicationResult(op, V2PublicationState.Uncertain);
        try
        {
            bool Has(string role) => Exists(IntentPath(path, op, role));
            if (!Has("intent"))
                return Has("ready") || Has("publishing") || Has("archive") || Has("staged") || Has("complete") ||
                    HasDecision(path, op) || Exists(Path.Combine(path, item.Name)) ? unknown : new(op, V2PublicationState.NotPerformed);
            var receipt = ReadReceipt(path, op, false);
            if (receipt.BackupId != item.Id || receipt.Sha256 != item.Sha256 || receipt.Length != item.Size ||
                receipt.FileName != item.Name || receipt.Identity == item.Identity || receipt.Completed ||
                receipt.Identity.Volume != item.External!.Destination.Volume || Has("archive")) return unknown;
            if (!HasDecision(path, op))
            {
                if (Has("ready")) return unknown;
                VerifyPhase(path, receipt, "publishing", "ready");
            }
            return await ReconcileCoreAsync(path, op, registry, token, item.Name, recordCompletion: false).ConfigureAwait(false);
        }
        catch (Exception ex) when (IsFileError(ex) || ex is InvalidDataException or JsonException) { return unknown; }
    }
}

public sealed partial class AutomaticBackups
{
    [SupportedOSPlatform("windows")]
    internal async Task<Mirror> DecideExternalAsync(Guid profile, long revision, Guid id, Guid operation,
        LocalBackupIdentity destination, string path, ExternalDecision choice, CancellationToken token = default)
    {
        using var root = new PrivateBackupDirectory(_directory);
        using var lease = LockIndex();
        using var gate = engine.EnterLocalBackup() ?? throw new InvalidOperationException("Restore coordination required.");
        var state = LoadIndex(profile);
        Require(state.Revision == revision && state.Capture == null && state.Deleting == null && Enum.IsDefined(choice));
        var item = state.Backups.SingleOrDefault(b => b.Id == id) ?? throw new InvalidDataException();
        var mirror = item.External ?? throw new InvalidDataException();
        Require(mirror.State == MirrorState.NeedsDecision && mirror.Operation == operation &&
            mirror.Destination == destination && destination != state.Root && Path.IsPathFullyQualified(path) &&
            BackupFiles.SupportedDestination(path, directory: true) && ClockRange(engine.Time.GetUtcNow()));
        using var external = new PrivateBackupDirectory(path);
        using var anchor = LocalBackupFile.HoldQualificationDirectory(external.Path);
        Require(DirectoryIdentity(external.Path) == destination);
        CheckReceipt(item);
        using var source = await VerifiedLease(item, token).ConfigureAwait(false);
        if (choice == ExternalDecision.Acknowledge && mirror.Acknowledged) return mirror;
        using var ownership = choice == ExternalDecision.Acknowledge ? null :
            LocalBackupFile.OpenExclusiveLease(Path.Combine(external.Path, $".radimhub-v2-{operation:N}.lock"));
        var result = ownership == null ? null :
            await BackupFiles.ObserveMirrorAsync(external.Path, operation, item, engine.Registry, token).ConfigureAwait(false);
        var now = engine.Time.GetUtcNow();
        Require(ClockRange(now) && DirectoryIdentity(external.Path) == destination);
        string proof = result?.State switch
        {
            null => MirrorDecision.None,
            V2PublicationState.Verified => MirrorDecision.Verified,
            V2PublicationState.Unused => MirrorDecision.Unused,
            V2PublicationState.NotPerformed => MirrorDecision.NotPerformed,
            _ => MirrorDecision.Unproven
        };
        var decided = mirror with { Decision = new(choice, operation, revision, mirror.Attempts, now, proof) };
        if (proof == MirrorDecision.Verified)
            decided = decided with { State = MirrorState.Verified, Receipt = result!.Receipt };
        else if (proof is MirrorDecision.NotPerformed or MirrorDecision.Unused)
        {
            if (choice == ExternalDecision.Retry)
            {
                Require((mirror.Prior?.Length ?? 0) < Mirror.PriorLimit);
                decided = decided with { State = MirrorState.Pending, Attempts = 0, Operation = Guid.NewGuid(),
                    Prior = [.. mirror.Prior ?? [], operation] };
            }
            else decided = decided with { State = MirrorState.LocalOnly };
        }
        else if (choice == ExternalDecision.Retry) return mirror;
        Checkpoint?.Invoke(ManagedPoint.BeforeMirrorDecision);
        token.ThrowIfCancellationRequested();
        Save(state, Change(state, item with { External = decided }));
        Checkpoint?.Invoke(ManagedPoint.MirrorDecided);
        return decided;
    }
}
