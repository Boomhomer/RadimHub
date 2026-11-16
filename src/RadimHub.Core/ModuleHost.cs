using RadimHub.Contracts;

namespace RadimHub.Core;

public sealed class ModuleHost : IDisposable
{
    private readonly Dictionary<string, IModule> _modules;
    private readonly HashSet<string> _initialized = [];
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
        if (_initialized.Add(id))
        {
            try
            {
                string directory = _paths.ModuleDirectory(id);
                Directory.CreateDirectory(directory);
                module.Initialize(new(directory, _tasks, _lifetime.Token));
            }
            catch { _initialized.Remove(id); throw; }
        }
        ActiveId = id;
        return module.Screen;
    }
    public void Home() => ActiveId = null;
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
