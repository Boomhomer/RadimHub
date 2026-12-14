using System.Globalization;
using System.Security;

namespace Rozcestnik;

internal sealed record FolderMetadata(
    long FolderCount,
    long FileCount,
    long TotalBytes,
    bool IsAvailable,
    bool IsPartial)
{
    public static FolderMetadata Unavailable { get; } =
        new(0, 0, 0, IsAvailable: false, IsPartial: false);
}

internal sealed class FolderMetadataProvider : IDisposable
{
    private static readonly TimeSpan CacheLifetime =
        TimeSpan.FromMinutes(5);
    private const int MaximumCompletedEntries = 256;

    private readonly object _cacheLock = new();
    private readonly Dictionary<string, CacheEntry> _cache =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Task<FolderMetadata>> _inFlight =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource _lifetime = new();
    private readonly TimeProvider _clock;
    private readonly Func<string, CancellationToken, FolderMetadata> _scan;
    private readonly Func<string, bool> _isNetworkPath;
    private readonly SemaphoreSlim _scanSlots = new(
        initialCount: 2,
        maxCount: 2);
    private readonly SemaphoreSlim _networkSlot = new(1, 1);
    private bool _disposed;

    public FolderMetadataProvider()
        : this(Scan, TimeProvider.System, IsNetworkPath)
    {
    }

    internal FolderMetadataProvider(
        Func<string, CancellationToken, FolderMetadata> scan,
        TimeProvider clock,
        Func<string, bool>? isNetworkPath = null)
    {
        _scan = scan;
        _clock = clock;
        _isNetworkPath = isNetworkPath ?? IsNetworkPath;
    }

    internal Task DisposalCompletion { get; private set; } = Task.CompletedTask;

    public Task<FolderMetadata> GetAsync(
        string path,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string normalizedPath = string.IsNullOrWhiteSpace(path) ? string.Empty : NormalizePath(path);
        TaskCompletionSource<FolderMetadata>? pending = null;
        Task<FolderMetadata> shared;
        CancellationToken lifetimeToken;
        lock (_cacheLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            lifetimeToken = _lifetime.Token;
            PruneCompleted(_clock.GetTimestamp());
            if (string.IsNullOrWhiteSpace(path))
                return Task.FromResult(FolderMetadata.Unavailable);
            if (_cache.TryGetValue(normalizedPath, out CacheEntry? entry))
                return Task.FromResult(entry.Metadata);
            if (!_inFlight.TryGetValue(normalizedPath, out shared!))
            {
                pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
                shared = pending.Task;
                _inFlight.Add(normalizedPath, shared);
            }
        }

        // Register before starting: even very fast scans cannot race cache insertion.
        if (pending is not null)
            _ = Task.Run(() => CompleteScanAsync(normalizedPath, pending));

        // A caller owns only its wait, never the token of another caller's scan.
        return WaitForScanAsync(shared, lifetimeToken, cancellationToken);
    }

    private static async Task<FolderMetadata> WaitForScanAsync(
        Task<FolderMetadata> shared, CancellationToken lifetimeToken, CancellationToken callerToken)
    {
        using var waitCancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetimeToken, callerToken);
        return await shared.WaitAsync(waitCancellation.Token).ConfigureAwait(false);
    }

    private async Task CompleteScanAsync(
        string path,
        TaskCompletionSource<FolderMetadata> completion)
    {
        CancellationToken token = _lifetime.Token;
        bool networkHeld = false;
        bool scanHeld = false;
        FolderMetadata? result = null;
        Exception? error = null;
        try
        {
            token.ThrowIfCancellationRequested();
            if (_isNetworkPath(path))
            {
                // Wait here BEFORE taking a global slot, leaving capacity for local I/O.
                await _networkSlot.WaitAsync(token).ConfigureAwait(false);
                networkHeld = true;
            }
            await _scanSlots.WaitAsync(token).ConfigureAwait(false);
            scanHeld = true;
            token.ThrowIfCancellationRequested();
            result = _scan(path, token);
            token.ThrowIfCancellationRequested();
        }
        catch (Exception exception)
        {
            error = exception;
        }
        finally
        {
            // Cancellation cannot release a slot while a synchronous scan is still blocked.
            if (scanHeld) _scanSlots.Release();
            if (networkHeld) _networkSlot.Release();
        }

        lock (_cacheLock)
        {
            _inFlight.Remove(path);
            if (error is null && !_disposed)
            {
                long completedAt = _clock.GetTimestamp();
                PruneCompleted(completedAt);
                _cache[path] = new CacheEntry(completedAt, result!);
                while (_cache.Count > MaximumCompletedEntries)
                    _cache.Remove(_cache.MinBy(entry => entry.Value.CompletedAt).Key);
            }
            // Publish completion only AFTER releasing slots. Disposal can now safely await it.
            if (error is OperationCanceledException && token.IsCancellationRequested)
                completion.TrySetCanceled(token);
            else if (error is not null)
            {
                completion.TrySetException(error);
                _ = completion.Task.Exception; // Observe even if every UI waiter was canceled.
            }
            else completion.TrySetResult(result!);
        }
    }

    private void PruneCompleted(long now)
    {
        foreach (string path in _cache.Where(entry =>
                     _clock.GetElapsedTime(entry.Value.CompletedAt, now) >= CacheLifetime)
                 .Select(entry => entry.Key).ToArray())
            _cache.Remove(path);
    }

    internal static bool IsNetworkPath(string path)
    {
        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) return true;
        string drivePath = path.StartsWith(@"\\?\", StringComparison.Ordinal)
            ? path[4..] : path;
        if (drivePath.StartsWith(@"\\", StringComparison.Ordinal)) return true;
        try
        {
            string? root = Path.GetPathRoot(drivePath);
            if (string.IsNullOrEmpty(root)) return true;
            DriveType type = new DriveInfo(root).DriveType;
            return type is DriveType.Network or DriveType.Unknown or DriveType.NoRootDirectory;
        }
        catch (Exception exception) when (IsFileSystemException(exception))
        {
            return true; // Uncertain paths must not consume all local capacity.
        }
    }

    public void Dispose()
    {
        Task[] scans;
        lock (_cacheLock)
        {
            if (_disposed) return;
            _disposed = true;
            _cache.Clear();
            scans = _inFlight.Values.ToArray();
        }
        _lifetime.Cancel();
        DisposalCompletion = DisposeWhenIdleAsync(scans);
    }

    private async Task DisposeWhenIdleAsync(Task[] scans)
    {
        try { await Task.WhenAll(scans).ConfigureAwait(false); }
        catch (Exception) { /* Scan failures are delivered to their individual waiters. */ }
        finally
        {
            _scanSlots.Dispose();
            _networkSlot.Dispose();
            _lifetime.Dispose();
        }
    }

    private static FolderMetadata Scan(
        string path,
        CancellationToken cancellationToken)
    {
        DirectoryInfo root;

        try
        {
            root = new DirectoryInfo(path);

            if (!root.Exists)
            {
                return FolderMetadata.Unavailable;
            }
        }
        catch (Exception exception) when (IsFileSystemException(exception))
        {
            return FolderMetadata.Unavailable;
        }

        long folderCount = 0;
        long fileCount = 0;
        long totalBytes = 0;
        bool isPartial = false;
        bool rootEnumerationFailed = false;
        var pendingDirectories = new Stack<DirectoryInfo>();
        pendingDirectories.Push(root);

        var enumerationOptions = new EnumerationOptions
        {
            RecurseSubdirectories = false,
            IgnoreInaccessible = false,
            ReturnSpecialDirectories = false,
            AttributesToSkip = 0
        };

        while (pendingDirectories.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            DirectoryInfo currentDirectory = pendingDirectories.Pop();

            try
            {
                foreach (FileSystemInfo entry in
                         currentDirectory.EnumerateFileSystemInfos(
                             "*",
                             enumerationOptions))
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    bool isReparsePoint;

                    try
                    {
                        isReparsePoint =
                            (entry.Attributes & FileAttributes.ReparsePoint) != 0;
                    }
                    catch (Exception exception) when (
                        IsFileSystemException(exception))
                    {
                        isPartial = true;
                        continue;
                    }

                    if (entry is DirectoryInfo directory)
                    {
                        folderCount++;

                        if (!isReparsePoint)
                        {
                            pendingDirectories.Push(directory);
                        }

                        continue;
                    }

                    if (entry is not FileInfo file)
                    {
                        continue;
                    }

                    fileCount++;

                    try
                    {
                        totalBytes = checked(totalBytes + Math.Max(0, file.Length));
                    }
                    catch (OverflowException)
                    {
                        totalBytes = long.MaxValue;
                        isPartial = true;
                    }
                    catch (Exception exception) when (
                        IsFileSystemException(exception))
                    {
                        isPartial = true;
                    }
                }
            }
            catch (Exception exception) when (IsFileSystemException(exception))
            {
                isPartial = true;

                if (ReferenceEquals(currentDirectory, root))
                {
                    rootEnumerationFailed = true;
                }
            }
        }

        if (rootEnumerationFailed && folderCount == 0 && fileCount == 0)
        {
            return FolderMetadata.Unavailable;
        }

        return new FolderMetadata(
            folderCount,
            fileCount,
            totalBytes,
            IsAvailable: true,
            IsPartial: isPartial);
    }

    private static string NormalizePath(string path)
    {
        try
        {
            return Path.TrimEndingDirectorySeparator(
                Path.GetFullPath(path.Trim()));
        }
        catch (Exception exception) when (
            exception is ArgumentException or
            NotSupportedException or
            PathTooLongException or
            SecurityException)
        {
            return path.Trim();
        }
    }

    private static bool IsFileSystemException(Exception exception)
    {
        return exception is IOException or
            UnauthorizedAccessException or
            SecurityException or
            ArgumentException or
            NotSupportedException;
    }

    private sealed record CacheEntry(
        long CompletedAt,
        FolderMetadata Metadata);
}

internal static class FolderMetadataFormatter
{
    public const string LoadingText = "Počítám obsah…";
    public const string UnavailableText = "Metadata nejsou dostupná";

    public static string Format(FolderMetadata metadata)
    {
        if (!metadata.IsAvailable)
        {
            return UnavailableText;
        }

        return $"{FormatCount(metadata.FolderCount, "podsložka", "podsložky", "podsložek")} · " +
               $"{FormatCount(metadata.FileCount, "soubor", "soubory", "souborů")} · " +
               FormatSize(metadata.TotalBytes);
    }

    public static string FormatToolTip(FolderMetadata metadata)
    {
        string text = Format(metadata);

        if (!metadata.IsAvailable)
        {
            return text;
        }

        text += "\nVýpočet zahrnuje obsah všech vnořených složek.";

        return metadata.IsPartial
            ? text + "\nNěkteré nepřístupné části byly přeskočeny."
            : text;
    }

    public static string FormatSize(long bytes)
    {
        string[] units = ["B", "kB", "MB", "GB", "TB", "PB"];
        double value = Math.Max(0, bytes);
        int unitIndex = 0;

        while (value >= 1024 && unitIndex < units.Length - 1)
        {
            value /= 1024;
            unitIndex++;
        }

        string format = unitIndex == 0 || value >= 100
            ? "0"
            : value >= 10
                ? "0.#"
                : "0.##";

        return value.ToString(format, CultureInfo.CurrentCulture) +
               " " + units[unitIndex];
    }

    private static string FormatCount(
        long count,
        string singular,
        string few,
        string many)
    {
        long absoluteCount = Math.Abs(count);
        long lastTwoDigits = absoluteCount % 100;
        string form = lastTwoDigits is >= 11 and <= 14
            ? many
            : (absoluteCount % 10) switch
            {
                1 => singular,
                >= 2 and <= 4 => few,
                _ => many
            };

        return $"{count:N0} {form}";
    }
}
