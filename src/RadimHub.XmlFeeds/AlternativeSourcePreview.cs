namespace RadimHub.XmlFeeds;

public sealed record AlternativeSourcePreview(bool SameContent, IReadOnlyList<SchemaChange> Changes);

public sealed partial class ViewerWorkspace
{
    public async Task<AlternativeSourcePreview> CompareAlternativeAsync(Guid feed, long? revision, Source primary, Source alternative,
        SourceSecret? primarySecret = null, SourceSecret? alternativeSecret = null, CancellationToken cancellation = default)
    {
        string? snapshot = null;
        if (revision is long expected)
        {
            var stored = catalog.Load(feed);
            if (stored.Revision != expected || stored.Definition.Sources.Length < 2 ||
                stored.Definition.Sources[0].Id != primary.Id) throw new InvalidOperationException("DefinitionChanged");
            primary = stored.Definition.Sources[0];
            alternative = stored.Definition.Sources.Skip(1).FirstOrDefault(source => source.Id == alternative.Id)
                ?? throw new InvalidOperationException("DefinitionChanged");
            if (stored.LastSuccess is { } known && known.SourceId == primary.Id &&
                catalog.ViewerSnapshots(feed, 0, 1).Any(entry => entry.Hash == known.Hash)) snapshot = known.Hash;
            primarySecret = alternativeSecret = null;
        }
        bool reviewed = revision != null;
        if (alternative.ApprovalRequired || (snapshot == null && primary.ApprovalRequired) ||
            !reviewed && (NeedsApproval(primary) || NeedsApproval(alternative)))
            throw new InvalidOperationException("ApprovalRequired");

        StructureSnapshot first;
        using (var baseline = snapshot != null
            ? await OpenSnapshotAsync(feed, snapshot, cancellation: cancellation).ConfigureAwait(false)
            : await OpenSourceAsync(primary, reviewed, primarySecret, cancellation: cancellation).ConfigureAwait(false))
            first = Profile(baseline);
        using var candidate = await OpenSourceAsync(alternative, reviewed, alternativeSecret, cancellation: cancellation).ConfigureAwait(false);
        cancellation.ThrowIfCancellationRequested();
        if (first.Hash == candidate.Profile.Hash) return new(true, []);
        var comparison = SchemaDiff.Compare(first, Profile(candidate));
        cancellation.ThrowIfCancellationRequested();
        return new(false, comparison.Changes);

        StructureSnapshot Profile(ViewerDocument document) => new(Guid.NewGuid(), feed, document.Profile.Hash,
            SchemaDiff.Algorithm, "", DateTimeOffset.UtcNow, true, document.Structure.ToArray());
    }
}
