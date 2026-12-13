using RadimHub.Backup;
using RadimHub.Restore;

namespace RadimHub.Modules.ImageConverter;

// FIN-6a. Only the complete JSON v3 projection into an already provisioned private store is eligible.
// The four revisions are bound separately by the disk plan, including the actual identities and bytes.
internal sealed class PrismRestoreSet(string directory) : PrismProjection
{
    internal const string Blobs = "imageconverter.0blobs";
    internal readonly PrismAssetLibrary Library = new(directory);
    internal string Workspace => ImageConverterTransfer.WorkspacePath(directory);
    internal string Profiles => ImageConverterTransfer.ProfilesPath(directory);
    internal string LibraryLock => Path.Combine(Library.Root, PrismAssetLibrary.LockName);
    internal string[] Documents => [Library.ManifestPath, Profiles, Workspace];
    internal override bool Provisioned => RestoreGate.Exists(LibraryLock);

    internal override FileStream Coordinate()
    {
        RestoreGate.EnsurePrivateRoot(Library.Root, create: false);
        CollectionSnapshot.RequireMainStream(LibraryLock);
        if (!DiskTransaction.Revision(LibraryLock).Exists) throw new InvalidDataException();
        return File.Open(LibraryLock, FileMode.Open, FileAccess.Read, FileShare.None);
    }

    internal override RestoreRevision[] Inspect(CancellationToken token)
    {
        foreach (var path in new[] { directory, Library.Root, Path.GetDirectoryName(Profiles)! })
        {
            RestoreGate.EnsurePrivateRoot(path, create: false);
            CollectionSnapshot.RequireMainStream(path);
        }
        if (RestoreGate.Exists(Path.Combine(directory, ConverterSettingsStore.LegacyFileName)) ||
            Directory.EnumerateFileSystemEntries(Library.Root).Any(p => p != LibraryLock &&
                p != Library.ManifestPath + ".write.lock" && p != Library.ManifestPath && p != Library.BlobDirectory)) throw new InvalidDataException("Unknown Prism object.");
        var writerLock = Library.ManifestPath + ".write.lock";
        if (RestoreGate.Exists(writerLock))
        {
            CollectionSnapshot.RequireMainStream(writerLock);
            if (!DiskTransaction.Revision(writerLock, token).Exists || new FileInfo(writerLock).Length != 0)
                throw new InvalidDataException("Invalid writer lock.");
        }
        if (RestoreGate.Exists(Library.BlobDirectory))
            RestoreGate.EnsurePrivateRoot(Library.BlobDirectory, create: false);
        var blobs = CollectionSnapshot.Read(null, Library.BlobDirectory, token);
        if (blobs.Bytes > PrismAssetLibrary.MaxTotalBytes || blobs.Members.Any(m => m.Name != m.Digest + ".bin"))
            throw new InvalidDataException("Invalid Prism content.");
        foreach (string file in Documents)
            if (RestoreGate.Exists(file)) CollectionSnapshot.RequireMainStream(file);
        var revisions = Documents.Select(p => DiskTransaction.Revision(p, token)).ToArray();
        var local = ImageConverterTransfer.ReadAssets(directory);
        if (!local.Assets.Select(a => a.Sha256 + ".bin").ToHashSet(StringComparer.Ordinal)
                .SetEquals(blobs.Members.Select(m => m.Name))) throw new InvalidDataException("Incomplete Prism library.");
        var snapshot = ImageConverterTransfer.Capture(directory);
        PrismAssetMerge.RequireAssets("workspace", snapshot.Workspace.Draft, local);
        foreach (var profile in snapshot.Profiles) PrismAssetMerge.RequireAssets("profile", profile.Settings, local);
        return [blobs.Revision, .. revisions];
    }

    internal IDiskTransactionTarget[] Targets() => Participants(Library.BlobDirectory, Library.ManifestPath, Profiles, Workspace);

    internal override Projection Project(BackupComponent input, RestoreMode mode, CancellationToken token)
    {
        if (mode != RestoreMode.Replace || input.Id != BackupComponentIds.ImageConverter || input.PayloadVersion != 3 ||
            input.Status != BackupComponentStatus.Supported || !input.Payload.TryGetProperty("assets", out _))
            throw new InvalidDataException("Requires complete Prism v3 Replace.");
        using var coordination = Coordinate();
        var before = Inspect(token);
        var paths = new PathRemapper([]);
        var (_, assets) = ImageConverterTransfer.Prepare(input, paths, directory, mode);
        var content = assets.Content.DistinctBy(a => a.Sha256).ToDictionary(a => a.Sha256, a => a.Data);
        if (content.Count > 64 || content.Values.Sum(a => a.LongLength) > PrismAssetLibrary.MaxTotalBytes)
            throw new InvalidDataException("Collection exceeds the transaction profile.");
        var profiles = new ImageConverterProfilesTarget(directory).Plan(input, mode, [], paths);
        var workspace = new ImageConverterWorkspaceTarget(directory).Plan(input, mode, [], paths);
        if (profiles.Conflicts.Count != 0 || workspace.Conflicts.Count != 0 ||
            !before.SequenceEqual(Inspect(token))) throw new RestorePlanChangedException();
        content.Add(ImageConverterTransfer.AssetsTargetId, PrismAssetLibrary.Encode(assets.Manifest));
        content.Add(ImageConverterTransfer.ProfilesTargetId, profiles.Candidate);
        content.Add(ImageConverterTransfer.WorkspaceTargetId, workspace.Candidate);
        return new(before, content);
    }
}
