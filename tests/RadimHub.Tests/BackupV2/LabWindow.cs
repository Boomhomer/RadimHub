using RadimHub.Shell.BackupV2;
using System.Drawing.Imaging;
using System.Security.Cryptography;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Shell.UI;

internal sealed class LabWindow : Form
{
    internal readonly FluentTabControl Tabs = new() { Dock = DockStyle.Fill, AccessibleName = "Nastavení záloh" };
    internal readonly ManualPage Manual;
    internal readonly RestorePage Restore;
    internal readonly DiagnosticsPage Diagnostics;
    internal readonly V2Context Lab;
    private readonly Label _activity = new() { AutoSize = true, Margin = new(12, 10, 8, 0) };
    private readonly HubButton _cancel;
    private readonly HubButton _theme;
    private HubTheme _current;
    internal LabWindow(V2Context lab)
    {
        Lab = lab ?? throw new ArgumentNullException(nameof(lab));
        Text = "RadimNexus  •  Nastavení záloh";
        Font = new Font("Segoe UI", 10);
        MinimumSize = new(690, 540);
        ClientSize = new(940, 810);
        AutoScaleMode = AutoScaleMode.Dpi;
        var banner = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new(8, 5, 8, 5) };
        _theme = SettingsPage.Action("theme", "Světlý motiv", () => Theme(_current == HubTheme.Dark ? HubTheme.Light : HubTheme.Dark));
        _cancel = SettingsPage.Action("cancel", "Zrušit operaci", lab.Work.Cancel);
        banner.Controls.AddRange([_activity, _theme, _cancel]);
        Controls.Add(Tabs);
        Controls.Add(banner);
        Manual = new(lab);
        Page("Ruční záloha", Manual);
        Page("Automatické zálohy", new DraftPage(lab));
        Restore = new(lab);
        Page("Obnova", Restore);
        Diagnostics = new(lab, Restore);
        Page("Diagnostika", Diagnostics);
        Tabs.Selecting += (_, e) => { if (lab.Work.Blocked && e.TabPageIndex != 3) e.Cancel = true; };
        Tabs.SelectedIndexChanged += (_, _) => { if (Tabs.SelectedIndex == 2) Restore.Reload(); };
        Tabs.Deselecting += (_, e) =>
        {
            if (lab.Work.Busy || Diagnostics.Reading) e.Cancel = true;
            else if (e.TabPage?.Controls[0] is LabPage page) page.LeavePage();
        };
        FormClosing += (_, e) => { if (lab.Work.Busy || Diagnostics.Reading) e.Cancel = true; };
        lab.Work.Changed += Status;
        Disposed += (_, _) => lab.Work.Changed -= Status;
        Status();
        Theme(HubTheme.Dark);
    }

    private void Page(string title, LabPage content)
    {
        var tab = new TabPage(title);
        content.Dock = DockStyle.Fill;
        tab.Controls.Add(content);
        Tabs.TabPages.Add(tab);
    }

    private void Status()
    {
        if (Lab.Work.Blocked && !Lab.Work.Busy && Tabs.SelectedIndex != 3) Tabs.SelectedIndex = 3;
        for (int i = 0; i < 3; i++) Tabs.TabPages[i].Enabled = !Lab.Work.Blocked;
        Tabs.Enabled = !Lab.Work.Busy;
        _cancel.Visible = Lab.Work.Busy;
        _activity.Text = "Testovací profil – V2 není aktivní pro běžná data" +
            (Diagnostics.Reading ? "  •  Čtu přehled…" : Lab.Work.Busy ? "  •  " + Lab.Work.Status : Lab.Work.Blocked ? "\n" + Lab.Work.Status : "");
    }

    internal void Theme(HubTheme theme)
    {
        _current = theme;
        _theme.Text = _theme.AccessibleName = theme == HubTheme.Dark ? "Světlý motiv" : "Tmavý motiv";
        SettingsPage.PaintTree(this, ShellPalette.For(theme));
        Invalidate(true);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool PrintWindow(nint hwnd, nint dc, int flags);

    internal void Shot(string state, int percent = 100)
    {
        Update();
        using var bitmap = new Bitmap(Width, Height);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            var dc = graphics.GetHdc();
            try { BackupLab.Require(PrintWindow(Handle, dc, 2), "PrintWindow"); }
            finally { graphics.ReleaseHdc(dc); }
        }
        var folder = Path.Combine(global::Lab.Output, "visual");
        RadimHub.Restore.RestoreGate.EnsurePrivateRoot(folder);
        using var guard = new PrivateBackupDirectory(folder);
        var name = $"{state}-{_current}-{percent}-{Guid.NewGuid():N}.png";
        using var stream = new FileStream(Path.Combine(folder, name), FileMode.CreateNew, FileAccess.ReadWrite);
        bitmap.Save(stream, ImageFormat.Png);
        stream.Position = 0;
        var hash = Convert.ToHexString(SHA256.HashData(stream));
        Console.WriteLine($"SHOT {name} {_current} dpi={DeviceDpi} scale={percent}% {Width}x{Height} {state} {hash}");
    }
}

internal static partial class BackupLab
{
    private static int Show(bool visual, int scale = 0)
    {
        using var lab = Lab.Create();
        SampleEvidence.Seed(lab);
        using var form = new LabWindow(lab);
        int result = 0;
        Console.WriteLine(lab.Root);
        if (visual) form.Shown += async (_, _) =>
        {
            try
            {
                if (scale == 0) await Visual(form);
                else if (scale < 0) await DiagnosticUi(form);
                else await Matrix(form, scale);
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); result = 1; }
            finally { form.Close(); }
        };
        Application.Run(form);
        return result;
    }

    internal static T Find<T>(Control parent, string name) where T : Control =>
        (T)parent.Controls.Find(name, true).Single();

    private static async Task Visual(LabWindow form)
    {
        await Task.Yield();
        string v1 = Path.Combine(form.Lab.Root, "v1-schedule.test");
        File.WriteAllText(v1, "V1");
        var stamp = File.GetLastWriteTimeUtc(v1);
        var page = form.Manual;
        form.Shot("manual");
        Find<HubButton>(page, "review").PerformClick();
        Require(Find<HubButton>(page, "approve").Enabled, "Synapse review");
        form.Shot("approval");
        Find<CheckBox>(page, BackupComponentIds.XmlFeedExplorer).Checked = false;
        Require(Find<ComboBox>(page, "scope").SelectedIndex == 2, "custom selection");
        form.Theme(HubTheme.Light);
        Find<HubButton>(page, "review").PerformClick();
        Find<CheckBox>(page, "saved").Checked = true;
        await page.Export();
        Require(form.Lab.Published.Count == 1, Find<Label>(page, "publication").Text);
        form.Shot("verified");
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(form.Lab.Calendar)!, "workspace.json"), "invalid");
        Find<HubButton>(page, "review").PerformClick();
        Find<CheckBox>(page, "saved").Checked = true;
        await page.Export();
        Require(Find<Label>(page, "publication").Text.Contains("neúplná"), "CAL-R07");
        form.Theme(HubTheme.Dark);
        form.Shot("incomplete");
        File.WriteAllText(form.Lab.Next, "sentinel");
        Find<HubButton>(page, "review").PerformClick();
        Find<CheckBox>(page, "saved").Checked = true;
        await page.Export();
        form.Shot("collision");
        form.Tabs.SelectedIndex = 1;
        var draft = form.Tabs.SelectedTab!;
        await Task.Yield();
        form.Shot("draft");
        var preset = Find<ComboBox>(draft, "preset");
        preset.SelectedIndex = 2;
        var hours = Find<TextBox>(draft, "hours");
        hours.Text = "48";
        form.Size = form.MinimumSize;
        var sentinel = Path.Combine(form.Lab.Root, "v1.test");
        File.WriteAllText(sentinel, "V1");
        var snapshot = Fingerprint(form.Lab.Root);
        form.Theme(HubTheme.Light);
        Require(preset.SelectedIndex == 2 && hours.Text == "48" && Fingerprint(form.Lab.Root) == snapshot, "theme");
        form.Shot("custom");
        var feedback = Find<Label>(draft, "feedback");
        ((ScrollableControl)feedback.Parent!.Parent!).AutoScrollPosition = new(0, 10000);
        form.Shot("inventory");
        form.ClientSize = new(960, 910);
        form.Tabs.SelectedIndex = 2;
        var restore = form.Restore;
        await Task.Yield();
        await Task.WhenAll(restore.Verify(), restore.Verify());
        Require(Find<Label>(restore, "metadata").Text.Contains("neúplný"), "R07 preview");
        await restore.Preview(false);
        Require(Find<ComboBox>(restore, "conflicts").Items.Count > 0, Find<Label>(restore, "restoreStatus").Text);
        ScrollEnd(restore);
        form.Shot("conflict");
        Find<ComboBox>(restore, "solution").SelectedIndex = 1;
        await restore.Resolve();
        Require(Find<Label>(restore, "plan").Text.Contains("Sloučení"), Find<Label>(restore, "restoreStatus").Text);
        form.Shot("resolved");
        Require(!Find<CheckBox>(restore, "confirm").Visible, "unsupported target");
        Find<CheckBox>(restore, "restore" + BackupComponentIds.ImageConverter).Checked = false;
        Find<CheckBox>(restore, "restore" + BackupComponentIds.Rozcestnik).Checked = false;
        Find<ComboBox>(restore, "mode").SelectedIndex = 1;
        Require(Find<Label>(restore, "plan").Text == "", "stale");
        Find<CheckBox>(restore, "locked").Checked = true;
        await restore.Preview(false);
        Require(Find<HubButton>(restore, "omit").Visible, Find<Label>(restore, "restoreStatus").Text);
        form.Theme(HubTheme.Dark);
        ScrollEnd(restore);
        form.Shot("refused");
        await restore.Preview(true);
        Require(Find<Label>(restore, "plan").Text.Contains("nezmění"), Find<Label>(restore, "restoreStatus").Text);
        ScrollEnd(restore);
        form.Shot("omitted");
        Require(Find<CheckBox>(restore, "confirm").Visible, "confirmation missing");
        Require(!Find<HubButton>(restore, "apply").Enabled, "implicit confirmation");
        Find<CheckBox>(restore, "confirm").Checked = true;
        Find<ComboBox>(restore, "mode").SelectedIndex = 0;
        Require(!Find<HubButton>(restore, "apply").Visible, "stale confirmation");
        form.Shot("stale");
        Find<ComboBox>(restore, "mode").SelectedIndex = 1;
        await restore.Preview(false);
        await restore.Preview(true);
        Require(!Find<CheckBox>(restore, "confirm").Checked, "confirmation reused");
        Find<CheckBox>(restore, "confirm").Checked = true;
        ScrollEnd(restore);
        form.Shot("confirmed");
        await Task.WhenAll(restore.ApplyPlan(), restore.ApplyPlan());
        var outcome = Find<Label>(restore, "restoreStatus").Text;
        Require(outcome.Contains("neúplná"), outcome);
        form.Shot("committed");
        form.Tabs.SelectedIndex = 3;
        string afterCommit = Audit(form.Lab.Root);
        await form.Diagnostics.ReadAsync();
        Require(Find<Label>(form.Diagnostics, "inventory").Text.Contains("V2  ·  1"), "terminal evidence");
        Require(Audit(form.Lab.Root) == afterCommit, "diagnostics changed data");
        form.Shot("terminal");
        Require(Find<Label>(form.Diagnostics, "space").Text.Contains("nutné rozhodnutí"), "copy state");
        ScrollEnd(form.Diagnostics);
        form.Shot("samples");
        var jobs = Find<Label>(form.Diagnostics, "jobs").Text;
        Require(jobs.Contains("neúplná") && jobs.Contains("Připravuji náhled"), "domain result");
        Require(File.ReadAllText(v1) == "V1" && File.GetLastWriteTimeUtc(v1) == stamp, "V1 sentinel");
        form.Tabs.SelectedIndex = 0;
        Require(Find<Label>(form.Diagnostics, "jobs").Text == "", "stale jobs");
        Require(Find<Label>(restore, "plan").Text.Length == 0, "leave invalidates");
    }

    private static void ScrollEnd(LabPage page) =>
        ((ScrollableControl)page.Controls[0]).AutoScrollPosition = new(0, 10000);

    private static string Fingerprint(string root) => string.Join("|", Directory.GetFiles(root, "*", SearchOption.AllDirectories)
        .Order().Select(f =>
        {
            using var input = File.OpenRead(f);
            return f + File.GetLastWriteTimeUtc(f).Ticks + Convert.ToHexString(SHA256.HashData(input));
        }));
}
