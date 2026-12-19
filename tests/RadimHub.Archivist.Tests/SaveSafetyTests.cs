using RadimHub.Archivist;

/// <summary>Regressions of the independent review of AR-04: RV-02 the safety of a save, RV-03 the recognition of an outside change.</summary>
internal static partial class Program
{
    private static (string, Action)[] SaveSafetyTests =>
    [
        ("AR04-RV-02 the prepared file cannot be damaged or exchanged before it replaces the catalogue", StagingIsHeld),
        ("AR04-RV-02 a late change of the catalogue: written, replaced, removed and redirected; the foreign file survives", LateCatalogChange),
        ("AR04-RV-02 the source and the report cannot change during the save; evidence that appears is refused", EvidenceIsHeld),
        ("AR04-RV-02 the catalogue folder and the lock file are not followed behind a link", FolderAndLock),
        ("AR04-RV-02 a new catalogue creates nothing behind a redirected data folder", RootBehindLink),
        ("AR04-RV-02 the last moment: a name exchanged right before the replacement is reported, not called a success", LastMoment),
        ("AR04-RV-02 after the replacement a cancellation is too late and a failure says that the file exists", AfterReplacement),
        ("AR04-RV-02 a commit changes only its own copy; every failure keeps the opened catalogue usable", CommitKeepsState),
        ("AR04-RV-02 eight commits at once: one wins, after reopening every change gets in", ConcurrentCommits),
        ("AR04-RV-03 a change with the same length and time, in the evidence alone or through a link is found", OutsideContent)
    ];

    private static bool Try(Action attack) { try { attack(); return true; } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; } }
    private static string Titled(OpenCatalog open) => open.Catalog.Items.First().Title;
    private static string[] Leftovers(string name = "Katalog") => Directory.GetFiles(At("modul", "catalogs", name), "*.tmp");

    /// <summary>Runs an attack at one step of a save and returns whether the attack was possible and how the save ended.</summary>
    private static (bool Attacked, Exception? Error, OpenCatalog Mine) SaveUnder(string at, Action<string> attack, string name = "Katalog")
    {
        var mine = Store().Open(name);
        mine.Catalog.Items.First().Set("title", "moje změna");
        bool attacked = false, once = false;
        var error = Caught(() => Store(new(Step: (step, path) => { if (step == at && !once) { once = true; attacked = Try(() => attack(path)); } })).Save(mine));
        Check(once, at + ": the step was not reached");
        return (attacked, error, mine);
    }

    private static void StagingIsHeld()
    {
        StoreImport();
        byte[] original = CatalogBytes();
        foreach (string step in (string[])["staged", "save", "replace"])
            foreach (var (what, attack) in new (string, Action<string>)[]
            {
                ("written", p => File.WriteAllText(p, "cizi")), ("deleted", File.Delete), ("renamed", p => File.Move(p, p + ".jinam")),
                ("exchanged", p => { File.Delete(p); File.WriteAllText(p, "cizi"); })
            })
            {
                var (attacked, error, _) = SaveUnder(step, _ => attack(Leftovers().Single()));
                Check(!attacked && error == null, $"{step}/{what}: attacked={attacked}, {error?.Message}");
                Equal("moje změna", Titled(Store().Open("Katalog")), what);
                Equal(0, Leftovers().Length, "left behind");
                File.WriteAllBytes(StorePath("catalog.json"), original);
            }
    }

    private static void LateCatalogChange()
    {
        StoreImport();
        Save("outside/kontrola.txt", Utf8("kontrola"));
        string outside = Snapshot(At("outside")), file = StorePath("catalog.json");
        byte[] original = CatalogBytes(), theirs = [.. original, (byte)'\n'];
        // Writing in place is not possible while the file is being replaced.
        var (attacked, error, _) = SaveUnder("save", _ => File.WriteAllBytes(file, theirs));
        Check(!attacked && error == null && Titled(Store().Open("Katalog")) == "moje změna", "written in place");
        File.WriteAllBytes(file, original);
        // A foreign file under the name, as most editors save.
        (attacked, error, var mine) = SaveUnder("save", _ => { File.WriteAllBytes(file + ".cizi", theirs); File.Delete(file); File.Move(file + ".cizi", file); });
        Check(attacked && error is MigrationException { Code: "changedOutside", Published: false }, "replaced: " + error);
        Check(theirs.AsSpan().SequenceEqual(CatalogBytes()) && Leftovers().Length == 0 && Titled(mine) == "moje změna", "their change or my work was lost");
        // Even the same bytes in another file are refused at this moment; a second attempt accepts them.
        File.WriteAllBytes(file, original);
        (attacked, error, mine) = SaveUnder("save", _ => { File.Move(file, file + ".puvodni"); File.WriteAllBytes(file, original); });
        Check(attacked && error is MigrationException { Code: "changedOutside" }, "same bytes: " + error);
        Store().Save(mine);
        File.Delete(file + ".puvodni"); File.WriteAllBytes(file, original);
        (attacked, error, _) = SaveUnder("save", _ => File.Delete(file));
        Check(attacked && error is MigrationException { Code: "catalogMissing" } && !File.Exists(file), "a deleted catalogue came back: " + error);
        File.WriteAllBytes(file, original);
        (attacked, error, _) = SaveUnder("save", _ => { File.Move(file, file + ".puvodni"); Junction(file, At("outside")); });
        Check(attacked && error is MigrationException { Code: "pathRefused" }, "redirected: " + error);
        Equal(outside, Snapshot(At("outside")), "written behind the link");
        Directory.Delete(file); File.Move(file + ".puvodni", file);
        Check(original.AsSpan().SequenceEqual(CatalogBytes()) && Leftovers().Length == 0, "the original");
    }

    private static void EvidenceIsHeld()
    {
        StoreImport();
        foreach (string name in (string[])["source.json", "import-report.json"])
            foreach (string step in (string[])["staged", "save", "replace"])
            {
                string path = StorePath(name), sha = StrictJson.Sha256(File.ReadAllBytes(path));
                foreach (var attack in (Action[])[() => File.AppendAllText(path, " "), () => File.Delete(path), () => File.Move(path, path + ".x")])
                {
                    var (attacked, error, _) = SaveUnder(step, _ => attack());
                    Check(!attacked && error == null, $"{name}/{step}: attacked={attacked}, {error?.Message}");
                    Equal(sha, StrictJson.Sha256(File.ReadAllBytes(path)), name);
                }
            }
        Store().CreateEmpty("Prazdny");
        byte[] empty = File.ReadAllBytes(StorePath("catalog.json", "Prazdny"));
        foreach (string name in (string[])["source.json", "import-report.json"])
        {
            var open = Store().Open("Prazdny");
            Refused("changedOutside", () => Store(new(Step: (step, _) => { if (step == "save") File.WriteAllText(StorePath(name, "Prazdny"), "{}"); })).Save(open));
            Check(empty.AsSpan().SequenceEqual(File.ReadAllBytes(StorePath("catalog.json", "Prazdny"))) && File.ReadAllText(StorePath(name, "Prazdny")) == "{}" && Leftovers("Prazdny").Length == 0, name);
            File.Delete(StorePath(name, "Prazdny"));
        }
    }

    private static void FolderAndLock()
    {
        StoreImport();
        Save("outside/catalog.json", Utf8("cizi"));
        string outside = Snapshot(At("outside")), folder = At("modul", "catalogs", "Katalog");
        foreach (string step in (string[])["staged", "save", "replace"])
            foreach (string place in (string[])[folder, At("modul", "catalogs"), At("modul")])
            {
                bool swapped = true;
                var (_, error, _) = SaveUnder(step, _ => swapped = Swap(place, At("outside")));
                Check(!swapped && error == null, $"{step}: {Path.GetFileName(place)} was exchanged during the save: {error}");
            }
        // Before the save the folder can be exchanged, so the save must find it out by itself.
        var mine = Store().Open("Katalog");
        mine.Catalog.Items.First().Set("title", "za odkaz");
        Check(Swap(folder, At("outside")), "swap");
        Refused("pathRefused", () => Store().Save(mine));
        Refused("pathRefused", () => Store().Commit(mine, _ => { }));
        Directory.Delete(folder); Directory.Move(folder + ".puvodni", folder);
        string lockFile = StorePath("catalog.json.write.lock");
        File.Delete(lockFile);
        Junction(lockFile, At("outside"));
        Refused("pathRefused", () => Store().Save(mine));
        Directory.Delete(lockFile);
        // A cooperating writer holds the same lock as DocumentFile.
        using (new RadimHub.Storage.DocumentFile(StorePath("catalog.json")).AcquireWriter()) Refused("saveFailed", () => Store().Save(mine));
        Equal(outside, Snapshot(At("outside")), "outside");
        Store().Save(mine);
        Equal("za odkaz", Titled(Store().Open("Katalog")), "saved at last");
    }

    private static void RootBehindLink()
    {
        Save("outside/kontrola.txt", Utf8("kontrola"));
        Directory.CreateDirectory(At("outside", "modul2"));
        string outside = Snapshot(At("outside"));
        Junction(At("modul"), At("outside"));
        Refused("pathRefused", () => Store().CreateEmpty("Katalog"));
        Refused("pathRefused", () => new CatalogStore(At("modul", "modul2", "hloubeji")).CreateEmpty("Katalog"));
        Directory.Delete(At("modul"));
        Directory.CreateDirectory(At("modul"));
        Junction(At("modul", "catalogs"), At("outside"));
        Refused("pathRefused", () => Store().CreateEmpty("Katalog"));
        string source = Save("in/a.json", Fixture("typical.json"));
        var plan = ImportPlan.Create(CatalogFolder.ReadSource(source));
        Refused("pathRefused", () => Store().Import(source, plan, plan.Id, "Katalog"));
        Equal(outside, Snapshot(At("outside")), "something was created behind the link");
        Directory.Delete(At("modul", "catalogs"));
        Equal("Katalog", new CatalogStore(At("modul", "hluboko", "jeste")).CreateEmpty("Katalog").Name, "missing levels of an ordinary path are created");
    }

    private static void LastMoment()
    {
        StoreImport();
        Save("outside/kontrola.txt", Utf8("kontrola"));
        string outside = Snapshot(At("outside")), file = StorePath("catalog.json");
        byte[] original = CatalogBytes();
        // The documented remaining window: a program without respect for the lock exchanges the name after the last comparison.
        var (attacked, error, _) = SaveUnder("replace", _ => { File.Move(file, file + ".puvodni"); File.WriteAllText(file, "cizi"); });
        Check(attacked && error is MigrationException { Code: "verifyFailed", Published: true }, "not reported: " + error);
        Check(original.AsSpan().SequenceEqual(File.ReadAllBytes(file + ".puvodni")) && Titled(Store().Open("Katalog")) == "moje změna", "the file is whole and the original was not destroyed here");
        File.WriteAllBytes(file, original); File.Delete(file + ".puvodni");
        (attacked, error, _) = SaveUnder("replace", _ => { File.Move(file, file + ".puvodni"); Junction(file, At("outside")); });
        Check(attacked && error is MigrationException, "a link in the last moment: " + error);
        Equal(outside, Snapshot(At("outside")), "outside");
    }

    private static void AfterReplacement()
    {
        StoreImport();
        var open = Store().Open("Katalog");
        using (var cancel = new CancellationTokenSource())
        {
            var saved = Store(new(Step: (step, _) => { if (step == "saved") cancel.Cancel(); })).Commit(open, c => c.Items.First().Set("title", "po zrušení"), cancel.Token);
            Check(cancel.IsCancellationRequested && Titled(saved) == "po zrušení" && Titled(Store().Open("Katalog")) == "po zrušení", "the change was already done");
            open = saved;
        }
        var error = Caught(() => Store(new(Step: (step, _) => { if (step == "saved") throw new IOException("simulated"); })).Commit(open, c => c.Items.First().Set("title", "bez kontroly")));
        Check(error is MigrationException { Code: "verifyFailed", Published: true } && error.Message.Contains("byl uložen", StringComparison.Ordinal), "message: " + error);
        Equal("bez kontroly", Titled(Store().Open("Katalog")), "the file exists");
        Refused("changedOutside", () => Store().Commit(open, _ => { }));
    }

    private static void CommitKeepsState()
    {
        StoreImport();
        var open = Store().Open("Katalog");
        byte[] before = CatalogBytes(), held = open.Catalog.ToBytes();
        void Change(NativeCatalog catalog) => catalog.Items.First().Set("title", "nove");
        using (var cancel = new CancellationTokenSource())
            foreach (string at in (string[])["read", "staged", "save", "replace"])
            {
                using var stop = new CancellationTokenSource();
                if (at != "replace") Cancelled(() => Store(new(Step: (step, _) => { if (step == at) stop.Cancel(); })).Commit(open, Change, stop.Token));
                Refused("saveFailed", () => Store(new(Step: (step, _) => { if (step == at) throw new IOException("simulated"); })).Commit(open, Change));
            }
        Refused("noSpace", () => Store(new(FreeSpace: _ => 1000)).Commit(open, Change));
        Refused("writeBlocked", () => Store(gate: () => throw new IOException("restore")).Commit(open, Change));
        Refused("evidenceChanged", () => Store().Commit(open, c => c.SetAside.Clear()));
        Refused("invalidNative", () => Store().Commit(open, c => c.Records[0]!.AsObject().Remove("id")));
        Check(CaughtAny(() => Store().Commit(open, _ => throw new InvalidOperationException("change"))) is InvalidOperationException, "a failing change");
        Check(before.AsSpan().SequenceEqual(CatalogBytes()) && held.AsSpan().SequenceEqual(open.Catalog.ToBytes()) && Leftovers().Length == 0, "something changed");
        var saved = Store().Commit(open, Change);
        Check(Titled(saved) == "nove" && Titled(open) != "nove" && saved.Origin == CatalogOrigin.Edited && saved.Catalog.ToBytes().AsSpan().SequenceEqual(CatalogBytes()), "saved");
        Equal(OutsideState.Same, Store().CheckOutside(saved), "the returned catalogue is the one on the disk");
        Equal(OutsideState.Changed, Store().CheckOutside(open), "the older one is not");
    }

    private static void ConcurrentCommits()
    {
        StoreImport(fixture: "typical.json");
        var opened = Enumerable.Range(0, 8).Select(_ => Store().Open("Katalog")).ToArray();
        string[] first = new string[8];
        using var start = new Barrier(8);
        Parallel(i =>
        {
            start.SignalAndWait();
            try { Store().Commit(opened[i], c => c.Records[0]!["zapis" + i] = i); first[i] = "saved"; } catch (MigrationException error) { first[i] = error.Code; }
            while (first[i] != "saved")
                try { Store().Commit(Store().Open("Katalog"), c => c.Records[0]!["zapis" + i] = i); first[i] += "+"; break; }
                catch (MigrationException error) when (error.Code is "changedOutside" or "saveFailed" or "catalogBusy") { Thread.Sleep(1); }
        });
        Check(first.Count(f => f == "saved") == 1 && first.All(f => f is "saved" or "changedOutside+" or "saveFailed+" or "catalogBusy+"), string.Join(' ', first));
        var record = Store().Open("Katalog").Catalog.Records[0]!;
        Check(Enumerable.Range(0, 8).All(i => (int?)record["zapis" + i] == i), "a change was lost");
        Equal(0, Leftovers().Length, "left behind");

        static void Parallel(Action<int> work)
        {
            var threads = Enumerable.Range(0, 8).Select(i => new Thread(() => work(i))).ToArray();
            foreach (var thread in threads) thread.Start();
            foreach (var thread in threads) thread.Join();
        }
    }

    private static void OutsideContent()
    {
        var open = StoreImport();
        Save("outside/kontrola.txt", Utf8("kontrola"));
        OutsideState State() => Store().CheckOutside(open);
        Equal(OutsideState.Same, State(), "unchanged");
        foreach (string name in (string[])["catalog.json", "source.json", "import-report.json"])
        {
            string path = StorePath(name);
            byte[] original = File.ReadAllBytes(path), other = [.. original];
            var time = File.GetLastWriteTimeUtc(path);
            // One letter changed, the same length, the time put back.
            other[^3] ^= 1;
            File.WriteAllBytes(path, other); File.SetLastWriteTimeUtc(path, time);
            Check(new FileInfo(path).Length == original.Length && File.GetLastWriteTimeUtc(path) == time, "the test changed the metadata");
            Equal(OutsideState.Changed, State(), name + ": same length and time");
            File.WriteAllBytes(path, original);
            Equal(OutsideState.Same, State(), name + ": the original content again");
            File.Move(path, path + ".x"); File.WriteAllBytes(path, original);
            Equal(OutsideState.Same, State(), name + ": the same bytes in another ordinary file");
            File.Delete(path);
            Equal(OutsideState.Changed, State(), name + ": missing");
            Junction(path, At("outside"));
            Equal(OutsideState.Changed, State(), name + ": a link");
            Directory.Delete(path); File.Move(path + ".x", path);
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Equal(OutsideState.Busy, State(), name + ": held by another program");
        }
        var empty = Store().CreateEmpty("Prazdny");
        File.WriteAllText(StorePath("import-report.json", "Prazdny"), "{}");
        Equal(OutsideState.Changed, Store().CheckOutside(empty), "evidence appeared");
        using var cancel = new CancellationTokenSource(); cancel.Cancel();
        Cancelled(() => Store().CheckOutside(open, cancel.Token));
        Check(Swap(open.Folder, At("outside")), "swap");
        Equal(OutsideState.Changed, State(), "the folder is a link");
    }
}
