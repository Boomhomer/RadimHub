using System.Collections.Immutable;
using RadimHub.Backup;

namespace RadimHub.Restore;

/// <summary>One coordinator target projected from a shared component snapshot.</summary>
public sealed record ComponentRestoreProjection(string TargetId, RestoreRevision Original,
    ImmutableArray<byte> Candidate, ImmutableArray<RestoreChange> Changes, ImmutableArray<RestoreConflict> Conflicts);

/// <summary>
/// Contains a projection for every registered target, including unchanged dependencies.
/// The optional identity map is a canonical, component-owned encoding bound to confirmation.
/// Changes and conflicts within each projection must be in deterministic order.
/// </summary>
public sealed record ComponentRestorePlan(ImmutableArray<ComponentRestoreProjection> Targets,
    ImmutableArray<byte> IdentityMap = default);

/// <summary>
/// Plans all targets of a component together from one consistent, read-only snapshot.
/// The provider must acquire and verify that snapshot using its stores' read protocol
/// and return the revision from that snapshot for each projection. Planning may not
/// create or migrate a store, publish data, or contact configured sources.
/// </summary>
public interface IComponentRestorePlanner
{
    string ComponentId { get; }
    ComponentRestorePlan Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions,
        PathRemapper paths);
}

/// <summary>Validates the confirmed projections together against live stores, under the coordinator's restore gate.</summary>
public interface IComponentRestoreValidator
{
    void Validate(ComponentRestoreValidation confirmation, CancellationToken token);
}

public sealed record ComponentRestoreValidation(RestoreMode Mode, ImmutableArray<ComponentRestoreProjection> Projections,
    ImmutableArray<byte> IdentityMap, ImmutableArray<RestoreResolution> Resolutions, PathRemapper Paths);
