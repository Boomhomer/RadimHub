using System.Security.Cryptography;

namespace BackupV2;

internal enum PublishPoint { Created, BeforeFlush, Flushed, BeforeVerify, Verified, BeforeRename, Renamed, Confirmed }
internal sealed record ArtifactSeal(string Path, FileIdentity Identity, long Length, string Sha256);
internal sealed record PublicationResult(ArtifactSeal Seal, bool Confirmed);

internal static class Publication
{
    private const string PendingName = "pending.rhbackup";
    internal const string PublishedName = "published.rhbackup";

    public static async Task<PublicationResult> PublishAsync(OwnedStage staging, OwnedStage target,
        Func<Stream, CancellationToken, Task> write, long limit, Action<PublishPoint, FileStream>? fault, CancellationToken token)
    {
        string pending = Path.Combine(staging.DirectoryPath, PendingName);
        string published = Path.Combine(target.DirectoryPath, PublishedName);
        using var sourceDirectory = WindowsHandle.HoldDirectory(staging.DirectoryPath);
        using var targetDirectory = WindowsHandle.HoldDirectory(target.DirectoryPath);
        using var file = staging.CreateForRename(PendingName);
        FileIdentity identity = WindowsHandle.Inspect(file.SafeFileHandle, pending);
        fault?.Invoke(PublishPoint.Created, file);
        using (var output = new BoundedArchive(file, limit))
            await write(output, token);
        fault?.Invoke(PublishPoint.BeforeFlush, file);
        file.Flush(flushToDisk: true);
        fault?.Invoke(PublishPoint.Flushed, file);
        fault?.Invoke(PublishPoint.BeforeVerify, file);
        await Container.VerifyAsync(file, Budgets.Qualification, null, token);
        var seal = new ArtifactSeal(published, identity, file.Length, await HashAsync(file, token));
        fault?.Invoke(PublishPoint.Verified, file);

        token.ThrowIfCancellationRequested();
        fault?.Invoke(PublishPoint.BeforeRename, file);
        token.ThrowIfCancellationRequested();
        Container.Require(WindowsHandle.Inspect(file.SafeFileHandle, pending) == identity, "Pending identity changed.");
        WindowsHandle.RenameNew(file.SafeFileHandle, published);
        target.TrackPublishedFile(PublishedName, identity);
        try
        {
            fault?.Invoke(PublishPoint.Renamed, file);
            await ConfirmAsync(file, seal, token);
            fault?.Invoke(PublishPoint.Confirmed, file);
            return new(seal, true);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or OperationCanceledException or UnauthorizedAccessException)
        {
            return new(seal, false);
        }
    }

    public static async Task<bool> ReconcileAsync(ArtifactSeal seal, CancellationToken token)
    {
        try
        {
            await using var file = OpenRead(seal.Path);
            await ConfirmAsync(file, seal, token);
            return true;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static async Task CopyAsync(ArtifactSeal local, Stream output, CancellationToken token)
    {
        await using var file = OpenRead(local.Path);
        await ConfirmAsync(file, local, token);
        file.Position = 0;
        await file.CopyToAsync(output, Container.BufferSize, token);
    }

    private static FileStream OpenRead(string path)
    {
        OwnedStage.RejectReparseAncestors(path);
        return new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous);
    }

    private static async Task ConfirmAsync(FileStream file, ArtifactSeal seal, CancellationToken token) =>
        Container.Require(WindowsHandle.Inspect(file.SafeFileHandle, seal.Path) == seal.Identity
            && file.Length == seal.Length && await HashAsync(file, token) == seal.Sha256, "Published artifact differs from its seal.");

    private static async Task<string> HashAsync(FileStream file, CancellationToken token)
    {
        file.Position = 0;
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(file, token));
    }
}
