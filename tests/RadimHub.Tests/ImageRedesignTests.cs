using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using RadimHub.Contracts;
using RadimHub.ImageProcessing;
using RadimHub.Modules.ImageConverter;
using static ImageWorkspaceTests;

internal static class ImageRedesignTests
{
    private static readonly List<object> Evidence = [];
    internal static void FinalCaptures(string directory)
    {
        Screenshots(directory);
        File.WriteAllText(Path.Combine(directory, "capture-evidence.json"), JsonSerializer.Serialize(new
        { BaseCommit = "5cb241a34deeff4d8c3ce99241d332ea521c1bfb", Evidence }, new JsonSerializerOptions { WriteIndented = true }));
    }
    private static void Check(bool value, string message = "Assertion failed") { if (!value) throw new InvalidOperationException(message); }
    private static T Find<T>(Control root, string name) where T : Control => root.Controls.Find(name, true).OfType<T>().Single();
    private static IEnumerable<Control> All(Control root) => new[] { root }.Concat(root.Controls.Cast<Control>().SelectMany(All));
    private static ContextMenuStrip Menu(Session s, string button)
    {
        Find<Button>(s.View, button).PerformClick(); Application.DoEvents();
        return Application.OpenForms.Cast<Form>().SelectMany(All).OfType<ContextMenuStrip>().FirstOrDefault(m => m.Visible)
            ?? (ContextMenuStrip)typeof(ConverterWorkspace).GetField(button == "AddImagesMenu" ? "_addMenu" : "_moreMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(s.View)!;
    }
    private static ToolStripMenuItem Item(ContextMenuStrip menu, string name) => menu.Items.OfType<ToolStripMenuItem>().Single(i => i.Name == name);
    internal static void Register(Action<string, Action> run, string? screenshots)
    {
        run("D3: three primary commands, complete native menus and recursive import toggle", Menus);
        run("D3: menu and row context commands reach existing remove clear and detail handlers", Commands);
        run("D3: drawer preserves controls settings selection preview and list scroll", DrawerState);
        run("D3: basic and advanced settings share exactly one model and one control per value", Settings);
        run("D3: Escape X Tab ShiftTab focus containment and return", Keyboard);
        run("D3: beside-source output summary never invents common path", OutputSummary);
        run("D3: wide side preview, compact reflow and independent user split ratios", Adaptive);
        run("D3: contextual import cancel remains tracked and preserves composition", ImportCancel);
        run("D3: inline native progress cancel and 100 percent remain locked until completion", BatchProgress);
        run("D3: active native batch survives drawer theme navigation and closes safely", Navigation);
        run("D3: long paths and errors retain full accessible detail", LongText);
        run("D3b: status visible after name at 1440x900, all seven columns still sort", StatusColumn);
        run("D3b: disabled dark settings captions retain rendered contrast during native batch", DisabledCaptions);
        run("D3b: completed batch and new preview settle Shell status after real task completion", CompletionStatus);
        run("D3: both themes at 100 125 150 200 logical scale and normal small minimum windows", () => Geometry(screenshots));
        if (screenshots is not null) run("D3: actual live application captures basic drawer progress results and minimum", () => Screenshots(screenshots));
        Directory.CreateDirectory("TestResults/image-redesign");
        File.WriteAllText("TestResults/image-redesign/evidence.json", JsonSerializer.Serialize(new
        { BaseCommit = "fa45330ab88422e34fb1c8d8f3173ad9749e05e3", PhysicalMonitorDpiNotChanged = true, Evidence }, new JsonSerializerOptions { WriteIndented = true }));
    }
    private static void StatusColumn()
    {
        using var s = new Session(); s.Shell.ClientSize = new(1440, 900);
        Load(s, new ImageBatchInput(s.Images));
        foreach (var theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            s.Shell.SetTheme(theme); Application.DoEvents();
            Check(s.List.VirtualMode && s.List.Columns.Count == 7);
            Check(s.List.Columns[0].DisplayIndex == 0 && s.List.Columns[5].DisplayIndex == 1);
            Rectangle status = s.List.Items[0].SubItems[5].Bounds;
            Check(status.Left == s.List.Columns[0].Width && status.Right <= s.List.ClientSize.Width,
                "Status requires horizontal scrolling: " + status + " / " + s.List.ClientSize);
            for (int column = 0; column < 7; column++)
            {
                s.View.SortBy(column); var first = s.View.VisibleItems.Select(i => i.Path).ToArray();
                s.View.SortBy(column);
                Check(first.Reverse().SequenceEqual(s.View.VisibleItems.Select(i => i.Path)), "Sort lost: " + column);
                Check(s.List.Columns[column].Text.Contains('↑') || s.List.Columns[column].Text.Contains('↓'));
            }
            Check(s.List.Items[0].SubItems.Count == 7);
            Evidence.Add(new { test = "status viewport", theme = theme.ToString(), status, client = s.List.ClientSize });
        }
    }
    private static double Contrast(Color a, Color b)
    {
        static double L(Color c)
        {
            static double V(byte v) { double x = v / 255d; return x <= .04045 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4); }
            return .2126 * V(c.R) + .7152 * V(c.G) + .0722 * V(c.B);
        }
        double x = L(a), y = L(b); return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    }
    private static void DisabledCaptions()
    {
        using var s = new Session(); s.Shell.SetTheme(HubTheme.Dark); Many(s, 180);
        Find<ComboBox>(s.View, "OutputFormat").SelectedIndex = 3; s.View.StartBatch();
        Pump(() => s.View.CurrentProgress is { Active: > 0 }, 40);
        foreach (Label caption in Find<FlowLayoutPanel>(s.View, "BasicSettings").Controls.OfType<Label>())
        {
            Check(!caption.Enabled && caption.Visible);
            using var image = new Bitmap(caption.Width, caption.Height); caption.DrawToBitmap(image, caption.ClientRectangle);
            double best = 1;
            for (int y = 0; y < image.Height; y++) for (int x = 0; x < image.Width; x++)
                best = Math.Max(best, Contrast(image.GetPixel(x, y), caption.BackColor));
            Check(best >= 4.5, "Disabled caption rendered with low contrast: " + caption.Text + " / " + best);
            Evidence.Add(new { test = "disabled caption raster contrast", caption.Text, caption.Enabled, contrast = best });
        }
        Check(!Find<ComboBox>(s.View, "OutputFormat").Enabled && !Find<NumericUpDown>(s.View, "Quality").Enabled);
        s.View.CancelBatch(); Finish(s); Check(Find<ComboBox>(s.View, "OutputFormat").Enabled); s.SameSources();
    }
    private static RadimHub.Shell.UI.HubStatusBar StatusBar(Session s) => All(s.Shell).OfType<RadimHub.Shell.UI.HubStatusBar>().Single();
    private static bool Settled(Session s) => s.Tasks.IsQuiescent && s.View.IsQuiescent &&
        StatusBar(s).StateLabel.Text == "Připraveno" && !StatusBar(s).Controls.OfType<Label>().Any(l => l.Text.Contains("Probíhá"));
    private static void CompletionStatus()
    {
        using var s = new Session(); Load(s, new ImageBatchInput(s.Images));
        Find<TextBox>(s.View, "OutputDirectory").Text = Path.Combine(s.Root, "output");
        Select(s, 1); Pump(() => s.View.PreviewImage is not null); s.View.StartBatch(); Finish(s);
        Check(s.View.LastBatchResult!.Items.All(i => i.State == BatchItemState.Completed));
        var entered = new TaskCompletionSource(); var release = new TaskCompletionSource();
        s.View.PreviewGateForTest = async ct => { entered.TrySetResult(); await release.Task.WaitAsync(ct); };
        try
        {
            Select(s, 0); Pump(() => entered.Task.IsCompleted && StatusBar(s).StateLabel.Text == "Pracuji");
            Check(!s.View.BatchRunning && s.Tasks.Snapshot.Any(j => j.Name.StartsWith("Náhled") && j.State == WorkState.Running));
            Check(StatusBar(s).Controls.OfType<Label>().Any(l => l.Text.Contains("Probíhá")));
            Evidence.Add(new { test = "completed batch with new preview", batchRunning = s.View.BatchRunning, jobs = s.Tasks.Snapshot });
        }
        finally { release.TrySetResult(); s.View.PreviewGateForTest = null; }
        Pump(() => s.View.PreviewImage is not null && Settled(s));
        Check(Find<Label>(s.View, "ImageDetails").Text.Contains("Dokončeno"));
        Check(Find<ConverterProgress>(s.View, "InlineBatchProgress").Value == 100);
        Evidence.Add(new { test = "settled completed batch", state = StatusBar(s).StateLabel.Text, jobs = s.Tasks.Snapshot }); s.SameSources();
    }
    private static void Menus()
    {
        using var s = new Session(); var bar = Find<FlowLayoutPanel>(s.View, "ImageActions");
        Check(!bar.WrapContents && bar.Controls.Cast<Control>().Count(c => c.Visible) == 3);
        Check(Find<Button>(s.View, "StartBatch").Text == "Spustit konverzi");
        var basic = Find<FlowLayoutPanel>(s.View, "BasicSettings");
        Check(basic.Controls.Cast<Control>().Count(c => c is ComboBox or NumericUpDown) == 3);
        var add = Menu(s, "AddImagesMenu"); Check(add.Visible);
        Check(Item(add, "AddFiles").Enabled && Item(add, "AddFolder").Enabled);
        Item(add, "RecursiveImport").PerformClick(); Check(Item(add, "RecursiveImport").Checked); add.Close();
        string sub = Path.Combine(s.Images, "sub"); Directory.CreateDirectory(sub); File.Copy(s.A, Path.Combine(sub, "child.png"));
        var data = new DataObject(DataFormats.FileDrop, new[] { s.Images });
        typeof(Control).GetMethod("OnDragDrop", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(s.List,
            [new DragEventArgs(data, 0, 0, 0, DragDropEffects.Copy, DragDropEffects.Copy)]);
        Pump(() => !s.View.Importing); Check(s.View.Items.Count == 3);
        var more = Menu(s, "MoreActions"); Check(more.Visible && ReferenceEquals(more, s.List.ContextMenuStrip));
        foreach (string name in new[] { "RetryErrors", "ExportCsv", "OpenOutput", "ShowFullDetails", "ShowBatchProgress", "RemoveImages", "ClearImages" })
            Check(!string.IsNullOrWhiteSpace(Item(more, name).AccessibleName));
        more.Close(); s.SameSources();
    }
    private static void Commands()
    {
        using var s = new Session(); Load(s, new ImageBatchInput(s.Images)); Select(s, 0);
        var menu = Menu(s, "MoreActions"); Item(menu, "ShowFullDetails").PerformClick(); menu.Close();
        Check(s.Shell.OwnedForms.Any(f => f.Controls.Find("FullImageDetails", true).Length == 1));
        menu = Menu(s, "MoreActions"); Item(menu, "RemoveImages").PerformClick(); menu.Close(); Check(s.View.Items.Count == 1);
        menu = Menu(s, "MoreActions"); Item(menu, "ClearImages").PerformClick(); menu.Close(); Check(s.View.Items.Count == 0); s.SameSources();
    }
    private static void DrawerState()
    {
        using var s = new Session(); Many(s, 80); Select(s, 60); Pump(() => s.View.PreviewImage is not null);
        s.List.TopItem = s.List.Items[50]; int top = s.List.TopItem!.Index; nint handle = s.List.Handle;
        var preview = s.View.PreviewImage; var settings = s.View.Settings; var selected = s.View.SelectedPaths.ToArray();
        Find<Button>(s.View, "AdvancedSettings").Focus(); Find<Button>(s.View, "AdvancedSettings").PerformClick();
        var drawer = Find<Panel>(s.View, "AdvancedSettingsPanel"); Check(drawer.Visible && s.Shell.OwnedForms.Length == 0);
        var advanced = Find<ConverterSettingsPanel>(s.View, "ConverterSettings"); advanced.AutoScrollPosition = new(0, 300);
        int scroll = advanced.AutoScrollPosition.Y; Find<Button>(s.View, "CloseAdvancedSettings").PerformClick();
        Check(!drawer.Visible && ReferenceEquals(settings, s.View.Settings) && ReferenceEquals(preview, s.View.PreviewImage));
        Check(s.List.Handle == handle && s.List.TopItem!.Index == top && selected.SequenceEqual(s.View.SelectedPaths));
        s.View.OpenAdvanced(); Check(advanced.AutoScrollPosition.Y == scroll); s.View.CloseAdvanced(); s.SameSources();
    }
    private static void Settings()
    {
        using var s = new Session(); var format = Find<ComboBox>(s.View, "OutputFormat");
        for (int i = 0; i < 4; i++)
        {
            format.SelectedIndex = i; s.View.OpenAdvanced(); Find<NumericUpDown>(s.View, "PngCompression").Value = 8;
            Find<CheckBox>(s.View, "WebPLossless").Checked = true; s.View.CloseAdvanced();
            Check(s.View.Settings.Conversion.Format == (ImageFileFormat)i && s.View.Settings.Conversion.PngCompression == 8);
            Check(Find<NumericUpDown>(s.View, "Quality").Enabled == (i is 0 or 3));
        }
        Find<ComboBox>(s.View, "ResizeMode").SelectedIndex = 1;
        s.View.OpenAdvanced(); Find<NumericUpDown>(s.View, "TargetWidth").Value = 420; Find<CheckBox>(s.View, "TrimWhite").Checked = true;
        s.View.CloseAdvanced(); Check(s.View.Settings.Conversion.Resize.Width == 420 && s.View.Settings.Conversion.WhiteBorderTrim.Enabled);
        foreach (string name in new[] { "OutputFormat", "Quality", "ResizeMode", "TargetWidth", "OutputDirectory", "CollisionPolicy" })
            Check(s.View.Controls.Find(name, true).Length == 1);
    }
    private static bool Key(Session s, Keys key)
    {
        object[] args = [Message.Create(s.View.Handle, 0x100, 0, 0), key];
        return (bool)typeof(ConverterWorkspace).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(s.View, args)!;
    }
    private static void Keyboard()
    {
        using var s = new Session(); var search = Find<TextBox>(s.View, "ImageSearch"); search.Focus(); s.View.OpenAdvanced();
        var drawer = Find<Panel>(s.View, "AdvancedSettingsPanel"); Check(Find<Button>(s.View, "CloseAdvancedSettings").Focused);
        for (int i = 0; i < 45; i++) { Check(Key(s, Keys.Tab)); Check(drawer.ContainsFocus, "Tab escaped drawer"); }
        for (int i = 0; i < 45; i++) { Check(Key(s, Keys.Shift | Keys.Tab)); Check(drawer.ContainsFocus, "ShiftTab escaped drawer"); }
        Check(Key(s, Keys.Control | Keys.F) && drawer.ContainsFocus); Check(Key(s, Keys.Escape)); Check(search.Focused && !drawer.Visible);
        s.View.OpenAdvanced(); Find<Button>(s.View, "CloseAdvancedSettings").PerformClick(); Check(search.Focused);
        foreach (Control c in All(s.View).Where(c => c.Parent is not UpDownBase && c is Button or TextBox or ComboBox or NumericUpDown or ListView or CheckBox))
            Check(!string.IsNullOrWhiteSpace(c.AccessibleName), "Unnamed: " + c.Name);
    }
    private static void OutputSummary()
    {
        using var s = new Session(); string path = Path.Combine(s.Root, "dlouhá česká cesta & výsledky", new string('ž', 100));
        Find<TextBox>(s.View, "OutputDirectory").Text = path;
        var summary = Find<Label>(s.View, "OutputLocationSummary"); Check(summary.Text.Contains(path) && summary.AccessibleDescription!.Contains(path) && !summary.UseMnemonic);
        Find<ComboBox>(s.View, "OutputMode").SelectedIndex = 1;
        Check(summary.Text.Contains("vedle každého zdroje") && !summary.Text.Contains(path) && s.View.Settings.OutputDirectory is null);
        Find<Button>(s.View, "ChangeOutput").PerformClick(); Check(Find<ComboBox>(s.View, "OutputMode").Focused); s.View.CloseAdvanced();
        Find<ComboBox>(s.View, "OutputMode").SelectedIndex = 2; Check(summary.Text.Contains(path));
    }
    private static void Adaptive()
    {
        using var s = new Session(); s.Shell.ClientSize = new(1440, 900); Application.DoEvents();
        var split = Find<SplitContainer>(s.View, "ImageWorkspaceSplit"); Check(split.Orientation == Orientation.Vertical);
        split.SplitterDistance = (int)(split.Width * .52); int original = split.SplitterDistance;
        s.Shell.Size = s.Shell.MinimumSize; Application.DoEvents(); Check(split.Orientation == Orientation.Horizontal && s.List.Width > 350);
        split.SplitterDistance = Math.Max(split.Panel1MinSize, (int)(split.Height * .57));
        s.Shell.ClientSize = new(1440, 900); Application.DoEvents(); Check(split.Orientation == Orientation.Vertical && Math.Abs(split.SplitterDistance - original) <= 2);
        s.Shell.SetTheme(HubTheme.Light); s.Shell.ShowHome(); s.Shell.OpenModule("ImageConverter"); Check(Math.Abs(split.SplitterDistance - original) <= 2);
    }
    private static void Many(Session s, int count)
    {
        string root = Path.Combine(s.Root, "batch"); Directory.CreateDirectory(root);
        for (int i = 0; i < count; i++) File.Copy(i % 2 == 0 ? s.A : s.B, Path.Combine(root, $"fotografie-{i:D4}.png"));
        Load(s, new ImageBatchInput(root)); Find<TextBox>(s.View, "OutputDirectory").Text = Path.Combine(s.Root, "output");
    }
    private static void ImportCancel()
    {
        using var s = new Session(); Load(s, new ImageBatchInput(s.A));
        Check(!Find<Button>(s.View, "CancelImport").Visible && !Find<Button>(s.View, "CancelBatch").Visible);
        string root = Path.Combine(s.Root, "import"); Directory.CreateDirectory(root); for (int i = 0; i < 600; i++) File.Copy(s.B, Path.Combine(root, $"photo-{i}.png"));
        s.View.Import([new(root)]); var cancel = Find<Button>(s.View, "CancelImport"); Check(cancel.Visible && cancel.AccessibleName!.Contains("načítání"));
        cancel.PerformClick(); Check(s.View.Importing && !cancel.Enabled && Find<Label>(s.View, "ConversionPhase").Text.Contains("Ruší"));
        Pump(() => !s.View.Importing && s.Tasks.IsQuiescent); Check(!cancel.Visible && s.View.Items.Count == 1); s.SameSources();
    }
    private static void Finish(Session s) { Pump(() => !s.View.BatchRunning && s.Tasks.IsQuiescent, 120); }
    private static void BatchProgress()
    {
        using var s = new Session(); Many(s, 180); Find<ComboBox>(s.View, "OutputFormat").SelectedIndex = 3;
        Find<Button>(s.View, "StartBatch").PerformClick(); Check(s.View.ProgressForm is null && Find<Button>(s.View, "CancelBatch").Visible);
        Pump(() => s.View.CurrentProgress is { Active: > 0 }, 40);
        var progress = Find<ConverterProgress>(s.View, "InlineBatchProgress");
        // Presentation-only late-progress injection while the real operation is
        // still tracked; no Completion, engine or worker is replaced by a mock.
        typeof(ConverterWorkspace).GetField("_lastProgress", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(s.View, new ImageBatchProgress(180, 180, 0, 0));
        typeof(ConverterWorkspace).GetMethod("UpdatePresentation", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(s.View, null);
        Check(progress.Value == 99 && s.View.BatchRunning && !Find<Button>(s.View, "StartBatch").Enabled);
        var cancel = Find<Button>(s.View, "CancelBatch"); cancel.PerformClick(); Check(s.View.BatchRunning && !cancel.Enabled);
        Finish(s); Check(progress.Value == 100 && !cancel.Visible && s.View.LastBatchResult!.Canceled);
        Check(!Directory.GetFiles(s.Root, ".radimhub-*.tmp", SearchOption.AllDirectories).Any());
        Evidence.Add(new { test = "inline cancel real native work", result = s.View.LastBatchResult, serviceQuiescent = s.Tasks.IsQuiescent }); s.SameSources();
    }
    private static void Navigation()
    {
        using var s = new Session(); Many(s, 120); Find<ComboBox>(s.View, "OutputFormat").SelectedIndex = 3; s.View.StartBatch();
        Pump(() => s.View.CurrentProgress is { Active: > 0 }, 40); var request = s.View.LastBatchRequest;
        s.View.OpenAdvanced(); Check(!Find<ConverterSettingsPanel>(s.View, "ConverterSettings").Enabled);
        s.Shell.ShowHome(); s.Shell.SetTheme(HubTheme.Light); s.Shell.OpenModule("Rozcestnik"); s.Shell.OpenModule("ImageConverter");
        Check(ReferenceEquals(request, s.View.LastBatchRequest) && Find<Panel>(s.View, "AdvancedSettingsPanel").Visible);
        Check(Key(s, Keys.Escape)); Finish(s); Check(s.View.LastBatchResult!.Items.All(i => i.State == BatchItemState.Completed)); s.SameSources();
    }
    private static void LongText()
    {
        using var s = new Session(); string path = Path.Combine(s.Images, "Český & dlouhý název " + new string('ž', 100) + ".png");
        File.Copy(s.A, path); Load(s, new ImageBatchInput(path)); Select(s, 0); Pump(() => s.View.PreviewImage is not null);
        Check(Find<Label>(s.View, "ImageDetails").AccessibleDescription!.Contains(path));
        var menu = Menu(s, "MoreActions"); Item(menu, "ShowFullDetails").PerformClick(); menu.Close();
        var detail = s.Shell.OwnedForms.SelectMany(All).OfType<TextBox>().Single(t => t.Name == "FullImageDetails"); Check(detail.Text.Contains(path) && detail.ReadOnly);
        s.Shell.Size = s.Shell.MinimumSize; Application.DoEvents(); Check(s.List.Items[0].ToolTipText.Contains(path));
    }
    private static void Toolbar(Session s)
    {
        var bar = Find<FlowLayoutPanel>(s.View, "ImageActions"); var visible = bar.Controls.Cast<Control>().Where(c => c.Visible).ToArray();
        foreach (var control in visible)
        {
            Check(bar.ClientRectangle.Contains(control.Bounds), "Toolbar clipped: " + control.Name + " " + control.Bounds + " / " + bar.ClientRectangle);
            Check(control.Width >= TextRenderer.MeasureText(control.Text, control.Font).Width + 6, "Button text clipped: " + control.Name);
            foreach (var other in visible.Where(c => c != control)) Check(!control.Bounds.IntersectsWith(other.Bounds), "Toolbar overlap");
        }
        Check(visible.Select(c => c.Top).Distinct().Count() == 1 && !bar.WrapContents);
    }
    private static void Geometry(string? screenshots)
    {
        foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
        foreach (var theme in new[] { HubTheme.Dark, HubTheme.Light })
        foreach (var size in new[] { new Size(1440, 900), new Size(1100, 760), new Size(840, 600) })
        {
            using var fonts = new ScaledFonts(); using var s = new Session(); s.Shell.SetTheme(theme); s.View.Scale(new SizeF(scale, scale));
            // This stresses real controls with scaled bounds AND fonts, but does
            // not claim a physical monitor/DPI-awareness transition.
            fonts.Apply(s.View, scale);
            var scaled = new Size((int)(size.Width * scale), (int)(size.Height * scale));
            if (size.Width == 840) s.Shell.Size = scaled; else s.Shell.ClientSize = scaled;
            Application.DoEvents(); Toolbar(s);
            Check(s.View.RectangleToClient(s.List.RectangleToScreen(s.List.ClientRectangle)).Right <= s.View.Width);
            Check(s.List.Width >= 350 * scale && s.List.Height >= 55 * scale, "List collapsed at " + size + " " + scale);
            Check(Find<ConverterProgress>(s.View, "InlineBatchProgress").Height >= 4 * scale, "Progress bar collapsed into margins");
            s.View.OpenAdvanced(); var drawer = Find<Panel>(s.View, "AdvancedSettingsPanel");
            Check(s.View.RectangleToClient(drawer.RectangleToScreen(drawer.ClientRectangle)).Right <= s.View.Width && drawer.ContainsFocus);
            Check(Find<ConverterSettingsPanel>(s.View, "ConverterSettings").AutoScroll && Find<Button>(s.View, "CloseAdvancedSettings").Visible);
            var title = Find<Label>(s.View, "AdvancedSettingsTitle");
            Check(title.Parent!.ClientRectangle.Contains(title.Bounds) && title.Height >= title.Font.Height && title.Width >= TextRenderer.MeasureText(title.Text, title.Font).Width, "Drawer title clipped");
            // Geometry runs at every size. Only capture scaled windows that fit
            // the current physical desktop; never accept offscreen black pixels.
            if (screenshots is not null && scale > 1 && size.Width == 840 &&
                Screen.FromControl(s.Shell).Bounds.Contains(s.Shell.RectangleToScreen(s.Shell.ClientRectangle)))
                Save(s, screenshots, $"logical-{(int)(100 * scale)}-{theme.ToString().ToLowerInvariant()}");
            s.View.CloseAdvanced();
            Evidence.Add(new { test = "logical-scale geometry", scale, theme = theme.ToString(), window = s.Shell.Size, workspace = s.View.Size, list = s.List.Bounds,
                physicalDeviceDpi = s.View.DeviceDpi, physicalMonitorTransition = false });
        }
    }
    private sealed class ScaledFonts : IDisposable
    {
        private readonly List<Font> _fonts = [];
        internal void Apply(Control root, float scale)
        {
            if (scale == 1) return;
            // Snapshot before assignment so inherited fonts are not scaled twice.
            var originals = All(root).Select(c => (Control: c, Font: c.Font)).ToArray();
            foreach (var entry in originals)
            {
                var font = new Font(entry.Font.FontFamily, entry.Font.SizeInPoints * scale, entry.Font.Style, GraphicsUnit.Point);
                _fonts.Add(font); entry.Control.Font = font;
            }
        }
        public void Dispose() { foreach (var font in _fonts) font.Dispose(); }
    }
    private static void Screenshots(string directory)
    {
        Directory.CreateDirectory(directory); using var s = new Session(); s.Shell.ClientSize = new(1440, 900);
        Load(s, new ImageBatchInput(s.Images)); Select(s, 1); Pump(() => s.View.PreviewImage is not null);
        Find<TextBox>(s.View, "OutputDirectory").Text = Path.Combine(s.Root, "Hotové fotografie");
        Find<ComboBox>(s.View, "ResizeMode").SelectedIndex = 1;
        foreach (var theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            s.Shell.SetTheme(theme); Save(s, directory, "basic-" + theme.ToString().ToLowerInvariant());
            s.View.OpenAdvanced(); Save(s, directory, "advanced-" + theme.ToString().ToLowerInvariant()); s.View.CloseAdvanced();
        }
        s.Shell.SetTheme(HubTheme.Dark); Many(s, 180); Find<ComboBox>(s.View, "OutputFormat").SelectedIndex = 3;
        s.View.StartBatch(); Pump(() => s.View.CurrentProgress is { Active: > 0 }, 40); Save(s, directory, "progress"); Finish(s);
        Select(s, 0); Pump(() => s.View.PreviewImage is not null && Settled(s)); Save(s, directory, "results");
        s.Shell.Size = s.Shell.MinimumSize; Application.DoEvents(); Toolbar(s); Save(s, directory, "minimum");
        var hashes = s.View.Outcomes.Values.Where(r => r.Result.Image?.OutputPath is not null).ToDictionary(r => r.Result.Image!.OutputPath!, r => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(r.Result.Image!.OutputPath!))));
        Evidence.Add(new { test = "live screenshots and outputs", capture = "PrintWindow client area of displayed real MainForm", result = s.View.LastBatchResult, hashes }); s.SameSources();
    }
    private static void Save(Session s, string directory, string name)
    {
        Check(Screen.FromControl(s.Shell).Bounds.Contains(s.Shell.RectangleToScreen(s.Shell.ClientRectangle)), "Capture would include an offscreen region: " + name);
        s.Shell.Refresh(); Application.DoEvents(); using var image = new Bitmap(s.Shell.ClientSize.Width, s.Shell.ClientSize.Height);
        using var graphics = Graphics.FromImage(image); nint dc = graphics.GetHdc();
        try { Check(PrintWindow(s.Shell.Handle, dc, 1), "Live screenshot failed"); } finally { graphics.ReleaseHdc(dc); }
        image.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
        if (name.StartsWith("advanced", StringComparison.Ordinal))
            Evidence.Add(new { test = "drawer visible bounds", name, controls = All(Find<Panel>(s.View, "AdvancedSettingsPanel")).Select(c => new { c.Name, type = c.GetType().Name, c.Bounds, c.ClientSize, c.Visible }).ToArray() });
    }
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint dc, uint flags);
}
