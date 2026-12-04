using System.Collections.Immutable;
using RadimHub.Restore;

namespace RadimHub.Modules.XmlFeedExplorer;

/// <summary>
/// Input of the read-only XML restore analysis: the local and incoming portable projections taken from
/// one consistent snapshot, the restore mode and the user's decisions for both XML targets.
/// </summary>
internal sealed record XmlRestoreInput(XmlBackupPayload Local, XmlBackupPayload Incoming, RestoreMode Mode,
    ImmutableArray<RestoreResolution> Resolutions);

/// <summary>
/// Result of the shared identity analysis (D3.2), the common input of every projection.
/// <see cref="Result"/> is the remapped result graph: in a merge all local items plus imported incoming
/// items, in a replace the imported items plus local items the user kept, plus the whole local part of
/// every target in <see cref="AbsentTargets"/>. <see cref="Conflicts"/> are sorted and unique; any conflict
/// blocks confirmation. <see cref="OptionalReferences"/> are optional references without a target in the
/// result; they are part of the encoded identity map and so bound to the confirmation. <see cref="Resolutions"/>
/// are the user's decisions for both targets (unique by key); projections read the decisions for the conflicts
/// they add themselves, which the confirmation binds like every other decision.
/// </summary>
internal sealed record XmlRestoreAnalysis(RestoreMode Mode, XmlRestoreGraph Local, XmlRestoreGraph Incoming,
    XmlIdentityMap Map, XmlRestoreGraph Result, ImmutableArray<RestoreConflict> Conflicts,
    ImmutableArray<string> AbsentTargets, ImmutableArray<RestoreResolution> Resolutions)
{
    internal bool Blocked => !Conflicts.IsEmpty;

    /// <summary>The user's decision for one conflict key, if any.</summary>
    internal RestoreResolution? Decision(ConflictKey key) => Resolutions.FirstOrDefault(resolution => resolution.Key == key);

    /// <summary>Optional references the workspace projection resets to a neutral value.</summary>
    internal ImmutableArray<XmlRestoreEdge> OptionalReferences => Map.Resets;

    /// <summary>
    /// The incoming part of the target is <c>absent</c>. It carries no content and never empties the local
    /// part, even in a replace: the projection returns the local part unchanged. A <c>present</c> part with
    /// empty collections is real content and a replace empties the local part.
    /// </summary>
    internal bool IsAbsent(string targetId) => AbsentTargets.Contains(targetId);

    /// <summary>Conflicts of one restore target, in the order of the analysis.</summary>
    internal ImmutableArray<RestoreConflict> ConflictsOf(string targetId) =>
        [.. Conflicts.Where(conflict => conflict.Key.TargetId == targetId)];
}

/// <summary>
/// Output of one target projection: the candidate portable part, the changes against the local part
/// and the conflicts the projection adds to those of the analysis. Assembling the candidate bytes,
/// revisions and the component plan is D3.6; it confirms only a plan whose analysis and projections have
/// no conflicts, and whose changes list every reset of <see cref="XmlRestoreAnalysis.OptionalReferences"/>.
/// A null catalog candidate means that no catalog exists and none is created. With conflicts, the candidate
/// is only a preview and need not pass domain validation. <see cref="SourceOrders"/> lists the resulting source
/// order of every feed whose order changes, for the preview. <see cref="Requirements"/> are the conditions the
/// transactional application (D4) must keep: what the portable model cannot know is never assumed.
/// </summary>
internal sealed record XmlCatalogProjection(XmlBackupCatalog? Candidate, ImmutableArray<RestoreChange> Changes,
    ImmutableArray<RestoreConflict> Conflicts, ImmutableArray<XmlSourceOrder> SourceOrders,
    ImmutableArray<XmlLocalRequirement> Requirements);

/// <inheritdoc cref="XmlCatalogProjection"/>
internal sealed record XmlWorkspaceProjection(XmlBackupWorkspace Candidate, ImmutableArray<RestoreChange> Changes,
    ImmutableArray<RestoreConflict> Conflicts);

/// <summary>
/// Source order of one feed before and after the restore. <see cref="Retained"/> are local sources that the
/// incoming feed does not list; a merge keeps them after the incoming sources in their relative order.
/// </summary>
internal sealed record XmlSourceOrder(XmlIdentity Feed, ImmutableArray<Guid> Before, ImmutableArray<Guid> After,
    ImmutableArray<Guid> Retained);

/// <summary>Local condition that the portable projection cannot settle and the application (D4) must keep.</summary>
internal enum XmlLocalRequirementKind
{
    /// <summary>
    /// A new, copied or changed source has no local address, secret or approval: it waits for local completion
    /// and approval and is never skipped silently in favour of another source.
    /// </summary>
    SourceCompletion,
    /// <summary>The acquisition configuration of an existing feed changed: earlier success is no evidence of it.</summary>
    FeedEvidence,
    /// <summary>A new or copied author revision starts without local confirmation.</summary>
    RevisionConfirmation,
    /// <summary>
    /// A kept local revision whose context changed (the sources of its feed, a bound field definition): its local
    /// confirmation and evidence stay only after a local check proves that they still hold.
    /// </summary>
    EvidenceVerification,
    /// <summary>
    /// The update policy of the feed (explicit or the domain default) is new, changed or depends on one of the
    /// conditions above: no watchers, interval or startup updates, fallback, indexing or retention until it is
    /// activated locally. The requested configuration stays in the candidate unchanged.
    /// </summary>
    PolicyActivation
}

/// <summary>One local condition for one result item.</summary>
internal sealed record XmlLocalRequirement(XmlLocalRequirementKind Kind, XmlIdentity Item);

/// <summary>
/// Merge of the catalog (D3.3, <c>XmlRestoreMerge.cs</c>). Adds imported items to the local catalog by the
/// identity map and keeps every local item and reference that the map does not replace; it removes nothing.
/// Entries that are <see cref="XmlDisposition.Same"/> under another identity are earlier copies: the projection
/// adds nothing for them, so a repeated import with the same decisions produces no change. A feed taken over
/// with <see cref="XmlDisposition.UseIncoming"/> lists the incoming sources in their confirmed order and keeps
/// the local sources it omits after them; where that changes priority or fallback, each kept source needs a
/// decision. An absent incoming catalog (<c>incoming</c> is null) returns the local catalog unchanged. Called
/// only for an analysis without conflicts of the catalog target.
/// </summary>
internal interface IXmlCatalogMerge
{
    XmlCatalogProjection Merge(XmlRestoreAnalysis analysis, XmlBackupCatalog? local, XmlBackupCatalog? incoming);
}

/// <summary>
/// Read-only view of local data that depends on catalog items (D3.4): history generations, indexes and
/// evidence that a replace must not orphan. Implemented over the consistent catalog snapshot.
/// </summary>
internal interface IXmlHistoryDependencies
{
    /// <summary>Whether local history or indexes still refer to the item (feed, source, revision or semantic field).</summary>
    bool IsReferenced(XmlIdentity identity);
}

/// <summary>
/// Replace of the catalog (D3.4, <c>XmlRestoreReplace.cs</c>). The result follows the incoming catalog and the
/// items the user kept; removing an item with history dependencies is a conflict, never a silent deletion.
/// An absent incoming catalog returns the local catalog unchanged (<c>incoming</c> is then null); a present
/// empty catalog removes every local item not kept.
/// </summary>
internal interface IXmlCatalogReplace
{
    XmlCatalogProjection Replace(XmlRestoreAnalysis analysis, XmlBackupCatalog? local, XmlBackupCatalog? incoming,
        IXmlHistoryDependencies history);
}

/// <summary>
/// Projection of the workspace (D3.5, <c>XmlRestoreWorkspace.cs</c>) against the result catalog of D3.3 or
/// D3.4: remaps references by the identity map, keeps library names unique and remaps file paths with the
/// confirmed <see cref="PathRemapper"/>. Every edge of <see cref="XmlRestoreAnalysis.OptionalReferences"/>
/// becomes a neutral value and one <see cref="RestoreChange"/> of kind Changed for its item, naming the
/// preference and the original target, so the confirmed preview lists each reset; a reset is never silent and
/// a manual scope never becomes <c>All</c>. An absent incoming workspace returns the local workspace with
/// only these resets.
/// </summary>
internal interface IXmlWorkspaceProjection
{
    XmlWorkspaceProjection Project(XmlRestoreAnalysis analysis, XmlBackupWorkspace? local, XmlBackupWorkspace? incoming,
        XmlBackupCatalog? resultCatalog, PathRemapper paths);
}
