using System.Runtime.Versioning;
using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Backup.V2;

namespace RadimHub.Restore;

// This opt-out only answers questions about independence. It never reads or plans the omitted store.
internal interface IIndependentPreviewOmission
{
    bool MayOmit(RestoreMode mode, IReadOnlyList<string> otherComponentTargets);
}

internal interface IDiskPreviewTarget : IRestoreTarget
{
    IReadOnlyList<string> PreviewDependencies { get; }
    Task<DiskTargetProjection> PlanDiskAsync(BackupComponent input, RestoreMode mode,
        IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths,
        IReadOnlyList<DiskRestoreCandidate> candidates, string recoveryRoot, CancellationToken token);
}

internal sealed record DiskTargetProjection(RestoreRevision Original, IReadOnlyList<RestoreChange> Changes,
    IReadOnlyList<RestoreConflict> Conflicts, IReadOnlyList<PreviewSpaceDemand> FutureSpace);
internal sealed record V2SourceSeal(Guid BackupId, LocalBackupIdentity Identity, long Length, string Sha256);
internal sealed record OmittedPreviewTarget(string Id, string Reason);
internal sealed record V2PreviewWarning(string ComponentId, string Code, string? TargetId, V2WarningText Text);
internal enum V2WarningText { CalendarLayoutUnreadable, ComponentIncomplete }

internal sealed record DiskPreviewStep(IDiskPreviewTarget Target, string StorageIdentity, RestoreRevision Original, LocalBackupIdentity? Parent,
    IReadOnlyList<string> Dependencies, IReadOnlyList<DiskRestoreCandidate> Candidates,
    IReadOnlyList<RestoreChange> Changes, IReadOnlyList<RestoreConflict> Conflicts);

internal sealed class V2RestorePreview(RestorePlanner owner, string recoveryRoot, DiskRestoreWorkspace workspace, string sourcePath, V2SourceSeal source,
    RestorePlan legacyProjection, IReadOnlyList<string> selection, IReadOnlyList<RestoreResolution> choices,
    IReadOnlyList<OmittedPreviewTarget> omitted, IReadOnlyList<DiskPreviewStep> disk,
    IReadOnlyList<V2PreviewWarning> warnings, bool incomplete, IReadOnlyList<PreviewVolumeDemand> capacity,
    IReadOnlyList<string> unknownCapacity, IReadOnlyList<VerifiedComponent> components) : IAsyncDisposable
{
    public Guid Operation => workspace.Operation;
    internal RestorePlanner Owner { get; } = owner;
    internal string RecoveryRoot { get; } = recoveryRoot;
    public Guid PlanId => workspace.Plan;
    public V2SourceSeal Source { get; } = source;
    public RestorePlan LegacyProjection { get; } = legacyProjection;
    public IReadOnlyList<string> SelectedComponents { get; } = selection;
    public IReadOnlyList<RestoreResolution> Choices { get; } = choices;
    public IReadOnlyList<OmittedPreviewTarget> Omitted { get; } = omitted;
    public IReadOnlyList<DiskPreviewStep> Disk { get; } = disk;
    public IReadOnlyList<V2PreviewWarning> Warnings { get; } = warnings;
    public bool Incomplete { get; } = incomplete;
    public IReadOnlyList<PreviewVolumeDemand> Capacity { get; } = capacity;
    public IReadOnlyList<string> UnknownCapacity { get; } = unknownCapacity;
    public IReadOnlyList<VerifiedComponent> Components { get; } = components;
    public bool CleanupComplete => workspace.CleanupComplete;
    public bool HasUnclaimedEntries => workspace.HasUnclaimedEntries;
    internal string SourcePath { get; } = sourcePath;
    public string ConfirmationHash { get; private set; } = "";

    internal void Bind()
    {
        ConfirmationHash = ComputeBinding();
        workspace.Bind();
    }

    [SupportedOSPlatform("windows")]
    internal DiskRestoreWorkspace.Claim BeginClaim(string confirmed, CancellationToken token)
    {
        RequireConfirmation(confirmed);
        if (!LegacyProjection.PreviewOnly || LegacyProjection.Preview.Any(p => p.Conflicts.Count != 0) ||
            Disk.Any(d => d.Conflicts.Count != 0) || Disk.Count + LegacyProjection.Steps.Length is < 1 or > RestoreJournal.MaxTargets)
            throw new InvalidOperationException("Cannot transact an empty, oversized or unresolved preview.");
        return workspace.BeginClaim(token);
    }

    internal string StagingRoot => workspace.Root;

    internal void RequireConfirmation(string confirmed, DiskRestoreWorkspace.Claim? claim = null)
    {
        if (claim is null) workspace.RequireReadable();
        else claim.Check();
        if (ConfirmationHash.Length == 0 || ConfirmationHash != confirmed || confirmed != ComputeBinding())
            throw new RestorePlanChangedException();
    }

    private string ComputeBinding() => Integrity.Hash(JsonSerializer.SerializeToUtf8Bytes(new
    {
        Operation, PlanId, Source, RecoveryRoot, SelectedComponents, LegacyProjection.Mode, LegacyProjection.ConfirmationHash,
        MemoryPlans = LegacyProjection.Steps.Select(step => new
        {
            step.ComponentId, step.TargetId, step.StorageIdentity, step.Preview.Original, step.CandidateHash
        }),
        Choices, Omitted, Warnings, Incomplete, UnknownCapacity,
        FilePlans = Disk.Select(step => new
        {
            step.Target.ComponentId, step.Target.TargetId, step.StorageIdentity, step.Original, step.Parent, step.Dependencies,
            Candidates = step.Candidates.Select(candidate => candidate.Seal), step.Changes, step.Conflicts
        })
    }));

    public ValueTask DisposeAsync() => workspace.DisposeAsync();
}

public sealed partial class RestorePlanner
{
    [SupportedOSPlatform("windows")]
    internal async Task<V2RestorePreview> PreviewV2Async(string sourcePath, string stagingRoot, string recoveryRoot,
        IReadOnlyCollection<string> selection, RestoreMode mode, IReadOnlyCollection<string>? omitTargets = null,
        IEnumerable<RestoreResolution>? resolutions = null, IEnumerable<PathRule>? paths = null,
        CancellationToken token = default, Action<long>? progress = null, TimeProvider? clock = null,
        Func<string, RestoreVolume>? volumes = null)
    {
        if (selection.Count is < 1 or > BackupLimits.ComponentCount || !Enum.IsDefined(mode))
            throw new ArgumentException("Neplatný režim nebo výběr náhledu.");
        clock ??= TimeProvider.System;
        using var preparation = new CancellationTokenSource(DiskRestoreWorkspace.PreparationLimit, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, preparation.Token);
        token = linked.Token;
        var selected = new HashSet<string>(selection, StringComparer.OrdinalIgnoreCase);
        var omitted = new HashSet<string>(omitTargets ?? [], StringComparer.Ordinal);
        if (selected.Count != selection.Count || omitted.Count != (omitTargets?.Count ?? 0))
            throw new ArgumentException("Duplicitní výběr náhledu.");
        token.ThrowIfCancellationRequested();
        sourcePath = Path.GetFullPath(sourcePath);
        recoveryRoot = Path.GetFullPath(recoveryRoot);
        LocalStoragePath.Require(sourcePath);
        await using var source = BackupContentReader.OpenStableFile(sourcePath);
        var sourceIdentity = LocalBackupFile.Identify(source.SafeFileHandle, sourcePath);
        if (source.Length > Budgets.Internal.ArchiveBytes)
            throw new BackupReadException(BackupReadIssue.Limit, "Archive byte budget.");
        var resolveVolume = volumes ?? PreviewCapacity.LocalVolume;
        var workspace = new DiskRestoreWorkspace(stagingRoot, clock ?? TimeProvider.System, resolveVolume);
        try
        {
            var json = new List<BackupComponent>();
            var targets = _targets.Values.Where(target => selected.Contains(target.ComponentId)).ToArray();
            // CLOSE (FIN-6): a sole Prism selection replaced as a whole plans over the four registered participants. When the
            // archive does not carry payload v3 or the store is not provisioned, the existing Prism adapter keeps its
            // preview (the composition offers it as a preview only); a Merge or a mixed selection never reaches the set.
            var prismSet = _prism.Values.Where(target => selected.Contains(target.ComponentId)).ToArray();
            bool prismRequest = prismSet.Length != 0 && selected.Count == 1 && mode == RestoreMode.Replace && omitted.Count == 0 &&
                resolutions?.Any() != true && paths?.Any() != true;
            var legacy = targets;
            if (prismRequest || (targets.Length == 0 && prismSet.Length != 0)) targets = prismSet;
            RequireOmissions(targets, omitted, mode);
            var active = targets.Where(target => !omitted.Contains(target.TargetId)).ToArray();
            var activeIds = active.Select(target => target.TargetId).ToHashSet(StringComparer.Ordinal);
            var choices = BindChoices(resolutions, activeIds);
            var fileTargets = new Dictionary<string, IDiskPreviewTarget>(StringComparer.OrdinalIgnoreCase);
            var archive = await _backups.ReadForPreviewAsync(source, new(selected, Prepare, json.Add, workspace.Stage),
                token, progress).ConfigureAwait(false);
            if (json.Count != selected.Count || json.Any(component => component.Status != BackupComponentStatus.Supported))
                throw new InvalidDataException("Vybraná komponenta chybí nebo je nekompatibilní.");
            // Bind the physical archive using the same stable handle that supplied the verified payloads.
            string sourceHash = await DiskRestoreWorkspace.HashAsync(source, token).ConfigureAwait(false);
            var parts = active.OfType<PrismProjection.Part>().OrderBy(p => p.TargetId, StringComparer.Ordinal).ToArray();
            PrismProjection.Projection? projectionSet = null;
            if (parts.Length != 0)
            {
                if (parts.Length != 4 || active.Length != 4 || selected.Count != 1 || archive.IsIncomplete ||
                    archive.Components.Single(c => c.Id == BackupComponentIds.ImageConverter).PayloadVersion != 3 ||
                    mode != RestoreMode.Replace || omitted.Count != 0 || choices.Length != 0 || paths?.Any() == true ||
                    parts.Any(p => p.Group != parts[0].Group)) throw new InvalidDataException("Unsupported Prism scope.");
                projectionSet = parts[0].Group.Project(json.Single(), mode, token);
                workspace.StagePrism(projectionSet, token);
            }
            var files = workspace.Complete(sourceHash,
                fileTargets.ToDictionary(pair => pair.Key, pair => pair.Value.TargetId, StringComparer.OrdinalIgnoreCase));
            var memory = json.Where(component => parts.Length == 0 && !fileTargets.ContainsKey(component.Id)).ToArray();
            var diskIds = fileTargets.Values.Select(target => target.TargetId).ToHashSet(StringComparer.Ordinal);
            var memoryPlan = BuildPlan(memory, sourceHash, memory.Select(component => component.Id).ToArray(), mode,
                choices.Where(choice => !diskIds.Contains(choice.Key.TargetId)), paths, omitted, previewOnly: true);
            var disk = new List<DiskPreviewStep>();
            var space = new List<PreviewSpaceDemand> { new(sourcePath, source.Length, PreviewSpaceKind.Source, AlreadyAllocated: true) };
            var unknownSpace = new List<string>();
            if (projectionSet != null)
            {
                space.Add(new(recoveryRoot, 2L << 20, PreviewSpaceKind.Working));
                using var held = parts[0].Group.Coordinate();
                if (!parts[0].Group.Inspect(token).SequenceEqual(projectionSet.Original)) throw new RestorePlanChangedException();
                for (int i = 0; i < parts.Length; ++i)
                {
                    var part = parts[i];
                    var candidates = Array.AsReadOnly(files.Where(f => f.Seal.Target == part.TargetId).ToArray());
                    var step = new DiskPreviewStep(part, part.StorageIdentity, projectionSet.Original[i],
                        DiskTransaction.DirectoryId(DiskTransaction.Parent(part)), [], candidates,
                        [new(Guid.Empty, RestoreChangeKind.Changed, null, part.TargetId)], []);
                    part.ValidateSelection(step, mode);
                    disk.Add(step);
                    space.Add(new(recoveryRoot, candidates.Sum(c => c.Seal.Length), PreviewSpaceKind.Publication));
                }
            }
            foreach (var step in memoryPlan.Steps)
            {
                token.ThrowIfCancellationRequested();
                if (step.Target is IReadOnlyPreviewCapacity estimate)
                    space.AddRange(estimate.EstimatePreviewSpace(step.Preview.Candidate, step.Preview.Original, recoveryRoot));
                else
                    unknownSpace.Add(step.TargetId);
            }
            foreach (var candidate in files)
                space.Add(new(workspace.Root, candidate.Seal.Length, PreviewSpaceKind.Candidate, AlreadyAllocated: true));
            foreach (var target in fileTargets.Values.OrderBy(target => target.TargetId, StringComparer.Ordinal))
            {
                token.ThrowIfCancellationRequested();
                var candidates = Array.AsReadOnly(files.Where(file => file.Seal.Target == target.TargetId).ToArray());
                var targetChoices = Array.AsReadOnly(choices.Where(choice => choice.Key.TargetId == target.TargetId).ToArray());
                string identity = target.StorageIdentity;
                string[] dependencies = target.PreviewDependencies.Order(StringComparer.Ordinal).ToArray();
                var revision = target.ReadRevision();
                var projection = await target.PlanDiskAsync(json.Single(component =>
                    component.Id.Equals(target.ComponentId, StringComparison.OrdinalIgnoreCase)), mode, targetChoices,
                    memoryPlan.Paths, candidates, recoveryRoot, token).ConfigureAwait(false);
                if (!RestoreRevision.IsValid(projection.Original) || projection.Original != revision || target.ReadRevision() != revision)
                    throw new RestorePlanChangedException();
                if (projection.Conflicts.Any(conflict => conflict.Key.TargetId != target.TargetId) ||
                    projection.Conflicts.Select(conflict => conflict.Key).Distinct().Count() != projection.Conflicts.Count ||
                    projection.Changes.Any(change => !Enum.IsDefined(change.Kind)))
                    throw new InvalidDataException("Neplatná projekce diskového cíle.");
                if (projection.FutureSpace.Count == 0)
                    unknownSpace.Add(target.TargetId);
                else
                    space.AddRange(projection.FutureSpace);
                LocalBackupIdentity? parent = target is IDiskTransactionTarget tx
                    ? DiskTransaction.DirectoryId(DiskTransaction.Parent(tx)) : null;
                disk.Add(new(target, identity, revision, parent, Array.AsReadOnly(dependencies), candidates,
                    Array.AsReadOnly(projection.Changes.ToArray()), Array.AsReadOnly(projection.Conflicts.ToArray())));
            }

            var warnings = archive.Warnings.Select(warning => new V2PreviewWarning(warning.ComponentId, warning.Code, warning.TargetId,
                warning.ComponentId.Equals(BackupComponentIds.Kalendar, StringComparison.OrdinalIgnoreCase) &&
                warning.Code == "calendar.layout.unreadable" && warning.TargetId == "kalendar.workspace"
                    ? V2WarningText.CalendarLayoutUnreadable : V2WarningText.ComponentIncomplete)).ToArray();
            var capacity = PreviewCapacity.Check(space, resolveVolume, DiskRestoreWorkspace.ReserveBytes);
            var result = new V2RestorePreview(this, recoveryRoot, workspace, sourcePath, new(archive.BackupId, sourceIdentity, source.Length, sourceHash),
                memoryPlan, Array.AsReadOnly(json.Select(component => component.Id).Order(StringComparer.OrdinalIgnoreCase).ToArray()),
                Array.AsReadOnly(choices), Array.AsReadOnly(omitted.Order(StringComparer.Ordinal)
                    .Select(id => new OmittedPreviewTarget(id, "explicit-user-choice")).ToArray()),
                disk.AsReadOnly(), Array.AsReadOnly(warnings), archive.IsIncomplete || omitted.Count != 0, capacity,
                unknownSpace.AsReadOnly(), archive.Components);
            token.ThrowIfCancellationRequested();
            result.Bind();
            return result;

            void Prepare(Manifest manifest)
            {
                long bytes = 0;
                var entries = manifest.Entries.ToDictionary(entry => entry.Name, StringComparer.Ordinal);
                if (prismRequest && legacy.Length != 0 && (manifest.Components.SingleOrDefault(component =>
                        selected.Contains(component.Id))?.PayloadVersion != 3 ||
                    !prismSet.OfType<PrismProjection.Part>().All(part => part.Group.Provisioned)))
                {
                    active = legacy;
                    activeIds = active.Select(target => target.TargetId).ToHashSet(StringComparer.Ordinal);
                }
                int resolved = 0;
                foreach (var component in manifest.Components.Where(component => selected.Contains(component.Id)))
                {
                    resolved++;
                    var group = active.Where(target => target.ComponentId.Equals(component.Id, StringComparison.OrdinalIgnoreCase)).ToArray();
                    if (group.Length == 0)
                        throw new InvalidDataException("Vybraná komponenta nemá účastnící se cíl.");
                    if (component.Files.Length == 0)
                        continue;
                    if (group is not [IDiskPreviewTarget diskTarget] || _componentPlanners.ContainsKey(component.Id)
                        || diskTarget.PreviewDependencies.Any(id => !activeIds.Contains(id)))
                        throw new InvalidDataException("Binární komponenta nemá úplný diskový plánovací kontrakt.");
                    // SPB-R06-F01: the domain revision must equal the core authority before anything is staged.
                    if (diskTarget is IDiskTransactionTarget participant &&
                        diskTarget.ReadRevision() != DiskTransaction.Authoritative(participant, token))
                        throw new RestorePlanChangedException();
                    fileTargets.Add(component.Id, diskTarget);
                    foreach (var file in component.Files)
                        bytes = checked(bytes + entries[file.Entry].Size);
                }
                if (resolved != selected.Count)
                    throw new InvalidDataException("Vybraná komponenta v záloze chybí.");
                if (active.OfType<IDiskPreviewTarget>().Any(target => target is not PrismProjection.Part && !fileTargets.ContainsKey(target.ComponentId)))
                    throw new InvalidDataException("Diskovému cíli chybí binární zdroje.");
                workspace.Prepare(bytes);
            }
        }
        catch (Exception error)
        {
            await workspace.DisposeAsync().ConfigureAwait(false);
            if (!workspace.CleanupComplete)
                error.Data["RadimHub.PreviewCleanupIncomplete"] = true;
            throw;
        }
    }

    internal async Task RevalidateV2Async(V2RestorePreview preview, string confirmation, CancellationToken token = default)
    {
        preview.RequireConfirmation(confirmation);
        await using var source = BackupContentReader.OpenStableFile(preview.SourcePath);
        if (LocalBackupFile.Identify(source.SafeFileHandle, preview.SourcePath) != preview.Source.Identity ||
            source.Length != preview.Source.Length || await DiskRestoreWorkspace.HashAsync(source, token).ConfigureAwait(false) != preview.Source.Sha256)
            throw new RestorePlanChangedException();
        RevalidateTargets(preview, token);
        foreach (var candidate in preview.Disk.SelectMany(step => step.Candidates))
            await candidate.ReadAsync((_, _) => Task.FromResult(true), token).ConfigureAwait(false);
        preview.RequireConfirmation(confirmation);
    }

    internal void RevalidateTargets(V2RestorePreview preview, CancellationToken token)
    {
        if (preview.Owner != this) throw new RestorePlanChangedException();
        if (OperatingSystem.IsWindows() && preview.Disk.FirstOrDefault()?.Target is PrismProjection.Part prism &&
            !prism.Group.Inspect(token).SequenceEqual(preview.Disk.Select(s => s.Original))) throw new RestorePlanChangedException();
        var selected = preview.SelectedComponents.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var registered = (preview.Disk.FirstOrDefault()?.Target is PrismProjection.Part ? _prism.Values : _targets.Values)
            .Where(target => selected.Contains(target.ComponentId)).ToArray();
        var omitted = preview.Omitted.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        RequireOmissions(registered, omitted, preview.LegacyProjection.Mode);
        if (!registered.Where(t => !omitted.Contains(t.TargetId)).ToHashSet(ReferenceEqualityComparer.Instance)
            .SetEquals(preview.LegacyProjection.Steps.Select(s => s.Target).Concat(preview.Disk.Select(s => s.Target))))
            throw new RestorePlanChangedException();
        foreach (var step in preview.LegacyProjection.Steps)
        {
            token.ThrowIfCancellationRequested();
            if (step.Target.StorageIdentity != step.StorageIdentity || step.Target.ReadRevision() != step.Preview.Original)
                throw new RestorePlanChangedException();
            step.RequireCandidate();
        }
        foreach (var step in preview.Disk)
        {
            token.ThrowIfCancellationRequested();
            if (step.Target is IDiskTransactionTarget tx && (!OperatingSystem.IsWindows() ||
                    step.Parent != DiskTransaction.DirectoryId(DiskTransaction.Parent(tx)) ||
                    step.Original != DiskTransaction.Authoritative(tx, token)) ||
                step.Target.StorageIdentity != step.StorageIdentity || step.Target.ReadRevision() != step.Original ||
                !step.Target.PreviewDependencies.Order(StringComparer.Ordinal).SequenceEqual(step.Dependencies))
                throw new RestorePlanChangedException();
        }
    }

    private void RequireOmissions(IReadOnlyCollection<IRestoreTarget> targets, IReadOnlySet<string> omitted, RestoreMode mode)
    {
        if (omitted.Count != 0 && (omitted.Count != 1 || !omitted.Contains("kalendar.workspace") ||
            !targets.Any(t => t.TargetId == "kalendar.calendar" &&
                t.ComponentId.Equals(BackupComponentIds.Kalendar, StringComparison.OrdinalIgnoreCase))))
            throw new InvalidDataException("Unsupported omission for journal version 2.");
        foreach (string id in omitted)
        {
            var target = targets.SingleOrDefault(target => target.TargetId == id);
            if (target is not IIndependentPreviewOmission policy ||
                !target.ComponentId.Equals(BackupComponentIds.Kalendar, StringComparison.OrdinalIgnoreCase) ||
                _componentPlanners.ContainsKey(target.ComponentId) ||
                !policy.MayOmit(mode, targets.Where(peer => !omitted.Contains(peer.TargetId) &&
                    peer.ComponentId.Equals(target.ComponentId, StringComparison.OrdinalIgnoreCase)).Select(peer => peer.TargetId).ToArray()))
                throw new InvalidDataException("Cíl náhledu je povinný, neznámý nebo doménově závislý.");
        }
    }
}
