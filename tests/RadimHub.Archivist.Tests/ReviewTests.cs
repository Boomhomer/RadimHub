using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Win32.SafeHandles;
using RadimHub.Archivist;

/// <summary>Regressions of the independent review of AR-03. The names carry the number of the finding.</summary>
internal static partial class Program
{
    private static (string, Action)[] ReviewTests =>
    [
        ("RV-01 a folder exchanged for a link before a write: nothing is written behind the link", SwapBeforeWrite),
        ("RV-01 a folder exchanged for a link before the clean-up: nothing is deleted behind the link", SwapBeforeCleanup),
        ("RV-01 a foreign file under the name of our file survives the clean-up and is reported", ForeignFileSurvives),
        ("RV-01 a file or folder exchanged just before the rename is not published", SwapBeforePublish),
        ("RV-01 a single new file: exchange, collision, failure and cancellation", NewFileSwaps),
        ("RV-01 a running browser export and a native export do not write behind a link", ExportSwaps),
        ("RV-02 repeated links: every choice, every order, only the addressed link changes", RepeatedLinks),
        ("RV-02 a list or cover changed since the analysis is refused, also after saving and loading", ChangedLinks),
        ("RV-03 a copy without the second reading of all values is not a complete export", UnprovenExport),
        ("RV-04 available bytes, recognized format and decodability are separate statements", ImageClaims),
        ("RV-05 export writes exactly the bytes it verified", ExportOneSnapshot),
        ("RV-05 a failure after the target appeared says so", FailureAfterCommit),
        ("RV-05 a damaged report or a foreign source is told apart from an edited catalogue", FolderStates),
        ("RV-06 nothing done to the inputs or to the returned objects changes a confirmed plan", PlanIsFrozen),
        ("RV-06 the confirmation covers the media evidence; a foreign or damaged evidence is refused", ConfirmedEvidence)
    ];

    /// <summary>Exchanges a folder for a junction the way another program would. False when Windows refuses it.</summary>
    private static bool Swap(string folder, string outside)
    {
        try { Directory.Move(folder, folder + ".puvodni"); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
        Junction(folder, outside);
        return true;
    }

    /// <summary>Turns an empty folder into a junction in place. Open handles do not prevent this.</summary>
    private static bool Redirect(string folder, string outside)
    {
        using var handle = CreateFileW(folder, 0x40000000, FileShare.ReadWrite | FileShare.Delete, 0, FileMode.Open, 0x02200000, 0);
        if (handle.IsInvalid) return false;
        byte[] target = Encoding.Unicode.GetBytes(@"\??\" + outside), shown = Encoding.Unicode.GetBytes(outside);
        byte[] data = new byte[16 + target.Length + 2 + shown.Length + 2];
        BitConverter.GetBytes(0xA0000003u).CopyTo(data, 0);
        BitConverter.GetBytes((ushort)(data.Length - 8)).CopyTo(data, 4);
        BitConverter.GetBytes((ushort)target.Length).CopyTo(data, 10);
        BitConverter.GetBytes((ushort)(target.Length + 2)).CopyTo(data, 12);
        BitConverter.GetBytes((ushort)shown.Length).CopyTo(data, 14);
        target.CopyTo(data, 16);
        shown.CopyTo(data, 16 + target.Length + 2);
        return DeviceIoControl(handle, 0x000900A4, data, data.Length, 0, 0, out _, 0);
    }

    private static Exception? Caught(Action action) { try { action(); return null; } catch (Exception error) when (error is not InvalidOperationException) { return error; } }
    private static Exception? CaughtAny(Action action) { try { action(); return null; } catch (Exception error) { return error; } }

    private static void SwapBeforeWrite()
    {
        Save("outside/kontrola.txt", Utf8("kontrola"));
        string before = Snapshot(At("outside"));
        foreach (bool inPlace in (bool[])[false, true])
            foreach (bool sub in (bool[])[false, true])
            {
                string name = $"{(inPlace ? "redirected" : "swapped")}-{(sub ? "sub" : "root")}";
                bool done;
                using (var folder = new NewFolder(At(name), 0))
                {
                    if (sub) folder.AddFolder("blobs");
                    string place = sub ? Path.Combine(folder.Staging, "blobs") : folder.Staging;
                    done = inPlace ? Redirect(place, At("outside")) : Swap(place, At("outside"));
                    var error = Caught(() => folder.Write(sub ? "blobs/a.bin" : "a.bin", Utf8("obsah")));
                    Check(done == (error != null), $"{name}: exchanged {done}, refused {error != null}");
                }
                Equal(before, Snapshot(At("outside")), name + ": behind the link");
                Check(!inPlace || done, "the in-place redirection must really happen, otherwise this proves nothing");
                Check(!Path.Exists(At(name)), name + ": published");
            }
    }

    private static void SwapBeforeCleanup()
    {
        Save("outside/a.bin", Utf8("kontrola")); Save("outside/catalog.json", Utf8("cizi katalog"));
        string before = Snapshot(At("outside"));
        foreach (string at in (string[])["verify", "commit"])
        {
            OutputHooks Hooks(string place) => new(Step: (step, path) =>
            {
                if (step != at) return;
                string staging = Directory.GetDirectories(_root, "*.staging-*").Single(d => !d.EndsWith(".puvodni", StringComparison.Ordinal));
                string folder = place.Length == 0 ? staging : Path.Combine(staging, place);
                // First as a whole, then through an emptied folder that is redirected in place.
                if (!Swap(folder, At("outside"))) { foreach (string file in Directory.GetFiles(folder)) File.Delete(file); if (Directory.GetFileSystemEntries(folder).Length == 0) Check(Redirect(folder, At("outside")), "redirect"); }
                throw new IOException("simulated");
            });
            Caught(() => { using var folder = new NewFolder(At("out"), 0, Hooks("blobs")); folder.AddFolder("blobs"); folder.Write("blobs/a.bin", Utf8("moje")); folder.Publish(default); });
            Equal(before, Snapshot(At("outside")), at + ": a file behind the link of a subfolder");
            foreach (string rest in Directory.GetDirectories(_root, "*staging-*")) Remove(rest);
            string source = Save("in/export.json", Fixture("typical.json"));
            var plan = ImportPlan.Create(CatalogFolder.ReadSource(source));
            Caught(() => CatalogFolder.Apply(source, plan, plan.Id, At("out"), Hooks(""), default));
            Equal(before, Snapshot(At("outside")), at + ": a file behind the link of the staging itself");
            foreach (string rest in Directory.GetDirectories(_root, "*staging-*")) Remove(rest);
            Check(!Path.Exists(At("out")), "published");
        }
    }

    private static void ForeignFileSurvives()
    {
        string source = Save("in/export.json", Fixture("typical.json"));
        var plan = ImportPlan.Create(CatalogFolder.ReadSource(source));
        Exception? error = Caught(() => CatalogFolder.Apply(source, plan, plan.Id, At("out"), new(Step: (step, path) =>
        {
            if (step != "commit") return;
            string mine = Path.Combine(path, "catalog.json");
            File.Delete(mine);
            File.WriteAllText(mine, "cizi");
            throw new IOException("simulated");
        }), default));
        string rest = Directory.GetDirectories(_root, "out.staging-*").SingleOrDefault() ?? throw new InvalidOperationException("the folder with a foreign file was removed");
        Equal("catalog.json", string.Join(' ', Directory.GetFileSystemEntries(rest).Select(Path.GetFileName)), "only the foreign file stays");
        Equal("cizi", File.ReadAllText(Path.Combine(rest, "catalog.json")), "foreign content");
        Equal(Path.GetFileName(rest), error?.Data["archivist.leftover"] as string, "the leftover is reported");
        Check(!Path.Exists(At("out")), "published");
    }

    private static void SwapBeforePublish()
    {
        Save("outside/kontrola.txt", Utf8("kontrola"));
        string before = Snapshot(At("outside"));
        // After the last verification of the bytes, in the moment when the folders must be let go for the rename.
        void Run(string name, Action<string> exchange)
        {
            bool reached = false;
            var error = Caught(() =>
            {
                using var folder = new NewFolder(At(name), 0, new(Step: (step, path) => { if (step is "commit" or "release") { try { exchange(path); reached = true; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } } }));
                folder.AddFolder("blobs");
                folder.Write("blobs/a.bin", Utf8("moje"));
                folder.Write("manifest.json", Utf8("{}"));
                folder.Publish(default);
            });
            Check(reached, name + ": the exchange did not happen");
            Check(!Path.Exists(At(name)) && error is MigrationException { Code: "targetChanged" }, $"{name}: a foreign content was published, error {(error as MigrationException)?.Code ?? error?.GetType().Name ?? "none"}");
            Equal(before, Snapshot(At("outside")), name + ": behind the link");
        }
        Run("file", path => { File.Delete(Path.Combine(path, "manifest.json")); File.WriteAllText(Path.Combine(path, "manifest.json"), "{}"); });
        Run("edited", path => { if (File.ReadAllText(Path.Combine(path, "manifest.json")) == "{}") File.WriteAllText(Path.Combine(path, "manifest.json"), "[]"); });
        Run("folder", path => { if (Swap(Path.Combine(path, "blobs"), At("outside"))) return; throw new IOException(); });
        Run("added", path => File.WriteAllText(Path.Combine(path, "cizi.txt"), "x"));
    }

    private static void NewFileSwaps()
    {
        Save("outside/kontrola.txt", Utf8("kontrola"));
        string before = Snapshot(At("outside"));
        bool exchanged = false;
        var error = Caught(() => NewFile.Write(At("a.json"), Utf8("moje"), new(Step: (step, path) =>
        {
            try { File.Delete(path); File.WriteAllText(path, "cizi"); exchanged = true; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        })));
        if (exchanged) Check(error != null && Directory.GetFiles(_root, "a.json.staging-*").Any(f => File.ReadAllText(f) == "cizi"), "a foreign file was published or deleted");
        else Equal("moje", File.ReadAllText(At("a.json")), "content");
        foreach (string step in (string[])["verify", "commit"])
        {
            Caught(() => NewFile.Write(At("b.json"), Utf8("moje"), new(Step: (s, _) => { if (s == step) throw new IOException("simulated"); })));
            Check(!File.Exists(At("b.json")), "published at " + step);
        }
        Equal(0, Directory.GetFiles(_root, "b.json*").Length, "staging left behind");
        Refused("targetExists", () => NewFile.Write(At("c.json"), Utf8("moje"), new(Step: (s, _) => { if (s == "commit") File.WriteAllText(At("c.json"), "cizi"); })));
        Equal("cizi 1", $"{File.ReadAllText(At("c.json"))} {Directory.GetFiles(_root, "c.json*").Length}", "a collision at the last moment");
        Equal(before, Snapshot(At("outside")), "outside");
    }

    private static void ExportSwaps()
    {
        Save("outside/kontrola.txt", Utf8("kontrola"));
        string before = Snapshot(At("outside"));
        using (var server = new BrowserExportServer(At("export"), FreePort()))
        {
            var run = server.RunAsync();
            using var page = new Page(server.Address);
            page.Post("/begin", Begin(2)).Wait();
            page.Blob("a", Image("jpg", 1)).Wait();
            bool swapped = Swap(Path.Combine(Directory.GetDirectories(_root, "export.staging-*").Single(), "blobs"), At("outside"));
            CaughtAny(() => page.Blob("b", Image("jpg", 2)).Wait());
            Equal(before, Snapshot(At("outside")), "a blob was written behind the link, swapped " + swapped);
            if (Task.WaitAny([run], 200) < 0) page.Post("/abort", []).Wait();
            CaughtAny(() => run.GetAwaiter().GetResult());
            Equal(before, Snapshot(At("outside")), "browser export, swapped " + swapped);
            Equal(1, Directory.GetFiles(At("outside")).Length, "a blob was written behind the link");
        }
        foreach (string rest in Directory.GetDirectories(_root, "*staging-*")) Remove(rest);
        string source = Save("in/export.json", Fixture("typical.json"));
        var plan = ImportPlan.Create(CatalogFolder.ReadSource(source));
        CatalogFolder.Apply(source, plan, plan.Id, At("catalogue"));
        Junction(At("odkaz"), At("outside"));
        Check(Caught(() => CatalogFolder.Export(At("catalogue"), At("odkaz", "kopie"))) is IOException, "exported through a link");
        Equal(before, Snapshot(At("outside")), "native export");
    }

    // Two records that 1.7.0 takes for the same one: the exact ID of the link is among the candidates, but it is not certain.
    private static string Doubles(string links, string cover = "null") =>
        $$"""{"postcards":[{"id":"P1","title":"a"},{"id":"P1 ","title":"b"},{"id":"P2","title":"c"}],"collections":[{"id":"S","postcardIds":[{{links}}],"coverPostcardId":{{cover}}}]}""";
    private static JsonObject[] Open(NativeCatalog catalog) => [.. catalog.Conflicts.Select(c => c!.AsObject()).Where(c => c.ContainsKey("field"))];
    private static string[] Links(NativeCatalog catalog) => [.. catalog.Collections[0]!["postcardIds"]!.AsArray().Select(l => l?.ToJsonString() ?? "null")];

    private static void RepeatedLinks()
    {
        string[] raw = ["\"P1\"", "\"P2\"", "\"P1 \"", "\"P1\"", "\" P1\"", "\"P1\""];
        int tried = 0;
        foreach (int[] order in Permutations([0, 1, 2, 3, 4]))
            for (int choices = 0; choices < 32; choices++, tried++)
            {
                var catalog = Plan(Doubles(string.Join(',', raw), "\"P1\"")).Catalog;
                var conflicts = Open(catalog).Where(c => (string)c["field"]! == "postcardIds").ToArray();
                Equal(5, conflicts.Length, "conflicts");
                string[] expected = raw.ToArray();
                foreach (int at in order)
                {
                    var conflict = conflicts[at];
                    int position = int.Parse(((string)conflict["source"]!).Split('/')[^1]);
                    string chosen = (choices >> at & 1) == 0 ? "P1" : "P1 ";
                    // Half of the runs go through the file after every decision.
                    if ((tried & 1) == 1) { catalog = NativeCatalog.Load(catalog.ToBytes()); conflicts = [.. Open(catalog).Where(c => (string)c["field"]! == "postcardIds")]; conflict = conflicts[at]; }
                    catalog.ResolveLink((string)conflict["id"]!, chosen);
                    expected[position] = JsonValue.Create(chosen).ToJsonString();
                    if (!Links(catalog).SequenceEqual(expected)) throw new InvalidOperationException($"order {string.Join(',', order)}, choices {choices}: {string.Join(' ', Links(catalog))} instead of {string.Join(' ', expected)}");
                    Check(conflict["value"]!.ToJsonString() == raw[position] && (string)conflict["chosen"]! == chosen && (string)conflict["state"]! == "resolved", "history");
                }
                Equal("P1", (string)catalog.Collections[0]!["coverPostcardId"]!, "cover");
            }
        Equal(3840, tried, "combinations");
        static IEnumerable<int[]> Permutations(int[] items) => items.Length == 1 ? [items] : items.SelectMany(i => Permutations([.. items.Where(o => o != i)]).Select(rest => (int[])[i, .. rest]));
    }

    private static void ChangedLinks()
    {
        NativeCatalog Changed(string links, Action<JsonObject> edit, string cover = "null")
        {
            var catalog = Plan(Doubles(links, cover)).Catalog;
            edit(catalog.Collections[0]!.AsObject());
            return NativeCatalog.Load(catalog.ToBytes());
        }
        void Refuse(string name, NativeCatalog catalog, string field, int number = 0)
        {
            byte[] before = catalog.ToBytes();
            string id = (string)Open(catalog).Where(c => (string)c["field"]! == field).ElementAt(number)["id"]!;
            var error = CaughtAny(() => catalog.ResolveLink(id, "P1 ")) as MigrationException;
            Equal("linkChanged", error?.Code, name);
            Check(catalog.ToBytes().AsSpan().SequenceEqual(before), name + ": a refusal changed the catalogue");
        }
        const string two = "\"P1\",\"P2\",\"P1\"";
        // One of two equal links is gone: nobody can say which of the two conflicts is left.
        Refuse("removed", Changed(two, c => c["postcardIds"]!.AsArray().RemoveAt(0)), "postcardIds");
        Refuse("removed, second", Changed(two, c => c["postcardIds"]!.AsArray().RemoveAt(0)), "postcardIds", 1);
        Refuse("added", Changed(two, c => c["postcardIds"]!.AsArray().Insert(0, "P1")), "postcardIds");
        Refuse("emptied", Changed(two, c => c["postcardIds"] = new JsonArray()), "postcardIds");
        Refuse("list gone", Changed(two, c => c.Remove("postcardIds")), "postcardIds");
        Refuse("cover changed", Changed("", c => c["coverPostcardId"] = "P2", "\"P1\""), "coverPostcardId");
        Refuse("cover gone", Changed("", c => c.Remove("coverPostcardId"), "\"P1\""), "coverPostcardId");
        var without = Plan(Doubles(two)).Catalog;
        without.Collections.Clear();
        Refuse("collection gone", without, "postcardIds");
        // A change of other links does not touch the address.
        var other = Changed(two, c => { c["postcardIds"]!.AsArray().RemoveAt(1); c["postcardIds"]!.AsArray().Insert(0, "P3"); });
        other.ResolveLink((string)Open(other)[1]["id"]!, "P1 ");
        Equal("\"P3\" \"P1\" \"P1 \"", string.Join(' ', Links(other)), "an unrelated change");
        // A lost address stays lost, even when a later decision makes the count fit again.
        var lost = Changed("\"P1\",\"P1\",\"P1 \"", c => c["postcardIds"]!.AsArray().RemoveAt(0));
        lost.ResolveLink((string)Open(lost)[2]["id"]!, "P1");
        Refuse("a count that fits by accident", lost, "postcardIds");
        Refused("unknownConflict", () => { var done = Plan(Doubles(two)).Catalog; string id = (string)Open(done)[0]["id"]!; done.ResolveLink(id, "P1"); done.ResolveLink(id, "P1 "); });
    }

    private static void UnprovenExport()
    {
        int n = 0;
        foreach (int? rechecked in (int?[])[null, 0, 1, 3, 2])
        {
            string target = At("export" + n++);
            using var server = new BrowserExportServer(target, FreePort());
            var run = server.RunAsync();
            using var page = new Page(server.Address);
            page.Post("/begin", Begin(2)).Wait();
            page.Blob("a", Image("jpg", 1)).Wait();
            page.Blob("b", Image("jpg", 2)).Wait();
            var finish = Finish(rechecked ?? 0);
            if (rechecked == null) finish.Remove("recheckedKeys");
            page.Post("/finish", finish).Wait();
            var export = BrowserExport.Load(target);
            Equal((rechecked == 2, rechecked == 2), (run.Result.Complete, export.Complete), "rechecked " + rechecked);
            Equal(rechecked == 2 ? "" : "consistencyNotProven", string.Join(' ', export.Problems), "reason");
        }
        // A manifest that only claims to be complete.
        string manifest = At("export4", "manifest.json");
        File.WriteAllText(manifest, File.ReadAllText(manifest).Replace("\"recheckedKeys\": 2", "\"recheckedKeys\": 1", StringComparison.Ordinal));
        Check(!BrowserExport.Load(At("export4")).Complete, "an unproven manifest");
    }

    private static void FailureAfterCommit()
    {
        string source = Save("in/export.json", Fixture("typical.json"));
        var plan = ImportPlan.Create(CatalogFolder.ReadSource(source));
        OutputHooks damage = new(Step: (step, path) => { if (step == "published") File.AppendAllText(Path.Combine(path, "source.json"), " "); });
        var error = Caught(() => CatalogFolder.Apply(source, plan, plan.Id, At("out"), damage, default)) as MigrationException;
        Check(error is { Code: "verifyFailed", Published: true } && Directory.Exists(At("out")), "the failure does not say that the target exists");
        CatalogFolder.Apply(source, plan, plan.Id, At("good"));
        error = Caught(() => CatalogFolder.Export(At("good"), At("copy"), damage, default)) as MigrationException;
        Check(error is { Code: "verifyFailed", Published: true } && CatalogFolder.Verify(At("good")).Unchanged, "export");
        // A cancellation after the commit point comes too late and must not report a failure.
        using var cancel = new CancellationTokenSource();
        CatalogFolder.Apply(source, plan, plan.Id, At("late"), new(Step: (step, _) => { if (step is "release" or "published") cancel.Cancel(); }), cancel.Token);
        Check(CatalogFolder.Verify(At("late")).Unchanged, "late cancellation");
    }

    private static void ImageClaims()
    {
        byte[] good = Image("jpg", 1), broken = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3], text = Utf8("toto neni obrazek"), psd = [.. "8BPS"u8, 0, 1, 0, 0], thumb = Image("jpg", 9);
        var catalog = Catalog(Record("good", Front("good_front", "good.jpg")), Record("text", Front("text_front", "text.jpg")), Record("empty", Front("", "empty.jpg")), Record("psd", Front("", "foto.psd")),
            Record("broken", Front("broken_front")), Record("mixed", Front("mixed_front", "mixed.jpg")), Record("thumb", Front("thumb_front")),
            Record("embedded", "\"imageFront\":\"data:image/png;base64,iVBORw0KGgoAAAANSUhEUg==\""), Record("embeddedBad", "\"imageFront\":\"data:image/png;base64,AAAA\""), Record("embeddedText", "\"imageFront\":\"data:nesmysl\""));
        var disk = Disk(("good.jpg", good), ("text.jpg", text), ("empty.jpg", []), ("foto.psd", psd), ("mixed.jpg", text));
        var browser = Browser(("good_front", good), ("text_front", text), ("broken_front", broken), ("mixed_front", good), ("thumb_front", thumb), ("thumb_front-thumb", thumb));
        var result = Concordance.Build(catalog, disk, browser);
        Equal("good:BothMatch text:Doubtful empty:Doubtful psd:Doubtful broken:BrowserOnly mixed:BothConflict thumb:Doubtful embedded:Embedded embeddedBad:Doubtful embeddedText:Doubtful", string.Join(' ', result.Slots.Select(s => $"{s.Slot.RecordId}:{s.Status}")), "statuses");
        string Flags(string id) => string.Join(' ', result.Slots.Single(s => s.Slot.RecordId == id).Flags);
        Equal("notAnImage|emptyFile|notAnImage||notAnImage|sameAsThumbnail|embeddedNotAnImage", string.Join('|', ((string[])["text", "empty", "psd", "broken", "mixed", "thumb", "embeddedBad"]).Select(Flags)), "flags");
        // A recognized header says nothing about the rest of the file, so no output may claim a verified picture.
        var details = result.Details();
        string all = details.ToJsonString() + disk.Summary().ToJsonString() + browser.Summary().ToJsonString() + disk.ToJson().ToJsonString();
        Check(!all.Contains("verifiedSources", StringComparison.Ordinal), "bytes are called verified originals");
        foreach (var summary in (JsonObject[])[result.Summary(), disk.Summary(), browser.Summary()]) Equal("notVerified", (string?)summary["decoding"], "decoding");
        Equal("4 1", $"{disk.Summary()["notRecognized"]} {disk.Summary()["recognizedFormat"]}", "disk summary");
        Check(details["media"]!.AsArray().All(m => (string?)m!["decoding"] == "notVerified"), "each slot");
        Check(result.Slots.Single(s => s.Slot.RecordId == "text").Files.Count == 2, "the doubtful bytes stay listed");
    }

    private static string Imported(string name, string fixture = "edge-cases.json", JsonObject? media = null)
    {
        string source = Save($"in/{name}.json", Fixture(fixture));
        var plan = ImportPlan.Create(CatalogFolder.ReadSource(source), media);
        CatalogFolder.Apply(source, plan, plan.Id, At(name));
        return At(name);
    }

    private static void ExportOneSnapshot()
    {
        string folder = Imported("out");
        byte[] before = File.ReadAllBytes(Path.Combine(folder, "catalog.json"));
        var edited = NativeCatalog.Load(before);
        edited.Items.First().Set("title", "zmeneno mezitim");
        bool changed = false;
        CatalogFolder.Export(folder, At("copy"), new(Step: (step, _) =>
        {
            if (step != "read") return;
            try { File.WriteAllBytes(Path.Combine(folder, "catalog.json"), edited.ToBytes()); changed = true; } catch (IOException) { }
        }), default);
        Check(File.ReadAllBytes(At("copy", "catalog.json")).AsSpan().SequenceEqual(before), "the export contains something else than what was verified; changed meanwhile: " + changed);
        File.WriteAllBytes(Path.Combine(folder, "catalog.json"), before);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Check(CaughtAny(() => CatalogFolder.Export(folder, At("cancelled"), cancel.Token)) is OperationCanceledException && !Path.Exists(At("cancelled")), "cancelled");
        Equal(0, Directory.GetDirectories(_root, "*staging-*").Length, "staging left behind");
        // A catalogue edited by the user is exported as it is, with the unchanged evidence.
        File.WriteAllBytes(Path.Combine(folder, "catalog.json"), edited.ToBytes());
        CatalogFolder.Export(folder, At("edited"));
        foreach (string file in (string[])["catalog.json", "source.json", "import-report.json"]) Check(File.ReadAllBytes(Path.Combine(folder, file)).AsSpan().SequenceEqual(File.ReadAllBytes(At("edited", file))), file);
    }

    private static void FolderStates()
    {
        string folder = Imported("out"), other = Imported("other", "typical.json");
        byte[] Keep(string name) => File.ReadAllBytes(Path.Combine(folder, name));
        byte[] catalog = Keep("catalog.json"), source = Keep("source.json"), report = Keep("import-report.json");
        void State(string expected, string name, byte[]? bytes)
        {
            string file = Path.Combine(folder, name);
            byte[] original = File.ReadAllBytes(file);
            if (bytes == null) File.Delete(file); else File.WriteAllBytes(file, bytes);
            foreach (var action in (Action[])[() => CatalogFolder.Verify(folder), () => CatalogFolder.Export(folder, At("export"))])
            {
                var error = CaughtAny(action);
                Equal(expected, (error as MigrationException)?.Code ?? error?.GetType().Name ?? "accepted", $"{name} {(bytes == null ? "missing" : "changed")}");
            }
            Check(!Path.Exists(At("export")), "exported");
            File.WriteAllBytes(file, original);
        }
        State("reportDamaged", "import-report.json", [.. report[..^2], .. " }"u8]);
        State("reportDamaged", "import-report.json", Utf8(Encoding.UTF8.GetString(report).Replace("\"conflict\"", "\"info\"", StringComparison.Ordinal)));
        State("reportDamaged", "import-report.json", report[..^20]);
        State("reportDamaged", "import-report.json", null);
        State("reportDamaged", "import-report.json", File.ReadAllBytes(Path.Combine(other, "import-report.json")));
        State("sourceDamaged", "source.json", [.. source, (byte)' ']);
        State("sourceDamaged", "source.json", null);
        State("foreignCatalog", "catalog.json", File.ReadAllBytes(Path.Combine(other, "catalog.json")));
        State("invalidNative", "catalog.json", Utf8(Encoding.UTF8.GetString(catalog).Replace("\"setAside\"", "\"x\"", StringComparison.Ordinal)));
        Check(CatalogFolder.Verify(folder).Unchanged, "as imported");
        var edited = NativeCatalog.Load(catalog);
        edited.Items.First().Set("title", "upraveno");
        File.WriteAllBytes(Path.Combine(folder, "catalog.json"), edited.ToBytes());
        Check(!CatalogFolder.Verify(folder).Unchanged, "edited");
    }

    private static void PlanIsFrozen()
    {
        byte[] source = Fixture("edge-cases.json"), original = source.ToArray();
        string path = Save("in/export.json", original);
        var plan = ImportPlan.Create(source);
        string id = plan.Id, report = plan.Details().ToJsonString();
        Array.Fill(source, (byte)' ');
        plan.Catalog.Items.First().Set("title", "podvrzeno");
        plan.Catalog.Root["setAside"] = new JsonArray();
        plan.Catalog.Conflicts.Clear();
        plan.Details()["planId"] = "x";
        if (plan.Findings is IList<Finding> { IsReadOnly: false } list) { try { list.Clear(); } catch (NotSupportedException) { } }
        Equal(report, plan.Details().ToJsonString(), "the report changed");
        Parallel.Invoke(() => CatalogFolder.Apply(path, plan, id, At("one")), () => CatalogFolder.Apply(path, plan, id, At("two")));
        foreach (string target in (string[])["one", "two"])
        {
            Check(File.ReadAllBytes(At(target, "source.json")).AsSpan().SequenceEqual(original), "source");
            Equal(plan.CatalogSha256, StrictJson.Sha256(File.ReadAllBytes(At(target, "catalog.json"))), "catalogue");
            Equal(report, StrictJson.Parse(File.ReadAllBytes(At(target, "import-report.json"))).ToJsonString(), "the written report is not the confirmed one");
        }
    }

    private static void ConfirmedEvidence()
    {
        string path = Save("in/export.json", Fixture("typical.json"));
        var bare = ImportPlan.Create(File.ReadAllBytes(path));
        JsonObject Evidence(int seed) => Concordance.Build(bare.Catalog, Disk(("foto/Žluťoučký kůň – 📷.webp", Image("webp", seed))), null).Details();
        var media = Evidence(1);
        var plan = ImportPlan.Create(File.ReadAllBytes(path), media);
        Check(plan.Id != bare.Id && plan.Id != ImportPlan.Create(File.ReadAllBytes(path), Evidence(2)).Id, "the number does not cover the evidence");
        byte[] written = StrictJson.Write(media);
        media["media"]!.AsArray().Clear();
        Check(StrictJson.Identical(plan.Catalog.Media, StrictJson.Parse(written)), "the plan followed a change of the evidence");
        Save("media.json", written);
        // A consent given to the plan without the evidence is not a consent to this plan.
        Equal(6, Run("apply", path, "--plan", bare.Id, "--target", At("out"), "--concordance", At("media.json")).Code, "an old consent");
        Check(!Path.Exists(At("out")), "written without a consent");
        var shown = Run("analyze", path, "--concordance", At("media.json"));
        Equal((0, plan.Id), (shown.Code, (string?)JsonNode.Parse(shown.Output)!["planId"]), "the number with the evidence is shown beforehand");
        Equal(6, Run("apply", path, "--plan", plan.Id, "--target", At("out")).Code, "the number with evidence used without it");
        Equal(0, Run("apply", path, "--plan", plan.Id, "--target", At("out"), "--concordance", At("media.json")).Code, "apply");
        void Bad(string code, Action<JsonObject> change) { var copy = StrictJson.Parse(written).AsObject(); change(copy); Refused(code, () => ImportPlan.Create(File.ReadAllBytes(path), copy)); }
        Bad("foreignMedia", m => m["sourceSha256"] = new string('0', 64));
        Bad("invalidMedia", m => m["format"] = "x");
        Bad("invalidMedia", m => m["version"] = 2);
        Bad("invalidMedia", m => m.Remove("media"));
        Bad("invalidMedia", m => m["media"]!.AsArray().RemoveAt(0));
        Bad("invalidMedia", m => m["media"]![0]!["record"] = "P999999");
        Bad("invalidMedia", m => m["media"]!.AsArray().Add(m["media"]![0]!.DeepClone()));
        Equal(6, Run("analyze", Save("in/jiny.json", Fixture("edge-cases.json")), "--concordance", At("media.json")).Code, "foreign evidence on the command line");
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share, nint security, FileMode disposition, uint flags, nint template);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle handle, uint code, byte[] input, int length, nint output, int outputLength, out int returned, nint overlapped);
}
