using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using RadimHub.Archivist;

internal static partial class Program
{
    private static (string, Action)[] LegacyTests =>
    [
        ("The model of 1.7.0 gives the output of the real code for typical, legacy and odd values", ModelMatchesReference),
        ("Legacy export of the edge cases: the real 1.7.0 keeps all 18 records and loses exactly what the report says", EdgeExport),
        ("A lossless legacy export needs no consent; any loss does, and an existing file is never replaced", LegacyConsent),
        ("Large numbers, unresolved links, quarantine and dropped fields are reported as losses", LegacyLosses)
    ];

    // The expected files were written by the original JavaScript at a fixed time, see tools/baseline.js.
    private static void SameAsReference(JsonNode source, JsonNode expected, string name)
    {
        var model = Legacy170.Import(source);
        foreach (var item in model["collections"]!.AsArray().Select(i => i!.AsObject()))
            foreach (string field in (string[])["createdAt", "updatedAt"])
                if (StrictJson.Text(item[field]) == "(now)") item[field] = 1767225600000;
        var differences = StrictJson.Differences(expected, model);
        Check(differences.Count == 0, $"{name}: {string.Join("; ", differences.Take(20).Select(d => $"{d.Kind} {d.Pointer}"))}");
    }

    private static void ModelMatchesReference()
    {
        // 1.7.0 returns the typical catalogue byte for byte, so the fixture is its own expected output.
        SameAsReference(StrictJson.Parse(Fixture("typical.json")), StrictJson.Parse(Fixture("typical.json")), "typical");
        SameAsReference(StrictJson.Parse(Fixture("normalization.json")), Expected("normalization.1.7.0.json"), "normalization");
        var legacy = StrictJson.Parse(Fixture("legacy-array.json"));
        var expected = Expected("legacy-array.1.7.0.json");
        legacy[2]!["id"] = (string)expected["postcards"]![2]!["id"]!; // the number that the real code assigned
        SameAsReference(legacy, expected, "legacy");
    }

    private static void EdgeExport()
    {
        var export = LegacyExport.Prepare(ImportPlan.Create(Fixture("edge-cases.json")).Catalog);
        Check(export.Bytes.AsSpan().SequenceEqual(Fixture("edge-cases.export.json")), "the export changed; write the fixture again with --bench and run tools/baseline.js");
        var real = Expected("edge-cases.export.1.7.0.json");
        SameAsReference(StrictJson.Parse(export.Bytes), real, "export");
        Equal(18, real["postcards"]!.AsArray().Count, "records in the real 1.7.0");
        Check(!export.Losses.Any(l => l.Kind == DifferenceKind.Lost && Regex.IsMatch(l.Pointer, "^/postcards/\\d+$")), "the export would lose a record");
        // For comparison, the same source opened directly: three records are gone, and that is a fault of 1.7.0.
        var direct = Expected("edge-cases.1.7.0.json")["postcards"]!.AsArray().Select(r => (string)r!["title"]!).ToHashSet();
        Equal("Druhý se stejným ID,Číselné ID,Kolize s generovaným ID", string.Join(',', ImportPlan.Create(Fixture("edge-cases.json")).Catalog.Items.Select(i => i.Title).Where(t => !direct.Contains(t))), "known losses of 1.7.0");
    }

    private static void LegacyConsent()
    {
        var typical = LegacyExport.Prepare(ImportPlan.Create(Fixture("typical.json")).Catalog);
        Check(typical is { IsLossless: true, FilledDefaults: 0 }, "typical");
        typical.Save(At("typical.json"), null);
        Check(StrictJson.Identical(StrictJson.Parse(File.ReadAllBytes(At("typical.json"))), StrictJson.Parse(Fixture("typical.json"))), "content");
        Refused("targetExists", () => typical.Save(At("typical.json"), null));
        var edge = LegacyExport.Prepare(ImportPlan.Create(Fixture("edge-cases.json")).Catalog);
        foreach (string? consent in (string?[])[null, "", typical.Id]) Refused("lossesNotAccepted", () => edge.Save(At("edge.json"), consent));
        Check(!File.Exists(At("edge.json")), "written without a consent");
        edge.Save(At("edge.json"), edge.Id);
        Equal(false, (bool)edge.Summary()["imagesIncluded"]!, "the file must not claim images");
        var bare = LegacyExport.Prepare(ImportPlan.Create(Fixture("legacy-array.json")).Catalog);
        Equal(JsonValueKind.Array, StrictJson.Parse(bare.Bytes).GetValueKind(), "a bare list stays a bare list");
    }

    private static void LegacyLosses()
    {
        static LegacyExport Export(string json) => LegacyExport.Prepare(Plan(json).Catalog);
        static string Losses(LegacyExport export) => string.Join(';', export.Losses.Select(l => $"{l.Kind} {l.Pointer}"));
        var big = Export("""{"postcards":[{"id":"P000001","documentDetails":{"a":9007199254740993,"b":9007199254740992,"c":0.1}}]}""");
        Equal("Changed /postcards/0/documentDetails/a", Losses(big), "2^53+1 is lost in JavaScript, 2^53 is not");
        Check(Losses(Export("""{"postcards":[{"id":"P1"},{"id":" P1 "}]}""")).Contains("Lost /postcards/1", StringComparison.Ordinal), "a record whose ID differs only by spaces is dropped by 1.7.0");
        var mixed = Export("""{"postcards":[null,{"id":"P1","year":1912,"mine":1}],"collections":[{"id":"c","code":"S0001","name":"N","description":"","createdAt":1,"updatedAt":1,"coverPostcardId":null,"postcardIds":["P9"]}],"section":1}""");
        Equal("Changed /postcards/0/year;Lost /postcards/0/mine;Lost /collections/0/postcardIds/0;Lost /section", Losses(mixed), "losses");
        Equal("""{"setAside":1,"openConflicts":1}""", mixed.NativeOnly.ToJsonString(), "native only");
        string summary = mixed.Summary().ToJsonString();
        Check(!summary.Contains("mine", StringComparison.Ordinal) && !summary.Contains("section", StringComparison.Ordinal) && summary.Contains("year", StringComparison.Ordinal), "unknown names stay private");
    }
}
