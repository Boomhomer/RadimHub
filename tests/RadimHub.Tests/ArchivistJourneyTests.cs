using System.Diagnostics;
using RadimHub.Archivist;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.Archivist.UI;

/// <summary>AR-05A-05/06: the media folder, the whole journey through the workspace and the work over many records.</summary>
internal static partial class ArchivistTests
{
    private static void MediaFolder()
    {
        using var env = new Env();
        string photos = Path.Combine(env.Root, "Fotografie – žluťoučký kůň"), link = Path.Combine(env.Root, "odkaz"), moved = photos + " (odpojeno)", settings = Path.Combine(env.Module, "workspace.json");
        Directory.CreateDirectory(Path.Combine(photos, "Alba"));
        File.WriteAllText(Path.Combine(photos, "Alba", "první.jpg"), "synthetic");
        using (var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c mklink /J \"{link}\" \"{photos}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!) { process.StandardOutput.ReadToEnd(); process.WaitForExit(); }
        string media = Snapshot(photos);
        using (var session = new Session(env))
        {
            var view = session.View;
            session.Import(env.Copy("typical.json"), "Sbírka");
            string catalogs = Snapshot(Path.Combine(env.Module, "catalogs"));
            using (var menu = view.BuildMenu()) Check(menu.Items.Find("ArchivistMenuMedia", false).Single().Enabled, "the menu");
            string shown = "", path = "";
            void Choose(string? folder, Action<MediaDialog>? inspect = null, string button = "ArchivistMediaBrowse")
            {
                view.PickFolder = _ => folder;
                session.Dialog<MediaDialog>(dialog =>
                {
                    Pump(() => !dialog.Working);
                    Find<FluentButton>(dialog, button).PerformClick();
                    Pump(() => !dialog.Working);
                    (shown, path) = (dialog.StateText, Find<TextBox>(dialog, "ArchivistMediaPath").Text);
                    inspect?.Invoke(dialog);
                });
                view.ChooseMedia();
            }
            Choose(null); Check(shown == "Složka není nastavená." && path == "" && view.Store.MediaFolder("Sbírka") == null, "a cancelled choice " + shown);
            Choose(photos, dialog => { CheckDialog(dialog, 1); Capture(dialog, "ar05a-media"); });
            Check(shown == "Složka je dostupná." && path == photos && view.Store.MediaFolder("Sbírka") == photos, shown);
            foreach (var (folder, why) in new[] { (link, "nejde použít"), (@"\\server.invalid\sdilena", "nejde použít"), (Path.Combine(env.Root, "není"), "neexistuje") })
            {
                Choose(folder, dialog => { CheckDialog(dialog, 1); if (folder == link) Capture(dialog, "ar05a-media-refused"); });
                Check(shown.Contains(why, StringComparison.Ordinal) && shown.Contains("Platí dosavadní", StringComparison.Ordinal) && path == photos && view.Store.MediaFolder("Sbírka") == photos, folder + ": " + shown);
            }
            view.Navigate(true);
            Pump(() => view.Diagnostics.Report.ToString().Contains(photos + " – dostupná", StringComparison.Ordinal));
            // The setting belongs to one catalogue of this computer: the catalogue and its export know nothing of it.
            Check(catalogs == Snapshot(Path.Combine(env.Module, "catalogs")) && File.ReadAllText(settings).Contains("mediaFolders", StringComparison.Ordinal), "the catalogue changed");
            view.PickFolder = _ => env.Root; session.Await(view.ExportCopy());
            Check(Directory.GetDirectories(env.Root, "Sbírka – export*").Single() is { } export && Directory.GetFiles(export, "*", SearchOption.AllDirectories).All(f => !File.ReadAllText(f).Contains("Fotografie – ", StringComparison.Ordinal)), "the export knows the folder");
            session.Import(env.Copy("typical.json"), "Jiná");
            Pump(() => view.Diagnostics.Report.ToString().Contains("Složka médií: Nenastavena", StringComparison.Ordinal));
        }
        // Disconnected for a while: said, kept, and back after the folder returns.
        Directory.Move(photos, moved);
        using (var session = new Session(env))
        {
            var view = session.View;
            session.Await(view.Open("Sbírka"));
            view.Navigate(true);
            Pump(() => view.Diagnostics.Report.ToString().Contains(photos + " – teď není dostupná", StringComparison.Ordinal));
            string shown = "";
            session.Dialog<MediaDialog>(dialog => { Pump(() => !dialog.Working); shown = dialog.StateText; CheckDialog(dialog, 1); });
            view.ChooseMedia();
            Check(shown.Contains("teď není dostupná", StringComparison.Ordinal) && view.Store.MediaFolder("Sbírka") == photos && view.Selection.Results.Count == 6, shown);
            Directory.Move(moved, photos);
            view.Navigate(false); view.Navigate(true);
            Pump(() => view.Diagnostics.Report.ToString().Contains(photos + " – dostupná", StringComparison.Ordinal));

            // A disk that does not answer: the window works on, the dialog closes and what was not confirmed is not stored.
            using var answer = new ManualResetEventSlim();
            view.CheckMedia = folder => { answer.Wait(); return CatalogStore.CheckMediaFolder(folder); };
            view.PickFolder = _ => Path.Combine(photos, "Alba");
            var watch = Stopwatch.StartNew();
            session.Dialog<MediaDialog>(dialog =>
            {
                Check(dialog.StateText.StartsWith("Ověřuji", StringComparison.Ordinal), dialog.StateText);
                Find<FluentButton>(dialog, "ArchivistMediaBrowse").PerformClick();
                Application.DoEvents();
                Check(dialog.Working && !Find<FluentButton>(dialog, "ArchivistMediaBrowse").Enabled && Find<FluentButton>(dialog, "ArchivistMediaClose").Enabled, "the dialog while the disk is silent");
                Find<FluentButton>(dialog, "ArchivistMediaClose").PerformClick();
            });
            view.ChooseMedia();
            view.Navigate(false); view.Pick("P000003"); Check(view.Detail.Report.ToString().StartsWith("Portrét", StringComparison.Ordinal) && watch.ElapsedMilliseconds < 3000, $"the window waited {watch.ElapsedMilliseconds} ms");
            answer.Set();
            for (int i = 0; i < 20; i++) { Thread.Sleep(10); Application.DoEvents(); }
            Check(view.Store.MediaFolder("Sbírka") == photos, "a choice nobody waited for was stored");
            view.CheckMedia = CatalogStore.CheckMediaFolder;

            session.Dialog<MediaDialog>(dialog => { Find<FluentButton>(dialog, "ArchivistMediaForget").PerformClick(); Pump(() => !dialog.Working); shown = dialog.StateText; Check(!Find<FluentButton>(dialog, "ArchivistMediaForget").Enabled, "nothing is left to forget"); });
            view.ChooseMedia();
            Check(shown == "Složka není nastavená." && view.Store.MediaFolder("Sbírka") == null, "forgotten " + shown);
        }
        Check(media == Snapshot(photos), "the media folder changed");
        Directory.Delete(link);
    }

    /// <summary>AR-05A-06: everything in one go over one clean profile; at the end the whole catalogue is compared, not only what was touched.</summary>
    private static void Journey()
    {
        using var env = new Env();
        string evidence, imported;
        System.Text.Json.Nodes.JsonNode before;
        string[] Evidence() => [.. Snapshot(Path.Combine(env.Module, "catalogs", "Sbírka")).Split('\n').Where(l => !l.StartsWith("catalog.json", StringComparison.Ordinal))];
        using (var session = new Session(env))
        {
            var view = session.View;
            Check(view.Catalog == null, "a clean profile");
            imported = env.Copy("typical.json");
            session.Import(imported, "Sbírka");
            before = Stored(env, "Sbírka"); evidence = string.Join('\n', Evidence());
            Check(view.Gallery.Visible && view.Gallery.Count == 6, "gallery");
            // Two filters and a text together, then the found record is edited.
            Find<FluentButton>(view, "ArchivistFilterToggle").PerformClick();
            Filter(session, "Type", "Pohlednice"); Filter(session, "Gps", "S GPS");
            Find<TextBox>(view, "ArchivistSearch").Text = "vzorov"; Answered(session);
            Check(view.Selection.Results.Count >= 1 && view.Selection.Results.All(r => r.Item.DocumentType == "postcard") && Chips(view).Split('|').Length == 3, "filters " + Chips(view));
            view.Pick("P000001");
            Check(view.Detail.Report.ToString().Contains("P000001", StringComparison.Ordinal), "detail");
            Command(session, Keys.Control | Keys.E);
            Input<TextBox>(session, "notes").Text = "Upraveno v průchodu";
            Command(session, Keys.Control | Keys.S); session.Settle();
            Check(!view.Editing && view.StateText.Contains("uloženo", StringComparison.Ordinal), "edited " + view.NoticeText);
            Find<FluentButton>(view, "ArchivistResetFilters").PerformClick(); Answered(session);
            // New, then a draft that is thrown away.
            Command(session, Keys.Control | Keys.N); Input<TextBox>(session, "title").Text = "Nová pohlednice"; Input<TextBox>(session, "city").Text = "Třebíč";
            Find<FluentButton>(view, "ArchivistSave").PerformClick(); session.Settle();
            Check(view.Selection.Results.Count == 7, "new " + view.NoticeText);
            Command(session, Keys.Control | Keys.N); Input<TextBox>(session, "title").Text = "Rozmyšlená";
            Answer(session, "Discard"); Command(session, Keys.Escape); Check(!view.Editing && view.Selection.Results.Count == 7, "discarded");
            // Deletion refused and confirmed.
            view.Pick("P000004");
            session.Dialog<DeleteDialog>(d => Find<FluentButton>(d, "ArchivistDeleteCancel").PerformClick()); session.Await(view.DeleteShown()); Check(view.Selection.Results.Count == 7, "refused deletion");
            session.Dialog<DeleteDialog>(d => Find<FluentButton>(d, "ArchivistDeleteOk").PerformClick()); session.Await(view.DeleteShown()); Check(view.Selection.Results.Count == 6, "deletion");
        }
        using (var session = new Session(env))
        {
            var view = session.View;
            Check(view.Catalog is { Name: "Sbírka", Origin: CatalogOrigin.Edited } && view.Selection.Results.Select(r => r.Id).SequenceEqual(["P000001", "P000002", "P000003", "P000005", "P000007", "P000008"]), "after the restart " + string.Join(' ', view.Selection.Results.Select(r => r.Id)));
            view.Pick("P000001"); Check(view.Detail.Report.ToString().Contains("Upraveno v průchodu", StringComparison.Ordinal), "the edited one");
            view.Pick("P000008"); Check(view.Detail.Report.ToString().StartsWith("Nová pohlednice", StringComparison.Ordinal), "the new one");
        }
        // The whole catalogue: take back the three known changes and nothing else may differ.
        var after = Stored(env, "Sbírka");
        var old = before["catalog"]!["postcards"]!.AsArray(); var now = after["catalog"]!["postcards"]!.AsArray();
        Check(now.Count == 6 && (string?)now[5]!["id"] == "P000008", "records");
        now.RemoveAt(5);
        now.Insert(old.ToList().FindIndex(r => (string?)r!["id"] == "P000004"), old.First(r => (string?)r!["id"] == "P000004")!.DeepClone());
        string left = string.Join('\n', Differences(before, after).Split(' ').Where(d => !d.Contains("/removed", StringComparison.Ordinal)));
        Check(left == "Changed:/catalog/postcards/0/notes\nChanged:/catalog/postcards/0/updatedAt", "other differences:\n" + left);
        Check(evidence == string.Join('\n', Evidence()) && File.ReadAllBytes(imported).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(_fixtures, "typical.json"))), "the evidence or the source changed");
        // And the data layer alone finds it whole.
        Check(new CatalogStore(env.Module).Open("Sbírka").Catalog.Items.Count() == 6, "validation");
    }

    // ---- Many records ---------------------------------------------------------------------------------------------------

    /// <summary>The longest time without a tick is how long the window did not answer.</summary>
    private sealed class Heart : IDisposable
    {
        private readonly System.Windows.Forms.Timer _timer = new() { Interval = 10 };
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private long _last, _gap;
        public Heart() { _timer.Tick += (_, _) => Beat(); _timer.Start(); }
        private void Beat() { long now = _clock.ElapsedMilliseconds; _gap = Math.Max(_gap, now - _last); _last = now; }

        public (double Spent, long Blocked) Measure(Action action)
        {
            Application.DoEvents(); _gap = 0; _last = _clock.ElapsedMilliseconds;
            long start = Stopwatch.GetTimestamp(); action(); double spent = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            Application.DoEvents(); Beat();
            return (spent, _gap);
        }

        /// <summary>Repeats an action and prints its median, its worst time and the longest silence of the window.</summary>
        public void Repeat(string name, int times, Action<int> action, long limit)
        {
            var all = Enumerable.Range(0, times).Select(i => Measure(() => action(i))).ToArray();
            var spent = all.Select(a => a.Spent).Order().ToArray();
            Console.WriteLine($"  {name}: median {spent[times / 2]:0} ms, worst {spent[^1]:0} ms, window silent {all.Max(a => a.Blocked)} ms");
            Check(all.Max(a => a.Blocked) < limit, $"{name}: the window did not answer for {all.Max(a => a.Blocked)} ms");
        }
        public void Dispose() => _timer.Dispose();
    }

    private static long Private()
    {
        for (int i = 0; i < 3; i++) { GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true); GC.WaitForPendingFinalizers(); }
        using var process = Process.GetCurrentProcess();
        return process.PrivateMemorySize64 >> 20;
    }
    private static long Peak() { using var process = Process.GetCurrentProcess(); return process.PeakWorkingSet64 >> 20; }

    /// <summary>Imports here and lets a fresh process do the everyday work, so that its memory does not contain the peak of the import.</summary>
    private static void Volume(string file)
    {
        using var env = new Env();
        using (var heart = new Heart())
        using (var session = new Session(env))
        {
            Console.WriteLine($"  {Path.GetFileName(file)} {new FileInfo(file).Length >> 20} MiB; empty workspace {Private()} MiB");
            var (spent, blocked) = heart.Measure(() => session.Import(file, "Objem"));
            Console.WriteLine($"  import with analysis {spent:0} ms, window silent {blocked} ms, {session.View.Selection.Results.Count} records; peak {Peak()} MiB, after it {Private()} MiB");
        }
        var start = new ProcessStartInfo(Environment.ProcessPath!, ["--archivist", "--only=none", "--opened=" + env.Root]) { UseShellExecute = false, RedirectStandardOutput = true, StandardOutputEncoding = System.Text.Encoding.UTF8 };
        using var process = Process.Start(start)!;
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Console.WriteLine(output);
        Check(process.ExitCode == 0 && output.Contains("PASS", StringComparison.Ordinal), "the work over the opened catalogue");
    }

    private static void VolumeWork(string root)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        using var env = new Env(root);
        using var heart = new Heart();
        using var session = new Session(env, open: false);
        var (spent, blocked) = heart.Measure(() => { session.Shell.OpenModule("Archivist"); session.Settle(); session.View.Update(); });
        var view = session.View;
        int count = view.Selection.Results.Count;
        Console.WriteLine($"  open {spent:0} ms, window silent {blocked} ms, {count} records; peak {Peak()} MiB");
        Check(count >= 3000 && blocked < 1000, $"the window did not answer for {blocked} ms");
        Console.WriteLine($"  memory after the opening {Private()} MiB");
        var random = new Random(5);
        heart.Repeat("select a record", 100, _ => { Choose(view, random.Next(count)); view.Update(); }, 500);
        heart.Repeat("turn a page", 40, i => { view.Gallery.GoToPage(i % view.Gallery.Pages); view.Gallery.Update(); }, 500);
        heart.Repeat("scroll", 200, i => { view.Gallery.AutoScrollPosition = new(0, i % 20 * 700); view.Gallery.Update(); }, 500);
        var plain = view.Query;
        CatalogQuery[] questions = [plain with { Search = "a" }, plain with { Type = "letter" }, plain with { Search = "pohled 12", Type = "postcard" }, plain with { Sort = CatalogSort.NewestFirst }, plain];
        void Questions(int i) { view.Ask(questions[i % questions.Length]); Answered(session); view.Update(); }
        heart.Repeat("search, filter, sort", 50, Questions, 500);
        Questions(4); Check(view.Selection.Results.Count == count, "all again");
        heart.Repeat("select all and clear", 10, _ => { Key(view.Gallery, Keys.Control | Keys.A); Check(view.Selection.Count == count, "all"); Find<FluentButton>(view, "ArchivistClearSelection").PerformClick(); view.Update(); }, 500);
        void Open(int i) { view.Pick($"P{1 + i * 37 % 2000:D6}"); if (!view.Editing) view.StartEdit(); view.Update(); }
        heart.Repeat("open the editor for the first time", 1, i => { Open(i); session.Await(view.LeaveDraft()); }, 1000); // makes its controls
        heart.Repeat("open the editor", 20, i => { Open(i); session.Await(view.LeaveDraft()); }, 500);
        void Save(int i)
        {
            Input<TextBox>(session, "notes").Text = "Poznámka " + i;
            var save = view.SaveDraft(); session.Await(save);
            Check(save.Result, "save " + view.NoticeText);
        }
        for (int i = 0; i < 3; i++) { Open(i); Save(i); }
        long warm = Private();
        Console.WriteLine($"  memory after the warm-up {warm} MiB");
        heart.Repeat("open the editor and save", 20, i => { Open(i); Save(100 + i); }, 700);
        session.Dialog<DeleteDialog>(d => Find<FluentButton>(d, "ArchivistDeleteOk").PerformClick());
        heart.Repeat("delete", 3, _ => session.Await(view.DeleteShown()), 700);
        // The pages of AR-05B and changes of the whole result.
        view.Ask(plain); Answered(session);
        foreach (var (place, name) in new[] { (ArchivistWorkspace.Place.Collections, "collections"), (ArchivistWorkspace.Place.Tags, "tags"), (ArchivistWorkspace.Place.Places, "places") })
        {
            var (first, silent) = heart.Measure(() => { view.Navigate(place); view.Update(); });
            Console.WriteLine($"  open the page of {name} for the first time {first:0} ms");
            Check(silent < 1000, $"{name}: the window did not answer for {silent} ms");
            heart.Repeat("open the page of " + name, 5, _ => { view.Navigate(false); view.Navigate(place); view.Update(); }, 500);
        }
        view.Navigate(false); view.Gallery.Focus(); Key(view.Gallery, Keys.Control | Keys.A);
        int chosen = view.Selection.Count;
        Check(chosen == view.Selection.Results.Count && chosen >= 2900, "everything is selected");
        Check(Private() - warm < 80, "memory grows with the everyday work");
        var planning = new List<double>();
        void Change(int i)
        {
            var asked = Answers(session, On<BulkDialog>(d => { Bulk(d, "country", "Země " + i); Bulk(d, "+", "dávka " + i); long start = System.Diagnostics.Stopwatch.GetTimestamp(); Preview(d); planning.Add(System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds); Press(d, "ArchivistBulkNext"); }));
            session.Await(view.EditSelected()); asked();
            Check(view.Selection.Count == chosen && view.Catalog!.Catalog.Items.All(item => item.Text("country") == "Země " + i), "the bulk change " + view.NoticeText);
        }
        // A change of every record unfolds the whole catalogue in the memory once. It must not happen again with the next one.
        Change(9);
        long whole = Private();
        Console.WriteLine($"  memory after the first change of all records {whole} MiB");
        planning.Clear();
        heart.Repeat($"bulk change of {chosen} records with its preview", 5, Change, 1000);
        Console.WriteLine($"  of it the preview: median {planning.Order().ElementAt(2):0} ms");
        heart.Repeat($"add {chosen} records to a new collection", 3, i => { var asked = Answers(session, Pick(null), Named("Vše " + i)); session.Await(view.CollectSelected()); asked(); Check(Named(view, "Vše " + i).Members.Count == chosen, "members"); }, 1000);
        heart.Repeat("rename a tag of all records", 3, i => { view.Navigate(ArchivistWorkspace.Place.Tags); Row(view.TagPage, i == 0 ? "dávka 4" : "přejmenováno " + (i - 1)); var asked = Answers(session, On<RenameTagDialog>(d => { Find<TextBox>(d, "ArchivistRenameTagName").Text = "přejmenováno " + i; Press(d, "ArchivistRenameTagOk"); })); Press(view, "ArchivistTagRename"); session.Settle(); asked(); }, 1000);
        view.Navigate(false); Find<FluentButton>(view, "ArchivistClearSelection").PerformClick();
        for (int i = 0; i < 100; i++) Questions(i);
        long late = Private();
        Console.WriteLine($"  memory after the repeated work {late} MiB, peak of the whole work {Peak()} MiB");
        Check(view.Selection.Results.Count == count - 3 || view.Query != plain, "records");
        Check(late - whole < 80, $"memory grows {whole} → {late} MiB");
        (spent, blocked) = heart.Measure(() => session.Await(view.Reload()));
        Console.WriteLine($"  reload {spent:0} ms, window silent {blocked} ms");
        view.PickFolder = _ => env.Root;
        (spent, blocked) = heart.Measure(() => session.Await(view.ExportCopy()));
        Console.WriteLine($"  export {spent:0} ms, window silent {blocked} ms");
        Check(view.NoticeText!.StartsWith("Katalog je zkopírovaný", StringComparison.Ordinal), view.NoticeText!);
    }
}
