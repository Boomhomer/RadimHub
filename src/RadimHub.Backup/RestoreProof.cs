using static RadimHub.Backup.AutomaticEvidence;

namespace RadimHub.Backup;

// The enclosing canonical ManagedIndex is the only persistent authority. Exclude mutable pin/mirror flags.
internal sealed record RestoreProof(int Version, string Method, Guid Profile, LocalBackupIdentity Root,
    long Revision, long PolicyRevision, Guid Operation, DateTimeOffset VerifiedUtc, string Binding,
    string Environment, string Result, bool Revoked)
{
    internal const string Replace = "isolated-replace-readback-v1";

    internal static string Bind(ManagedArtifact item) => Hash(Encode(new
    {
        item.Id, item.Format, item.Identity, item.Size, item.Sha256, item.Plan, item.Scope, item.Payloads,
        item.Receipt, item.Sequence, item.CapturedUtc, item.PublishedUtc
    }));

    internal bool Applies(ManagedArtifact item, ManagedPlan policy, string environment, DateTimeOffset now) =>
        !Revoked && Version == 1 && Method == Replace && Environment == environment &&
        now.Offset == TimeSpan.Zero && now >= VerifiedUtc && VerifiedUtc >= item.PublishedUtc &&
        item.Complete && item.HistoricalRevision == null && item.Sequence != null && policy.Revision == PolicyRevision &&
        policy.Id == item.Plan && policy.Scope == item.Scope && Bind(item) == Binding &&
        item.Payloads.OrderBy(p => p.Id, StringComparer.Ordinal).Select(p => (p.Id, p.Version))
            .SequenceEqual(policy.Components.Zip(policy.Versions));
}
