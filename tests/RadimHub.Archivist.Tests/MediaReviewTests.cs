using RadimHub.Archivist;

/// <summary>AR-07B-REVIEW-FIX: RV-01 to RV-04. Somebody else acts at a named step, never by time.</summary>
internal static partial class Program
{
    private static (string, Action)[] MediaReviewTests =>
    [
        ("AR-07B-RV-01: a quick backup does not call itself verified; the complete one reads every object once and refuses a damage of the same length", ObjectsVerified),
        ("AR-07B-RV-01: an object that could not be held and changed after it was verified is read again before the snapshot", ObjectsVerifiedAgain),
        ("AR-07B-RV-02: between the verification and its place a prepared file can be neither changed nor exchanged; what others add is not published", PreparedFilesHeld),
        ("AR-07B-RV-02: a link in place of a folder, an exchanged target and a changed prepared file never lead to a wrong result", PreparedStructure),
        ("AR-07B-RV-03: an operation is forgotten only when its files are proved to be gone; after the repository is back it is cleaned", OperationRemembered),
        ("AR-07B-RV-03: a restore is not forgotten while its drive is away, is another one or gives no access", RestoreRemembered),
        ("AR-07B-RV-04: an interruption before the time was set, also by a kill, ends with the exact time; a coarse drive is told truthfully", RestoreTimes)
    ];

    private static string Objects(Album album) => string.Join('|', Directory.GetFiles(Path.Combine(album.Repository, "objects"), "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(p => $"{Path.GetFileName(p)} {StrictJson.Sha256(File.ReadAllBytes(p))} {File.GetLastWriteTimeUtc(p).Ticks}"));

    private static void Damage(string file)
    {
        var time = File.GetLastWriteTimeUtc(file);
        byte[] bytes = File.ReadAllBytes(file); bytes[0] ^= 1;
        File.WriteAllBytes(file, bytes); File.SetLastWriteTimeUtc(file, time);
    }

    private static void ObjectsVerified()
    {
        var album = new Album();
        Put("foto/a.jpg", "jedna"); Put("foto/b.jpg", "dva dva"); Put("foto/kopie a.jpg", "jedna"); Put("foto/kopie b.jpg", "dva dva");
        album.Catalog("K", "foto", "a.jpg");
        var first = album.Backup();
        Equal((false, 0), (first.ContentVerified, first.VerifiedObjects), "a quick backup says that it verified the content");

        var read = new List<string>();
        var counting = Later with { Step = (step, what) => { if (step == "verifyObject") read.Add(what); } };
        Put("foto/nový.jpg", "úplně nový");
        var full = album.Run(album.Prepare(full: true), hooks: counting);
        Equal((true, 3, 1, 5), (full.ContentVerified, full.VerifiedObjects, full.NewObjects, full.ReadFiles), "a complete one");
        Equal(string.Join('|', new[] { Sha("jedna"), Sha("dva dva") }.Order(StringComparer.Ordinal)), string.Join('|', read.Order(StringComparer.Ordinal)), "each object once, the new one was read back already");

        // One bit, the same length and time.
        string damaged = album.ObjectAt(Sha("jedna"));
        Damage(damaged);
        string before = Objects(album);
        var quick = album.Backup();
        Check(quick is { ContentVerified: false, VerifiedObjects: 0 } && quick.Snapshot.Complete, "a quick backup looks at the length, the extent is complete and it claims no more");
        int history = album.History().Count;
        Refused("objectDamaged", () => album.Run(album.Prepare(full: true)));
        Equal(history, album.History().Count, "a snapshot that relies on a damaged object");
        Equal(before, Objects(album), "the damaged object was overwritten");
        Check(album.Store.Local.MediaCheck(full.Snapshot.RepositoryId) is { Healthy: false } note && note.Damaged.Contains(Sha("jedna")), "the damage is remembered");
        Refused("objectDamaged", () => album.Backup());
        File.Move(damaged, At("stranou"));
        Check(album.Run(album.Prepare(full: true)) is { ContentVerified: true, VerifiedObjects: 3, NewObjects: 1 } && album.Verify().Healthy, "healed from the original");

        // An incomplete backup can be verified as well: these are two different things.
        File.Delete(At("foto", "b.jpg")); File.Delete(At("foto", "a.jpg"));
        var partial = album.Run(album.Prepare(full: true), incomplete: true);
        Check(partial is { ContentVerified: true, Snapshot.Complete: false }, "the extent and the content are told apart");
    }

    private static void ObjectsVerifiedAgain()
    {
        var album = new Album();
        Put("foto/a.jpg", "jedna"); Put("foto/b.jpg", "dva dva");
        album.Catalog("K", "foto", "a.jpg");
        album.Backup();
        string file = album.ObjectAt(Sha("jedna"));
        int read = 0;
        void At1(Action change, string? code)
        {
            read = 0;
            // Since AR08-RV-02 the objects are held open; without it the comparison of the facts is what is left, and the result does not call itself verified.
            var hooks = Later with { MostHeld = 0, Step = (step, what) => { if (step == "verifyObject" && what == Sha("jedna")) read++; if (step == "finish") change(); } };
            if (code == null) Check(album.Run(album.Prepare(full: true), hooks: hooks) is { ContentVerified: false, ContentRead: true }, "read, but not held"); else Refused(code, () => album.Run(album.Prepare(full: true), hooks: hooks));
        }
        At1(() => { }, null);
        Equal(1, read, "nothing happened");
        // Replaced by the same content: another file, so it is read once more and is right.
        At1(() => { byte[] bytes = File.ReadAllBytes(file); File.Delete(file); File.WriteAllBytes(file, bytes); }, null);
        Equal(2, read, "another file");
        int history = album.History().Count;
        At1(() => Damage(file), "objectDamaged");
        Equal(history, album.History().Count, "a snapshot with an object that changed after its verification");
        Equal(2, read, "read again");
        // The one stored in this very operation is watched as well.
        Damage(file); Check(album.Verify().Healthy, "back");
        Put("foto/nový.jpg", "nový");
        At1(() => Damage(album.ObjectAt(Sha("nový"))), "objectDamaged");
    }

    private static void Denied(Action action, string what)
    {
        try { action(); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return; }
        throw new InvalidOperationException("it was possible: " + what);
    }

    private static void PreparedFilesHeld()
    {
        var album = new Album();
        Put("foto/a.jpg", "AAAA"); Put("foto/pod/b.jpg", "BBBB"); Put("foto/pod/hlouběji/c.jpg", "CCCC"); Put("foto/vnořená/d.jpg", "DDDD");
        album.Catalog("K", "foto", "a.jpg"); album.Catalog("V", "foto/vnořená", "d.jpg");
        var snapshot = album.Backup().Snapshot;
        // Also when the restore goes on after an interruption: then the files are verified and not written.
        foreach (bool resumed in (bool[])[false, true])
        {
            string name = "obnova " + resumed;
            var targets = Into(snapshot, name);
            var plan = PlanRestore(album, snapshot, targets);
            int tried = 0;
            string? added = null;
            void Attack(string step, string path)
            {
                if (step is not ("staged" or "publishEntry")) return;
                string work = Directory.GetDirectories(targets["r1"], ".radimnexus-*").Single();
                foreach (string file in Directory.GetFiles(Path.Combine(work, "content"), "*.jpg", SearchOption.AllDirectories))
                {
                    Denied(() => File.WriteAllText(file, "XXXX"), "a change of " + file);
                    Denied(() => File.Delete(file), "a removal of " + file);
                    Denied(() => File.Move(file, file + ".pryč"), "a renaming of " + file);
                    tried++;
                }
                if (step != "staged") return;
                foreach (string folder in (string[])["pod", "vnořená"]) Denied(() => Directory.Move(Path.Combine(work, "content", folder), Path.Combine(work, "content", folder + "-pryč")), "an exchange of the folder " + folder);
                File.WriteAllText(added = Path.Combine(work, "content", "pod", "cizí.txt"), "cizí");
            }
            MediaRestoreResult result;
            if (resumed)
            {
                Refused("unavailable", () => Restore(album, plan, FailAt("staged", () => new IOException("výpadek"))));
                result = MediaRestore.Finish(album.Store, new MediaHooks(Step: Attack));
            }
            else result = Restore(album, plan, new(Step: Attack));
            Check(tried > 4, "nothing was tried");
            foreach (var file in snapshot.Files) { var (tree, path) = snapshot.Place(file); Equal(file.Sha256, StrictJson.Sha256(File.ReadAllBytes(Path.Combine(targets[tree], path))), path); }
            // The stranger's file did not travel along under the name of the restored folder; it is reported where it was put.
            Equal(added, result.Foreign.Single(), "reported");
            Check(File.ReadAllText(added!) == "cizí" && !File.Exists(Path.Combine(targets["r1"], "pod", "cizí.txt")), "a stranger's file was published");
            File.WriteAllText(Path.Combine(targets["r1"], "a.jpg"), "po obnově je soubor volný");
        }
    }

    private static void PreparedStructure()
    {
        var album = new Album();
        Put("foto/a.jpg", "AAAA"); Put("foto/pod/b.jpg", "BBBB"); Put("foto/pod/c.jpg", "CCCC");
        album.Catalog("K", "foto", "a.jpg");
        var snapshot = album.Backup().Snapshot;
        // A link appears where a folder is going to be.
        string elsewhere = New("jinde");
        var targets = Into(snapshot, "odkaz");
        Refused("targetChanged", () => Restore(album, PlanRestore(album, snapshot, targets), new(Step: (step, path) => { if (step == "publishEntry" && path.EndsWith("a.jpg", StringComparison.Ordinal)) Junction(At("odkaz", "r1", "pod"), elsewhere); })));
        Check(!Directory.EnumerateFileSystemEntries(elsewhere).Any(), "a file went through the link");
        Refused("targetChanged", () => MediaRestore.Finish(album.Store));
        Directory.Delete(At("odkaz", "r1", "pod"));
        MediaRestore.Finish(album.Store);
        Equal(Contents(At("foto")), Contents(targets["r1"]), "finished without the link");
        // A folder of the same name that was not there at the preview is not mixed with the restored one.
        targets = Into(snapshot, "cizí složka");
        Refused("targetChanged", () => Restore(album, PlanRestore(album, snapshot, targets), new(Step: (step, path) => { if (step == "publishEntry" && path.EndsWith("a.jpg", StringComparison.Ordinal)) New("cizí složka/r1/pod"); })));
        Directory.Delete(At("cizí složka", "r1", "pod"));
        MediaRestore.Finish(album.Store);

        // A prepared file that changed while nobody held it, with the same length: put aside, restored again, reported.
        targets = Into(snapshot, "změněný");
        Refused("unavailable", () => Restore(album, PlanRestore(album, snapshot, targets), FailAt("staged", () => new IOException("výpadek"))));
        string prepared = Directory.GetFiles(targets["r1"], "b.jpg", SearchOption.AllDirectories).Single();
        File.WriteAllText(prepared, "BXBB");
        var written = new List<string>();
        var result = MediaRestore.Finish(album.Store, new MediaHooks(Step: (step, path) => { if (step == "restoreObject") written.Add(path); }));
        Equal("pod/b.jpg", written.Single(), "only this one again");
        Check(File.ReadAllText(result.Foreign.Single()) == "BXBB" && File.ReadAllText(Path.Combine(targets["r1"], "pod", "b.jpg")) == "BBBB", "the changed file is kept aside and the restored one is right");
        // The clean-up keeps it as well.
        targets = Into(snapshot, "úklid");
        Refused("unavailable", () => Restore(album, PlanRestore(album, snapshot, targets), FailAt("staged", () => new IOException("výpadek"))));
        File.WriteAllText(Directory.GetFiles(targets["r1"], "b.jpg", SearchOption.AllDirectories).Single(), "BXBB");
        Equal("BXBB", File.ReadAllText(MediaRestore.CleanUp(album.Store).Left.Single()), "a changed file was deleted");
        Equal(1, Directory.GetFiles(targets["r1"], "*", SearchOption.AllDirectories).Length, "the rest is removed");

        // Another folder under the confirmed name, between the interruption and the next attempt.
        targets = Into(snapshot, "vyměněný");
        Refused("unavailable", () => Restore(album, PlanRestore(album, snapshot, targets), FailAt("publishEntry", () => new IOException("výpadek"), 2)));
        Directory.Move(targets["r1"], At("vyměněný", "bývalý")); Put("vyměněný/r1/moje.txt", "moje");
        Refused("targetChanged", () => MediaRestore.Finish(album.Store));
        Equal("moje.txt", string.Join('|', Directory.GetFileSystemEntries(targets["r1"]).Select(Path.GetFileName)), "something was written into another folder");
        Directory.Move(targets["r1"], At("vyměněný", "cizí")); Directory.Move(At("vyměněný", "bývalý"), targets["r1"]);
        MediaRestore.Finish(album.Store);
        Equal(Contents(At("foto")), Contents(targets["r1"]), "the confirmed folder is back");
        targets = Into(snapshot, "vyměněný 2");
        Refused("unavailable", () => Restore(album, PlanRestore(album, snapshot, targets), FailAt("publishEntry", () => new IOException("výpadek"), 2)));
        Directory.Move(targets["r1"], At("vyměněný 2", "bývalý")); Put("vyměněný 2/r1/moje.txt", "moje");
        MediaRestore.CleanUp(album.Store);
        Equal("moje.txt", string.Join('|', Directory.GetFileSystemEntries(targets["r1"]).Select(Path.GetFileName)), "a mark in a folder that has nothing to do with the restore");
    }

    private static void OperationRemembered()
    {
        var album = new Album();
        Put("foto/a.jpg", "A"); album.Catalog("K", "foto", "a.jpg");
        string id = MediaRepository.Look(album.Repository).Id!, staging = Path.Combine(album.Repository, "staging");
        string Noted() => string.Join('|', new CatalogStore(album.Profile).Local.MediaOperations(id));
        // The connection is lost in the middle: nothing can be removed and nobody can say what is there.
        MediaHooks Lost(string at) => Later with { Step = (step, _) => { if (step == at || step is "removeStaging" or "isGone") throw new IOException("síť", unchecked((int)0x80070040)); } };
        Refused("unavailable", () => album.Run(album.Prepare(), hooks: Lost("object")));
        string operation = Path.GetFileName(Directory.GetDirectories(staging).Single());
        Equal(operation, Noted(), "the operation was forgotten together with the connection");
        // The files went, but the answer did not come: not knowing keeps the note as well.
        Refused("unavailable", () => album.Run(album.Prepare(), hooks: Later with { Step = (step, _) => { if (step is "object" or "isGone") throw new IOException("síť", unchecked((int)0x80070040)); } }));
        Equal(2, Noted().Split('|').Length, "an uncertain answer counts as gone");
        // Another repository in the meantime does not replace the note.
        var other = new Album(repository: "jiné");
        other.Run(other.Prepare(ArchiveOf(album.Profile, At("katalogy", "pro jiné.rhbackup"))));
        Equal(2, Noted().Split('|').Length, "a backup elsewhere replaced the note");
        // It is back: the next backup removes what is its own, keeps what is not, and forgets.
        string foreign = Path.Combine(staging, new string('f', 32));
        Directory.CreateDirectory(foreign);
        album.Store.SetMediaBackup(new(MediaBackupMode.CatalogAndMedia, album.Repository));
        Check(album.Backup().Snapshot.Complete && album.Verify().Healthy, "after the repository is back");
        Equal((foreign, ""), (Directory.GetDirectories(staging).Single(), Noted()), "cleaned and forgotten");

        // What proves that something is gone.
        var identity = FileHandle.FolderIdentity(album.Repository);
        bool Gone(string path, string holder, MediaHooks? hooks = null) => MediaPlace.IsGone(path, holder, identity, hooks ?? MediaHooks.None);
        Check(Gone(Path.Combine(staging, "není"), album.Repository) && Gone(Path.Combine(album.Repository, "a", "b"), album.Repository) && !Gone(staging, album.Repository), "a repository that answers");
        Check(!Gone(Path.Combine(staging, "není"), At("jiné")), "another folder");
        Directory.Move(album.Repository, album.Repository + "-pryč");
        Check(!Gone(staging, album.Repository), "a folder that is away");
        string free = Enumerable.Range('D', 23).Select(c => (char)c + ":\\").First(d => !DriveInfo.GetDrives().Any(x => x.Name == d));
        Check(FileHandle.Look(free + "x") == Standing.Missing && !Gone(free + "x", free), "a drive that is not there says the same as a missing file");
        Check(FileHandle.Look(@"\\localhost\neexistuje-" + Guid.NewGuid().ToString("N") + @"\x") == Standing.Unknown, "a share that is not there");
    }

    private static void RestoreRemembered()
    {
        var album = new Album();
        Put("foto/a.jpg", "A"); Put("foto/b.jpg", "B"); album.Catalog("K", "foto", "a.jpg");
        var snapshot = album.Backup().Snapshot;
        var targets = Into(snapshot, "obnova");
        Refused("unavailable", () => Restore(album, PlanRestore(album, snapshot, targets), FailAt("staged", () => new IOException("výpadek"))));
        var note = album.Store.Local.MediaRestore!;
        void Kept(string code, Action<System.Text.Json.Nodes.JsonObject> change, string what)
        {
            var changed = (System.Text.Json.Nodes.JsonObject)note.DeepClone();
            change(changed);
            album.Store.Local.SetMediaRestore(changed);
            string files = Snapshot(At("obnova"));
            Refused(code, () => MediaRestore.CleanUp(album.Store));
            Check(MediaRestore.Pending(album.Store) != null && Snapshot(At("obnova")) == files, what + ": forgotten");
            Check(MediaRestore.Pending(new CatalogStore(album.Profile)) != null, what + ": forgotten after a restart");
        }
        string free = Enumerable.Range('D', 23).Select(c => (char)c + ":\\").First(d => !DriveInfo.GetDrives().Any(x => x.Name == d));
        Kept("unavailable", n => n["targets"]!["r1"] = free + "obnova", "a drive that is away");
        string identity = (string)note["identities"]!["r1"]!;
        Kept("unavailable", n => { n["identities"]!["r1"] = "1 " + identity.Split(' ')[1]; n["targets"]!["r1"] = At("není"); }, "another disk under the same letter");
        // A folder that is there but says nothing.
        var info = new DirectoryInfo(Directory.GetDirectories(targets["r1"], ".radimnexus-*").Single());
        Permit(info.FullName, deny: true);
        try { album.Store.Local.SetMediaRestore(note); Refused("accessDenied", () => MediaRestore.CleanUp(album.Store)); Check(MediaRestore.Pending(album.Store) != null, "no access: forgotten"); Refused("accessDenied", () => MediaRestore.Finish(album.Store)); }
        finally { Permit(info.FullName, deny: false); }
        Check(MediaRestore.Pending(album.Store) != null, "forgotten");
        MediaRestore.Finish(album.Store);
        Equal(Contents(At("foto")), Contents(targets["r1"]), "finished after it was back");
        // The user really removed the folder: then there is nothing to wait for. An older note without identities works too.
        targets = Into(snapshot, "smazaná");
        Refused("unavailable", () => Restore(album, PlanRestore(album, snapshot, targets), FailAt("staged", () => new IOException("výpadek"))));
        var old = album.Store.Local.MediaRestore!; old.Remove("identities"); album.Store.Local.SetMediaRestore(old);
        Directory.Delete(targets["r1"], true);
        MediaRestore.CleanUp(album.Store);
        Equal(null, MediaRestore.Pending(album.Store), "closed");
    }

    private static void Permit(string path, bool deny)
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("icacls.exe", deny ? $"\"{path}\" /deny \"{Environment.UserDomainName}\\{Environment.UserName}:(RX)\"" : $"\"{path}\" /remove:d \"{Environment.UserDomainName}\\{Environment.UserName}\"") { RedirectStandardOutput = true, UseShellExecute = false })!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Equal(0, process.ExitCode, "icacls");
    }

    private static void RestoreTimes()
    {
        var album = new Album();
        for (int i = 0; i < 4; i++) { Put($"foto/{i}.jpg", "obsah " + i); File.SetLastWriteTimeUtc(At("foto", $"{i}.jpg"), new DateTime(1987, 6, 5, 4, 3, 2, DateTimeKind.Utc).AddTicks(1234567 + i)); }
        album.Catalog("K", "foto", "0.jpg");
        var snapshot = album.Backup().Snapshot;
        string original = Contents(At("foto"));
        // Between the end of the writing and the setting of the time.
        var targets = Into(snapshot, "čas");
        Refused("unavailable", () => Restore(album, PlanRestore(album, snapshot, targets), FailAt("restoreVerified", () => new IOException("výpadek"), 3)));
        Equal(0, MediaRestore.Finish(album.Store).InexactTimes, "the result");
        Equal(original, Contents(targets["r1"]), "the times after an interruption");
        // The process is killed there.
        targets = Into(snapshot, "zabitá");
        using (var process = Child($"--media-kill-restore={album.Profile}|{album.Repository}|{snapshot.Id}|{targets["r1"]}|restoreVerified|2.jpg")) { process.StandardOutput.ReadToEnd(); process.WaitForExit(); Check(process.ExitCode != 0, "it was not killed"); }
        Check(MediaRestore.Pending(album.Store) is { Stage: MediaRestoreStage.Writing } && File.Exists(Path.Combine(Directory.GetDirectories(targets["r1"]).Single(), MediaRestore.PartialName)), "an unfinished file under its own name");
        int again = 0;
        Equal(0, MediaRestore.Finish(album.Store, new MediaHooks(Step: (step, _) => { if (step == "restoreObject") again++; })).InexactTimes, "the result after a kill");
        Equal((original, 2), (Contents(targets["r1"]), again), "the times after a kill");
        // A whole prepared file with another time, as an older version could leave it: only the time is put right.
        targets = Into(snapshot, "připravená");
        Refused("unavailable", () => Restore(album, PlanRestore(album, snapshot, targets), FailAt("staged", () => new IOException("výpadek"))));
        foreach (string file in Directory.GetFiles(targets["r1"], "*.jpg", SearchOption.AllDirectories)) File.SetLastWriteTimeUtc(file, DateTime.UtcNow);
        again = 0;
        Equal(0, MediaRestore.Finish(album.Store, new MediaHooks(Step: (step, _) => { if (step == "restoreObject") again++; })).InexactTimes, "put right");
        Equal((original, 0), (Contents(targets["r1"]), again), "the content was not written again");

        // A drive with steps of two seconds: first when it is written, then when the restore goes on.
        static void Coarse(Microsoft.Win32.SafeHandles.SafeFileHandle file, DateTime utc) => File.SetLastWriteTimeUtc(file, new DateTime(utc.Ticks / 20000000 * 20000000, DateTimeKind.Utc));
        Equal(4, Restore(album, PlanRestore(album, snapshot, Into(snapshot, "hrubý")), new(SetTime: Coarse)).InexactTimes, "a coarse drive");
        targets = Into(snapshot, "hrubý 2");
        Refused("unavailable", () => Restore(album, PlanRestore(album, snapshot, targets), FailAt("staged", () => new IOException("výpadek")) with { SetTime = Coarse }));
        Equal(4, MediaRestore.Finish(album.Store, new MediaHooks(SetTime: Coarse)).InexactTimes, "a coarse drive after an interruption");
        // What has its final place is not touched any more; the result says that the time is another one.
        targets = Into(snapshot, "na místě");
        Refused("unavailable", () => Restore(album, PlanRestore(album, snapshot, targets), FailAt("entriesPublished", () => new IOException("výpadek"))));
        var mine = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(Path.Combine(targets["r1"], "1.jpg"), mine);
        Equal(1, MediaRestore.Finish(album.Store).InexactTimes, "told");
        Equal(mine, File.GetLastWriteTimeUtc(Path.Combine(targets["r1"], "1.jpg")), "a published file was changed");
    }
}
