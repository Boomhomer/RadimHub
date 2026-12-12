using System.Runtime.Versioning;
using System.Security.Cryptography;
using RadimHub.Backup;
using RadimHub.Backup.V2;

namespace RadimHub.Restore;

internal sealed record DiskCandidateSeal(Guid Operation, Guid Plan, string Component, string Target, string LogicalId,
    long Length, string Sha256, LocalBackupIdentity Identity, string SourceSha256);

internal sealed class DiskRestoreCandidate
{
    private readonly DiskRestoreWorkspace _owner;
    internal DiskCandidateSeal Seal { get; }
    internal string OwnedPath { get; }

    internal DiskRestoreCandidate(DiskRestoreWorkspace owner, DiskCandidateSeal seal, string path)
    {
        _owner = owner;
        Seal = seal;
        OwnedPath = path;
    }

    // The operation receives a validated read handle. It is closed on return even if the operation fails or cancels.
    internal Task<T> ReadAsync<T>(Func<Stream, CancellationToken, Task<T>> read, CancellationToken token) =>
        _owner.ReadAsync(this, read, token);
}

internal sealed class DiskRestoreWorkspace : IAsyncDisposable
{
    internal const long MaxStagingBytes = 10L * 1024 * 1024 * 1024;
    internal const long ReserveBytes = 2L * 1024 * 1024 * 1024;
    private readonly string _root;
    private readonly IDisposable _directory;
    private readonly FileStream _exclusive;
    private readonly List<Staged> _owned = [];
    private readonly SemaphoreSlim _access = new(1, 1);
    private readonly TimeProvider _clock;
    private readonly Func<string, RestoreVolume> _volumes;
    internal static readonly TimeSpan PreparationLimit = TimeSpan.FromHours(2);
    private static readonly TimeSpan DecisionLimit = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan ClaimLimit = TimeSpan.FromHours(2);
    private long _start;
    private bool Expired => _clock.GetElapsedTime(_start) >= (_state switch
    {
        WorkspaceState.Bound => DecisionLimit,
        WorkspaceState.PreparingClaim => ClaimLimit,
        _ => PreparationLimit
    });
    private long _remaining;
    private WorkspaceState _state;
    private int _closing;
    private readonly object _disposeGate = new();
    private Task? _cleanup;
    private ITimer? _expiration;

    private enum WorkspaceState { Preparing, Verified, Bound, PreparingClaim, Claimed, Released }

    // The preview owns only the input files. Recovery gets separate, flushed candidates.
    // The synchronous coordinator holds this lease through publication of the pending journal.
    internal Claim BeginClaim(CancellationToken token)
    {
        if (!_access.Wait(0, token)) throw new InvalidOperationException("Preview is in use.");
        try
        {
            lock (_disposeGate)
            {
                RequireReadable();
                if (_state != WorkspaceState.Bound) throw new RestorePlanChangedException();
                _state = WorkspaceState.PreparingClaim;
                _start = _clock.GetTimestamp();
                _expiration?.Dispose();
            }
            return new(this);
        }
        catch { _access.Release(); throw; }
    }

    internal sealed class Claim(DiskRestoreWorkspace owner) : IDisposable
    {
        private int _disposed;
        internal void Check()
        {
            if (owner._state != WorkspaceState.PreparingClaim || Volatile.Read(ref owner._closing) != 0 ||
                owner.Expired)
                throw new RestorePlanChangedException();
        }

        internal void Published() => owner._state = WorkspaceState.Claimed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            // Even a rejected claim is single-use. Dispose joins any timer-initiated cleanup.
            owner._access.Release();
            _ = owner.DisposeAsync();
        }
    }
    private sealed record Staged(string Component, string LogicalId, Entry Entry, string Path, LocalBackupIdentity Identity, string? Target = null);

    public Guid Operation { get; } = Guid.NewGuid();
    public Guid Plan { get; } = Guid.NewGuid();
    public bool CleanupComplete { get; private set; } = true;
    public string Root => _root;
    internal bool HasUnclaimedEntries { get; }

    [SupportedOSPlatform("windows")]
    internal DiskRestoreWorkspace(string root, TimeProvider clock, Func<string, RestoreVolume> volumes)
    {
        var directory = new PrivateBackupDirectory(root);
        _directory = directory;
        _root = directory.Path;
        try
        {
            _exclusive = LocalBackupFile.OpenExclusiveLease(Path.Combine(_root, ".v2-preview.lock"));
            try
            {
                // A name alone never grants cleanup rights. Report leftovers without opening them.
                HasUnclaimedEntries = Directory.EnumerateFileSystemEntries(_root, "candidate-*").Any();
            }
            catch { _exclusive.Dispose(); throw; }
        }
        catch { directory.Dispose(); throw; }
        _clock = clock;
        _start = clock.GetTimestamp();
        _volumes = volumes;
    }

    internal void Prepare(long bytes)
    {
        if (_state != WorkspaceState.Preparing || bytes < 0 || bytes > MaxStagingBytes)
            throw new InvalidDataException("Neplatný rozpočet stagingu.");
        PreviewCapacity.Check([new(_root, bytes, PreviewSpaceKind.Staging)], _volumes, ReserveBytes);
        _remaining = bytes;
    }

    internal Stream Stage(string component, string logicalId, Entry entry)
    {
        if (_state != WorkspaceState.Preparing || entry.Size < 0 || entry.Size > _remaining || Expired)
            throw new IOException("Rozpočet nebo životnost stagingu vypršely.");
        PreviewCapacity.Check([new(_root, entry.Size, PreviewSpaceKind.Staging)], _volumes, ReserveBytes);
        string path = Path.Combine(_root, $"candidate-{Operation:N}-{_owned.Count:D8}.bin");
        var stream = LocalBackupFile.CreateOwned(path);
        try
        {
            var identity = LocalBackupFile.Identify(stream.SafeFileHandle, path);
            _owned.Add(new(component, logicalId, entry, path, identity));
            _remaining -= entry.Size;
            return stream;
        }
        catch { stream.Dispose(); throw; }
    }

    [SupportedOSPlatform("windows")]
    internal void StagePrism(PrismProjection.Projection projection, CancellationToken token)
    {
        if (_owned.Count != 0 || _remaining != 0) throw new InvalidDataException();
        Prepare(projection.Files.Values.Sum(bytes => bytes.LongLength));
        foreach (var (id, bytes) in projection.Files)
        {
            token.ThrowIfCancellationRequested();
            using var output = Stage(BackupComponentIds.ImageConverter, id, new(id, bytes.LongLength, Integrity.Hash(bytes).ToLowerInvariant(), "store"));
            output.Write(bytes);
            output.Flush();
            _owned[^1] = _owned[^1] with { Target = BackupFiles.IsDigest(id) ? "imageconverter.0blobs" : id };
        }
    }

    internal IReadOnlyList<DiskRestoreCandidate> Complete(string sourceSha256, IReadOnlyDictionary<string, string> targetIds)
    {
        if (_state != WorkspaceState.Preparing || _remaining != 0 || Expired)
            throw new IOException("Staging nelze uzavřít jako ověřený.");
        var candidates = _owned.Select(file => new DiskRestoreCandidate(this,
            new(Operation, Plan, file.Component, file.Target ?? targetIds[file.Component], file.LogicalId, file.Entry.Size, file.Entry.Sha256,
                file.Identity, sourceSha256), file.Path)).ToArray();
        _state = WorkspaceState.Verified;
        return Array.AsReadOnly(candidates);
    }

    internal void Bind()
    {
        RequireReadable();
        if (_state != WorkspaceState.Verified)
            throw new InvalidOperationException("Staging je již svázán s plánem.");
        _state = WorkspaceState.Bound;
        _start = _clock.GetTimestamp();
        _expiration = _clock.CreateTimer(_ =>
        {
            lock (_disposeGate)
                if (_state == WorkspaceState.Bound) _cleanup ??= ReleaseAsync();
        }, null, DecisionLimit, Timeout.InfiniteTimeSpan);
    }

    internal void RequireReadable()
    {
        if (Volatile.Read(ref _closing) != 0 || _state is not (WorkspaceState.Verified or WorkspaceState.Bound) ||
            Expired)
            throw new InvalidOperationException("Diskový náhled zanikl nebo vypršel.");
    }

    internal async Task<T> ReadAsync<T>(DiskRestoreCandidate candidate, Func<Stream, CancellationToken, Task<T>> read,
        CancellationToken token)
    {
        await _access.WaitAsync(token).ConfigureAwait(false);
        try
        {
            RequireReadable();
            string path = candidate.OwnedPath;
            await using var file = BackupContentReader.OpenStableFile(path);
            if (LocalBackupFile.Identify(file.SafeFileHandle, path) != candidate.Seal.Identity || file.Length != candidate.Seal.Length ||
                await HashAsync(file, token).ConfigureAwait(false) != candidate.Seal.Sha256)
                throw new RestorePlanChangedException();
            RequireReadable();
            file.Position = 0;
            return await read(file, token).ConfigureAwait(false);
        }
        finally { _access.Release(); }
    }

    internal static async Task<string> HashAsync(FileStream file, CancellationToken token)
    {
        if (OperatingSystem.IsWindows()) DiskTransaction.OnPass.Value?.Invoke(file.Name, file.Length);
        file.Position = 0;
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(file, token).ConfigureAwait(false));
    }

    public ValueTask DisposeAsync()
    {
        lock (_disposeGate)
            return new(_cleanup ??= ReleaseAsync());
    }

    private async Task ReleaseAsync()
    {
        Interlocked.Exchange(ref _closing, 1);
        _expiration?.Dispose();
        await _access.WaitAsync().ConfigureAwait(false);
        try
        {
            _state = WorkspaceState.Released;
            foreach (var file in _owned)
            {
                try { LocalBackupFile.DeleteOwned(file.Path, file.Identity); }
                catch (Exception error) when (BackupFiles.IsFileError(error)) { CleanupComplete = false; }
            }
        }
        finally
        {
            _exclusive.Dispose();
            _directory.Dispose();
            _access.Release();
        }
    }
}
