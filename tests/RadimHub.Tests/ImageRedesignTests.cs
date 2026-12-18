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
    private static object EvidenceReport() => new
    {
        SettingsUxBranchBaseCommit = "2c590341bd4145ce27d58a48982e9be04d9f6192",
        HistoricalD3WorkspaceCommit = "fa45330ab88422e34fb1c8d8f3173ad9749e05e3",
        HistoricalD3bStatusAndCaptionsCommit = "5cb241a34deeff4d8c3ce99241d332ea521c1bfb",
        PhysicalMonitorDpiNotChanged = true,
        Evidence
    };

    internal static void FinalCaptures(string directory)
    {
        Screenshots(directory);
        File.WriteAllText(Path.Combine(directory, "capture-evidence.json"), JsonSerializer.Serialize(EvidenceReport(), new JsonSerializerOptions { WriteIndented = true }));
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
        run("Settings dialog preserves selection, preview and list scroll", DrawerState);
        run("D3: basic and advanced settings share exactly one model and one control per value", Settings);
        run("Dialog focus traversal, default buttons and focus return", Keyboard);
        run("Formats: TIFF compression, BMP and GIF in both themes", FormatControls);
        run("Settings: existing numeric destination modes survive migration", LegacyDestinations);
        run("Settings: inactive folder survives restart and stays out of batch requests", OutputRestart);
        run("D3: beside-source output summary never invents common path", OutputSummary);
        run("D3: wide side preview, compact reflow and independent user split ratios", Adaptive);
        run("D3: contextual import cancel remains tracked and preserves composition", ImportCancel);
        run("D3: inline native progress cancel and 100 percent remain locked until completion", BatchProgress);
        run("D3: active native batch survives settings lock, theme navigation and closes safely", Navigation);
        run("D3: long paths and errors retain full accessible detail", LongText);
        run("D3b: status visible after name at 1440x900, all seven columns still sort", StatusColumn);
        run("D3b: disabled dark settings captions retain rendered contrast during native batch", DisabledCaptions);
        run("D3b: completed batch and new preview settle Shell status after real task completion", CompletionStatus);
        run("D3: both themes at 100 125 150 200 logical scale and normal small minimum windows", () => Geometry(screenshots));
        if (screenshots is not null) run("D3: actual live application captures basic dialog progress results and minimum", () => Screenshots(screenshots));
        Directory.CreateDirectory("TestResults/image-redesign");
        File.WriteAllText("TestResults/image-redesign/evidence.json", JsonSerializer.Serialize(EvidenceReport(), new JsonSerializerOptions { WriteIndented = true }));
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
        Check(!Find<ComboBox>(s.View, "OutputFormat").Enabled && !Find<TrackBar>(s.View, "Quality").Enabled);
        s.View.CancelBatch(); Finish(s); Check(Find<ComboBox>(s.View, "OutputFormat").Enabled); s.SameSources();
    }
    private static RadimHub.Shell.UI.HubStatusBar StatusBar(Session s) => All(s.Shell).OfType<RadimHub.Shell.UI.HubStatusBar>().Single();
    private static bool Settled(Session s) => s.Tasks.IsQuiescent && s.View.IsQuiescent &&
        StatusBar(s).StateLabel.Text == "Připraveno" && !StatusBar(s).Controls.OfType<Label>().Any(l => l.Text.Contains("Probíhá"));
    private static void CompletionStatus()
    {
        using var s = new Session(); Load(s, new ImageBatchInput(s.Images));
        Find<ComboBox>(s.View, "OutputLocation").SelectedIndex = 0;
        Find<TextBox>(s.View, "OutputDirectory").Text = Path.Combine(s.Root, "output");
        Select(s, 1); Pump(() => s.View.PreviewImage is not null); s.View.StartBatch(); Finish(s);
        Check(s.View.LastBatchResult!.Items.All(i => i.State == BatchItemState.Completed));
        var entered = new TaskCompletionSource(); var release = new TaskCompletionSource();
        s.View.PreviewGateForTest = async ct => { entered.TrySetResult(); await release.Task.WaitAsync(ct); };
        try
        {
            // IC-B F-06: a preview is internal tracked work of the workspace, not a TaskService job in the Shell history.
            Select(s, 0); Pump(() => entered.Task.IsCompleted);
            Check(!s.View.BatchRunning && !s.View.IsQuiescent && !s.Tasks.Snapshot.Any(j => j.Name.StartsWith("Náhled")));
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
        // IC-E7: the three primary commands, followed by the scope of the batch with its number of sources.
        Check(!bar.WrapContents && bar.Controls.OfType<Button>().Count(c => c.Visible) == 3);
        Check(bar.Controls.Cast<Control>().Where(c => c.Visible && c is not Button).Select(c => c.Name).SequenceEqual(["BatchScope", "BatchScopeInfo"]));
        Check(Find<Button>(s.View, "StartBatch").Text == "Spustit konverzi");
        var basic = Find<FlowLayoutPanel>(s.View, "BasicSettings");
        // SPB-07C.2 put the working profile selector above the three basic value controls.
        Check(basic.Controls.Cast<Control>().Where(c => c is ComboBox or TrackBar).Select(c => c.Name)
            .SequenceEqual(["ProfileChoice", "OutputFormat", "Quality", "OutputLocation"]));
        var add = Menu(s, "AddImagesMenu"); Check(add.Visible);
        Check(Item(add, "AddFiles").Enabled && Item(add, "AddFolder").Enabled);
        Item(add, "RecursiveImport").PerformClick(); Check(Item(add, "RecursiveImport").Checked); add.Close();
        string sub = Path.Combine(s.Images, "sub"); Directory.CreateDirectory(sub); File.Copy(s.A, Path.Combine(sub, "child.png"));
        var data = new DataObject(DataFormats.FileDrop, new[] { s.Images });
        typeof(Control).GetMethod("OnDragDrop", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(s.List,
            [new DragEventArgs(data, 0, 0, 0, DragDropEffects.Copy, DragDropEffects.Copy)]);
        Pump(() => !s.View.Importing); Check(s.View.Items.Count == 3);
        // IC-E7 (RH-076): the list has its own item menu (with remove and details); the list commands stay in More.
        var more = Menu(s, "MoreActions"); Check(more.Visible && s.List.ContextMenuStrip?.Name == "ImageItemActions");
        Check(s.List.ContextMenuStrip!.Items.OfType<ToolStripMenuItem>().Select(i => i.Name).Intersect(["ItemRemove", "ItemDetails", "OpenOriginal", "ShowOriginal"]).Count() == 4);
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
        Edit(s, panel => Check(panel.FindForm() == s.Shell && s.Shell.OwnedForms.Length == 0 && s.List.Visible), false);
        Check(settings == s.View.Settings && ReferenceEquals(preview, s.View.PreviewImage));
        Check(s.List.Handle == handle && s.List.TopItem!.Index == top && selected.SequenceEqual(s.View.SelectedPaths));
        s.SameSources();
    }

    // IC-C C3: the advanced settings are a non-modal panel docked in the workspace; the action edits the open draft.
    private static void Edit(Session s, Action<Control> action, bool accept)
    {
        Find<Button>(s.View, "AdvancedSettings").PerformClick();
        var panel = Find<Panel>(s.View, "AdvancedSettingsPanel");
        Check(s.View.AdvancedOpen && panel.Visible && !Find<Button>(s.View, "AdvancedSettings").Enabled,
            $"Panel not open: open={s.View.AdvancedOpen} visible={panel.Visible} button={Find<Button>(s.View, "AdvancedSettings").Enabled} shell={s.Shell.Size}");
        Exception? failure = null;
        try { action(panel); }
        catch (Exception error) { failure = error; }
        var close = Find<Button>(panel, failure is null && accept ? "ApplySettings" : "CloseAdvancedSettings");
        string where = $"{close.Name} visible={close.Visible} enabled={close.Enabled} canSelect={close.CanSelect} bounds={close.Bounds} footer={close.Parent!.Bounds} panel={panel.Bounds}";
        if (s.View.AdvancedOpen) close.PerformClick();
        if (failure is not null) throw failure;
        Check(!s.View.AdvancedOpen && !panel.Visible, "Panel did not close: " + where);
    }

    private static void Settings()
    {
        using var s = new Session();
        foreach (bool accept in new[] { false, true })
        {
            Edit(s, dialog =>
            {
                Find<ComboBox>(dialog, "ResizeMode").SelectedIndex = (int)ImageResizeMode.Width;
                Find<NumericUpDown>(dialog, "TargetWidth").Value = 420;
                Check(s.View.Settings.Conversion.Resize.Mode == ImageResizeMode.None);
            }, accept);
            Check(s.View.Settings.Conversion.Resize.Width == (accept ? 420 : null));
        }
        Edit(s, dialog =>
        {
            Check(Find<NumericUpDown>(dialog, "TargetWidth").Value == 420);
            Find<ComboBox>(dialog, "ResizeMode").SelectedIndex = (int)ImageResizeMode.Pad;
            Find<NumericUpDown>(dialog, "TargetWidth").Value = 16384;
            Find<NumericUpDown>(dialog, "TargetHeight").Value = 16384;
            Check(!Find<Button>(dialog, "ApplySettings").Enabled);
        }, false);
        Until(s.Module.ShutdownAsync(CancellationToken.None));
        string file = Directory.GetFiles(s.Root, "workspace.json", SearchOption.AllDirectories).Single();
        using var reopened = new ImageConverterModule();
        reopened.Initialize(new(Path.GetDirectoryName(file)!, s.Tasks, CancellationToken.None));
        Check(((ConverterWorkspace)reopened.Screen).Settings == s.View.Settings);
        Until(reopened.ShutdownAsync(CancellationToken.None));
    }

    internal static void CheckControlLayout(Action<string, Action> run)
    {
        run("Keyboard navigation and modal focus return", Keyboard);
        run("Control layout at 100, 125, 150 and 200 percent", () => Geometry(null));
    }
    internal static void FluentTabs(string directory)
    {
        Directory.CreateDirectory(directory);
        using var s = new Session();
        foreach (var theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            s.Shell.SetTheme(theme);
            bool accept = theme == HubTheme.Light;
            Edit(s, dialog =>
            {
                var tabs = All(dialog).OfType<RadimHub.Controls.FluentTabControl>().Single();
                Check(tabs.TabPages.Cast<TabPage>().Select(p => p.Text).SequenceEqual(
                    new[] { "Formát a kvalita", "Úpravy obrazu", "Metadata", "Výstup" }));
                tabs.SelectedIndex = 0;
                tabs.Focus();
                int changes = 0;
                void Changed(object? sender, EventArgs e) => changes++;
                tabs.SelectedIndexChanged += Changed;
                try
                {
                    var keyDown = typeof(TabControl).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!;
                    for (int i = 1; i <= 4; i++)
                    {
                        keyDown.Invoke(tabs, [new KeyEventArgs(Keys.Control | Keys.Tab)]);
                        Check(tabs.SelectedIndex == i % 4 && tabs.SelectedTab!.Visible, "Ctrl+Tab did not switch page");
                        Check(tabs.DisplayRectangle.Contains(tabs.SelectedTab!.Bounds), "Page outside content");
                    }
                    Check(changes == 4);
                }
                finally { tabs.SelectedIndexChanged -= Changed; }
                // IC-C C3: the panel lives in the workspace; the smallest window gives it the whole work surface.
                var form = dialog.FindForm()!; var windowSize = form.Size; form.Size = form.MinimumSize;
                Application.DoEvents();
                var last = tabs.GetTabRect(3);
                Check(tabs.ClientRectangle.Contains(last) && last.Height >= tabs.LogicalToDeviceUnits(34)
                    && last.Height <= tabs.LogicalToDeviceUnits(36), $"Tab bounds at minimum size: {last}");
                tabs.SelectedIndex = 2;
                tabs.Focus();
                var hot = tabs.GetTabRect(1);
                SendMessage(tabs.Handle, 0x200, 0, (hot.Top + hot.Height / 2) << 16 | (hot.Left + hot.Width / 2));
                using var bitmap = ModuleDesignTests.Capture(form, pump: false);
                bitmap.Save(Path.Combine(directory, theme + ".png"), ImageFormat.Png);
                var selected = tabs.GetTabRect(2);
                Color Interior(Rectangle rect)
                {
                    var p = form.PointToClient(tabs.PointToScreen(new(rect.Left + 12, rect.Top + 6)));
                    return bitmap.GetPixel(p.X, p.Y);
                }
                Check(tabs.Focused && Interior(selected) != Interior(hot) && Interior(hot) != Interior(last),
                    "Focused selection, hover and idle tab must be distinguishable");
                var point = form.PointToClient(tabs.PointToScreen(new(tabs.Width - 8, hot.Top + 5)));
                var tokens = RadimHub.Controls.ControlTokens.For(theme == HubTheme.Dark);
                Check(bitmap.GetPixel(point.X, point.Y).ToArgb() == tokens.Panel.ToArgb(), "Native header background is visible");
                tabs.TabPages[1].Enabled = false;
                tabs.SelectedIndex = 1;
                Check(tabs.SelectedIndex == 2, "Disabled page accepted selection");
                tabs.TabPages[1].Enabled = true;
                // Exercise native tab hit rectangles, font metrics and the content area at enlarged logical scale.
                dialog.Scale(new SizeF(1.5f, 1.5f));
                using var scaledFont = new Font(tabs.Font.FontFamily, tabs.Font.SizeInPoints * 1.5f);
                var originalFont = tabs.Font;
                tabs.Font = scaledFont;
                try
                {
                    Application.DoEvents();
                    for (int i = 0; i < tabs.TabCount; i++)
                    {
                        var bounds = tabs.GetTabRect(i);
                        Check(tabs.ClientRectangle.Contains(bounds) && bounds.Height > scaledFont.Height
                            && bounds.Bottom <= tabs.DisplayRectangle.Top, $"Scaled tab clipped: {bounds}");
                    }
                }
                finally { tabs.Font = originalFont; dialog.Scale(new SizeF(1 / 1.5f, 1 / 1.5f)); }
                tabs.SelectedIndex = 1;
                Find<ComboBox>(dialog, "ResizeMode").SelectedIndex = (int)ImageResizeMode.Width;
                Find<NumericUpDown>(dialog, "TargetWidth").Value = 420;
                form.Size = windowSize; Application.DoEvents();
            }, accept);
            Check(s.View.Settings.Conversion.Resize.Width == (accept ? 420 : null), "OK/Cancel changed draft behavior");
        }
    }
    private static void Keyboard()
    {
        using var s = new Session();
        s.List.Focus();
        Edit(s, dialog =>
        {
            static Control? Focused(Control c) => c.Focused ? c : c.Controls.Cast<Control>().Select(Focused).FirstOrDefault(x => x is not null);
            Check(dialog.ContainsFocus, "Opening the panel did not move the focus into it");
            for (int i = 0; i < 12; i++)
            {
                dialog.SelectNextControl(Focused(dialog), true, true, true, true);
                Check(dialog.ContainsFocus);
            }
            // Esc cancels the draft from anywhere in the panel (the workspace handles the command key).
            var key = typeof(Control).GetMethod("ProcessCmdKey", BindingFlags.NonPublic | BindingFlags.Instance)!;
            Check((bool)key.Invoke(s.View, [new Message(), Keys.Escape])! && !s.View.AdvancedOpen);
        }, false);
        Check(s.List.Focused);
    }
    private static void OutputSummary()
    {
        using var s = new Session(); string path = Path.Combine(s.Root, "dlouhá česká cesta & výsledky", new string('ž', 100));
        Find<ComboBox>(s.View, "OutputLocation").SelectedIndex = 0;
        Find<TextBox>(s.View, "OutputDirectory").Text = path;
        var summary = Find<Label>(s.View, "OutputLocationSummary"); Check(summary.Text.Contains(path) && summary.AccessibleDescription!.Contains(path) && !summary.UseMnemonic);
        Find<ComboBox>(s.View, "OutputLocation").SelectedIndex = 1;
        Check(summary.Text.Contains("Converted") && !summary.Text.Contains(path) && s.View.Settings.OutputDirectory is null);
        Edit(s, dialog =>
        {
            var field = Find<TextBox>(dialog, "OutputSubfolder");
            field.Text = "../chyba";
            Check(!Find<Button>(dialog, "ApplySettings").Enabled);
            field.Text = "Exporty";
        }, true);
        Check(summary.Text.Contains("Exporty"));
        Edit(s, dialog => Find<TextBox>(dialog, "OutputSubfolder").Text = "Vrátit", false);
        Check(summary.Text.Contains("Exporty"));
        Find<ComboBox>(s.View, "OutputLocation").SelectedIndex = 2;
        Check(summary.Text.Contains("přímo") && !Find<Button>(s.View, "ChangeOutput").Visible);
        Find<ComboBox>(s.View, "OutputLocation").SelectedIndex = 0; Check(summary.Text.Contains(path));
    }
    private static void FormatControls()
    {
        using var s = new Session();
        var formats = Find<ComboBox>(s.View, "OutputFormat");
        foreach (var theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            s.Shell.SetTheme(theme);
            foreach (var format in new[] { ImageFileFormat.Tiff, ImageFileFormat.Bmp, ImageFileFormat.Gif })
            {
                formats.SelectedIndex = (int)format;
                Check(!Find<TrackBar>(s.View, "Quality").Visible);
                Edit(s, dialog =>
                {
                    var compression = Find<ComboBox>(dialog, "TiffCompression");
                    Check(compression.Visible == (format == ImageFileFormat.Tiff));
                    if (compression.Visible) compression.SelectedIndex = (int)TiffCompression.Zip;
                    Check(!Find<NumericUpDown>(dialog, "PngCompression").Visible);
                }, true);
                Check(s.View.Settings.Conversion.Format == format);
                Check(s.View.Settings.Conversion.TiffCompression == (format == ImageFileFormat.Tiff ? TiffCompression.Zip : TiffCompression.Lzw));
            }
        }
    }
    private static void LegacyDestinations()
    {
        using var panel = new ConverterSettingsPanel();
        Check(panel.Settings.OutputMode == BatchOutputMode.ConvertedBesideSource);
        foreach (int value in new[] { 0, 1, 2 })
        {
            var saved = JsonSerializer.Deserialize<ImageBatchSettings>($"{{\"OutputMode\":{value},\"CollisionPolicy\":2}}")!;
            panel.Restore(saved);
            Check(panel.Settings.OutputMode == (BatchOutputMode)value && panel.Settings.SubfolderName == "Converted" &&
                panel.Settings.CollisionPolicy == BatchCollisionPolicy.Overwrite);
        }
        panel.Basic.Dispose();
    }

    private static void OutputRestart()
    {
        using var s = new Session();
        string folder = Path.Combine(s.Root, "Zvolená složka");
        Find<ComboBox>(s.View, "OutputLocation").SelectedIndex = 0;
        Find<TextBox>(s.View, "OutputDirectory").Text = folder;
        Edit(s, dialog => Find<CheckBox>(dialog, "PreserveTree").Checked = true, true);
        Find<ComboBox>(s.View, "OutputLocation").SelectedIndex = 1;
        Load(s, new ImageBatchInput(s.A));
        s.View.StartBatch(); Finish(s);
        Check(s.View.LastBatchRequest!.Settings is { OutputMode: BatchOutputMode.ConvertedBesideSource, OutputDirectory: null });
        Check(!Directory.Exists(folder) && s.View.LastBatchResult!.Items.All(i => i.State == BatchItemState.Completed));
        Until(s.Module.ShutdownAsync(CancellationToken.None));
        string file = Directory.GetFiles(s.Root, "workspace.json", SearchOption.AllDirectories).Single();
        using var reopened = new ImageConverterModule();
        reopened.Initialize(new(Path.GetDirectoryName(file)!, s.Tasks, CancellationToken.None));
        var view = (ConverterWorkspace)reopened.Screen;
        Check(view.Settings is { OutputMode: BatchOutputMode.ConvertedBesideSource, OutputDirectory: null });
        Find<ComboBox>(view, "OutputLocation").SelectedIndex = 0;
        Check(view.Settings.OutputMode == BatchOutputMode.PreserveDirectoryTree && view.Settings.OutputDirectory == folder);
        Until(reopened.ShutdownAsync(CancellationToken.None));
        s.SameSources();
    }

    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint window, int message, nint key, nint data);

    private static void DragSplitter(SplitContainer split, int change)
    {
        var bar = split.SplitterRectangle;
        var start = new Point(bar.Left + bar.Width / 2, bar.Top + bar.Height / 2);
        var end = split.Orientation == Orientation.Vertical ? new Point(start.X + change, start.Y) : new Point(start.X, start.Y + change);
        static int Pack(Point p) => p.X | p.Y << 16;
        int original = split.SplitterDistance;
        SendMessage(split.Handle, 0x201, 1, Pack(start));
        SendMessage(split.Handle, 0x200, 1, Pack(end));
        SendMessage(split.Handle, 0x202, 0, Pack(end));
        Check(Math.Abs(split.SplitterDistance - original - change) <= 2, $"Drag {original} + {change} -> {split.SplitterDistance}");
    }

    internal static void Adaptive()
    {
        using var s = new Session();
        s.Shell.ClientSize = new(1440, 900);
        Application.DoEvents();
        var split = Find<SplitContainer>(s.View, "ImageWorkspaceSplit");
        var toggle = Find<Button>(s.View, "TogglePreview");
        Check(split.Orientation == Orientation.Vertical && !split.Panel2Collapsed);
        DragSplitter(split, -48);
        int width = split.Panel2.Width;
        s.Shell.ClientSize = new(1060, 900); Application.DoEvents();
        Check(split.Orientation == Orientation.Horizontal);
        DragSplitter(split, -60);
        int height = split.Panel2.Height;
        Load(s, new ImageBatchInput(s.Images));
        Select(s, 0); Pump(() => s.View.PreviewImage is not null);
        toggle.PerformClick();
        Check(split.Panel2Collapsed && split.Panel1.ClientSize == split.ClientSize && s.View.PreviewImage is null && s.List.SelectedIndices.Contains(0));
        s.List.SelectedIndices.Clear();
        s.List.Items[1].Selected = s.List.Items[1].Focused = true;
        Pump(() => s.View.SelectedPaths.Contains(s.View.VisibleItems[1].Path));
        Check(s.View.PreviewPath is null && s.View.PreviewImage is null);
        s.Shell.SetTheme(HubTheme.Light); toggle.PerformClick();
        Pump(() => s.View.PreviewImage is not null);
        Check(s.View.PreviewPath == s.View.VisibleItems[1].Path && Math.Abs(split.Panel2.Height - height) <= 1);
        s.Shell.ClientSize = new(1060, 530); Application.DoEvents();
        Check(split.Panel2.Height < height, $"Preview was not constrained: {split.Panel2.Height}/{height}");
        s.Shell.ClientSize = new(1060, 900); Application.DoEvents();
        Check(Math.Abs(split.Panel2.Height - height) <= 1, $"Restored height {split.Panel2.Height}/{height}");
        s.Shell.ClientSize = new(1440, 900); Application.DoEvents();
        Check(Math.Abs(split.Panel2.Width - width) <= 1, $"Restored width {split.Panel2.Width}/{width}");
        s.Shell.SetTheme(HubTheme.Dark);
        toggle.PerformClick();
        s.Shell.Close(); Pump(() => s.Shell.IsDisposed);
        string file = Directory.GetFiles(s.Root, "workspace.json", SearchOption.AllDirectories).Single();
        using var restart = new ImageConverterModule();
        restart.Initialize(new(Path.GetDirectoryName(file)!, s.Tasks, CancellationToken.None));
        using var host = new Form { ClientSize = new(1440, 900) };
        host.Controls.Add(restart.Screen); host.Show(); Application.DoEvents();
        var restored = Find<SplitContainer>(restart.Screen, "ImageWorkspaceSplit");
        Check(restored.Panel2Collapsed && restored.Panel1.Size == restored.ClientSize);
        Find<Button>(restart.Screen, "TogglePreview").PerformClick();
        Check(Math.Abs(restored.Panel2.Width - width) <= 1);
        host.ClientSize = new(1060,900); Application.DoEvents();
        Check(Math.Abs(restored.Panel2.Height - height) <= 1);
        // Exercise the workspace's logical-to-device layout at a simulated 150% scale.
        restart.Screen.Scale(new SizeF(1.5f, 1.5f));
        host.ClientSize = new(1590, 1350); Application.DoEvents();
        Check(Math.Abs(restored.Panel2.Height - height * 1.5) <= 2, $"Scaled height {restored.Panel2.Height}/{height}");
        restart.ShutdownAsync(CancellationToken.None).GetAwaiter().GetResult();
    }
    private static void Many(Session s, int count)
    {
        string root = Path.Combine(s.Root, "batch"); Directory.CreateDirectory(root);
        for (int i = 0; i < count; i++) File.Copy(i % 2 == 0 ? s.A : s.B, Path.Combine(root, $"fotografie-{i:D4}.png"));
        Find<ComboBox>(s.View, "OutputLocation").SelectedIndex = 0;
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
        Check(ReferenceEquals(request, s.View.LastBatchRequest) && !s.View.AdvancedOpen);
        Finish(s); Check(s.View.LastBatchResult!.Items.All(i => i.State == BatchItemState.Completed)); s.SameSources();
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
            Edit(s, dialog =>
            {
                fonts.Apply(dialog, scale); Application.DoEvents();
                var tabs = All(dialog).OfType<TabControl>().Single();
                var footer = Find<Button>(dialog, "ApplySettings").Parent!;
                Check(tabs.TabCount == 5 && dialog.ClientRectangle.Contains(footer.Bounds) && tabs.Height >= 120 * scale,
                    "Advanced settings panel does not fit at " + size + " " + scale);
                var inView = s.View.RectangleToClient(dialog.RectangleToScreen(dialog.ClientRectangle));
                Check(s.View.ClientRectangle.Contains(inView), $"Panel outside the workspace: {inView} / {s.View.ClientRectangle}");
            }, false);
            Evidence.Add(new { test = "logical-scale geometry", scale, theme = theme.ToString(), window = s.Shell.Size, workspace = s.View.Size, list = s.List.Bounds,
                physicalDeviceDpi = s.View.DeviceDpi, physicalMonitorTransition = false });
        }
    }
    internal sealed class ScaledFonts : IDisposable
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
        Directory.CreateDirectory(directory); using var s = new Session(); s.Shell.ClientSize = new(1120, 700);
        Load(s, new ImageBatchInput(s.Images)); Select(s, 1); Pump(() => s.View.PreviewImage is not null);
        Find<ComboBox>(s.View, "OutputLocation").SelectedIndex = 0;
        Find<TextBox>(s.View, "OutputDirectory").Text = Path.Combine(s.Root, "Hotové fotografie");
        Edit(s, dialog => Find<ComboBox>(dialog, "ResizeMode").SelectedIndex = 1, true);
        foreach (var theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            Find<ComboBox>(s.View, "OutputFormat").SelectedIndex = 0;
            s.Shell.SetTheme(theme);
            var location = Find<ComboBox>(s.View, "OutputLocation");
            foreach (int index in new[] { 1, 2, 0 })
            {
                location.SelectedIndex = index;
                Save(s, directory, $"destination-{index}-{theme.ToString().ToLowerInvariant()}");
            }
            Save(s, directory, "basic-" + theme.ToString().ToLowerInvariant());
            Find<ComboBox>(s.View, "OutputFormat").SelectedIndex = 1;
            Edit(s, dialog =>
            {
                var tabs = All(dialog).OfType<TabControl>().Single();
                for (int index = 0; index < tabs.TabCount; index++)
                {
                    tabs.SelectedIndex = index;
                    Save(s, directory, $"advanced-{index + 1}-{theme.ToString().ToLowerInvariant()}");
                }
            }, false);
        }
        s.Shell.SetTheme(HubTheme.Dark); Many(s, 180); Find<ComboBox>(s.View, "OutputFormat").SelectedIndex = 3;
        s.View.StartBatch(); Pump(() => s.View.CurrentProgress is { Active: > 0 }, 40); Save(s, directory, "progress"); Finish(s);
        Select(s, 0); Pump(() => s.View.PreviewImage is not null && Settled(s)); Save(s, directory, "results");
        s.Shell.Size = s.Shell.MinimumSize; Application.DoEvents(); Toolbar(s); Save(s, directory, "minimum");
        var hashes = s.View.Outcomes.Values.Where(r => r.Result.Image?.OutputPath is not null).ToDictionary(r => r.Result.Image!.OutputPath!, r => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(r.Result.Image!.OutputPath!))));
        Evidence.Add(new { test = "live screenshots and outputs", capture = "PrintWindow client area of displayed real MainForm", result = s.View.LastBatchResult, hashes }); s.SameSources();
    }
    private static void Save(Session s, string directory, string name, Form? target = null)
    {
        var window = target ?? s.Shell;
        Check(Screen.FromControl(s.Shell).Bounds.Contains(s.Shell.RectangleToScreen(s.Shell.ClientRectangle)), "Capture would include an offscreen region: " + name);
        window.Refresh(); Application.DoEvents(); using var image = new Bitmap(window.ClientSize.Width, window.ClientSize.Height);
        using var graphics = Graphics.FromImage(image); nint dc = graphics.GetHdc();
        try { Check(PrintWindow(window.Handle, dc, 1), "Live screenshot failed"); } finally { graphics.ReleaseHdc(dc); }
        image.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
    }
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint dc, uint flags);
}
