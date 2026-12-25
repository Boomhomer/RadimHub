using RadimHub.Archivist;

/// <summary>AR-07B, B-06: the restore of the originals into new folders and its connection with restored catalogues.</summary>
internal static partial class Program
{
    private static (string, Action)[] MediaRestoreTests =>
    [
        ("AR-07B restore: an old version into a new folder with its names, contents and times; the sources stay", RestoreOldVersion),
        ("AR-07B restore: nested roots make one tree, separate ones their own; the same name and content in more places", RestoreTrees),
        ("AR-07B restore: refused targets: not empty, missing, used, overlapping, linked, on a network, not all of them", RestoreRefusedTargets),
        ("AR-07B restore: a target changed or filled after the preview is refused before the first byte", RestoreChangedTarget),
        ("AR-07B restore: too little space before and during, an unknown one needs a confirmation", RestoreSpaceRules),
        ("AR-07B restore: a missing, shortened or silently damaged object never gives a restored file", RestoreDamagedObject),
        ("AR-07B restore: a stranger's file is reported and kept, a colliding one stops before anything is overwritten", RestoreForeignFiles),
        ("AR-07B restore: a cancellation cleans up; a failure can be finished or cleaned up, also after a restart", RestoreInterrupted),
        ("AR-07B restore: more targets: an interruption between them is finished or left with a clear mark", RestoreHalfPublished),
        ("AR-07B restore: an incomplete backup gives what it has, names the rest and is never coordinated", RestoreIncomplete),
        ("AR-07B coordinated: only a matching archive and no journal; connected after the catalogues and a confirmation", RestoreCoordinated),
        ("AR-07B coordinated: damaged restored files and other catalogues are not connected; it can be given up", RestoreNotConnected)
    ];

    private static string New(string folder) => Directory.CreateDirectory(At(folder)).FullName;
    private static Dictionary<string, string> Into(MediaSnapshot snapshot, string folder) => snapshot.Trees.ToDictionary(t => t.Id, t => New(folder + "/" + t.Id));
    private static MediaRestorePlan PlanRestore(Album album, MediaSnapshot snapshot, Dictionary<string, string> targets, string? archive = null, MediaHooks? hooks = null) => MediaRestore.Prepare(album.Store, album.Repository, snapshot.Id, targets, archive, hooks);
    private static MediaRestoreResult Restore(Album album, MediaRestorePlan plan, MediaHooks? hooks = null, bool accept = false, CancellationToken token = default) => MediaRestore.Run(album.Store, plan, plan.Id, accept, hooks, null, token);
    private static MediaHooks FailAt(string step, Func<Exception> error, int time = 1) { int met = 0; return new(Step: (at, _) => { if (at == step && ++met == time) throw error(); }); }

    /// <summary>Relative path, content and time of each file.</summary>
    private static string Contents(string folder) => string.Join('|', Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(f => $"{Path.GetRelativePath(folder, f)}={File.ReadAllText(f)}@{File.GetLastWriteTimeUtc(f).Ticks}"));

    private static void RestoreOldVersion()
    {
        var album = new Album();
        Put("foto/a.jpg", "první"); Put("foto/pod/Příliš žluťoučký.jpg", "kůň"); Put("foto/prázdný.jpg", ""); Put("foto/smazaný.jpg", "smazaný"); New("foto/prázdná složka");
        int i = 0;
        foreach (string file in Directory.GetFiles(At("foto"), "*", SearchOption.AllDirectories)) File.SetLastWriteTimeUtc(file, new DateTime(1999, 12, 31, 23, 59, 58, DateTimeKind.Utc).AddTicks(7654321).AddDays(i++));
        album.Catalog("K", "foto", "a.jpg");
        string old = Contents(At("foto"));
        var first = album.Backup().Snapshot;
        File.WriteAllText(At("foto", "a.jpg"), "druhý"); File.Delete(At("foto", "smazaný.jpg"));
        album.Backup();
        string sources = Snapshot(At("foto")), repository = Snapshot(album.Repository);

        var targets = Into(first, "obnova");
        var plan = PlanRestore(album, first, targets);
        Check(plan is { Coordinated: false, SpaceUnknown: false } && plan.Targets.Single() is { Files: 4 } one && one.Bytes == first.Bytes && plan.Space.Single().Needed > first.Bytes, "the preview");
        Check(!Directory.EnumerateFileSystemEntries(targets["r1"]).Any(), "the preview wrote something");
        Refused("planMismatch", () => MediaRestore.Run(album.Store, plan, "", false));
        var result = Restore(album, plan);
        Equal(old, Contents(targets["r1"]), "the old version with names, contents and times to 100 ns");
        Check(result is { Files: 4, InexactTimes: 0, Foreign.Count: 0, Coordinated: false } && MediaRestore.Pending(album.Store) == null, "the result");
        Check(Directory.GetFileSystemEntries(targets["r1"]).Length == 4, "a working folder is left");
        Equal((sources, repository), (Snapshot(At("foto")), Snapshot(album.Repository)), "the originals and the repository");
        Equal(At("foto"), album.Store.MediaFolder("K"), "no catalogue uses the restored folder by itself");
        Refused("targetNotEmpty", () => PlanRestore(album, first, targets));
    }

    private static void RestoreTrees()
    {
        var album = new Album();
        Put("foto/a.jpg", "A"); Put("foto/dopisy/a.jpg", "dopis"); Put("foto/dopisy/staré/a.jpg", "A"); Put("jinde/a.jpg", "A"); New("foto/nové");
        album.Catalog("Vše", "foto", "a.jpg"); album.Catalog("Dopisy", "foto/dopisy", "staré/a.jpg"); album.Catalog("Nové", "foto/nové"); album.Catalog("Jiná", "jinde", "a.jpg");
        var snapshot = album.Backup().Snapshot;
        var targets = Into(snapshot, "obnova");
        Equal(2, targets.Count, "one target for a tree");
        Refused("targetMissing", () => PlanRestore(album, snapshot, targets.Take(1).ToDictionary()));
        var plan = PlanRestore(album, snapshot, targets);
        Equal(1, plan.Space.Count, "two targets on one drive are added up");
        Equal(4, Restore(album, plan).Files, "files");
        string Of(string catalog) { var (tree, folder) = snapshot.Place(snapshot.Catalogs.Single(c => c.Name == catalog).Root!); return Path.Combine(targets[tree], folder.Replace('/', '\\')); }
        Equal(Contents(At("foto")), Contents(Of("Vše")), "the outer tree with the nested ones");
        Equal(Contents(At("jinde")), Contents(Of("Jiná")), "the other one");
        Equal("dopis", File.ReadAllText(Path.Combine(Of("Dopisy"), "a.jpg")), "a nested folder is a subfolder");
        Check(Directory.Exists(Of("Nové")), "an empty nested folder exists, so a catalogue can use it");
    }

    private static void RestoreRefusedTargets()
    {
        var album = new Album();
        Put("foto/a.jpg", "A"); Put("jinde/a.jpg", "B");
        album.Catalog("K", "foto", "a.jpg"); album.Catalog("L", "jinde", "a.jpg");
        var snapshot = album.Backup().Snapshot;
        string[] trees = [.. snapshot.Trees.Select(t => t.Id)];
        void Bad(string code, string first, string? second = null) => Refused(code, () => PlanRestore(album, snapshot, new() { [trees[0]] = first, [trees[1]] = second ?? New("druhy") }));
        Put("plny/desktop.ini", "x"); Bad("targetNotEmpty", At("plny"));
        New("jen slozka/uvnitr"); Bad("targetNotEmpty", At("jen slozka"));
        Bad("targetMissing", At("neexistuje"));
        Bad("overlap", New("foto/obnova")); Directory.Delete(At("foto", "obnova"));
        Bad("overlap", New("uloziste/obnova")); Directory.Delete(At("uloziste", "obnova"));
        Bad("overlap", New("modul/obnova")); Directory.Delete(At("modul", "obnova"));
        Bad("overlap", New("stejna"), At("stejna"));
        Bad("targetNotEmpty", New("vnejsi"), New("vnejsi/vnitrni"));
        Bad("targetRefused", @"\\localhost\neexistuje\x");
        New("skutecna/pod"); Junction(At("odkaz"), At("skutecna")); Bad("targetRefused", At("odkaz")); Bad("targetRefused", At("odkaz", "pod"));
        Check(MediaRestore.Pending(album.Store) == null && Contents(At("foto")).StartsWith("a.jpg=A", StringComparison.Ordinal), "a refusal left something");
    }

    private static void RestoreChangedTarget()
    {
        var album = new Album();
        Put("foto/a.jpg", "A"); album.Catalog("K", "foto", "a.jpg");
        var snapshot = album.Backup().Snapshot;
        var plan = PlanRestore(album, snapshot, Into(snapshot, "obnova"));
        Put("obnova/r1/cizí.txt", "x");
        Refused("targetNotEmpty", () => Restore(album, plan));
        File.Delete(At("obnova", "r1", "cizí.txt"));
        Directory.Move(At("obnova", "r1"), At("obnova", "bývalá")); New("obnova/r1");
        Refused("targetChanged", () => Restore(album, plan)); // the same path, another folder
        Directory.Delete(At("obnova", "r1")); Junction(At("obnova", "r1"), At("obnova", "bývalá"));
        Refused("targetRefused", () => Restore(album, plan));
        Directory.Delete(At("obnova", "r1")); Directory.Move(At("obnova", "bývalá"), At("obnova", "r1"));
        Check(!Directory.EnumerateFileSystemEntries(At("obnova", "r1")).Any() && MediaRestore.Pending(album.Store) == null, "something was written");
        Restore(album, plan);
        Equal(Contents(At("foto")), Contents(At("obnova", "r1")), "the confirmed folder is back");
    }

    private static void RestoreSpaceRules()
    {
        var album = new Album();
        Put("foto/a.jpg", new string('A', 5000)); Put("foto/b.jpg", "B"); album.Catalog("K", "foto", "a.jpg");
        var snapshot = album.Backup().Snapshot;
        var targets = Into(snapshot, "obnova");
        Refused("noSpace", () => PlanRestore(album, snapshot, targets, hooks: new(Free: _ => 10)));
        var unknown = PlanRestore(album, snapshot, targets, hooks: new(Free: _ => null));
        Check(unknown.SpaceUnknown, "unknown");
        Refused("spaceUnknown", () => Restore(album, unknown, new(Free: _ => null)));
        // It went between the preview and the start, and then in the middle of the writing.
        Refused("noSpace", () => Restore(album, PlanRestore(album, snapshot, targets), new(Free: _ => 10)));
        Equal(null, MediaRestore.Pending(album.Store), "nothing was started");
        var plan = PlanRestore(album, snapshot, targets);
        Refused("noSpace", () => Restore(album, plan, FailAt("restoreWrite", () => new IOException("plno", unchecked((int)0x80070070)), 2)));
        Check(MediaRestore.Pending(album.Store)!.Stage == MediaRestoreStage.Writing && !File.Exists(Path.Combine(targets["r1"], "a.jpg")), "an unfinished restore looks finished");
        Refused("restorePending", () => PlanRestore(album, snapshot, Into(snapshot, "jina")));
        Equal(2, MediaRestore.Finish(album.Store).Files, "finished after the space was made");
        Equal(Contents(At("foto")), Contents(targets["r1"]), "whole");
        Restore(album, PlanRestore(album, snapshot, Into(snapshot, "potvrzena"), hooks: new(Free: _ => null)), new(Free: _ => null), accept: true);
        Equal(Contents(At("foto")), Contents(At("potvrzena", "r1")), "an unknown space that the user confirmed");
    }

    private static void RestoreDamagedObject()
    {
        var album = new Album();
        Put("foto/a.jpg", "AAAA"); Put("foto/b.jpg", "BBBBB"); album.Catalog("K", "foto", "a.jpg");
        var snapshot = album.Backup().Snapshot;
        string second = album.ObjectAt(Sha("BBBBB"));
        byte[] good = File.ReadAllBytes(second);
        // The same length: no preview can know it, the reading does, and no file with that content gets its place.
        var targets = Into(snapshot, "obnova");
        var plan = PlanRestore(album, snapshot, targets);
        File.WriteAllText(second, "BBXBB");
        Refused("objectDamaged", () => Restore(album, plan));
        Check(Directory.GetFileSystemEntries(targets["r1"]).Single().Contains(".radimnexus-obnova-", StringComparison.Ordinal) && !Directory.GetFiles(targets["r1"], "b.jpg", SearchOption.AllDirectories).Any(), "a damaged file");
        Check(album.Store.Local.MediaCheck(snapshot.RepositoryId) is { Healthy: false } known && known.Damaged.Single() == Sha("BBBBB"), "the defect is remembered");
        Refused("objectDamaged", () => MediaRestore.Finish(album.Store));
        File.WriteAllBytes(second, good);
        MediaRestore.Finish(album.Store);
        Equal(Contents(At("foto")), Contents(targets["r1"]), "after the object was put right");
        foreach (var damage in (Action[])[() => File.WriteAllText(second, "B"), () => File.Delete(second)])
        {
            damage();
            Refused("objectDamaged", () => PlanRestore(album, snapshot, Into(snapshot, "dalsi")));
        }
        Equal(null, MediaRestore.Pending(album.Store), "refused before anything was written");
        // It disappeared after the start.
        File.WriteAllBytes(second, good);
        plan = PlanRestore(album, snapshot, Into(snapshot, "treti"));
        Refused("objectDamaged", () => Restore(album, plan, new(Step: (step, path) => { if (step == "restoreObject" && path == "b.jpg") File.Delete(second); })));
        Equal(0, MediaRestore.CleanUp(album.Store).Published.Count, "cleaned up");
        Check(!Directory.EnumerateFileSystemEntries(At("treti", "r1")).Any(), "the target is empty again");
    }

    private static void RestoreForeignFiles()
    {
        var album = new Album();
        Put("foto/a.jpg", "A"); Put("foto/pod/b.jpg", "B"); album.Catalog("K", "foto", "a.jpg");
        var snapshot = album.Backup().Snapshot;
        var targets = Into(snapshot, "obnova");
        var result = Restore(album, PlanRestore(album, snapshot, targets), new(Step: (step, _) => { if (step == "staged") Put("obnova/r1/desktop.ini", "cizí"); }));
        Equal(At("obnova", "r1", "desktop.ini"), result.Foreign.Single(), "reported");
        Check(result.Files == 2 && File.ReadAllText(At("obnova", "r1", "desktop.ini")) == "cizí", "kept and not counted");

        // One that stands in the way, before the last check and after it: at a file and at a folder.
        foreach (var (step, name) in ((string, string)[])[("restoreWritten", "a.jpg"), ("publishEntry", "pod")])
        {
            string folder = "kolize " + step;
            targets = Into(snapshot, folder);
            string foreign = At(folder, "r1", name);
            Refused("targetChanged", () => Restore(album, PlanRestore(album, snapshot, targets), new(Step: (at, _) => { if (at == step && !Path.Exists(foreign)) File.WriteAllText(foreign, "cizí"); })));
            Equal("cizí", File.ReadAllText(foreign), "overwritten");
            Check(MediaRestore.Pending(album.Store) != null && Directory.GetDirectories(targets["r1"], ".radimnexus-*").Length == 1, "the state is not clear");
            Refused("targetChanged", () => MediaRestore.Finish(album.Store));
            File.Move(foreign, At("odlozeno " + step));
            MediaRestore.Finish(album.Store);
            Equal(Contents(At("foto")), Contents(targets["r1"]), "finished after it was moved away");
        }
    }

    private static void RestoreInterrupted()
    {
        var album = new Album();
        for (int i = 0; i < 5; i++) Put($"foto/{i % 2}/{i}.jpg", "obsah " + i);
        album.Catalog("K", "foto", "0/0.jpg");
        var snapshot = album.Backup().Snapshot;
        using (var cancel = new CancellationTokenSource())
        {
            var targets = Into(snapshot, "zrusena");
            int files = 0;
            Cancelled(() => Restore(album, PlanRestore(album, snapshot, targets), new(Step: (step, _) => { if (step == "restoreObject" && ++files == 3) cancel.Cancel(); }), token: cancel.Token));
            Check(files == 3 && MediaRestore.Pending(album.Store) == null && !Directory.EnumerateFileSystemEntries(targets["r1"]).Any(), "a cancelled restore left something");
        }
        // Every step: the state is true, nothing looks restored, and both ways out work.
        foreach (string step in (string[])["restoreObject", "restoreWrite", "restoreWritten", "staged", "publishEntry", "entriesPublished"])
            foreach (bool finish in (bool[])[true, false])
            {
                string folder = $"{step} {finish}";
                var targets = Into(snapshot, folder);
                bool early = step == "restoreObject"; // before the first byte: nothing to finish, so it cleans up by itself
                Refused("unavailable", () => Restore(album, PlanRestore(album, snapshot, targets), FailAt(step, () => new IOException("výpadek"), step is "restoreWrite" or "restoreWritten" ? 3 : 1)));
                if (early) { Check(MediaRestore.Pending(album.Store) == null && !Directory.EnumerateFileSystemEntries(targets["r1"]).Any(), "before the first file"); continue; }
                bool publishing = step is "publishEntry" or "entriesPublished";
                Equal(publishing ? MediaRestoreStage.Publishing : MediaRestoreStage.Writing, MediaRestore.Pending(album.Store)?.Stage, folder);
                // Another start of the application knows as much.
                var store = new CatalogStore(album.Profile);
                if (finish)
                {
                    int again = 0;
                    Equal(5, MediaRestore.Finish(store, new MediaHooks(Step: (at, _) => { if (at == "restoreObject") again++; })).Files, folder);
                    Equal(publishing || step == "staged" ? 0 : 3, again, folder + ": files written again");
                    Equal(Contents(At("foto")), Contents(targets["r1"]), folder);
                }
                else
                {
                    Put(folder + "/r1/poznámka.txt", "moje");
                    string work = Directory.GetDirectories(targets["r1"], ".radimnexus-*").Single();
                    File.WriteAllText(Path.Combine(work, "cizí.txt"), "cizí");
                    var cleaned = MediaRestore.CleanUp(store);
                    Equal("cizí", File.ReadAllText(cleaned.Left.Single()), "a stranger's file in the working folder");
                    Equal("moje", File.ReadAllText(At(folder, "r1", "poznámka.txt")), "a stranger's file in the target");
                    Check(!Directory.GetFiles(work, "*.jpg", SearchOption.AllDirectories).Any(), "own files are left");
                }
                Equal(null, MediaRestore.Pending(store), folder + ": closed");
            }
        Refused("nothingToFinish", () => MediaRestore.Finish(album.Store));
        Refused("nothingToFinish", () => MediaRestore.CleanUp(album.Store));
        // A damaged prepared file is written again. The clean-up does not need the repository.
        var last = Into(snapshot, "bez uloziste");
        Refused("unavailable", () => Restore(album, PlanRestore(album, snapshot, last), FailAt("staged", () => new IOException("výpadek"))));
        File.WriteAllText(Directory.GetFiles(last["r1"], "0.jpg", SearchOption.AllDirectories).Single(), "poškoz.");
        string aside = MediaRestore.Finish(album.Store).Foreign.Single(); // it was whole before, so somebody changed it: it is kept apart
        Equal("poškoz.", File.ReadAllText(aside), "what somebody changed");
        Directory.Delete(Path.GetDirectoryName(aside)!, true);
        Equal(Contents(At("foto")), Contents(last["r1"]), "repaired");
        last = Into(snapshot, "bez uloziste 2");
        Refused("unavailable", () => Restore(album, PlanRestore(album, snapshot, last), FailAt("staged", () => new IOException("výpadek"))));
        Directory.Move(album.Repository, album.Repository + "-pryč");
        Refused("unavailable", () => MediaRestore.Finish(album.Store));
        MediaRestore.CleanUp(album.Store);
        Check(!Directory.EnumerateFileSystemEntries(last["r1"]).Any(), "cleaned up without the repository");
    }

    private static void RestoreHalfPublished()
    {
        var album = new Album();
        Put("foto/a.jpg", "A"); Put("foto/pod/b.jpg", "B"); Put("jinde/c.jpg", "C"); Put("jinde/d.jpg", "D");
        album.Catalog("K", "foto", "a.jpg"); album.Catalog("L", "jinde", "c.jpg");
        var snapshot = album.Backup().Snapshot;
        string Source(string root) => At(snapshot.Catalogs.Single(c => c.Root == root).Name == "K" ? "foto" : "jinde");
        for (int entry = 2; entry <= 4; entry++)
            foreach (bool finish in (bool[])[true, false])
            {
                var targets = Into(snapshot, $"{entry} {finish}");
                Refused("accessDenied", () => Restore(album, PlanRestore(album, snapshot, targets), FailAt("publishEntry", () => new UnauthorizedAccessException("odepřeno"), entry)));
                if (finish)
                {
                    MediaRestore.Finish(album.Store);
                    foreach (var (root, folder) in targets) Equal(Contents(Source(root)), Contents(folder), $"finished from {entry}");
                    continue;
                }
                var cleaned = MediaRestore.CleanUp(album.Store);
                Equal(entry == 4 ? 2 : 1, cleaned.Published.Count, "targets with a part of the files");
                foreach (string folder in targets.Values)
                {
                    Equal(cleaned.Published.Contains(folder), File.Exists(Path.Combine(folder, MediaRestore.UnfinishedName)), "the mark");
                    Check(!Directory.GetDirectories(folder, ".radimnexus-*").Any(), "a working folder");
                }
            }
        // A published file that somebody changed before the end is not taken for a restored one.
        var changed = Into(snapshot, "zmenena");
        Refused("unavailable", () => Restore(album, PlanRestore(album, snapshot, changed), FailAt("publishEntry", () => new IOException("výpadek"), 4)));
        string published = Directory.GetFiles(changed[snapshot.Trees.First().Id]).First();
        File.WriteAllText(published, "změněno");
        Refused("targetChanged", () => MediaRestore.Finish(album.Store));
        Equal("změněno", File.ReadAllText(published), "it stays");
        MediaRestore.CleanUp(album.Store);
    }

    private static void RestoreIncomplete()
    {
        var album = new Album();
        Put("foto/a.jpg", "A"); album.Catalog("K", "foto", "a.jpg", "chybi.jpg"); album.Catalog("Bez složky", null, "x.jpg");
        string archive = album.Archive();
        var snapshot = album.Run(album.Prepare(archive), incomplete: true).Snapshot;
        Refused("incomplete", () => PlanRestore(album, snapshot, Into(snapshot, "spolecne"), archive));
        var plan = PlanRestore(album, snapshot, Into(snapshot, "samostatne"));
        Equal("chybi.jpg|noMediaFolder", string.Join('|', plan.Snapshot.Exceptions.Select(e => e.Path ?? e.Reason).Order(StringComparer.Ordinal)), "the reasons are in the preview");
        var result = Restore(album, plan);
        Check(result.Files == 1 && !result.Snapshot.Complete && Contents(At("samostatne", "r1")).StartsWith("a.jpg=A", StringComparison.Ordinal), "what it has");
    }

    /// <summary>The same files as a restore of Backup V2 would put there. The real one is tested with the application.</summary>
    private static void CopyCatalogs(string from, string to)
    {
        string source = new CatalogStore(from).Root, target = new CatalogStore(to).Root;
        foreach (string file in Directory.GetFiles(target)) File.Delete(file); // the folder itself keeps its private permissions
        foreach (string file in Directory.GetFiles(source)) File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
    }

    private static void RestoreCoordinated()
    {
        var album = new Album();
        Put("foto/a.jpg", "A"); Put("foto/dopisy/b.jpg", "B"); Put("jinde/c.jpg", "C");
        string first = album.Catalog("K", "foto", "a.jpg");
        album.Catalog("Dopisy", "foto/dopisy", "b.jpg"); album.Catalog("L", "jinde", "c.jpg"); album.Catalog("Bez médií", null);
        string archive = album.Archive(), again = album.Archive();
        var snapshot = album.Run(album.Prepare(archive)).Snapshot;
        // Another computer: a profile with its own catalogue and its own folder, which must not change.
        var second = new Album("modul2");
        Put("moje/m.jpg", "M"); second.Catalog("Místní", "moje", "m.jpg");
        var targets = Into(snapshot, "spolecne");
        Refused("notPaired", () => PlanRestore(second, snapshot, targets, again));
        Refused("archiveMissing", () => PlanRestore(second, snapshot, targets, At("neni.rhbackup")));
        string journal = Path.Combine(second.Profile, "managed", $"c-{first}.{ImageRenameEngine.JournalFileName}");
        File.WriteAllText(journal, "{}");
        Refused("pendingRename", () => PlanRestore(second, snapshot, targets, archive));
        File.Delete(journal);
        var plan = PlanRestore(second, snapshot, targets, archive);
        File.WriteAllText(journal, "{}");
        Refused("pendingRename", () => Restore(second, plan));
        File.Delete(journal);
        string live = Snapshot(second.Store.Root);
        Check(Restore(second, plan).Coordinated, "coordinated");
        Equal(live, Snapshot(second.Store.Root), "the media restore does not touch the catalogues");
        Check(MediaRestore.Pending(second.Store) is { Stage: MediaRestoreStage.Restored, Coordinated: true } waiting && waiting.ArchivePath == archive, "it waits for the catalogues");
        Refused("restorePending", () => PlanRestore(second, snapshot, Into(snapshot, "dalsi")));
        // The catalogues are still the old ones, and nothing of the settings changed.
        Refused("notPaired", () => MediaConnection.Check(second.Store));
        Equal(At("moje"), second.Store.MediaFolder("Místní"), "the local folder");

        CopyCatalogs(album.Profile, second.Profile);
        var restarted = new CatalogStore(second.Profile);
        Equal(null, restarted.MediaFolder("K"), "a folder of the other computer was used by itself");
        var connection = MediaConnection.Check(restarted);
        Check(connection is { Problems.Count: 0, Files: 3 } && connection.Rows.Count == 4, "the check");
        Equal(null, restarted.MediaFolder("K"), "the check connected something");
        File.WriteAllText(journal, "{}");
        Refused("catalogsUnavailable", () => MediaConnection.Connect(restarted, connection));
        File.Delete(journal);
        MediaConnection.Connect(restarted, connection);
        string tree = targets[snapshot.Place(snapshot.Catalogs.Single(c => c.Id == first).Root!).Tree];
        Equal((tree, Path.Combine(tree, "dopisy"), null), (restarted.MediaFolder("K"), restarted.MediaFolder("Dopisy"), restarted.MediaFolder("Bez médií")), "the new folders");
        Equal("C", File.ReadAllText(Path.Combine(restarted.MediaFolder("L")!, "c.jpg")), "a link works");
        Check(MediaRestore.Pending(restarted) == null && CatalogSnapshot.OfStore(second.Profile).Fingerprint == snapshot.CatalogBackup!.Fingerprint, "closed, with the fingerprint of the archive");
        Refused("nothingToConnect", () => MediaConnection.Check(restarted));
    }

    private static void RestoreNotConnected()
    {
        var album = new Album();
        Put("foto/a.jpg", "AAAA"); Put("foto/b.jpg", "B"); album.Catalog("K", "foto", "a.jpg", "b.jpg");
        string archive = album.Archive();
        var snapshot = album.Run(album.Prepare(archive)).Snapshot;
        var targets = Into(snapshot, "spolecne");
        Restore(album, PlanRestore(album, snapshot, targets, archive));
        var good = MediaConnection.Check(album.Store);
        File.WriteAllText(Path.Combine(targets["r1"], "a.jpg"), "AAXA"); File.Delete(Path.Combine(targets["r1"], "b.jpg"));
        var bad = MediaConnection.Check(album.Store);
        Equal("a.jpg content|b.jpg missing", string.Join('|', bad.Problems.Select(p => $"{p.Path} {p.Kind}")), "what is wrong");
        Refused("connectionDamaged", () => MediaConnection.Connect(album.Store, bad));
        album.Store.Commit(album.Store.Open("K"), Added);
        Refused("notPaired", () => MediaConnection.Connect(album.Store, good));
        Refused("notPaired", () => MediaConnection.Check(album.Store));
        Equal(At("foto"), album.Store.MediaFolder("K"), "the former folder");
        MediaConnection.Dismiss(album.Store);
        Check(MediaRestore.Pending(album.Store) == null && File.Exists(Path.Combine(targets["r1"], "a.jpg")), "given up, the files stay");
        // A note that nobody can read is no reason to stop working for ever.
        album.Store.Local.SetMediaRestore(new() { ["stage"] = "Nic" });
        Equal(null, MediaRestore.Pending(album.Store), "an unknown note");
        PlanRestore(album, snapshot, Into(snapshot, "nova"));
    }
}
