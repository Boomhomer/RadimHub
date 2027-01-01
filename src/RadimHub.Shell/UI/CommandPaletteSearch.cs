using System.Globalization;
using System.Text.Json;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Memoir.Data;

namespace RadimHub.Shell.UI;

/// <summary>One selectable item in the Shell Command Palette (RH-017).</summary>
internal sealed record PaletteEntry(
    string Id,
    string Category,
    string Title,
    string Subtitle,
    string? Shortcut,
    Action Run,
    string? AccentModuleId = null,
    int Priority = 0);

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
            if (tIdx < 0 && cIdx < 0 && sIdx < 0) return 0;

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
    public static List<PaletteEntry> SearchLocalContent(
        string? dataRoot,
        Func<string, bool> hasModule,
        Action<string> openModule,
        Action<Guid>? openMemoirPage,
        string query,
        CancellationToken ct)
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
            SearchPathfinder(dataRoot, q, openModule, results);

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
                string snippet = string.IsNullOrWhiteSpace(hit.Snippet) ? hit.Notebook.Name : $"{hit.Notebook.Name} · {TrimSnippet(hit.Snippet)}";
                results.Add(new(
                    $"memoir:{pageId:N}", "Memoir", hit.Page.Title, snippet, null,
                    () => { openModule("Memoir"); openMemoirPage?.Invoke(pageId); },
                    "Memoir", Priority: 15));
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
            CalendarDocument doc = CalendarTransfer.Read(dir);
            int added = 0;
            foreach (CalendarNote note in doc.Notes)
            {
                if (added >= 6) break;
                if (Czech.IndexOf(note.Text, query, Flags) < 0) continue;
                string dateText = note.From == note.To
                    ? note.From.ToString("d. M. yyyy", CultureInfo.GetCultureInfo("cs-CZ"))
                    : $"{note.From:d. M.} – {note.To:d. M. yyyy}";
                results.Add(new(
                    $"cal:{note.Id:N}", "Calendar", TrimSnippet(note.Text), $"{NoteRules.Label(note.Kind)} · {dateText}", null,
                    () => openModule("Kalendar"), "Kalendar", Priority: 12));
                added++;
            }
        }
        catch { }
    }

    private static void SearchMastermind(string root, string query, Action<string> openModule, List<PaletteEntry> results)
    {
        try
        {
            string dir = Path.Combine(root, "Modules", "Mastermind");
            string path = Path.Combine(dir, "library.json");
            if (!File.Exists(path)) return;
            using var json = JsonDocument.Parse(File.ReadAllBytes(path));
            if (!json.RootElement.TryGetProperty("maps", out JsonElement maps) || maps.ValueKind != JsonValueKind.Array) return;
            int added = 0;
            foreach (JsonElement map in maps.EnumerateArray())
            {
                if (added >= 6) break;
                if (map.TryGetProperty("trashed", out var tr) && tr.ValueKind == JsonValueKind.True) continue;
                string title = map.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
                string group = map.TryGetProperty("group", out var g) ? g.GetString() ?? "" : "";
                if (title.Length == 0) continue;
                if (Czech.IndexOf(title, query, Flags) < 0 && Czech.IndexOf(group, query, Flags) < 0) continue;
                string id = map.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? title : title;
                results.Add(new(
                    $"mm:{id}", "Mastermind", title, string.IsNullOrWhiteSpace(group) ? "Myšlenková mapa" : $"Skupina · {group}", null,
                    () => openModule("Mastermind"), "Mastermind", Priority: 12));
                added++;
            }
        }
        catch { }
    }

    private static void SearchHeritage(string root, string query, Action<string> openModule, List<PaletteEntry> results)
    {
        try
        {
            string path = Path.Combine(root, "Modules", "Archivist", "catalog.json");
            if (!File.Exists(path)) return;
            using var json = JsonDocument.Parse(File.ReadAllBytes(path));
            if (!json.RootElement.TryGetProperty("records", out JsonElement records) || records.ValueKind != JsonValueKind.Array) return;
            int added = 0;
            foreach (JsonElement rec in records.EnumerateArray())
            {
                if (added >= 6) break;
                string title = rec.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
                string city = rec.TryGetProperty("location", out var loc) && loc.ValueKind == JsonValueKind.Object && loc.TryGetProperty("label", out var lbl) ? lbl.GetString() ?? "" : "";
                if (title.Length == 0) continue;
                if (Czech.IndexOf(title, query, Flags) < 0 && Czech.IndexOf(city, query, Flags) < 0) continue;
                string id = rec.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? title : title;
                results.Add(new(
                    $"her:{id}", "Heritage", title, string.IsNullOrWhiteSpace(city) ? "Archivní záznam" : city, null,
                    () => openModule("Archivist"), "Archivist", Priority: 10));
                added++;
            }
        }
        catch { }
    }

    private static void SearchPathfinder(string root, string query, Action<string> openModule, List<PaletteEntry> results)
    {
        try
        {
            string[] candidates =
            [
                Path.Combine(root, "Modules", "Rozcestnik", "rozcestnik.json"),
                Path.Combine(root, "rozcestnik.json")
            ];
            string? path = candidates.FirstOrDefault(File.Exists);
            if (path is null) return;
            using var json = JsonDocument.Parse(File.ReadAllBytes(path));
            if (!json.RootElement.TryGetProperty("links", out JsonElement links) || links.ValueKind != JsonValueKind.Array) return;
            int added = 0;
            foreach (JsonElement link in links.EnumerateArray())
            {
                if (added >= 6) break;
                string name = link.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                string target = link.TryGetProperty("path", out var p) ? p.GetString() ?? "" : "";
                if (name.Length == 0) continue;
                if (Czech.IndexOf(name, query, Flags) < 0 && Czech.IndexOf(target, query, Flags) < 0) continue;
                results.Add(new(
                    $"pf:{added}:{name}", "Pathfinder", name, TrimSnippet(target), null,
                    () => openModule("Rozcestnik"), "Rozcestnik", Priority: 10));
                added++;
            }
        }
        catch { }
    }

    private static void SearchCookbook(string root, string query, Action<string> openModule, List<PaletteEntry> results)
    {
        try
        {
            string dbPath = Path.Combine(root, "Modules", "Cookbook", "managed", "library", "cookbook.db");
            if (!File.Exists(dbPath)) return;
            using var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={dbPath};Mode=ReadOnly;Cache=Private");
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT Id, Title, Description FROM Recipes LIMIT 400";
            using var reader = cmd.ExecuteReader();
            int added = 0;
            while (reader.Read() && added < 6)
            {
                string id = reader.GetString(0);
                string title = reader.IsDBNull(1) ? "" : reader.GetString(1);
                string desc = reader.IsDBNull(2) ? "" : reader.GetString(2);
                if (title.Length == 0) continue;
                if (Czech.IndexOf(title, query, Flags) < 0 && Czech.IndexOf(desc, query, Flags) < 0) continue;
                results.Add(new(
                    $"cb:{id}", "Cookbook", title, string.IsNullOrWhiteSpace(desc) ? "Recept" : TrimSnippet(desc), null,
                    () => openModule("Cookbook"), "Cookbook", Priority: 10));
                added++;
            }
        }
        catch { }
    }

    private static string TrimSnippet(string text)
    {
        string clean = (text ?? "").ReplaceLineEndings(" ").Trim();
        return clean.Length <= 80 ? clean : clean[..79] + "…";
    }
}
