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
/// items, in a replace the imported items plus local items the user kept. <see cref="Conflicts"/> are
/// sorted and unique; any conflict blocks confirmation. <see cref="OptionalReferences"/> are optional
/// workspace preferences without a target in the result, which the workspace projection (D3.5)
/// resets to a neutral value and reports.
/// </summary>
internal sealed record XmlRestoreAnalysis(RestoreMode Mode, XmlRestoreGraph Local, XmlRestoreGraph Incoming,
    XmlIdentityMap Map, XmlRestoreGraph Result, ImmutableArray<RestoreConflict> Conflicts,
    ImmutableArray<XmlRestoreEdge> OptionalReferences)
{
    internal bool Blocked => !Conflicts.IsEmpty;

    /// <summary>Conflicts of one restore target, in the order of the analysis.</summary>
    internal ImmutableArray<RestoreConflict> ConflictsOf(string targetId) =>
        [.. Conflicts.Where(conflict => conflict.Key.TargetId == targetId)];
}

/// <summary>
/// Output of one target projection: the candidate portable part, the changes against the local part
/// and the conflicts the projection adds to those of the analysis. Assembling the candidate bytes,
/// revisions and the component plan is D3.6.
/// </summary>
internal sealed record XmlCatalogProjection(XmlBackupCatalog Candidate, ImmutableArray<RestoreChange> Changes,
    ImmutableArray<RestoreConflict> Conflicts);

/// <inheritdoc cref="XmlCatalogProjection"/>
internal sealed record XmlWorkspaceProjection(XmlBackupWorkspace Candidate, ImmutableArray<RestoreChange> Changes,
    ImmutableArray<RestoreConflict> Conflicts);

/// <summary>
/// Merge of the catalog (D3.3, <c>XmlRestoreMerge.cs</c>). Adds imported items to the local catalog by the
/// identity map and keeps every local item and reference that the map does not replace. Called only for
/// an analysis without conflicts of the catalog target.
/// </summary>
internal interface IXmlCatalogMerge
{
    XmlCatalogProjection Merge(XmlRestoreAnalysis analysis, XmlBackupCatalog? local, XmlBackupCatalog incoming);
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
/// </summary>
internal interface IXmlCatalogReplace
{
    XmlCatalogProjection Replace(XmlRestoreAnalysis analysis, XmlBackupCatalog? local, XmlBackupCatalog incoming,
        IXmlHistoryDependencies history);
}

/// <summary>
/// Projection of the workspace (D3.5, <c>XmlRestoreWorkspace.cs</c>) against the result catalog of D3.3 or
/// D3.4: remaps references by the identity map, resets <see cref="XmlRestoreAnalysis.OptionalReferences"/>,
/// keeps library names unique and remaps file paths with the confirmed <see cref="PathRemapper"/>.
/// </summary>
internal interface IXmlWorkspaceProjection
{
    XmlWorkspaceProjection Project(XmlRestoreAnalysis analysis, XmlBackupWorkspace? local, XmlBackupWorkspace incoming,
        XmlBackupCatalog? resultCatalog, PathRemapper paths);
}
