using System.Drawing.Imaging;
using System.Reflection;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.Memoir.Data;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Restore;
using RadimHub.Shell;
using RadimHub.Shell.BackupV2;
using RadimHub.Shell.UI;

internal static partial class RadimNexusTests
{
    private static void TrayNavigation(string? screenshots)
    {
        foreach (bool dark in new[] { false, true })
        {
            using var shell = new HomeShell(new(), dark, dark ? new Size(900, 640) : new Size(1280, 860));
            var form = shell.Form;
            var icon = form.TrayIcon;
            var menu = icon.ContextMenuStrip!;
            Check(icon.Visible && icon.Icon != null && menu.Items.Count == 5, "Tray missing");
            if (screenshots != null)
            {
                Directory.CreateDirectory(screenshots);
                menu.Show(form, new Point(120, 120)); UiEvents();
                using var shot = new Bitmap(menu.Width, menu.Height);
                menu.DrawToBitmap(shot, menu.ClientRectangle);
                shot.Save(Path.Combine(screenshots, dark ? "menu-dark.png" : "menu-light.png"), ImageFormat.Png);
                menu.Close();
            }
            form.OpenModule("Rozcestnik"); UiEvents();
            var screen = Descendants(form).OfType<Rozcestnik.Form1>().Single();
            var localIcon = (NotifyIcon)typeof(Rozcestnik.Form1).GetField("_trayIcon", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(screen)!;
            Check(!localIcon.Visible, "Second tray icon");
            form.WindowState = FormWindowState.Minimized; UiEvents();
            Check(form.Visible, "Pathfinder intercepted minimize");
            menu.Items[0].PerformClick(); UiEvents();
            Check(form.Visible && form.WindowState == FormWindowState.Normal, "Normal restore");
            form.WindowState = FormWindowState.Maximized; UiEvents();
            form.WindowState = FormWindowState.Minimized; UiEvents();
            form.Hide();
            typeof(NotifyIcon).GetMethod("OnMouseDoubleClick", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(icon, [new MouseEventArgs(MouseButtons.Left, 2, 0, 0, 0)]);
            UiEvents();
            Check(form.Visible && form.WindowState == FormWindowState.Maximized, "Double click restore");
            menu.Items[2].PerformClick(); UiEvents();
            Check(form.ActiveView == HubHeader.SettingsId, "Settings");
            form.Hide();
            SendMessage(screen.Handle, Rozcestnik.GlobalHotKey.MessageId, Rozcestnik.GlobalHotKey.Identifier, 0);
            UiEvents();
            Check(form.Visible && form.ActiveView == "Rozcestnik" && screen.ContainsFocus, "Pathfinder hotkey");
            bool details = false;
            form.BeginInvoke(() =>
            {
                var dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Modal);
                details = dialog != null && Descendants(dialog).Any(c => c.Name == "StatusDetailsText");
                dialog?.Close();
            });
            menu.Items[1].PerformClick();
            Check(details, "Task details");
            menu.Items[4].PerformClick();
            Pump(() => form.IsDisposed);
            Check(menu.IsDisposed && !icon.Visible, "Tray not disposed");
        }
    }

    // Existing published Shell hook, isolated profile seeded with Close=true and the default layout.
    internal static void TrayRestart(MainForm form, V2Live v2, HubPaths paths, bool successor)
    {
        var home = Descendants(form).OfType<HubHome>().Single();
        Check(ShellTransfer.ReadSettings(paths)?.Tray?.Close == true && home.Mode == HomeLayoutKind.ClassicGrid,
            "Expected restored Classic Grid with close-to-tray");
        if (successor)
        {
            form.Close();
            Check(!form.Visible && !form.IsDisposed, "Successor did not hide");
            form.TrayIcon.ContextMenuStrip!.Items[4].PerformClick();
            return;
        }

        var review = v2.InspectSelection([BackupComponentIds.Shell]);
        Check(Pooled(() => v2.Publish(review, false, null)).State == V2PublicationState.Verified, "Publish");
        form.OpenModule(HubHeader.SettingsId);
        ((HubButton)form.Controls.Find("SettingsSection4", true).Single()).PerformClick();
        form.ChangeSettingsLayout(HomeLayoutKind.ApplicationDock);
        Check(ShellTransfer.ReadSettings(paths)?.HomeLayout == HomeLayouts.ApplicationDock, "Layout change not saved");
        Pooled(() => v2.Verify(review.File, CancellationToken.None));
        var plan = Pooled(() => v2.Preview(review.File, [BackupComponentIds.Shell], RestoreMode.Replace, false, []));
        try
        {
            var result = OnUi(() => v2.ApplyAsync(plan, plan.ConfirmationHash, CancellationToken.None));
            Check(result.Transaction.Outcome == RestoreOutcome.Committed, "Restore");
        }
        finally { Pooled(async () => { await plan.DisposeAsync(); return 0; }); }
        Check(OnUi(() => v2.RestartAsync()), "Controlled restart");
    }

    private static void TrayBehavior(string? screenshots)
    {
        using var context = new UiContext();
        using var temp = new TestDirectory();
        var paths = new HubPaths(Path.Combine(temp.Root, "hub"));
        string links = Path.Combine(temp.Root, "links.json");
        RozcestnikIntegrationTests.CreateFile(links);
        var notes = new MemoirStore(paths.ModuleDirectory(BackupComponentIds.Memoir));
        notes.Load();
        Check(notes.Save(PinnedShotDocument(), out string? error), "Seed " + error);
        string file = Path.Combine(paths.ShellDirectory, ShellSettingsStore.FileName);
        Directory.CreateDirectory(paths.ShellDirectory);
        File.WriteAllBytes(file, ShellSettingsStore.Serialize(new() { Appearance = new(Notes: true) }));
        var firstCheck = ShellBackupScheduler.FirstCheck;
        ShellBackupScheduler.FirstCheck = TimeSpan.FromHours(1);
        var composition = ShellComposition.Start(paths, links);
        MainForm form = composition.CreateShell(new RozcestnikModule(composition.Lifecycle.EnterWriter, links));
        string? value = null;
        bool deny = false;
        var startup = new LoginStartup(@"C:\Test App\RadimHub.Shell.exe", () => value,
            command => value = deny ? throw new UnauthorizedAccessException("Test") : command);
        form.LoginStartup = startup;
        Control Find(string name) => form.Controls.Find(name, true).Single();
        void Toggle(string name)
        {
            typeof(CheckBox).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(Find(name), [EventArgs.Empty]);
            UiEvents();
        }
        void General()
        {
            form.TrayIcon.ContextMenuStrip!.Items[2].PerformClick(); UiEvents();
            Check(((HubButton)Find("SettingsSection1")).Primary, "Default page");
            ((HubButton)Find("SettingsSection0")).PerformClick(); UiEvents();
        }
        void Shot(string name)
        {
            if (screenshots is null) return;
            Directory.CreateDirectory(screenshots);
            using Bitmap shot = Capture(form);
            shot.Save(Path.Combine(screenshots, name + ".png"), ImageFormat.Png);
        }
        try
        {
            form.Show(); UiEvents();
            General();
            Check(new[] { "TrayMinimize", "TrayClose", "TrayHidden", "TrayStartup" }.All(n =>
                Find(n) is CheckBox { Visible: true, Checked: false, Enabled: true }), "Defaults");
            Shot("general-dark");
            Toggle("TrayStartup");
            Check(value == "\"C:\\Test App\\RadimHub.Shell.exe\"", "Quoted path");
            Toggle("TrayStartup");
            Check(value is null, "Removal");
            deny = true;
            Toggle("TrayStartup");
            Check(!((CheckBox)Find("TrayStartup")).Checked && Find("TrayStartupStatus").Text.Contains("Test"), "Write failure");
            value = "foreign";
            try { startup.Enabled = false; throw new Exception("Removed foreign command"); }
            catch (IOException) { Check(value == "foreign", "Foreign command changed"); }
            value = null;
            deny = false;
            Toggle("TrayClose");
            form.WindowState = FormWindowState.Minimized; UiEvents();
            Check(form.Visible, "Close setting intercepted minimize");
            form.RestoreWindow();
            Toggle("TrayMinimize");
            Toggle("TrayHidden");
            Check(ShellTransfer.Capture(paths).Window.Tray == new TraySettings(true, true, true), "Persistence");
            form.OpenModule("Kalendar"); form.OpenModule("Rozcestnik"); form.OpenModule("Memoir");
            UiEvents();
            var header = Descendants(form).OfType<HubHeader>().Single();
            var tabs = header.TabOrder.ToArray();
            Check(tabs.Length == 4, "Open tabs");
            form.WindowState = FormWindowState.Maximized; UiEvents();
            form.WindowState = FormWindowState.Minimized; UiEvents();
            Check(!form.Visible, "Minimize");
            form.RestoreWindow(); UiEvents();
            Check(form.WindowState == FormWindowState.Maximized && form.ActiveView == "Memoir", "Restore");
            form.WindowState = FormWindowState.Normal;
            form.ShowHome(); UiEvents();
            var home = Descendants(form).OfType<HubHome>().Single();
            Check(home.PlannedCards.All(c => c.Size == home.Cards[0].Size), "ST-00");
            var editor = home.Board!.Blocks[0].Editor;
            Type(editor, " ST-B");
            form.Close(); UiEvents();
            Check(!form.Visible && !form.IsDisposed && header.TabOrder.SequenceEqual(tabs), "Close hid tabs");
            string notesFile = MemoirTransfer.FilePath(paths.ModuleDirectory(BackupComponentIds.Memoir));
            Pump(() => File.ReadAllText(notesFile).Contains("ST-B"));
            form.RestoreWindow(); UiEvents();
            Check(editor.Visible && editor.Text.EndsWith("ST-B") && header.TabOrder.SequenceEqual(tabs), "Edit lost");
            var v2 = composition.V2!;
            var empty = v2.ReadManaged(CancellationToken.None);
            Pooled(() => v2.ExecuteManaged(new(ManagedAction.Initialize, 0, Seal: empty.Seal), CancellationToken.None));
            var draft = DraftPage.Draft(v2.Engine.Registry, ManagedMode.Configuration, [BackupComponentIds.Shell], "24", "10", "1024", false)
                with { Enabled = true };
            long revision = v2.ReadManaged(CancellationToken.None).Index!.Revision;
            Pooled(() => v2.ExecuteManaged(new(ManagedAction.Save, revision, draft.Id, Draft: draft), CancellationToken.None));
            var review = v2.InspectSelection([BackupComponentIds.Shell]);
            Check(Pooled(() => v2.Publish(review, false, null)).State == V2PublicationState.Verified, "Publish");
            form.OpenModule(HubHeader.SettingsId); UiEvents();
            Toggle("TrayMinimize"); Toggle("TrayHidden");
            form.SetTheme(RadimHub.Contracts.HubTheme.Light);
            form.Size = new(900, 640); UiEvents();
            Shot("general-light");
            Check(ShellTransfer.Capture(paths).Window.Tray == new TraySettings(Close: true), "Local change");
            Pooled(() => v2.Verify(review.File, CancellationToken.None));
            var plan = Pooled(() => v2.Preview(review.File, [BackupComponentIds.Shell], RestoreMode.Replace, false, []));
            var result = OnUi(() => v2.ApplyAsync(plan, plan.ConfirmationHash, CancellationToken.None));
            Check(result.Transaction.Outcome == RestoreOutcome.Committed, "Restore");
            Pooled(async () => { await plan.DisposeAsync(); return 0; });
            Check(OnUi(() => v2.RestartAsync()), "Controlled restart");
            Pump(() => form.IsDisposed);
            Check(ShellTransfer.Capture(paths).Window.Tray == new TraySettings(true, true, true) && value is null, "Portable settings");
            ShellBackupScheduler.FirstCheck = TimeSpan.FromMilliseconds(250);
            var next = ShellComposition.Start(paths, links);
            form = next.CreateShell(new RozcestnikModule(next.Lifecycle.EnterWriter, links));
            form.LoginStartup = startup;
            bool tick = false;
            next.Scheduler!.Changed += () => tick = true;
            form.Show(); UiEvents();
            Check(!form.Visible && form.TrayIcon.Visible && form.IsHandleCreated, "Hidden start");
            Pump(() => tick);
            Check(next.V2!.ReadManaged(CancellationToken.None).Index!.Backups is [{ Complete: true }] && !form.Visible, "Hidden automatic backup");
            form.TrayIcon.ContextMenuStrip!.Items[0].PerformClick(); UiEvents();
            Check(form.Visible && value is null, "Hidden restore");
            form.Close(); UiEvents();
            Check(!form.Visible, "Close after restart");
            form.TrayIcon.ContextMenuStrip.Items[4].PerformClick();
            Pump(() => form.IsDisposed);
        }
        finally
        {
            ShellBackupScheduler.FirstCheck = firstCheck;
            if (!form.IsDisposed) { form.TrayIcon.ContextMenuStrip!.Items[4].PerformClick(); Pump(() => form.IsDisposed); }
        }
    }
}
