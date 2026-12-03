using System.Text;
using System.Security.Cryptography;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;

internal static class OverflowChecks
{
    private const string Record = "/Element:0:4:feed/Element:0:1:r";

    internal static void Policy(string root)
    {
        var catalog = new FeedCatalog(root);
        var feed = new Feed(Guid.NewGuid(), "Limity", [new(Guid.NewGuid(), SourceKind.File, Path.Combine(root, "demo.xml"))], []);
        catalog.SaveFeed(feed);
        var schema = catalog.PrepareSemanticSchema();
        var name = schema.Fields.Single(f => f.Key == "name");
        MappingField field = new(name.Id, name.Name, "n", name.Category, Policy: Multiplicity.First);
        string previous = $$"""{"FieldId":"{{field.FieldId}}","Name":{{FeedCatalog.Pack(field.Name)}},"Selector":"n","Category":{{FeedCatalog.Pack(field.Category)}},"Required":false,"Minimum":0,"Maximum":256,"Text":0,"Policy":1,"Type":0,"Culture":"","Transforms":null,"Separator":", ","ValueLimit":16384,"CountLimit":256}""";
        That(Encoding.UTF8.GetString(MappingWire.Encode(field)) == previous &&
            MappingWire.Decode<MappingField>(Encoding.UTF8.GetBytes(previous)).Overflow == null,
            "legacy wire bytes and their fingerprint are unchanged");
        MappingPlan Plan(MappingField binding) => new(Record, new(), [binding]);
        var old = catalog.SaveEditorDraft(feed.Id, null, Plan(field), []);
        var exported = catalog.ExportMappingConfiguration(old.RevisionId);
        That(catalog.ReadMappingConfiguration(exported) is { Version: 1 } legacy &&
            legacy.Plan.Fields.Single().Overflow == null && !exported.Contains("Overflow", StringComparison.Ordinal), "legacy profile round trip");

        foreach (var policy in new[] { OverflowPolicy.Stop, OverflowPolicy.Omit })
        {
            var draft = catalog.SaveEditorDraft(feed.Id, old.RevisionId, Plan(field with { Overflow = policy }), []);
            var saved = catalog.ExportMappingConfiguration(draft.RevisionId);
            That(catalog.ReadMappingConfiguration(saved) is { Version: 4 } imported && imported.Plan.Fields.Single().Overflow == policy,
                $"portable profile round trip for {policy}");
        }

        var omit = Plan(field with { Overflow = OverflowPolicy.Omit });
        RejectPolicy(() => MappingRules.Validate(new MappingRequest(new string('A', 64), MappingMode.Extract, omit) { KeyFields = [field.FieldId] }));
        RejectPolicy(() => MappingRules.FieldPaths(Plan(field with { Required = true, Overflow = OverflowPolicy.Omit })));
        RejectPolicy(() => MappingRules.FieldPaths(Plan(field with { Overflow = (OverflowPolicy)99 })));
        var portable = catalog.ReadMappingConfiguration(catalog.ExportMappingConfiguration(old.RevisionId));
        RejectPolicy(() => catalog.ReadMappingConfiguration(FeedCatalog.Pack(portable with { Keys = [field.FieldId] })));
        RejectPolicy(() => catalog.ReadMappingConfiguration(FeedCatalog.Pack(portable with { Plan = Plan(field with { Required = true, Overflow = OverflowPolicy.Omit }) })));
        Console.WriteLine("PASS overflow policy, legacy JSON and portable profile compatibility");
    }

    private static void RejectPolicy(Action run)
    {
        try { run(); }
        catch (XmlProcessingException error) when (error.Code == "MappingOverflowPolicy") { return; }
        throw new InvalidOperationException("Invalid overflow policy accepted");
    }

    internal static async Task Worker(WorkerClient worker)
    {
        var field = new MappingField(Guid.NewGuid(), "Text", "n", ValueLimit: 2) { Overflow = OverflowPolicy.Omit };
        async Task<(FieldValues[] Values, MappingCounts Counts)> Map(string xml, params MappingField[] fields)
        {
            byte[] data = Encoding.UTF8.GetBytes(xml);
            using var input = new MemoryStream(data);
            await using var run = worker.Map(input, new(Convert.ToHexString(SHA256.HashData(data)), MappingMode.Extract, new(Record, new(), fields)));
            var results = new List<FieldValues>();
            await foreach (var row in run.Records.ReadAllAsync()) results.AddRange(row.Fields);
            return (results.ToArray(), (await run.Completion).Footer.Counts);
        }

        string large = new('x', 300_000);
        var simple = await Map($"<feed><r><n>😀</n><n>{large}</n><n/><n>ok</n></r><r/></feed>", field);
        That(simple.Values[0].Original.SequenceEqual(["😀", "", "ok"]) && simple.Values[0].Interpreted.SequenceEqual(["😀", "", "ok"]) &&
            simple.Values[0].Omitted!.SequenceEqual([new(1, OverflowStage.Source, large.Length)]) && simple.Values[1].Original.Length==0 &&
            simple.Values[1].Omitted==null && simple.Counts.Overflow!.SequenceEqual([new(field.FieldId, 1, 1, large.Length)]),
            "streamed omission counts full source length and preserves present, empty and missing values");
        var first = (await Map("<feed><r><n>abc</n><n>ok</n></r></feed>", field with { Policy=Multiplicity.First })).Values.Single();
        var last = (await Map("<feed><r><n>ok</n><n>abc</n></r></feed>", field with { Policy=Multiplicity.Last })).Values.Single();
        var cardinality = (await Map("<feed><r><n>abc</n></r></feed>", field with { Policy=Multiplicity.ExactlyOne, Minimum=1 })).Values.Single();
        That(new[] { first, last }.All(f=>f.Original.SequenceEqual(["ok"]) && f.Interpreted.Length==0) && cardinality.Issues.Length==0,
            "First, Last and cardinality use source occurrences");
        Console.WriteLine("PASS streamed UTF-16 omission and source cardinality");

        var transformed = (await Map("<feed><r><n>a</n><n>b</n></r></feed>", field with
            { Transforms=[new(TransformKind.Replace, "a", "😀a")] })).Values.Single();
        var joined = (await Map("<feed><r><n>ab</n><n>bc</n></r></feed>", field with
            { Policy=Multiplicity.Join, Separator="😀" })).Values.Single();
        That(transformed.Original.SequenceEqual(["b"]) && transformed.Interpreted.SequenceEqual(["b"]) &&
            transformed.Omitted!.SequenceEqual([new(0, OverflowStage.Interpreted, 3)]) &&
            joined.Original.SequenceEqual(["ab", "bc"]) && joined.Interpreted.Length==0 &&
            joined.Omitted!.SequenceEqual([new(0, OverflowStage.Join, 6)]), "transform and joined results are omitted whole");
        var attribute = (await Map("<feed><r val='a😀' kind='keep'/></feed>", field with { Selector="@val" })).Values.Single();
        var deep = (await Map("<feed><r><n><x>a😀</x></n></r></feed>", field with { Selector="n[last()]", Text=TextMode.StringValue })).Values.Single();
        That(attribute.Omitted!.Single().Length==3 && deep.Omitted!.Single().Length==3, "attribute and XPath string values are measured in UTF-16");
        var milligram=PhysicalUnits.Resolve("mg")!;
        var normalized=(await Map("<feed><r><n>9 kg</n><n>1 mg</n></r></feed>", field with
        {
            Type=Interpretation.Number, ValueLimit=4,
            Normalization=new(new(milligram.Quantity,milligram.Id),[new(UnitSourceKind.Inline)])
        })).Values.Single();
        That(normalized.Original.SequenceEqual(["1 mg"]) && normalized.Interpreted.SequenceEqual(["1"]) &&
            normalized.Omitted!.SequenceEqual([new(0, OverflowStage.Interpreted, 7)]) &&
            normalized.UnitValues!.Single() is {OriginalIndex:0,ResultIndex:0}, "unit conversion preserves ordinals for retained values");
        Console.WriteLine("PASS transformed, joined, attribute, contextual and unit-normalized values");

        foreach (var policy in new OverflowPolicy?[] { null, OverflowPolicy.Stop })
        {
            try
            {
                await Map("<feed><r><n>abc" + large + "</n></r><later>", field with { Overflow=policy });
                throw new InvalidOperationException("Stop allowed an oversized value");
            }
            catch (MappedValueOverflowException error)
            {
                That(error.Failure is { Record: 1, Ordinal: 0, Stage: OverflowStage.Source, Length: >2, Partial: true } &&
                    error.Failure.FieldId==field.FieldId, "Stop aborts early with the affected field and measured lower bound");
            }
        }
        try
        {
            await Map("<feed><r><n>abc</n><n>abc</n></r></feed>", field with { CountLimit=1, Maximum=1 });
            throw new InvalidOperationException("Omit bypassed CountLimit");
        }
        catch (XmlProcessingException error) when (error.Code=="MappedFieldLimit") { }
        try
        {
            var bindings=Enumerable.Range(0,128).Select(i=>field with {FieldId=Guid.NewGuid(),Name=$"Pole {i}"}).ToArray();
            await Map("<feed><r>"+string.Concat(Enumerable.Repeat("<n>abc</n>",32))+"</r></feed>", bindings);
            throw new InvalidOperationException("Omit bypassed record budget");
        }
        catch (XmlProcessingException error) when (error.Code=="MappedRecordLimit") { }
        try
        {
            await Map($"<feed><r><n>{large}</n></r></feed>", field with {Selector="n[last()]"});
            throw new InvalidOperationException("Omit bypassed contextual subtree budget");
        }
        catch (XmlProcessingException error) when (error.Code=="SubtreeBudget") { }
        Console.WriteLine("PASS early Stop and technical count, record and subtree limits");
    }
}
