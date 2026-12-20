using System.Drawing.Printing;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using RadimHub.Archivist;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Modules.Archivist;
using RadimHub.Modules.Archivist.UI;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Shell;
using RadimHub.Shell.UI;

/// <summary>
/// AR-04: Archivist in the Shell over an isolated root with synthetic data only. The Shell comes from the production
/// composition, the dialogs of the module are shown without a nested loop and driven by the test.
/// </summary>
internal static partial class ArchivistTests
{
    private static string? _screenshots;
    private static string _fixtures = "";

    internal static void Register(Action<string, Action> run, string? screenshots, string? volume)
    {
        _screenshots = screenshots;
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
            if (Directory.Exists(Path.Combine(folder.FullName, "migration", "archivist", "fixtures"))) { _fixtures = Path.Combine(folder.FullName, "migration", "archivist", "fixtures"); break; }
        string? only = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--only=", StringComparison.Ordinal))?[7..];
        void Ui(string name, Action test) { if (only == null || name.Contains(only, StringComparison.Ordinal)) Run(name, test); }
        void Run(string name, Action test) => run(name, () => { using var context = new RadimNexusTests.UiContext(); test(); });
        Ui("AR-04A: one active card instead of the placeholder, own identity, unreleased version, no backup component", Registration);
        Ui("AR-04D: Home → empty catalogue → import of all five types → detail, diagnostics → restart → the same catalogue", Scenario);
        Ui("AR-04B: every record of the edge-case fixture is shown as it is stored, conflicts and quarantine are listed", StrangeRecords);
        Ui("AR-04B: a refused, cancelled or unconfirmed import writes nothing", RefusedImports);
        Ui("AR-04C: newer, damaged and missing catalogues are explained and stay untouched", RefusedCatalogs);
        Ui("AR-04C: an outside change is announced, blocks the export and is loaded on request; native export verifies", OutsideChange);
        Ui("AR04-RV-03: a change with the same length and time, or of the evidence only, is found in the background and never for another catalogue", HiddenChange);
        Ui("AR04-RV-04: a cancellation before the commit point creates nothing, after it the import is completed; a failed check says the target exists", CommitPoint);
        Ui("AR-04A: closing the tab and the Shell, keyboard, list and navigation", Lifecycle);
        Ui("AR-04B: nothing is clipped at 840×600 and 1280×860 in scales 1 to 2 and both themes", Layout);
        Ui("AR-05A-01: pages of 300, the selection by ID over pages, orders and filters, no heap of controls or handles", GalleryPages);
        Ui("AR-05A-02: search and every filter alone and combined, chips, reset, nothing found, uncertain membership", GalleryFilters);
        Ui("AR-05A-01: keyboard, mouse, screen reader, narrow window, the look after a restart", GalleryKeyboard);
        Ui("AR-05A-03: the form of all five types saves one changed field, keys, problems, tags", EditTypes);
        Ui("AR-05A-03: every unusual record can be edited and nothing else of it changes; unknown type and shapes", EditStrange);
        Ui("AR-05A-03: a new record of every type, leaving it creates nothing, filters that hide it, restart", EditNew);
        Ui("AR-05A-03: unsaved changes are asked about before another record, catalogue, tab and the end of the application", EditUnsaved);
        Ui("AR-05A-03: no space, a failing disk, a cancellation and an outside change keep the catalogue and the draft", EditFailures);
        Ui("AR-05A-04: deletion names its impact, can be refused, moves to the neighbour and leaves undecided links", DeleteRecords);
        Ui("AR-05A-05: the media folder of a catalogue is chosen, refused, unavailable, forgotten and survives a restart; a silent disk holds nothing", MediaFolder);
        Ui("AR-05A-06: the whole journey from a clean profile to a restart changes exactly what was asked", Journey);
        Ui("AR-05A-FIX RV-01: a restore is refused over an unsaved draft, a running save and an open dialog; a clean module freezes and thaws", RestoreKeepsDraft);
        Ui("AR-05A-FIX RV-02: a failure before, after and at the replacement is told apart; no record is created twice", SaveOutcomes);
        Ui("AR-05A-FIX RV-03: tags of an unusual shape survive every other edit; an old text becomes a list only on request", StrangeTags);
        Ui("AR-05A-FIX RV-04: an image not found by the import is history; another media folder neither confirms nor changes it", HistoricalMedia);
        Ui("AR-05B: collections are made, edited, filled, given a cover and deleted; a failure and a refusal change nothing", CollectionsWork);
        Ui("AR-05B: undecided links are named, never rewritten; an undecided cover needs an explicit decision", CollectionsUndecided);
        Ui("AR-05B: the Wishlist with its fields, source, acquiring and several records at once", WishlistWork);
        Ui("AR-05B: bulk changes over pages: scope, preview, cancel, failures, an outside change, filters and a restart", BulkWork);
        Ui("AR-05B: every change first decides an unfinished draft", BulkOverDraft);
        Ui("AR-05B: tags are renamed, merged only on request and given a look", TagsWork);
        Ui("AR-05B: the dictionary of places: edits, warnings, files and suggestions in the form", PlacesWork);
        Ui("AR-05B: parts and pages of documents are added without touching the stored ones", PartsWork);
        Ui("AR-05B: the pages and dialogs fit at 840×600 and 1280×860 in scales 1 to 2 and both themes", WorkflowLayout);
        Ui("AR-05C: statistics navigation, 1:1 gallery drill-downs, tabs, live updates and catalog switch", StatsNavigationAndDrillDowns);
        Ui("AR-05C: unsaved draft is protected before navigating to statistics or drilling down", StatsUnsavedDraftProtection);
        Ui("AR-05C: statistics layout and screenshots in light and dark themes", StatsLayoutAndScreenshots);
        Ui("AR-05C: statistics performance on 3 000 and 10 000 records", StatsPerformance3kAnd10k);
        Ui("AR-06A: gallery thumbnails, front/back flip, image viewer, create from images, diagnostics, R3 rename and draft guard", ImageGalleryViewerAndWorkflow);
        Ui("AR-06A: gallery and detail image strip layout and screenshots in light and dark themes", ImageLayoutAndScreenshots);
        Ui("AR-06A: image gallery performance on 3 000, 10 000 records and 1+ GB synthetic collection", ImagePerformance3k10kAndGb);
        Ui("AR06A-RV-04: thumbnail memory cache invalidates on replace/delete/restore and self-heals valid-header corrupt disk cache", ThumbnailInvalidationAndCorruptCache);
        Ui("AR-06B: map navigation Gallery -> Map -> Detail, marker click, thumbnail preview, co-located same-GPS records", MapNavigationCoLocatedAndThumbnails);
        Ui("AR-06B: GPS and heading editing via RecordEditor and LocationPickerDialog, 180-degree flip, clear, cancel vs save, draft guard", MapGpsAndHeadingEditorAndDraftGuard);
        Ui("AR-06B: offline tile fallback, empty catalog, and closing map during pending tile load", MapOfflineEmptyAndCloseDuringLoad);
        Ui("AR-06B: map performance on 3 000 records with 1 000 GPS markers", MapPerformance3kWith1kMarkers);
        Ui("AR-06B: map and location picker layout and screenshots in light and dark themes at 1280x860 and 840x600", MapLayoutAndScreenshots);
        Ui("AR-06B: small online OSM tile smoke check (1 tile, compliant User-Agent, no Referer)", MapOnlineSingleTileSmoke);
        Ui("AR06B-RV-01: LocationPickerDialog no-op confirm does not dirty draft; separate GPS/heading edits preserve precision and missing optional fields", MapRv01LocationPickerNoOpAndSeparateEdits);
        Ui("AR06B-RV-02: MapCanvas offline -> online automatic recovery without restart, bounded failure cache and no repaint request storm", MapRv02OfflineToOnlineRecovery);
        Ui("AR06B-RV-04: antimeridian FitToMarkers, repeated-world ScreenToLatLon, LatLonToScreen and wedge across +-180", MapRv04AntimeridianUi);
        Ui("AR06B-RV-05: MapView resets selection on catalog switch, updates co-located group on filter/GPS change and closes stale card", MapRv05StaleSelectionAndCatalogSwitch);
        Ui("AR-06C: the drawing keeps mm with any margin of a printer, the preview equals the print, texts stay in their labels", PrintGeometry);
        Ui("AR-06C: the page of labels: filters, checked records, paging, settings with refusals, save", PrintPageWork);
        Ui("AR-06C: drafts of a record and of the settings are protected, also by a restart and another catalogue", PrintDrafts);
        Ui("AR-06C: a print given up, refused, stopped and sent; the state changes only by the word of the user", PrintAndState);
        Ui("AR-06C: the front and the back of a record, without a back, with damaged and missing files", PrintRecordWork);
        Ui("AR-06C: a job through the printing of Windows into a file", PrintIntoFile);
        Ui("AR-06C: 3 000 records in the preview", PrintPerformance);
        Ui("AR-06C: the page and the dialog fit in both themes at 1280x860 and 840x600", PrintLayoutAndScreenshots);
        Ui("AR06C-RV-01: print, check all, invert and the printed state never use a choice older than the written filters", ReviewPendingFilter);
        Ui("AR06C-RV-02: an ID is printed whole or the print is refused, with the type and geometry of the print", ReviewWholeId);
        Ui("AR06C-RV-02: the page names the labels without room for their ID and prints again after a repair", ReviewWholeIdPage);
        Ui("AR06C-RV-03: wrapping works with whole characters, the same for NFC and NFD, without a loss or a repetition", ReviewLetters);
        if (screenshots != null) Ui("AR-04D: screenshots", Screenshots);
        if (Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--opened=", StringComparison.Ordinal)) is { } opened) { Run("AR-05A-06: work over many records", () => VolumeWork(opened[9..])); return; }
        if (volume != null)
            foreach (string file in Directory.GetFiles(volume, "v*.json").OrderBy(f => new FileInfo(f).Length)) Ui("AR-05A-06: volume " + Path.GetFileName(file), () => Volume(file));
    }

    // ---- Fixture ------------------------------------------------------------------------------------------------------

    private sealed class Env : IDisposable
    {
        private readonly bool _own;
        public string Root { get; }
        public string Module => Path.Combine(Root, "hub", "Modules", "Archivist");
        /// <param name="root">A profile prepared by another process, which also deletes it.</param>
        public Env(string? root = null) { _own = root == null; Root = root ?? Path.Combine(Path.GetTempPath(), "RadimHub-archivist-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(Root); }
        public string Copy(string fixture) { string target = Path.Combine(Root, fixture); File.Copy(Path.Combine(_fixtures, fixture), target, overwrite: true); return target; }
        public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); if (_own) try { Directory.Delete(Root, recursive: true); } catch (IOException) { } }
    }

    private sealed class Session : IDisposable
    {
        private readonly ShellComposition _composition;
        public MainForm Shell { get; }
        public TaskService Tasks => _composition.Tasks;
        public ShellComposition Composition => _composition;
        public ArchivistWorkspace View => All(Shell).OfType<ArchivistWorkspace>().Single();

        public Session(Env env, bool open = true, Size? size = null)
        {
            string links = Path.Combine(env.Root, "rozcestnik", "links.json");
            if (!File.Exists(links)) { Directory.CreateDirectory(Path.GetDirectoryName(links)!); RozcestnikIntegrationTests.CreateFile(links); }
            _composition = ShellComposition.Start(new HubPaths(Path.Combine(env.Root, "hub")), links);
            Shell = _composition.CreateShell(new RozcestnikModule(links, _composition.Lifecycle.EnterWriter));
            Shell.StartPosition = FormStartPosition.Manual;
            Shell.WindowState = FormWindowState.Normal;
            Shell.Location = new(20, 20);
            Shell.Size = size ?? new(1180, 780);
            Shell.Show();
            Application.DoEvents();
            if (!open) return;
            All(Shell).OfType<ModuleCard>().Single(c => c.Module.Id == "Archivist").PerformClick();
            Settle();
        }

        public void Settle() { Pump(() => !View.Busy); Application.DoEvents(); }
        public void Await(Task task) { Pump(() => task.IsCompleted); task.GetAwaiter().GetResult(); Settle(); }

        /// <summary>Shows the next dialog of the module modelessly, lets the test work with it and returns its result.</summary>
        public void Dialog<T>(Action<T> drive) where T : Form => View.ShowOverride = form =>
        {
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new(Shell.Left + 60, Shell.Top + 40);
            form.Show(Shell);
            Application.DoEvents();
            drive((T)form);
            Application.DoEvents();
            var result = form.DialogResult;
            if (form.Visible) form.Close();
            Pump(() => !form.Visible);
            return result;
        };

        public void Import(string file, string name, Action<ImportDialog>? inspect = null)
        {
            View.PickFile = _ => file;
            Dialog<ImportDialog>(dialog =>
            {
                Find<FluentButton>(dialog, "ArchivistImportBrowse").PerformClick();
                Pump(() => dialog.Plan != null && Find<CheckBox>(dialog, "ArchivistImportConfirm").Enabled);
                Find<TextBox>(dialog, "ArchivistImportName").Text = name;
                inspect?.Invoke(dialog);
                Find<CheckBox>(dialog, "ArchivistImportConfirm").Checked = true;
                Find<FluentButton>(dialog, "ArchivistImportRun").PerformClick();
                Pump(() => dialog.Result != null);
            });
            View.ImportFile();
            Settle();
        }

        public void Dispose()
        {
            // A failed test may leave a draft; its question must not wait for a person.
            foreach (var view in All(Shell).OfType<ArchivistWorkspace>()) { view.ShowOverride = _ => DialogResult.No; Pump(() => !view.Busy); }
            if (!Shell.IsDisposed) Shell.Close();
            Pump(() => Shell.IsDisposed, "the Shell did not close: " + (typeof(MainForm).GetField("_status", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(Shell) as Control)?.Text);
            Tasks.Dispose();
        }
    }

    private static IEnumerable<Control> All(Control root) => root.Controls.Cast<Control>().SelectMany(c => new[] { c }.Concat(All(c)));
    private static T Find<T>(Control root, string name) where T : Control => All(root).OfType<T>().Single(c => c.Name == name);
    private static void Check(bool condition, string message) { if (!condition) Console.Error.WriteLine("  ✗ " + message); if (!condition) throw new InvalidOperationException(message); }
    private static void Pump(Func<bool> ready, string message = "UI timeout")
    {
        var watch = Stopwatch.StartNew();
        while (!ready()) { Check(watch.Elapsed < TimeSpan.FromSeconds(60), message); Application.DoEvents(); Thread.Sleep(2); }
        Application.DoEvents();
    }
    private static string Snapshot(string folder) => !Directory.Exists(folder) ? "" : string.Join('\n', Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Where(f => !f.EndsWith(".write.lock", StringComparison.Ordinal))
        .Order(StringComparer.Ordinal).Select(f => Path.GetRelativePath(folder, f) + " " + StrictJson.Sha256(File.ReadAllBytes(f))));

    private static int Current(ArchivistWorkspace view) => view.Selection.IndexOf(view.Selection.Current);
    private static void Choose(ArchivistWorkspace view, int index) => view.Pick(view.Selection.Results[index].Id);

    // ---- Tests --------------------------------------------------------------------------------------------------------

    private static void Registration()
    {
        using var env = new Env();
        using var session = new Session(env, open: false);
        var home = All(session.Shell).OfType<HubHome>().Single();
        var card = home.Cards.Single(c => c.Module.Id == "Archivist");
        Check(card.Module.Name == "Archivist" && card.Module.Version == "0.0.0", "card " + card.Module.Version);
        Check(home.PlannedCards.All(c => c.Module.Id != "Archivist") && PlannedModules.All.All(p => p.Id != "Archivist"), "the placeholder is still there");
        Check(card.VisualProfile.Artwork == ModuleArtwork.Postcard && card.VisualProfile.Icon == HubIcon.Postcard, "identity");
        var identity = ModuleVisualProfile.For("Archivist");
        Check(new[] { "Rozcestnik", "ImageConverter", "XmlFeedExplorer", "Kalendar", "Memoir", "Mastermind", "ShellSettings" }.All(id => ModuleVisualProfile.For(id).Accent != identity.Accent && ModuleVisualProfile.For(id).Artwork != identity.Artwork), "the identity is not its own");
        Check(!HubComponents.Required.Contains("Archivist"), "Archivist must not claim to be backed up");
        Check(!Directory.Exists(env.Module), "the start of the Shell created data of Archivist");
        foreach (var (surface, ink) in new[] { (ControlTokens.Dark.Panel, identity.Highlight), (ControlTokens.Light.Panel, identity.LightInk), (ControlTokens.Light.Panel, identity.LightAccent) })
            Check(Contrast(surface, ink) >= 4.5, $"contrast {ink} {Contrast(surface, ink):0.0}");
        foreach (bool dark in new[] { true, false })
        {
            var look = new DialogTheme(dark);
            Check(Contrast(look.Accent, look.OnAccent) >= 4.5, $"primary button {Contrast(look.Accent, look.OnAccent):0.0}");
        }
    }

    private static double Contrast(Color a, Color b)
    {
        static double L(Color c) { static double P(byte v) { double x = v / 255.0; return x <= .03928 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4); } return .2126 * P(c.R) + .7152 * P(c.G) + .0722 * P(c.B); }
        double x = L(a), y = L(b);
        return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    }

    private static void Scenario()
    {
        using var env = new Env();
        string before;
        using (var session = new Session(env))
        {
            var view = session.View;
            Check(view.Catalog == null && Find<Control>(view, "ArchivistEmpty").Visible && !Find<Control>(view, "ArchivistTools").Visible, "empty state");
            Check(!Find<Control>(view, "ArchivistWelcomeOpen").Visible && Snapshot(env.Module).Length == 0 && !Directory.Exists(Path.Combine(env.Module, "catalogs")), "opening the module created data or offered nothing to open");
            session.Dialog<NameDialog>(dialog =>
            {
                var name = Find<TextBox>(dialog, "ArchivistNameBox");
                var ok = Find<FluentButton>(dialog, "ArchivistNameOk");
                name.Text = "a/b";
                Check(!ok.Enabled, "a bad name was accepted");
                name.Text = "Pokusný";
                ok.PerformClick();
            });
            session.Await(view.CreateNew());
            Check(view.Catalog is { Name: "Pokusný", Origin: CatalogOrigin.Created } && view.Selection.Results.Count == 0 && view.Detail.Report.ToString().Contains("prázdný", StringComparison.Ordinal), "empty catalogue");

            session.Import(env.Copy("typical.json"), "Sbírka", dialog =>
            {
                string summary = dialog.Summary.ToString();
                foreach (string text in (string[])["JSON neobsahuje binární originály", "UNKNOWN", "Ztráty: Žádné", "Pohlednice", "Korespondenční lístek", "Fotografie", "Faktura", "Dopis"])
                    Check(summary.Contains(text, StringComparison.Ordinal), "missing in the preview: " + text + "\n" + summary);
                Check(!Find<FluentButton>(dialog, "ArchivistImportRun").Enabled, "import without a confirmation");
                Check(!Directory.Exists(Path.Combine(env.Module, "catalogs", "Sbírka")), "the analysis wrote");
            });
            Check(view.Catalog is { Name: "Sbírka", Origin: CatalogOrigin.AsImported }, "imported");
            Check(view.NoticeText?.StartsWith("Import dokončen: 6 záznamů", StringComparison.Ordinal) == true, "notice " + view.NoticeText);
            CheckTypes(view);
            view.Navigate(true);
            string diagnostics = view.Diagnostics.Report.ToString();
            Check(view.Diagnostics.Visible && diagnostics.Contains("zatím nejsou součástí zálohy", StringComparison.Ordinal) && diagnostics.Contains("UNKNOWN", StringComparison.Ordinal), diagnostics);
            before = Snapshot(Path.Combine(env.Module, "catalogs"));
        }
        using (var session = new Session(env, open: false))
        {
            // The page for no catalogue must not flash while the last one is being opened.
            session.Shell.OpenModule("Archivist");
            var welcome = Find<Control>(session.View, "ArchivistWelcomeImport");
            bool flashed = welcome.Visible;
            welcome.VisibleChanged += (_, _) => flashed |= welcome.Visible;
            session.Settle();
            Check(!flashed, "the empty page flashed before the last catalogue");
            Check(session.View.Catalog is { Name: "Sbírka", Origin: CatalogOrigin.AsImported }, "the last catalogue did not open after the restart");
            CheckTypes(session.View);
            session.Dialog<OpenDialog>(dialog =>
            {
                var names = Find<ListBox>(dialog, "ArchivistCatalogs");
                Check(names.Items.Cast<string>().SequenceEqual(["Pokusný", "Sbírka"]) && dialog.CatalogName == "Sbírka", "offered catalogues");
                names.SelectedIndex = 0;
                Find<FluentButton>(dialog, "ArchivistOpenOk").PerformClick();
            });
            session.Await(session.View.OpenOther());
            Check(session.View.Catalog is { Name: "Pokusný", Origin: CatalogOrigin.Created }, "the other catalogue");
        }
        Check(before == Snapshot(Path.Combine(env.Module, "catalogs")), "opening and restarting changed a file");
    }

    private static void CheckTypes(ArchivistWorkspace view)
    {
        var seen = new HashSet<string>();
        for (int i = 0; i < view.Selection.Results.Count; i++)
        {
            Choose(view, i);
            Application.DoEvents();
            var row = view.Selection.Results[i];
            string detail = view.Detail.Report.ToString();
            Check(detail.Contains(row.Id, StringComparison.Ordinal) && detail.StartsWith(CatalogText.Title(row.Item), StringComparison.Ordinal), "detail of " + row.Id);
            Check(view.Detail.Box.Text.Contains(row.Id, StringComparison.Ordinal), "the text control does not show the detail");
            seen.Add(CatalogText.Type(row.Item));
        }
        Check(seen.SetEquals(["Pohlednice", "Korespondenční lístek", "Fotografie", "Faktura", "Dopis"]), string.Join('|', seen));
    }

    private static void StrangeRecords()
    {
        using var env = new Env();
        using var session = new Session(env);
        session.Import(env.Copy("edge-cases.json"), "Okrajové");
        var view = session.View;
        Check(view.Selection.Results.Count == view.Catalog!.Catalog.Records.Count && view.Selection.Results.Count > 10, "rows");
        foreach (HubTheme theme in Enum.GetValues<HubTheme>())
        {
            session.Shell.SetTheme(theme);
            for (int i = 0; i < view.Selection.Results.Count; i++)
            {
                Choose(view, i);
                Application.DoEvents();
                string shown = view.Gallery.Describe(i);
                Check(!shown.Any(char.IsControl) && shown.Length < 700, "row " + shown);
                foreach (var line in view.Detail.Report.Lines) Check(line.Text.Trim().Length > 0 && line.Text.Length < 5000 && line.Value.Length < 5000, "line " + line);
            }
        }
        // The same records without most of their fields or with absurd ones, straight through the presentation.
        var index = new CatalogIndex(view.Catalog.Catalog);
        foreach (string json in (string[])["""{"id":"x"}""", """{"id":"x","title":null,"documentType":null,"components":5,"tags":{"a":1},"location":[1],"documentDetails":"text","year":{"a":[1,2]}}""",
            """{"id":"x","title":"a\u0000b\r\n\tc\\{}\u202e","documentType":"","components":[{"pages":[null,{"imageKey":7}]},null,{"componentType":5,"pages":{}}],"tags":[1,null,"x"],"location":{"latitude":"x","longitude":1e999},"nové pole":{"hluboko":[{"a":true}]}}"""])
        {
            var item = new CatalogItem(StrictJson.Parse(Encoding.UTF8.GetBytes(json)).AsObject());
            view.Detail.Show(CatalogText.Item(item, index));
            Check(view.Detail.Box.Text.Contains("ID", StringComparison.Ordinal) && CatalogText.Title(item).Length > 0 && !CatalogText.PlaceAndTime(item).Any(char.IsControl), json);
        }
        var huge = new CatalogItem(new JsonObject { ["id"] = "x", ["title"] = new string('W', 100_000), ["notes"] = string.Concat(Enumerable.Repeat("😀", 60_000)), ["documentType"] = new string('q', 5000) });
        view.Detail.Show(CatalogText.Item(huge, index));
        Check(view.Detail.Box.TextLength < 10_000 && CatalogText.Title(huge).Length < 300, "a huge value is not shortened");
        view.Navigate(true);
        string diagnostics = view.Diagnostics.Report.ToString();
        foreach (string text in (string[])["Seznam konfliktů", "Karanténa", "Přidělená ID", "Vazba na záznam, který neexistuje"]) Check(diagnostics.Contains(text, StringComparison.Ordinal), "missing: " + text + "\n" + diagnostics);
        Check(view.StateText.Contains("k rozhodnutí", StringComparison.Ordinal), view.StateText);
        Check(view.Selection.Results.Any(r => CatalogText.Type(r.Item).Contains("Neznámý typ", StringComparison.Ordinal)), "the unknown type is not named");
    }

    private static void RefusedImports()
    {
        using var env = new Env();
        using var session = new Session(env);
        var view = session.View;
        session.Import(env.Copy("typical.json"), "Sbírka");
        string before = Snapshot(env.Module), file = Path.Combine(env.Root, "vstup.json");
        void Untouched(string what) { Check(before == Snapshot(env.Module), what + " wrote something"); Check(view.Catalog?.Name == "Sbírka", what + " lost the opened catalogue"); }

        foreach (var (name, content, message) in new[]
        {
            ("broken", "{\"postcards\": [", "JSON"), ("not a catalogue", "{\"cokoli\": 1}", "postcards"), ("native", File.ReadAllText(Path.Combine(env.Module, "catalogs", "Sbírka", "catalog.json")), "katalog Archivistu")
        })
        {
            File.WriteAllText(file, content);
            view.PickFile = _ => file;
            session.Dialog<ImportDialog>(dialog =>
            {
                Find<FluentButton>(dialog, "ArchivistImportBrowse").PerformClick();
                Pump(() => Find<FluentButton>(dialog, "ArchivistImportBrowse").Enabled);
                Check(dialog.Plan == null && dialog.StatusText.Contains(message, StringComparison.Ordinal) && !Find<CheckBox>(dialog, "ArchivistImportConfirm").Enabled && !Find<FluentButton>(dialog, "ArchivistImportRun").Enabled, name + ": " + dialog.StatusText);
            });
            view.ImportFile();
            Untouched(name);
        }

        // A good analysis, then: no confirmation, a used name, a changed source, the cancel button.
        File.Copy(Path.Combine(_fixtures, "edge-cases.json"), file, overwrite: true);
        session.Dialog<ImportDialog>(dialog =>
        {
            var run = Find<FluentButton>(dialog, "ArchivistImportRun");
            var confirm = Find<CheckBox>(dialog, "ArchivistImportConfirm");
            Find<FluentButton>(dialog, "ArchivistImportBrowse").PerformClick();
            Pump(() => dialog.Plan != null && confirm.Enabled);
            Check(dialog.Summary.ToString().Contains("Konflikty k rozhodnutí", StringComparison.Ordinal) && dialog.Summary.ToString().Contains("Seznam konfliktů", StringComparison.Ordinal), "conflicts are not shown");
            Check(!run.Enabled, "unconfirmed");
            run.PerformClick();
            confirm.Checked = true;
            Find<TextBox>(dialog, "ArchivistImportName").Text = "sbírka";
            Check(!run.Enabled, "an existing name in another case");
            Find<TextBox>(dialog, "ArchivistImportName").Text = "Druhá";
            File.AppendAllText(file, " ");
            run.PerformClick();
            Pump(() => run.Enabled);
            Check(dialog.Result == null && dialog.StatusText.Contains("změnil", StringComparison.Ordinal), dialog.StatusText);
            Find<FluentButton>(dialog, "ArchivistImportCancel").PerformClick();
        });
        view.ImportFile();
        Untouched("the changed source and cancel");

        // Cancelled while the analysis runs: the window waits for the work and then closes by itself.
        session.Dialog<ImportDialog>(dialog =>
        {
            Find<FluentButton>(dialog, "ArchivistImportBrowse").PerformClick();
            dialog.Close();
            Pump(() => !dialog.Visible);
        });
        view.ImportFile();
        session.Settle();
        Untouched("cancel during the analysis");

        // The shared restore gate is closed: nothing is written and the reason is said.
        Check(new DirectoryInfo(Path.Combine(env.Module, "catalogs")).GetDirectories().Length == 1, "an unfinished folder");
    }

    private static void RefusedCatalogs()
    {
        using var env = new Env();
        using (var session = new Session(env)) session.Import(env.Copy("typical.json"), "Sbírka");
        string file = Path.Combine(env.Module, "catalogs", "Sbírka", "catalog.json"), text = File.ReadAllText(file);
        foreach (var (content, message) in new (string?, string)[] { (text.Replace("\"schemaVersion\": 1", "\"schemaVersion\": 7", StringComparison.Ordinal), "nověj"), (text[..500], "JSON"), (null, "na disku není") })
        {
            if (content == null) File.Delete(file); else File.WriteAllText(file, content);
            string before = Snapshot(env.Module);
            using (var session = new Session(env))
            {
                var view = session.View;
                Check(view.Catalog == null && view.NoticeText?.Contains(message, StringComparison.Ordinal) == true, $"{message}: {view.NoticeText}");
                Check(Find<Control>(view, "ArchivistEmpty").Visible && Find<Control>(view, "ArchivistWelcomeNew").Enabled, "the user cannot go on");
            }
            Check(before == Snapshot(env.Module), message + ": the refused catalogue changed");
        }
        // A locked file: after the other program lets it go, the same catalogue opens.
        File.WriteAllText(file, text);
        using (var session = new Session(env, open: false))
        {
            using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                session.Shell.OpenModule("Archivist");
                session.Settle();
                Check(session.View.Catalog == null && session.View.NoticeText?.Contains("jiný program", StringComparison.Ordinal) == true, "locked: " + session.View.NoticeText);
            }
            session.Await(session.View.Open("Sbírka"));
            Check(session.View.Catalog != null && session.View.NoticeText == null, "after unlocking");
        }
    }

    private static void OutsideChange()
    {
        using var env = new Env();
        using var session = new Session(env);
        var view = session.View;
        session.Import(env.Copy("typical.json"), "Sbírka");
        view.PickFolder = _ => env.Root;
        session.Await(view.ExportCopy());
        session.Await(view.ExportCopy());
        string[] copies = Directory.GetDirectories(env.Root, "Sbírka – export *");
        Check(copies.Length == 2 && copies.All(c => CatalogFolder.Verify(c).Unchanged) && view.NoticeText!.Contains("Obrázky součástí exportu nejsou", StringComparison.Ordinal), "native export " + view.NoticeText);
        string exported = Snapshot(copies[0]);

        // Somebody else saves a valid change of one value.
        var other = new CatalogStore(env.Module);
        var theirs = other.Open("Sbírka");
        theirs.Catalog.Items.ElementAt(1).Set("title", "Změna odjinud");
        other.Save(theirs);
        Choose(view, 1);
        session.Await(view.ExportCopy());
        Check(Directory.GetDirectories(env.Root, "Sbírka – export *").Length == 2 && view.NoticeText!.Contains("změnily mimo", StringComparison.Ordinal) && Find<Control>(view, "ArchivistReload").Visible, "export of a changed catalogue: " + view.NoticeText);
        Find<FluentButton>(view, "ArchivistDismiss").PerformClick();
        session.Shell.ShowHome();
        session.Shell.OpenModule("Archivist");
        session.Settle();
        Pump(() => !view.Checking);
        Check(view.NoticeText?.Contains("změnily mimo", StringComparison.Ordinal) == true, "the change is not announced: " + view.NoticeText);
        Find<FluentButton>(view, "ArchivistReload").PerformClick();
        session.Settle();
        Check(view.Catalog!.Origin == CatalogOrigin.Edited && Current(view) == 1 && view.Detail.Report.ToString().StartsWith("Změna odjinud", StringComparison.Ordinal) && view.NoticeText == null, "reload: " + view.NoticeText);
        Check(exported == Snapshot(copies[0]), "the exported copy changed");
        // A reload of a damaged file keeps the shown content.
        File.WriteAllText(Path.Combine(env.Module, "catalogs", "Sbírka", "catalog.json"), "{");
        session.Await(view.Reload());
        Check(view.Catalog.Name == "Sbírka" && view.Selection.Results.Count == 6 && view.NoticeText != null, "a failed reload");
    }

    private static void HiddenChange()
    {
        using var env = new Env();
        using var session = new Session(env);
        var view = session.View;
        session.Import(env.Copy("typical.json"), "První");
        session.Import(env.Copy("edge-cases.json"), "Druhá");
        void Return() { session.Shell.ShowHome(); session.Shell.OpenModule("Archivist"); Pump(() => !view.Checking); session.Settle(); }
        Find<FluentButton>(view, "ArchivistDismiss").PerformClick();
        Return();
        Check(view.NoticeText == null, "unchanged: " + view.NoticeText);
        foreach (string name in (string[])["catalog.json", "source.json", "import-report.json"])
        {
            string file = Path.Combine(env.Module, "catalogs", "Druhá", name);
            byte[] original = File.ReadAllBytes(file), other = [.. original];
            var time = File.GetLastWriteTimeUtc(file);
            other[^3] ^= 1;
            File.WriteAllBytes(file, other); File.SetLastWriteTimeUtc(file, time);
            Return();
            Check(view.NoticeText?.Contains("změnily mimo", StringComparison.Ordinal) == true && Find<Control>(view, "ArchivistReload").Visible, name + " is not announced");
            view.PickFolder = _ => env.Root;
            session.Await(view.ExportCopy());
            Check(Directory.GetDirectories(env.Root, "* – export *").Length == 0, name + ": the changed catalogue was exported");
            File.WriteAllBytes(file, original);
            session.Await(view.Reload());
            Check(view.NoticeText == null && view.Catalog?.Name == "Druhá", "reload");
        }
        // The check of the first catalogue ends after the second one was opened: its result must not be shown.
        session.Await(view.Open("První"));
        File.AppendAllText(Path.Combine(env.Module, "catalogs", "První", "source.json"), " ");
        view.CheckOutside();
        Check(view.Checking, "the check is not in the background");
        session.Await(view.Open("Druhá"));
        Pump(() => !view.Checking);
        session.Settle();
        Check(view.Catalog?.Name == "Druhá" && view.NoticeText == null, "a result of another catalogue: " + view.NoticeText);
    }

    private static void CommitPoint()
    {
        using var env = new Env();
        using var session = new Session(env);
        var view = session.View;
        string file = env.Copy("typical.json");
        WorkInfo Task(string name) => session.Tasks.Snapshot.Last(t => t.ModuleId == "Archivist" && t.Name == name);
        bool Exists(string name) => Directory.Exists(Path.Combine(env.Module, "catalogs", name));
        // The user presses the button exactly at the given step of the running import.
        void Import(string name, string at, Action<ImportDialog> cancel, Action<ImportDialog> check, Exception? failure = null)
        {
            using var reached = new ManualResetEventSlim(); using var go = new ManualResetEventSlim();
            bool once = false;
            view.Store.Hooks = new(Step: (step, _) => { if (step != at || once) return; once = true; reached.Set(); go.Wait(TimeSpan.FromSeconds(30)); if (failure != null) throw failure; });
            view.PickFile = _ => file;
            session.Dialog<ImportDialog>(dialog =>
            {
                Find<FluentButton>(dialog, "ArchivistImportBrowse").PerformClick();
                Pump(() => dialog.Plan != null && Find<CheckBox>(dialog, "ArchivistImportConfirm").Enabled);
                Find<TextBox>(dialog, "ArchivistImportName").Text = name;
                Find<CheckBox>(dialog, "ArchivistImportConfirm").Checked = true;
                Find<FluentButton>(dialog, "ArchivistImportRun").PerformClick();
                Pump(() => reached.IsSet);
                cancel(dialog);
                go.Set();
                Pump(() => !view.Busy);
                check(dialog);
            });
            view.ImportFile();
            view.Store.Hooks = null;
            session.Settle();
            Pump(() => session.Tasks.IsQuiescent);
        }
        void Stop(ImportDialog dialog) => Find<FluentButton>(dialog, "ArchivistImportCancel").PerformClick();

        foreach (string at in (string[])["verify", "commit"])
        {
            Import("Před", at, dialog => session.Tasks.Cancel(Task("Import katalogu").Id), dialog => Check(dialog.Result == null && dialog.StatusText.StartsWith("Zrušeno. Nový katalog nevznikl.", StringComparison.Ordinal), at + ": " + dialog.StatusText));
            Check(!Exists("Před") && view.Catalog == null && view.Store.Unfinished == 0, at + ": something was created");
            Check(Task("Import katalogu").State == WorkState.Canceled, at + ": " + Task("Import katalogu"));
        }
        // From the panel of tasks and by closing the dialog, always after the folder got its final name.
        Import("Po A", "published", _ => session.Tasks.Cancel(Task("Import katalogu").Id), dialog => Check(dialog.Result != null, "published: " + dialog.StatusText));
        Check(Exists("Po A") && view.Catalog?.Name == "Po A" && Task("Import katalogu") is { State: WorkState.Completed, Error: null }, "cancelled after the commit: " + Task("Import katalogu"));
        Import("Po B", "open", Stop, dialog => Check(dialog.Result != null && dialog.DialogResult == DialogResult.OK, "open: " + dialog.StatusText));
        Check(Exists("Po B") && view.Catalog?.Name == "Po B" && Task("Import katalogu").State == WorkState.Completed, "the dialog closed after the commit: " + Task("Import katalogu"));
        // The check after the commit fails: the target exists and nobody may say otherwise, even when the window was to close.
        foreach (string at in (string[])["open"])
        {
            Import("Po C", at, Stop, dialog => Check(dialog.Visible && dialog.Result == null && dialog.StatusText.StartsWith("Katalog je zapsaný", StringComparison.Ordinal), at + ": " + dialog.StatusText), new IOException("simulated"));
            var work = Task("Import katalogu");
            Check(Exists("Po C") && view.Catalog?.Name == "Po B" && work.State == WorkState.Failed && work.Error?.StartsWith("Katalog je zapsaný", StringComparison.Ordinal) == true, "failed after the commit: " + work);
        }
        session.Await(view.Open("Po C"));
        Check(view.Catalog?.Name == "Po C" && view.CloseRefusal == null && view.Store.Names().Count == 3, "the written catalogue opens");
    }

    private static void Lifecycle()
    {
        using var env = new Env();
        using var session = new Session(env);
        session.Import(env.Copy("typical.json"), "Sbírka");
        var view = session.View;
        var module = new ArchivistModule();
        Check(module.PrepareCloseAsync().Result == null, "a module without a screen can close");
        module.Dispose(); module.Dispose();
        Check(view.CloseRefusal == null, "an idle workspace refuses to close");
        string? refusal = null;
        session.Dialog<OpenDialog>(dialog => { refusal = view.CloseRefusal; dialog.Close(); });
        session.Await(view.OpenOther());
        Check(refusal != null && view.CloseRefusal == null, "the close under an open dialog");

        // Keyboard: the list answers the arrows and typing, Ctrl+O opens the dialog, the order of Tab follows the screen.
        view.Gallery.Focus();
        Choose(view, 0);
        SendMessage(view.Gallery.Handle, 0x0100, (nint)Keys.Right, 0);
        Application.DoEvents();
        Check(Current(view) == 1 && view.Detail.Report.ToString().StartsWith(CatalogText.Title(view.Selection.Results[1].Item), StringComparison.Ordinal), "arrow right");
        bool asked = false;
        session.Dialog<OpenDialog>(_ => asked = true);
        Message key = default;
        key.HWnd = view.Gallery.Handle;
        Check((bool)typeof(Control).GetMethod("ProcessCmdKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(view.Gallery, [key, Keys.Control | Keys.O])! && asked, "Ctrl+O");
        session.Settle();
        Find<ModuleNavigationItem>(view, "ArchivistNavDiagnostics").PerformClick();
        Check(view.Diagnostics.Visible && !view.Gallery.Visible && Find<ModuleNavigationItem>(view, "ArchivistNavDiagnostics").IsSelected, "diagnostics");
        Find<ModuleNavigationItem>(view, "ArchivistNavCatalog").PerformClick();
        Check(!view.Diagnostics.Visible && view.Gallery.Visible, "back to the list");
        Check(view.Gallery.AccessibleName == "Záznamy katalogu" && view.Gallery.AccessibilityObject.GetChildCount() == view.Selection.Results.Count
            && view.Detail.Box.AccessibleName == "Detail záznamu" && All(view).OfType<FluentButton>().All(b => (b.AccessibleName ?? b.Text).Length > 1), "accessible names");

        // Theme keeps the selection; the tab closes and opens a fresh screen over the same catalogue.
        Choose(view, 3);
        session.Shell.SetTheme(HubTheme.Light);
        session.Shell.SetTheme(HubTheme.Dark);
        Check(Current(view) == 3 && ReferenceEquals(view, session.View), "the theme reset the work");
        string before = Snapshot(env.Module);
        session.Shell.ShowHome();
        session.Shell.OpenModule("Archivist");
        Check(ReferenceEquals(view, session.View), "switching created another screen");
        Check((bool)typeof(MainForm).GetMethod("ProcessCmdKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(session.Shell, [key, Keys.Control | Keys.W])!, "Ctrl+W");
        Pump(() => view.IsDisposed);
        session.Shell.OpenModule("Archivist");
        session.Settle();
        Check(!ReferenceEquals(view, session.View) && session.View.Catalog?.Name == "Sbírka" && before == Snapshot(env.Module), "the reopened tab");
    }

    private static void Layout()
    {
        foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
        {
            using var env = new Env();
            using var dpi = new SystemDpi(scale);
            using var session = new Session(env);
            session.Import(env.Copy("edge-cases.json"), "Katalog s opravdu dlouhým názvem, který se do hlavičky malého okna nevejde", dialog =>
            {
                foreach (Size size in new[] { dialog.Size, dialog.MinimumSize })
                {
                    dialog.Size = size;
                    Application.DoEvents();
                    foreach (string name in (string[])["ArchivistImportBrowse", "ArchivistImportSummary", "ArchivistImportName", "ArchivistImportConfirm", "ArchivistImportRun", "ArchivistImportCancel"])
                    {
                        var control = Find<Control>(dialog, name);
                        var bounds = dialog.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
                        Check(dialog.ClientRectangle.Contains(bounds) && control.Parent!.ClientRectangle.Contains(control.Bounds), $"{name} is clipped in the import at {size} ×{scale}: {bounds} in {dialog.ClientSize}");
                        if (control is FluentButton button) Check(TextRenderer.MeasureText(button.Text, button.Font).Width <= button.Width, $"{name} does not fit its text ×{scale}");
                    }
                    Check(Find<Control>(dialog, "ArchivistImportSummary").Height >= 120 * scale, $"the summary is too small at {size} ×{scale}");
                }
                if (scale != 1) Capture(dialog, $"ar04-import-scale-{scale * 100:0}");
            });
            var view = session.View;
            foreach (Size size in new[] { new Size(1280, 860), session.Shell.MinimumSize })
                foreach (HubTheme theme in Enum.GetValues<HubTheme>())
                    foreach (bool diagnostics in new[] { false, true })
                    {
                        session.Shell.SetTheme(theme);
                        session.Shell.Size = Scaled(session, size, scale);
                        view.Navigate(diagnostics);
                        Application.DoEvents();
                        string state = $"{size} ×{scale} {theme} {(diagnostics ? "diagnostics" : "catalogue")}";
                        foreach (string name in (string[])["ArchivistMenu", "ArchivistTitle", "ArchivistState", "ArchivistNavCatalog", "ArchivistNavDiagnostics", "ArchivistDevelopment",
                            .. diagnostics ? Array.Empty<string>() : ["ArchivistSearch", "ArchivistFilterToggle", "ArchivistSort", "ArchivistCardSize", "ArchivistAsList", "ArchivistFound", "ArchivistSelectAll"]])
                        {
                            var control = Find<Control>(view, name);
                            // Six items do not fit the smallest window, there the panel scrolls (RH-080); each one has to be reachable.
                            if (control is ModuleNavigationItem) ((ScrollableControl)control.Parent!).ScrollControlIntoView(control);
                            var bounds = view.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
                            Check(control.Visible && control.Parent!.ClientRectangle.Contains(control.Bounds) && view.ClientRectangle.Contains(bounds), $"{name} is clipped at {state}: {bounds} in {view.ClientSize}");
                            if (control is FluentButton button) Check(TextRenderer.MeasureText(button.Text, button.Font).Width <= button.Width, $"{name} does not fit its text at {state}: {TextRenderer.MeasureText(button.Text, button.Font).Width} in {button.Width}, font {button.Font.SizeInPoints} of {view.Font.SizeInPoints}, DPI {button.DeviceDpi}");
                        }
                        Check(view.Parent!.ClientRectangle.Contains(view.Bounds), $"the workspace exceeds its place at {state}: {view.Bounds} in {view.Parent.ClientSize}, minimum {view.MinimumSize}, {view.Dock}");
                        Control content = diagnostics ? view.Diagnostics : view.Gallery;
                        Check(content.Visible && content.Height >= 150 * scale && content.Width >= 200 * scale, $"the content is too small at {state}: {content.Size}");
                        if (!diagnostics && view.Detail.Visible) Check(view.Detail.Width >= 200 * scale && view.Detail.Left >= 0, $"the detail is too small at {state}: {view.Detail.Size}");
                    }
            view.Navigate(false);
            foreach (Size size in new[] { new Size(1280, 860), session.Shell.MinimumSize, new Size(1700, 860) })
                for (int type = 0; type < 5; type++)
                {
                    session.Shell.Size = Scaled(session, size, scale);
                    if (!view.Editing) { view.Pick(view.Selection.Results[2].Id); view.StartEdit(); CheckForm(view, $"{size} ×{scale}, just opened", scale); }
                    Find<FluentComboBox>(view, "ArchivistEditType").SelectedIndex = type;
                    Application.DoEvents();
                    CheckForm(view, $"{size} ×{scale}, type {type}", scale);
                    if (_screenshots != null && type == 1 && (scale == 1 || scale == 1.5f)) Capture(session.Shell, $"ar05a-form-{size.Width}-{scale * 100:0}");
                }
            session.Dialog<UnsavedDialog>(dialog => { CheckDialog(dialog, scale); Find<FluentButton>(dialog, "ArchivistUnsavedDiscard").PerformClick(); });
            session.Await(view.LeaveDraft());
            session.Dialog<MediaDialog>(dialog => CheckDialog(dialog, scale)); view.ChooseMedia();
            session.Dialog<DeleteDialog>(dialog => CheckDialog(dialog, scale));
            view.Pick(view.Selection.Results.First(r => r.UncertainCollections.Count > 0).Id); session.Await(view.DeleteShown());
            if (_screenshots != null && scale != 1)
            {
                session.Shell.SetTheme(HubTheme.Dark);
                session.Shell.Size = new((int)(1000 * scale), (int)(700 * scale));
                view.Navigate(false);
                Capture(session.Shell, $"ar04-scale-{scale * 100:0}");
            }
        }
    }

    /// <summary>The smallest size comes from the Shell in real pixels already; scaled once more it would not be the smallest one.</summary>
    private static Size Scaled(Session session, Size size, float scale) => size == session.Shell.MinimumSize ? size : new((int)(size.Width * scale), (int)(size.Height * scale));

    private static void CheckForm(ArchivistWorkspace view, string state, float scale)
    {
        var editor = view.Editor;
        var fields = Find<Panel>(editor, "ArchivistEditorFields");
        Check(editor.Visible && fields.Height >= 180 * scale && !fields.HorizontalScroll.Visible, $"the form at {state}: {fields.Size}, horizontal bar {fields.HorizontalScroll.Visible}");
        var shown = fields.Controls[0].Controls.Cast<Control>().Where(c => c.Visible).ToArray();
        Check(shown.Length > 15, "fields at " + state);
        foreach (var control in shown)
        {
            Check(control.Left >= 0 && control.Right <= fields.ClientSize.Width && control.Height > 10, $"{control.Name}{control.Text} is out at {state}: {control.Bounds} in {fields.ClientSize}");
            foreach (var other in shown) Check(control == other || !control.Bounds.IntersectsWith(other.Bounds), $"{control.Name}{control.Text} {control.Bounds} overlaps {other.Name}{other.Text} {other.Bounds} at {state}");
            if (control is Label { Text.Length: > 0 } label) Check(TextRenderer.MeasureText(label.Text, label.Font, new(label.Width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height <= label.Height + 2, $"{label.Text} is cut at {state}");
        }
        foreach (string name in (string[])["ArchivistSave", "ArchivistCancelEdit", "ArchivistEditorStatus"]) Check(editor.ClientRectangle.Contains(Find<Control>(editor, name).Bounds), name + " is clipped at " + state);
    }

    private static void CheckDialog(Form dialog, float scale)
    {
        foreach (var box in All(dialog).OfType<FluentCheckBox>()) Check(TextRenderer.MeasureText(box.Text, box.Font).Width + 32 * scale <= box.Width, $"{box.Text} does not fit ×{scale}: {box.Width}");
        foreach (var control in All(dialog).Where(c => c is Label or FluentButton && c.Visible))
        {
            var bounds = dialog.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
            Check(dialog.ClientRectangle.Contains(bounds) && control.Parent!.ClientRectangle.Contains(control.Bounds), $"{control.Text} is clipped in {dialog.Name} ×{scale}: {bounds} in {dialog.ClientSize}");
            if (control is FluentButton) Check(TextRenderer.MeasureText(control.Text, control.Font).Width <= control.Width, $"{control.Text} does not fit ×{scale}");
        }
    }

    /// <summary>
    /// The application is system DPI aware, so every control takes the DPI of the system at its start. Replacing that one
    /// value makes all metrics, the automatic scaling and the text drawn by TextRenderer real. Native text (the detail, text boxes) keeps the size of the physical screen.
    /// </summary>
    private sealed class SystemDpi : IDisposable
    {
        private static readonly System.Reflection.FieldInfo Field = new[] { typeof(Control).Assembly }.Concat(typeof(Control).Assembly.GetReferencedAssemblies().Select(System.Reflection.Assembly.Load))
            .SelectMany(a => a.GetTypes()).Where(t => t.Name == "ScaleHelper").SelectMany(t => t.GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)).Single(f => f.Name.Contains("InitialSystemDpi", StringComparison.Ordinal));
        private readonly object? _previous = Field.GetValue(null);
        public SystemDpi(float scale) { Field.SetValue(null, (int)(96 * scale)); using var probe = new Control(); Check(probe.DeviceDpi == (int)(96 * scale), "the DPI was not replaced"); }
        public void Dispose() => Field.SetValue(null, _previous);
    }

    // ---- Screenshots and volume ---------------------------------------------------------------------------------------

    private static void Screenshots()
    {
        Directory.CreateDirectory(_screenshots!);
        using var env = new Env();
        using var session = new Session(env);
        var view = session.View;
        void Both(string name)
        {
            foreach (HubTheme theme in Enum.GetValues<HubTheme>()) { session.Shell.SetTheme(theme); Application.DoEvents(); Capture(session.Shell, $"ar04-{name}-{theme.ToString().ToLowerInvariant()}"); }
            session.Shell.SetTheme(HubTheme.Dark);
        }
        session.Shell.ShowHome();
        var usual = session.Shell.Size;
        session.Shell.Size = new(1180, 1120); // the card of Archivist is in the third group
        Both("home");
        session.Shell.Size = usual;
        session.Shell.OpenModule("Archivist");
        Both("empty");
        foreach (HubTheme theme in new[] { HubTheme.Light, HubTheme.Dark })
        {
            session.Shell.SetTheme(theme);
            session.Import(env.Copy("edge-cases.json"), "Okrajové případy " + theme, dialog => Capture(dialog, "ar04-import-" + theme.ToString().ToLowerInvariant()));
            session.Dialog<NameDialog>(dialog => { Find<TextBox>(dialog, "ArchivistNameBox").Text = "Okrajové případy " + theme; Application.DoEvents(); Capture(dialog, "ar04-new-" + theme.ToString().ToLowerInvariant()); });
            session.Await(view.CreateNew());
            session.Dialog<OpenDialog>(dialog => Capture(dialog, "ar04-open-" + theme.ToString().ToLowerInvariant()));
            session.Await(view.OpenOther());
        }
        view.Navigate(true);
        Both("diagnostics");
        session.Import(env.Copy("typical.json"), "Sbírka pohlednic");
        Choose(view, 1);
        view.Gallery.Focus();
        Both("catalog");
        session.Shell.Size = session.Shell.MinimumSize;
        Application.DoEvents();
        Both("small");
        session.Shell.Size = new(1600, 900);
        Choose(view, 3);
        Both("wide");
        foreach (var mode in new[] { ("hero", 0), ("compact", 1) })
            using (var bitmap = new Bitmap(880, 200))
            {
                using (var g = Graphics.FromImage(bitmap))
                    foreach (bool dark in new[] { true, false })
                    {
                        int left = dark ? 0 : 440;
                        using (var back = new SolidBrush(ControlTokens.For(dark).Panel)) g.FillRectangle(back, left, 0, 440, 200);
                        var identity = ModuleVisualProfile.For("Archivist");
                        var palette = ShellPalette.For(dark ? HubTheme.Dark : HubTheme.Light);
                        int x = left + 10;
                        foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
                        {
                            var box = mode.Item2 == 0 ? new RectangleF(x, 20, 70 * scale, 54 * scale) : new RectangleF(x, 20, 32 * scale, 32 * scale);
                            if (mode.Item2 == 0) ModuleIllustration.Draw(g, box, identity, palette, false); else ModuleIllustration.DrawCompact(g, box, identity, palette);
                            if (mode.Item2 == 1) ModuleIllustration.DrawCompact(g, new RectangleF(x, 130, 16 * scale, 16 * scale), identity, palette);
                            x += (int)(mode.Item2 == 0 ? 72 * scale : 50 * scale) + 6;
                        }
                    }
                bitmap.Save(Path.Combine(_screenshots!, $"ar04-mark-{mode.Item1}.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
    }

    // ---- The published candidate --------------------------------------------------------------------------------------

    /// <summary>
    /// The real EXE behind its own guard. It must refuse any start without its isolated root; started by its launcher it
    /// imports synthetic data, ends, and shows the same catalogue after the next start. The data folder has to be empty before
    /// and is emptied after, so the user gets a fresh profile.
    /// </summary>
    internal static void RegisterPublished(Action<string, Action> run, string launcher, string evidence) => run("AR-06C: published candidate", () =>
    {
        launcher = Path.GetFullPath(launcher);
        evidence = Path.GetFullPath(evidence);
        string home = Path.GetDirectoryName(launcher)!, data = Path.Combine(home, "data"), exe = Path.Combine(home, "candidate", "RadimHub.Shell.exe");
        Check(File.Exists(launcher) && File.Exists(exe), "the launcher or the EXE is missing");
        Check(!Directory.Exists(data) || !Directory.EnumerateFileSystemEntries(data).Any(), "the data folder of the candidate is not empty");
        Directory.CreateDirectory(evidence);
        foreach (string? root in new[] { null, Path.Combine(home, "elsewhere"), "data" })
        {
            var start = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = home };
            start.Environment.Remove("RADIMHUB_AR06C_ROOT");
            if (root != null) start.Environment["RADIMHUB_AR06C_ROOT"] = root;
            using var process = Process.Start(start)!;
            Check(process.WaitForExit(30_000) && process.ExitCode == 64, $"started with the root {root ?? "missing"}");
        }
        Check(!Directory.Exists(data) || !Directory.EnumerateFileSystemEntries(data).Any(), "a refused start wrote data");
        // Synthetic records with pictures. They stay for the review, as does the profile that was made from them.
        var synthetic = new Env(Path.Combine(home, "synteticka-data"));
        File.Move(PrintExport(synthetic, 130, images: true), Path.Combine(synthetic.Root, "katalog.json"), overwrite: true);
        string media = Path.Combine(synthetic.Root, "obrazky");
        Scan(Path.Combine(media, "P000001_front.jpg"), 1748, 1240, Color.Bisque); Scan(Path.Combine(media, "P000001_back.jpg"), 1748, 1240, Color.Beige);
        Scan(Path.Combine(media, "P000002_front.jpg"), 1240, 1748, Color.Linen);
        File.WriteAllBytes(Path.Combine(media, "P000003_front.jpg"), File.ReadAllBytes(Path.Combine(media, "P000001_front.jpg"))[..20_000]); // damaged on purpose
        Scan(Path.Combine(media, "P000003_back.jpg"), 1748, 1240, Color.Ivory);
        string originals = Snapshot(media);
        string? saved = null;
        for (int turn = 1; turn <= 2; turn++)
        {
            string result = Path.Combine(evidence, "result.txt");
            File.Delete(result);
            var start = new ProcessStartInfo("cmd.exe", ["/d", "/c", launcher]) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() };
            start.Environment.Remove("RADIMHUB_AR06C_ROOT"); // the launcher sets it itself
            start.Environment["DOTNET_STARTUP_HOOKS"] = typeof(ArchivistTests).Assembly.Location;
            start.Environment["RADIMHUB_AR06C_TEST"] = evidence;
            start.Environment["RADIMHUB_AR06C_DATA"] = synthetic.Root;
            start.Environment["RADIMHUB_AR06C_TURN"] = turn.ToString(System.Globalization.CultureInfo.InvariantCulture);
            using (var process = Process.Start(start)!) Check(process.WaitForExit(30_000), "the launcher does not end");
            var watch = Stopwatch.StartNew();
            while (!File.Exists(result)) { Check(watch.Elapsed < TimeSpan.FromMinutes(2), "the candidate did not answer"); Thread.Sleep(100); }
            Thread.Sleep(200);
            string[] lines = File.ReadAllLines(result);
            Console.WriteLine($"  start {turn}: {string.Join(" | ", lines)}");
            int id = int.Parse(lines[0], System.Globalization.CultureInfo.InvariantCulture);
            try { using var shell = Process.GetProcessById(id); Check(shell.WaitForExit(30_000), "the candidate did not end"); } catch (ArgumentException) { }
            Check(lines[1] == "PASS", string.Join('\n', lines));
            Check(saved == null || saved == lines[2], "the catalogue after the restart is another one");
            saved = lines[2];
        }
        Check(Directory.GetFiles(Path.Combine(data, "Modules", "Archivist", "catalogs"), "*", SearchOption.AllDirectories).Length > 0, "the catalogue is not in the isolated profile");
        using (new FileStream(Path.Combine(data, ".candidate.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } // released
        Check(originals == Snapshot(media), "SHA-256 of the originals");
    });

    /// <summary>Runs inside the published EXE, after its own guard and start.</summary>
    internal static void AttachPublished(string evidence)
    {
        bool first = Environment.GetEnvironmentVariable("RADIMHUB_AR06C_TURN") == "1";
        for (var folder = new DirectoryInfo(Path.GetDirectoryName(typeof(ArchivistTests).Assembly.Location)!); folder != null; folder = folder.Parent)
            if (Directory.Exists(Path.Combine(folder.FullName, "migration", "archivist", "fixtures"))) { _fixtures = Path.Combine(folder.FullName, "migration", "archivist", "fixtures"); break; }
        Application.Idle += Idle;
        async void Idle(object? sender, EventArgs e)
        {
            if (Application.OpenForms.OfType<MainForm>().FirstOrDefault() is not { Visible: true } shell) return;
            Application.Idle -= Idle;
            string dialogs = "";
            var result = new List<string> { Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            try
            {
                var paths = (HubPaths)AppContext.GetData(RadimHub.Shell.Program.IsolatedDataRoot)!;
                Check(string.Equals(paths.Root, Environment.GetEnvironmentVariable("RADIMHUB_AR06C_ROOT"), StringComparison.OrdinalIgnoreCase), "another root " + paths.Root);
                Check(shell.Text.Contains("Archivist AR-06c · izolovaný profil", StringComparison.Ordinal), "title " + shell.Text);
                All(shell).OfType<ModuleCard>().Single(c => c.Module.Id == "Archivist").PerformClick();
                var view = All(shell).OfType<ArchivistWorkspace>().Single();
                while (view.Busy) await Task.Delay(10);
                if (first)
                {
                    Check(view.Catalog == null, "the first start is not empty");
                    string data = Environment.GetEnvironmentVariable("RADIMHUB_AR06C_DATA")!;
                    // Only the system window for choosing a file is skipped; the dialog of the import is the real modal one.
                    view.PickFile = _ => Path.Combine(data, "katalog.json");
                    var drive = DriveImport();
                    Find<FluentButton>(view, "ArchivistWelcomeImport").PerformClick();
                    await drive;
                    while (view.Busy) await Task.Delay(10);
                    view.Store.SetMediaFolder("Sbírka", Path.Combine(data, "obrazky"));
                    var page = OpenPrintPage(view);
                    Check(page.SummaryText.Contains("130 štítků, 3 strany A4", StringComparison.Ordinal), page.SummaryText);
                    Find<FluentTabControl>(page, "ArchivistLabelTabs").SelectedIndex = 1;
                    Find<FluentTextBox>(page, "ArchivistLabelOffsetY").Text = "2";
                    Find<FluentButton>(page, "ArchivistLabelSave").PerformClick();
                    while (view.Busy) await Task.Delay(10);
                    Check(!page.SettingsDirty, "the settings are not saved " + view.NoticeText);

                    // The real dialog of Windows opens and is given up; nothing is sent and nothing changes.
                    string before = Snapshot(view.Catalog!.Folder);
                    using (var person = CancelPrintDialog())
                    {
                        await view.PrintLabels();
                        dialogs = "dialog: " + (await person.StandardOutput.ReadToEndAsync()).Trim();
                    }
                    Check(dialogs.EndsWith("CANCELED", StringComparison.Ordinal) && view.NoticeText == "Tisk byl zrušen, nic se neodeslalo." && !page.AsksForConfirmation && before == Snapshot(view.Catalog.Folder), dialogs + ", " + view.NoticeText);

                    // A job into a file, with the real queue. Only the answer of the dialog is given here.
                    if (PrinterSettings.InstalledPrinters.Cast<string>().Contains(PdfPrinter))
                    {
                        string pdf = Path.Combine(evidence, "ar06c-kandidat-stitky.pdf");
                        File.Delete(pdf);
                        view.PrintSteps = new() { Ask = (_, _) => new() { PrinterName = PdfPrinter, PrintToFile = true, PrintFileName = pdf, PrintRange = PrintRange.SomePages, FromPage = 1, ToPage = 1 } };
                        await view.PrintLabels();
                        Check(page.AsksForConfirmation && before == Snapshot(view.Catalog.Folder), "sent " + view.NoticeText);
                        ShellUiTests.Capture(shell, Path.Combine(evidence, "ar06c-kandidat-odeslano.png"));
                        Find<FluentButton>(page, "ArchivistLabelConfirm").PerformClick();
                        while (view.Busy) await Task.Delay(10);
                        for (int wait = 0; wait < 300 && !(File.Exists(pdf) && new FileInfo(pdf).Length > 0); wait++) await Task.Delay(100);
                        Check(new FileInfo(pdf).Length > 0, "no file from the queue");
                    }
                    else await view.SetPrinted([.. page.Found.Take(44).Select(r => r.RecordId)], true, after: true);
                    view.PrintSteps = new();
                }
                while (view.Busy) await Task.Delay(10);
                var labels = OpenPrintPage(view);
                // 44 confirmed on the first page and 9 later ones that the export already had.
                Check(view.Catalog is { Name: "Sbírka", Origin: CatalogOrigin.Edited } && labels.Found.Count(r => r.Printed) == 53, $"printed {labels.Found.Count(r => r.Printed)}, {view.NoticeText}");
                Check(Find<FluentTextBox>(labels, "ArchivistLabelOffsetY").Text == "2" && Find<FluentTextBox>(labels, "ArchivistLabelOffsetX").Text == "8", "the settings");
                if (!first) ShellUiTests.Capture(shell, Path.Combine(evidence, "ar06c-kandidat-restart.png"));
                view.Navigate(ArchivistWorkspace.Place.Catalog);
                result.Add(StrictJson.Sha256(File.ReadAllBytes(Path.Combine(view.Catalog!.Folder, "catalog.json"))));
                result.Insert(1, "PASS"); result.Add(shell.Text); result.Add(dialogs);
            }
            catch (Exception error) { result.Insert(1, "FAIL"); result.Add(error.ToString()); }
            string temporary = Path.Combine(evidence, "result.tmp");
            File.WriteAllLines(temporary, result);
            File.Move(temporary, Path.Combine(evidence, "result.txt"), overwrite: true);
            shell.Close();
        }
    }

    /// <summary>Works with the modal dialog from its own message loop, as a person would.</summary>
    private static async Task DriveImport()
    {
        ImportDialog? dialog;
        while ((dialog = Application.OpenForms.OfType<ImportDialog>().FirstOrDefault()) is not { Visible: true }) await Task.Delay(10);
        Find<FluentButton>(dialog, "ArchivistImportBrowse").PerformClick();
        var confirm = Find<CheckBox>(dialog, "ArchivistImportConfirm");
        while (dialog.Plan == null || !confirm.Enabled) await Task.Delay(10);
        Find<TextBox>(dialog, "ArchivistImportName").Text = "Sbírka";
        confirm.Checked = true;
        Find<FluentButton>(dialog, "ArchivistImportRun").PerformClick();
        while (dialog.Visible) await Task.Delay(10);
    }

    private static void Capture(Form form, string name)
    {
        if (_screenshots == null) return;
        Directory.CreateDirectory(_screenshots);
        Application.DoEvents();
        form.Refresh();
        ShellUiTests.Capture(form, Path.Combine(_screenshots, name + ".png"));
    }

    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);

    /// <summary>Presses Cancel in the print dialog of Windows 11. The dialog lives in a process of its own, so only its accessible tree reaches it.</summary>
    private static Process CancelPrintDialog()
    {
        const string script = """
            Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
            $element = [System.Windows.Automation.AutomationElement]; $until = (Get-Date).AddSeconds(60)
            while ((Get-Date) -lt $until) {
              foreach ($process in Get-Process PrintDialog -ErrorAction SilentlyContinue) {
                $mine = New-Object System.Windows.Automation.AndCondition((New-Object System.Windows.Automation.PropertyCondition($element::ProcessIdProperty, $process.Id)), (New-Object System.Windows.Automation.PropertyCondition($element::AutomationIdProperty, 'CloseButton')))
                $button = $element::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $mine)
                if ($button) { $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); 'CANCELED'; exit }
              }
              Start-Sleep -Milliseconds 300
            }
            'NOT FOUND'
            """;
        var start = new ProcessStartInfo("powershell.exe", ["-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script))]) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        start.Environment.Remove("DOTNET_STARTUP_HOOKS");
        return Process.Start(start)!;
    }
}
