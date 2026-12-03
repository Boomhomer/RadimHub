using RadimHub.Backup;
using RadimHub.Profiles;
using RadimHub.Restore;

namespace RadimHub.Integration;

/// <summary>Optional local provider, instantiated independently of the module and its editors.</summary>
public interface IComponentDataProvider
{
    string ComponentId { get; }
    void Register(ComponentData registration);
}

public sealed record ComponentSettings<T>(Func<T> Read, Action<T> Validate) where T : notnull;

public sealed class ComponentData
{
    private readonly Dictionary<string, object> _profiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<IRestoreTarget> _targets = [];
    private object? _settings;
    private bool _sealed;

    internal ComponentData(string id) => Id = id;
    public string Id { get; }
    internal BackupAdapter? Backup { get; private set; }
    internal IReadOnlyList<IRestoreTarget> Targets => _targets;
    internal IComponentRestorePlanner? RestorePlanner { get; private set; }

    public void AddSettings<T>(ComponentSettings<T> settings) where T : notnull
    {
        RequireOpen();
        ArgumentNullException.ThrowIfNull(settings.Read);
        ArgumentNullException.ThrowIfNull(settings.Validate);
        if (_settings is not null) throw new ArgumentException("Komponenta již má registraci nastavení.");
        _settings = settings;
    }

    public void AddProfile<T>(ProfileFamily<T> family) where T : notnull
    {
        RequireOpen();
        if (!Owns(family.ComponentId) || !_profiles.TryAdd(family.ProfileKind, family))
            throw new ArgumentException("Duplicitní nebo cizí rodina profilů.");
    }

    public void AddBackup(BackupAdapter adapter)
    {
        RequireOpen();
        if (!Owns(adapter.Id) || Backup is not null) throw new ArgumentException("Duplicitní nebo cizí zálohovací adaptér.");
        Backup = adapter;
    }

    public void AddRestore(IRestoreTarget target)
    {
        RequireOpen();
        if (!Owns(target.ComponentId)) throw new ArgumentException("Cizí cíl obnovy.");
        _targets.Add(target);
    }

    public void AddRestorePlanner(IComponentRestorePlanner planner)
    {
        RequireOpen();
        if (!Owns(planner.ComponentId) || RestorePlanner is not null)
            throw new ArgumentException("Duplicitní nebo cizí komponentový plánovač obnovy.");
        RestorePlanner = planner;
    }

    public ComponentSettings<T> Settings<T>() where T : notnull =>
        _settings as ComponentSettings<T> ?? throw new InvalidOperationException("Chybí registrace nastavení požadovaného typu.");

    /// <summary>Use the lifecycle writer lease around any mutation of the returned store.</summary>
    public ProfileStore<T> OpenProfiles<T>(string directory, string kind) where T : notnull =>
        _profiles.GetValueOrDefault(kind) is ProfileFamily<T> family ? new(directory, family) :
            throw new InvalidOperationException("Chybí registrace rodiny profilů požadovaného typu.");

    internal void Seal() => _sealed = true;
    private bool Owns(string id) => Id.Equals(id, StringComparison.OrdinalIgnoreCase);
    private void RequireOpen()
    {
        if (_sealed) throw new InvalidOperationException("Registrace komponenty je uzavřená.");
    }
}

public sealed class ComponentRegistry
{
    private readonly Dictionary<string, ComponentData> _components = new(StringComparer.OrdinalIgnoreCase);
    public BackupRegistry Backups { get; }
    internal IReadOnlyList<IRestoreTarget> Targets { get; }
    internal IReadOnlyList<IComponentRestorePlanner> RestorePlanners { get; }

    public ComponentRegistry(IEnumerable<IComponentDataProvider> providers)
    {
        foreach (var provider in providers)
        {
            string id = provider.ComponentId;
            if (!ValidId(id) || !_components.TryAdd(id, new(id)))
                throw new ArgumentException("Neplatné nebo duplicitní ID poskytovatele.", nameof(providers));
            var component = _components[id];
            provider.Register(component);
            component.Seal();
        }
        Backups = new(_components.Values.Select(component => component.Backup).OfType<BackupAdapter>());
        Targets = _components.Values.SelectMany(component => component.Targets).ToArray();
        RestorePlanners = _components.Values.Select(component => component.RestorePlanner).OfType<IComponentRestorePlanner>().ToArray();
        if (Targets.Select(target => target.TargetId).Distinct(StringComparer.OrdinalIgnoreCase).Count() != Targets.Count ||
            Targets.Select(target => target.StorageIdentity).Distinct(StringComparer.OrdinalIgnoreCase).Count() != Targets.Count ||
            Targets.Any(target => string.IsNullOrWhiteSpace(target.TargetId) || string.IsNullOrWhiteSpace(target.StorageIdentity)))
            throw new ArgumentException("Nejednoznačná registrace úložiště obnovy.", nameof(providers));
    }

    public ComponentData Get(string id) => _components[id];

    internal bool IsComplete(IReadOnlyCollection<string> requiredIds) => requiredIds.Count > 0 &&
        requiredIds.All(id => _components.ContainsKey(id)) &&
        _components.Values.All(component => component.Backup is not null && component.Targets.Count > 0);

    internal static bool ValidId(string? id) => id is { Length: > 0 and <= 64 } && char.IsAsciiLetterOrDigit(id[0]) &&
        id.All(character => char.IsAsciiLetterOrDigit(character) || character == '-');
}
