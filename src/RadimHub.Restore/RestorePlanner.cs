using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using RadimHub.Backup;

namespace RadimHub.Restore;

public sealed record ComponentPreview(string ComponentId, string TargetId, IReadOnlyList<RestoreChange> Changes,
    IReadOnlyList<RestoreConflict> Conflicts, IReadOnlyList<RestorePreviewSection>? Sections = null);

public sealed class RestorePlan
{
    internal RestorePlan(string hash, string backupHash, RestoreMode mode, PlanStep[] steps,
        ImmutableDictionary<string, ImmutableArray<byte>> identityMaps, ImmutableArray<RestoreResolution> resolutions, PathRemapper paths)
    {
        ConfirmationHash = hash;
        BackupHash = backupHash;
        Mode = mode;
        Steps = steps;
        IdentityMaps = identityMaps;
        Resolutions = resolutions;
        Paths = paths;
        Preview = Array.AsReadOnly(steps.Select(step => new ComponentPreview(step.ComponentId, step.TargetId,
            Array.AsReadOnly(step.Preview.Changes.ToArray()), Array.AsReadOnly(step.Preview.Conflicts.ToArray()),
            step.Preview.Sections is { Count: > 0 } sections ? Array.AsReadOnly(sections.ToArray()) : null)).ToArray());
    }

    public string ConfirmationHash { get; }
    public string BackupHash { get; }
    public RestoreMode Mode { get; }
    public IReadOnlyList<ComponentPreview> Preview { get; }
    public bool CanApply => !PreviewOnly && Preview.All(p => p.Conflicts.Count == 0);
    internal bool PreviewOnly { get; init; }
    internal PlanStep[] Steps { get; }
    internal ImmutableDictionary<string, ImmutableArray<byte>> IdentityMaps { get; }
    internal ImmutableArray<RestoreResolution> Resolutions { get; }
    internal PathRemapper Paths { get; }
}

internal sealed record PlanStep(IRestoreTarget Target, string ComponentId, string TargetId, string StorageIdentity, TargetPreview Preview)
{
    internal string CandidateHash { get; } = Integrity.Hash(Preview.Candidate);

    internal void RequireCandidate()
    {
        if (Integrity.Hash(Preview.Candidate) != CandidateHash) throw new InvalidDataException("RestoreCandidateChanged");
    }
}

public sealed partial class RestorePlanner
{
    private readonly BackupEngine _backups;
    private readonly Dictionary<string, IRestoreTarget> _targets = new(StringComparer.Ordinal);
    // SPB-V2-07B-CLOSE (FIN-6): the four participants of one Prism set are kept apart from the ordinary targets. Their
    // target IDs may repeat those of the existing Prism adapter; the storage identity tells them apart. Only a complete
    // Prism v3 Replace plans over them, and Resolve finds them for the journal and the startup recovery.
    private readonly Dictionary<string, IRestoreTarget> _prism = new(StringComparer.Ordinal);
    internal IEnumerable<IRestoreTarget> RegisteredTargets => _targets.Values.Concat(_prism.Values);
    private readonly Dictionary<string, IComponentRestorePlanner> _componentPlanners = new(StringComparer.OrdinalIgnoreCase);

    public RestorePlanner(BackupEngine backups, IEnumerable<IRestoreTarget> targets)
        : this(backups, targets, [])
    {
    }

    public RestorePlanner(BackupEngine backups, IEnumerable<IRestoreTarget> targets,
        IEnumerable<IComponentRestorePlanner> componentPlanners)
    {
        _backups = backups;
        var identities = new HashSet<string>(StringComparer.Ordinal);
        foreach (var target in targets)
            if (string.IsNullOrWhiteSpace(target.TargetId) || string.IsNullOrWhiteSpace(target.ComponentId) ||
                string.IsNullOrWhiteSpace(target.StorageIdentity) || !identities.Add(target.StorageIdentity) ||
                !(OperatingSystem.IsWindows() && target is PrismProjection.Part ? _prism : _targets).TryAdd(target.TargetId, target))
                throw new ArgumentException("Nejednoznačná registrace úložiště obnovy.", nameof(targets));
        if (_prism.Count != 0 && (!OperatingSystem.IsWindows() || !OneSet(_prism.Values)))
            throw new ArgumentException("Neúplná registrace sady Prism.", nameof(targets));

        var targetComponents = _targets.Values.Select(target => target.ComponentId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var planner in componentPlanners)
            if (!targetComponents.Contains(planner.ComponentId) || !_componentPlanners.TryAdd(planner.ComponentId, planner))
                throw new ArgumentException("Duplicitní komponentový plánovač nebo komponenta bez cíle obnovy.", nameof(componentPlanners));
    }

    public RestorePlan Preview(ReadOnlyMemory<byte> bytes, IReadOnlyCollection<string> selection, RestoreMode mode,
        IEnumerable<RestoreResolution>? resolutions = null, IEnumerable<PathRule>? paths = null)
    {
        if (selection.Count == 0 || !Enum.IsDefined(mode)) throw new ArgumentException("Neplatný režim nebo výběr obnovy.");
        if (bytes.Length > BackupLimits.DocumentBytes) throw new InvalidDataException("Záloha je příliš velká.");
        byte[] source = bytes.ToArray();
        string backupHash = Integrity.Hash(source);
        var document = _backups.Validate(source);
        return BuildPlan(document.Components, backupHash, selection, mode, resolutions, paths);
    }

    private RestorePlan BuildPlan(IEnumerable<BackupComponent> inputComponents, string backupHash,
        IReadOnlyCollection<string> selection, RestoreMode mode, IEnumerable<RestoreResolution>? resolutions,
        IEnumerable<PathRule>? paths, IReadOnlySet<string>? omitted = null, bool previewOnly = false)
    {
        var components = inputComponents.ToDictionary(component => component.Id, StringComparer.OrdinalIgnoreCase);
        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var targets = new List<IRestoreTarget>();
        foreach (string id in selection)
        {
            if (!selected.Add(id) || !components.TryGetValue(id, out var input) || input.Status != BackupComponentStatus.Supported)
                throw new InvalidDataException("Vybraná komponenta chybí, je nekompatibilní nebo duplicitní.");
            var group = _targets.Values.Where(target => target.ComponentId.Equals(id, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (group.Length == 0) throw new InvalidDataException("Vybraná komponenta nemá adaptér obnovy.");
            targets.AddRange(group.Where(target => omitted?.Contains(target.TargetId) != true));
        }
        var choices = BindChoices(resolutions, targets.Select(target => target.TargetId).ToHashSet(StringComparer.Ordinal));

        var orderedTargets = targets.OrderBy(target => target.TargetId, StringComparer.Ordinal).ToArray();
        var groupedTargets = orderedTargets.GroupBy(target => target.ComponentId, StringComparer.OrdinalIgnoreCase)
            .Where(group => _componentPlanners.ContainsKey(group.Key)).ToArray();
        var pathRules = paths ?? [];
        if (groupedTargets.Length > 0) pathRules = pathRules.OrderBy(rule => rule.From.Value, StringComparer.Ordinal);
        var remapper = new PathRemapper(pathRules);
        var projections = new Dictionary<string, TargetPreview>(StringComparer.Ordinal);
        var componentBindings = new List<(string ComponentId, ImmutableArray<byte> IdentityMap)>();
        long remaining = BackupLimits.DocumentBytes;
        void AccountCandidate(int length)
        {
            if (previewOnly && (remaining -= length) < 0)
                throw new InvalidDataException("Souhrnný rozpočet paměťových kandidátů V2 byl překročen.");
        }

        foreach (var group in groupedTargets)
        {
            var groupTargets = group.ToDictionary(target => target.TargetId, StringComparer.Ordinal);
            var groupChoices = Array.AsReadOnly(choices.Where(choice => groupTargets.ContainsKey(choice.Key.TargetId)).ToArray());
            var plan = PlanComponent(_componentPlanners[group.Key], components[group.Key], groupTargets, mode, groupChoices, remapper);
            foreach (var projection in plan.Targets)
            {
                AccountCandidate(projection.Candidate.Length);
                projections.Add(projection.TargetId, new(projection.Original, projection.Candidate.ToArray(),
                    projection.Changes, projection.Conflicts, projection.Sections.IsDefault ? null : projection.Sections));
            }
            componentBindings.Add((group.Key, plan.IdentityMap));
        }

        var steps = orderedTargets.Select(target =>
        {
            string component = target.ComponentId, id = target.TargetId, identity = target.StorageIdentity;
            if (projections.TryGetValue(id, out var projection)) return new PlanStep(target, component, id, identity, projection);
            var projected = target.Plan(components[component], mode,
                Array.AsReadOnly(choices.Where(choice => choice.Key.TargetId == id).ToArray()), remapper);
            AccountCandidate(projected.Candidate.Length);
            return new PlanStep(target, component, id, identity, projected with
            {
                Candidate = projected.Candidate.ToArray(),
                Changes = Array.AsReadOnly(projected.Changes.ToArray()),
                Conflicts = Array.AsReadOnly(projected.Conflicts.ToArray())
            });
        }).ToArray();
        var binding = new
        {
            backupHash, mode, choices, paths = remapper.Rules,
            Steps = steps.Select(step => new
            {
                step.ComponentId, step.TargetId, step.StorageIdentity,
                step.Preview.Original, step.CandidateHash,
                step.Preview.Changes, step.Preview.Conflicts
            })
        };
        byte[] confirmation = componentBindings.Count == 0 ? JsonSerializer.SerializeToUtf8Bytes(binding) :
            JsonSerializer.SerializeToUtf8Bytes(new
            {
                binding,
                ComponentPlans = componentBindings.Select(component => new
                {
                    component.ComponentId,
                    IdentityMapHash = component.IdentityMap.IsDefaultOrEmpty ? null : Integrity.Hash(component.IdentityMap.AsSpan())
                })
            });
        return new(Integrity.Hash(confirmation), backupHash, mode, steps,
            componentBindings.ToImmutableDictionary(item => item.ComponentId, item => item.IdentityMap, StringComparer.OrdinalIgnoreCase),
            [.. choices], remapper) { PreviewOnly = previewOnly };
    }

    private static RestoreResolution[] BindChoices(IEnumerable<RestoreResolution>? resolutions, IReadOnlySet<string> targetIds)
    {
        var choices = (resolutions ?? []).OrderBy(r => r.Key.TargetId, StringComparer.Ordinal).ThenBy(r => r.Key.ItemId)
            .ThenBy(r => r.Key.Kind).ThenBy(r => r.Key.RelatedId).ToArray();
        if (choices.Select(choice => choice.Key).Distinct().Count() != choices.Length ||
            choices.Any(choice => !targetIds.Contains(choice.Key.TargetId) || !Enum.IsDefined(choice.Choice) || !Enum.IsDefined(choice.Key.Kind)))
            throw new ArgumentException("Řešení konfliktu je neplatné, duplicitní nebo mimo rozsah výběru.", nameof(resolutions));
        return choices;
    }

    internal void ValidateComponents(RestorePlan plan, CancellationToken token)
    {
        foreach (var group in plan.Steps.GroupBy(step => step.ComponentId, StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            foreach (var step in group) step.RequireCandidate();
            if (_componentPlanners.GetValueOrDefault(group.Key) is IComponentRestoreValidator validator)
                validator.Validate(new(plan.Mode, [.. group.Select(step => new ComponentRestoreProjection(step.TargetId, step.Preview.Original,
                    [.. step.Preview.Candidate], [.. step.Preview.Changes], [.. step.Preview.Conflicts]))],
                    plan.IdentityMaps[group.Key], plan.Resolutions, plan.Paths), token);
        }
    }

    private static ComponentRestorePlan PlanComponent(IComponentRestorePlanner planner, BackupComponent input,
        Dictionary<string, IRestoreTarget> targets, RestoreMode mode, IReadOnlyList<RestoreResolution> choices, PathRemapper paths)
    {
        var original = targets.ToDictionary(pair => pair.Key, pair => pair.Value.ReadRevision(), StringComparer.Ordinal);
        var plan = planner.Plan(input, mode, choices, paths);
        if (plan is null || plan.Targets.IsDefault || plan.Targets.Length != targets.Count)
            throw new InvalidDataException("Komponentový plán musí zahrnovat všechny registrované cíle.");

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var projection in plan.Targets)
        {
            if (projection is null || string.IsNullOrEmpty(projection.TargetId) ||
                !original.TryGetValue(projection.TargetId, out var revision) || !seen.Add(projection.TargetId) ||
                !RestoreRevision.IsValid(projection.Original) ||
                projection.Candidate.IsDefault || projection.Changes.IsDefault || projection.Conflicts.IsDefault ||
                projection.Changes.Any(change => change is null || !Enum.IsDefined(change.Kind)) ||
                projection.Conflicts.Any(conflict => conflict?.Key is null || conflict.Key.TargetId != projection.TargetId ||
                    !Enum.IsDefined(conflict.Key.Kind)) ||
                projection.Conflicts.Select(conflict => conflict.Key).Distinct().Count() != projection.Conflicts.Length ||
                (!projection.Sections.IsDefault && projection.Sections.Any(section => section is null ||
                    string.IsNullOrWhiteSpace(section.Title) || section.Lines is null || section.Lines.Any(string.IsNullOrWhiteSpace))))
                throw new InvalidDataException("Komponentový plán obsahuje neplatnou nebo duplicitní cílovou projekci.");
            if (projection.Original != revision || targets[projection.TargetId].ReadRevision() != revision)
                throw new RestorePlanChangedException();
        }
        return plan;
    }

    /// <summary>
    /// CLOSE (FIN-6): joins the four participants of one Prism set to a planner whose registry already holds the existing
    /// Prism adapter (same target IDs, other storage identities). Called once, by the internal composition, after the
    /// planner is built and before its startup recovery or any preview; never again.
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    internal void AddPrismSet(IEnumerable<IRestoreTarget> participants)
    {
        var set = participants.ToArray();
        if (_prism.Count != 0 || set.Any(part => part is not PrismProjection.Part || string.IsNullOrWhiteSpace(part.StorageIdentity)) ||
            !OneSet(set) || set.Select(part => part.TargetId).Distinct(StringComparer.Ordinal).Count() != 4 ||
            RegisteredTargets.Select(target => target.StorageIdentity).Intersect(set.Select(part => part.StorageIdentity),
                StringComparer.Ordinal).Any() || set.Select(part => part.StorageIdentity).Distinct(StringComparer.Ordinal).Count() != 4)
            throw new ArgumentException("Neúplná registrace sady Prism.", nameof(participants));
        foreach (var part in set) _prism.Add(part.TargetId, part);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static bool OneSet(IEnumerable<IRestoreTarget> parts) =>
        parts.Count() == 4 && parts.Cast<PrismProjection.Part>().Select(part => part.Group).Distinct().Count() == 1;

    internal IRestoreTarget Resolve(string id, string storageIdentity)
    {
        if (_targets.TryGetValue(id, out var target) && target.StorageIdentity == storageIdentity) return target;
        if (_prism.TryGetValue(id, out target) && target.StorageIdentity == storageIdentity) return target;
        throw new InvalidDataException("Místní úložiště neodpovídá evidenci obnovy.");
    }
}

internal static class Integrity
{
    internal static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    internal static string HashFile(string path)
    {
        using var input = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(input));
    }
    internal static bool IsHash(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
}
