using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.XmlFeedExplorer;

namespace RadimHub.Shell;

/// <summary>
/// The local approval of the free text in the XML Feed Explorer backup (SPB-07E.5) as the manual V2 backup uses it: a review
/// of the exact snapshot, the approved fingerprint and the approval itself. The approval lives only on this computer; no
/// backup carries it and no restore writes it. SPB-V2-CLEANUP-00: selecting Synapse in the manual backup is the consent.
/// </summary>
internal sealed class SettingsXmlApproval(Func<CancellationToken, XmlBackupReview> review, Func<string?> approved, Action<string> approve)
{
    internal const string Pending = "Modul Synapse obsahuje volný text, který zatím nebyl schválen pro zálohu, nebo se od " +
        "schválení změnil.";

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

/// <summary>
/// The background timer of the automatic V2 backups in the production Shell (SPB-V2-CLEANUP: the only global scheduler; the
/// V1 schedule no longer runs). It checks shortly after the start and then periodically; <see cref="Managed"/> runs nothing
/// until the user created the V2 evidence and saved an enabled plan, and nothing during a restore.
/// </summary>
internal sealed class ShellBackupScheduler : IDisposable
{
    internal const string TaskName = "Automatické zálohování";
    private readonly System.Windows.Forms.Timer _timer = new();
    private bool _disposed;

    internal ShellBackupScheduler()
    {
        _timer.Tick += async (_, _) =>
        {
            _timer.Interval = (int)Interval.TotalMilliseconds;
            if (Managed is not { } managed || _disposed) return;
            try { await managed(); }
            catch (Exception error) when (error is not (OutOfMemoryException or StackOverflowException)) { }
            if (!_disposed) Changed?.Invoke();
        };
    }

    internal static TimeSpan FirstCheck { get; set; } = TimeSpan.FromSeconds(10);
    internal static TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// The background check of the automatic V2 backups (<c>V2Live.CheckScheduledAsync</c>), set by the production composition.
    /// </summary>
    internal Func<Task>? Managed { get; set; }

    /// <summary>Raised on the UI thread after each background check, so the home overview reads the evidence again.</summary>
    internal event Action? Changed;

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
            // Shown in the Shell's status bar: a short Czech summary, the details stay on the page of the automatic backups.
            int created = results.Local.Count(r => r.Outcome == LocalOutcome.Verified);
            return new WorkResult(success ? WorkState.Completed : WorkState.Failed,
                !success ? "zálohy V2 vyžadují pozornost (Nastavení › Zálohování › Automatické zálohy)."
                : created > 0 ? $"záloha V2 vytvořena a ověřena ({created})." : "žádná záloha V2 není splatná.");
        });
        await tasks.WaitForCompletionAsync(job).ConfigureAwait(false);
        return results ?? new([new(Guid.Empty, LocalOutcome.Uncertain)], RetentionStatus.Uncertain, []);
    }

    /// <summary>Starts the periodic checks; call on the UI thread after the Shell is shown.</summary>
    internal void Start()
    {
        if (_disposed) return;
        _timer.Interval = Math.Max(1, (int)FirstCheck.TotalMilliseconds);
        _timer.Start();
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Dispose();
    }
}
