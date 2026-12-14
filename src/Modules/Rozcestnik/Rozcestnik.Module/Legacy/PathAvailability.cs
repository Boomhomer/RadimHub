using RadimHub.Controls;

namespace Rozcestnik;

/// <summary>RH-021: what is known about a file or folder target. A timeout or an access error is never "missing".</summary>
internal enum PathAvailability
{
    /// <summary>Not checked yet, or the result cannot be determined.</summary>
    Unchecked,
    Available,
    /// <summary>The location is reachable and the target is not there.</summary>
    Missing,
    /// <summary>Network, drive, permission or timeout: existence is unknown.</summary>
    Unavailable
}

/// <summary>
/// Checks availability of local and UNC targets off the user interface thread (RH-021), in the manner of
/// <see cref="FolderMetadataProvider"/>: one shared check per path, a memory cache with a limited lifetime and size,
/// bounded concurrency and no unbounded queue. A check that exceeds the timeout reports Unavailable; its blocked
/// operation keeps its root (drive or \\server\share) marked as stalled, so other targets of that root are reported
/// Unavailable without new I/O until it ends, and at most <see cref="MaximumStalled"/> such operations can exist.
/// Disposal never waits for the network.
/// </summary>
internal sealed class PathAvailabilityProvider : IDisposable
{
    internal static readonly TimeSpan CacheLifetime = TimeSpan.FromMinutes(2);
    internal static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(4);
    private const int MaximumEntries = 512;
    private const int MaximumPending = 256;
    internal const int MaximumStalled = 4;

    private readonly object _lock = new();
    private readonly Dictionary<string, (long At, PathAvailability State)> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Task<PathAvailability>> _inFlight = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Task> _stalled = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _slots = new(3, 3);
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Func<string, PathAvailability> _probe;
    private readonly TimeProvider _clock;
    private readonly TimeSpan _timeout;
    private int _epoch;
    private bool _disposed;

    public PathAvailabilityProvider() : this(Probe, TimeProvider.System, DefaultTimeout) { }

    internal PathAvailabilityProvider(Func<string, PathAvailability> probe, TimeProvider clock, TimeSpan timeout)
    {
        _probe = probe;
        _clock = clock;
        _timeout = timeout;
    }

    /// <summary>Number of operations that exceeded the timeout and still block, for tests.</summary>
    internal int StalledCount { get { lock (_lock) return _stalled.Count; } }

    /// <summary>A fresh cached result without starting any check (repainting uses only this).</summary>
    public bool TryGetCached(string path, out PathAvailability state)
    {
        string key = Normalize(path);
        lock (_lock)
        {
            if (!_disposed && _cache.TryGetValue(key, out var entry) && Fresh(entry.At))
            {
                state = entry.State;
                return true;
            }
        }
        state = PathAvailability.Unchecked;
        return false;
    }

    public Task<PathAvailability> GetAsync(string path, CancellationToken cancellationToken)
    {
        string key = Normalize(path);
        TaskCompletionSource<PathAvailability>? pending = null;
        Task<PathAvailability> shared;
        int epoch;
        lock (_lock)
        {
            if (_disposed || key.Length == 0) return Task.FromResult(PathAvailability.Unchecked);
            if (_cache.TryGetValue(key, out var entry))
            {
                if (Fresh(entry.At)) return Task.FromResult(entry.State);
                _cache.Remove(key);
            }
            if (_stalled.ContainsKey(Root(key))) return Task.FromResult(PathAvailability.Unavailable);
            if (!_inFlight.TryGetValue(key, out shared!))
            {
                // A full queue leaves the target unchecked; it is requested again when its card is shown again.
                if (_inFlight.Count >= MaximumPending) return Task.FromResult(PathAvailability.Unchecked);
                pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
                shared = pending.Task;
                _inFlight.Add(key, shared);
            }
            epoch = _epoch;
        }
        if (pending is not null) _ = Task.Run(() => CheckAsync(key, pending, epoch));
        return shared.WaitAsync(cancellationToken);
    }

    /// <summary>Manual refresh: forgets every result; checks running now cannot fill the cache with an old answer.</summary>
    public void Invalidate()
    {
        lock (_lock)
        {
            _epoch++;
            _cache.Clear();
            _inFlight.Clear();
        }
    }

    private async Task CheckAsync(string key, TaskCompletionSource<PathAvailability> completion, int epoch)
    {
        var result = PathAvailability.Unchecked;
        CancellationToken token = _lifetime.Token;
        try
        {
            await _slots.WaitAsync(token).ConfigureAwait(false);
            try
            {
                string root = Root(key);
                bool start;
                lock (_lock)
                {
                    if (_stalled.ContainsKey(root)) { result = PathAvailability.Unavailable; start = false; }
                    else start = _stalled.Count < MaximumStalled;
                }
                if (start)
                {
                    Task<PathAvailability> probe = Task.Run(() => SafeProbe(key));
                    try { result = await probe.WaitAsync(_timeout, token).ConfigureAwait(false); }
                    catch (TimeoutException)
                    {
                        result = PathAvailability.Unavailable;
                        lock (_lock) _stalled[root] = probe;
                        _ = probe.ContinueWith(_ => { lock (_lock) if (_stalled.TryGetValue(root, out var t) && t == probe) _stalled.Remove(root); },
                            CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                    }
                }
            }
            finally { _slots.Release(); }
        }
        catch (OperationCanceledException) { }
        lock (_lock)
        {
            if (_inFlight.TryGetValue(key, out var current) && current == completion.Task) _inFlight.Remove(key);
            if (!_disposed && epoch == _epoch && result != PathAvailability.Unchecked)
            {
                _cache[key] = (_clock.GetTimestamp(), result);
                if (_cache.Count > MaximumEntries)
                    _cache.Remove(_cache.MinBy(entry => entry.Value.At).Key);
            }
        }
        completion.TrySetResult(result);
    }

    private PathAvailability SafeProbe(string path)
    {
        try { return _probe(path); }
        catch (Exception) { return PathAvailability.Unavailable; }
    }

    /// <summary>
    /// The production check: <see cref="ShellLocations.Check"/> without opening the target. "Missing" is reported only
    /// when the root of the path is reachable, otherwise the drive or share itself is unavailable.
    /// </summary>
    internal static PathAvailability Probe(string path)
    {
        ShellLocationCheck check = ShellLocations.Check(path);
        switch (check.State)
        {
            case ShellLocationState.Ready:
            case ShellLocationState.NotAFile:
                return PathAvailability.Available;
            case ShellLocationState.Unavailable:
                return PathAvailability.Unavailable;
            case ShellLocationState.Missing:
                try
                {
                    string? root = Path.GetPathRoot(Path.GetFullPath(path));
                    return !string.IsNullOrEmpty(root) && Directory.Exists(root) ? PathAvailability.Missing : PathAvailability.Unavailable;
                }
                catch (Exception) { return PathAvailability.Unavailable; }
            default:
                return PathAvailability.Unchecked;
        }
    }

    private bool Fresh(long at) => _clock.GetElapsedTime(at) < CacheLifetime;

    private static string Root(string key)
    {
        try { return Path.GetPathRoot(key) ?? key; }
        catch (ArgumentException) { return key; }
    }

    private static string Normalize(string path)
    {
        string trimmed = path?.Trim() ?? "";
        try { return trimmed.Length == 0 ? "" : Path.TrimEndingDirectorySeparator(Path.GetFullPath(trimmed)); }
        catch (Exception) { return trimmed; }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            _cache.Clear();
            _inFlight.Clear();
        }
        // Blocked checks are abandoned, not awaited; the semaphore and token stay valid for them.
        _lifetime.Cancel();
    }
}
