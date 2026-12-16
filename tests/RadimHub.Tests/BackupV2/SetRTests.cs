using RadimHub.Modules.Rozcestnik;
using System.Diagnostics;
using System.Reflection;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Shell;
using RadimHub.Shell.BackupV2;
using RadimHub.Shell.UI;

// SET-R01: the time to open Settings over the production composition of an isolated data root (KB of invented data). The
// first opening runs in a fresh process (cold JIT, like the first click after a start); the repeated one closes the tab
// and opens it again (a new instance), the return shows the hidden instance. "set-r01-parts" times the parts cold.
internal static partial class BackupLab
{
    private static readonly MethodInfo ShowSettingsMethod =
        typeof(MainForm).GetMethod("ShowSettings", BindingFlags.Instance | BindingFlags.NonPublic)!;
    private static readonly MethodInfo CloseSettingsMethod =
        typeof(MainForm).GetMethod("CloseSettings", BindingFlags.Instance | BindingFlags.NonPublic)!;

    /// <summary>Opens Settings and pumps messages until the window has painted and the message queue is idle.</summary>
    private static double TimeOpen(MainForm form, Action open)
    {
        var watch = Stopwatch.StartNew();
        open();
        double opened = watch.Elapsed.TotalMilliseconds;
        form.Update();
        double painted = watch.Elapsed.TotalMilliseconds;
        Application.DoEvents();
        form.Update();
        Console.WriteLine($"  open={opened:F0} paint={painted - opened:F0} events={watch.Elapsed.TotalMilliseconds - painted:F0}");
        return watch.Elapsed.TotalMilliseconds;
    }

    private static void SetR01Timing()
    {
        var live = NewLive();
        RozcestnikIntegrationTests.CreateFile(live.Links);
        Seed(live, "SET-R01", HubTheme.Dark);
        ShellBackupScheduler.FirstCheck = TimeSpan.FromHours(1);
        var composition = ShellComposition.Start(live.Paths, live.Links);
        var form = composition.CreateShell(new RozcestnikModule(composition.Lifecycle.EnterWriter, live.Links));
        try
        {
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new(40, 40);
            form.Size = new(1280, 860);
            form.Show();
            for (int i = 0; i < 20; i++) { Application.DoEvents(); Thread.Sleep(10); }
            double first = TimeOpen(form, () => ShowSettingsMethod.Invoke(form, null));
            var backups = LiveTree(form).OfType<HubButton>().Single(b => b.Name == "SettingsSection4");
            double section = TimeOpen(form, backups.PerformClick);
            var about = LiveTree(form).OfType<HubButton>().Single(b => b.Name == "SettingsSection7");
            double aboutOpen = TimeOpen(form, about.PerformClick);
            var reopen = new List<double>();
            for (int run = 0; run < 3; run++)
            {
                Require((bool)CloseSettingsMethod.Invoke(form, null)!, "close settings");
                Application.DoEvents();
                reopen.Add(TimeOpen(form, () => ShowSettingsMethod.Invoke(form, null)));
            }
            Console.WriteLine($"SET-R01 first={first:F0} ms  backups-section={section:F0} ms  about-section={aboutOpen:F0} ms  " +
                $"reopen={string.Join("/", reopen.Select(r => r.ToString("F0")))} ms");
        }
        finally
        {
            form.Close();
            var limit = Stopwatch.StartNew();
            while (!form.IsDisposed && limit.Elapsed < TimeSpan.FromSeconds(30)) { Application.DoEvents(); Thread.Sleep(5); }
            composition.Tasks.Dispose();
        }
    }

    private static IReadOnlyList<ModuleInfo> Modules(MainForm form) =>
        ((RadimHub.Core.ModuleHost)typeof(MainForm).GetField("_host", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!).Available;

    // The parts of the first opening, each cold in this process and in the order SettingsWorkspace builds them.
    private static void SetR01Parts()
    {
        var live = NewLive();
        RozcestnikIntegrationTests.CreateFile(live.Links);
        Seed(live, "SET-R01", HubTheme.Dark);
        ShellBackupScheduler.FirstCheck = TimeSpan.FromHours(1);
        var composition = ShellComposition.Start(live.Paths, live.Links);
        var form = composition.CreateShell(new RozcestnikModule(composition.Lifecycle.EnterWriter, live.Links));
        try
        {
            form.Show();
            Application.DoEvents();
            var v2 = composition.V2 ?? throw new InvalidOperationException("V2 chybí.");
            var work = new SettingsWork(composition.Tasks);
            double Time(Func<IDisposable> create)
            {
                var watch = Stopwatch.StartNew();
                using var made = create();
                return watch.Elapsed.TotalMilliseconds;
            }
            double picker = Time(() => new HomeLayoutPicker());
            v2.Pages(work).ToList().ForEach(p => p.Page.Dispose());
            double m1 = Time(() => new ManualPage(v2)), d1 = Time(() => new DraftPage(v2)), r1 = Time(() => new RestorePage(v2));
            var w = Stopwatch.StartNew(); _ = v2.Next; double next = w.Elapsed.TotalMilliseconds;
            w.Restart(); _ = v2.RememberedFolder("backup"); double remembered = w.Elapsed.TotalMilliseconds;
            w.Restart(); _ = v2.DataRoot; double dataRoot = w.Elapsed.TotalMilliseconds;
            w.Restart(); _ = v2.FormerPlan; double former = w.Elapsed.TotalMilliseconds;
            Console.WriteLine($"SET-R01 warm pages: manual={m1:F0} draft={d1:F0} restore={r1:F0} ms; next={next:F0} remembered={remembered:F0} dataRoot={dataRoot:F0} former={former:F0} ms");
            double manual = Time(() => { v2.Pages(work); return new Control(); });
            double aboutCold = Time(() => new SettingsAbout(Modules(form), false));
            double aboutWarm = Time(() => new SettingsAbout(Modules(form), false));
            double pagesWarm = Time(() => { foreach (var (_, p) in v2.Pages(work)) p.Dispose(); return new Control(); });
            Console.WriteLine($"SET-R01 parts cold: layout-picker={picker:F0} v2-pages={manual:F0} about={aboutCold:F0} ms; " +
                $"warm: v2-pages={pagesWarm:F0} about={aboutWarm:F0} ms");
        }
        finally
        {
            form.Close();
            var limit = Stopwatch.StartNew();
            while (!form.IsDisposed && limit.Elapsed < TimeSpan.FromSeconds(30)) { Application.DoEvents(); Thread.Sleep(5); }
            composition.Tasks.Dispose();
        }
    }

    // SET-R02 to SET-R08 and SET-R10 over the production composition of an isolated root (KB of invented data): the numbered
    // manual backup and its one remaining file, the reasons of a refused folder, the units and the 14-day interval of the
    // automatic plan and their persistence, the two restore choices, the diagnostics tiles and bars, the one-line status
    // and readable changelog links; screenshots of every card in both themes, normal and narrow.
    private static void SetRLive()
    {
        Step("pure rules");
        Require(V2Live.Unsupported(@"\\server\share\x") is { } unc && unc.StartsWith("Síťové", StringComparison.Ordinal), "unc");
        // SET-RELEASE R03: a removable medium formatted NTFS is allowed; FAT/exFAT on it are refused with the reason.
        Require(V2Live.Unsupported(@"D:\Zalohy", _ => (DriveType.Removable, "NTFS")) is null, "usb ntfs");
        Require(V2Live.Unsupported(@"D:\Zalohy", _ => (DriveType.Removable, "exFAT")) is { } usb && usb.StartsWith("Výměnné médium", StringComparison.Ordinal) &&
            usb.Contains("exFAT", StringComparison.Ordinal), "usb exfat");
        Require(V2Live.Unsupported(@"D:\Zalohy", _ => (DriveType.Removable, "FAT32")) is not null, "usb fat32");
        Require(V2Live.Unsupported(@"D:\Zalohy", _ => (DriveType.CDRom, "")) is not null, "optical");
        Require(V2Live.Unsupported(@"D:\Zalohy", _ => (DriveType.Fixed, "exFAT")) is { } fat && fat.Contains("exFAT", StringComparison.Ordinal), "exfat");
        Require(V2Live.Unsupported(@"D:\Zalohy", _ => (DriveType.Network, "")) is { } net && net.Contains("není na místním disku", StringComparison.Ordinal), "network");
        Require(V2Live.Unsupported(@"D:\Zalohy", _ => (DriveType.Fixed, "NTFS")) is null, "fixed ntfs");
        Require(ChangelogCatalog.Readable("Viz [Provozní postupy](../../docs/RECOVERY_OPERATIONS.md) a [x](y z).") ==
            "Viz Provozní postupy a [x](y z).", "markdown link");
        Require(StatusText.Line("\r\n  Ruční záloha: Záloha vytvořena\nsoubor.rhbackup") == "Ruční záloha: Záloha vytvořena", "status line");

        var live = NewLive();
        RozcestnikIntegrationTests.CreateFile(live.Links);
        Seed(live, "SET-R", HubTheme.Dark);
        using var shell = new LiveShell(live);
        var v2 = shell.V2;
        var form = shell.Form;
        RunLive(live, form, shell.V2);
    }

    private static void RunLive(LiveRoot live, MainForm form, V2Live v2)
    {
        string shots = Path.Combine(Lab.Output, "set-r");
        Directory.CreateDirectory(shots);
        form.Location = new(40, 40);
        form.Size = new(1180, 780);
        WinForms();
        ShowSettingsMethod.Invoke(form, null);
        Application.DoEvents();
        WinForms();
        LiveTree(form).OfType<HubButton>().Single(b => b.Name == "SettingsSection4").PerformClick();
        Application.DoEvents();
        var tabs = LiveTree(form).OfType<TabControl>().Single(t => t.Name == "SettingsBackupTabs");
        T Get<T>(int tab, string name) where T : Control => LiveTree(tabs.TabPages[tab]).OfType<T>().Single(c => c.Name == name);
        void Settle(int ms = 400) { var w = Stopwatch.StartNew(); while (w.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(10); } WinForms(); }

        Step("SET-R02/R04/R08 manual backup");
        var manual = LiveTree(tabs.TabPages[0]).OfType<ManualPage>().Single();
        Require(new[] { "manualStep1", "manualStep2", "manualStep3" }.Select((n, i) => Get<SettingsCard>(0, n).Step == i + 1).All(x => x) &&
            Get<HubButton>(0, "publish").Primary && !Get<HubButton>(0, "openDestination").Visible, "three steps, one primary action");
        string custom = Path.Combine(live.Root, "Moje zálohy");
        Directory.CreateDirectory(custom);
        WinForms();
        Require(manual.ChooseFolder(custom), "custom folder");
        foreach (var box in LiveTree(manual).OfType<CheckBox>().Where(b => b.Tag is string))
            box.Checked = (string)box.Tag! == RadimHub.Backup.BackupComponentIds.Kalendar;
        string target = Path.Combine(custom, V2Live.FolderName);
        for (int run = 1; run <= 2; run++)
        {
            Clicked(manual.Export);
            string text = Get<Label>(0, "publication").Text;
            Require(text.StartsWith("Záloha vytvořena a její integrita ověřena", StringComparison.Ordinal) &&
                text.Contains("Umístění  •  " + target, StringComparison.Ordinal) && Get<HubButton>(0, "openDestination") is { Visible: true, Enabled: true } &&
                !((SettingsInfo)Get<Label>(0, "publication").Parent!).Warning, "export " + run + ": " + text);
        }
        string[] left = Directory.GetFiles(target).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray()!;
        Require(left.Length == 2 && left.All(f => f.EndsWith(".rhbackup", StringComparison.Ordinal)), "only the archives left: " + string.Join(",", left));
        Settle(1200);
        var task = LiveTree(form).OfType<Label>().Single(l => l.Name == "StatusTask");
        Require(task.Text.Contains('\n') && StatusText.Line(task.Text).StartsWith("Ruční záloha", StringComparison.Ordinal) &&
            task.Height <= 40, "status: " + task.Text.Replace("\n", " | ") + " h=" + task.Height);
        Require(!manual.ChooseFolder(@"\\localhost\c$\Temp") && ((SettingsInfo)Get<Label>(0, "publication").Parent!).Warning, "refusal is a warning");
        Clicked(manual.Export);
        var open = Get<HubButton>(0, "openDestination");
        Require(open.Visible && IsWindowVisible(open.Handle), "open destination is shown on screen");
        Shot(form, tabs, 0, shots, "manual-result");

        Step("SET-R06 restore lists and verifies the remaining archive");
        tabs.SelectedIndex = 2;
        Settle();
        var restore = LiveTree(tabs.TabPages[2]).OfType<RestorePage>().Single();
        Clicked(() => { restore.ChooseFolder(custom); return restore.Scanning; });
        var list = Get<ComboBox>(2, "archives");
        Require(list.Items.Count == 3 && list.Items.Cast<ArchiveEntry>().All(e => e.Valid), "three valid archives listed");
        list.SelectedIndex = 0;
        Clicked(restore.Verify);
        for (var wait = Stopwatch.StartNew(); !Get<Label>(2, "metadata").Text.StartsWith("Ověřený", StringComparison.Ordinal) &&
            wait.ElapsedMilliseconds < 15000;) Settle(100);
        Require(Get<Label>(2, "metadata").Text.StartsWith("Ověřený obsah V2", StringComparison.Ordinal) && Get<HubButton>(2, "preview").Primary,
            "verified: " + Get<Label>(2, "metadata").Text);
        var merge = Get<RadioButton>(2, "modeMerge");
        var replace = Get<RadioButton>(2, "modeReplace");
        Require(merge.Checked && Get<ComboBox>(2, "mode").SelectedIndex == 0 && Get<Label>(2, "replaceWarning").Text.Length == 0, "merge default");
        replace.Checked = true;
        Require(Get<ComboBox>(2, "mode").SelectedIndex == 1 && Get<Label>(2, "replaceWarning").Text.Length > 0 && !merge.Checked, "replace");
        merge.Checked = true;
        Require(Get<ComboBox>(2, "mode").SelectedIndex == 0 && Get<Label>(2, "replaceWarning").Text.Length == 0, "back to merge");
        Require(!Get<ComboBox>(2, "conflicts").Parent!.Visible && !Get<ComboBox>(2, "solution").Parent!.Visible, "no empty conflict rows");
        Require(new[] { "restoreStep1", "restoreStep2", "restoreStep3" }.Select((n, i) => Get<SettingsCard>(2, n).Step == i + 1).All(x => x), "restore steps");
        Shot(form, tabs, 2, shots, "restore-verified");

        Step("SET-R05 automatic plan units, 14 days and persistence");
        tabs.SelectedIndex = 1;
        Settle(800);
        var draft = LiveTree(tabs.TabPages[1]).OfType<DraftPage>().Single();
        var interval = Get<ComboBox>(1, "autoInterval");
        Require(interval.Items.Cast<string>().Contains("Každých 14 dní") && interval.Items[^1] is "Vlastní", "14 days offered");
        Require(!LiveTree(tabs.TabPages[1]).OfType<Label>().Any(l => l.Text.Contains("V1", StringComparison.Ordinal)), "no V1 text");
        Require(Get<HubButton>(1, "autoSave").Primary && Get<Label>(1, "autoStopNote").Text.Contains("nemažou", StringComparison.Ordinal), "save primary, stop note");
        interval.SelectedIndex = 5;
        Require(Get<TextBox>(1, "hours").Text == "336" && !Get<TextBox>(1, "autoIntervalValue").Parent!.Visible, "14 days = 336 h");
        interval.SelectedIndex = interval.Items.Count - 1;
        Require(Get<TextBox>(1, "autoIntervalValue").Parent!.Visible && Get<TextBox>(1, "autoIntervalValue").Text == "2" &&
            Get<ComboBox>(1, "autoIntervalUnit").SelectedIndex == 2, "336 h shown as 2 weeks");
        Get<ComboBox>(1, "autoIntervalUnit").SelectedIndex = 1;
        Require(Get<TextBox>(1, "hours").Text == "48" && interval.SelectedIndex == interval.Items.Count - 1, "2 days = 48 h, still Vlastní");
        Get<TextBox>(1, "autoIntervalValue").Text = "53";
        Get<ComboBox>(1, "autoIntervalUnit").SelectedIndex = 2;
        Require(Get<Label>(1, "feedback").Text.StartsWith("Interval musí být", StringComparison.Ordinal), "53 weeks refused: " + Get<Label>(1, "feedback").Text);
        Get<TextBox>(1, "autoIntervalValue").Text = "2";
        Get<ComboBox>(1, "autoIntervalUnit").SelectedIndex = 1;
        Get<TextBox>(1, "autoBudgetValue").Text = "2";
        Get<ComboBox>(1, "autoBudgetUnit").SelectedIndex = 1;
        Require(Get<TextBox>(1, "budget").Text == "2048", "2 GiB = 2048 MiB");
        Get<TextBox>(1, "autoBudgetValue").Text = "33";
        Require(Get<Label>(1, "feedback").Text.StartsWith("Limit prostoru musí být", StringComparison.Ordinal), "33 GiB refused");
        Get<TextBox>(1, "autoBudgetValue").Text = "2";
        Get<TextBox>(1, "count").Text = "5";
        Require(Get<Label>(1, "feedback").Text.Replace((char)160, (char)32).Contains("2 048 MiB = 2 GiB", StringComparison.Ordinal), "exact conversion: " + Get<Label>(1, "feedback").Text);
        Get<CheckBox>(1, "autoEnabled").Checked = true;
        Clicked(draft.SaveSettings);
        Require(v2.ReadPlan().Plan is { Enabled: true, Hours: 48, Count: 5, Bytes: 2L << 30 }, "saved 48 h, 5, 2 GiB: " + v2.ReadPlan().Plan);
        using (var fresh = new DraftPage(v2))
        {
            var wait = Stopwatch.StartNew();
            T F<T>(string name) where T : Control => LiveTree(fresh).OfType<T>().Single(c => c.Name == name);
            while (F<TextBox>("hours").Text != "48" && wait.ElapsedMilliseconds < 10000) { Application.DoEvents(); Thread.Sleep(10); }
            Require(F<ComboBox>("autoInterval").SelectedIndex == F<ComboBox>("autoInterval").Items.Count - 1 &&
                F<TextBox>("autoIntervalValue").Text == "2" && F<ComboBox>("autoIntervalUnit").SelectedIndex == 1 &&
                F<TextBox>("autoBudgetValue").Text == "2" && F<ComboBox>("autoBudgetUnit").SelectedIndex == 1 && F<TextBox>("count").Text == "5",
                "the saved plan reloads as 2 days and 2 GiB");
        }
        Require(Get<Label>(1, "autoStatus").Text.StartsWith("Zapnuto", StringComparison.Ordinal), "state: " + Get<Label>(1, "autoStatus").Text);

        Step("SET-R07 diagnostics");
        tabs.SelectedIndex = 3;
        Settle(1500);
        var tiles = LiveTree(tabs.TabPages[3]).OfType<MetricTiles>().Single();
        var bars = LiveTree(tabs.TabPages[3]).OfType<StorageBars>().Single();
        for (var wait = Stopwatch.StartNew(); bars.Groups.Count == 0 && wait.ElapsedMilliseconds < 15000;) Settle(100);
        Require(tiles.Items.Select(i => i.Title).SequenceEqual(["Doba běhu", "Paměť", "Probíhající úlohy", "Moduly"]) && tiles.Height > 0, "tiles");
        Require(bars.Groups.Any(g => g.Name == "Data modulů a nastavení" && g.Bytes > 0) && bars.Groups.Any(g => g.Name == "Zálohy V2"),
            "bars " + string.Join(",", bars.Groups));
        Require(Get<Label>(3, "SettingsRuntime").Text.Contains("Moduly", StringComparison.Ordinal), "runtime details kept");
        Require(Get<Label>(3, "SettingsDiagnostics").Text.EndsWith("Připraveno", StringComparison.Ordinal), "finished work is not shown as running");
        var before = bars.Groups.ToArray();
        _ = LiveTree(form).OfType<SettingsWorkspace>().Single().MeasureUsageAsync();
        Require(bars.Groups.SequenceEqual(before), "bars stay while measuring again");
        for (var wait = Stopwatch.StartNew(); wait.ElapsedMilliseconds < 1500;) Settle(100);

        Step("screenshots");
        foreach (var (theme, small) in new[] { (HubTheme.Dark, false), (HubTheme.Light, false), (HubTheme.Dark, true), (HubTheme.Light, true) })
        {
            WinForms();
            form.SetTheme(theme);
            form.Size = small ? form.MinimumSize : new(1180, 780);
            form.PerformLayout();
            for (int tab = 0; tab < 4; tab++) Shot(form, tabs, tab, shots, $"{theme}{(small ? "-min" : "")}-{tab + 1}");
        }
        Console.WriteLine("SET-R LIVE PASS shots=" + Directory.GetFiles(shots).Length + " " + shots);
    }

    // Klik v aplikaci běží v kontextu WinForms; Application.DoEvents v laboratoři ho vrací na obecný kontext,
    // pak by await pokračoval mimo vlákno UI a nativní okna by neodpovídala stavu ovládacích prvků.
    private static void Clicked(Func<Task> click)
    {
        Ui(async () =>
        {
            WinForms();
            await click();
            return true;
        });
        WinForms();
    }

    private static void WinForms()
    {
        if (SynchronizationContext.Current is not WindowsFormsSynchronizationContext)
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint handle);
}
