using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;

internal static class H3IndexChecks
{
    internal static async Task Run(string root, WorkerClient worker)
    {
        string xml = Path.Combine(root, "fixture.xml");
        string longText = new('x', 46_000);
        const string ean = "8591000000002";
        await File.WriteAllTextAsync(xml, $"<feed><r><EAN>8591000000001</EAN><description>Krátký</description></r>" +
            $"<r><EAN>{ean}</EAN><description>{longText}</description></r></feed>");
        await using var scheduler = await UpdateScheduler.OpenAsync(Path.Combine(root, "catalog"), worker);
        var catalog = scheduler.Catalog;
        var feed = new Feed(Guid.NewGuid(), "Ukázkový feed", [new(Guid.NewGuid(), SourceKind.File, xml)], []);
        catalog.SaveFeed(feed);
        var scope = new FeedScope([feed.Id]);
        Task<UpdateAttempt> Run(UpdateOperation operation) => scheduler.Enqueue(scope, operation).Single().Completion;
        var structural = await Run(UpdateOperation.IfChanged);
        That(structural.State == UpdateState.Current && structural.ResultGeneration != null && structural.Acquisition != null,
            "structural snapshot activated");
        var snapshot = structural.Acquisition!.Value;
        var mapper = scheduler.CreateMapping();
        var structure = await mapper.ProfileSnapshotAsync(feed.Id, snapshot);
        var schema = catalog.PrepareSemanticSchema();
        var id = Binding("gtin", "EAN");
        var description = Binding("description", "description");
        var plan = new MappingPlan("/Element:0:4:feed/Element:0:1:r", new(), [id, description]);
        var original = await Confirm(plan, null, 1);
        catalog.SaveUpdatePolicy(feed.Id, new(new(IndexMode.Semantic, RevisionId: original.RevisionId)));
        var failed = await Run(UpdateOperation.Reindex);
        var stored = catalog.UpdateHistory(feed.Id).Single(a => a.Id == failed.Id);
        That(failed.State == UpdateState.Failed && stored.Diagnostic == "MappedValueLimit" &&
            stored.FailurePhase == UpdateFailurePhase.Mapping && stored.ExceptionType == nameof(MappedValueOverflowException) &&
            stored.Overflow?.Single().FieldId == description.FieldId &&
            stored.Mapping == original.RevisionId && stored.Acquisition == snapshot &&
            stored.ResultGeneration == structural.ResultGeneration && catalog.ActiveGeneration(feed.Id) == structural.ResultGeneration,
            "the per-binding limit is audited and keeps the previous generation");
        That(UpdateDiagnostics.SafeCode("https://example.test/?secret=protected") == null &&
            UpdateRunner.Reason(new InvalidOperationException("password=protected")) == "Unexpected" &&
            UpdateDiagnostics.SafeCode("Sqlite19") == "Sqlite19", "only known diagnostic codes are exposed");

        var adjusted = plan with { Fields = [id, description with { ValueLimit = MappingRules.MaximumValueCharacters }] };
        var confirmed = await Confirm(adjusted, original.RevisionId, 2);
        That(catalog.LoadRevision(original.RevisionId).Plan.Fields[1].ValueLimit == description.ValueLimit,
            "confirmed history keeps its original binding limit");
        catalog.SaveUpdatePolicy(feed.Id, new(new(IndexMode.Semantic, RevisionId: confirmed.RevisionId)));
        var updated = await Run(UpdateOperation.Reindex);
        That(updated.State == UpdateState.Current && updated.ResultGeneration != structural.ResultGeneration &&
            updated.Acquisition == snapshot && updated.Hash == structural.Hash &&
            catalog.ReadGeneration(feed.Id, updated.ResultGeneration!.Value)?.Records == 2,
            "semantic activation reuses the unchanged verified snapshot");
        using var search = catalog.OpenSearch(scope, new(Fields: [id.FieldId], Interpreted: true));
        var hit = search.Query(ean).Next().Single();
        That(search.RecordValues(new(hit.Identity, hit.Ordinal)).Rows.Any(v =>
            v.Field == description.FieldId && v.Interpreted && v.Text == longText), "EAN lookup and full description are available");
        Console.WriteLine("PASS bounded long mapped value, safe persisted diagnostic, semantic activation and EAN lookup");

        MappingField Binding(string key, string selector)
        {
            var field = schema.Fields.Single(f => f.Key == key);
            return new(field.Id, field.Name, selector, field.Category, Policy: Multiplicity.First);
        }

        async Task<MappingRevision> Confirm(MappingPlan configuration, Guid? previous, long occurrence)
        {
            var keys = new[] { id.FieldId };
            var preview = await mapper.PreviewEditorAsync(feed.Id, snapshot, structure.Id, configuration, keys, [occurrence]);
            var draft = catalog.SaveEditorDraft(feed.Id, previous, configuration, keys);
            return catalog.ConfirmEditorDraft(draft.RevisionId, snapshot, structure.Id, preview.Proof);
        }
    }
}
