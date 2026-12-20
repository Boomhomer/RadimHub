using RadimHub.Archivist;

/// <summary>
/// AR-07A-REVIEW-FIX: one turn for a snapshot, a save, a rename of images and its recovery (RV-01), the journal of an
/// unfinished rename before a restore (RV-02) and the name of a new catalogue in a store that cannot be used (RV-03). The
/// order of the threads is given by the steps of the operations, never by time; a time only limits how long a failure waits.
/// </summary>
internal static partial class Program
{
    private static (string, Action)[] TurnTests =>
    [
        ("AR07A-RV-01 a rename waits for a held snapshot before its first change, or is refused", RenameWaitsForSnapshot),
        ("AR07A-RV-01 a backup started at any step of a rename takes only its end", BackupWaitsForRename),
        ("AR07A-RV-01 a backup started during a rollback takes the state before the rename", BackupWaitsForRollback),
        ("AR07A-RV-01 a recovery and a backup exclude each other", BackupAndRecovery),
        ("AR07A-RV-01 waiting operations can be cancelled and change nothing", WaitingCancelled),
        ("AR07A-RV-01 an interruption at any step releases the gate and the turn", LocksReleased),
        ("AR07A-RV-01 renames, saves, new catalogues and backups at once end without a deadlock", NoDeadlock),
        ("AR07A-RV-01 files are not moved back when the catalogue was saved and only its check failed", SavedButUnverified),
        ("AR07A-RV-02 any journal refuses a restore, also without a readable list", JournalRefusesRestore),
        ("AR07A-RV-02 a journal is finished when it can be; only otherwise it is set aside, unchanged", JournalResolved),
        ("AR07A-RV-03 the search for a name always ends and the store is asked first", NewNameAndStore)
    ];

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    /// <summary>A catalogue with originals that R3 renames, one of them only in the case of letters.</summary>
    private sealed class Photos
    {
        private int _depth;
        public CatalogStore Store { get; }
        public string Media { get; }
        public string Name { get; }
        public OpenCatalog Open { get; private set; }
        public HashSet<string> Originals { get; }
        public int Deepest { get; private set; }

        public Photos(string name = "Fotky", string? media = null)
        {
            Name = name;
            Media = media ?? At("media");
            Directory.CreateDirectory(Media);
            foreach (string file in (string[])["stará 1.jpg", "stará 2.jpg", "P000003_front.JPG"]) File.WriteAllText(Path.Combine(Media, file), $"synthetic original {name} {file}");
            Originals = Digests();
            Store = new(Module, Enter);
            const string json = """{"version":"1.7.0","postcards":[{"id":"P000001","title":"A","imageFrontRelativePath":"stará 1.jpg","imageFrontFileName":"stará 1.jpg"},{"id":"P000002","title":"B","imageFrontRelativePath":"stará 2.jpg","imageFrontFileName":"stará 2.jpg"},{"id":"P000003","title":"C","imageFrontRelativePath":"P000003_front.JPG","imageFrontFileName":"P000003_front.JPG"}]}""";
            var plan = Plan(json);
            Open = Store.Import(Save($"in/{Guid.NewGuid():N}.json", Utf8(json)), plan, plan.Id, name);
            Store.SetMediaFolder(name, Media);
        }

        private HashSet<string> Digests() => [.. Directory.GetFiles(Media).Select(p => StrictJson.Sha256(File.ReadAllBytes(p)))];

        // The gate of the host. One operation must ask for it once, or a restore that waits in between would stop it.
        private IDisposable Enter()
        {
            int depth = Interlocked.Increment(ref _depth);
            lock (Originals) Deepest = Math.Max(Deepest, depth);
            return new Left(() => Interlocked.Decrement(ref _depth));
        }
        public int Inside => Volatile.Read(ref _depth);
        private sealed class Left(Action leave) : IDisposable { private Action? _leave = leave; public void Dispose() => Interlocked.Exchange(ref _leave, null)?.Invoke(); }

        public bool Journal => ImageRenameEngine.HasPendingJournal(Open);
        public string JournalPath => Open.Place.Beside(ImageRenameEngine.JournalFileName);
        public ImageRenameResult Rename(Action<string, int>? step = null, CancellationToken token = default, Action? beforeCommit = null) =>
            ImageRenameEngine.ExecuteCore(Store, Open, Media, ImageRenamePlan.Build(Open.Catalog, Media), null, token, beforeCommit, step == null ? null : new(step));
        public void Reopen() => Open = Store.Open(Name);
        public string Files => string.Join('|', Directory.GetFiles(Media).Select(p => Path.GetFileName(p)).Order(StringComparer.Ordinal));

        /// <summary>Every record names exactly the file that is there, and no original changed.</summary>
        public void Consistent(string when, bool renamed)
        {
            Reopen();
            var links = MediaSlot.Declared(Open.Catalog).Where(s => s.Path.Length > 0 && !s.IsMainDocumentMirror).Select(s => s.Path).Order(StringComparer.Ordinal);
            Equal(Files, string.Join('|', links), when + ": links and files");
            Equal(renamed ? "P000001_front.jpg|P000002_front.jpg|P000003_front.jpg" : "P000003_front.JPG|stará 1.jpg|stará 2.jpg", Files, when + ": names");
            Check(Digests().SetEquals(Originals), when + ": the originals changed");
            Check(!Journal && Inside == 0, when + ": something was left");
        }
    }

    private sealed class Job
    {
        private readonly Thread _thread;
        private Exception? _error;
        public Job(Action work) { _thread = new(() => { try { work(); } catch (Exception error) { _error = error; } }) { IsBackground = true }; _thread.Start(); }
        public bool Running => _thread.IsAlive;
        public Exception? End(string what) { Check(_thread.Join(Limit), what + " did not end: a deadlock"); return _error; }
        public void Done(string what) { if (End(what) is { } error) throw new InvalidOperationException(what + " failed", error); }
    }

    private static void Signalled(ManualResetEventSlim signal, string what) => Check(signal.Wait(Limit), what + " did not come");

    private static void WithWaiting(Action<ManualResetEventSlim> test)
    {
        using var waiting = new ManualResetEventSlim();
        StoreTurn.Waiting = waiting.Set;
        try { test(waiting); } finally { StoreTurn.Waiting = null; }
    }

    private static void RenameWaitsForSnapshot() => WithWaiting(waiting =>
    {
        var photos = new Photos();
        string before = Snapshot(photos.Media);
        ImageRenameResult? result = null;
        Job rename;
        using (CatalogSnapshot.Hold(Module, out var held))
        {
            rename = new(() => result = photos.Rename());
            Signalled(waiting, "the wait of the rename");
            Equal(before, Snapshot(photos.Media), "a file was touched under the snapshot");
            Check(rename.Running && !photos.Journal, "the rename began under the snapshot");
            foreach (var file in held.Files) Equal(file.Sha256, StrictJson.Sha256(File.ReadAllBytes(Managed("catalogs", file.Path))), file.Id);
        }
        rename.Done("the rename");
        Check(result is { CatalogCommitted: true, RecoveryPending: false, RenamedCount: 3 }, result!.SummaryMessage);
        photos.Consistent("after the snapshot", renamed: true);

        // One that cannot wait any longer is refused, and so is one whose catalogue changed while it was waiting.
        var second = new Photos("Druhé", At("media2"));
        before = Snapshot(second.Media);
        var limit = StoreTurn.Wait;
        try
        {
            StoreTurn.Wait = TimeSpan.Zero;
            using (CatalogSnapshot.Hold(Module, out _)) Refused("storeBusy", () => second.Rename());
        }
        finally { StoreTurn.Wait = limit; }
        Refused("pendingJournal", () => second.Rename((step, _) => { if (step == "beforeLease") File.WriteAllText(second.JournalPath, "{}"); }));
        File.Delete(second.JournalPath);
        Refused("changedOutside", () => second.Rename((step, _) => { if (step == "beforeLease") second.Store.Commit(second.Open, c => c.Items.First().Set("title", "mezitím")); }));
        Equal(before, Snapshot(second.Media), "a refused rename touched a file");
        second.Consistent("refused", renamed: false);
    });

    /// <summary>Stops the rename at a step, starts a backup and lets the rename go on only when the backup waits for it.</summary>
    private static void BackupDuring(string at, Photos photos, Action<Action<string>> rename, bool renamed) => WithWaiting(waiting =>
    {
        using var reached = new ManualResetEventSlim();
        using var resume = new ManualResetEventSlim();
        bool paused = false;
        Action<string> pause = step => { if (step != at || paused) return; paused = true; reached.Set(); Signalled(resume, "the permission to go on"); };
        var working = new Job(() => rename(pause));
        if (!reached.Wait(Limit)) throw new InvalidOperationException("the step did not come: " + at, working.Running ? null : working.End(at));
        CatalogSnapshot? taken = null;
        var backup = new Job(() => taken = CatalogSnapshot.OfStore(Module));
        Signalled(waiting, "the wait of the backup at " + at);
        Check(backup.Running && taken == null, at + ": a backup in the middle");
        resume.Set();
        working.Done("the rename at " + at);
        backup.Done("the backup at " + at);
        photos.Consistent(at, renamed);
        Equal(CatalogSnapshot.OfStore(Module).Fingerprint, taken!.Fingerprint, at + ": the backup is not the end of the rename");
    });

    private static void BackupWaitsForRename()
    {
        // Before the lease nothing has begun, so the backup takes the old state and the rename then follows.
        var first = new Photos();
        string? old = null;
        Check(first.Rename((step, _) => { if (step == "beforeLease") old = CatalogSnapshot.OfStore(Module).Fingerprint; }).CatalogCommitted, "after the backup");
        Check(old != null && old != CatalogSnapshot.OfStore(Module).Fingerprint, "the backup was before the rename");
        first.Consistent("before the lease", renamed: true);
        int run = 0;
        foreach (string at in (string[])["beforePlanJournal", "afterPlanJournal", "beforeMoveToTarget", "beforeJournalAfterRename", "afterRename", "beforeMoveToTemp", "afterMoveToTemp", "beforeCaseSecondMove", "beforeCommit", "afterCommitBeforeJournalDelete"])
        {
            var photos = new Photos("Fotky " + ++run, At("media" + run));
            BackupDuring(at, photos, pause => photos.Rename((step, _) => pause(step)), renamed: true);
        }
        // Inside the save of the catalogue, before and after the exchange of its file.
        foreach (string at in (string[])["staged", "replace", "replaced", "saved"])
        {
            var photos = new Photos("Fotky " + ++run, At("media" + run));
            BackupDuring(at, photos, pause => { photos.Store.Hooks = new(null, (step, _) => pause(step)); try { photos.Rename(); } finally { photos.Store.Hooks = null; } }, renamed: true);
        }
    }

    private static void BackupWaitsForRollback()
    {
        var photos = new Photos();
        BackupDuring("beforeRollbackMove", photos, pause => Check(photos.Rename((step, _) => pause(step), beforeCommit: () => throw new IOException("simulated")) is { RolledBack: true, RecoveryPending: false }, "rolled back"), renamed: false);
    }

    private static void BackupAndRecovery()
    {
        int run = 0;
        foreach (string at in (string[])["recoverLocked", "recoverMove", "recoverCommit"])
        {
            var photos = new Photos("Fotky " + ++run, At("media" + run));
            Crash(photos, "beforeCommit");
            if (at == "recoverMove") // the state in the middle of a change of case: the file lies under its temporary name
            {
                var entry = StrictJson.Parse(File.ReadAllBytes(photos.JournalPath))["entries"]!.AsArray().Single(e => e!["tempRelativePath"] != null)!;
                File.Move(Path.Combine(photos.Media, "P000003_front.jpg"), Path.Combine(photos.Media, StrictJson.Text(entry["tempRelativePath"])!));
            }
            NoBackup("nedokončené přejmenování");
            photos.Reopen();
            BackupDuring(at, photos, pause => Check(ImageRenameEngine.RecoverCore(photos.Store, photos.Open, photos.Media, default, new((step, _) => pause(step))).Resolved, "recovered"), renamed: true);
        }
        // The other way round: a recovery waits for a snapshot. A journal refuses a snapshot, so it appears only when it is held.
        WithWaiting(waiting =>
        {
            var photos = new Photos("Poslední", At("media9"));
            Crash(photos, "beforeCommit");
            string journal = photos.JournalPath, aside = At("denik");
            File.Move(journal, aside);
            Job recovery;
            using (CatalogSnapshot.Hold(Module, out _))
            {
                File.Move(aside, journal);
                string before = Snapshot(Managed("catalogs"));
                recovery = new(() => Check(ImageRenameEngine.RecoverPendingJournal(photos.Store, photos.Open, photos.Media).Resolved, "recovered"));
                Signalled(waiting, "the wait of the recovery");
                Check(recovery.Running && Snapshot(Managed("catalogs")) == before && photos.Journal, "a recovery under the snapshot");
            }
            recovery.Done("the recovery");
            photos.Consistent("after the snapshot", renamed: true);
        });
    }

    private static void Crash(Photos photos, string at)
    {
        try { photos.Rename((step, _) => { if (step == at) throw new SimulatedCrashException(); }); }
        catch (SimulatedCrashException) { Check(photos.Journal, at + ": the journal"); return; }
        throw new InvalidOperationException("The step did not come: " + at);
    }

    private static void WaitingCancelled() => WithWaiting(waiting =>
    {
        var photos = new Photos();
        string before = Snapshot(At());
        using (CatalogSnapshot.Hold(Module, out _))
        {
            using var cancel = new CancellationTokenSource();
            ImageRenameResult? result = null;
            var rename = new Job(() => result = photos.Rename(token: cancel.Token));
            Signalled(waiting, "the wait of the rename");
            cancel.Cancel();
            rename.Done("the cancelled rename");
            Check(result is { RenamedCount: 0, SkippedCount: 3, FailedCount: 0, RecoveryPending: false } && ReferenceEquals(result.Catalog, photos.Open), result!.SummaryMessage);
            waiting.Reset();
            using var cancelSave = new CancellationTokenSource();
            var save = new Job(() => photos.Store.Commit(photos.Open, c => c.Items.First().Set("title", "x"), cancelSave.Token));
            Signalled(waiting, "the wait of the save");
            cancelSave.Cancel();
            Check(save.End("the cancelled save") is OperationCanceledException, "the save");
            waiting.Reset();
            using var cancelBackup = new CancellationTokenSource();
            var backup = new Job(() => CatalogSnapshot.OfStore(Module, cancelBackup.Token));
            Signalled(waiting, "the wait of the second backup");
            cancelBackup.Cancel();
            Check(backup.End("the cancelled backup") is OperationCanceledException, "the backup");
            Equal(0, photos.Inside, "the gate after a cancellation");
        }
        Equal(before, Snapshot(At()), "a cancelled operation changed something");
        photos.Consistent("after the cancellations", renamed: false);
        Check(photos.Rename().CatalogCommitted, "the turn is free");
        photos.Consistent("after a rename", renamed: true);
        // The recovery can be cancelled as well, its journal stays.
        var second = new Photos("Druhé", At("media2"));
        Crash(second, "beforeCommit");
        waiting.Reset();
        using (StoreTurn.Enter(second.Store.Root))
        {
            using var cancel = new CancellationTokenSource();
            var recovery = new Job(() => ImageRenameEngine.RecoverPendingJournal(second.Store, second.Open, second.Media, cancel.Token));
            Signalled(waiting, "the wait of the recovery");
            cancel.Cancel();
            Check(recovery.End("the cancelled recovery") is OperationCanceledException && second.Journal && second.Inside == 0, "the recovery");
        }
    });

    private static void LocksReleased()
    {
        int run = 0;
        foreach (string at in (string[])["beforeLease", "beforePlanJournal", "afterPlanJournal", "beforeMoveToTemp", "afterMoveToTemp", "beforeMoveToTarget", "afterRename", "beforeCommit", "afterCommitBeforeJournalDelete"])
        {
            var photos = new Photos("Fotky " + ++run, At("media" + run));
            try { photos.Rename((step, _) => { if (step == at) throw new SimulatedCrashException(); }); throw new InvalidOperationException("not interrupted at " + at); } catch (SimulatedCrashException) { }
            Equal(0, photos.Inside, at + ": the gate");
            StoreTurn.Enter(photos.Store.Root, wait: TimeSpan.Zero).Dispose();
            if (photos.Journal)
            {
                NoBackup("nedokončené přejmenování");
                photos.Reopen();
                try { ImageRenameEngine.RecoverCore(photos.Store, photos.Open, photos.Media, default, new((step, _) => { if (step == "recoverLocked") throw new SimulatedCrashException(); })); } catch (SimulatedCrashException) { }
                Equal(0, photos.Inside, at + ": the gate after an interrupted recovery");
                Check(ImageRenameEngine.RecoverPendingJournal(photos.Store, photos.Open, photos.Media).Resolved, at + ": recovered");
            }
            photos.Reopen();
            photos.Rename();
            photos.Consistent(at, renamed: true);
            CatalogSnapshot.OfStore(Module);
            Equal(1, photos.Deepest, at + ": an operation asked for the gate twice");
        }
        // A lease that ended, or one of another store, proves nothing.
        var store = Store();
        var open = store.Open("Fotky 1");
        var lease = store.Lease(default);
        lease.Dispose(); lease.Dispose();
        try { store.RequireCurrent(lease, open); throw new InvalidOperationException("an ended lease"); } catch (ObjectDisposedException) { }
        using (lease = store.Lease(default))
            try { Store().RequireCurrent(lease, open); throw new NotSupportedException("a foreign lease"); } catch (InvalidOperationException) { }
    }

    private static void NoDeadlock()
    {
        var all = Enumerable.Range(1, 8).Select(i => new Photos("Fotky " + i, At("media" + i))).ToArray();
        var saving = Store().CreateEmpty("Ukládaný");
        int left = all.Length, backups = 0, saves = 0;
        var jobs = new List<Job>();
        foreach (var photos in all)
            jobs.Add(new(() =>
            {
                try
                {
                    if (photos.Name is "Fotky 2" or "Fotky 5") Check(photos.Rename(beforeCommit: () => throw new IOException("simulated")).RolledBack, "rolled back");
                    if (photos.Name is "Fotky 3") { Crash(photos, "afterMoveToTemp"); photos.Reopen(); Check(ImageRenameEngine.RecoverPendingJournal(photos.Store, photos.Open, photos.Media).Resolved, "recovered"); photos.Reopen(); }
                    Check(photos.Rename() is { CatalogCommitted: true, RecoveryPending: false }, "renamed");
                }
                finally { Interlocked.Decrement(ref left); }
            }));
        jobs.Add(new(() => { do { saving = Store().Commit(saving, c => c.Root["pořadí"] = ++saves); Store().RememberGallery(new(saves % 2 == 0 ? 100 : 120, CatalogSort.Id, false)); } while (Volatile.Read(ref left) > 0); }));
        for (int i = 0; i < 2; i++)
            jobs.Add(new(() =>
            {
                while (Volatile.Read(ref left) > 0)
                    try { CatalogSnapshot.OfStore(Module); Interlocked.Increment(ref backups); }
                    catch (InvalidDataException error) when (error.Message.Contains("„Fotky 3“", StringComparison.Ordinal)) { } // the one that was interrupted
            }));
        foreach (var job in jobs) job.Done("one of the operations");
        foreach (var photos in all) { photos.Consistent(photos.Name, renamed: true); Equal(1, photos.Deepest, "the gate"); }
        Check(saves > 0 && backups > 0, $"saves {saves}, backups {backups}");
        CatalogSnapshot.OfStore(Module);
    }

    private static void SavedButUnverified()
    {
        var photos = new Photos();
        photos.Store.Hooks = new(null, (step, _) => { if (step == "saved") throw new IOException("simulated"); });
        var result = photos.Rename();
        photos.Store.Hooks = null;
        Check(result is { RecoveryPending: true, RolledBack: false } && photos.Journal, result.SummaryMessage);
        Equal("P000001_front.jpg|P000002_front.jpg|P000003_front.jpg", photos.Files, "the files follow the saved catalogue");
        NoBackup("nedokončené přejmenování");
        photos.Reopen();
        Check(ImageRenameEngine.RecoverPendingJournal(photos.Store, photos.Open, photos.Media).Resolved, "recovered");
        photos.Consistent("after the recovery", renamed: true);
    }

    private static void RestoreRefused(string expected)
    {
        string before = Snapshot(Module);
        try { PendingRenames.RequireNone(new CatalogSet(Module)); }
        catch (PendingRenameException error)
        {
            Check(error.Message.Contains(expected, StringComparison.Ordinal) && error.Message.Contains("Nastavení", StringComparison.Ordinal), error.Message);
            Equal(before, Snapshot(Module), "a refusal changed something");
            return;
        }
        throw new InvalidOperationException("the restore was allowed: " + expected);
    }

    private static void JournalRefusesRestore()
    {
        PendingRenames.RequireNone(new CatalogSet(Module));
        Check(!Directory.Exists(Module), "a question created something");
        var photos = new Photos();
        PendingRenames.RequireNone(new CatalogSet(Module));
        // A running rename refuses it too, from its journal to its end.
        photos.Rename((step, _) => { if (step is "afterPlanJournal" or "afterRename" or "beforeCommit") RestoreRefused("„Fotky“"); });
        PendingRenames.RequireNone(new CatalogSet(Module));
        foreach (string content in (string[])["{}", "{", ""])
        {
            File.WriteAllText(photos.JournalPath, content);
            RestoreRefused("„Fotky“");
        }
        string index = Managed("catalogs", "index.json");
        byte[] list = File.ReadAllBytes(index);
        File.WriteAllText(index, "{"); RestoreRefused("nedokončené přejmenování");
        File.WriteAllBytes(index, list);
        File.Delete(photos.JournalPath);
        string foreign = Managed($"c-{new string('a', 32)}.{ImageRenameEngine.JournalFileName}");
        File.WriteAllText(foreign, "{}"); RestoreRefused("nedokončené přejmenování");
        File.Delete(foreign);
        PendingRenames.RequireNone(new CatalogSet(Module));
    }

    private static void JournalResolved()
    {
        static PendingRename Only(CatalogStore store) => PendingRenames.Find(store).Single();
        Equal(0, PendingRenames.Find(Store()).Count, "a new profile");
        int run = 0;
        Photos Interrupted() { var photos = new Photos("Fotky " + ++run, At("media" + run)); Crash(photos, "beforeCommit"); photos.Reopen(); return photos; }

        // What the recovery can finish is finished by it and cannot be set aside.
        var good = Interrupted();
        var pending = Only(good.Store);
        Check(pending is { Files: 3 } && pending.Catalog == good.Name && pending.MediaFolder == good.Media, pending.ToString());
        string all = Snapshot(Module), files = Snapshot(good.Media);
        Refused("recoverFirst", () => PendingRenames.SetAside(good.Store, pending));
        Equal(all, Snapshot(Module), "a refusal"); Equal(files, Snapshot(good.Media), "a refusal, the files");
        var resolved = PendingRenames.Resolve(good.Store, pending);
        Check(resolved.Obstacle == null && PendingRenames.Find(good.Store).Count == 0 && !Directory.Exists(PendingRenames.AsideFolder(good.Store)), resolved.Message);
        good.Consistent("recovered", renamed: true);

        // What it cannot finish says why. Only the journal moves, with every byte; the originals and the catalogue stay.
        void Aside(string expected, Photos photos)
        {
            string Media() => Directory.Exists(photos.Media) ? Snapshot(photos.Media) : "";
            var seen = Only(photos.Store);
            string catalogs = Snapshot(Managed("catalogs")), media = Media();
            byte[] journal = File.ReadAllBytes(photos.JournalPath);
            var tried = PendingRenames.Resolve(photos.Store, seen);
            Check(tried.Obstacle?.Contains(expected, StringComparison.Ordinal) == true, $"{expected}: {tried.Obstacle}");
            if (!File.ReadAllBytes(photos.JournalPath).AsSpan().SequenceEqual(journal))
            {
                Refused("journalChanged", () => PendingRenames.SetAside(photos.Store, seen)); // the user confirmed another one
                (seen, journal, catalogs) = (Only(photos.Store), File.ReadAllBytes(photos.JournalPath), Snapshot(Managed("catalogs")));
            }
            string kept = PendingRenames.SetAside(photos.Store, seen);
            Check(File.ReadAllBytes(kept).AsSpan().SequenceEqual(journal) && Path.GetDirectoryName(kept) == PendingRenames.AsideFolder(photos.Store), expected + ": the journal changed");
            Check(!photos.Journal && PendingRenames.Find(photos.Store).Count == 0 && photos.Inside == 0, expected + ": still pending");
            Equal(catalogs, Snapshot(Managed("catalogs")), expected + ": the catalogues"); Equal(media, Media(), expected + ": the originals");
            PendingRenames.RequireNone(new CatalogSet(Module)); // a restore may come
            Refused("journalChanged", () => PendingRenames.SetAside(photos.Store, seen)); // the same one only once
        }
        var one = Interrupted();
        string index = Managed("catalogs", "index.json");
        byte[] good1 = File.ReadAllBytes(index);
        File.WriteAllText(index, "{"); Aside("Seznam katalogů je poškozený", one); File.WriteAllBytes(index, good1);
        one = Interrupted();
        string file = one.Open.Place.At("catalog.json");
        good1 = File.ReadAllBytes(file);
        File.WriteAllBytes(file, good1[..^9]); Aside("", one); File.WriteAllBytes(file, good1);
        one = Interrupted(); File.WriteAllText(one.JournalPath, "{"); Aside("poškozený", one);
        one = Interrupted(); Directory.Move(one.Media, one.Media + "-odpojeno"); Aside("není dostupná", one);
        one = Interrupted(); one.Store.SetMediaFolder(one.Name, null); Aside("nemá nastavenou složku médií", one);
        one = Interrupted(); File.WriteAllText(Path.Combine(one.Media, "P000001_front.jpg"), "someone else wrote here"); Aside("konfliktů: 1", one);
        Equal(6, Directory.GetFiles(PendingRenames.AsideFolder(one.Store)).Length, "every journal is kept");
        CatalogSnapshot.OfStore(Module); // and the backup works again
    }

    private static void NewNameAndStore()
    {
        var store = Store();
        Check(store.SuggestName() == "Katalog" && store.CreationProblem() == null && store.CreationProblem(3) == null && !Directory.Exists(Module), "an empty store");
        foreach (string name in (string[])["KATALOG", "Katalog 2", "katalog 4"]) store.CreateEmpty(name);
        Equal("Katalog 3", store.SuggestName(), "the first gap"); Check(store.NameProblem("katalog 2") != null, "taken in another case");
        store.CreateEmpty("Katalog 3"); Equal("Katalog 5", store.SuggestName(), "after all of them");

        string index = Managed("catalogs", "index.json");
        byte[] list = File.ReadAllBytes(index);
        void Unusable(string expected)
        {
            string? name = null;
            new Job(() => name = store.SuggestName()).Done("the search for a name");
            Check(name is { Length: > 0 } && store.CreationProblem() is { } why && why.Contains(expected, StringComparison.Ordinal), $"{expected}: {store.CreationProblem()}");
            Equal(null, store.NameProblem("Jiný"), "a name is not guilty of the store");
            int files = Directory.GetFileSystemEntries(Managed("catalogs")).Length;
            try { store.CreateEmpty("Jiný"); throw new InvalidOperationException("created in " + expected); } catch (MigrationException) { }
            Equal(files, Directory.GetFileSystemEntries(Managed("catalogs")).Length, expected + ": something was created");
        }
        File.WriteAllText(index, "{"); Unusable("poškozený");
        File.Delete(index); Unusable("chybí");
        File.WriteAllBytes(index, list);
        using (new FileStream(index, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Unusable("teď nelze přečíst");
        Directory.Move(Managed("catalogs"), At("stranou")); Junction(Managed("catalogs"), At("stranou")); Unusable("přesměrovanou");
        Directory.Delete(Managed("catalogs")); Directory.Move(At("stranou"), Managed("catalogs"));
        Check(store.CreationProblem() == null && store.Names().Count == 4, "healthy again");

        // Five files are here with the list and one place belongs to the preferences. Three files stop fitting sooner than one.
        for (int i = 5; i < CatalogSet.MemberLimit - 3; i++) store.CreateEmpty("Plnicí " + i);
        Check(store.CreationProblem() == null && store.CreationProblem(3) is { } import && import.Contains("nejvýš 64", StringComparison.Ordinal), "no room for an import");
        store.CreateEmpty("Předposlední"); store.CreateEmpty("Poslední");
        Check(store.CreationProblem() is { } full && full.Contains("nejvýš 64", StringComparison.Ordinal), "full");
        Refused("tooMany", () => store.CreateEmpty("Už ne"));
        store.Gallery = new(120, CatalogSort.Id, false);
        Equal(CatalogSet.MemberLimit, Captured().Count, "a full store can be backed up");
    }
}
