using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RadimHub.Mastermind;

internal sealed record LibraryGroup(string Id, string Name, string? ParentId = null);

internal sealed partial record Library
{
    internal const int CurrentSchema = 2;
    internal const int MaxGroups = 256, MaxGroupDepth = 8, MaxTitle = 120, MaxTags = 16;

    internal static string NewId() => Guid.NewGuid().ToString("N");

    /// <summary>Stejný starý katalog dá při každém čtení stejná ID, i když se převod ještě nezapsal.</summary>
    private static string StableId(string kind, string value) => Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes($"{kind}:{value.ToUpperInvariant()}")))[..32].ToLowerInvariant();

    /// <summary>Schéma katalogu na disku bez převodu; 1 znamená verzi 0.6.2 a starší.</summary>
    internal static int SchemaOf(Stream input)
    {
        using var json = JsonDocument.Parse(input);
        return json.RootElement.ValueKind == JsonValueKind.Object
            && json.RootElement.TryGetProperty(nameof(Schema), out var schema) && schema.ValueKind == JsonValueKind.Number
            && schema.TryGetInt32(out int number) ? number : 1;
    }

    /// <summary>Doplní vše, co schéma 2 vyžaduje: ID map, skupiny z textových názvů a názvy skupin podle GroupId.</summary>
    internal Library Upgraded()
    {
        if (Schema > CurrentSchema)
            throw new InvalidDataException("Knihovnu uložila novější verze Mastermindu. Aktualizujte aplikaci.");
        var maps = Schema < CurrentSchema ? Maps ?? LegacyMaps : Maps;
        if (maps == null || maps.Any(m => m == null) || (Groups ?? []).Any(g => g?.Id == null || g.Name == null))
            throw new InvalidDataException("Neplatná knihovna map nebo motivů.");
        var groups = (Groups ?? []).ToList();
        var ids = groups.Select(g => g.Id).ToHashSet(StringComparer.Ordinal);
        string GroupFor(string name)
        {
            var existing = groups.FirstOrDefault(g => g.ParentId == null
                && g.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase));
            if (existing != null) return existing.Id;
            string id = StableId("group", name);
            if (!ids.Add(id)) ids.Add(id = NewId());
            groups.Add(new(id, name));
            return id;
        }
        var used = new HashSet<string>(StringComparer.Ordinal);
        var upgraded = maps.Select(m =>
        {
            string id = m.Id is { Length: > 0 } ? m.Id : StableId("map", m.Path ?? "");
            if (m.Id is not { Length: > 0 } && !used.Add(id)) used.Add(id = NewId());
            string? group = m.GroupId ?? (string.IsNullOrWhiteSpace(m.Group) ? null : GroupFor(m.Group));
            string name = group == null ? "" : groups.FirstOrDefault(g => g.Id == group)?.Name ?? m.Group ?? "";
            return m.Id == id && m.GroupId == group && m.Group == name && m.Title != null && m.Tags != null ? m
                : m with { Id = id, GroupId = group, Group = name, Title = m.Title ?? "", Tags = m.Tags ?? [] };
        }).ToArray();
        return this with { Schema = CurrentSchema, LegacyMaps = null, Maps = upgraded, Groups = [.. groups] };
    }

    private void ValidateDocuments()
    {
        static bool Id(string? id) => id is { Length: 32 } && Guid.TryParseExact(id, "N", out _);
        static void Check(bool ok)
        {
            if (!ok) throw new InvalidDataException("Neplatné skupiny nebo údaje map v knihovně.");
        }
        Check(Schema == CurrentSchema && LegacyMaps == null && Groups.Length <= MaxGroups);
        var groups = new Dictionary<string, LibraryGroup>(StringComparer.Ordinal);
        foreach (var g in Groups)
            Check(Id(g.Id) && !string.IsNullOrWhiteSpace(g.Name) && g.Name.Length <= 80 && groups.TryAdd(g.Id, g));
        foreach (var siblings in Groups.GroupBy(g => g.ParentId))
            Check(siblings.Select(g => g.Name).Distinct(StringComparer.CurrentCultureIgnoreCase).Count() == siblings.Count());
        foreach (var g in Groups)
        {
            int depth = 1;
            for (var current = g; current.ParentId is { } parent; depth++)
                Check(depth < MaxGroupDepth && groups.TryGetValue(parent, out current!));
        }
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var m in Maps)
        {
            Check(Id(m.Id) && ids.Add(m.Id) && Enum.IsDefined(m.State)
                && (m.State != EntryState.Trashed || m.Managed)
                && (m.GroupId == null || groups.ContainsKey(m.GroupId))
                && m.Title.Length <= MaxTitle && m.Title == m.Title.Trim() && !m.Title.Any(char.IsControl)
                && m.Tags.Length <= MaxTags
                && m.Tags.Distinct(StringComparer.CurrentCultureIgnoreCase).Count() == m.Tags.Length);
            foreach (string tag in m.Tags) Check(new NodeTag(tag).Valid);
        }
    }

    public LibraryEntry? At(string path) =>
        Maps.FirstOrDefault(m => m.Path.Equals(path, StringComparison.OrdinalIgnoreCase));

    public LibraryEntry? ById(string id) => Maps.FirstOrDefault(m => m.Id == id);

    /// <summary>Změní položku podle ID nad právě načteným katalogem, takže zastaralý pohled nic nepřepíše.</summary>
    public Library Edit(string id, Func<LibraryEntry, LibraryEntry> edit)
    {
        if (ById(id) == null) throw new InvalidDataException("Mapa už v knihovně není.");
        return this with { Maps = Maps.Select(m => m.Id == id ? edit(m) : m).ToArray() };
    }

    public Library Without(string id) => this with { Maps = Maps.Where(m => m.Id != id).ToArray() };

    /// <summary>Volný zobrazovaný název; při shodě s jinou nesmazanou mapou přidá číslo.</summary>
    public string FreeTitle(string name, string? except = null)
    {
        bool Taken(string title) => Maps.Any(m => m.Id != except && m.State != EntryState.Trashed
            && m.Name.Equals(title, StringComparison.CurrentCultureIgnoreCase));
        if (!Taken(name)) return name;
        for (int i = 2; ; i++)
        {
            string suffix = $" ({i})";
            string title = (name.Length + suffix.Length > MaxTitle ? name[..(MaxTitle - suffix.Length)].TrimEnd() : name) + suffix;
            if (!Taken(title)) return title;
        }
    }

    public Library Rename(string id, string title) => Edit(id, m => m with { Title = title.Trim() });

    public Library Archive(string id) => Edit(id, m => m with { State = EntryState.Archived });

    public Library Trash(string id) => Edit(id, m => m.Managed ? m with { State = EntryState.Trashed }
        : throw new InvalidDataException("Do koše patří jen spravované mapy. U odkazu odeberte položku z knihovny."));

    /// <summary>Vrátí mapu z archivu nebo koše. Soubor ani skupina se nemění, shodný název dostane číslo.</summary>
    public Library Restore(string id) => Edit(id, m =>
    {
        string free = FreeTitle(m.Name, id);
        return m with { State = EntryState.Active, Title = free == m.Name ? m.Title : free };
    });

    public Library AddGroup(string name, string? parent, out string id)
    {
        id = NewId();
        return this with { Groups = [.. Groups, new(id, GroupName(name, parent, null), parent)] };
    }

    public Library RenameGroup(string id, string name)
    {
        var group = Group(id);
        name = GroupName(name, group.ParentId, id);
        return this with
        {
            Groups = Groups.Select(g => g.Id == id ? g with { Name = name } : g).ToArray(),
            Maps = Maps.Select(m => m.GroupId == id ? m with { Group = name } : m).ToArray()
        };
    }

    public Library MoveGroup(string id, string? parent)
    {
        var group = Group(id);
        if (parent != null && Within(id).Contains(Group(parent).Id))
            throw new InvalidDataException("Skupinu nelze přesunout do sebe ani do vlastní podskupiny.");
        _ = GroupName(group.Name, parent, id);
        return this with { Groups = Groups.Select(g => g.Id == id ? g with { ParentId = parent } : g).ToArray() };
    }

    /// <summary>Odstraní jen skupinu: její mapy a podskupiny přejdou o úroveň výš.</summary>
    public Library RemoveGroup(string id)
    {
        var group = Group(id);
        var parent = Groups.FirstOrDefault(g => g.Id == group.ParentId);
        var next = this with { Groups = Groups.Where(g => g.Id != id).ToArray() };
        foreach (var child in Groups.Where(g => g.ParentId == id))
        {
            string name = child.Name;
            for (int i = 2; next.Groups.Any(g => g.Id != child.Id && g.ParentId == group.ParentId
                && g.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)); i++)
                name = $"{child.Name[..Math.Min(child.Name.Length, 74)]} ({i})";
            next = next with
            {
                Groups = next.Groups.Select(g => g.Id == child.Id ? g with { Name = name, ParentId = group.ParentId } : g).ToArray(),
                Maps = next.Maps.Select(m => m.GroupId == child.Id ? m with { Group = name } : m).ToArray()
            };
        }
        return next with
        {
            Maps = next.Maps.Select(m => m.GroupId == id ? m with { GroupId = parent?.Id, Group = parent?.Name ?? "" } : m).ToArray()
        };
    }

    public Library Assign(string id, string? group) =>
        Edit(id, m => m with { GroupId = group, Group = group == null ? "" : Group(group).Name });

    public LibraryGroup Group(string id) => Groups.FirstOrDefault(g => g.Id == id)
        ?? throw new InvalidDataException("Skupina už v knihovně není.");

    /// <summary>Skupina a všechny její podskupiny.</summary>
    public HashSet<string> Within(string id)
    {
        var result = new HashSet<string>(StringComparer.Ordinal) { id };
        while (Groups.Where(g => g.ParentId != null && result.Contains(g.ParentId)).Count(g => result.Add(g.Id)) > 0) { }
        return result;
    }

    public string GroupPath(string? id)
    {
        var names = new List<string>();
        for (var g = Groups.FirstOrDefault(g => g.Id == id); g != null && names.Count < MaxGroupDepth;
            g = Groups.FirstOrDefault(p => p.Id == g.ParentId)) names.Insert(0, g.Name);
        return string.Join(" › ", names);
    }

    /// <summary>Skupiny v pořadí stromu s hloubkou zanoření.</summary>
    public IEnumerable<(LibraryGroup Group, int Depth)> GroupTree(string? parent = null, int depth = 0) => Groups
        .Where(g => g.ParentId == parent).OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
        .SelectMany(g => GroupTree(g.Id, depth + 1).Prepend((g, depth)));

    private string GroupName(string name, string? parent, string? except)
    {
        name = name.Trim();
        if (name.Length is 0 or > 80 || name.Any(char.IsControl))
            throw new InvalidDataException("Název skupiny musí mít 1 až 80 znaků.");
        if (Groups.Any(g => g.Id != except && g.ParentId == parent && g.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)))
            throw new InvalidDataException($"Skupina „{name}“ na tomto místě už existuje.");
        return name;
    }

    /// <summary>Štítky oddělené čárkou nebo středníkem, bez opakování.</summary>
    public static string[] ParseTags(string text)
    {
        var tags = text.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.CurrentCultureIgnoreCase).ToArray();
        if (tags.Length > MaxTags || tags.Any(t => !new NodeTag(t).Valid))
            throw new InvalidDataException($"Mapa může mít nejvýše {MaxTags} štítků, každý do {NodeTag.MaxLength} znaků.");
        return tags;
    }
}
