using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using RadimHub.Contracts;
using RadimHub.ImageProcessing;
using RadimHub.Modules.ImageConverter;
using static ImageWorkspaceTests;

/// <summary>
/// IC-C C3: the editors of the geometry steps, the anchor and fill pickers, the format parameters of U-04 and the
/// non-modal advanced settings panel with its working draft, Apply and Cancel and the batch snapshot.
/// </summary>
internal static class IccPanelTests
{
    internal static void Register(Action<string, Action> run, string? screenshots)
    {
        run("IC-C editor: crop, automatic crop, canvas and border steps are edited per selected instance", StepEditors);
        run("IC-C editor: resize modes, aspect ratio presets, filter help and the pad anchor", ResizeEditor);
        run("IC-C editor: anchor picker keys and accessibility, fill colours with opacity", Pickers);
        run("IC-C editor: format parameters only for the relevant format (U-04)", FormatParameters);
        run("IC-C editor: predicted size or unknown size", Prediction);
        run("IC-C panel: non-modal draft, state texts, Apply, Cancel, keys and the batch snapshot", NonModal);
        if (screenshots is not null) run("IC-C panel captures: themes, step editors, scale and the smallest window", () => Captures(screenshots));
    }

    private static void Check(bool condition, string message = "Assertion failed") { if (!condition) throw new InvalidOperationException(message); }
    private static T Find<T>(Control root, string name) where T : Control => root.Controls.Find(name, true).OfType<T>().Single();
    private static void Click(Control root, string name)
    {
        var button = Find<Button>(root, name);
        Check(button.Enabled && button.Visible, name + " is not available");
        button.PerformClick(); Application.DoEvents();
    }
    private static bool Shown(Control root, string name) => Find<Control>(root, name).Visible;

    private static (Form Host, ConverterSettingsPanel Panel) Host()
    {
        var host = new Form { ClientSize = new(460, 900), StartPosition = FormStartPosition.Manual, Location = new(30, 30), ShowInTaskbar = false };
        var panel = new ConverterSettingsPanel();
        host.Controls.Add(panel);
        host.Show();
        var tabs = panel.Controls.OfType<RadimHub.Controls.FluentTabControl>().Single();
        tabs.SelectedIndex = tabs.TabPages.Cast<TabPage>().ToList().FindIndex(page => page.Text == "Úpravy obrazu");
        Application.DoEvents();
        return (host, panel);
    }

    private static void StepEditors()
    {
        var (host, panel) = Host();
        using var _ = host;
        var list = Find<ListBox>(panel, "PipelineSteps");

        // Manual crop: margins in px, then a rectangle in %, then an aspect ratio with an anchor.
        Click(panel, "AddCropStep");
        Check(panel.Steps.Count == 3 && panel.SelectedStepIndex == 2 && panel.Steps[2] is CropOperation);
        Check(Shown(panel, "CropMode") && Shown(panel, "CropA") && !Shown(panel, "ResizeMode") && !Shown(panel, "TrimWhite") && !Shown(panel, "CropRatioAnchor"));
        Find<NumericUpDown>(panel, "CropA").Value = 12; Find<NumericUpDown>(panel, "CropD").Value = 4;
        Check(panel.Steps[2] is CropOperation { Mode: CropMode.Margins, Margins: { Left: 12, Top: 0, Right: 0, Bottom: 4 } }, "Crop margins not written");
        // IC-C5: white, manual and automatic crop are named distinctly in the buttons and in the step list.
        Check(Find<Button>(panel, "AddTrimStep").Text == "+ Bílý ořez" && Find<Button>(panel, "AddCropStep").Text == "+ Ruční ořez" &&
            Find<Button>(panel, "AddAutoCropStep").Text == "+ Automatický ořez", "Crop buttons are not named distinctly");
        Check(list.Items[0]!.ToString()!.StartsWith("Bílý ořez · práh") && list.Items[2]!.ToString()!.StartsWith("Ruční ořez okrajů 12 / 0 / 0 / 4 px"),
            $"Step list: {list.Items[0]} | {list.Items[2]}");
        Check(panel.Settings.Pipeline is { } pipeline && pipeline.Operations.Length == 3, "Steps are not sent as a pipeline");
        Find<ComboBox>(panel, "CropMode").SelectedIndex = (int)CropMode.Rectangle;
        Find<ComboBox>(panel, "CropUnit").SelectedIndex = 1;
        Find<NumericUpDown>(panel, "CropA").Value = 10.5m; Find<NumericUpDown>(panel, "CropB").Value = 0;
        Find<NumericUpDown>(panel, "CropC").Value = 50; Find<NumericUpDown>(panel, "CropD").Value = 25;
        Check(panel.Steps[2] is CropOperation { Mode: CropMode.Rectangle, Unit: GeometryUnit.Percent, X: 10.5, Width: 50, Height: 25, Margins.Left: 0 },
            "Crop rectangle in percent not written");
        Find<ComboBox>(panel, "CropMode").SelectedIndex = (int)CropMode.AspectRatio;
        Check(Shown(panel, "CropRatioPreset") && Shown(panel, "CropRatioAnchor") && !Shown(panel, "CropA") && !Shown(panel, "CropUnit"));
        Find<ComboBox>(panel, "CropRatioPreset").SelectedIndex = 4; // 16 : 9
        Find<AnchorPicker>(panel, "CropRatioAnchor").Value = CropAnchor.Right;
        Check(panel.Steps[2] is CropOperation { Mode: CropMode.AspectRatio, Ratio: { Width: 16, Height: 9 }, Anchor: CropAnchor.Right, Width: 0 },
            "Crop ratio not written: " + panel.Steps[2]);
        Find<NumericUpDown>(panel, "CropRatioWidth").Value = 7;
        Check(Find<ComboBox>(panel, "CropRatioPreset").SelectedIndex == 0, "A custom ratio still shows a preset");

        // A second crop step is an independent instance: its editor starts from its own values.
        Click(panel, "AddCropStep");
        Check(panel.SelectedStepIndex == 3 && Find<ComboBox>(panel, "CropMode").SelectedIndex == (int)CropMode.Margins);
        Find<NumericUpDown>(panel, "CropB").Value = 3;
        list.SelectedIndex = 2; Application.DoEvents();
        Check(Find<ComboBox>(panel, "CropMode").SelectedIndex == (int)CropMode.AspectRatio && Find<NumericUpDown>(panel, "CropRatioWidth").Value == 7
            && Find<AnchorPicker>(panel, "CropRatioAnchor").Value == CropAnchor.Right, "Selecting the first crop did not load its values");
        Check(panel.Steps[3] is CropOperation { Margins.Top: 3 } && panel.Steps[2] is CropOperation { Ratio.Width: 7 });

        // Automatic crop: the colour only for the reference colour mode; the tolerance caption follows the mode.
        Click(panel, "AddAutoCropStep");
        Check(panel.Steps[panel.SelectedStepIndex] is AutoCropOperation && Shown(panel, "AutoCropMode") && !Shown(panel, "AutoCropColorPicker"));
        Check(list.Items[panel.SelectedStepIndex]!.ToString()!.StartsWith("Automatický ořez"), "Automatic crop list text: " + list.Items[panel.SelectedStepIndex]);
        Find<ComboBox>(panel, "AutoCropMode").SelectedIndex = (int)AutoCropMode.ReferenceColor;
        Check(Shown(panel, "AutoCropColorPicker"));
        Find<ComboBox>(panel, "AutoCropColor").SelectedIndex = 1; // black
        Find<NumericUpDown>(panel, "AutoCropTolerance").Value = 30; Find<NumericUpDown>(panel, "AutoCropPadding").Value = 2;
        Check(panel.Steps[panel.SelectedStepIndex] is AutoCropOperation { Mode: AutoCropMode.ReferenceColor, Tolerance: 30, Padding: 2 } auto
            && auto.Color == new RgbaColor(0, 0, 0), "Automatic crop not written");
        Find<ComboBox>(panel, "AutoCropMode").SelectedIndex = (int)AutoCropMode.Transparent;
        Check(!Shown(panel, "AutoCropColorPicker") && panel.Steps[panel.SelectedStepIndex] is AutoCropOperation { Mode: AutoCropMode.Transparent } t
            && t.Color == RgbaColor.Transparent, "Transparent mode kept a colour");

        // Canvas: a ratio (default 1 : 1, white), then an exact size with a transparent fill and explicit shrinking.
        Click(panel, "AddCanvasStep");
        Check(panel.Steps[panel.SelectedStepIndex] is CanvasOperation { Mode: CanvasMode.AspectRatio, Ratio: { Width: 1, Height: 1 } } c0 && c0.Fill == RgbaColor.White);
        Check(Shown(panel, "CanvasRatioPreset") && !Shown(panel, "CanvasWidth") && !Shown(panel, "CanvasShrink") && Shown(panel, "CanvasAnchor"));
        Find<ComboBox>(panel, "CanvasMode").SelectedIndex = (int)CanvasMode.Exact;
        Check(Shown(panel, "CanvasWidth") && Shown(panel, "CanvasShrink") && !Shown(panel, "CanvasRatioPreset"));
        Find<NumericUpDown>(panel, "CanvasWidth").Value = 800; Find<NumericUpDown>(panel, "CanvasHeight").Value = 600;
        Find<ComboBox>(panel, "CanvasFill").SelectedIndex = 2; // transparent
        Find<CheckBox>(panel, "CanvasShrink").Checked = true;
        Find<AnchorPicker>(panel, "CanvasAnchor").Value = CropAnchor.BottomLeft;
        Check(panel.Steps[panel.SelectedStepIndex] is CanvasOperation { Mode: CanvasMode.Exact, Width: 800, Height: 600, Shrink: CanvasShrink.Crop,
            Anchor: CropAnchor.BottomLeft, Ratio: null } c1 && c1.Fill == RgbaColor.Transparent, "Canvas not written");
        Find<ComboBox>(panel, "CanvasMode").SelectedIndex = (int)CanvasMode.Relative;
        Check(Find<NumericUpDown>(panel, "CanvasWidth").Minimum < 0, "Relative canvas cannot shrink");

        // Border: pixels, then percent; switching the step off keeps the values.
        Click(panel, "AddBorderStep");
        int border = panel.SelectedStepIndex;
        Find<NumericUpDown>(panel, "BorderLeft").Value = 5; Find<ComboBox>(panel, "BorderFill").SelectedIndex = 1;
        Check(panel.Steps[border] is BorderOperation { Unit: GeometryUnit.Pixels, Edges: { Left: 5, Top: 10 } } b0 && b0.Fill == new RgbaColor(0, 0, 0));
        Find<ComboBox>(panel, "BorderUnit").SelectedIndex = 1; Find<NumericUpDown>(panel, "BorderTop").Value = 2.5m;
        Check(panel.Steps[border] is BorderOperation { Unit: GeometryUnit.Percent, Edges.Top: 2.5 });
        Find<CheckBox>(panel, "StepEnabled").Checked = false;
        Check(panel.Steps[border] is BorderOperation { Enabled: false, Edges.Top: 2.5 } && list.Items[border]!.ToString()!.EndsWith("vypnuto"));
        Find<CheckBox>(panel, "StepEnabled").Checked = true;

        // A disabled step is validated too: an impossible canvas is reported even when off.
        list.SelectedIndex = panel.Steps.ToList().FindIndex(s => s is CanvasOperation); Application.DoEvents();
        Find<ComboBox>(panel, "CanvasMode").SelectedIndex = (int)CanvasMode.Exact;
        Find<NumericUpDown>(panel, "CanvasWidth").Value = 0;
        Find<CheckBox>(panel, "StepEnabled").Checked = false;
        Check(Find<Label>(panel, "PipelineProblems").Visible, "A disabled invalid step is not reported");
        Find<NumericUpDown>(panel, "CanvasWidth").Value = 640;
        Check(!Find<Label>(panel, "PipelineProblems").Visible, Find<Label>(panel, "PipelineProblems").Text);

        // Limit: all add buttons are disabled at 16 steps.
        while (panel.Steps.Count < ImageEditPipeline.MaxOperations) Click(panel, "AddBorderStep");
        foreach (string name in new[] { "AddResizeStep", "AddTrimStep", "AddCropStep", "AddAutoCropStep", "AddCanvasStep", "AddBorderStep" })
            Check(!Find<Button>(panel, name).Enabled, name + " enabled at the limit");

        // Cancel restores the steps of the edit start.
        var before = panel.Steps.ToArray();
        panel.BeginEdit(null);
        Click(panel, "RemoveStep"); Find<NumericUpDown>(panel, "BorderLeft").Value = 99;
        panel.EndEdit(false);
        Check(panel.Steps.SequenceEqual(before), "Cancel did not restore the IC-C steps");
    }

    private static void ResizeEditor()
    {
        var (host, panel) = Host();
        using var _ = host;
        var mode = Find<ComboBox>(panel, "ResizeMode");
        Check(mode.Items.Count == Enum.GetValues<ImageResizeMode>().Length, "Not every resize mode is offered");
        Check(!Shown(panel, "ResampleFilter"), "The filter is shown without a resize");

        mode.SelectedIndex = (int)ImageResizeMode.Width;
        Check(Shown(panel, "ResampleFilter") && Find<ComboBox>(panel, "ResampleFilter").SelectedIndex == 0 && panel.Settings.Pipeline is null,
            "A Lanczos resize in the default order is no longer the fixed options");
        string lanczos = Find<Label>(panel, "ResampleFilterHelp").Text;
        Find<ComboBox>(panel, "ResampleFilter").SelectedIndex = (int)ResampleFilter.NearestNeighbor;
        Check(Find<Label>(panel, "ResampleFilterHelp").Text != lanczos && Find<Label>(panel, "ResampleFilterHelp").Text.Contains("pixel art"));
        Check(panel.Steps[1] is ResizeOperation { Filter: ResampleFilter.NearestNeighbor } && panel.Settings.Pipeline is not null,
            "A non-default filter must go to the engine as a pipeline");
        Find<ComboBox>(panel, "ResampleFilter").SelectedIndex = 0;
        Check(panel.Settings.Pipeline is null);

        // Pad: the 3 × 3 picker places the image; the hidden FillCrop anchor stays as stored.
        mode.SelectedIndex = (int)ImageResizeMode.Pad;
        Check(Shown(panel, "CropAnchor") && Shown(panel, "PaddingColorPicker"));
        Find<AnchorPicker>(panel, "CropAnchor").Value = CropAnchor.TopRight;
        Check(panel.Steps[1] is ResizeOperation { PadAnchor: CropAnchor.TopRight, Resize.Anchor: CropAnchor.Center } && panel.Settings.Pipeline is not null);
        Find<AnchorPicker>(panel, "CropAnchor").Value = CropAnchor.Center;
        Check(panel.Settings.Pipeline is null, "A centred pad must stay the fixed options");

        // Cover and Stretch: both sides, no fill or anchor.
        foreach (var m in new[] { ImageResizeMode.Cover, ImageResizeMode.Stretch })
        {
            mode.SelectedIndex = (int)m;
            Check(Shown(panel, "TargetWidth") && Shown(panel, "TargetHeight") && !Shown(panel, "PaddingColorPicker") && !Shown(panel, "CropAnchor"), m.ToString());
            Check(panel.Steps[1] is ResizeOperation { Resize: { Width: not null, Height: not null } } r && r.Resize.Mode == m);
        }

        // Aspect ratio: preset, strategy, target side; the anchor for cropping and padding, the fill for padding only.
        mode.SelectedIndex = (int)ImageResizeMode.AspectRatio;
        Check(Shown(panel, "RatioPreset") && Shown(panel, "AspectFit") && Shown(panel, "AspectTarget") && !Shown(panel, "TargetWidth"));
        Find<ComboBox>(panel, "RatioPreset").SelectedIndex = 2; // 4 : 3
        Find<ComboBox>(panel, "AspectFit").SelectedIndex = (int)AspectFit.Pad;
        Check(Shown(panel, "PaddingColorPicker") && Shown(panel, "CropAnchor"));
        Find<ComboBox>(panel, "AspectTarget").SelectedIndex = 1;
        Check(Shown(panel, "TargetWidth") && !Shown(panel, "TargetHeight"));
        Find<NumericUpDown>(panel, "TargetWidth").Value = 640;
        Check(panel.Steps[1] is ResizeOperation { Ratio: { Width: 4, Height: 3 }, Fit: AspectFit.Pad, Resize: { Mode: ImageResizeMode.AspectRatio, Width: 640, Height: null } },
            "Aspect ratio not written: " + panel.Steps[1]);
        Find<ComboBox>(panel, "AspectFit").SelectedIndex = (int)AspectFit.Stretch;
        Check(!Shown(panel, "PaddingColorPicker") && !Shown(panel, "CropAnchor"));
        Check(panel.Settings.Pipeline!.Problems().Count == 0);
        Find<ComboBox>(panel, "RatioPreset").SelectedIndex = 0;
        Find<NumericUpDown>(panel, "RatioWidth").Value = 1; Find<NumericUpDown>(panel, "RatioHeight").Value = 101;
        Check(Find<Label>(panel, "PipelineProblems").Visible, "A ratio over 100 : 1 is not reported");
    }

    private static void Pickers()
    {
        var (host, panel) = Host();
        using var _ = host;
        Find<ComboBox>(panel, "ResizeMode").SelectedIndex = (int)ImageResizeMode.FillCrop;
        var picker = Find<AnchorPicker>(panel, "CropAnchor");
        Check(picker.TabStop && picker.Value == CropAnchor.Center && picker.AccessibilityObject.Value == "střed", picker.AccessibilityObject.Value ?? "");
        var keyDown = typeof(Control).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!;
        void Key(Keys key) => keyDown.Invoke(picker, [new KeyEventArgs(key)]);
        Key(Keys.Up); Key(Keys.Left);
        Check(picker.Value == CropAnchor.TopLeft && panel.Steps[1] is ResizeOperation { Resize.Anchor: CropAnchor.TopLeft });
        Key(Keys.Left); Key(Keys.Up);
        Check(picker.Value == CropAnchor.TopLeft, "The picker left the grid");
        Key(Keys.Down); Key(Keys.Down); Key(Keys.Right); Key(Keys.Right);
        Check(picker.Value == CropAnchor.BottomRight && picker.AccessibleDescription!.Contains(GeometryText.Anchor(CropAnchor.BottomRight)));
        var isInput = typeof(Control).GetMethod("IsInputKey", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Check((bool)isInput.Invoke(picker, [Keys.Left])! && !(bool)isInput.Invoke(picker, [Keys.Tab])!, "Arrows or Tab handled wrongly");
        picker.Size = new(96, 96);
        typeof(Control).GetMethod("OnMouseDown", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(picker, [new MouseEventArgs(MouseButtons.Left, 1, 48, 10, 0)]);
        Check(picker.Value == CropAnchor.Top, "Click did not select the cell");

        // Fill: named colours, custom colour with opacity; the colour survives the step round trip.
        Find<ComboBox>(panel, "ResizeMode").SelectedIndex = (int)ImageResizeMode.Pad;
        var fill = Find<FillColorPicker>(panel, "PaddingColorPicker");
        var kind = Find<ComboBox>(panel, "PaddingColor");
        Check(kind.Items.Cast<string>().SequenceEqual(["Bílá", "Černá", "Průhledná", "Vlastní barva"]));
        Check(!Find<Button>(panel, "PaddingColorCustom").Visible && !Find<NumericUpDown>(panel, "PaddingColorOpacity").Visible);
        kind.SelectedIndex = 2;
        Check(panel.Steps[1] is ResizeOperation r0 && r0.Resize.PaddingColor == RgbaColor.Transparent);
        fill.Color = new RgbaColor(10, 20, 30);
        Check(kind.SelectedIndex == 3 && Find<Button>(panel, "PaddingColorCustom").Visible && Find<Button>(panel, "PaddingColorCustom").Text.Contains("#0A141E"));
        kind.SelectedIndex = 3; // the user works with the custom colour: opacity is offered
        Find<NumericUpDown>(panel, "PaddingColorOpacity").Value = 50;
        Check(panel.Steps[1] is ResizeOperation r1 && r1.Resize.PaddingColor == new RgbaColor(10, 20, 30, 128), "Opacity not written");
        Check(panel.Settings.Pipeline is not null, "A custom fill is not a fixed option");
        kind.SelectedIndex = 0;
        Check(panel.Steps[1] is ResizeOperation r2 && r2.Resize.PaddingColor == RgbaColor.White && !Find<NumericUpDown>(panel, "PaddingColorOpacity").Visible);

        // The JPEG background has no transparency.
        var jpeg = Find<ComboBox>(panel, "JpegBackground");
        Check(jpeg.Items.Cast<string>().SequenceEqual(["Bílá", "Černá", "Vlastní barva"]));
        Find<FillColorPicker>(panel, "JpegBackgroundPicker").Color = new RgbaColor(200, 100, 50, 10);
        Check(Find<FillColorPicker>(panel, "JpegBackgroundPicker").Color == new RgbaColor(200, 100, 50), "JPEG background kept an alpha");
    }

    private static void FormatParameters()
    {
        var (host, panel) = Host();
        using var _ = host;
        var format = Find<ComboBox>(panel.Basic, "OutputFormat");
        string[] all = ["JpegProgressive", "JpegBackgroundPicker", "AvifSpeed", "GifColors", "PngCompression", "WebPLossless"];
        var expected = new Dictionary<ImageFileFormat, string[]>
        {
            [ImageFileFormat.Jpeg] = ["JpegProgressive", "JpegBackgroundPicker"], [ImageFileFormat.Png] = ["PngCompression"],
            [ImageFileFormat.WebP] = ["WebPLossless"], [ImageFileFormat.Avif] = ["AvifSpeed"], [ImageFileFormat.Gif] = ["GifColors"],
            [ImageFileFormat.Tiff] = [], [ImageFileFormat.Bmp] = [],
        };
        var tabs = panel.Controls.OfType<RadimHub.Controls.FluentTabControl>().Single();
        tabs.SelectedIndex = 0; Application.DoEvents();
        foreach (var (f, shown) in expected)
        {
            format.SelectedIndex = (int)f; Application.DoEvents();
            foreach (string name in all)
                Check(Find<Control>(panel, name).Visible == shown.Contains(name), $"{name} visibility wrong for {f}");
        }
        format.SelectedIndex = (int)ImageFileFormat.Jpeg;
        Find<CheckBox>(panel, "JpegProgressive").Checked = true;
        Find<ComboBox>(panel, "JpegBackground").SelectedIndex = 1;
        Check(panel.Settings.Conversion is { JpegProgressive: true } j && j.JpegBackground == new RgbaColor(0, 0, 0));
        format.SelectedIndex = (int)ImageFileFormat.Avif; Find<NumericUpDown>(panel, "AvifSpeed").Value = 3;
        Check(panel.Settings.Conversion is { AvifSpeed: 3, JpegProgressive: false }, "Progressive JPEG leaked into another format");
        format.SelectedIndex = (int)ImageFileFormat.Gif; Find<NumericUpDown>(panel, "GifColors").Value = 16;
        Check(panel.Settings.Conversion.GifColors == 16);
        var saved = panel.Settings;
        var (host2, restored) = Host();
        using var __ = host2;
        restored.Restore(saved);
        Check(restored.Settings.Conversion is { GifColors: 16, AvifSpeed: 3, Format: ImageFileFormat.Gif } && restored.Settings.Conversion.JpegBackground == new RgbaColor(0, 0, 0),
            "Format parameters did not survive a restore");
    }

    private static void Prediction()
    {
        var (host, panel) = Host();
        using var _ = host;
        var label = Find<Label>(panel, "PredictedSize");
        panel.BeginEdit(new ImageInformation(ImageFileFormat.Png, 400, 300, 8, false, 1, "sRGB", false));
        Click(panel, "AddBorderStep");
        Check(label.Text.Contains("420 × 320"), label.Text);
        Click(panel, "AddCanvasStep");
        Check(label.Text.Contains("420 × 420"), label.Text);
        Click(panel, "AddAutoCropStep");
        Check(label.Text.Contains("neznámý"), label.Text);
        panel.EndEdit(false);
        Check(label.Text.Contains("pro každý obrázek"), label.Text);
    }

    private static void NonModal()
    {
        using var s = new Session();
        var root = Path.Combine(s.Root, "batch"); Directory.CreateDirectory(root);
        for (int i = 0; i < 24; i++) File.Copy(i % 2 == 0 ? s.A : s.B, Path.Combine(root, $"obr-{i:D3}.png"));
        Find<ComboBox>(s.View, "OutputLocation").SelectedIndex = 0;
        Load(s, new ImageBatchInput(root)); Find<TextBox>(s.View, "OutputDirectory").Text = Path.Combine(s.Root, "output");
        Find<ComboBox>(s.View, "OutputFormat").SelectedIndex = (int)ImageFileFormat.Png;
        var applied = s.View.Settings;

        Find<Button>(s.View, "AdvancedSettings").PerformClick(); Application.DoEvents();
        var panel = Find<Panel>(s.View, "AdvancedSettingsPanel");
        Check(s.View.AdvancedOpen && panel.Visible && panel.FindForm() == s.Shell && s.Shell.OwnedForms.Length == 0, "Panel is not inside the workspace");
        Check(s.List.Visible && s.List.Enabled && Find<Button>(s.View, "StartBatch").Enabled, "The list or batch is blocked by the panel");
        // Basic settings edit the same draft (the format decides the parameters of U-04); profiles wait for Apply or Cancel.
        Check(Find<Control>(s.View, "BasicSettings").Enabled && !Find<Button>(s.View, "ProfileMenu").Enabled
            && !Find<Button>(s.View, "SaveProfile").Enabled && !Find<Button>(s.View, "AdvancedSettings").Enabled, "Profiles stay switchable next to the draft");
        var state = Find<Label>(s.View, "AdvancedSettingsState");
        Check(state.Text.Contains("odpovídá použitému"), state.Text);
        Check(Find<Button>(panel, "ApplySettings").Text == "Použít" && Find<Button>(panel, "CloseAdvancedSettings").Text == "Zrušit");

        // The draft differs from the applied settings; the batch takes the applied settings, not the draft.
        Find<ComboBox>(s.View, "OutputFormat").SelectedIndex = (int)ImageFileFormat.WebP;
        Check(state.Text.Contains("nepoužité změny") && s.View.Settings.Conversion.Format == ImageFileFormat.Png, state.Text);
        Find<Button>(s.View, "StartBatch").PerformClick();
        // IC-E6.1: the batch starts after its start record is published (in the background).
        Pump(() => s.View.LastBatchRequest is not null || !s.View.BatchRunning, 30);
        Check(s.View.LastBatchRequest is { } request && request.Settings.Conversion.Format == ImageFileFormat.Png, "The batch used the draft");
        Pump(() => s.View.BatchRunning || s.View.LastBatchResult is not null, 30);
        if (s.View.BatchRunning)
        {
            Check(!Find<Button>(panel, "ApplySettings").Enabled && Find<Label>(panel, "AdvancedSettingsValidation").Visible, "Apply is possible during a batch");
            Pump(() => !s.View.BatchRunning && s.Tasks.IsQuiescent, 120);
        }
        Pump(() => s.Tasks.IsQuiescent, 60); Application.DoEvents();
        Check(s.View.LastBatchResult!.Items.All(i => i.State == BatchItemState.Completed) &&
            Directory.GetFiles(Path.Combine(s.Root, "output")).All(f => f.EndsWith(".png")), "Outputs do not follow the applied settings");
        Check(Find<Button>(panel, "ApplySettings").Enabled && s.View.AdvancedOpen, "Panel lost its draft during the batch");

        // Cancel by Esc throws the draft away; Ctrl+Enter applies.
        var key = typeof(Control).GetMethod("ProcessCmdKey", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Find<Button>(panel, "CloseAdvancedSettings").Focus();
        Check(panel.ContainsFocus, "Focus not in the panel: " + s.Shell.ContainsFocus);
        Check((bool)key.Invoke(s.View, [new Message(), Keys.Escape])!, "Esc not handled");
        Check(!s.View.AdvancedOpen && s.View.Settings.Conversion.Format == ImageFileFormat.Png, "Esc did not cancel: " + s.View.Settings.Conversion.Format);
        Check(Find<Button>(s.View, "ProfileMenu").Enabled && Find<Button>(s.View, "AdvancedSettings").Enabled, "Profiles or the panel button stayed locked");
        Find<Button>(s.View, "AdvancedSettings").PerformClick(); Application.DoEvents();
        Check(Find<ComboBox>(s.View, "OutputFormat").SelectedIndex == (int)ImageFileFormat.Png, "Cancel kept the draft");
        var pages = panel.Controls.Find("ConverterSettings", true).Single().Controls.OfType<RadimHub.Controls.FluentTabControl>().Single();
        pages.SelectedIndex = 1; Application.DoEvents();
        Click(panel, "AddBorderStep");
        Find<Button>(panel, "CloseAdvancedSettings").Focus();
        Check((bool)key.Invoke(s.View, [new Message(), Keys.Control | Keys.Enter])! && !s.View.AdvancedOpen);
        Check(s.View.Settings.Pipeline is { } p && p.Operations.Any(o => o is BorderOperation), "Ctrl+Enter did not apply");
        Check(s.View.ProfileStateText.Length > 0);

        // An invalid draft cannot be applied; closing the tab or restoring data is refused while the panel is open.
        Find<Button>(s.View, "AdvancedSettings").PerformClick(); Application.DoEvents();
        Find<TextBox>(panel, "OutputSubfolder").Text = "../x";
        Check(!Find<Button>(panel, "ApplySettings").Enabled && Find<Label>(panel, "AdvancedSettingsValidation").Text.Contains("podsložky"));
        Check(s.View.PrepareClose() is { } refusal && refusal.Contains("rozšířená nastavení") && !s.View.TryFreezeForRestore());
        Check((bool)key.Invoke(s.View, [new Message(), Keys.Control | Keys.Enter])! && s.View.AdvancedOpen, "An invalid draft was applied");
        Find<Button>(panel, "CloseAdvancedSettings").PerformClick();
        Check(!s.View.AdvancedOpen && s.View.Settings.SubfolderName != "../x");
        Check(applied.Conversion.Format == ImageFileFormat.Png);
        s.SameSources();
    }

    private static void Captures(string directory)
    {
        Directory.CreateDirectory(directory);
        using var s = new Session();
        var normal = s.Shell.ClientSize;
        foreach (var theme in new[] { HubTheme.Light, HubTheme.Dark })
        {
            s.Shell.SetTheme(theme);
            string t = theme.ToString().ToLowerInvariant();
            s.Shell.ClientSize = normal; Application.DoEvents();
            Find<Button>(s.View, "AdvancedSettings").PerformClick(); Application.DoEvents();
            var panel = Find<Panel>(s.View, "AdvancedSettingsPanel");
            var tabs = panel.Controls.Find("ConverterSettings", true).Single().Controls.OfType<RadimHub.Controls.FluentTabControl>().Single();
            try
            {
                Check(panel.Dock == DockStyle.Right && s.List.Visible, "Wide window must keep the list next to the panel");
                tabs.SelectedIndex = 0; Find<ComboBox>(s.View, "OutputFormat").SelectedIndex = (int)ImageFileFormat.Jpeg;
                Save(s, directory, $"format-jpeg-{t}");
                tabs.SelectedIndex = 1;
                Find<ComboBox>(panel, "ResizeMode").SelectedIndex = (int)ImageResizeMode.AspectRatio;
                Find<ComboBox>(panel, "AspectFit").SelectedIndex = (int)AspectFit.Pad;
                Save(s, directory, $"resize-aspect-{t}");
                foreach (var (button, name) in new[] { ("AddCropStep", "crop"), ("AddAutoCropStep", "autocrop"), ("AddCanvasStep", "canvas"), ("AddBorderStep", "border") })
                {
                    Find<Button>(panel, button).PerformClick(); Application.DoEvents();
                    if (name == "crop") Find<ComboBox>(panel, "CropMode").SelectedIndex = (int)CropMode.AspectRatio;
                    if (name == "autocrop") Find<ComboBox>(panel, "AutoCropMode").SelectedIndex = (int)AutoCropMode.ReferenceColor;
                    if (name == "border") { Find<ComboBox>(panel, "BorderFill").SelectedIndex = 3; Find<FillColorPicker>(panel, "BorderFillPicker").Color = new RgbaColor(30, 90, 160, 128); }
                    var anchor = Find<AnchorPicker>(panel, name == "crop" ? "CropRatioAnchor" : "CanvasAnchor");
                    if (anchor.Visible) anchor.Focus();
                    Save(s, directory, $"step-{name}-{t}");
                    Fields(Find<Control>(panel, "PipelineSteps").Parent!, name);
                }
                // The smallest window gives the panel the whole surface; footer and tabs stay reachable.
                s.Shell.Size = s.Shell.MinimumSize; Application.DoEvents();
                Check(panel.Dock == DockStyle.Fill && !Find<Control>(s.View, "ConverterWork").Visible, "Narrow window did not give the panel the surface");
                var footer = Find<Control>(panel, "AdvancedSettingsFooter");
                Check(panel.ClientRectangle.Contains(footer.Bounds) && tabs.Height >= 120 && Find<Button>(panel, "ApplySettings").Visible);
                Save(s, directory, $"minimum-{t}");
            }
            finally { if (s.View.AdvancedOpen) Find<Button>(panel, "CloseAdvancedSettings").PerformClick(); }
            s.Shell.ClientSize = normal; Application.DoEvents();
            Check(Find<Control>(s.View, "ConverterWork").Visible, "List not back after closing the panel");
        }
    }

    /// <summary>Every visible field follows its own caption: late-created combo boxes must not move in the flow.</summary>
    private static void Fields(Control page, string step)
    {
        var visible = page.Controls.Cast<Control>().Where(c => c.Visible).ToList();
        for (int i = 0; i < visible.Count; i++)
            if (visible[i] is ComboBox or NumericUpDown or AnchorPicker or FillColorPicker)
                Check(i > 0 && visible[i - 1] is Label, $"{visible[i].Name} has no caption above it on the {step} step");
        Check(visible.Select(c => c.Top).SequenceEqual(visible.Select(c => c.Top).Order()), "Fields are not in flow order on the " + step + " step");
    }

    private static void Save(Session s, string directory, string name)
    {
        s.Shell.Refresh(); Application.DoEvents();
        using var image = new Bitmap(s.Shell.ClientSize.Width, s.Shell.ClientSize.Height);
        using (var graphics = Graphics.FromImage(image))
        {
            nint dc = graphics.GetHdc();
            try { Check(PrintWindow(s.Shell.Handle, dc, 3), "Live screenshot failed"); } finally { graphics.ReleaseHdc(dc); }
        }
        image.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
    }
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint dc, uint flags);
}
