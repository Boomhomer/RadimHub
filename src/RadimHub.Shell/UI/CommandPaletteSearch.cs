using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Memoir.Data;
using RadimHub.Modules.Rozcestnik;

namespace RadimHub.Shell.UI;

/// <summary>One selectable item in the Shell Command Palette (RH-017).</summary>
/// <param name="Found">A content search already matched it, maybe in a text that the entry does not show; ranking never drops it.</param>
internal sealed record PaletteEntry(
    string Id,
    string Category,
    string Title,
    string Subtitle,
    string? Shortcut,
    Action Run,
    string? AccentModuleId = null,
    int Priority = 0,
    bool Found = false);

/// <summary>
/// Diacritic-insensitive matching and read-only local content search across installed modules for the Command Palette.
/// Never writes, locks, creates directories or touches the network; unreadable or missing stores are skipped safely.
/// </summary>
internal static class CommandPaletteSearch
{
    private static readonly CompareInfo Czech = CultureInfo.InvariantCulture.CompareInfo;
    private const CompareOptions Flags = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    public static IReadOnlyList<PaletteEntry> FilterAndRank(IEnumerable<PaletteEntry> source, string query, int maxResults = 36)
    {
        string q = query.Trim();
        if (q.Length == 0)
            return [.. source.OrderByDescending(e => e.Priority).ThenBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase).Take(maxResults)];

        string[] tokens = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var scored = new List<(PaletteEntry Entry, int Score)>();
        foreach (PaletteEntry entry in source)
        {
            int score = Score(entry, q, tokens);
            if (score > 0) scored.Add((entry, score));
        }
        return [.. scored.OrderByDescending(x => x.Score).ThenBy(x => x.Entry.Title, StringComparer.CurrentCultureIgnoreCase).Take(maxResults).Select(x => x.Entry)];
    }

    private static int Score(PaletteEntry entry, string fullQuery, string[] tokens)
    {
        string title = entry.Title, sub = entry.Subtitle, cat = entry.Category;
        int total = 0;
        foreach (string token in tokens)
        {
            int tIdx = Czech.IndexOf(title, token, Flags);
            int cIdx = Czech.IndexOf(cat, token, Flags);
            int sIdx = Czech.IndexOf(sub, token, Flags);
            if (tIdx < 0 && cIdx < 0 && sIdx < 0)
            {
                if (!entry.Found) return 0;
                total += 5;
                continue;
            }

            if (tIdx == 0) total += 120;
            else if (tIdx > 0 && (title[tIdx - 1] is ' ' or '-' or '–' or '/' or '›')) total += 95;
            else if (tIdx > 0) total += 70;
            else if (cIdx == 0) total += 55;
            else if (cIdx > 0) total += 40;
            else if (sIdx == 0) total += 35;
            else total += 20;
        }
        if (Czech.IndexOf(title, fullQuery, Flags) == 0) total += 40;
        return total + entry.Priority;
    }

    /// <summary>
    /// Searches local module stores read-only for <paramref name="query"/> (requires at least 2 characters).
    /// Safe to run on a background thread.
    /// </summary>
    /// <param name="readPathfinder">Reads the links; they lie outside the data root, so only the composition knows where. Null skips them.</param>
    public static List<PaletteEntry> SearchLocalContent(
        string? dataRoot,
        Func<string, bool> hasModule,
        Action<string> openModule,
        Action<Guid>? openMemoirPage,
        string query,
        CancellationToken ct,
        Func<RozcestnikPortable>? readPathfinder = null)
    {
        var results = new List<PaletteEntry>();
        string q = query.Trim();
        if (string.IsNullOrWhiteSpace(dataRoot) || q.Length < 2 || !Directory.Exists(dataRoot))
            return results;

        if (!ct.IsCancellationRequested && hasModule("Memoir"))
            SearchMemoir(dataRoot, q, openModule, openMemoirPage, results);

        if (!ct.IsCancellationRequested && hasModule("Kalendar"))
            SearchCalendar(dataRoot, q, openModule, results);

        if (!ct.IsCancellationRequested && hasModule("Mastermind"))
            SearchMastermind(dataRoot, q, openModule, results);

        if (!ct.IsCancellationRequested && hasModule("Archivist"))
            SearchHeritage(dataRoot, q, openModule, results);

        if (!ct.IsCancellationRequested && hasModule("Rozcestnik"))
            SearchPathfinder(readPathfinder, q, openModule, results);

        if (!ct.IsCancellationRequested && hasModule("Cookbook"))
            SearchCookbook(dataRoot, q, openModule, results);

        return results;
    }

    private static void SearchMemoir(string root, string query, Action<string> openModule, Action<Guid>? openMemoirPage, List<PaletteEntry> results)
    {
        try
        {
            string path = Path.Combine(root, "Modules", "Memoir", MemoirStore.FileName);
            if (!File.Exists(path)) return;
            MemoirDocument doc = MemoirDocument.FromJson(File.ReadAllBytes(path));
            var hits = doc.Search(query, limit: 8, includeArchived: false, includeTrashed: false);
            var seenPages = new HashSet<Guid>();
            foreach (var hit in hits)
            {
                if (hit.Page is null || !seenPages.Add(hit.Page.Id)) continue;
                Guid pageId = hit.Page.Id;
                string snippet = string.IsNullOrWhiteSpace(hit.Snippet) ? hit.Notebook.Name : $"{hit.Notebook.Name} · {Snippet(hit.Snippet, query)}";
                results.Add(new(
                    $"memoir:{pageId:N}", "Memoir", hit.Page.Title, snippet, null,
                    () => { openModule("Memoir"); openMemoirPage?.Invoke(pageId); },
                    "Memoir", Priority: 15, Found: true));
            }
        }
        catch { }
    }

    private static void SearchCalendar(string root, string query, Action<string> openModule, List<PaletteEntry> results)
    {
        try
        {
            string dir = Path.Combine(root, "Modules", "Kalendar");
            if (!Directory.Exists(dir)) return;
            AddBest(results, query, 6, CalendarTransfer.Read(dir).Notes.Select(note =>
            {
                string dateText = note.From == note.To
                    ? note.From.ToString("d. M. yyyy", CultureInfo.GetCultureInfo("cs-CZ"))
                    : $"{note.From:d. M.} – {note.To:d. M. yyyy}";
                return new Candidate(new($"cal:{note.Id:N}", "Calendar", Snippet(note.Text, query), $"{NoteRules.Label(note.Kind)} · {dateText}", null,
                    () => openModule("Kalendar"), "Kalendar", Priority: 12), note.Text);
            }));
        }
        catch { }
    }

    /// <summary>Names, groups and tags of the active maps. The catalogue is found in the same order as in ManagedMaps.ReadLibrary.</summary>
    private static void SearchMastermind(string root, string query, Action<string> openModule, List<PaletteEntry> results)
    {
        try
        {
            string dir = Path.Combine(root, "Modules", "Mastermind"), maps = Path.Combine(dir, "managed", "maps");
            using JsonDocument? json = ReadMastermindLibrary(Path.Combine(maps, "library.mmpack"), Path.Combine(maps, "library.json"), Path.Combine(dir, "library.json"));
            // Up to Mastermind 0.6 the maps were stored as Maps.
            if (json is null || (Items(json.RootElement, "Entries") ?? Items(json.RootElement, "Maps")) is not { } entries) return;
            AddBest(results, query, 6, entries.Where(map => !(map.TryGetProperty("State", out var state) && state.ValueKind == JsonValueKind.Number && state.GetInt32() != 0)).Select(map =>
            {
                string path = Text(map, "Path"), title = Text(map, "Title"), group = Text(map, "Group");
                string[] tags = Items(map, "Tags") is { } list ? [.. list.Select(t => t.GetString() ?? "")] : [];
                if (title.Length == 0) title = Path.GetFileNameWithoutExtension(path);
                string subtitle = string.Join(" · ", new[] { group.Length == 0 ? "Myšlenková mapa" : "Skupina " + group }.Concat(tags.Select(t => "#" + t)));
                return new Candidate(new("mm:" + path, "Mastermind", title, Snippet(subtitle, query), null,
                    () => openModule("Mastermind"), "Mastermind", Priority: 12), title, group, string.Join(" ", tags));
            }));
        }
        catch { }
    }

    private static JsonDocument? ReadMastermindLibrary(string pack, string current, string legacy)
    {
        if (File.Exists(pack))
        {
            using FileStream file = OpenShared(pack);
            using var zip = new ZipArchive(file, ZipArchiveMode.Read);
            using Stream? entry = zip.GetEntry("library.json")?.Open();
            return entry is null ? null : JsonDocument.Parse(entry);
        }
        return File.Exists(current) ? ReadJson(current) : File.Exists(legacy) ? ReadJson(legacy) : null;
    }

    /// <summary>Records of all catalogues. CatalogStore is not used: opening a catalogue there remembers it as the last one.</summary>
    private static void SearchHeritage(string root, string query, Action<string> openModule, List<PaletteEntry> results)
    {
        try
        {
            string dir = Path.Combine(root, "Modules", "Archivist", "managed", "catalogs"), index = Path.Combine(dir, "index.json");
            if (!File.Exists(index)) return;
            using JsonDocument list = ReadJson(index);
            var candidates = new List<Candidate>();
            foreach (JsonElement catalog in Items(list.RootElement, "catalogs") ?? [])
            {
                string id = Text(catalog, "id"), name = Text(catalog, "name");
                if (id.Length != 32 || !id.All(char.IsAsciiHexDigitLower)) continue;
                try
                {
                    using JsonDocument json = ReadJson(Path.Combine(dir, $"c-{id}.catalog.json"));
                    if (!json.RootElement.TryGetProperty("catalog", out JsonElement content)) continue;
                    foreach (JsonElement record in Items(content, "postcards") ?? [])
                    {
                        string title = Text(record, "title"), city = Text(record, "city"), german = Text(record, "germanName");
                        string label = "", germanLabel = "";
                        if (record.TryGetProperty("location", out JsonElement location)) (label, germanLabel) = (Text(location, "label"), Text(location, "germanLabel"));
                        string place = string.Join(" / ", new[] { label, germanLabel, city, german }.Where(t => t.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase));
                        if (title.Length == 0) title = place;
                        if (title.Length == 0) continue;
                        candidates.Add(new(new($"her:{id}:{Text(record, "id")}", "Heritage", Snippet(title, query),
                            place.Length == 0 ? name : $"{place} · {name}", null,
                            () => openModule("Archivist"), "Archivist", Priority: 10), title, place));
                    }
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { }
            }
            AddBest(results, query, 6, candidates);
        }
        catch { }
    }

    /// <summary>The portable snapshot hides passwords and tokens in the targets, so the palette never shows them.</summary>
    private static void SearchPathfinder(Func<RozcestnikPortable>? read, string query, Action<string> openModule, List<PaletteEntry> results)
    {
        if (read is null) return;
        try
        {
            RozcestnikPortable data = read();
            AddBest(results, query, 6, data.Links.Select(link => new Candidate(new("pf:" + link.Id, "Pathfinder",
                link.Name.Length > 0 ? link.Name : Snippet(link.Target, query), Snippet(link.Target, query), null,
                () => openModule("Rozcestnik"), "Rozcestnik", Priority: 10), link.Name, link.Target)));
        }
        catch { }
    }

    private static void SearchCookbook(string root, string query, Action<string> openModule, List<PaletteEntry> results)
    {
        try
        {
            string path = Path.Combine(root, "Modules", "Cookbook", "managed", "library", "cookbook.db");
            if (!File.Exists(path)) return;
            var candidates = new List<Candidate>();
            // Without pooling the file is free as soon as the search ends; a restore has to be able to move it.
            using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder
                { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false, DefaultTimeout = 1 }.ToString()))
            {
                connection.Open();
                using SqliteCommand command = connection.CreateCommand();
                command.CommandText = "SELECT id, title, description, (SELECT group_concat(name, ' ') FROM recipe_tag WHERE recipe_id = recipe.id) FROM recipe";
                using SqliteDataReader reader = command.ExecuteReader();
                while (reader.Read())
                {
                    string title = reader.GetString(1), description = reader.GetString(2), tags = reader.IsDBNull(3) ? "" : reader.GetString(3);
                    candidates.Add(new(new("cb:" + reader.GetInt64(0).ToString(CultureInfo.InvariantCulture), "Cookbook", title,
                        description.Length > 0 ? Snippet(description, query) : tags.Length > 0 ? Snippet(tags, query) : "Recept", null,
                        () => openModule("Cookbook"), "Cookbook", Priority: 10), title, description, tags));
                }
            }
            AddBest(results, query, 6, candidates);
        }
        catch { }
    }

    /// <summary>An entry with the whole texts it can be found by; the first one is its name.</summary>
    private sealed record Candidate(PaletteEntry Entry, params string[] Texts);

    /// <summary>Adds the entries that contain every word of the query, those with a word in the name first.</summary>
    private static void AddBest(List<PaletteEntry> results, string query, int limit, IEnumerable<Candidate> candidates)
    {
        string[] words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool Has(string text, string word) => Czech.IndexOf(text, word, Flags) >= 0;
        results.AddRange(candidates.Where(c => words.All(w => c.Texts.Any(t => Has(t, w))))
            .OrderByDescending(c => words.Count(w => Has(c.Texts[0], w))).Take(limit).Select(c => c.Entry with { Found = true }));
    }

    private static string Text(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";

    private static IEnumerable<JsonElement>? Items(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Array ? value.EnumerateArray() : null;

    private static JsonDocument ReadJson(string path)
    {
        using FileStream file = OpenShared(path);
        return JsonDocument.Parse(file);
    }

    /// <summary>Never stands in the way of a module that saves the same file now.</summary>
    private static FileStream OpenShared(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    /// <summary>At most about 80 characters on one line, around the first found word.</summary>
    private static string Snippet(string? text, string query)
    {
        const int length = 80;
        string clean = (text ?? "").ReplaceLineEndings(" ").Trim();
        if (clean.Length <= length) return clean;
        int at = query.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => Czech.IndexOf(clean, w, Flags)).Where(i => i >= 0).DefaultIfEmpty(0).Min();
        int start = at < length - 20 ? 0 : Math.Min(at - 20, clean.Length - length);
        return (start > 0 ? "…" : "") + clean.Substring(start, Math.Min(length, clean.Length - start)).Trim() + (start + length < clean.Length ? "…" : "");
    }
}
