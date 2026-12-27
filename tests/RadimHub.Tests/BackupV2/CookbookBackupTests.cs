using System.IO.Compression;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using RadimHub.Backup;
using RadimHub.Modules.Cookbook;
using RadimHub.Modules.Cookbook.Data;
using RadimHub.Restore;
using RadimHub.Shell.BackupV2;

/// <summary>CB-D: Cookbook in the production composition of Backup V2. Only made-up recipes below a temporary folder.</summary>
internal static partial class BackupLab
{
    private static readonly string[] OnlyCookbook = [CookbookModule.Id];

    internal static void RegisterCookbook(Action<string, Action> run)
    {
        run("CB-D: backup – recipes, food items, collections and photos return into another profile", () => InCookbookFolder(CookbookRoundTrip));
        run("CB-D: backup – a failed restore returns the original, a damaged cookbook is refused and repaired by a restore", () => InCookbookFolder(CookbookRollback));
        run("CB-D: backup – consistent snapshots during writes and after an interrupted write", () => InCookbookFolder(CookbookSnapshots));
        run("CB-D: backup – a damaged, foreign, newer or changed database from an archive is refused", () => InCookbookFolder(CookbookForeign));
    }

    private static void InCookbookFolder(Action<string> test)
    {
        string root = Directory.CreateTempSubdirectory("cookbook-backup-").FullName;
        try { test(root); }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(root, true); }
    }

    private static CookbookStore CookbookAt(string directory)
    {
        var store = new CookbookStore(directory);
        Require(store.Open(out string? error), "kuchařka: " + error);
        return store;
    }

    private static byte[] CookbookBytes(int seed, int length)
    {
        byte[] bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    private static void SeedCookbook(CookbookStore store, int recipes)
    {
        var food = new FoodItem { Name = "Kuřecí prsa", Category = CookbookCatalog.FoodCategories[0].Key, Values = new(110, 23, 0, 0, 1.5, 0.4, 0, 0.1) };
        Require(store.SaveFood(food, out string? error), "surovina: " + error);
        long[] collections = [.. store.Collections().Take(2).Select(collection => collection.Id)];
        for (int i = 0; i < recipes; i++)
            Require(store.SaveRecipe(new Recipe
            {
                Title = $"Žluťoučký recept {i + 1}", Servings = 4, Tags = ["zkouška"], CollectionIds = [.. collections],
                Ingredients = [new() { Quantity = 600, Unit = "g", Name = "kuřecí prsa", Source = NutritionSource.Food, FoodId = food.Id }],
                Steps = [new() { Text = "Osmahnout.", Tip = "Zprudka." }],
                Photos = [new RecipePhoto { Primary = true, NewImage = new(CookbookBytes(1000 + i, 400_000), CookbookBytes(i, 40_000)) }]
            }, out error), "recept: " + error);
    }

    /// <summary>Everything the store can read, photos included, as one text.</summary>
    private static string CookbookContent(CookbookStore store) => System.Text.Json.JsonSerializer.Serialize(new
    {
        Foods = store.Foods(), Collections = store.Collections(),
        Recipes = store.Recipes().Select(summary => store.Recipe(summary.Id)).ToArray(),
        Photos = store.Recipes().SelectMany(summary => store.Recipe(summary.Id)!.Photos)
            .Select(photo => Convert.ToHexString(SHA256.HashData(store.Photo(photo.Id, thumbnail: false)!))).ToArray()
    });

    private static void RequireNoSnapshots(string module) =>
        Require(Directory.GetDirectories(Path.Combine(module, "managed")).Select(Path.GetFileName).SequenceEqual([CookbookStore.FolderName]), "po záloze nezůstala kopie");

    private static void CookbookRoundTrip(string root)
    {
        LiveRoot source = new(Path.Combine(root, "source")), destination = new(Path.Combine(root, "destination"));
        string module = source.Paths.ModuleDirectory(CookbookModule.Id), target = destination.Paths.ModuleDirectory(CookbookModule.Id);
        string empty, archive, expected;
        using (var shell = new LiveShell(source))
        {
            Require(shell.V2.Engine.Registry.DefaultSelection.Contains(CookbookModule.Id) && V2Page.Caption(CookbookModule.Id) == "Cookbook" &&
                V2Page.Describe(CookbookModule.Id).Contains("fotografie", StringComparison.Ordinal), "registrace Cookbooku");
            empty = Published(shell, CookbookModule.Id);
            Require(!File.Exists(new CookbookStore(module).FilePath), "záloha neotevřené kuchařky ji nezaložila");
            CookbookStore store = CookbookAt(module);
            SeedCookbook(store, 20);
            expected = CookbookContent(store);
            byte[] before = SHA256.HashData(File.ReadAllBytes(store.FilePath));
            archive = Published(shell, CookbookModule.Id, BackupComponentIds.Shell);
            Require(SHA256.HashData(File.ReadAllBytes(store.FilePath)).SequenceEqual(before) && CookbookContent(store) == expected, "záloha nic nezměnila");
            RequireNoSnapshots(module);
        }
        using (ZipArchive zip = ZipFile.OpenRead(archive))
            Require(zip.Entries.Count(entry => entry.Length > 8_000_000) == 1, "jeden soubor kuchařky v archivu");

        CookbookStore local = CookbookAt(target);
        Require(local.SaveRecipe(new Recipe { Title = "Místní" }, out string? error), "místní recept: " + error);
        using (var shell = new LiveShell(destination))
        {
            string imported = Imported(shell, archive);
            Require(Fails(() => Pumped(() => shell.V2.Preview(imported, OnlyCookbook, RestoreMode.Merge, false, []))) is InvalidDataException { Message: "Pro Cookbook zvolte režim Nahradit." }, "sloučení");
            Restored(shell, imported, plan =>
            {
                var changes = plan.Disk.Single().Changes;
                Require(changes.Count(change => change.Kind == RestoreChangeKind.Added) == 20 && changes.Any(change => change is { BeforeName: "Místní", AfterName: "Žluťoučký recept 1" }) &&
                    changes.Count(change => change.Kind == RestoreChangeKind.Preserved) == 6, "náhled změn: " + string.Join(", ", changes));
            }, CookbookModule.Id);
        }
        local = CookbookAt(target);
        Require(CookbookContent(local) == expected, "obnovený obsah se shoduje");
        Require(local.SaveRecipe(new Recipe { Title = "Po obnově" }, out error) && local.Recipes().Count == 21, "po obnově jde psát: " + error);

        // The backup of a cookbook that was never opened is an empty cookbook with the default collections.
        using (var shell = new LiveShell(destination)) Restored(shell, Imported(shell, empty), null, CookbookModule.Id);
        local = CookbookAt(target);
        Require(local.Recipes().Count == 0 && local.Foods().Count == 0 && local.Collections().Count == 6, "obnovená prázdná kuchařka");
    }

    private static void CookbookRollback(string root)
    {
        var live = new LiveRoot(Path.Combine(root, "live"));
        string module = live.Paths.ModuleDirectory(CookbookModule.Id), archive, expected;
        CookbookStore store = CookbookAt(module);
        SeedCookbook(store, 3);
        expected = CookbookContent(store);
        using (var shell = new LiveShell(live)) archive = Published(shell, CookbookModule.Id);
        Require(store.DeleteRecipe(store.Recipes()[0].Id, out string? error), "smazání: " + error);
        byte[] changed = File.ReadAllBytes(store.FilePath);
        using (var shell = new LiveShell(live))
        {
            string imported = Imported(shell, archive);
            RestoreCoordinator coordinator = Coordinator(shell);
            coordinator.Checkpoint = (point, _) => { if (point == RestorePoint.AfterApply) throw new IOException("simulated"); };
            V2RestorePreview plan = Pumped(() => shell.V2.Preview(imported, OnlyCookbook, RestoreMode.Replace, false, []));
            RestoreOutcome? outcome = null;
            Exception? failure = Fails(() => outcome = Ui(() => shell.V2.ApplyAsync(plan, plan.ConfirmationHash, CancellationToken.None)).Transaction.Outcome);
            Pumped(async () => { await plan.DisposeAsync(); return true; });
            coordinator.Checkpoint = null;
            Require(outcome == RestoreOutcome.RolledBack && File.ReadAllBytes(store.FilePath).SequenceEqual(changed), $"návrat po chybě: {outcome} {failure}");
        }

        // Damaged data, also with the journal of an interrupted write: no backup, a clear reason, and a restore repairs them.
        byte[] damaged = [.. changed];
        Array.Fill(damaged, (byte)0x5a, 4096, damaged.Length - 4096);
        File.WriteAllBytes(store.FilePath, damaged);
        Require(CookbookTransfer.Refusal(module) is { } reason && reason.StartsWith("Kuchařku nelze zálohovat:", StringComparison.Ordinal) &&
            File.ReadAllBytes(store.FilePath).SequenceEqual(damaged), "poškozená kuchařka");
        RequireNoSnapshots(module);
        File.WriteAllBytes(store.FilePath + "-journal", new byte[512]);
        using (var shell = new LiveShell(live)) Restored(shell, Imported(shell, archive), null, CookbookModule.Id);
        Require(CookbookContent(CookbookAt(module)) == expected && !File.Exists(store.FilePath + "-journal"), "oprava obnovou");
    }

    private static RestoreCoordinator Coordinator(LiveShell shell) => (RestoreCoordinator)typeof(RadimHub.Integration.RecoveryLifecycle)
        .GetField("_restore", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(shell.Composition.Lifecycle)!;

    private static void CookbookSnapshots(string root)
    {
        string module = Path.Combine(root, "module");
        CookbookStore store = CookbookAt(module);
        SeedCookbook(store, 2);
        // Every write adds a recipe with one ingredient and one step, so a torn snapshot would not have the same counts.
        using var stop = new CancellationTokenSource();
        string? failed = null;
        int written = 0;
        Task writer = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested && failed is null)
            {
                var recipe = new Recipe { Title = "Souběh", Ingredients = [new() { Name = "sůl" }], Steps = [new() { Text = "Osolit." }] };
                if (store.SaveRecipe(recipe, out string? error)) written++; else failed = error;
                // Without any pause the writer holds the file all the time and the copy may never get its turn within the limit.
                Thread.Sleep(10);
            }
        });
        try
        {
            int previous = 0;
            for (int i = 0; i < 15; i++)
            {
                string path = Path.Combine(root, $"copy{i}.db");
                new CookbookStore(module).CopyTo(path);
                CookbookStore copy = CookbookStore.OpenCopy(path);
                int count = copy.Recipes().Count;
                Require(count >= previous && copy.Recipes().All(summary => copy.Recipe(summary.Id) is { Ingredients.Count: 1, Steps.Count: 1 }), "úplný snímek");
                Require(!File.Exists(path + "-journal") && !File.Exists(path + "-wal"), "snímek je jeden soubor");
                previous = count;
            }
        }
        finally { stop.Cancel(); writer.Wait(); }
        Require(failed is null && written > 0, $"zápisy během zálohy: {written} {failed}");

        // A snapshot left by a crash disappears a day later, a new one may belong to a running backup.
        string parent = Path.Combine(module, "managed"), old = Path.Combine(parent, "snapshot-old"), recent = Path.Combine(parent, "snapshot-new");
        foreach (string folder in new[] { old, recent })
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, CookbookStore.FileName), "zbytek");
        }
        Directory.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-2));
        Require(CookbookTransfer.Refusal(module) is null && !Directory.Exists(old) && Directory.Exists(recent), "úklid starých snímků");
    }

    private static void CookbookForeign(string root)
    {
        var good = new CookbookStore(Path.Combine(root, "good"));
        Require(good.Open(out string? error), "kuchařka: " + error);
        SeedCookbook(good, 1);
        byte[] bytes = File.ReadAllBytes(good.FilePath);
        void Refused(string name, string part, Action<string> change)
        {
            string path = Path.Combine(root, name + ".db");
            File.WriteAllBytes(path, bytes);
            change(path);
            Require(Fails(() => CookbookStore.OpenCopy(path)) is InvalidDataException refused && refused.Message.Contains(part, StringComparison.Ordinal), "odmítnutí: " + name);
        }
        Action<string> Sql(string sql) => path =>
        {
            using var connection = new SqliteConnection($"Data Source={path};Pooling=False;Foreign Keys=False");
            connection.Open();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        };
        string control = Path.Combine(root, "control.db");
        File.WriteAllBytes(control, bytes);
        Require(CookbookStore.OpenCopy(control).Recipes().Count == 1, "neporušená kopie");
        Refused("novejsi", "novější verze", Sql("PRAGMA user_version = 2"));
        Refused("cizi", "není databáze Cookbooku", Sql("PRAGMA user_version = 0"));
        Refused("text", "poškozená", path => File.WriteAllText(path, "toto není databáze, jen delší text, který jí nemůže být"));
        Refused("zkracena", "poškozená", path => { using var file = File.OpenWrite(path); file.SetLength(bytes.Length / 2 / 4096 * 4096); });
        Refused("tabulka-navic", "očekávané tabulky", Sql("CREATE TABLE navic(x)"));
        Refused("spoust", "očekávané tabulky", Sql("CREATE TRIGGER t AFTER INSERT ON recipe BEGIN DELETE FROM recipe; END"));
        Refused("vazby", "porušené vazby", Sql("DELETE FROM recipe"));
    }
}
