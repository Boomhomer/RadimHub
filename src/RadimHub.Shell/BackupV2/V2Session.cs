using System.Runtime.Versioning;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using RadimHub.Core;
using RadimHub.Contracts;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;
using RadimHub.Shell.UI;
using static RadimHub.Backup.AutomaticEvidence;

namespace RadimHub.Shell.BackupV2;

/// <summary>
/// SPB-V2-ACTIVATE-RELEASE: what the V2 pages need from a composition. The synthetic <see cref="V2Context"/> (created only
/// through <see cref="V2Grant"/> by the test entry) and the production <see cref="V2Live"/> (created by the Shell over its own
/// recovery lifecycle and data root) both extend it, so the pages and the managed flow exist once. A session decides where
/// archives, staging and evidence live and how a confirmed plan is applied; the shared code never names a path itself.
/// </summary>
[SupportedOSPlatform("windows")]
internal abstract class V2Session
{
    internal sealed record Review(string[] Ids, string File, string Revision, XmlBackupReview? XmlSnapshot);

    /// <summary>SPB-V2-CLEANUP: an enabled former V1 automatic plan (interval in days, kept count, external copy requested).</summary>
    internal sealed record LegacyPlan(int IntervalDays, int Retention, bool External);

    /// <summary>The former V1 plan to explain on the automatic page, or null; only the production session reads one.</summary>
    internal virtual LegacyPlan? FormerPlan => null;

    internal abstract SettingsWork Work { get; }
    internal abstract BackupEngine Engine { get; }

    /// <summary>True over the user's own data; the pages then speak of the user's data and never of a test profile.</summary>
    internal virtual bool Live => false;

    // ---- Manual backup ----
    internal abstract string Next { get; }

    /// <summary>SET-07: the chosen folder of a manual backup; null publishes into the private archives of the data root.</summary>
    internal virtual string? Destination { get => null; set { } }

    /// <summary>SET-07/09: the last custom folders, remembered locally (never part of a backup); null when not supported.</summary>
    internal virtual string? RememberedFolder(string key) => null;
    internal virtual void RememberFolder(string key, string? folder) { }

    /// <summary>The data root shown and opened by the user; null in the synthetic host.</summary>
    internal virtual string? DataRoot => null;
    internal abstract Review InspectSelection(string[] ids);

    /// <summary>Records the consent for the reviewed Synapse free text of one export; true when it is in force.</summary>
    internal virtual Task<bool> ApproveXmlAsync(XmlBackupReview review) => Task.FromResult(true);

    /// <summary>
    /// SPB-V2-CLEANUP-00: the reviewed Synapse free text is already approved for exactly this snapshot (production keeps the
    /// local approval); false asks the user. The synthetic host asks for every export.
    /// </summary>
    internal virtual bool XmlApproved(XmlBackupReview review) => false;

    /// <summary>
    /// SPB-V2-CLEANUP-00: read on the UI thread – Calendar has a typed note that is not saved; a manual backup contains only
    /// saved notes, so the user decides only then.
    /// </summary>
    internal bool CalendarDraftPending => CalendarDraft?.Invoke() ?? false;

    /// <summary>The Calendar module's unsaved-note probe; set by the Shell composition (tests may set their own).</summary>
    internal Func<bool>? CalendarDraft { get; set; }

    internal abstract Task<V2PublicationResult> Publish(Review seen, bool acceptSaved, string? approved,
        CancellationToken token = default, Action<V2PublicationPoint>? fault = null);

    // ---- Restore ----
    /// <summary>The archives a restore may start from, oldest first.</summary>
    internal abstract IReadOnlyCollection<string> Published { get; }
    internal abstract Task<VerifiedBackup> Verify(string file, CancellationToken token);

    /// <summary>
    /// Publishes a verified private copy of an archive chosen by the user and returns its path; only the production session
    /// imports (the synthetic session restores only archives of its own run).
    /// </summary>
    internal virtual Task<V2PublicationResult> ImportAsync(string source, CancellationToken token) =>
        throw new InvalidOperationException("Import není v tomto prostředí dostupný.");

    /// <summary>MEM-02C: saves the Memoir notes before a manual backup; guidance when they stay unsaved.</summary>
    internal virtual string? SaveNotes() => null;

    /// <summary>Saves what the open editors can save before a preview or a restore; guidance when something stays unsaved.</summary>
    internal virtual Task<string?> PrepareAsync(IReadOnlyCollection<string> ids) => Task.FromResult<string?>(null);

    internal abstract Task<V2RestorePreview> Preview(string file, string[] ids, RestoreMode mode, bool omit,
        RestoreResolution[] choices, CancellationToken token = default, TimeProvider? clock = null);

    internal abstract Task<V2RestoreResult> ApplyAsync(V2RestorePreview plan, string confirmed, CancellationToken token);

    /// <summary>After a committed restore: the controlled restart of the production Shell; false when it could not close.</summary>
    internal virtual Task<bool> RestartAsync() => Task.FromResult(true);

    /// <summary>Directories whose change invalidates a shown plan.</summary>
    internal abstract IReadOnlyList<string> Watched { get; }

    /// <summary>The fixed destination of a path conflict, or null when the user types the path.</summary>
    internal virtual string? RemapTarget => null;

    // ---- Managed (automatic) backups ----
    internal abstract Guid ProfileId { get; }
    internal abstract string Managed { get; }

    /// <summary>Directories whose files belong to the session's work and count in the space inventory.</summary>
    private protected abstract string[] ManagedWork { get; }

    /// <summary>The directory of an extra managed copy, or null: then no plan may ask for one.</summary>
    private protected virtual string? MirrorDirectory => null;

    /// <summary>Presentation fixtures may be converted; never true over the user's data.</summary>
    private protected virtual bool Fixtures => false;

    /// <summary>Only the synthetic composition can prove restorability (an isolated Replace of the Shell).</summary>
    internal virtual bool CanQualify => false;

    private protected abstract AutomaticBackups ManagedOwner();

    private protected virtual Task<(ManagedIndex Index, bool Residue)> QualifyAsync(long revision, Guid id, CancellationToken token) =>
        throw new InvalidDataException("Doklad obnovitelnosti nelze v tomto prostředí vytvořit.");

    private int _managing;

    /// <summary>Optional Heritage R4 paired catalog archive IDs for defense-in-depth protection in manual cleanup.</summary>
    private protected virtual IReadOnlySet<Guid>? CollectHeritageProtectedIds(CancellationToken token) => null;

    /// <summary>True when pending/active Recovery evidence blocks managed cleanup.</summary>
    private protected virtual bool IsRecoveryPending() => false;

    internal ManualCleanupPlan PlanManualCleanup(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var owner = ManagedOwner();
        if (!RestoreGate.Exists(Path.Combine(Managed, ".managed-migration.commit")))
            return new(ProfileId, 0, "", BlockedGlobally: false, GlobalBlockReason: null, CapacityBlocked: false,
                CapacitySummary: "Evidence automatických záloh zatím neexistuje.", TotalBytes: 0,
                TotalBudgetBytes: AutomaticEvidence.TotalBudget, FreeDiskBytes: 0, Items: []);
        var heritageProtected = CollectHeritageProtectedIds(token);
        return owner.PlanManualCleanup(ProfileId, heritageProtected, IsRecoveryPending());
    }

    internal async Task<ManualCleanupResult> ExecuteManualCleanupAsync(
        ManualCleanupPlan plan,
        IReadOnlyCollection<Guid> selectedIds,
        CancellationToken token)
    {
        if (Interlocked.Exchange(ref _managing, 1) != 0) throw new ManagedBusyException();
        try
        {
            var owner = ManagedOwner();
            var heritageProtected = CollectHeritageProtectedIds(token);
            return await owner.ExecuteManualCleanupAsync(ProfileId, plan, selectedIds, heritageProtected, IsRecoveryPending, token)
                .ConfigureAwait(false);
        }
        catch (ManualCleanupStalePlanException)
        {
            throw new RestorePlanChangedException();
        }
        finally
        {
            Volatile.Write(ref _managing, 0);
        }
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
        var inventoryNow = owner.InventoryManaged(ProfileId, state.Revision, ManagedWork);
        var proof = owner.PersistedCoverage(ProfileId, V2Context.QualificationEnvironment);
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
            request.Seal == view.Seal && (view.Files == 0 || Fixtures))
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
        var coverage = owner.PersistedCoverage(ProfileId, V2Context.QualificationEnvironment);
        Guid id = request.Id;
        var item = state.Backups.SingleOrDefault(b => b.Id == id);
        string? mirror = MirrorDirectory;
        if (request.Copy && mirror == null) throw new InvalidDataException();
        LocalBackupIdentity? dest = mirror == null ? null : AutomaticBackups.DirectoryIdentity(mirror);
        switch (action)
        {
            case ManagedAction.Save when request.Draft is { } draft:
                if (draft.Components.Contains(BackupComponentIds.XmlFeedExplorer, StringComparer.OrdinalIgnoreCase))
                    throw new InvalidDataException();
                owner.ConfigureManaged(ProfileId, revision, draft with { Destination = request.Copy ? dest : null });
                return Done(Live ? "Plán uložen." : "Plán uložen. Bez časovače.");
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
                var result = await QualifyAsync(revision, id, token).ConfigureAwait(false);
                return Done("Izolovaná obnova Shellu ověřena." + (result.Residue ? " Zůstaly pracovní důkazy." : ""));
            case ManagedAction.Revoke:
                owner.RevokeQualification(ProfileId, revision, id, request.Operation);
                return Done("Doklad odvolán.");
            case ManagedAction.Remove when view.Proposal?.Status == RetentionStatus.Ready && request.Seal == view.Seal:
                var allowed = view.Proposal.Rows.Where(r => r.Remove).Select(r => r.Artifact.Id).ToHashSet();
                return Retention(await owner.RetainManagedAsync(ProfileId, revision, coverage, token, allowed).ConfigureAwait(false));
            case ManagedAction.Mirror or ManagedAction.Retry or ManagedAction.Acknowledge or ManagedAction.LocalOnly
                when dest != null && item?.External is { } copy && copy.Operation == request.Operation && copy.Destination == dest:
                var updated = action == ManagedAction.Mirror
                    ? await owner.TransferManagedAsync(ProfileId, id, mirror, token).ConfigureAwait(false)
                    : await owner.DecideExternalAsync(ProfileId, revision, id, request.Operation, dest.Value, mirror!,
                        action == ManagedAction.Retry ? ExternalDecision.Retry : action == ManagedAction.LocalOnly ?
                            ExternalDecision.KeepLocalOnly : ExternalDecision.Acknowledge, token).ConfigureAwait(false);
                return new(updated.Acknowledged && action == ManagedAction.Acknowledge ? WorkState.Completed : updated.State switch
                {
                    MirrorState.Verified or MirrorState.LocalOnly => WorkState.Completed,
                    MirrorState.Cancelled => WorkState.Canceled,
                    _ => WorkState.Failed
                }, $"Kopie • {SpaceView.Copy(copy.State)} → {SpaceView.Copy(updated.State)}. " +
                    (updated.Settled || updated.State == MirrorState.Verified ? "Dále rozhoduje plán." : "Ochrana zůstává."));
            default: throw new RestorePlanChangedException();
        }
    }

    private static WorkResult Done(string detail) => new(WorkState.Completed, detail);
    private static WorkResult Retention(RetentionStatus state) => state == RetentionStatus.Satisfied ?
        Done("Retence splněna.") : new(WorkState.Failed, "Retence nedokončena • " + state);

    internal static WorkResult Local(LocalRun run) => new(run.Outcome switch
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
