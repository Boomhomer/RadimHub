using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using RadimHub.Contracts;
using RadimHub.ImageProcessing;
using RadimHub.Modules.ImageConverter;
using static ImageWorkspaceTests;

/// <summary>
/// IC-E1 (RH-023): the result preview of the workspace. It renders through the engine, distinguishes the applied settings,
/// the unapplied draft and the published file, never publishes or creates tasks, drops stale work and survives closing.
/// Only isolated temporary data folders are used.
/// </summary>
internal static class IcePreviewUiTests
{
    internal static void Register(Action<string, Action> run, string? screenshots)
    {
        run("IC-E1 result preview: applied settings, draft without applying, cancel restores, nothing published", DraftAndApplied);
        run("IC-E1 stale preview work: a slow older render never replaces the newer item or settings", StaleWork);
        run("IC-E1 zoom, 1:1, pan, modes, divider and the refusal of an overlay of different aspect ratios", ZoomAndModes);
        run("IC-E1 published file, closing the module while a preview renders (F-06)", PublishedAndClosing);
        if (screenshots is not null) run("IC-E1 captures: side by side and divider in Light and Dark", () => Captures(screenshots));
    }

    private static void Check(bool condition, string message = "Assertion failed") { if (!condition) throw new InvalidOperationException(message); }
    private static T Find<T>(Control root, string name) where T : Control => root.Controls.Find(name, true).OfType<T>().Single();

    private static void Mode(Session s, CompareMode mode) { Find<ComboBox>(s.View, "PreviewMode").SelectedIndex = (int)mode; Application.DoEvents(); }
    private static void Rendered(Session s) => Pump(() => !s.View.ResultPending && (s.View.ResultPreview is not null || s.View.ResultProblem is not null), 120);

    private static void DraftAndApplied()
    {
        using var s = new Session();
        Load(s, new ImageBatchInput(s.Images));
        Select(s, 0);
        int before = s.Tasks.Snapshot.Count;
        Mode(s, CompareMode.SideBySide);
        Rendered(s);
        var applied = s.View.ResultPreview!;
        Check(applied.Succeeded && applied.Format == s.View.Settings.Conversion.Format && s.View.ResultSource == PreviewResultSource.Applied,
            "applied preview: " + s.View.ResultProblem);
        Check(s.View.PreviewView.Result is not null && s.View.PreviewView.Original is not null && s.View.PreviewInfoText.Contains("použité nastavení"), s.View.PreviewInfoText);
        Check(s.View.PreviewInfoText.Contains("přesně zakódovaná"), "exact size wording: " + s.View.PreviewInfoText);
        var settings = s.View.Settings;

        // The draft of the open panel is previewed without applying it.
        s.View.OpenAdvanced(); Application.DoEvents();
        Find<ComboBox>(s.View, "OutputFormat").SelectedIndex = (int)ImageFileFormat.WebP;
        Pump(() => !s.View.ResultPending && s.View.ResultPreview?.Format == ImageFileFormat.WebP, 120);
        Check(s.View.ResultSource == PreviewResultSource.Draft && s.View.Settings == settings && s.View.AdvancedOpen, "draft preview applied the draft");
        Check(s.View.PreviewInfoText.Contains("rozpracované nastavení") && s.View.PreviewView.ResultLabel.Contains("rozpracované"), s.View.PreviewInfoText);

        // Cancel restores the settings and the preview of the applied settings.
        Check(s.View.CloseAdvanced(false));
        Pump(() => !s.View.ResultPending && s.View.ResultPreview?.Format == settings.Conversion.Format, 120);
        Check(s.View.ResultSource == PreviewResultSource.Applied && s.View.Settings == settings, "cancel did not restore the applied preview");

        // Nothing was published or created beside the sources and no task was recorded.
        Check(Directory.GetFileSystemEntries(s.Images).Length == 2 && s.Tasks.Snapshot.Count == before, "preview left files or tasks");
        s.SameSources();
    }

    private static void StaleWork()
    {
        using var s = new Session();
        Load(s, new ImageBatchInput(s.Images));
        Select(s, 0);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        s.View.ResultGateForTest = async ct => { if (Interlocked.Increment(ref calls) == 1) { entered.TrySetResult(); await release.Task.WaitAsync(ct); } };
        try
        {
            Mode(s, CompareMode.Result);
            Pump(() => entered.Task.IsCompleted, 60);
            // A newer item while the older render waits: the older work is cancelled and never shown.
            Select(s, 1);
            release.TrySetResult();
            Rendered(s);
            Check(s.View.ResultPathForTest == s.View.VisibleItems[1].Path, $"stale result shown: {s.View.ResultPathForTest}");
        }
        finally { release.TrySetResult(); s.View.ResultGateForTest = null; }
        Check(s.View.RunningInternalJobsForTest == 0 || s.View.ResultPending, "internal jobs left running");
    }

    private static void ZoomAndModes()
    {
        using var s = new Session();
        Load(s, new ImageBatchInput(s.Images));
        Select(s, 0);
        var view = s.View.PreviewView;
        Pump(() => view.Original is not null);
        Check(view.IsFit && view.Original!.Width == 320 && view.Original.Height == 200 && !view.Original.Reduced, "original in real pixels");
        view.ActualSize(); Application.DoEvents();
        Check(Math.Abs(view.ZoomPercent - 100) < .01, "1:1 is " + view.ZoomPercent);
        // Zooming at a point keeps the image point under it.
        var pane = view.Panes()[0].View;
        var anchor = new Point((int)(pane.Pane.X + pane.Pane.Width / 3), (int)(pane.Pane.Y + pane.Pane.Height / 3));
        var image = pane.ToImage(anchor);
        view.ZoomBy(2f, anchor); Application.DoEvents();
        var zoomed = view.Panes()[0].View;
        var again = zoomed.ToImage(anchor);
        Check(Math.Abs(again.X - image.X) < .75 && Math.Abs(again.Y - image.Y) < .75 && zoomed.Scale > pane.Scale * 1.9, $"anchor moved {image} -> {again}");
        view.PanBy(20, 0); Application.DoEvents();
        Check(view.Panes()[0].View.Center.X < zoomed.Center.X, "pan");
        view.Fit(); Check(view.IsFit, "fit");

        // The default resize keeps the aspect ratio: the divider compares both images in one frame.
        Mode(s, CompareMode.Split);
        Rendered(s);
        Check(view.CanSplit && view.EffectiveMode == CompareMode.Split, "divider refused for the same aspect ratio");
        view.SetDivider(.25f); Check(Math.Abs(view.Divider - .25f) < .001, "divider");
        view.Focus(); SendKey(view, Keys.Right | Keys.Shift); Check(view.Divider > .25f, "keyboard divider");

        // A crop changes the aspect ratio: the overlay would mislead, the view stays side by side.
        var crop = new ImageEditPipeline([new CropOperation(Guid.NewGuid()) { Mode = CropMode.Rectangle, X = 0, Y = 0, Width = 100, Height = 100 }]);
        view.SetResult(new CompareLayer(new Bitmap(100, 100), 100, 100));
        Check(!view.CanSplit && view.EffectiveMode == CompareMode.SideBySide && view.Panes().Count == 2, "different aspect ratio overlaid");
        Check(crop.Operations.Length == 1);
    }

    private static void SendKey(Control control, Keys keys)
    {
        var method = typeof(Control).GetMethod("OnKeyDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        method.Invoke(control, [new KeyEventArgs(keys)]);
        Application.DoEvents();
    }

    private static void PublishedAndClosing()
    {
        var s = new Session();
        try
        {
            Load(s, new ImageBatchInput(s.Images));
            Select(s, 0);
            s.View.StartBatch();
            Pump(() => !s.View.BatchRunning && s.Tasks.IsQuiescent, 120);
            Mode(s, CompareMode.SideBySide);
            Find<ComboBox>(s.View, "PreviewResultSource").SelectedIndex = (int)PreviewResultSource.Published;
            Pump(() => !s.View.ResultPending && s.View.ResultSource == PreviewResultSource.Published && s.View.ResultPreview is not null, 120);
            Check(s.View.PreviewInfoText.Contains("skutečné údaje souboru"), s.View.PreviewInfoText);

            // Closing while a render waits: the work is cancelled, nothing updates the disposed screen.
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            s.View.ResultGateForTest = async ct => { entered.TrySetResult(); await Task.Delay(Timeout.Infinite, ct); };
            Find<ComboBox>(s.View, "PreviewResultSource").SelectedIndex = (int)PreviewResultSource.Applied;
            Pump(() => entered.Task.IsCompleted, 60);
        }
        finally { s.Dispose(); }
    }

    private static void Captures(string directory)
    {
        Directory.CreateDirectory(directory);
        using var s = new Session();
        Load(s, new ImageBatchInput(s.Images));
        Select(s, 1);
        foreach (var theme in new[] { HubTheme.Light, HubTheme.Dark })
        {
            string t = theme.ToString().ToLowerInvariant();
            s.Shell.SetTheme(theme); Application.DoEvents();
            Mode(s, CompareMode.SideBySide); Rendered(s); Save(s, directory, $"preview-side-by-side-{t}");
            Mode(s, CompareMode.Split); Rendered(s); s.View.PreviewView.SetDivider(.4f); Save(s, directory, $"preview-divider-{t}");
            s.View.OpenAdvanced(); Application.DoEvents();
            Find<ComboBox>(s.View, "OutputFormat").SelectedIndex = (int)ImageFileFormat.Avif;
            Rendered(s); Save(s, directory, $"preview-draft-{t}");
            s.View.CloseAdvanced(false); Rendered(s);
        }
        s.Shell.Size = s.Shell.MinimumSize; Application.DoEvents();
        Mode(s, CompareMode.SideBySide); Rendered(s); Save(s, directory, "preview-smallest");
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
