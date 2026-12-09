using System.Diagnostics;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.ImageProcessing;
using RadimHub.Modules.ImageConverter;
using RadimHub.Shell;
using static ImageWorkspaceTests;

/// <summary>
/// IC-E7 (RH-075, RH-076): search and filters as a view of the list, the scope of a batch (whole list, selected, shown),
/// the selection by identity under filters, the context actions of an item over the shared shell locations and their
/// interplay with the persistent work list of IC-E6. Only isolated temporary data folders are used; the shell is replaced
/// by a test hook, so nothing opens on the desktop.
/// </summary>
internal static class IceFilterUiTests
{
    internal static void Register(Action<string, Action> run, string? screenshots)
    {
        run("IC-E7 search and filters: a view only, counts, selection by identity, work list unchanged", Filters);
        run("IC-E7 batch scope: whole list, selected, shown; empty scope refuses; snapshot at start; plan uses the same sources", Scope);
        run("IC-E7 context actions: original, actual result, missing and unpublished files, clipboard, nothing converts", Actions);
        run("IC-E7 shared shell locations refuse invalid, device, missing and foreign-type paths", Locations);
        run("IC-E7 work list: a hidden selection is kept across a restart, the filter is not", Restart);
        run("IC-E7 2000 items: a keystroke filters without sorting, reading files or blocking", Thousands);
        run("IC-E7.1 typed search still waiting for its pause: actions apply it first and stop when it changed the rows", Pending);
        run("IC-E7.1 context menu target: right click on another row, multiple selection, blank space, keyboard", MenuTarget);
        if (screenshots is not null) run("IC-E7 captures: filter bar, scope and item menu in Light and Dark, compact layout", () => Captures(screenshots));
    }

    private static void Check(bool condition, string message = "Assertion failed") { if (!condition) throw new InvalidOperationException(message); }
    private static T Find<T>(Control root, string name) where T : Control => root.Controls.Find(name, true).OfType<T>().Single();

    private static string NewRoot()
    {
        string root = Path.Combine(Path.GetTempPath(), "RadimHub-E7-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "Fotografie"));
        return root;
    }

    private static void Delete(string root)
    {
        Check(Path.GetFullPath(root).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) && Path.GetFileName(root).StartsWith("RadimHub-E7-"));
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }

    private static string Fixture(string root, string name, Color color, ImageFormat? format = null)
    {
        string path = Path.Combine(root, "Fotografie", name);
        using var image = new Bitmap(240, 160);
        using (var g = Graphics.FromImage(image)) { g.Clear(color); using var brush = new SolidBrush(Color.White); g.FillEllipse(brush, 30, 20, 120, 80); }
        image.Save(path, format ?? ImageFormat.Png);
        return path;
    }

    private sealed class App : IDisposable
    {
        internal TaskService Tasks { get; } = new();
        internal ImageConverterModule Module { get; } = new();
        private readonly ModuleHost _host;
        internal MainForm Shell { get; }
        internal ConverterWorkspace View => (ConverterWorkspace)Module.Screen;
        internal ListView List => Find<ListView>(View, "Images");
        internal string Data { get; }
        internal App(string root, Size? size = null)
        {
            var paths = new HubPaths(root);
            Data = paths.ModuleDirectory("ImageConverter");
            _host = new([Module], paths, Tasks);
            Shell = new(_host, Tasks, new(Path.Combine(root, "settings"))) { ClientSize = size ?? new(1280, 820), StartPosition = FormStartPosition.Manual, Location = new(20, 20) };
            Shell.Show(); Shell.OpenModule("ImageConverter"); Application.DoEvents();
        }
        internal string WorklistFile => Path.Combine(Data, PrismWorklistStore.FileName);
        internal void Import(params string[] paths) { View.Import(paths.Select(p => new ImageBatchInput(p))); Pump(() => !View.Importing, 300); }
        internal void Output(string directory)
        {
            Find<ComboBox>(View, "OutputLocation").SelectedIndex = 0;
            Find<TextBox>(View, "OutputDirectory").Text = directory; Application.DoEvents();
        }
        internal void Batch()
        {
            View.StartBatch();
            Pump(() => View.BatchRunning || View.LastBatchResult is not null, 30);
            Pump(() => !View.BatchRunning && Tasks.IsQuiescent, 120);
        }
        /// <summary>Selects the given items by identity (as a user does in the shown rows).</summary>
        internal void Select(params string[] paths)
        {
            var shown = View.VisibleItems.Select(i => i.Path).ToList();
            List.SelectedIndices.Clear();
            foreach (string path in paths) { int index = shown.IndexOf(path); Check(index >= 0, "not shown: " + path); List.SelectedIndices.Add(index); }
            if (paths.Length > 0) List.Items[shown.IndexOf(paths[0])].Focused = true;
            Pump(() => paths.All(View.SelectedPaths.Contains));
        }
        internal string[] Shown => View.VisibleItems.Select(i => Path.GetFileName(i.Path)).ToArray();
        internal string[] SelectedRows => List.SelectedIndices.Cast<int>().Select(i => View.VisibleItems[i].Path).ToArray();
        internal string Status => Find<Label>(View, "WorkspaceStatus").Text;
        internal string Summary => Find<Label>(View, "BatchSummary").Text;
        internal void Flush() { Check(View.Worklist.FlushAsync().Wait(30_000), "worklist flush"); }
        /// <summary>Waits until the saved work list (written with a delay) satisfies <paramref name="done"/>.</summary>
        internal WorklistDocument Saved(Func<WorklistDocument, bool> done)
        {
            WorklistDocument? document = null;
            Pump(() =>
            {
                try { document = File.Exists(WorklistFile) ? new PrismWorklistStore(Data, null).Load().Document : null; }
                catch (IOException) { document = null; }
                return document is not null && done(document);
            }, 30);
            return document!;
        }
        public void Dispose()
        {
            if (!Shell.IsDisposed) { Shell.Close(); Pump(() => Shell.IsDisposed, 60); }
            Shell.Dispose(); _host.Dispose(); Module.Dispose(); Tasks.Dispose();
        }
    }

    private static void Filters()
    {
        string root = NewRoot();
        try
        {
            string a = Fixture(root, "atelier-01.png", Color.Firebrick), b = Fixture(root, "modra-kompozice.jpg", Color.SteelBlue, ImageFormat.Jpeg),
                c = Fixture(root, "atelier-02.png", Color.Olive), d = Fixture(root, "zahrada.png", Color.DarkGreen);
            using var app = new App(root);
            app.Import(a, b, c, d);
            Check(app.View.Items.Count == 4 && app.View.FormatChoices.SequenceEqual(["JPEG", "PNG"]), "formats: " + string.Join(",", app.View.FormatChoices));
            app.Select(a, b);
            app.Saved(doc => doc.Items.Count == 4 && doc.Selected.ToHashSet().SetEquals([a, b]));
            string saved = File.ReadAllText(app.WorklistFile);

            // Search by name: the hidden selected item stays selected, the counts say so and the list is untouched.
            app.View.SetSearch("atelier");
            Check(app.Shown.SequenceEqual(["atelier-01.png", "atelier-02.png"]), "search name: " + string.Join(",", app.Shown));
            Check(app.View.Items.Count == 4 && app.View.SortedItems.Count == 4 && app.View.FilterActive, "list changed by search");
            Check(app.View.SelectedPaths.SetEquals([a, b]) && app.SelectedRows.SequenceEqual([a]), "selection by identity");
            Check(app.Summary.Contains("zobrazeno 2") && app.Summary.Contains("2 vybráno") && app.Summary.Contains("1 skryto filtrem"), "summary: " + app.Summary);
            Check(Find<Button>(app.View, "ClearFilters").Enabled, "clear filters disabled");

            // Search by format, by folder, by state text; no match shows nothing without changing anything.
            app.View.SetSearch("jpeg"); Check(app.Shown.SequenceEqual(["modra-kompozice.jpg"]), "search format");
            app.View.SetSearch("FOTOGRAFIE"); Check(app.Shown.Length == 4, "search path");
            app.View.SetSearch("připraveno"); Check(app.Shown.Length == 4, "search state");
            app.View.SetSearch("nic-takoveho"); Check(app.Shown.Length == 0 && app.View.Items.Count == 4 && app.View.SelectedPaths.Count == 2, "no match");

            // Search combined with the format filter; clearing the search keeps the filter.
            app.View.SetSearch("ier-02"); app.View.SetFormatFilter("PNG"); // not a part of the temporary folder name
            Check(app.Shown.SequenceEqual(["atelier-02.png"]), "search and format");
            app.View.SetSearch(""); Check(app.Shown.Length == 3 && !app.Shown.Contains("modra-kompozice.jpg"), "format kept after clearing the search");
            // Searching and filtering never changed the saved work list.
            app.Flush();
            Check(File.ReadAllText(app.WorklistFile) == saved, "a filter changed the work list");

            // Sorting under a filter: the filter stays, the selection follows the items.
            app.View.SortBy(0); // name, descending (the list starts sorted by name)
            Check(app.Shown.SequenceEqual(["zahrada.png", "atelier-02.png", "atelier-01.png"]), "sorted filtered: " + string.Join(",", app.Shown));
            Check(app.SelectedRows.SequenceEqual([a]) && app.View.SelectedPaths.SetEquals([a, b]), "selection after sort");

            // State filters: unavailable sources (also errors), pending and completed.
            File.Delete(d);
            app.View.ClearFilters(); app.View.CheckFiles(); Pump(() => !app.View.CheckingFiles, 30);
            app.View.SetStateFilter(ItemFilter.Unavailable); Check(app.Shown.SequenceEqual(["zahrada.png"]), "unavailable: " + string.Join(",", app.Shown));
            app.View.SetStateFilter(ItemFilter.Error); Check(app.Shown.SequenceEqual(["zahrada.png"]), "errors");
            app.View.SetStateFilter(ItemFilter.Pending); Check(app.Shown.Length == 3 && !app.Shown.Contains("zahrada.png"), "pending");
            app.View.SetStateFilter(ItemFilter.Completed); Check(app.Shown.Length == 0, "completed before batch");
            app.View.ClearFilters();
            Check(!app.View.FilterActive && app.View.VisibleItems.Count == 4 && app.SelectedRows.ToHashSet().SetEquals([a, b]), "clear restores the view and the selection");
            Check(!Find<Button>(app.View, "ClearFilters").Enabled && !app.Summary.Contains("zobrazeno"), "clear state: " + app.Summary);

            // The saved list keeps the whole list and the whole selection while a filter hides a part of it.
            app.View.SetSearch("atelier");
            app.Saved(doc => doc.Items.Count == 4 && doc.Selected.ToHashSet().SetEquals([a, b]) && doc.Items.Any(i => i.Path == d));

            // Removing under a filter removes only the shown selected item; the hidden selected stays in the list and selected.
            app.Select(a);
            Check(app.View.SelectedPaths.SetEquals([a, b]), "hidden selection kept when selecting shown rows: " + string.Join(";", app.View.SelectedPaths));
            app.View.RemoveSelected();
            Check(app.View.Items.Count == 3 && app.View.Items.Any(i => i.Path == b) && app.View.SelectedPaths.SetEquals([b]), "remove under filter");
            Check(app.Status.Contains("skryté filtrem"), "remove status: " + app.Status);
            Check(File.Exists(a), "source removed");
        }
        finally { Delete(root); }
    }

    private static void Scope()
    {
        string root = NewRoot();
        try
        {
            string a = Fixture(root, "atelier-01.png", Color.Firebrick), b = Fixture(root, "modra-kompozice.png", Color.SteelBlue),
                c = Fixture(root, "atelier-02.png", Color.Olive);
            string output = Path.Combine(root, "out");
            using var app = new App(root);
            app.Import(a, b, c); app.Output(output);
            var start = Find<Button>(app.View, "StartBatch");
            Check(app.View.Scope == BatchScope.All && app.View.ScopeText == "3 ke konverzi", "default scope: " + app.View.ScopeText);

            // Selected scope with the selected item hidden: empty, refused, never the whole list.
            app.Select(a);
            app.View.SetSearch("kompozice");
            app.View.SetScope(BatchScope.Selected);
            Check(app.View.ScopeText == "Žádný platný obrázek" && !start.Enabled, "empty selected scope: " + app.View.ScopeText);
            app.View.StartBatch();
            Check(app.View.LastBatchRequest is null && !app.View.BatchRunning && app.Status.Contains("„Vybrané“"), "empty scope started: " + app.Status);
            app.View.CheckPlan();
            Check(!app.View.CheckingPlan, "plan of an empty scope");

            // Whole list under a filter: the hidden items belong to it and the scope says so.
            app.View.SetScope(BatchScope.All);
            Check(app.View.ScopeText == "3 ke konverzi vč. skrytých", "all under filter: " + app.View.ScopeText);
            Check(Find<Label>(app.View, "BatchScopeInfo").AccessibleDescription!.Contains("skrytých filtrem"), "scope description");

            // Shown scope: the plan and the batch take exactly the shown sources.
            app.View.SetScope(BatchScope.Shown);
            Check(app.View.ScopeText == "1 ke konverzi" && start.Enabled, "shown scope: " + app.View.ScopeText);
            bool shown = false;
            app.View.PlanDialogShownForTest = dialog => { shown = true; dialog.DialogResult = DialogResult.Cancel; };
            app.View.CheckPlan(); Pump(() => shown && !app.View.CheckingPlan, 120);
            Check(app.View.LastPlan!.Items.Select(i => i.SourcePath).SequenceEqual([b]), "plan sources: " + string.Join(";", app.View.LastPlan.Items.Select(i => i.SourcePath)));

            // The start takes a snapshot: clearing the filter while the start record is written changes nothing.
            app.View.BeforeBatchSessionForTest = () => app.View.ClearFilters();
            app.Batch();
            app.View.BeforeBatchSessionForTest = null;
            Check(app.View.LastBatchRequest!.Inputs.Select(i => i.Path).SequenceEqual([b]), "batch sources: " + string.Join(";", app.View.LastBatchRequest.Inputs.Select(i => i.Path)));
            Check(app.View.Outcomes.Keys.ToHashSet().SetEquals([b]) && Directory.GetFiles(output).Length == 1, "only the scope converted");
            Check(app.Status.Contains("Rozsah: zobrazené (1)") || app.View.LastBatchResult is not null, "scope note");

            // Selected scope over shown selected items; the numbering follows the sorted whole list.
            app.View.ClearFilters(); app.View.SortBy(0);
            app.Select(c, a); app.View.SetScope(BatchScope.Selected);
            Check(app.View.ScopeText == "2 ke konverzi", "selected scope: " + app.View.ScopeText);
            app.Batch();
            var inputs = app.View.LastBatchRequest!.Inputs;
            Check(inputs.Select(i => i.Path).ToHashSet().SetEquals([a, c]), "selected batch: " + string.Join(";", inputs.Select(i => i.Path)));
            var order = app.View.SortedItems.Select(i => i.Path).Where(p => p == a || p == c).ToList();
            Check(inputs.All(i => i.Ordinal == order.IndexOf(i.Path)), "ordinals: " + string.Join(";", inputs.Select(i => i.Path + "=" + i.Ordinal)));

            // A filter that hides everything leaves the shown scope empty; the batch refuses.
            app.View.SetScope(BatchScope.Shown); app.View.SetSearch("nic-takoveho");
            var before = app.View.LastBatchRequest;
            app.View.StartBatch();
            Check(ReferenceEquals(before, app.View.LastBatchRequest) && app.Status.Contains("„Zobrazené“"), "empty shown scope: " + app.Status);
        }
        finally { Delete(root); }
    }

    private static void Actions()
    {
        string root = NewRoot();
        try
        {
            string a = Fixture(root, "atelier-01.png", Color.Firebrick), b = Fixture(root, "modra-kompozice.png", Color.SteelBlue),
                c = Fixture(root, "atelier-02.png", Color.Olive);
            string output = Path.Combine(root, "out");
            var hashes = new[] { a, b, c }.ToDictionary(p => p, p => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(p))));
            using var app = new App(root);
            app.Import(a, b, c); app.Output(output);
            var calls = new List<(string Action, string Path)>();
            app.View.ShellActionForTest = (action, path) => { lock (calls) calls.Add((action, path)); };
            void Run(Action action) { action(); if (app.View.ShellActionCompletion is { } done) Pump(() => done.IsCompleted, 30); Pump(() => app.View.ShellActionCompletion is null, 30); }

            var menu = app.List.ContextMenuStrip!;
            Check(menu.Name == "ImageItemActions" && menu == app.View.ItemMenu, "list context menu");
            ToolStripMenuItem Item(string name) => menu.Items.OfType<ToolStripMenuItem>().Single(i => i.Name == name);
            var more = (ContextMenuStrip)typeof(ConverterWorkspace).GetField("_moreMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app.View)!;
            Check(more.Items.OfType<ToolStripMenuItem>().Any(i => i.Name == "CheckFiles") && more.Items.OfType<ToolStripMenuItem>().Any(i => i.Name == "OpenOutput"), "More menu kept");

            // Nothing selected: the actions are off.
            app.List.SelectedIndices.Clear(); Pump(() => app.View.SelectedPaths.Count == 0);
            menu.Show(app.List, new Point(20, 40)); Application.DoEvents();
            Check(!Item("OpenOriginal").Enabled && !Item("ShowOriginal").Enabled && !Item("CopyPath").Enabled && !Item("OpenResult").Enabled, "actions without selection");
            menu.Close(); Application.DoEvents();

            // The original: opened and shown selected, through the hook with its full path.
            app.Select(a);
            menu.Show(app.List, new Point(20, 40)); Application.DoEvents();
            Check(Item("OpenOriginal").Enabled && Item("ShowOriginal").Enabled && !Item("OpenResult").Enabled && !Item("CopyUrl").Enabled, "menu with an original");
            Check((Item("OpenResult").ToolTipText ?? "").Contains("nemá výsledek"), "unpublished reason: " + Item("OpenResult").ToolTipText);
            menu.Close(); Application.DoEvents();
            Run(app.View.OpenOriginal); Run(app.View.ShowOriginal);
            Check(calls.SequenceEqual([("open", a), ("select", a)]), "original calls: " + string.Join(";", calls));
            calls.Clear();
            Run(app.View.OpenResult);
            Check(calls.Count == 0 && app.Status.Contains("nemá výsledek konverze"), "result before a batch: " + app.Status);

            // The actual result after a batch: opened and shown; a deleted output shows its folder.
            app.Batch();
            Check(app.View.LastBatchResult is not null && app.View.Outcomes[a].Result.Image?.OutputPath is { } result && File.Exists(result), "batch result");
            string outputA = app.View.Outcomes[a].Result.Image!.OutputPath!;
            app.Select(a);
            Run(app.View.OpenResult); Run(app.View.ShowResult);
            Check(calls.SequenceEqual([("open", outputA), ("select", outputA)]), "result calls: " + string.Join(";", calls));
            calls.Clear();
            File.Delete(outputA);
            Run(app.View.ShowResult);
            Check(calls.SequenceEqual([("folder", Path.GetDirectoryName(outputA)!)]) && app.Status.Contains("už není"), "missing result: " + app.Status);
            calls.Clear();
            Run(app.View.OpenResult);
            Check(calls.Count == 0 && app.Status.Contains("už není"), "open missing result: " + app.Status);

            // A moved original: nothing opens, the status says why; Enter on the list opens the original.
            File.Move(c, c + ".moved");
            app.Select(c);
            Run(app.View.OpenOriginal);
            Check(calls.Count == 0 && app.Status.Contains("už není"), "moved original: " + app.Status);
            File.Move(c + ".moved", c);
            app.List.Focus(); Application.DoEvents();
            SendMessage(app.List.Handle, 0x0100, 0x0D, 0); Pump(() => calls.Count > 0 || app.View.ShellActionCompletion is not null, 10); Pump(() => app.View.ShellActionCompletion is null, 30);
            Check(calls.SequenceEqual([("open", c)]), "Enter opens the original: " + string.Join(";", calls));
            calls.Clear();

            // Copying: paths and names of the shown selected items in list order, hidden selected ones left out.
            app.View.SortBy(0);
            app.Select(b, a);
            app.View.CopyPaths();
            var shownOrder = app.View.VisibleItems.Select(i => i.Path).Where(p => p == a || p == b).ToArray();
            Check(Clipboard.GetText() == string.Join("\r\n", shownOrder), "copied paths: " + Clipboard.GetText());
            app.View.CopyNames();
            Check(Clipboard.GetText() == string.Join("\r\n", shownOrder.Select(Path.GetFileName)), "copied names");
            app.View.SetSearch("atelier");
            app.View.CopyPaths();
            Check(Clipboard.GetText() == a, "copied under a filter: " + Clipboard.GetText());
            app.View.ClearFilters();

            // The actions never converted, downloaded or changed a source.
            Check(app.View.Outcomes.Count == 3 && !app.View.BatchRunning && app.Tasks.IsQuiescent, "no work started");
            foreach (var (path, hash) in hashes) Check(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))) == hash, "source changed: " + path);
            Check(app.View.Items.Count == 3, "list changed");
        }
        finally { Delete(root); }
    }

    private static void Locations()
    {
        string root = NewRoot();
        try
        {
            string file = Fixture(root, "obraz.png", Color.Teal);
            string folder = Path.GetDirectoryName(file)!;
            Check(ShellLocations.Check(null).State == ShellLocationState.Invalid, "null");
            Check(ShellLocations.Check("obraz.png").State == ShellLocationState.Invalid, "relative");
            Check(ShellLocations.Check(@"\\?\" + file).State == ShellLocationState.Invalid, "device prefix");
            Check(ShellLocations.Check(@"\\.\PhysicalDrive0").State == ShellLocationState.Invalid, "device");
            Check(ShellLocations.Check("C:\\a\u0001b.png").State == ShellLocationState.Invalid, "invalid char");
            Check(ShellLocations.Check(file) is { Ready: true } ready && ready.Folder == folder, "ready file");
            Check(ShellLocations.Check(folder).State == ShellLocationState.NotAFile, "folder as file");
            Check(ShellLocations.Check(folder, folder: true).Ready && ShellLocations.Check(file, folder: true).State == ShellLocationState.NotAFile, "folder");
            var missing = ShellLocations.Check(Path.Combine(folder, "pryc.png"));
            Check(missing.State == ShellLocationState.Missing && missing.Folder == folder && missing.Problem!.Contains("už není"), "missing file");
            var gone = ShellLocations.Check(Path.Combine(root, "nic", "pryc.png"));
            Check(gone.State == ShellLocationState.Missing && gone.Folder is null, "missing folder");
            // A type the caller does not accept is refused before anything starts; a missing file too.
            string script = Path.Combine(folder, "spustit.cmd");
            File.WriteAllText(script, "exit /b 0");
            Check(ShellLocations.OpenFile(script, ImageFormats.IsImagePath) == "Tento typ souboru se z Prismu neotevírá.", "foreign type");
            Check(ShellLocations.OpenFile(Path.Combine(folder, "pryc.png"), ImageFormats.IsImagePath)!.Contains("už není"), "open missing");
            Check(ShellLocations.ShowInFolder(Path.Combine(folder, "pryc.png"))!.Contains("už není"), "show missing");
            Check(ShellLocations.OpenFolder(file) is { } notFolder && notFolder.Contains("složku"), "open file as folder");
        }
        finally { Delete(root); }
    }

    private static void Restart()
    {
        string root = NewRoot();
        try
        {
            string a = Fixture(root, "atelier-01.png", Color.Firebrick), b = Fixture(root, "modra-kompozice.png", Color.SteelBlue);
            using (var app = new App(root))
            {
                app.Import(a, b);
                app.Select(a, b);
                app.View.SetSearch("modra");
                app.View.SetScope(BatchScope.Shown);
                Check(app.View.SelectedPaths.SetEquals([a, b]), "selection before restart");
            }
            using (var app = new App(root))
            {
                Pump(() => app.View.Items.Count == 2 && app.List.SelectedIndices.Count == 2, 30);
                Check(!app.View.FilterActive && app.View.VisibleItems.Count == 2 && app.View.Scope == BatchScope.All, "filter or scope persisted");
                Check(app.View.SelectedPaths.SetEquals([a, b]) && app.SelectedRows.ToHashSet().SetEquals([a, b]), "hidden selection lost");
                Check(app.Saved(doc => doc.Items.Count == 2).Selected.Count == 2, "worklist selection");
            }
        }
        finally { Delete(root); }
    }

    private static void Thousands()
    {
        string root = NewRoot();
        try
        {
            string seed = Fixture(root, "seed.png", Color.CadetBlue);
            byte[] bytes = File.ReadAllBytes(seed); File.Delete(seed);
            string folder = Path.Combine(root, "Fotografie");
            for (int i = 0; i < 2000; i++) File.WriteAllBytes(Path.Combine(folder, $"{(i % 2 == 0 ? "sever" : "jih")}-{i:D4}.png"), bytes);
            using var app = new App(root);
            app.View.Import([new ImageBatchInput(folder)]); Pump(() => !app.View.Importing, 600);
            Check(app.View.Items.Count == 2000, "items: " + app.View.Items.Count);
            app.Select(app.View.VisibleItems[0].Path, app.View.VisibleItems[1].Path);
            var sorted = app.View.SortedItems;
            var watch = Stopwatch.StartNew();
            foreach (string query in new[] { "s", "se", "sev", "seve", "sever", "sever-1", "sever-12", "" })
                app.View.SetSearch(query);
            watch.Stop();
            double perKey = watch.Elapsed.TotalMilliseconds / 8;
            Console.WriteLine($"    IC-E7 filter of 2000 items: {perKey:N1} ms per keystroke (search, rows, selection)");
            Check(perKey < 250, $"filter too slow: {perKey:N1} ms");
            Check(ReferenceEquals(sorted, app.View.SortedItems), "a keystroke sorted the list again");
            Check(app.View.VisibleItems.Count == 2000 && app.View.SelectedPaths.Count == 2, "view after clearing the search");
            // The debounced search: typing does not filter on every character.
            var search = Find<TextBox>(app.View, "ImageSearch");
            search.Text = "jih"; Check(app.View.VisibleItems.Count == 2000, "filtered before the pause");
            Pump(() => app.View.VisibleItems.Count == 1000, 5);
        }
        finally { Delete(root); }
    }

    /// <summary>Types into the real search field: the text changes, the pause of the search has not passed yet.</summary>
    private static void Type(App app, string text)
    {
        var search = Find<TextBox>(app.View, "ImageSearch");
        search.Focus(); search.Text = text;
    }

    private static void Pending()
    {
        string root = NewRoot();
        try
        {
            string a = Fixture(root, "atelier-01.png", Color.Firebrick), b = Fixture(root, "modra-kompozice.png", Color.SteelBlue),
                c = Fixture(root, "atelier-02.png", Color.Olive);
            using var app = new App(root);
            app.Import(a, b, c); app.Output(Path.Combine(root, "out"));
            app.Select(a, b);
            const string applied = "Hledání se právě uplatnilo";

            // Typing keeps its pause: nothing is filtered at once.
            Type(app, "atelier");
            Check(app.View.VisibleItems.Count == 3 && !app.View.FilterActive, "filtered without the pause");

            // A scope over the shown rows: the pending search is applied first and changed the rows, so the batch stops.
            app.View.SetScope(BatchScope.Selected);
            app.View.StartBatch();
            Check(app.View.LastBatchRequest is null && !app.View.BatchRunning && app.Status.Contains(applied), "batch over unseen rows: " + app.Status);
            Check(app.Shown.SequenceEqual(["atelier-01.png", "atelier-02.png"]) && app.View.SelectedPaths.SetEquals([a, b]), "text, filter and selection agree");
            Check(app.View.ScopeText == "1 ke konverzi", "scope after the search: " + app.View.ScopeText);

            // The plan of the shown rows, the retry of shown errors and the rename of the selection: the same.
            app.View.SetScope(BatchScope.Shown);
            Type(app, "");
            app.View.CheckPlan();
            Check(!app.View.CheckingPlan && app.View.LastPlan is null && app.Status.Contains(applied) && app.View.VisibleItems.Count == 3, "plan: " + app.Status);
            Type(app, "kompozice");
            app.View.StartBatch(retry: true);
            Check(app.View.LastBatchRequest is null && app.Status.Contains(applied) && app.Status.Contains("chyby se neopakují"), "retry: " + app.Status);
            bool renameShown = false;
            IReadOnlyList<string>? renameScope = null;
            app.View.RenameDialogShownForTest = dialog => { renameShown = true; renameScope = dialog.Scope.ToArray(); dialog.DialogResult = DialogResult.Cancel; };
            Type(app, "atelier");
            app.View.OpenRename();
            Check(!renameShown && app.Status.Contains(applied), "rename over unseen rows");
            app.View.OpenRename(); Pump(() => renameShown, 10);
            Check(renameScope!.SequenceEqual([a]), "rename takes the shown selection: " + string.Join(";", renameScope!));

            // The whole list does not depend on the view: the batch starts with every source and the search is applied.
            app.View.SetScope(BatchScope.All);
            Type(app, "kompozice");
            app.Batch();
            Check(app.View.LastBatchRequest!.Inputs.Length == 3 && app.Shown.SequenceEqual(["modra-kompozice.png"]), "whole list with a pending search");

            // The item menu from the keyboard stops too; a pending search that does not change the rows lets an action run.
            Type(app, "");
            SendMessage(app.List.Handle, 0x007B, app.List.Handle, -1);
            Application.DoEvents();
            Check(!app.View.ItemMenu.Visible && app.Status.Contains(applied) && app.View.VisibleItems.Count == 3, "menu over unseen rows");
            app.Select(a, b);
            Type(app, "Fotografie"); // every row matches: the shown rows stay the same
            app.View.CopyPaths();
            Check(app.View.FilterActive && !app.Status.Contains(applied) && Clipboard.GetText().Split("\r\n").Length == 2, "unchanged rows refused: " + app.Status);

            // Removing: refused while the search would hide a selected row; then only the shown selected row goes.
            Type(app, "atelier");
            app.View.RemoveSelected();
            Check(app.View.Items.Count == 3 && app.Status.Contains(applied) && app.Shown.Length == 2, "remove over unseen rows: " + app.Status);
            app.View.RemoveSelected();
            Check(app.View.Items.Count == 2 && app.View.Items.Any(i => i.Path == b) && app.View.SelectedPaths.SetEquals([b]), "remove after the search");

            // Without an action the search is applied after its pause.
            Type(app, "kompozice");
            Check(app.Shown.Length == 1 && app.Shown[0] == "atelier-02.png", "applied too early");
            Pump(() => app.Shown.SequenceEqual(["modra-kompozice.png"]), 5);
        }
        finally { Delete(root); }
    }

    /// <summary>A right click as the list gets it from the mouse (button down and up at the point).</summary>
    private static void RightClick(App app, Point point)
    {
        nint position = (point.Y << 16) | (point.X & 0xFFFF);
        PostMessage(app.List.Handle, 0x0205, 0, position); // WM_RBUTTONUP waits in the queue for the drag detection
        SendMessage(app.List.Handle, 0x0204, 2, position); // WM_RBUTTONDOWN, MK_RBUTTON
        Pump(() => app.View.ItemMenu.Visible, 10);
    }

    private static void MenuTarget()
    {
        string root = NewRoot();
        try
        {
            string a = Fixture(root, "atelier-01.png", Color.Firebrick), b = Fixture(root, "atelier-02.png", Color.Olive),
                c = Fixture(root, "modra-kompozice.png", Color.SteelBlue);
            using var app = new App(root);
            app.Import(a, b, c);
            app.Shell.Activate(); app.List.Focus(); Application.DoEvents();
            var calls = new List<(string Action, string Path)>();
            app.View.ShellActionForTest = (action, path) => { lock (calls) calls.Add((action, path)); };
            var menu = app.View.ItemMenu;
            ToolStripItem Item(string name) => menu.Items.Cast<ToolStripItem>().Single(i => i.Name == name);
            Point Center(int row) { var bounds = app.List.Items[row].Bounds; return new(bounds.Left + 40, bounds.Top + bounds.Height / 2); }
            int Row(string path) => app.View.VisibleItems.Select(i => i.Path).ToList().IndexOf(path);
            void Click(string name) { Item(name).PerformClick(); Pump(() => !menu.Visible, 5); if (app.View.ShellActionCompletion is { } done) Pump(() => done.IsCompleted, 10); Pump(() => app.View.ShellActionCompletion is null, 10); }

            // What the native list does by itself (no menu attached): the focus and selection after a right click on a
            // selected row of a multiple selection that has not the focus, and on blank space. Logged for the record.
            app.List.ContextMenuStrip = null;
            app.Select(a, b);
            nint Lp(Point p) => (p.Y << 16) | (p.X & 0xFFFF);
            PostMessage(app.List.Handle, 0x0205, 0, Lp(Center(Row(b)))); SendMessage(app.List.Handle, 0x0204, 2, Lp(Center(Row(b)))); Application.DoEvents();
            Console.WriteLine($"    native right click on the second selected row: focus row {app.List.FocusedItem?.Index}, selected {app.List.SelectedIndices.Count}");
            var end = app.List.Items[2].Bounds;
            PostMessage(app.List.Handle, 0x0205, 0, Lp(new(end.Left + 40, end.Bottom + 60))); SendMessage(app.List.Handle, 0x0204, 2, Lp(new(end.Left + 40, end.Bottom + 60))); Application.DoEvents();
            Console.WriteLine($"    native right click on blank space: focus row {app.List.FocusedItem?.Index}, selected {app.List.SelectedIndices.Count}");
            app.List.ContextMenuStrip = menu;

            // A right click on another row than the selected one: the menu belongs to the clicked row, which is selected.
            app.Select(a);
            RightClick(app, Center(Row(c)));
            Check(app.View.MenuTargetForTest == c && Item("ItemMenuTarget").Text == "modra-kompozice.png", "target of another row: " + app.View.MenuTargetForTest);
            Check(app.View.SelectedPaths.SetEquals([c]) && Item("OpenOriginal").Enabled, "selection after the right click: " + string.Join(";", app.View.SelectedPaths));
            Click("OpenOriginal");
            Check(calls.SequenceEqual([("open", c)]), "action of another row: " + string.Join(";", calls));
            calls.Clear();

            // Several selected rows, the right click on a selected row that has not the focus: the clicked row is the target,
            // the selection stays and the copy takes all of it.
            app.Select(a, b);
            Check(app.List.FocusedItem?.Index == Row(a), "focus on the first");
            RightClick(app, Center(Row(b)));
            Check(app.View.MenuTargetForTest == b && app.View.SelectedPaths.SetEquals([a, b]), "target in a multiple selection: " + app.View.MenuTargetForTest);
            Check(Item("CopyPath").Text == "Kopírovat cesty (2)", "copy of the selection");
            Click("ShowOriginal");
            Check(calls.SequenceEqual([("select", b)]), "action in a multiple selection: " + string.Join(";", calls));
            calls.Clear();

            // Blank space below the rows: no single item, the actions over one file stay off.
            var last = app.List.Items[app.View.VisibleItems.Count - 1].Bounds;
            RightClick(app, new(last.Left + 40, last.Bottom + 60));
            Check(app.View.MenuTargetForTest is null && !Item("OpenOriginal").Enabled && !Item("ShowOriginal").Enabled && !Item("ItemDetails").Enabled,
                "blank space: " + app.View.MenuTargetForTest + " " + Item("ItemMenuTarget").Text);
            Check((Item("ItemMenuTarget").Text ?? "").StartsWith("Žádná položka"), "blank header: " + Item("ItemMenuTarget").Text);
            menu.Close(); Pump(() => !menu.Visible, 5);

            // The keyboard (Apps key, Shift+F10 send WM_CONTEXTMENU at -1): the focused selected row.
            app.Select(c, a);
            app.List.Items[Row(a)].Focused = true; Application.DoEvents();
            SendMessage(app.List.Handle, 0x007B, app.List.Handle, -1);
            Pump(() => menu.Visible, 10);
            Check(app.View.MenuTargetForTest == a && app.View.SelectedPaths.SetEquals([a, c]), "keyboard target: " + app.View.MenuTargetForTest);
            Click("OpenOriginal");
            Check(calls.SequenceEqual([("open", a)]), "keyboard action: " + string.Join(";", calls));
            calls.Clear();

            // The target is fixed when the menu opens: a later change of the focus does not redirect the action.
            app.Select(a, b);
            RightClick(app, Center(Row(b)));
            app.List.Items[Row(a)].Focused = true; Application.DoEvents();
            Click("OpenOriginal");
            Check(calls.SequenceEqual([("open", b)]), "fixed target: " + string.Join(";", calls));
        }
        finally { Delete(root); }
    }

    private static void Captures(string directory)
    {
        Directory.CreateDirectory(directory);
        string root = NewRoot();
        try
        {
            string a = Fixture(root, "atelier-01.png", Color.Firebrick), b = Fixture(root, "modra-kompozice.jpg", Color.SteelBlue, ImageFormat.Jpeg),
                c = Fixture(root, "atelier-02.png", Color.Olive), d = Fixture(root, "zahrada.png", Color.DarkGreen);
            using var app = new App(root);
            app.Import(a, b, c, d); app.Output(Path.Combine(root, "out"));
            app.Select(a, b);
            app.View.SetSearch("atelier"); app.View.SetScope(BatchScope.Selected);
            foreach (var theme in new[] { HubTheme.Light, HubTheme.Dark })
            {
                app.Shell.SetTheme(theme); Application.DoEvents();
                Save(app.Shell, directory, "filter-scope-" + theme.ToString().ToLowerInvariant());
                app.Select(a);
                var menu = app.View.ItemMenu;
                menu.Show(app.List, new Point(60, 50)); Pump(() => menu.Visible, 10); menu.Refresh(); Application.DoEvents();
                Check(menu.Items.Cast<ToolStripItem>().Single(i => i.Name == "ItemMenuTarget").Text == "atelier-01.png", "menu target in the capture");
                // The drop-down fades in: wait until it is shown, then take it from the screen (it is a topmost window).
                var shown = Stopwatch.StartNew(); while (shown.ElapsedMilliseconds < 600) { Application.DoEvents(); Thread.Sleep(20); }
                using (var image = new Bitmap(menu.Width, menu.Height))
                {
                    using (var g = Graphics.FromImage(image)) g.CopyFromScreen(menu.Bounds.Location, Point.Empty, menu.Size);
                    image.Save(Path.Combine(directory, "item-menu-" + theme.ToString().ToLowerInvariant() + ".png"), ImageFormat.Png);
                }
                menu.Close(); Application.DoEvents();
            }
            app.Shell.ClientSize = new(940, 660); Application.DoEvents();
            app.View.SetStateFilter(ItemFilter.Pending); app.View.SetScope(BatchScope.Shown);
            Save(app.Shell, directory, "filter-compact-dark");
            app.Shell.SetTheme(HubTheme.Light); Application.DoEvents();
            Save(app.Shell, directory, "filter-compact-light");
        }
        finally { Delete(root); }
    }

    private static void Save(Form form, string directory, string name)
    {
        form.Refresh(); Application.DoEvents();
        SaveWindow(form.Handle, form.ClientSize, directory, name);
    }
    private static void SaveWindow(nint handle, Size size, string directory, string name)
    {
        using var image = new Bitmap(size.Width, size.Height);
        using (var graphics = Graphics.FromImage(image))
        {
            nint dc = graphics.GetHdc();
            try { Check(PrintWindow(handle, dc, 3), "Live screenshot failed"); } finally { graphics.ReleaseHdc(dc); }
        }
        image.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
    }
    [DllImport("user32.dll")] private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern bool PostMessage(nint window, int message, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint dc, uint flags);
}
