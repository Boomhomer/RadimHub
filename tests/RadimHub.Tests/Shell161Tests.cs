using RadimHub.Archivist;
using RadimHub.Core;
using RadimHub.Mastermind;
using RadimHub.Modules.Archivist;
using RadimHub.Modules.Cookbook;
using RadimHub.Modules.Cookbook.Data;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Shell;
using RadimHub.Shell.UI;
using Rozcestnik;

/// <summary>Shell 1.6.1: the command palette over data that the real stores of the modules wrote.</summary>
internal static class Shell161Tests
{
    public static void Register(Action<string, Action> run)
    {
        run("Shell 1.6.1: paleta najde mapy, záznamy, odkazy i recepty uložené skutečnými moduly", FindsRealData);
        run("Shell 1.6.1: paleta nevrací archiv, koš ani hesla v odkazech a nález z popisu nezmizí ze seznamu", ShowsOnlyWhatItShould);
        run("Shell 1.6.1: okno palety vypíše nálezy ze všech čtyř modulů", DialogListsThem);
        run("Shell 1.6.1: hledání nic nezapíše a žádný soubor nenechá otevřený", LeavesFilesAlone);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("SHELL-161: " + message);
    }

    private static void WithStores(Action<string, string> test)
    {
        string root = Path.Combine(Path.GetTempPath(), "rh-shell161-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try { test(root, SeedStores(root)); }
        finally { Directory.Delete(root, true); }
    }

    private static string Module(string root, string id)
    {
        string path = Path.Combine(root, "Modules", id);
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>Synthetic data in Mastermind, Heritage, Pathfinder and Cookbook. Returns the file of Pathfinder.</summary>
    internal static string SeedStores(string root)
    {
        var maps = new ManagedMaps(Module(root, "Mastermind"));
        maps.EnsureStore();
        var library = Library.Empty;
        foreach (var (file, title, group, tags, state) in new (string, string, string, string[], EntryState)[]
        {
            ("strategie.mmind", "Strategie 2027", "Plány", ["firma"], EntryState.Active),
            ("zahrada-jaro.mmind", "", "", [], EntryState.Active),
            ("stara.mmind", "Archivní mapa", "", [], EntryState.Archived),
            ("smazana.mmind", "Zahozená mapa", "", [], EntryState.Trashed)
        })
        {
            MapFile.Write(Path.Combine(maps.Folder, file), Map.New(), null, staging: maps.Parent);
            library = library.Remember(file);
            library = library.Change(library.At(file)! with { Title = title, Group = group, Tags = tags, State = state });
        }
        maps.WriteLibrary(library);

        var heritage = new CatalogStore(Module(root, "Archivist"));
        heritage.Commit(heritage.CreateEmpty("Sbírka"), catalog =>
        {
            foreach (var (title, city, german, place, germanPlace) in new[]
                { ("Pradědeček Josef", "Brno", "Brünn", "", ""), ("Náměstí s kašnou", "Liberec", "Reichenberg", "Kavárna Pošta", "Café Post") })
            {
                var draft = RecordDraft.New();
                draft.SetText("title", title);
                draft.SetText("city", city);
                draft.SetText("germanName", german);
                if (place.Length > 0)
                {
                    draft.SetText("location.label", place);
                    draft.SetText("location.germanLabel", germanPlace);
                }
                catalog.Add(draft, DateTimeOffset.UtcNow);
            }
        });

        string pathfinder = Path.Combine(Module(root, "Rozcestnik"), "links.json");
        var links = new LinkStore(pathfinder);
        AppData data = links.LoadOrCreate().Data!;
        data.Links.Add(new LinkItem { Name = "Dokumentace API", Path = "https://example.invalid/docs" });
        data.Links.Add(new LinkItem { Name = "Server", Path = "https://uzivatel:tajneheslo@example.invalid/" });
        data.Normalize();
        Check(links.TrySave(data, out string? error), "the links were not saved: " + error);

        var cookbook = new CookbookStore(Module(root, "Cookbook"));
        Check(cookbook.Open(out error), "the cookbook did not open: " + error);
        foreach (var recipe in new[]
        {
            new Recipe { Title = "Domácí svíčková", Description = "Klasická omáčka s knedlíkem", Tags = ["nedělní oběd"] },
            new Recipe { Title = "Kynuté těsto", Description = new string('x', 300) + " se skořicí" }
        })
            Check(cookbook.SaveRecipe(recipe, out error), "the recipe was not saved: " + error);
        return pathfinder;
    }

    private static List<PaletteEntry> Search(string root, string pathfinder, string query) => CommandPaletteSearch.SearchLocalContent(
        root, _ => true, _ => { }, _ => { }, query, CancellationToken.None, () => RozcestnikTransfer.Read(pathfinder));

    private static void FindsRealData() => WithStores((root, pathfinder) =>
    {
        foreach (var (query, category, title) in new[]
        {
            ("strategie", "Mastermind", "Strategie 2027"), ("plany", "Mastermind", "Strategie 2027"), ("firma", "Mastermind", "Strategie 2027"),
            ("zahrada", "Mastermind", "zahrada-jaro"),
            ("pradedecek", "Heritage", "Pradědeček Josef"), ("liberec", "Heritage", "Náměstí s kašnou"), ("reichenberg", "Heritage", "Náměstí s kašnou"),
            ("kavarna", "Heritage", "Náměstí s kašnou"), ("cafe post", "Heritage", "Náměstí s kašnou"),
            ("dokumentace", "Pathfinder", "Dokumentace API"), ("example.invalid/docs", "Pathfinder", "Dokumentace API"),
            ("svickova", "Cookbook", "Domácí svíčková"), ("omacka", "Cookbook", "Domácí svíčková"), ("nedelni", "Cookbook", "Domácí svíčková"),
            ("svickova domaci", "Cookbook", "Domácí svíčková")
        })
        {
            var hits = Search(root, pathfinder, query);
            Check(hits.Count == 1 && hits[0].Category == category && hits[0].Title == title,
                $"'{query}' found [{string.Join("; ", hits.Select(h => h.Category + "/" + h.Title))}] instead of {category}/{title}");
        }

        // The catalogue of Mastermind moves into library.mmpack with the first own icon.
        string folder = new ManagedMaps(Path.Combine(root, "Modules", "Mastermind")).Folder, plain = Path.Combine(folder, "library.json");
        using (var zip = System.IO.Compression.ZipFile.Open(Path.Combine(folder, "library.mmpack"), System.IO.Compression.ZipArchiveMode.Create))
            System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(zip, plain, "library.json");
        File.Delete(plain);
        Check(new ManagedMaps(Path.Combine(root, "Modules", "Mastermind")).ReadLibrary().Maps.Length == 4, "the pack of the test is not valid for Mastermind");
        Check(Search(root, pathfinder, "strategie").Count == 1, "the map in library.mmpack was not found");
    });

    private static void ShowsOnlyWhatItShould() => WithStores((root, pathfinder) =>
    {
        Check(Search(root, pathfinder, "mapa").Count == 0, "an archived or trashed map was offered");
        Check(Search(root, pathfinder, "tajneheslo").Count == 0, "a link was found by its password");
        var server = Search(root, pathfinder, "server").Single();
        Check(!(server.Title + server.Subtitle).Contains("tajneheslo", StringComparison.Ordinal), "a password is shown: " + server.Subtitle);

        var cinnamon = Search(root, pathfinder, "skorici");
        Check(cinnamon is [{ Title: "Kynuté těsto" }] && cinnamon[0].Subtitle.EndsWith("se skořicí", StringComparison.Ordinal), "the found end of a long description is not shown");
        var tag = Search(root, pathfinder, "nedelni");
        Check(CommandPaletteSearch.FilterAndRank(tag, "nedelni").Count == 1, "the list dropped a recipe found by its tag");
        Check(CommandPaletteSearch.FilterAndRank([tag[0] with { Found = false }], "nedelni").Count == 0, "the ordinary filter must stay strict");

        var none = CommandPaletteSearch.SearchLocalContent(root, _ => true, _ => { }, _ => { }, "dokumentace", CancellationToken.None);
        Check(none.Count == 0, "without its reader Pathfinder must be skipped");
    });

    private static void DialogListsThem() => WithStores((root, pathfinder) =>
    {
        using var tasks = new TaskService();
        using var host = new ModuleHost([new RozcestnikModule(pathfinder), new MastermindModule(), new ArchivistModule(), new CookbookModule()], new HubPaths(root), tasks);
        var adapters = new SettingsAdapters([], Synthetic: true) { DataRoot = root, ReadPathfinder = () => RozcestnikTransfer.Read(pathfinder) };
        using var form = new MainForm(host, tasks, new ShellSettingsStore(root), adapters);
        form.Show();
        Application.DoEvents();
        using var palette = form.CreateCommandPalette();
        palette.PositionOver(form);
        palette.Show(form);
        foreach (var (query, category) in new[] { ("strategie", "Mastermind"), ("liberec", "Heritage"), ("dokumentace", "Pathfinder"), ("nedelni", "Cookbook") })
        {
            palette.SetQueryForTest(query, waitLocal: true);
            Application.DoEvents();
            Check(palette.ShownEntries.Any(e => e.Found && e.Category == category), $"the palette does not list '{query}' of {category}");
        }
    });

    private static void LeavesFilesAlone() => WithStores((root, pathfinder) =>
    {
        Dictionary<string, (long, DateTime)> State() => Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            .ToDictionary(f => f, f => (new FileInfo(f).Length, File.GetLastWriteTimeUtc(f)));
        var before = State();
        foreach (string query in new[] { "strategie", "josef", "dokumentace", "svickova" })
            Check(Search(root, pathfinder, query).Count == 1, query + " was not found");
        var after = State();
        Check(before.Count == after.Count && before.All(f => after.TryGetValue(f.Key, out var now) && now == f.Value), "the search changed the data");
        foreach (string file in before.Keys)
        {
            // Fails when anybody still holds the file, also a pooled connection of SQLite.
            using var alone = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
    });
}
