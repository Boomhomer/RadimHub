using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;

internal static class CatalogRestoreStateChecks
{
    private static readonly IndexDefinition Definition = new(IndexMode.Full, IndexBench.RowPath);
    private static readonly RetentionPolicy ImmediateRetention = new(Generations: 1, Days: 0);

    internal static async Task Run(string dir, WorkerClient worker)
    {
        CheckSchema(dir);
        await CheckCopyAndState(dir, worker);
        await CheckSuspensions(dir, worker);
        await CheckPublication(dir, worker);
        await CheckRetention(dir, worker);
        await CheckSharedSnapshot(dir, worker);
    }

    private static FeedCatalog NewCatalog(string dir, string name) => new(Path.Combine(dir, name), Upgrade(dir));
    private static CatalogUpgrade Upgrade(string dir) => new(() => new MemoryStream(), Path.Combine(dir, "copies"));
    private static CatalogConfigurationSnapshot Snapshot(string path, bool history = true) =>
        FeedCatalog.ReadBackupSnapshot(path, false, null, CancellationToken.None, history);

    private static void CheckSchema(string dir)
    {
        var catalog = NewCatalog(dir, "schema-new");
        string root = Path.Combine(dir, "schema-migrate");
        var legacy = new FeedCatalog(root);
        var feed = Register(legacy, dir);
        var suspension = new RestoreSuspension(RestoreSuspensionKind.FeedEvidence, feed.Id, Guid.NewGuid());
        Expect("CatalogMarkerUnavailable", () => legacy.AddLocalState(suspension.Operation, [suspension], []));
        Expect("CatalogMarkerUnavailable", () => legacy.ReleaseSuspension(suspension));
        string v14 = FeedCatalog.ContentHash(Snapshot(legacy.DatabasePath));
        var migrated = new FeedCatalog(root, Upgrade(dir));
        foreach (var current in new[] { catalog, migrated })
        {
            That(current.Use(s => s.Strings("SELECT name FROM sqlite_schema WHERE name IN ('RestoreSuspensions','GenerationProtections') ORDER BY name"), false)
                .SequenceEqual(["GenerationProtections", "RestoreSuspensions"]), "v15 tables");
            That(Snapshot(current.DatabasePath) is { CatalogSchema: 15, Local.IsEmpty: true }, "empty v15 state");
        }
        That(FeedCatalog.ContentHash(Snapshot(migrated.DatabasePath)) == v14, "migration changed the empty content fingerprint");

        string[] corruptions = ["DROP TABLE RestoreSuspensions", "DROP TABLE GenerationProtections",
            "ALTER TABLE RestoreSuspensions ADD COLUMN extra TEXT", "ALTER TABLE GenerationProtections ADD COLUMN extra TEXT",
            "CREATE INDEX unexpected ON GenerationProtections(operation)",
            "CREATE TRIGGER unexpected AFTER DELETE ON RestoreSuspensions BEGIN SELECT 1; END"];
        for (int i = 0; i < corruptions.Length; i++)
        {
            var damaged = NewCatalog(dir, "schema-damaged-" + i);
            Write(damaged, corruptions[i]);
            Expect("DamagedCatalog", () => _ = new FeedCatalog(damaged.Root));
            Expect("DamagedCatalog", () => FeedCatalog.Verify(damaged.Root));
            Expect("XmlBackupCatalogIntegrity", () => _ = Snapshot(damaged.DatabasePath));
            Expect("XmlBackupCatalogIntegrity", () => _ = Snapshot(damaged.DatabasePath, history: false));
        }
        Console.WriteLine("PASS v15 initialization, migration, v14 hash equivalence and rejection of altered schema");
    }

    private static async Task CheckCopyAndState(string dir, WorkerClient worker)
    {
        var catalog = NewCatalog(dir, "local-state");
        var feed = Register(catalog, dir);
        await new FeedAcquirer(catalog, worker).AcquireAsync(feed.Id);
        var built = await new FeedIndex(catalog, worker).BuildAsync(feed.Id, Definition);
        var before = Snapshot(catalog.DatabasePath);
        string export = catalog.Export(true);
        var first = new RestoreSuspension(RestoreSuspensionKind.FeedEvidence, feed.Id, Guid.NewGuid());
        var second = first with { Operation = Guid.NewGuid() };
        var third = first with { Kind = RestoreSuspensionKind.PolicyActivation };
        var source = new GenerationProtection(built.Identity.GenerationId, GenerationProtectionReason.Source, first.Operation);
        var mapping = source with { Reason = GenerationProtectionReason.Mapping };
        var other = source with { Operation = second.Operation };

        Expect("RestoreStateItem", () => catalog.AddLocalState(first.Operation, [first], [source with { Generation = Guid.NewGuid() }]));
        Expect("RestoreStateItem", () => catalog.AddLocalState(first.Operation, [first with { Item = Guid.NewGuid() }], []));
        That(Snapshot(catalog.DatabasePath).Marker == before.Marker && catalog.ReadLocalState().IsEmpty, "failed writes changed the catalog");
        catalog.AddLocalState(first.Operation, [first, third], [source, mapping]);
        catalog.AddLocalState(second.Operation, [second], [other]);
        var after = Snapshot(catalog.DatabasePath);
        string hash = FeedCatalog.ContentHash(after);
        That(after.Marker == new CatalogMarker(before.Marker!.Sequence + 2, second.Operation) &&
            hash != FeedCatalog.ContentHash(before) && catalog.Export(true) == export &&
            Snapshot(catalog.DatabasePath, history: false).Local is null, "marker, fingerprint or portable export");

        string copy = Path.Combine(dir, "v15-local-copy.db");
        FeedCatalog.CreateRecoveryCopy(catalog.DatabasePath, copy);
        var identified = catalog.Use(CatalogCopy.Identify, false);
        That(identified == CatalogCopy.Inspect(copy).Identity && identified.Content == hash &&
            Snapshot(copy).Local!.Protections.SequenceEqual(after.Local!.Protections) &&
            Snapshot(copy).Local!.Suspensions.SequenceEqual(after.Local!.Suspensions), "copy omitted local state");

        var reopened = new FeedCatalog(catalog.Root);
        That(reopened.IsFeedSuspended(feed.Id) && reopened.IsGenerationProtected(built.Identity.GenerationId), "reopen lost state");
        reopened.ReleaseSuspension(first);
        reopened.ReleaseProtection(source);
        Expect("RestoreStateMissing", () => reopened.ReleaseSuspension(first));
        Expect("RestoreStateMissing", () => reopened.ReleaseProtection(source));
        var remaining = reopened.ReadLocalState();
        That(remaining.Suspensions.ToHashSet().SetEquals([second, third]) && remaining.Protections.ToHashSet().SetEquals([mapping, other]) &&
            reopened.IsFeedSuspended(feed.Id) && reopened.IsGenerationProtected(built.Identity.GenerationId) &&
            Snapshot(reopened.DatabasePath).Marker == new CatalogMarker(after.Marker!.Sequence + 2, null), "release removed another row");
        reopened.ReleaseSuspension(third);
        reopened.ReleaseSuspension(second);
        reopened.ReleaseProtection(other);
        reopened.ReleaseProtection(mapping);
        That(FeedCatalog.ContentHash(Snapshot(reopened.DatabasePath)) == FeedCatalog.ContentHash(before), "state release did not restore content");
        Console.WriteLine("PASS atomic write, marker, local copy, reopen and release of individual rows");
    }

    private static async Task CheckSuspensions(string dir, WorkerClient worker)
    {
        var catalog = NewCatalog(dir, "suspensions");
        var acquirer = new FeedAcquirer(catalog, worker);
        var index = new FeedIndex(catalog, worker);
        var policy = new UpdatePolicy(Definition, UpdateTrigger.Open | UpdateTrigger.Interval | UpdateTrigger.FileChanged, Automatic: true);
        var cases = new List<(Feed Feed, RestoreSuspension Suspension, GenerationReport Candidate)>();
        foreach (var kind in Enum.GetValues<RestoreSuspensionKind>())
        {
            var feed = Register(catalog, dir, fallback: true);
            var receipt = await acquirer.AcquireAsync(feed.Id);
            var draft = catalog.CreateDraft(feed.Id, new(IndexBench.RowPath, new(), []));
            var candidate = await index.BuildAsync(feed.Id, Definition);
            catalog.SaveUpdatePolicy(feed.Id, policy);
            Guid item = kind switch
            {
                RestoreSuspensionKind.SourceCompletion => feed.Sources[0].Id,
                RestoreSuspensionKind.RevisionConfirmation or RestoreSuspensionKind.EvidenceVerification => draft.RevisionId,
                _ => feed.Id
            };
            var suspension = Suspend(catalog, kind, item);
            var reopened = new FeedCatalog(catalog.Root);
            bool triedSource = false;
            await ExpectAsync("RestoreSuspended", () => acquirer.AcquireAsync(feed.Id, onSource: _ => triedSource = true));
            That(!triedSource && reopened.Load(feed.Id).LastSuccess == receipt, $"{kind} reached a source or replaced its receipt");
            Expect("RestoreSuspended", () => _ = catalog.Success(reopened.Load(feed.Id), receipt, null));
            Expect("RestoreSuspended", () => catalog.ActivateGeneration(candidate.Identity, null));
            await ExpectAsync("RestoreSuspended", () => index.BuildAsync(feed.Id, Definition));
            Expect("RestoreSuspended", () => catalog.RemoveFeed(feed.Id));
            Expect("GenerationInUseOrMissing", () => catalog.DeleteGeneration(candidate.Identity.GenerationId));
            if (kind == RestoreSuspensionKind.SourceCompletion)
                Expect("RestoreSuspended", () => catalog.SaveFeed(feed with { Sources = [feed.Sources[1]] }));
            if (kind is RestoreSuspensionKind.RevisionConfirmation or RestoreSuspensionKind.EvidenceVerification)
                Expect("RestoreSuspended", () => catalog.DiscardEditorDraft(draft.RevisionId));
            cases.Add((feed, suspension, candidate));
        }

        var empty = Register(catalog, dir);
        Suspend(catalog, RestoreSuspensionKind.FeedEvidence, empty.Id);
        Expect("RestoreSuspended", () => catalog.RemoveRegistration(empty.Id, catalog.Load(empty.Id).Revision));
        var independent = Register(catalog, dir);
        var sameId = independent.Sources[0] with { Id = empty.Id };
        catalog.SaveFeed(independent with { Sources = [independent.Sources[0], sameId] });
        catalog.SaveFeed(independent);
        That(catalog.Load(independent.Id).Definition.Sources.Length == 1, "a feed suspension blocked removal of an unrelated source with the same ID");
        var control = Register(catalog, dir);
        catalog.SaveUpdatePolicy(control.Id, policy);
        await using var scheduler = await UpdateScheduler.OpenAsync(catalog.Root, worker);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        while (!catalog.UpdateHistory(control.Id).Any(a => a.State == UpdateState.Current))
            await Task.Delay(50, limit.Token);
        That(scheduler.SignalSourceChange(control.Id, catalog.Load(control.Id).Revision), "control feed has no watcher");
        var runner = new UpdateRunner(catalog, worker);
        foreach (var (feed, suspension, candidate) in cases)
        {
            That(catalog.ReadLocalState().Suspensions.Contains(suspension) && catalog.UpdateHistory(feed.Id).Count == 0 &&
                !scheduler.SignalSourceChange(feed.Id, catalog.Load(feed.Id).Revision), $"{suspension.Kind} did not survive scheduler reopen");
            That(scheduler.Enqueue(new([feed.Id]), UpdateOperation.Automatic).Count == 0, "automatic enqueue accepted a suspended feed");
            foreach (var operation in Enum.GetValues<UpdateOperation>())
            {
                var report = await runner.Run(Guid.NewGuid(), Guid.NewGuid(), feed.Id, operation,
                    _ => throw new Exception("A suspended feed reached a work stage"), CancellationToken.None);
                That(report is { State: UpdateState.Failed, Diagnostic: "RestoreSuspended" } &&
                    catalog.GenerationHistory(feed.Id) is [{ State: "Ready" } status] && status.Identity == candidate.Identity,
                    $"{suspension.Kind} allowed {operation}");
            }
        }
        Console.WriteLine("PASS all five suspension kinds block automatic and manual work and removal after reopen");
    }

    private static async Task CheckPublication(string dir, WorkerClient worker)
    {
        var catalog = NewCatalog(dir, "publication");
        var feed = Register(catalog, dir, fallback: true);
        var acquirer = new FeedAcquirer(catalog, worker);
        var index = new FeedIndex(catalog, worker);
        var initial = await acquirer.AcquireAsync(feed.Id);
        var active = await index.BuildAsync(feed.Id, Definition);
        catalog.ActivateGeneration(active.Identity, null);
        var validator = new Validator(initial.Hash, "https://example.invalid/feed", "example-tag", null);
        initial = catalog.Success(catalog.Load(feed.Id), initial, validator);
        int acquisitions = catalog.AcquisitionHistory(feed.Id).Count;
        catalog.SaveUpdatePolicy(feed.Id, new(Definition));
        var runner = new UpdateRunner(catalog, worker);
        RestoreSuspension? suspension = null;
        async Task<UpdateAttempt> SuspendAt(string stage, UpdateOperation operation) =>
            await runner.Run(Guid.NewGuid(), Guid.NewGuid(), feed.Id, operation, progress =>
            {
                if (progress.Stage == stage && (stage != "Acquisition" || progress.Bytes == initial.Bytes))
                    suspension ??= Suspend(catalog, RestoreSuspensionKind.FeedEvidence, feed.Id);
            }, CancellationToken.None);

        File.WriteAllText(feed.Sources[0].Location, Xml("shared", "modified"));
        // The running acquisition has started staging a changed source, with the same byte count.
        var failed = await SuspendAt("Acquisition", UpdateOperation.IfChanged);
        That(suspension != null && failed is { State: UpdateState.Failed, Diagnostic: "RestoreSuspended" } &&
            catalog.Load(feed.Id).LastSuccess == initial && catalog.Validation(feed.Sources[0].Id) == validator &&
            catalog.AcquisitionHistory(feed.Id).Count == acquisitions && catalog.UpdateHistory(feed.Id)[0].State == UpdateState.Failed,
            "acquisition publication survived the suspension");
        catalog.ReleaseSuspension(suspension!);
        suspension = null;

        failed = await SuspendAt("Analysis", UpdateOperation.Reindex);
        That(suspension != null && failed is { State: UpdateState.Failed, Diagnostic: "RestoreSuspended" } &&
            catalog.Observations(feed.Id).Count == 0, "analysis published an observation after suspension");
        catalog.ReleaseSuspension(suspension!);
        suspension = null;

        failed = await SuspendAt("Activation", UpdateOperation.Reindex);
        That(suspension != null && failed is { State: UpdateState.Failed, Diagnostic: "RestoreSuspended", Candidate: not null } &&
            catalog.ActiveGeneration(feed.Id) == active.Identity.GenerationId &&
            catalog.ReadGeneration(feed.Id, failed.Candidate.Value)?.State == "Ready", "update publication survived the suspension");
        var pending = failed with { Id = Guid.NewGuid(), State = UpdateState.PendingIndex, Candidate = null };
        Expect("RestoreSuspended", () => _ = catalog.Finish(pending, null, CancellationToken.None));
        var stored = catalog.StoreAttempt(failed with { Id = Guid.NewGuid(), State = UpdateState.Review, Diagnostic = "IncompatibleMapping" });
        That(stored is { State: UpdateState.Failed, Diagnostic: "RestoreSuspended" }, "a failed mapping published a review after suspension");
        catalog.SaveFeed(feed with { Sources = [feed.Sources[0] with { Location = feed.Sources[1].Location }, feed.Sources[1]] });
        That(catalog.Validation(feed.Sources[0].Id) == null && catalog.Load(feed.Id).LastSuccess == initial,
            "editing the source must invalidate its validator and preserve the historical receipt");
        catalog.ReleaseSuspension(suspension!);

        var candidate = await index.BuildAsync(feed.Id, Definition);
        var protectedCandidate = Protect(catalog, candidate.Identity, GenerationProtectionReason.Mapping);
        Expect("GenerationProtected", () => catalog.ActivateGeneration(candidate.Identity, active.Identity.GenerationId));
        var review = catalog.StoreAttempt(failed with { Id = Guid.NewGuid(), State = UpdateState.Review, Difference = Severity.Review,
            Candidate = candidate.Identity.GenerationId });
        await ExpectAsync("GenerationProtected", () => catalog.AcceptReviewAsync(review.Id, worker));
        That(catalog.ObserveGeneration(candidate.Identity.GenerationId).Identity == candidate.Identity, "protected history became inaccessible");
        var protectedBase = Protect(catalog, active.Identity, GenerationProtectionReason.RecordKeys);
        await ExpectAsync("BaseChanged", () => index.BuildAsync(feed.Id, Definition, reuseGeneration: active.Identity.GenerationId));
        var previous = catalog.Load(feed.Id);
        var unchanged = new UpdateAttempt(Guid.NewGuid(), feed.Id, UpdateOperation.Check, DateTimeOffset.UtcNow, previous.Revision,
            active.Identity.GenerationId) { Acquisition = previous.LastSuccess!.AcquisitionId, State = UpdateState.Unchanged };
        Expect("GenerationProtected", () => _ = catalog.Finish(unchanged, null, CancellationToken.None));
        var check = await runner.Run(Guid.NewGuid(), Guid.NewGuid(), feed.Id, UpdateOperation.Check, _ => { }, CancellationToken.None);
        That(check.State == UpdateState.PendingIndex, "protected active generation was reused as current evidence");
        catalog.ReleaseProtection(protectedBase);
        catalog.ReleaseProtection(protectedCandidate);

        // Interpose a committed suspension during the first SQLite index batch, after the Building transition.
        var late = new RestoreSuspension(RestoreSuspensionKind.FeedEvidence, feed.Id, Guid.NewGuid());
        Write(catalog, $"""
            CREATE TRIGGER suspend_index AFTER INSERT ON Records BEGIN
                INSERT OR IGNORE INTO RestoreSuspensions VALUES('FeedEvidence','{late.Item:D}','{late.Operation:N}');
            END
            """);
        await ExpectAsync("RestoreSuspended", () => index.BuildAsync(feed.Id, Definition));
        That(catalog.GenerationHistory(feed.Id)[0].State == "Failed", "an interrupted index became Ready");
        Write(catalog, "DROP TRIGGER suspend_index");
        catalog.ReleaseSuspension(late);
        Console.WriteLine("PASS in-flight acquisition and update publication, historical evidence and invalidated activation/reuse");
    }

    private static async Task CheckRetention(string dir, WorkerClient worker)
    {
        var catalog = NewCatalog(dir, "retention");
        var feed = Register(catalog, dir);
        var acquirer = new FeedAcquirer(catalog, worker);
        var index = new FeedIndex(catalog, worker);
        await acquirer.AcquireAsync(feed.Id);
        var origin = await index.BuildAsync(feed.Id, Definition);
        catalog.ActivateGeneration(origin.Identity, null);
        File.WriteAllText(feed.Sources[0].Location, Xml("shared", "second"));
        await acquirer.AcquireAsync(feed.Id);
        var reused = await index.BuildAsync(feed.Id, Definition, reuseGeneration: origin.Identity.GenerationId);
        That(reused.Changes.Unchanged > 0, "fixture did not reuse a body");
        catalog.ActivateGeneration(reused.Identity, origin.Identity.GenerationId);
        File.WriteAllText(feed.Sources[0].Location, Xml("third"));
        await acquirer.AcquireAsync(feed.Id);
        var latest = await index.BuildAsync(feed.Id, Definition);
        catalog.ActivateGeneration(latest.Identity, reused.Identity.GenerationId);
        var discard = await index.BuildAsync(feed.Id, Definition);

        long originKey = catalog.ReadGeneration(feed.Id, origin.Identity.GenerationId)!.Sequence;
        GenerationProtection? protection = null;
        using (catalog.IndexWriterLock())
            Expect("GenerationProtected", () => catalog.DeleteGenerationUnderLock(origin.Identity.GenerationId, onFirstBatchCommitted: () =>
                protection = Protect(catalog, reused.Identity, GenerationProtectionReason.IndexDefinition)));
        That(protection != null && CountPendingBodies() > 0, "fixture did not interrupt origin cleanup with a queued orphan body");
        long pending = CountPendingBodies();
        catalog.DeleteGeneration(discard.Identity.GenerationId);
        That(CountPendingBodies() == pending, "unrelated cleanup collected bodies of the protected origin");
        Expect("GenerationProtected", () => catalog.ClearIndexRows(originKey));
        Expect("GenerationInUseOrMissing", () => catalog.DeleteGeneration(reused.Identity.GenerationId));
        Expect("GenerationProtected", () => catalog.RemoveFeed(feed.Id));
        using (var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10))) catalog.RecoverIndex(limit.Token);
        var result = await catalog.MaintainAsync(feed.Id, ImmediateRetention, acquirer, CancellationToken.None);
        long reusedKey = catalog.ReadGeneration(feed.Id, reused.Identity.GenerationId)!.Sequence;
        That(result is { Generations: 0, Snapshots: 0 } && State(origin) == "Deleting" && State(reused) == "Retired" &&
            File.Exists(Cached(catalog, origin.Identity.Hash)) && File.Exists(Cached(catalog, reused.Identity.Hash)) &&
            catalog.Use(s => FeedCatalog.HasIndex(s, reusedKey, CancellationToken.None), false), "retention or recovery damaged the index or snapshots");

        catalog.ReleaseProtection(protection!);
        catalog.RecoverIndex();
        result = await catalog.MaintainAsync(feed.Id, ImmediateRetention, acquirer, CancellationToken.None);
        That(State(origin) == "Deleted" && State(reused) == "Deleted" && CountPendingBodies() == 0 && result.Snapshots == 2 &&
            !File.Exists(Cached(catalog, origin.Identity.Hash)) && !File.Exists(Cached(catalog, reused.Identity.Hash)), "release did not resume cleanup");
        Console.WriteLine("PASS retention, interrupted deletion, protected origins, orphaned bodies and snapshots");

        long CountPendingBodies() => catalog.Use(s => (long)s.One("SELECT count(*) FROM UnusedBodies WHERE g=$p0", originKey)!, false);
        string? State(GenerationReport generation) => catalog.ReadGeneration(feed.Id, generation.Identity.GenerationId)?.State;
    }

    private static async Task CheckSharedSnapshot(string dir, WorkerClient worker)
    {
        var catalog = NewCatalog(dir, "shared-snapshot");
        var suspended = Register(catalog, dir);
        var other = Register(catalog, dir);
        var acquirer = new FeedAcquirer(catalog, worker);
        var old = await acquirer.AcquireAsync(suspended.Id);
        That((await acquirer.AcquireAsync(other.Id)).Hash == old.Hash, "fixture does not share a snapshot");
        foreach (var feed in new[] { suspended, other })
        {
            File.WriteAllText(feed.Sources[0].Location, Xml("new"));
            await acquirer.AcquireAsync(feed.Id);
        }
        var suspension = Suspend(catalog, RestoreSuspensionKind.FeedEvidence, suspended.Id);
        var result = await catalog.MaintainAsync(other.Id, ImmediateRetention, acquirer, CancellationToken.None);
        That(result.Snapshots == 0 && File.Exists(Cached(catalog, old.Hash)), "another feed deleted a suspended feed's shared snapshot");
        catalog.ReleaseSuspension(suspension);

        Write(catalog, $"""
            CREATE TRIGGER suspend_snapshot AFTER UPDATE OF state ON SnapshotFiles
            WHEN NEW.state='Deleting' AND NEW.hash='{old.Hash}' BEGIN
                INSERT INTO RestoreSuspensions VALUES('FeedEvidence','{suspension.Item:D}','{suspension.Operation:N}');
            END
            """);
        result = await catalog.MaintainAsync(other.Id, ImmediateRetention, acquirer, CancellationToken.None);
        That(result.Snapshots == 0 && File.Exists(Cached(catalog, old.Hash)) &&
            Equals(catalog.Use(s => s.One("SELECT state FROM SnapshotFiles WHERE hash=$p0", old.Hash), false), "Available"),
            "snapshot lost availability when the protection arrived during deletion");
        Write(catalog, "DROP TRIGGER suspend_snapshot");
        catalog.ReleaseSuspension(suspension);
        result = await catalog.MaintainAsync(other.Id, ImmediateRetention, acquirer, CancellationToken.None);
        That(result.Snapshots == 1 && !File.Exists(Cached(catalog, old.Hash)), "shared snapshot is still held after release");
        Console.WriteLine("PASS suspended acquisitions retain snapshots shared with another feed");
    }

    private static Feed Register(FeedCatalog catalog, string dir, bool fallback = false)
    {
        Source SourceFile()
        {
            var id = Guid.NewGuid();
            string path = Path.Combine(dir, id.ToString("N") + ".xml");
            File.WriteAllText(path, Xml("shared", "original"));
            return new(id, SourceKind.File, path);
        }
        var feed = new Feed(Guid.NewGuid(), "Synthetic feed", fallback ? [SourceFile(), SourceFile()] : [SourceFile()], [], Fallback: fallback);
        catalog.SaveFeed(feed);
        return feed;
    }

    private static string Xml(params string[] values) => "<feed>" + string.Concat(values.Select(v => $"<r><v>{v}</v></r>")) + "</feed>";
    private static string Cached(FeedCatalog catalog, string hash) => Path.Combine(catalog.Root, "snapshots", hash + ".xml");
    private static RestoreSuspension Suspend(FeedCatalog catalog, RestoreSuspensionKind kind, Guid item)
    {
        var row = new RestoreSuspension(kind, item, Guid.NewGuid());
        catalog.AddLocalState(row.Operation, [row], []);
        return row;
    }
    private static GenerationProtection Protect(FeedCatalog catalog, GenerationIdentity identity, GenerationProtectionReason reason)
    {
        var row = new GenerationProtection(identity.GenerationId, reason, Guid.NewGuid());
        catalog.AddLocalState(row.Operation, [], [row]);
        return row;
    }
    private static void Write(FeedCatalog catalog, string sql) => catalog.Use(s => { s.Exec(sql); return true; });
    private static void Expect(string code, Action action)
    {
        try { action(); }
        catch (Exception error) when (error.Message == code) { return; }
        throw new InvalidOperationException("Expected " + code);
    }
    private static async Task ExpectAsync(string code, Func<Task> action)
    {
        try { await action(); }
        catch (Exception error) when (error.Message == code) { return; }
        throw new InvalidOperationException("Expected " + code);
    }
}
