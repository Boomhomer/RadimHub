using System.Net;
using System.Text.Json.Nodes;
using RadimHub.Archivist;

internal static partial class Program
{
    private static (string, Action)[] MediaTests =>
    [
        ("Declared slots: sides, pages of components, aliases, embedded data; the plan never calls them verified", DeclaredSlots),
        ("Disk inventory: hashes, formats by content, problems; the folder is untouched", DiskEvidence),
        ("Browser export: exact bytes, keys and digests through the local server; nothing is published early", BrowserTransfer),
        ("Browser export: missing database, interruption, altered transfer, foreign page and damaged folder", BrowserFailures),
        ("Concordance: every status on disk, in the browser, in both, in neither and with unknown sources", Statuses),
        ("Concordance: shared, draft, reused and thumbnail keys, second copies, orphans, equal contents and remapping", KeyDoubts),
        ("The media evidence travels with the native catalogue and is bound to its source", MediaInCatalogue)
    ];

    // Small but genuine headers; the rest only makes the contents different.
    private static byte[] Image(string format, int seed, int length = 600)
    {
        byte[] head = format switch { "jpg" => [0xFF, 0xD8, 0xFF, 0xE0], "png" => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], "webp" => [.. "RIFF"u8, 1, 2, 3, 4, .. "WEBP"u8], "tif" => [0x49, 0x49, 0x2A, 0], _ => [1, 2, 3, 4] };
        byte[] bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        head.CopyTo(bytes, 0);
        return bytes;
    }

    private static void DeclaredSlots()
    {
        var plan = ImportPlan.Create(Fixture("typical.json"));
        var slots = MediaSlot.Declared(plan.Catalog).ToArray();
        Equal("P000001 front,P000001 back,P000002 front,P000002 back,P000002 components/0/pages/2,P000002 components/1/pages/0,P000003 front,P000004 front", string.Join(',', slots.Select(s => $"{s.RecordId} {s.Role}")), "slots");
        Check(slots.Where(s => s.IsPage).All(s => s.Path.Length == 0 && s.Key.Length > 0), "pages exist only under a browser key");
        Equal("[\"envelope-1\",\"front\"]", slots.Single(s => s.Role == "components/1/pages/0").PartId!.ToJsonString(), "part");
        var declared = plan.Summary()["declaredMedia"]!;
        Equal((false, 8, 6, 2, 2), ((bool)declared["verified"]!, (int)declared["slots"]!, (int)declared["withRelativePath"]!, (int)declared["withBrowserKeyOnly"]!, (int)declared["componentPages"]!), "summary");
        Equal(1, MediaSlot.Declared(ImportPlan.Create(Fixture("edge-cases.json")).Catalog).Count(s => s.Embedded), "embedded");
    }

    private static void DiskEvidence()
    {
        byte[] photo = Image("jpg", 1);
        Save("media/1912/a.jpg", photo); Save("media/kopie/a.png", photo); Save("media/Pr\u030Ciklad.webp", Image("webp", 2)); Save("media/cti.txt", Utf8("text")); Save("media/prazdny.jpg", []); Save("jinde/x.jpg", photo);
        string before = Snapshot(_root);
        var inventory = DiskInventory.Scan(At("media"));
        Equal(before, Snapshot(_root), "the scan touched something");
        Equal("1912/a.jpg:jpg|Pr\u030Ciklad.webp:webp|cti.txt:bin|kopie/a.png:jpg|prazdny.jpg:bin", string.Join('|', inventory.Files.Select(f => $"{f.Path}:{f.Format}")), "files");
        Equal(StrictJson.Sha256(photo), inventory.Files.Single(f => f.Path == "1912/a.jpg").Sha256, "digest");
        Check(inventory.Complete, "complete");
        var loaded = DiskInventory.Load(StrictJson.Write(inventory.ToJson()));
        Check(loaded.Files.SequenceEqual(inventory.Files) && loaded.Complete, "round trip");
        using (new FileStream(At("media", "1912", "a.jpg"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var partial = DiskInventory.Scan(At("media"));
            Check(!partial.Complete && partial.Problems.Single() == ("1912/a.jpg", "unreadable"), "a locked file is a problem, not a missing file");
            Check(!DiskInventory.Load(StrictJson.Write(partial.ToJson())).Complete, "the doubt survives saving");
        }
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        try { DiskInventory.Scan(At("media"), cancel.Token); throw new InvalidOperationException("not cancelled"); } catch (OperationCanceledException) { }
        Refused("invalidInventory", () => DiskInventory.Load(Utf8("{}")));
    }

    private static int FreePort() { using var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0); probe.Start(); return ((IPEndPoint)probe.LocalEndpoint).Port; }

    private sealed class Page(Uri address) : IDisposable
    {
        private readonly HttpClient _client = new();
        internal async Task<HttpStatusCode> Post(string path, byte[] body, string? origin = null)
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, address + path) { Content = new ByteArrayContent(body) };
            message.Headers.Add("Origin", origin ?? address.GetLeftPart(UriPartial.Authority));
            using var response = await _client.SendAsync(message);
            return response.StatusCode;
        }
        internal Task<HttpStatusCode> Post(string path, JsonObject body) => Post(path, Utf8(body.ToJsonString()));
        internal Task<HttpStatusCode> Blob(string key, byte[] bytes, string? sha = null) =>
            Post($"/blob?key={Uri.EscapeDataString(key)}&type=image%2Fjpeg&name=&modified=1700000000000&bytes={bytes.Length}&sha256={sha ?? StrictJson.Sha256(bytes)}", bytes);
        internal Task<string> Get() => _client.GetStringAsync(address);
        public void Dispose() => _client.Dispose();
    }

    private static JsonObject Begin(int keys) => new() { ["version"] = 1, ["stores"] = new JsonArray("images"), ["keyCount"] = keys };
    private static JsonObject Finish(int rechecked, params string[] problems) => new() { ["problems"] = new JsonArray([.. problems.Select(p => (JsonNode)new JsonObject { ["ordinal"] = 0, ["reason"] = p })]), ["recheckedKeys"] = rechecked };

    /// <summary>Plays the part of the page. The real page in a real browser is covered by tools/browser.test.js.</summary>
    private static BrowserExport Exported(string target, (string Key, byte[] Bytes)[] blobs, params string[] problems)
    {
        using var server = new BrowserExportServer(target, FreePort());
        var run = server.RunAsync();
        using var page = new Page(server.Address);
        Equal(HttpStatusCode.OK, page.Post("/begin", Begin(blobs.Length + problems.Length)).Result, "begin");
        foreach (var (key, bytes) in blobs) Equal(HttpStatusCode.OK, page.Blob(key, bytes).Result, key);
        Check(!Directory.Exists(target), "published before the end");
        Equal(HttpStatusCode.OK, page.Post("/finish", Finish(blobs.Length + problems.Length, problems)).Result, "finish");
        Equal(new BrowserExportResult(true, problems.Length == 0, blobs.Length, null), run.Result, "result");
        return BrowserExport.Load(target);
    }

    private static void BrowserTransfer()
    {
        (string, byte[])[] blobs = [("P000001_front", Image("jpg", 1, 400_000)), ("img:1912/žluť + kůň &=?.png", Image("png", 2)), ("__draft___envelope-1_front", Image("webp", 3)), ("../../x", Image("tif", 4)), ("prázdný", []), ("P000001_front-thumb", Image("jpg", 5))];
        var export = Exported(At("export"), blobs);
        Check(export.Complete, "complete");
        Check(export.Blobs.Select(b => b.Key).SequenceEqual(blobs.Select(b => b.Item1), StringComparer.Ordinal), "keys");
        // The file names are generated; a key is data and never becomes a path.
        Equal("000001.jpg 000002.png 000003.webp 000004.tif 000005.bin 000006.jpg", string.Join(' ', Directory.GetFiles(At("export", "blobs")).Select(Path.GetFileName).Order(StringComparer.Ordinal)), "names");
        for (int i = 0; i < blobs.Length; i++) Check(File.ReadAllBytes(At("export", "blobs", export.Blobs[i].File)).AsSpan().SequenceEqual(blobs[i].Item2), "bytes of " + blobs[i].Item1);
        Equal((5, 1), ((int)export.Summary()["originalKeys"]!, (int)export.Summary()["thumbnailKeys"]!), "summary");
        Equal(1, Directory.GetFileSystemEntries(_root).Length, "staging left behind");
        var partial = Exported(At("partial"), blobs[..2], "blobNotReadable");
        Check(!partial.Complete && partial.Problems.SequenceEqual(["blobNotReadable"]), "a database with an unreadable blob is incomplete");
    }

    private static void BrowserFailures()
    {
        void Session(string expected, Func<BrowserExportServer, Page, Task> play)
        {
            using var server = new BrowserExportServer(At("export"), FreePort());
            var run = server.RunAsync();
            using var page = new Page(server.Address);
            play(server, page).Wait();
            string outcome;
            try { var result = run.GetAwaiter().GetResult(); outcome = $"{result.Exported}:{result.Reason}"; } catch (MigrationException error) { outcome = error.Code; }
            Equal(expected, outcome, "outcome");
            Equal(0, Directory.GetFileSystemEntries(_root).Length, expected + " left something behind");
        }
        // Unknown is reported as unknown: no folder with zero images that could be mistaken for an empty database.
        Session("False:databaseNotFound", async (_, page) => await page.Post("/unavailable", new JsonObject { ["reason"] = "databaseNotFound" }));
        Session("exportInterrupted", async (_, page) => { await page.Post("/begin", Begin(2)); await page.Blob("a", Image("jpg", 1)); await page.Post("/abort", []); });
        Session("transferDamaged", async (_, page) => { await page.Post("/begin", Begin(1)); await page.Blob("a", Image("jpg", 1), StrictJson.Sha256(Image("jpg", 2))); });
        Session("False:databaseNotFound", async (server, page) =>
        {
            string html = await page.Get();
            Check(html.Contains("readonly", StringComparison.Ordinal), "a read-only transaction");
            foreach (string writing in (string[])["readwrite", ".put(", ".add(", ".delete(", ".clear(", "deleteDatabase", "createObjectStore"]) Check(!html.Contains(writing, StringComparison.Ordinal), "the page may only read: " + writing);
            Equal(HttpStatusCode.NotFound, await page.Post("/begin", Utf8("{}"), "https://example.org"), "foreign origin");
            Equal(HttpStatusCode.Conflict, await page.Blob("a", [1]), "a blob before the beginning");
            using var other = new Page(new Uri(server.Address.GetLeftPart(UriPartial.Authority) + "/archivist-export-0"));
            Equal(HttpStatusCode.NotFound, await other.Post("/begin", Begin(0)), "unknown path");
            await page.Post("/unavailable", new JsonObject { ["reason"] = "databaseNotFound" });
        });
        using (var server = new BrowserExportServer(At("export"), FreePort()))
        {
            using var cancel = new CancellationTokenSource();
            var run = server.RunAsync(cancel.Token);
            using var page = new Page(server.Address);
            page.Post("/begin", Begin(1)).Wait();
            page.Blob("a", Image("jpg", 1)).Wait();
            cancel.Cancel();
            try { run.GetAwaiter().GetResult(); throw new InvalidOperationException("not cancelled"); } catch (OperationCanceledException) { }
            Equal(0, Directory.GetFileSystemEntries(_root).Length, "cancellation left something behind");
        }
        int port = FreePort();
        using (new BrowserExportServer(At("export"), port)) Refused("portInUse", () => new BrowserExportServer(At("export"), port).Dispose());

        Exported(At("export"), [("a", Image("jpg", 1)), ("b", Image("jpg", 2))]);
        Refused("targetExists", () => new BrowserExportServer(At("export"), FreePort()).Dispose());
        byte[] blob = File.ReadAllBytes(At("export", "blobs", "000001.jpg"));
        blob[300] ^= 1;
        File.WriteAllBytes(At("export", "blobs", "000001.jpg"), blob);
        File.Delete(At("export", "blobs", "000002.jpg"));
        var damaged = BrowserExport.Load(At("export"));
        Check(!damaged.Complete && damaged.Blobs.All(b => b.Damaged), "a changed and a missing blob are both damaged");
        string manifest = File.ReadAllText(At("export", "manifest.json"));
        foreach (string name in (string[])["../../a.jpg", "000002.jpg", "C:a.jpg", "000001.jpg:s"])
        {
            File.WriteAllText(At("export", "manifest.json"), manifest.Replace("\"000001.jpg\"", JsonValue.Create(name).ToJsonString(), StringComparison.Ordinal));
            Refused("invalidExport", () => BrowserExport.Load(At("export")));
        }
    }

    private static string Record(string id, string fields) => $$"""{"id":"{{id}}","documentType":"postcard",{{fields}}}""";
    private static string Front(string key = "", string path = "", string name = "") => $"\"imageFrontKey\":\"{key}\",\"imageFrontRelativePath\":\"{path}\",\"imageFrontFileName\":\"{name}\"";
    private static NativeCatalog Catalog(params string[] records) => Plan($$"""{"postcards":[{{string.Join(',', records)}}]}""").Catalog;
    private static DiskInventory Disk(params (string Path, byte[] Bytes)[] files) => new([.. files.Select(f => new DiskFile(f.Path, f.Bytes.Length, StrictJson.Sha256(f.Bytes), ImageFormat.Of(f.Bytes)))], []);
    private static BrowserExport Browser(params (string Key, byte[] Bytes)[] blobs) =>
        new("", true, [.. blobs.Select((b, i) => new BrowserBlob(b.Key, $"{i + 1:D6}.jpg", b.Bytes.Length, StrictJson.Sha256(b.Bytes), "image/jpeg", ImageFormat.Of(b.Bytes), false))], []);

    private static void Statuses()
    {
        byte[] a = Image("jpg", 1), b = Image("jpg", 2);
        var catalog = Catalog(
            Record("both", Front("both_front", "d/both.jpg")), Record("conflict", Front("conflict_front", "d/conflict.jpg")), Record("browser", Front("browser_front")), Record("browserPath", Front("browserPath_front", "d/gone.jpg")),
            Record("disk", Front("disk_front", "d/disk.jpg")), Record("diskOnlyPath", Front("", "d/plain.jpg")), Record("missing", Front("missing_front", "d/missing.jpg")), Record("unsafe", Front("", "../x.jpg")),
            Record("unsafeKey", Front("unsafeKey_front", "C:/x.jpg")), Record("name", Front(name: "sken.jpg")), Record("embedded", "\"imageFront\":\"data:image/png;base64,iVBORw0KGgo=\""), Record("damaged", Front("damaged_front")), Record("none", Front()));
        var disk = Disk(("d/both.jpg", a), ("d/conflict.jpg", a), ("d/disk.jpg", b), ("d/plain.jpg", b), ("sken/SKEN.jpg", b));
        var browser = Browser(("both_front", a), ("conflict_front", b), ("browser_front", a), ("browserPath_front", Image("jpg", 3)), ("unsafeKey_front", a), ("damaged_front", a));
        browser = browser with { Blobs = [.. browser.Blobs.Select(x => x.Key == "damaged_front" ? x with { Damaged = true } : x)] };

        static string Status(Concordance result) => string.Join(' ', result.Slots.Select(s => $"{s.Slot.RecordId}:{s.Status}"));
        static bool Claims(string text, params string[] words) => words.Any(w => text.Contains(w, StringComparison.Ordinal));
        var full = Concordance.Build(catalog, disk, browser);
        Equal("both:BothMatch conflict:BothConflict browser:BrowserOnly browserPath:BrowserOnly disk:DiskOnly diskOnlyPath:DiskOnly missing:Missing unsafe:InvalidReference unsafeKey:BrowserOnly name:Unresolved embedded:Embedded damaged:Unresolved", Status(full), "complete sources");
        // Exactly the same bytes can be checked later: the digests lead to the verified places.
        Equal($"browser:blobs/000001.jpg disk:d/both.jpg|{StrictJson.Sha256(a)}", $"{string.Join(' ', full.Slots[0].Files)}|{full.Slots[0].Sha256.Single()}", "evidence");
        Equal(2, full.Slots[1].Sha256.Count, "both candidates of a conflict are kept");
        Equal("sameName:sken/SKEN.jpg", full.Slots.Single(s => s.Slot.RecordId == "name").Hints.Single(), "a name is only a hint");
        Check(full.Slots.Single(s => s.Slot.RecordId == "browser").Hints.Contains("sameContent:d/both.jpg"), "equal content elsewhere is only a hint");
        Check(full.Slots.Single(s => s.Slot.RecordId == "unsafe").Flags.SequenceEqual(["path.parent"]), "unsafe path");

        // Without the browser nothing may be called missing or disk-only, and the other way round.
        string noBrowser = Status(Concordance.Build(catalog, disk, null)), noDisk = Status(Concordance.Build(catalog, null, browser)), nothing = Status(Concordance.Build(catalog, null, null));
        Check(Claims(noBrowser, "both:DiskBrowserUnknown") && Claims(noBrowser, "browser:Unresolved") && !Claims(noBrowser, ":Missing", ":DiskOnly", ":BrowserOnly"), noBrowser);
        Check(Claims(noDisk, "both:BrowserDiskUnknown") && Claims(noDisk, "disk:Unresolved") && !Claims(noDisk, ":Missing", ":DiskOnly", ":BrowserOnly"), noDisk);
        Check(!Claims(nothing, ":Missing", ":DiskOnly", ":BrowserOnly", ":Both"), nothing);
        // One unreadable file or an incomplete browser export has the same effect.
        Equal(SlotStatus.Unresolved, Concordance.Build(catalog, disk with { Problems = [("x", "unreadable")] }, browser).Slots.Single(s => s.Slot.RecordId == "missing").Status, "incomplete disk");
        Equal(SlotStatus.Unresolved, Concordance.Build(catalog, disk, browser with { Complete = false }).Slots.Single(s => s.Slot.RecordId == "missing").Status, "incomplete browser");
        Equal("unknown", (string)Concordance.Build(catalog, disk, null).Summary()["sources"]!["browser"]!, "summary");
        string summary = full.Summary().ToJsonString();
        foreach (string secret in (string[])["d/", "_front", "sken", "browserPath"]) Check(!summary.Contains(secret, StringComparison.Ordinal), "summary shows " + secret);
    }

    private static void KeyDoubts()
    {
        byte[] a = Image("jpg", 1), b = Image("jpg", 2), c = Image("jpg", 3);
        const string pages = "\"components\":[{\"id\":\"envelope-1\",\"pages\":[{\"id\":\"front\",\"imageKey\":\"L_envelope-1_front\"},{\"id\":\"back\",\"imageKey\":\"L_envelope-1_back\"},{\"id\":\"front\",\"imageSlot\":\"imageFront\"}]},{\"id\":\"envelope-1\",\"pages\":[{\"id\":\"front\",\"imageKey\":\"L_envelope-1_front\"}]}]";
        var catalog = Catalog(Record("A", Front("-imageFront")), Record("B", Front("-imageFront")), Record("C", Front("OLD_front")), Record("D", Front("D_front-thumb")), Record("E", Front("E_front", "e.jpg")), Record("F", Front("", "E.JPG")),
            Record("G", "\"imageFrontKey\":\"G_front\",\"imageFrontThumbKey\":\"G_front-thumb\""), Record("H", Front("", "D:\\\\Sbirka\\\\h\\\\h.jpg")), Record("L", pages));
        var browser = Browser(("-imageFront", a), ("OLD_front", a), ("D_front-thumb", b), ("E_front", a), ("img:e.jpg", b), ("G_front-thumb", c), ("L_envelope-1_front", a), ("L_envelope-1_back", a), ("ztraceny_front", b), ("ztraceny_front-thumb", c));
        var disk = Disk(("e.jpg", a), ("h/h.jpg", Image("jpg", 4)), ("navic.jpg", b), ("poznamka.txt", Utf8("abcd")), ("X.jpg", a), ("x.jpg", b));
        var result = Concordance.Build(catalog, disk, browser);
        var slots = result.Slots.ToDictionary(s => $"{s.Slot.RecordId}{(s.Slot.IsPage ? s.Slot.Role : "")}");
        Check(slots["A"].Flags.SequenceEqual(["sharedKey", "draftKey"]) && slots["B"].Flags.SequenceEqual(["sharedKey", "draftKey"]) && slots["A"].Status == SlotStatus.BrowserOnly, "one draft key for two records");
        Check(slots["C"].Flags.SequenceEqual(["foreignKey"]), "a key of another record");
        Check(slots["D"] is { Status: SlotStatus.Unresolved, Sha256.Count: 0 } && slots["D"].Flags.Contains("keyIsThumbnail"), "a thumbnail must not pass for an original");
        Check(slots["E"] is { Status: SlotStatus.BothConflict, Sha256.Count: 2 }, "the second copy under img: differs");
        Check(slots["F"].Flags.Contains("sharedPath") && slots["F"].Flags.Contains("pathCaseDiffers"), "one file for two records under another case");
        Check(slots["G"].Status == SlotStatus.Missing && slots["G"].Hints.Contains("thumbnailInBrowser"), "only a thumbnail is left");
        Equal(SlotStatus.InvalidReference, slots["H"].Status, "an absolute path is not mapped on its own");
        Check(slots["Lcomponents/0/pages/0"].Flags.Contains("sharedKey") && slots["Lcomponents/1/pages/0"].Flags.Contains("sharedKey") && slots["Lcomponents/0/pages/1"] is { Status: SlotStatus.BrowserOnly, Flags.Count: 0 }, "pages with equal IDs share a key, equal bytes do not join slots");
        Check(!slots.ContainsKey("Lcomponents/0/pages/2"), "a page that shows the front is no other image");
        Equal("ztraceny_front|ztraceny_front-thumb|X.jpg h/h.jpg navic.jpg x.jpg|X.jpg x.jpg", $"{string.Join(' ', result.OrphanKeys)}|{string.Join(' ', result.OrphanThumbKeys)}|{string.Join(' ', result.OrphanFiles)}|{string.Join(' ', result.CaseCollisions)}", "orphans and collisions");

        var mapped = Concordance.Build(catalog, disk, browser, "d:/sbirka/");
        Equal((SlotStatus.DiskOnly, 1), (mapped.Slots.Single(s => s.Slot.RecordId == "H").Status, mapped.Remapped), "explicit remapping");
        Equal("D:\\Sbirka\\h\\h.jpg", catalog.Items.Single(i => i.Id == "H").Text("imageFrontRelativePath"), "the stored path stays");
        Equal(0, Concordance.Build(catalog, disk, browser, "D:\\Sbir").Remapped, "a prefix of a folder name is not the folder");

        // A record that lost its ID is still the owner of the keys under its old one.
        var twins = Catalog(Record("T", Front("T_front")), Record("T", Front("T_front")));
        Check(Concordance.Build(twins, Disk(), Browser(("T_front", a))).Slots.All(s => s.Flags.SequenceEqual(["sharedKey"])), "both candidates, none preferred");
    }

    private static void MediaInCatalogue()
    {
        byte[] source = Fixture("typical.json");
        string path = Save("in/export.json", source);
        var plan = ImportPlan.Create(source);
        var concordance = Concordance.Build(plan.Catalog, Disk(("foto/Žluťoučký kůň – 📷.webp", Image("webp", 1))), Browser(("P000001_front", Image("jpg", 1))));
        Equal(1, concordance.Slots.Count(s => s.Status == SlotStatus.DiskOnly), "Unicode path");
        Save("media.json", StrictJson.Write(concordance.Details()));
        Equal(0, Run("apply", path, "--plan", ImportPlan.Create(source, concordance.Details()).Id, "--target", At("out"), "--concordance", At("media.json")).Code, "apply with media");
        var loaded = CatalogFolder.Verify(At("out"));
        Check(loaded.Unchanged && loaded.Catalog.Media!["media"]!.AsArray().Count == 8, "media in the catalogue");
        CatalogFolder.Export(At("out"), At("copy"));
        Check(StrictJson.Identical(loaded.Catalog.Media, CatalogFolder.Verify(At("copy")).Catalog.Media), "media after a native export");
        Equal(1, (int)LegacyExport.Prepare(loaded.Catalog).NativeOnly["mediaManifest"]!, "a legacy export says that it cannot carry it");
        Refused("foreignMedia", () => ImportPlan.Create(Fixture("edge-cases.json"), concordance.Details()));
    }
}
