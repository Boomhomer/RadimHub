using System.Text;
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
}
