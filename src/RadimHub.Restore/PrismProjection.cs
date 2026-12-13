using System.Runtime.Versioning;
using System.Text;
using RadimHub.Backup;

namespace RadimHub.Restore;

// Closed, four-step adapter for the Prism JSON payload. Every participant is an ordinary V2
// disk swap with its own immutable candidate, parent, original and protected object.
[SupportedOSPlatform("windows")]
internal abstract class PrismProjection
{
    internal abstract RestoreRevision[] Inspect(CancellationToken token);
    // CLOSE (FIN-6): a store with its library lock in place. Without it the set never plans; the existing adapter previews.
    // A provisioned store that is incomplete or inconsistent is refused by Inspect, never repaired.
    internal virtual bool Provisioned => true;
    internal abstract FileStream Coordinate();
    internal sealed record Projection(RestoreRevision[] Original, Dictionary<string, byte[]> Files);
    internal abstract Projection Project(BackupComponent input, RestoreMode mode, CancellationToken token);

    internal IDiskTransactionTarget[] Participants(string blobs, string manifest, string profiles, string workspace) =>
        [new BlobTarget(this, blobs), new Part(this, "imageconverter.assets", manifest),
            new Part(this, "imageconverter.profiles", profiles), new Part(this, "imageconverter.workspace", workspace)];

    internal class Part(PrismProjection group, string id, string path) : IDiskTransactionTarget
    {
        internal PrismProjection Group => group;
        public string ComponentId => BackupComponentIds.ImageConverter;
        public string TargetId => id;
        public string LivePath => path;
        public string StorageIdentity => Integrity.Hash(Encoding.UTF8.GetBytes("prism-set-v1/" + path.ToUpperInvariant()));
        public IReadOnlyList<string> PreviewDependencies => [];
        public RestoreRevision ReadRevision() => DiskTransaction.Authoritative(this, default);
        public IDisposable? AcquireCoordination(RestoreRevision original) => this is BlobTarget ? group.Coordinate() : null;
        public void ValidateSelection(DiskPreviewStep step, RestoreMode mode)
        {
            if (mode != RestoreMode.Replace || step.Target != this ||
                (this is BlobTarget ? step.Candidates.Count > 64 : step.Candidates.Count != 1) ||
                step.Candidates.Any(c => c.Seal.Target != id || (this is BlobTarget ?
                    c.Seal.LogicalId != c.Seal.Sha256 : c.Seal.LogicalId != id)))
                throw new InvalidDataException("Invalid Prism transaction.");
        }

        // Projection must be planned as a whole. No V1 or individual document write entry.
        public Task<DiskTargetProjection> PlanDiskAsync(BackupComponent input, RestoreMode mode,
            IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths,
            IReadOnlyList<DiskRestoreCandidate> candidates, string recoveryRoot, CancellationToken token) => throw new NotSupportedException();
        public TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions,
            PathRemapper paths) => throw new NotSupportedException();
        public RestoreRevision ExpectedRevision(ReadOnlyMemory<byte> candidate, Guid operationId) => throw new NotSupportedException();
        public long Preflight(ReadOnlyMemory<byte> candidate) => throw new NotSupportedException();
        public void CreateRecoveryCopy(string path) => throw new NotSupportedException();
        public void VerifyRecoveryCopy(string path, RestoreRevision original) => throw new NotSupportedException();
        public void Apply(ReadOnlyMemory<byte> candidate, RestoreRevision original, Guid operationId) => throw new NotSupportedException();
        public void RestoreOriginal(VerifiedRecoveryCopy? copy, RestoreRevision expected, RestoreRevision original) => throw new NotSupportedException();
    }

    internal sealed class BlobTarget(PrismProjection group, string path)
        : Part(group, "imageconverter.0blobs", path), ICollectionTransactionTarget
    {
        public string MemberName(string logicalId) => logicalId + ".bin";
        public void ValidateMembers(IReadOnlyCollection<string> members)
        {
            if (members.Any(n => n.Length != 68 || !n.EndsWith(".bin", StringComparison.Ordinal) ||
                !BackupFiles.IsDigest(n[..64]))) throw new InvalidDataException("Unknown blob.");
        }
    }
}
