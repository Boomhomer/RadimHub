using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;
using RadimHub.XmlFeeds;
using static XmlRestoreFixture;
using FeedCatalog = RadimHub.XmlFeeds.FeedCatalog;

/// <summary>
/// SPB-07D.4.3: protective copies of the XML stores and the capacity preflight, over real v15 catalogs and workspace files in
/// isolated folders. Preparation tests stop the coordinator before publication.
/// </summary>
internal static partial class XmlRestorePlanTests
{
    private const string Pending = "XmlRestoreApplicationPending";

    private static void RegisterRecoveryCopies(Action<string, Action> run)
    {
        run("SPB-07D.4.3 a v15 catalog with an active WAL gives a standalone verified copy with history, permissions and confirmations", LiveCopy);
        run("SPB-07D.4.3 a damaged, swapped, sidecar or changed copy fails verification and an existing copy is never replaced", Tampering);
        run("SPB-07D.4.3 migration copies are inventoried as ready, incomplete, damaged or unclassified with their cleanup rule", CopyInventory);
        run("SPB-07D.4.3 a change of the original during the copy stops the preparation and a cold copy excludes writers", RevisionChange);
        run("SPB-07D.4.3 capacity is summed per volume and a shortage stops the restore before any copy", Capacity);
        run("SPB-07D.4.3 a write or flush failure removes the copy and its staging and keeps the data", WriteFailure);
        run("SPB-07D.4.3 an existing workspace is copied byte for byte and missing stores are never created", WorkspaceCopy);
        run("SPB-07D.4.3 the preflight requires v15 with an advancing marker and the target's own candidate", Preconditions);
        run("SPB-07D.4.3 a process killed while preparing the copy leaves its staging for review and the data intact", Interruption);
    }

    private static XmlRestoreTarget CatalogTarget(Env env) => (XmlRestoreTarget)env.Targets[0];
    private static XmlRestoreTarget WorkspaceTarget(Env env) => (XmlRestoreTarget)env.Targets[1];
    private static string WorkspaceFile(string module) => Path.Combine(module, "workspace.json");

    private static Exception Thrown(Action action)
    {
        try { action(); }
        catch (Exception error) { return error; }
        throw new InvalidOperationException("The operation was expected to fail.");
    }

    /// <summary>A local v15 store with history, a network permission and a local confirmation, and its backup.</summary>
    private static (byte[] Backup, Seeded Seeded) Local(Env env)
    {
        var seeded = Seed(env.Source);
        var backup = env.Export();
        env.Install();
        AddHistory(env.Target, seeded);
        Trust(env.Target, seeded);
        using (var sql = Open(env.Target))
            Sql(sql, "UPDATE MappingRevisions SET definition=$p0 WHERE id=$p1",
                JsonSerializer.Serialize(seeded.Revision with { Confirmed = DateTimeOffset.UnixEpoch }), seeded.Revision.RevisionId.ToString());
        SqliteConnection.ClearAllPools();
        Upgrade(env);
        return (backup, seeded);
    }

    private static RestorePlan Confirmable(Env env, byte[] backup, RestorePlanner planner)
    {
        var decisions = Resolve(env, backup, RestoreMode.Merge, conflict => new(conflict.Key, RestoreChoice.KeepLocal)).Decisions;
        var plan = env.Preview(backup, RestoreMode.Merge, decisions, planner: planner);
        Assert(plan.CanApply && plan.Steps.Length == 2, "The plan is not confirmable for both stores.");
        return plan;
    }

    private static string[] Entries(Env env) => !Directory.Exists(env.Gate) ? [] :
        [.. Directory.GetFileSystemEntries(env.Gate).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)];

    // No staging, journal or marker of the failed preparation and the active data byte for byte as before.
    private static void Untouched(Env env, string[] files, RestoreRevision[] revisions, string context)
    {
        SqliteConnection.ClearAllPools();
        Assert(Entries(env).All(name => !name.StartsWith("staging-", StringComparison.Ordinal) && name is not ("pending" or "active")),
            context + ": recovery state remained: " + string.Join(",", Entries(env)));
        Assert(env.Files(env.Target).SequenceEqual(files), context + ": the active data changed.");
        Assert(env.Targets.Select(target => target.ReadRevision()).SequenceEqual(revisions), context + ": a revision changed.");
    }

    // The last connection that closes a WAL catalog read-write checkpoints it and removes its sidecars.
    private static void Cold(Env env)
    {
        SqliteConnection.ClearAllPools();
        using (var sql = Open(env.Target)) Sql(sql, "PRAGMA wal_checkpoint(TRUNCATE)");
        Assert(!File.Exists(CatalogFile(env.Target) + "-wal") && !File.Exists(CatalogFile(env.Target) + "-shm"), "The catalog is not cold.");
    }

    private static RestoreRevision[] Revisions(Env env) => [.. env.Targets.Select(target => target.ReadRevision())];

    /// <summary>Schema, header values and every row of every table, independent of page layout.</summary>
    private static string Dump(string database)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        { DataSource = database, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        connection.Open();
        var text = new StringBuilder();
        List<string> Rows(string sql)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            using var reader = command.ExecuteReader();
            var rows = new List<string>();
            while (reader.Read())
                rows.Add(string.Join("|", Enumerable.Range(0, reader.FieldCount).Select(index => reader.GetValue(index) switch
                {
                    DBNull => "∅",
                    byte[] bytes => Convert.ToHexString(bytes),
                    var value => Convert.ToString(value, CultureInfo.InvariantCulture)
                })));
            return rows;
        }
        text.AppendJoin('\n', Rows("SELECT type,name,tbl_name,sql FROM sqlite_schema ORDER BY type,name"));
        text.AppendJoin('\n', Rows("PRAGMA application_id")).AppendJoin('\n', Rows("PRAGMA user_version"));
        foreach (string table in Rows("SELECT name FROM sqlite_schema WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name"))
            text.Append('\n').Append(table).Append(':').AppendJoin('\n', Rows($"SELECT * FROM \"{table}\"").Order(StringComparer.Ordinal));
        return text.ToString();
    }

    private static string CopyFolder(Env env) => Directory.CreateDirectory(Path.Combine(env.Root, "copies", Guid.NewGuid().ToString("N"))).FullName;

    private static void LiveCopy()
    {
        using var env = new Env();
        var (backup, _) = Local(env);
        var catalog = CatalogTarget(env);
        string database = CatalogFile(env.Target);

        // A reader holds its snapshot, so the application's write stays in the WAL and is not checkpointed into the file.
        using var holder = Open(env.Target);
        using (var read = holder.BeginTransaction(deferred: true))
        {
            using (var command = holder.CreateCommand())
            {
                command.Transaction = read;
                command.CommandText = "SELECT count(*) FROM FeedGroups";
                command.ExecuteScalar();
            }
            new FeedCatalog(env.Target).SaveGroup(new(FeedGroupId, "Živá změna"));
            Assert(File.Exists(database + "-wal") && new FileInfo(database + "-wal").Length > 0, "No active WAL.");
            Assert(!Dump(new Uri(database).AbsoluteUri + "?immutable=1").Contains("Živá změna", StringComparison.Ordinal),
                "The change reached the database file; the WAL is not exercised.");
            var original = catalog.ReadRevision();
            Assert(original.Stamp.StartsWith("xml-catalog-v15:2:-:", StringComparison.Ordinal), original.Stamp);
            string[] files = env.Files(env.Target);
            string live = Dump(database);

            string copy = Path.Combine(CopyFolder(env), "original-000.bin");
            catalog.CreateRecoveryCopy(copy);
            catalog.VerifyRecoveryCopy(copy, original);
            Assert(env.Files(env.Target).SequenceEqual(files), "The copy changed the live catalog.");

            // The copy is the committed state with the WAL, standalone in rollback mode, with every local table.
            string copied = Dump(copy);
            Assert(copied == live && copied.Contains("Živá změna", StringComparison.Ordinal), "The copy differs from the live catalog.");
            var inspected = CatalogCopy.Inspect(copy);
            var snapshot = Snapshot(env.Target);
            Assert(inspected.Identity.Schema == 15 && inspected.Identity.Marker == new CatalogMarker(2, null) && snapshot.Marker == inspected.Identity.Marker &&
                inspected.Identity.Content == FeedCatalog.ContentHash(snapshot) && inspected.Bytes == new FileInfo(copy).Length &&
                inspected.Sha256 == Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(copy))), "The copy identity differs.");
            Assert(!new[] { "-wal", "-shm", "-journal" }.Any(suffix => File.Exists(copy + suffix)), "The copy depends on a sidecar.");
            using (var check = new SqliteConnection(new SqliteConnectionStringBuilder
                   { DataSource = new Uri(copy).AbsoluteUri + "?immutable=1", Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
            {
                check.Open();
                using var command = check.CreateCommand();
                command.CommandText = "SELECT (SELECT count(*) FROM FeedGenerations),(SELECT count(*) FROM FeedAcquisitions)," +
                    "(SELECT definition FROM MappingRevisions LIMIT 1),(SELECT journal_mode FROM pragma_journal_mode)";
                using var reader = command.ExecuteReader();
                Assert(reader.Read() && reader.GetInt64(0) == 1 && reader.GetInt64(1) == 1 && reader.GetString(2).Contains("1970-01-01", StringComparison.Ordinal) &&
                    reader.GetString(3) == "delete", "History, confirmation or journal mode is missing in the copy.");
            }

            // Standalone: alone in another folder it verifies against the same revision.
            string alone = Path.Combine(CopyFolder(env), "original-000.bin");
            File.Copy(copy, alone);
            catalog.VerifyRecoveryCopy(alone, original);
            read.Rollback();
        }
        holder.Close();
        SqliteConnection.ClearAllPools();
        Assert(backup.Length > 0);
    }

    private static void Tampering()
    {
        using var env = new Env();
        Local(env);
        var catalog = CatalogTarget(env);
        var original = catalog.ReadRevision();
        string folder = CopyFolder(env);
        string copy = Path.Combine(folder, "original-000.bin");
        catalog.CreateRecoveryCopy(copy);
        catalog.VerifyRecoveryCopy(copy, original);
        byte[] verified = File.ReadAllBytes(copy);
        string Refused(string path) => Failure(() => catalog.VerifyRecoveryCopy(path, original));
        string Variant(string name, Action<string> change)
        {
            string path = Path.Combine(folder, name);
            File.WriteAllBytes(path, verified);
            change(path);
            SqliteConnection.ClearAllPools();
            return path;
        }

        // A verified copy is never replaced: a second copy to its path fails and leaves it as it was.
        Assert(Thrown(() => catalog.CreateRecoveryCopy(copy)) is IOException && File.ReadAllBytes(copy).AsSpan().SequenceEqual(verified),
            "An existing copy was replaced.");
        catalog.VerifyRecoveryCopy(copy, original);
        Assert(Thrown(() => WorkspaceTarget(env).CreateRecoveryCopy(copy)) is IOException && File.ReadAllBytes(copy).AsSpan().SequenceEqual(verified),
            "An existing copy was replaced by the workspace.");

        // Damaged: truncated, overwritten pages or another file.
        Assert(Refused(Variant("truncated.bin", path => { using var file = File.OpenWrite(path); file.SetLength(verified.Length / 2); })) == "CatalogCopyInvalid");
        string pages = Refused(Variant("pages.bin", path =>
        {
            using var file = File.OpenWrite(path);
            file.Position = 4096;
            file.Write(Enumerable.Repeat((byte)0xA5, Math.Min(8192, verified.Length - 4096)).ToArray());
        }));
        Assert(pages is "CatalogCopyInvalid" or "XmlRecoveryCopyRevision", pages);
        Assert(Refused(Variant("foreign.bin", path => File.WriteAllBytes(path, Encoding.UTF8.GetBytes("{\"schemaVersion\":2}")))) == "CatalogCopyInvalid");
        Assert(Refused(Variant("header.bin", path => { using var file = File.OpenWrite(path); file.Position = 68; file.Write([1, 2, 3, 4]); })) ==
            "CatalogCopyInvalid", "A copy of another application passed.");

        // A sidecar would change what SQLite reads: refused before the copy is opened.
        foreach (string suffix in new[] { "-wal", "-journal", "-shm" })
            Assert(Refused(Variant("sidecar" + suffix.Trim('-') + ".bin", path => File.WriteAllBytes(path + suffix, [0]))) == "CatalogCopyInvalid", suffix);

        // Swapped: the v14 migration copy and a copy of a later state are valid catalogs of another revision.
        string migration = Directory.GetFiles(Path.Combine(env.Root, "catalog-recovery"), "*.db").Single();
        Assert(Refused(migration) == "XmlRecoveryCopyRevision", "The v14 original passed as the v15 copy.");
        var feedCatalog = new FeedCatalog(env.Target);
        feedCatalog.SaveGroup(new(FeedGroupId, "Později"));
        SqliteConnection.ClearAllPools();
        string later = Path.Combine(folder, "later.bin");
        catalog.CreateRecoveryCopy(later);
        catalog.VerifyRecoveryCopy(later, catalog.ReadRevision());
        Assert(Refused(later) == "XmlRecoveryCopyRevision", "A copy of a later state passed.");

        // Changed after verification: a valid write into the copy changes its revision.
        string changed = Variant("changed.bin", path =>
        {
            using var sql = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
            sql.Open();
            Sql(sql, "UPDATE FeedGroups SET name='Podvržená' WHERE id=$p0", FeedGroupId.ToString());
        });
        Assert(Refused(changed) == "XmlRecoveryCopyRevision", "A changed copy passed.");
        catalog.VerifyRecoveryCopy(copy, original);
        Assert(Failure(() => catalog.VerifyRecoveryCopy(copy, RestoreRevision.Missing)) == "XmlRecoveryCopyWithoutOriginal");
    }

    private static void CopyInventory()
    {
        using var env = new Env();
        Local(env);
        string recovery = Path.Combine(env.Root, "catalog-recovery");
        string ready = Directory.GetFiles(recovery, "*.db").Single();
        Assert(CatalogCopy.Inventory(recovery, deep: true) is [{ State: CatalogCopyState.Ready }] && CatalogCopy.Cleanup(CatalogCopyState.Ready) == "Retention");
        var manifest = JsonDocument.Parse(File.ReadAllBytes(ready + ".manifest.json")).RootElement;
        Assert(manifest.GetProperty("Purpose").GetString() == "migration" && manifest.GetProperty("Schema").GetInt64() == 14 &&
            manifest.GetProperty("Bytes").GetInt64() == new FileInfo(ready).Length, manifest.GetRawText());

        string Name() => $"feed.v15.{DateTime.UtcNow:yyyyMMddTHHmmssfffZ}.{Guid.NewGuid():N}.db";
        string incomplete = Path.Combine(recovery, Name());
        File.Copy(ready, incomplete);
        string damaged = Path.Combine(recovery, Name());
        File.Copy(ready, damaged);
        File.Copy(ready + ".manifest.json", damaged + ".manifest.json");
        using (var file = File.OpenWrite(damaged)) { file.Position = file.Length - 1; file.WriteByte(0x5A); }
        File.WriteAllText(Path.Combine(recovery, "poznamka.txt"), "cizí");
        Directory.CreateDirectory(Path.Combine(recovery, Name()));

        var entries = CatalogCopy.Inventory(recovery).ToDictionary(entry => entry.Name, entry => entry.State);
        Assert(entries.Count == 5 && entries[Path.GetFileName(ready)] == CatalogCopyState.Ready &&
            entries[Path.GetFileName(incomplete)] == CatalogCopyState.Incomplete && entries[Path.GetFileName(damaged)] == CatalogCopyState.Damaged &&
            entries["poznamka.txt"] == CatalogCopyState.Unclassified && entries.Values.Count(state => state == CatalogCopyState.Unclassified) == 2,
            string.Join(", ", entries));
        Assert(CatalogCopy.Cleanup(CatalogCopyState.Incomplete) == "Review" && CatalogCopy.Cleanup(CatalogCopyState.Damaged) == "Never" &&
            CatalogCopy.Cleanup(CatalogCopyState.Unclassified) == "Never");
        Assert(Failure(() => CatalogCopy.VerifyManifest(damaged)) == "CatalogCopyChanged");
        Assert(Failure(() => CatalogCopy.VerifyManifest(incomplete)) == "CatalogCopyManifest");
        // The inventory reads only.
        Assert(File.Exists(incomplete) && File.Exists(damaged) && Directory.GetFileSystemEntries(recovery).Length == 7);

        // The recovery root of the coordinator: staging needs review, active and blocked evidence is never removed.
        Assert(RecoveryArtifacts.Cleanup(RecoveryArtifactKind.Completed) == RecoveryCleanup.Retention &&
            RecoveryArtifacts.Cleanup(RecoveryArtifactKind.Staging) == RecoveryCleanup.Review &&
            new[] { RecoveryArtifactKind.ActiveEvidence, RecoveryArtifactKind.Blocked, RecoveryArtifactKind.Unclassified }
                .All(kind => RecoveryArtifacts.Cleanup(kind) == RecoveryCleanup.Never));
    }

    private static void RevisionChange()
    {
        using var env = new Env();
        var (backup, _) = Local(env);
        var planner = env.Restore;
        var coordinator = new RestoreCoordinator(new RestoreGate(env.Gate), planner);
        var catalog = CatalogTarget(env);

        // Live catalog: a write while the copy is prepared is in the copy, which then differs from the confirmed original.
        var plan = Confirmable(env, backup, planner);
        var original = catalog.ReadRevision();
        using (var holder = Open(env.Target))
        {
            Sql(holder, "PRAGMA user_version");
            Assert(File.Exists(CatalogFile(env.Target) + "-wal"), "The catalog is not live.");
            int writes = 0;
            catalog.CopyStage = (stage, _) =>
            {
                if (stage != CatalogCopyStage.Claimed || writes++ > 0) return;
                new FeedCatalog(env.Target).SaveGroup(new(FeedGroupId, "Souběžná změna"));
            };
            var error = Thrown(() => coordinator.Apply(plan, plan.ConfirmationHash));
            Assert(error is InvalidDataException { Message: "XmlRecoveryCopyRevision" } && writes == 1, error.ToString());
        }
        catalog.CopyStage = null;
        Cold(env);
        Untouched(env, env.Files(env.Target), Revisions(env), "live change");
        var changed = Snapshot(env.Target);
        Assert(changed.Marker == new CatalogMarker(2, null) && catalog.ReadRevision() != original, "Only the concurrent write may change the catalog.");

        // Cold catalog: the copy holds a shared handle, so a writer cannot change the file the copy reads.
        plan = Confirmable(env, backup, planner);
        original = catalog.ReadRevision();
        Cold(env);
        string[] files = env.Files(env.Target);
        string copy = Path.Combine(CopyFolder(env), "original-000.bin");
        Exception? blocked = null;
        catalog.CopyStage = (stage, _) =>
        {
            if (stage != CatalogCopyStage.Claimed) return;
            try { new FeedCatalog(env.Target).SaveGroup(new(FeedGroupId, "Zakázaná změna")); }
            catch (Exception error) { blocked = error; }
        };
        var outcome = Thrown(() => { catalog.CreateRecoveryCopy(copy); catalog.VerifyRecoveryCopy(copy, original); throw new OperationCanceledException("copied"); });
        catalog.CopyStage = null;
        SqliteConnection.ClearAllPools();
        Assert(blocked is not null, "A writer changed a cold catalog during its copy.");
        // Either the copy is the untouched original, or the writer's sidecar made the copy refuse itself; never a mixed state.
        Assert(outcome is OperationCanceledException || outcome is IOException { Message: "CatalogBusy" } && !File.Exists(copy), outcome.ToString());
        Assert(catalog.ReadRevision() == original && Snapshot(env.Target).Marker == changed.Marker, "The cold catalog changed.");
        foreach (string sidecar in new[] { "-wal", "-shm" }) File.Delete(CatalogFile(env.Target) + sidecar);
        Assert(env.Files(env.Target).SequenceEqual(files), "The cold catalog file changed.");

        // Workspace: the copy holds the bytes read before the change; the original check of the coordinator sees the change.
        var workspace = WorkspaceTarget(env);
        var before = workspace.ReadRevision();
        string workspaceCopy = Path.Combine(CopyFolder(env), "original-001.bin");
        byte[] bytes = File.ReadAllBytes(WorkspaceFile(env.Target));
        workspace.CopyStage = (stage, _) =>
        {
            if (stage == CatalogCopyStage.Claimed) SaveWorkspace(env.Target, 2, FeedId, FieldId, "souběžný název");
        };
        workspace.CreateRecoveryCopy(workspaceCopy);
        workspace.CopyStage = null;
        workspace.VerifyRecoveryCopy(workspaceCopy, before);
        Assert(File.ReadAllBytes(workspaceCopy).AsSpan().SequenceEqual(bytes) && workspace.ReadRevision() != before,
            "The workspace copy is not the original or the change was lost.");
    }

    private static void Capacity()
    {
        using var env = new Env();
        var (backup, _) = Local(env);
        var planner = env.Restore;
        var gate = new RestoreGate(env.Gate);
        var coordinator = new RestoreCoordinator(gate, planner);
        coordinator.Checkpoint = (point, _) =>
        {
            if (point == RestorePoint.BeforePrepared) throw new NotSupportedException(Pending);
        };
        var plan = Confirmable(env, backup, planner);
        string[] files = env.Files(env.Target);
        var revisions = Revisions(env);

        // The demands of the real targets: copies in the recovery root, WAL, temporary files and publication on the data volume.
        long recovery = 2L << 20, data = 0;
        foreach (var step in plan.Steps)
        {
            recovery += step.Target.Preflight(step.Preview.Candidate);
            data += ((IRestoreCapacity)step.Target).DataDemands(step.Preview.Candidate).Sum(demand => demand.Bytes);
        }
        long database = new FileInfo(CatalogFile(env.Target)).Length, workspace = new FileInfo(WorkspaceFile(env.Target)).Length;
        Assert(plan.Steps[0].Target.Preflight(plan.Steps[0].Preview.Candidate) == CatalogCopy.Required(database) &&
            plan.Steps[1].Target.Preflight(plan.Steps[1].Preview.Candidate) == workspace, "The recovery demand is not the copy size.");
        Assert(data > XmlRestoreTarget.CatalogDataReserve + XmlRestoreTarget.WorkspaceDataReserve + plan.Steps.Sum(step => (long)step.Preview.Candidate.Length));
        Assert(env.Files(env.Target).SequenceEqual(files), "The preflight changed the data.");

        string gateRoot = Path.GetFullPath(env.Gate);
        void Run(string context, long recoveryFree, long dataFree, bool shared, string expected)
        {
            coordinator.Volumes = path => Path.GetFullPath(path).StartsWith(gateRoot, StringComparison.OrdinalIgnoreCase)
                ? new(shared ? "S" : "R", recoveryFree) : new(shared ? "S" : "D", dataFree);
            var error = Thrown(() => coordinator.Apply(plan, plan.ConfirmationHash));
            Assert(error.Message == expected, context + ": " + error);
            Untouched(env, files, revisions, context);
        }
        const string RecoveryShort = "Nedostatek místa pro bezpečnostní bod návratu.", DataShort = "Nedostatek místa na datovém svazku pro obnovu.";
        Run("recovery volume short", recovery - 1, long.MaxValue, false, RecoveryShort);
        Run("data volume short", long.MaxValue, data - 1, false, DataShort);
        Run("separate volumes exact", recovery, data, false, Pending);
        // One volume carries the copies and the data: their sum must fit.
        Run("shared volume short", recovery + data - 1, recovery + data - 1, true, RecoveryShort);
        Run("shared volume exact", recovery + data, recovery + data, true, Pending);
        // The copy checks the space it really needs once more, against the volume it writes to.
        coordinator.Volumes = path => new("S", long.MaxValue);
        CatalogTarget(env).CopyFreeSpace = _ => CatalogCopy.Required(database) - 1;
        var copyError = Thrown(() => coordinator.Apply(plan, plan.ConfirmationHash));
        Assert(copyError is IOException { Message: "CatalogCopyCapacity" }, copyError.ToString());
        Untouched(env, files, revisions, "copy capacity");
        CatalogTarget(env).CopyFreeSpace = null;

        // Real volumes: a missing path counts on the volume of its nearest existing folder.
        coordinator.Volumes = RestoreVolumes.Of;
        var real = RestoreVolumes.Of(env.Root);
        Assert(real.Free > 0 && real.Key.Length > 0 && RestoreVolumes.Of(Path.Combine(env.Root, "chybí", "x", "feed.db")) .Key == real.Key);
        Assert(Thrown(() => coordinator.Apply(plan, plan.ConfirmationHash)).Message == Pending);
        Untouched(env, files, revisions, "real volumes");
    }

    private static void WriteFailure()
    {
        using var env = new Env();
        var (backup, _) = Local(env);
        var planner = env.Restore;
        var coordinator = new RestoreCoordinator(new RestoreGate(env.Gate), planner);
        var plan = Confirmable(env, backup, planner);
        string[] files = env.Files(env.Target);
        var revisions = Revisions(env);
        var catalog = CatalogTarget(env);

        // Claimed: before SQLite writes; Copied: written but not yet switched to rollback mode and flushed; Written: flushed.
        foreach (var failing in new[] { CatalogCopyStage.Claimed, CatalogCopyStage.Copied, CatalogCopyStage.Written })
        {
            string? path = null;
            catalog.CopyStage = (stage, file) =>
            {
                if (stage != failing) return;
                path = file;
                throw new IOException("Simulované selhání zápisu " + stage);
            };
            var error = Thrown(() => coordinator.Apply(plan, plan.ConfirmationHash));
            Assert(error is IOException && error.Message == "Simulované selhání zápisu " + failing && path is not null && !File.Exists(path) &&
                !Directory.Exists(Path.GetDirectoryName(path)), failing + ": " + error);
            Untouched(env, files, revisions, failing.ToString());

            // Directly: the failed copy removes its own file and sidecar.
            string direct = Path.Combine(CopyFolder(env), "original-000.bin");
            Assert(Thrown(() => catalog.CreateRecoveryCopy(direct)) is IOException &&
                !new[] { "", "-journal", "-wal", "-shm" }.Any(suffix => File.Exists(direct + suffix)), failing + " left a copy.");
        }
        catalog.CopyStage = null;

        // A real write failure: the folder of the copy does not exist and nothing is created.
        string missing = Path.Combine(env.Root, "neexistuje", "original-000.bin");
        Assert(Thrown(() => catalog.CreateRecoveryCopy(missing)) is DirectoryNotFoundException && !Directory.Exists(Path.GetDirectoryName(missing)));
        Assert(Thrown(() => WorkspaceTarget(env).CreateRecoveryCopy(missing)) is DirectoryNotFoundException && !Directory.Exists(Path.GetDirectoryName(missing)));
        Untouched(env, files, revisions, "missing folder");
    }

    private static void WorkspaceCopy()
    {
        using var env = new Env();
        var (backup, _) = Local(env);
        var workspace = WorkspaceTarget(env);
        var planner = env.Restore;
        var plan = Confirmable(env, backup, planner);
        var candidate = plan.Steps[1].Preview.Candidate;
        string file = WorkspaceFile(env.Target);
        byte[] bytes = File.ReadAllBytes(file);

        // Existing: the exact bytes, verified by revision; one changed byte is refused.
        var original = workspace.ReadRevision();
        Assert(original.Exists && workspace.Preflight(candidate) == bytes.Length);
        string folder = CopyFolder(env);
        string copy = Path.Combine(folder, "original-001.bin");
        workspace.CreateRecoveryCopy(copy);
        workspace.VerifyRecoveryCopy(copy, original);
        Assert(File.ReadAllBytes(copy).AsSpan().SequenceEqual(bytes) && File.ReadAllBytes(file).AsSpan().SequenceEqual(bytes));
        string altered = Path.Combine(folder, "altered.bin");
        byte[] changed = (byte[])bytes.Clone();
        int index = Array.IndexOf(changed, (byte)'z');
        Assert(index > 0);
        changed[index] = (byte)'y';
        File.WriteAllBytes(altered, changed);
        Assert(Failure(() => workspace.VerifyRecoveryCopy(altered, original)) == "XmlRecoveryCopyRevision");
        Assert(Failure(() => workspace.VerifyRecoveryCopy(copy, catalogRevision())) == "XmlRecoveryCopyRevision");
        RestoreRevision catalogRevision() => CatalogTarget(env).ReadRevision();

        // Missing: no copy, nothing created; the preflight probes only existing folders.
        File.Delete(file);
        Assert(!workspace.ReadRevision().Exists && workspace.Preflight(candidate) == 0 && !File.Exists(file));
        string none = Path.Combine(folder, "missing.bin");
        Assert(Thrown(() => workspace.CreateRecoveryCopy(none)) is IOException { Message: "XmlRestoreWorkspaceMissing" } && !File.Exists(none) && !File.Exists(file));
        Assert(Failure(() => workspace.VerifyRecoveryCopy(copy, RestoreRevision.Missing)) == "XmlRecoveryCopyWithoutOriginal");

        // Missing stores: the coordinator copies nothing and creates neither the module nor its catalog.
        using var empty = new Env();
        Seed(empty.Source);
        var fresh = empty.Export();
        var emptyPlanner = empty.Restore;
        var emptyPlan = empty.Preview(fresh, RestoreMode.Merge, planner: emptyPlanner);
        Assert(emptyPlan.CanApply && emptyPlan.Steps.All(step => !step.Preview.Original.Exists));
        Assert(emptyPlan.Steps.Select(step => step.Target.Preflight(step.Preview.Candidate)).SequenceEqual([0L, 0L]));
        Assert(((IRestoreCapacity)emptyPlan.Steps[0].Target).DataDemands(emptyPlan.Steps[0].Preview.Candidate).Single().Bytes >=
            XmlRestoreTarget.NewCatalogBytes + XmlRestoreTarget.CatalogDataReserve);
        var emptyCoordinator = new RestoreCoordinator(new RestoreGate(empty.Gate), emptyPlanner)
        {
            Checkpoint = (point, _) =>
            {
                if (point == RestorePoint.BeforePrepared) throw new NotSupportedException(Pending);
            }
        };
        Assert(Thrown(() => emptyCoordinator.Apply(emptyPlan, emptyPlan.ConfirmationHash)).Message == Pending);
        // A planned first publication acquires the module's locks before the global gate.
        Assert(empty.Files(empty.Target).Length == 0 && Entries(empty).All(name => !name.StartsWith("staging-", StringComparison.Ordinal)),
            "A missing store was created.");
    }

    private static void Preconditions()
    {
        using var env = new Env();
        var seeded = Seed(env.Source);
        var backup = env.Export();
        env.Install();
        var planner = env.Restore;
        var coordinator = new RestoreCoordinator(new RestoreGate(env.Gate), planner);
        var catalog = CatalogTarget(env);

        // v14: the application binds its result to the marker, so the preflight refuses before any copy.
        var plan = Confirmable(env, backup, planner);
        string[] files = env.Files(env.Target);
        var revisions = Revisions(env);
        Assert(Failure(() => catalog.Preflight(plan.Steps[0].Preview.Candidate)) == "XmlRestoreCatalogMarkerRequired");
        Assert(Thrown(() => coordinator.Apply(plan, plan.ConfirmationHash)).Message == "XmlRestoreCatalogMarkerRequired");
        Untouched(env, files, revisions, "v14");
        Assert(!Directory.Exists(env.Gate) || Entries(env).All(name => !name.StartsWith("staging-", StringComparison.Ordinal)));

        // The candidate of the other target or a foreign document is refused.
        Upgrade(env);
        plan = Confirmable(env, backup, planner);
        Assert(Failure(() => catalog.Preflight(plan.Steps[1].Preview.Candidate)) == XmlRestorePlanDocument.Format &&
            Failure(() => WorkspaceTarget(env).Preflight(plan.Steps[0].Preview.Candidate)) == XmlRestorePlanDocument.Format &&
            Failure(() => catalog.Preflight("{}"u8.ToArray())) == XmlRestorePlanDocument.Format);

        // The last marker value: no further write and no restore may take it; a refused write rolls back.
        using (var sql = Open(env.Target)) Sql(sql, "UPDATE CatalogMarker SET sequence=$p0 WHERE id=1", long.MaxValue);
        SqliteConnection.ClearAllPools();
        plan = Confirmable(env, backup, planner);
        Assert(Failure(() => catalog.Preflight(plan.Steps[0].Preview.Candidate)) == "CatalogMarkerExhausted");
        Assert(Failure(() => XmlRestoreRevisions.ExpectedCatalog(Snapshot(env.Target), Snapshot(env.Target), Guid.NewGuid())) == "CatalogMarkerExhausted");
        Cold(env);
        files = env.Files(env.Target);
        revisions = Revisions(env);
        Assert(Thrown(() => coordinator.Apply(plan, plan.ConfirmationHash)).Message == "CatalogMarkerExhausted");
        Untouched(env, files, revisions, "exhausted marker");
        var write = Thrown(() => new FeedCatalog(env.Target).SaveGroup(new(FeedGroupId, "Přetečení")));
        SqliteConnection.ClearAllPools();
        Assert(write.Message == "CatalogMarkerExhausted" || write.InnerException?.Message == "CatalogMarkerExhausted", write.ToString());
        Assert(Snapshot(env.Target).Marker == new CatalogMarker(long.MaxValue, null) && catalog.ReadRevision() == revisions[0],
            "A refused write changed the catalog.");
        Assert(seeded.Feed.Id == FeedId);
    }

    private static void Interruption()
    {
        // Claimed: the copy file exists but holds nothing yet. Copied: SQLite has written it, but it is neither flushed nor in any
        // journal. Both leave a staging folder that only review may remove; recovery never reads it.
        foreach (var stage in new[] { CatalogCopyStage.Claimed, CatalogCopyStage.Copied })
        {
            using var env = new Env();
            var (backup, _) = Local(env);
            File.WriteAllBytes(Path.Combine(env.Root, "backup.json"), backup);
            Cold(env);
            string[] files = env.Files(env.Target);
            var revisions = Revisions(env);
            Kill(env.Root, stage);
            SqliteConnection.ClearAllPools();

            var gate = new RestoreGate(env.Gate);
            var artifacts = RecoveryArtifacts.Inspect(gate);
            var staging = artifacts.Single(artifact => artifact.Name.StartsWith("staging-", StringComparison.Ordinal));
            Assert(staging.Kind == RecoveryArtifactKind.Staging && RecoveryArtifacts.Cleanup(staging.Kind) == RecoveryCleanup.Review &&
                !artifacts.Any(artifact => artifact.Name is "pending" or "active"), stage + ": " + string.Join(", ", artifacts));
            string copy = Path.Combine(env.Gate, staging.Name, "original-000.bin");
            Assert(File.Exists(copy) && Directory.GetFiles(Path.Combine(env.Gate, staging.Name)).All(file => !file.EndsWith(".json", StringComparison.Ordinal)),
                stage + ": the staging holds a journal.");
            if (stage == CatalogCopyStage.Claimed)
                Assert(new FileInfo(copy).Length == 0 && Failure(() => CatalogTarget(env).VerifyRecoveryCopy(copy, revisions[0])) == "CatalogCopyInvalid",
                    "The claimed copy verified.");
            Assert(env.Files(env.Target).SequenceEqual(files) && Revisions(env).SequenceEqual(revisions), stage + ": the interrupted copy changed the data.");

            // Recovery has nothing to undo, and a new preparation works beside the staging, which remains.
            var planner = env.Restore;
            var coordinator = new RestoreCoordinator(gate, planner);
            Assert(coordinator.Recover().Outcome == RestoreOutcome.Clean);
            coordinator.Checkpoint = (point, _) =>
            {
                if (point == RestorePoint.BeforePrepared) throw new NotSupportedException(Pending);
            };
            var plan = Confirmable(env, backup, planner);
            Assert(Thrown(() => coordinator.Apply(plan, plan.ConfirmationHash)).Message == Pending);
            Cold(env);
            Assert(Directory.Exists(Path.Combine(env.Gate, staging.Name)) &&
                Entries(env).Count(name => name.StartsWith("staging-", StringComparison.Ordinal)) == 1 && !Entries(env).Contains("pending") &&
                env.Files(env.Target).SequenceEqual(files) && Revisions(env).SequenceEqual(revisions), stage + ": the next preparation changed the data.");
        }
    }

    private static void Kill(string root, CatalogCopyStage stage)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        if (string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath), "dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(typeof(XmlRestorePlanTests).Assembly.Location);
        start.ArgumentList.Add("--xml-recovery-copy-kill");
        start.ArgumentList.Add(root);
        start.ArgumentList.Add(stage.ToString());
        using var child = Process.Start(start)!;
        try
        {
            var errors = child.StandardError.ReadToEndAsync();
            var line = child.StandardOutput.ReadLineAsync();
            Assert(line.Wait(120_000) && line.Result == "kill-here", "The child did not reach the copy: " + line.Result +
                (child.HasExited ? errors.Result : ""));
            child.Kill();
            // The process handle is signalled after Windows released the child's file handles.
            Assert(child.WaitForExit(10_000) && child.ExitCode != 0);
        }
        finally
        {
            if (!child.HasExited) { child.Kill(); child.WaitForExit(10_000); }
        }
    }

    /// <summary>Child of <see cref="Interruption"/>: prepares the restore of the parent's store and stops inside the copy.</summary>
    internal static int RecoveryCopyChild(string root, string stage)
    {
        var env = new Env(root);
        var backup = File.ReadAllBytes(Path.Combine(root, "backup.json"));
        var planner = env.Restore;
        var plan = Confirmable(env, backup, planner);
        var stop = Enum.Parse<CatalogCopyStage>(stage);
        CatalogTarget(env).CopyStage = (current, _) =>
        {
            if (current != stop) return;
            Console.WriteLine("kill-here");
            Console.Out.Flush();
            Console.ReadLine();
            throw new InvalidOperationException("The parent must terminate the child inside the copy.");
        };
        new RestoreCoordinator(new RestoreGate(env.Gate), planner).Apply(plan, plan.ConfirmationHash);
        return 3;
    }
}
