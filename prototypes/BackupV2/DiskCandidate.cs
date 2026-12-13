using System.Security.Cryptography;

namespace BackupV2;

internal sealed record CandidateSeal(Guid Operation, Guid Plan, FileIdentity Identity, long Length, string Sha256);

internal sealed class DiskCandidate : IDisposable
{
    private readonly OwnedStage _stage;
    private readonly string _path;
    private readonly object _gate = new();
    private State _state;
    public CandidateSeal Seal { get; }
    public DateTimeOffset ExpiresAt { get; }
    private enum State { Planned, Recovery, Released }

    private DiskCandidate(OwnedStage stage, string path, CandidateSeal seal, DateTimeOffset expiresAt)
    {
        _stage = stage;
        _path = path;
        Seal = seal;
        ExpiresAt = expiresAt;
    }

    public static async Task<DiskCandidate> CreateAsync(string root, Guid operation, Guid plan, Stream source,
        long limit, DateTimeOffset expiresAt, CancellationToken token)
    {
        var stage = new OwnedStage(root);
        try
        {
            using var file = stage.CreateForRename("candidate.bin");
            string path = Path.Combine(stage.DirectoryPath, "candidate.bin");
            using var bounded = new BoundedArchive(file, limit);
            await source.CopyToAsync(bounded, Container.BufferSize, token);
            file.Flush(flushToDisk: true);
            file.Position = 0;
            var identity = WindowsHandle.Inspect(file.SafeFileHandle, path);
            string hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(file, token));
            return new(stage, path, new(operation, plan, identity, file.Length, hash), expiresAt);
        }
        catch
        {
            stage.Dispose();
            throw;
        }
    }

    public async Task<FileStream> OpenVerifiedAsync(CandidateSeal expected, DateTimeOffset now, CancellationToken token)
    {
        FileStream file;
        lock (_gate)
        {
            RequirePlanned(expected, now);
            OwnedStage.RejectReparseAncestors(_path);
            file = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read, 1,
                FileOptions.SequentialScan | FileOptions.Asynchronous);
        }
        try
        {
            if (WindowsHandle.Inspect(file.SafeFileHandle, _path) != expected.Identity || file.Length != expected.Length
                || Convert.ToHexStringLower(await SHA256.HashDataAsync(file, token)) != expected.Sha256)
                throw new InvalidDataException("Candidate identity or contents changed.");
            lock (_gate)
                RequirePlanned(expected, now);
            file.Position = 0;
            return file;
        }
        catch { file.Dispose(); throw; }
    }

    public async Task TransferToRecoveryAsync(CandidateSeal expected, DateTimeOffset now, CancellationToken token)
    {
        using var verified = await OpenVerifiedAsync(expected, now, token);
        lock (_gate)
        {
            RequirePlanned(expected, now);
            _state = State.Recovery;
        }
    }

    public void CompleteRecovery(Guid operation)
    {
        lock (_gate)
        {
            if (_state != State.Recovery || operation != Seal.Operation)
                throw new InvalidOperationException("Recovery does not own this candidate.");
            _stage.Dispose();
            _state = State.Released;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_state != State.Planned)
                return;
            _stage.Dispose();
            _state = State.Released;
        }
    }

    private void RequirePlanned(CandidateSeal expected, DateTimeOffset now)
    {
        if (_state != State.Planned || Seal != expected || now >= ExpiresAt)
            throw new InvalidOperationException("Candidate is expired, stale or not owned by the plan.");
    }

    internal string TestPath => _path;
}
