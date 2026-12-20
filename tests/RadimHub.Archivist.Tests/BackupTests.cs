using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using RadimHub.Archivist;

/// <summary>AR-07A: what Backup V2 takes from the catalogues, its fingerprint and the settings of this computer. The whole archive and its restore are tested with the Shell.</summary>
internal static partial class Program
{
    private static (string, Action)[] BackupTests =>
    [
        ("AR-07A capture: exactly the catalogues, the list and the portable settings, byte for byte and nothing else", CaptureContent),
        ("AR-07A capture: a damaged, missing or unlisted catalogue stops the backup and is named", CaptureRefuses),
        ("AR-07A capture: an unfinished rename of images is waited for and then refused", CaptureJournal),
        ("AR-07A capture: a save during the backup waits, nothing can be written meanwhile, every state is one saved state", CaptureConcurrency),
        ("AR-07A fingerprint: the documented text; stable, dependent on every byte and on no path or local setting", FingerprintContract),
        ("AR-07A capacity: a catalogue that could not be backed up is never created", Capacity),
        ("AR-07A the list of catalogues: missing, damaged and newer ones are refused and never replaced", ListRefuses),
        ("AR-07A R4: the default is the catalogue only; damage never switches the media backup on; the disk is only looked at", MediaMode)
    ];

    private static string Module => At("modul");
    private static Dictionary<string, string> Captured() =>
        CatalogSnapshot.OfStore(Module).Files.ToDictionary(f => f.Path, f => f.Sha256, StringComparer.Ordinal);
    private static Dictionary<string, string> StoredFiles() => Directory.GetFiles(Managed("catalogs")).ToDictionary(p => Path.GetFileName(p), p => StrictJson.Sha256(File.ReadAllBytes(p)), StringComparer.Ordinal);
    private static bool SameFiles(Dictionary<string, string> a, Dictionary<string, string> b) => a.Count == b.Count && a.All(x => b.GetValueOrDefault(x.Key) == x.Value);
    private static void NoBackup(string expected)
    {
        try { CatalogSnapshot.OfStore(Module); }
        catch (InvalidDataException error)
        {
            Check(error.Message.Contains(expected, StringComparison.Ordinal) && error.Message == ArchivistTransfer.Refusal(Module), $"the reason: {error.Message}");
            return;
        }
        throw new InvalidOperationException("captured: " + expected);
    }

    private static void CaptureContent()
    {
        CatalogSnapshot.OfStore(Module);
        Equal("index.json", string.Join('|', StoredFiles().Keys), "a new profile has an empty list, so it can be backed up");
        var store = Store();
        var imported = StoreImport("Příbor – pohlednice");
        Store().CreateEmpty("Druhý");
        var open = Store().Commit(imported, c => { c.Root["budoucnost"] = new JsonObject { ["neznámé"] = 1.50m }; c.Items.First().Set("neznámé pole", "zůstane"); c.SetPrintSettings(LabelSettings.Default with { Width = 44 }); });
        store.Gallery = new(120, CatalogSort.NewestFirst, true);
        // Everything that belongs to this computer, to an unfinished work or can be made again.
        Directory.CreateDirectory(At("foto")); Save("foto/original.jpg", Utf8("original"));
        store.SetMediaFolder(open.Name, At("foto"));
        Check(store.SetMediaBackup(new(MediaBackupMode.CatalogOnly, At("zaloha"))), "local choice");
        Save("modul/cache/thumbs/ab/x.jpg", Utf8("nahled")); Save("modul/cache/tiles/1/1/1.png", Utf8("dlazdice"));
        File.WriteAllText(Managed("index.json.0123.tmp"), "nedokončeno");
        Check(File.Exists(open.Place.Beside("catalog.json.write.lock")) && File.Exists(At("modul", "workspace.json")), "the test has nothing to leave out");
        string before = Snapshot(Module);
        var captured = Captured();
        Check(SameFiles(StoredFiles(), captured), "exact content");
        Equal("c.catalog.json|c.catalog.json|c.import-report.json|c.source.json|index.json|preferences.json", string.Join('|', captured.Keys.Select(k => CatalogSet.Member(k) is { } m ? "c." + m.File : k).Order(StringComparer.Ordinal)), "the files");
        Equal(before, Snapshot(Module), "the backup changed something");
        string all = string.Concat(Directory.GetFiles(Managed("catalogs")).Select(File.ReadAllText));
        Check(all.Contains("neznámé pole", StringComparison.Ordinal) && all.Contains("budoucnost", StringComparison.Ordinal) && !all.Contains(JsonEncodedPath(_root), StringComparison.OrdinalIgnoreCase), "unknown properties are in, paths of this computer are not");
        foreach (string id in captured.Keys.Select(ArchivistTransfer.LogicalId)) Check(id.Length <= 64 && id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') && ArchivistTransfer.LogicalId(ArchivistTransfer.MemberName(id)) == id, id);
        foreach (string foreign in (string[])["", "Index", "index.json", "c-" + new string('A', 32) + "-catalog", "c-" + new string('a', 31) + "-catalog", "c-" + new string('a', 32) + "-jine", "../index"])
            try { ArchivistTransfer.MemberName(foreign); throw new InvalidOperationException("accepted " + foreign); } catch (InvalidDataException) { }

        static string JsonEncodedPath(string path) => path.Replace("\\", "\\\\", StringComparison.Ordinal);
    }

    private static void CaptureRefuses()
    {
        StoreImport("Dobrý");
        StoreImport("Vadný", "typical.json");
        string file = StorePath("catalog.json", "Vadný"), report = StorePath("import-report.json", "Vadný"), index = Managed("catalogs", "index.json");
        byte[] good = File.ReadAllBytes(file), proof = File.ReadAllBytes(report), list = File.ReadAllBytes(index);
        Check(Captured().Count == 7 && ArchivistTransfer.Refusal(Module) == null, "healthy");
        File.WriteAllBytes(file, good[..^20]); NoBackup("„Vadný“");
        File.WriteAllBytes(file, Utf8(Encoding.UTF8.GetString(good).Replace("\"schemaVersion\": 1", "\"schemaVersion\": 2", StringComparison.Ordinal))); NoBackup("„Vadný“");
        File.Delete(file); NoBackup("„Vadný“");
        File.WriteAllBytes(file, good);
        File.Delete(report); NoBackup("„Vadný“");
        File.WriteAllBytes(report, proof);
        File.Delete(index); NoBackup("Seznam katalogů");
        Check(!File.Exists(index), "a new empty list would hide the catalogues");
        File.WriteAllText(index, "{"); NoBackup("Seznam katalogů");
        File.WriteAllBytes(index, list);
        using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Check(ArchivistTransfer.Refusal(Module) is { } held && held.Contains("jiný program", StringComparison.Ordinal), "held by another program");
        Save("outside/kontrola.txt", Utf8("x"));
        File.Move(file, At("stranou")); Junction(file, At("outside"));
        Check(ArchivistTransfer.Refusal(Module) != null, "a link was followed");
        Directory.Delete(file); File.Move(At("stranou"), file);
        using var cancel = new CancellationTokenSource(); cancel.Cancel();
        Cancelled(() => CatalogSnapshot.OfStore(Module, cancel.Token));
        Equal(7, Captured().Count, "healthy again");
        Store().Commit(Store().Open("Vadný"), Added); // every refusal let the files go
    }

    private static void CaptureJournal()
    {
        var wait = ArchivistTransfer.JournalWait;
        try
        {
            var open = StoreImport("Přejmenovaný");
            string journal = open.Place.Beside(ImageRenameEngine.JournalFileName);
            File.WriteAllText(journal, "{}");
            ArchivistTransfer.JournalWait = TimeSpan.FromMilliseconds(300);
            NoBackup("„Přejmenovaný“ má nedokončené přejmenování");
            Store().Commit(open, Added); // a waiting backup blocks no save
            ArchivistTransfer.JournalWait = TimeSpan.FromSeconds(20);
            using var finish = new Timer(_ => File.Delete(journal), null, 400, Timeout.Infinite);
            Check(SameFiles(StoredFiles(), Captured()), "after the rename finished");
        }
        finally { ArchivistTransfer.JournalWait = wait; }
    }

    private static void CaptureConcurrency()
    {
        var open = StoreImport();
        string file = StorePath("catalog.json");
        // A save that starts during the backup waits for its end and then succeeds.
        Thread save;
        OpenCatalog? saved = null;
        using (CatalogSnapshot.Hold(Module, out var held))
        {
            save = new Thread(() => saved = Store().Commit(open, Added));
            save.Start();
            Check(!save.Join(400) && saved == null, "the save did not wait");
            Check(!Try(() => File.WriteAllText(file, "cizi")) && !Try(() => File.Delete(file)), "the content changed under the backup");
            foreach (var f in held.Files)
                Check(StrictJson.Sha256(File.ReadAllBytes(Managed("catalogs", f.Path))) == f.Sha256, f.Id);
        }
        Check(save.Join(20_000) && saved != null && Titles() == 1, "the save was lost");
        // When the backup takes too long, the save says so and the draft stays with the user.
        var wait = StoreTurn.Wait;
        try
        {
            StoreTurn.Wait = TimeSpan.FromMilliseconds(100);
            using (CatalogSnapshot.Hold(Module, out _)) Refused("saveFailed", () => Store().Commit(saved!, Added));
        }
        finally { StoreTurn.Wait = wait; }
        // Saves, new catalogues and backups at once: each backup is exactly one state that was saved.
        var states = new HashSet<string>(StringComparer.Ordinal) { StrictJson.Sha256(CatalogBytes()) };
        bool stop = false;
        Exception? failed = null;
        var writer = new Thread(() =>
        {
            try
            {
                for (int i = 0; i < 25; i++)
                {
                    saved = Store().Commit(saved!, c => c.Items.First().Set("title", "stav " + i));
                    lock (states) states.Add(saved.Hashes["catalog.json"]);
                    if (i % 10 == 0) Store().CreateEmpty("Další " + i);
                    Thread.Sleep(5);
                }
            }
            catch (Exception error) { failed = error; }
            finally { Volatile.Write(ref stop, true); }
        });
        var seen = new List<string>();
        writer.Start();
        string id = open.Id;
        while (!Volatile.Read(ref stop)) seen.Add(CatalogSnapshot.OfStore(Module).Files.Single(f => f.Id == $"c-{id}-catalog").Sha256);
        writer.Join();
        if (failed != null) throw new InvalidOperationException("a save failed during a backup", failed);
        Check(seen.Count > 2 && seen.All(states.Contains), $"{seen.Count} backups, a state that nobody saved");
        Equal(0, Directory.GetFiles(Managed(), "*.tmp").Length, "left behind");

        int Titles() => Store().Open("Katalog").Catalog.Items.Count(i => i.Title == "jednou");
    }

    private static void FingerprintContract()
    {
        var open = StoreImport();
        var first = CatalogSnapshot.OfStore(Module);
        // Made again only from the documented text and the files on the disk.
        var lines = Directory.GetFiles(Managed("catalogs")).Select(p => (Name: Path.GetFileName(p), Bytes: File.ReadAllBytes(p)))
            .Select(f => (Id: f.Name == "index.json" ? "index" : f.Name[..34] + f.Name[35..] switch { "catalog.json" => "-catalog", "source.json" => "-source", _ => "-report" }, f.Name, f.Bytes))
            .OrderBy(f => f.Id, StringComparer.Ordinal).Select(f => $"{f.Id} {f.Name} {f.Bytes.Length} {Convert.ToHexStringLower(SHA256.HashData(f.Bytes))}\n");
        Equal(Convert.ToHexStringLower(SHA256.HashData(Utf8("radimnexus.archivist.snapshot/1\npayload 1\n" + string.Concat(lines)))), first.Fingerprint, "the documented text");
        Equal(open.Id, string.Join('|', first.CatalogIds), "the catalogue");
        // What is not the content does not matter.
        string file = StorePath("catalog.json");
        byte[] original = CatalogBytes();
        File.SetLastWriteTimeUtc(file, DateTime.UnixEpoch);
        Directory.CreateDirectory(At("foto")); Store().SetMediaFolder("Katalog", At("foto")); Store().Open("Katalog");
        Check(Store().SetMediaBackup(new(MediaBackupMode.CatalogAndMedia, At("zaloha"))), "the mode");
        Equal(first.Fingerprint, CatalogSnapshot.OfStore(Module).Fingerprint, "times and local settings");
        // Every change of the content does, and the same content has the same one again.
        var known = new HashSet<string>(StringComparer.Ordinal) { first.Fingerprint };
        void Changed(string what) => Check(known.Add(CatalogSnapshot.OfStore(Module).Fingerprint), what);
        File.WriteAllBytes(file, [.. original, (byte)'\n']); Changed("only a blank at the end");
        File.WriteAllBytes(file, original);
        Equal(first.Fingerprint, CatalogSnapshot.OfStore(Module).Fingerprint, "back");
        Store().Commit(open, c => c.Items.First().Set("title", "jiný")); Changed("a title");
        Store().Gallery = new(120, CatalogSort.Id, false); Changed("portable settings");
        Store().CreateEmpty("Nový"); Changed("another catalogue");
        Equal(2, CatalogSnapshot.OfStore(Module).CatalogIds.Count, "both catalogues");
    }

    private static void Capacity()
    {
        string source = Save("in/a.json", Fixture("typical.json"));
        var plan = ImportPlan.Create(CatalogFolder.ReadSource(source));
        for (int i = 0; i < 20; i++) Store().Import(source, plan, plan.Id, "Import " + i);
        string before = Snapshot(Managed("catalogs"));
        Refused("tooMany", () => Store().Import(source, plan, plan.Id, "Import 20"));
        Equal(before, Snapshot(Managed("catalogs")), "a refused catalogue left something");
        Store().CreateEmpty("Poslední");
        Store().CreateEmpty("Opravdu poslední");
        Refused("tooMany", () => Store().CreateEmpty("Už ne"));
        Store().Gallery = new(120, CatalogSort.Id, false);
        Equal((CatalogSet.MemberLimit, 22, 0), (Captured().Count, Store().Names().Count, Store().Unfinished), "the full store can be backed up");
    }

    private static void ListRefuses()
    {
        StoreImport();
        string index = Managed("catalogs", "index.json"), id = Store().Open("Katalog").Id;
        byte[] good = File.ReadAllBytes(index);
        string Entry(string i, string name) => $$"""{"id":"{{i}}","name":"{{name}}"}""";
        string List(string entries, string version = "1") => $$"""{"format":"radimnexus.archivist.catalogs","version":{{version}},"catalogs":[{{entries}}]}""";
        foreach (var (code, content) in new[]
        {
            ("storeDamaged", "{"), ("storeDamaged", "[]"), ("storeDamaged", List("5")), ("storeDamaged", List(Entry("1", "A"))), ("storeDamaged", List(Entry(id, "../A"))),
            ("storeDamaged", List(Entry(id, "A") + "," + Entry(id, "B"))), ("storeDamaged", List(Entry(id, "A") + "," + Entry(new string('b', 32), "a"))), ("storeDamaged", List("", "0")), ("newerSchema", List("", "2"))
        })
        {
            File.WriteAllText(index, content);
            string before = Snapshot(Managed("catalogs"));
            Refused(code, () => Store().Open("Katalog"));
            Refused(code, () => Store().CreateEmpty("Jiný"));
            Check(Store().Names().Count == 0 && Store().Problem != null && Store().NameProblem("Jiný") != null, "the reason is told: " + content);
            Store().Gallery = new(120, CatalogSort.Id, false);
            Equal(before, Snapshot(Managed("catalogs")), "a refused list was changed: " + content);
        }
        File.Delete(index);
        Refused("storeDamaged", () => Store().CreateEmpty("Jiný"));
        Check(!File.Exists(index), "started over");
        // Unknown members of the list survive a new catalogue.
        File.WriteAllText(index, List($$"""{"id":"{{id}}","name":"Katalog","budoucnost":1}""")[..^1] + ",\"jiné\":{\"a\":1}}");
        Store().CreateEmpty("Jiný");
        Check(File.ReadAllText(index) is var text && text.Contains("budoucnost", StringComparison.Ordinal) && text.Contains("\"a\": 1", StringComparison.Ordinal), "unknown members");
        File.WriteAllBytes(index, good);
        Equal(1, Store().Unfinished, "the file without its name");
        Check(Store().Problem == null && Store().Open("Katalog").Id == id, "healthy again");
    }

    private static void MediaMode()
    {
        var store = Store();
        Equal(MediaBackupSettings.Default, store.MediaBackup, "a new profile"); Equal(MediaBackupMode.CatalogOnly, store.MediaBackup.Mode, "mode C");
        var nothing = store.Survey();
        Check(nothing == new StoreSurvey(0, 0, 0, 0, null) && !Directory.Exists(Module), "looking created something");
        var chosen = new MediaBackupSettings(MediaBackupMode.CatalogAndMedia, At("zaloha"));
        Check(store.SetMediaBackup(chosen), "stored"); Equal(chosen, Store().MediaBackup, "after a restart");
        Check(!Directory.Exists(At("zaloha")), "choosing a mode must copy and create nothing");
        Check(store.SetMediaBackup(chosen with { Mode = MediaBackupMode.CatalogOnly }) && Store().MediaBackup == new MediaBackupSettings(MediaBackupMode.CatalogOnly, At("zaloha")), "the folder is kept for a return to B");
        foreach (var wrong in (MediaBackupSettings[])[new(MediaBackupMode.CatalogAndMedia, null), new(MediaBackupMode.CatalogAndMedia, "zaloha"), new((MediaBackupMode)7, At("zaloha"))])
            try { store.SetMediaBackup(wrong); throw new InvalidOperationException("accepted"); } catch (ArgumentException) { }
        foreach (string damaged in (string[])["{", "[]", """{"mediaBackup":5}""", """{"mediaBackup":{"mode":"catalogAndMedia"}}""", """{"mediaBackup":{"mode":"B","folder":"C:\\x"}}""", """{"mediaBackup":{"mode":"catalogAndMedia","folder":"x"}}""", """{"mediaBackup":{"mode":true,"folder":"C:\\x"}}"""])
        {
            File.WriteAllText(At("modul", "workspace.json"), damaged);
            Equal(MediaBackupMode.CatalogOnly, Store().MediaBackup.Mode, damaged);
        }
        Store().CreateEmpty("A");
        Save("modul/cache/thumbs/ab/x.jpg", new byte[3000]);
        Save("outside/velky.bin", new byte[9000]); Directory.CreateDirectory(At("modul", "cache", "tiles")); Junction(At("modul", "cache", "tiles", "odkaz"), At("outside"));
        string before = Snapshot(Module);
        var found = Store().Survey();
        Check(found is { Catalogs: 1, ThumbnailBytes: 3000, MapTileBytes: 0, Problem: null } && found.CatalogBytes == Directory.GetFiles(Managed("catalogs")).Sum(f => new FileInfo(f).Length), found.ToString());
        Equal(before, Snapshot(Module), "only looks");
    }
}
