using System.Security.Cryptography;
using System.Text.Json;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;

internal static class MappingEditorChecks
{
    private const string Item = "/Element:0:4:feed/Element:8:urn:test4:item";

    internal static async Task Run(string root, WorkerClient worker)
    {
        string file = Path.Combine(root, "synthetic.xml");
        await File.WriteAllTextAsync(file, Xml("name"));
        var original = new FeedCatalog(Path.Combine(root, "catalog"));
        var feed = Guid.NewGuid();
        var group = new FeedGroup(Guid.NewGuid(), "Testovací skupina");
        original.SaveGroup(group);
        original.SaveFeed(new(feed, "Syntetický feed", [new(Guid.NewGuid(), SourceKind.File, file)], [group.Id]));
        var acquirer = new FeedAcquirer(original, worker);
        var receipt = await acquirer.AcquireAsync(feed);
        var mapper = new FeedMapping(original, worker);
        var first = await mapper.ProfileAsync(feed);
        var legacyId = Guid.NewGuid();
        var legacyPlan = new MappingPlan(Item, new() { ["p"] = "urn:test" }, [new(legacyId, "C1 pole", "@code")]);
        var legacy = original.CreateDraft(feed, legacyPlan);
        legacy = original.Confirm(legacy.RevisionId, first.Id, Item);
        var g = await new FeedIndex(original, worker).BuildAsync(feed, new(IndexMode.Semantic, RevisionId: legacy.RevisionId));
        original.ActivateGeneration(g.Identity, null);
        original.Use(s =>
        {
            s.Exec(MappingChecks.DropSemanticTables);
            s.Exec(MappingChecks.DropProductParameterColumns+"ALTER TABLE IndexedValues DROP COLUMN unit; CREATE TABLE MappingRecordKeys(conflict); PRAGMA user_version=6");
            return true;
        });
        await Fails<Microsoft.Data.Sqlite.SqliteException>(() => Task.Run(() => new FeedCatalog(original.Root)));
        That(original.Use(s => Equals(s.One("PRAGMA user_version"), 6L) &&
            s.One("SELECT name FROM sqlite_master WHERE name='SemanticSchemaGroups'") == null, false), "v7 migration rollback");
        original.Use(s => { s.Exec("DROP TABLE MappingRecordKeys"); return true; });
        var catalog = new FeedCatalog(original.Root);
        That(catalog.Load(feed).LastSuccess?.Hash == receipt.Hash && catalog.ActiveGeneration(feed) == g.Identity.GenerationId &&
            catalog.LoadRevision(legacy.RevisionId).Plan.Fields.Single().FieldId == legacyId &&
            catalog.MappingStructures(feed).Single().Id == first.Id && catalog.LoadGroups().Contains(group), "v7 preserves catalog");
        Console.WriteLine("PASS atomic v6 → v7 rollback and preserved feed, acquisition, C1 GUID, structure and active index");

        That(!catalog.ReadSemanticSchema().ProductOffered && catalog.ReadSemanticSchema().Fields.Length == 0, "untouched schema");
        var schema = catalog.PrepareSemanticSchema();
        That(schema.Fields.Length == 40 && schema.Groups.Length == 11 && schema.Fields.Single(f => f.Key == "gtin").Type == Interpretation.Text &&
            schema.Fields.Single(f => f.Key == "gallery").Multiple && schema.Fields.Single(f => f.Key == "net_weight").Unit == "kg", "seed data");
        That(new FeedCatalog(catalog.Root).PrepareSemanticSchema().Fields.Select(f => f.Id).SequenceEqual(schema.Fields.Select(f => f.Id)), "stable seed");
        var gtin = schema.Fields.Single(f => f.Key == "gtin");
        var name = schema.Fields.Single(f => f.Key == "name");
        var gallery = schema.Fields.Single(f => f.Key == "gallery");
        var lab = new SemanticGroup(Guid.NewGuid(), "Ověření", schema.Groups.Length);
        catalog.SaveSemanticGroup(lab);
        catalog.MoveSemanticItem(lab.Id, true, -1);
        That(catalog.ReadSemanticSchema().Groups[^2].Id == lab.Id, "group order");
        catalog.SaveSemanticField(name with { Group = lab.Id });
        catalog.MoveSemanticItem(name.Id, false, -1);
        var custom = catalog.SaveSemanticField(new(Guid.NewGuid(), lab.Id, "selected_param", "Vybraný parametr",
            "", "parameter", Interpretation.Text, "", false, false, ["param"], 2));
        var junk = catalog.SaveSemanticField(custom with { Id = Guid.NewGuid(), Key = "unused" });
        catalog.ArchiveOrRemoveSemanticField(junk.Id, false);
        That(catalog.ReadSemanticSchema().Fields.All(f => f.Id != junk.Id), "remove unused");

        mapper = new(catalog, worker);
        var plan = new MappingPlan(Item, new() { ["p"] = "urn:test" },
        [
            new(gtin.Id, gtin.Name, "@code", gtin.Category, Policy: Multiplicity.First),
            new(name.Id, name.Name, "p:name", name.Category, Policy: Multiplicity.First, Transforms: [new(TransformKind.Trim), new(TransformKind.Upper)]),
            new(gallery.Id, gallery.Name, "p:images/p:image", gallery.Category),
            new(custom.Id, custom.Name, "p:param[p:key='Barva']/p:value[last()]", custom.Category, Policy: Multiplicity.Last)
        ]);
        var keys = new[] { gtin.Id, name.Id };
        var draft = catalog.SaveEditorDraft(feed, null, plan, keys);
        That(catalog.ReadMappingFeeds().Single().Drafts == 1 && catalog.GetUpdatePolicy(feed).Definition.Mode == IndexMode.Structural, "draft does not set policy");
        var preview = await mapper.PreviewEditorAsync(feed, receipt.AcquisitionId!.Value, first.Id, plan, keys, [2]);
        var record = preview.Records.Single().Record;
        That(record.Occurrence == 2 && record.Fields[0].Interpreted.SequenceEqual(["000002"]) &&
            record.Fields[1].Original.SequenceEqual(["  lampa 2  "]) && record.Fields[1].Interpreted.SequenceEqual(["LAMPA 2"]) &&
            record.Fields[2].Interpreted.SequenceEqual(["první", "druhá"]) &&
            record.Fields[3].Interpreted.SequenceEqual(["Jantarová"]) && record.Fields.All(f => f.Issues.Length == 0), "worker mapping");
        var signed = catalog.ConfirmEditorDraft(draft.RevisionId, receipt.AcquisitionId.Value, first.Id, preview.Proof);
        That(catalog.ActiveGeneration(feed) == g.Identity.GenerationId && catalog.GetUpdatePolicy(feed).Definition.Mode == IndexMode.Structural &&
            signed.Evidence?.Hash == receipt.Hash, "confirm freezes evidence and preserves active index");
        catalog.ConfigureSemanticIndex(signed.RevisionId);
        var index = catalog.GetUpdatePolicy(feed).Definition;
        That(index.RevisionId == signed.RevisionId && index.KeyFields!.SequenceEqual(keys) &&
            catalog.ActiveGeneration(feed) == g.Identity.GenerationId, "explicit policy and ordered composite key");
        var signedGeneration = await new FeedIndex(catalog, worker).BuildAsync(feed, index);
        catalog.ActivateGeneration(signedGeneration.Identity, g.Identity.GenerationId);
        catalog.SaveSemanticField(name with { Name = "Obchodní název", Group = lab.Id });
        That(catalog.ReadSemanticUses(name.Id).Single().ActiveGeneration == signedGeneration.Identity.GenerationId, "dependent active index");
        That(catalog.LoadRevision(signed.RevisionId).Plan.Fields[1].Name == name.Name, "presentation rename preserves frozen plan");
        await Fails<InvalidDataException>(() => Task.Run(() => catalog.SaveSemanticField(name with { Multiple = true })));
        await Fails<InvalidDataException>(() => Task.Run(() => catalog.ArchiveOrRemoveSemanticField(name.Id, false)));
        var next = catalog.SaveSemanticField(name with { Multiple = true, Group = lab.Id }, createRevision: true);
        That(next.Id != name.Id && next.Previous == name.Id && catalog.ReadSemanticSchema().Fields.Single(f => f.Id == name.Id).Archived &&
            catalog.ReadSemanticUses(next.Id).Length == 0 && catalog.ActiveGeneration(feed) == signedGeneration.Identity.GenerationId,
            "meaning fork preserves original mapping/index");
        await Fails<InvalidOperationException>(() => Task.Run(() => catalog.DiscardEditorDraft(signed.RevisionId)));
        var copy = catalog.SaveEditorDraft(feed, signed.RevisionId, plan, keys);
        That(copy.ProfileId == signed.ProfileId && copy.RevisionId != signed.RevisionId && copy.Number == signed.Number + 1, "new revision");
        catalog.DiscardEditorDraft(copy.RevisionId);
        Console.WriteLine("PASS shared schema and dependencies, stable rename, immutable confirmed revisions, composite key, read-only worker preview and explicit index policy");

        await File.WriteAllTextAsync(file, Xml("title"));
        var newer = await acquirer.AcquireAsync(feed);
        var profile = await mapper.ProfileSnapshotAsync(feed, newer.AcquisitionId!.Value);
        That(catalog.MappingStructures(feed).Length == 2 &&
            SchemaDiff.Compare(first, profile, signed).Changes.Any(c => c.Reason == "ObservedAbsent" && c.Fields.Contains(name.Id)),
            "current structural difference and affected binding");
        That((await mapper.ProfileSnapshotAsync(feed, receipt.AcquisitionId.Value)).Id == first.Id, "historical snapshot selection");
        var newDraft = catalog.SaveEditorDraft(feed, signed.RevisionId, plan, keys);
        await Fails<InvalidDataException>(() => Task.Run(() =>
            catalog.ConfirmEditorDraft(newDraft.RevisionId, newer.AcquisitionId.Value, profile.Id, preview.Proof)));
        That(catalog.LoadRevision(newDraft.RevisionId).Confirmed == null, "incompatible confirmation blocked");
        using (var cancellation = new CancellationTokenSource())
        {
            cancellation.Cancel();
            await Fails<OperationCanceledException>(() => mapper.PreviewSnapshotAsync(feed, newer.AcquisitionId.Value, plan, [2], cancellation.Token));
        }
        Console.WriteLine("PASS historical snapshot selection, affected binding diff, incompatible confirmation blocked and cancellation");

        var fresh = new FeedCatalog(Path.Combine(root, "import"));
        string schemaFile = catalog.ExportSemanticSchema();
        fresh.ImportSemanticSchema(schemaFile);
        That(fresh.ExportSemanticSchema() == schemaFile, "schema round trip");
        string profileFile = catalog.ExportMappingConfiguration(signed.RevisionId);
        var imported = fresh.ReadMappingConfiguration(profileFile);
        That(imported.Plan.Fields.Select(f => f.FieldId).SequenceEqual(plan.Fields.Select(f => f.FieldId)) &&
            imported.Keys.SequenceEqual(keys) && !profileFile.Contains("LAMPA 2") && !profileFile.Contains(file), "profile round trip");
        var otherFeed = Guid.NewGuid();
        fresh.SaveFeed(new(otherFeed, "Importovaný feed", [new(Guid.NewGuid(), SourceKind.File, file)], []));
        var foreign = fresh.SaveEditorDraft(otherFeed, null, imported.Plan, imported.Keys);
        That(foreign.Confirmed == null && foreign.FeedId == otherFeed && fresh.GetUpdatePolicy(otherFeed).Definition.RevisionId == null, "import draft");
        fresh.SaveSemanticField(gtin with { Name = "GTIN kód" });
        await Fails<InvalidDataException>(() => Task.Run(() => fresh.ReadMappingConfiguration(profileFile)));
        That(fresh.ReadMappingConfiguration(profileFile, true).Plan.Fields[0].FieldId == gtin.Id, "presentation explicitly accepted");
        var invalid = imported with { Fields = imported.Fields.Select(f => f.Id == gtin.Id ? f with { Multiple = true } : f).ToArray() };
        await Fails<InvalidDataException>(() => Task.Run(() => fresh.ReadMappingConfiguration(JsonSerializer.Serialize(invalid), true)));
        var reduced = fresh.ReadMappingConfiguration(JsonSerializer.Serialize(invalid), true, excludeConflictingFields: true);
        That(reduced.Plan.Fields.All(f => f.FieldId != gtin.Id) && reduced.Keys.SequenceEqual([name.Id]), "explicitly omit conflicting field and key part");
        await Fails<InvalidDataException>(() => Task.Run(() => fresh.ImportSemanticSchema(schemaFile)));
        fresh.ImportSemanticSchema(schemaFile, replacePresentation: true);
        var unsafePlan = plan with { Fields = plan.Fields.Select(f => f.FieldId == name.Id
            ? f with { Transforms = [new(TransformKind.Replace, "demo", "https://demo.internal")] } : f).ToArray() };
        var unsafeDraft = catalog.SaveEditorDraft(feed, signed.RevisionId, unsafePlan, keys);
        await Fails<InvalidDataException>(() => Task.Run(() => catalog.ExportMappingConfiguration(unsafeDraft.RevisionId)));
        Console.WriteLine("PASS versioned configuration round trip, identity/meaning conflict rejected, explicit presentation decision, draft import");
    }

    private static string Xml(string name) => "<feed xmlns:p='urn:test'>" + string.Concat(Enumerable.Range(1, 3).Select(i =>
        $"<p:item code='{i:000000}'><p:{name}>  lampa {i}  </p:{name}><p:images><p:image>první</p:image><p:image>druhá</p:image></p:images>" +
        "<p:param><p:key>Barva</p:key><p:value>Modrá</p:value><p:value>Jantarová</p:value></p:param></p:item>")) + "</feed>";

    internal static async Task Reference(string root, WorkerClient worker, string first, string second)
    {
        var catalog = new FeedCatalog(Path.Combine(root, "schema"));
        catalog.SetProductSchema(true);
        var schema = catalog.ReadSemanticSchema();
        var sku = schema.Fields.Single(f => f.Key == "sku");
        var name = schema.Fields.Single(f => f.Key == "name");
        var gallery = schema.Fields.Single(f => f.Key == "gallery");
        var parameters = schema.Fields.Single(f => f.Key == "parameters");
        await Verify(first, "reference A", "SHOP_ITEM", ["PRODUCTNO", "PRODUCTNAME"]);
        await Verify(second, "reference B", "product", ["codeitem", "name", "images/image/image-link", "parameters/parameter/value"]);

        async Task Verify(string path, string label, string recordName, string[] selectors)
        {
            try
            {
                await using var input = ViewerFiles.OpenLocal(Path.GetFullPath(path));
                string hash = Convert.ToHexString(await SHA256.HashDataAsync(input));
                input.Position = 0;
                MappingResult summary;
                await using (var profile = worker.Map(input, new(hash, MappingMode.Structure)))
                    summary = await profile.Completion;
                string recordPath = summary.Structure.Single(s => s.Path.Kind == NodeKind.Element &&
                    s.Path.LocalName == recordName && s.Maximum > 1).Path.Canonical;
                var paths = summary.Structure.ToDictionary(x => x.Path.Canonical);
                var prefixes = new Dictionary<string, string>();
                var target = new[] { sku, name, gallery, parameters };
                var bindings = new List<MappingField>();
                for (int i = 0; i < selectors.Length; i++)
                {
                    string parent = recordPath;
                    var pieces = new List<string>();
                    foreach (string step in selectors[i].Split('/'))
                    {
                        var child = paths.Values.Single(x => x.Path.Kind == NodeKind.Element && x.Path.LocalName == step &&
                            MappingRules.ParentPath(x.Path) == parent).Path;
                        parent = child.Canonical;
                        if (child.NamespaceUri.Length == 0) { pieces.Add(step); continue; }
                        var alias = prefixes.FirstOrDefault(kv => kv.Value == child.NamespaceUri).Key;
                        if (alias == null) { alias = $"ns{prefixes.Count + 1}"; prefixes.Add(alias, child.NamespaceUri); }
                        pieces.Add(alias + ":" + step);
                    }
                    var field = target[i];
                    bindings.Add(new(field.Id, field.Name, string.Join('/', pieces), field.Category,
                        Policy: field.Multiple ? Multiplicity.All : Multiplicity.First));
                }
                input.Position = 0;
                var plan = new MappingPlan(recordPath, prefixes, bindings.ToArray());
                await using var preview = worker.Map(input, new(hash, MappingMode.Preview, plan, 4, PreviewOccurrences: [1, 2, 3, 4]));
                var hits = new long[bindings.Count];
                int rows = 0;
                await foreach (var sample in preview.Records.ReadAllAsync())
                {
                    rows++;
                    for (int i = 0; i < hits.Length; i++)
                        if (sample.Fields[i].Interpreted.Any(x => x.Length > 0)) hits[i]++;
                }
                await preview.Completion;
                That(rows == 4 && hits.Take(2).All(x => x == 4), "shared identifiers and names in sample");
                Console.WriteLine($"PASS {label} · {input.Length} bytes · {rows} preview records · nonempty by field {string.Join("/", hits)}");
            }
            catch (Exception error) { throw new InvalidOperationException(label + " could not be verified (" + error.GetType().Name + ")"); }
        }
    }
}
