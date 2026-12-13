using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.XmlFeedExplorer;

namespace RadimHub.Shell;

/// <summary>
/// The local approval of the free text in the XML Feed Explorer backup (SPB-07E.5) as the Settings pages and the scheduler
/// use it: a review of the exact snapshot, the approved fingerprint and the approval itself. The approval lives only on this
/// computer; no backup carries it and no restore writes it.
/// </summary>
internal sealed class SettingsXmlApproval(Func<CancellationToken, XmlBackupReview> review, Func<string?> approved, Action<string> approve)
{
    internal const string Pending = "Modul Synapse obsahuje volný text, který zatím nebyl schválen pro zálohu, nebo se od " +
        "schválení změnil.";
    internal const string Where = "Obsah zkontrolujete a schválíte v Nastavení › Zálohování › Ruční záloha.";

    internal static SettingsXmlApproval Production(string xmlDirectory, XmlBackupApprovalStore store) =>
        new(token => XmlFeedExplorerBackup.Review(xmlDirectory, token), store.Approved, store.Approve);

    /// <summary>Raised on the UI thread after a new approval was saved.</summary>
    internal event Action? Changed;

    /// <summary>Reads the configuration; run it off the UI thread.</summary>
    internal XmlBackupReview Review(CancellationToken token) => review(token);

    /// <summary>True when the reviewed snapshot holds free text and its exact fingerprint is not the approved one.</summary>
    internal bool NeedsApproval(XmlBackupReview reviewed) =>
        reviewed.Text.Count != 0 && !reviewed.Fingerprint.Equals(approved(), StringComparison.Ordinal);

    /// <summary>
    /// Approves exactly the reviewed fingerprint through the shared writer gate, off the UI thread. Call on the UI thread;
    /// <see cref="Changed"/> is raised there.
    /// </summary>
    internal async Task ApproveAsync(XmlBackupReview reviewed)
    {
        string fingerprint = reviewed.Fingerprint;
        await Task.Run(() => approve(fingerprint));
        Changed?.Invoke();
    }

    /// <summary>The XML export refused a backup because its free text is not approved for the exact snapshot.</summary>
    internal static bool IsRequired(Exception error) => error is BackupExportException
    {
        ComponentId: BackupComponentIds.XmlFeedExplorer, InnerException: InvalidDataException { Message: "XmlBackupReviewRequired" }
    };
}

internal enum ScheduledCheckStatus { Unavailable, Disabled, NotDue, Busy, ApprovalRequired, Created, Failed, StateUnreadable }

internal sealed record ScheduledCheck(ScheduledCheckStatus Status, string Detail);

/// <summary>
/// The automatic backups of the production Shell (SPB-07E.5). A WinForms timer checks the local plan shortly after the
/// start and then periodically; a task appears in the status bar only when a backup is due. While a restore runs, after
/// a committed restore or with writers blocked, no check starts. When the XML free text waits for approval, the backup is
/// not created and the status bar says so once per pending content; the Settings page keeps the notice. An unreadable record
/// of the automatic backups stops them the same way until the file is fixed; nothing rewrites or removes it (SPB-09).
/// </summary>
internal sealed class ShellBackupScheduler : IDisposable
{
    internal const string TaskName = "Automatické zálohování";
    private readonly BackupScheduleStore _store;
    private readonly AutomaticBackups _backups;
    private readonly BackupRegistry _registry;
    private readonly SettingsXmlApproval _approval;
    private readonly TaskService _tasks;
    private readonly Func<bool> _canRun;
    private readonly System.Windows.Forms.Timer _timer = new();
    private string? _announced;
    private bool _checking, _disposed, _stateAnnounced;

    internal ShellBackupScheduler(BackupScheduleStore store, AutomaticBackups backups, BackupRegistry registry,
        SettingsXmlApproval approval, TaskService tasks, Func<bool> canRun)
    {
        _store = store;
        _backups = backups;
        _registry = registry;
        _approval = approval;
        _tasks = tasks;
        _canRun = canRun;
        _timer.Tick += async (_, _) =>
        {
            _timer.Interval = (int)Interval.TotalMilliseconds;
            await CheckAsync(manual: false);
            // SPB-V2-ACTIVATE-RELEASE: the automatic V2 backups of their own evidence, after the V1 check and never with it.
            if (Managed is { } managed && !_disposed)
            {
                try { await managed(); }
                catch (Exception error) when (error is not (OutOfMemoryException or StackOverflowException)) { }
            }
        };
        approval.Changed += () =>
        {
            _announced = null;
            if (Notice != NoticeText) return;
            Notice = null;
            Changed?.Invoke();
        };
    }

    internal static TimeSpan FirstCheck { get; set; } = TimeSpan.FromSeconds(10);
    internal static TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(15);

    internal BackupScheduleStore Store => _store;

    /// <summary>
    /// SPB-V2-ACTIVATE-RELEASE: the background check of the automatic V2 backups, run by the timer after each V1 check. It
    /// runs nothing until the user created the V2 evidence and saved an enabled plan; set by the production composition.
    /// </summary>
    internal Func<Task>? Managed { get; set; }

    // The managed cycle of one profile as a tracked task: the production V2 composition (V2Live) and the isolated tests.
    internal static async Task<ManagedBatch> CheckManagedAsync(AutomaticBackups backups,
        Guid profile, TaskService tasks, Func<bool> canRun, Guid? runNow = null,
        IManagedCoverage? coverage = null, Func<LocalBackupIdentity, string?>? destination = null)
    {
        if (!canRun()) return new([new(Guid.Empty, LocalOutcome.NeedsDecision)], RetentionStatus.Blocked, []);
        ManagedBatch? results = null;
        var job = tasks.StartTracked(BackupComponentIds.Shell, TaskName, async (token, _) =>
        {
            results = await backups.CheckManagedAsync(profile, runNow, token, coverage, destination).ConfigureAwait(false);
            int blocked = results.BlockedPlans.Length + results.BlockedTransfers.Length;
            bool success = blocked == 0 && results.Local.All(r => r.Outcome is LocalOutcome.Skipped or LocalOutcome.Verified or LocalOutcome.Warning)
                && results.Retention is RetentionStatus.Satisfied or RetentionStatus.NotRequested
                && results.External.All(r => r.Outcome == MirrorState.Verified);
            // Shown in the Shell's status bar: a short Czech summary, the details stay on the page of the automatic V2 backups.
            int created = results.Local.Count(r => r.Outcome == LocalOutcome.Verified);
            return new WorkResult(success ? WorkState.Completed : WorkState.Failed,
                !success ? "zálohy V2 vyžadují pozornost (Nastavení › Zálohování › Automatické zálohy V2)."
                : created > 0 ? $"záloha V2 vytvořena a ověřena ({created})." : "žádná záloha V2 není splatná.");
        });
        await tasks.WaitForCompletionAsync(job).ConfigureAwait(false);
        return results ?? new([new(Guid.Empty, LocalOutcome.Uncertain)], RetentionStatus.Uncertain, []);
    }

    /// <summary>
    /// The pending approval notice or the unreadable record notice, or null. Raised through <see cref="Changed"/> on the UI thread.
    /// </summary>
    internal string? Notice { get; private set; }
    internal ScheduledCheck? Last { get; private set; }
    internal event Action? Changed;

    /// <summary>Starts the periodic checks; call on the UI thread after the Shell is shown.</summary>
    internal void Start()
    {
        if (_disposed) return;
        _timer.Interval = Math.Max(1, (int)FirstCheck.TotalMilliseconds);
        _timer.Start();
    }

    /// <summary>
    /// One check on the UI thread: load the plan, test the term without a lock, check the XML approval and run the backup
    /// as a tracked task. A manual check announces a pending approval or an unreadable record again; a periodic one only once.
    /// Never throws: the timer and the Settings page call it from the UI thread, so an unexpected error becomes a failed check.
    /// </summary>
    internal async Task<ScheduledCheck> CheckAsync(bool manual)
    {
        if (_checking) return Report(ScheduledCheckStatus.Busy, "Kontrola automatické zálohy už probíhá.");
        if (_disposed || !_canRun()) return Report(ScheduledCheckStatus.Unavailable, "Automatické zálohování je během obnovy pozastavené.");
        _checking = true;
        try { return await CheckCoreAsync(manual); }
        catch (Exception error) when (error is not (OutOfMemoryException or StackOverflowException))
        {
            return Report(ScheduledCheckStatus.Failed, "Kontrolu automatické zálohy se nepodařilo dokončit.");
        }
        finally { _checking = false; }
    }

    private async Task<ScheduledCheck> CheckCoreAsync(bool manual)
    {
        BackupSchedule schedule;
        IReadOnlyList<string> selection;
        try { (schedule, selection) = _store.Load().Resolve(_registry); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return Report(ScheduledCheckStatus.Failed, "Plán automatických záloh nelze načíst.");
        }
        if (!schedule.Enabled) return Report(ScheduledCheckStatus.Disabled, "Plán automatických záloh je vypnutý.", clear: true);
        bool due;
        try { due = await Task.Run(() => _backups.IsDue(schedule)); }
        catch (Exception error) when (AutomaticBackups.IsUnreadableRecord(error)) { return StateUnreadable(manual || !_stateAnnounced); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { due = true; }
        StateReadable();
        if (!due) return Report(ScheduledCheckStatus.NotDue, "Termín automatické zálohy zatím nenastal.");

        if (selection.Contains(BackupComponentIds.XmlFeedExplorer, StringComparer.OrdinalIgnoreCase))
        {
            XmlBackupReview? reviewed = null;
            // A review that cannot read the catalog now leaves the decision to the export, which reports its own error.
            try { reviewed = await Task.Run(() => _approval.Review(CancellationToken.None)); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { }
            if (reviewed is not null && _approval.NeedsApproval(reviewed))
                return ApprovalRequired(manual || !reviewed.Fingerprint.Equals(_announced, StringComparison.Ordinal)
                    ? reviewed.Fingerprint : null);
        }
        if (!_canRun()) return Report(ScheduledCheckStatus.Unavailable, "Automatické zálohování je během obnovy pozastavené.");
        return await RunAsync(schedule, selection);
    }

    private async Task<ScheduledCheck> RunAsync(BackupSchedule schedule, IReadOnlyList<string> selection)
    {
        var completion = new TaskCompletionSource<ScheduledCheck>(TaskCreationOptions.RunContinuationsAsynchronously);
        Guid job;
        try
        {
            job = _tasks.StartTracked(BackupComponentIds.Shell, TaskName, async (token, _) =>
            {
                // Every outcome completes the check, so the scheduler never waits for a task that already ended.
                var check = new ScheduledCheck(ScheduledCheckStatus.Failed, "Automatickou zálohu se nepodařilo vytvořit.");
                try { check = Present(await _backups.RunIfDueAsync(schedule, selection, token).ConfigureAwait(false)); }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    check = new(ScheduledCheckStatus.Failed, "Automatické zálohování bylo zrušeno.");
                    return new(WorkState.Canceled, check.Detail);
                }
                catch (Exception error) when (SettingsXmlApproval.IsRequired(error))
                {
                    check = new(ScheduledCheckStatus.ApprovalRequired, NoticeText);
                }
                catch (Exception error) when (AutomaticBackups.IsUnreadableRecord(error))
                {
                    check = new(ScheduledCheckStatus.StateUnreadable, StateNoticeText);
                }
                catch (Exception error) when (error is not (OutOfMemoryException or StackOverflowException)) { }
                finally { completion.TrySetResult(check); }
                return new(check.Status is ScheduledCheckStatus.Created ? WorkState.Completed : WorkState.Failed, check.Detail);
            });
        }
        catch (InvalidOperationException)
        {
            // Task admission of the Shell is paused by a restore or the application is closing.
            return Report(ScheduledCheckStatus.Unavailable, "Automatické zálohování je během obnovy pozastavené.");
        }
        var result = await completion.Task;
        await _tasks.WaitForCompletionAsync(job);
        if (result.Status == ScheduledCheckStatus.ApprovalRequired)
        {
            // The export refused after the review passed: the content changed in between. Already announced by the task.
            _announced = null;
            Notice = NoticeText;
        }
        else if (result.Status == ScheduledCheckStatus.StateUnreadable)
        {
            // The record became unreadable after the term check; the failed task already announced it.
            _stateAnnounced = true;
            Notice = StateNoticeText;
        }
        else if (result.Status == ScheduledCheckStatus.Created) Notice = null;
        Last = result;
        Changed?.Invoke();
        return result;
    }

    private static ScheduledCheck Present(ScheduledBackupResult result) => result.Status switch
    {
        ScheduledBackupStatus.Disabled => new(ScheduledCheckStatus.Disabled, "Plán automatických záloh je vypnutý."),
        ScheduledBackupStatus.NotDue => new(ScheduledCheckStatus.NotDue, "Termín automatické zálohy zatím nenastal."),
        ScheduledBackupStatus.Busy => new(ScheduledCheckStatus.Busy, "Jiné automatické zálohování právě probíhá."),
        _ when result.ExternalError is not null =>
            new(ScheduledCheckStatus.Created, "Automatická záloha byla ověřena. Externí kopii se nepodařilo ověřit."),
        _ when result.ExternalPath is not null => new(ScheduledCheckStatus.Created, "Automatická záloha i externí kopie byly ověřeny."),
        _ => new(ScheduledCheckStatus.Created, "Automatická záloha byla ověřena.")
    };

    internal const string NoticeText = "Automatická záloha neproběhla: " + SettingsXmlApproval.Pending + " " + SettingsXmlApproval.Where;

    internal const string StateNoticeText = "Automatické zálohy se nevytvářejí: evidenci automatických záloh (automatic-state.json " +
        "ve složce Backups\\Automatic) nelze přečíst. Je poškozená, nebo ji zapsala novější verze RadimNexusu. Existující zálohy " +
        "zůstaly beze změny a RadimNexus evidenci sám nepřepíše ani nesmaže. Soubor přesuňte mimo tuto složku a použijte " +
        "Zkontrolovat termín; dřívější automatické zálohy pak zůstanou jako běžné soubory mimo automatické mazání.";

    private ScheduledCheck StateUnreadable(bool announce)
    {
        if (announce)
        {
            try
            {
                // One failed task in the status bar until the record is readable again, so a periodic check does not repeat it.
                _tasks.StartTracked(BackupComponentIds.Shell, TaskName,
                    (_, _) => Task.FromResult(new WorkResult(WorkState.Failed, StateNoticeText)));
                _stateAnnounced = true;
            }
            catch (InvalidOperationException) { }
        }
        Notice = StateNoticeText;
        Last = new ScheduledCheck(ScheduledCheckStatus.StateUnreadable, StateNoticeText);
        Changed?.Invoke();
        return Last;
    }

    private void StateReadable()
    {
        _stateAnnounced = false;
        if (Notice == StateNoticeText) Notice = null;
    }

    private ScheduledCheck ApprovalRequired(string? announce)
    {
        var check = new ScheduledCheck(ScheduledCheckStatus.ApprovalRequired, NoticeText);
        if (announce is not null)
        {
            try
            {
                // One failed task in the status bar per pending content, so a periodic check does not repeat it.
                _tasks.StartTracked(BackupComponentIds.Shell, TaskName,
                    (_, _) => Task.FromResult(new WorkResult(WorkState.Failed, NoticeText)));
                _announced = announce;
            }
            catch (InvalidOperationException) { }
        }
        Notice = NoticeText;
        Last = check;
        Changed?.Invoke();
        return check;
    }

    private ScheduledCheck Report(ScheduledCheckStatus status, string detail, bool clear = false)
    {
        var check = new ScheduledCheck(status, detail);
        if (clear) Notice = null;
        Last = check;
        Changed?.Invoke();
        return check;
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Dispose();
    }
}
