using RadimHub.Shell.BackupV2;
using System.Drawing.Imaging;
using System.Security.Cryptography;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Shell.UI;

// The screenshot helper stays in the test host: the Shell window has no capture or export of its own.
internal static class LabShots
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool PrintWindow(nint hwnd, nint dc, int flags);

    // SPB-V2-08: the same state in both themes (the CLOSE states were captured in Dark only). The theme switch changes no data.
    internal static void ShotThemes(this V2Window form, string state)
    {
        var current = form.CurrentTheme;
        form.Shot(state);
        form.Theme(current == HubTheme.Dark ? HubTheme.Light : HubTheme.Dark);
        form.Shot(state);
        form.Theme(current);
    }

    internal static void Shot(this V2Window form, string state, int percent = 100)
    {
        form.Update();
        using var bitmap = new Bitmap(form.Width, form.Height);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            var dc = graphics.GetHdc();
            try { BackupLab.Require(PrintWindow(form.Handle, dc, 2), "PrintWindow"); }
            finally { graphics.ReleaseHdc(dc); }
        }
        var folder = Path.Combine(Lab.Output, "visual");
        RadimHub.Restore.RestoreGate.EnsurePrivateRoot(folder);
        using var guard = new PrivateBackupDirectory(folder);
        var name = $"{state}-{form.CurrentTheme}-{percent}-{Guid.NewGuid():N}.png";
        using var stream = new FileStream(Path.Combine(folder, name), FileMode.CreateNew, FileAccess.ReadWrite);
        bitmap.Save(stream, ImageFormat.Png);
        stream.Position = 0;
        var hash = Convert.ToHexString(SHA256.HashData(stream));
        Console.WriteLine($"SHOT {name} {form.CurrentTheme} dpi={form.DeviceDpi} scale={percent}% {form.Width}x{form.Height} {state} {hash}");
    }
}

internal static partial class BackupLab
{
    private static int Show(bool visual, int scale = 0)
    {
        using var lab = Lab.Create();
        SampleEvidence.Seed(lab);
        using var form = new V2Window(lab);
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

    private static async Task Visual(V2Window form)
    {
        await Task.Yield();
        string v1 = Path.Combine(form.Context.Root, "v1-schedule.test");
        File.WriteAllText(v1, "V1");
        var stamp = File.GetLastWriteTimeUtc(v1);
        var page = form.Manual;
        form.Shot("manual");
        // SPB-V2-CLEANUP-00: one action; the only control besides the selection, no permanent Calendar checkbox.
        Require(page.Controls.Find("review", true).Length == 0 && page.Controls.Find("approve", true).Length == 0 &&
            page.Controls.Find("saved", true).Length == 0 && Find<HubButton>(page, "publish").Enabled, "single action");
        // Selecting Synapse is the consent (user decision): its free text is backed up without a question.
        string? asked = null;
        page.Confirm = (_, caption) => { asked = caption; return false; };
        Require(Find<Label>(page, "synapseWarning").Text.Contains("Výběrem Synapse souhlasíte"), "Synapse consent note");
        await page.Export();
        Require(asked == null && form.Context.Published.Count == 1, "Synapse export: " + Find<Label>(page, "publication").Text);
        form.Shot("approval");
        Find<CheckBox>(page, BackupComponentIds.XmlFeedExplorer).Checked = false;
        Require(Find<ComboBox>(page, "scope").SelectedIndex == 2, "custom selection");
        // A Calendar draft asks only when it exists; continuing without it is the user's decision, a refusal writes nothing.
        form.Context.CalendarDraft = () => true;
        await page.Export();
        Require(asked == "Rozepsaná poznámka Calendaru" && form.Context.Published.Count == 1, "Calendar draft refusal");
        asked = null;
        form.Context.CalendarDraft = null;
        form.Theme(HubTheme.Light);
        await page.Export();
        Require(asked == null && form.Context.Published.Count == 2, Find<Label>(page, "publication").Text);
        Require(Find<Label>(page, "publication").Text.StartsWith("Záloha vytvořena a její integrita ověřena", StringComparison.Ordinal),
            Find<Label>(page, "publication").Text);
        form.Shot("verified");
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(form.Context.Calendar)!, "workspace.json"), "invalid");
        await page.Export();
        Require(Find<Label>(page, "publication").Text.Contains("neúplná"), "CAL-R07");
        form.Theme(HubTheme.Dark);
        form.Shot("incomplete");
        string occupied = form.Context.Next;
        File.WriteAllText(occupied, "sentinel");
        await page.Export();
        Require(Find<Label>(page, "publication").Text.Contains("Nebyl přepsán") && File.ReadAllText(occupied) == "sentinel",
            "collision: " + Find<Label>(page, "publication").Text);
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
        var sentinel = Path.Combine(form.Context.Root, "v1.test");
        File.WriteAllText(sentinel, "V1");
        var snapshot = Fingerprint(form.Context.Root);
        form.Theme(HubTheme.Light);
        Require(preset.SelectedIndex == 2 && hours.Text == "48" && Fingerprint(form.Context.Root) == snapshot, "theme");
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
        string afterCommit = Audit(form.Context.Root);
        await form.Diagnostics.ReadAsync();
        Require(Find<Label>(form.Diagnostics, "inventory").Text.Contains("V2  ·  1"), "terminal evidence");
        Require(Audit(form.Context.Root) == afterCommit, "diagnostics changed data");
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

    private static void ScrollEnd(V2Page page) =>
        ((ScrollableControl)page.Controls[0]).AutoScrollPosition = new(0, 10000);

    private static string Fingerprint(string root) => string.Join("|", Directory.GetFiles(root, "*", SearchOption.AllDirectories)
        .Order().Select(f =>
        {
            using var input = File.OpenRead(f);
            return f + File.GetLastWriteTimeUtc(f).Ticks + Convert.ToHexString(SHA256.HashData(input));
        }));
}
