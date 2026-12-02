using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.Backup;
using RadimHub.Restore;
using RadimHub.Storage;
using global::Rozcestnik;

namespace RadimHub.Modules.Rozcestnik;

/// <summary>View preferences of schema 4: mode and column counts of the three view modes.</summary>
public sealed record RozcestnikPortableView(string Mode, int TileColumns, int ListColumns, int CondensedColumns);

/// <summary>Group with its stable ID, icon and per-group view.</summary>
public sealed record RozcestnikPortableGroup(string Id, string Name, string Icon, RozcestnikPortableView View);

/// <summary>
/// Link with its stable ID. A target with credentials, a token or a signature is exported only redacted
/// (<see cref="TargetRedacted"/>) and is never transferred in plain form.
/// </summary>
public sealed record RozcestnikPortableLink(string Id, string Name, string Target, bool TargetRedacted, string GroupId,
    string Icon, string Color);

/// <summary>
/// Payload version 1, an explicit allowlist of schema 4: sort mode, default and "all" views, groups and links in
/// their stored order. Unclassified extension fields are not transferred and stay in the local document.
/// </summary>
public sealed record RozcestnikPortable(string SortMode, RozcestnikPortableView View, RozcestnikPortableView AllView,
    RozcestnikPortableGroup[] Groups, RozcestnikPortableLink[] Links);

/// <summary>Backup and restore of links.json without opening the module UI. Reading never creates or backs up files.</summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public static class RozcestnikTransfer
{
    public const string TargetId = "rozcestnik.links";
    public const int PayloadVersion = 1;
    /// <summary>Stable identity of the global view and sort preferences in preview and conflicts.</summary>
    public static readonly Guid Preferences = new("5b2e9c41-7a3d-4f60-8e15-2c9d0a6b7f01");
    internal const string RedactedValue = "__ODSTRANENO__";
    internal const int MaxGroups = 1000, MaxLinks = 10000, MaxName = 1024, MaxTarget = 32767, MaxId = 128;

    internal static readonly JsonSerializerOptions PayloadJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };

    public static BackupAdapter Backup(string? dataFile = null) => BackupAdapter.Create(BackupComponentIds.Rozcestnik,
        PayloadVersion, _ => ValueTask.FromResult(Read(dataFile)), Validate);

    public static IRestoreTarget Restore(string? dataFile = null) => new RozcestnikRestoreTarget(RozcestnikLocation.Of(dataFile));

    /// <summary>Read-only portable snapshot. A missing document is an empty Rozcestník, invalid data throws.</summary>
    public static RozcestnikPortable Read(string? dataFile = null) => ToPortable(ReadLocal(RozcestnikLocation.Of(dataFile).FilePath));

    /// <summary>Stable preview and conflict identity of a group ID (case-insensitive like schema 4).</summary>
    public static Guid GroupKey(string id) => Key("group", id);

    /// <summary>Stable preview and conflict identity of a link ID.</summary>
    public static Guid LinkKey(string id) => Key("link", id);

    internal static AppData? ReadLocal(string path)
    {
        LocalStoragePath.Require(path, ".write.lock");
        var snapshot = new DocumentFile(path).Read();
        return snapshot.Bytes is { } bytes ? ParseLocal(bytes) : null;
    }

    internal static AppData ParseLocal(byte[] bytes)
    {
        try { return LinkStore.ParseCurrent(bytes); }
        catch (InvalidDataException error)
        {
            throw new InvalidDataException("Místní data Rozcestníku nelze bezpečně přečíst. Zůstávají beze změny.", error);
        }
    }

    internal static RozcestnikPortable ToPortable(AppData? data)
    {
        if (data is null) return new(Name(LinkSortMode.NameAscending), View(new ViewPreferences()), View(new ViewPreferences()), [], []);
        RequireUniqueLinkIds(data.Links.Select(link => link.Id));
        var portable = new RozcestnikPortable(Name(data.Settings.SortMode), View(data.Settings),
            View(data.Settings.GetGroupView(LinkGroups.AllId)),
            data.Groups.Select(group => new RozcestnikPortableGroup(group.Id, group.Name, Name(group.Icon),
                View(data.Settings.GetGroupView(group.Id)))).ToArray(),
            data.Links.Select(link =>
            {
                string target = Redact(link.Path, out bool redacted);
                return new RozcestnikPortableLink(link.Id, link.Name, target, redacted, link.GroupId, Name(link.IconType), link.ColorId);
            }).ToArray());
        Decode(portable);
        return portable;
    }

    /// <summary>Strict validation of a payload. Every reference and enum must be known.</summary>
    public static void Validate(RozcestnikPortable portable) => Decode(portable);

    internal static Model Decode(RozcestnikPortable portable)
    {
        try
        {
            if (portable.Groups is null || portable.Links is null || portable.Groups.Length > MaxGroups ||
                portable.Links.Length > MaxLinks || portable.Groups.Any(group => group is null) ||
                portable.Links.Any(link => link is null))
                throw new InvalidDataException("Záloha Rozcestníku má neplatný seznam skupin nebo položek.");
            if (portable.Groups.Length == 0 && portable.Links.Length > 0)
                throw new InvalidDataException("Položky zálohy Rozcestníku nemají skupinu.");
            var groupIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var groupNames = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
            var groups = portable.Groups.Select(group =>
            {
                string id = Id(group.Id), name = Text(group.Name, MaxName);
                if (id.Equals(LinkGroups.AllId, StringComparison.OrdinalIgnoreCase) || !groupIds.Add(id) || !groupNames.Add(name))
                    throw new InvalidDataException("Záloha Rozcestníku obsahuje duplicitní nebo rezervovanou skupinu.");
                return new GroupData(id, name, Parse<GroupIconType>(group.Icon), View(group.View));
            }).ToArray();
            RequireUniqueLinkIds(portable.Links.Select(link => link.Id));
            var links = portable.Links.Select(link =>
            {
                string group = Id(link.GroupId);
                if (!groupIds.Contains(group)) throw new InvalidDataException("Položka zálohy Rozcestníku odkazuje na neznámou skupinu.");
                if (link.Color is null || !ItemColorPalette.IsValidId(link.Color))
                    throw new InvalidDataException("Záloha Rozcestníku obsahuje neznámou barvu.");
                return new LinkData(Id(link.Id), Text(link.Name, MaxName), Text(link.Target, MaxTarget),
                    groups.First(item => item.Id.Equals(group, StringComparison.OrdinalIgnoreCase)).Id,
                    Parse<ItemIconType>(link.Icon), ItemColorPalette.Get(link.Color).Id, link.TargetRedacted);
            }).ToArray();
            return new(new(Parse<LinkSortMode>(portable.SortMode), View(portable.View), View(portable.AllView)), groups, links);
        }
        catch (ArgumentException error)
        {
            throw new InvalidDataException("Záloha Rozcestníku obsahuje neplatnou hodnotu.", error);
        }
    }

    /// <summary>
    /// Removes credentials and values of sensitive query or fragment parameters from absolute URIs with an authority.
    /// File system paths, commands and ordinary URLs are returned unchanged.
    /// </summary>
    internal static string Redact(string target, out bool redacted)
    {
        redacted = false;
        if (!Uri.TryCreate(target.Trim(), UriKind.Absolute, out Uri? uri) || uri.IsFile || uri.IsUnc ||
            string.IsNullOrEmpty(uri.Authority) || uri.Scheme == Uri.UriSchemeMailto)
            return target;
        bool secretQuery = Secret(uri.Query.TrimStart('?')), secretFragment = Secret(uri.Fragment.TrimStart('#'));
        if (uri.UserInfo.Length == 0 && !secretQuery && !secretFragment) return target;
        redacted = true;
        string result = uri.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped);
        if (uri.Query.Length > 1) result += "?" + Scrub(uri.Query.TrimStart('?'));
        if (uri.Fragment.Length > 1) result += "#" + Scrub(uri.Fragment.TrimStart('#'));
        return result;
    }

    private static readonly string[] SecretNames = ["key", "sig", "pwd", "pass", "auth", "code", "sid", "session", "jwt", "bearer", "otp"];
    private static readonly string[] SecretParts = ["token", "secret", "passw", "signature", "apikey", "credential", "sessionid", "authorization", "privatekey"];

    private static bool SecretName(string name)
    {
        string normalized = new(Uri.UnescapeDataString(name).Where(char.IsAsciiLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        return SecretNames.Contains(normalized) || SecretParts.Any(part => normalized.Contains(part, StringComparison.Ordinal));
    }

    private static bool Secret(string parameters) => parameters.Length > 0 &&
        parameters.Split('&').Any(part => part.Contains('=') && SecretName(part[..part.IndexOf('=')]));

    private static string Scrub(string parameters) => string.Join('&', parameters.Split('&').Select(part =>
        part.Contains('=') && SecretName(part[..part.IndexOf('=')]) ? part[..(part.IndexOf('=') + 1)] + RedactedValue : part));

    /// <summary>Typed remapping of absolute Windows targets only. URLs, commands and relative targets stay unchanged.</summary>
    internal static string Remap(string target, PathRemapper paths)
    {
        if (paths.Rules.Count == 0) return target;
        WindowsAbsolutePath typed;
        try { typed = new(target.Trim()); }
        catch (ArgumentException) { return target; }
        var mapped = paths.Remap(typed);
        return mapped == typed ? target : mapped.Value;
    }

    internal static string Name<T>(T value) where T : struct, Enum => JsonNamingPolicy.CamelCase.ConvertName(value.ToString());

    private static T Parse<T>(string? text) where T : struct, Enum =>
        Enum.GetValues<T>().Cast<T?>().FirstOrDefault(value => Name(value!.Value) == text) ??
            throw new InvalidDataException("Záloha Rozcestníku obsahuje neznámou hodnotu výčtu.");

    internal static RozcestnikPortableView View(ViewPreferences view) => new(Name(view.ViewMode), view.TileColumnCount,
        view.ListColumnCount, view.CondensedColumnCount);

    private static ViewData View(RozcestnikPortableView? view)
    {
        if (view is null) throw new InvalidDataException("Záloha Rozcestníku nemá nastavení zobrazení.");
        int[] columns = [view.TileColumns, view.ListColumns, view.CondensedColumns];
        if (columns.Any(count => count is < ViewPreferences.MinimumColumnCount or > ViewPreferences.MaximumColumnCount))
            throw new InvalidDataException("Záloha Rozcestníku má počet sloupců mimo povolený rozsah.");
        return new(Parse<ItemViewMode>(view.Mode), view.TileColumns, view.ListColumns, view.CondensedColumns);
    }

    private static string Id(string? id)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Trim() != id || id.Length > MaxId || id.Any(char.IsControl))
            throw new InvalidDataException("Záloha Rozcestníku obsahuje neplatné ID.");
        return id;
    }

    private static string Text(string? text, int limit)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Trim() != text || text.Length > limit || text.Any(char.IsControl))
            throw new InvalidDataException("Záloha Rozcestníku obsahuje prázdný, příliš dlouhý nebo neplatný text.");
        return text;
    }

    private static void RequireUniqueLinkIds(IEnumerable<string?> ids)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string? id in ids)
            if (string.IsNullOrWhiteSpace(id) || !seen.Add(id))
                throw new InvalidDataException("Data Rozcestníku obsahují prázdné nebo duplicitní ID položky. Přenos podle ID by nebyl jednoznačný.");
    }

    private static Guid Key(string kind, string id) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes("rozcestnik." + kind + ":" + id.ToUpperInvariant())).AsSpan(0, 16));

    internal sealed record ViewData(ItemViewMode Mode, int Tile, int List, int Condensed)
    {
        public static ViewData Of(ViewPreferences view) => new(view.ViewMode, view.TileColumnCount, view.ListColumnCount, view.CondensedColumnCount);
        public void To(ViewPreferences view)
        {
            view.ViewMode = Mode; view.TileColumnCount = Tile; view.ListColumnCount = List; view.CondensedColumnCount = Condensed;
        }
        public override string ToString() => Name(Mode) + $" {Tile}/{List}/{Condensed}";
    }

    internal sealed record SettingsData(LinkSortMode Sort, ViewData View, ViewData All);
    internal sealed record GroupData(string Id, string Name, GroupIconType Icon, ViewData View);
    internal sealed record LinkData(string Id, string Name, string Target, string GroupId, ItemIconType Icon, string Color, bool Redacted);
    internal sealed record Model(SettingsData Settings, GroupData[] Groups, LinkData[] Links)
    {
        public static Model Of(AppData? data) => data is null
            ? new(new(LinkSortMode.NameAscending, ViewData.Of(new ViewPreferences()), ViewData.Of(new ViewPreferences())), [], [])
            : new(new(data.Settings.SortMode, ViewData.Of(data.Settings), ViewData.Of(data.Settings.GetGroupView(LinkGroups.AllId))),
                data.Groups.Select(group => new GroupData(group.Id, group.Name, group.Icon, ViewData.Of(data.Settings.GetGroupView(group.Id)))).ToArray(),
                data.Links.Select(link => new LinkData(link.Id, link.Name, link.Path, link.GroupId, link.IconType, link.ColorId, false)).ToArray());
    }
}

/// <summary>Result of a Rozcestník restore plan: a normalized schema 4 candidate and its preview.</summary>
internal sealed record RozcestnikRestorePlan(AppData Candidate, IReadOnlyList<RestoreChange> Changes, IReadOnlyList<RestoreConflict> Conflicts);

/// <summary>
/// Replace adopts groups, links, order and views of the backup and keeps local extension fields of entries with the
/// same ID. It blocks when it would remove an entry carrying unclassified extension fields. Merge removes nothing,
/// keeps the local order and extension fields and appends new entries in their backup order. Identity, name and
/// target collisions are explicit conflicts; a copy or a merge into an existing group remaps the imported references.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal static class RozcestnikRestorePlanner
{
    private static readonly StringComparer Ids = StringComparer.OrdinalIgnoreCase;
    private static readonly StringComparer Names = StringComparer.CurrentCultureIgnoreCase;

    public static RozcestnikRestorePlan Plan(string targetId, AppData? local, RozcestnikPortable portable, RestoreMode mode,
        IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths)
    {
        var incoming = RozcestnikTransfer.Decode(portable);
        var before = RozcestnikTransfer.Model.Of(local);
        var localLinks = before.Links.ToDictionary(link => link.Id, Ids);
        // A redacted target matching the redaction of the local target with the same ID is the local target itself.
        var links = incoming.Links.Select(link =>
        {
            if (link.Redacted)
                return localLinks.TryGetValue(link.Id, out var own) &&
                    RozcestnikTransfer.Redact(own.Target, out _) == link.Target ? link with { Target = own.Target, Redacted = false } : link;
            return link with { Target = RozcestnikTransfer.Remap(link.Target, paths) };
        }).ToArray();
        incoming = incoming with { Links = links };
        var conflicts = new List<RestoreConflict>();
        AppData candidate = mode == RestoreMode.Replace
            ? Replace(targetId, local, incoming, conflicts)
            : Merge(targetId, local, before, incoming, resolutions.ToDictionary(resolution => resolution.Key), conflicts);
        candidate.Normalize();
        var after = RozcestnikTransfer.Model.Of(candidate);
        var placeholders = incoming.Links.Where(link => link.Redacted).Select(link => link.Target).ToHashSet(StringComparer.Ordinal);
        return new(candidate, Changes(before, after, local is not null, placeholders), conflicts.ToArray());
    }

    private static AppData Replace(string targetId, AppData? local, RozcestnikTransfer.Model incoming, List<RestoreConflict> conflicts)
    {
        var data = new AppData { AdditionalData = Copy(local?.AdditionalData) };
        var settings = new AppPreferences { AdditionalData = Copy(local?.Settings.AdditionalData), SortMode = incoming.Settings.Sort };
        incoming.Settings.View.To(settings);
        var all = new ViewPreferences { AdditionalData = Copy(LocalView(local, LinkGroups.AllId)?.AdditionalData) };
        incoming.Settings.All.To(all);
        settings.GroupViews[LinkGroups.AllId] = all;
        foreach (var group in incoming.Groups)
        {
            var own = local?.Groups.FirstOrDefault(item => Ids.Equals(item.Id, group.Id));
            data.Groups.Add(new LinkGroup { Id = group.Id, Name = group.Name, Icon = group.Icon, AdditionalData = Copy(own?.AdditionalData) });
            var view = new ViewPreferences { AdditionalData = Copy(LocalView(local, group.Id)?.AdditionalData) };
            group.View.To(view);
            settings.GroupViews[group.Id] = view;
        }
        foreach (var link in incoming.Links)
        {
            var own = local?.Links.FirstOrDefault(item => Ids.Equals(item.Id, link.Id));
            data.Links.Add(new LinkItem
            {
                Id = link.Id, Name = link.Name, Path = link.Target, GroupId = link.GroupId, IconType = link.Icon,
                ColorId = link.Color, AdditionalData = Copy(own?.AdditionalData)
            });
        }
        data.Settings = settings;
        if (local is null) return data;

        // Unclassified extension fields of removed entries cannot be preserved: block instead of dropping them.
        var groups = incoming.Groups.Select(group => group.Id).ToHashSet(Ids);
        var links = incoming.Links.Select(link => link.Id).ToHashSet(Ids);
        foreach (var group in local.Groups.Where(group => !groups.Contains(group.Id)))
            if (Has(group.AdditionalData) || Has(LocalView(local, group.Id)?.AdditionalData))
                conflicts.Add(new(new(targetId, RozcestnikTransfer.GroupKey(group.Id), RestoreConflictKind.Identity),
                    $"Nahrazení by odstranilo skupinu „{group.Name}“ s nerozpoznanými rozšiřujícími daty. Použijte sloučení."));
        foreach (var link in local.Links.Where(link => !links.Contains(link.Id)))
            if (Has(link.AdditionalData))
                conflicts.Add(new(new(targetId, RozcestnikTransfer.LinkKey(link.Id), RestoreConflictKind.Identity),
                    $"Nahrazení by odstranilo položku „{link.Name}“ s nerozpoznanými rozšiřujícími daty. Použijte sloučení."));
        return data;
    }

    private static AppData Merge(string targetId, AppData? local, RozcestnikTransfer.Model before, RozcestnikTransfer.Model incoming,
        Dictionary<ConflictKey, RestoreResolution> decisions, List<RestoreConflict> conflicts)
    {
        // A detached copy keeps every local value including unclassified extension fields.
        AppData data = local is null ? new AppData() : LinkStore.ParseCurrent(LinkStore.Serialize(local));
        var usedIds = new HashSet<string>(before.Groups.Select(group => group.Id).Concat(incoming.Groups.Select(group => group.Id))
            .Concat(before.Links.Select(link => link.Id)).Concat(incoming.Links.Select(link => link.Id)), Ids);

        if (local is null || before.Settings != incoming.Settings)
        {
            var key = new ConflictKey(targetId, RozcestnikTransfer.Preferences, RestoreConflictKind.Identity);
            var choice = local is null ? RestoreChoice.UseIncoming : decisions.GetValueOrDefault(key)?.Choice;
            if (choice == RestoreChoice.UseIncoming)
            {
                data.Settings.SortMode = incoming.Settings.Sort;
                incoming.Settings.View.To(data.Settings);
                incoming.Settings.All.To(data.Settings.GetGroupView(LinkGroups.AllId));
            }
            else if (choice != RestoreChoice.KeepLocal) conflicts.Add(new(key, "Řazení nebo výchozí zobrazení se liší od místního nastavení."));
        }

        var groupMap = new Dictionary<string, string>(Ids);
        foreach (var source in incoming.Groups)
        {
            var group = source;
            Guid item = RozcestnikTransfer.GroupKey(source.Id);
            LinkGroup? existing = data.Groups.FirstOrDefault(other => Ids.Equals(other.Id, source.Id));
            if (existing is not null)
            {
                var own = new RozcestnikTransfer.GroupData(existing.Id, existing.Name, existing.Icon,
                    RozcestnikTransfer.ViewData.Of(data.Settings.GetGroupView(existing.Id)));
                if (own with { Id = source.Id } == source) { groupMap[source.Id] = existing.Id; continue; }
                var key = new ConflictKey(targetId, item, RestoreConflictKind.Identity);
                var resolution = decisions.GetValueOrDefault(key);
                if (resolution?.Choice == RestoreChoice.KeepLocal) { groupMap[source.Id] = existing.Id; continue; }
                if (resolution is { Choice: RestoreChoice.CopyIncoming, Id: Guid copy } && copy != Guid.Empty && usedIds.Add(copy.ToString("N")))
                {
                    group = source with { Id = copy.ToString("N"), Name = resolution.Name ?? source.Name };
                    existing = null;
                }
                else if (resolution?.Choice == RestoreChoice.UseIncoming) group = source with { Id = existing.Id };
                else { conflicts.Add(new(key, "Skupina se stejným ID má v záloze jiný název, ikonu nebo zobrazení.")); continue; }
            }

            LinkGroup? collision = data.Groups.FirstOrDefault(other => !Ids.Equals(other.Id, group.Id) && Names.Equals(other.Name.Trim(), group.Name.Trim()));
            if (collision is not null)
            {
                var key = new ConflictKey(targetId, item, RestoreConflictKind.Name, RozcestnikTransfer.GroupKey(collision.Id));
                var resolution = decisions.GetValueOrDefault(key);
                if (resolution?.Choice == RestoreChoice.KeepLocal)
                {
                    // A new group merges into the local group of the same name and its imported links follow it.
                    // An update of an existing group is not applied.
                    groupMap[source.Id] = existing?.Id ?? collision.Id;
                    continue;
                }
                if (resolution is { Choice: RestoreChoice.RenameIncoming, Name: { } name } && ValidName(name) &&
                    data.Groups.All(other => Ids.Equals(other.Id, group.Id) || !Names.Equals(other.Name.Trim(), name.Trim())))
                    group = group with { Name = name.Trim() };
                else { conflicts.Add(new(key, $"Název skupiny „{group.Name}“ již používá jiná skupina.")); continue; }
            }

            if (existing is not null) { existing.Name = group.Name; existing.Icon = group.Icon; }
            else data.Groups.Add(new LinkGroup { Id = group.Id, Name = group.Name, Icon = group.Icon });
            group.View.To(data.Settings.GetGroupView(group.Id));
            groupMap[source.Id] = group.Id;
        }

        foreach (var source in incoming.Links)
        {
            // Links of a group with an open conflict wait for its resolution.
            if (!groupMap.TryGetValue(source.GroupId, out string? groupId)) continue;
            var link = source with { GroupId = groupId };
            Guid item = RozcestnikTransfer.LinkKey(source.Id);
            LinkItem? existing = data.Links.FirstOrDefault(other => Ids.Equals(other.Id, source.Id));
            if (existing is not null)
            {
                var own = new RozcestnikTransfer.LinkData(existing.Id, existing.Name, existing.Path, existing.GroupId,
                    existing.IconType, existing.ColorId, false);
                if (Same(own, link)) continue;
                var key = new ConflictKey(targetId, item, RestoreConflictKind.Identity);
                var resolution = decisions.GetValueOrDefault(key);
                if (resolution?.Choice == RestoreChoice.KeepLocal) continue;
                if (resolution is { Choice: RestoreChoice.CopyIncoming, Id: Guid copy } && copy != Guid.Empty && usedIds.Add(copy.ToString("N")))
                {
                    link = link with { Id = copy.ToString("N"), Name = resolution.Name ?? link.Name };
                    existing = null;
                }
                else if (resolution?.Choice == RestoreChoice.UseIncoming) link = link with { Id = existing.Id };
                else { conflicts.Add(new(key, $"Položka „{existing.Name}“ se stejným ID má v záloze jiná data.")); continue; }
            }

            LinkItem? sameTarget = data.Links.FirstOrDefault(other => !Ids.Equals(other.Id, link.Id) && SameTarget(other.Path, link.Target));
            if (sameTarget is not null)
            {
                var key = new ConflictKey(targetId, item, RestoreConflictKind.Path, RozcestnikTransfer.LinkKey(sameTarget.Id));
                var resolution = decisions.GetValueOrDefault(key);
                if (resolution?.Choice == RestoreChoice.KeepLocal) continue;
                if (resolution is { Choice: RestoreChoice.RemapItemPath, Path: { } path } &&
                    data.Links.All(other => Ids.Equals(other.Id, link.Id) || !SameTarget(other.Path, path.Value)))
                    link = link with { Target = path.Value, Redacted = false };
                else if (resolution?.Choice != RestoreChoice.UseIncoming)
                {
                    conflicts.Add(new(key, $"Cíl položky „{link.Name}“ již používá položka „{sameTarget.Name}“."));
                    continue;
                }
            }

            LinkItem? sameName = data.Links.FirstOrDefault(other => !Ids.Equals(other.Id, link.Id) &&
                Ids.Equals(other.GroupId, link.GroupId) && Names.Equals(other.Name.Trim(), link.Name.Trim()));
            if (sameName is not null)
            {
                var key = new ConflictKey(targetId, item, RestoreConflictKind.Name, RozcestnikTransfer.LinkKey(sameName.Id));
                var resolution = decisions.GetValueOrDefault(key);
                if (resolution?.Choice == RestoreChoice.KeepLocal) continue;
                if (resolution is { Choice: RestoreChoice.RenameIncoming, Name: { } name } && ValidName(name) &&
                    data.Links.All(other => Ids.Equals(other.Id, link.Id) || !Ids.Equals(other.GroupId, link.GroupId) ||
                        !Names.Equals(other.Name.Trim(), name.Trim())))
                    link = link with { Name = name.Trim() };
                else if (resolution?.Choice != RestoreChoice.UseIncoming)
                {
                    conflicts.Add(new(key, $"Ve skupině již existuje položka s názvem „{link.Name}“."));
                    continue;
                }
            }

            if (existing is not null)
            {
                existing.Name = link.Name; existing.Path = link.Target; existing.GroupId = link.GroupId;
                existing.IconType = link.Icon; existing.ColorId = link.Color;
            }
            else data.Links.Add(new LinkItem
            {
                Id = link.Id, Name = link.Name, Path = link.Target, GroupId = link.GroupId, IconType = link.Icon, ColorId = link.Color
            });
        }
        return data;
    }

    private static IReadOnlyList<RestoreChange> Changes(RozcestnikTransfer.Model before, RozcestnikTransfer.Model after, bool localExists,
        HashSet<string> placeholders)
    {
        var changes = new List<RestoreChange>
        {
            Change(RozcestnikTransfer.Preferences, localExists ? Describe(before.Settings) : null, Describe(after.Settings))
        };
        foreach (string id in before.Groups.Select(group => group.Id).Union(after.Groups.Select(group => group.Id), Ids))
        {
            var old = before.Groups.FirstOrDefault(group => Ids.Equals(group.Id, id));
            var next = after.Groups.FirstOrDefault(group => Ids.Equals(group.Id, id));
            changes.Add(Change(RozcestnikTransfer.GroupKey(id), old is null ? null : Describe(old), next is null ? null : Describe(next)));
        }
        foreach (string id in before.Links.Select(link => link.Id).Union(after.Links.Select(link => link.Id), Ids))
        {
            var old = before.Links.FirstOrDefault(link => Ids.Equals(link.Id, id));
            var next = after.Links.FirstOrDefault(link => Ids.Equals(link.Id, id));
            string? text = next is null ? null : Describe(next, after) +
                (placeholders.Contains(next.Target) ? " · cíl bez citlivých údajů, doplňte ho ručně" : "");
            changes.Add(Change(RozcestnikTransfer.LinkKey(id), old is null ? null : Describe(old, before), text));
        }
        return changes;
    }

    private static RestoreChange Change(Guid id, string? before, string? after) => new(id,
        before is null ? RestoreChangeKind.Added : after is null ? RestoreChangeKind.Removed :
        before == after ? RestoreChangeKind.Preserved : RestoreChangeKind.Changed, before, after);

    private static string Describe(RozcestnikTransfer.SettingsData settings) =>
        $"Zobrazení · řazení {RozcestnikTransfer.Name(settings.Sort)} · výchozí {settings.View} · Vše {settings.All}";

    private static string Describe(RozcestnikTransfer.GroupData group) =>
        $"Skupina {group.Name} · {RozcestnikTransfer.Name(group.Icon)} · {group.View}";

    // Preview text never shows credentials or tokens, not even of local targets.
    private static string Describe(RozcestnikTransfer.LinkData link, RozcestnikTransfer.Model model) =>
        $"{link.Name} · {RozcestnikTransfer.Redact(link.Target, out _)} · " +
        (model.Groups.FirstOrDefault(group => Ids.Equals(group.Id, link.GroupId))?.Name ?? link.GroupId) +
        $" · {RozcestnikTransfer.Name(link.Icon)} · {link.Color}";

    private static bool Same(RozcestnikTransfer.LinkData a, RozcestnikTransfer.LinkData b) =>
        a.Name == b.Name && a.Target == b.Target && Ids.Equals(a.GroupId, b.GroupId) && a.Icon == b.Icon && a.Color == b.Color;

    private static bool SameTarget(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
    private static bool ValidName(string name) => !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= RozcestnikTransfer.MaxName &&
        !name.Any(char.IsControl);
    private static bool Has(Dictionary<string, JsonElement>? data) => data is { Count: > 0 };
    private static Dictionary<string, JsonElement>? Copy(Dictionary<string, JsonElement>? data) => data is null ? null : new(data);
    private static ViewPreferences? LocalView(AppData? local, string id) =>
        local?.Settings.GroupViews.TryGetValue(id, out var view) == true ? view : null;
}

/// <summary>
/// links.json restore participant. Mutating calls hold the Rozcestník instance lease (<see cref="RozcestnikLease"/>):
/// an open module of this process must be frozen, a separate holder of the mutex is refused without waiting.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal sealed class RozcestnikRestoreTarget(RozcestnikLocation location) : IRestoreTarget
{
    private readonly Document _document = new(location.FilePath);

    public string ComponentId => _document.ComponentId;
    public string TargetId => _document.TargetId;
    public string StorageIdentity => _document.StorageIdentity;

    public TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths) =>
        _document.Plan(input, mode, resolutions, paths);

    public RestoreRevision ReadRevision() => _document.ReadRevision();
    public RestoreRevision ExpectedRevision(ReadOnlyMemory<byte> candidate, Guid operationId) => _document.ExpectedRevision(candidate, operationId);

    public long Preflight(ReadOnlyMemory<byte> candidate)
    {
        using var lease = RozcestnikLease.Acquire(location.MutexName);
        return _document.Preflight(candidate);
    }

    public void CreateRecoveryCopy(string path) => _document.CreateRecoveryCopy(path);
    public void VerifyRecoveryCopy(string path, RestoreRevision original) => _document.VerifyRecoveryCopy(path, original);

    public void Apply(ReadOnlyMemory<byte> candidate, RestoreRevision original, Guid operationId)
    {
        using var lease = RozcestnikLease.Acquire(location.MutexName);
        _document.Apply(candidate, original, operationId);
    }

    public void RestoreOriginal(string? copy, RestoreRevision expected, RestoreRevision original)
    {
        using var lease = RozcestnikLease.Acquire(location.MutexName);
        _document.RestoreOriginal(copy, expected, original);
    }

    private sealed class Document(string path) : DocumentRestoreTarget(BackupComponentIds.Rozcestnik, RozcestnikTransfer.TargetId, path)
    {
        public override TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions,
            PathRemapper paths)
        {
            var (revision, bytes) = ReadCurrent();
            AppData? local = bytes is null ? null : RozcestnikTransfer.ParseLocal(bytes);
            var portable = input.Payload.Deserialize<RozcestnikPortable>(RozcestnikTransfer.PayloadJson)
                ?? throw new InvalidDataException("Záloha Rozcestníku neobsahuje data.");
            var plan = RozcestnikRestorePlanner.Plan(TargetId, local, portable, mode, resolutions, paths);
            return new(revision, LinkStore.Serialize(plan.Candidate), plan.Changes, plan.Conflicts);
        }

        protected override void ValidateCandidate(ReadOnlySpan<byte> candidate) => LinkStore.ParseCurrent(candidate);
    }
}
