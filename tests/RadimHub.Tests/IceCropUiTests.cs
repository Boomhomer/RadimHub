using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using RadimHub.Contracts;
using RadimHub.ImageProcessing;
using RadimHub.Modules.ImageConverter;
using static ImageWorkspaceTests;

/// <summary>
/// IC-E2: the graphic crop editor in the result preview. It shows the input of the edited step, edits the same CropOperation
/// of the draft by its stable ID as the numeric editor, stays exact under zoom and with a reduced display, keeps the area in
/// the image, and Apply or Cancel of the panel decide about it. Only isolated temporary data folders are used.
/// </summary>
internal static class IceCropUiTests
{
    internal static void Register(Action<string, Action> run, string? screenshots)
    {
        run("IC-E2 crop editor: step input, drag, move, handles, ratio, units and the numeric editor on the same step", EditorFlow);
        run("IC-E2 crop editor: zoomed view, keyboard, a smaller image refuses absolute pixels, Cancel and Apply", ZoomCancelApply);
        run("IC-E2 crop overlay: reduced display, odd and tiny inputs, high zoom, limits and ratio lock", OverlayGeometry);
        run("IC-E2 crop steps by stable ID, ratio crops not editable, exact percentages survive numeric edits", StepsAndPrecision);
        if (screenshots is not null) run("IC-E2 captures: crop editor in Light and Dark and in the smallest window", () => Captures(screenshots));
    }

    private static void Check(bool condition, string message = "Assertion failed") { if (!condition) throw new InvalidOperationException(message); }
    private static T Find<T>(Control root, string name) where T : Control => root.Controls.Find(name, true).OfType<T>().Single();
    private static ConverterSettingsPanel Panel(Session s) => Find<ConverterSettingsPanel>(s.View, "ConverterSettings");

    private static void Edits(Session s)
    {
        var tabs = Panel(s).Controls.OfType<RadimHub.Controls.FluentTabControl>().Single();
        tabs.SelectedIndex = tabs.TabPages.Cast<TabPage>().ToList().FindIndex(page => page.Text == "Úpravy obrazu");
        Application.DoEvents();
    }

    private static void Click(Control root, string name)
    {
        var button = Find<Button>(root, name);
        Check(button.Enabled && button.Visible, name + " is not available");
        button.PerformClick(); Application.DoEvents();
    }

    /// <summary>Opens the panel, adds a manual crop after the selected step and starts its graphic editing.</summary>
    internal static CropOperation StartCrop(Session s)
    {
        if (!s.View.AdvancedOpen) { s.View.OpenAdvanced(); Application.DoEvents(); }
        Edits(s);
        Click(Panel(s), "AddCropStep");
        var crop = (CropOperation)Panel(s).Steps[Panel(s).SelectedStepIndex];
        Click(Panel(s), "EditCropInPreview");
        Check(s.View.CropEditStepForTest == crop.Id, "editing did not start");
        Ready(s);
        // Exact pixels need more than one screen pixel per image pixel: below 1:1 a screen point covers several image pixels
        // and at exactly 1:1 a rounded screen point may fall on a pixel boundary.
        s.View.PreviewView.ActualSize(); s.View.PreviewView.ZoomBy(2f); Application.DoEvents();
        return crop;
    }

    private static void Ready(Session s) =>
        Pump(() => !s.View.ResultPending && s.View.CropOverlayForTest is { ImageWidth: > 0 } && s.View.PreviewView.Overlay is not null, 120);

    private static CropOperation Draft(Session s, Guid id) => Panel(s).Steps.OfType<CropOperation>().Single(c => c.Id == id);

    private static void Mouse(Control control, string method, MouseButtons button, Point at)
    {
        // The editor reads the physical Shift key during a drag (ratio lock). The tests share the interactive desktop, so a key
        // held by someone else would change the result: wait until no modifier is down (IC-E8, an environment interference).
        if (Control.ModifierKeys != Keys.None)
        {
            Console.WriteLine($"INFO: waiting for physical modifier keys to be released ({Control.ModifierKeys}) before {method}");
            Pump(() => Control.ModifierKeys == Keys.None, 60);
        }
        typeof(Control).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(control, [new MouseEventArgs(button, 1, at.X, at.Y, 0)]);
        Application.DoEvents();
    }

    private static Point At(PrismCompareView view, float x, float y)
    {
        var p = view.Panes().Single().View.ToScreen(new(x, y));
        return new((int)Math.Round(p.X), (int)Math.Round(p.Y));
    }

    /// <summary>Drags in the view between two points given in real image pixels of the step input.</summary>
    internal static void Drag(PrismCompareView view, PointF from, PointF to)
    {
        Mouse(view, "OnMouseDown", MouseButtons.Left, At(view, from.X, from.Y));
        Mouse(view, "OnMouseMove", MouseButtons.Left, At(view, (from.X + to.X) / 2, (from.Y + to.Y) / 2));
        Mouse(view, "OnMouseMove", MouseButtons.Left, At(view, to.X, to.Y));
        Mouse(view, "OnMouseUp", MouseButtons.Left, At(view, to.X, to.Y));
    }

    private static void SendKey(Control control, Keys keys)
    {
        typeof(Control).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(control, [new KeyEventArgs(keys)]);
        Application.DoEvents();
    }

    private static void EditorFlow()
    {
        using var s = new Session();
        Load(s, new ImageBatchInput(s.Images));
        Select(s, 0);
        var applied = s.View.Settings;
        int tasks = s.Tasks.Snapshot.Count;
        var crop = StartCrop(s);
        var view = s.View.PreviewView;
        var overlay = s.View.CropOverlayForTest!;
        // The editor shows the input of the step (resize "none" before it: the oriented source), not the result.
        Check(s.View.ResultPreview is { Kind: ImagePreviewKind.StepInput, Width: 320, Height: 200 } && overlay.ImageWidth == 320 && overlay.ImageHeight == 200,
            "step input: " + s.View.ResultProblem);
        Check(view.Mode == CompareMode.Result && view.ResultLabel == "Vstup kroku ořezu" && Find<Control>(s.View, "CropToolbar").Visible &&
            !Find<ComboBox>(s.View, "PreviewMode").Visible, "editing presentation");
        Check(overlay.HasArea && overlay.Area == new ImageCropArea(0, 0, 320, 200), "zero margins are the whole image: " + overlay.Area);

        // A new area dragged outside the current one (here: the whole image, so from its edge inwards is a handle; start inside a fresh rectangle).
        Find<ComboBox>(Panel(s), "CropMode").SelectedIndex = (int)CropMode.Rectangle;
        Application.DoEvents();
        Check(!overlay.HasArea && s.View.CropProblemForTest is not null, "an empty rectangle has no area");
        Drag(view, new(40, 30), new(200, 150));
        Check(Draft(s, crop.Id) is { Mode: CropMode.Rectangle, Unit: GeometryUnit.Pixels, X: 40, Y: 30, Width: 160, Height: 120 }, "new area: " + Draft(s, crop.Id));
        Check(Find<NumericUpDown>(Panel(s), "CropA").Value == 40 && Find<NumericUpDown>(Panel(s), "CropD").Value == 120, "numeric editor not in line");
        Check(s.View.Settings == applied && s.View.AdvancedOpen, "the editor applied the draft");

        // Move from inside, then the bottom right corner.
        Drag(view, new(100, 80), new(110, 90));
        Check(Draft(s, crop.Id) is { X: 50, Y: 40, Width: 160, Height: 120 }, "move: " + Draft(s, crop.Id));
        Drag(view, new(210, 160), new(230, 170));
        Check(Draft(s, crop.Id) is { X: 50, Y: 40, Width: 180, Height: 130 }, "corner: " + Draft(s, crop.Id));
        // Dragging an edge beyond the image stays inside it.
        Drag(view, new(230, 100), new(400, 100));
        Check(Draft(s, crop.Id) is { X: 50, Width: 270 }, "edge clamp: " + Draft(s, crop.Id));

        // A preset ratio applies at once (largest area of that shape centred in the current one) and then locks the shape.
        Find<ComboBox>(s.View, "CropEditorRatio").SelectedIndex = 2; // 1 : 1
        Application.DoEvents();
        Check(Draft(s, crop.Id) is { X: 120, Y: 40, Width: 130, Height: 130 }, "1:1: " + Draft(s, crop.Id));
        Drag(view, new(250, 170), new(270, 175));
        var square = Draft(s, crop.Id);
        Check(square.Width == square.Height && square.X == 120 && square.Y == 40, "ratio lock on a corner: " + square);

        // The unit converts the same pixels; the stored percentages cut exactly them.
        var before = CropGeometry.Area(square, 320, 200, out _);
        Find<ComboBox>(s.View, "CropEditorUnit").SelectedIndex = 1; Application.DoEvents();
        var percent = Draft(s, crop.Id);
        Check(percent.Unit == GeometryUnit.Percent && CropGeometry.Area(percent, 320, 200, out _) == before && Find<ComboBox>(Panel(s), "CropUnit").SelectedIndex == 1,
            "unit change: " + percent);

        // A numeric edit moves the area of the editor.
        Find<NumericUpDown>(Panel(s), "CropA").Value = 0; Application.DoEvents();
        Check(overlay.Area.X == 0 && overlay.Area.Width == before!.Value.Width, "numeric edit not followed: " + overlay.Area);
        Check(s.View.PreviewInfoText.Contains("Vstup kroku ořezu · 320 × 200 px") && s.View.PreviewInfoText.Contains("uloženo v %"), s.View.PreviewInfoText);

        // Revert returns the values before the graphic editing; Done ends the editing and keeps the draft.
        Click(s.View, "CropEditorRevert");
        Check(Draft(s, crop.Id) == crop, "revert");
        Click(s.View, "CropEditorDone");
        Check(s.View.CropEditStepForTest is null && s.View.PreviewView.Overlay is null && Find<ComboBox>(s.View, "PreviewMode").Visible, "done");
        Check(s.Tasks.Snapshot.Count == tasks && Directory.GetFileSystemEntries(s.Images).Length == 2, "the editor created files or tasks");
        s.SameSources();
    }

    private static void ZoomCancelApply()
    {
        using var s = new Session();
        string small = Path.Combine(s.Root, "small.png");
        using (var image = new Bitmap(100, 80)) { using var g = Graphics.FromImage(image); g.Clear(Color.Coral); image.Save(small, ImageFormat.Png); }
        Load(s, new ImageBatchInput(s.Images), new(small));
        Select(s, s.View.VisibleItems.ToList().FindIndex(i => i.Path != small));
        var applied = s.View.Settings;
        var crop = StartCrop(s);
        var view = s.View.PreviewView;

        // Zoomed in around a point: screen points still map to the same real pixels.
        view.ActualSize(); view.ZoomBy(4f, At(view, 60, 50)); Application.DoEvents();
        Check(Math.Abs(view.Panes().Single().View.Scale - 4) < .001f, "zoom 4× of 1:1: " + view.Panes().Single().View.Scale);
        Find<ComboBox>(Panel(s), "CropMode").SelectedIndex = (int)CropMode.Rectangle; Application.DoEvents();
        Drag(view, new(51, 41), new(71, 53));
        Check(Draft(s, crop.Id) is { X: 51, Y: 41, Width: 20, Height: 12 }, "zoomed drag: " + Draft(s, crop.Id));
        // Keyboard: arrows move, Shift by 10, Ctrl resizes.
        view.Focus();
        SendKey(view, Keys.Right); SendKey(view, Keys.Down | Keys.Shift); SendKey(view, Keys.Right | Keys.Control);
        Check(Draft(s, crop.Id) is { X: 52, Y: 51, Width: 21, Height: 12 }, "keyboard: " + Draft(s, crop.Id));

        // Another, smaller image: the absolute pixels do not fit it; the editor says so instead of inventing an area.
        view.ActualSize(); Application.DoEvents();
        Drag(view, new(10, 10), new(310, 190));
        Select(s, s.View.VisibleItems.ToList().FindIndex(i => i.Path == small));
        Ready(s);
        Check(s.View.CropOverlayForTest!.ImageWidth == 100 && !s.View.CropOverlayForTest.HasArea && s.View.CropProblemForTest!.Contains("přesahuje"),
            "smaller image: " + s.View.CropProblemForTest);
        Check(s.View.PreviewInfoText.Contains("Pixely platí pro všechny obrázky dávky stejně"), s.View.PreviewInfoText);

        // Cancel returns the draft, including the crop, and ends the editing.
        Check(s.View.CloseAdvanced(false));
        Pump(() => !s.View.ResultPending, 60);
        Check(s.View.CropEditStepForTest is null && s.View.Settings == applied && !Panel(s).Steps.Any(step => step.Id == crop.Id), "cancel kept the crop");

        // Apply keeps it: the applied result has the size of the area.
        Select(s, s.View.VisibleItems.ToList().FindIndex(i => i.Path != small));
        crop = StartCrop(s);
        Find<ComboBox>(Panel(s), "CropMode").SelectedIndex = (int)CropMode.Rectangle; Application.DoEvents();
        Drag(s.View.PreviewView, new(20, 10), new(150, 110));
        Check(s.View.CloseAdvanced(true));
        Check(s.View.CropEditStepForTest is null && s.View.Settings.Pipeline!.Operations.OfType<CropOperation>().Single() is { X: 20, Y: 10, Width: 130, Height: 100 },
            "apply lost the crop");
        Find<ComboBox>(s.View, "PreviewMode").SelectedIndex = (int)CompareMode.Result;
        Pump(() => !s.View.ResultPending && s.View.ResultPreview is not null, 120);
        Check(s.View.ResultPreview is { Kind: ImagePreviewKind.Result, Width: 130, Height: 100 }, "applied result size");
        s.SameSources();
    }

    private static void OverlayGeometry()
    {
        using var form = new Form { ClientSize = new(500, 400), ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new(20, 20) };
        var view = new PrismCompareView { Dock = DockStyle.Fill };
        form.Controls.Add(view); form.Show(); Application.DoEvents();
        view.SetMode(CompareMode.Result);

        // A reduced display bitmap: the editor works in real pixels of the input, not in display pixels.
        view.SetResult(new CompareLayer(new Bitmap(100, 50), 1000, 500));
        var overlay = new PrismCropOverlay(view);
        overlay.SetImage(1000, 500); overlay.SetArea(null); view.Overlay = overlay;
        ImageCropArea? last = null; overlay.AreaChanged += (area, final) => { if (final) last = area; };
        Drag(view, new(100, 50), new(900, 450));
        Check(last == new ImageCropArea(100, 50, 800, 400), "reduced display: " + last);
        // Beyond the image the area is clamped; a corner never passes the fixed one.
        Drag(view, new(900, 450), new(5000, 5000));
        Check(last == new ImageCropArea(100, 50, 900, 450), "clamp: " + last);
        Drag(view, new(1000, 500), new(-50, -50));
        Check(last == new ImageCropArea(100, 50, 1, 1), "minimum 1 px: " + last);

        // Odd and tiny input at the highest zoom.
        view.SetResult(new CompareLayer(new Bitmap(3, 5), 3, 5));
        overlay.SetImage(3, 5); overlay.SetArea(new(0, 0, 3, 5));
        view.ZoomBy(1000f); Application.DoEvents();
        Check(view.Panes().Single().View.Scale <= PrismCompareView.MaxScale + .01f, "zoom limit");
        view.Fit(); Application.DoEvents();
        Drag(view, new(3, 5), new(2, 4));
        Check(last == new ImageCropArea(0, 0, 2, 4), "odd input corner: " + last);
        Drag(view, new(1, 2), new(9, 9)); // move from inside, stays in the image
        Check(last == new ImageCropArea(1, 1, 2, 4), "odd input move: " + last);

        // Ratio lock: every gesture keeps the shape inside the image.
        view.SetResult(new CompareLayer(new Bitmap(400, 300), 400, 300));
        overlay.SetImage(400, 300); overlay.SetArea(new(100, 100, 100, 100)); overlay.Ratio = 2;
        Drag(view, new(200, 200), new(380, 290));
        Check(last is { } r && Math.Abs(r.Width / (double)r.Height - 2) < .02 && r.Right <= 400 && r.Bottom <= 300 && r.X == 100 && r.Y == 100, "ratio corner: " + last);
        Drag(view, new(last!.Value.Right, 150), new(390, 150));
        Check(last is { } e && Math.Abs(e.Width / (double)e.Height - 2) < .03 && e.Right <= 400 && e.Bottom <= 300 && e.Y >= 0, "ratio edge: " + last);
        Check(PrismCropOverlay.Inner(new(0, 0, 400, 300), 1) == new ImageCropArea(50, 0, 300, 300), "inner");
        overlay.ReadOnly = true; last = null;
        Drag(view, new(10, 10), new(50, 50));
        Check(last is null, "read-only overlay edited");
    }

    private static void StepsAndPrecision()
    {
        using var s = new Session();
        Load(s, new ImageBatchInput(s.Images));
        Select(s, 0);
        var first = StartCrop(s);
        Click(s.View, "CropEditorDone");
        // A second crop step: the editor edits it by its ID, the first stays as it was.
        var second = StartCrop(s);
        Check(first.Id != second.Id && Panel(s).Steps.OfType<CropOperation>().Count() == 2, "two crop steps");
        Find<ComboBox>(Panel(s), "CropMode").SelectedIndex = (int)CropMode.Rectangle; Application.DoEvents();
        Drag(s.View.PreviewView, new(10, 10), new(110, 60));
        Check(Draft(s, first.Id) == first && Draft(s, second.Id) is { X: 10, Y: 10, Width: 100, Height: 50 }, "steps by ID");
        // The input of the second step is the output of the first (still the whole image here).
        Check(s.View.ResultPreview is { Kind: ImagePreviewKind.StepInput, Width: 320, Height: 200 }, "second step input");

        // An exact percentage of more than two decimals survives an edit of another field of the numeric editor.
        var precise = Draft(s, second.Id) with { Unit = GeometryUnit.Percent, X = 12.345, Y = 3.125, Width = 50, Height = 40 };
        Check(Panel(s).SetDraftCrop(precise));
        Find<NumericUpDown>(Panel(s), "CropD").Value = 41; Application.DoEvents();
        Check(Draft(s, second.Id) is { X: 12.345, Y: 3.125, Width: 50, Height: 41 }, "precision lost: " + Draft(s, second.Id));

        // A ratio crop is placed by its anchor: no graphic editing, the open editor shows it read-only.
        Find<ComboBox>(Panel(s), "CropMode").SelectedIndex = (int)CropMode.AspectRatio; Application.DoEvents();
        Check(s.View.CropOverlayForTest!.ReadOnly && !Find<Button>(Panel(s), "EditCropInPreview").Visible, "ratio crop editable");
        Check(!s.View.BeginCropEdit(Guid.NewGuid()), "unknown step edited");
        // Removing the step ends the editing.
        Click(Panel(s), "RemoveStep");
        Check(s.View.CropEditStepForTest is null, "editing continued without its step");
        Check(s.View.CloseAdvanced(false));
    }

    private static void Captures(string directory)
    {
        Directory.CreateDirectory(directory);
        using var s = new Session();
        Load(s, new ImageBatchInput(s.Images));
        Select(s, 1);
        StartCrop(s);
        Find<ComboBox>(Panel(s), "CropMode").SelectedIndex = (int)CropMode.Rectangle; Application.DoEvents();
        Drag(s.View.PreviewView, new(60, 30), new(260, 170));
        foreach (var theme in new[] { HubTheme.Light, HubTheme.Dark })
        {
            s.Shell.SetTheme(theme); Application.DoEvents();
            Save(s, directory, "crop-editor-" + theme.ToString().ToLowerInvariant());
        }
        // The numeric editor of the same step with the button of the graphic editor and the hint about absolute pixels.
        var hint = Find<Label>(Panel(s), "CropUnitHint");
        ((ScrollableControl)hint.Parent!).ScrollControlIntoView(hint); Application.DoEvents();
        Check(hint.Visible && Find<Button>(Panel(s), "EditCropInPreview").Visible && hint.Text.Contains("procenta"), "crop hint");
        Save(s, directory, "crop-panel-dark");
        Find<ComboBox>(s.View, "CropEditorRatio").SelectedIndex = CropRatioCustom; Application.DoEvents();
        s.Shell.Size = s.Shell.MinimumSize; Application.DoEvents();
        Save(s, directory, "crop-editor-smallest");
        s.View.CloseAdvanced(false);
    }

    private const int CropRatioCustom = 9;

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
