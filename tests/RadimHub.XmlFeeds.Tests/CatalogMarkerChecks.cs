using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;

/// <summary>
/// SPB-07D.4.2: catalog schema v15, the transactional marker and its common commit, the verified protective copy of the
/// v14 to v15 migration, the verification-only open and the audit of every writing path of the catalog.
/// </summary>
internal static class CatalogMarkerChecks
{
    private static async Task Step(string name, Func<Task> action) { await action(); Console.WriteLine("PASS " + name); }
    private static Task Step(string name, Action action) => Step(name, () => { action(); return Task.CompletedTask; });

    private sealed class Gate
    {
        internal readonly List<string> Log = [];
        internal int Held;
        internal IDisposable Enter()
        {
            Log.Add("enter");
            Held++;
            return new Lease(() => { Held--; Log.Add("exit"); });
        }
    }
    private sealed class Lease(Action release) : IDisposable { public void Dispose() => release(); }
    /// <summary>Reports synchronously on the reporting thread, in order.</summary>
    private sealed class Steps(Action<CatalogOpenProgress> report) : IProgress<CatalogOpenProgress>
    {
        public void Report(CatalogOpenProgress value) { lock (this) report(value); }
    }
    private static bool Throws<T>(Action action) where T : Exception
    {
        try { action(); return false; }
        catch (T) { return true; }
    }

    private static string Db(string root) => Path.Combine(root, "library", "feed.db");
    private static SqliteConnection Raw(string path, bool foreignKeys = true, int timeout = 30)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        { DataSource = path, Pooling = false, ForeignKeys = foreignKeys, DefaultTimeout = timeout }.ToString());
        connection.Open();
        return connection;
    }
    private static object? Scalar(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }
    private static object? Scalar(string path, string sql) { using var c = Raw(path); return Scalar(c, sql); }
    private static long Version(string root) => (long)Scalar(Db(root), "PRAGMA user_version")!;
    private static CatalogMarker? Marker(string root)
    {
        var snapshot = FeedCatalog.ReadBackupSnapshot(Db(root), false, null, CancellationToken.None);
        return snapshot.Marker;
    }
    private static string Content(string path) =>
        FeedCatalog.ContentHash(FeedCatalog.ReadBackupSnapshot(path, false, null, CancellationToken.None, history: true));
    private static string[] Copies(string directory) =>
        Directory.Exists(directory) ? [.. Directory.GetFiles(directory, "*.db").Order(StringComparer.Ordinal)] : [];
    // Bytes of the closed database; a refused open must not change them nor leave a WAL behind.
    private static string Bytes(string root)
    {
        SqliteConnection.ClearAllPools();
        That(!File.Exists(Db(root) + "-wal") || new FileInfo(Db(root) + "-wal").Length == 0, "WAL left behind");
        return Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Db(root))));
    }
    private static string Failure(Action action)
    {
        try { action(); }
        catch (ArgumentException error) { return error.Message.Split(' ')[0]; }
        catch (Exception error) when (error is InvalidDataException or IOException or InvalidOperationException) { return error.Message; }
        throw new InvalidOperationException("Expected a failure");
    }

    private static async Task<(Guid Feed, Guid Other, FeedGroup Group)> Populate(FeedCatalog catalog, string dir, WorkerClient worker)
    {
        var group = new FeedGroup(Guid.NewGuid(), "Skupina");
        catalog.SaveGroup(group);
        var source = new Source(Guid.NewGuid(), SourceKind.File, Path.Combine(dir, "fixture-" + Guid.NewGuid().ToString("N") + ".xml"));
        var feed = new Feed(Guid.NewGuid(), "alfa", [source], [group.Id]);
        var other = new Feed(Guid.NewGuid(), "beta", [source with { Id = Guid.NewGuid() }], [group.Id]);
        catalog.SaveFeed(feed);
        catalog.SaveFeed(other);
        File.WriteAllText(source.Location, "<feed><r code='0007'><title>Žlutý kůň</title></r><r code='0008'>před<title>pes</title>po</r></feed>");
        var acquirer = new FeedAcquirer(catalog, worker);
        await acquirer.AcquireAsync(feed.Id);
        await acquirer.AcquireAsync(other.Id);
        var built = await new FeedIndex(catalog, worker).BuildAsync(feed.Id, new(IndexMode.Structural));
        catalog.ActivateGeneration(built.Identity, null);
        SqliteConnection.ClearAllPools();
        return (feed.Id, other.Id, group);
    }

    internal static async Task Run(string dir, WorkerClient worker)
    {
        await Step("New catalog: v14 without an upgrade, v15 with the marker under the gate", () =>
        {
            var legacy = new FeedCatalog(Path.Combine(dir, "new14"));
            That(Version(legacy.Root) == 14 && Scalar(Db(legacy.Root), "SELECT 1 FROM sqlite_schema WHERE name='CatalogMarker'") == null, "v14");
            var gate = new Gate();
            string recovery = Path.Combine(dir, "recovery-new");
            var created = new FeedCatalog(Path.Combine(dir, "new15"), new CatalogUpgrade(gate.Enter, recovery));
            That(Version(created.Root) == 15 && Marker(created.Root) == new CatalogMarker(1, null) && created.ProtectiveCopy == null &&
                Copies(recovery).Length == 0 && gate.Log.SequenceEqual(["enter", "exit"]) && gate.Held == 0, "new v15");
            // SPB-07E.2: a writing transaction of the live catalog enters the same gate; reading and reopening do not.
            created.SaveGroup(new(Guid.NewGuid(), "G"));
            That(gate.Log.SequenceEqual(["enter", "exit", "enter", "exit"]) && gate.Held == 0, "a write enters the gate: " + string.Join(",", gate.Log));
            _ = created.LoadGroups();
            string bytes = Bytes(created.Root);
            var reopened = new FeedCatalog(created.Root);
            That(Marker(created.Root) == new CatalogMarker(2, null) && Bytes(created.Root) == bytes && gate.Log.Count == 4, "reopen is read-only");
            That(Failure(() => legacy.Use(Guid.NewGuid(), _ => true)) == "CatalogMarkerUnavailable" && Version(legacy.Root) == 14, "operation on v14");
            _ = reopened;
        });

        string main = Path.Combine(dir, "main");
        var catalog = new FeedCatalog(main);
        var (feed, other, group) = await Populate(catalog, dir, worker);
        string recoveryMain = Path.Combine(dir, "recovery-main");
        FeedCatalog migrated = null!;
        await Step("Migration of a v14 catalog with real data after a verified protective copy under the gate", () =>
        {
            string content = Content(Db(main));
            string export = catalog.Export(true);
            long pages = (long)Scalar(Db(main), "PRAGMA page_count")!;
            var gate = new Gate();
            bool blocked = false;
            var upgrade = new CatalogUpgrade(gate.Enter, recoveryMain)
            {
                Step = step =>
                {
                    gate.Log.Add($"{step}:{gate.Held}");
                    if (step != CatalogUpgradeStep.Copied) return;
                    // The migration holds the write lock while it copies: no other writer can commit in between.
                    using var writer = Raw(Db(main), timeout: 1);
                    try { Scalar(writer, "BEGIN IMMEDIATE"); }
                    catch (SqliteException error) when (error.SqliteErrorCode == 5) { blocked = true; }
                }
            };
            migrated = new FeedCatalog(main, upgrade);
            That(blocked && gate.Log.SequenceEqual(["enter", "Copied:1", "Migrated:1", "Committed:1", "exit"]), string.Join(",", gate.Log));
            That(Version(main) == 15 && Marker(main) == new CatalogMarker(1, null), "migrated marker");
            That(Content(Db(main)) == content && migrated.Export(true) == export, "content changed by the migration");
            string copy = migrated.ProtectiveCopy!;
            That(Copies(recoveryMain).SequenceEqual([copy]) && !File.Exists(copy + "-wal") && !File.Exists(copy + "-journal"), "copy files");
            That((long)Scalar(copy, "PRAGMA user_version")! == 14 && Equals(Scalar(copy, "PRAGMA journal_mode"), "delete") &&
                (long)Scalar(copy, "PRAGMA page_count")! == pages && Equals(Scalar(copy, "PRAGMA integrity_check"), "ok") &&
                Content(copy) == content, "copy is not the verified v14 original");
            That(CatalogCopy.VerifyManifest(copy).Identity == new CatalogCopyIdentity(14, null, content, pages) &&
                CatalogCopy.Inventory(recoveryMain, deep: true) is [{ State: CatalogCopyState.Ready }], "copy verification");
            var again = new FeedCatalog(main, new CatalogUpgrade(gate.Enter, recoveryMain));
            That(again.ProtectiveCopy == null && Copies(recoveryMain).Length == 1 && gate.Log.Count == 5 && Marker(main) == new CatalogMarker(1, null),
                "a v15 open migrates again");
            var snapshot = FeedCatalog.ReadBackupSnapshot(Db(main), false, null, CancellationToken.None);
            That(snapshot.CatalogSchema == 15 && FeedCatalog.ReadBackupSnapshot(copy, false, null, CancellationToken.None) is
                { CatalogSchema: 14, Marker: null }, "read-only export distinguishes v14 and v15");
        });

        await Step("Common commit: relevant writes advance the marker, reads and empty writes do not, operations are recorded", () =>
        {
            long Sequence() => Marker(main)!.Sequence;
            long start = Sequence();
            migrated.SaveGroup(group);
            That(Marker(main) == new CatalogMarker(start + 1, null), "write of identical content");
            migrated.Load(feed);
            migrated.LoadGroups();
            migrated.Use(s => { s.Exec("DELETE FROM FeedGroups WHERE id=$p0", Guid.NewGuid().ToString()); return true; });
            That(Sequence() == start + 1, "a read or an empty write advanced the marker");
            var operation = Guid.NewGuid();
            migrated.Use(operation, _ => true);
            That(Marker(main) == new CatalogMarker(start + 2, operation), "operation");
            migrated.SaveGroup(group with { Name = "Jiná" });
            That(Marker(main) == new CatalogMarker(start + 3, null), "ordinary write after an operation");
            That(Failure(() => migrated.Use(Guid.Empty, _ => true)) == "CatalogOperation", "empty operation");
        });

        await Step("Atomic marker and data: a rollback keeps both, a failed marker update rolls the data back", () =>
        {
            var before = Marker(main);
            string name = (string)Scalar(Db(main), $"SELECT name FROM FeedGroups WHERE id='{group.Id}'")!;
            That(Failure(() => migrated.Use<bool>(s =>
            {
                s.Exec("UPDATE FeedGroups SET name='rollback' WHERE id=$p0", group.Id.ToString());
                throw new InvalidOperationException("abort");
            })) == "abort", "abort");
            That(Marker(main) == before && Equals(Scalar(Db(main), $"SELECT name FROM FeedGroups WHERE id='{group.Id}'"), name), "rollback");
            using (var raw = Raw(Db(main))) Scalar(raw, "DELETE FROM CatalogMarker");
            var lost = new FeedGroup(Guid.NewGuid(), "Bez značky");
            That(Failure(() => migrated.SaveGroup(lost)) == "DamagedCatalog", "marker missing at commit");
            That(Scalar(Db(main), $"SELECT count(*) FROM FeedGroups WHERE id='{lost.Id}'") is 0L, "data committed without its marker");
            using (var raw = Raw(Db(main))) Scalar(raw, $"INSERT INTO CatalogMarker VALUES(1,{before!.Sequence},NULL)");
            That(Marker(main) == before, "marker restored");
        });

        await Step("Index batch writes advance the marker once per committed batch", async () =>
        {
            var service = new FeedIndex(migrated, worker);
            long Sequence() => Marker(main)!.Sequence;
            long start = Sequence();
            var small = await service.BuildAsync(other, new(IndexMode.Structural), new() { BatchRecords = 1 });
            long first = Sequence() - start;
            start = Sequence();
            var large = await service.BuildAsync(other, new(IndexMode.Structural), new() { BatchRecords = 2048 });
            long second = Sequence() - start;
            That(small.Batches > large.Batches && small.Batches >= 4 && first - second == small.Batches - large.Batches,
                $"batches {small.Batches}/{large.Batches} marker {first}/{second}");
        });

        await Step("Generation pins: opening, renewing and releasing a lease keep the marker", () =>
        {
            var before = Marker(main);
            var lease = migrated.OpenNavigation(new([feed]), TimeSpan.FromMinutes(1));
            That(lease.Generations.Count == 1 && Scalar(Db(main), "SELECT count(*) FROM GenerationPins") is > 0L, "pinned");
            lease.Renew(TimeSpan.FromMinutes(5));
            That(lease.TryRenew(TimeSpan.FromMinutes(6)), "renew");
            That(Marker(main) == before, "pin renewal advanced the marker");
            lease.Dispose();
            That(Marker(main) == before && Scalar(Db(main), "SELECT count(*) FROM GenerationPins") is 0L, "release advanced the marker");
        });

        await Step("Migration refuses insufficient capacity at the exact boundary without changing the catalog", () =>
        {
            var legacy = new FeedCatalog(Path.Combine(dir, "capacity"));
            legacy.SaveGroup(new(Guid.NewGuid(), "K"));
            string root = legacy.Root, recovery = Path.Combine(dir, "recovery-capacity");
            long bytes = (long)Scalar(Db(root), "PRAGMA page_count")! * (long)Scalar(Db(root), "PRAGMA page_size")!;
            long required = CatalogCopy.Required(bytes);
            string content = Content(Db(root)), state = Bytes(root);
            foreach (long free in new[] { 0L, required - 1 })
            {
                That(Failure(() => _ = new FeedCatalog(root, new CatalogUpgrade(new Gate().Enter, recovery) { FreeSpace = _ => free }))
                    == "CatalogCopyCapacity", "capacity");
                That(Version(root) == 14 && Content(Db(root)) == content && Bytes(root) == state && Copies(recovery).Length == 0, "unchanged");
            }
            var done = new FeedCatalog(root, new CatalogUpgrade(new Gate().Enter, recovery) { FreeSpace = _ => required });
            That(Version(root) == 15 && Copies(recovery).Length == 1 && done.ProtectiveCopy != null, "boundary");
        });

        await Step("Migration refuses an invalid copy (content, identity, damaged pages) and keeps v14", () =>
        {
            var legacy = new FeedCatalog(Path.Combine(dir, "invalid"));
            var g = new FeedGroup(Guid.NewGuid(), "Neplatná");
            legacy.SaveGroup(g);
            string root = legacy.Root, recovery = Path.Combine(dir, "recovery-invalid");
            string content = Content(Db(root));
            var tampering = new Action<string>[]
            {
                copy => { using var c = Raw(copy); Scalar(c, $"UPDATE FeedGroups SET name='podvrh' WHERE id='{g.Id}'"); },
                copy => { using var c = Raw(copy); Scalar(c, "PRAGMA user_version=13"); },
                copy =>
                {
                    using var file = new FileStream(copy, FileMode.Open, FileAccess.Write);
                    file.Position = 4096 * 2;
                    file.Write(Enumerable.Repeat((byte)0x5A, 4096).ToArray());
                }
            };
            foreach (var tamper in tampering)
            {
                var upgrade = new CatalogUpgrade(new Gate().Enter, recovery) { CopyWritten = path => { tamper(path); SqliteConnection.ClearAllPools(); } };
                That(Failure(() => _ = new FeedCatalog(root, upgrade)) == "CatalogCopyInvalid", "invalid copy accepted");
                That(Version(root) == 14 && Content(Db(root)) == content && Copies(recovery).Length == 0, "catalog or copy left");
            }
        });

        await Step("Migration refuses a non-WAL catalog and a foreign key violation without writing", () =>
        {
            var legacy = new FeedCatalog(Path.Combine(dir, "guards"));
            string root = legacy.Root, recovery = Path.Combine(dir, "recovery-guards");
            legacy.SaveGroup(new(Guid.NewGuid(), "Stráž"));
            SqliteConnection.ClearAllPools();
            using (var raw = Raw(Db(root))) That(Equals(Scalar(raw, "PRAGMA journal_mode=DELETE"), "delete"), "journal");
            That(Failure(() => _ = new FeedCatalog(root, new CatalogUpgrade(new Gate().Enter, recovery))) == "WalUnavailable", "WAL guard");
            That(Version(root) == 14 && Copies(recovery).Length == 0, "non-WAL migrated");
            _ = new FeedCatalog(root);
            That(Equals(Scalar(Db(root), "PRAGMA journal_mode"), "wal"), "WAL restored by the writing open");
            using (var raw = Raw(Db(root), foreignKeys: false))
                Scalar(raw, $"INSERT INTO FeedGroupMembers VALUES('{Guid.NewGuid()}','{Guid.NewGuid()}')");
            That(Failure(() => _ = new FeedCatalog(root, new CatalogUpgrade(new Gate().Enter, recovery))) == "DamagedCatalog", "FK guard");
            That(Version(root) == 14 && Copies(recovery).Length == 0, "damaged migrated");
        });

        await Step("Interrupted migration: an exception or a killed process before COMMIT leaves v14, after COMMIT v15", async () =>
        {
            var legacy = new FeedCatalog(Path.Combine(dir, "interrupted"));
            string root = legacy.Root, recovery = Path.Combine(dir, "recovery-interrupted");
            await Populate(legacy, dir, worker);
            string content = Content(Db(root));
            foreach (var stop in new[] { CatalogUpgradeStep.Copied, CatalogUpgradeStep.Migrated })
            {
                var upgrade = new CatalogUpgrade(new Gate().Enter, recovery)
                { Step = step => { if (step == stop) throw new InvalidOperationException("interrupted"); } };
                That(Failure(() => _ = new FeedCatalog(root, upgrade)) == "interrupted", "interrupt");
                That(Version(root) == 14 && Content(Db(root)) == content && Copies(recovery).Length == 0, "interrupted " + stop);
            }
            await Kill(root, recovery, CatalogUpgradeStep.Migrated);
            That(Version(root) == 14 && Content(Db(root)) == content, "killed before COMMIT");
            // The killed process could not remove its verified copy: it stays as a valid recovery artifact.
            var orphan = Copies(recovery);
            That(orphan.Length == 1 && Content(orphan[0]) == content, "orphan copy");
            _ = new FeedCatalog(root);
            That(Version(root) == 14, "a plain open after the kill migrated");
            await Kill(root, recovery, CatalogUpgradeStep.Committed);
            That(Version(root) == 15 && Marker(root) == new CatalogMarker(1, null) && Content(Db(root)) == content &&
                Copies(recovery).Length == 2, "killed after COMMIT");
            _ = new FeedCatalog(root);
        });

        await Step("Refusal without writing: v15 without or with a damaged marker, a newer schema and the older build", () =>
        {
            var legacy = new FeedCatalog(Path.Combine(dir, "refusal"));
            legacy.SaveGroup(new(Guid.NewGuid(), "R"));
            string root = legacy.Root;
            void Refused(string expected, string backup)
            {
                string state = Bytes(root);
                That(Failure(() => _ = new FeedCatalog(root)) == expected, expected);
                That(Failure(() => _ = new FeedCatalog(root, new CatalogUpgrade(new Gate().Enter, Path.Combine(dir, "recovery-refusal")))) == expected, expected);
                That(Failure(() => FeedCatalog.Verify(root)) == expected, expected);
                That(Failure(() => FeedCatalog.ReadBackupSnapshot(Db(root), false, null, CancellationToken.None)) == backup, backup);
                That(Bytes(root) == state, "refusal wrote " + expected);
            }
            SqliteConnection.ClearAllPools();
            using (var raw = Raw(Db(root))) Scalar(raw, "PRAGMA user_version=15");
            Refused("UnknownCatalog", "XmlBackupCatalogVersion");
            using (var raw = Raw(Db(root))) Scalar(raw, "PRAGMA user_version=14");
            _ = new FeedCatalog(root, new CatalogUpgrade(new Gate().Enter, Path.Combine(dir, "recovery-refusal")));
            using (var raw = Raw(Db(root))) Scalar(raw, $"UPDATE CatalogMarker SET operation='{new string('z', 32)}'");
            Refused("DamagedCatalog", "XmlBackupCatalogIntegrity");
            using (var raw = Raw(Db(root))) Scalar(raw, "UPDATE CatalogMarker SET operation=NULL; PRAGMA user_version=16");
            Refused("UnknownCatalog", "XmlBackupCatalogVersion");
            using (var raw = Raw(Db(root))) Scalar(raw, "PRAGMA user_version=15");
            OlderBuild(root, Path.Combine(dir, "older-v14"));
        });

        await Step("Verification-only open writes nothing, runs beside an open writer and refuses an older schema", () =>
        {
            var legacy = new FeedCatalog(Path.Combine(dir, "verify"));
            legacy.SaveGroup(new(Guid.NewGuid(), "V"));
            string root = legacy.Root, state = Bytes(root);
            FeedCatalog.Verify(root);
            _ = new FeedCatalog(root);
            That(Bytes(root) == state, "verification wrote");
            using (var writer = Raw(Db(root), timeout: 1))
            {
                Scalar(writer, "BEGIN IMMEDIATE");
                Scalar(writer, $"INSERT INTO FeedGroups VALUES('{Guid.NewGuid()}','nepotvrzená')");
                var clock = Stopwatch.StartNew();
                FeedCatalog.Verify(root);
                _ = new FeedCatalog(root);
                That(clock.Elapsed < TimeSpan.FromSeconds(5), "verification waited for the writer");
                Scalar(writer, "ROLLBACK");
            }
            using (var raw = Raw(Db(root))) Scalar(raw, "PRAGMA user_version=13");
            That(Failure(() => FeedCatalog.Verify(root)) == "CatalogMigrationRequired", "older schema");
            using (var raw = Raw(Db(root))) Scalar(raw, "PRAGMA user_version=14");
        });

        await Step("SPB-07D.5.3 the migration reports its five steps and a cancellation at each step leaves v14 without a copy", async () =>
        {
            var legacy = new FeedCatalog(Path.Combine(dir, "phases"));
            string root = legacy.Root, recovery = Path.Combine(dir, "recovery-phases");
            await Populate(legacy, dir, worker);
            string content = Content(Db(root)), state = Bytes(root);
            CatalogOpenPhase[] steps = [CatalogOpenPhase.CheckingSource, CatalogOpenPhase.Copying, CatalogOpenPhase.VerifyingCopy,
                CatalogOpenPhase.Migrating, CatalogOpenPhase.VerifyingMigration];
            foreach (var stop in steps)
            {
                var gate = new Gate();
                using var cancel = new CancellationTokenSource();
                var seen = new List<CatalogOpenPhase>();
                bool cancelled = false;
                try
                {
                    _ = new FeedCatalog(root, new CatalogUpgrade(gate.Enter, recovery),
                        phase: step => { seen.Add(step); if (step == stop) cancel.Cancel(); }, cancellation: cancel.Token);
                }
                catch (OperationCanceledException error) when (error.CancellationToken == cancel.Token) { cancelled = true; }
                That(cancelled, "a cancelled migration completed at " + stop);
                That(seen.SequenceEqual(steps.TakeWhile(step => step != stop).Append(stop)), "steps " + string.Join(",", seen));
                That(Version(root) == 14 && Content(Db(root)) == content && gate.Held == 0 &&
                    (!Directory.Exists(recovery) || Directory.GetFiles(recovery).Length == 0), "cancelled at " + stop);
                That(Bytes(root) == state, "a cancelled migration changed the catalog at " + stop);
            }
            var all = new List<CatalogOpenPhase>();
            var migrated = new FeedCatalog(root, new CatalogUpgrade(new Gate().Enter, recovery), phase: all.Add);
            That(all.SequenceEqual(steps) && Version(root) == 15 && Content(Db(root)) == content && Copies(recovery).Length == 1,
                "uncancelled migration " + string.Join(",", all));
            _ = migrated;
            SqliteConnection.ClearAllPools();
            var opened = new List<CatalogOpenProgress>();
            var scheduler = await UpdateScheduler.OpenAsync(root, worker, null, new Steps(opened.Add), CancellationToken.None);
            await scheduler.StopAsync();
            That(opened.SequenceEqual([new(CatalogOpenPhase.Verifying), new(CatalogOpenPhase.Recovering),
                new(CatalogOpenPhase.Maintaining, 0, 2), new(CatalogOpenPhase.Maintaining, 1, 2)]), "open steps " + string.Join(",", opened));
            using var before = new CancellationTokenSource();
            before.Cancel();
            string verified = Bytes(root);
            That(Throws<OperationCanceledException>(() => _ = new FeedCatalog(root, null, cancellation: before.Token)) &&
                Bytes(root) == verified, "a cancelled verification open");
        });

        await Step("SPB-07D.5.3 cancelling interrupts a running read-only check and reports it as cancelled, never as damage", () =>
        {
            using (var s = new Session(new SqliteConnectionStringBuilder { DataSource = ":memory:", Pooling = false }.ToString()))
            {
                using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
                var clock = Stopwatch.StartNew();
                bool interrupted = false;
                using (s.InterruptOn(cancel.Token))
                {
                    // Bounded (minutes without an interrupt), so a missing interrupt fails instead of hanging.
                    try { s.One("WITH RECURSIVE c(x) AS (SELECT 1 UNION ALL SELECT x+1 FROM c WHERE x<2000000000) SELECT count(*) FROM c"); }
                    catch (SqliteException error) when (error.SqliteErrorCode == 9) { interrupted = true; }
                }
                That(interrupted && clock.Elapsed < TimeSpan.FromSeconds(10), "endless read was not interrupted");
                That(Equals(s.One("SELECT 1"), 1L), "the session is unusable after the interrupt");
            }
            // A catalog whose checks take long enough to be cancelled while they run.
            var legacy = new FeedCatalog(Path.Combine(dir, "interrupt"));
            string root = legacy.Root, recovery = Path.Combine(dir, "recovery-interrupt");
            SqliteConnection.ClearAllPools();
            using (var raw = Raw(Db(root)))
                Scalar(raw, "CREATE TABLE Ballast(b BLOB); WITH RECURSIVE c(x) AS (SELECT 1 UNION ALL SELECT x+1 FROM c WHERE x<60000) " +
                    "INSERT INTO Ballast SELECT randomblob(4000) FROM c");
            string state = Bytes(root);
            // The shorter of two uninterrupted verification opens.
            var full = TimeSpan.MaxValue;
            for (int run = 0; run < 2; run++)
            {
                var clock2 = Stopwatch.StartNew();
                _ = new FeedCatalog(root);
                full = clock2.Elapsed < full ? clock2.Elapsed : full;
            }
            SqliteConnection.ClearAllPools();
            int verification = 0, migration = 0;
            var fastest = TimeSpan.MaxValue;
            for (int attempt = 0; attempt < 5; attempt++)
            {
                var delay = TimeSpan.FromTicks(full.Ticks / 3);
                using (var cancel = new CancellationTokenSource(delay))
                {
                    var clock3 = Stopwatch.StartNew();
                    try { _ = new FeedCatalog(root, null, cancellation: cancel.Token); }
                    catch (OperationCanceledException)
                    {
                        verification++;
                        fastest = clock3.Elapsed < fastest ? clock3.Elapsed : fastest;
                    }
                }
                using (var cancel = new CancellationTokenSource())
                {
                    try
                    {
                        _ = new FeedCatalog(root, new CatalogUpgrade(new Gate().Enter, recovery),
                            phase: step => { if (step == CatalogOpenPhase.CheckingSource) cancel.CancelAfter(delay); }, cancellation: cancel.Token);
                        throw new InvalidOperationException("The migration finished before its cancellation.");
                    }
                    catch (OperationCanceledException) { migration++; }
                }
                That(Version(root) == 14 && Bytes(root) == state && Copies(recovery).Length == 0, "a cancelled check changed the catalog");
            }
            Console.WriteLine(FormattableString.Invariant(
                $"  full verification {full.TotalMilliseconds:0} ms; cancelled verifications {verification}/5 (fastest {fastest.TotalMilliseconds:0} ms), migrations {migration}/5"));
            // Cancelled at a third of the checks: an interrupted check ends well before an uninterrupted one would.
            That(verification > 0 && fastest < full * 0.6, "no verification was interrupted while its checks ran");
        });

        await Step("SPB-07D.5.3 N2: the final check of the migration covers the schema table, the new tables, their rows and the version", () =>
        {
            var legacy = new FeedCatalog(Path.Combine(dir, "narrowed"));
            legacy.SaveGroup(new(Guid.NewGuid(), "Zúžená kontrola"));
            string root = legacy.Root;
            _ = new FeedCatalog(root, new CatalogUpgrade(new Gate().Enter, Path.Combine(dir, "recovery-narrowed")));
            SqliteConnection.ClearAllPools();
            string Verify()
            {
                SqliteConnection.ClearAllPools();
                using var s = new Session(new SqliteConnectionStringBuilder { DataSource = Db(root), Pooling = false, ForeignKeys = true }.ToString());
                s.Begin(write: false);
                try { FeedCatalog.VerifyMigration(s); return "ok"; }
                catch (InvalidDataException error) { return error.Message; }
                catch (SqliteException error) { return "Sqlite" + error.SqliteErrorCode; }
                finally { s.Abort(); }
            }
            That(Verify() == "ok", "a fresh migration fails its final check");
            void Refused(string change, string undo, string what)
            {
                using (var raw = Raw(Db(root), foreignKeys: false)) Scalar(raw, change);
                That(Verify() == "DamagedCatalog", what + " passed the final check");
                using (var raw = Raw(Db(root), foreignKeys: false)) Scalar(raw, undo);
                That(Verify() == "ok", what + " was not undone");
            }
            Refused($"INSERT INTO RestoreSuspensions VALUES('FeedEvidence','{Guid.NewGuid()}','{Guid.NewGuid():N}')",
                "DELETE FROM RestoreSuspensions", "a restore state row");
            Refused($"INSERT INTO GenerationProtections VALUES('{Guid.NewGuid()}','Source','{Guid.NewGuid():N}')",
                "DELETE FROM GenerationProtections", "a protection without its generation");
            Refused("UPDATE CatalogMarker SET sequence=2", "UPDATE CatalogMarker SET sequence=1", "a used marker");
            Refused("CREATE INDEX Extra ON RestoreSuspensions(item)", "DROP INDEX Extra", "an index on a new table");
            long page = (long)Scalar(Db(root), "PRAGMA page_size")!;
            long tree = (long)Scalar(Db(root), "SELECT rootpage FROM sqlite_schema WHERE name='GenerationProtectedSnapshots'")!;
            SqliteConnection.ClearAllPools();
            using (var file = new FileStream(Db(root), FileMode.Open, FileAccess.Write))
            {
                file.Position = (tree - 1) * page;
                file.Write(Enumerable.Repeat((byte)0x5A, (int)page).ToArray());
            }
            That(Verify() is "DamagedCatalog" or "Sqlite11", "a damaged page of a new table passed the final check");
        });

        await Step("Audit: every catalog transaction uses the common commit and every pin write is excluded", Audit);
    }

    private static async Task Kill(string root, string recovery, CatalogUpgradeStep step)
    {
        SqliteConnection.ClearAllPools();
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
        foreach (string arg in new[] { "catalog-upgrade-kill", root, recovery, step.ToString() }) start.ArgumentList.Add(arg);
        using var child = Process.Start(start)!;
        That(child.WaitForExit(60_000), "child did not stop");
        await Task.Yield();
        // Process.Kill terminates with exit code -1; an unhandled exception or a completed migration exits otherwise.
        That(child.ExitCode == -1, "child was not killed: " + child.ExitCode);
    }

    /// <summary>Child process: migrates and kills itself at the given step while the gate and the transaction are held.</summary>
    internal static void KillChild(string root, string recovery, string step)
    {
        var stop = Enum.Parse<CatalogUpgradeStep>(step);
        _ = new FeedCatalog(root, new CatalogUpgrade(new Gate().Enter, recovery)
        { Step = current => { if (current == stop) Process.GetCurrentProcess().Kill(); } });
        Environment.Exit(1);
    }

    /// <summary>
    /// The released build (catalog v14) opens a v14 catalog and refuses v15 without writing. The build comes from
    /// RADIMHUB_OLDER_BUILD, for example the XmlFeeds output of origin/main, or from artifacts/current. Its RadimHub
    /// assemblies load in their own context; SQLite and the framework are shared.
    /// </summary>
    private static void OlderBuild(string v15, string v14)
    {
        string current = Path.GetFullPath(Environment.GetEnvironmentVariable("RADIMHUB_OLDER_BUILD") is { Length: > 0 } configured
            ? configured : "artifacts/current");
        if (!File.Exists(Path.Combine(current, "RadimHub.XmlFeeds.dll")))
        {
            Console.WriteLine("SKIP older build: " + current + @"\RadimHub.XmlFeeds.dll is missing");
            return;
        }
        var context = new OlderContext(current);
        var type = context.LoadFromAssemblyPath(Path.Combine(current, "RadimHub.XmlFeeds.dll")).GetType("RadimHub.XmlFeeds.FeedCatalog", true)!;
        That(type.Assembly != typeof(FeedCatalog).Assembly, "older build shares the assembly");
        object older = Activator.CreateInstance(type, v14)!;
        var save = type.GetMethod("SaveGroup")!;
        var group = Guid.NewGuid();
        save.Invoke(older, [Activator.CreateInstance(save.GetParameters()[0].ParameterType, group, "Older build")]);
        SqliteConnection.ClearAllPools();
        That(Version(v14) == 14 && Scalar(Db(v14), "SELECT 1 FROM sqlite_schema WHERE name='CatalogMarker'") == null, "older build wrote v15");
        // The catalog the older build wrote migrates in this build through a verified copy, with unchanged content.
        string content = Content(Db(v14)), recovery = v14 + "-recovery";
        var migrated = new FeedCatalog(v14, new CatalogUpgrade(new Gate().Enter, recovery));
        SqliteConnection.ClearAllPools();
        That(Version(v14) == 15 && Marker(v14) == new CatalogMarker(1, null) && Content(Db(v14)) == content &&
            Copies(recovery).Length == 1 && Content(Copies(recovery)[0]) == content && migrated.LoadGroups().Single().Id == group,
            "older catalog migration");
        string state = Bytes(v15);
        try
        {
            Activator.CreateInstance(type, v15);
            throw new InvalidOperationException("The older build opened v15.");
        }
        catch (TargetInvocationException error) when (error.InnerException is InvalidDataException { Message: "UnknownCatalog" }) { }
        That(Bytes(v15) == state && Version(v15) == 15, "older build wrote to v15");
        Console.WriteLine("  older build " + type.Assembly.GetName().Version + " refused v15 without writing");
    }

    private sealed class OlderContext(string directory) : AssemblyLoadContext("older-build")
    {
        protected override Assembly? Load(AssemblyName name)
        {
            string path = Path.Combine(directory, name.Name + ".dll");
            return name.Name!.StartsWith("RadimHub.", StringComparison.Ordinal) && File.Exists(path) ? LoadFromAssemblyPath(path) : null;
        }
    }

    private static void Audit()
    {
        string source = Path.GetFullPath("src/RadimHub.XmlFeeds");
        That(File.Exists(Path.Combine(source, "Catalog.cs")), "run from the repository root");
        var files = Directory.GetFiles(source, "*.cs").ToDictionary(path => Path.GetFileName(path), File.ReadAllLines);
        IEnumerable<(string File, int Line, string Text)> Matches(string pattern) =>
            from file in files from line in file.Value.Select((text, index) => (text, index))
            where Regex.IsMatch(line.text, pattern) select (file.Key, line.index + 1, line.text.Trim());
        void Only(string what, string pattern, params (string File, int Count)[] allowed)
        {
            var found = Matches(pattern).ToArray();
            var counts = found.GroupBy(m => m.File).ToDictionary(g => g.Key, g => g.Count());
            bool ok = counts.Count == allowed.Length && allowed.All(a => counts.GetValueOrDefault(a.File) == a.Count);
            That(ok, what + ": " + string.Join(" | ", found.Select(m => $"{m.File}:{m.Line} {m.Text}")));
        }
        // The analytical store is a private scratch database in staging/analysis, not the catalog.
        Only("BeginTransaction", @"BeginTransaction\(", ("Catalog.cs", 1), ("AnalyticalStore.cs", 1));
        Only("SQLite commit", @"\b(tx|Tx|transaction)\.Commit\(\)", ("Catalog.cs", 1), ("AnalyticalStore.cs", 1));
        Only("transaction assignment", @"\bTx\s*=[^=]", ("Catalog.cs", 3), ("AnalyticalStore.cs", 2));
        Only("rollback marker callers", @"rollbackMarker:", ("CatalogRestoreRollback.cs", 1));
        Only("marker updates", @"UPDATE CatalogMarker SET sequence=", ("Catalog.cs", 1), ("CatalogMarker.cs", 1));
        Only("sessions", @"new Session\(|new\(new SqliteConnectionStringBuilder", ("Catalog.cs", 3), ("CatalogBackupRead.cs", 1),
            ("CatalogCopy.cs", 2), ("AnalyticalStore.cs", 1), ("CatalogRestoreWrite.cs", 1), ("CatalogRestoreRollback.cs", 1));
        Only("index sessions", @"OpenIndexSession\(", ("Catalog.cs", 1), ("FeedIndex.cs", 1), ("IndexSearch.cs", 2), ("IndexMaintenance.cs", 1));
        // CatalogCopy: read-only sources and the new copy file; the catalog is never written through them.
        Only("raw connections", @"new SqliteConnection\(", ("CatalogCopy.cs", 1));
        var pinWrites = Matches(@"(INSERT INTO|UPDATE|DELETE FROM) GenerationPins").ToArray();
        That(pinWrites.Length == 8 && pinWrites.All(m => m.Text.Contains("PinExec(", StringComparison.Ordinal)),
            "pin writes: " + string.Join(" | ", pinWrites.Select(m => $"{m.File}:{m.Line} {m.Text}")));
        That(!Matches(@"PinExec\(").Any(m => !m.Text.Contains("GenerationPins", StringComparison.Ordinal) && m.File != "Catalog.cs"),
            "PinExec writes another table");
        Only("restore state writes", @"(INSERT INTO|UPDATE|DELETE FROM) (RestoreSuspensions|GenerationProtections|GenerationProtectedSnapshots)\b",
            ("CatalogRestoreState.cs", 5));
        Console.WriteLine($"  audited {files.Count} files, {pinWrites.Length} pin writes");
    }
}
