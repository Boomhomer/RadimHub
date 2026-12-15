using RadimHub.Controls;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rozcestnik;

internal enum ItemViewMode
{
    Tiles,
    List,
    Condensed
}

internal enum LinkSortMode
{
    NameAscending,
    NameDescending,
    GroupAscending,
    Manual
}

internal enum GroupIconType
{
    Work,
    Feeds,
    Tools,
    Personal,
    Folder,
    Home,
    Document,
    Code,
    Globe,
    Mail,
    Calendar,
    Clock,
    Bookmark,
    Heart,
    Music,
    Image,
    Video,
    Game,
    Shopping,
    Finance,
    School,
    Travel,
    Health,
    Cloud,
    Database,
    Team,
    Idea
}

internal sealed class AppData
{
    private int _schemaVersion = CurrentSchemaVersion;

    public const int CurrentSchemaVersion = 4;

    public int SchemaVersion
    {
        get => _schemaVersion;
        set => _schemaVersion = value;
    }

    public AppPreferences Settings { get; set; } = new();

    public List<LinkGroup> Groups { get; set; } = [];

    public List<LinkItem> Links { get; set; } = [];

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; set; }

    internal const int RecentLimit = 20;

    internal IEnumerable<LinkItem> Recent => Links.Where(item => item.RecentRank > 0).OrderBy(item => item.RecentRank);

    internal void SetRecent(IEnumerable<LinkItem> ordered)
    {
        var kept = ordered.DistinctBy(item => item.Id, StringComparer.OrdinalIgnoreCase).Take(RecentLimit).ToArray();
        foreach (var item in Links) item.RecentRank = 0;
        for (int i = 0; i < kept.Length; i++) kept[i].RecentRank = i + 1;
    }

    public static AppData CreateDefault()
    {
        return new AppData
        {
            Groups = LinkGroups.CreateDefaults(),
            Links =
            [
                LinkItem.Create(
                    "Dokumenty",
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    LinkGroups.WorkId,
                    ItemIconType.Folder,
                    "blue"),

                LinkItem.Create(
                    "Plocha",
                    Environment.GetFolderPath(
                        Environment.SpecialFolder.DesktopDirectory),
                    LinkGroups.PersonalId,
                    ItemIconType.Folder,
                    "purple"),

                LinkItem.Create(
                    "Stažené soubory",
                    Path.Combine(
                        Environment.GetFolderPath(
                            Environment.SpecialFolder.UserProfile),
                        "Downloads"),
                    LinkGroups.WorkId,
                    ItemIconType.Folder,
                    "green"),

                LinkItem.Create(
                    "Kalkulačka",
                    "calc.exe",
                    LinkGroups.ToolsId,
                    ItemIconType.File,
                    "orange")
            ]
        };
    }

    public void Normalize()
    {
        if (_schemaVersion > CurrentSchemaVersion)
            throw new InvalidDataException("Novější schéma nelze normalizovat touto verzí aplikace.");
        _schemaVersion = CurrentSchemaVersion;
        Settings ??= new AppPreferences();
        Groups ??= [];
        Links ??= [];

        NormalizeGroups();

        Links.RemoveAll(item =>
            item is null ||
            string.IsNullOrWhiteSpace(item.Name) ||
            string.IsNullOrWhiteSpace(item.Path));

        foreach (LinkItem item in Links)
        {
            item.Normalize(Groups);
        }

        Settings.NormalizeGroups(Groups.Select(group => group.Id));
    }

    private void NormalizeGroups()
    {
        Groups.RemoveAll(group => group is null);

        if (Groups.Count == 0)
        {
            Groups.AddRange(LinkGroups.CreateDefaults());
        }

        var usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var usedNames = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);

        foreach (LinkGroup group in Groups)
        {
            group.Normalize();

            if (!usedIds.Add(group.Id))
            {
                group.Id = Guid.NewGuid().ToString("N");
                usedIds.Add(group.Id);
            }

            string baseName = group.Name;
            int suffix = 2;

            while (!usedNames.Add(group.Name))
            {
                group.Name = $"{baseName} ({suffix++})";
            }
        }
    }
}

internal class ViewPreferences
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; set; }

    public const int MinimumColumnCount = 1;
    public const int MaximumColumnCount = 6;
    public const int DefaultTileColumnCount = 3;
    public const int DefaultListColumnCount = 1;
    public const int DefaultCondensedColumnCount = 1;

    public ItemViewMode ViewMode { get; set; } = ItemViewMode.Tiles;

    public int TileColumnCount { get; set; } = DefaultTileColumnCount;

    public int ListColumnCount { get; set; } = DefaultListColumnCount;

    public int CondensedColumnCount { get; set; } = DefaultCondensedColumnCount;

    public ViewPreferences CreateCopy() => new()
    {
        AdditionalData = AdditionalData is null ? null : new(AdditionalData),
        ViewMode = ViewMode,
        TileColumnCount = TileColumnCount,
        ListColumnCount = ListColumnCount,
        CondensedColumnCount = CondensedColumnCount
    };

    public void Normalize()
    {
        if (!Enum.IsDefined(ViewMode)) ViewMode = ItemViewMode.Tiles;
        TileColumnCount = NormalizeColumnCount(TileColumnCount, DefaultTileColumnCount);
        ListColumnCount = NormalizeColumnCount(ListColumnCount, DefaultListColumnCount);
        CondensedColumnCount = NormalizeColumnCount(CondensedColumnCount, DefaultCondensedColumnCount);
    }

    public static int NormalizeColumnCount(
        int value,
        int defaultValue)
    {
        return value is >= MinimumColumnCount and <= MaximumColumnCount
            ? value
            : defaultValue;
    }
}

internal sealed class AppPreferences : ViewPreferences
{
    public LinkSortMode SortMode { get; set; } = LinkSortMode.NameAscending;

    public Dictionary<string, ViewPreferences> GroupViews { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);

    public ViewPreferences GetGroupView(string groupId)
    {
        if (!GroupViews.TryGetValue(groupId, out ViewPreferences? view) || view is null)
        {
            // Preserve legacy defaults during migration and for newly created groups.
            view = CreateCopy();
            GroupViews[groupId] = view;
        }
        return view;
    }

    public void NormalizeGroups(IEnumerable<string> groupIds)
    {
        var validIds = groupIds.Prepend(LinkGroups.AllId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        Normalize();
        if (!Enum.IsDefined(SortMode)) SortMode = LinkSortMode.NameAscending;
        var normalized = new Dictionary<string, ViewPreferences>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in GroupViews ?? [])
        {
            if (!validIds.Contains(entry.Key) || entry.Value is null) continue;
            entry.Value.Normalize();
            normalized.TryAdd(entry.Key, entry.Value);
        }
        GroupViews = normalized;
        foreach (string groupId in validIds)
        {
            GetGroupView(groupId);
        }
    }
}

internal sealed class LinkGroup
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; set; }

    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name { get; set; } = "Skupina";

    public GroupIconType Icon { get; set; } = GroupIconType.Folder;

    public static LinkGroup Create(
        string name,
        GroupIconType icon,
        string? id = null)
    {
        return new LinkGroup
        {
            Id = string.IsNullOrWhiteSpace(id)
                ? Guid.NewGuid().ToString("N")
                : id.Trim(),
            Name = string.IsNullOrWhiteSpace(name)
                ? "Skupina"
                : name.Trim(),
            Icon = Enum.IsDefined(icon)
                ? icon
                : GroupIconType.Folder
        };
    }

    public LinkGroup CreateCopy()
    {
        LinkGroup copy = Create(Name, Icon, Id);
        copy.AdditionalData = AdditionalData is null ? null : new(AdditionalData);
        return copy;
    }

    public void Normalize()
    {
        Id = string.IsNullOrWhiteSpace(Id)
            ? Guid.NewGuid().ToString("N")
            : Id.Trim();
        Name = string.IsNullOrWhiteSpace(Name)
            ? "Skupina"
            : Name.Trim();

        if (!Enum.IsDefined(Icon))
        {
            Icon = GroupIconType.Folder;
        }
    }

    public override string ToString()
    {
        return Name;
    }
}

internal sealed class LinkItem
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; set; }

    private ItemIconType _iconType = ItemIconType.File;
    private string _colorId = ItemColorPalette.DefaultId;
    private bool _iconTypeWasSpecified;
    private bool _colorIdWasSpecified;
    private string? _legacyIcon;
    private string? _legacyGroupName;
    internal string? LegacyGroupName => _legacyGroupName;
    private int _legacyColorArgb;

    /// <summary>Schema 4 extension field marking a target restored without its sensitive part.</summary>
    internal const string IncompleteTargetField = "incompleteTarget";

    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name { get; set; } = string.Empty;

    public string Path { get; set; } = string.Empty;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Favorite { get; set; }

    // One-based position on the item itself. Removing the item also removes its history.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int RecentRank { get; set; }

    [JsonIgnore]
    public bool HasLocation => !IncompleteTarget && System.IO.Path.IsPathFullyQualified(Path.Trim());

    /// <summary>
    /// The target lacks a part that a backup never transfers (credentials, token, signature). Stored as the
    /// extension field <see cref="IncompleteTargetField"/>, so schema 4 and older readers keep it unchanged.
    /// </summary>
    [JsonIgnore]
    internal bool IncompleteTarget
    {
        get => AdditionalData?.TryGetValue(IncompleteTargetField, out JsonElement value) == true &&
            value.ValueKind == JsonValueKind.True;
        set
        {
            if (value) (AdditionalData ??= [])[IncompleteTargetField] = JsonSerializer.SerializeToElement(true);
            else if (AdditionalData?.Remove(IncompleteTargetField) == true && AdditionalData.Count == 0) AdditionalData = null;
        }
    }

    public string GroupId { get; set; } = string.Empty;

    public ItemIconType IconType
    {
        get => _iconType;
        set
        {
            _iconType = value;
            _iconTypeWasSpecified = true;
        }
    }

    public string ColorId
    {
        get => _colorId;
        set
        {
            _colorId = value ?? string.Empty;
            _colorIdWasSpecified = true;
        }
    }

    [JsonPropertyName("group")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LegacyGroup
    {
        get => null;
        set => _legacyGroupName = value;
    }

    [JsonPropertyName("icon")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LegacyIcon
    {
        get => null;
        set => _legacyIcon = value;
    }

    [JsonPropertyName("colorArgb")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int LegacyColorArgb
    {
        get => 0;
        set => _legacyColorArgb = value;
    }

    public static LinkItem Create(
        string name,
        string path,
        string groupId,
        ItemIconType? iconType = null,
        string? colorId = null)
    {
        return new LinkItem
        {
            Name = name.Trim(),
            Path = path.Trim(),
            GroupId = groupId?.Trim() ?? string.Empty,
            IconType = iconType ?? LinkIconInference.FromPath(path),
            ColorId = ItemColorPalette.IsValidId(colorId)
                ? ItemColorPalette.Get(colorId).Id
                : ItemColorPalette.DefaultId
        };
    }

    public LinkItem CreateEditedCopy(
        string name,
        string path,
        string groupId,
        ItemIconType iconType,
        string colorId)
    {
        LinkItem editedItem = Create(
            name,
            path,
            groupId,
            iconType,
            colorId);
        editedItem.Id = Id;
        editedItem.Favorite = Favorite;
        editedItem.RecentRank = RecentRank;
        editedItem.AdditionalData = AdditionalData is null ? null : new(AdditionalData);
        // A changed target is the user's completion of an incomplete link.
        if (!string.Equals(editedItem.Path, Path, StringComparison.Ordinal)) editedItem.IncompleteTarget = false;
        return editedItem;
    }

    public void Normalize(IReadOnlyList<LinkGroup> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);

        Id = string.IsNullOrWhiteSpace(Id)
            ? Guid.NewGuid().ToString("N")
            : Id.Trim();
        Name = Name?.Trim() ?? string.Empty;
        Path = Path?.Trim() ?? string.Empty;
        GroupId = ResolveGroupId(groups);

        if (!_iconTypeWasSpecified || !Enum.IsDefined(_iconType))
        {
            _iconType = LinkIconInference.FromPath(Path, _legacyIcon);
            _iconTypeWasSpecified = true;
        }

        if (!_colorIdWasSpecified ||
            !ItemColorPalette.IsValidId(_colorId))
        {
            _colorId = _legacyColorArgb != 0
                ? ItemColorPalette.FindNearestId(
                    Color.FromArgb(_legacyColorArgb))
                : ItemColorPalette.DefaultId;
            _colorIdWasSpecified = true;
        }

        _colorId = ItemColorPalette.Get(_colorId).Id;
    }

    private string ResolveGroupId(IReadOnlyList<LinkGroup> groups)
    {
        string normalizedGroupId = GroupId?.Trim() ?? string.Empty;
        LinkGroup? matchingGroup = groups.FirstOrDefault(group =>
            group.Id.Equals(
                normalizedGroupId,
                StringComparison.OrdinalIgnoreCase));

        if (matchingGroup is not null)
        {
            return matchingGroup.Id;
        }

        string legacyName = _legacyGroupName?.Trim() ?? normalizedGroupId;
        matchingGroup = groups.FirstOrDefault(group =>
            group.Name.Equals(
                legacyName,
                StringComparison.CurrentCultureIgnoreCase));

        if (matchingGroup is not null)
        {
            return matchingGroup.Id;
        }

        return LinkGroups.GetFallbackGroupId(groups);
    }
}

internal static class LinkGroups
{
    public const string AllId = "__all";
    public const string AllName = "Oblíbené";
    // A real group cannot have an empty ID. Both virtual views use the original global layout.
    public const string RecentId = "";
    public const string RecentName = "Naposledy otevřené";
    public const string WorkId = "work";
    public const string FeedsId = "feeds";
    public const string ToolsId = "tools";
    public const string PersonalId = "personal";

    public static List<LinkGroup> CreateDefaults()
    {
        return
        [
            LinkGroup.Create("Práce", GroupIconType.Work, WorkId),
            LinkGroup.Create("Feedy", GroupIconType.Feeds, FeedsId),
            LinkGroup.Create("Nástroje", GroupIconType.Tools, ToolsId),
            LinkGroup.Create("Osobní", GroupIconType.Personal, PersonalId)
        ];
    }

    public static LinkGroup? FindById(
        IEnumerable<LinkGroup> groups,
        string? groupId)
    {
        ArgumentNullException.ThrowIfNull(groups);

        return groups.FirstOrDefault(group =>
            group.Id.Equals(
                groupId,
                StringComparison.OrdinalIgnoreCase));
    }

    public static string GetFallbackGroupId(
        IReadOnlyList<LinkGroup> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);

        return FindById(groups, PersonalId)?.Id
            ?? groups.FirstOrDefault()?.Id
            ?? string.Empty;
    }
}

internal static class LinkIconInference
{
    public static ItemIconType FromPath(
        string path,
        string? legacyIcon = null)
    {
        string normalizedPath = path.Trim();

        if (Directory.Exists(normalizedPath))
        {
            return ItemIconType.Folder;
        }

        if (File.Exists(normalizedPath) ||
            LinkTarget.IsWebAddress(normalizedPath))
        {
            return ItemIconType.File;
        }

        if (normalizedPath.EndsWith(
                Path.DirectorySeparatorChar.ToString(),
                StringComparison.Ordinal) ||
            normalizedPath.EndsWith(
                Path.AltDirectorySeparatorChar.ToString(),
                StringComparison.Ordinal))
        {
            return ItemIconType.Folder;
        }

        if (Path.IsPathFullyQualified(normalizedPath) &&
            string.IsNullOrEmpty(Path.GetExtension(normalizedPath)))
        {
            return ItemIconType.Folder;
        }

        return legacyIcon is "▣" or "▤"
            ? ItemIconType.Folder
            : ItemIconType.File;
    }
}

internal static class LinkQuery
{
    public static IEnumerable<LinkItem> Apply(
        IEnumerable<LinkItem> items,
        IReadOnlyList<LinkGroup> groups,
        string selectedGroupId,
        string searchText,
        LinkSortMode sortMode)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(groups);

        string normalizedSearch = searchText.Trim();

        IEnumerable<LinkItem> filteredItems = selectedGroupId switch
        {
            LinkGroups.AllId when normalizedSearch.Length == 0 => items.Where(item => item.Favorite),
            LinkGroups.AllId => items,
            LinkGroups.RecentId => items.Where(item => item.RecentRank > 0),
            _ => items.Where(item => item.GroupId.Equals(selectedGroupId, StringComparison.OrdinalIgnoreCase))
        };
        if (normalizedSearch.Length > 0)
            filteredItems = filteredItems.Where(item => item.Name.Contains(normalizedSearch, StringComparison.OrdinalIgnoreCase));
        if (selectedGroupId == LinkGroups.RecentId)
            return filteredItems.OrderBy(item => item.RecentRank);

        StringComparer comparer = StringComparer.CurrentCultureIgnoreCase;
        var groupNames = groups.ToDictionary(
            group => group.Id,
            group => group.Name,
            StringComparer.OrdinalIgnoreCase);

        return sortMode switch
        {
            LinkSortMode.Manual => filteredItems,
            LinkSortMode.NameDescending =>
                filteredItems.OrderByDescending(item => item.Name, comparer),
            LinkSortMode.GroupAscending =>
                filteredItems
                    .OrderBy(
                        item => groupNames.GetValueOrDefault(
                            item.GroupId,
                            string.Empty),
                        comparer)
                    .ThenBy(item => item.Name, comparer),
            _ => filteredItems.OrderBy(item => item.Name, comparer)
        };
    }

    public static string GetDisplayName(LinkSortMode sortMode)
    {
        return sortMode switch
        {
            LinkSortMode.Manual => "Ruční pořadí",
            LinkSortMode.NameDescending => "Název Z–A",
            LinkSortMode.GroupAscending => "Skupina A–Z",
            _ => "Název A–Z"
        };
    }
}

internal static class LinkTarget
{
    // Determine the actual type off the UI thread, independently of the user-selected icon.
    internal static string? OpenLocation(string path)
        => OpenLocation(path, ShellLocations.Check(path), ShellLocations.ShowInFolder, ShellLocations.OpenFolder);

    internal static string? OpenLocation(string path, ShellLocationCheck check,
        Func<string, string?> selectFile, Func<string, string?> openFolder) => check.State switch
    {
        ShellLocationState.Ready => selectFile(path),
        ShellLocationState.NotAFile => openFolder(path),
        _ => check.Problem
    };

    public static ProcessStartInfo CreateStartInfo(string target)
    {
        string normalizedTarget = target.Trim();
        var startInfo = new ProcessStartInfo
        {
            FileName = normalizedTarget,
            UseShellExecute = true
        };

        string extension = Path.GetExtension(normalizedTarget);
        if ((extension.Equals(".bat", StringComparison.OrdinalIgnoreCase) ||
             extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase)) &&
            File.Exists(normalizedTarget))
        {
            // Relative paths inside batch scripts belong to the script's folder.
            string fullPath = Path.GetFullPath(normalizedTarget);
            startInfo.FileName = fullPath;
            startInfo.WorkingDirectory = Path.GetDirectoryName(fullPath)!;
        }

        return startInfo;
    }

    public static bool CanAttemptOpen(string target)
    {
        string normalizedTarget = target.Trim();

        return File.Exists(normalizedTarget) ||
               Directory.Exists(normalizedTarget) ||
               IsWebAddress(normalizedTarget) ||
               IsCommandName(normalizedTarget);
    }

    public static bool IsWebAddress(string target)
    {
        return Uri.TryCreate(target, UriKind.Absolute, out Uri? uri) &&
               (uri.Scheme == Uri.UriSchemeHttp ||
                uri.Scheme == Uri.UriSchemeHttps);
    }

    private static bool IsCommandName(string target)
    {
        return target.Length > 0 &&
               !Path.IsPathFullyQualified(target) &&
               !target.Contains(Path.DirectorySeparatorChar) &&
               !target.Contains(Path.AltDirectorySeparatorChar) &&
               target.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
    }
}
