using ImageMagick;
using RadimHub.Archivist;

/// <summary>Heritage 1.2.0 RV-09: the unambiguous repairs of moved images. Synthetic files only.</summary>
internal static partial class Program
{
    private static (string, Action)[] RelinkTests =>
    [
        ("RV-09 plan: the same content first, a name only when it is the only one; never a guess, a used file or one file for two links", RelinkPlanRules),
        ("RV-09 repair: a renamed subfolder, a duplicate name, a missing file; one save, files untouched, a restart, a stale plan and R3", RelinkRepair),
    ];

    private static void RelinkPlanRules()
    {
        byte[] a = Image("jpg", 11), b = Image("jpg", 12);
        var catalog = Catalog(
            Record("content", Front("content_front", "old/sken.jpg")),
            Record("name", Front("", "old/jediny.jpg")),
            Record("twoNames", Front("", "old/dvakrat.jpg")),
            Record("used", Front("", "old/pouzity.jpg")), Record("owner", Front("", "pouzity.jpg")),
            Record("twinA", Front("", "a/dvojce.jpg")), Record("twinB", Front("", "b/dvojce.jpg")),
            Record("nothing", Front("", "old/nic.jpg")), Record("valid", Front("", "platny.jpg")));
        var disk = Disk(("novy/prejmenovany.jpg", a), ("jinde/sken.jpg", b), ("novy/JEDINY.jpg", b), ("1/dvakrat.jpg", b), ("2/dvakrat.jpg", b),
            ("pouzity.jpg", b), ("c/dvojce.jpg", b), ("platny.jpg", b));
        var plan = MediaRelinkPlan.From(Concordance.Build(catalog, disk, Browser(("content_front", a))));
        Equal("content>novy/prejmenovany.jpg:Content name>novy/JEDINY.jpg:Name", string.Join(' ', plan.Fixes.Select(f => $"{f.Slot.RecordId}>{f.NewPath}:{f.Match}")), "fixes");
        Equal("notFound 1 ambiguous 3 taken 1 broken 7", $"notFound {plan.NotFound} ambiguous {plan.Ambiguous} taken {plan.Taken} broken {plan.Broken}", "the rest is left for the manual choice");
        // Without the content the name decides, and a second file of that name makes it ambiguous.
        var byName = MediaRelinkPlan.From(Concordance.Build(catalog, disk, null));
        Check(byName.Fixes.All(f => f.Match == RelinkMatch.Name) && byName.Fixes.Count == 2 && byName.Fixes.Any(f => f.Slot.RecordId == "content" && f.NewPath == "jinde/sken.jpg"), "a name alone");
        // An incomplete disk is unknown: nothing to repair.
        Equal(0, MediaRelinkPlan.From(Concordance.Build(catalog, null, null)).Broken, "unknown disk");
    }

    private static void RelinkRepair()
    {
        string media = At("media");
        foreach (string file in (string[])["nova/A.jpg", "nova/B.jpg", "1/dup.jpg", "2/dup.jpg", "used.jpg", "c/twin.jpg", "ok.jpg", "scan9.jpg"])
            WriteSyntheticImage(Path.Combine(media, file.Replace('/', Path.DirectorySeparatorChar)), MagickFormat.Jpeg, 120, 80);
        var store = new CatalogStore(At("profile"));
        string json = """
        {
          "postcards": [
            { "id": "P000001", "imageFrontRelativePath": "stara/A.jpg", "imageFrontFileName": "A.jpg", "imageFrontOriginalName": "puvodni-a.jpg" },
            { "id": "P000002", "imageBackRelativePath": "stara/B.jpg", "imageBackFileName": "B.jpg" },
            { "id": "P000003", "imageFrontRelativePath": "x/dup.jpg", "imageFrontFileName": "dup.jpg" },
            { "id": "P000004", "imageFrontRelativePath": "gone.jpg", "imageFrontFileName": "gone.jpg" },
            { "id": "P000005", "imageFrontRelativePath": "used.jpg", "imageFrontFileName": "used.jpg" },
            { "id": "P000006", "imageFrontRelativePath": "old/used.jpg", "imageFrontFileName": "used.jpg" },
            { "id": "P000007", "imageFrontRelativePath": "a/twin.jpg", "imageFrontFileName": "twin.jpg" },
            { "id": "P000008", "imageFrontRelativePath": "b/twin.jpg", "imageFrontFileName": "twin.jpg" },
            { "id": "P000009", "imageFrontRelativePath": "ok.jpg", "imageFrontFileName": "ok.jpg" },
            { "id": "P000010", "imageFrontRelativePath": "C:/Stary pocitac/scan9.jpg", "imageFrontFileName": "scan9.jpg" }
          ]
        }
        """;
        var source = Plan(json);
        var open = store.Import(Save("rv09.json", Utf8(json)), source, source.Id, "RV09");
        string files = Snapshot(media);
        var plan = MediaRelinkPlan.From(Concordance.Build(open.Catalog, DiskInventory.Scan(media), null));
        Equal("P000001>nova/A.jpg P000002>nova/B.jpg P000010>scan9.jpg", string.Join(' ', plan.Fixes.Select(f => $"{f.Slot.RecordId}>{f.NewPath}")), "plan");
        Equal("1/3/1", $"{plan.NotFound}/{plan.Ambiguous}/{plan.Taken}", "not found / ambiguous / taken");
        Equal(files, Snapshot(media), "the plan touches no file");

        int done = 0;
        open = store.Commit(open, c => done = plan.Apply(c, DateTimeOffset.UnixEpoch));
        Equal(3, done, "repaired");
        Equal(files, Snapshot(media), "no file was moved, renamed or deleted");

        // A restart sees the repair; the valid and the undecided links stay as they were.
        var again = new CatalogStore(At("profile")).Open("RV09");
        var after = Concordance.Build(again.Catalog, DiskInventory.Scan(media), null);
        string State(string id) => after.Slots.Single(s => s.Slot.RecordId == id).Disk;
        Check(new[] { "P000001", "P000002", "P000010", "P000009", "P000005" }.All(id => State(id) == "present"), "present after the restart");
        Check(new[] { "P000003", "P000004", "P000006", "P000007", "P000008" }.All(id => State(id) == "absent"), "the rest is untouched");
        var first = again.Catalog.Items.Single(i => i.Id == "P000001");
        Equal("nova/A.jpg|A.jpg|puvodni-a.jpg", $"{first.Text("imageFrontRelativePath")}|{first.Text("imageFrontFileName")}|{first.Text("imageFrontOriginalName")}", "path and name follow the file, the original name stays");
        Equal("ok.jpg", again.Catalog.Items.Single(i => i.Id == "P000009").Text("imageFrontRelativePath"), "a valid link");
        Equal(0, MediaRelinkPlan.From(after).Fixes.Count, "nothing more to repair");

        // A plan made before the change repairs nothing twice.
        int twice = -1;
        store.Commit(again, c => twice = plan.Apply(c, DateTimeOffset.UnixEpoch));
        Equal(0, twice, "a stale plan");

        // R3 then gives the repaired images their stable names; the bytes stay.
        again = store.Open("RV09");
        string bytes = StrictJson.Sha256(File.ReadAllBytes(Path.Combine(media, "nova", "A.jpg")));
        var rename = ImageRenameEngine.Execute(store, again, media, ImageRenamePlan.Build(again.Catalog, media));
        Check(rename.CatalogCommitted && !rename.RecoveryPending && rename.FailedCount == 0, "R3");
        Equal(bytes, StrictJson.Sha256(File.ReadAllBytes(Path.Combine(media, "nova", "P000001_front.jpg"))), "R3 keeps the bytes of a repaired image");
    }
}
