using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Modules.ImageConverter;
using RadimHub.Modules.Kalendar;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Shell;
using RadimHub.Shell.UI;

/// <summary>
/// RH-066 / RN-02.1: dynamic tabs of open modules. Host tests cover the close operation of <see cref="ModuleHost"/>; UI
/// tests drive the real Shell with temporary data and, where the scenario needs control, with test modules.
/// </summary>
internal static partial class RadimNexusTests
{
    public static void RegisterHost(Action<string, Action> run)
    {
        run("RN-02.1: host closes a working context, refuses while work runs or the module refuses, and reopens", HostClose);
        run("RN-02.1: a module without the close contract keeps its instance; shutdown waits for a close", HostCloseFallback);
        run("RN-02.1: a failed preparation keeps the context; a failed release closes it for the session and shutdown cleans up", HostCloseFault);
    }

    private static void RegisterTabs(Action<string, Action> run, string? screenshots)
    {
        run("UI RN-02.1: start shows Home only; opening creates one tab per module after the last, without duplicates", TabsOpen);
        run("UI RN-02.1: switching keeps drafts; closing picks left, right or Home and releases the module context", TabsClose);
        run("UI RN-02.1: refused or busy close keeps the tab and data; bulk close stops at the refusal", TabsRefusal);
        run("UI RN-02.1: Calendar commits a typed note on close and keeps it when saving fails", TabsCalendarDraft);
        run("UI RN-02.1: close button, middle click and drag & drop are told apart; drag can be cancelled", TabsMouse);
        run("UI RN-02.1: context menu closes one, others or all module tabs and never Home", TabsMenu);
        run("UI RN-02.1: Ctrl+Tab, Ctrl+Shift+Tab, Ctrl+W, Ctrl+1–9, arrows and Delete; module tab panels keep Ctrl+Tab", TabsKeyboard);
        run("UI RN-02.1: tabs shrink, then overflow into a menu; active tab and close buttons stay usable", TabsLayout);
        run("UI RN-02.1: tab layout holds at 100, 125, 150 and 200 % scale", TabsScales);
        run("UI RN-02.1: repeated open, switch, move and close leaks no controls, handles or module contexts", TabsRepeat);
        run("UI RN-02.1: overlapping closes skip closing neighbours, join a running close and finish a bulk close", TabsConcurrentClose);
        run("UI RN-02.1: a failed release removes the tab, reports it and refuses reopening", TabsCloseFault);
        run("UI RN-02.1: Ctrl+W is offered only for the active tab's close button", TabsCloseHints);
        run("UI RN-02.1: overflow menu closes a hidden tab by middle click or Delete without activating it", TabsOverflowClose);
        run("UI RN-06: the active module's name and version are in the status bar, not in the header", TabsStatusVersion);
        if (screenshots is not null) run("UI RN-02.1: capture tabs, menu, drag and compact layout in both themes", () => TabsScreenshots(screenshots));
    }

    // ---- host -------------------------------------------------------------------------------

    private static void HostClose()
    {
        using var temp = new TestDirectory();
        using var tasks = new TaskService();
        var first = new FakeModule("Prvni", "První");
        var second = new FakeModule("Druhy", "Druhý");
        // Not a using: a failed check must surface, not the refused disposal of a host that was never shut down.
        var host = new ModuleHost([first, second], new(temp.Root), tasks);
        UserControl screen = host.Open("Prvni");
        Check(host.IsOpen("Prvni") && host.ActiveId == "Prvni" && first.Initialized == 1, "Open did not initialize");

        first.Refuse = "Rozpracovaná práce";
        ModuleCloseResult refused = host.CloseAsync("Prvni").GetAwaiter().GetResult();
        Check(!refused.Closed && refused.Reason == "Rozpracovaná práce" && host.IsOpen("Prvni") && !screen.IsDisposed && first.Closed == 0,
            "A refusal changed the module");

        first.Refuse = null;
        using var release = new ManualResetEventSlim();
        tasks.Start("Prvni", "Dlouhá úloha", (token, _) => { release.Wait(token); return Task.CompletedTask; });
        int preparedBefore = first.Prepared;
        ModuleCloseResult busy = host.CloseAsync("Prvni").GetAwaiter().GetResult();
        Check(!busy.Closed && busy.RunningWork.Count == 1 && busy.Reason!.Contains("Dlouhá úloha") && first.Prepared == preparedBefore,
            "Running work did not keep the context open, or the module was asked to prepare");
        release.Set();
        var watch = Stopwatch.StartNew();
        while (tasks.Snapshot.Any(job => job.State == WorkState.Running)) { Check(watch.Elapsed < TimeSpan.FromSeconds(5), "Task did not end"); Thread.Sleep(5); }

        bool prepared = false;
        ModuleCloseResult done = host.CloseAsync("Prvni", () => prepared = true).GetAwaiter().GetResult();
        Check(done.Closed && prepared && screen.IsDisposed && !host.IsOpen("Prvni") && host.ActiveId is null && first.Closed == 1,
            "Close did not release the working context");
        UserControl again = host.Open("Prvni");
        Check(!ReferenceEquals(again, screen) && first.Initialized == 2 && host.IsOpen("Prvni"), "Reopen did not create a fresh context");
        Check(host.CloseAsync("Druhy").GetAwaiter().GetResult().Closed && second.Closed == 0, "Closing a module never opened failed");
        Check(tasks.StopAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult() &&
            host.ShutdownAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult(), "Shutdown after closes failed");
        Check(first.ShutdownCalls == 1 && second.ShutdownCalls == 0, "Shutdown skipped a module whose tab was closed");
        host.Dispose();
    }

    private static void HostCloseFallback()
    {
        using var temp = new TestDirectory();
        using var tasks = new TaskService();
        var plain = new PlainModule();
        var slow = new FakeModule("Pomaly", "Pomalý") { CloseDelay = new TaskCompletionSource() };
        var host = new ModuleHost([plain, slow], new(temp.Root), tasks);
        UserControl screen = host.Open("Plain");
        Check(host.CloseAsync("Plain").GetAwaiter().GetResult().Closed && !screen.IsDisposed && host.IsOpen("Plain"),
            "A module without the contract must keep its instance and screen");
        Check(ReferenceEquals(host.Open("Plain"), screen), "The kept screen was replaced");

        host.Open("Pomaly");
        Task<ModuleCloseResult> closing = host.CloseAsync("Pomaly");
        Check(host.IsClosing("Pomaly") && !closing.IsCompleted, "Close did not wait for the module");
        Check(!host.CloseAsync("Pomaly").GetAwaiter().GetResult().Closed, "A second close of the same module ran");
        Check(tasks.StopAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult(), "Tasks did not stop");
        Task<bool> shutdown = host.ShutdownAsync(TimeSpan.FromSeconds(5));
        Thread.Sleep(50);
        Check(!shutdown.IsCompleted, "Shutdown did not wait for the close in progress");
        slow.CloseDelay.SetResult();
        Check(shutdown.GetAwaiter().GetResult() && closing.GetAwaiter().GetResult().Closed && slow.ShutdownWithScreen == false &&
            slow.ShutdownCalls == 1,
            "Shutdown and close overlapped");
        host.Dispose();
    }

    // ---- review follow-up (P2-01, P2-02, P3-01, P3-02) ----------------------------------------

    private static void HostCloseFault()
    {
        using var temp = new TestDirectory();
        using var tasks = new TaskService();
        var bad = new FakeModule("Vadny", "Vadný");
        var host = new ModuleHost([bad], new(temp.Root), tasks);
        UserControl screen = host.Open("Vadny");

        // A failing preparation changes nothing: the context stays open and usable.
        bad.PrepareFails = new TimeoutException("Příprava selhala");
        bool prepareThrew = false;
        try { host.CloseAsync("Vadny").GetAwaiter().GetResult(); }
        catch (TimeoutException) { prepareThrew = true; }
        Check(prepareThrew && host.IsOpen("Vadny") && !host.IsClosing("Vadny") && !host.IsFaulted("Vadny") &&
            ReferenceEquals(host.Open("Vadny"), screen) && !screen.IsDisposed, "A failed preparation changed the working context");

        // A failing release after the module agreed: the context is gone and the module stays closed until a restart.
        bad.PrepareFails = null;
        bad.CloseFails = new IOException("Úklid selhal");
        bool prepared = false;
        ModuleCloseResult result = host.CloseAsync("Vadny", () => prepared = true).GetAwaiter().GetResult();
        Check(result.Closed && result.Faulted && result.Reason!.Contains("Úklid selhal") && prepared && !host.IsOpen("Vadny") &&
            host.IsFaulted("Vadny") && !host.IsClosing("Vadny") && host.ActiveId is null, "A failed release left the context available");
        bool reopenRefused = false;
        try { host.Open("Vadny"); }
        catch (InvalidOperationException error) when (error.Message.Contains("restartu")) { reopenRefused = true; }
        Check(reopenRefused && !host.IsOpen("Vadny") && bad.Initialized == 1, "A module with a failed release opened again");

        // The shutdown still runs the module's cleanup and the host can be disposed.
        Check(tasks.StopAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult() &&
            host.ShutdownAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult() && bad.ShutdownCalls == 1,
            "The shutdown skipped the module whose release failed");
        host.Dispose();
    }

    private static void TabsConcurrentClose() => WithFakes(3, (t, fakes) =>
    {
        foreach (FakeModule fake in fakes) t.Form.OpenModule(fake.Info.Id);
        Check(t.Form.ActiveModuleId == "Test3", "Setup: Test3 must be active");

        // Test2 (inactive) is closing and waits in its preparation.
        fakes[1].PrepareDelay = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<bool> slow = t.Form.CloseModulesAsync(["Test2"]);
        UiEvents();
        Check(!slow.IsCompleted && t.Tab("Test2").Closing && !t.Tab("Test2").Enabled && t.Host.IsClosing("Test2"),
            "The controlled close did not wait");

        // The active Test3 closes meanwhile: its left neighbour is closing, so the next free tab on the left wins.
        Check(t.Close("Test3"), "Active tab did not close during another close");
        Check(t.Form.ActiveModuleId == "Test1" && t.Order.SequenceEqual(["Test1", "Test2"]) && fakes[1].Closed == 0 &&
            t.Tab("Test2").Closing, "The neighbour choice picked a closing tab or disturbed its close");

        // Ctrl+Tab and Ctrl+Shift+Tab pass over the closing tab.
        Check(t.Key(Keys.Control | Keys.Tab) && t.Form.ActiveModuleId is null, "Ctrl+Tab stopped at a closing tab");
        Check(t.Key(Keys.Control | Keys.Shift | Keys.Tab) && t.Form.ActiveModuleId == "Test1", "Ctrl+Shift+Tab stopped at a closing tab");

        // A second request for the same module joins the running close.
        Task<bool> again = t.Form.CloseModulesAsync(["Test2"]);
        Check(!again.IsCompleted, "A second request did not join the running close");
        fakes[1].PrepareDelay!.SetResult(); fakes[1].PrepareDelay = null;
        Pump(() => slow.IsCompleted && again.IsCompleted);
        Check(slow.Result && again.Result && fakes[1].Prepared == 1 && fakes[1].Closed == 1 && t.Order.SequenceEqual(["Test1"]) &&
            t.Form.ActiveModuleId == "Test1", "The joined close ran twice or changed the active tab");

        // A bulk close waits for a tab that is already closing and continues behind it.
        t.Form.OpenModule("Test2"); t.Form.OpenModule("Test3");
        fakes[1].PrepareDelay = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int preparedBefore = fakes[1].Prepared;
        Task<bool> single = t.Form.CloseModulesAsync(["Test2"]);
        UiEvents();
        Task<bool> bulk = t.Form.CloseModulesAsync([.. t.Order]);
        Pump(() => t.Header.Tab("Test1") is null);
        Check(!bulk.IsCompleted && t.Header.Tab("Test3") is not null, "The bulk close stopped at or skipped the closing tab");
        fakes[1].PrepareDelay!.SetResult(); fakes[1].PrepareDelay = null;
        Pump(() => bulk.IsCompleted && single.IsCompleted);
        Check(bulk.Result && single.Result && t.Header.Tabs.Count == 0 && fakes[1].Prepared == preparedBefore + 1 &&
            t.Form.ActiveModuleId is null && t.Header.HomeButton.Selected, "The bulk close did not finish consistently");
    });

    private static void TabsCloseFault() => WithFakes(2, (t, fakes) =>
    {
        t.Form.OpenModule("Test1"); t.Form.OpenModule("Test2");
        fakes[1].CloseFails = new IOException("Simulované selhání úklidu");
        bool result = true;
        Check(Answer("Testovací modul 2 – zavření", 1, () => result = t.Close("Test2")), "The failed release was not reported");
        Check(!result && t.Header.Tab("Test2") is null && t.Form.ActiveModuleId == "Test1" && t.Host.IsFaulted("Test2") &&
            !t.Host.IsOpen("Test2"), "A tab of a partly released module stayed available");

        // Reopening is refused with an explanation and creates no tab.
        Check(Answer("Modul nelze otevřít", 1, () => t.Form.OpenModule("Test2")), "Reopening was not refused");
        Check(t.Header.Tab("Test2") is null && t.Form.ActiveModuleId == "Test1", "A refused reopen changed the tabs");

        // The other modules keep working.
        Check(t.Close("Test1") && t.Header.Tabs.Count == 0 && t.Form.ActiveModuleId is null, "The other tab did not close normally");
    });

    private static void TabsCloseHints() => WithFakes(2, (t, fakes) =>
    {
        t.Form.OpenModule("Test1"); t.Form.OpenModule("Test2");
        var tips = (ToolTip)typeof(HubHeader).GetField("_tips",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(t.Header)!;
        string CloseTip(HubTab tab)
        {
            Point close = Center(tab.CloseBounds);
            SendMessage(tab.Handle, 0x200, 0, MakeLParam(close.X, close.Y)); UiEvents();
            string tip = tips.GetToolTip(tab) ?? "";
            SendMessage(tab.Handle, 0x200, 0, MakeLParam(6, 6)); UiEvents();
            return tip;
        }
        Check(CloseTip(t.Tab("Test1")) == "Zavřít Testovací modul 1", "The inactive close button offers Ctrl+W");
        Check(CloseTip(t.Tab("Test2")) == "Zavřít Testovací modul 2 (Ctrl+W)", "The active close button lost Ctrl+W");
        Check(!t.Tab("Test1").AccessibleDescription!.Contains("Ctrl+W") && t.Tab("Test2").AccessibleDescription!.Contains("Ctrl+W"),
            "The accessible description offers Ctrl+W on an inactive tab");
        t.Tab("Test1").PerformClick();
        Check(CloseTip(t.Tab("Test1")).EndsWith("(Ctrl+W)") && !CloseTip(t.Tab("Test2")).Contains("Ctrl+W"),
            "The hint did not follow the active tab");
    });

    private static void TabsOverflowClose() => WithFakes(9, (t, fakes) =>
    {
        foreach (FakeModule fake in fakes) t.Form.OpenModule(fake.Info.Id);
        t.Form.Width = t.Form.MinimumSize.Width; t.Form.PerformLayout(); UiEvents();
        string active = t.Form.ActiveModuleId!;
        Check(t.Header.OverflowTabs.Count >= 2, "Setup: at least two tabs must overflow");
        ContextMenuStrip overflow = t.Header.OverflowMenu;

        // Middle click on a hidden tab closes it without activating it.
        t.Header.OverflowButton.PerformClick(); UiEvents();
        string first = t.Header.OverflowTabs[0].ModuleId;
        Point point = Center(overflow.Items["Overflow" + first]!.Bounds);
        SendMessage(overflow.Handle, 0x207, 0x10, MakeLParam(point.X, point.Y));
        SendMessage(overflow.Handle, 0x208, 0, MakeLParam(point.X, point.Y));
        Pump(() => t.Header.Tab(first) is null);
        Check(t.Form.ActiveModuleId == active && fakes.Single(fake => fake.Info.Id == first).Closed == 1 && !overflow.Visible,
            "Middle click in the overflow menu activated the tab or kept the menu open");

        // Delete closes the highlighted hidden tab.
        t.Header.OverflowButton.PerformClick(); UiEvents();
        string second = t.Header.OverflowTabs[0].ModuleId;
        overflow.Items["Overflow" + second]!.Select();
        SendMessage(overflow.Handle, 0x100, (nint)Keys.Delete, 0);
        Pump(() => t.Header.Tab(second) is null);
        Check(t.Form.ActiveModuleId == active && fakes.Single(fake => fake.Info.Id == second).Closed == 1,
            "Delete in the overflow menu did not close the hidden tab alone");
        CheckHeader(t.Header, "after closing hidden tabs");
    });

    private static void TabsStatusVersion() => WithTabs(t =>
    {
        HubStatusBar status = Descendants(t.Form).OfType<HubStatusBar>().Single();
        string Expected(string id) { ModuleInfo info = t.Host.Available.Single(m => m.Id == id); return $"{info.Name} · v{info.Version}"; }
        void Header(string when) => Check(!Descendants(t.Header).Any(c => c.Visible && c is Label label && label.Text.Contains('v') &&
            t.Host.Available.Any(m => label.Text.Contains(m.Version))) && Descendants(t.Header).All(c => c.Name != "HeaderVersion"),
            "The header shows a module version " + when);
        Check(status.ModuleText == "", "Home shows a module version at start");
        Header("on Home");
        t.Card("Rozcestnik");
        Check(status.ModuleText == Expected("Rozcestnik"), "Status bar lacks Pathfinder: " + status.ModuleText);
        Header("with Pathfinder");
        t.Card("Kalendar");
        Check(status.ModuleText == Expected("Kalendar"), "Status bar lacks Calendar");
        t.Tab("Rozcestnik").PerformClick(); UiEvents();
        Check(status.ModuleText == Expected("Rozcestnik"), "Switching tabs did not update the status bar");
        Check(t.Key(Keys.Control | Keys.Tab) && status.ModuleText == Expected("Kalendar"), "Ctrl+Tab did not update the status bar");
        t.Header.HomeButton.PerformClick(); UiEvents();
        Check(status.ModuleText == "", "Home shows the version of a module");
        t.Tab("Kalendar").PerformClick(); UiEvents();
        t.Header.SettingsButton.PerformClick(); UiEvents();
        Check(status.ModuleText == "", "Settings show the version of a module");
        Check(t.Key(Keys.Escape) && status.ModuleText == Expected("Kalendar"), "Leaving Settings did not restore the module");
        Check(t.Close("Kalendar") && t.Form.ActiveModuleId == "Rozcestnik" && status.ModuleText == Expected("Rozcestnik"),
            "Closing the active tab did not show the next module");
        Check(t.Close("Rozcestnik") && status.ModuleText == "", "Closing the last tab left a module version");
        // The RadimNexus version itself stays in About.
        Check(AboutDialog.VersionDetails([.. t.Host.Available]).Contains(BrandingAssets.ProductName), "About lost the application version");
    });

    // ---- fixtures ---------------------------------------------------------------------------

    private sealed class Tabs(MainForm form, ModuleHost host, TaskService tasks, IReadOnlyList<IModule> modules)
    {
        public MainForm Form { get; } = form;
        public ModuleHost Host { get; } = host;
        public TaskService Tasks { get; } = tasks;
        public IReadOnlyList<IModule> Modules { get; } = modules;
        public HubHeader Header => Descendants(Form).OfType<HubHeader>().Single();
        public HubHome Home => Descendants(Form).OfType<HubHome>().Single();
        /// <summary>Opens a module the way a user does: Home, then its card.</summary>
        public void Card(string id)
        {
            Form.ShowHome();
            Descendants(Form).OfType<ModuleCard>().Single(card => card.Module.Id == id).PerformClick();
        }
        public HubTab Tab(string id) => Header.Tab(id) ?? throw new InvalidOperationException("No tab " + id);
        public string[] Order => [.. Header.TabOrder];
        public bool Close(params string[] ids)
        {
            Task<bool> closing = Form.CloseModulesAsync(ids);
            Pump(() => closing.IsCompleted);
            return closing.GetAwaiter().GetResult();
        }
        public bool Key(Keys keys)
        {
            var method = typeof(MainForm).GetMethod("ProcessCmdKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            object[] arguments = [new Message(), keys];
            bool handled = (bool)method.Invoke(Form, arguments)!;
            UiEvents();
            return handled;
        }
    }

    private static void WithTabs(Action<Tabs> test, bool synapse = false)
    {
        using var context = new UiContext();
        using var temp = new TestDirectory();
        string links = Path.Combine(temp.Root, "links.json");
        RozcestnikIntegrationTests.CreateFile(links);
        using var tasks = new TaskService();
        using var rozcestnik = new RozcestnikModule(links); using var image = new ImageConverterModule(); using var calendar = new KalendarModule();
        using var xml = new XmlFeedExplorerModule();
        IModule[] modules = [rozcestnik, image, xml, calendar];
        using var host = new ModuleHost(modules, new(temp.Root), tasks);
        using var form = new MainForm(host, tasks, new(Path.Combine(temp.Root, "shell")));
        try
        {
            form.WindowState = FormWindowState.Normal; form.Size = new Size(1280, 860); form.Location = new Point(60, 40);
            form.Show(); UiEvents();
            test(new Tabs(form, host, tasks, modules));
        }
        catch (Exception error)
        {
            // The module disposals below can fail after a broken test and would hide the real cause.
            Console.Error.WriteLine("Test failure before cleanup: " + error);
            throw;
        }
        finally
        {
            if (synapse) Pump(() => tasks.Snapshot.All(job => job.State != WorkState.Running));
            form.Close(); Pump(() => form.IsDisposed);
        }
    }

    private static void WithFakes(int count, Action<Tabs, FakeModule[]> test)
    {
        using var context = new UiContext();
        using var temp = new TestDirectory();
        using var tasks = new TaskService();
        FakeModule[] fakes = [.. Enumerable.Range(1, count).Select(index => new FakeModule("Test" + index, "Testovací modul " + index))];
        using var host = new ModuleHost(fakes, new(temp.Root), tasks);
        using var form = new MainForm(host, tasks, new(Path.Combine(temp.Root, "shell")));
        try
        {
            form.WindowState = FormWindowState.Normal; form.Size = new Size(1280, 860); form.Location = new Point(60, 40);
            form.Show(); UiEvents();
            test(new Tabs(form, host, tasks, fakes), fakes);
        }
        finally
        {
            form.Close(); Pump(() => form.IsDisposed);
            foreach (FakeModule fake in fakes) fake.Dispose();
        }
    }

    /// <summary>Test module with the close contract: a draft text box, a refusal switch and an optional slow close.</summary>
    private sealed class FakeModule(string id, string name) : IModule, IModuleWorkspaceClose
    {
        private UserControl? _screen;
        public ModuleInfo Info { get; } = new(id, name, "Testovací modul RN-02.1.", "", "1.0.0", ModuleApi.Version);
        public UserControl Screen => _screen ?? throw new InvalidOperationException("Not initialized");
        public TextBox Draft { get; private set; } = new();
        public string? Refuse { get; set; }
        public int Initialized, Prepared, Closed;
        public TaskCompletionSource? CloseDelay { get; init; }
        public TaskCompletionSource? PrepareDelay { get; set; }
        public Exception? PrepareFails { get; set; }
        public Exception? CloseFails { get; set; }
        public bool? ShutdownWithScreen { get; private set; }
        public void Initialize(ModuleContext context)
        {
            if (_screen is not null) return;
            Initialized++;
            _screen = new UserControl { Name = "Fake" + Info.Id, BackColor = Color.FromArgb(40, 60, 80) };
            Draft = new TextBox { Name = "Draft", Location = new(40, 40), Width = 300 };
            _screen.Controls.Add(Draft);
        }
        public async Task<string?> PrepareCloseAsync()
        {
            Prepared++;
            if (PrepareFails is { } failure) throw failure;
            if (PrepareDelay is { } delay) await delay.Task;
            return Refuse;
        }
        public async Task CloseAsync()
        {
            if (CloseDelay is { } delay) await delay.Task;
            // A partly released context: the module began stopping and failed before it let its screen go.
            if (CloseFails is { } failure) throw failure;
            Closed++;
            UserControl? screen = _screen; _screen = null; screen?.Dispose();
        }
        public void ApplyTheme(HubTheme theme) { }
        public int ShutdownCalls;
        /// <summary>True when the shutdown found the screen still open, i.e. it overlapped a close in progress.</summary>
        public Task ShutdownAsync(CancellationToken cancellationToken) { ShutdownCalls++; ShutdownWithScreen = _screen is not null; return Task.CompletedTask; }
        public void Dispose() => _screen?.Dispose();
    }

    private sealed class PlainModule : IModule
    {
        private UserControl? _screen;
        public ModuleInfo Info { get; } = new("Plain", "Bez kontraktu", "", "", "1.0.0", ModuleApi.Version);
        public UserControl Screen => _screen!;
        public void Initialize(ModuleContext context) => _screen ??= new UserControl();
        public void ApplyTheme(HubTheme theme) { }
        public Task ShutdownAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public void Dispose() => _screen?.Dispose();
    }

    /// <summary>
    /// Answers the native message box with the given title using the button command ID (1 OK, 6 Yes, 7 No). A box with
    /// only OK gives that button the ID 2 (IDCANCEL) and still returns OK, so OK falls back to it. A box without the
    /// requested button is closed and reported as not seen instead of blocking the run.
    /// </summary>
    private static bool Answer(string titleStart, int button, Action body)
    {
        bool seen = false;
        using var timer = new System.Windows.Forms.Timer { Interval = 25 };
        timer.Tick += (_, _) =>
        {
            nint found = 0;
            EnumThreadWindows(GetCurrentThreadId(), (window, _) =>
            {
                var title = new System.Text.StringBuilder(256);
                GetWindowText(window, title, title.Capacity);
                if (!title.ToString().StartsWith(titleStart, StringComparison.Ordinal)) return true;
                found = window; return false;
            }, 0);
            if (found == 0) return;
            int command = button;
            nint target = GetDlgItem(found, command);
            if (target == 0 && button == 1) target = GetDlgItem(found, command = 2);
            if (target == 0) { PostMessage(found, 0x10, 0, 0); return; }
            seen = true;
            PostMessage(found, 0x111, command, target);
        };
        timer.Start();
        try { body(); }
        finally { timer.Stop(); }
        return seen;
    }

    private delegate bool EnumWindowsProc(nint window, nint parameter);
    [DllImport("user32.dll")] private static extern bool EnumThreadWindows(uint thread, EnumWindowsProc callback, nint parameter);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint window, System.Text.StringBuilder text, int length);
    [DllImport("user32.dll")] private static extern bool PostMessage(nint window, uint message, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern nint GetDlgItem(nint dialog, int id);
    [DllImport("user32.dll")] private static extern uint GetGuiResources(nint process, uint flags);

    private static void Press(Control control, Point point, uint down, uint up, nint keys)
    {
        SendMessage(control.Handle, down, keys, MakeLParam(point.X, point.Y));
        SendMessage(control.Handle, up, 0, MakeLParam(point.X, point.Y));
        UiEvents();
    }

    private static Point Center(Rectangle bounds) => new(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);

    // ---- UI ---------------------------------------------------------------------------------

    private static void TabsOpen() => WithTabs(t =>
    {
        Check(t.Header.Tabs.Count == 0 && t.Header.NavigationButtons.SequenceEqual([t.Header.HomeButton]) && t.Header.HomeButton.Selected,
            "Start must show Home only");
        foreach (PlannedModuleCard planned in t.Home.PlannedCards)
            typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(planned, [EventArgs.Empty]);
        Check(t.Header.Tabs.Count == 0, "A planned module opened a tab");

        t.Card("Rozcestnik");
        Check(t.Order.SequenceEqual(["Rozcestnik"]) && t.Tab("Rozcestnik").Selected && !t.Header.HomeButton.Selected &&
            t.Tab("Rozcestnik").Name == "TabRozcestnik" && t.Tab("Rozcestnik").Text == "Pathfinder", "Card did not create the tab");
        t.Header.HomeButton.PerformClick();
        t.Card("ImageConverter");
        t.Header.HomeButton.PerformClick();
        t.Card("Kalendar");
        Check(t.Order.SequenceEqual(["Rozcestnik", "ImageConverter", "Kalendar"]), "New tabs are not appended after the last one");
        t.Header.MoveTab("Kalendar", 0);
        t.Header.HomeButton.PerformClick();
        t.Card("ImageConverter");
        Check(t.Order.SequenceEqual(["Kalendar", "Rozcestnik", "ImageConverter"]) && t.Header.Tabs.Count(tab => tab.ModuleId == "ImageConverter") == 1,
            "Reopening created a duplicate or moved the tab");
        Check(t.Header.Tabs.Count(tab => tab.Selected) == 1 && t.Tab("ImageConverter").Selected, "Active tab is ambiguous");
        // Every existing path uses the same mechanism: the module's own activation request opens its tab as well.
        t.Form.ShowHome();
        t.Form.OpenModule("Rozcestnik");
        Check(t.Form.ActiveModuleId == "Rozcestnik" && t.Header.Tabs.Count == 3, "Programmatic open created a second tab");
        Check(t.Header.NavigationButtons[0] == t.Header.HomeButton, "Home is not the first item");
    });

    private static void TabsClose() => WithTabs(t =>
    {
        t.Card("Rozcestnik");
        var links = Descendants(t.Form).OfType<global::Rozcestnik.Form1>().Single();
        var search = (TextBox)links.GetType().GetField("_searchBox", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(links)!;
        search.Text = "Koncept RN-02.1";
        t.Header.HomeButton.PerformClick(); t.Card("ImageConverter");
        UserControl prism = t.Modules[1].Screen;
        t.Header.HomeButton.PerformClick(); t.Card("Kalendar");
        UserControl calendar = t.Modules[3].Screen;
        t.Tab("Rozcestnik").PerformClick();
        Check(search.Text == "Koncept RN-02.1" && ReferenceEquals(links, Descendants(t.Form).OfType<global::Rozcestnik.Form1>().Single()),
            "Switching tabs lost the draft");
        t.Header.HomeButton.PerformClick();
        Check(t.Header.Tabs.Count == 3 && t.Host.IsOpen("Rozcestnik") && search.Text == "Koncept RN-02.1", "Home closed a module");

        // Inactive tab: the active one stays.
        t.Tab("Kalendar").PerformClick();
        Check(t.Close("ImageConverter") && t.Form.ActiveModuleId == "Kalendar" && t.Tab("Kalendar").Selected, "Closing an inactive tab changed the active one");
        Check(prism.IsDisposed && !t.Host.IsOpen("ImageConverter") && t.Order.SequenceEqual(["Rozcestnik", "Kalendar"]), "Prism context was not released");

        // Active tab: left neighbour first.
        Check(t.Close("Kalendar") && t.Form.ActiveModuleId == "Rozcestnik" && calendar.IsDisposed, "Closing the active tab did not pick the left tab");
        t.Header.HomeButton.PerformClick(); t.Card("ImageConverter");
        t.Tab("Rozcestnik").PerformClick();
        // Active first tab: the right neighbour.
        Check(t.Close("Rozcestnik") && t.Form.ActiveModuleId == "ImageConverter", "Closing the first active tab did not pick the right tab");
        Check(!links.IsDisposed && search.Text.Length == 0 && t.Host.IsOpen("Rozcestnik") == false,
            "Pathfinder must keep its session services but end its working context");
        // Last tab: Home.
        Check(t.Close("ImageConverter") && t.Form.ActiveModuleId is null && t.Header.HomeButton.Selected && t.Home.Visible, "Last close did not show Home");

        // Reopening is safe and gives a fresh, working context.
        t.Card("ImageConverter");
        UserControl reopened = t.Modules[1].Screen;
        Check(!reopened.IsDisposed && !ReferenceEquals(reopened, prism) && reopened.Visible && reopened.Parent is not null, "Reopened Prism is not usable");
        t.Card("Kalendar");
        Check(!t.Modules[3].Screen.IsDisposed && t.Modules[3].Screen.Visible, "Reopened Calendar is not usable");
        t.Card("Rozcestnik");
        Check(ReferenceEquals(links, t.Modules[0].Screen) && links.Visible, "Reopened Pathfinder is not the kept instance");
        t.Form.SetTheme(HubTheme.Light);
        Check(t.Modules[1].Screen.BackColor == RadimHub.Controls.ControlTokens.Light.Canvas, "Reopened module did not follow the theme");
    });

    private static void TabsRefusal() => WithFakes(3, (t, fakes) =>
    {
        foreach (FakeModule fake in fakes) t.Form.OpenModule(fake.Info.Id);
        fakes[1].Draft.Text = "Neuložený text";
        fakes[1].Refuse = "Testovací modul 2 obsahuje neuloženou práci.";
        t.Tab("Test2").PerformClick();
        bool result = true;
        Check(Answer("Testovací modul 2 – záložka", 1, () => result = t.Close("Test2")), "Refusal was not explained");
        Check(!result && t.Tab("Test2").Enabled && t.Form.ActiveModuleId == "Test2" && fakes[1].Draft.Text == "Neuložený text" &&
            !fakes[1].Draft.IsDisposed && t.Host.IsOpen("Test2"), "A refused close lost the tab, focus or data");

        // Bulk close in order stops at the refusal; the tabs closed before stay closed.
        t.Tab("Test3").PerformClick();
        Check(Answer("Testovací modul 2 – záložka", 1, () => result = t.Close([.. t.Order])), "Bulk refusal was not explained");
        Check(!result && t.Order.SequenceEqual(["Test2", "Test3"]) && fakes[0].Closed == 1 && fakes[2].Closed == 0,
            "Bulk close did not stop at the refusal");

        // Running work keeps the tab; the overview is offered and not forced.
        fakes[1].Refuse = null;
        using var release = new ManualResetEventSlim();
        t.Tasks.Start("Test3", "Kontrolní dávka", (token, _) => { release.Wait(token); return Task.CompletedTask; });
        Check(Answer("Testovací modul 3 – záložka", 7, () => result = t.Close("Test3")), "Busy close was not explained");
        Check(!result && t.Tab("Test3").Enabled && fakes[2].Prepared == 0 &&
            t.Tasks.Snapshot.Any(job => job.Name == "Kontrolní dávka" && job.State == WorkState.Running), "Close interrupted or ignored running work");
        release.Set();
        Pump(() => t.Tasks.Snapshot.All(job => job.State != WorkState.Running));
        Check(t.Close("Test3") && t.Close("Test2") && t.Header.Tabs.Count == 0 && t.Form.ActiveModuleId is null, "Close after the work ended failed");
    });

    private static void TabsCalendarDraft() => WithTabs(t =>
    {
        t.Card("Kalendar");
        var module = (KalendarModule)t.Modules[3];
        var workspace = module.Workspace!;
        workspace.OpenNew(workspace.Today);
        workspace.Editor.TextField.Text = "Porada RN-02.1";
        workspace.Book.Frozen = true;
        bool closed = true;
        Check(Answer("Calendar – záložka", 1, () => closed = t.Close("Kalendar")), "Failed save was not explained");
        Check(!closed && module.Workspace == workspace && workspace.Editor.Active && workspace.Editor.TextField.Text == "Porada RN-02.1",
            "A failed save closed the tab or dropped the note");
        workspace.Book.Frozen = false;
        Check(t.Close("Kalendar") && module.Workspace is null && workspace.IsDisposed, "Calendar did not close after the save");
        t.Card("Kalendar");
        Check(module.Workspace!.Book.Document.Notes.Any(note => note.Text == "Porada RN-02.1"), "The typed note was not saved on close");
    });

    private static void TabsMouse() => WithFakes(3, (t, fakes) =>
    {
        foreach (FakeModule fake in fakes) t.Form.OpenModule(fake.Info.Id);
        t.Tab("Test1").PerformClick();
        HubTab second = t.Tab("Test2");
        // Close area of an inactive tab: no activation, the tab closes, the active one stays.
        Press(second, Center(second.CloseBounds), 0x201, 0x202, 1);
        Pump(() => t.Header.Tab("Test2") is null);
        Check(t.Form.ActiveModuleId == "Test1" && fakes[1].Closed == 1, "Close button activated the module or did not close it");
        t.Form.OpenModule("Test2"); t.Tab("Test1").PerformClick();

        // Middle click closes.
        HubTab third = t.Tab("Test3");
        Press(third, Center(third.ClientRectangle), 0x207, 0x208, 0x10);
        Pump(() => t.Header.Tab("Test3") is null);
        Check(t.Form.ActiveModuleId == "Test1", "Middle click changed the active tab");
        t.Form.OpenModule("Test3"); t.Tab("Test1").PerformClick();
        Check(t.Order.SequenceEqual(["Test1", "Test2", "Test3"]), "Setup order");

        // Drag Test1 behind Test3: order changes, Test1 stays active, nothing reinitializes, Home stays first.
        HubTab first = t.Tab("Test1");
        UserControl screen = fakes[0].Screen;
        Point start = Center(first.ClientRectangle);
        SendMessage(first.Handle, 0x201, 1, MakeLParam(start.X, start.Y));
        Point target = first.PointToClient(t.Header.PointToScreen(new Point(t.Tab("Test3").Right - 4, start.Y)));
        SendMessage(first.Handle, 0x200, 1, MakeLParam(start.X + 12, start.Y));
        SendMessage(first.Handle, 0x200, 1, MakeLParam(target.X, target.Y));
        Check(t.Header.DropMarker.Visible && first.Dragging, "Drag shows no target indicator");
        SendMessage(first.Handle, 0x202, 0, MakeLParam(target.X, target.Y));
        UiEvents();
        Check(t.Order.SequenceEqual(["Test2", "Test3", "Test1"]) && !t.Header.DropMarker.Visible, "Drag did not move the tab");
        Check(t.Form.ActiveModuleId == "Test1" && ReferenceEquals(screen, fakes[0].Screen) && fakes[0].Initialized == 1 &&
            t.Header.NavigationButtons[0] == t.Header.HomeButton, "Drag changed the module or the active tab");

        // Dragging an inactive tab does not activate it; a cancelled drag changes nothing.
        HubTab moving = t.Tab("Test2");
        Point from = Center(moving.ClientRectangle);
        SendMessage(moving.Handle, 0x201, 1, MakeLParam(from.X, from.Y));
        SendMessage(moving.Handle, 0x200, 1, MakeLParam(from.X + 40, from.Y));
        Check(moving.Dragging, "Second drag did not start");
        moving.Capture = false; UiEvents();
        SendMessage(moving.Handle, 0x202, 0, MakeLParam(from.X + 40, from.Y));
        UiEvents();
        Check(t.Order.SequenceEqual(["Test2", "Test3", "Test1"]) && t.Form.ActiveModuleId == "Test1" && !t.Header.DropMarker.Visible,
            "A cancelled drag moved or activated the tab");

        // A plain click still activates.
        Press(moving, from, 0x201, 0x202, 1);
        Check(t.Form.ActiveModuleId == "Test2", "Click after a cancelled drag did not activate");
    });

    private static void TabsMenu() => WithFakes(3, (t, fakes) =>
    {
        t.Form.OpenModule("Test1");
        ContextMenuStrip menu = t.Header.TabMenu;
        menu.Show(t.Tab("Test1"), new Point(10, 10)); UiEvents();
        Check(menu.Items["TabMenuClose"]!.Enabled && !menu.Items["TabMenuCloseOthers"]!.Enabled && menu.Items["TabMenuCloseAll"]!.Enabled,
            "Menu availability with one tab");
        menu.Close();
        Check(t.Header.HomeButton.ContextMenuStrip is null, "Home must not offer the tab menu");

        t.Form.OpenModule("Test2"); t.Form.OpenModule("Test3"); t.Tab("Test2").PerformClick();
        menu.Show(t.Tab("Test3"), new Point(10, 10)); UiEvents();
        Check(menu.Items["TabMenuCloseOthers"]!.Enabled && ((ToolStripMenuItem)menu.Items["TabMenuClose"]!).ShortcutKeyDisplayString is null,
            "Menu availability with three tabs");
        menu.Items["TabMenuCloseOthers"]!.PerformClick();
        Pump(() => t.Header.Tabs.Count == 1);
        Check(t.Order.SequenceEqual(["Test3"]) && t.Form.ActiveModuleId == "Test3", "Close others did not keep the target");

        t.Form.OpenModule("Test1");
        menu.Show(t.Tab("Test1"), new Point(10, 10)); UiEvents();
        menu.Items["TabMenuClose"]!.PerformClick();
        Pump(() => t.Header.Tab("Test1") is null);
        Check(t.Form.ActiveModuleId == "Test3", "Close from the menu picked the wrong tab");

        t.Form.OpenModule("Test1"); t.Form.OpenModule("Test2");
        menu.Show(t.Tab("Test2"), new Point(10, 10)); UiEvents();
        menu.Items["TabMenuCloseAll"]!.PerformClick();
        Pump(() => t.Header.Tabs.Count == 0);
        Check(t.Form.ActiveModuleId is null && t.Header.HomeButton.Selected && t.Header.HomeButton.Visible, "Close all touched Home");
    });

    private static void TabsKeyboard() => WithTabs(t =>
    {
        Check(!t.Key(Keys.Control | Keys.W) && t.Form.Visible && !t.Form.IsDisposed, "Ctrl+W on Home must do nothing");
        Check(!t.Key(Keys.Control | Keys.D2), "Ctrl+2 without a second tab must pass on");
        t.Card("Rozcestnik"); t.Header.HomeButton.PerformClick(); t.Card("ImageConverter");
        t.Header.HomeButton.PerformClick(); t.Card("Kalendar");
        Check(t.Key(Keys.Control | Keys.Tab) && t.Form.ActiveModuleId is null, "Ctrl+Tab does not wrap to Home");
        Check(t.Key(Keys.Control | Keys.Tab) && t.Form.ActiveModuleId == "Rozcestnik", "Ctrl+Tab does not follow the order");
        Check(t.Key(Keys.Control | Keys.Shift | Keys.Tab) && t.Form.ActiveModuleId is null, "Ctrl+Shift+Tab does not go back");
        Check(t.Key(Keys.Control | Keys.Shift | Keys.Tab) && t.Form.ActiveModuleId == "Kalendar", "Ctrl+Shift+Tab does not wrap");
        Check(t.Key(Keys.Control | Keys.D1) && t.Form.ActiveModuleId is null, "Ctrl+1 is not Home");
        Check(t.Key(Keys.Control | Keys.D3) && t.Form.ActiveModuleId == "ImageConverter", "Ctrl+3 is not the second module tab");
        Check(t.Key(Keys.Control | Keys.NumPad2) && t.Form.ActiveModuleId == "Rozcestnik", "Numeric keypad is not supported");
        Check(!t.Key(Keys.Control | Keys.D9), "Ctrl+9 beyond the open tabs must pass on");

        // Ctrl+W closes the active module tab and picks the left neighbour.
        t.Key(Keys.Control | Keys.D4);
        Check(t.Key(Keys.Control | Keys.W), "Ctrl+W was not handled");
        Pump(() => t.Header.Tab("Kalendar") is null);
        Check(t.Form.ActiveModuleId == "ImageConverter", "Ctrl+W picked the wrong tab");

        // A tabbed panel of a module keeps Ctrl+Tab while it holds the focus.
        var page = new TabControl { Name = "ModulePanel" };
        page.TabPages.Add("A"); page.TabPages.Add("B");
        t.Modules[1].Screen.Controls.Add(page); page.BringToFront();
        t.Form.Activate(); page.Focus(); UiEvents();
        if (page.Focused) Check(!t.Key(Keys.Control | Keys.Tab) && t.Form.ActiveModuleId == "ImageConverter", "Shell stole Ctrl+Tab from a module panel");
        t.Modules[1].Screen.Controls.Remove(page); page.Dispose();

        // RN-02 keyboard: arrows move between visible items, Delete closes the focused tab.
        t.Header.HomeButton.Focus();
        var dialogKey = typeof(Control).GetMethod("ProcessDialogKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        dialogKey.Invoke(t.Header.HomeButton, [Keys.Right]);
        HubTab focused = t.Header.Tabs[0];
        Check(t.Form.ActiveControl is HubHeader && t.Header.ActiveControl == focused, "Right arrow did not reach the first tab");
        var keyDown = typeof(Control).GetMethod("OnKeyDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        keyDown.Invoke(focused, [new KeyEventArgs(Keys.Delete)]);
        Pump(() => t.Header.Tab(focused.ModuleId) is null);
        Check(t.Header.Tabs.Count == 1, "Delete did not close the focused tab");
        Check(focused.IsDisposed, "Removed tab control was not disposed");
    });

    private static void TabsLayout()
    {
        WithTabs(t =>
        {
            foreach (string id in new[] { "Rozcestnik", "ImageConverter", "XmlFeedExplorer", "Kalendar" })
            { t.Form.ShowHome(); t.Card(id); }
            Pump(() => t.Tasks.Snapshot.All(job => job.State != WorkState.Running));
            Check(t.Order.SequenceEqual(["Rozcestnik", "ImageConverter", "XmlFeedExplorer", "Kalendar"]), "All modules did not open");
            foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
            {
                t.Form.SetTheme(theme);
                foreach (string active in new[] { "Kalendar", "Rozcestnik" })
                {
                    t.Form.OpenModule(active);
                    foreach (int width in new[] { 1600, 1280, 1024, t.Form.MinimumSize.Width })
                    {
                        t.Form.Width = width; t.Form.PerformLayout(); UiEvents();
                        CheckHeader(t.Header, $"{theme} {active} {width}");
                        Check(t.Header.Tabs.All(tab => tab.Visible), $"All four modules must fit without overflow at {width}");
                        if (width >= 1280) Check(!t.Header.CommandArea.IsEmpty, $"No room left for the command palette at {width}");
                    }
                    t.Form.Width = 1280;
                }
            }
        }, synapse: true);
        WithFakes(9, (t, fakes) =>
        {
            foreach (FakeModule fake in fakes) t.Form.OpenModule(fake.Info.Id);
            t.Form.Width = t.Form.MinimumSize.Width; t.Form.PerformLayout(); UiEvents();
            CheckHeader(t.Header, "nine tabs");
            Check(t.Header.OverflowButton.Visible && t.Header.OverflowTabs.Count > 0 && t.Tab("Test9").Visible,
                "Nine tabs at the minimum width did not overflow while keeping the active tab");
            t.Header.OverflowButton.PerformClick(); UiEvents();
            ContextMenuStrip overflow = t.Header.OverflowMenu;
            Check(overflow.Visible && overflow.Items.Count == t.Header.OverflowTabs.Count, "Overflow menu does not list the hidden tabs");
            string hidden = t.Header.OverflowTabs[0].ModuleId;
            overflow.Items["Overflow" + hidden]!.PerformClick(); UiEvents();
            Check(t.Form.ActiveModuleId == hidden && t.Tab(hidden).Visible, "Overflow item did not show its tab");
            CheckHeader(t.Header, "overflow selection");
        });
    }

    private static void CheckHeader(HubHeader header, string state)
    {
        Control[] parts = [.. header.Controls.Cast<Control>().Where(control => control.Visible && control != header.DropMarker)];
        foreach (Control part in parts)
        {
            Check(header.ClientRectangle.Contains(part.Bounds), $"{part.Name} clipped: {state}");
            Check(parts.Where(other => other != part).All(other => !other.Bounds.IntersectsWith(part.Bounds)), $"{part.Name} overlaps: {state}");
        }
        foreach (HubTab tab in header.Tabs.Where(tab => tab.Visible))
        {
            Rectangle close = tab.CloseBounds;
            Check(tab.ClientRectangle.Contains(close) && close.Width >= 12, $"Close button of {tab.Text} unusable: {state}");
            Check(tab.Width >= Math.Round(tab.ChromeMinimumWidth() * tab.DeviceDpi / 96.0) - 1, $"{tab.Text} below its minimum: {state}");
        }
        HubButton? selected = header.NavigationButtons.SingleOrDefault(item => item.Selected);
        Check(selected is not null && selected.Visible, $"Active item hidden: {state}");
        Rectangle logo = header.LogoBounds;
        Check(!logo.IsEmpty && logo.Right < header.HomeButton.Left, $"Logo missing or overlapping: {state}");
        Check(header.CommandArea.IsEmpty || parts.All(part => !part.Bounds.IntersectsWith(header.CommandArea)), $"Command area occupied: {state}");
    }

    private static void TabsScales()
    {
        ModuleInfo[] modules =
        [
            new("Rozcestnik", "Pathfinder", "", "", "1.14.0", 1), new("ImageConverter", "Prism", "", "", "0.5.0", 1),
            new("XmlFeedExplorer", "Synapse", "", "", "0.6.0", 1), new("Kalendar", "Calendar", "", "", "0.3.0", 1)
        ];
        using var window = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new(40, 40) };
        using var header = new HubHeader { Dock = DockStyle.None };
        window.Controls.Add(header);
        window.Show();
        foreach (ModuleInfo module in modules) header.ShowModule(module);
        foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            header.ApplyPalette(ShellPalette.For(theme));
            foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
            foreach (int logicalWidth in new[] { 1264, 824 })
            {
                window.ClientSize = new((int)(logicalWidth * scale), (int)(HubHeader.BarHeight * scale));
                header.Bounds = window.ClientRectangle;
                header.ScaleOverride = scale;
                foreach (ModuleInfo? active in new[] { null, modules[0], modules[3] })
                {
                    header.ShowModule(active);
                    UiEvents();
                    string state = $"{scale:P0} {logicalWidth} {active?.Name ?? "Domů"}";
                    Control[] parts = [.. header.Controls.Cast<Control>().Where(control => control.Visible)];
                    foreach (Control part in parts)
                    {
                        Check(header.ClientRectangle.Contains(part.Bounds), $"{part.Name} clipped at {state}");
                        Check(parts.Where(other => other != part).All(other => !other.Bounds.IntersectsWith(part.Bounds)), $"{part.Name} overlaps at {state}");
                    }
                    Check(header.Tabs.All(tab => tab.Visible), $"Four tabs overflowed at {state}");
                    Check(header.ActionButtons.All(action => Math.Abs(action.Height - HubHeader.ItemHeight * scale) <= 1), $"Actions not scaled at {state}");
                    Rectangle logo = header.LogoBounds;
                    Check(!logo.IsEmpty && Math.Abs(logo.Height - HubHeader.LogoHeight * scale) <= 1 && logo.Right < header.HomeButton.Left, $"Logo at {state}");
                }
            }
        }
        window.Close();
    }

    private static void TabsRepeat() => WithTabs(t =>
    {
        int controls = t.Header.Controls.Count;
        var process = Process.GetCurrentProcess();
        void Cycle()
        {
            t.Card("ImageConverter"); t.Header.HomeButton.PerformClick(); t.Card("Kalendar");
            t.Header.MoveTab("Kalendar", 0); t.Key(Keys.Control | Keys.Tab);
            Check(t.Close("ImageConverter", "Kalendar"), "Cycle close failed");
        }
        for (int i = 0; i < 3; i++) Cycle();
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); UiEvents();
        uint gdi = GetGuiResources(process.Handle, 0), user = GetGuiResources(process.Handle, 1);
        for (int i = 0; i < 15; i++) Cycle();
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); UiEvents();
        uint gdiAfter = GetGuiResources(process.Handle, 0), userAfter = GetGuiResources(process.Handle, 1);
        Check(t.Header.Controls.Count == controls && t.Header.Tabs.Count == 0, "Header kept tab controls");
        Check(!t.Host.IsOpen("ImageConverter") && !t.Host.IsOpen("Kalendar"), "Module contexts stayed open");
        Check(t.Form.Controls.Find("Fake", true).Length == 0 && Descendants(t.Form).Count(control => control is UserControl { IsDisposed: true }) == 0,
            "Disposed screens stayed in the workspace");
        Check(gdiAfter <= gdi + 40 && userAfter <= user + 40, $"Handles grew: GDI {gdi}→{gdiAfter}, USER {user}→{userAfter}");
    });

    /// <summary>
    /// Saves the header with an open popup menu. Both are rendered by the application itself and placed by their screen
    /// positions; the desktop is never captured, so nothing outside the application can get into the evidence.
    /// </summary>
    private static void SaveWithPopup(Control header, ToolStripDropDown popup, string path)
    {
        Rectangle owner = header.RectangleToScreen(header.ClientRectangle);
        Rectangle menu = popup.Bounds;
        Rectangle area = Rectangle.Union(owner, menu);
        using var image = new Bitmap(area.Width, area.Height);
        using Bitmap headerImage = Capture(header);
        using var menuImage = new Bitmap(menu.Width, menu.Height);
        popup.DrawToBitmap(menuImage, new Rectangle(Point.Empty, menu.Size));
        using (Graphics graphics = Graphics.FromImage(image))
        {
            graphics.Clear(header.FindForm()?.BackColor ?? header.BackColor);
            graphics.DrawImageUnscaled(headerImage, owner.X - area.X, owner.Y - area.Y);
            graphics.DrawImageUnscaled(menuImage, menu.X - area.X, menu.Y - area.Y);
        }
        image.Save(path, ImageFormat.Png);
    }

    private static void TabsScreenshots(string directory)
    {
        WithTabs(t =>
    {
        Directory.CreateDirectory(directory);
        var settle = Stopwatch.StartNew();
        Pump(() => settle.ElapsedMilliseconds > 400);
        foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            string suffix = theme.ToString().ToLowerInvariant();
            void Save(Control target, string name) { using Bitmap bitmap = target is Form form ? Capture(form) : Capture(target); bitmap.Save(Path.Combine(directory, $"rn021-{name}-{suffix}.png"), ImageFormat.Png); }
            t.Form.SetTheme(theme);
            t.Close([.. t.Order]);
            t.Form.Width = 1280;
            t.Form.ShowHome(); t.Home.AutoScrollPosition = Point.Empty;
            Save(t.Form, "home");
            t.Card("Rozcestnik");
            Save(t.Form, "one");
            t.Form.ShowHome(); t.Card("ImageConverter"); t.Form.ShowHome(); t.Card("Kalendar"); t.Tab("ImageConverter").PerformClick();
            Save(t.Form, "several");
            t.Form.ShowHome(); t.Card("XmlFeedExplorer");
            Pump(() => t.Tasks.Snapshot.All(job => job.State != WorkState.Running));
            t.Tab("Kalendar").PerformClick();
            Save(t.Form, "all");
            Save(t.Header, "header-all");

            // Context menu: composed from the header and the popup's own rendering, never from the screen.
            HubTab target = t.Tab("ImageConverter");
            t.Header.TabMenu.Show(target, new Point(8, target.Height - 4));
            var shown = Stopwatch.StartNew(); Pump(() => shown.ElapsedMilliseconds > 250);
            SaveWithPopup(t.Header, t.Header.TabMenu, Path.Combine(directory, $"rn021-menu-{suffix}.png"));
            t.Header.TabMenu.Close();

            // Drag in progress: the indicator between Pathfinder and Prism.
            HubTab moving = t.Tab("Kalendar");
            Point from = Center(moving.ClientRectangle);
            Point to = moving.PointToClient(t.Header.PointToScreen(new Point(t.Tab("ImageConverter").Left + 6, from.Y)));
            SendMessage(moving.Handle, 0x201, 1, MakeLParam(from.X, from.Y));
            SendMessage(moving.Handle, 0x200, 1, MakeLParam(from.X - 12, from.Y));
            SendMessage(moving.Handle, 0x200, 1, MakeLParam(to.X, to.Y));
            Save(t.Header, "drag");
            moving.Capture = false; UiEvents();
            SendMessage(moving.Handle, 0x202, 0, MakeLParam(to.X, to.Y)); UiEvents();

            // Minimum window: the four tabs shrink and stay usable.
            t.Form.Width = t.Form.MinimumSize.Width; t.Form.PerformLayout();
            Save(t.Header, "compact");
            t.Form.Width = 1280;
        }
    }, synapse: true);
        // Many modules (test modules): the overflow menu at the minimum width.
        WithFakes(9, (t, fakes) =>
        {
            foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
            {
                t.Form.SetTheme(theme);
                foreach (FakeModule fake in fakes) t.Form.OpenModule(fake.Info.Id);
                t.Form.Width = t.Form.MinimumSize.Width; t.Form.PerformLayout(); UiEvents();
                t.Header.OverflowButton.PerformClick();
                var shown = Stopwatch.StartNew(); Pump(() => shown.ElapsedMilliseconds > 250);
                SaveWithPopup(t.Header, t.Header.OverflowMenu,
                    Path.Combine(directory, $"rn021-overflow-{theme.ToString().ToLowerInvariant()}.png"));
                t.Header.OverflowMenu.Close();
            }
        });
    }
}
