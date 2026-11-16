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
        foreach (IModule module in _modules.Values) module.ApplyTheme(theme);
    }
    public Task ShutdownAsync(TimeSpan timeout) => _shutdown ??= StopAsync(timeout);
    private async Task StopAsync(TimeSpan timeout)
    {
        _stopping = true;
        _lifetime.Cancel();
        using var deadline = new CancellationTokenSource(timeout);
        // Invoke every shutdown independently, even if one module throws synchronously.
        Task[] stops = _modules.Values.Select(async module =>
        {
            if (_initialized.Contains(module.Info.Id)) await module.ShutdownAsync(deadline.Token);
        }).ToArray();
        Task all = Task.WhenAll(stops);
        try { await all.WaitAsync(deadline.Token); }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        { _ = all.ContinueWith(task => { _ = task.Exception; }, TaskScheduler.Default); }
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _lifetime.Cancel();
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
