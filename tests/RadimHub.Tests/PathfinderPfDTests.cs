using System.Diagnostics;
using System.Reflection;
using Rozcestnik;

internal static partial class RadimNexusTests
{
    /// <summary>
    /// PF-D: opening a network target checks its existence off the UI thread (simulated slow target): no frozen UI,
    /// no duplicate launch, history only after a launch, stale results dropped, bounded waiting, no wait on shutdown.
    /// </summary>
    internal static void PathfinderPfDOpen()
    {
        using var context = new UiContext();
        using var temp = new TestDirectory();
        string path = Path.Combine(temp.Root, "links.json");
        var store = new LinkStore(path);
        AppData data = store.LoadOrCreate().Data!;
        data.Groups = [LinkGroup.Create("Síť", GroupIconType.Work)];
        string group = data.Groups[0].Id;
        string local = Path.Combine(temp.Root, "místní.txt");
        File.WriteAllText(local, "PF-D");
        data.Links = Enumerable.Range(0, 6).Select(i => LinkItem.Create($"Síť {i}", $@"\\pomaly\sdileni\soubor{i}.docx", group))
            .Append(LinkItem.Create("Místní", local, group)).ToList();
        Check(store.TrySave(data, out _), "PF-D seed");

        var gate = new ManualResetEventSlim(false);
        int checks = 0;
        bool exists = true;
        using var host = new Form { Size = new(1000, 700), StartPosition = FormStartPosition.Manual, Location = new(40, 40) };
        var view = new Form1(store, null, new FolderMetadataProvider((_, _) => new FolderMetadata(1, 1, 1, true, false), TimeProvider.System, _ => false),
            systemIntegration: false, availabilityProvider: new PathAvailabilityProvider(_ => PathAvailability.Available, TimeProvider.System, TimeSpan.FromSeconds(1)))
        { Dock = DockStyle.Fill };
        try
        {
            host.Controls.Add(view);
            host.Show(); UiEvents();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            T Field<T>(string name) => (T)typeof(Form1).GetField(name, flags)!.GetValue(view)!;
            Field<Control>("_groupsPanel").Controls.OfType<Button>().Single(b => (string)b.Tag! == group).PerformClick();
            UiEvents();
            var items = Field<AppData>("_appData").Links;
            int launches = 0;
            view.Launch = _ => launches++;
            view.CanAttemptOpen = target =>
            {
                Interlocked.Increment(ref checks);
                if (target.StartsWith(@"\\", StringComparison.Ordinal)) gate.Wait();
                return File.Exists(target) || target.StartsWith(@"\\", StringComparison.Ordinal) && exists;
            };
            AppData Reload() => new LinkStore(path).LoadOrCreate().Data!;

            // Local target: unchanged synchronous path.
            view.HandleItemClick(items[6], Keys.None);
            Check(launches == 1 && Reload().Recent.First().Id == items[6].Id, "Local target opens at once");

            // Network target: the click returns at once, the launch follows the check, history only after it.
            var watch = Stopwatch.StartNew();
            view.HandleItemClick(items[0], Keys.None);
            view.HandleItemClick(items[0], Keys.None);
            Check(watch.ElapsedMilliseconds < 200 && launches == 1 && view.PendingOpenCount == 1, "Click does not block, duplicate ignored");
            Pump(() => checks == 2);
            Thread.Sleep(50);
            Check(checks == 2, "Only one check for repeated clicks");
            var search = Field<TextBox>("_searchBox");
            watch.Restart();
            search.Text = "Síť"; UiEvents(); search.Clear(); UiEvents();
            Check(watch.ElapsedMilliseconds < 500, "UI responsive while the check waits");
            Check(Reload().Recent.First().Id == items[6].Id, "No history before launch");
            gate.Set();
            Pump(() => launches == 2);
            Check(view.PendingOpenCount == 0 && Reload().Recent.First().Id == items[0].Id, "Launch and history after the check");

            // A changed target, a closed module tab and a refused target never launch.
            gate.Reset();
            view.HandleItemClick(items[1], Keys.None);
            items[1] = items[1].CreateEditedCopy("Síť 1", @"\\pomaly\sdileni\jiny.docx", group, ItemIconType.File, items[1].ColorId);
            view.HandleItemClick(items[2], Keys.None);
            view.ResetWorkingContext();
            gate.Set();
            Pump(() => view.PendingOpenCount == 0);
            UiEvents();
            Check(launches == 2 && Reload().Recent.First().Id == items[0].Id, "Stale results dropped");
            Field<Control>("_groupsPanel").Controls.OfType<Button>().Single(b => (string)b.Tag! == group).PerformClick();
            UiEvents();
            using (var dismiss = new System.Windows.Forms.Timer { Interval = 30 })
            {
                bool dialog = false;
                dismiss.Tick += (_, _) =>
                {
                    nint active = GetActiveWindow();
                    if (active != 0 && active != host.Handle) { dialog = true; SendMessage(active, 0x0010, 0, 0); }
                };
                dismiss.Start();
                exists = false;
                gate.Reset();
                view.HandleItemClick(items[3], Keys.None);
                gate.Set();
                Pump(() => dialog && view.PendingOpenCount == 0);
                Check(launches == 2 && Reload().Recent.All(item => item.Id != items[3].Id), "Missing target shows the dialog, no launch");
                exists = true;
            }

            // Bounded waiting: at most four checks at once, further clicks are ignored.
            gate.Reset();
            int before = checks;
            foreach (int i in new[] { 0, 2, 3, 4, 5 }) view.HandleItemClick(items[i], Keys.None);
            Check(view.PendingOpenCount == 4 && checks - before <= 4, "Pending checks are bounded");

            // Shutdown does not wait for the checks and nothing launches afterwards.
            watch.Restart();
            Check(view.StopMetadataAsync().Wait(2000) && watch.ElapsedMilliseconds < 1000, "Shutdown does not wait");
            gate.Set();
            Pump(() => view.PendingOpenCount == 0);
            UiEvents();
            Check(launches == 2, "No launch after shutdown");
        }
        finally
        {
            gate.Set();
            view.Dispose();
        }
    }
}
