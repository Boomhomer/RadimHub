using System.Globalization;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using RadimHub.Archivist;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Mastermind;
using RadimHub.Modules.Archivist;
using RadimHub.Modules.Cookbook;
using RadimHub.Modules.Memoir.Data;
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
internal sealed partial class V2Live : V2Session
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

    /// <summary>
    /// SET-R01: the work of a Settings workspace is attached when Settings opens, before its V2 pages are built lazily, so
    /// the one-operation rule and the scheduler see it exactly as before.
    /// </summary>
    internal void Attach(SettingsWork work) => _work = work;

    /// <summary>The pages of Settings › Zálohování over the work of that Settings workspace (one operation at a time).</summary>
    internal IReadOnlyList<(string Title, SettingsPage Page)> Pages(SettingsWork work)
    {
        Attach(work);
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

    /// <summary>
    /// SET-07: the private subfolder created inside a folder the user chose. The publication protocol needs a directory owned
    /// by the user with a protected ACL (as <see cref="Archives"/>), so an existing user folder is never re-secured; the
    /// archive goes into this subfolder instead. Only fixed local volumes are accepted by the engine.
    /// </summary>
    internal const string FolderName = "RadimNexus zálohy";

    internal static string PrivateFolder(string chosen)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(chosen));
        return string.Equals(Path.GetFileName(full), FolderName, StringComparison.OrdinalIgnoreCase) ? full : Path.Combine(full, FolderName);
    }

    /// <summary>
    /// SET-R03: why a folder cannot hold a manual V2 backup (or be a restore source), or null. Allowed are a fixed local
    /// NTFS volume and, since SET-RELEASE, a local removable medium (USB flash drive, memory card) formatted NTFS: the
    /// private folder needs its ACL and stable file identity, which FAT/exFAT do not have. Network locations never.
    /// This only names the reason before anything is written; the Backup checks enforce the same rule again.
    /// </summary>
    internal static string? Unsupported(string folder, Func<string, (DriveType Type, string Format)>? probe = null)
    {
        const string copy = " Zálohu vytvořte na místním disku a na toto médium ji potom zkopírujte.";
        if (!Path.IsPathFullyQualified(folder) || folder.StartsWith(@"\\", StringComparison.Ordinal))
            return "Síťové umístění zálohy V2 nepodporují." + copy;
        (DriveType Type, string Format) volume;
        try
        {
            string root = Path.GetPathRoot(Path.GetFullPath(folder))!;
            volume = probe?.Invoke(root) ?? Volume(root);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return "Disk vybrané složky není dostupný. Zkontrolujte, zda je připojený.";
        }
        if (volume.Type is not (DriveType.Fixed or DriveType.Removable) ||
            !BackupFiles.SupportedDestination(folder, _ => volume.Type, directory: true, removable: true, format: _ => "NTFS"))
            return "Vybraná složka není na místním disku ani výměnném médiu (síťová, optická nebo neznámá jednotka)." + copy;
        if (!string.Equals(volume.Format, "NTFS", StringComparison.OrdinalIgnoreCase))
            return (volume.Type == DriveType.Removable ? "Výměnné médium" : "Disk") + $" vybrané složky používá systém souborů " +
                $"{volume.Format}. Zálohy V2 vyžadují NTFS (soukromá složka a ověření identity souborů); USB disk nebo " +
                "flash disk naformátovaný NTFS lze použít." + copy;
        return null;

        static (DriveType, string) Volume(string root)
        {
            var drive = new DriveInfo(root);
            return (drive.DriveType, drive.DriveType is DriveType.Fixed or DriveType.Removable ? drive.DriveFormat : "");
        }
    }

    private string? _destination;

    internal override string? Destination
    {
        get => _destination;
        set => _destination = value is null || Same(value, Archives) ? null : PrivateFolder(value);
    }

    internal override string DataRoot => _paths.Root;

    private string Locations => Path.Combine(Root, "locations.json");

    internal override string? RememberedFolder(string key)
    {
        try
        {
            if (!File.Exists(Locations)) return null;
            using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(Locations));
            return document.RootElement.TryGetProperty(key, out var value) && value.ValueKind == System.Text.Json.JsonValueKind.String &&
                value.GetString() is { Length: > 0 } folder && Path.IsPathFullyQualified(folder) ? folder : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>Remembers a folder for the next visit. A failure only forgets it; it never blocks a backup or a restore.</summary>
    internal override void RememberFolder(string key, string? folder)
    {
        try
        {
            var values = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (string name in new[] { "backup", "restore" })
                if (name != key && RememberedFolder(name) is { } kept) values[name] = kept;
            if (folder is not null) values[key] = folder;
            Ensure();
            File.WriteAllBytes(Locations, System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(values));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or
            System.Security.SecurityException) { }
    }

    internal override string Next
    {
        get
        {
            return NextIn(Destination ?? Archives, "RadimNexus-");
        }
    }

    private static string NextIn(string folder, string name)
    {
        string day = DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture), prefix = $"{name}{day}-";
        int last = !Directory.Exists(folder) ? 0 : Directory.EnumerateFiles(folder, prefix + "*.rhbackup")
            .Select(f => int.TryParse(Path.GetFileNameWithoutExtension(f)[prefix.Length..], NumberStyles.None,
                CultureInfo.InvariantCulture, out int n) ? n : 0).DefaultIfEmpty(0).Max();
        return Path.Combine(folder, $"{prefix}{last + 1:000}.rhbackup");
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
        if (Destination is { } folder)
        {
            if (Unsupported(Path.GetDirectoryName(folder)!) is { } refused) throw new InvalidDataException(refused);
            RestoreGate.EnsurePrivateRoot(folder);
        }
        // SET-R03: only a chosen folder may be on a removable NTFS medium; the default folder stays on the data volume.
        var result = await Engine.ExportV2InternalAsync(now.File, Guid.NewGuid(), now.Ids, token: token, fault: fault,
            removable: Destination is not null).ConfigureAwait(false);
        // SET-R04: the verified archive stays as the one file; the finished operation's own records go. On any doubt they stay.
        if (result.Local is { State: V2PublicationState.Verified, Receipt: { Completed: true } seal })
            BackupFiles.ForgetCompletedManualV2(Path.GetDirectoryName(Path.GetFullPath(now.File))!, seal);
        return result.Local;
    }

    /// <summary>
    /// AR-07B: a fresh standard archive with the catalogues of Archivist only, made by the same export as every manual backup.
    /// The user chose the folder; it is never an automatic backup, so no retention removes it. A backup of the media reads the
    /// archive again, which the engine does only from a fixed local NTFS volume, so a removable one is refused here.
    /// </summary>
    internal async Task<string> ArchiveCatalogsAsync(string chosen, CancellationToken token)
    {
        Check();
        Ensure(Archives);
        string folder = Same(chosen, Archives) ? Archives : PrivateFolder(chosen), parent = Path.GetDirectoryName(folder)!;
        if (Unsupported(parent) is { } refused) throw new InvalidDataException(refused);
        if (new DriveInfo(Path.GetPathRoot(folder)!).DriveType != DriveType.Fixed) throw new InvalidDataException("Katalogovou zálohu pro média uložte na pevný disk tohoto počítače. Na výměnné médium ji můžete potom zkopírovat.");
        RestoreGate.EnsurePrivateRoot(folder);
        string file = NextIn(folder, "RadimNexus-Heritage-");
        var result = (await Engine.ExportV2InternalAsync(file, Guid.NewGuid(), [ArchivistModule.Id], token: token).ConfigureAwait(false)).Local;
        token.ThrowIfCancellationRequested();
        if (result is not { State: V2PublicationState.Verified, Receipt: { Completed: true } seal }) throw new InvalidDataException("Katalogovou zálohu se nepodařilo vytvořit a ověřit. Zkontrolujte místo na disku (Backup V2 potřebuje aspoň 2 GB volných) a zkuste to znovu.");
        BackupFiles.ForgetCompletedManualV2(folder, seal);
        return file;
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
        return await Engine.ImportV2InternalAsync(source.Trim(), target, Guid.NewGuid(), token, removableSource: true).ConfigureAwait(false);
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
        if (ids.Contains(MastermindModule.Id, StringComparer.OrdinalIgnoreCase))
        {
            if (mode != RestoreMode.Replace) throw new InvalidDataException("Pro Mastermind zvolte režim Nahradit.");
            using var writes = _lifecycle.EnterWriter();
            MastermindTransfer.EnsureRestoreParent(_paths.ModuleDirectory(MastermindModule.Id));
        }
        if (ids.Contains(ArchivistModule.Id, StringComparer.OrdinalIgnoreCase))
        {
            if (mode != RestoreMode.Replace) throw new InvalidDataException("Pro Heritage zvolte režim Nahradit.");
            using var writes = _lifecycle.EnterWriter();
            ArchivistTransfer.EnsureRestoreParent(_paths.ModuleDirectory(ArchivistModule.Id));
        }
        if (ids.Contains(CookbookModule.Id, StringComparer.OrdinalIgnoreCase))
        {
            if (mode != RestoreMode.Replace) throw new InvalidDataException("Pro Cookbook zvolte režim Nahradit.");
            using var writes = _lifecycle.EnterWriter();
            CookbookTransfer.EnsureRestoreParent(_paths.ModuleDirectory(CookbookModule.Id));
        }
        if (ids.Contains(MemoirMediaTransfer.ComponentId, StringComparer.OrdinalIgnoreCase))
        {
            if (mode != RestoreMode.Replace || !ids.Contains(BackupComponentIds.Memoir, StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException("Obrázky a soubory Memoiru obnovte spolu s Memoirem v režimu Nahradit.");
            using var writes = _lifecycle.EnterWriter();
            MemoirMediaTransfer.EnsureRestoreParent(_paths.ModuleDirectory(BackupComponentIds.Memoir));
        }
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
            // After a commit, block or deferral this session writes nothing more; retire settings immediately so a manual close never prompts.
            if (result.Transaction.RequiresRecovery || result.Transaction.Outcome == RestoreOutcome.Committed) Block();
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

    private protected override bool IsRecoveryPending() => PendingEvidence();

    private protected override IReadOnlySet<Guid>? CollectHeritageProtectedIds(CancellationToken token)
    {
        try
        {
            string archivistDir = _paths.ModuleDirectory(ArchivistModule.Id);
            if (!Directory.Exists(archivistDir)) return null;
            var store = new CatalogStore(archivistDir);
            string? folder = store.MediaBackup.Folder;
            if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder) || folder.StartsWith(@"\\", StringComparison.Ordinal))
                return null;
            var status = MediaStatus.Read(store, token);
            if (status.Snapshots.Count == 0) return null;
            var ids = new HashSet<Guid>();
            foreach (var entry in status.Snapshots)
            {
                if (entry.Snapshot is { CatalogBackup.BackupId: Guid bid } && bid != Guid.Empty)
                    ids.Add(bid);
            }
            return ids.Count > 0 ? ids : null;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return null; }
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

    /// <summary>SET-08: what the simple form shows – the one plan (null when none) and the state in plain words.</summary>
    internal sealed record PlanStatus(string Text, ManagedPlan? Plan, bool Evidence, int Plans);

    /// <summary>
    /// SET-08: reads the evidence without creating anything (as <see cref="ReadAutomaticStatus"/>): the state, the last
    /// verified backup, the next run and the reason of a pause.
    /// </summary>
    internal PlanStatus ReadPlan()
    {
        try
        {
            if (!RestoreGate.Exists(Path.Combine(Managed, ".managed-migration.commit")))
                return new("Vypnuto  •  automatické zálohy zatím nejsou nastavené.", null, false, 0);
            var state = new AutomaticBackups(Engine, Managed).InspectManaged(Profile);
            var now = Engine.Time.GetUtcNow();
            var last = state.Backups.Where(b => b.Format == 2 && b.Complete && b.Receipt?.Completed == true).Max(b => b.PublishedUtc);
            var progress = state.Plans.FirstOrDefault();
            string Local(DateTimeOffset t) => t.ToLocalTime().ToString("d. M. yyyy  HH:mm", CultureInfo.GetCultureInfo("cs-CZ"));
            var text = new System.Text.StringBuilder(progress is not { Policy.Enabled: true } ? "Vypnuto" : "Zapnuto");
            text.Append("\nPoslední ověřená záloha  •  ").Append(last is { } l ? Local(l) : "zatím žádná");
            if (progress is { Policy.Enabled: true } p)
            {
                bool countReached = !AutomaticBackups.CountAllows(state, p, null);
                bool budgetReached = AutomaticBackups.CaptureLimit(state, p.Policy) <= 0;
                string? pause = state.Capture != null || state.Deleting != null ? "přerušená operace čeká na zotavení (Pokročilé možnosti)"
                    : AutomaticBackups.Blocked(state, p.Policy.Id) || p.NeedsDecision ? "čeká na vaše rozhodnutí (Pokročilé možnosti)"
                    : p.Failures >= 4 ? "opakované chyby, čeká na vaše rozhodnutí (Pokročilé možnosti)"
                    : AutomaticBackups.ClockAnomaly(p, now) ? "změnil se systémový čas, zkontrolujte jej"
                    : p.Hold is { } hold ? $"dosažen limit počtu nebo prostoru; další pokus nejdříve {Local(hold.Until)}. Starší zálohy se automaticky nemažou – místo můžete uvolnit tlačítkem Uvolnit starší automatické zálohy…"
                    : countReached || budgetReached ? "dosažen limit počtu nebo prostoru; další automatické zálohy se nevytvářejí. Starší zálohy se automaticky nemažou – místo můžete uvolnit tlačítkem Uvolnit starší automatické zálohy…"
                    : null;
                DateTimeOffset? next = p.Retry ?? (p.Verified is { } v ? v + TimeSpan.FromHours(p.Policy.Hours) : null);
                text.Append("\nDalší běh  •  ").Append(pause is not null ? "pozastaveno" : next is { } n && n > now ? Local(n) : "při nejbližší kontrole");
                if (pause is not null) text.Append("\nDůvod  •  ").Append(pause);
                else if (p.Failures > 0) text.Append($"\nPo chybě  •  pokus {p.Failures} ze 4");
            }
            if (state.Plans.Length > 1) text.Append($"\nPlánů v evidenci  •  {state.Plans.Length}; upravte je v Pokročilých možnostech.");
            return new(text.ToString(), progress?.Policy, true, state.Plans.Length);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
            InvalidOperationException or ArgumentException or System.Text.Json.JsonException or System.Security.SecurityException)
        {
            return new("Stav nelze přečíst. Zkontrolujte Pokročilé možnosti nebo diagnostiku.", null, true, 0);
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
