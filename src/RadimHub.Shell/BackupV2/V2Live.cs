using System.Globalization;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;
using RadimHub.Shell.UI;
using static RadimHub.Backup.BackupComponentIds;

namespace RadimHub.Shell.BackupV2;

/// <summary>
/// SPB-V2-ACTIVATE-RELEASE: the production composition of Backup V2. It is created only by <see cref="ShellComposition"/>
/// over the Shell's own data root, recovery lifecycle (one gate, one planner with the Prism set and the located Pathfinder
/// registered before the startup recovery), backup engine, task service and editors. It shares the V2 pages and the managed
/// flow with the synthetic <see cref="V2Context"/> through <see cref="V2Session"/> and never uses <see cref="V2Grant"/>.
/// <list type="bullet">
/// <item>Everything V2 writes lives under <c>Backups\V2</c> of the data root in private directories (owner and SYSTEM):
/// <c>archives</c> (manual and imported archives), <c>stage</c> (preview staging) and <c>managed</c> (the separate evidence of
/// automatic V2 backups). Nothing is created before the user starts an action. The V1 evidence in <c>Backups\Automatic</c>
/// is never read, migrated or removed here.</item>
/// <item>A restore starts only from an archive in <c>archives</c> that this session verified; the plan is bound to its
/// identity, length and SHA-256 and the transaction checks them again. Another file is first published as a verified copy.</item>
/// <item>A confirmed plan runs through <see cref="RecoveryLifecycle"/>: editors frozen, tasks paused and drained, the shared
/// gate, and after a commit or a block the editors stay frozen until the controlled restart.</item>
/// <item>Restorability can only be proven in the synthetic environment, so no retention runs here; backups stay protected.</item>
/// </list>
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class V2Live : V2Session
{
    /// <summary>The one managed profile of a data root (the evidence also binds its directory identity).</summary>
    internal static readonly Guid Profile = new("3f6c2a8e-91d4-4b7e-a0c5-5e2d8b17c946");

    private readonly HubPaths _paths;
    private readonly RecoveryLifecycle _lifecycle;
    private readonly ShellRestoreEditors _editors;
    private readonly SettingsXmlApproval _approval;
    private readonly TaskService _tasks;
    private readonly Func<IReadOnlyCollection<string>, Task<string?>> _prepare;
    private readonly Func<Task<bool>> _restart;
    private readonly Action _blocked;
    private readonly Dictionary<string, V2SourceSeal> _verified = new(StringComparer.OrdinalIgnoreCase);
    private SettingsWork? _work;
    private bool _scheduled;

    internal V2Live(HubPaths paths, RecoveryLifecycle lifecycle, BackupEngine engine, TaskService tasks,
        ShellRestoreEditors editors, SettingsXmlApproval approval, Func<IReadOnlyCollection<string>, Task<string?>> prepare,
        Func<Task<bool>> restart, Action blocked)
    {
        _paths = paths;
        _lifecycle = lifecycle;
        Engine = engine;
        _tasks = tasks;
        _editors = editors;
        _approval = approval;
        _prepare = prepare;
        _restart = restart;
        _blocked = blocked;
    }

    internal string Root => Path.Combine(_paths.Root, "Backups", "V2");
    internal string Archives => Path.Combine(Root, "archives");
    internal string Stage => Path.Combine(Root, "stage");
    internal override string Managed => Path.Combine(Root, "managed");
    internal string Recovery => RecoveryStartup.LocalRoot(_paths);

    internal override bool Live => true;
    internal override BackupEngine Engine { get; }
    internal override SettingsWork Work => _work ?? throw new InvalidOperationException("Stránky záloh V2 nejsou otevřené.");
    internal override Guid ProfileId => Profile;
    private RestorePlanner Planner => _lifecycle.Planner;

    /// <summary>The pages of Settings › Zálohování over the work of that Settings workspace (one operation at a time).</summary>
    internal IReadOnlyList<(string Title, SettingsPage Page)> Pages(SettingsWork work)
    {
        _work = work;
        var restore = new RestorePage(this);
        return [("Ruční záloha", new ManualPage(this)), ("Automatické zálohy", new DraftPage(this)), ("Obnova", restore)];
    }

    /// <summary>
    /// SPB-V2-CLEANUP: read only – the former V1 automatic plan when it is enabled and no V2 evidence exists yet. The V2 page
    /// then explains that V1 backups are no longer created and prefills the interval; nothing is enabled or written. Existing
    /// V2 evidence always wins, and an unreadable V1 plan is simply not offered.
    /// </summary>
    internal override LegacyPlan? FormerPlan
    {
        get
        {
            try
            {
                if (RestoreGate.Exists(Path.Combine(Managed, ".managed-migration.commit"))) return null;
                var snapshot = new BackupScheduleStore(_paths).Load();
                var plan = snapshot.Preferences;
                return plan.Enabled ? new(plan.IntervalDays, plan.Retention, plan.ExternalDirectory is not null) : null;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
                ArgumentException or System.Text.Json.JsonException or System.Security.SecurityException)
            {
                return null;
            }
        }
    }

    // Before every operation: this session may still write and no restore evidence is pending.
    private void Check()
    {
        if (_work?.Blocked == true) throw new InvalidDataException("Nejprve je nutné zotavení.");
        RestoreGate.RequireNoPendingRecovery(Recovery);
    }

    private void Ensure(params string[] directories)
    {
        RestoreGate.EnsurePrivateRoot(Root);
        foreach (string directory in directories) RestoreGate.EnsurePrivateRoot(directory);
    }

    // ---- Manual backup ----

    internal override string Next
    {
        get
        {
            string day = DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture), prefix = $"RadimNexus-{day}-";
            int last = !Directory.Exists(Archives) ? 0 : Directory.EnumerateFiles(Archives, prefix + "*.rhbackup")
                .Select(f => int.TryParse(Path.GetFileNameWithoutExtension(f)[prefix.Length..], NumberStyles.None,
                    CultureInfo.InvariantCulture, out int n) ? n : 0).DefaultIfEmpty(0).Max();
            return Path.Combine(Archives, $"{prefix}{last + 1:000}.rhbackup");
        }
    }

    internal override Review InspectSelection(string[] ids)
    {
        Check();
        Engine.Registry.Select(ids);
        var xml = ids.Contains(XmlFeedExplorer) ? _approval.Review(CancellationToken.None) : null;
        // The revision of the saved Calendar document; never inferred from timestamps. A missing document has none.
        string calendar = CalendarTransfer.FilePath(_paths.ModuleDirectory(Kalendar));
        string revision = ids.Contains(Kalendar) && File.Exists(calendar)
            ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(calendar))) : "";
        return new(ids.ToArray(), Next, revision, xml);
    }

    internal override async Task<bool> ApproveXmlAsync(XmlBackupReview review)
    {
        await _approval.ApproveAsync(review);
        return true;
    }

    internal override bool XmlApproved(XmlBackupReview review) => !_approval.NeedsApproval(review);

    internal override async Task<V2PublicationResult> Publish(Review seen, bool acceptSaved, string? approved,
        CancellationToken token = default, Action<V2PublicationPoint>? fault = null)
    {
        if (seen.Ids.Contains(Kalendar) && !acceptSaved) throw new InvalidDataException("Neuložený koncept.");
        var now = InspectSelection(seen.Ids);
        if (seen.File != now.File || now.Revision != seen.Revision ||
            now.XmlSnapshot?.Fingerprint != seen.XmlSnapshot?.Fingerprint ||
            (now.XmlSnapshot is { Text.Count: > 0 } xml && (approved != xml.Fingerprint || _approval.NeedsApproval(xml))))
            throw new InvalidDataException("Změněný výběr nebo chybějící souhlas.");
        Ensure(Archives);
        var result = await Engine.ExportV2InternalAsync(now.File, Guid.NewGuid(), now.Ids, token: token, fault: fault)
            .ConfigureAwait(false);
        return result.Local;
    }

    // ---- Restore ----

    internal override IReadOnlyCollection<string> Published => !Directory.Exists(Archives) ? [] :
        Directory.EnumerateFiles(Archives, "*.rhbackup").Where(f => !Path.GetFileName(f).StartsWith('.'))
            .OrderBy(File.GetCreationTimeUtc).ThenBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray();

    private string RequireArchive(string file)
    {
        string full = Path.GetFullPath(file);
        if (!string.Equals(Path.GetDirectoryName(full), Archives, StringComparison.OrdinalIgnoreCase) ||
            !full.EndsWith(".rhbackup", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Neznámý zdroj.");
        return full;
    }

    internal override async Task<VerifiedBackup> Verify(string file, CancellationToken token)
    {
        file = RequireArchive(file);
        Check();
        lock (_verified) _verified.Remove(file);
        using var directory = new PrivateBackupDirectory(Archives);
        await using var stable = BackupContentReader.OpenStableFile(file);
        var identity = LocalBackupFile.Identify(stable.SafeFileHandle, file);
        string sha = await DiskRestoreWorkspace.HashAsync(stable, token).ConfigureAwait(false);
        stable.Position = 0;
        var archive = await new BackupContentReader(Engine.Registry).ReadStableAsync(stable, null, token).ConfigureAwait(false);
        if (LocalBackupFile.Identify(stable.SafeFileHandle, file) != identity) throw new RestorePlanChangedException();
        lock (_verified) _verified[file] = new(archive.BackupId, identity, stable.Length, sha);
        return archive;
    }

    internal override async Task<V2PublicationResult> ImportAsync(string source, CancellationToken token)
    {
        Check();
        Ensure(Archives);
        string name = Path.GetFileNameWithoutExtension(source.Trim());
        if (name.Length > 80) name = name[..80];
        string target = Path.Combine(Archives, $"{name}-import-{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.rhbackup");
        return await Engine.ImportV2InternalAsync(source.Trim(), target, Guid.NewGuid(), token).ConfigureAwait(false);
    }

    internal override Task<string?> PrepareAsync(IReadOnlyCollection<string> ids) => _prepare(ids);

    /// <summary>MEM-02C: the Memoir module's save before a manual backup; set by the Shell composition.</summary>
    internal Func<string?>? SaveMemoir { get; set; }

    internal override string? SaveNotes() => SaveMemoir?.Invoke();

    private static bool Same(string a, string b) => string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)),
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);

    private void RequireSource(V2RestorePreview plan)
    {
        V2SourceSeal? seal;
        lock (_verified) _verified.TryGetValue(RequireArchive(plan.SourcePath), out seal);
        if (seal == null || plan.Owner != Planner || !Same(plan.RecoveryRoot, Recovery) || !Same(plan.StagingRoot, Stage) ||
            plan.Source != seal)
            throw new RestorePlanChangedException();
    }

    internal override async Task<V2RestorePreview> Preview(string file, string[] ids, RestoreMode mode, bool omit,
        RestoreResolution[] choices, CancellationToken token = default, TimeProvider? clock = null)
    {
        file = RequireArchive(file);
        lock (_verified) if (!_verified.ContainsKey(file)) throw new InvalidDataException("Neověřený zdroj.");
        Check();
        Ensure(Stage);
        var plan = await Planner.PreviewV2Async(file, Stage, Recovery, ids, mode,
            omit ? [CalendarTransfer.LayoutTargetId] : [], choices, token: token, clock: clock).ConfigureAwait(false);
        try
        {
            RequireSource(plan);
            return plan;
        }
        catch { await plan.DisposeAsync().ConfigureAwait(false); throw; }
    }

    internal override async Task<V2RestoreResult> ApplyAsync(V2RestorePreview plan, string confirmed, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        RequireSource(plan);
        plan.RequireConfirmation(confirmed);
        Check();
        try
        {
            var result = await _lifecycle.ApplyAsync(plan.SelectedComponents, _editors, ShellComposition.DrainTimeout,
                (restore, ct) => restore.ApplyV2(plan, confirmed, ct), r => r.Transaction, token).ConfigureAwait(false);
            // After a commit the restart follows; after a block or deferral this session writes nothing more.
            if (result.Transaction.RequiresRecovery) Block();
            else if (result.Transaction.Outcome == RestoreOutcome.Committed) Work.Blocked = true;
            return result;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested && _editors.Refusal is { } guidance)
        {
            throw new RestoreEditorsRefusedException(guidance);
        }
        catch when (PendingEvidence())
        {
            // Never infer success from a thrown transaction: with evidence left, recovery decides at the next start.
            Block();
            throw;
        }
    }

    private void Block()
    {
        Work.Blocked = true;
        _blocked();
    }

    private bool PendingEvidence()
    {
        try
        {
            RestoreGate.RequireNoPendingRecovery(Recovery);
            return false;
        }
        catch (Exception) { return true; }
    }

    internal override Task<bool> RestartAsync() => _restart();
    internal override IReadOnlyList<string> Watched => Directory.Exists(Archives) ? [Archives] : [];

    // ---- Managed (automatic) backups ----

    private protected override string[] ManagedWork => [Stage, Archives];

    private protected override AutomaticBackups ManagedOwner()
    {
        Check();
        Ensure(Managed, Stage, Archives);
        return new(Engine, Managed);
    }

    // Read only the existing local evidence. Never create a managed profile or inspect mirror destinations.
    internal (string Status, DateTimeOffset? Verified) ReadAutomaticStatus()
    {
        try
        {
            if (!RestoreGate.Exists(Path.Combine(Managed, ".managed-migration.commit")))
                return ("nenastavené", null);
            var state = new AutomaticBackups(Engine, Managed).InspectManaged(Profile);
            int enabled = state.Plans.Count(p => p.Policy.Enabled);
            string status = enabled == 0 ? "vypnuté" : $"zapnuté plány: {enabled}";
            if (state.Plans.Any(p => p.NeedsDecision || p.Failures > 0) || state.Open.Any(item => !item.Acknowledged))
                status += " · zkontrolujte zálohy";
            var last = state.Backups.Where(b => b.Format == 2 && b.Complete && b.Receipt?.Completed == true)
                .Max(b => b.PublishedUtc);
            return (last is null ? status + " · bez záznamu o úplné ověřené záloze" : status, last);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
            InvalidOperationException or ArgumentException or System.Text.Json.JsonException or System.Security.SecurityException)
        {
            return ("stav nelze přečíst", null);
        }
    }

    /// <summary>
    /// One background check of the Shell's timer, after the V1 check and never at the same time. Without the user's evidence
    /// (opt-in) or without a due enabled plan nothing runs and nothing is written; a due plan or an interrupted operation
    /// runs one managed cycle as a task in the status bar. No retention is requested (no restorability proof exists here).
    /// </summary>
    internal async Task<ManagedBatch?> CheckScheduledAsync(Func<bool> canRun)
    {
        if (_scheduled || !canRun() || _work?.Busy == true) return null;
        _scheduled = true;
        try
        {
            if (!RestoreGate.Exists(Path.Combine(Managed, ".managed-migration.commit"))) return null;
            RestoreGate.RequireNoPendingRecovery(Recovery);
            var owner = new AutomaticBackups(Engine, Managed);
            var state = owner.InspectManaged(Profile);
            var now = Engine.Time.GetUtcNow();
            bool due = state.Capture != null || state.Deleting != null || state.Plans.Any(p => p.Policy.Enabled &&
                !AutomaticBackups.Blocked(state, p.Policy.Id) && !AutomaticBackups.ClockAnomaly(p, now) && AutomaticBackups.Due(p, now));
            _unreadable = false;
            if (!due) return null;
            return await ShellBackupScheduler.CheckManagedAsync(owner, Profile, _tasks, canRun);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
            InvalidOperationException or ArgumentException or System.Text.Json.JsonException)
        {
            // Never silent and never a success: one failed task per session until the evidence is readable again.
            if (!_unreadable)
            {
                try
                {
                    _tasks.StartTracked(BackupComponentIds.Shell, ShellBackupScheduler.TaskName, (_, _) => Task.FromResult(new WorkResult(WorkState.Failed,
                        "Automatické zálohy V2 nelze zkontrolovat: evidenci nelze přečíst nebo probíhá zotavení. Zálohy zůstaly " +
                        "beze změny. Podrobnosti zobrazíte v Nastavení › Zálohování › Automatické zálohy.")));
                    _unreadable = true;
                }
                catch (InvalidOperationException) { }
            }
            return null;
        }
        finally { _scheduled = false; }
    }

    private bool _unreadable;
}
