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
    private int _managing;

    // CLOSE (FIN-7): seams of the synthetic tests only (simulated long I/O at a managed step, simulated free space). The
    // window never sets them; the engine applies its own checks and the 2 GiB reserve to the value either way.
    internal Action<ManagedPoint>? ManagedCheckpoint { get; set; }
    internal Func<string, long>? ManagedAvailable { get; set; }

    private AutomaticBackups ManagedOwner()
    {
        Check();
        if (SampleEvidence) throw new InvalidDataException();
        return new(Engine, Managed) { Checkpoint = ManagedCheckpoint, Available = ManagedAvailable };
    }

    internal ManagedView ReadManaged(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var owner = ManagedOwner();
        if (!RestoreGate.Exists(Path.Combine(Managed, ".managed-migration.commit")))
        {
            var inventory = Directory.GetFiles(Managed).Order(StringComparer.Ordinal).Select(path =>
            {
                token.ThrowIfCancellationRequested();
                using var file = BackupContentReader.OpenStableFile(path);
                return new { Name = Path.GetFileName(path), Identity = LocalBackupFile.Identify(file.SafeFileHandle, path),
                    file.Length, Digest = DiskTransaction.Hash(file, token) };
            }).ToArray();
            if (Directory.EnumerateDirectories(Managed).Any()) throw new InvalidDataException();
            return new(null, null, null, [], Hash(Encode(inventory)), inventory.Length);
        }
        var state = owner.InspectManaged(ProfileId);
        var inventoryNow = owner.InventoryManaged(ProfileId, state.Revision, Recovery, Stage, Archives);
        var proof = owner.PersistedCoverage(ProfileId, QualificationEnvironment);
        var verified = new HashSet<Guid>();
        foreach (var item in state.Backups)
        {
            token.ThrowIfCancellationRequested();
            if (proof.Covers(item)) verified.Add(item.Id);
        }
        var proposal = ManagedRetention.Plan(state, verified);
        if (owner.InspectManaged(ProfileId).Revision != state.Revision) throw new RestorePlanChangedException();
        return new(state, inventoryNow, proposal, verified, Hash(Encode(proposal)), inventoryNow.Entries.Length);
    }

    internal async Task<WorkResult> ExecuteManaged(ManagedRequest request, CancellationToken token)
    {
        if (Interlocked.Exchange(ref _managing, 1) != 0) throw new ManagedBusyException();
        try { return await ChangeManaged(request, token).ConfigureAwait(false); }
        finally { Volatile.Write(ref _managing, 0); }
    }

    private async Task<WorkResult> ChangeManaged(ManagedRequest request, CancellationToken token)
    {
        var owner = ManagedOwner();
        var view = ReadManaged(token);
        var action = request.Action;
        token.ThrowIfCancellationRequested();
        if (action == ManagedAction.Initialize && view.Index == null && request.Revision == 0 &&
            request.Seal == view.Seal && (view.Files == 0 || Grant.Fixtures))
        {
            owner.MigrateManaged(ProfileId, initialize: true);
            return Done("Evidence připravena. Starší zálohy jsou chráněny.");
        }
        if (view.Index is not { } state || state.Revision != request.Revision) throw new RestorePlanChangedException();
        var revision = state.Revision;
        if (state.Capture != null || state.Deleting != null)
        {
            if (action != ManagedAction.Recover) throw new RestorePlanChangedException();
            if (state.Capture?.Operation == request.Operation)
                return Local(await owner.RecoverCaptureAsync(ProfileId, token).ConfigureAwait(false));
            if (state.Deleting?.Operation == request.Operation)
                return Retention(await owner.RecoverRemovalAsync(ProfileId, token).ConfigureAwait(false));
            throw new RestorePlanChangedException();
        }
        var coverage = owner.PersistedCoverage(ProfileId, QualificationEnvironment);
        Guid id = request.Id;
        var item = state.Backups.SingleOrDefault(b => b.Id == id);
        var dest = AutomaticBackups.DirectoryIdentity(Archives);
        switch (action)
        {
            case ManagedAction.Save when request.Draft is { } draft:
                if (draft.Components.Contains(BackupComponentIds.XmlFeedExplorer, StringComparer.OrdinalIgnoreCase))
                    throw new InvalidDataException();
                owner.ConfigureManaged(ProfileId, revision, draft with { Destination = request.Copy ? dest : null });
                return Done("Plán uložen. Bez časovače.");
            case ManagedAction.Now or ManagedAction.Clock or ManagedAction.Cycle:
                var policies = state.Plans.Where(p => action == ManagedAction.Cycle || p.Policy.Id == id).ToArray();
                if (policies.Length == 0) throw new RestorePlanChangedException();
                foreach (var p in policies)
                {
                    long limit = AutomaticBackups.CaptureLimit(state, p.Policy);
                    if (limit > 0 && !view.Inventory!.FitsCapture(limit)) throw new ManagedSpaceException();
                }
                if (action != ManagedAction.Cycle)
                    return Local(await owner.CaptureManagedAsync(ProfileId, id, policies.Single().Policy.Revision,
                        token, true, coverage, action == ManagedAction.Clock ? revision : null).ConfigureAwait(false));
                var runs = await owner.RunManagedAsync(ProfileId, null, token, coverage).ConfigureAwait(false);
                var summary = runs.Select(Local).ToArray();
                return summary.Length == 0 ? new(WorkState.Failed, "Bez spuštění. Zkontrolujte termín a otevřená rozhodnutí.") :
                    new(summary.FirstOrDefault(r => r.State != WorkState.Completed)?.State ?? WorkState.Completed,
                        string.Join(Environment.NewLine, summary.Select(r => r.Detail)));
            case ManagedAction.Pin or ManagedAction.Unpin when item != null:
                owner.PinManaged(ProfileId, revision, id, action == ManagedAction.Pin);
                return Done(action == ManagedAction.Pin ? "Připnuto." : "Odepnuto.");
            case ManagedAction.Retain:
                await owner.DecideManagedAsync(ProfileId, revision, request.Operation, AutomaticBackups.ManagedDecision.Retain, token)
                    .ConfigureAwait(false);
                return Done("Ponecháno pod ochranou. Publikace není potvrzena.");
            case ManagedAction.Reconcile:
                return Local(await owner.DecideManagedAsync(ProfileId, revision, request.Operation,
                    AutomaticBackups.ManagedDecision.Reconcile, token).ConfigureAwait(false));
            case ManagedAction.Qualify:
                var result = await QualifyShellAsync(revision, id, token).ConfigureAwait(false);
                return Done("Izolovaná obnova Shellu ověřena." + (result.Residue ? " Zůstaly pracovní důkazy." : ""));
            case ManagedAction.Revoke:
                owner.RevokeQualification(ProfileId, revision, id, request.Operation);
                return Done("Doklad odvolán.");
            case ManagedAction.Remove when view.Proposal?.Status == RetentionStatus.Ready && request.Seal == view.Seal:
                var allowed = view.Proposal.Rows.Where(r => r.Remove).Select(r => r.Artifact.Id).ToHashSet();
                return Retention(await owner.RetainManagedAsync(ProfileId, revision, coverage, token, allowed).ConfigureAwait(false));
            case ManagedAction.Mirror or ManagedAction.Retry or ManagedAction.Acknowledge or ManagedAction.LocalOnly
                when item?.External is { } mirror && mirror.Operation == request.Operation && mirror.Destination == dest:
                var updated = action == ManagedAction.Mirror
                    ? await owner.TransferManagedAsync(ProfileId, id, Archives, token).ConfigureAwait(false)
                    : await owner.DecideExternalAsync(ProfileId, revision, id, request.Operation, dest, Archives,
                        action == ManagedAction.Retry ? ExternalDecision.Retry : action == ManagedAction.LocalOnly ?
                            ExternalDecision.KeepLocalOnly : ExternalDecision.Acknowledge, token).ConfigureAwait(false);
                return new(updated.Acknowledged && action == ManagedAction.Acknowledge ? WorkState.Completed : updated.State switch
                {
                    MirrorState.Verified or MirrorState.LocalOnly => WorkState.Completed,
                    MirrorState.Cancelled => WorkState.Canceled,
                    _ => WorkState.Failed
                }, $"Kopie • {SpaceView.Copy(mirror.State)} → {SpaceView.Copy(updated.State)}. " +
                    (updated.Settled || updated.State == MirrorState.Verified ? "Dále rozhoduje plán." : "Ochrana zůstává."));
            default: throw new RestorePlanChangedException();
        }
    }

    private static WorkResult Done(string detail) => new(WorkState.Completed, detail);
    private static WorkResult Retention(RetentionStatus state) => state == RetentionStatus.Satisfied ?
        Done("Retence splněna.") : new(WorkState.Failed, "Retence nedokončena • " + state);

    private static WorkResult Local(LocalRun run) => new(run.Outcome switch
    {
        LocalOutcome.Verified => WorkState.Completed, LocalOutcome.Cancelled => WorkState.Canceled, _ => WorkState.Failed
    }, (run.Outcome switch
    {
        LocalOutcome.Verified => "Místní záloha ověřena",
        LocalOutcome.Warning => "Neúplná záloha",
        LocalOutcome.Cancelled => "Zrušeno",
        LocalOutcome.Busy => "Profil je obsazen",
        LocalOutcome.Skipped => "Přeskočeno",
        LocalOutcome.NeedsDecision => "Nutné rozhodnutí",
        LocalOutcome.Failed => "Neprovedeno nebo selhalo",
        _ => "Výsledek nejistý"
    }) + (run.Reason switch
    {
        "count-limit" or "historical-count" => " • plný počet", "budget" => " • vyčerpán rozpočet",
        "capacity" => " • nedostatek místa na disku, plán čeká na rozhodnutí",
        "clock" or "clock-range" or "clock-during-publication" => " • zkontrolujte čas", "unknown-reservation" => " • neznámá rezervace", _ => ""
    }));
}
