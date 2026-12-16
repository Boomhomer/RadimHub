using System.Security.Cryptography;
using System.Text;
using RadimHub.Backup;

internal static class Program
{
    private static readonly string[] CurrentIds =
    [
        BackupComponentIds.Shell, BackupComponentIds.Rozcestnik, BackupComponentIds.ImageConverter,
        BackupComponentIds.XmlFeedExplorer, BackupComponentIds.Kalendar
    ];
    private static readonly DateTimeOffset Start = new(2026, 12, 2, 8, 0, 0, TimeSpan.Zero);
    private const string Secret = "synthetic-password-never-in-export";
    private static readonly BackupSchedule Enabled = new() { Enabled = true };

    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (OperatingSystem.IsWindows() && args is [var dir, "--managed-child", var pointName, var action])
            return await ManagedTests.Child(dir, Enum.Parse<ManagedPoint>(pointName), action);
        if (args is [var publicationRoot, "--v2-publication-child", var operation, var mode, var point])
            return await V2PublicationTests.ChildAsync(publicationRoot, operation, mode, point);
        if (args is [var benchmarkWork, "--v2-benchmark", "large" or "entries"] && Directory.Exists(benchmarkWork))
        {
            await V2Qualification.RunAsync(benchmarkWork, args[2] == "large");
            return 0;
        }
        // SPB-08 qualification: a real external target (UNC, mapped drive, synchronized folder) and a real unavailable one.
        if (args is [var qualificationWork, "--external", var target, "--unavailable", var gone] && Directory.Exists(qualificationWork))
            return await ExternalTargets(qualificationWork, target, gone);
        if (OperatingSystem.IsWindows() && args is [var mirrorWork, "--managed-mirrors", var mirrorTarget] && Directory.Exists(mirrorWork) &&
            Directory.Exists(mirrorTarget))
        {
            await ManagedTests.Mirrors(Path.GetFullPath(mirrorWork), Path.GetFullPath(mirrorTarget));
            Console.WriteLine("PASS managed mirrors to " + Path.GetPathRoot(Path.GetFullPath(mirrorTarget)));
            return 0;
        }
        if (OperatingSystem.IsWindows() && args is [var refuseWork, "--v2-refuse", var unc] && Directory.Exists(refuseWork))
        {
            await V2PublicationTests.RefuseAsync(Path.GetFullPath(refuseWork), unc);
            return 0;
        }
        bool inventoryOnly = args is [_, "--managed-inventory"];
        bool proofOnly = args is [_, "--managed-proof"];
        bool decisionsOnly = args is [_, "--managed-decisions"];
        bool limitsOnly = args is [_, "--managed-limits"];
        bool managedOnly = inventoryOnly || proofOnly || decisionsOnly || limitsOnly || args is [_, "--managed"];
        bool publicationOnly = args is [_, "--publication"];
        string args0 = args.Length > 1 ? args[1] : "";
        bool setR04 = args is [_, "--set-r04" or "--set-r"];
        if (managedOnly || publicationOnly || setR04) args = [args[0]];
        if (args is not [var workDirectory] || !Directory.Exists(workDirectory))
        {
            Console.Error.WriteLine("Provide an existing test work directory.");
            return 2;
        }

        (string Name, Func<string, Task> Run)[] tests =
        [
            ("Registry supports future components and rejects invalid or duplicate IDs", Registry),
            ("Managed evidence and migration restart", ManagedTests.Run),
            ("Managed scheduler retries and exclusion", ManagedTests.Schedule),
            ("Managed retention budgets and index benchmark", ManagedTests.BudgetsAndScale),
            ("Managed physical inventory", ManagedTests.Inventory),
            ("Managed external decisions", ManagedTests.ExternalDecisions),
            ("Managed mirror retries and restarts", ManagedTests.Mirrors),
            ("Managed budgets, rollover, cancellation and clock anomalies", ManagedTests.Limits),
            ("Managed retention follows reservation order, not the clock (HOTFIX-Q04)", ManagedTests.ReservationOrder),
            ("Managed budget ceiling waits instead of rewriting every tick (HOTFIX-Q04)", ManagedTests.BudgetHolds),
            ("Managed Reconcile closes an isolated capture proven not performed (BFX7-F01)", ManagedTests.ReconcileNotPerformed),
            ("Managed Reconcile settles late unused and clock-held captures (RV-BFX-01/02)", ManagedTests.LateDecisions),
            ("Managed Reconcile accepts an isolated publication only within Count (RUBY-BFX-01)", ManagedTests.LateCount),
            ("Default and selective export read exactly the selected components", Selection),
            ("Round-trip preserves all five portable payloads", RoundTrip),
            ("SHA-256 covers exact UTF-8 bytes of the body", Integrity),
            ("Strict schema and explicit compatibility status", Compatibility),
            ("IC-B an adapter reads older payload versions through its upgrade; newer ones stay unsupported", OlderPayload),
            ("Document, payload, component count and JSON depth limits", Limits),
            ("Typed adapter omits synthetic secrets from exported JSON", Secrets),
            ("Selected adapter failure publishes nothing", FailedCapture),
            ("Publication is verified, refuses collisions and handles write failure", LocalPublication),
            ("Disabled, daily cadence, missed schedule and concurrent runs", Scheduling),
            ("SPB-09 an unreadable record of automatic backups is reported, never rewritten and recovers when moved aside",
                UnreadableRecord),
            ("Retention protects manual, foreign, modified, replaced and pinned files", Retention),
            ("External publication failures preserve verified local backups", ExternalPublication),
            ("Internal V1/V2 routing and stable source ownership", V2ReaderTests.Routing),
            ("Production V2 structure, integrity, budgets and mutation fixtures", V2ReaderTests.Structure),
            ("V2 ZIP64 records and exact Deflate framing fixtures", V2ZipFixtures.Run),
            ("Internal V2 writer emits the qualified profile and honors cancel", V2ReaderTests.Writer),
            ("Production V2 publication, receipts, restart and external-copy isolation", V2PublicationTests.RunAsync),
            ("SET-R04 a verified manual publication leaves only its archive", V2PublicationTests.ForgetManualAsync),
            ("SET-R03 a removable NTFS medium for manual backups and restore sources only", V2PublicationTests.RemovableAsync),
            ("V2 component snapshots bind whole file identity, bytes and revision", BinaryCaptureTests.RunAsync)
        ];
        int failures = 0;
        if (inventoryOnly) tests = tests.Where(t => t.Run.Method.Name == nameof(ManagedTests.Inventory)).ToArray();
        if (proofOnly) tests = tests.Where(t => t.Run.Method.Name == nameof(ManagedTests.BudgetsAndScale)).ToArray();
        if (decisionsOnly) tests = tests.Where(t => t.Run.Method.Name == nameof(ManagedTests.ExternalDecisions)).ToArray();
        if (limitsOnly) tests = tests.Where(t => t.Name.StartsWith("Managed budgets,", StringComparison.Ordinal)).ToArray();
        if (managedOnly) tests = tests.Where(t => t.Name.StartsWith("Managed", StringComparison.Ordinal)).ToArray();
        if (publicationOnly) tests = tests.Where(t => t.Run.Method.DeclaringType == typeof(V2PublicationTests)).ToArray();
        if (setR04) tests = tests.Where(t => t.Name.StartsWith(args0 == "--set-r" ? "SET-R0" : "SET-R04", StringComparison.Ordinal)).ToArray();
        foreach (var test in tests)
        {
            string root = Path.Combine(workDirectory, "backups-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                await test.Run(root);
                Console.WriteLine("PASS: " + test.Name);
            }
            catch (Exception error)
            {
                failures++;
                Console.WriteLine($"FAIL: {test.Name}\n{error}");
            }
            finally { Directory.Delete(root, recursive: true); }
        }
        Console.WriteLine($"RESULT: {tests.Length - failures} passed, {failures} failed");
        return failures == 0 ? 0 : 1;
    }

    private static Task Registry(string root)
    {
        var adapters = CurrentIds.Append("Future").Select(id => new Synthetic(id).Adapter).ToArray();
        Equal(6, new BackupRegistry(adapters).DefaultSelection.Count);
        Throws<ArgumentException>(() => new BackupRegistry([..adapters, new Synthetic("sHeLl").Adapter]));
        Throws<ArgumentException>(() => _ = new Synthetic("../file").Adapter);
        return Task.CompletedTask;
    }

    private static async Task Selection(string root)
    {
        var sources = CurrentIds.Select(id => new Synthetic(id)).ToArray();
        var engine = new BackupEngine(new(sources.Select(source => source.Adapter)));
        var all = await engine.ExportManualAsync(Path.Combine(root, "full.json"));
        Check(CurrentIds.SequenceEqual(engine.ValidateFile(all.FilePath).Components.Select(component => component.Id)));
        Check(sources.All(source => source.Reads == 1));
        var selected = await engine.ExportManualAsync(Path.Combine(root, "selective.json"), ["kalendar"]);
        Equal("Kalendar", engine.ValidateFile(selected.FilePath).Components.Single().Id);
        Check(sources.Take(4).All(source => source.Reads == 1));
        Equal(2, sources[^1].Reads);
        await ThrowsAsync<ArgumentException>(() => engine.ExportManualAsync(Path.Combine(root, "bad.json"), ["Shell", "shell"]));
        await ThrowsAsync<ArgumentException>(() => engine.ExportManualAsync(Path.Combine(root, "bad.json"), ["Missing"]));
        Check(!File.Exists(Path.Combine(root, "bad.json")));
    }

    private static async Task RoundTrip(string root)
    {
        var engine = Engine();
        var artifact = await engine.ExportManualAsync(Path.Combine(root, "full.json"));
        var read = Engine().ValidateFile(artifact.FilePath);
        Equal(artifact.BackupId, read.BackupId);
        Equal(Start, read.CreatedUtc);
        Equal(BackupKind.Manual, read.Kind);
        for (int i = 0; i < CurrentIds.Length; i++)
        {
            var component = read.Components[i];
            Equal(CurrentIds[i], component.Id);
            Equal(1, component.PayloadVersion);
            Equal(BackupComponentStatus.Supported, component.Status);
            Equal("Příliš žluťoučký " + CurrentIds[i], component.Payload.GetProperty("label").GetString());
            Check(component.Payload.GetProperty("values").EnumerateArray().Select(value => value.GetInt32()).SequenceEqual([1, 2, 3]));
        }
    }

    private static Task Integrity(string root)
    {
        var engine = Engine();
        string body = Body("""{"id":"Future","payloadVersion":1,"payload":{"text":"žluť","numbers":[1,2]}}""");
        byte[] file = Wrap(body);
        engine.Validate(file);
        byte[] edited = Utf8(Encoding.UTF8.GetString(file).Replace("žluť", "žluč", StringComparison.Ordinal));
        Throws<InvalidDataException>(() => engine.Validate(edited));
        byte[] reindented = Utf8(Encoding.UTF8.GetString(file).Replace("[1,2]", "[1, 2]", StringComparison.Ordinal));
        Throws<InvalidDataException>(() => engine.Validate(reindented));
        engine.Validate(Wrap(body.Replace("[1,2]", "[1, 2]", StringComparison.Ordinal)));
        byte[] withBom = [0xEF, 0xBB, 0xBF, ..file, 0x0A];
        engine.Validate(withBom);
        return Task.CompletedTask;
    }

    private static Task OlderPayload(string root)
    {
        var adapter = BackupAdapter.Create<Portable>("Shell", 2, _ => ValueTask.FromResult(new Portable("Shell", [1])),
            portable => { if (portable.Values.Length == 0) throw new InvalidDataException("Empty values."); }, 1,
            (version, payload) => System.Text.Json.JsonSerializer.SerializeToElement(
                new { label = payload.GetProperty("name").GetString(), values = new[] { version } }));
        Check(adapter.PayloadVersion == 2 && adapter.MinimumPayloadVersion == 1);
        Check(BackupAdapter.Create<Portable>("Shell", 1, _ => ValueTask.FromResult(new Portable("Shell", [1]))).MinimumPayloadVersion == 1);
        var engine = new BackupEngine(new BackupRegistry([adapter]), null, null);
        BackupComponent Read(string component) => engine.Validate(Wrap(Body(component))).Components.Single();
        var older = Read("""{"id":"Shell","payloadVersion":1,"payload":{"name":"Shell"}}""");
        // The component keeps its stored version and payload; its restore applies the same upgrade.
        Check(older.Status == BackupComponentStatus.Supported && older.PayloadVersion == 1 && older.Payload.GetProperty("name").GetString() == "Shell");
        Check(Read("""{"id":"Shell","payloadVersion":2,"payload":{"label":"Shell","values":[1]}}""").Status == BackupComponentStatus.Supported);
        Check(Read("""{"id":"Shell","payloadVersion":3,"payload":{"anything":true}}""").Status == BackupComponentStatus.UnsupportedPayloadVersion);
        // An older payload that cannot be upgraded or validated refuses the backup.
        Throws<InvalidDataException>(() => engine.Validate(Wrap(Body("""{"id":"Shell","payloadVersion":1,"payload":{"other":1}}"""))));
        Throws<ArgumentOutOfRangeException>(() => BackupAdapter.Create<Portable>("Shell", 1, _ => ValueTask.FromResult(new Portable("Shell", [1])), null, 2, (_, p) => p));
        return Task.CompletedTask;
    }

    private static Task Compatibility(string root)
    {
        var engine = Engine();
        const string known = """{"id":"Shell","payloadVersion":1,"payload":{"label":"Shell","values":[1,2,3]}}""";
        const string future = """{"id":"Future","payloadVersion":1,"payload":{"future":true}}""";
        const string newer = """{"id":"Kalendar","payloadVersion":7,"payload":{"future":true}}""";
        var states = engine.Validate(Wrap(Body(string.Join(',', known, future, newer)))).Components;
        Check(states.Select(component => component.Status).SequenceEqual(
            [BackupComponentStatus.Supported, BackupComponentStatus.UnknownComponent, BackupComponentStatus.UnsupportedPayloadVersion]));
        Check(states[1].Payload.GetProperty("future").GetBoolean());
        foreach (byte[] invalid in new[]
        {
            Utf8("[]"), Utf8("{"), Wrap(Body(known), 2),
            Utf8(Encoding.UTF8.GetString(Wrap(Body(known))).Replace("\"radimhub-backup\"", "null", StringComparison.Ordinal)),
            Utf8(Encoding.UTF8.GetString(Wrap(Body(known))).Replace("\"formatVersion\":1", "\"formatVersion\":1,\"formatVersion\":1", StringComparison.Ordinal)),
            Wrap(Body(known + "," + known.Replace("Shell", "shell", StringComparison.Ordinal))),
            Wrap(Body(known.Replace("\"label\":\"Shell\"", "\"label\":\"Shell\",\"label\":\"duplicate\"", StringComparison.Ordinal))),
            Wrap(Body(known.Replace("\"label\":\"Shell\",", "", StringComparison.Ordinal))),
            Wrap(Body(known.Replace("\"label\":\"Shell\"", "\"label\":\"Shell\",\"unexpected\":true", StringComparison.Ordinal))),
            Wrap(Body("""{"id":"Future","payloadVersion":0,"payload":{}}""")),
            Wrap(Body("""{"id":"Future","payloadVersion":1,"payload":[1]}""")),
            Wrap(Body(known).Replace("08:00:00Z", "08:00:00", StringComparison.Ordinal)),
            Wrap(Body(""))
        })
            Throws<InvalidDataException>(() => engine.Validate(invalid));
        return Task.CompletedTask;
    }

    private static Task Limits(string root)
    {
        var engine = Engine();
        string path = Path.Combine(root, "too-large.json");
        using (var file = File.Create(path)) file.SetLength(BackupLimits.DocumentBytes + 1L);
        Throws<InvalidDataException>(() => engine.ValidateFile(path));
        Throws<InvalidDataException>(() => engine.Validate(new byte[BackupLimits.DocumentBytes + 1]));
        string deeplyNested = new string('[', BackupLimits.JsonDepth) + "0" + new string(']', BackupLimits.JsonDepth);
        Throws<InvalidDataException>(() => engine.Validate(Wrap(Body(
            """{"id":"Future","payloadVersion":1,"payload":{"nested":""" + deeplyNested + "}}"))));
        string overCount = string.Join(',', Enumerable.Range(0, BackupLimits.ComponentCount + 1)
            .Select(i => $$$"""{"id":"Component{{{i}}}","payloadVersion":1,"payload":{}}"""));
        Throws<InvalidDataException>(() => engine.Validate(Wrap(Body(overCount))));
        Throws<ArgumentException>(() => new BackupRegistry(Enumerable.Range(0, BackupLimits.ComponentCount + 1)
            .Select(i => new Synthetic("Component" + i).Adapter)));
        string hugePayload = """{"id":"Future","payloadVersion":1,"payload":{"whitespace":""" +
            new string(' ', BackupLimits.PayloadBytes) + "true}}";
        Throws<InvalidDataException>(() => engine.Validate(Wrap(Body(hugePayload))));
        return Task.CompletedTask;
    }

    private static async Task Secrets(string root)
    {
        var engine = Engine();
        var file = await engine.ExportManualAsync(Path.Combine(root, "filtered.json"), ["XmlFeedExplorer"]);
        string raw = File.ReadAllText(file.FilePath);
        Check(!raw.Contains(Secret, StringComparison.Ordinal));
        var portable = engine.ValidateFile(file.FilePath).Components.Single().Payload;
        Check(portable.EnumerateObject().Select(field => field.Name).ToHashSet().SetEquals(["label", "values"]));
    }

    private static async Task FailedCapture(string root)
    {
        var first = new Synthetic("Shell");
        var failing = BackupAdapter.Create<Portable>("Kalendar", 1, _ => throw new IOException("Synthetic read failure"));
        var engine = new BackupEngine(new([first.Adapter, failing]));
        string file = Path.Combine(root, "incomplete.json");
        var failure = await ThrowsAsync<BackupExportException>(() => engine.ExportManualAsync(file));
        Equal("Kalendar", failure.ComponentId);
        Equal(1, first.Reads);
        Check(!Directory.EnumerateFileSystemEntries(root).Any());
        await engine.ExportManualAsync(file, ["Shell"]);
        Check(File.Exists(file));
    }

    private static async Task LocalPublication(string root)
    {
        var engine = Engine();
        string path = Path.Combine(root, "stable.json");
        var local = await engine.ExportManualAsync(path);
        byte[] original = File.ReadAllBytes(path);
        Equal(local.Sha256, Convert.ToHexString(SHA256.HashData(original)));
        await ThrowsFileAsync(() => engine.ExportManualAsync(path));
        Check(original.AsSpan().SequenceEqual(File.ReadAllBytes(path)));
        await ThrowsFileAsync(() => engine.ExportManualAsync(Path.Combine(path, "impossible.json")));
        string directoryTarget = Directory.CreateDirectory(Path.Combine(root, "directory.json")).FullName;
        await ThrowsFileAsync(() => engine.ExportManualAsync(directoryTarget));
        Check(Directory.Exists(directoryTarget));
        Check(!Directory.EnumerateFiles(root, "*.tmp").Any());
    }

    private static async Task Scheduling(string root)
    {
        var time = new ManualTime(Start);
        var source = new Synthetic("Shell");
        var engine = new BackupEngine(new([source.Adapter]), time);
        string local = Path.Combine(root, "auto");
        var scheduler = new AutomaticBackups(engine, local);
        Equal(ScheduledBackupStatus.Disabled, (await scheduler.RunIfDueAsync(new())).Status);
        // The read-only due check (SPB-07E.5) agrees with the run and creates nothing.
        Check(!scheduler.IsDue(new()) && scheduler.IsDue(Enabled));
        Check(!Directory.Exists(local) && source.Reads == 0);
        // RN-03.1: the read-only last success is null before the first copy and reads nothing, creates nothing.
        Check(scheduler.LastSuccess() is null && !Directory.Exists(local));
        Equal(TimeSpan.FromDays(1), Enabled.Cadence);
        Equal(ScheduledBackupStatus.Created, (await scheduler.RunIfDueAsync(Enabled)).Status);
        Equal(Start, scheduler.LastSuccess());
        time.Now += TimeSpan.FromHours(23);
        Check(!scheduler.IsDue(Enabled));
        Equal(ScheduledBackupStatus.NotDue, (await new AutomaticBackups(engine, local).RunIfDueAsync(Enabled)).Status);
        time.Now = Start.AddDays(7);
        Check(scheduler.IsDue(Enabled) && source.Reads == 1);
        Equal(ScheduledBackupStatus.Created, (await new AutomaticBackups(engine, local).RunIfDueAsync(Enabled)).Status);
        Equal(ScheduledBackupStatus.NotDue, (await scheduler.RunIfDueAsync(Enabled)).Status);
        Equal(2, source.Reads);
        Equal(Start.AddDays(7), new AutomaticBackups(engine, local).LastSuccess());

        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var slow = BackupAdapter.Create<Portable>("Shell", 1, async token =>
        {
            entered.SetResult();
            await release.Task.WaitAsync(token);
            return new("Slow", [1]);
        });
        var concurrent = new BackupEngine(new([slow]), time);
        time.Now += TimeSpan.FromDays(1);
        var running = new AutomaticBackups(concurrent, local).RunIfDueAsync(Enabled);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Equal(ScheduledBackupStatus.Busy, (await scheduler.RunIfDueAsync(Enabled)).Status);
        }
        finally { release.TrySetResult(); }
        Equal(ScheduledBackupStatus.Created, (await running).Status);
        Equal(3, Directory.EnumerateFiles(local, "radimhub-auto-*.json").Count());
    }

    private static async Task UnreadableRecord(string root)
    {
        var time = new ManualTime(Start);
        var source = new Synthetic("Shell");
        var engine = new BackupEngine(new([source.Adapter]), time);
        string local = Path.Combine(root, "auto");
        var scheduler = new AutomaticBackups(engine, local);
        var first = await scheduler.RunIfDueAsync(Enabled);
        Equal(ScheduledBackupStatus.Created, first.Status);
        byte[] backup = File.ReadAllBytes(first.Local!.FilePath);
        string record = Path.Combine(local, "automatic-state.json");
        var valid = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllBytes(record))!.AsObject();
        var unknown = valid.DeepClone().AsObject();
        unknown["futureField"] = true;
        var newer = valid.DeepClone().AsObject();
        newer["version"] = 2;
        (string Name, byte[] Bytes)[] damaged =
        [
            ("empty", []),
            ("truncated", File.ReadAllBytes(record)[..^7]),
            ("unknown field", Utf8(unknown.ToJsonString())),
            ("unsupported version", Utf8(newer.ToJsonString())),
            ("not UTF-8", [0xFF, 0xFE, 0x7B])
        ];
        time.Now += TimeSpan.FromDays(2);
        foreach (var (name, bytes) in damaged)
        {
            File.WriteAllBytes(record, bytes);
            void Unchanged()
            {
                if (!File.ReadAllBytes(record).AsSpan().SequenceEqual(bytes) ||
                    !File.ReadAllBytes(first.Local!.FilePath).AsSpan().SequenceEqual(backup) ||
                    Directory.EnumerateFiles(local, "radimhub-auto-*.json").Count() != 1)
                    throw new InvalidOperationException("The unreadable record or a backup changed: " + name);
            }
            // Every reader reports the typed error, which stays an InvalidDataException for the existing callers.
            var due = Throws<InvalidDataException>(() => scheduler.IsDue(Enabled));
            Check(AutomaticBackups.IsUnreadableRecord(due) &&
                (name is "unsupported version" || due.InnerException is System.Text.Json.JsonException));
            Unchanged();
            Check(AutomaticBackups.IsUnreadableRecord(await ThrowsAsync<InvalidDataException>(() => scheduler.RunIfDueAsync(Enabled))));
            Unchanged();
            Check(AutomaticBackups.IsUnreadableRecord(Throws<InvalidDataException>(() => scheduler.SetPinned(first.Local!.BackupId, true))));
            Unchanged();
            Check(!AutomaticBackups.IsUnreadableRecord(new InvalidDataException("Neplatná evidence automatických záloh.")));
        }
        Equal(1, source.Reads);

        // The documented fix: the record is moved aside, the next check starts a new record and the old backup stays.
        File.Move(record, Path.Combine(root, "automatic-state.moved.json"));
        Check(scheduler.IsDue(Enabled));
        Equal(ScheduledBackupStatus.Created, (await scheduler.RunIfDueAsync(Enabled)).Status);
        Check(File.ReadAllBytes(first.Local!.FilePath).AsSpan().SequenceEqual(backup));
        Equal(2, Directory.EnumerateFiles(local, "radimhub-auto-*.json").Count());
        Check(!scheduler.IsDue(Enabled));
    }

    private static async Task Retention(string root)
    {
        var time = new ManualTime(Start);
        var engine = Engine(time);
        string local = Path.Combine(root, "auto");
        var scheduler = new AutomaticBackups(engine, local);
        var managed = new List<BackupArtifact>();
        async Task<BackupArtifact> Next()
        {
            var created = await scheduler.RunIfDueAsync(Enabled);
            Equal(ScheduledBackupStatus.Created, created.Status);
            time.Now += TimeSpan.FromDays(1);
            managed.Add(created.Local!);
            return created.Local!;
        }
        Equal(10, Enabled.Retention);
        var pinned = await Next();
        scheduler.SetPinned(pinned.BackupId, true);
        var changed = await Next();
        File.AppendAllText(changed.FilePath, "\n");
        byte[] edited = File.ReadAllBytes(changed.FilePath);
        var replaced = await Next();
        string old = Path.Combine(root, "original-outside-rotation.json");
        File.Move(replaced.FilePath, old);
        File.Copy(old, replaced.FilePath);
        var expired = await Next();
        string unknown = Path.Combine(local, $"radimhub-auto-{Guid.NewGuid():N}.json");
        File.Copy(expired.FilePath, unknown);
        string manual = (await engine.ExportManualAsync(Path.Combine(local, $"radimhub-auto-{Guid.NewGuid():N}.json"))).FilePath;
        scheduler = new AutomaticBackups(engine, local);
        for (int i = 0; i < 10; i++) await Next();

        Check(!File.Exists(expired.FilePath));
        Check(managed.TakeLast(10).All(item => File.Exists(item.FilePath)));
        Check(File.Exists(pinned.FilePath) && File.Exists(unknown) && File.Exists(manual));
        Check(edited.AsSpan().SequenceEqual(File.ReadAllBytes(changed.FilePath)));
        Check(File.ReadAllBytes(old).AsSpan().SequenceEqual(File.ReadAllBytes(replaced.FilePath)));
        scheduler.SetPinned(pinned.BackupId, false);
        await Next();
        Check(!File.Exists(pinned.FilePath));
        Check(File.Exists(changed.FilePath) && File.Exists(replaced.FilePath) && File.Exists(manual) && File.Exists(unknown));
    }

    private static async Task ExternalPublication(string root)
    {
        var time = new ManualTime(Start);
        var engine = Engine(time);
        var scheduler = new AutomaticBackups(engine, Path.Combine(root, "local"));
        string unavailable = Path.Combine(root, "missing");
        var result = await scheduler.RunIfDueAsync(Enabled with { ExternalDirectory = unavailable });
        Equal(ScheduledBackupStatus.Created, result.Status);
        Check(result.Local is not null && result.ExternalError is IOException && result.ExternalPath is null);
        string local = result.Local!.FilePath;
        byte[] original = File.ReadAllBytes(local);
        Equal(result.Local.BackupId, engine.ValidateFile(local).BackupId);
        Equal(ScheduledBackupStatus.NotDue, (await scheduler.RunIfDueAsync(Enabled)).Status);

        string external = Directory.CreateDirectory(Path.Combine(root, "external")).FullName;
        string copy = engine.PublishCopy(result.Local, external);
        Check(original.AsSpan().SequenceEqual(File.ReadAllBytes(copy)));
        File.WriteAllText(copy, "foreign destination");
        Throws<IOException>(() => engine.PublishCopy(result.Local, external));
        Equal("foreign destination", File.ReadAllText(copy));
        Check(original.AsSpan().SequenceEqual(File.ReadAllBytes(local)));
        Check(!Directory.EnumerateFiles(external, "*.tmp").Any());
        time.Now += TimeSpan.FromDays(1);
        var sent = await scheduler.RunIfDueAsync(Enabled with { ExternalDirectory = external });
        Check(sent.Local is not null && sent.ExternalPath is not null && sent.ExternalError is null);
        Equal(sent.Local!.BackupId, engine.ValidateFile(sent.ExternalPath!).BackupId);
        File.AppendAllText(local, "\n");
        Throws<InvalidDataException>(() => engine.PublishCopy(result.Local, external));
    }

    /// <summary>
    /// The local automatic backup against a real external target and a real unavailable one. Writes only into its own new
    /// subfolder of the target and deletes exactly the files it created.
    /// </summary>
    private static async Task<int> ExternalTargets(string work, string target, string gone)
    {
        string root = Path.Combine(work, "external-" + Guid.NewGuid().ToString("N"));
        string own = Path.Combine(target, "radimhub-spb08-" + Guid.NewGuid().ToString("N"));
        try
        {
            // A missing path, an unreachable share or an existing folder the user may not write to.
            Check(!File.Exists(gone));
            var time = new ManualTime(Start);
            var engine = Engine(time);
            var scheduler = new AutomaticBackups(engine, Path.Combine(root, "local"));

            var offline = await scheduler.RunIfDueAsync(Enabled with { ExternalDirectory = gone });
            Check(offline is { Status: ScheduledBackupStatus.Created, Local: not null, ExternalPath: null, ExternalError: not null });
            Equal(offline.Local!.BackupId, engine.ValidateFile(offline.Local.FilePath).BackupId);
            Console.WriteLine($"PASS: unavailable target {gone} keeps the verified local backup ({offline.ExternalError!.GetType().Name})");

            Directory.CreateDirectory(own);
            string neighbour = Path.Combine(own, "neighbour.txt");
            File.WriteAllText(neighbour, "foreign file");
            time.Now += TimeSpan.FromDays(1);
            var sent = await scheduler.RunIfDueAsync(Enabled with { ExternalDirectory = own });
            Check(sent is { Status: ScheduledBackupStatus.Created, Local: not null, ExternalPath: not null, ExternalError: null });
            Check(File.ReadAllBytes(sent.Local!.FilePath).AsSpan().SequenceEqual(File.ReadAllBytes(sent.ExternalPath!)));
            Equal(sent.Local.BackupId, engine.ValidateFile(sent.ExternalPath!).BackupId);
            Throws<IOException>(() => engine.PublishCopy(sent.Local, own));
            Check(!Directory.EnumerateFiles(own, "*.tmp").Any() && File.ReadAllText(neighbour) == "foreign file");
            Console.WriteLine($"PASS: real target {target} receives a byte-identical verified copy, refuses a collision and keeps foreign files");
            Console.WriteLine("RESULT: 2 passed, 0 failed");
            return 0;
        }
        catch (Exception error)
        {
            Console.WriteLine($"FAIL: external targets\n{error}");
            Console.WriteLine("RESULT: 0 passed, 1 failed");
            return 1;
        }
        finally
        {
            if (Directory.Exists(own))
            {
                foreach (string file in Directory.EnumerateFiles(own)) File.Delete(file);
                Directory.Delete(own);
            }
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private static BackupEngine Engine(TimeProvider? time = null) =>
        new(new(CurrentIds.Select(id => new Synthetic(id).Adapter)), time ?? new ManualTime(Start));

    private static string Body(string components) => $$"""{"backupId":"9e1735b9-7ea5-40c0-9ec2-c862bdd06e1a","createdUtc":"2026-12-02T08:00:00Z","kind":"manual","components":[{{components}}]}""";

    private static byte[] Wrap(string body, int version = 1) =>
        Utf8($$$"""{"format":"radimhub-backup","formatVersion":{{{version}}},"body":{{{body}}},"integrity":{"algorithm":"SHA-256","bodySha256":"{{{Convert.ToHexString(SHA256.HashData(Utf8(body)))}}}"}}""");

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    private static void Check(bool condition)
    {
        if (!condition) throw new InvalidOperationException("Assertion failed.");
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }

    private static T Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T error) { return error; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }

    private static async Task<T> ThrowsAsync<T>(Func<Task> action) where T : Exception
    {
        try { await action(); }
        catch (T error) { return error; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }

    private static async Task ThrowsFileAsync(Func<Task> action)
    {
        try { await action(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return; }
        throw new InvalidOperationException("Expected a publication failure.");
    }

    private sealed record Portable(string Label, int[] Values);
    private sealed record LiveData(string Label, int[] Values, string Password);

    private sealed class Synthetic(string id)
    {
        public int Reads { get; private set; }
        public BackupAdapter Adapter => BackupAdapter.Create<Portable>(id, 1, _ =>
        {
            Reads++;
            var live = new LiveData("Příliš žluťoučký " + id, [1, 2, 3], Secret);
            return ValueTask.FromResult(new Portable(live.Label, live.Values));
        }, data =>
        {
            if (string.IsNullOrEmpty(data.Label) || data.Values is null)
                throw new InvalidDataException("Invalid synthetic data.");
        });
    }

    private sealed class ManualTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
