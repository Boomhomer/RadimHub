using System.Text;
using System.Text.Json.Nodes;
using RadimHub.Archivist;

/// <summary>AR-04C: the working catalogues of the module. Only synthetic data in the test's own folder.</summary>
internal static partial class Program
{
    private static (string, Action)[] StoreTests =>
    [
        ("Store: looking creates nothing; an empty catalogue is created, reopened and never replaced", StoreCreates),
        ("Store: an import of all five types reopens equal in every value, a save leaves the source and the report", StoreRoundTrip),
        ("Store: newer, damaged, incomplete, locked and redirected catalogues are refused and stay as they are", StoreRefuses),
        ("Store: an outside change, a second writer and changed evidence stop the save; nothing is lost", StoreConflicts),
        ("Store: no space, a failing disk, cancellation, a blocked gate and a read-only file leave the original", StoreFailures),
        ("Store: eight writers of one revision, exactly one wins and the file stays complete", StoreConcurrency),
        ("Store: native export of what the user sees; a change since the opening is refused", StoreExport),
        ("Store: names", StoreNames)
    ];

    private static CatalogStore Store(OutputHooks? hooks = null, Func<IDisposable>? gate = null) => new(At("modul"), gate, hooks);
    private static OpenCatalog StoreImport(string name = "Katalog", string fixture = "edge-cases.json")
    {
        string source = Save($"in/{name}.json", Fixture(fixture));
        var plan = ImportPlan.Create(CatalogFolder.ReadSource(source));
        return Store().Import(source, plan, plan.Id, name);
    }
    private static string StorePath(string file, string name = "Katalog") => new CatalogSet(At("modul")) is var set && set.Read().FirstOrDefault(e => e.Name == name) is { } entry ? set.Place(entry.Id).At(file) : throw new InvalidOperationException("no catalogue " + name);
    private static string Managed(params string[] parts) => At(["modul", "managed", .. parts]);
    /// <summary>The files of one catalogue by their plain names.</summary>
    private static Dictionary<string, string> StoreFiles(string name) => Directory.GetFiles(Managed("catalogs"), Path.GetFileName(StorePath("*", name))).ToDictionary(p => Path.GetFileName(p)[35..], StringComparer.Ordinal);
    private static string Files(string name) => string.Join('|', StoreFiles(name).Keys.Order(StringComparer.Ordinal));
    private static byte[] CatalogBytes() => File.ReadAllBytes(StorePath("catalog.json"));
    private static void Cancelled(Action action)
    {
        try { action(); } catch (OperationCanceledException) { return; }
        throw new InvalidOperationException("not cancelled");
    }

    private static void StoreCreates()
    {
        var store = Store();
        Equal("0 0", $"{store.Names().Count} {store.Unfinished}", "names");
        Refused("catalogMissing", () => store.Open("Katalog"));
        Check(!Directory.Exists(At("modul")), "looking created a folder");
        var created = store.CreateEmpty("Katalog");
        Equal((CatalogOrigin.Created, 0, "catalog.json"), (created.Origin, created.Catalog.Records.Count, Files("Katalog")), "empty catalogue");
        Check(created.Catalog.IsCreated && created.Report == null && CatalogFolder.Verify(created.Place).Origin == CatalogOrigin.Created, "origin");
        byte[] before = CatalogBytes();
        Refused("badName", () => store.CreateEmpty("Katalog"));
        Check(before.AsSpan().SequenceEqual(CatalogBytes()), "replaced");
        Equal(CatalogOrigin.Created, Store().Open("Katalog").Origin, "after a restart");
        // The note about the last catalogue is only a convenience.
        Equal("Katalog", Store().Last, "last");
        foreach (string damaged in (string[])["{", "[]", """{"catalog":"../jinam"}""", """{"catalog":5}"""])
        {
            File.WriteAllText(At("modul", "workspace.json"), damaged);
            Equal(null, Store().Last, damaged);
        }
        Equal("Katalog", Store().Open("Katalog").Name + (Store().Last == "Katalog" ? "" : " not noted"), "noted again");
        // A catalogue from here with evidence of somebody else's import is neither.
        File.WriteAllText(StorePath("source.json"), "{}");
        Refused("foreignCatalog", () => store.Open("Katalog"));
        Equal("{}", File.ReadAllText(StorePath("source.json")), "repaired");
    }

    private static void StoreRoundTrip()
    {
        var five = StoreImport("Typy", "typical.json");
        Equal(5, five.Catalog.Items.Where(i => i.IsKnownType).Select(i => i.DocumentType).Distinct().Count(), "the fixture must hold all five types");
        Check(StrictJson.Identical(five.Catalog.ReconstructSource(), StrictJson.Parse(Fixture("typical.json"))), "five types");
        var opened = StoreImport();
        Equal((CatalogOrigin.AsImported, "catalog.json|import-report.json|source.json"), (opened.Origin, Files("Katalog")), "imported");
        byte[] source = File.ReadAllBytes(StorePath("source.json")), report = File.ReadAllBytes(StorePath("import-report.json")), original = CatalogBytes();
        var before = StrictJson.Parse(original, NativeCatalog.MaxDepth);

        // One small change of an existing value; everything else must survive, value by value and in order.
        var item = opened.Catalog.Items.First();
        string old = item.Title;
        item.Set("title", "Změněný název – žluťoučký kůň");
        Store().Save(opened);
        Equal(CatalogOrigin.Edited, opened.Origin, "origin after a save");
        var again = Store().Open("Katalog");
        Equal("Changed /catalog/postcards/0/title", string.Join(' ', StrictJson.Differences(before, again.Catalog.Root).Select(d => $"{d.Kind} {d.Pointer}")), "exactly one difference");
        Check(StrictJson.Identical(opened.Catalog.Root, again.Catalog.Root), "reopened");
        Check(source.AsSpan().SequenceEqual(File.ReadAllBytes(StorePath("source.json"))) && report.AsSpan().SequenceEqual(File.ReadAllBytes(StorePath("import-report.json"))), "evidence");
        Check(CatalogFolder.Verify(again.Place) is { Origin: CatalogOrigin.Edited, Unchanged: false }, "the command line agrees");

        // Back to the original value: byte for byte the imported catalogue.
        again.Catalog.Items.First().Set("title", old);
        Store().Save(again);
        Check(again.Origin == CatalogOrigin.AsImported && original.AsSpan().SequenceEqual(CatalogBytes()) && CatalogFolder.Verify(again.Place).Unchanged, "back to the import");
        // A decision about a conflict is an ordinary change and survives as well.
        var conflict = again.Catalog.Conflicts.Select(c => c!.AsObject()).First(c => c.ContainsKey("field") && c["candidates"]!.AsArray().Count > 0);
        again.Catalog.ResolveLink((string)conflict["id"]!, (string)conflict["candidates"]![0]!);
        Store().Save(again);
        Check(Store().Open("Katalog").Catalog.Conflicts.Any(c => (string?)c!["state"] == "resolved"), "decision");
        Equal("catalog.json|import-report.json|source.json", Files("Katalog"), "nothing left behind");
    }

    private static void StoreRefuses()
    {
        StoreImport();
        string file = StorePath("catalog.json");
        byte[] good = CatalogBytes();
        void RefuseBytes(string code, byte[] content)
        {
            File.WriteAllBytes(file, content);
            string before = Snapshot(At("modul"));
            Refused(code, () => Store().Open("Katalog"));
            Equal(before, Snapshot(At("modul")), code + ": the refused catalogue changed");
        }
        void Refuse(string code, string content) => RefuseBytes(code, Utf8(content));
        string text = Encoding.UTF8.GetString(good);
        Refuse("newerSchema", text.Replace("\"schemaVersion\": 1", "\"schemaVersion\": 2", StringComparison.Ordinal));
        Refuse("newerSchema", """{"format":"radimnexus.archivist.catalog","schemaVersion":99,"uplne":"jine"}""");
        Refuse("syntax", text[..(text.Length / 2)]);
        Refuse("syntax", "");
        Refuse("notNative", "[]");
        Refuse("invalidNative", text.Replace("\"conflicts\"", "\"konflikty\"", StringComparison.Ordinal));
        RefuseBytes("encoding", [0xFF, 0xFE, 0, 0]);
        File.Delete(file);
        Refused("catalogMissing", () => Store().Open("Katalog"));
        Equal("import-report.json|source.json", Files("Katalog"), "a missing catalogue was created again");
        File.WriteAllBytes(file, good);
        using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Refused("catalogBusy", () => Store().Open("Katalog"));
        Equal(CatalogOrigin.AsImported, Store().Open("Katalog").Origin, "after unlocking");
        Save("outside/kontrola.txt", Utf8("kontrola"));
        File.Move(file, file + ".puvodni"); Junction(file, At("outside"));
        Refused("pathRefused", () => Store().Open("Katalog"));
        Directory.Delete(file); File.Move(file + ".puvodni", file);
        Check(Swap(Managed("catalogs"), At("outside")), "swap");
        Refused("pathRefused", () => Store().Open("Katalog"));
        Equal("0 True", $"{Store().Names().Count} {Store().Problem != null}", "a redirected store offers nothing and says why");
        Directory.Delete(Managed("catalogs")); Directory.Move(Managed("catalogs") + ".puvodni", Managed("catalogs"));
        Refused("badName", () => Store().Open("../in"));
        // Rests of an interrupted operation are counted, never offered.
        File.WriteAllText(Managed("index.json.0123.tmp"), "{"); File.WriteAllBytes(Managed("catalogs", $"c-{new string('a', 32)}.catalog.json"), good);
        Equal("2 Katalog", $"{Store().Unfinished} {string.Join('|', Store().Names())}", "unfinished");
        Refused("badName", () => Store().Open("Novy.staging-0123"));
    }

    private static void StoreConflicts()
    {
        var mine = StoreImport();
        var theirs = Store().Open("Katalog");
        Check(!(Store().CheckOutside(mine) == OutsideState.Changed), "unchanged");
        theirs.Catalog.Items.First().Set("title", "oni");
        Store().Save(theirs);
        byte[] saved = CatalogBytes();
        Check((Store().CheckOutside(mine) == OutsideState.Changed) && !(Store().CheckOutside(theirs) == OutsideState.Changed), "the change is seen");
        mine.Catalog.Items.First().Set("title", "my");
        Refused("changedOutside", () => Store().Save(mine));
        Check(saved.AsSpan().SequenceEqual(CatalogBytes()) && mine.Catalog.Items.First().Title == "my", "their change or my work was lost");
        // Touched, but with the same content: not a conflict.
        File.SetLastWriteTimeUtc(StorePath("catalog.json"), new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        Check(!(Store().CheckOutside(theirs) == OutsideState.Changed), "only the time changed");
        // Evidence on the disk and in the memory.
        foreach (string name in (string[])["source.json", "import-report.json"])
        {
            byte[] original = File.ReadAllBytes(StorePath(name));
            File.WriteAllBytes(StorePath(name), [.. original, (byte)' ']);
            Refused("changedOutside", () => Store().Save(theirs));
            File.Delete(StorePath(name));
            Refused("catalogMissing", () => Store().Save(theirs));
            File.WriteAllBytes(StorePath(name), original);
        }
        Check(saved.AsSpan().SequenceEqual(CatalogBytes()), "saved without its evidence");
        foreach (Action<NativeCatalog> change in (Action<NativeCatalog>[])[c => c.Source["bytes"] = 1, c => c.Identities.RemoveAt(0), c => c.SetAside.RemoveAt(0)])
        {
            var altered = Store().Open("Katalog");
            change(altered.Catalog);
            try { Store().Save(altered); throw new InvalidOperationException("saved changed evidence"); }
            catch (MigrationException error) { Check(error.Code is "evidenceChanged" or "invalidNative", error.Code); }
        }
        Check(saved.AsSpan().SequenceEqual(CatalogBytes()), "changed evidence was saved");
        File.Delete(StorePath("catalog.json"));
        Check((Store().CheckOutside(theirs) == OutsideState.Changed), "deleted");
        Refused("catalogMissing", () => Store().Save(theirs));
        Check(!File.Exists(StorePath("catalog.json")), "a deleted catalogue came back by itself");
    }

    private static void StoreFailures()
    {
        var opened = StoreImport();
        byte[] before = CatalogBytes();
        opened.Catalog.Items.First().Set("title", "nove");
        void Intact(string name)
        {
            Check(before.AsSpan().SequenceEqual(CatalogBytes()), name + ": the original changed");
            Equal("catalog.json|import-report.json|source.json", Files("Katalog"), name + ": left behind");
        }
        Refused("noSpace", () => Store(new(FreeSpace: _ => 1000)).Save(opened)); Intact("space");
        // The disk fails after the new bytes were written and before they replace the old ones.
        Refused("saveFailed", () => Store(new(Step: (_, _) => throw new IOException("disk full", unchecked((int)0x80070070)))).Save(opened)); Intact("disk");
        using (var cancel = new CancellationTokenSource()) Cancelled(() => Store(new(Step: (_, _) => cancel.Cancel())).Save(opened, cancel.Token));
        Intact("cancel");
        Refused("writeBlocked", () => Store(gate: () => throw new IOException("restore")).Save(opened)); Intact("gate");
        Refused("writeBlocked", () => Store(gate: () => throw new IOException("restore")).CreateEmpty("Dalsi"));
        string file = StorePath("catalog.json");
        File.SetAttributes(file, FileAttributes.ReadOnly);
        try { Refused("saveFailed", () => Store().Save(opened)); } finally { File.SetAttributes(file, FileAttributes.Normal); }
        Intact("read-only");
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read)) Refused("saveFailed", () => Store().Save(opened));
        Intact("held by another program");
        // An invalid model never reaches the disk.
        var broken = Store().Open("Katalog");
        broken.Catalog.Records.Add((JsonNode)new JsonObject());
        Refused("invalidNative", () => Store().Save(broken)); Intact("invalid");
        // After all failures the same opened catalogue can still be saved.
        Store().Save(opened);
        Equal("nove", Store().Open("Katalog").Catalog.Items.First().Title, "saved at last");
        // Creating and importing.
        Refused("noSpace", () => Store(new(FreeSpace: _ => 1000)).CreateEmpty("Dalsi"));
        string source = Save("in/b.json", Fixture("typical.json"));
        var plan = ImportPlan.Create(CatalogFolder.ReadSource(source));
        Refused("planMismatch", () => Store().Import(source, plan, "jine", "Dalsi"));
        using (var cancel = new CancellationTokenSource())
            Cancelled(() => Store(new(Step: (step, _) => { if (step == "commit") cancel.Cancel(); })).Import(source, plan, plan.Id, "Dalsi", cancel.Token));
        Equal("Katalog|0", $"{string.Join('|', Store().Names())}|{Store().Unfinished}", "something was left");
        using (var cancel = new CancellationTokenSource())
        {
            cancel.Cancel();
            Cancelled(() => ImportPlan.Create(CatalogFolder.ReadSource(source), null, cancel.Token));
        }
    }

    private static void StoreConcurrency()
    {
        StoreImport(fixture: "typical.json");
        var opened = Enumerable.Range(0, 8).Select(i => { var o = Store().Open("Katalog"); o.Catalog.Items.First().Set("title", "zápis " + i); return o; }).ToArray();
        var codes = new string[8];
        using var start = new Barrier(8);
        var threads = opened.Select((o, i) => new Thread(() =>
        {
            start.SignalAndWait();
            try { Store().Save(o); codes[i] = "saved"; } catch (MigrationException error) { codes[i] = error.Code; }
        })).ToArray();
        foreach (var thread in threads) thread.Start();
        foreach (var thread in threads) thread.Join();
        Check(codes.Count(c => c == "saved") == 1 && codes.All(c => c is "saved" or "changedOutside" or "saveFailed"), string.Join(' ', codes));
        Equal("zápis " + Array.IndexOf(codes, "saved"), Store().Open("Katalog").Catalog.Items.First().Title, "the winner");
        Equal("catalog.json|import-report.json|source.json", Files("Katalog"), "left behind");
    }

    private static void StoreExport()
    {
        var opened = StoreImport();
        Store().Export(opened, At("export"));
        foreach (string name in (string[])["catalog.json", "source.json", "import-report.json"])
            Check(File.ReadAllBytes(At("export", name)).AsSpan().SequenceEqual(File.ReadAllBytes(opened.Place.At(name))), name);
        Equal(3, Directory.GetFileSystemEntries(At("export")).Length, "nothing else");
        Refused("targetExists", () => Store().Export(opened, At("export")));
        var other = Store().Open("Katalog");
        other.Catalog.Items.First().Set("title", "jinde");
        Store().Save(other);
        Refused("changedOutside", () => Store().Export(opened, At("export2")));
        Check(!Path.Exists(At("export2")), "exported something that the user has not seen");
        Store().Export(other, At("export2"));
        Equal(CatalogOrigin.Edited, CatalogFolder.Verify(At("export2")).Origin, "an edited catalogue is exported as edited");
        var empty = Store().CreateEmpty("Prazdny");
        Store().Export(empty, At("export3"));
        Equal(CatalogOrigin.Created, CatalogFolder.Verify(At("export3")).Origin, "an empty catalogue");
    }

    private static void StoreNames()
    {
        var store = Store();
        foreach (string bad in (string[])["", "  ", " a", "a ", "a.", "..", ".", "a/b", "a\\b", "CON", "a:b", "a*", "x.staging-1", new string('x', 81), "a\nb"]) Check(store.NameProblem(bad) != null, "accepted: " + bad);
        foreach (string good in (string[])["Katalog", "Pohlednice – Příbor 1912", "a.b", "📷"]) Equal(null, store.NameProblem(good), good);
        Equal("Katalog", store.SuggestName(), "first");
        store.CreateEmpty("Katalog");
        Equal("Katalog 2", store.SuggestName(), "second");
        Check(store.NameProblem("KATALOG") != null, "another case is the same folder");
    }
}
