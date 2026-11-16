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
    private readonly CancellationTokenSource _shutdownCancellation = new();
    private Task? _shutdownCancellationWork;
    public bool CanDispose => (_tasks is not TaskService service || service.IsQuiescent) &&
        (_initialized.Count == 0 || _shutdown?.IsCompletedSuccessfully == true) &&
        (_shutdownCancellationWork is null || _shutdownCancellationWork.IsCompleted);
    public IReadOnlyList<ModuleInfo> Available => _modules.Values.Select(module => module.Info).ToArray();
    public string? ActiveId { get; private set; }
    public ModuleHost(IEnumerable<IModule> modules, HubPaths paths, ITaskService tasks)
    {
        _paths = paths; _tasks = tasks;
        _modules = modules.ToDictionary(module => module.Info.Id, StringComparer.Ordinal);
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
            if (_shutdownCancellationWork is not null) await _shutdownCancellationWork.WaitAsync(timeout);
            return true;
        }
        catch (TimeoutException)
        {
            _shutdownCancellationWork ??= CancelShutdownAsync();
            return false;
        }
        catch (Exception exception)
        { System.Diagnostics.Debug.WriteLine(exception); return false; }
    }
    private async Task CancelShutdownAsync()
    {
        try { await _shutdownCancellation.CancelAsync().ConfigureAwait(false); }
        catch (Exception exception) { System.Diagnostics.Debug.WriteLine(exception); }
    }
    private async Task StopAsync()
    {
        Task lifetimeCancellation = _lifetime.CancelAsync();
        // Invoke every shutdown independently, even if one module throws synchronously.
        Task[] stops = _modules.Values.Select(async module =>
        {
            if (_initialized.Contains(module.Info.Id)) await module.ShutdownAsync(_shutdownCancellation.Token);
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
        finally { _lifetime.Dispose(); _shutdownCancellation.Dispose(); }
    }
}
