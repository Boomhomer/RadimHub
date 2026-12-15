using System.Diagnostics;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Shell;
using RadimHub.Shell.BackupV2;
using RadimHub.Shell.UI;
using static RadimHub.Backup.BackupComponentIds;

// SET-C: the four cards of Settings › Zálohování a údržba over the production composition of an isolated data root (KB of
// invented data): a manual backup into a custom folder, the restore list of that folder with the automatic load and check,
// the one-button save of the automatic plan and the diagnostics card; screenshots of every card in both themes and sizes.
internal static partial class BackupLab
{
    private static void SetCLive()
    {
        var live = NewLive();
        RozcestnikIntegrationTests.CreateFile(live.Links);
        Seed(live, "SET-C", HubTheme.Dark);
        using var shell = new LiveShell(live);
        var v2 = shell.V2;
        var form = shell.Form;
        string shots = Path.Combine(Lab.Output, "set-c");
        Directory.CreateDirectory(shots);
        form.Location = new(40, 40);
        form.Size = new(1180, 780);
        typeof(MainForm).GetMethod("ShowSettings", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(form, null);
        Application.DoEvents();
        LiveTree(form).OfType<HubButton>().Single(b => b.Name == "SettingsSection4").PerformClick();
        Application.DoEvents();
        var tabs = LiveTree(form).OfType<TabControl>().Single(t => t.Name == "SettingsBackupTabs");
        T Get<T>(int tab, string name) where T : Control => LiveTree(tabs.TabPages[tab]).OfType<T>().Single(c => c.Name == name);
        void Settle(int ms = 400) { var w = Stopwatch.StartNew(); while (w.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(10); } }

        Step("manual into a custom folder");
        var manual = LiveTree(tabs.TabPages[0]).OfType<ManualPage>().Single();
        string custom = Path.Combine(live.Root, "Moje zálohy");
        Directory.CreateDirectory(custom);
        Require(!manual.ChooseFolder(@"\\localhost\c$\Temp") && v2.Destination is null, "network folder refused");
        Require(manual.ChooseFolder(custom) && v2.RememberedFolder("backup") == custom, "custom folder chosen and remembered");
        foreach (var box in LiveTree(manual).OfType<CheckBox>().Where(b => b.Tag is string))
            box.Checked = (string)box.Tag! == Kalendar;
        Require(Get<Label>(0, "sameDisk").Text.Contains("stejném disku", StringComparison.Ordinal), "same disk warning");
        Require(Get<Label>(0, "synapseWarning").Text == "", "Synapse warning only with Synapse");
        string target = Path.Combine(custom, V2Live.FolderName);
        for (int run = 1; run <= 2; run++)
        {
            Ui(async () => { await manual.Export(); return true; });
            string text = Get<Label>(0, "publication").Text;
            Require(text.StartsWith("Záloha vytvořena a její integrita ověřena", StringComparison.Ordinal) &&
                text.Contains("Umístění  •  " + target, StringComparison.Ordinal) && Get<HubButton>(0, "openDestination").Enabled, "export " + run + ": " + text);
        }
        var made = Directory.GetFiles(target, "*.rhbackup").Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray();
        Require(made.Length == 2 && made[0]!.EndsWith("-001.rhbackup", StringComparison.Ordinal) && made[1]!.EndsWith("-002.rhbackup", StringComparison.Ordinal) &&
            new DirectoryInfo(target).GetAccessControl().AreAccessRulesProtected &&
            (!Directory.Exists(v2.Archives) || Directory.GetFiles(v2.Archives, "*.rhbackup").Length == 0), "unique names in the private subfolder: " + string.Join(",", made));
        File.WriteAllText(Path.Combine(custom, "poskozena.rhbackup"), "not a zip");
        Shot(form, tabs, 0, shots, "manual-result");

        Step("restore from the folder");
        tabs.SelectedIndex = 2;
        Settle();
        var restore = LiveTree(tabs.TabPages[2]).OfType<RestorePage>().Single();
        restore.ChooseFolder(custom);
        Ui(async () => { await restore.Scanning; return true; });
        var list = Get<ComboBox>(2, "archives");
        var entries = list.Items.Cast<ArchiveEntry>().ToArray();
        Require(entries.Length == 3 && entries[0].Valid && entries[1].Valid && !entries[2].Valid && entries[0].Created >= entries[1].Created &&
            entries[0].ToString().Contains("ruční", StringComparison.Ordinal) && entries[2].ToString().Contains("neplatný", StringComparison.Ordinal) &&
            list.SelectedIndex == -1, "list " + string.Join(" | ", entries.Select(e => e.ToString())));
        string listed = string.Join(",", Directory.GetFiles(target).Select(Path.GetFileName));
        list.SelectedIndex = 0;
        Ui(async () => { await restore.Verify(); return true; });
        string metadata = Get<Label>(2, "metadata").Text;
        Require(metadata.StartsWith("Ověřený obsah V2", StringComparison.Ordinal) && metadata.Contains("ruční záloha", StringComparison.Ordinal) &&
            metadata.Contains("Velikost", StringComparison.Ordinal) && Get<CheckBox>(2, "restore" + Kalendar).Checked &&
            Get<HubButton>(2, "preview").Enabled, "verified cal=" + Get<CheckBox>(2, "restore" + Kalendar).Checked + " preview=" +
            Get<HubButton>(2, "preview").Enabled + " status=" + Get<Label>(2, "restoreStatus").Text + " " + metadata);
        int copies = Directory.GetFiles(v2.Archives, "*.rhbackup").Length;
        list.SelectedIndex = 1;
        list.SelectedIndex = 0;
        Ui(async () => { await restore.Verify(); return true; });
        Require(copies == 1 && Directory.GetFiles(v2.Archives, "*.rhbackup").Length == 1 &&
            string.Join(",", Directory.GetFiles(target).Select(Path.GetFileName)) == listed, "one protective copy, source untouched");
        list.SelectedIndex = 2;
        Ui(async () => { await restore.Verify(); return true; });
        Require(!Get<HubButton>(2, "preview").Enabled && Directory.GetFiles(v2.Archives, "*.rhbackup").Length == 1, "invalid archive refused");
        list.SelectedIndex = 0;
        Ui(async () => { await restore.Verify(); return true; });
        Shot(form, tabs, 2, shots, "restore-verified");

        Step("automatic backups, one save");
        tabs.SelectedIndex = 1;
        Settle(800);
        var draft = LiveTree(tabs.TabPages[1]).OfType<DraftPage>().Single();
        Require(Get<Label>(1, "autoStatus").Text.StartsWith("Vypnuto", StringComparison.Ordinal) && !Directory.Exists(v2.Managed), "off by default");
        Get<ComboBox>(1, "preset").SelectedIndex = 0;
        Get<ComboBox>(1, "autoInterval").SelectedIndex = 3;
        Require(Get<TextBox>(1, "hours").Text == "72", "interval preset");
        Get<CheckBox>(1, "autoEnabled").Checked = true;
        Ui(async () => { await draft.SaveSettings(); return true; });
        var saved = v2.ReadPlan();
        Require(saved.Plan is { Enabled: true, Hours: 72, Count: 10 } && saved.Text.StartsWith("Zapnuto", StringComparison.Ordinal) &&
            Get<Label>(1, "autoResult").Text.StartsWith("Nastavení uloženo", StringComparison.Ordinal), "enabled " + Get<Label>(1, "autoResult").Text + " | " + Get<ComboBox>(1, "preset").SelectedIndex + " " +
            Get<TextBox>(1, "hours").Text + "/" + Get<TextBox>(1, "count").Text + "/" + Get<TextBox>(1, "budget").Text + " " +
            string.Join(",", LiveTree(draft).OfType<CheckBox>().Where(b => b.Checked).Select(b => b.Name)) + " " + Get<Label>(1, "feedback").Text);
        Get<CheckBox>(1, "autoEnabled").Checked = false;
        Ui(async () => { await draft.SaveSettings(); return true; });
        saved = v2.ReadPlan();
        Require(saved.Plan is { Enabled: false } && saved.Plans == 1 && saved.Text.StartsWith("Vypnuto", StringComparison.Ordinal), "disabled " + saved.Text);
        Get<CheckBox>(1, "autoEnabled").Checked = true;
        Ui(async () => { await draft.SaveSettings(); return true; });
        Require(v2.ReadPlan().Plan is { Enabled: true } && v2.ReadPlan().Plans == 1, "re-enabled, one plan");

        Step("diagnostics and storage");
        tabs.SelectedIndex = 3;
        Settle(1500);
        var workspace = LiveTree(form).OfType<SettingsWorkspace>().Single();
        string runtime = Get<Label>(3, "SettingsRuntime").Text, usage = Get<Label>(3, "SettingsStorageUsage").Text;
        Require(runtime.Contains("Paměť", StringComparison.Ordinal) && runtime.Contains("Moduly", StringComparison.Ordinal) &&
            usage.Contains("Data modulů a nastavení", StringComparison.Ordinal) && Get<Label>(3, "SettingsDataFolder").Text.Contains(live.Paths.Root, StringComparison.Ordinal),
            "diagnostics " + runtime + " / " + usage);
        string copied = workspace.DiagnosticsText();
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Require(!copied.Contains(Environment.UserName, StringComparison.OrdinalIgnoreCase) &&
            (profile.Length == 0 || !copied.Contains(profile, StringComparison.OrdinalIgnoreCase)) &&
            SettingsWorkspace.Sanitize(Path.Combine(profile, "x")).StartsWith("%USERPROFILE%", StringComparison.Ordinal), "sanitized");

        Step("screenshots");
        foreach (var (theme, small) in new[] { (HubTheme.Dark, false), (HubTheme.Light, false), (HubTheme.Dark, true), (HubTheme.Light, true) })
        {
            form.SetTheme(theme);
            form.Size = small ? form.MinimumSize : new(1180, 780);
            form.PerformLayout();
            for (int tab = 0; tab < 4; tab++) Shot(form, tabs, tab, shots, $"{theme}{(small ? "-min" : "")}-{tab + 1}");
        }
        Console.WriteLine("SET-C LIVE PASS shots=" + Directory.GetFiles(shots).Length + " " + shots);
    }

    private static void Shot(MainForm form, TabControl tabs, int tab, string shots, string name)
    {
        tabs.SelectedIndex = tab;
        var w = Stopwatch.StartNew();
        while (w.ElapsedMilliseconds < 500) { Application.DoEvents(); Thread.Sleep(10); }
        ShellUiTests.Capture(form, Path.Combine(shots, name + ".png"));
        var scroll = LiveTree(tabs.TabPages[tab]).OfType<ScrollableControl>().FirstOrDefault(c => c.AutoScroll && c.VerticalScroll.Visible);
        if (scroll is null) return;
        scroll.AutoScrollPosition = new Point(0, scroll.DisplayRectangle.Height);
        Application.DoEvents();
        ShellUiTests.Capture(form, Path.Combine(shots, name + "-bottom.png"));
        scroll.AutoScrollPosition = Point.Empty;
    }
}
