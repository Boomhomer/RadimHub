using RadimHub.Harvester;

internal static partial class Program
{
    private static (string, Func<Task>)[] Picks =>
    [
        ("Výběr: čísla v názvech po vyřazení a změně hlavní fotky", PickNumbers), ("Výběr: chybějící hlavní odkaz", PickMainMissing), ("Výběr: stažení předá soubory", PickFromHarvest),
        ("Výběr: uložení, dokumenty a produkt bez fotek", PickSave), ("Výběr: chyba a zrušení při ukládání nic nenechají", PickSaveFails),
        ("Výběr: obnovení po zavření a poškozený soubor", PickStored), ("Výběr: vyčištění složky", PickClean), ("Výběr: opakované načtení zachová výběr", PickRenew)
    ];

    private sealed class PickFolder : IDisposable
    {
        public string Root { get; } = Directory.CreateTempSubdirectory("harvester-vyber-").FullName;
        public string Output => Path.Combine(Root, "výstup");
        public PickStore Store { get; }
        public PickFolder() => Store = new(Path.Combine(Root, "Vyber"));
        public void Dispose() => Directory.Delete(Root, true);

        /// <summary>A downloaded product; every picture holds its letter.</summary>
        public Pick Product(string code, string letters, bool mainMissing = false, bool documents = false, ProductState state = ProductState.Done)
        {
            string folder = Store.NewFolder();
            string File(string under, string name, string text)
            {
                string path = Path.Combine(folder, under, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                System.IO.File.WriteAllText(path, text);
                return path;
            }
            return Store.Take(new(code, state, "", [new("https://example.org/" + code, letters.Length, letters.Length, true, null) { Source = "Web" }], mainMissing)
            {
                Files = [.. letters.Select((letter, index) => File("", $"{code}_{index}.jpg", letter.ToString()))],
                Label = documents ? "" : null, Sheet = documents ? "" : null, LabelFile = documents ? File("el_stitky", code + ".jpg", "L") : null, SheetFile = documents ? File("infolisty", code + ".pdf", "S") : null
            });
        }

        public string Saved => !Directory.Exists(Output) ? "" : string.Join(' ', Directory.GetFiles(Output, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(Output, file).Replace('\\', '/') + "=" + File.ReadAllText(file)).Order(StringComparer.Ordinal));
        public Task<HarvestResult> Save(Pick[] picks, IProgress<HarvestProgress>? progress = null, CancellationToken token = default) =>
            Store.SaveAsync([.. picks.Select(pick => (Product(pick.Code, pick.Label == null ? "" : "5", "https://example.org/" + pick.Code), pick))], Output, progress, token);
        private static HarvestProduct Product(string code, string eprel, string link) => Program.Product(code, eprel, link);
    }

    private static string Names(Pick pick) => string.Join(' ', pick.Numbers().Select(number => number?.ToString() ?? "-"));

    private static Task PickNumbers()
    {
        using var folder = new PickFolder();
        var pick = folder.Product("A", "abcd");
        Need(Names(pick) == "0 1 2 3" && pick is { Chosen: 4, Seen: false }, Names(pick));
        Need(Names(pick.Choose(1, false)) == "0 - 1 2" && Names(pick.Choose(0, false)) == "- 0 1 2", "left out");
        pick = pick.AsMain(2);
        Need(Names(pick) == "1 2 0 3" && Names(pick.Choose(0, false)) == "- 1 0 2", "chosen main " + Names(pick));
        Need(Names(pick.Choose(2, false)) == "0 1 - 2" && Names(pick.Choose(2, false).Choose(2, true)) == "0 1 2 3", "a main picture left out");
        Need(Names(pick.ChooseAll(false)) == "- - - -" && Names(pick.ChooseAll(false).AsMain(3)) == "- - - 0", "nothing chosen");
        return Task.CompletedTask;
    }

    private static Task PickMainMissing()
    {
        using var folder = new PickFolder();
        var pick = folder.Product("A", "abc", mainMissing: true);
        Need(Names(pick) == "1 2 3" && Names(pick.Choose(0, false)) == "- 1 2" && Names(pick.AsMain(1)) == "1 0 2", Names(pick));
        return Task.CompletedTask;
    }

    private static async Task PickFromHarvest()
    {
        using var folder = new PickFolder();
        string target = folder.Store.NewFolder();
        var products = ProductList.Add([], [new(1, "A", "", ["https://example.org/a.jpg", "https://example.org/bad.jpg", "https://example.org/c.jpg"])]);
        var saver = new Saver(request => request.Url.Contains("bad") ? (RadimHub.ImageDownloading.DownloadState.NetworkError, "HTTP 404") : (RadimHub.ImageDownloading.DownloadState.Completed, null)) { Paths = true };
        var result = (await Run(saver, new(_ => Text("")), products, target)).Products[0];
        var pick = folder.Store.Take(result);
        Need(result.State == ProductState.Partial && pick.Pictures.Count == 2 && pick.Pictures.Select(picture => folder.Store.PathOf(picture.File)).SequenceEqual(result.Files) && Names(pick) == "0 1", string.Join(' ', result.Files));
        string json = System.Text.Json.JsonSerializer.Serialize(result);
        Need(!json.Contains("Files") && !json.Contains("Picked"), "the stored result must not change: " + json);
    }

    private static async Task PickSave()
    {
        using var folder = new PickFolder();
        var products = new[]
        {
            folder.Product("A 1", "abc", documents: true).Choose(1, false).AsMain(2), folder.Product("B", "de", documents: true).ChooseAll(false) with { Seen = true },
            folder.Product("C", "f") with { Seen = true }, folder.Product("D", "gh").ChooseAll(false), folder.Product("E", "ij", mainMissing: true)
        };
        var result = await folder.Save(products);
        Need(folder.Saved == "A_1.jpg=c A_1_1.jpg=a C.jpg=f E_1.jpg=i E_2.jpg=j el_stitky/A_1.jpg=L el_stitky/B.jpg=L infolisty/A_1.pdf=S infolisty/B.pdf=S", folder.Saved);
        string texts = string.Join('\n', result.Products.Select(product => product.Text));
        Need(texts == "2 obrázky, štítek, infolist · Web · nalezeno automaticky, zkontroluj\nštítek, infolist\n1 obrázek · Web\nbez obrázků\n2 obrázky · Web · Chybí hlavní obrázek · nalezeno automaticky, zkontroluj", texts);
        Need(result.Products.All(product => product.Picked) && result.Products[3].State == ProductState.Done && result.Products[4].State == ProductState.Partial, "states");
    }

    private sealed class Notes(Action<HarvestProgress> note) : IProgress<HarvestProgress> { public void Report(HarvestProgress value) => note(value); }

    private static async Task PickSaveFails()
    {
        using var folder = new PickFolder();
        var broken = folder.Product("A", "abc");
        File.Delete(folder.Store.PathOf(broken.Pictures[2].File));
        var errors = new List<string>();
        var result = await folder.Save([broken, folder.Product("B", "d"), folder.Product("B", "e")], new Notes(note => { if (note.State == ProductState.Failed) errors.Add(note.Index + note.Text); }));
        Need(folder.Saved == "B.jpg=d" && result.Products.Count == 1 && errors.Count == 2 && errors[1] == "2Soubor B.jpg už existuje.", folder.Saved + " " + string.Join(' ', errors));
        using var stop = new CancellationTokenSource();
        Directory.Delete(folder.Output, true);
        result = await folder.Save([folder.Product("A", "a"), folder.Product("C", "c")], new Notes(note => { if (note.Result != null) stop.Cancel(); }), stop.Token);
        Need(result.Products.Count == 1 && folder.Saved == "A.jpg=a", "cancel " + folder.Saved);
    }

    private static Task PickStored()
    {
        using var folder = new PickFolder();
        Need(folder.Store.Read().Count == 0, "nothing yet");
        Pick a = folder.Product("A", "abc", documents: true).Choose(0, false).AsMain(2) with { Seen = true }, b = folder.Product("B", "d");
        folder.Store.Write([a, b]);
        File.Delete(folder.Store.PathOf(b.Pictures[0].File));
        var read = folder.Store.Read();
        Need(read.Count == 1 && Names(read[0]) == "- 1 0" && read[0] is { Seen: true, Code: "A" } && read[0].Label == a.Label && read[0].Result.Links[0].Detected, "round trip");
        string file = Path.Combine(folder.Root, "Vyber", "vyber.json"), text = File.ReadAllText(file);
        foreach (string bad in new[] { "{ x", text.Replace("\"main\":2", "\"main\":9"), text.Replace("\"file\":\"", "\"file\":\"../"), text.Replace("\"schemaVersion\":1", "\"schemaVersion\":2") })
        {
            Need(bad != text, "the test changes nothing");
            File.WriteAllText(file, bad);
            try { folder.Store.Read(); Need(false, "accepted: " + bad); }
            catch (InvalidDataException) { }
        }
        return Task.CompletedTask;
    }

    private static Task PickClean()
    {
        using var folder = new PickFolder();
        Pick keep = folder.Product("A", "ab"), gone = folder.Product("B", "c");
        string extra = Path.Combine(Path.GetDirectoryName(folder.Store.PathOf(keep.Pictures[0].File))!, "zbytek.part"), foreign = Path.Combine(folder.Root, "Vyber", "cizi", "x.txt");
        File.WriteAllText(extra, "x");
        Directory.CreateDirectory(Path.GetDirectoryName(foreign)!);
        File.WriteAllText(foreign, "x");
        folder.Store.Clean([keep]);
        Need(keep.Files.All(file => File.Exists(folder.Store.PathOf(file))) && !File.Exists(extra) && !Directory.Exists(Path.GetDirectoryName(folder.Store.PathOf(gone.Pictures[0].File))) && File.Exists(foreign), "only unused downloads go");
        return Task.CompletedTask;
    }

    private static Task PickRenew()
    {
        using var folder = new PickFolder();
        var old = folder.Product("A", "abc").Choose(0, false).AsMain(2);
        Need(Names(folder.Store.Renew(old, folder.Product("A", "xabc"))) == "1 - 2 0", "the same pictures keep their choice");
        Need(ReferenceEquals(folder.Store.Renew(old, folder.Product("A", "a", state: ProductState.Canceled)), old), "a worse download replaced a better one");
        return Task.CompletedTask;
    }
}
