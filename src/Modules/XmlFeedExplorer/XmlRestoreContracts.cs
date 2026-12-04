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
/// no conflicts, and whose workspace projection lists every reset of <see cref="XmlRestoreAnalysis.OptionalReferences"/>.
/// A null catalog candidate means that no catalog exists and none is created. With conflicts, the candidate
/// is only a preview and need not pass domain validation. <see cref="SourceOrders"/> lists the resulting source
/// order of every feed whose order changes, for the preview. <see cref="Requirements"/> are the conditions the
/// transactional application (D4) must keep: what the portable model cannot know is never assumed.
/// <see cref="Removals"/> names every local item the candidate removes with the local data that depends on it,
/// so the preview states the exact scope; a removal with history is also a conflict. <see cref="Protections"/>
/// plans the invalidation of current generations whose configuration changes and the protection of what they
/// need (D4 applies and stores it).
/// </summary>
internal sealed record XmlCatalogProjection(XmlBackupCatalog? Candidate, ImmutableArray<RestoreChange> Changes,
    ImmutableArray<RestoreConflict> Conflicts, ImmutableArray<XmlSourceOrder> SourceOrders,
    ImmutableArray<XmlLocalRequirement> Requirements, ImmutableArray<XmlRemoval> Removals,
    ImmutableArray<XmlGenerationProtection> Protections);

/// <summary>
/// Output of the workspace projection (D3.5): the candidate workspace, the changes against the local workspace and the
/// conflicts the projection adds. A null candidate means that no workspace exists and none is created. With conflicts,
/// the candidate is only a preview. <see cref="Resets"/> lists every optional reference the candidate resets to a neutral
/// value, one entry per reference in walk order; the preview shows each and the confirmation binds them.
/// <see cref="PublicHttpApprovals"/> are imported image profiles that ask for public HTTP: the candidate never carries the
/// approval, which the user grants locally again.
/// </summary>
internal sealed record XmlWorkspaceProjection(XmlBackupWorkspace? Candidate, ImmutableArray<RestoreChange> Changes,
    ImmutableArray<RestoreConflict> Conflicts, ImmutableArray<XmlPreferenceReset> Resets,
    ImmutableArray<XmlIdentity> PublicHttpApprovals);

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
/// only for an analysis without conflicts of the catalog target. <c>history</c> plans the protection of current
/// generations whose configuration a taken-over item changes.
/// </summary>
internal interface IXmlCatalogMerge
{
    XmlCatalogProjection Merge(XmlRestoreAnalysis analysis, XmlBackupCatalog? local, XmlBackupCatalog? incoming,
        IXmlHistoryDependencies history);
}

/// <summary>Kind of local data that depends on one catalog item.</summary>
internal enum XmlHistoryKind
{
    /// <summary>Index generations of the feed or built with the revision, in any state, with their bodies and values.</summary>
    Generation,
    /// <summary>Acquisitions of the feed (the publication record of each downloaded snapshot).</summary>
    Acquisition,
    /// <summary>The snapshot and last success of the feed.</summary>
    Snapshot,
    /// <summary>
    /// Structural history: structures and monitor events of the feed; observations and structure comparisons
    /// evaluated with the revision.
    /// </summary>
    Observation,
    /// <summary>Update attempts and their reports (the operational record of the feed).</summary>
    Operation,
    /// <summary>The local confirmation of the revision with its evidence.</summary>
    Confirmation,
    /// <summary>The download validator of the source (local cache state, removed with the source).</summary>
    Validator,
    /// <summary>Local permissions of the source: secret reference, network trust, approvals (removed with the source).</summary>
    Permission
}

/// <summary>
/// Local data of one kind that depends on a catalog item. History (generations to confirmations) cannot be
/// rebuilt from the configuration, so removing the item is blocked. Validators and permissions are local state
/// of a source that goes with it; the preview lists them.
/// </summary>
internal sealed record XmlHistoryDependency(XmlHistoryKind Kind, long Count)
{
    internal bool Blocking => Kind < XmlHistoryKind.Validator;
}

/// <summary>One local item the candidate removes and the local data that depends on it.</summary>
internal sealed record XmlRemoval(XmlIdentity Item, ImmutableArray<XmlHistoryDependency> Dependencies)
{
    internal bool Blocked => Dependencies.Any(dependency => dependency.Blocking);
}

/// <summary>States of a generation that is current: published, waiting for activation or being built.</summary>
internal enum XmlGenerationState { Building, Ready, Active }

/// <summary>
/// A current generation of a feed: its revision, snapshot and acquisition, and the generations whose index
/// bodies it shares (incremental reuse; the bodies stay stored in those generations).
/// </summary>
internal sealed record XmlCurrentGeneration(Guid Id, XmlGenerationState State, Guid? Revision, string Snapshot,
    Guid? Acquisition, ImmutableArray<Guid> Bodies);

/// <summary>What changes for a current generation, so that it no longer indexes the configuration.</summary>
internal enum XmlInvalidationReason
{
    /// <summary>The sources of the feed, their order or fallback.</summary>
    Source,
    /// <summary>The mapping revision of the index or the definition of a semantic field it binds.</summary>
    Mapping,
    /// <summary>The effective record keys (the revision's keys or the key fields of the policy).</summary>
    RecordKeys,
    /// <summary>The index definition (mode, record path, paths, fields, trigram) or the index budgets.</summary>
    IndexDefinition
}

/// <summary>
/// Planned invalidation of one current generation and the protection of what it needs (D3.4, used by merge and
/// replace). The application (D4) turns the generation into a historical one under its original IDs and evidence:
/// it is never shown as the current index of the new configuration nor reused incrementally under it. It is
/// not removed by retention, and neither are the generations holding the shared <see cref="Bodies"/> or the
/// <see cref="Snapshots"/> it needs. The protection is stored with the operation, shown in the module and released
/// only by the user. Restoring changes nothing in the generation itself.
/// </summary>
internal sealed record XmlGenerationProtection(XmlIdentity Feed, Guid Generation, XmlGenerationState State,
    ImmutableArray<XmlInvalidationReason> Reasons, Guid? Revision, Guid? Acquisition, ImmutableArray<Guid> Bodies,
    ImmutableArray<string> Snapshots);

/// <summary>
/// Read-only view of local data that depends on catalog items (D3.4): history, evidence and the current
/// generations of each feed. Implemented over the consistent catalog snapshot the plan reads
/// (<see cref="XmlHistoryDependencies"/>); a missing catalog has none.
/// </summary>
internal interface IXmlHistoryDependencies
{
    /// <summary>Local data that depends on the item, by kind in enum order; empty when none.</summary>
    ImmutableArray<XmlHistoryDependency> Of(XmlIdentity identity);

    /// <summary>Current generations of the feed in a stable order.</summary>
    ImmutableArray<XmlCurrentGeneration> CurrentGenerations(Guid feed);

    /// <summary>The snapshot of the feed's last success, if any.</summary>
    string? Snapshot(Guid feed);
}

/// <summary>
/// Replace of the catalog (D3.4, <c>XmlRestoreReplace.cs</c>). The result follows the incoming catalog and the
/// items the user kept; removing an item with history dependencies is a conflict, never a silent deletion.
/// An absent incoming catalog returns the local catalog unchanged (<c>incoming</c> is then null); a present
/// empty catalog removes every local item not kept. Called only for an analysis without conflicts of the
/// catalog target.
/// </summary>
internal interface IXmlCatalogReplace
{
    XmlCatalogProjection Replace(XmlRestoreAnalysis analysis, XmlBackupCatalog? local, XmlBackupCatalog? incoming,
        IXmlHistoryDependencies history);
}

/// <summary>
/// Projection of the workspace (D3.5, <c>XmlRestoreWorkspace.cs</c>) against the result catalog of D3.3 or D3.4. It remaps
/// references of imported items by the identity map, keeps local items with their own references and library names
/// unique, and gives every edge of <see cref="XmlRestoreAnalysis.OptionalReferences"/> its neutral value with one
/// <see cref="XmlPreferenceReset"/> naming the preference and the target. A reset is never silent and a manual scope
/// never becomes <c>All</c>. An absent incoming workspace returns the local workspace with only these resets; a missing
/// one stays missing. The workspace holds no typed file path, so path remapping applies to the catalog sources before
/// the analysis (<see cref="XmlRestorePaths"/>). Called only for an analysis without conflicts.
/// </summary>
internal interface IXmlWorkspaceProjection
{
    XmlWorkspaceProjection Project(XmlRestoreAnalysis analysis, XmlBackupWorkspace? local, XmlBackupWorkspace? incoming,
        XmlBackupCatalog? resultCatalog);
}
