using System.Collections.Immutable;

namespace RadimHub.ImageProcessing;

public sealed record ImageBatchRootLabel(string ImportRoot, string OutputLabel);

/// <summary>Immutable namespace of a planned batch. Contains data, never handles.
/// Reuse for retry; labels and physical root identities cannot be edited by a host.</summary>
public sealed class ImageBatchRootMap
{
    internal sealed record Binding(string Path, StorageIdentity Identity, string Label);
    internal ImmutableArray<Binding> Bindings { get; }
    private readonly ImmutableDictionary<string, Binding> _paths;
    public ImmutableArray<ImageBatchRootLabel> Roots { get; }
    internal ImageBatchRootMap(IEnumerable<Binding> bindings)
    {
        Bindings = bindings.ToImmutableArray();
        _paths = Bindings.ToImmutableDictionary(b => b.Path, StringComparer.OrdinalIgnoreCase);
        Roots = Bindings.Select(b => new ImageBatchRootLabel(b.Path, b.Label)).ToImmutableArray();
    }
    internal Binding? Find(string path) => _paths.GetValueOrDefault(path);
}

internal sealed class BatchRootLabels(ImageBatchRootMap? original)
{
    private readonly Dictionary<StorageIdentity, string> _identities = [];
    private readonly Dictionary<string, ImageBatchRootMap.Binding> _paths = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _labels = new(StringComparer.OrdinalIgnoreCase);
    internal string Label(string root, StorageIdentity identity)
    {
        root = Path.TrimEndingDirectorySeparator(root);
        if (original is not null)
        {
            var binding = original.Find(root);
            Validation.Require(binding is not null, ImageErrorCode.InvalidOptions, "Kořen není součástí původní mapy dávky; spusťte novou úplnou dávku.");
            Validation.Require(binding!.Identity == identity, ImageErrorCode.SourceDestinationConflict,
                "Importní kořen má jinou identitu než v původní dávce; retry nebylo spuštěno.");
            return binding.Label;
        }
        if (_paths.TryGetValue(root, out var previous))
        {
            Validation.Require(previous.Identity == identity, ImageErrorCode.SourceDestinationConflict, "Stejně porovnávané kořeny označují různé adresáře.");
            return previous.Label;
        }
        if (!_identities.TryGetValue(identity, out string? label))
        {
            string stem = Path.GetFileName(root.TrimEnd('\\'));
            if (string.IsNullOrEmpty(stem) || stem.Contains(':')) stem = "Root";
            label = stem;
            for (int i = 2; !_labels.Add(label); i++) label = stem + " (" + i + ")";
            _identities.Add(identity, label);
        }
        _paths.Add(root, new(root, identity, label));
        return label;
    }
    internal ImageBatchRootMap Snapshot() => original ?? new(_paths.Values);
}
