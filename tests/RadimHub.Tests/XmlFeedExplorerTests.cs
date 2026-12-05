using System.Diagnostics;
using System.Reflection;
using Microsoft.Data.Sqlite;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Modules.ImageConverter;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Shell;
using RadimHub.Shell.UI;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

internal static class XmlFeedExplorerTests
{
    private const string Id = "XmlFeedExplorer";
    private const string Row = "/Element:0:4:feed/Element:0:1:r";
    private static readonly string[] Sections = ["Overview", "Library", "Viewer", "Mapping", "Search", "Analysis", "Tasks"];

    public static void Register(Action<string, Action> run)
    {
        run("F1: empty catalogue, module and section switching, theme, keyboard and settings", Navigation);
        run("F1: an existing catalogue opens without blocking the Shell", ResponsiveStartup);
        run("F1: busy and invalid catalogue errors, retry and future settings preservation", FailureAndRetry);
        run("F1: bundled worker, actual overview data and Shell shutdown during retention", Retention);
        run("F1: layout at 100/125/150/200 percent in both themes", Layout);
    }

    private static void Navigation()
    {
        using var session = new Session(NewRoot());
        var cards = Descendants(session.Shell).OfType<ModuleCard>().ToArray();
        Check(cards.Select(card => card.Module.Id).SequenceEqual(["Rozcestnik", "ImageConverter", Id]), "Home card order");
        Check(cards[2].Module.Version == ComponentVersion.Of(typeof(XmlFeedExplorerModule)), "Assembly version");
        cards[0].PerformClick();
        var search = Field<TextBox>(session.Links.Screen, "_searchBox");
        search.Text = "Zkouška";
        session.Shell.ShowHome();
        cards[1].PerformClick();
        var converter = session.Images.Screen;
        session.Shell.ShowHome();
        cards[2].PerformClick();
        UserControl view = session.Xml.Screen;
        Pump(() => TextVisible(view, "Katalog zatím neobsahuje žádné feedy."), () => Shown(view, session.Tasks));
        Check(session.Tasks.Snapshot.Count(job => job.ModuleId == Id && job.State == WorkState.Completed) == 1, "Initialization task");
        Check(Directory.Exists(Path.Combine(session.ModuleRoot, "library")), "ModuleContext folder");

        foreach (string section in Sections.Skip(1))
        {
            var button = Find<Button>(view, "Navigate" + section);
            Check(button.Focus() && button.AccessibilityObject.Role == AccessibleRole.PushButton, $"Keyboard focus for {section}");
            typeof(Button).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(button, [new KeyEventArgs(Keys.Space)]);
            typeof(Button).GetMethod("OnKeyUp", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(button, [new KeyEventArgs(Keys.Space)]);
            string expected = section switch
            {
                "Library" => "Správa XML feedů, zdrojů a aktualizací.",
                "Viewer" => "Struktura dokumentu, záznamy a XML zdroj.",
                "Tasks" => "Fronta a výsledky aktualizací XML feedů.",
                // The former placeholders are implemented sections since F3–G4 (SPB-08 updated the expectations).
                "Mapping" => "Vazby mezi XML feedy a společnými poli.",
                "Search" => "Hledání záznamů v indexovaných feedech.",
                "Analysis" => "Porovnání feedů podle zvolené produktové identity",
                _ => throw new InvalidOperationException(section)
            };
            Check(TextVisible(view, expected) && button.AccessibleDescription == "Aktivní sekce", $"Selection for {section}: " + Shown(view, session.Tasks));
        }

        var tasksButton = Find<Button>(view, "NavigateTasks");
        var scheduler = Scheduler(session);
        session.Shell.SetTheme(HubTheme.Light);
        Check(view.BackColor == RadimHub.Controls.ControlTokens.Light.Canvas, "Light theme");
        session.Shell.SetTheme(HubTheme.Dark);
        Check(tasksButton.AccessibleDescription == "Aktivní sekce" && view.BackColor == RadimHub.Controls.ControlTokens.Dark.Canvas,
            "Theme switch preserved selected view");
        session.Shell.OpenModule("Rozcestnik");
        Check(search.Text == "Zkouška", "Rozcestník lost its search");
        session.Shell.OpenModule("ImageConverter");
        Check(ReferenceEquals(converter, session.Images.Screen), "Image Converter recreated");
        session.Shell.OpenModule(Id);
        Check(ReferenceEquals(view, session.Xml.Screen) && ReferenceEquals(scheduler, Scheduler(session)), "Module recreated");
        Check(tasksButton.AccessibleDescription == "Aktivní sekce" && session.Tasks.Snapshot.Count(job => job.ModuleId == Id) == 1,
            "Reopening reset state or repeated initialization");
        session.Close();

        using var reopened = new Session(session.Root);
        reopened.Shell.OpenModule(Id);
        Pump(() => Find<Button>(reopened.Xml.Screen, "NavigateTasks").AccessibleDescription == "Aktivní sekce");
    }

    private static void ResponsiveStartup()
    {
        using var session = new Session(NewRoot());
        var catalog = new FeedCatalog(session.ModuleRoot);
        string path = Path.Combine(session.Root, "feed.xml");
        File.WriteAllText(path, "<feed/>");
        catalog.SaveFeed(new(Guid.NewGuid(), "Zkušební feed", [new(Guid.NewGuid(), SourceKind.File, path)], []));
        using var connection = OpenDb(session);
        using var write = connection.BeginTransaction();
        session.Shell.OpenModule(Id);
        Pump(() => session.Tasks.Snapshot.Any(job => job.ModuleId == Id && job.State == WorkState.Running));
        // Since SPB-07D.5.3 the notice names the current step of the open (here the recovery of the interrupted write may be
        // reported) and offers to cancel it: the indicator is any of the opening texts together with the cancel button.
        string[] opening = [ExplorerWorkspace.OpeningText(null), .. Enum.GetValues<CatalogOpenPhase>()
            .Select(phase => ExplorerWorkspace.OpeningText(new CatalogOpenProgress(phase, 0, 1)))];
        Check(Descendants(session.Xml.Screen).Any(control => control.Visible && control is Label &&
                opening.Any(text => control.Text.StartsWith(text, StringComparison.Ordinal))) &&
            Find<Button>(session.Xml.Screen, "CancelCatalogOpen").Visible,
            "Loading indicator missing: " + Shown(session.Xml.Screen, session.Tasks));
        using var heartbeat = new System.Windows.Forms.Timer { Interval = 30 };
        bool ticked = false;
        heartbeat.Tick += (_, _) => ticked = true;
        heartbeat.Start();
        session.Shell.ShowHome();
        session.Shell.OpenModule("ImageConverter");
        session.Shell.OpenModule(Id);
        Pump(() => ticked);
        Check(session.Tasks.Snapshot.Single(job => job.ModuleId == Id).State == WorkState.Running, "Did not exercise an in-flight open");
        write.Rollback();
        Pump(() => TextVisible(session.Xml.Screen, "Zatím nejsou k dispozici výsledky aktualizací."));
        Check(catalog.ReadOverview() is { Registered: 1, Active: 0, Current: 0, Stale: 0 }, "Existing catalogue counts");
    }

    private static void FailureAndRetry()
    {
        using var session = new Session(NewRoot());
        Directory.CreateDirectory(Path.Combine(session.ModuleRoot, "staging"));
        string settings = Path.Combine(session.ModuleRoot, "workspace.json");
        // Version 2 is the current settings schema since the XML Feed Explorer workspace settings (F6), so the future one is 3.
        const string future = """{"schemaVersion":3,"section":"Library"}""";
        File.WriteAllText(settings, future);
        using (var lease = File.Open(Path.Combine(session.ModuleRoot, "staging", "updates.lock"), FileMode.OpenOrCreate,
                   FileAccess.ReadWrite, FileShare.None))
        {
            session.Shell.OpenModule(Id);
            Pump(() => Retry(session).Visible);
            Check(session.Tasks.Snapshot.Single(job => job.ModuleId == Id).State == WorkState.Failed, "Busy catalogue failure not reported");
        }
        Directory.CreateDirectory(Path.Combine(session.ModuleRoot, "library"));
        using (var invalid = OpenDb(session))
        using (var command = invalid.CreateCommand())
        {
            command.CommandText = "CREATE TABLE foreign_application(value);";
            command.ExecuteNonQuery();
        }
        Retry(session).PerformClick();
        Pump(() => TextVisible(session.Xml.Screen, "Katalog je poškozený nebo používá nepodporovaný formát."));
        string database = Path.Combine(session.ModuleRoot, "library", "feed.db");
        File.Move(database, database + ".fixture");
        Check(Retry(session).CanSelect, $"Retry unavailable after second failure, visible={Retry(session).Visible}, enabled={Retry(session).Enabled}");
        Check(Field<Task>(session.Xml.Screen, "_initialization").IsCompleted, "Failed initialization had not returned");
        Retry(session).PerformClick();
        Check(session.Tasks.Snapshot.Count(job => job.ModuleId == Id) == 3, "Second failure could not be retried");
        Pump(() => TextVisible(session.Xml.Screen, "Katalog zatím neobsahuje žádné feedy."), () => Shown(session.Xml.Screen, session.Tasks));
        Check(!Retry(session).Visible, "Retry button shown after success");
        Find<Button>(session.Xml.Screen, "NavigateMapping").PerformClick();
        session.Close();
        Check(File.ReadAllText(settings) == future, "Future settings were overwritten");
    }

    private static void Retention()
    {
        using var session = new Session(NewRoot());
        string source = Path.Combine(session.Root, "source.xml");
        void Write(string value) => File.WriteAllText(source, "<feed><r><v>" + value + "</v></r>" +
            string.Concat(Enumerable.Range(1, 540).Select(i => $"<r><v>shared-{i:D4}</v></r>")) + "</feed>");
        Write("initial");
        var catalog = new FeedCatalog(session.ModuleRoot);
        var feed = new Feed(Guid.NewGuid(), "Zkušební katalog", [new(Guid.NewGuid(), SourceKind.File, source)], []);
        catalog.SaveFeed(feed);
        var policy = new UpdatePolicy(new(IndexMode.Selective, Row, [Row + "/Element:0:1:v"], Trigram: true),
            UpdateTrigger.Open, Automatic: true, Retention: new(1), Retries: 0);
        catalog.SaveUpdatePolicy(feed.Id, policy);

        session.Shell.OpenModule(Id);
        session.Shell.OpenModule("ImageConverter");
        Pump(() => catalog.ActiveGeneration(feed.Id) is not null);
        session.Shell.OpenModule(Id);
        Pump(() => TextVisible(session.Xml.Screen, "Aktualizováno"));
        Check(catalog.ReadOverview() is { Registered: 1, Active: 1, Current: 1, Stale: 0 }, "Completed automatic update counts");
        catalog.SaveFeed(feed with { Description = "new revision" });
        Check(catalog.UpdateStatus(feed.Id).State == UpdateState.Stale &&
            catalog.ReadOverview() is { Active: 1, Current: 0, Stale: 1 }, "Stale state differs from UpdateStatus");

        var scheduler = Scheduler(session);
        using var indexing = new ManualResetEventSlim();
        using var continueIndex = new ManualResetEventSlim();
        using var maintenance = new ManualResetEventSlim();
        using var continueMaintenance = new ManualResetEventSlim();
        scheduler.Progress += progress =>
        {
            if (progress.Stage == "Index")
            {
                indexing.Set();
                continueIndex.Wait(TimeSpan.FromSeconds(30));
            }
            if (progress.Stage == "MaintenanceBatch")
            {
                maintenance.Set();
                continueMaintenance.Wait(TimeSpan.FromSeconds(30));
            }
        };
        try
        {
            Write("updated");
            var running = scheduler.Enqueue(new([feed.Id]), UpdateOperation.IfChanged).Single();
            Pump(() => indexing.IsSet);
            var queued = scheduler.Enqueue(new([feed.Id]), UpdateOperation.Check).Single();
            Pump(() => TextVisible(session.Xml.Screen, "1 / 1"), () =>
                "Queue UI: " + string.Join(", ", Descendants(session.Xml.Screen).OfType<Label>().Where(label => label.Visible).Select(label => label.Text))
                + ". Queue backend: " + string.Join(", ", scheduler.Queue().Select(item => item.State)));
            Check(catalog.ReadOverview().Recent.Count == 1, "In-flight attempts replaced the last available result");
            continueIndex.Set();
            Pump(() => maintenance.IsSet);
            session.Shell.Close();
            Pump(() => queued.Completion.IsCompleted);
            Pump(() => session.Shell.Enabled);
            Check(!running.Completion.IsCompleted && !session.Shell.IsDisposed && !session.Xml.Screen.IsDisposed,
                "Time out did not keep live resources");
            continueMaintenance.Set();
            Pump(() => running.Completion.IsCompleted);
            var result = running.Completion.GetAwaiter().GetResult();
            Check(result is { State: UpdateState.Current, Cleanup: "CanceledOrDeadline" }, "Retention cancellation after activation");
            Check(queued.Completion.GetAwaiter().GetResult().State == UpdateState.Canceled, "Queued update not canceled");
            session.Close();
            using var unlocked = File.Open(Path.Combine(session.ModuleRoot, "staging", "updates.lock"),
                FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        finally { continueIndex.Set(); continueMaintenance.Set(); }
    }

    private static void Layout()
    {
        using var session = new Session(NewRoot());
        session.Shell.OpenModule(Id);
        UserControl view = session.Xml.Screen;
        Pump(() => TextVisible(view, "Katalog zatím neobsahuje žádné feedy."));
        float previous = 1;
        foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
        {
            session.Shell.ClientSize = new((int)(840 * scale), (int)(550 * scale));
            view.Scale(new SizeF(scale / previous, scale / previous));
            previous = scale;
            foreach (HubTheme theme in Enum.GetValues<HubTheme>())
            {
                session.Shell.SetTheme(theme);
                Application.DoEvents();
                foreach (string section in Sections)
                {
                    var button = Find<Button>(view, "Navigate" + section);
                    // The section navigation scrolls since F11 (ModuleSidebarStack): every item must be reachable by scrolling
                    // and then lie wholly inside both the scrolling sidebar and the module view.
                    var scroller = Ancestors(button).OfType<ScrollableControl>().FirstOrDefault(control => control.AutoScroll);
                    scroller?.ScrollControlIntoView(button);
                    Application.DoEvents();
                    Check(scroller is null || scroller.ClientRectangle.Contains(scroller.RectangleToClient(button.RectangleToScreen(button.ClientRectangle))),
                        $"Navigation for {section} not reachable in the sidebar at {scale:P0}");
                    Check(button.Visible && view.ClientRectangle.Contains(view.RectangleToClient(button.RectangleToScreen(button.ClientRectangle))),
                        $"Clipped navigation for {section} at {scale:P0}");
                    Check(TextRenderer.MeasureText(button.Text, button.Font).Width < button.Width - 40 * scale,
                        $"Clipped navigation text for {section} at {scale:P0}");
                }
                Check(Descendants(view).OfType<Label>().Where(label => label.Visible && label.Parent?.ClientSize.Width > 0)
                    .All(label => label.Parent!.ClientSize.Width >= label.Right), $"Overview label clipped at {scale:P0}");
            }
        }
    }

    private static IEnumerable<Control> Ancestors(Control control)
    {
        for (var parent = control.Parent; parent is not null; parent = parent.Parent) yield return parent;
    }

    private static Button Retry(Session session) => Descendants(session.Xml.Screen).OfType<Button>().Single(button => button.Text == "Zkusit znovu");
    private static UpdateScheduler Scheduler(Session session) => Field<UpdateScheduler>(session.Xml.Screen, "_scheduler");
    private static string NewRoot() => Path.GetFullPath(Path.Combine("artifacts", "xml-feed-explorer-f1", "tests", Guid.NewGuid().ToString("N")));
    private static SqliteConnection OpenDb(Session session)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = Path.Combine(session.ModuleRoot, "library", "feed.db"), Pooling = false }.ToString());
        connection.Open();
        return connection;
    }

    private static IEnumerable<Control> Descendants(Control parent) => parent.Controls.Cast<Control>()
        .SelectMany(child => new[] { child }.Concat(Descendants(child)));
    private static T Find<T>(Control parent, string name) where T : Control =>
        (T)Descendants(parent).Single(control => control.Name == name);
    private static T Field<T>(object target, string field) =>
        (T)target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
    private static string Shown(Control view, TaskService tasks) => "visible: " + string.Join(" | ", Descendants(view)
        .Where(control => control.Visible && control is Label or ButtonBase && !string.IsNullOrWhiteSpace(control.Text)).Select(control => control.Text)) +
        "; tasks: " + string.Join(" | ", tasks.Snapshot.Select(job => $"{job.ModuleId}/{job.Name}/{job.State}/{job.Error}"));
    private static bool TextVisible(Control parent, string text) => Descendants(parent).Any(control => control.Visible && control.Text == text);
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Pump(Func<bool> condition, Func<string>? diagnostic = null)
    {
        var time = Stopwatch.StartNew();
        while (!condition())
        {
            if (time.Elapsed >= TimeSpan.FromSeconds(18))
                throw new TimeoutException(diagnostic?.Invoke() ?? "F1 UI timeout");
            Application.DoEvents();
            Thread.Sleep(5);
        }
        Application.DoEvents();
    }

    private sealed class Session : IDisposable
    {
        public string Root { get; }
        public string ModuleRoot { get; }
        public TaskService Tasks { get; } = new();
        public XmlFeedExplorerModule Xml { get; } = new();
        public ImageConverterModule Images { get; } = new();
        public RozcestnikModule Links { get; }
        public MainForm Shell { get; }

        public Session(string root)
        {
            Root = root;
            Directory.CreateDirectory(root);
            var paths = new HubPaths(root);
            ModuleRoot = paths.ModuleDirectory(Id);
            Links = new RozcestnikModule(Path.Combine(root, "links.json"));
            Shell = new MainForm(new ModuleHost([Links, Images, Xml], paths, Tasks), Tasks, new ShellSettingsStore(paths.ShellDirectory));
            Shell.Show();
            Application.DoEvents();
        }

        public void Close()
        {
            Shell.Close();
            Pump(() => Shell.IsDisposed);
        }

        public void Dispose()
        {
            if (!Shell.IsDisposed) Close();
        }
    }
}
