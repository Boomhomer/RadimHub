using Microsoft.Data.Sqlite;
using RadimHub.Backup;
using RadimHub.Modules.Memoir.Data;
using RadimHub.Restore;
using RadimHub.Shell.BackupV2;

/// <summary>MEM-040: the notes of Memoir with their images in the production composition of Backup V2, only made-up data.</summary>
internal static partial class BackupLab
{
    private const string MemoirId = BackupComponentIds.Memoir, MediaId = MemoirMediaTransfer.ComponentId;

    internal static void RegisterMemoirMedia(Action<string, Action> run)
    {
        run("MEM-040-A backup: notes and images return into another profile, images never without the notes", () => InMediaFolder(MediaRoundTrip));
        run("MEM-040-A backup: notes over 1 MiB, an empty Memoir and a backup without images", () => InMediaFolder(MediaSizes));
        run("MEM-040-A backup: a failed restore returns the original, a damaged file is refused and repaired by a restore", () => InMediaFolder(MediaRollback));
        run("MEM-040-A backup: a damaged, foreign, newer or changed file from an archive is refused", () => InMediaFolder(MediaForeign));
    }

    private static void InMediaFolder(Action<string> test)
    {
        string root = Directory.CreateTempSubdirectory("memoir-media-").FullName;
        try { test(root); }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(root, true); }
    }

    private static MediaContent MediaOf(int seed, int length = 300_000) => new(seed % 2 == 0 ? "png" : "jpg", CookbookBytes(seed, length), CookbookBytes(-seed - 1, 20_000));

    /// <summary>One page with an image per content; the bytes only look like images, the backup does not decode them.</summary>
    private static void SeedMemoir(string module, int images, string text = "poznámka")
    {
        var media = new MemoirMediaStore(module);
        var page = new MemoirPage { Title = "Obrázky" };
        page.Notes.Add(new MemoirNote { Text = text, Width = 360, Height = 220 });
        for (int i = 0; i < images; i++)
        {
            MediaContent content = MediaOf(i);
            Require(media.Put(content, out string? problem), "obsah: " + problem);
            page.Notes.Add(new MemoirNote { Kind = NoteKind.Image, Title = "Popisek " + i, Width = 360, Height = 220, Media = new(content.Sha256, $"foto {i}.{content.Type}", content.Type, content.Data.Length, 800, 600) });
        }
        var document = new MemoirDocument();
        document.Notebooks.Add(new MemoirNotebook { Name = "Blok", Pages = { page } });
        MemoirDocument.DeriveTexts(document);
        var store = new MemoirStore(module);
        store.Load();
        Require(store.Save(document, out string? error), "poznámky: " + error);
    }

    private static void RequireMedia(string module, int images)
    {
        var media = new MemoirMediaStore(module);
        MemoirNote[] notes = [.. new MemoirStore(module).Load().Document.Notebooks.Single().Pages.Single().Notes.Where(note => note.Kind == NoteKind.Image)];
        Require(notes.Length == images && notes.Select((note, i) => note.Title == "Popisek " + i && media.Read(note.Media!.Sha256)?.SequenceEqual(MediaOf(i).Data) == true &&
            media.Read(note.Media.Sha256, preview: true)?.SequenceEqual(MediaOf(i).Preview!) == true).All(same => same), "poznámky s obrázky");
        Require(Directory.GetDirectories(Path.Combine(module, "managed")).Select(Path.GetFileName).SequenceEqual([MemoirMediaStore.FolderName]), "nezůstala pracovní kopie");
    }

    private static void MediaRoundTrip(string root)
    {
        LiveRoot source = new(Path.Combine(root, "source")), destination = new(Path.Combine(root, "destination"));
        string module = source.Paths.ModuleDirectory(MemoirId), target = destination.Paths.ModuleDirectory(MemoirId), archive;
        SeedMemoir(module, 4);
        using (var shell = new LiveShell(source))
        {
            Require(shell.V2.Engine.Registry.DefaultSelection.Contains(MediaId) && V2Page.Caption(MediaId) == "Memoir – obrázky a soubory" && V2Page.Describe(MediaId) == "obsah vložený do poznámek", "registrace");
            archive = Published(shell, MemoirId, MediaId);
            RequireMedia(module, 4);
        }
        SeedMemoir(target, 1, "místní");
        using (var shell = new LiveShell(destination))
        {
            string imported = Imported(shell, archive);
            foreach (var (ids, mode) in new[] { (new[] { MediaId }, RestoreMode.Replace), (new[] { MemoirId, MediaId }, RestoreMode.Merge) })
                Require(Fails(() => Pumped(() => shell.V2.Preview(imported, ids, mode, false, []))) is InvalidDataException { Message: "Obrázky a soubory Memoiru obnovte spolu s Memoirem v režimu Nahradit." }, "odmítnutí " + mode);
            Restored(shell, imported, plan =>
            {
                var changes = plan.Disk.Single().Changes;
                Require(changes.Count(change => change.Kind == RestoreChangeKind.Added) == 3 && changes.Count(change => change.Kind == RestoreChangeKind.Preserved) == 1, "náhled změn: " + string.Join(", ", changes));
            }, MemoirId, MediaId);
        }
        RequireMedia(target, 4);
        Require(new MemoirMediaStore(target).Put(MediaOf(77), out string? error), "po obnově jde psát: " + error);

        // The notes alone can still be merged; an image whose content is not here keeps its note.
        var third = new LiveRoot(Path.Combine(root, "third"));
        string other = third.Paths.ModuleDirectory(MemoirId);
        using (var shell = new LiveShell(third)) Restored(shell, Imported(shell, archive), null, MemoirId);
        MemoirNote note = new MemoirStore(other).Load().Document.Notebooks.Single().Pages.Single().Notes[1];
        Require(note.Media is { Name: "foto 0.png", Bytes: 300_000 } && new MemoirMediaStore(other).Read(note.Media.Sha256) is null, "poznámka bez obsahu");
    }

    private static void MediaSizes(string root)
    {
        LiveRoot source = new(Path.Combine(root, "source")), destination = new(Path.Combine(root, "destination"));
        string module = source.Paths.ModuleDirectory(MemoirId), target = destination.Paths.ModuleDirectory(MemoirId), empty, large;
        using (var shell = new LiveShell(source))
        {
            empty = Published(shell, MemoirId, MediaId);
            Require(!File.Exists(new MemoirMediaStore(module).FilePath), "záloha nezaložila databázi");
            SeedMemoir(module, 0, new string('ž', 500_000) + new string('a', 1_000_000)); // 4 MB in the archive, the limit before 0.4.0 was 1 MiB
            large = Published(shell, MemoirId, MediaId);
        }
        SeedMemoir(target, 2);
        using (var shell = new LiveShell(destination))
        {
            Restored(shell, Imported(shell, large), null, MemoirId, MediaId);
            Require(new MemoirStore(target).Load().Document.Notebooks.Single().Pages.Single().Notes.Single().Text.Length == 1_500_000, "velké poznámky");
            Require(new MemoirMediaStore(target).Read(MediaOf(0).Sha256) is null, "obrázky nahradila prázdná databáze");
        }
        using (var shell = new LiveShell(destination))
        {
            Restored(shell, Imported(shell, empty), null, MemoirId, MediaId);
            Require(new MemoirStore(target).Load().Document.Notebooks.Count == 0 && new MemoirMediaStore(target).Put(MediaOf(1), out _), "prázdný Memoir");
        }
    }

    private static void MediaRollback(string root)
    {
        var live = new LiveRoot(Path.Combine(root, "live"));
        string module = live.Paths.ModuleDirectory(MemoirId), notes = Path.Combine(module, MemoirStore.FileName), archive;
        SeedMemoir(module, 3);
        using (var shell = new LiveShell(live)) archive = Published(shell, MemoirId, MediaId);
        SeedMemoir(module, 1);
        var store = new MemoirMediaStore(module);
        Require(store.Put(MediaOf(50), out _), "další obsah");
        byte[] changed = File.ReadAllBytes(store.FilePath), text = File.ReadAllBytes(notes);
        using (var shell = new LiveShell(live))
        {
            string imported = Imported(shell, archive);
            RestoreCoordinator coordinator = Coordinator(shell);
            coordinator.Checkpoint = (point, _) => { if (point == RestorePoint.AfterApply) throw new IOException("simulated"); };
            V2RestorePreview plan = Pumped(() => shell.V2.Preview(imported, [MemoirId, MediaId], RestoreMode.Replace, false, []));
            RestoreOutcome? outcome = null;
            Exception? failure = Fails(() => outcome = Ui(() => shell.V2.ApplyAsync(plan, plan.ConfirmationHash, CancellationToken.None)).Transaction.Outcome);
            Pumped(async () => { await plan.DisposeAsync(); return true; });
            coordinator.Checkpoint = null;
            Require(outcome == RestoreOutcome.RolledBack && File.ReadAllBytes(store.FilePath).SequenceEqual(changed) && File.ReadAllBytes(notes).SequenceEqual(text), $"návrat po chybě: {outcome} {failure}");
        }
        byte[] damaged = [.. changed];
        Array.Fill(damaged, (byte)0x5a, 4096, damaged.Length - 4096);
        File.WriteAllBytes(store.FilePath, damaged);
        Require(MemoirMediaTransfer.Refusal(module) is { } reason && reason.StartsWith("Obrázky Memoiru nelze zálohovat:", StringComparison.Ordinal) && File.ReadAllBytes(store.FilePath).SequenceEqual(damaged), "poškozená databáze");
        Require(store.Read(MediaOf(0).Sha256) is null && !store.Put(MediaOf(9), out string? refused) && refused!.Length > 0 && store.Clean(new HashSet<string>(), DateTimeOffset.UtcNow) == 0 &&
            File.ReadAllBytes(store.FilePath).SequenceEqual(damaged), "poškozený soubor zůstal beze změny");
        using (var shell = new LiveShell(live)) Restored(shell, Imported(shell, archive), null, MemoirId, MediaId);
        RequireMedia(module, 3);
    }

    private static void MediaForeign(string root)
    {
        var good = new MemoirMediaStore(root);
        Require(good.Put(MediaOf(1), out string? error), "obsah: " + error);
        byte[] bytes = File.ReadAllBytes(good.FilePath);
        void Refused(string name, string part, Action<string> change)
        {
            string path = Path.Combine(root, name + ".db");
            File.WriteAllBytes(path, bytes);
            change(path);
            Exception? refused = Fails(() => MemoirMediaStore.Contents(path));
            Require(refused is InvalidDataException && refused.Message.Contains(part, StringComparison.Ordinal), "odmítnutí: " + name + " " + refused);
        }
        Action<string> Sql(string sql) => path =>
        {
            using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
            connection.Open();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        };
        Refused("novejsi", "novější verze", Sql("PRAGMA user_version = 2"));
        Refused("cizi", "není databáze", Sql("PRAGMA user_version = 0"));
        Refused("text", "poškozená", path => File.WriteAllText(path, "toto není databáze, jen delší text, který jí nemůže být"));
        Refused("tabulka-navic", "očekávané tabulky", Sql("CREATE TABLE navic(x)"));
        Refused("jiny-obsah", "poškozená", Sql("UPDATE content SET data = x'00'"));
    }
}
