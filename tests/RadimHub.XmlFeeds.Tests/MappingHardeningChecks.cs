using System.Text.Json;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;

internal static class MappingHardeningChecks
{
    private const string Row = "/Element:0:4:feed/Element:0:1:r";

    internal static async Task Run(string root, WorkerClient worker)
    {
        var catalog = new FeedCatalog(Path.Combine(root, "catalog"));
        var mapper = new FeedMapping(catalog, worker);
        var acquirer = new FeedAcquirer(catalog, worker);
        var index = new FeedIndex(catalog, worker);
        string file = Path.Combine(root, "demo.xml");
        var feed = new Feed(Guid.NewGuid(), "Ukázka", [new(Guid.NewGuid(), SourceKind.File, file)], []);
        catalog.SaveFeed(feed);
        await File.WriteAllTextAsync(file, $"<feed><r code='0001'><v>{new string('ž', 300)}</v><alt>alt</alt><bad>text</bad></r><r code='0002'><v>short</v><alt>other</alt></r></feed>");
        var acquired = await acquirer.AcquireAsync(feed.Id);
        var snapshot = acquired.AcquisitionId!.Value;
        var structure = await mapper.ProfileSnapshotAsync(feed.Id, snapshot);

        var group = new SemanticGroup(Guid.NewGuid(), "Pokusná pole", 0);
        var fields = Enumerable.Range(0, MappingRules.MaxFields + 1).Select(i =>
            new SemanticField(Guid.NewGuid(), group.Id, $"test_{i}", $"Pole {i}", "", "test",
                Interpretation.Text, "", false, false, [], i)).ToArray();
        catalog.ImportSemanticSchema(JsonSerializer.Serialize(new SemanticSchema(1, [group], fields)));
        var bindings = fields.Select((f, i) => new MappingField(f.Id, f.Name, i == 0 ? "@code" : "v",
            f.Category, Policy: Multiplicity.First)).ToArray();
        var plan = new MappingPlan(Row, new(), bindings[..MappingRules.MaxFields]);
        var keys = new[] { fields[0].Id };

        MappingRevision? signed = null;
        foreach (int count in new[] { 32, 39, MappingRules.MaxFields })
        {
            var selected = plan with { Fields = plan.Fields[..count] };
            var draft = catalog.SaveEditorDraft(feed.Id, null, selected, keys);
            var preview = await mapper.PreviewEditorAsync(feed.Id, snapshot, structure.Id, selected, keys, [1, 2]);
            That(preview.Proof?.Ordinals.SequenceEqual([1L, 2L]) == true && preview.Records.All(r => r.Record.Fields.Length == count) &&
                preview.Records[0].Record.Fields[0].Original.SequenceEqual(["0001"]), $"worker preview with {count} fields");
            if (count == MappingRules.MaxFields)
                That(MappingWire.Encode(preview.Records[0].Record).Length > 16384, "wide record crosses IPC fragment boundary");
            signed = catalog.ConfirmEditorDraft(draft.RevisionId, snapshot, structure.Id, preview.Proof);
            var json = catalog.ExportMappingConfiguration(signed.RevisionId);
            That(catalog.ReadMappingConfiguration(json).Plan.Fields.SequenceEqual(selected.Fields), $"JSON with {count} fields");
        }
        await Reject("MappingPlan", () => Task.Run(() => catalog.SaveEditorDraft(feed.Id, null, plan with { Fields = bindings }, keys)));
        await Reject("MappingPlan", () => mapper.PreviewEditorAsync(feed.Id, snapshot, structure.Id, plan with
        {
            Namespaces = Enumerable.Range(0, MappingRules.MaxNamespaces + 1).ToDictionary(i => $"n{i}", i => $"urn:test:{i}")
        }, keys, [1]));
        var definition = new IndexDefinition(IndexMode.Semantic, RevisionId: signed!.RevisionId, Fields: plan.Fields.Select(f => f.FieldId).ToArray(), KeyFields: keys);
        var generation = await index.BuildAsync(feed.Id, definition);
        That(generation.Extraction.Records == 2 && generation.Extraction.Values == 4 * MappingRules.MaxFields, "128-field semantic field projection");
        catalog.ActivateGeneration(generation.Identity, null);
        var unchanged = await index.BuildAsync(feed.Id, definition, reuseGeneration: generation.Identity.GenerationId);
        That(unchanged.Changes.Unchanged == 2 && unchanged.Changes.WrittenValues == 0, "incremental body reuse with wide mapping");
        var selective = await index.BuildAsync(feed.Id, new(IndexMode.Selective, Row,
            ["/Element:0:4:feed/Element:0:1:r/Element:0:1:v", "/Element:0:4:feed/Element:0:1:r/Attribute:0:4:code"]));
        That(selective.Extraction.Values == 4, "selective paths keep their independent limits");
        Console.WriteLine("PASS 32, 39, 128 fields through preview/JSON, 129 rejected, 128-field semantic index and incremental reuse, selective mode");

        var tooLong = plan with { Fields = [bindings[1] with { ValueLimit = 32 }] };
        await Reject("MappedValueLimit", () => mapper.PreviewEditorAsync(feed.Id, snapshot, structure.Id, tooLong, [], [1]));
        var oversizedRequest = plan with { Fields = plan.Fields.Select(f => f with { Name = new string('ž', 256) }).ToArray() };
        await Reject("InvalidConfiguration", () => Task.Run(() => catalog.SaveEditorDraft(feed.Id, null, oversizedRequest, [])));
        await Reject("RequestBudget", () => mapper.PreviewSnapshotAsync(feed.Id, snapshot, oversizedRequest, [1]));
        var many = plan with { Fields = plan.Fields.Select(f => f with { Selector = "v", Transforms = [new(TransformKind.Replace, "ž", "žžž")] }).ToArray() };
        await Reject("MappedRecordLimit", () => mapper.PreviewEditorAsync(feed.Id, snapshot, structure.Id, many, [], [1]));
        var legacy = catalog.CreateDraft(feed.Id, plan with
        {
            Fields = plan.Fields.Select(f => f with { FieldId = Guid.NewGuid(), Selector = "absent", Required = true, Minimum = 1 }).ToArray()
        });
        legacy = catalog.Confirm(legacy.RevisionId, structure.Id, Row);
        try
        {
            await index.BuildAsync(feed.Id, new(IndexMode.Semantic, RevisionId: legacy.RevisionId));
            throw new InvalidOperationException("Expected mapping diagnostics");
        }
        catch (IndexMappingException e)
        {
            That(e.FieldIssues.Count == 2 * MappingRules.MaxFields, "worker returns all 256 issues, with original codes");
        }
        Console.WriteLine("PASS unchanged request/value/record budgets, fragmented response and 256 structured index diagnostics");

        await Archived(catalog, group);
        await Proofs(catalog, mapper, acquirer, feed, file, snapshot, structure, plan, generation, signed);
    }

    private static async Task Archived(FeedCatalog catalog, SemanticGroup group)
    {
        var old = new SemanticField(Guid.NewGuid(), group.Id, "historical", "Historická definice", "", "test",
            Interpretation.Text, "", false, false, [], 0, Archived: true);
        var next = old with { Id = Guid.NewGuid(), Previous = old.Id, Multiple = true, Archived = false };
        var import = new SemanticSchema(1, [group], [old, next]);
        catalog.ImportSemanticSchema(JsonSerializer.Serialize(import));
        That(catalog.ReadSemanticUses(old.Id).Length == 0, "archived predecessor without mapping dependencies");
        foreach (var changed in new[]
        {
            old with { Type = Interpretation.Number }, old with { Category = "other" }, old with { Unit = "kg" },
            old with { Required = true }, old with { Multiple = true }
        })
        {
            await Reject("SemanticArchived", () => Task.Run(() => catalog.SaveSemanticField(changed, createRevision: true)));
            await Reject("SemanticConflict", () => Task.Run(() =>
                catalog.ImportSemanticSchema(JsonSerializer.Serialize(import with { Fields = [changed, next] }), replacePresentation: true)));
        }
        await Reject("SemanticInUse", () => Task.Run(() => catalog.ArchiveOrRemoveSemanticField(old.Id, false)));
        await Reject("SemanticConflict", () => Task.Run(() => catalog.ImportSemanticSchema(
            JsonSerializer.Serialize(import with { Fields = [old, next with { Previous = null }] }), replacePresentation: true)));
        await Reject("SemanticConflict", () => Task.Run(() => catalog.ImportSemanticSchema(
            JsonSerializer.Serialize(import with { Fields = [old with { Previous = next.Id }, next with { Archived = true }] }),
            replacePresentation: true)));
        var renamed = catalog.SaveSemanticField(old with { Name = "Historický název", Description = "Popis" });
        catalog.ImportSemanticSchema(JsonSerializer.Serialize(import with { Fields = [renamed with { Name = "Název po importu" }, next] }),
            replacePresentation: true);
        var saved = catalog.ReadSemanticSchema().Fields.Single(f => f.Id == old.Id);
        That(saved.Name == "Název po importu" && saved.SameMeaning(old) && saved.Archived && saved.Previous == old.Previous, "presentation only");
        Console.WriteLine("PASS archived meaning immutable without mapping dependencies, predecessor and import protected, presentation preserved");
    }

    private static async Task Proofs(FeedCatalog catalog, FeedMapping mapper, FeedAcquirer acquirer, Feed feed, string file,
        Guid snapshot, StructureSnapshot profile, MappingPlan large, GenerationReport active, MappingRevision historical)
    {
        var plan = large with { Fields = large.Fields[..2] };
        var keys = plan.Fields.Select(f => f.FieldId).ToArray();
        var draft = catalog.SaveEditorDraft(feed.Id, null, plan, keys);
        var preview = await mapper.PreviewEditorAsync(feed.Id, snapshot, profile.Id, plan, keys, [1, 2]);
        That(preview.Proof != null, "valid preview evidence");
        await Reject("MappingPreviewRequired", () => Task.Run(() => catalog.ConfirmEditorDraft(draft.RevisionId, snapshot, profile.Id, null)));
        await Reject("MappingPreviewRequired", () => Task.Run(() => catalog.Confirm(draft.RevisionId, profile.Id, Row)));

        var repeat = await acquirer.AcquireAsync(feed.Id);
        That(repeat.Hash == profile.Hash && repeat.AcquisitionId != snapshot, "same content distinct acquisition");
        await Reject("MappingPreviewMismatch", () => Task.Run(() =>
            catalog.ConfirmEditorDraft(draft.RevisionId, repeat.AcquisitionId!.Value, profile.Id, preview.Proof)));
        var foreign = new Feed(Guid.NewGuid(), "Jiný feed", [new(Guid.NewGuid(), SourceKind.File, file)], []);
        catalog.SaveFeed(foreign);
        var foreignSnapshot = (await acquirer.AcquireAsync(foreign.Id)).AcquisitionId!.Value;
        var foreignStructure = await mapper.ProfileSnapshotAsync(foreign.Id, foreignSnapshot);
        var foreignDraft = catalog.SaveEditorDraft(foreign.Id, null, plan, keys);
        await Reject("MappingPreviewMismatch", () => Task.Run(() =>
            catalog.ConfirmEditorDraft(foreignDraft.RevisionId, foreignSnapshot, foreignStructure.Id, preview.Proof)));
        await Reject("MappingPreviewMismatch", () => Task.Run(() =>
            catalog.ConfirmEditorDraft(draft.RevisionId, snapshot, foreignStructure.Id, preview.Proof)));

        var selector = plan with { Fields = [plan.Fields[0], plan.Fields[1] with { Selector = "alt" }] };
        var transform = plan with { Fields = [plan.Fields[0], plan.Fields[1] with { Transforms = [new(TransformKind.Trim)] }] };
        var namespaces = plan with { Namespaces = new() { ["test"] = "urn:changed" } };
        foreach (var (changedPlan, changedKeys) in new[] { (selector, keys), (transform, keys), (namespaces, keys), (plan, keys.Reverse().ToArray()) })
        {
            catalog.SaveEditorDraft(feed.Id, draft.RevisionId, changedPlan, changedKeys);
            await Reject("MappingPreviewMismatch", () => Task.Run(() =>
                catalog.ConfirmEditorDraft(draft.RevisionId, snapshot, profile.Id, preview.Proof)));
        }
        catalog.SaveEditorDraft(feed.Id, draft.RevisionId, plan, keys);
        var incomplete = await mapper.PreviewEditorAsync(feed.Id, snapshot, profile.Id, plan, keys, [1, 3]);
        That(!incomplete.Complete && incomplete.Records.Count == 1 && incomplete.Proof == null, "incomplete");
        var invalid = await mapper.PreviewEditorAsync(feed.Id, snapshot, profile.Id, plan with
        {
            Fields = [plan.Fields[0], plan.Fields[1] with { Selector = "bad", Required = true, Transforms = [new(TransformKind.Number)] }]
        }, keys, [1, 2]);
        That(invalid.Complete && invalid.Proof == null && invalid.KeyIssues.Count == 1 && invalid.Records[0].Record.Fields[1].Issues.Length > 0,
            "failed diagnostics and missing key");
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        await Fails<OperationCanceledException>(() => mapper.PreviewEditorAsync(feed.Id, snapshot, profile.Id, plan, keys, [1], canceled.Token));
        using var inProgress = new CancellationTokenSource();
        var running = mapper.PreviewEditorAsync(feed.Id, snapshot, profile.Id, plan, keys, [1, 2], inProgress.Token);
        inProgress.Cancel();
        await Fails<OperationCanceledException>(() => running);
        await Fails<OperationCanceledException>(() => Task.Run(() =>
            catalog.ConfirmEditorDraft(draft.RevisionId, snapshot, profile.Id, preview.Proof, canceled.Token)));

        var definition = catalog.ReadSemanticSchema().Fields.Single(f => f.Id == keys[0]);
        catalog.SaveSemanticField(definition with { Unit = "ks" }, createRevision: true);
        await Reject("MappingPreviewMismatch", () => Task.Run(() =>
            catalog.ConfirmEditorDraft(draft.RevisionId, snapshot, profile.Id, preview.Proof)));
        var fresh = await mapper.PreviewEditorAsync(feed.Id, snapshot, profile.Id, plan, keys, [1, 2]);
        var archived = catalog.ReadSemanticSchema().Fields.Single(f => f.Id == definition.Id);
        catalog.SaveSemanticField(archived with { Name = "Změna prezentace" });
        using var start = new Barrier(2);
        var save = Task.Run(() =>
        {
            start.SignalAndWait();
            return catalog.SaveEditorDraft(feed.Id, draft.RevisionId, selector, keys);
        });
        var confirm = Task.Run(() =>
        {
            start.SignalAndWait();
            try { return catalog.ConfirmEditorDraft(draft.RevisionId, snapshot, profile.Id, fresh.Proof); }
            catch (InvalidDataException e) when (e.Message == "MappingPreviewMismatch") { return null; }
        });
        await Task.WhenAll((Task)save, confirm);
        if (confirm.Result is { } won)
        {
            That(won.Plan.Fields[1].Selector == "v" && save.Result.RevisionId != won.RevisionId &&
                catalog.LoadRevision(won.RevisionId).Plan.Fields[1].Selector == "v", "winning confirmation remains immutable");
        }
        else That(save.Result.RevisionId == draft.RevisionId && catalog.LoadRevision(draft.RevisionId).Confirmed == null,
            "winning edit blocks old proof");
        var edited = await mapper.PreviewEditorAsync(feed.Id, snapshot, profile.Id, selector, keys, [1, 2]);
        var confirmed = catalog.ConfirmEditorDraft(save.Result.RevisionId, snapshot, profile.Id, edited.Proof);
        That(confirmed.Confirmed != null && catalog.ActiveGeneration(feed.Id) == active.Identity.GenerationId &&
            catalog.LoadRevision(historical.RevisionId).Confirmed == historical.Confirmed, "confirmation preserves active index/history");

        await File.WriteAllTextAsync(file, "<feed><r code='same'><v>1</v></r><r code='same'><v>2</v></r></feed>");
        var newer = (await acquirer.AcquireAsync(feed.Id)).AcquisitionId!.Value;
        var newerProfile = await mapper.ProfileSnapshotAsync(feed.Id, newer);
        var duplicate = await mapper.PreviewEditorAsync(feed.Id, newer, newerProfile.Id, plan, [keys[0]], [1, 2]);
        That(duplicate.Proof == null && duplicate.KeyIssues.Single() == new PreviewKeyIssue(2, 1), "duplicate original key");
        await Reject("MappingPreviewMismatch", () => Task.Run(() => catalog.ConfirmEditorDraft(
            catalog.SaveEditorDraft(feed.Id, null, plan, keys).RevisionId, newer, newerProfile.Id, fresh.Proof)));
        Console.WriteLine("PASS backend preview proof, input/structure/semantic and key binding, diagnostic/refusal cases, concurrent save/confirm and preserved generations");
    }

    private static async Task Reject(string code, Func<Task> action)
    {
        try { await action(); }
        catch (Exception error) when (error.Message == code) { return; }
        throw new InvalidOperationException("Expected " + code);
    }
}
