using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using RadimHub.Archivist;
using RadimHub.Backup;

/// <summary>AR-07B, B-02 to B-05: the repository of originals, the pairing with an archive of Backup V2, the index and every way a backup can fail. Failures are set off at named steps, never by time.</summary>
internal static partial class Program
{
    private static (string, Action)[] MediaBackupTests =>
    [
        ("AR-07B R4: C by default; B, C and B again keep the folder and delete nothing", ModeKeepsEverything),
        ("AR-07B repository: an empty folder is started, a valid one joined with its identity, anything else refused untouched", RepositoryChoice),
        ("AR-07B content: an unchanged backup copies and reads nothing; new, changed, deleted and renamed files; the old version stays", ContentVersions),
        ("AR-07B manifest: strict reading refuses every damage, also one with a valid checksum", ManifestStrict),
        ("AR-07B completeness: obstacles are named, an incomplete backup needs a confirmation and stays incomplete", Completeness),
        ("AR-07B completeness: an unreadable subfolder, a link and a file in use are exceptions, never silently missing", Unreadable),
        ("AR-07B roots: shared, nested and separate folders; the deepest one owns a file; equal contents are stored once", NestedRoots),
        ("AR-07B pairing: only the archive with the same BackupId and fingerprint; a moved one is found by its identity", Pairing),
        ("AR-07B at once: an edit, a journal of R3, a restore and a changed original refuse the snapshot", ChangesMeanwhile),
        ("AR-07B at once: one writer of a repository from any profile; a lock left behind locks nothing", OneWriter),
        ("AR-07B resilience: a failure or a cancellation at any step leaves no snapshot and the next backup succeeds", FailuresAtEveryStep),
        ("AR-07B resilience: a killed process leaves no snapshot, only its own unfinished files are removed", KilledProcess),
        ("AR-07B index: used only for an unchanged file outside the window on a drive with exact times", IndexRules),
        ("AR-07B check: damaged, missing, orphaned and unknown things are reported, every object is read once, nothing changes", RepositoryVerified),
        ("AR-07B paths: collisions, leftovers of R3, links and overlaps stop the backup", DangerousPlaces),
        ("AR-07B status: says what is on the disk now, of the own catalogues only; an archive counts only by its identity", StatusTruth),
        ("AR-07B paths: a repository on a network path, also when it is another name of a local folder", NetworkRepository)
    ];

    private static readonly MediaHooks Later = new(Now: () => DateTime.UtcNow.AddSeconds(30)); // fresh files of a test would otherwise lie in the window of the index

    /// <summary>A profile with catalogues, folders with originals, archives of Backup V2 and a repository.</summary>
    private sealed class Album
    {
        private int _archives;
        public string Profile { get; }
        public string Repository { get; }
        public CatalogStore Store { get; }

        public Album(string profile = "modul", string repository = "uloziste", Func<IDisposable>? gate = null)
        {
            (Profile, Repository) = (At(profile), At(repository));
            Store = new(Profile, gate);
            Directory.CreateDirectory(Repository);
            if (MediaRepository.Look(Repository).State == RepositoryState.Empty) MediaRepository.Create(Repository).Dispose();
            Check(Store.SetMediaBackup(new(MediaBackupMode.CatalogAndMedia, Repository)), "mode B");
        }

        public string Catalog(string name, string? folder, params string[] links)
        {
            string json = new JsonObject
            {
                ["version"] = "1.7.0",
                ["postcards"] = new JsonArray([.. links.Select((l, i) => (JsonNode)new JsonObject { ["id"] = $"P{i + 1:000000}", ["title"] = "Z" + i, ["imageFrontRelativePath"] = l, ["imageFrontFileName"] = "x.jpg" })])
            }.ToJsonString();
            var plan = Plan(json);
            string id = Store.Import(Save($"in/{Guid.NewGuid():N}.json", Utf8(json)), plan, plan.Id, name).Id;
            if (folder != null) { Directory.CreateDirectory(At(folder)); Store.SetMediaFolder(name, At(folder)); }
            return id;
        }

        public string Archive() => ArchiveOf(Profile, At("katalogy", $"{Path.GetFileName(Profile)}-{++_archives}.rhbackup"));
        public MediaPlan Prepare(string? archive = null, bool full = false, MediaHooks? hooks = null) => MediaBackup.Prepare(Store, Repository, archive ?? Archive(), full, hooks ?? Later);
        public MediaBackupResult Run(MediaPlan plan, bool incomplete = false, MediaHooks? hooks = null, CancellationToken token = default) => MediaBackup.Run(Store, plan, plan.Id, incomplete, hooks ?? Later, null, token);
        public MediaBackupResult Backup(bool full = false) => Run(Prepare(full: full));
        public IReadOnlyList<SnapshotEntry> History() { using var repository = MediaRepository.Open(Repository); return repository.Snapshots(); }
        public string ObjectAt(string sha) => Path.Combine(Repository, "objects", "sha256", sha[..2], sha);
        public string[] Objects => [.. Directory.GetFiles(Path.Combine(Repository, "objects"), "*", SearchOption.AllDirectories).Select(p => Path.GetFileName(p)).Order(StringComparer.Ordinal)];
        public bool Tidy => !Directory.EnumerateFileSystemEntries(Path.Combine(Repository, "staging")).Any();
        public RepositoryCheck Verify() => MediaBackup.Verify(Store, Repository);
    }

    private static string ArchiveOf(string profile, string path, bool archivist = true)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var engine = new BackupEngine(new BackupRegistry([ArchivistTransfer.Backup(profile), BackupAdapter.Create("Jiny", 1, _ => ValueTask.FromResult(new Other(1)), _ => { })]));
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite);
        engine.WriteV2CandidateAsync(file, archivist ? [ArchivistTransfer.ComponentId] : ["Jiny"], default).GetAwaiter().GetResult();
        return path;
    }
    private sealed record Other(int Value);

    private static string Put(string path, string content) => Save(path, Utf8(content));
    private static string Sha(string content) => StrictJson.Sha256(Utf8(content));
    private static string Names(MediaSnapshot snapshot) => string.Join('|', snapshot.Files.Select(f => f.Path).Order(StringComparer.Ordinal));

    private static void ModeKeepsEverything()
    {
        Equal(MediaBackupSettings.Default, Store().MediaBackup, "the default is C");
        var album = new Album();
        Put("foto/a.jpg", "A"); album.Catalog("K", "foto", "a.jpg");
        album.Backup();
        string repository = Snapshot(album.Repository), photos = Snapshot(At("foto"));
        foreach (var mode in (MediaBackupMode[])[MediaBackupMode.CatalogOnly, MediaBackupMode.CatalogAndMedia])
        {
            Check(album.Store.SetMediaBackup(album.Store.MediaBackup with { Mode = mode }), "switch");
            Equal(new MediaBackupSettings(mode, album.Repository), new CatalogStore(album.Profile).MediaBackup, "remembered");
            Equal(repository, Snapshot(album.Repository), "the repository changed with the mode");
            Equal(photos, Snapshot(At("foto")), "the originals changed with the mode");
        }
        // The choice, the notes and the index belong to this computer: they are in no archive.
        string taken = string.Join('|', CatalogSnapshot.OfStore(album.Profile).Files.Select(f => f.Path));
        Check(File.Exists(Path.Combine(album.Profile, MediaIndex.FileName)) && !taken.Contains("media", StringComparison.Ordinal) && !taken.Contains("workspace", StringComparison.Ordinal), taken);
    }

    private static void RepositoryChoice()
    {
        Equal(RepositoryState.NotSet, MediaRepository.Look(null).State, "none");
        Equal(RepositoryState.Missing, MediaRepository.Look(At("neni")).State, "missing");
        Equal(RepositoryState.Missing, MediaRepository.Look(@"\\localhost\neexistuje-" + Guid.NewGuid().ToString("N")).State, "a share that is not there");
        Directory.CreateDirectory(At("nove"));
        Equal(RepositoryState.Empty, MediaRepository.Look(At("nove")).State, "empty");
        Check(!Directory.EnumerateFileSystemEntries(At("nove")).Any(), "looking wrote something");
        string id;
        using (var created = MediaRepository.Create(At("nove"))) id = created.Id;
        string made = Snapshot(At("nove"));
        // Joining from anywhere keeps the identity and writes nothing; starting it again is refused.
        Equal((RepositoryState.Ready, id), (MediaRepository.Look(At("nove")).State, MediaRepository.Look(At("nove") + "\\").Id), "joined");
        Refused("notEmpty", () => MediaRepository.Create(At("nove")));
        Equal(made, Snapshot(At("nove")), "joining changed the repository");

        Put("cizi/poznamka.txt", "x"); Put("cizi2/repository.json", """{"format":"jine","version":1}""");
        foreach (string foreign in (string[])["cizi", "cizi2"])
        {
            string before = Snapshot(At(foreign));
            Equal(RepositoryState.Foreign, MediaRepository.Look(At(foreign)).State, foreign);
            Refused("notEmpty", () => MediaRepository.Create(At(foreign)));
            Equal(before, Snapshot(At(foreign)), "a foreign folder changed");
        }
        // A copy made by a tool that leaves out empty folders is still the same repository. Without its contents it is damaged.
        Directory.CreateDirectory(At("kopie", "objects", "sha256")); Directory.CreateDirectory(At("kopie", "snapshots"));
        File.Copy(At("nove", "repository.json"), At("kopie", "repository.json"));
        string copied = Snapshot(At("kopie"));
        Equal((RepositoryState.Ready, id), (MediaRepository.Look(At("kopie")).State, MediaRepository.Look(At("kopie")).Id), "a copy without the empty folder");
        Check(Snapshot(At("kopie")) == copied && !Directory.Exists(At("kopie", "staging")), "looking changed the copy");
        Check(MediaBackup.Verify(Store(), At("kopie")).Healthy, "a check of the copy");
        Directory.Delete(At("kopie", "snapshots"));
        Equal(RepositoryState.Damaged, MediaRepository.Look(At("kopie")).State, "a copy without the snapshots");
        byte[] index = File.ReadAllBytes(At("nove", "repository.json"));
        string text = Encoding.UTF8.GetString(index);
        File.WriteAllText(At("nove", "repository.json"), text.Replace(id, new string('a', 32), StringComparison.Ordinal));
        Equal(RepositoryState.Damaged, MediaRepository.Look(At("nove")).State, "another identity with the old checksum");
        File.WriteAllText(At("nove", "repository.json"), text.Replace("\"version\": 1", "\"version\": 2", StringComparison.Ordinal));
        Equal(RepositoryState.Newer, MediaRepository.Look(At("nove")).State, "newer");
        File.Delete(At("nove", "repository.json"));
        Equal(RepositoryState.Empty, MediaRepository.Look(At("nove")).State, "only own empty folders are left, so it can be started again");
        Put("nove/objects/sha256/aa/" + new string('a', 64), "x");
        Check(MediaRepository.Look(At("nove")).State == RepositoryState.Foreign, "objects without their repository are never started over");

        // An interrupted start leaves nothing that would stop the next one.
        Directory.CreateDirectory(At("prerusene"));
        Refused("unavailable", () => MediaRepository.Create(At("prerusene"), new(Step: (step, _) => { if (step == "publish") throw new IOException("výpadek"); })));
        Equal(RepositoryState.Empty, MediaRepository.Look(At("prerusene")).State, "after an interrupted start");
        MediaRepository.Create(At("prerusene")).Dispose();
        Junction(At("odkaz"), At("prerusene"));
        Equal(RepositoryState.Refused, MediaRepository.Look(At("odkaz")).State, "a link");
        Directory.CreateDirectory(At("prerusene", "uvnitr"));
        Equal(RepositoryState.Refused, MediaRepository.Look(At("odkaz", "uvnitr")).State, "below a link");
        Equal(RepositoryState.Refused, MediaRepository.Look("relativni").State, "a relative path");
    }

    private static void ContentVersions()
    {
        var album = new Album();
        Put("foto/a.jpg", "první verze"); Put("foto/pod/složka/b.jpg", "B"); Put("foto/nespárovaný.tif", "C"); Put("foto/kopie.jpg", "B"); Put("foto/Thumbs.db", "cache"); Put("foto/prázdný.jpg", "");
        var old = new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc).AddTicks(1234567);
        File.SetLastWriteTimeUtc(At("foto", "a.jpg"), old);
        album.Catalog("K", "foto", "a.jpg", "pod/složka/b.jpg");
        string originals = Snapshot(At("foto"));

        var plan = album.Prepare();
        Equal((5, 3, true, "Thumbs.db", false), (plan.Files, plan.Unpaired, plan.Complete, string.Join('|', plan.Excluded), plan.NewBytesExact), "the first plan");
        var first = album.Run(plan);
        Equal((4, 1, 5), (first.NewObjects, first.ReusedFiles, first.ReadFiles), "the first backup reads all and stores equal contents once");
        Check(first.Snapshot is { Complete: true } && Names(first.Snapshot) == "a.jpg|kopie.jpg|nespárovaný.tif|pod/složka/b.jpg|prázdný.jpg", Names(first.Snapshot));
        Equal(old, first.Snapshot.Files.Single(f => f.Path == "a.jpg").ModifiedUtc, "the original time to 100 ns");
        Equal(plan.CatalogBackup, first.Snapshot.CatalogBackup, "the pairing");
        foreach (var file in first.Snapshot.Files) Equal(file.Sha256, StrictJson.Sha256(File.ReadAllBytes(album.ObjectAt(file.Sha256))), file.Path);
        Check(!File.ReadAllText(Directory.GetFiles(Path.Combine(album.Repository, "snapshots")).Single()).Contains(JsonPath(At("foto")), StringComparison.OrdinalIgnoreCase), "the path of the originals is in the manifest");

        // Nothing changed: no original and no object is opened for its content. Objects that nobody can read prove it.
        plan = album.Prepare();
        Equal((0L, true, 5), (plan.NewBytes, plan.NewBytesExact, plan.Reusable), "the plan of an unchanged backup");
        MediaBackupResult second;
        var held = Directory.GetFiles(Path.Combine(album.Repository, "objects"), "*", SearchOption.AllDirectories).Select(p => new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.None)).ToArray();
        try { second = album.Run(plan); } finally { foreach (var file in held) file.Dispose(); }
        Equal((0, 5, 0, 0L, 0L), (second.NewObjects, second.ReusedFiles, second.ReadFiles, second.SourceBytesRead, second.BytesWritten), "an unchanged backup");

        // A rename is read, because the index belongs to a path, but never copied again.
        File.Move(At("foto", "nespárovaný.tif"), At("foto", "přejmenovaný.tif"));
        var renamed = album.Backup();
        Equal((0, 5, 1, 0L), (renamed.NewObjects, renamed.ReusedFiles, renamed.ReadFiles, renamed.BytesWritten), "a rename");

        File.WriteAllText(At("foto", "a.jpg"), "druhá verze"); File.Delete(At("foto", "kopie.jpg")); Put("foto/nový.jpg", "nový");
        var third = album.Backup();
        Equal((2, 3), (third.NewObjects, third.ReusedFiles), "a change, a deletion and a new file");
        Equal("a.jpg|nový.jpg|pod/složka/b.jpg|prázdný.jpg|přejmenovaný.tif", Names(third.Snapshot), "the new state");
        // The first version is still there, whole and readable.
        var history = album.History();
        Equal(4, history.Count(h => h.Snapshot is { Complete: true }), "history");
        var oldest = history.Last().Snapshot!;
        Equal(first.Snapshot.Id, oldest.Id, "the order");
        Equal(Sha("první verze"), oldest.Files.Single(f => f.Path == "a.jpg").Sha256, "the old content in the old snapshot");
        Equal("první verze", File.ReadAllText(album.ObjectAt(Sha("první verze"))), "the old content");
        Check(album.Tidy && album.Verify().Healthy, "nothing unfinished is left");
        File.WriteAllText(At("foto", "a.jpg"), "první verze"); File.SetLastWriteTimeUtc(At("foto", "a.jpg"), old); File.Delete(At("foto", "nový.jpg")); File.Move(At("foto", "přejmenovaný.tif"), At("foto", "nespárovaný.tif")); Put("foto/kopie.jpg", "B");
        Equal(string.Join('|', originals.Split('\n').Select(l => l.Split('|')[^1])), string.Join('|', Snapshot(At("foto")).Split('\n').Select(l => l.Split('|')[^1])), "the contents of the originals");

        // The complete reading asks for every original again, and still copies nothing.
        var full = album.Backup(full: true);
        Equal((0, 5, 5), (full.NewObjects, full.ReusedFiles, full.ReadFiles), "a complete reading");
    }

    private static string JsonPath(string path) => path.Replace("\\", "\\\\", StringComparison.Ordinal);

    private static void ManifestStrict()
    {
        var album = new Album();
        Put("foto/a.jpg", "A"); Put("foto/pod/b.jpg", "BB");
        album.Catalog("K", "foto", "a.jpg", "chybi.jpg"); album.Catalog("L", "foto/pod", "b.jpg");
        var snapshot = album.Run(album.Prepare(), incomplete: true).Snapshot;
        byte[] good = snapshot.ToBytes();
        Equal(snapshot.Id, MediaSnapshot.Read(good).Id, "good");
        Check(MediaSnapshot.Read(good).ToBytes().AsSpan().SequenceEqual(good), "reading and writing again");
        // Any changed byte.
        for (int at = 0; at < good.Length; at += 7) { byte[] bad = [.. good]; bad[at] ^= 1; try { MediaSnapshot.Read(bad); } catch (MigrationException error) when (error.Code is "snapshotDamaged" or "newerFormat") { continue; } throw new InvalidOperationException($"accepted a change at {at}"); }
        Refused("snapshotDamaged", () => MediaSnapshot.Read(good[..^2]));
        Refused("snapshotDamaged", () => MediaSnapshot.Read([]));

        // Contents that nobody wrote, with a checksum that agrees.
        void Bad(string what, Action<JsonObject> change, string code = "snapshotDamaged")
        {
            var root = StrictJson.Parse(good).AsObject();
            root.Remove("checksum");
            change(root);
            byte[] bytes = SealedJson.Write(root);
            try { MediaSnapshot.Read(bytes); } catch (MigrationException error) { Equal(code, error.Code, what); return; }
            throw new InvalidOperationException("accepted: " + what);
        }
        static JsonObject File0(JsonObject r) => r["files"]![0]!.AsObject();
        Bad("version 3", r => r["version"] = 3, "newerFormat");
        Bad("version 0", r => r["version"] = 0, "newerFormat");
        Bad("v1 without catalogBackup", r => r["catalogBackup"] = null);
        Bad("v2 with catalogBackup", r => r["version"] = 2);
        // Valid v2 independent manifest (catalogBackup: null) round-trips byte-for-byte
        {
            var v2Root = StrictJson.Parse(good).AsObject();
            v2Root.Remove("checksum");
            v2Root["version"] = MediaSnapshot.IndependentVersion;
            v2Root["catalogBackup"] = null;
            byte[] v2Bytes = SealedJson.Write(v2Root);
            var v2Snap = MediaSnapshot.Read(v2Bytes);
            Check(v2Snap.IsIndependent && v2Snap.ManifestVersion == 2 && v2Snap.CatalogBackup == null, "v2 independent snapshot");
            Check(v2Snap.ToBytes().AsSpan().SequenceEqual(v2Bytes), "v2 round-trip bytes");
        }
        Bad("an unknown field", r => r["navic"] = 1);
        Bad("a missing field", r => r.Remove("totals"));
        Bad("the flag of completeness", r => r["complete"] = true);
        Bad("exceptions removed", r => r["exceptions"] = new JsonArray());
        Bad("an unknown reason", r => r["exceptions"]![0]!["reason"] = "nic");
        Bad("a count of files", r => r["totals"]!["files"] = 3);
        Bad("a count of bytes", r => r["totals"]!["bytes"] = 1);
        Bad("a wrong hash", r => File0(r)["sha256"] = new string('G', 64));
        Bad("a short hash", r => File0(r)["sha256"] = "ab");
        Bad("a negative length", r => File0(r)["length"] = -1);
        Bad("a time without a zone", r => File0(r)["modifiedUtc"] = "2001-02-03T04:05:06");
        Bad("a missing time", r => File0(r)["modifiedUtc"] = null);
        Bad("an unknown root", r => File0(r)["root"] = "r9");
        Bad("an identity", r => r["snapshotId"] = "../x");
        Bad("a backup without identity", r => r["catalogBackup"]!["backupId"] = Guid.Empty.ToString("D"));
        Bad("another contract of the fingerprint", r => r["catalogBackup"]!["contract"] = "radimnexus.archivist.snapshot/2");
        Bad("a circle of roots", r => { r["roots"]![0]!["parent"] = "r2"; r["roots"]![0]!["folder"] = "x"; });
        Bad("a catalogue twice", r => r["catalogs"]![1]!["id"] = r["catalogs"]![0]!["id"]!.DeepClone());
        Bad("a root without a catalogue", r => r["catalogs"]![1]!["root"] = "r1");
        foreach (string path in (string[])["../a.jpg", "/a.jpg", "C:/a.jpg", "//server/a.jpg", "a.jpg:proud", "pod\\a.jpg", "./a.jpg", "pod//a.jpg", "NUL", "com1.jpg", "tečka.", "mezera ", "", "pod/b.jpg", "a\u0001.jpg"]) Bad("the path " + path, r => File0(r)["path"] = path);
        Bad("the same path twice", r => { var f = File0(r).DeepClone(); r["files"]!.AsArray().Add(f); Totals(r); });
        Bad("paths that differ by case", r => { var f = File0(r).DeepClone(); f["path"] = "A.JPG"; r["files"]!.AsArray().Add(f); Totals(r); });
        Bad("paths that differ by composition", r => { foreach (string name in (string[])["P\u0159i.jpg", "Pr\u030Ci.jpg"]) { var f = File0(r).DeepClone(); f["path"] = name; r["files"]!.AsArray().Add(f); } Totals(r); });
        Bad("a file where a folder is", r => { var f = File0(r).DeepClone(); f["path"] = "a.jpg/c.jpg"; r["files"]!.AsArray().Add(f); Totals(r); });
        Bad("one content with two lengths", r => { var f = File0(r).DeepClone(); f["path"] = "c.jpg"; f["length"] = 5; r["files"]!.AsArray().Add(f); Totals(r); });

        // A manifest of another repository, or under another name, is not a snapshot of this one.
        string folder = Path.Combine(album.Repository, "snapshots"), file = Path.Combine(folder, snapshot.Id + ".json");
        File.Copy(file, Path.Combine(folder, new string('b', 32) + ".json"));
        var foreign = new MediaSnapshot(new string('c', 32), new string('d', 32), snapshot.CreatedUtc, snapshot.CatalogBackup, snapshot.Catalogs, snapshot.Roots, snapshot.Files, snapshot.Exceptions);
        File.WriteAllBytes(Path.Combine(folder, foreign.Id + ".json"), foreign.ToBytes());
        Equal("True False False", string.Join(' ', album.History().Select(h => h.Snapshot != null)), "listed, but only one can be used");

        static void Totals(JsonObject r)
        {
            var files = r["files"]!.AsArray();
            r["totals"] = new JsonObject { ["files"] = files.Count, ["bytes"] = files.Sum(f => long.Parse(f!["length"]!.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture)), ["objects"] = files.Select(f => f!["sha256"]!.GetValue<string>()).Distinct().Count() };
        }
    }

    private static void Completeness()
    {
        var album = new Album();
        Put("foto/a.jpg", "A");
        string first = album.Catalog("K", "foto", "a.jpg", "pod/chybi.jpg", "../mimo.jpg", "C:/stary/pocitac.jpg"), second = album.Catalog("Bez složky", null, "x.jpg", "y.jpg"), empty = album.Catalog("Bez médií", null);
        var plan = album.Prepare();
        Equal("noMediaFolder 2 |outsideScope 1 P000003#front|outsideScope 1 P000004#front|missing 1 P000002#front", string.Join('|', plan.Exceptions.OrderByDescending(e => e.Reason, StringComparer.Ordinal).Select(e => (e.Reason, e.Links, e.Link)).OrderBy(e => e.Reason == "missing" ? 2 : e.Reason == "outsideScope" ? 1 : 0).Select(e => $"{e.Reason} {e.Links} {e.Link}")), "the obstacles");
        Check(plan.Catalogs.Single(c => c.Id == empty) is { Root: null, Links: 0 } && !plan.Complete, "a catalogue without images needs no folder");
        Refused("incomplete", () => album.Run(plan));
        Equal(0, album.History().Count, "nothing was written without the confirmation");
        var partial = album.Run(plan, incomplete: true).Snapshot;
        Check(!partial.Complete && partial.Exceptions.SequenceEqual(plan.Exceptions) && Names(partial) == "a.jpg", "the confirmed state");
        Check(partial.Exceptions.Single(e => e.Reason == "missing") is { Path: "pod/chybi.jpg", Root: "r1" } m && m.Catalog == first && partial.Exceptions.Single(e => e.Reason == "noMediaFolder").Catalog == second, "the exact reasons");

        // A confirmation is for the obstacles that were shown. Another one during the backup ends it.
        plan = album.Prepare();
        Refused("sourceChanged", () => album.Run(plan, incomplete: true, hooks: Later with { Step = (step, _) => { if (step == "finish") File.Delete(At("foto", "a.jpg")); } }));
        Put("foto/a.jpg", "A");
        plan = album.Prepare();
        Refused("sourceChanged", () => album.Run(plan, incomplete: true, hooks: Later with { Step = (step, _) => { if (step == "finish") Put("foto/pod/chybi.jpg", "nalezený"); } }));
        Equal(1, album.History().Count, "a new trouble gave no snapshot");

        // Everything is put right: the complete one is another snapshot, the incomplete one stays what it was.
        album.Store.Commit(album.Store.Open("K"), c => { foreach (string id in (string[])["P000003", "P000004"]) c.ClearSlotImage(id, "front", DateTimeOffset.UtcNow); });
        Put("foto2/x.jpg", "X"); Put("foto2/y.jpg", "Y"); album.Store.SetMediaFolder("Bez složky", At("foto2"));
        var whole = album.Backup().Snapshot;
        var history = album.History();
        Check(whole.Complete && history.Count == 2 && history[0].Snapshot!.Id == whole.Id && !history[1].Snapshot!.Complete && history[1].Snapshot!.Exceptions.Count == 4, "history");

        // With no original at all there is nothing to confirm.
        Directory.Delete(At("foto"), true); Directory.Delete(At("foto2"), true);
        plan = album.Prepare();
        Equal("rootMissing|rootMissing", string.Join('|', plan.Exceptions.Select(e => e.Reason)), "folders that are gone");
        Equal(4, plan.Exceptions.Sum(e => e.Links), "how many links are in them");
        Refused("nothingToBackUp", () => album.Run(plan, incomplete: true));
    }

    private static void Unreadable()
    {
        var album = new Album();
        Put("foto/a.jpg", "A"); Put("foto/zamčená/b.jpg", "B"); Put("foto/držený.jpg", "C"); Put("jinde/d.jpg", "D");
        Junction(At("foto", "odkaz"), At("jinde"));
        album.Catalog("K", "foto", "a.jpg", "zamčená/b.jpg", "odkaz/d.jpg");
        var folder = new DirectoryInfo(At("foto", "zamčená"));
        Access(folder.FullName, deny: true);
        try
        {
            using (new FileStream(At("foto", "držený.jpg"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var plan = album.Prepare();
                Equal("fileNoAccess držený.jpg 0|folderLink odkaz 1|folderNoAccess zamčená 1", string.Join('|', plan.Exceptions.OrderBy(e => e.Path, StringComparer.Ordinal).Select(e => $"{e.Reason} {e.Path} {e.Links}")), "each with its reason; nobody claims to know how many files are inside");
                Check(plan.Files == 1 && !plan.Complete, "only what was read counts");
                var taken = album.Run(plan, incomplete: true).Snapshot;
                Check(Names(taken) == "a.jpg" && !taken.Complete, "the link was not followed");
            }
        }
        finally { Access(folder.FullName, deny: false); }
        Directory.Delete(At("foto", "odkaz"));
        album.Store.Commit(album.Store.Open("K"), c => c.ClearSlotImage("P000003", "front", DateTimeOffset.UtcNow));
        Check(album.Backup().Snapshot.Complete, "readable again");
        Equal("D", File.ReadAllText(At("jinde", "d.jpg")), "behind the link");

        static void Access(string path, bool deny)
        {
            using var process = Process.Start(new ProcessStartInfo("icacls.exe", deny ? $"\"{path}\" /deny \"{Environment.UserDomainName}\\{Environment.UserName}:(RX)\"" : $"\"{path}\" /remove:d \"{Environment.UserDomainName}\\{Environment.UserName}\"") { RedirectStandardOutput = true, UseShellExecute = false })!;
            process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            Equal(0, process.ExitCode, "icacls");
        }
    }

    private static void NestedRoots()
    {
        var album = new Album();
        Put("foto/a.jpg", "A"); Put("foto/dopisy/a.jpg", "dopis"); Put("foto/dopisy/staré/b.jpg", "starý"); Put("foto/dopisy/staré/c.jpg", "A"); Put("jinde/a.jpg", "A");
        album.Catalog("Vše", "foto", "a.jpg", "dopisy/a.jpg", "dopisy/staré/b.jpg"); album.Catalog("Stejná", "foto", "a.jpg"); album.Catalog("Staré", "foto/dopisy/staré", "b.jpg"); album.Catalog("Dopisy", "foto/dopisy", "a.jpg", "staré/c.jpg"); album.Catalog("Jiná", "jinde", "a.jpg");
        album.Store.SetMediaFolder("Stejná", At("foto").ToUpperInvariant());
        var plan = album.Prepare();
        Check(plan.Complete && plan.Files == 5, $"{plan.Files} files, each of them once");
        var result = album.Run(plan);
        Equal(3, result.NewObjects, "equal contents from three folders are stored once");
        var snapshot = result.Snapshot;
        string Root(string catalog) => snapshot.Catalogs.Single(c => c.Name == catalog).Root!;
        Equal(Root("Vše"), Root("Stejná"), "the same folder");
        Equal(4, snapshot.Roots.Count, "roots");
        Equal(2, snapshot.Trees.Count(), "trees for a restore");
        Equal("dopisy", snapshot.Place(Root("Dopisy")).Folder, "a nested root");
        Equal((Root("Vše"), "dopisy/staré"), snapshot.Place(Root("Staré")), "nested twice");
        Equal("b.jpg|c.jpg", string.Join('|', snapshot.Files.Where(f => f.Root == Root("Staré")).Select(f => f.Path)), "the deepest root owns the files");
        Equal("a.jpg", string.Join('|', snapshot.Files.Where(f => f.Root == Root("Dopisy")).Select(f => f.Path)), "and nobody else");
        Equal("a.jpg|dopisy/a.jpg|dopisy/staré/b.jpg|dopisy/staré/c.jpg", string.Join('|', snapshot.Files.Select(f => snapshot.Place(f)).Where(p => p.Tree == Root("Vše")).Select(p => p.Path).Order(StringComparer.Ordinal)), "one tree without copies");
    }

    private static void Pairing()
    {
        var album = new Album();
        Put("foto/a.jpg", "A");
        album.Catalog("K", "foto", "a.jpg");
        Refused("archiveMissing", () => album.Prepare(At("katalogy", "neni.rhbackup")));
        Refused("archiveWithoutArchivist", () => album.Prepare(ArchiveOf(album.Profile, At("katalogy", "bez.rhbackup"), archivist: false)));
        string archive = album.Archive();
        byte[] bytes = File.ReadAllBytes(archive);
        bytes[bytes.Length / 2] ^= 1;
        Refused("archiveInvalid", () => album.Prepare(Save("katalogy/poskozena.rhbackup", bytes)));
        // Every change of the catalogues needs a new archive; an unchanged state can use the old one.
        var plan = album.Prepare(archive);
        album.Store.Commit(album.Store.Open("K"), Added);
        Refused("notPaired", () => album.Prepare(archive));
        Refused("catalogsChanged", () => album.Run(plan));
        string fresh = album.Archive(), again = album.Archive();
        var first = album.Run(album.Prepare(fresh)).Snapshot;
        Equal(first.CatalogBackup!.Fingerprint, album.Run(album.Prepare(again)).Snapshot.CatalogBackup!.Fingerprint, "the same state in two archives");
        Equal(("modul-2.rhbackup", fresh), (first.CatalogBackup!.HintName, first.CatalogBackup!.HintPath), "the hint");
        // The fingerprint agrees, but it is another backup.
        Check(first.CatalogBackup.Matches(MediaBackup.ReadArchive(fresh)) && !first.CatalogBackup.Matches(MediaBackup.ReadArchive(again)) && !first.CatalogBackup.Matches(MediaBackup.ReadArchive(archive)), "identity");
        Directory.CreateDirectory(At("presunuto"));
        File.Move(fresh, At("presunuto", "jiný název.rhbackup"));
        Check(first.CatalogBackup.Matches(MediaBackup.ReadArchive(At("presunuto", "jiný název.rhbackup"))), "a moved and renamed archive");
        // An archive that is gone or exchanged before the end gives no snapshot.
        int count = album.History().Count;
        string next = album.Archive();
        plan = album.Prepare(next);
        Refused("archiveMissing", () => album.Run(plan, hooks: Later with { Step = (step, _) => { if (step == "finish") File.Delete(next); } }));
        File.Copy(again, next);
        Refused("notPaired", () => album.Run(plan));
        Equal(count, album.History().Count, "no snapshot");
        Refused("planMismatch", () => MediaBackup.Run(album.Store, plan, new string('0', 64), false));
    }

    private static void ChangesMeanwhile()
    {
        bool restoring = false;
        var album = new Album(gate: () => restoring ? throw new IOException("obnova") : new MemoryStream());
        Put("foto/a.jpg", "A"); Put("foto/b.jpg", "BB");
        string id = album.Catalog("K", "foto", "a.jpg", "b.jpg");
        string journal = Path.Combine(album.Profile, "managed", $"c-{id}.{ImageRenameEngine.JournalFileName}");
        void During(string code, string step, Action change, Action? back = null)
        {
            var plan = album.Prepare();
            bool done = false;
            Refused(code, () => album.Run(plan, hooks: Later with { Step = (at, _) => { if (at == step && !done) { done = true; change(); } } }));
            back?.Invoke();
            Check(done && album.History().Count == 0 && album.Tidy, $"{code} at {step}: {done}");
        }
        // The long copying holds neither the catalogues nor the gate: an edit goes through and the backup then refuses itself.
        During("catalogsChanged", "read", () => album.Store.Commit(album.Store.Open("K"), Added));
        During("catalogsUnavailable", "finish", () => File.WriteAllText(journal, "{}"), () => File.Delete(journal));
        During("writeBlocked", "finish", () => restoring = true, () => restoring = false);
        File.WriteAllText(journal, "{}");
        Refused("catalogsUnavailable", () => album.Prepare(At("katalogy", "modul-1.rhbackup")));
        File.Delete(journal);
        // The originals: a change before the reading, between it and the end, a new file, another folder, the same length and time.
        Put("foto/a.jpg", "A nové"); Put("foto/b.jpg", "BB nové"); // contents that no earlier attempt has stored, so they are really read
        During("sourceChanged", "object", () => File.WriteAllText(At("foto", "b.jpg"), "změněný"), () => File.WriteAllText(At("foto", "b.jpg"), "BB"));
        During("sourceChanged", "finish", () => File.WriteAllText(At("foto", "a.jpg"), "Ž"), () => File.WriteAllText(At("foto", "a.jpg"), "A"));
        During("sourceChanged", "finish", () => Put("foto/nový.jpg", "N"), () => File.Delete(At("foto", "nový.jpg")));
        During("sourceChanged", "finish", () => { Directory.CreateDirectory(At("jina")); album.Store.SetMediaFolder("K", At("jina")); }, () => album.Store.SetMediaFolder("K", At("foto")));
        During("sourceChanged", "finish", () => { var time = File.GetLastWriteTimeUtc(At("foto", "a.jpg")); File.WriteAllText(At("foto", "a.jpg"), "X"); File.SetLastWriteTimeUtc(At("foto", "a.jpg"), time); }, () => File.WriteAllText(At("foto", "a.jpg"), "A"));
        // While an original is being read, nobody can write it.
        bool locked = false;
        var result = album.Run(album.Prepare(full: true), hooks: Later with { Step = (step, path) => { if (step == "read") locked |= !Try(() => File.WriteAllText(At("foto", path), "během čtení")); } });
        Check(locked && result.Snapshot.Complete, "an original was written during its reading");
        // The manifest appears under the hold, so an edit waits for it and does not come between the check and the snapshot.
        var wait = StoreTurn.Wait;
        bool edited = true;
        try
        {
            StoreTurn.Wait = TimeSpan.Zero;
            album.Run(album.Prepare(), hooks: Later with { Step = (step, _) => { if (step == "manifest") try { album.Store.Commit(album.Store.Open("K"), Added); } catch (MigrationException error) when (error.Code == "storeBusy") { edited = false; } } });
        }
        finally { StoreTurn.Wait = wait; }
        Check(!edited, "an edit came between the last check and the manifest");
    }

    private static void OneWriter()
    {
        var album = new Album();
        var other = new Album("modul2");
        Equal(MediaRepository.Look(album.Repository).Id, MediaRepository.Look(other.Repository).Id, "the second profile joined the repository");
        Put("foto/a.jpg", "A"); Put("foto2/a.jpg", "A"); Put("foto2/b.jpg", "B");
        album.Catalog("K", "foto", "a.jpg"); other.Catalog("K", "foto2", "a.jpg", "b.jpg");
        var plan = other.Prepare(ArchiveOf(other.Profile, At("katalogy", "druhy.rhbackup")));
        bool asked = false;
        album.Run(album.Prepare(), hooks: Later with
        {
            Step = (step, _) =>
            {
                if (step != "finish") return;
                asked = true;
                try { other.Run(plan); throw new InvalidOperationException("two writers at once"); }
                catch (MigrationException error) { Equal("repositoryBusy", error.Code, "the second writer"); Check(error.Message.Contains(Environment.MachineName, StringComparison.OrdinalIgnoreCase), error.Message); }
                try { other.Verify(); throw new InvalidOperationException("a check during a backup"); } catch (MigrationException error) { Equal("repositoryBusy", error.Code, "a check"); }
            }
        });
        Check(asked, "nothing was tried");
        var second = other.Run(plan);
        Equal((1, 1), (second.NewObjects, second.ReusedFiles), "the other profile uses what the first one stored");
        Equal(2, album.History().Select(h => h.Snapshot!.Catalogs.Single().Id).Distinct().Count(), "each snapshot keeps the catalogues of its own profile");

        // The file of the lock says that somebody works, but nobody has it open: it locks nothing, however it looks.
        string file = Path.Combine(album.Repository, "repository.lock");
        File.WriteAllText(file, """{"operation":"x","computer":"JINY","startedUtc":"2001-01-01T00:00:00.0000000Z"}""");
        album.Backup();
        // A real owner of any age is never put aside, and neither is another process.
        using (var held = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.Read)) { File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddYears(-1)); Refused("repositoryBusy", () => album.Run(album.Prepare())); }
        using var process = Child("--media-lock=" + album.Repository);
        Equal("locked", process.StandardOutput.ReadLine(), "the other process");
        Refused("repositoryBusy", () => album.Run(album.Prepare()));
        process.Kill(); process.WaitForExit();
        album.Backup(); // the system let the lock of the killed process go
        // A lock that was lost during the work ends the backup before the manifest.
        int count = album.History().Count;
        Put("foto/c.jpg", "C");
        plan = album.Prepare();
        using var repository = MediaRepository.Open(album.Repository);
        var mine = RepositoryLock.Enter(repository, new string('e', 32));
        mine.Dispose();
        Refused("lockLost", () => mine.Require(repository));
        Equal(count, album.History().Count, "no snapshot");
    }

    private static Process Child(string argument) => Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"\"{argument}\"") { RedirectStandardOutput = true, RedirectStandardInput = true, UseShellExecute = false, StandardOutputEncoding = Encoding.UTF8 })!;

    /// <summary>The other side of <see cref="OneWriter"/> and <see cref="KilledProcess"/>.</summary>
    private static int MediaChild(string argument)
    {
        if (argument.StartsWith("--media-lock=", StringComparison.Ordinal))
        {
            using var repository = MediaRepository.Open(argument[13..]);
            using var held = RepositoryLock.Enter(repository, Guid.NewGuid().ToString("N"));
            Console.WriteLine("locked");
            Console.ReadLine();
            return 0;
        }
        if (argument.StartsWith("--media-kill-restore=", StringComparison.Ordinal))
        {
            string[] what = argument["--media-kill-restore=".Length..].Split('|');
            var catalogs = new CatalogStore(what[0]);
            var restore = MediaRestore.Prepare(catalogs, what[1], what[2], new Dictionary<string, string> { ["r1"] = what[3] }, null);
            MediaRestore.Run(catalogs, restore, restore.Id, false, new MediaHooks(Step: (step, path) => { if (step == what[4] && path == what[5]) Process.GetCurrentProcess().Kill(); }));
            return 0;
        }
        string[] parts = argument["--media-kill=".Length..].Split('|');
        var hooks = Later with { Step = (step, _) => { if (step == parts[3]) Process.GetCurrentProcess().Kill(); } };
        var store = new CatalogStore(parts[0]);
        var plan = MediaBackup.Prepare(store, parts[1], parts[2], false, hooks);
        MediaBackup.Run(store, plan, plan.Id, false, hooks);
        return 0;
    }

    private static void FailuresAtEveryStep()
    {
        var album = new Album();
        Put("foto/a.jpg", "A"); Put("foto/b.jpg", "BB"); Put("foto/c.jpg", "CCC");
        album.Catalog("K", "foto", "a.jpg");
        string originals = Snapshot(At("foto"));
        int round = 0;
        foreach (var (step, error, code) in ((string, Exception, string)[])
        [
            ("object", new IOException("výpadek"), "unavailable"), ("write", new IOException("plno", unchecked((int)0x80070070)), "noSpace"), ("written", new UnauthorizedAccessException("odepřeno"), "accessDenied"),
            ("read", new IOException("zdroj"), "sourceChanged"), ("publishObject", new IOException("síť", unchecked((int)0x80070040)), "unavailable"), ("objectPublished", new IOException("síť"), "unavailable"),
            ("publish", new IOException("plno", unchecked((int)0x80070070)), "noSpace"), ("manifest", new OperationCanceledException(), "")
        ])
        {
            Put("foto/c.jpg", "obsah " + ++round); // there is always something to copy
            var plan = album.Prepare();
            int before = album.History().Count;
            var hooks = Later with { Step = (at, _) => { if (at == step) throw error; } };
            if (code == "") Cancelled(() => album.Run(plan, hooks: hooks)); else Refused(code, () => album.Run(plan, hooks: hooks));
            Equal(before, album.History().Count, step + ": a snapshot of an unfinished backup");
            Check(album.Tidy && album.Store.Local.MediaOperations(MediaRepository.Look(album.Repository).Id!).Count == 0, step + ": unfinished files are left");
            foreach (string sha in album.Objects) Equal(sha, StrictJson.Sha256(File.ReadAllBytes(album.ObjectAt(sha))), step + ": an object that is not whole");
            Check(album.Run(plan).Snapshot.Complete, step + ": the repeated backup");
        }
        // No space before the first byte, and a cancellation during a long reading.
        Put("foto/c.jpg", "něco nového");
        var small = album.Prepare(hooks: Later with { Free = _ => 10 });
        Equal(10L, small.FreeSpace, "shown before");
        int all = album.History().Count;
        Refused("noSpace", () => album.Run(small, hooks: Later with { Free = _ => 10 }));
        using (var cancel = new CancellationTokenSource())
            Cancelled(() => album.Run(album.Prepare(), hooks: Later with { Step = (at, _) => { if (at == "write") cancel.Cancel(); } }, token: cancel.Token));
        // The repository disappears, then comes back.
        string away = album.Repository + "-odpojeno";
        Directory.Move(album.Repository, away);
        Refused("unavailable", () => album.Run(small));
        Refused("unavailable", () => album.Prepare());
        Directory.Move(away, album.Repository);
        // After the manifest appeared the backup is done, whatever the network says then.
        var done = album.Run(album.Prepare(), hooks: Later with { Step = (at, path) => { if (at == "published" && path.Contains("snapshots", StringComparison.Ordinal)) throw new IOException("ztracená odpověď", unchecked((int)0x80070040)); } });
        Equal(all + 1, album.History().Count, "a snapshot that exists is a success");
        Check(album.History()[0].Snapshot!.Id == done.Snapshot.Id && album.Verify().Healthy, "and it is whole");
        // Another repository in the same folder is not the confirmed one.
        var confirmed = album.Prepare();
        Directory.Move(album.Repository, away); Directory.CreateDirectory(album.Repository); MediaRepository.Create(album.Repository).Dispose();
        Refused("repositoryChanged", () => album.Run(confirmed));
        File.WriteAllText(At("foto", "c.jpg"), "CCC");
        Equal(string.Join('|', originals.Split('\n').Select(l => l.Split('|')[^1])), string.Join('|', Snapshot(At("foto")).Split('\n').Select(l => l.Split('|')[^1])), "the originals");
    }

    private static void KilledProcess()
    {
        var album = new Album();
        Put("foto/a.jpg", "A"); Put("foto/b.jpg", "BB");
        album.Catalog("K", "foto", "a.jpg", "b.jpg");
        string archive = album.Archive(), foreign = new('f', 32);
        Put("uloziste/staging/" + foreign + "/000001.tmp", "jiný počítač");
        foreach (string step in (string[])["written", "objectPublished", "publish"])
        {
            Put("foto/a.jpg", "A " + step); // something new to copy in every round
            using (var process = Child($"--media-kill={album.Profile}|{album.Repository}|{archive}|{step}")) { process.StandardOutput.ReadToEnd(); process.WaitForExit(); Check(process.ExitCode != 0, step + ": it was not killed"); }
            Equal(0, album.History().Count, step + ": a snapshot of a killed backup");
            Equal(2, Directory.GetDirectories(Path.Combine(album.Repository, "staging")).Length, step + ": the test left nothing behind");
            // The next start of the same profile knows its own operation and removes exactly that.
            Refused("planMismatch", () => MediaBackup.Run(album.Store, album.Prepare(archive), "", false));
            Cancelled(() => album.Run(album.Prepare(archive), hooks: Later with { Step = (at, _) => { if (at == "finish") throw new OperationCanceledException(); } }));
            Equal(foreign, Path.GetFileName(Directory.GetDirectories(Path.Combine(album.Repository, "staging")).Single()), step + ": only own files are removed");
        }
        Check(album.Run(album.Prepare(archive)).Snapshot.Complete, "after the restart");
        Equal((1, true), (album.Verify().Unfinished, album.Verify().Healthy), "unfinished files of others are reported");
    }

    private static void IndexRules()
    {
        var album = new Album();
        Put("foto/a.jpg", "AAAA");
        album.Catalog("K", "foto", "a.jpg");
        string path = At("foto", "a.jpg"), index = Path.Combine(album.Profile, MediaIndex.FileName);
        var clock = DateTime.UtcNow;
        string format = "NTFS";
        var hooks = new MediaHooks(Now: () => clock, Format: _ => format);
        int Read() => album.Run(album.Prepare(hooks: hooks), hooks: hooks).ReadFiles;
        long changed = Facts().Changed;
        // Racy: the file changed less than the window before the reading. It is read again every time until the window is over.
        clock = DateTime.FromFileTimeUtc(changed).AddSeconds(1);
        Equal((1, 1), (Read(), Read()), "inside the window");
        clock = DateTime.FromFileTimeUtc(changed) + MediaIndex.Window;
        Equal((1, 1), (Read(), Read()), "exactly at its edge");
        clock = DateTime.FromFileTimeUtc(changed) + MediaIndex.Window + TimeSpan.FromMilliseconds(1);
        Equal((1, 0), (Read(), Read()), "after it");
        format = "FAT32"; Equal(1, Read(), "coarse times are never trusted");
        format = "exFAT"; Equal(1, Read(), "nor those of exFAT");
        format = "NTFS"; Equal(0, Read(), "exact times");
        // The clock went back: the reading of the index lies in the future.
        var kept = clock;
        clock = kept.AddMinutes(-5); Equal(1, Read(), "a reading from the future");
        clock = kept.AddMinutes(5); Equal((1, 0), (Read(), Read()), "read again and known");
        // The content changed, the length and the time are the same: the time of the change of the file gives it away.
        var time = File.GetLastWriteTimeUtc(path);
        File.WriteAllText(path, "BBBB"); File.SetLastWriteTimeUtc(path, time);
        clock = DateTime.UtcNow.AddMinutes(10);
        var result = album.Run(album.Prepare(hooks: hooks), hooks: hooks);
        Equal((1, 1, Sha("BBBB")), (result.ReadFiles, result.NewObjects, result.Snapshot.Files.Single().Sha256), "a change that keeps the length and the time");
        // A time in the future, another file under the same name, a missing, damaged and foreign index.
        File.SetLastWriteTimeUtc(path, clock.AddDays(1)); Equal((1, 1), (Read(), Read()), "a time in the future");
        File.SetLastWriteTimeUtc(path, time); Equal((1, 0), (Read(), Read()), "back in the past");
        byte[] good = File.ReadAllBytes(index);
        foreach (string bad in (string[])["", "{", "[]", Encoding.UTF8.GetString(good).Replace(Sha("BBBB"), Sha("AAAA"), StringComparison.Ordinal), Encoding.UTF8.GetString(good).Replace("\"version\": 1", "\"version\": 2", StringComparison.Ordinal)])
        {
            File.WriteAllText(index, bad);
            result = album.Run(album.Prepare(hooks: hooks), hooks: hooks);
            Equal((1, Sha("BBBB")), (result.ReadFiles, result.Snapshot.Files.Single().Sha256), "a damaged index");
        }
        File.Delete(index); Equal((1, 0), (Read(), Read()), "a missing index");
        // The object that the index promises is gone, so the original is read and stored again.
        File.Delete(album.ObjectAt(Sha("BBBB")));
        result = album.Run(album.Prepare(hooks: hooks), hooks: hooks);
        Equal((1, 1), (result.ReadFiles, result.NewObjects), "a missing object");

        FileFacts Facts() { using var handle = FileHandle.Read(path); return FileHandle.Facts(handle); }
    }

    private static void RepositoryVerified()
    {
        var album = new Album();
        string[] all = ["jedna", "dva dva", "tři tři tři", "čtyři"];
        for (int i = 0; i < all.Length; i++) { Put($"foto/{i}.jpg", all[i]); Put($"foto/kopie {i}.jpg", all[i]); }
        album.Catalog("K", "foto", "0.jpg");
        album.Backup(); album.Backup();
        var read = new List<string>();
        using (var repository = MediaRepository.Open(album.Repository, new(Step: (step, what) => { if (step == "verify") read.Add(what); })))
        {
            var check = repository.Verify();
            Check(check is { Healthy: true, Snapshots: 2, Objects: 4 } && check.Orphans.Count + check.Unknown.Count + check.Unfinished == 0, "healthy");
            Check(read.Count == 4 && read.Distinct().Count() == 4, $"each object once, {read.Count}");
        }
        Equal(true, album.Verify().Healthy, "remembered");
        string Object(int i) => album.ObjectAt(Sha(all[i]));
        // The same length and time, one bit: the quick backup cannot see it and does not say it did; the check does.
        var time = File.GetLastWriteTimeUtc(Object(0));
        byte[] bytes = File.ReadAllBytes(Object(0)); bytes[1] ^= 1; File.WriteAllBytes(Object(0), bytes); File.SetLastWriteTimeUtc(Object(0), time);
        Check(album.Backup().Snapshot.Complete, "a quick backup looks at the length only");
        File.Delete(Object(1));
        File.AppendAllText(Object(2), "x");
        Put("uloziste/objects/sha256/aa/" + new string('a', 64), "sirotek"); Put("uloziste/objects/sha256/aa/cizi.txt", "x"); Put("uloziste/poznamka.txt", "x"); Put("uloziste/snapshots/cizi.txt", "x");
        File.WriteAllText(Path.Combine(album.Repository, "snapshots", new string('b', 32) + ".json"), "{}");
        string before = WithoutLock();
        var found = album.Verify();
        Equal(string.Join('|', new[] { Sha(all[0]) + " content", Sha(all[1]) + " missing", Sha(all[2]) + " length" }.Order(StringComparer.Ordinal)), string.Join('|', found.Damaged.Select(d => $"{d.Sha256} {d.Kind}")), "damage");
        Check(found.Damaged.All(d => d.Snapshots.Count == 3) && found.BadSnapshots.Single().Problem != null, "which snapshots are affected");
        Equal(new string('a', 64), found.Orphans.Single(), "orphans");
        Equal("objects/sha256/aa/cizi.txt|poznamka.txt|snapshots/cizi.txt", string.Join('|', found.Unknown), "unknown things");
        Equal(before, WithoutLock(), "the check changed or deleted something");
        string WithoutLock() => string.Join('\n', Snapshot(album.Repository).Split('\n').Where(l => !l.StartsWith("repository.lock|", StringComparison.Ordinal))); // the check is a user of the repository and locks it
        // A known defect is not forgotten: the next backup reads the suspicious object whole and refuses it with its place.
        Check(album.Store.Local.MediaCheck(MediaRepository.Look(album.Repository).Id!) is { Healthy: false, Damaged.Count: 3 }, "remembered");
        foreach (int i in (int[])[0, 2])
            try { album.Backup(); throw new InvalidOperationException("a damaged object was used"); }
            catch (MigrationException error) { Check(error.Code == "objectDamaged" && error.Message.Contains(MediaRepository.PlaceOf(Sha(all[i])), StringComparison.Ordinal), $"{error.Code} {error.Message}"); File.Move(Object(i), At("stranou" + i)); }
        // The damaged ones were moved away as advised; the originals still exist, so the next backup heals also the history.
        Check(album.Backup() is { Snapshot.Complete: true, NewObjects: 1 }, "healed"); // the refused attempts stored the other two
        File.Delete(Path.Combine(album.Repository, "snapshots", new string('b', 32) + ".json"));
        Check(album.Verify().Healthy && album.Store.Local.MediaCheck(MediaRepository.Look(album.Repository).Id!)!.Healthy, "healthy again");
    }

    private static void StatusTruth()
    {
        var album = new Album();
        Put("foto/a.jpg", "A"); Put("foto/b.jpg", "B"); album.Catalog("K", "foto", "a.jpg", "b.jpg");
        Equal((RepositoryState.Ready, 0, true), (MediaStatus.Read(album.Store).Look.State, MediaStatus.Read(album.Store).Snapshots.Count, MediaStatus.Read(album.Store).LastComplete == null), "nothing yet");
        string archive = album.Archive();
        var complete = album.Run(album.Prepare(archive)).Snapshot;
        File.Delete(At("foto", "b.jpg"));
        var partial = album.Run(album.Prepare(), incomplete: true).Snapshot;
        // Another profile with the same repository has made none of them.
        var other = new Album("modul2"); Put("foto2/c.jpg", "C"); other.Catalog("Jiný", "foto2", "c.jpg");
        Check(MediaStatus.Read(other.Store) is { LastComplete: null, LastIncomplete: null, Snapshots.Count: 2 }, "backups of another profile are not its own");
        var foreign = other.Backup().Snapshot;
        Check(MediaStatus.Read(album.Store) is { Check: null } read && read.LastComplete?.Id == complete.Id && read.LastIncomplete?.Id == partial.Id && read.Snapshots[0].Snapshot?.Id == foreign.Id, "the last own ones");

        Equal(archive, MediaStatus.FindArchive(album.Store, complete), "the archive at its place");
        string moved = Path.Combine(New("jinde"), "jiný název.rhbackup");
        File.Move(archive, moved);
        Check(MediaStatus.FindArchive(album.Store, complete) == null, "an archive that is gone");
        // Another one under the same name is not it, neither found nor given by hand.
        File.Copy(album.Archive(), archive);
        Check(MediaStatus.FindArchive(album.Store, complete) == null, "another archive of the same name");
        Refused("notPaired", () => MediaStatus.RememberArchive(album.Store, complete, archive));
        MediaStatus.RememberArchive(album.Store, complete, moved);
        Equal(moved, MediaStatus.FindArchive(new CatalogStore(album.Profile), complete), "the one that the user found, also after a restart");
        File.WriteAllText(moved, "poškozený");
        Check(MediaStatus.FindArchive(album.Store, complete) == null, "a damaged archive");

        // The result of the check speaks until the next one; a repository that went away hides the old success.
        File.WriteAllText(album.ObjectAt(Sha("A")), "X");
        Check(!album.Verify().Healthy && MediaStatus.Read(album.Store).Check is { Healthy: false } note && note.Damaged.Contains(Sha("A")), "the damage is remembered");
        File.WriteAllText(album.ObjectAt(Sha("A")), "A");
        Check(album.Verify().Healthy && MediaStatus.Read(album.Store).Check is { Healthy: true }, "repaired");
        Directory.Move(album.Repository, album.Repository + "-pryc");
        Check(MediaStatus.Read(album.Store) is { Look.State: RepositoryState.Missing, LastComplete: null, Check: null, Snapshots.Count: 0 }, "a repository that went away");

        Check(MediaStatus.RepositoryProblem(album.Store, New("foto/uvnitř")) != null && MediaStatus.RepositoryProblem(album.Store, New("modul/uvnitř")) != null && MediaStatus.RepositoryProblem(album.Store, At()) != null, "an overlap");
        Check(MediaStatus.RepositoryProblem(album.Store, New("vedle")) == null && MediaStatus.RepositoryProblem(album.Store, At("neni")) == null, "a free place");
    }

    private static void DangerousPlaces()
    {
        var album = new Album();
        Put("foto/a.jpg", "A");
        album.Catalog("K", "foto", "a.jpg");
        // NTFS keeps both compositions of one name, another system would not.
        Put("foto/P\u0159i.jpg", "1"); Put("foto/Pr\u030Ci.jpg", "2");
        Refused("nameCollision", () => album.Prepare());
        File.Delete(At("foto", "Pr\u030Ci.jpg"));
        Put("foto/slo\u017Eka/1.jpg", "1"); Put("foto/sloz\u030Cka/2.jpg", "2");
        Refused("nameCollision", () => album.Prepare());
        Directory.Delete(At("foto", "sloz\u030Cka"), true);
        Put("foto/pod/.ar06a-case-0123456789abcdef0123456789abcdef.tmp", "jediná kopie");
        Refused("renameLeftover", () => album.Prepare());
        File.Delete(At("foto", "pod", ".ar06a-case-0123456789abcdef0123456789abcdef.tmp"));
        Put("foto/.archivist-copy-0123456789abcdef0123456789abcdef.tmp", "nedokončená kopie");
        File.WriteAllText(@"\\?\" + At("foto", "nul.jpg"), "rezervovaný název"); File.WriteAllText(@"\\?\" + At("foto", "tečka."), "název, který jiné programy neotevřou");
        string deep = string.Join('\\', Enumerable.Repeat(new string('d', 60), 5)) + "\\dlouhá.jpg";
        Put("foto/" + deep, "dlouhá cesta");
        File.WriteAllText(At("foto", "a.jpg:proud"), "jiný proud");
        var plan = album.Prepare();
        Equal("badName nul.jpg|badName tečka.", string.Join('|', plan.Exceptions.Select(e => $"{e.Reason} {e.Path}").Order(StringComparer.Ordinal)), "names that could not be restored safely");
        Equal(1, plan.Excluded.Count, "own unfinished copies are left out and shown");
        var partial = album.Run(plan, incomplete: true).Snapshot;
        Check(partial.Files.Any(f => f.Path == deep.Replace('\\', '/')) && At("foto", deep).Length > 320, "a long path");
        File.Delete(@"\\?\" + At("foto", "nul.jpg")); File.Delete(@"\\?\" + At("foto", "tečka."));

        // The folders must be apart, whichever of them is inside which.
        Directory.CreateDirectory(At("foto", "archiv"));
        string inside = ArchiveOf(album.Profile, At("foto", "archiv", "z.rhbackup"));
        Refused("overlap", () => album.Prepare(inside));
        Directory.Delete(At("foto", "archiv"), true);
        void Apart(string media, string repository)
        {
            Directory.CreateDirectory(At(repository));
            if (MediaRepository.Look(At(repository)).State == RepositoryState.Empty) MediaRepository.Create(At(repository)).Dispose();
            Directory.CreateDirectory(At(media));
            album.Store.SetMediaFolder("K", At(media));
            Refused("overlap", () => MediaBackup.Prepare(album.Store, At(repository), album.Archive(), false, Later));
        }
        Apart("media1", "media1/uloziste"); Apart("uloziste2/media", "uloziste2"); Apart("spolecna", "spolecna"); Apart("modul/media", "uloziste"); Apart("foto", "modul/uloziste");
        // Another repository among the originals, also one that this profile does not use.
        Directory.CreateDirectory(At("foto", "cizi uloziste"));
        MediaRepository.Create(At("foto", "cizi uloziste")).Dispose();
        album.Store.SetMediaFolder("K", At("foto"));
        Refused("overlap", () => album.Prepare());
        Directory.Delete(At("foto", "cizi uloziste"), true);
        // A folder that became a link after it was set.
        Directory.Move(At("foto"), At("foto skutecna")); Junction(At("foto"), At("foto skutecna"));
        Refused("rootRefused", () => album.Prepare());
    }

    private static void NetworkRepository()
    {
        string share = $@"\\localhost\{_root[0]}${_root[2..]}";
        if (!Directory.Exists(share)) throw new SkipException("the share of the drive is not available");
        var album = new Album();
        Put("foto/a.jpg", "A"); Put("foto/pod/b.jpg", "B");
        album.Catalog("K", "foto", "a.jpg");
        string remote = Path.Combine(share, "uloziste");
        Equal((RepositoryState.Ready, MediaRepository.Look(album.Repository).Id, remote), (MediaRepository.Look(remote).State, MediaRepository.Look(remote).Id, MediaRepository.Look(remote).Folder), "the same repository by its network path");
        MediaPlan Prepare(string repository) => MediaBackup.Prepare(album.Store, repository, album.Archive(), false, Later);
        var plan = Prepare(remote);
        Check(plan.FreeSpace > 0, "free space of a share");
        var first = album.Run(plan);
        Equal((2, 0), (first.NewObjects, first.ReusedFiles), "the first backup over the network");
        Equal((0, 2, 0), album.Run(Prepare(remote)) is var again ? (again.NewObjects, again.ReusedFiles, again.ReadFiles) : default, "an unchanged one");
        using (var repository = MediaRepository.Open(remote)) Check(repository.Verify() is { Healthy: true, Objects: 2 } && repository.Snapshots().Count == 2, "the check over the network");
        // Over the network the objects cannot be held, so a complete backup reads them, but does not call itself verified.
        Check(MediaBackup.Prepare(album.Store, remote, album.Archive(), true, Later) is { HoldsObjects: false } full && album.Run(full, hooks: Later with { Step = (step, _) => { if (step == "manifest") using (new FileStream(album.ObjectAt(Sha("A")), FileMode.Open, FileAccess.Write, FileShare.None)) { } } })
            is { ContentVerified: false, ContentRead: true, VerifiedObjects: 2 }, "a complete one over the network");
        // One lock for both names of the folder.
        bool busy = false;
        album.Run(Prepare(remote), hooks: Later with { Step = (step, _) => { if (step == "finish") try { album.Backup(); } catch (MigrationException error) when (error.Code == "repositoryBusy") { busy = true; } } });
        Check(busy, "the same repository was open twice under two names");
        // A new one is started there as well, and an alias of the originals is recognised by the identity of the folders.
        Directory.CreateDirectory(At("nove"));
        using (var created = MediaRepository.Create(Path.Combine(share, "nove"))) Equal(created.Id, MediaRepository.Look(At("nove")).Id, "started over the network");
        Directory.CreateDirectory(At("foto", "uvnitr"));
        MediaRepository.Create(At("foto", "uvnitr")).Dispose();
        Refused("overlap", () => Prepare(Path.Combine(share, "foto", "uvnitr")));
        Directory.Delete(At("foto", "uvnitr"), true);
        Directory.CreateDirectory(At("modul", "uvnitr"));
        MediaRepository.Create(At("modul", "uvnitr")).Dispose();
        Refused("overlap", () => Prepare(Path.Combine(share, "modul", "uvnitr")));
    }
}
