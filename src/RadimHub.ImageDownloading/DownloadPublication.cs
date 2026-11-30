using System.Security.Cryptography;
using RadimHub.ImageProcessing;

namespace RadimHub.ImageDownloading;

internal sealed class DownloadPublication : IDisposable
{
    private readonly DirectoryPins _rootPins = new(rejectReparse: true);
    private readonly HashSet<string> _reserved = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Transfer> _confirmed = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _root;

    internal DownloadPublication(string root)
    {
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess) throw new PlatformNotSupportedException("Windows x64");
        if (!Path.IsPathFullyQualified(root)) throw new ArgumentException("OutputRootMustBeAbsolute", nameof(root));
        try { _root = _rootPins.Pin(SafeFiles.FullPath(root), create: true, use: StorageUse.PublishNew).Canonical; }
        catch { _rootPins.Dispose(); throw; }
    }

    internal BatchTemporary Stage() => new(_root, transactional: false);

    internal static string? CheckDirectory(string path)
    {
        try
        {
            if (!Path.IsPathFullyQualified(path)) return "Vyberte existující absolutní výstupní adresář.";
            using var pins = new DirectoryPins(rejectReparse: true);
            pins.Pin(SafeFiles.FullPath(path), use: StorageUse.PublishNew);
            return null;
        }
        catch (ProcessingFailure error) { return error.Error.Message; }
        catch (Exception error) when (error is IOException or ArgumentException or NotSupportedException or UnauthorizedAccessException)
        { return "Cílový adresář nelze bezpečně připnout (" + error.HResult.ToString("X8") + ")."; }
    }

    internal async Task<Publication> PublishAsync(BatchTemporary source, string relative, Transfer transfer,
        DownloadCollision collision, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string prefix = Path.EndsInDirectorySeparator(_root) ? _root : _root + Path.DirectorySeparatorChar;
        string requested = SafeFiles.FullPath(Path.Combine(_root, relative));
        if (Path.IsPathRooted(relative) || relative.Split(Path.DirectorySeparatorChar).Any(p => p is ".." or ".") ||
            !requested.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("OutputOutsideRoot");
        using var plan = BatchPlan.NewReport([], rejectReparse: true);
        var directory = plan.Directories.Pin(Path.GetDirectoryName(requested)!, create: true, use: StorageUse.PublishNew);
        if (!directory.Canonical.Equals(_root, StringComparison.OrdinalIgnoreCase) &&
            !directory.Canonical.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw new IOException("OutputOutsideRoot");
        string path = Path.Combine(directory.Canonical, Path.GetFileName(requested));
        bool reserved = _reserved.Contains(path);
        if (reserved && collision != DownloadCollision.Unique)
        {
            if (collision is DownloadCollision.Skip or DownloadCollision.Overwrite &&
                _confirmed.TryGetValue(path, out var proof) && proof == transfer &&
                await ExistingMatchesAsync(path, transfer, token).ConfigureAwait(false))
                return new(DownloadState.ExistingIdentical, path, "IdenticalReservedContent");
            return new(DownloadState.NameConflict, path, "BatchNameReserved");
        }
        if (!reserved && BatchPublication.EntryExists(path))
        {
            if (collision != DownloadCollision.Unique && await ExistingMatchesAsync(path, transfer, token).ConfigureAwait(false))
            {
                _reserved.Add(path);
                _confirmed.Add(path, transfer);
                return new(DownloadState.ExistingIdentical, path, "IdenticalExistingContent");
            }
            if (collision == DownloadCollision.Skip) return new(DownloadState.SkippedExisting, path, "ExistingTarget");
            if (collision == DownloadCollision.Conflict) return new(DownloadState.NameConflict, path, "ExistingTarget");
        }
        var policy = collision switch
        {
            DownloadCollision.Unique => BatchCollisionPolicy.Number,
            DownloadCollision.Overwrite => BatchCollisionPolicy.Overwrite,
            _ => BatchCollisionPolicy.Skip
        };
        using var temporary = new BatchTemporary(directory.Canonical, transactional: false);
        source.Stream.Position = 0;
        await source.Stream.CopyToAsync(temporary.Stream, 65536, token).ConfigureAwait(false);
        await temporary.Stream.FlushAsync(token).ConfigureAwait(false);
        temporary.Stream.Flush(flushToDisk: true);
        string target;
        try
        {
            // Confirm through the publisher to freeze the observed existing identity for TxF.
            Func<string, CancellationToken, Task<bool>>? approved = collision == DownloadCollision.Overwrite ?
                static (_, _) => Task.FromResult(true) : null;
            target = await BatchPublication.PublishAsync(temporary, plan, path, policy, token,
                confirmOverwrite: approved, reserved: _reserved).ConfigureAwait(false);
        }
        catch (ProcessingFailure error) when (error.Error.Code is ImageErrorCode.Collision or ImageErrorCode.SourceDestinationConflict)
        {
            return new(collision == DownloadCollision.Skip ? DownloadState.SkippedExisting : DownloadState.NameConflict, path,
                error.Error.Code.ToString());
        }
        catch (ProcessingFailure error) when (error.Error.Code == ImageErrorCode.PublicationUncertain)
        {
            return new(DownloadState.PublicationUncertain, path, error.Error.Detail ?? "PublicationUncertain");
        }
        _reserved.Add(target);
        _confirmed.Add(target, transfer);
        return new(DownloadState.Completed, target, null);
    }

    private static async Task<bool> ExistingMatchesAsync(string path, Transfer transfer, CancellationToken token)
    {
        try
        {
            using var handle = WindowsFileSafety.Open(path, WindowsFileSafety.Read, 1, 3,
                WindowsFileSafety.Backup | WindowsFileSafety.Reparse | WindowsFileSafety.Overlapped);
            if ((WindowsFileSafety.Attributes(handle) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) return false;
            await using var stream = new FileStream(handle, FileAccess.Read, 65536, isAsync: true);
            if (stream.Length != transfer.Bytes) return false;
            byte[] hash = await SHA256.HashDataAsync(stream, token).ConfigureAwait(false);
            return Convert.ToHexString(hash).Equals(transfer.Sha256, StringComparison.Ordinal);
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    public void Dispose() => _rootPins.Dispose();
    internal sealed record Publication(DownloadState State, string Path, string? Diagnostic);
}
