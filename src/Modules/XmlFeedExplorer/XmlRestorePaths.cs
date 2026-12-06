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
                if (Protection(mapped, source, protectedRoots) is { } reason) Conflict(conflicts, item, reason);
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

    /// <summary>
    /// Path conflicts of the result catalog (D3.6): every file or folder source that the result adds or changes against
    /// the local catalog, whatever the decision that put it there, must stay outside the protected stores, and no feed of
    /// the result may read one file through two sources where one of them is added or changed. Local sources the result
    /// keeps unchanged are the user's existing configuration and are not judged again. Lexical and read-only, like
    /// <see cref="Remap"/>; the conflict keys are the same, so both checks name one conflict once.
    /// </summary>
    internal static ImmutableArray<RestoreConflict> Check(XmlBackupCatalog? result, XmlBackupCatalog? local,
        IReadOnlyCollection<WindowsAbsolutePath> protectedRoots)
    {
        ArgumentNullException.ThrowIfNull(protectedRoots);
        if (result is null) return [];
        var before = (local?.Feeds ?? []).SelectMany(feed => feed.Sources).ToDictionary(source => source.Id, XmlRestoreGraph.Canonical);
        bool Changed(XmlBackupSource source) =>
            !before.TryGetValue(source.Id, out var canonical) || canonical != XmlRestoreGraph.Canonical(source);
        var conflicts = new Dictionary<ConflictKey, RestoreConflict>();
        foreach (var feed in result.Feeds)
        {
            var changed = feed.Sources.Where(Changed).Select(source => source.Id).ToHashSet();
            foreach (var source in feed.Sources.Where(source => changed.Contains(source.Id)))
                if (source.Kind != SourceKind.Http && source.Location is { } location &&
                    Protection(Typed(location), source, protectedRoots) is { } reason)
                    Conflict(conflicts, new(XmlItemKind.Source, source.Id), reason);
            var seen = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
            foreach (var source in feed.Sources)
            {
                if (Acquisition(source) is not { } key || seen.TryAdd(key, source.Id)) continue;
                var duplicate = changed.Contains(source.Id) ? source.Id : changed.Contains(seen[key]) ? seen[key] : (Guid?)null;
                if (duplicate is Guid id)
                    Conflict(conflicts, new(XmlItemKind.Source, id), "Výsledný feed by četl stejný soubor ze dvou zdrojů.");
            }
        }
        return [.. conflicts.Values.OrderBy(conflict => conflict.Key.ItemId)];
    }

    /// <summary>
    /// Why a file or folder source may not read <paramref name="path"/>, or null. Lexical only: nothing is resolved or opened.
    /// <list type="bullet">
    /// <item>The path is a protected store or lies inside one.</item>
    /// <item>A UNC path to this computer (loopback or the computer name) names a local disk: an administrative drive share
    /// (<c>C$</c>) is checked as that local path, any other share cannot be resolved lexically and is refused.</item>
    /// <item>A folder source reads the files directly in its folder that match its mask, never subfolders
    /// (<c>Sources.cs</c>, <see cref="SearchOption.TopDirectoryOnly"/>). A folder therefore reaches a protected store only
    /// when the store is a direct entry of it whose name the mask matches; a mask with <c>~</c> may match a short 8.3
    /// name and is treated as matching. Deeper ancestors cannot reach the store.</item>
    /// </list>
    /// The real identity of the target, junctions and mapped drives are checked again when the source is approved locally
    /// and used (D4/D5).
    /// </summary>
    internal static string? Protection(WindowsAbsolutePath path, XmlBackupSource source,
        IReadOnlyCollection<WindowsAbsolutePath> protectedRoots)
    {
        if (Loopback(path) is { } share)
        {
            if (share.Local is not { } local) return "Cesta zdroje vede přes sdílenou složku tohoto počítače. Zadejte místní cestu.";
            path = local;
        }
        if (protectedRoots.Any(root => Inside(path, root)))
            return "Cesta zdroje vede do místního úložiště RadimNexusu. Zadejte jinou cestu.";
        if (source.Kind == SourceKind.Folder && protectedRoots.Any(root => Scans(path, source.Pattern, root)))
            return "Maska složky zdroje by mohla zahrnout místní úložiště RadimNexusu. Zadejte jinou cestu.";
        return null;
    }

    // Host names that name this computer without a lookup.
    internal static bool LocalHost(string host) =>
        host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
        host.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) ||
        host.Equals("0--1.ipv6-literal.net", StringComparison.OrdinalIgnoreCase) ||
        (System.Net.IPAddress.TryParse(host, out var address) && System.Net.IPAddress.IsLoopback(address));

    // A UNC path to this computer: the local path of an administrative drive share, or null for any other share.
    private static (WindowsAbsolutePath? Local, bool Loopback)? Loopback(WindowsAbsolutePath path)
    {
        if (!path.Value.StartsWith(@"\\", StringComparison.Ordinal)) return null;
        string[] parts = path.Value[2..].Split(Separator);
        if (!LocalHost(parts[0])) return null;
        if (parts[1] is [var drive, '$'] && char.IsAsciiLetter(drive))
            return (new WindowsAbsolutePath(drive + @":\" + string.Join(Separator, parts[2..])), true);
        return (null, true);
    }

    private const char Separator = '\\';

    private static bool Scans(WindowsAbsolutePath folder, string pattern, WindowsAbsolutePath root)
    {
        string entry = root.Value.TrimEnd(Separator);
        int separator = entry.LastIndexOf(Separator);
        if (separator < 0 || !folder.Value.TrimEnd(Separator).Equals(entry[..separator].TrimEnd(Separator), StringComparison.OrdinalIgnoreCase))
            return false;
        string name = entry[(separator + 1)..];
        return name.Length > 0 && (pattern.Contains('~') ||
            System.IO.Enumeration.FileSystemName.MatchesWin32Expression(pattern, name, ignoreCase: true));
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
