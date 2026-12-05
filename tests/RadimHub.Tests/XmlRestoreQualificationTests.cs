using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Data.Sqlite;
using Microsoft.Win32.SafeHandles;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static XmlRestoreFixture;
using FeedCatalog = RadimHub.XmlFeeds.FeedCatalog;

/// <summary>
/// SPB-07D.4.7: performance and capacity qualification of the XML restore data layer over a large synthetic catalog. The
/// catalog follows the reference sizes of earlier phases: the author configuration of D2 (about 520 revisions, about 6 MB of
/// definitions) and the index volume of the phase D catalog (one generation with about a million records and two million
/// values). History tables hold the given number of acquisitions per feed. Every measured step prints one MEASURE line with
/// time, process memory, the SQLite heap high-water mark, the peak of SQLite temporary files and the growth of the catalog folder.
/// </summary>
internal static partial class XmlRestorePlanTests
{
    private sealed class Qualification
    {
        internal required string Run { get; init; }
        internal required string Temp { get; init; }
        internal required string Template { get; init; }
        internal required byte[] Backup { get; init; }
        internal required List<RestoreResolution> Decisions { get; init; }
        internal required int Records { get; init; }
        internal bool Keep { get; init; }
    }

    private static Qualification? _qualification;

    internal static void RegisterQualification(Action<string, Action> run, string[] args)
    {
        int records = Option(args, "--records", 1_000_000);
        int acquisitions = Math.Max(Option(args, "--acquisitions", 5_000), 600);
        int feeds = Option(args, "--feeds", 40);
        int blob = Option(args, "--detail-bytes", 1_000);
        bool keep = args.Contains("--keep");
        int reuse = Array.IndexOf(args, "--reuse");
        int probe = Array.IndexOf(args, "--migration-probe");
        int real = Array.IndexOf(args, "--migration-real");
        if (args.Contains("--migration-n2"))
        {
            run("SPB-07D.5.3 N2 migration of a large catalog with the narrowed final check",
                () => MigrationNarrowed(records, acquisitions, feeds, blob));
            return;
        }
        if (real >= 0)
        {
            run("SPB-07D.4.7 real migration of a settled v14 catalog with a purged file cache",
                () => MigrationReal(Path.GetFullPath(args[real + 1])));
            return;
        }
        if (probe >= 0)
        {
            run("SPB-07D.4.7 migration probe: checks around the protective copy in one write transaction",
                () => MigrationProbe(Path.GetFullPath(args[probe + 1])));
            return;
        }
        run("SPB-07D.4.7 snapshot integrity scope: read tables checked, generation index left to the open", QualifySnapshotScope);
        run("SPB-07D.4.7 large catalog fixture and v14 to v15 migration with its protective copy",
            () => _qualification = reuse >= 0 ? ReuseQualification(Path.GetFullPath(args[reuse + 1]))
                : BuildQualification(records, acquisitions, feeds, blob, keep));
        run("SPB-07D.4.7 verification open, SQLite checks and the restore revision read of a large catalog", QualifyReads);
        run("SPB-07D.4.7 preview and committed merge of a large catalog against the capacity estimate", QualifyCommitted);
        run("SPB-07D.4.7 rolled back merge and exact SQL verification of a large catalog", QualifyRolledBack);
        run("SPB-07D.4.7 qualification cleanup", () =>
        {
            var current = _qualification ?? throw new InvalidOperationException("No qualification run.");
            SqliteConnection.ClearAllPools();
            if (!current.Keep) Directory.Delete(current.Run, recursive: true);
        });
    }

    private static int Option(string[] args, string name, int fallback)
    {
        int index = Array.IndexOf(args, name);
        return index >= 0 ? int.Parse(args[index + 1], CultureInfo.InvariantCulture) : fallback;
    }

    private static Qualification BuildQualification(int records, int acquisitions, int feeds, int blob, bool keep)
    {
        string runRoot = Path.GetFullPath(Path.Combine("artifacts/spb-07d47/qualification", Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(runRoot);
        // SQLite places temporary files in TMP. A private folder makes their peak measurable.
        string temp = Directory.CreateDirectory(Path.Combine(runRoot, "sqlite-temp")).FullName;
        Environment.SetEnvironmentVariable("TMP", temp);
        Environment.SetEnvironmentVariable("TEMP", temp);
        ReportEnvironment();

        var env = new Env(Directory.CreateDirectory(Path.Combine(runRoot, "build")).FullName);
        var watch = Stopwatch.StartNew();
        Seed(env.Source);
        var catalog = new FeedCatalog(env.Source);
        var plan = QualificationPlan();
        var owned = new List<(Guid Feed, Guid[] Revisions)>();
        for (int n = 1; n <= feeds; n++) owned.Add(AddQualificationFeed(catalog, n, plan));
        SqliteConnection.ClearAllPools();
        env.Install();

        // The incoming backup: renamed feeds, new feeds with their revisions, changed policies and a new group.
        for (int n = 1; n <= Math.Min(8, feeds); n++)
        {
            var state = catalog.Load(owned[n - 1].Feed);
            catalog.SaveFeed(state.Definition with { Name = state.Definition.Name + " (nový název)" });
        }
        for (int n = 1; n <= Math.Min(4, feeds); n++)
            catalog.SaveUpdatePolicy(owned[n - 1].Feed, new(new(IndexMode.Structural, Trigram: true)));
        for (int n = feeds + 1; n <= feeds + 4; n++) AddQualificationFeed(catalog, n, plan);
        catalog.SaveGroup(new(Id(29_999), "Nová skupina"));
        SqliteConnection.ClearAllPools();
        byte[] backup = env.Export();
        Console.WriteLine(FormattableString.Invariant($"FIXTURE configuration feeds={feeds + 1} revisions={feeds * 13 + 1} ms={watch.ElapsedMilliseconds}"));

        watch.Restart();
        FillQualificationCatalog(CatalogFile(env.Target), owned, records, acquisitions, blob);
        SqliteConnection.ClearAllPools();
        Console.WriteLine(FormattableString.Invariant(
            $"FIXTURE large v14 dbBytes={new FileInfo(CatalogFile(env.Target)).Length} ms={watch.ElapsedMilliseconds}"));
        ReportTables(CatalogFile(env.Target));

        // The migration runs on module open under the writer gate after a verified protective copy (SPB-07D.4.2).
        string copy = Measure("migration v14->v15 (copy, verification, marker)", CatalogFile(env.Target), () => QualificationUpgrade(env));
        long database = new FileInfo(CatalogFile(env.Target)).Length;
        long copyBytes = new FileInfo(copy).Length;
        Console.WriteLine(FormattableString.Invariant(
            $"CAPACITY migration copyBytes={copyBytes} required={CatalogCopy.Required(database)} dbBytes={database} copy<=required={copyBytes <= CatalogCopy.Required(database)}"));
        Assert(copyBytes <= CatalogCopy.Required(database), "The migration copy exceeded its capacity estimate.");
        File.Delete(copy);
        File.Delete(copy + ".manifest.json");

        string template = Path.Combine(runRoot, "template");
        CopyDirectory(env.Target, template);
        File.WriteAllBytes(Path.Combine(runRoot, "backup.bin"), backup);
        Directory.Delete(Path.Combine(runRoot, "build"), recursive: true);
        return new()
        {
            Run = runRoot, Temp = temp, Template = template, Backup = backup, Records = records, Keep = keep,
            Decisions = []
        };
    }

    /// <summary>
    /// Diagnostics of the migration on a prepared v14 catalog in WAL mode: the checks of the source before and after the
    /// protective copy inside one write transaction of the catalog's own session, as the migration runs them. Rolls back.
    /// </summary>
    private static void MigrationProbe(string directory)
    {
        string database = Path.Combine(directory, "feed.db"), copies = Path.Combine(directory, "copies");
        var clock = Stopwatch.StartNew();
        T Lap<T>(string name, Func<T> action)
        {
            var watch = Stopwatch.StartNew();
            var result = action();
            Console.WriteLine(FormattableString.Invariant($"PROBE {name} ms={watch.ElapsedMilliseconds} at={clock.ElapsedMilliseconds}"));
            return result;
        }
        using var s = new Session(new SqliteConnectionStringBuilder
        { DataSource = database, ForeignKeys = true, Pooling = false }.ToString());
        s.Begin();
        Lap("quick_check", () => s.One("PRAGMA quick_check"));
        Lap("foreign_key_check", () => s.One("PRAGMA foreign_key_check"));
        var copy = Lap("CatalogCopy.Create (content, backup, inspection)",
            () => CatalogCopy.Create(s, database, copies, CatalogCopy.AvailableBytes));
        Lap("quick_check after the copy", () => s.One("PRAGMA quick_check"));
        Lap("foreign_key_check after the copy", () => s.One("PRAGMA foreign_key_check"));
        s.Exec("CREATE TABLE MigrationProbe(id INTEGER PRIMARY KEY CHECK(id=1),sequence INTEGER NOT NULL)");
        Lap("quick_check after a new table", () => s.One("PRAGMA quick_check"));
        Lap("foreign_key_check after a new table", () => s.One("PRAGMA foreign_key_check"));
        s.Abort();
        CatalogCopy.Discard(copy.Path);
    }

    /// <summary>
    /// The production migration (module open with <see cref="CatalogUpgrade"/>) of a v14 catalog at
    /// <c>root/library/feed.db</c> that has been on disk for a while, with its cached pages purged first.
    /// </summary>
    private static void MigrationReal(string root)
    {
        string database = Path.Combine(root, "library", "feed.db");
        var gate = new RestoreGate(Path.Combine(root, "gate"));
        PurgeFileCache(database);
        var clock = Stopwatch.StartNew();
        var steps = new List<string>();
        void Lap(string step) => steps.Add(FormattableString.Invariant($"{step}@{clock.ElapsedMilliseconds}"));
        // No sampler: only the steps of the migration are timed.
        var catalog = new FeedCatalog(root, new CatalogUpgrade(() => { Lap("gate"); return gate.EnterWriter(); }, Path.Combine(root, "recovery"))
        {
            CopyWritten = _ => Lap("copyWritten"),
            Step = step => Lap(step.ToString())
        });
        Lap("opened");
        Console.WriteLine(FormattableString.Invariant($"MEASURE real migration v14->v15 with a purged file cache ms={clock.ElapsedMilliseconds}"));
        Console.WriteLine("MIGRATION " + string.Join(" ", steps));
        SqliteConnection.ClearAllPools();
        string copy = catalog.ProtectiveCopy ?? throw new InvalidOperationException("The migration kept no protective copy.");
        Console.WriteLine(FormattableString.Invariant(
            $"CAPACITY migration copyBytes={new FileInfo(copy).Length} required={CatalogCopy.Required(new FileInfo(database).Length)}"));
    }

    /// <summary>
    /// SPB-07D.5.3 N2: the production migration of a freshly filled large v14 catalog with the time of each step, then for
    /// reference the full quick_check and foreign_key_check the final step ran before N2, on the migrated catalog.
    /// </summary>
    private static void MigrationNarrowed(int records, int acquisitions, int feeds, int blob)
    {
        string runRoot = Path.GetFullPath(Path.Combine("artifacts/spb-07d5/qualification", Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(runRoot);
        string temp = Directory.CreateDirectory(Path.Combine(runRoot, "sqlite-temp")).FullName;
        Environment.SetEnvironmentVariable("TMP", temp);
        Environment.SetEnvironmentVariable("TEMP", temp);
        ReportEnvironment();
        try
        {
            var env = new Env(Directory.CreateDirectory(Path.Combine(runRoot, "build")).FullName);
            Seed(env.Source);
            var catalog = new FeedCatalog(env.Source);
            var plan = QualificationPlan();
            var owned = new List<(Guid Feed, Guid[] Revisions)>();
            for (int n = 1; n <= feeds; n++) owned.Add(AddQualificationFeed(catalog, n, plan));
            SqliteConnection.ClearAllPools();
            env.Install();
            var watch = Stopwatch.StartNew();
            FillQualificationCatalog(CatalogFile(env.Target), owned, records, acquisitions, blob);
            SqliteConnection.ClearAllPools();
            Console.WriteLine(FormattableString.Invariant(
                $"FIXTURE large v14 dbBytes={new FileInfo(CatalogFile(env.Target)).Length} ms={watch.ElapsedMilliseconds}"));
            var gate = new RestoreGate(env.Gate);
            var clock = Stopwatch.StartNew();
            var steps = new List<string>();
            void Lap(string step) => steps.Add(FormattableString.Invariant($"{step}@{clock.ElapsedMilliseconds}"));
            var migrated = new FeedCatalog(env.Target, new CatalogUpgrade(() => { Lap("gate"); return gate.EnterWriter(); },
                Path.Combine(env.Root, "catalog-recovery"))
            {
                CopyWritten = _ => Lap("copyWritten"),
                Step = step => Lap(step.ToString())
            }, phase: step => Lap("phase:" + step));
            Lap("opened");
            Console.WriteLine(FormattableString.Invariant($"MEASURE migration v14->v15 with the narrowed final check ms={clock.ElapsedMilliseconds}"));
            Console.WriteLine("MIGRATION " + string.Join(" ", steps));
            Assert(migrated.ProtectiveCopy is not null, "The migration kept no protective copy.");
            SqliteConnection.ClearAllPools();
            using var s = new Session(new SqliteConnectionStringBuilder
                { DataSource = CatalogFile(env.Target), ForeignKeys = true, Pooling = false }.ToString());
            s.Begin(write: false);
            Assert(Equals(s.One("PRAGMA user_version"), 15L), "The migration did not reach v15.");
            var reference = Stopwatch.StartNew();
            Assert(Equals(s.One("PRAGMA quick_check"), "ok"), "quick_check");
            long quick = reference.ElapsedMilliseconds;
            Assert(s.One("PRAGMA foreign_key_check") is null, "foreign_key_check");
            Console.WriteLine(FormattableString.Invariant(
                $"REFERENCE full final check removed by N2 quick_check ms={quick} foreign_key_check ms={reference.ElapsedMilliseconds - quick}"));
            var narrowed = Stopwatch.StartNew();
            FeedCatalog.VerifyMigration(s);
            Console.WriteLine(FormattableString.Invariant($"REFERENCE narrowed final check alone ms={narrowed.ElapsedMilliseconds}"));
            s.Abort();
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(runRoot, recursive: true);
        }
    }

    /// <summary>A kept run (<c>--keep</c>) with its migrated template and incoming backup; its scenarios are measured again.</summary>
    private static Qualification ReuseQualification(string runRoot)
    {
        string temp = Path.Combine(runRoot, "sqlite-temp");
        Environment.SetEnvironmentVariable("TMP", temp);
        Environment.SetEnvironmentVariable("TEMP", temp);
        ReportEnvironment();
        foreach (string scenario in new[] { "reads", "committed", "rolledback" })
            if (Directory.Exists(Path.Combine(runRoot, scenario))) Directory.Delete(Path.Combine(runRoot, scenario), recursive: true);
        string template = Path.Combine(runRoot, "template");
        Console.WriteLine(FormattableString.Invariant(
            $"FIXTURE reused {runRoot} dbBytes={new FileInfo(CatalogFile(template)).Length}"));
        return new()
        {
            Run = runRoot, Temp = temp, Template = template, Backup = File.ReadAllBytes(Path.Combine(runRoot, "backup.bin")),
            Records = 0, Keep = true, Decisions = []
        };
    }

    /// <summary>The migration of <see cref="Upgrade"/> with the time of each of its steps under the writer gate.</summary>
    private static string QualificationUpgrade(Env env)
    {
        var gate = new RestoreGate(env.Gate);
        var clock = Stopwatch.StartNew();
        var steps = new List<string>();
        void Lap(string step) => steps.Add(FormattableString.Invariant($"{step}@{clock.ElapsedMilliseconds}"));
        var catalog = new FeedCatalog(env.Target, new CatalogUpgrade(() => { Lap("gate"); return gate.EnterWriter(); },
            Path.Combine(env.Root, "catalog-recovery"))
        {
            CopyWritten = _ => Lap("copyWritten"),
            Step = step => Lap(step.ToString())
        });
        Lap("opened");
        Console.WriteLine("MIGRATION " + string.Join(" ", steps));
        SqliteConnection.ClearAllPools();
        return catalog.ProtectiveCopy ?? throw new InvalidOperationException("The migration kept no protective copy.");
    }

    private static MappingPlan QualificationPlan()
    {
        var transforms = Enumerable.Range(1, 4).Select(i => new Transform(TransformKind.Prefix, new string((char)('a' + i), 120))).ToArray();
        return new(RecordPath, new(), [.. Enumerable.Range(1, 12).Select(i =>
            new MappingField(Id(40_000 + i), "Popis " + i, "description" + i, Transforms: transforms))]);
    }

    private static (Guid Feed, Guid[] Revisions) AddQualificationFeed(FeedCatalog catalog, int n, MappingPlan template)
    {
        var feed = new RadimHub.XmlFeeds.Feed(Id(20_000 + n), $"Dodavatel {n:000}",
        [
            new(Id(21_000 + n), SourceKind.File, $@"C:\Synthetic\q{n:000}\feed.xml"),
            new(Id(22_000 + n), SourceKind.Folder, $@"C:\Synthetic\q{n:000}\inbox", Pattern: "*.xml")
        ], [FeedGroupId]);
        catalog.SaveFeed(feed);
        // Local fields belong to one feed, so every feed has its own field identities.
        var plan = template with { Fields = [.. template.Fields.Select((field, i) => field with { FieldId = Id(100_000 + n * 100 + i) })] };
        var revision = catalog.CreateDraft(feed.Id, plan);
        var revisions = new List<Guid> { revision.RevisionId };
        for (int k = 2; k <= 13; k++)
        {
            revision = catalog.Edit(revision.RevisionId, plan);
            revisions.Add(revision.RevisionId);
        }
        catalog.SaveUpdatePolicy(feed.Id, new(new(IndexMode.Structural)));
        return (feed.Id, [.. revisions]);
    }

    /// <summary>
    /// Bulk history and index rows in one transaction, shaped like the catalog's own writers: acquisitions with structure
    /// observations, three observed revisions and an update attempt each, structures, comparisons by revision and monitor
    /// events per feed, three generations per feed and the index of the first feed's active generation.
    /// </summary>
    private static void FillQualificationCatalog(string database, List<(Guid Feed, Guid[] Revisions)> feeds, int records,
        int acquisitions, int blob)
    {
        using var sql = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = database, Pooling = false }.ToString());
        sql.Open();
        Sql(sql, "PRAGMA journal_mode=DELETE");
        Sql(sql, "PRAGMA synchronous=OFF; PRAGMA cache_size=-1048576; PRAGMA temp_store=MEMORY");
        using (var transaction = sql.BeginTransaction())
        {
            void Run(string text, params object?[] values)
            {
                using var command = sql.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = text;
                command.CommandTimeout = 0;
                for (int i = 0; i < values.Length; i++) command.Parameters.AddWithValue($"$p{i}", values[i] ?? DBNull.Value);
                command.ExecuteNonQuery();
            }
            Run("CREATE TEMP TABLE qf(n INTEGER PRIMARY KEY,id TEXT NOT NULL)");
            Run("CREATE TEMP TABLE qr(n INTEGER NOT NULL,k INTEGER NOT NULL,rev TEXT NOT NULL,PRIMARY KEY(n,k))");
            for (int n = 1; n <= feeds.Count; n++)
            {
                Run("INSERT INTO qf VALUES($p0,$p1)", n, feeds[n - 1].Feed.ToString());
                for (int k = 1; k <= feeds[n - 1].Revisions.Length; k++)
                    Run("INSERT INTO qr VALUES($p0,$p1,$p2)", n, k, feeds[n - 1].Revisions[k - 1].ToString());
            }
            const string Acq = "printf('%08x-0001-4000-8000-%012x',f.n,{0})", Str = "printf('%08x-0002-4000-8000-%012x',f.n,{0})";
            Run($"""
                WITH RECURSIVE s(i) AS (SELECT 1 UNION ALL SELECT i+1 FROM s WHERE i<$p0)
                INSERT INTO FeedAcquisitions(id,feed,sequence,hash,acquired)
                SELECT {string.Format(CultureInfo.InvariantCulture, Acq, "s.i")},f.id,s.i,printf('%064x',f.n*10000000+s.i),
                    strftime('%Y-%m-%dT%H:%M:%SZ',1700000000+s.i*3600,'unixepoch') FROM qf f,s
                """, acquisitions);
            Run($"""
                WITH RECURSIVE s(j) AS (SELECT 1 UNION ALL SELECT j+1 FROM s WHERE j<50)
                INSERT INTO StructureHistory(id,feed,hash,algorithm,definition)
                SELECT {string.Format(CultureInfo.InvariantCulture, Str, "s.j")},f.id,printf('%064x',s.j),1,
                    json_object('structure',hex(randomblob(150))) FROM qf f,s
                """);
            Run($"""
                INSERT INTO StructureObservations(acquisition,algorithm,structure,observed)
                SELECT a.id,1,{string.Format(CultureInfo.InvariantCulture, Str, "(a.sequence%50)+1")},a.acquired
                FROM FeedAcquisitions a JOIN qf f ON f.id=a.feed
                """);
            Run("""
                INSERT INTO ObservationRevisions(acquisition,algorithm,revision)
                SELECT a.id,1,r.rev FROM FeedAcquisitions a JOIN qf f ON f.id=a.feed JOIN qr r ON r.n=f.n
                WHERE r.k IN ((a.sequence%13)+1,((a.sequence+4)%13)+1,((a.sequence+8)%13)+1)
                """);
            Run("""
                INSERT INTO UpdateAttempts(id,feed,started,ended,result,report)
                SELECT printf('%08x-0003-4000-8000-%012x',f.n,a.sequence),a.feed,a.acquired,a.acquired,'Completed',
                    '{"report":"'||hex(randomblob(140))||'"}' FROM FeedAcquisitions a JOIN qf f ON f.id=a.feed
                """);
            Run($"""
                WITH RECURSIVE s(j) AS (SELECT 0 UNION ALL SELECT j+1 FROM s WHERE j<499)
                INSERT INTO StructureComparisons(previous,current,revision,definition)
                SELECT {string.Format(CultureInfo.InvariantCulture, Str, "(s.j%50)+1")},{string.Format(CultureInfo.InvariantCulture, Str, "((s.j+1)%50)+1")},
                    r.rev,json_object('comparison',hex(randomblob(500)))
                FROM qf f JOIN s JOIN qr r ON r.n=f.n AND r.k=((s.j/50)%13)+1
                """);
            Run($"""
                WITH RECURSIVE s(j) AS (SELECT 2 UNION ALL SELECT j+1 FROM s WHERE j<501)
                INSERT INTO StructureMonitorEvents(id,feed,acquisition,predecessor,sequence,previous,current,algorithm,observed,reviewed,
                    kind,importance,impact,beforePath,afterPath,uncertain,cardinality)
                SELECT printf('%08x-0004-4000-8000-%012x',f.n,s.j),f.id,{string.Format(CultureInfo.InvariantCulture, Acq, "s.j")},
                    {string.Format(CultureInfo.InvariantCulture, Acq, "s.j-1")},s.j,{string.Format(CultureInfo.InvariantCulture, Str, "((s.j-1)%50)+1")},
                    {string.Format(CultureInfo.InvariantCulture, Str, "(s.j%50)+1")},1,1700000000+s.j,NULL,1,1,1,'/root/item/a','/root/item/b',0,NULL
                FROM qf f,s
                """);
            Run("""
                INSERT INTO Snapshots(hash,bytes)
                SELECT printf('%064x',900000000000+f.n*10+t.x),1000000 FROM qf f,(SELECT 1 x UNION ALL SELECT 2 UNION ALL SELECT 3) t
                """);
            Run($"""
                INSERT INTO FeedGenerations(g,id,feed,acquisition,hash,revision,mode,algorithm,budgets,definition,trigram,state,owner,
                    created,completed,activated,diagnostic,records,paths,vals,updateAttempt)
                SELECT f.n*10+t.x,printf('%08x-0005-4000-8000-%012x',f.n,t.x),f.id,{string.Format(CultureInfo.InvariantCulture, Acq, "$p0")},
                    printf('%064x',900000000000+f.n*10+t.x),(SELECT rev FROM qr WHERE qr.n=f.n AND qr.k=1),'Structural',2,json_object(),json_object(),0,
                    CASE t.x WHEN 1 THEN 'Active' ELSE 'Retired' END,NULL,'2026-11-01T08:00:00Z','2026-11-01T08:10:00Z',
                    CASE t.x WHEN 1 THEN '2026-11-01T08:10:00Z' END,NULL,0,0,0,NULL
                FROM qf f,(SELECT 1 x UNION ALL SELECT 2 UNION ALL SELECT 3) t
                """, acquisitions);
            Run("INSERT INTO GenerationOrigins(g,origin) SELECT g,g FROM FeedGenerations WHERE g>=10");
            Run("""
                UPDATE Feeds SET success='{}',snapshot=(SELECT printf('%064x',900000000000+qf.n*10+1) FROM qf WHERE qf.id=Feeds.id)
                WHERE id IN (SELECT id FROM qf)
                """);
            // The index of the first feed's active generation (g=11): eight paths, records with their detail bodies and two
            // indexed values per record.
            Run("""
                WITH RECURSIVE s(p) AS (SELECT 1 UNION ALL SELECT p+1 FROM s WHERE p<8)
                INSERT INTO StructurePaths(g,path,canonical,stats) SELECT 11,p,'/root/item/f'||p,NULL FROM s
                """);
            Run("""
                WITH RECURSIVE s(i) AS (SELECT 1 UNION ALL SELECT i+1 FROM s WHERE i<$p0)
                INSERT INTO IndexBodies(g,ordinal,path,occurrence,detail,limited,parameters) SELECT 11,i,1,i,randomblob($p1),0,NULL FROM s
                """, records, blob);
            Run("""
                INSERT INTO Records(g,ordinal,path,occurrence,bodyG,bodyOrdinal,detailOverride,contentHash,recordKey,priorOrdinal)
                SELECT g,ordinal,path,occurrence,g,ordinal,NULL,printf('%064x',ordinal),NULL,NULL FROM IndexBodies WHERE g=11
                """);
            Run("""
                INSERT INTO IndexedValues(g,ordinal,path,field,category,interpreted,text,folded,unit,parameter)
                SELECT 11,b.ordinal,p.path,NULL,NULL,0,'Produkt '||b.ordinal||' '||p.path,'produkt '||b.ordinal||' '||p.path,NULL,0
                FROM IndexBodies b,(SELECT 2 path UNION ALL SELECT 3) p WHERE b.g=11
                """);
            Run("UPDATE FeedGenerations SET records=$p0,paths=8,vals=2*$p0 WHERE g=11", records);
            transaction.Commit();
        }
        Assert(Equals(Scalar(sql, "PRAGMA journal_mode=WAL"), "wal"), "The fixture is not in WAL mode.");
    }

    private static object? Scalar(SqliteConnection connection, string text)
    {
        using var command = connection.CreateCommand();
        command.CommandText = text;
        command.CommandTimeout = 0;
        return command.ExecuteScalar();
    }

    private static void ReportEnvironment()
    {
        using var sql = new SqliteConnection("Data Source=:memory:");
        sql.Open();
        using var command = sql.CreateCommand();
        command.CommandText = "PRAGMA compile_options";
        using var reader = command.ExecuteReader();
        var options = new List<string>();
        while (reader.Read()) options.Add(reader.GetString(0));
        Console.WriteLine("ENV sqlite=" + Scalar(sql, "SELECT sqlite_version()") + " options=" +
            string.Join(",", options.Where(option => option.Contains("TEMP", StringComparison.Ordinal) ||
                option.Contains("CACHE", StringComparison.Ordinal) || option.Contains("MEMORY", StringComparison.Ordinal))));
        Console.WriteLine(FormattableString.Invariant(
            $"ENV os={Environment.OSVersion.VersionString} cpus={Environment.ProcessorCount} runtime={Environment.Version}"));
    }

    private static void ReportTables(string database)
    {
        using var sql = new SqliteConnection(new SqliteConnectionStringBuilder
        { DataSource = database, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        sql.Open();
        foreach (string table in new[]
        {
            "Feeds", "MappingRevisions", "FeedAcquisitions", "StructureObservations", "ObservationRevisions", "UpdateAttempts",
            "StructureHistory", "StructureComparisons", "StructureMonitorEvents", "FeedGenerations", "IndexBodies", "Records", "IndexedValues"
        })
            Console.WriteLine(FormattableString.Invariant($"FIXTURE rows {table}={Scalar(sql, $"SELECT count(*) FROM {table}")}"));
        Console.WriteLine(FormattableString.Invariant(
            $"FIXTURE definitions bytes={Scalar(sql, "SELECT total(length(definition)) FROM MappingRevisions")}"));
    }

    private static void CopyDirectory(string source, string target)
    {
        SqliteConnection.ClearAllPools();
        foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            string destination = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination);
        }
    }

    /// <summary>A scenario root with the template catalog installed as the local module.</summary>
    private static Env QualificationEnv(Qualification current, string name)
    {
        var env = new Env(Directory.CreateDirectory(Path.Combine(current.Run, name)).FullName);
        Measure("install template copy (" + name + ")", null, () =>
        {
            CopyDirectory(current.Template, env.Target);
            return true;
        });
        return env;
    }

    private static List<RestoreResolution> QualificationDecisions(Qualification current, Env env)
    {
        if (current.Decisions.Count > 0) return current.Decisions;
        var (_, decisions) = Measure("conflict resolution rounds (compose)", CatalogFile(env.Target),
            () => Resolve(env, current.Backup, RestoreMode.Merge, conflict => new(conflict.Key, RestoreChoice.UseIncoming)));
        current.Decisions.AddRange(decisions);
        Console.WriteLine(FormattableString.Invariant($"PLAN decisions={decisions.Count}"));
        return current.Decisions;
    }

    private static void QualifyReads()
    {
        var current = _qualification ?? throw new InvalidOperationException("No qualification fixture.");
        var env = QualificationEnv(current, "reads");
        string database = CatalogFile(env.Target);
        PurgeFileCache(database);
        Measure("FeedCatalog verification open #1 with a purged file cache", database, () =>
        {
            var timings = new FeedCatalog(env.Target).OpenTimings;
            Console.WriteLine(FormattableString.Invariant(
                $"OPEN quickMs={timings.QuickCheck.TotalMilliseconds:F0} fkMs={timings.ForeignKeyCheck.TotalMilliseconds:F0} schemaMs={timings.Schema.TotalMilliseconds:F0}"));
            return true;
        });
        Measure("FeedCatalog.Verify #2", database, () => { FeedCatalog.Verify(env.Target); return true; });
        using (var sql = new SqliteConnection(new SqliteConnectionStringBuilder
        { DataSource = database, Mode = SqliteOpenMode.ReadOnly, Pooling = false, ForeignKeys = true }.ToString()))
        {
            sql.Open();
            foreach (string pragma in new[] { "PRAGMA quick_check(1)", "PRAGMA foreign_key_check", "PRAGMA integrity_check(1)" })
                Measure(pragma, database, () => Scalar(sql, pragma));
        }
        Measure("ReadContent (configuration, history, local state)", database, () =>
        {
            using var session = new Session(new SqliteConnectionStringBuilder
            { DataSource = database, Mode = SqliteOpenMode.ReadOnly, Pooling = false, ForeignKeys = true }.ToString(), timeout: 2);
            session.Begin(write: false);
            var content = FeedCatalog.ReadContent(session, CancellationToken.None);
            session.Abort();
            return content.History!.Counts.Length;
        });
        var target = CatalogTarget(env);
        for (int i = 1; i <= 2; i++)
            Measure($"catalog ReadRevision (ReadBackupSnapshot with history) #{i}", database, () => target.ReadRevision());
        var files = env.Files(env.Target);
        Measure("export capture of the large catalog", database,
            () => XmlFeedExplorerBackup.Capture(env.Target, default, XmlFeedExplorerBackup.OpenExisting));
        // The same reads with a cold file cache: the catalog's cached pages are purged before each of them.
        for (int i = 1; i <= 2; i++)
        {
            PurgeFileCache(database);
            Measure($"catalog ReadRevision with a purged file cache #{i}", database, () => target.ReadRevision());
        }
        PurgeFileCache(database);
        Measure("export capture with a purged file cache", database,
            () => XmlFeedExplorerBackup.Capture(env.Target, default, XmlFeedExplorerBackup.OpenExisting));
        Assert(env.Files(env.Target).SequenceEqual(files), "A read changed the module files.");
    }

    /// <summary>
    /// Purges the cached pages of a file: Windows drops them when the file is opened without buffering. The handle has no
    /// sharing restriction beyond the owner's and is closed at once.
    /// </summary>
    private static void PurgeFileCache(string path)
    {
        SqliteConnection.ClearAllPools();
        using var handle = CreateFileW(path, 0x80000000, 7, IntPtr.Zero, 3, 0x20000000, IntPtr.Zero);
        if (handle.IsInvalid) throw new IOException("PurgeFileCache " + Marshal.GetLastPInvokeError());
    }

    private static void QualifyCommitted()
    {
        var current = _qualification ?? throw new InvalidOperationException("No qualification fixture.");
        var env = QualificationEnv(current, "committed");
        string database = CatalogFile(env.Target);
        // The preview starts on a catalog nobody has read since it was installed.
        PurgeFileCache(database);
        var decisions = QualificationDecisions(current, env);
        var restore = env.Restore;
        var plan = Measure("preview of the confirmed merge", database,
            () => env.Preview(current.Backup, RestoreMode.Merge, decisions, planner: restore));
        Assert(plan.CanApply && plan.Steps.Length == 2, "The qualification plan is not confirmable.");

        var catalog = CatalogTarget(env);
        var workspace = WorkspaceTarget(env);
        long recovery = 2L << 20, data = 0;
        foreach (var step in plan.Steps)
        {
            var target = (XmlRestoreTarget)step.Target;
            recovery += target.Preflight(step.Preview.Candidate);
            data += target.DataDemands(step.Preview.Candidate).Sum(demand => demand.Bytes);
        }
        long before = new FileInfo(database).Length;
        var phases = new List<(string Point, long Ms)>();
        var clock = Stopwatch.StartNew();
        var coordinator = new RestoreCoordinator(new RestoreGate(env.Gate), restore)
        {
            Checkpoint = (point, ordinal) => phases.Add(($"{point}:{ordinal}", clock.ElapsedMilliseconds))
        };
        var result = Measure("committed restore (coordinator Apply)", database, () => coordinator.Apply(plan, plan.ConfirmationHash));
        Assert(result.Outcome == RestoreOutcome.Committed, result.Failure?.ToString() ?? result.Outcome.ToString());
        Console.WriteLine("PHASES " + string.Join(" ", phases.Select(phase => $"{phase.Point}@{phase.Ms}")));
        string archive = Path.Combine(env.Gate, $"completed-{result.OperationId:N}");
        long gateBytes = Directory.GetFiles(archive, "*", SearchOption.AllDirectories).Sum(file => new FileInfo(file).Length);
        Console.WriteLine(FormattableString.Invariant(
            $"CAPACITY restore recoveryDemand={recovery} dataDemand={data} archiveBytes={gateBytes} dbBefore={before} dbAfter={new FileInfo(database).Length}"));
        Assert(gateBytes <= recovery, "The recovery copies exceeded the recovery demand.");
        Assert(workspace.ReadRevision() == RestoreJournal.Read(archive).Steps[1].Target && catalog.ReadRevision() ==
            RestoreJournal.Read(archive).Steps[0].Target, "The committed revisions differ from the journal.");
    }

    private static void QualifyRolledBack()
    {
        var current = _qualification ?? throw new InvalidOperationException("No qualification fixture.");
        var env = QualificationEnv(current, "rolledback");
        string database = CatalogFile(env.Target);
        PurgeFileCache(database);
        var decisions = QualificationDecisions(current, env);
        var restore = env.Restore;
        var plan = env.Preview(current.Backup, RestoreMode.Merge, decisions, planner: restore);
        var original = plan.Steps[0].Preview.Original;
        var phases = new List<(string Point, long Ms)>();
        var clock = Stopwatch.StartNew();
        var coordinator = new RestoreCoordinator(new RestoreGate(env.Gate), restore)
        {
            Checkpoint = (point, ordinal) =>
            {
                phases.Add(($"{point}:{ordinal}", clock.ElapsedMilliseconds));
                if (point == RestorePoint.AfterApplied && ordinal == 1) throw new IOException("qualification failure after both stores");
            }
        };
        var result = Measure("rolled back restore (apply both, roll back both)", database,
            () => coordinator.Apply(plan, plan.ConfirmationHash));
        Assert(result.Outcome == RestoreOutcome.RolledBack, result.Failure?.ToString() ?? result.Outcome.ToString());
        Console.WriteLine("PHASES " + string.Join(" ", phases.Select(phase => $"{phase.Point}@{phase.Ms}")));
        Assert(CatalogTarget(env).ReadRevision() == original, "The catalog did not return to its original revision.");

        // The exact read-only comparison an interrupted recovery runs when the catalog already has its original revision.
        string archive = Path.Combine(env.Gate, $"completed-{result.OperationId:N}");
        var copy = new VerifiedRecoveryCopy(RestoreJournal.CopyPath(archive, 0));
        try
        {
            Measure("exact SQL verification of the restored catalog (VerifyRestoredOriginal)", database, () =>
            {
                CatalogTarget(env).VerifyRestoredOriginal(copy, original);
                return true;
            });
        }
        finally { copy.Close(); }

        // Component costs of the preparation on the restored catalog.
        var target = CatalogTarget(env);
        var candidate = plan.Steps[0].Preview.Candidate;
        string file = Path.Combine(env.Root, "component-copy.bin");
        Measure("recovery copy of the catalog (CreateRecoveryCopy)", database, () => { target.CreateRecoveryCopy(file); return true; });
        Measure("recovery copy verification (VerifyRecoveryCopy)", database, () => { target.VerifyRecoveryCopy(file, original); return true; });
        Measure("trial application (ExpectedRevision)", database,
            () => target.ExpectedRevision(candidate, original, Guid.NewGuid(), CancellationToken.None));
        File.Delete(file);
    }

    /// <summary>
    /// The restore snapshot checks exactly the tables it reads. A damaged page or a foreign key violation of a read table is
    /// refused; history tables count only when the history is read. A damaged page in the index of a generation, which no
    /// snapshot reads, is left to the open of the catalog, which still checks the whole database.
    /// </summary>
    private static void QualifySnapshotScope()
    {
        using var env = new Env();
        Seed(env.Source);
        env.Install();
        Upgrade(env);
        string database = CatalogFile(env.Target);
        string Read(bool history)
        {
            try
            {
                _ = FeedCatalog.ReadBackupSnapshot(database, immutable: false, null, CancellationToken.None, history);
                return "ok";
            }
            catch (InvalidDataException error) { return error.Message; }
        }
        Assert(Read(true) == "ok" && Read(false) == "ok", "The intact catalog was refused.");

        using (var sql = Open(env.Target))
        {
            Sql(sql, "PRAGMA foreign_keys=OFF");
            Sql(sql, "INSERT INTO ObservationRevisions(acquisition,algorithm,revision) VALUES('missing',1,'missing')");
        }
        Assert(Read(true) == "XmlBackupCatalogIntegrity" && Read(false) == "ok", "A history foreign key violation: " + Read(true));
        using (var sql = Open(env.Target)) Sql(sql, "DELETE FROM ObservationRevisions WHERE acquisition='missing'");
        Assert(Read(true) == "ok", "The repaired catalog was refused.");

        // A damaged page: the root of a table or of the first index of a table.
        string Damage(string table, Func<string> check, bool tableRoot = false)
        {
            string index;
            long root, size;
            using (var sql = Open(env.Target))
            {
                index = tableRoot ? table : (string)Scalar(sql,
                    $"SELECT name FROM sqlite_schema WHERE type='index' AND tbl_name='{table}' ORDER BY name LIMIT 1")!;
                root = (long)Scalar(sql, $"SELECT rootpage FROM sqlite_schema WHERE name='{index}'")!;
                size = (long)Scalar(sql, "PRAGMA page_size")!;
                Scalar(sql, "PRAGMA wal_checkpoint(TRUNCATE)");
            }
            SqliteConnection.ClearAllPools();
            byte[] original = new byte[size];
            using (var file = new FileStream(database, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
            {
                file.Position = (root - 1) * size;
                file.ReadExactly(original);
                file.Position = (root - 1) * size;
                file.Write(Enumerable.Repeat((byte)0xEE, (int)size).ToArray());
            }
            string result;
            try { result = check(); }
            catch (SqliteException error) { result = "Sqlite" + error.SqliteErrorCode; }
            SqliteConnection.ClearAllPools();
            using (var file = new FileStream(database, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
            {
                file.Position = (root - 1) * size;
                file.Write(original);
            }
            Console.WriteLine($"  damaged {index} of {table}: {result}");
            return result;
        }
        // The history is counted and its foreign keys are checked; a damaged page it reads refuses the snapshot.
        Assert(Damage("ObservationRevisions", () => Read(true), tableRoot: true) == "XmlBackupCatalogIntegrity",
            "A damaged history table was counted.");
        Assert(Damage("ObservationRevisions", () => Read(false), tableRoot: true) == "ok", "A table outside the snapshot was read.");
        // The configuration, the marker and the local state are read row by row: their indexes are checked too.
        Assert(Damage("FeedSources", () => Read(false)) == "XmlBackupCatalogIntegrity", "A damaged configuration index was read.");
        Assert(Damage("GenerationProtections", () => Read(true), tableRoot: true) == "XmlBackupCatalogIntegrity", "A damaged local state index was read.");
        Assert(Damage("GenerationProtections", () => Read(false), tableRoot: true) == "ok", "The local state was checked without the history.");
        Assert(Damage("IndexedValues", () => Read(true)) == "ok", "The generation index was checked by the snapshot.");
        Assert(Damage("IndexedValues", () => Failure(() => FeedCatalog.Verify(env.Target))) == "DamagedCatalog",
            "The open did not refuse a damaged generation index.");
        Assert(Read(true) == "ok", "The restored catalog was refused.");
        FeedCatalog.Verify(env.Target);
    }

    private static T Measure<T>(string name, string? database, Func<T> action)
    {
        SqliteConnection.ClearAllPools();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        string temp = Path.GetFullPath(Environment.GetEnvironmentVariable("TMP") ?? Path.GetTempPath());
        using var sampler = new Sampler(database is null ? null : Path.GetDirectoryName(database), temp);
        SQLitePCL.raw.sqlite3_memory_highwater(1);
        var watch = Stopwatch.StartNew();
        T result;
        try { result = action(); }
        catch (Exception error)
        {
            sampler.Stop();
            Console.WriteLine(FormattableString.Invariant(
                $"MEASURE {name} FAILED ms={watch.ElapsedMilliseconds} after={error.GetType().Name}:{error.Message}"));
            throw;
        }
        watch.Stop();
        sampler.Stop();
        long highwater = SQLitePCL.raw.sqlite3_memory_highwater(0);
        Console.WriteLine(FormattableString.Invariant(
            $"MEASURE {name} ms={watch.ElapsedMilliseconds} privateDeltaMiB={sampler.PrivateDelta / 1048576.0:F1} sqliteHeapMiB={highwater / 1048576.0:F1} tempPeakMiB={sampler.TempPeak / 1048576.0:F1} libraryGrowthMiB={sampler.LibraryGrowth / 1048576.0:F1}"));
        return result;
    }

    /// <summary>
    /// Samples the process private bytes, the SQLite temporary files and the catalog folder every 10 ms. Temporary files are
    /// sized through a handle without read, write or delete access, which never conflicts with their owner. The catalog folder
    /// is only enumerated, so no handle can delay a rename or a deletion of the coordinator.
    /// </summary>
    private sealed class Sampler : IDisposable
    {
        private readonly Thread _thread;
        private readonly string? _library;
        private readonly string _temp;
        private readonly long _privateBase, _libraryBase;
        private volatile bool _stop;
        internal long PrivateDelta { get; private set; }
        internal long TempPeak { get; private set; }
        internal long LibraryGrowth { get; private set; }

        internal Sampler(string? library, string temp)
        {
            _library = library;
            _temp = temp;
            using var process = Process.GetCurrentProcess();
            _privateBase = process.PrivateMemorySize64;
            _libraryBase = library is null ? 0 : Enumerated(library);
            _thread = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
            _thread.Start();
        }

        private void Loop()
        {
            using var process = Process.GetCurrentProcess();
            while (!_stop)
            {
                Sample(process);
                Thread.Sleep(10);
            }
            Sample(process);
        }

        private void Sample(Process process)
        {
            process.Refresh();
            PrivateDelta = Math.Max(PrivateDelta, process.PrivateMemorySize64 - _privateBase);
            TempPeak = Math.Max(TempPeak, HandleSizes(_temp));
            if (_library is not null) LibraryGrowth = Math.Max(LibraryGrowth, Enumerated(_library) - _libraryBase);
        }

        internal void Stop()
        {
            _stop = true;
            _thread.Join();
        }

        public void Dispose()
        {
            if (!_stop) Stop();
        }

        private static long Enumerated(string directory)
        {
            try { return new DirectoryInfo(directory).EnumerateFiles().Sum(file => file.Length); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return 0; }
        }

        private static long HandleSizes(string directory)
        {
            long total = 0;
            try
            {
                foreach (string file in Directory.EnumerateFiles(directory))
                {
                    using var handle = CreateFileW(file, 0x80, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
                    if (!handle.IsInvalid && GetFileSizeEx(handle, out long size)) total += size;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            return total;
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition,
        uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileSizeEx(SafeFileHandle handle, out long size);
}
