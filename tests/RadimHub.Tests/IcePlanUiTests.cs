using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using RadimHub.Contracts;
using RadimHub.ImageProcessing;
using RadimHub.Modules.ImageConverter;
using static ImageWorkspaceTests;

/// <summary>
/// IC-E4 (RH-042): the batch plan in Prism. It is composed like the batch, runs as tracked work, writes nothing, shows the
/// planned outputs, collisions, sizes and failures, and the batch started from it produces exactly the planned files. A
/// plan of changed settings does not start a batch. Only isolated temporary data folders are used.
/// </summary>
internal static class IcePlanUiTests
{
    internal static void Register(Action<string, Action> run, string? screenshots)
    {
        run("IC-E4 batch plan: planned outputs, numbering, failure, nothing written; the batch follows the plan", PlanThenBatch);
        run("IC-E4 batch plan: ask policy, missing asset, invalid template, changed settings do not start", PlanRefusals);
        if (screenshots is not null) run("IC-E4 captures: batch plan in Light and Dark and the smallest dialog", () => Captures(screenshots));
    }

    private static void Check(bool condition, string message = "Assertion failed") { if (!condition) throw new InvalidOperationException(message); }
    private static T Find<T>(Control root, string name) where T : Control => root.Controls.Find(name, true).OfType<T>().Single();

    private static string[] Tree(string root) => Directory.Exists(root)
        ? Directory.GetFileSystemEntries(root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToArray() : [];

    private static string Output(Session s, BatchCollisionPolicy policy)
    {
        string output = Path.Combine(s.Root, "out");
        Find<ComboBox>(s.View, "OutputLocation").SelectedIndex = 0;
        Find<TextBox>(s.View, "OutputDirectory").Text = output;
        Find<ComboBox>(s.View, "CollisionPolicy").SelectedIndex = (int)policy;
        Application.DoEvents();
        return output;
    }

    /// <summary>Runs the plan check; <paramref name="inspect"/> sees the dialog and decides whether the batch starts.</summary>
    private static ImageBatchPreview Plan(Session s, Func<PrismPlanDialog, bool> inspect)
    {
        bool shown = false;
        s.View.PlanDialogShownForTest = dialog =>
        {
            shown = true;
            dialog.DialogResult = inspect(dialog) ? DialogResult.OK : DialogResult.Cancel;
        };
        s.View.CheckPlan();
        Check(s.View.CheckingPlan, "plan not started");
        Pump(() => shown && !s.View.CheckingPlan, 120);
        return s.View.LastPlan!;
    }

    private static void PlanThenBatch()
    {
        using var s = new Session();
        string broken = Path.Combine(s.Images, "poškozený.png");
        File.WriteAllText(broken, "not an image");
        Load(s, new ImageBatchInput(s.Images));
        // The broken file is refused by the import; it is replaced after the import, so only the batch can find it.
        string late = Path.Combine(s.Images, "pozdě-poškozený.png");
        File.Copy(s.A, late); Load(s, new ImageBatchInput(late));
        File.WriteAllText(late, "broken after import");
        string output = Output(s, BatchCollisionPolicy.Number);
        Directory.CreateDirectory(output);
        string format = ImageFormats.Extension(s.View.Settings.Conversion.Format);
        File.WriteAllText(Path.Combine(output, "atelier-01" + format), "existing");
        var before = Tree(s.Root);
        ImageBatchPreview? seen = null;
        var preview = Plan(s, dialog =>
        {
            seen = dialog.Preview;
            var list = Find<ListView>(dialog, "PlanItems");
            Check(list.VirtualListSize == 3 && Find<Button>(dialog, "PlanStartBatch").Enabled, "rows");
            int a = dialog.Preview.Items.ToList().FindIndex(i => i.SourcePath == s.A);
            Check(list.Items[a].SubItems[1].Text == "Převede se pod novým číslem" && list.Items[a].SubItems[2].Text == "320 × 200 px" &&
                list.Items[a].SubItems[4].Text == "atelier-01 (1)" + format && list.Items[a].ToolTipText.Contains(Path.Combine(output, "atelier-01 (1)" + format)), "row a: " + string.Join(" | ", list.Items[a].SubItems.Cast<ListViewItem.ListViewSubItem>().Select(x => x.Text)));
            Check(Find<Label>(dialog, "PlanSummary").Text.Contains("Převede se 2 (pod novým číslem 1)") && Find<Label>(dialog, "PlanSummary").Text.Contains("selže 1"),
                Find<Label>(dialog, "PlanSummary").Text);
            Check(Tree(s.Root).SequenceEqual(before), "the plan wrote something");
            return true;
        });
        Check(seen is not null && preview.Items.Single(i => i.SourcePath == late).Outcome == BatchPreviewOutcome.Fail, "late broken file");
        Pump(() => s.View.BatchRunning || s.View.LastBatchResult is not null, 30);
        Pump(() => !s.View.BatchRunning && s.Tasks.IsQuiescent, 120);
        foreach (var item in preview.Items.Where(i => i.PlannedOutputPath is not null))
            Check(s.View.Outcomes[item.SourcePath].Result.Image?.OutputPath == item.PlannedOutputPath, "batch differs for " + item.SourcePath);
        Check(s.View.Outcomes[late].Result.State == BatchItemState.Failed && File.ReadAllText(Path.Combine(output, "atelier-01" + format)) == "existing", "batch");
    }

    private static void PlanRefusals()
    {
        using var s = new Session();
        Load(s, new ImageBatchInput(s.Images));
        string output = Output(s, BatchCollisionPolicy.Overwrite);
        Directory.CreateDirectory(output);
        string format = ImageFormats.Extension(s.View.Settings.Conversion.Format);
        File.WriteAllText(Path.Combine(output, "atelier-01" + format), "existing");
        // "Dotázat se na přepis" asks interactively: the plan reports the question and replaces nothing.
        var asked = Plan(s, _ => false);
        Check(asked.Policy == BatchCollisionPolicy.Ask && asked.Items.Single(i => i.SourcePath == s.A).Outcome == BatchPreviewOutcome.Ask, "ask");
        Check(s.View.LastBatchResult is null && File.ReadAllText(Path.Combine(output, "atelier-01" + format)) == "existing", "cancel started a batch");

        // Changed settings while the plan is shown: the batch does not start from it.
        var plan = Plan(s, dialog =>
        {
            Find<TextBox>(s.View, "NameTemplate").Text = "jiný-{Name}"; Application.DoEvents();
            return true;
        });
        Application.DoEvents();
        Check(s.View.LastBatchResult is null && !s.View.BatchRunning && Find<Label>(s.View, "WorkspaceStatus").Text.Contains("změnily"), "stale plan started: " + Find<Label>(s.View, "WorkspaceStatus").Text);

        // An invalid template is refused before any work.
        Find<TextBox>(s.View, "NameTemplate").Text = "{Nope}"; Application.DoEvents();
        s.View.CheckPlan();
        Check(!s.View.CheckingPlan && Find<Label>(s.View, "WorkspaceStatus").Text.Contains("Šablona"), "invalid template: " + Find<Label>(s.View, "WorkspaceStatus").Text);
        Find<TextBox>(s.View, "NameTemplate").Text = "{Name}"; Application.DoEvents();

        // A graphic step whose asset is missing in the library: the plan says so and nothing starts.
        var panel = Find<ConverterSettingsPanel>(s.View, "ConverterSettings");
        panel.Restore(s.View.Settings with
        {
            Pipeline = new([new OverlayOperation(Guid.NewGuid(), Guid.NewGuid()) { SizeMode = OverlaySizeMode.Original }]),
            Conversion = s.View.Settings.Conversion with { Resize = new(), WhiteBorderTrim = new() }
        });
        Application.DoEvents();
        var missing = Plan(s, dialog => { Check(!Find<Button>(dialog, "PlanStartBatch").Enabled, "start with missing asset"); return false; });
        Check(missing.Error?.Message.Contains("Grafický podklad") == true, "missing asset: " + missing.Error?.Message);
    }

    private static void Captures(string directory)
    {
        Directory.CreateDirectory(directory);
        using var s = new Session();
        File.WriteAllText(Path.Combine(s.Images, "z-poškozený.png"), "x");
        Load(s, new ImageBatchInput(s.Images));
        string late = Path.Combine(s.Images, "pozdě.png");
        File.Copy(s.B, late); Load(s, new ImageBatchInput(late)); File.WriteAllText(late, "broken");
        string output = Output(s, BatchCollisionPolicy.Number);
        Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output, "atelier-01" + ImageFormats.Extension(s.View.Settings.Conversion.Format)), "existing");
        Find<TextBox>(s.View, "NameTemplate").Text = "{Name}_{Width}x{Height}"; Application.DoEvents();
        File.WriteAllText(Path.Combine(output, "atelier-01_320x200" + ImageFormats.Extension(s.View.Settings.Conversion.Format)), "existing");
        foreach (var theme in new[] { HubTheme.Light, HubTheme.Dark })
        {
            s.Shell.SetTheme(theme); Application.DoEvents();
            Plan(s, dialog =>
            {
                Save(dialog, directory, "batch-plan-" + theme.ToString().ToLowerInvariant());
                if (theme == HubTheme.Dark)
                {
                    dialog.ClientSize = dialog.MinimumSize - (dialog.Size - dialog.ClientSize); Application.DoEvents();
                    Save(dialog, directory, "batch-plan-smallest");
                }
                return false;
            });
        }
    }

    private static void Save(Form form, string directory, string name)
    {
        form.Refresh(); Application.DoEvents();
        using var image = new Bitmap(form.ClientSize.Width, form.ClientSize.Height);
        using (var graphics = Graphics.FromImage(image))
        {
            nint dc = graphics.GetHdc();
            try { Check(PrintWindow(form.Handle, dc, 3), "Live screenshot failed"); } finally { graphics.ReleaseHdc(dc); }
        }
        image.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
    }
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint dc, uint flags);
}
