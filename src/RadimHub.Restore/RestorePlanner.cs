using System.Security.Cryptography;
using System.Text.Json;
using RadimHub.Backup;

namespace RadimHub.Restore;

public sealed record ComponentPreview(string ComponentId, string TargetId, IReadOnlyList<RestoreChange> Changes,
    IReadOnlyList<RestoreConflict> Conflicts);

public sealed class RestorePlan
{
    internal RestorePlan(string hash, string backupHash, RestoreMode mode, PlanStep[] steps)
    {
        ConfirmationHash = hash;
        BackupHash = backupHash;
        Mode = mode;
        Steps = steps;
        Preview = Array.AsReadOnly(steps.Select(step => new ComponentPreview(step.ComponentId, step.TargetId,
            Array.AsReadOnly(step.Preview.Changes.ToArray()), Array.AsReadOnly(step.Preview.Conflicts.ToArray()))).ToArray());
    }

    public string ConfirmationHash { get; }
    public string BackupHash { get; }
    public RestoreMode Mode { get; }
    public IReadOnlyList<ComponentPreview> Preview { get; }
    public bool CanApply => Preview.All(p => p.Conflicts.Count == 0);
    internal PlanStep[] Steps { get; }
}

internal sealed record PlanStep(IRestoreTarget Target, string ComponentId, string TargetId, string StorageIdentity, TargetPreview Preview);

public sealed class RestorePlanner
{
    private readonly BackupEngine _backups;
    private readonly Dictionary<string, IRestoreTarget> _targets = new(StringComparer.Ordinal);

    public RestorePlanner(BackupEngine backups, IEnumerable<IRestoreTarget> targets)
    {
        _backups = backups;
        var identities = new HashSet<string>(StringComparer.Ordinal);
        foreach (var target in targets)
            if (string.IsNullOrWhiteSpace(target.TargetId) || string.IsNullOrWhiteSpace(target.ComponentId) ||
                string.IsNullOrWhiteSpace(target.StorageIdentity) || !identities.Add(target.StorageIdentity) ||
                !_targets.TryAdd(target.TargetId, target))
                throw new ArgumentException("Nejednoznačná registrace úložiště obnovy.", nameof(targets));
    }

    public RestorePlan Preview(ReadOnlyMemory<byte> bytes, IReadOnlyCollection<string> selection, RestoreMode mode,
        IEnumerable<RestoreResolution>? resolutions = null, IEnumerable<PathRule>? paths = null)
    {
        if (selection.Count == 0 || !Enum.IsDefined(mode)) throw new ArgumentException("Neplatný režim nebo výběr obnovy.");
        if (bytes.Length > BackupLimits.DocumentBytes) throw new InvalidDataException("Záloha je příliš velká.");
        byte[] source = bytes.ToArray();
        string backupHash = Integrity.Hash(source);
        var document = _backups.Validate(source);
        var components = document.Components.ToDictionary(component => component.Id, StringComparer.OrdinalIgnoreCase);
        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var targets = new List<IRestoreTarget>();
        foreach (string id in selection)
        {
            if (!selected.Add(id) || !components.TryGetValue(id, out var input) || input.Status != BackupComponentStatus.Supported)
                throw new InvalidDataException("Vybraná komponenta chybí, je nekompatibilní nebo duplicitní.");
            var group = _targets.Values.Where(target => target.ComponentId.Equals(id, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (group.Length == 0) throw new InvalidDataException("Vybraná komponenta nemá adaptér obnovy.");
            targets.AddRange(group);
        }
        var choices = (resolutions ?? []).OrderBy(r => r.Key.TargetId, StringComparer.Ordinal).ThenBy(r => r.Key.ItemId)
            .ThenBy(r => r.Key.Kind).ThenBy(r => r.Key.RelatedId).ToArray();
        var targetIds = targets.Select(target => target.TargetId).ToHashSet(StringComparer.Ordinal);
        if (choices.Select(choice => choice.Key).Distinct().Count() != choices.Length ||
            choices.Any(choice => !targetIds.Contains(choice.Key.TargetId) || !Enum.IsDefined(choice.Choice) || !Enum.IsDefined(choice.Key.Kind)))
            throw new ArgumentException("Řešení konfliktu je neplatné, duplicitní nebo mimo rozsah výběru.", nameof(resolutions));

        var remapper = new PathRemapper(paths ?? []);
        var steps = targets.OrderBy(target => target.TargetId, StringComparer.Ordinal).Select(target =>
        {
            string component = target.ComponentId, id = target.TargetId, identity = target.StorageIdentity;
            var projected = target.Plan(components[component], mode,
                Array.AsReadOnly(choices.Where(choice => choice.Key.TargetId == id).ToArray()), remapper);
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
                step.Preview.Original, CandidateHash = Integrity.Hash(step.Preview.Candidate),
                step.Preview.Changes, step.Preview.Conflicts
            })
        };
        return new(Integrity.Hash(JsonSerializer.SerializeToUtf8Bytes(binding)), backupHash, mode, steps);
    }

    internal IRestoreTarget Resolve(string id, string storageIdentity)
    {
        if (!_targets.TryGetValue(id, out var target) || target.StorageIdentity != storageIdentity)
            throw new InvalidDataException("Místní úložiště neodpovídá evidenci obnovy.");
        return target;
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
