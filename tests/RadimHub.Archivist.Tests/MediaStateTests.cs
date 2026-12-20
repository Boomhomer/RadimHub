using System.Text.Json.Nodes;
using RadimHub.Archivist;

/// <summary>AR-09-REVIEW-FIX: AR08-RV-01 to AR08-RV-03. What is noted on this computer, and what the result says when it is not.</summary>
internal static partial class Program
{
    private static (string, Action)[] MediaStateTests =>
    [
        ("AR08-RV-01: without a note on the disk a backup does not start; the former notes, backups and originals stay", OperationNotNoted),
        ("AR08-RV-01: the note is on the disk before the first working file, also for a killed process; one that could not be forgotten is forgotten later", OperationNotedFirst),
        ("AR08-RV-02: from the verification to the snapshot an object, old or new, can be neither changed nor exchanged", ObjectsHeld),
        ("AR08-RV-02: what could not be held is not called verified; a cancellation and a failure let everything go", ObjectsNotHeld),
        ("AR08-RV-03: a restore whose end was not noted says so, waits, and is finished or closed without writing a file again", RestoreEndNotNoted),
        ("AR08-RV-03: a clean-up that was not noted says so; it can be repeated and the restore can still be finished", CleanupNotNoted),
        ("AR08-RV-03: the connection and its note are one step; a refused one changes nothing", ConnectionNotNoted),
        ("AR08-RV-03: a cancelled restore that could not be forgotten waits; a damage that could not be noted says so", RestoreFailureNotNoted)
    ];

    /// <summary>Nobody can write the notes of this computer, they can be only read.</summary>
    private static FileStream Block(Album album) => new(Path.Combine(album.Profile, "workspace.json.write.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    private static string Notes(Album album) => string.Join('|', new CatalogStore(album.Profile).Local.MediaOperations(MediaRepository.Look(album.Repository).Id!).Order(StringComparer.Ordinal));
    private static string[] Staging(Album album) => [.. Directory.GetDirectories(Path.Combine(album.Repository, "staging")).Select(p => Path.GetFileName(p)).Order(StringComparer.Ordinal)];

    private static void OperationNotNoted()
    {
        var album = new Album();
        Put("foto/a.jpg", "A"); album.Catalog("K", "foto", "a.jpg");
        album.Backup();
        Put("foto/b.jpg", "B");
        // An older interrupted operation whose files are still there.
        Refused("unavailable", () => album.Run(album.Prepare(), hooks: Later with { Step = (step, _) => { if (step is "object" or "removeStaging" or "isGone") throw new IOException("síť", unchecked((int)0x80070040)); } }));
        string note = Notes(album), workspace = Path.Combine(album.Profile, "workspace.json");
        Equal(note, Staging(album).Single(), "the older operation");
        var plan = album.Prepare();
        string objects = Objects(album), originals = Snapshot(At("foto")), snapshots = Snapshot(Path.Combine(album.Repository, "snapshots")), staging = Snapshot(Path.Combine(album.Repository, "staging")), text = File.ReadAllText(workspace);
        var steps = new List<string>();
        void Unchanged(Func<IDisposable> obstacle, string what)
        {
            using (obstacle())
            {
                Refused("settingsFailed", () => album.Run(plan, hooks: Later with { Step = (step, _) => steps.Add(step) }));
                Check(!steps.Any(s => s is "object" or "write" or "publishObject" or "manifest" or "publish"), $"{what}: the backup went on: {string.Join(' ', steps)}");
            }
            Equal((objects, snapshots, staging), (Objects(album), Snapshot(Path.Combine(album.Repository, "snapshots")), Snapshot(Path.Combine(album.Repository, "staging"))), what + ": the repository");
            Equal((originals, text, note), (Snapshot(At("foto")), File.ReadAllText(workspace), Notes(album)), what + ": the originals and the notes");
        }
        Unchanged(() => Block(album), "the notes cannot be written");
        Unchanged(() => new FileStream(workspace, FileMode.Open, FileAccess.Read, FileShare.None), "the notes cannot be read");
        Unchanged(() => { File.SetAttributes(workspace, FileAttributes.ReadOnly); return new Undo(() => File.SetAttributes(workspace, FileAttributes.Normal)); }, "the notes are read-only");
        // The obstacle is gone: the very same plan runs, and the older operation is cleaned up.
        Check(album.Run(plan).Snapshot.Complete && Notes(album) == "" && album.Tidy && album.Verify().Healthy, "after that");
    }

    private sealed class Undo(Action action) : IDisposable { public void Dispose() => action(); }

    private static void OperationNotedFirst()
    {
        var album = new Album();
        Put("foto/a.jpg", "A"); album.Catalog("K", "foto", "a.jpg");
        string? seen = null;
        album.Run(album.Prepare(), hooks: Later with { Step = (step, _) => { if (step == "object") seen = Notes(album) + " " + Staging(album).Single(); } });
        Check(seen!.Split(' ') is [{ Length: 32 } noted, var folder] && noted == folder, "the note at the first working file: " + seen);
        Equal("", Notes(album), "forgotten at the end");

        Put("foto/b.jpg", "B");
        using (var process = Child($"--media-kill={album.Profile}|{album.Repository}|{album.Archive()}|object")) { process.StandardOutput.ReadToEnd(); process.WaitForExit(); Check(process.ExitCode != 0, "it was not killed"); }
        Equal(Staging(album).Single(), Notes(album), "after a kill");
        // The end of the next one cannot be noted: the snapshot is there, only its note stays, and it harms nothing.
        FileStream? block = null;
        var result = album.Run(album.Prepare(), hooks: Later with { Step = (step, what) => { if (step == "manifest") block = Block(album); } });
        block!.Dispose();
        Check(result.Snapshot.Complete && Staging(album).Length == 0 && Notes(album).Length == 32, "a note without files");
        album.Backup();
        Check(Notes(album) == "" && album.Verify() is { Healthy: true, Snapshots: 3 }, "forgotten by the next backup");
    }

    private static void ObjectsHeld()
    {
        var album = new Album();
        Put("foto/a.jpg", "jedna"); Put("foto/b.jpg", "dva dva");
        album.Catalog("K", "foto", "a.jpg");
        album.Backup();
        string other = Put("podvrh.bin", "JEDNA");
        int tried = 0, again = 0, round = 0;
        void Attack(string step, string what)
        {
            if (step == "verifyObject") again++;
            if (step is not ("finish" or "manifest" or "publish" or "published") || step.StartsWith("publish", StringComparison.Ordinal) && !what.Contains("snapshots", StringComparison.Ordinal)) return;
            foreach (string sha in (string[])[Sha("jedna"), Sha("dva dva"), Sha("nový")]) // two that were there and one stored now
            {
                string file = album.ObjectAt(sha);
                Denied(() => Damage(file), $"{step}: a change of {sha}");
                Denied(() => { using var open = new FileStream(file, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete); }, $"{step}: an opening for writing");
                Denied(() => File.Delete(file), $"{step}: a removal");
                Denied(() => File.Move(file, file + ".pryč"), $"{step}: a renaming");
                Denied(() => File.Copy(other, file, true), $"{step}: an overwriting");
                Denied(() => File.Move(other, file, true), $"{step}: an exchange");
                Denied(() => Directory.Move(Path.GetDirectoryName(file)!, Path.GetDirectoryName(file) + "-pryč"), $"{step}: an exchange of the folder");
                // The attributes can be changed by anybody. Then the content is read once more through the same handle.
                if (step == "finish") File.SetAttributes(file, (round++ & 1) == 0 ? FileAttributes.Normal : FileAttributes.Archive | FileAttributes.NotContentIndexed);
                tried++;
            }
        }
        Put("foto/nový.jpg", "nový");
        var result = album.Run(album.Prepare(full: true), hooks: Later with { Step = Attack });
        Equal((true, true, 3, 1, 2), (result.ContentVerified, result.ContentRead, result.VerifiedObjects, result.NewObjects, again), "the result");
        Equal(12, tried, "every object at every step");
        Check(album.Verify() is { Healthy: true, Objects: 3 } && File.Exists(other), "what the snapshot names is whole");
        // Nothing is promised about later: the objects are free and only a check of the repository finds a change.
        foreach (string sha in (string[])[Sha("jedna"), Sha("nový")]) Damage(album.ObjectAt(sha));
        Equal(2, album.Verify().Damaged.Count, "a change after the snapshot");
        foreach (string sha in (string[])[Sha("jedna"), Sha("nový")]) Damage(album.ObjectAt(sha));

        // A quick backup reads no object and holds none.
        Check(album.Verify().Healthy, "back");
        again = 0;
        var quick = album.Run(album.Prepare(), hooks: Later with { Step = (step, _) => { if (step == "verifyObject") again++; if (step == "manifest") using (new FileStream(album.ObjectAt(Sha("jedna")), FileMode.Open, FileAccess.Write, FileShare.None)) { } } });
        Equal((0, 0, false, false), (again, quick.VerifiedObjects, quick.ContentVerified, quick.ContentRead), "a quick one");
    }

    private static void ObjectsNotHeld()
    {
        var album = new Album();
        Put("foto/a.jpg", "jedna"); Put("foto/b.jpg", "dva dva");
        album.Catalog("K", "foto", "a.jpg");
        album.Backup();
        Put("foto/nový.jpg", "nový");
        // More objects than may be open: the change after the last check is possible, so nothing is claimed.
        string? changed = null;
        var result = album.Run(album.Prepare(full: true), hooks: Later with
        {
            MostHeld = 1,
            Step = (step, _) =>
            {
                if (step != "manifest") return;
                foreach (string sha in (string[])[Sha("jedna"), Sha("dva dva"), Sha("nový")]) try { Damage(album.ObjectAt(sha)); changed ??= sha; } catch (IOException) { }
            }
        });
        Check(changed != null && result is { ContentVerified: false, ContentRead: true, VerifiedObjects: 3 }, "called verified");
        var damaged = album.Verify().Damaged;
        Equal(2, damaged.Count, "one was held");
        foreach (var one in damaged) Damage(album.ObjectAt(one.Sha256));
        Check(album.Verify().Healthy && album.Run(album.Prepare(full: true), hooks: Later with { MostHeld = 3 }).ContentVerified, "exactly as many as may be open");

        // A cancellation and a failure before the snapshot: no snapshot, and the objects are free at once.
        int history = album.History().Count;
        foreach (var (step, error) in ((string, Exception)[])[("manifest", new OperationCanceledException()), ("publish", new IOException("plno", unchecked((int)0x80070070))), ("finish", new IOException("výpadek"))])
        {
            Put("foto/další.jpg", "další " + step);
            try { album.Run(album.Prepare(full: true), hooks: Later with { Step = (at, what) => { if (at == step && (step != "publish" || what.Contains("snapshots", StringComparison.Ordinal))) throw error; } }); Check(false, step + ": it ended well"); }
            catch (Exception met) when (met is OperationCanceledException or MigrationException or IOException) { }
            foreach (string sha in album.Objects) using (new FileStream(album.ObjectAt(sha), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
            Check(album.History().Count == history && album.Tidy && Notes(album) == "" && album.Verify().Healthy, step + ": what is left");
        }
    }

    private static (Album Album, MediaSnapshot Snapshot, string Archive) TwoTrees()
    {
        var album = new Album();
        Put("foto/a.jpg", "A"); Put("foto/pod/b.jpg", "B"); Put("jinde/c.jpg", "C"); Put("jinde/d.jpg", "D");
        album.Catalog("K", "foto", "a.jpg"); album.Catalog("L", "jinde", "c.jpg");
        string archive = album.Archive();
        return (album, album.Run(album.Prepare(archive)).Snapshot, archive);
    }

    private static string SourceOf(MediaSnapshot snapshot, string root) => At(snapshot.Catalogs.Single(c => c.Root == root).Name == "K" ? "foto" : "jinde");
    private static void SameAsSource(MediaSnapshot snapshot, Dictionary<string, string> targets, string what) { foreach (var (root, folder) in targets) Equal(Contents(SourceOf(snapshot, root)), Contents(folder), what); }

    /// <summary>Restores everything, but from the last published file on the notes cannot be written.</summary>
    private static MediaRestoreResult RestoreUnnoted(Album album, MediaSnapshot snapshot, Dictionary<string, string> targets, string? archive = null)
    {
        FileStream? block = null;
        int trees = 0;
        try { return Restore(album, PlanRestore(album, snapshot, targets, archive), new(Step: (step, _) => { if (step == "entriesPublished" && ++trees == targets.Count) block = Block(album); })); }
        finally { block!.Dispose(); }
    }

    private static void RestoreEndNotNoted()
    {
        var (album, snapshot, archive) = TwoTrees();
        string catalogs = Snapshot(album.Store.Root);
        foreach (string? together in (string?[])[null, archive])
            foreach (bool finish in (bool[])[true, false])
            {
                string name = $"{together != null} {finish}";
                var targets = Into(snapshot, name);
                var result = RestoreUnnoted(album, snapshot, targets, together);
                Equal((false, 4, 0, together != null), (result.StateSaved, result.Files, result.Foreign.Count, result.Coordinated), name + ": the result");
                SameAsSource(snapshot, targets, name + ": the files are there");
                // Another start of the application: it waits, and nothing else can begin meanwhile.
                var store = new CatalogStore(album.Profile);
                Check(MediaRestore.Pending(store) is { Stage: MediaRestoreStage.Publishing } && catalogs == Snapshot(album.Store.Root), name + ": it waits");
                Refused("restorePending", () => PlanRestore(album, snapshot, Into(snapshot, name + " další")));
                if (together != null) Refused("nothingToConnect", () => MediaConnection.Check(store));
                // Something of the user in the target meanwhile.
                Put(name + "/r1/moje.txt", "moje");
                if (finish)
                {
                    int written = 0;
                    var hooks = new MediaHooks(Step: (step, _) => { if (step is "restoreObject" or "publishEntry") written++; });
                    using (Block(album)) Equal((false, 0), (MediaRestore.Finish(store, hooks).StateSaved, written), name + ": still blocked");
                    var done = MediaRestore.Finish(store, hooks);
                    Equal((true, 4, 0, At(name, "r1", "moje.txt")), (done.StateSaved, done.Files, written, done.Foreign.Single()), name + ": finished");
                    Equal(together != null ? MediaRestoreStage.Restored : null, MediaRestore.Pending(new CatalogStore(album.Profile))?.Stage, name + ": the state");
                    if (together != null) MediaConnection.Dismiss(store);
                }
                else
                {
                    var closed = MediaRestore.CleanUp(store);
                    Equal((true, true, 2, 0), (closed.Whole, closed.StateSaved, closed.Published.Count, closed.Left.Count), name + ": closed");
                    Check(MediaRestore.Pending(store) == null && targets.Values.All(f => !File.Exists(Path.Combine(f, MediaRestore.UnfinishedName))), name + ": a whole restore was marked as a part");
                }
                Equal("moje", File.ReadAllText(At(name, "r1", "moje.txt")), name);
                File.Delete(At(name, "r1", "moje.txt"));
                SameAsSource(snapshot, targets, name + ": the files at the end");
                Equal(catalogs, Snapshot(album.Store.Root), name + ": the catalogues");
            }
        // A published file that somebody changed before the repetition stops it and is not written over.
        var last = Into(snapshot, "změněný");
        RestoreUnnoted(album, snapshot, last);
        string file = Directory.GetFiles(last["r1"]).First();
        File.WriteAllText(file, "změněno");
        Refused("targetChanged", () => MediaRestore.Finish(album.Store));
        Check(File.ReadAllText(file) == "změněno" && MediaRestore.Pending(album.Store) != null, "it stays and the restore waits");
        // Between the last file and the end: the working folder is there, but every file has its place already.
        MediaRestore.CleanUp(album.Store);
        last = Into(snapshot, "před koncem");
        Refused("unavailable", () => Restore(album, PlanRestore(album, snapshot, last), FailAt("entriesPublished", () => new IOException("výpadek"), 2)));
        Check(MediaRestore.CleanUp(album.Store) is { Whole: true, StateSaved: true }, "whole");
        SameAsSource(snapshot, last, "whole before the end");
    }

    private static void CleanupNotNoted()
    {
        var (album, snapshot, _) = TwoTrees();
        foreach (string step in (string[])["staged", "publishEntry"])
            foreach (bool finish in (bool[])[true, false])
            {
                string name = $"{step} {finish}";
                var targets = Into(snapshot, name);
                Refused("unavailable", () => Restore(album, PlanRestore(album, snapshot, targets), FailAt(step, () => new IOException("výpadek"), step == "staged" ? 1 : 4)));
                int part = step == "staged" ? 0 : 2;
                RestoreCleanup cleaned;
                using (Block(album)) cleaned = MediaRestore.CleanUp(album.Store);
                string[] Marks() => [.. targets.Values.Select(f => Path.Combine(f, MediaRestore.UnfinishedName)).Where(File.Exists)];
                Equal((false, false, part, part), (cleaned.StateSaved, cleaned.Whole, cleaned.Published.Count, Marks().Length), name + ": the result");
                Check(targets.Values.All(f => Directory.GetDirectories(f, ".radimnexus-*").Length == 0), name + ": cleaned");
                var store = new CatalogStore(album.Profile);
                Check(MediaRestore.Pending(store) != null, name + ": it waits");
                if (finish)
                {
                    Put(name + "/r1/moje.txt", "moje");
                    if (step == "staged") { Refused("targetChanged", () => MediaRestore.Finish(store)); File.Delete(At(name, "r1", "moje.txt")); }
                    var done = MediaRestore.Finish(store);
                    Equal((true, part == 0 ? 0 : 1), (done.StateSaved, done.Foreign.Count), name + ": finished after the clean-up");
                    File.Delete(At(name, "r1", "moje.txt"));
                    Equal(0, Marks().Length, name + ": a whole restore still says that it is a part");
                    SameAsSource(snapshot, targets, name);
                }
                else
                {
                    string before = string.Join('|', targets.Values.Select(Snapshot));
                    var again = MediaRestore.CleanUp(store);
                    Equal((true, false, part), (again.StateSaved, again.Whole, again.Published.Count), name + ": repeated");
                    Equal(before, string.Join('|', targets.Values.Select(Snapshot)), name + ": the folders after the repetition");
                }
                Equal(null, MediaRestore.Pending(new CatalogStore(album.Profile)), name + ": closed");
            }
        // A text that the user changed is the user's own; it is kept and reported.
        var noted = Into(snapshot, "poznámka");
        Refused("unavailable", () => Restore(album, PlanRestore(album, snapshot, noted), FailAt("publishEntry", () => new IOException("výpadek"), 4)));
        using (Block(album)) MediaRestore.CleanUp(album.Store);
        string mine = Path.Combine(noted["r1"], MediaRestore.UnfinishedName);
        File.AppendAllText(mine, "moje poznámka");
        Equal(mine, MediaRestore.Finish(album.Store).Foreign.Single(), "the changed text");
    }

    private static void ConnectionNotNoted()
    {
        bool armed = false;
        string workspace = At("modul", "workspace.json");
        // Nothing can be written from the moment when a new folder is noted: two steps would end with the first one.
        var album = new Album(gate: () => armed && (JsonNode.Parse(File.ReadAllText(workspace))!["mediaFolders"]?.ToJsonString() ?? "").Contains("spolecne", StringComparison.Ordinal) ? throw new IOException("blokováno") : new MemoryStream());
        Put("foto/a.jpg", "A"); Put("foto/b.jpg", "B"); album.Catalog("K", "foto", "a.jpg");
        string archive = album.Archive();
        var snapshot = album.Run(album.Prepare(archive)).Snapshot;
        var targets = Into(snapshot, "spolecne");
        Equal(true, Restore(album, PlanRestore(album, snapshot, targets, archive)).StateSaved, "restored");
        var connection = MediaConnection.Check(album.Store);
        string catalogs = Snapshot(album.Store.Root), files = Contents(targets["r1"]), notes = File.ReadAllText(workspace);
        using (Block(album))
        {
            Refused("settingsFailed", () => MediaConnection.Connect(album.Store, connection));
            Refused("settingsFailed", () => MediaConnection.Dismiss(album.Store));
        }
        var restarted = new CatalogStore(album.Profile);
        Equal((At("foto"), MediaRestoreStage.Restored, notes), (restarted.MediaFolder("K"), MediaRestore.Pending(restarted)!.Stage, File.ReadAllText(workspace)), "a refused connection changed something");
        armed = true;
        MediaConnection.Connect(album.Store, connection);
        armed = false;
        restarted = new CatalogStore(album.Profile);
        Equal((targets["r1"], null), (restarted.MediaFolder("K"), MediaRestore.Pending(restarted)), "the folders are connected and the restore still waits");
        Equal((catalogs, files), (Snapshot(album.Store.Root), Contents(targets["r1"])), "the catalogues and the files");
        Refused("nothingToConnect", () => MediaConnection.Connect(restarted, connection));
    }

    private static void RestoreFailureNotNoted()
    {
        var (album, snapshot, _) = TwoTrees();
        var targets = Into(snapshot, "zrušená");
        using (var cancel = new CancellationTokenSource())
        {
            FileStream? block = null;
            Cancelled(() => Restore(album, PlanRestore(album, snapshot, targets), new(Step: (step, _) => { if (step == "staged") { block = Block(album); cancel.Cancel(); } }), token: cancel.Token));
            block!.Dispose();
        }
        Check(MediaRestore.Pending(new CatalogStore(album.Profile)) is { Stage: MediaRestoreStage.Writing } && targets.Values.All(f => !Directory.EnumerateFileSystemEntries(f).Any()), "the folders are empty, the note stays");
        MediaRestore.Finish(album.Store);
        SameAsSource(snapshot, targets, "finished after a cancellation");

        targets = Into(snapshot, "poškozená");
        Damage(album.ObjectAt(Sha("D")));
        FileStream? held = null;
        try { Restore(album, PlanRestore(album, snapshot, targets), new(Step: (step, _) => { if (step == "restoreObject") held ??= Block(album); })); Check(false, "restored"); }
        catch (MigrationException error) { Check(error.Code == "objectDamaged" && error.Message.Contains(MediaRepository.PlaceOf(Sha("D")), StringComparison.Ordinal) && error.Message.Contains("nepodařilo uložit", StringComparison.Ordinal), error.Message); }
        held!.Dispose();
        Check(album.Store.Local.MediaCheck(snapshot.RepositoryId) is null or { Healthy: true }, "it could not be noted");
        Refused("objectDamaged", () => MediaRestore.Finish(album.Store));
        Check(album.Store.Local.MediaCheck(snapshot.RepositoryId) is { Healthy: false }, "noted by the repetition");
        Damage(album.ObjectAt(Sha("D")));
        Check(MediaRestore.Finish(album.Store).StateSaved, "after the object is back");
        SameAsSource(snapshot, targets, "finished");
    }
}
