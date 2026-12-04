using System.Collections.Immutable;
using RadimHub.Restore;
using RadimHub.XmlFeeds;

namespace RadimHub.Modules.XmlFeedExplorer;

/// <summary>One remapped source location: before and after, and whether the user chose the path for this source alone.</summary>
internal sealed record XmlPathChange(XmlIdentity Source, string Before, string After, bool Individual);

/// <summary>
/// The incoming payload with remapped source locations, each change for the preview and the conflicts of the new paths.
/// The remapped payload is the incoming side of the analysis, so items are compared after remapping.
/// </summary>
internal sealed record XmlPathProjection(XmlBackupPayload Incoming, ImmutableArray<XmlPathChange> Changes,
    ImmutableArray<RestoreConflict> Conflicts);

/// <summary>
/// Remaps the typed paths of the XML component (D3.5): the absolute Windows locations of file and folder sources. The
/// workspace holds no typed path. URLs of HTTP sources, archive entries, file masks, XML selectors and namespaces and
/// any other text stay as they are.
/// <list type="bullet">
/// <item>A confirmed individual path (<see cref="RestoreChoice.RemapItemPath"/> on the source's path conflict) takes
/// precedence; otherwise the <see cref="PathRemapper"/> rule with the longest matching prefix applies.</item>
/// <item>Both are lexical <see cref="WindowsAbsolutePath"/> values, so traversal, devices, alternate streams and
/// relative paths cannot pass. A path inside a protected local store of RadimHub, a path over the domain length limit and
/// a remapping that makes a feed read the same file through two sources are path conflicts of the source.</item>
/// <item>Nothing is opened or contacted: the availability of local, mapped or UNC locations is not checked. A remapped
/// source is a changed source, so it gets no local permission (network trust) and waits for local completion (D3.3).</item>
/// </list>
/// </summary>
internal static class XmlRestorePaths
{
    private const string Target = XmlIdentity.CatalogTarget;
    private const int LocationLimit = 8192;

    internal static XmlPathProjection Remap(XmlBackupPayload incoming, XmlBackupCatalog? local, PathRemapper paths,
        IReadOnlyCollection<WindowsAbsolutePath> protectedRoots, IEnumerable<RestoreResolution> resolutions)
    {
        ArgumentNullException.ThrowIfNull(incoming);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(protectedRoots);
        if (incoming.Catalog.Data is not { } catalog) return new(incoming, [], []);
        var chosen = new Dictionary<Guid, WindowsAbsolutePath>();
        foreach (var resolution in resolutions)
            if (resolution.Key is { TargetId: Target, Kind: RestoreConflictKind.Path, RelatedId: null } &&
                resolution is { Choice: RestoreChoice.RemapItemPath, Path: { } path } && !chosen.TryAdd(resolution.Key.ItemId, path))
                throw new InvalidDataException("XmlRestoreDuplicateResolution");

        var changes = ImmutableArray.CreateBuilder<XmlPathChange>();
        var conflicts = new Dictionary<ConflictKey, RestoreConflict>();
        var localFeeds = local?.Feeds.ToDictionary(feed => feed.Id) ?? [];
        var feeds = new XmlBackupFeed[catalog.Feeds.Length];
        for (int index = 0; index < feeds.Length; index++)
        {
            var feed = catalog.Feeds[index];
            var sources = new XmlBackupSource[feed.Sources.Length];
            var remapped = new HashSet<Guid>();
            for (int position = 0; position < sources.Length; position++)
            {
                var source = feed.Sources[position];
                sources[position] = source;
                if (source.Kind == SourceKind.Http || source.Location is not { } location) continue;
                var original = Typed(location);
                bool individual = chosen.TryGetValue(source.Id, out var path);
                var mapped = individual ? path! : paths.Remap(original);
                var item = new XmlIdentity(XmlItemKind.Source, source.Id);
                // A path the remapping leaves alone keeps its exact text.
                if (mapped != original)
                {
                    sources[position] = source with { Location = mapped.Value };
                    changes.Add(new(item, location, mapped.Value, individual));
                    remapped.Add(source.Id);
                }
                if (protectedRoots.Any(root => Inside(mapped, root)))
                    Conflict(conflicts, item, "Cesta zdroje vede do místního úložiště RadimHubu. Zadejte jinou cestu.");
                else if (mapped.Value.Length > LocationLimit)
                    Conflict(conflicts, item, "Přemapovaná cesta zdroje je příliš dlouhá.");
            }

            // A remapping must not make two sources of one feed read the same file. A merge keeps the local sources the
            // incoming feed omits, so they count too.
            var listed = sources.Select(source => source.Id).ToHashSet();
            IEnumerable<XmlBackupSource> others = localFeeds.TryGetValue(feed.Id, out var before)
                ? before.Sources.Where(source => !listed.Contains(source.Id)) : [];
            var seen = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
            foreach (var source in others.Concat(sources))
            {
                if (Acquisition(source) is not { } key) continue;
                if (seen.TryAdd(key, source.Id) || !remapped.Contains(source.Id) && !remapped.Contains(seen[key])) continue;
                var duplicate = remapped.Contains(source.Id) ? source.Id : seen[key];
                Conflict(conflicts, new(XmlItemKind.Source, duplicate), "Po přemapování by feed četl stejný soubor ze dvou zdrojů.");
            }
            feeds[index] = sources.SequenceEqual(feed.Sources) ? feed : feed with { Sources = sources };
        }
        var result = feeds.SequenceEqual(catalog.Feeds) ? incoming
            : incoming with { Catalog = new(XmlBackupState.present, catalog with { Feeds = feeds }) };
        return new(result, changes.ToImmutable(),
            [.. conflicts.Values.OrderBy(conflict => conflict.Key.ItemId)]);
    }

    // The backup validation accepts only typed absolute paths for file and folder sources.
    private static WindowsAbsolutePath Typed(string location)
    {
        try { return new(location); }
        catch (ArgumentException) { throw new InvalidDataException("XmlBackupInvalidConfiguration"); }
    }

    private static bool Inside(WindowsAbsolutePath path, WindowsAbsolutePath root)
    {
        string prefix = root.Value.TrimEnd('\\');
        return path.Value.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
            path.Value.StartsWith(prefix + "\\", StringComparison.OrdinalIgnoreCase);
    }

    // What one file or folder source reads; equal keys read the same file.
    private static string? Acquisition(XmlBackupSource source)
    {
        if (source.Kind == SourceKind.Http || source.Location is not { } location) return null;
        string path;
        try { path = new WindowsAbsolutePath(location).Value; }
        catch (ArgumentException) { return null; }
        return string.Join('\0', source.Kind, path, source.Archive, source.Entry ?? "", source.Kind == SourceKind.Folder ? source.Pattern : "");
    }

    private static void Conflict(Dictionary<ConflictKey, RestoreConflict> conflicts, XmlIdentity source, string description)
    {
        var key = new ConflictKey(Target, source.ConflictId, RestoreConflictKind.Path);
        conflicts.TryAdd(key, new(key, description));
    }
}
