using RadimHub.Contracts;

namespace RadimHub.Core;

/// <summary>Outcome of closing a module tab: closed, or refused with the reason and the running work that kept it open.</summary>
/// <summary>
/// Outcome of a tab close. <see cref="Closed"/> means the working context is no longer available, so the tab goes away.
/// <see cref="Faulted"/> marks a close whose release failed after the module had agreed: the context is gone but its cleanup
/// did not finish, the module stays unavailable until the application restarts and <see cref="Reason"/> explains it.
/// </summary>
public sealed record ModuleCloseResult(bool Closed, string? Reason, IReadOnlyList<WorkInfo> RunningWork, bool Faulted = false)
{
    public static ModuleCloseResult Done { get; } = new(true, null, []);
    public static ModuleCloseResult Failed(string module, Exception error) => new(true,
        $"Modul {module} se nepodařilo bezpečně zavřít: {error.Message} Jeho záložka se zavřela a do restartu RadimNexusu " +
        "ho nelze znovu otevřít. Uložená data zůstávají beze změny; úklid modulu dokončí ukončení aplikace.", [], Faulted: true);
    public static ModuleCloseResult Refused(string reason) => new(false, reason, []);
    public static ModuleCloseResult Busy(string module, WorkInfo[] work) => new(false,
        $"Modul {module} má rozpracované úlohy ({string.Join(", ", work.Select(item => item.Name))}). " +
        "Zavřete ho po jejich dokončení, nebo je nejdřív zrušte v modulu. Úlohy se kvůli zavření záložky nepřerušují.", work);
}

public sealed class ModuleHost : IDisposable
{
    private readonly Dictionary<string, IModule> _modules;
    // Modules initialized at least once: all of them take part in the shutdown, even after their tab closed.
    private readonly HashSet<string> _initialized = [];
    // Modules with an open working context (RN-02.1): opened and not closed from their tab since.
    private readonly HashSet<string> _open = [];
    private readonly Dictionary<string, Task> _closing = new(StringComparer.Ordinal);
    // Modules whose release failed after they agreed to close: never opened again in this session, still shut down.
    private readonly HashSet<string> _faulted = [];
    private readonly HubPaths _paths;
    private readonly ITaskService _tasks;
    private readonly CancellationTokenSource _lifetime = new();
    private bool _disposed;
    private bool _stopping;
    private Task? _shutdown;
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> _shutdownErrors = new();
    public string? ShutdownError => _shutdownErrors.IsEmpty ? null : string.Join(Environment.NewLine, _shutdownErrors);
    public bool CanDispose => (_tasks is not TaskService service || service.IsQuiescent) &&
        (_shutdown is null ? _initialized.Count == 0 : _shutdown.IsCompletedSuccessfully);
    public IReadOnlyList<ModuleInfo> Available => _modules.Values.Select(module => module.Info).ToArray();
    public string? ActiveId { get; private set; }
    public event Action<string>? ActivationRequested;
    public ModuleHost(IEnumerable<IModule> modules, HubPaths paths, ITaskService tasks)
    {
        _paths = paths; _tasks = tasks;
        _modules = modules.ToDictionary(module => module.Info.Id, StringComparer.Ordinal);
        foreach (IModule module in _modules.Values)
            if (module is IModuleActivationSource source)
                source.ActivationRequested += (_, _) => { if (!_stopping && !_disposed) ActivationRequested?.Invoke(module.Info.Id); };
        if (_modules.Values.Any(module => module.Info.ApiVersion != ModuleApi.Version))
            throw new InvalidOperationException("Nekompatibilní API modulu.");
    }
    public UserControl Open(string id)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_stopping) throw new InvalidOperationException("Aplikace se ukončuje.");
        IModule module = _modules[id];
        if (_faulted.Contains(id))
            throw new InvalidOperationException($"Modul {module.Info.Name} se při zavření záložky nepodařilo bezpečně ukončit. " +
                "Znovu ho lze otevřít po restartu RadimNexusu.");
        if (_open.Add(id))
        {
            bool first = _initialized.Add(id);
            try
            {
                string directory = _paths.ModuleDirectory(id);
                Directory.CreateDirectory(directory);
                module.Initialize(new(directory, _tasks, _lifetime.Token));
            }
            catch { _open.Remove(id); if (first) _initialized.Remove(id); throw; }
        }
        ActiveId = id;
        return module.Screen;
    }
    public void Home() => ActiveId = null;
    /// <summary>True while the working context of the module is being closed from its tab.</summary>
    public bool IsClosing(string id) => _closing.ContainsKey(id);
    /// <summary>True when the module has an open working context (it was opened and not closed since).</summary>
    public bool IsOpen(string id) => _open.Contains(id);
    /// <summary>True when the module's release failed during a tab close; it cannot open again until a restart.</summary>
    public bool IsFaulted(string id) => _faulted.Contains(id);
    /// <summary>Display names of the modules whose release failed during a tab close in this session; empty when none.</summary>
    public IReadOnlyList<string> FaultedModules => [.. _modules.Values.Where(module => _faulted.Contains(module.Info.Id))
        .Select(module => module.Info.Name)];

    /// <summary>
    /// Closes the working context of an open module (RN-02.1). Refuses, changing nothing, while a task of the module runs
    /// or when the module's own preparation refuses. <paramref name="prepared"/> runs on success before the context is
    /// released, so the caller can hide the screen first. A module without <see cref="IModuleWorkspaceClose"/> keeps its
    /// instance and screen; only the tab closes. The module object and its services are never disposed here.
    /// </summary>
    public async Task<ModuleCloseResult> CloseAsync(string id, Action? prepared = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        IModule module = _modules[id];
        if (_stopping) return ModuleCloseResult.Refused("Aplikace se ukončuje.");
        if (_closing.ContainsKey(id)) return ModuleCloseResult.Refused($"Modul {module.Info.Name} se právě zavírá.");
        if (!_open.Contains(id)) { prepared?.Invoke(); if (ActiveId == id) ActiveId = null; return ModuleCloseResult.Done; }
        if (Running(id) is { Length: > 0 } running) return ModuleCloseResult.Busy(module.Info.Name, running);
        if (module is not IModuleWorkspaceClose workspace)
        {
            prepared?.Invoke();
            if (ActiveId == id) ActiveId = null;
            return ModuleCloseResult.Done;
        }
        var preparing = new TaskCompletionSource();
        _closing[id] = preparing.Task;
        try
        {
            string? reason = await workspace.PrepareCloseAsync();
            if (reason is not null) return ModuleCloseResult.Refused(reason);
            if (_stopping) return ModuleCloseResult.Refused("Aplikace se ukončuje.");
            // Work started while the module prepared (it may have saved) keeps the context open as well.
            if (Running(id) is { Length: > 0 } late) return ModuleCloseResult.Busy(module.Info.Name, late);
            prepared?.Invoke();
            try { await workspace.CloseAsync(); }
            catch (Exception error)
            {
                // The module agreed and began releasing its context: it may be partly stopped, so it must not be shown
                // again. It stays initialized, so the application shutdown still runs its cleanup and decides whether
                // the application can end safely.
                _open.Remove(id);
                _faulted.Add(id);
                if (ActiveId == id) ActiveId = null;
                return ModuleCloseResult.Failed(module.Info.Name, error);
            }
            _open.Remove(id);
            if (ActiveId == id) ActiveId = null;
            return ModuleCloseResult.Done;
        }
        finally { _closing.Remove(id); preparing.TrySetResult(); }
    }
    private WorkInfo[] Running(string id) =>
        _tasks.Snapshot.Where(work => work.ModuleId == id && work.State == WorkState.Running).ToArray();
    public void ApplyTheme(HubTheme theme)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_stopping) return;
        foreach (IModule module in _modules.Values) module.ApplyTheme(theme);
    }
    public async Task<bool> ShutdownAsync(TimeSpan timeout)
    {
        _stopping = true;
        _shutdown ??= StopAsync();
        try
        {
            await _shutdown.WaitAsync(timeout);
            return true;
        }
        catch (TimeoutException)
        {
            // Only this caller's wait expires. The original cleanup task keeps running.
            return false;
        }
        catch (Exception exception)
        { System.Diagnostics.Debug.WriteLine(exception); return false; }
    }
    private async Task CancelLifetimeAsync()
    {
        try { await _lifetime.CancelAsync().ConfigureAwait(false); }
        catch (Exception exception)
        {
            _shutdownErrors.Enqueue("Zrušení životnosti modulů selhalo: " + exception.Message);
            throw;
        }
    }
    private async Task StopAsync()
    {
        // A tab close in progress ends first; the module's own shutdown then finds its released context.
        try { await Task.WhenAll(_closing.Values.ToArray()); }
        catch (Exception exception) { _shutdownErrors.Enqueue("Zavření modulu selhalo: " + exception.Message); }
        Task lifetimeCancellation = CancelLifetimeAsync();
        // Invoke every shutdown independently, even if one module throws synchronously.
        Task[] stops = _modules.Values.Select(async module =>
        {
            if (!_initialized.Contains(module.Info.Id)) return;
            try
            {
                // Work is already canceled separately. Cleanup must run to completion.
                await module.ShutdownAsync(CancellationToken.None);
            }
            catch (OperationCanceledException exception)
            {
                _shutdownErrors.Enqueue($"Modul „{module.Info.Name}“ přerušil cleanup: {exception.Message}");
                throw;
            }
            catch (Exception exception)
            {
                _shutdownErrors.Enqueue($"Cleanup modulu „{module.Info.Name}“ selhal: {exception.Message}");
                throw;
            }
        }).ToArray();
        Task all = Task.WhenAll(stops.Append(lifetimeCancellation));
        // Observe late failure even when the caller has already stopped waiting.
        _ = all.ContinueWith(task => { _ = task.Exception; }, TaskScheduler.Default);
        await all;
    }
    public void Dispose()
    {
        if (_disposed) return;
        if (!CanDispose) throw new InvalidOperationException("Moduly nelze uvolnit před dokončením úloh a ukončování.");
        _disposed = true;
        try
        {
            foreach (IModule module in _modules.Values)
            {
                try { module.Dispose(); }
                catch (Exception exception) { System.Diagnostics.Debug.WriteLine(exception); }
            }
        }
        finally { _lifetime.Dispose(); }
    }
}
