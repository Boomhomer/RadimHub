using System.Collections;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Rozcestnik;

internal static class UpstreamUiRegressionTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private static readonly FolderMetadata Result = new(3, 5, 123, true, false);

    public static void Register(Action<string, Action> run)
    {
        Application.EnableVisualStyles();
        run("UI: stale generation is disposed and current generation receives shared metadata", Generation);
        run("UI: completing blocked scan after form disposal is safe", AfterDispose);
        run("UI: scan failure displays unavailable metadata", ScanFailure);
        run("UI: Tiles/List/Condensed, columns, groups, search, sorting and scrolling", Views);
        run("UI: failed group edit restores groups, assignments and original preferences", GroupRollback);
        run("UI: successful group edit removes orphan preferences in memory and on disk", GroupSave);
    }

    private static T Field<T>(object target, string name) =>
        (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
    private static object? Call(object target, string name, params object[] arguments) =>
        target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, arguments);
    private static void Check(bool condition, string message = "UI assertion failed")
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void PumpUntil(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            Check(watch.Elapsed < Timeout, "UI condition timed out");
            Application.DoEvents();
            Thread.Sleep(1);
        }
        Application.DoEvents();
    }

    private static ItemCard MetadataCard(Form1 form)
    {
        object binding = Field<IEnumerable>(form, "_folderMetadataBindings").Cast<object>().First();
        return (ItemCard)binding.GetType().GetProperty("Card")!.GetValue(binding)!;
    }

    private static void Generation()
    {
        using var release = new ManualResetEventSlim();
        using var started = new ManualResetEventSlim();
        int calls = 0;
        var provider = new FolderMetadataProvider((_, token) =>
        {
            Interlocked.Increment(ref calls);
            started.Set();
            release.Wait(token);
            return Result;
        }, TimeProvider.System, _ => false);
        using var session = new Session(provider);
        try
        {
            PumpUntil(() => started.IsSet);
            ItemCard oldCard = MetadataCard(session.Form);
            Field<Button>(session.Form, "_listViewButton").PerformClick();
            Check(oldCard.IsDisposed, "Old generation controls remain live");
            int staleChanges = 0;
            oldCard.MetadataChanged += (_, _) => staleChanges++;
            ItemCard current = MetadataCard(session.Form);
            release.Set();
            PumpUntil(() => current.MetadataText == FolderMetadataFormatter.Format(Result));
            Check(calls == 1, "View change duplicated the running scan");
            Check(staleChanges == 0, "Old generation was updated");
            Field<Button>(session.Form, "_condensedViewButton").PerformClick();
            ItemCard condensed = MetadataCard(session.Form);
            Check(condensed.CardLayout == ItemCardLayout.Condensed && !condensed.ShowsMetadata);
            PumpUntil(() => condensed.GetToolTip(ItemCardPart.Name)!.Contains(FolderMetadataFormatter.Format(Result)));
            Check(condensed.AccessibilityObject.Name == session.Data.Links[0].Name, "Tooltip-only metadata replaced the item name");
            Check(calls == 1);
        }
        finally { release.Set(); }
    }

    private static void AfterDispose()
    {
        using var release = new ManualResetEventSlim();
        using var started = new ManualResetEventSlim();
        var provider = new FolderMetadataProvider((_, _) =>
        {
            started.Set();
            release.Wait(); // Represents an OS call that cannot observe cancellation.
            return Result;
        }, TimeProvider.System, _ => false);
        using var session = new Session(provider);
        try
        {
            PumpUntil(() => started.IsSet);
            session.Form.Dispose();
            Check(!provider.DisposalCompletion.IsCompleted);
        }
        finally { release.Set(); }
        PumpUntil(() => provider.DisposalCompletion.IsCompleted);
        object queue = Field<object>(session.Form, "_pendingFolderMetadataUpdates");
        Check((int)queue.GetType().GetProperty("Count")!.GetValue(queue)! == 0);
        Check(session.Form.IsDisposed);
        session.Form.Dispose();
    }

    private static void ScanFailure()
    {
        using var session = new Session(new FolderMetadataProvider((_, _) =>
            throw new IOException("Simulated metadata failure"), TimeProvider.System, _ => false));
        ItemCard card = MetadataCard(session.Form);
        PumpUntil(() => card.MetadataText == FolderMetadataFormatter.UnavailableText);
        Check(!session.Form.IsDisposed);
    }

    private static void SelectGroup(Form1 form, string id)
    {
        Field<FlowLayoutPanel>(form, "_groupsPanel").Controls.OfType<Button>()
            .Single(button => (string)button.Tag! == id).PerformClick();
    }

    private static void Views()
    {
        using var session = new Session(new FolderMetadataProvider((_, _) => Result, TimeProvider.System, _ => false), 60);
        Form1 form = session.Form;
        var panel = Field<FlowLayoutPanel>(form, "_tilesPanel");
        foreach (string button in new[] { "_gridViewButton", "_listViewButton", "_condensedViewButton", "_gridViewButton" })
        {
            Field<Button>(form, button).PerformClick();
            PumpUntil(() => Field<IList>(form, "_displayedItems").Count == 60);
            Check(Field<IList>(form, "_displayedItemControls").Cast<Control>()
                .All(control => control.Width > 0 && control.Width <= panel.ClientSize.Width));
        }
        session.Data.Settings.GetGroupView("a").ViewMode = ItemViewMode.Condensed;
        session.Data.Settings.GetGroupView("a").CondensedColumnCount = 2;
        session.Data.Settings.GetGroupView("b").ViewMode = ItemViewMode.List;
        SelectGroup(form, "a");
        Check(Field<IList>(form, "_displayedItems").Count == 30);
        int twoColumns = Field<IList>(form, "_displayedItemControls").Cast<Control>().First().Width;
        session.Data.Settings.GetGroupView("a").CondensedColumnCount = 1;
        Call(form, "DisplayItems", true);
        int oneColumn = Field<IList>(form, "_displayedItemControls").Cast<Control>().First().Width;
        Check(oneColumn > twoColumns, "Column preferences did not update row width");
        SelectGroup(form, "b");
        Check(Field<ItemViewMode?>(form, "_cachedViewMode") == ItemViewMode.List);
        SelectGroup(form, "a");
        Check(Field<ItemViewMode?>(form, "_cachedViewMode") == ItemViewMode.Condensed);
        SelectGroup(form, LinkGroups.AllId);
        var search = Field<TextBox>(form, "_searchBox");
        search.Text = "folder-";
        Check(Field<IList>(form, "_displayedItems").Count == 0,
            "Text present only in target paths matched the name filter");
        search.Text = "Položka 03";
        Check(Field<IList>(form, "_displayedItems").Count == 1);
        search.Text = "";
        Check(Field<IList>(form, "_displayedItems").Count == 60);
        Check(Field<IList>(form, "_displayedItemControls").Count < 60,
            "Clearing the filter rendered all cards synchronously");
        Call(form, "SetSortMode", LinkSortMode.NameDescending);
        var displayed = Field<IList>(form, "_displayedItems").Cast<LinkItem>().ToArray();
        Check(displayed[0].Name == "Položka 59" && displayed[^1].Name == "Položka 00");
        Call(form, "MoveItemSelection", 1);
        Check(Field<bool>(form, "_isKeyboardSelectionVisible"));
        PumpUntil(() => Field<IList>(form, "_displayedItemControls").Count == displayed.Length);
        Check(Field<IList>(form, "_displayedItemControls").Cast<Control>()
            .Select(card => card.Tag).SequenceEqual(displayed), "Deferred cards used a stale sort order");
        // Wait for all metadata batches, then check that scrolling keeps the same controls.
        PumpUntil(() => Field<IEnumerable>(form, "_folderMetadataBindings").Cast<object>().All(binding =>
        {
            var card = (ItemCard)binding.GetType().GetProperty("Card")!.GetValue(binding)!;
            return card.MetadataText != FolderMetadataFormatter.LoadingText;
        }));
        Control[] controls = Field<IList>(form, "_displayedItemControls").Cast<Control>().ToArray();
        panel.AutoScrollPosition = new Point(0, 200);
        Application.DoEvents();
        Check(panel.AutoScrollPosition.Y < 0, "Scrolling did not move the viewport");
        Check(controls.SequenceEqual(Field<IList>(form, "_displayedItemControls").Cast<Control>()));
        Check(controls.All(control => !control.IsDisposed));
    }

    private static void GroupRollback() => GroupEdit(fail: true);
    private static void GroupSave() => GroupEdit(fail: false);

    private static void GroupEdit(bool fail)
    {
        var files = new Failure { Fail = false };
        using var session = new Session(new FolderMetadataProvider((_, _) => Result, TimeProvider.System, _ => false),
            2, files);
        Form1 form = session.Form;
        SelectGroup(form, "a");
        session.Data.Settings.GetGroupView("a").ViewMode = ItemViewMode.Condensed;
        session.Data.Settings.GetGroupView("a").CondensedColumnCount = 4;
        Check(session.Store.TrySave(session.Data, out _));
        byte[] original = File.ReadAllBytes(session.Path);
        Dictionary<string, ViewPreferences> preferences = session.Data.Settings.GroupViews;
        string[] assignments = session.Data.Links.Select(item => item.GroupId).ToArray();
        files.Fail = fail;
        int stage = 0;
        Exception? automationError = null;
        var watch = Stopwatch.StartNew();
        using var timer = new System.Windows.Forms.Timer { Interval = 20 };
        timer.Tick += (_, _) =>
        {
            try
            {
                Check(watch.Elapsed < Timeout, "Group dialog automation timed out");
                GroupManagerDialog? dialog = Application.OpenForms.OfType<GroupManagerDialog>().FirstOrDefault();
                if (stage == 0 && dialog is not null)
                {
                    List<LinkGroup> groups = Field<List<LinkGroup>>(dialog, "_groups");
                    groups.RemoveAll(group => group.Id == "a");
                    groups.Add(LinkGroup.Create("Nová skupina", GroupIconType.Folder, "new"));
                    Field<Dictionary<string, string>>(dialog, "_reassignments")["a"] = "b";
                    stage = 1;
                    Call(dialog, "Confirm");
                }
                else if (stage == 1 && fail && ClickSaveError())
                {
                    stage = 2;
                    timer.Stop();
                }
            }
            catch (Exception exception)
            {
                automationError = exception;
                timer.Stop();
                foreach (Form dialog in Application.OpenForms.Cast<Form>().Where(open => open != form.FindForm()).ToArray())
                {
                    dialog.DialogResult = DialogResult.Cancel;
                    dialog.Close();
                }
                ClickSaveError();
            }
        };
        timer.Start();
        Call(form, "OpenGroupManager");
        timer.Stop();
        if (automationError is not null) throw automationError;
        Check(stage == (fail ? 2 : 1), "Expected group/save dialogs were not exercised");
        if (fail)
        {
            Check(original.AsSpan().SequenceEqual(File.ReadAllBytes(session.Path)));
            Check(session.Data.Groups.Select(group => group.Id).SequenceEqual(new[] { "a", "b" }));
            Check(session.Data.Links.Select(item => item.GroupId).SequenceEqual(assignments));
            Check(ReferenceEquals(preferences, session.Data.Settings.GroupViews));
            Check(preferences["a"].ViewMode == ItemViewMode.Condensed && preferences["a"].CondensedColumnCount == 4);
            Check(Field<string>(form, "_selectedGroupId") == "a");
        }
        else
        {
            Check(!session.Data.Settings.GroupViews.ContainsKey("a") &&
                session.Data.Settings.GroupViews.ContainsKey("new") &&
                session.Data.Settings.GroupViews.ContainsKey(LinkGroups.AllId));
            Check(session.Data.Links.All(item => item.GroupId == "b"));
            AppData saved = new LinkStore(session.Path).LoadOrCreate().Data!;
            Check(saved.Settings.GroupViews.Keys.ToHashSet().SetEquals(session.Data.Settings.GroupViews.Keys));
        }
    }

    private static bool ClickSaveError()
    {
        bool clicked = false;
        EnumThreadWindows(GetCurrentThreadId(), (window, _) =>
        {
            var title = new StringBuilder(128);
            GetWindowText(window, title, title.Capacity);
            if (title.ToString() == "Chyba ukládání")
            {
                nint button = GetDlgItem(window, 1);
                if (button == 0) button = GetDlgItem(window, 2);
                if (button != 0)
                    clicked = PostMessage(window, 0x0111, GetDlgCtrlID(button), button);
            }
            return true;
        }, 0);
        return clicked;
    }

    private sealed class Session : IDisposable
    {
        private readonly string _directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
            "Rozcestnik-ui-regression-" + Guid.NewGuid().ToString("N"));
        public string Path => System.IO.Path.Combine(_directory, "links.json");
        private readonly Form _window;
        public Form1 Form { get; }
        public AppData Data { get; }
        public LinkStore Store { get; }
        public Session(FolderMetadataProvider provider, int count = 1, LinkStoreFileOperations? files = null)
        {
            Directory.CreateDirectory(_directory);
            Store = new LinkStore(Path, files);
            StoreLoadResult result = Store.LoadOrCreate();
            Data = result.Data!;
            Data.Groups = [LinkGroup.Create("Práce", GroupIconType.Work, "a"),
                LinkGroup.Create("Osobní", GroupIconType.Personal, "b")];
            Data.Links = Enumerable.Range(0, count).Select(index =>
                LinkItem.Create($"Položka {index:00}", System.IO.Path.Combine(_directory, "folder-" + index),
                    index % 2 == 0 ? "a" : "b", ItemIconType.Folder, "blue")).ToList();
            Data.Links.ForEach(item => item.Favorite = true);
            Data.Normalize();
            Check(Store.TrySave(Data, out _));
            Form = new Form1(Store, result, provider, systemIntegration: false) { Dock = DockStyle.Fill };
            _window = new Form { ClientSize = new Size(1220, 780), ShowInTaskbar = false };
            _window.Controls.Add(Form);
            _window.Show();
            Application.DoEvents();
        }
        public void Dispose()
        {
            _window.Dispose();
            Directory.Delete(_directory, recursive: true);
        }
    }

    private sealed class Failure : LinkStoreFileOperations
    {
        public bool Fail;
        public override void Publish(string temporaryPath, string path, bool overwrite)
        {
            if (Fail) throw new IOException("Simulated UI group save failure");
            base.Publish(temporaryPath, path, overwrite);
        }
    }

    private delegate bool WindowCallback(nint window, nint value);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern bool EnumThreadWindows(uint threadId, WindowCallback callback, nint value);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint window, StringBuilder text, int count);
    [DllImport("user32.dll")] private static extern nint GetDlgItem(nint dialog, int id);
    [DllImport("user32.dll")] private static extern int GetDlgCtrlID(nint window);
    [DllImport("user32.dll")] private static extern bool PostMessage(nint window, uint message, nint wParam, nint lParam);
}
