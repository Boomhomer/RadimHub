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
}
