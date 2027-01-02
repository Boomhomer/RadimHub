using System.Drawing.Imaging;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Harvester;
using RadimHub.Integration;
using RadimHub.Modules.Harvester;
using RadimHub.Modules.Harvester.Data;
using RadimHub.Modules.Harvester.UI;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Restore;
using RadimHub.Shell;
using RadimHub.Shell.BackupV2;
using RadimHub.Shell.UI;

/// <summary>Harvester in the production Shell over an isolated profile. The downloads are replaced, so nothing goes to the network.</summary>
internal static class HarvesterWindowTests
{
    private const string Table = "SORT_KOD\tEPREL\tURL1\tURL2\n0012045\t1284551\thttps://www.bosch-home.com/cz/cs/mkt-product/x\thttps://example.org/navic.jpg\n" +
        "0012046\t1284552\thttps://www.samsung.com/cz/refrigerators/a/b/\t\n0012051\t\thttps://www.lg.com/cz/chladnicky/gbb61/\t\n0012051\t\t\thttps://example.org/obr%C3%A1zek.jpg\n" +
        "0012060\tEPREL 12A\thttps://example.org/obrazek.jpg\t\n0012071\t1290013\thttps://cz.gorenje.com/spotrebice/a/b/p/000123\t\n0012083\t1290101\thttps://www.whirlpool.cz/w/susicka/859991721780\thttps://example.org/a.jpg\n" +
        "0012090\t\t\t\n0012094\t1290377\thttps://cz.hisense.com/produkty/a/b/p/000123\t\n0012071\t1290044\t\t\n0012101\t\thttps://www.philco.cz/lednice-x\t\n";

    internal static void Register(Action<string, Action> run, string? screenshots)
    {
        void Ui(string name, Action test) => run("Harvester: " + name, () => { using var ui = new RadimNexusTests.UiContext(); test(); });
        Ui("the card on Home, the empty window and its identity", Registration);
        Ui("paste, filters, the choice of EPREL, remove, clear and undo", Paste);
        Ui("the list and results survive a restart, unreadable data are never overwritten", Stored);
        Ui("download, results, repeat into a new folder", Download);
        Ui("cancel, a refused close and restore, the end of the application", CancelAndClose);
        Ui("a failed start keeps the previous results", FailedStart);
        Ui("backup and restore without results", BackupRoundTrip);
        Ui("the choice of pictures: gallery, main picture, large preview, saving", Choice);
        Ui("the choice survives a restart, a cancel and a repeat", ChoiceStored);
        Ui("the check of the supported webs", () => SiteCheck(screenshots));
        Ui("layout at common and minimum size", () => Layout(screenshots, 1));
        Ui("layout at 150 % scale", () => Layout(screenshots, 1.5f));
    }

    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static IEnumerable<Control> All(Control root) => root.Controls.Cast<Control>().SelectMany(c => All(c).Prepend(c));
    private static T Named<T>(Control root, string name) where T : Control => All(root).OfType<T>().Single(c => c.Name == name);

    private static void Pump(Func<bool> done, string message)
    {
        for (long end = Environment.TickCount64 + 30_000; !done(); Thread.Sleep(5))
        {
            Application.DoEvents();
            Check(Environment.TickCount64 < end, message);
        }
    }

    private static T Finish<T>(Task<T> task) { Pump(() => task.IsCompleted, "a task did not end"); return task.GetAwaiter().GetResult(); }
    private static T Pumped<T>(Func<Task<T>> run) => Finish(Task.Run(run));

    private static HarvesterWorkspace Open(Session session)
    {
        All(session.Form).OfType<ModuleCard>().Single(card => card.Module.Id == HarvesterModule.Id).PerformClick();
        Application.DoEvents();
        var view = All(session.Form).OfType<HarvesterWorkspace>().Single();
        // Ctrl+V has to work right after opening.
        Control? active = session.Form;
        while (active is ContainerControl { ActiveControl: { } inner }) active = inner;
        Check(active is { Visible: true } && All(view).Contains(active), "the focus stayed outside the module: " + active?.Name);
        return view;
    }

    private static void Click(HarvesterWorkspace view, string name)
    {
        var button = Named<FluentButton>(view, name);
        Check(button is { Enabled: true, Visible: true }, name + " cannot be clicked");
        button.PerformClick();
        Application.DoEvents();
    }

    private static string[] Row(HarvesterWorkspace view, int index) => [.. Named<ListView>(view, "HarvesterProducts").Items[index].SubItems.Cast<ListViewItem.ListViewSubItem>().Select(item => item.Text)];
    private static int Count(HarvesterWorkspace view) => Named<ListView>(view, "HarvesterProducts").VirtualListSize;
    private static string Primary(HarvesterWorkspace view) => Named<FluentButton>(view, "HarvesterPrimary").Text;
    private static void Select(HarvesterWorkspace view, params int[] rows)
    {
        var list = Named<ListView>(view, "HarvesterProducts");
        list.SelectedIndices.Clear();
        foreach (int row in rows) list.SelectedIndices.Add(row);
        Application.DoEvents();
    }

    /// <summary>Results by code; the products in the gate wait until it opens or the download is canceled.</summary>
    private sealed class Runner
    {
        public readonly List<(string Folder, string[] Codes)> Runs = [];
        public Func<string, ProductResult>? Answer;
        public readonly ManualResetEventSlim Gate = new(true);
        public int Free = int.MaxValue; // products finished before the gate

        public bool Pictures; // real files for the choice
        private static readonly Size[] Shapes = [new(1000, 1000), new(620, 1000), new(1000, 700), new(1000, 380), new(300, 300), new(900, 1000), new(1000, 1000)];

        private static ProductResult Draw(ProductResult result, string folder, bool eprel)
        {
            var files = new List<string>();
            int seed = int.TryParse(result.Code, out int number) ? number : 7;
            Directory.CreateDirectory(folder);
            for (int i = 0; i < result.Links.Sum(link => link.Saved); i++)
            {
                var size = Shapes[i % Shapes.Length];
                using var image = new Bitmap(size.Width, size.Height);
                using (var g = Graphics.FromImage(image))
                {
                    g.Clear(Color.White);
                    using var body = new SolidBrush(Color.FromArgb(90 + seed * 31 % 130, 110 + i * 17 % 120, 150));
                    g.FillRectangle(body, size.Width / 8, size.Height / 10, size.Width * 3 / 4, size.Height * 4 / 5);
                    g.FillEllipse(Brushes.White, size.Width / 3, size.Height / 3, size.Width / 3, size.Width / 3);
                }
                files.Add(Path.Combine(folder, result.Code + (i == 0 ? "" : "_" + i) + ".jpg"));
                image.Save(files[^1], ImageFormat.Jpeg);
            }
            string? Document(string under, string name)
            {
                if (!eprel) return null;
                string path = Path.Combine(folder, under, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, under);
                return path;
            }
            return result with { Files = files, Label = eprel ? "" : null, Sheet = eprel ? "" : null, LabelFile = Document("el_stitky", result.Code + ".jpg"), SheetFile = Document("infolisty", result.Code + ".pdf") };
        }

        public IReadOnlyDictionary<string, string>? Samples;
        public bool Canceled;

        public async Task<IReadOnlyList<SiteCheckResult>> CheckAsync(IReadOnlyDictionary<string, string> samples, IProgress<SiteCheckResult> progress, CancellationToken token)
        {
            Samples = samples;
            var results = new List<SiteCheckResult>();
            foreach (string name in Harvest.Checked)
            {
                while (results.Count >= Free && !Gate.IsSet && !token.IsCancellationRequested) await Task.Delay(5, CancellationToken.None).ConfigureAwait(false);
                Canceled = token.IsCancellationRequested;
                token.ThrowIfCancellationRequested();
                results.Add(name switch
                {
                    "Teka" => new(name, SiteState.Changed, "na stránce produktu se nenašla galerie", "https://www.teka.com/cs-cz/produkt/neo_112040012/"),
                    "Samsung" => new(name, SiteState.NoSample, "ukázkový produkt už na webu není", "https://www.samsung.com/cz/a/b/c/"),
                    "Amica" => new(name, SiteState.Unreachable, "web neodpověděl včas", "https://amica-group.cz/a"),
                    "EPREL" => new(name, SiteState.Works, "štítek i infolist se stáhly", "5"), _ => new(name, SiteState.Works, "obrázků v galerii: 12, první se stáhl", "https://example.org/" + name)
                });
                progress.Report(results[^1]);
            }
            return results;
        }

        public async Task<HarvestResult> RunAsync(IReadOnlyList<HarvestProduct> products, string folder, IProgress<HarvestProgress> progress, CancellationToken token)
        {
            Runs.Add((folder, [.. products.Select(product => product.Code)]));
            var results = new List<ProductResult>();
            for (int i = 0; i < products.Count; i++)
            {
                progress.Report(new(i, ProductState.Downloading, $"0 z {products[i].Links.Count} odkazů"));
                while (i >= Free && !Gate.IsSet && !token.IsCancellationRequested) await Task.Delay(5, CancellationToken.None).ConfigureAwait(false);
                string code = products[i].Code;
                var result = token.IsCancellationRequested ? new(code, ProductState.Canceled, "Zrušeno", [], false) : Answer?.Invoke(code) ??
                    new ProductResult(code, ProductState.Done, "7 obrázků" + (products[i].Eprel != null ? ", štítek, infolist" : "") + (code == "0012101" ? " · nalezeno automaticky, zkontroluj" : ""), [new(products[i].Links[0], 7, 7, code == "0012101", null)], false) { Label = "", Sheet = "" };
                if (Pictures) result = Draw(result, folder, products[i].Eprel != null && !token.IsCancellationRequested);
                results.Add(result);
                progress.Report(new(i, result.State, result.Text, result));
            }
            return new(folder, results);
        }
    }

    private static ProductResult Partial(string code) => new(code, ProductState.Partial, "1 obrázek · Chybí hlavní obrázek · stránka nenalezena (HTTP 404)",
        [new("https://example.org/a.jpg", 0, 0, false, "stránka nenalezena (HTTP 404)"), new("https://example.org/b.jpg", 1, 1, false, null)], true);

    private static void Registration()
    {
        using var temp = new TestDirectory();
        using var session = new Session(temp.Root);
        var home = All(session.Form).OfType<HubHome>().Single();
        var card = home.Cards.Single(c => c.Module.Id == HarvesterModule.Id);
        Check(card.Module is { Name: "Harvester", Version: "0.4.0" } && home.PlannedCards.All(c => c.Module.Id != HarvesterModule.Id), "module info");
        Check(card.VisualProfile.Artwork == ModuleArtwork.Crate && card.VisualProfile.Accent == Color.FromArgb(0xE3, 0xCF, 0x1F) && card.VisualProfile.LightAccent == Color.FromArgb(0x75, 0x69, 0x00), "identity");
        var view = Open(session);
        Check(Primary(view) == "Vložit tabulku" && Named<Label>(view, "HarvesterEmpty").Visible && !Named<FluentButton>(view, "HarvesterStep2").Enabled && !Named<FluentButton>(view, "HarvesterClear").Visible, "empty state");
        view.Paste(null, "\t\n\r\n");
        Check(Count(view) == 0 && view.DetailText.Contains("není tabulka"), "nothing to paste: " + view.DetailText);
    }

    private static void Paste()
    {
        using var temp = new TestDirectory();
        using var session = new Session(temp.Root);
        var view = Open(session);
        view.Paste(null, Table);
        Check(Count(view) == 9 && Primary(view) == "Načíst fotky (8)", $"{Count(view)} {Primary(view)}");
        Check(Row(view, 0).SequenceEqual(["0012045", "1284551", "bosch-home.com, …", "V pořádku"]) && Row(view, 2)[3] == "Spojeno z více řádků (2)" && Row(view, 3)[1] == "EPREL 12A" &&
            Row(view, 3)[2] == "obrazek.jpg" && Row(view, 4)[1] == "1290013 / 1290044" && Row(view, 6)[2] == "–", string.Join("|", Row(view, 0)) + string.Join("|", Row(view, 4)));
        foreach (var (name, count) in new[] { ("All", 9), ("Choice", 1), ("Warning", 3), ("Ready", 4), ("Skipped", 1) })
        {
            Click(view, "HarvesterFilter" + name);
            Check(Count(view) == count && Named<FilterItem>(view, "HarvesterFilter" + name) is { IsSelected: true } item && item.Count == count, $"filter {name}: {Count(view)}");
        }
        Click(view, "HarvesterFilterAll");
        Select(view, 4);
        Check(view.DetailText == "Které číslo EPREL platí?" && Named<FluentButton>(view, "HarvesterEprel1").Text == "1290044 (řádek 11)", "choice");
        Click(view, "HarvesterEprel1");
        Check(Row(view, 4)[1] == "1290044" && Named<FilterItem>(view, "HarvesterFilterChoice").Count == 0, "chosen number");
        Select(view, 0, 6);
        Check(view.DetailText == "Vybráno: 2 produkty", view.DetailText);
        Click(view, "HarvesterRemove");
        Check(Count(view) == 7 && Row(view, 0)[0] == "0012046", "removed");
        view.Paste(null, "0012046\t\thttps://example.org/dalsi.jpg\n0099\t5\t\n");
        Check(Count(view) == 8 && Row(view, 0)[2] == "samsung.com, …" && Row(view, 7)[0] == "0099" && view.DetailText == "Přidáno: 1 produkt.", "second paste: " + view.DetailText);
        Click(view, "HarvesterClear");
        Check(Count(view) == 0 && Primary(view) == "Vložit tabulku", "cleared");
        Click(view, "HarvesterUndo");
        Check(Count(view) == 8 && Row(view, 3)[1] == "1290044", "undo");
    }

    private static void Stored()
    {
        using var temp = new TestDirectory();
        string output = Path.Combine(temp.Root, "výstup");
        Directory.CreateDirectory(output);
        using (var session = new Session(temp.Root))
        {
            session.Runner.Answer = code => code == "0012046" ? Partial(code) : null!;
            var view = Open(session);
            view.SetOutput(output);
            view.Paste(null, Table);
            Click(view, "HarvesterDirect");
            Pump(() => !view.IsRunning, "download");
        }
        string file = "";
        using (var session = new Session(temp.Root))
        {
            var view = Open(session);
            Check(Count(view) == 8 && Row(view, 1)[3] == "Částečně" && Primary(view) == "Zkusit znovu 1 produkt" && view.LastFolder!.StartsWith(output), "after restart: " + Primary(view));
            Click(view, "HarvesterStep2");
            Check(Count(view) == 9 && Primary(view) == "Načíst fotky (8)", "back to the check");
            file = HarvesterServices.PathOf(session.Data);
        }
        File.WriteAllText(file, "{ poškozeno");
        using (var session = new Session(temp.Root))
        {
            var view = Open(session);
            Check(Count(view) == 0 && view.DetailText.Contains("nelze načíst"), view.DetailText);
            view.Paste(null, Table);
            Check(Count(view) == 9 && view.DetailText.Contains("neukládají") && File.ReadAllText(file) == "{ poškozeno", "unreadable data");
        }
    }

    private static void Download()
    {
        using var temp = new TestDirectory();
        using var session = new Session(temp.Root);
        var runner = session.Runner;
        runner.Answer = code => code == "0012060" ? Partial(code) : code == "0012101" ? new(code, ProductState.Failed, "Galerie se na stránce nenašla", [new("https://www.philco.cz/lednice-x", 0, 0, true, "Galerie se na stránce nenašla")], true) : null!;
        var view = Open(session);
        view.SetOutput(temp.Root);
        view.Paste(null, Table);
        Click(view, "HarvesterDirect");
        Pump(() => !view.IsRunning, "download");
        Check(runner.Runs[0].Codes.Length == 8 && !runner.Runs[0].Codes.Contains("0012090") && Directory.Exists(view.LastFolder) && view.LastFolder == runner.Runs[0].Folder, "the skipped product was downloaded");
        Check(Count(view) == 8 && Row(view, 0).SequenceEqual(["0012045", "1284551", "2", "Hotovo", "7 obrázků, štítek, infolist"]) && Primary(view) == "Zkusit znovu 2 produkty", string.Join("|", Row(view, 0)) + Primary(view));
        Select(view, 3);
        Check(view.DetailText == "Odkaz 1: stránka nenalezena (HTTP 404).  Odkaz 2: 1 obrázek.", view.DetailText);
        Click(view, "HarvesterFilterFailed");
        Check(Count(view) == 1 && Named<FluentButton>(view, "HarvesterCopy").Visible, "failed products can be copied");
        runner.Answer = null;
        Thread.Sleep(1100); // the folder has seconds in its name
        Click(view, "HarvesterPrimary");
        Pump(() => !view.IsRunning, "repeat");
        Check(runner.Runs[1].Codes.SequenceEqual(["0012060", "0012101"]) && runner.Runs[1].Folder != runner.Runs[0].Folder && Primary(view) == "Otevřít složku" && view.DetailText.StartsWith("Hotovo 2 z 2"), view.DetailText);
    }

    private static void CancelAndClose()
    {
        using var temp = new TestDirectory();
        var session = new Session(temp.Root);
        try
        {
            session.Runner.Free = 2;
            session.Runner.Gate.Reset();
            var view = Open(session);
            view.SetOutput(temp.Root);
            view.Paste(null, Table);
            Click(view, "HarvesterDirect");
            Pump(() => Named<FilterItem>(view, "HarvesterFilterDone").Count == 2, "two products");
            Check(view.IsRunning && view.DetailText == "Staženo 2 z 8 produktů" && Named<HarvestBar>(view, "HarvesterProgress") is { Visible: true, Value: .25 } && !Named<FluentButton>(view, "HarvesterPrimary").Visible, view.DetailText);
            view.Paste(null, "X\t\thttps://example.org/a.jpg\n");
            Check(Count(view) == 8, "pasted during a download");
            Check(session.Editors.TryFreeze(["Shell"]) is null && session.Editors.Refusal!.Contains("Harvester právě stahuje"), "a restore may freeze a running download");
            Click(view, "HarvesterCancel");
            Pump(() => !view.IsRunning, "cancel");
            Check(Row(view, 0)[3] == "Hotovo" && Row(view, 7)[3] == "Zrušeno" && Primary(view) == "Zkusit znovu 6 produktů", Primary(view));
            Thread.Sleep(1100);
            Click(view, "HarvesterPrimary");
            Pump(() => view.IsRunning, "second download");
        }
        finally { session.Dispose(); } // the end of the application cancels the download
    }

    private static void Key(Control control, Keys key)
    {
        var message = Message.Create(control.Handle, 0x0100, (nint)(key & Keys.KeyCode), 0);
        if (control.PreProcessMessage(ref message)) return;
        typeof(Control).GetMethod("OnKeyDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(control, [new KeyEventArgs(key)]);
        Application.DoEvents();
    }

    private static ProductResult Missing(string code) => new(code, ProductState.Failed, "stránka nenalezena (HTTP 404)", [new("https://example.org/obrazek.jpg", 0, 0, false, "stránka nenalezena (HTTP 404)")], true);

    private static void Choice()
    {
        using var temp = new TestDirectory();
        using var session = new Session(temp.Root);
        session.Runner.Pictures = true;
        session.Runner.Answer = code => code == "0012060" ? Missing(code) : null!;
        var view = Open(session);
        view.SetOutput(Path.Combine(temp.Root, "výstup"));
        view.Paste(null, Table);
        Click(view, "HarvesterPrimary");
        Pump(() => !view.IsRunning, "load");
        var grid = Named<PictureGrid>(view, "HarvesterPictures");
        var panel = Named<PickPanel>(view, "HarvesterPick");
        var large = Named<PictureView>(view, "HarvesterView");
        Check(!Directory.Exists(Path.Combine(temp.Root, "výstup")), "something was saved before the choice");
        Check(Count(view) == 8 && Primary(view) == "Uložit 7 produktů" && Named<FluentButton>(view, "HarvesterQuiet").Text == "Zkusit znovu 1 produkt" && panel.Info.StartsWith("7 z 7 obrázků"), Primary(view) + panel.Info);
        Pump(() => grid.Loaded, "thumbnails");
        Check(Enumerable.Range(0, 7).All(i => grid.Thumbnail(i) != null) && panel.Documents == "EPREL 1284551: štítek a infolist se uloží", panel.Documents);

        grid.Focus();
        Key(grid, Keys.Space);
        Check(Row(view, 0)[1] == "6 z 7", Row(view, 0)[1]);
        Key(grid, Keys.Right);
        Key(grid, Keys.Right);
        Key(grid, Keys.Enter);
        Check(large is { Visible: true, Index: 2 }, "the large preview did not open");
        Click(view, "HarvesterViewMain");
        Key(large, Keys.Right);
        Click(view, "HarvesterViewChoose");
        Check(large.Index == 3 && Row(view, 0)[1] == "5 z 7" && Named<FluentButton>(view, "HarvesterViewChoose").Text == "Vybrat", "the choice in the large preview " + Row(view, 0)[1]);
        Key(large, Keys.Escape);
        Check(!large.Visible && grid.Current == 3 && grid.AccessibleDescription!.Contains("nebrat"), "closed preview: " + grid.AccessibleDescription);
        Check(Named<FilterItem>(view, "HarvesterFilterOpen").Count == 7 && Named<FilterItem>(view, "HarvesterFilterBroken").Count == 1, "filters");

        Click(view, "HarvesterPickNext");
        Check(Row(view, 0)[2] == "Prohlédnuto" && panel.AccessibleName!.StartsWith("0012046") && Named<FilterItem>(view, "HarvesterFilterSeen").Count == 1, "next product: " + panel.AccessibleName);
        Click(view, "HarvesterPickNone");
        Check(Row(view, 1)[1] == "0 z 7" && Primary(view) == "Uložit 7 produktů", "documents alone are saved too: " + Primary(view));
        Click(view, "HarvesterFilterBroken");
        Check(Count(view) == 1 && Row(view, 0)[2].StartsWith("stránka nenalezena") && !grid.Visible, "failed product");
        Click(view, "HarvesterFilterAll");

        Click(view, "HarvesterPrimary");
        Pump(() => !view.IsRunning, "save");
        string[] names = [.. Directory.GetFiles(view.LastFolder!).Select(path => Path.GetFileName(path)).Where(name => name.StartsWith("0012045") || name.StartsWith("0012046")).Order(StringComparer.Ordinal)];
        Check(names.SequenceEqual(["0012045.jpg", "0012045_1.jpg", "0012045_2.jpg", "0012045_3.jpg", "0012045_4.jpg"]), string.Join(' ', names));
        using (var main = Image.FromFile(Path.Combine(view.LastFolder!, "0012045.jpg"))) Check(main.Size == new Size(1000, 700), "another main picture: " + main.Size);
        Check(Directory.GetFiles(Path.Combine(view.LastFolder!, "el_stitky")).Length == 4 && File.Exists(Path.Combine(view.LastFolder!, "infolisty", "0012046.pdf")), "documents");
        Check(Count(view) == 8 && Row(view, 0)[4] == "5 obrázků, štítek, infolist" && Row(view, 1)[4] == "štítek, infolist" && Row(view, 3)[3] == "Chyba" && Row(view, 7)[4].EndsWith("zkontroluj"), string.Join('|', Row(view, 7)));
        Check(Directory.GetDirectories(Path.Combine(session.Data, "Vyber")).Length == 0 && !Named<FluentButton>(view, "HarvesterStep3").Enabled, "the working folder stayed");
        Check(view.DetailText.EndsWith("načtou znovu do výběru."), view.DetailText);
        session.Runner.Answer = null;
        Click(view, "HarvesterPrimary"); // the unfinished products go to the choice again
        Pump(() => !view.IsRunning, "repeat");
        Check(Count(view) == 2 && Primary(view) == "Uložit 2 produkty" && session.Runner.Runs[1].Codes.SequenceEqual(["0012060", "0012071"]), Primary(view));
    }

    private static void ChoiceStored()
    {
        using var temp = new TestDirectory();
        string output = Path.Combine(temp.Root, "výstup");
        using (var session = new Session(temp.Root))
        {
            (session.Runner.Pictures, session.Runner.Free) = (true, 2);
            session.Runner.Gate.Reset();
            var view = Open(session);
            view.SetOutput(output);
            view.Paste(null, Table);
            Click(view, "HarvesterPrimary");
            Pump(() => Named<FilterItem>(view, "HarvesterFilterOpen").Count == 2, "two products");
            Check(view.IsRunning && view.DetailText == "Načteno 2 z 8 produktů" && Row(view, 2)[2] == "Načítá se" && Row(view, 7)[2] == "Čeká", view.DetailText);
            Click(view, "HarvesterPickNone"); // choosing works while the rest is loading
            var grid = Named<PictureGrid>(view, "HarvesterPictures");
            grid.Focus();
            Key(grid, Keys.End);
            Key(grid, Keys.Space);
            Click(view, "HarvesterCancel");
            Pump(() => !view.IsRunning, "cancel");
            Check(Row(view, 0)[1] == "1 z 7" && Row(view, 7)[2] == "Zrušeno" && Primary(view) == "Uložit 2 produkty", string.Join('|', Row(view, 7)) + Primary(view));
        }
        using (var session = new Session(temp.Root))
        {
            session.Runner.Pictures = true;
            var view = Open(session);
            Check(Count(view) == 8 && Row(view, 0)[1] == "1 z 7" && Primary(view) == "Uložit 2 produkty", "after restart: " + Primary(view));
            Check(Named<PictureGrid>(view, "HarvesterPictures").Visible && Named<ListView>(view, "HarvesterProducts").SelectedIndices is [0], "no product is open after restart");
            Click(view, "HarvesterQuiet");
            Pump(() => !view.IsRunning, "repeat");
            Check(session.Runner.Runs[0].Codes.Length == 6 && Row(view, 0)[1] == "1 z 7" && Row(view, 7)[1] == "7 z 7" && Primary(view) == "Uložit 8 produktů", Primary(view));
            Click(view, "HarvesterStep2");
            Check(Primary(view) == "Pokračovat ve výběru" && !Named<FluentButton>(view, "HarvesterDirect").Visible, Primary(view));
            File.WriteAllText(output, "x"); // the output folder cannot be made
            Click(view, "HarvesterPrimary");
            Click(view, "HarvesterPrimary");
            Pump(() => !view.IsRunning, "failed save");
            Check(Count(view) == 8 && view.DetailText.StartsWith("Výstupní složku nelze použít.") && Primary(view) == "Uložit 8 produktů", view.DetailText);
            File.Delete(output);
            Click(view, "HarvesterPrimary");
            Pump(() => !view.IsRunning, "save");
            Check(Directory.GetFiles(view.LastFolder!, "0012045*").Length == 1 && Directory.GetFiles(view.LastFolder!, "0012046*").Length == 7, "saved files");
        }
    }

    private static void FailedStart()
    {
        using var temp = new TestDirectory();
        using var session = new Session(temp.Root);
        var view = Open(session);
        view.SetOutput(temp.Root);
        view.Paste(null, Table);
        Click(view, "HarvesterDirect");
        Pump(() => !view.IsRunning, "download");
        string? folder = view.LastFolder;
        string file = Path.Combine(temp.Root, "soubor");
        File.WriteAllText(file, "x");
        view.SetOutput(file);
        Click(view, "HarvesterStep2");
        Click(view, "HarvesterDirect");
        Pump(() => !view.IsRunning, "failed start");
        Check(view.DetailText.StartsWith("Výstupní složku nelze použít.") && Row(view, 0)[3] == "Hotovo" && view.LastFolder == folder && session.Runner.Runs.Count == 1, view.DetailText);
    }

    private static void BackupRoundTrip()
    {
        using var temp = new TestDirectory();
        using var other = new TestDirectory();
        string full;
        HarvesterDocument Document(params string[] codes) => new(1, temp.Root, [.. codes.Select(code => new StoredProduct(code, ["https://example.org/" + code], [new("5", 1), new("6", 2)], [1, 2], null, "6") { Result = Partial(code) })]) { LastFolder = temp.Root };
        using (var source = new Session(temp.Root))
        {
            new HarvesterServices(source.Data).Save(Document("A", "B"));
            full = source.Backup();
            new HarvesterServices(source.Data).Save(Document("C", "a") with { OutputDirectory = null });
            source.Restore(full, RestoreMode.Merge);
            var merged = new HarvesterServices(source.Data).Read();
            Check(merged.Products.Select(item => item.Code).SequenceEqual(["C", "a", "B"]) && merged.Products[0].Result != null && merged.Products[2].Result == null && merged.OutputDirectory == temp.Root, "merge");
        }
        using (var target = new Session(other.Root))
        {
            new HarvesterServices(target.Data).Save(Document("Místní"));
            target.Restore(target.Import(full), RestoreMode.Replace);
        }
        using var successor = new Session(other.Root);
        var restored = new HarvesterServices(successor.Data).Read();
        Check(restored.Products.Select(item => item.Code).SequenceEqual(["A", "B"]) && restored.Products.All(item => item.Result == null && item.Product().Eprel == "6") && restored.LastFolder == null, "replace");
    }

    private static void SiteCheck(string? screenshots)
    {
        using var temp = new TestDirectory();
        using (var session = new Session(temp.Root))
        {
            var view = Open(session);
            view.SetOutput(temp.Root);
            view.Paste(null, Table);
            Click(view, "HarvesterDirect");
            Pump(() => !view.IsRunning, "download");
        }
        using var next = new Session(temp.Root);
        int all = Harvest.Checked.Count; // three of them do not work here
        foreach (bool dark in new[] { true, false })
        {
            next.Form.SetTheme(dark ? HubTheme.Dark : HubTheme.Light);
            var runner = next.Runner;
            (runner.Free, runner.Canceled) = (5, false);
            runner.Gate.Reset();
            using var dialog = Open(next).SiteCheck();
            dialog.StartPosition = FormStartPosition.Manual;
            dialog.Show(next.Form);
            var list = Named<ListView>(dialog, "HarvesterProducts");
            string[] Cells(int row) => [.. list.Items[row].SubItems.Cast<ListViewItem.ListViewSubItem>().Select(item => item.Text)];
            Pump(() => dialog.DetailText.StartsWith($"Zkontrolováno 5 z {all}."), "running: " + dialog.DetailText);
            Check(runner.Samples!["LG"] == "https://www.lg.com/cz/chladnicky/gbb61/" && runner.Samples["EPREL"] == "1290377", "remembered samples: " + string.Join(' ', runner.Samples));
            Check(Cells(5)[1] == "Kontroluje se" && Named<FluentButton>(dialog, "SiteCheckClose").Text == "Zrušit" && !Named<FluentButton>(dialog, "SiteCheckAgain").Visible, "running state");
            runner.Gate.Set();
            Pump(() => !dialog.IsRunning, "check");
            Check(dialog.DetailText.StartsWith($"V pořádku {all - 3} z {all}.") && Cells(3).SequenceEqual(["EPREL", "Funguje", "štítek i infolist se stáhly"]) && Cells(0)[1] == "Chybí ukázka" && Cells(4)[0] == "Bosch / Siemens", dialog.DetailText);
            list.SelectedIndices.Add(2);
            Application.DoEvents();
            Check(dialog.DetailText.StartsWith("Podpora webu potřebuje upravit."), dialog.DetailText);
            foreach (var size in new[] { dialog.Size, dialog.MinimumSize })
            {
                dialog.Size = size;
                Application.DoEvents();
                Control[] parts = [.. dialog.Controls.Cast<Control>().Where(c => c.Visible)];
                foreach (var part in parts)
                    Check(dialog.ClientRectangle.Contains(part.Bounds) && parts.All(other => other == part || !other.Bounds.IntersectsWith(part.Bounds)), $"{part.Name} at {size}: {part.Bounds}");
                Shot(dialog, screenshots, $"harvester-weby-{(dark ? "dark" : "light")}-{size.Width}");
            }
            runner.Gate.Reset();
            Named<FluentButton>(dialog, "SiteCheckAgain").PerformClick();
            Pump(() => dialog.DetailText.Contains($"5 z {all}") || Cells(4)[1] == "Funguje", "again");
            dialog.Close();
            Pump(() => runner.Canceled, "closing did not cancel the check");
        }
    }

    private static void Layout(string? screenshots, float scale)
    {
        using var system = scale == 1 ? null : new RadimNexusTests.ScaledSystem(scale);
        using var temp = new TestDirectory();
        Size large = scale == 1 ? new(1280, 860) : new(1920, 1290), small = scale == 1 ? new(840, 600) : new(1260, 900);
        using var session = new Session(temp.Root, large);
        var form = session.Form;
        string prefix = scale == 1 ? "harvester" : "harvester150";
        if (scale == 1) foreach (var theme in new[] { HubTheme.Dark, HubTheme.Light }) { form.SetTheme(theme); Shot(form, screenshots, $"harvester-home-{theme}".ToLowerInvariant()); }
        var view = Open(session);
        view.SetOutput(temp.Root);
        void Both(string state)
        {
            foreach (var theme in new[] { HubTheme.Dark, HubTheme.Light })
                foreach (var size in new[] { large, small })
                {
                    form.SetTheme(theme); form.Size = size; form.PerformLayout(); Application.DoEvents();
                    Inside(view, $"{state} {size}");
                    Shot(form, screenshots, $"{prefix}-{state}-{theme}-{size.Width}".ToLowerInvariant());
                }
        }
        Both("empty");
        view.Paste(null, Table);
        Select(view, 4);
        Both("check");
        session.Runner.Pictures = true;
        session.Runner.Answer = code => code == "0012060" ? Missing(code) : null!;
        Click(view, "HarvesterPrimary");
        Pump(() => !view.IsRunning, "load");
        var grid = Named<PictureGrid>(view, "HarvesterPictures");
        Pump(() => grid.Loaded, "thumbnails");
        grid.Focus();
        Key(grid, Keys.End);
        Key(grid, Keys.Space);
        Key(grid, Keys.Left);
        Both("pick");
        Key(grid, Keys.Enter);
        Both("large");
        Key(Named<PictureView>(view, "HarvesterView"), Keys.Escape);
        Click(view, "HarvesterPrimary");
        Pump(() => !view.IsRunning, "save");
        Click(view, "HarvesterStep2");
        session.Runner.Pictures = false;
        session.Runner.Answer = code => code == "0012060" ? Partial(code) : null!;
        session.Runner.Free = 5;
        session.Runner.Gate.Reset();
        Click(view, "HarvesterDirect");
        Pump(() => Named<FilterItem>(view, "HarvesterFilterDone").Count == 4, "running");
        Both("running");
        session.Runner.Gate.Set();
        Pump(() => !view.IsRunning, "end");
        Select(view, 3);
        Both("results");
    }

    /// <summary>Nothing overlaps or leaves the window, no button is cut and the list has no horizontal scroll bar.</summary>
    private static void Inside(HarvesterWorkspace view, string state)
    {
        var table = Named<ProductTable>(view, "HarvesterTable");
        foreach (var holder in new[] { table.Parent!, Named<DetailStrip>(view, "HarvesterDetail"), Named<PickPanel>(view, "HarvesterPick"), Named<PictureView>(view, "HarvesterView") }.Where(c => c.Visible))
        {
            Control[] parts = [.. holder.Controls.Cast<Control>().Where(c => c.Visible)];
            foreach (var part in parts)
            {
                Check(holder.ClientRectangle.Contains(part.Bounds) && parts.All(other => other == part || !other.Bounds.IntersectsWith(part.Bounds)), $"{part.Name} at {state}: {part.Bounds} in {holder.ClientSize}");
                if (part is FluentButton) Check(TextRenderer.MeasureText(part.Text, part.Font).Width <= part.Width, $"{part.Name} cut at {state}");
            }
        }
        var list = table.List;
        if (list.Visible) Check(list.Columns.Cast<ColumnHeader>().Sum(c => c.Width) <= list.ClientSize.Width, "columns wider than the list at " + state);
        // Windows moves the rows of a scrolled list out of sight when it gets higher, and keeps a needless horizontal scroll bar.
        if (list.Visible) Check(list.GetItemRect(0).Top <= 0 && list.ClientSize.Height == list.Height, $"rows at {list.GetItemRect(0)}, {list.ClientSize} of {list.Size} at {state}");
    }

    private static void Shot(Form form, string? folder, string name)
    {
        if (folder is null) return;
        Directory.CreateDirectory(folder);
        form.PerformLayout(); form.Refresh(); Application.DoEvents();
        using var bitmap = new Bitmap(form.Width, form.Height);
        using (var g = Graphics.FromImage(bitmap)) g.CopyFromScreen(form.Location, Point.Empty, form.Size);
        bitmap.Save(Path.Combine(folder, name + ".png"), ImageFormat.Png);
    }

    /// <summary>The production composition over an isolated profile.</summary>
    private sealed class Session : IDisposable
    {
        private readonly HubPaths _paths;
        private readonly ShellComposition _composition;
        public Runner Runner { get; } = new();
        public MainForm Form { get; }
        public string Data => _paths.ModuleDirectory(HarvesterServices.ComponentId);

        public Session(string root, Size? size = null)
        {
            string links = Path.Combine(root, "rozcestnik", "links.json");
            if (!File.Exists(links)) RozcestnikIntegrationTests.CreateFile(links);
            _paths = new HubPaths(Path.Combine(root, "hub"));
            ShellBackupScheduler.FirstCheck = TimeSpan.FromHours(1);
            _composition = ShellComposition.Start(_paths, links);
            _composition.HarvestRunner = Runner.RunAsync;
            _composition.SiteChecker = Runner.CheckAsync;
            Form = _composition.CreateShell(new RozcestnikModule(_composition.Lifecycle.EnterWriter, links));
            var plan = Form.ShutdownPlan!;
            Form.ShutdownPlan = new ShellShutdownPlan
            {
                CheckBlockers = plan.CheckBlockers, FlushAutoSavedAsync = plan.FlushAutoSavedAsync, InspectDirtyEditors = plan.InspectDirtyEditors,
                SaveDirtyEditorsAsync = plan.SaveDirtyEditorsAsync, DiscardDirtyEditors = plan.DiscardDirtyEditors,
                ChooseWorkAction = _ => ShutdownWorkChoice.CancelAndExit, ChooseDraftAction = plan.ChooseDraftAction, NotifyRefusal = _ => { }
            };
            Form.StartPosition = FormStartPosition.Manual;
            Form.Location = new(0, 0);
            Form.Size = size ?? new(1280, 860);
            Form.Show();
            Application.DoEvents();
        }

        public ShellRestoreEditors Editors => _composition.RestoreEditors!;
        private V2Live V2 => _composition.V2!;

        public string Backup()
        {
            var review = V2.InspectSelection([HarvesterServices.ComponentId]);
            Check(Pumped(() => V2.Publish(review, false, null)).State == V2PublicationState.Verified, "backup");
            return review.File;
        }

        public string Import(string archive) => Path.Combine(V2.Archives, Pumped(() => V2.ImportAsync(archive, CancellationToken.None)).Receipt!.FileName!);

        public void Restore(string archive, RestoreMode mode)
        {
            var pages = V2.Pages(new SettingsWork(_composition.Tasks)); // open while a restore runs, as in Settings
            Pumped(() => V2.Verify(archive, CancellationToken.None));
            var plan = Pumped(() => V2.Preview(archive, [HarvesterServices.ComponentId], mode, false, []));
            var result = Finish(V2.ApplyAsync(plan, plan.ConfirmationHash, CancellationToken.None));
            Check(result.Transaction.Outcome == RestoreOutcome.Committed, "restore " + result.Transaction.Outcome);
            Pumped(async () => { await plan.DisposeAsync(); return 0; });
            foreach (var (_, page) in pages) page.Dispose();
            Check(Finish(V2.RestartAsync()), "restart after restore");
        }

        public void Dispose()
        {
            if (!Form.IsDisposed) Form.Close();
            Pump(() => Form.IsDisposed, "shell did not close");
            _composition.Tasks.Dispose();
        }
    }

    private sealed class TestDirectory : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "harvester-" + Guid.NewGuid().ToString("N")[..8]);
        public TestDirectory() => Directory.CreateDirectory(Root);
        public void Dispose() => Directory.Delete(Root, true);
    }
}
