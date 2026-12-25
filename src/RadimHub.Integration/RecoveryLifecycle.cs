using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Restore;

namespace RadimHub.Integration;

public static class RecoveryStartup
{
    public static string LocalRoot(HubPaths paths) => Path.Combine(paths.Root, "Recovery");

    /// <summary>SPB-07A has no production adapters. Preserve evidence and keep editors closed if recovery is needed.</summary>
    public static void CheckInactiveProduction(HubPaths paths) => RestoreGate.RequireNoPendingRecovery(LocalRoot(paths));

    public static (RestoreResult Result, T? Host) Start<T>(RecoveryLifecycle recovery, Func<T> createHost) where T : class
    {
        var result = recovery.RecoverBeforeEditors();
        return (result, result.RequiresRecovery ? null : createHost());
    }
}

public interface IRestoreEditors
{
    /// <summary>Freeze editor actions. Return null if a draft has not already been explicitly resolved by the user.</summary>
    IRestoreEditorFreeze? TryFreeze(IReadOnlyCollection<string> componentIds);
}

public interface IRestoreEditorFreeze : IDisposable
{
    /// <summary>Close the host through its no-save shutdown path. Never start another process here.</summary>
    Task<bool> CloseWithoutSavingAsync();

    /// <summary>
    /// Completes when the frozen editors have finished or canceled the work they accepted before the freeze and released
    /// their stores, coordination locks and connections (SPB-07D.5). A fault, or no completion within the drain timeout,
    /// refuses the restore before any store changes. Editors without own background work complete at once.
    /// </summary>
    Task Drained => Task.CompletedTask;
}

public sealed class RecoveryLifecycle
{
    /// <summary>
    /// TaskService owner of the task that drives <see cref="ApplyAsync"/>. It lies outside the component ID space
    /// (':' is not a valid component character), so pausing the restored components never waits for the controller.
    /// </summary>
    public const string ControlOwnerId = "restore:control";

    private readonly object _state = new();
    private readonly RestoreGate _gate;
    private readonly RestoreCoordinator _restore;
    private readonly TaskService _tasks;
    private readonly bool _registered;
    private readonly bool _applyEnabled;
    private bool _started, _blocked, _operating, _restartRequired, _closing;
    private IRestoreEditorFreeze? _restartEditors;

    public RecoveryLifecycle(RestoreGate gate, ComponentRegistry registry, IReadOnlyCollection<string> requiredIds,
        TaskService tasks, bool enableRestore = false)
    {
        _gate = gate;
        _tasks = tasks;
        _registered = registry.IsComplete(requiredIds);
        _applyEnabled = enableRestore && _registered;
        Planner = new(new BackupEngine(registry.Backups), registry.Targets, registry.RestorePlanners);
        _restore = new(gate, Planner);
    }

    public RestorePlanner Planner { get; }
    internal RestoreGate Gate => _gate;
    internal RestoreCoordinator Coordinator => _restore;
    public bool CanRestore { get { lock (_state) return _started && _applyEnabled && !_blocked && !_operating && !_restartRequired; } }

    internal RestoreResult RecoverBeforeEditors()
    {
        lock (_state)
        {
            if (_started) throw new InvalidOperationException("Startovní zotavení už proběhlo.");
            RestoreResult result;
            try
            {
                if (_registered) result = _restore.Recover();
                else
                {
                    using var lease = _gate.EnterWriter();
                    result = new(RestoreOutcome.Clean);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                result = new(RestoreOutcome.Blocked, Failure: error);
            }
            _blocked = result.RequiresRecovery;
            _started = result.Outcome != RestoreOutcome.Deferred;
            return result;
        }
    }

    /// <summary>Acquire before taking any store lock. Every participating writer must hold this through publication.</summary>
    public IDisposable EnterWriter()
    {
        RequireWritable();
        // The gate may wait a bounded time for an exclusive phase; never under the state lock. A restore that starts
        // meanwhile is seen by the second check, and its exclusive entry waits for this lease to be released.
        var lease = _gate.EnterWriter();
        try { RequireWritable(); }
        catch { lease.Dispose(); throw; }
        return lease;
    }

    private void RequireWritable()
    {
        lock (_state)
            if (!_started || _blocked || _operating || _restartRequired)
                throw new IOException("Zápisy jsou zablokované stavem obnovy.");
    }

    // SPB-V2-CLEANUP: the V1 plan entry is internal (qualification tests); production applies V2 plans through the generic flow.
    internal Task<RestoreResult> ApplyAsync(RestorePlan plan, string confirmedHash, IRestoreEditors editors,
        TimeSpan drainTimeout, CancellationToken token = default)
    {
        if (!plan.CanApply || !plan.ConfirmationHash.Equals(confirmedHash, StringComparison.Ordinal))
            throw new InvalidOperationException("Obnova vyžaduje potvrzený plán bez otevřených konfliktů.");
        var ids = plan.Preview.Select(item => item.ComponentId).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return ApplyAsync(ids, editors, drainTimeout, (restore, ct) => restore.Apply(plan, confirmedHash, ct), result => result, token);
    }

    /// <summary>
    /// SPB-V2-ACTIVATE-RELEASE: the one restore flow of this lifecycle for V1 and V2 plans. The editors of
    /// <paramref name="componentIds"/> are frozen, their tasks paused and drained under one limit, then
    /// <paramref name="apply"/> runs on this lifecycle's coordinator (the shared writer gate). A commit or a block keeps the
    /// editors frozen and every writer closed for the rest of the session; anything else releases them again.
    /// </summary>
    internal async Task<T> ApplyAsync<T>(IReadOnlyCollection<string> componentIds, IRestoreEditors editors,
        TimeSpan drainTimeout, Func<RestoreCoordinator, CancellationToken, T> apply, Func<T, RestoreResult> outcome,
        CancellationToken token = default)
    {
        lock (_state)
        {
            if (!CanRestore) throw new InvalidOperationException("Obnova není dostupná.");
            _operating = true;
        }
        IRestoreEditorFreeze? frozen = null;
        TaskService.ModuleTaskPause? pause = null;
        try
        {
            token.ThrowIfCancellationRequested();
            var ids = componentIds.ToArray();
            frozen = editors.TryFreeze(Array.AsReadOnly(ids));
            if (frozen is null) throw new OperationCanceledException("Otevřený koncept nebyl vyřešen.");
            pause = _tasks.PauseModules(ids);
            // Shell tasks and the editors' own work (a module scheduler, its watchers and sessions) drain under one limit.
            await Task.WhenAll(pause.Completion, frozen.Drained).WaitAsync(drainTimeout);
            token.ThrowIfCancellationRequested();
            var applied = await Task.Run(() => apply(_restore, token), token);
            var result = outcome(applied);
            lock (_state)
            {
                _blocked = result.RequiresRecovery;
                _restartRequired = result.Outcome == RestoreOutcome.Committed;
                if (_restartRequired || _blocked)
                {
                    _restartEditors = frozen;
                    frozen = null;
                    // This session must not restart affected work after a commit or a block.
                    pause = null;
                }
            }
            return applied;
        }
        finally
        {
            // After a restore that was not applied: task admission resumes first, then the restore state lets writers in
            // again, and only then are the editors released. A module that reopens its stores, or a new instance that
            // initializes, can start its tasks and write at once instead of meeting a writer block that is about to end.
            // After a commit or a block, frozen is null and the writers stay blocked.
            try { pause?.Dispose(); }
            finally
            {
                lock (_state) _operating = false;
                frozen?.Dispose();
            }
        }
    }

    public async Task<bool> CloseForRestartAsync()
    {
        IRestoreEditorFreeze frozen;
        lock (_state)
        {
            if (!_restartRequired || _operating || _closing || _restartEditors is not { } current) return false;
            frozen = current;
            _closing = true;
        }
        try
        {
            if (!await frozen.CloseWithoutSavingAsync()) return false;
            lock (_state) _restartEditors = null;
            frozen.Dispose();
            return true;
        }
        finally { lock (_state) _closing = false; }
    }
}

public static class RestorePresentation
{
    public static WorkResult Outcome(RestoreResult result) => result.Outcome switch
    {
        RestoreOutcome.Committed => new(WorkState.Completed, "Committed · obnova dokončena."),
        RestoreOutcome.RolledBack when result.Failure is OperationCanceledException =>
            new(WorkState.Canceled, "RolledBack · obnova byla zrušena a původní data byla obnovena."),
        RestoreOutcome.RolledBack => new(WorkState.Failed, "RolledBack · původní data byla obnovena."),
        RestoreOutcome.Blocked => new(WorkState.Failed, "Blocked · další zápisy jsou zablokované. Evidence obnovy vyžaduje kontrolu."),
        RestoreOutcome.Deferred => new(WorkState.Failed, "Zotavení je dočasně nedostupné. Další zápisy jsou zablokované. Zotavení lze opakovat při startu."),
        _ when result.Failure is OperationCanceledException => Canceled,
        _ when result.Failure is not null => new(WorkState.Failed, "Obnovu nebylo možné zahájit."),
        _ => new(WorkState.Completed, "Operace nevytvořila změny.")
    };

    public static WorkResult Canceled { get; } = new(WorkState.Canceled, "Obnova byla bezpečně ukončena po zrušení.");
}
