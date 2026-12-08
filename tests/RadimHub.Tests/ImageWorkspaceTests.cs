using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.ImageProcessing;
using RadimHub.Modules.ImageConverter;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Shell;

internal static class ImageWorkspaceTests
{
    private static readonly List<object> Measurements = [];
    internal static void Register(Action<string, Action> run, string? screenshots)
    {
        run("D1: real virtualized workspace, no demo or conversion controls", Structure);
        run("D1: tracked multi-file import and oriented metadata", ImportFiles);
        run("D1: nonrecursive and recursive folder import", Folders);
        run("D1: physical hardlink and case duplicate removal", Duplicates);
        run("D1: malformed and unsupported inputs remain visible", BadImages);
        run("D1: failed import preserves existing composition", FailedImport);
        run("D1: drag-drop invokes tracked import", Drop);
        run("D1: column sorting includes error items", ColumnSort);
        run("D1: multi-selection, Ctrl+A and Delete", Selection);
        run("D1: clear and remove never delete original files", Remove);
        run("D1: four formats, quality and compression bind library models", Formats);
        run("D1: all seven resize modes use valid library options", Resizes);
        run("D1: trim, metadata and GPS defaults and opt-in", Metadata);
        run("D1: output modes and collision policies preserve settings snapshots", Outputs);
        run("D1: preview asynchronous, bounded and source files unlocked", Preview);
        run("D1: 24 megapixel preview keeps UI responsive", LargePreview);
        run("D1: JPG PNG WebP AVIF import and real previews", FourPreviews);
        run("D1: stale preview cannot overwrite newer selection", StalePreview);
        run("D1: canceled import does not replace existing list", CancelImport);
        run("D1: timeout never disposes active preview work", Shutdown);
        run("D1: active engine batch locks composition and settings", ActiveBatch);
        run("D1: actual Shell navigation and themes preserve workspace state", Navigation);
        run("D1: 5000 real files, virtual rows and responsive message loop", Thousands);
        run("D1: repeated preview changes release bitmaps and native handles", Resources);
        run("D1: public catalog and preview reject unqualified SMB", Remote);
        run("D1: keyboard names, tab order and minimum layout", Accessibility);
        run("D1: long Czech filenames and ampersands stay intact", LongNames);
        run("D1: both themes and 100/125/150/200 logical layout scales", () => Layout(screenshots));
        if (screenshots is not null) run("D1: actual live Shell screenshots in both themes", () => Screenshots(screenshots));
        Directory.CreateDirectory("TestResults/image-workspace");
        File.WriteAllText("TestResults/image-workspace/measurements.json", JsonSerializer.Serialize(new
        { BaseCommit = "1c1111d47db92519257891c3eca05f14e74ca347", PhysicalMonitorDpiNotChanged = true, Measurements }, new JsonSerializerOptions { WriteIndented = true }));
    }
    private static void Check(bool value, string reason = "Assertion failed") { if (!value) throw new InvalidOperationException(reason); }
    private static T Find<T>(Control root, string name) where T : Control => root.Controls.Find(name, true).OfType<T>().Single();
    private static IEnumerable<Control> All(Control root) => new[] { root }.Concat(root.Controls.Cast<Control>().SelectMany(All));
    internal static void Pump(Func<bool> predicate, int seconds = 30)
    {
        var watch = Stopwatch.StartNew();
        while (!predicate()) { Check(watch.Elapsed.TotalSeconds < seconds, "UI timeout"); Application.DoEvents(); Thread.Sleep(3); }
        Application.DoEvents();
    }
    internal static void Until(Task task) { Pump(() => task.IsCompleted, 90); task.GetAwaiter().GetResult(); }
    internal static void Select(Session s, int index)
    {
        s.List.SelectedIndices.Clear(); s.List.SelectedIndices.Add(index); s.List.Items[index].Focused = true;
        Pump(() => s.View.PreviewPath == s.View.VisibleItems[index].Path);
    }
    internal static void Load(Session s, params ImageBatchInput[] inputs)
    { s.View.Import(inputs); Pump(() => !s.View.Importing, 180); }
    private static void Structure()
    {
        using var s = new Session();
        Check(s.List.VirtualMode && s.List.View == View.Details && s.List.Columns.Count == 7 && s.List.MultiSelect);
        Check(!Find<Button>(s.View, "StartBatch").Enabled && !All(s.View).OfType<Button>().Any(b => b.Text.Contains("ukázkovou")));
        Check(All(s.View).Single(control => control.Name == "ModuleBrandArtwork").AccessibleRole == AccessibleRole.Graphic);
        Check(s.Module.Info.Version == ComponentVersion.Of(typeof(ImageConverterModule)) &&
            !typeof(ImageSourceCatalog).Assembly.GetReferencedAssemblies().Any(a => a.Name!.Contains("Windows.Forms")));
    }
    private static void ImportFiles()
    {
        using var s = new Session(); Load(s, new ImageBatchInput(s.A), new(s.B));
        Check(s.View.Items.Count == 2 && s.View.Items.All(i => i.Image is { Width: 320, Height: 200, BitDepth: 8 } && i.Bytes > 0));
        Check(s.Tasks.Snapshot.Any(t => t.ModuleId == "ImageConverter" && t.Name.Contains("inspekce")));
        Check(!Directory.Exists(Path.Combine(s.Root, "Converted")), "Read-only catalog created output directories");
    }
    private static void Folders()
    {
        using var s = new Session(); Directory.CreateDirectory(Path.Combine(s.Images, "sub")); File.Copy(s.A, Path.Combine(s.Images, "sub", "inner.png"));
        Load(s, new ImageBatchInput(s.Images)); Check(s.View.Items.Count == 2);
        s.View.ClearImages(); Load(s, new ImageBatchInput(s.Images, true)); Check(s.View.Items.Count == 3);
        Check(s.View.Items.Single(i => i.Path.EndsWith("inner.png")).Root == s.Images);
    }
    private static void Duplicates()
    {
        using var s = new Session(); string alias = Path.Combine(s.Images, "hardlink.png");
        Check(CreateHardLink(alias, s.A, 0), "Hardlink fixture unavailable");
        Load(s, new ImageBatchInput(s.A), new(s.A.ToUpperInvariant()), new(alias)); Check(s.View.Items.Count == 1);
        Load(s, new ImageBatchInput(s.Images, true)); Check(s.View.Items.Count == 2);
    }
    private static void BadImages()
    {
        using var s = new Session(); string bad = Path.Combine(s.Images, "broken.png"), pdf = Path.Combine(s.Root, "input.pdf");
        File.WriteAllText(bad, "invalid"); File.WriteAllText(pdf, "%PDF-1.7");
        Load(s, new ImageBatchInput(s.A), new(bad), new(pdf));
        Check(s.View.Items.Count == 3 && s.View.Items.Count(i => i.Error is not null) == 2);
        int index = s.View.VisibleItems.ToList().FindIndex(i => i.Error is not null); Select(s, index);
        Check(s.View.PreviewImage is null && All(s.View).OfType<PrismCompareView>().Single().Message.Length > 10);
    }
    private static void FailedImport()
    {
        using var s = new Session(); Load(s, new ImageBatchInput(s.A)); Load(s, new ImageBatchInput(Path.Combine(s.Root, "missing.png")));
        Check(s.View.Items.Count == 1 && Find<Label>(s.View, "WorkspaceStatus").Text.Contains("Chyba"));
    }
    private static void Drop()
    {
        using var s = new Session(); var data = new DataObject(DataFormats.FileDrop, new[] { s.A, s.Images });
        var args = new DragEventArgs(data, 0, 0, 0, DragDropEffects.Copy, DragDropEffects.None);
        typeof(Control).GetMethod("OnDragEnter", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(s.List, [args]);
        Check(args.Effect == DragDropEffects.Copy);
        typeof(Control).GetMethod("OnDragDrop", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(s.List, [args]);
        Pump(() => !s.View.Importing); Check(s.View.Items.Count == 2);
    }
    private static void ColumnSort()
    {
        using var s = new Session(); File.WriteAllText(Path.Combine(s.Images, "bad.png"), "bad"); Load(s, new ImageBatchInput(s.Images));
        Check(s.View.VisibleItems.Any(item => item.Error is not null));
        for (int column = 0; column < 6; column++) { s.View.SortBy(column); s.View.SortBy(column); Check(s.List.VirtualListSize == 3); }
    }
    private static void Selection()
    {
        using var s = new Session(); Load(s, new ImageBatchInput(s.Images));
        s.List.Focus(); s.List.Items[0].Focused = true; s.List.SelectedIndices.Add(0);
        var savedKeys = new byte[256]; Check(GetKeyboardState(savedKeys));
        try
        {
            var shift = (byte[])savedKeys.Clone(); shift[0x10] = 0x80; Check(SetKeyboardState(shift));
            SendKeyMessage(s.List.Handle, 0x100, 0x28, 0); // native Shift+Down
            Check(s.List.SelectedIndices.Count == 2, "Native Shift selection failed");
            var control = (byte[])savedKeys.Clone(); control[0x11] = 0x80; Check(SetKeyboardState(control));
            SendKeyMessage(s.List.Handle, 0x100, 0x20, 0); // native Ctrl+Space
            Check(s.List.SelectedIndices.Count == 1, "Native Ctrl toggle failed");
        }
        finally { Check(SetKeyboardState(savedKeys)); }
        s.List.SelectedIndices.Clear();
        typeof(Control).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(s.List, [new KeyEventArgs(Keys.Control | Keys.A)]);
        Check(s.List.SelectedIndices.Count == 2);
        typeof(Control).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(s.List, [new KeyEventArgs(Keys.Delete)]);
        Check(s.View.Items.Count == 0 && File.Exists(s.A) && File.Exists(s.B));
    }
    private static void Remove()
    {
        using var s = new Session(); Load(s, new ImageBatchInput(s.Images)); Select(s, 0); s.View.RemoveSelected(); Check(s.View.Items.Count == 1);
        s.View.ClearImages(); Check(s.List.VirtualListSize == 0 && s.View.PreviewImage is null);
        s.SameSources();
    }
    private static void Formats()
    {
        using var s = new Session(); var format = Find<ComboBox>(s.View, "OutputFormat");
        for (int i = 0; i < 4; i++)
        {
            format.SelectedIndex = i; Find<TrackBar>(s.View, "Quality").Value = 83;
            Check(s.View.Settings.Conversion.Format == (ImageFileFormat)i && s.View.Settings.Conversion.Quality == 83);
            Check(Find<NumericUpDown>(s.View, "PngCompression").Enabled == (i == 1));
        }
        format.SelectedIndex = 2; Find<CheckBox>(s.View, "WebPLossless").Checked = true;
        Check(s.View.Settings.Conversion.WebPLossless && !Find<TrackBar>(s.View, "Quality").Enabled);
        format.SelectedIndex = 0; Check(!s.View.Settings.Conversion.WebPLossless);
    }
    private static void Resizes()
    {
        using var s = new Session(); var processor = new ImageProcessor();
        Find<NumericUpDown>(s.View, "TargetWidth").Value = 200;
        Find<NumericUpDown>(s.View, "TargetHeight").Value = 120;
        for (int i = 0; i < 7; i++)
        {
            Find<ComboBox>(s.View, "ResizeMode").SelectedIndex = i;
            var options = s.View.Settings.Conversion; Check(options.Resize.Mode == (ImageResizeMode)i);
            Check(processor.ValidateOptions(options) is null, "UI created conflicting resize options");
            using var output = new MemoryStream(); using var input = File.OpenRead(s.A);
            var task = processor.ConvertAsync(input, output, options); Until(task); Check(task.Result.Succeeded, $"Mode {i}: {task.Result.Error}");
        }
        Find<CheckBox>(s.View, "AllowUpscale").Checked = true; Find<ComboBox>(s.View, "ResizeMode").SelectedIndex = 0;
        Check(!s.View.Settings.Conversion.Resize.AllowUpscale);
        Find<ComboBox>(s.View, "ResizeMode").SelectedIndex = 5;
        Find<NumericUpDown>(s.View, "TargetWidth").Value = 16384; Find<NumericUpDown>(s.View, "TargetHeight").Value = 16384;
        Check(Find<Label>(s.View, "BatchSummary").Text.Contains("Nastavení:"), "Library validation not surfaced");
    }
    private static void Metadata()
    {
        using var s = new Session(); Check(!s.View.Settings.Conversion.PreserveGps && !s.View.Settings.Conversion.WhiteBorderTrim.Enabled);
        Find<CheckBox>(s.View, "TrimWhite").Checked = true;
        Check(s.View.Settings.Conversion.WhiteBorderTrim is { Enabled: true, Threshold: 250, Padding: 2 });
        Find<ComboBox>(s.View, "Metadata").SelectedIndex = 1; Find<CheckBox>(s.View, "PreserveGps").Checked = true;
        Check(s.View.Settings.Conversion is { Metadata: ImageMetadataMode.Preserve, PreserveGps: true });
        Find<ComboBox>(s.View, "Metadata").SelectedIndex = 0; Check(!s.View.Settings.Conversion.PreserveGps);
    }
    private static void Outputs()
    {
        using var s = new Session(); var previous = s.View.Settings;
        Find<ComboBox>(s.View, "OutputLocation").SelectedIndex = 0;
        Find<TextBox>(s.View, "OutputDirectory").Text = Path.Combine(s.Root, "output");
        for (int i = 0; i < 3; i++)
        {
            Find<ComboBox>(s.View, "OutputLocation").SelectedIndex = i == 1 ? 1 : 0; Find<CheckBox>(s.View, "PreserveTree").Checked = i == 2; Find<ComboBox>(s.View, "CollisionPolicy").SelectedIndex = i;
            Check(s.View.Settings.OutputMode == (BatchOutputMode)i && s.View.Settings.CollisionPolicy == (BatchCollisionPolicy)i);
            Check((s.View.Settings.OutputDirectory is null) == (i == 1));
        }
        Check(previous.OutputDirectory is null && previous.CollisionPolicy == BatchCollisionPolicy.Overwrite);
    }
    private static void Preview()
    {
        using var s = new Session(); Load(s, new ImageBatchInput(s.Images)); int history = s.Tasks.Snapshot.Count;
        Select(s, 0); Pump(() => s.View.PreviewImage is not null);
        Check(s.View.PreviewImage!.Width <= 640 && s.View.PreviewImage.Height <= 420);
        Check(Math.Abs(s.View.PreviewImage.Width / (double)s.View.PreviewImage.Height - 1.6) < .01);
        // IC-B F-06: automatic previews are internal work of the workspace and never enter the TaskService history.
        for (int round = 0; round < 6; round++) { Select(s, round % 2); Pump(() => s.View.PreviewImage is not null && s.View.RunningInternalJobsForTest == 0); }
        Check(s.Tasks.Snapshot.Count == history && !s.Tasks.Snapshot.Any(t => t.Name.StartsWith("Náhled")), "Preview entered the task history");
        Pump(() => s.Tasks.IsQuiescent && s.View.IsQuiescent); using var unlocked = new FileStream(s.A, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }
    private static void StalePreview()
    {
        using var s = new Session(); Load(s, new ImageBatchInput(s.Images));
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        s.View.PreviewGateForTest = _ => { entered.TrySetResult(); return release.Task; };
        Select(s, 0); Pump(() => entered.Task.IsCompleted); s.View.PreviewGateForTest = null;
        Select(s, 1); Check(s.View.PreviewImage is null); string latest = s.View.VisibleItems[1].Path;
        Check(s.View.RunningInternalJobsForTest == 1);
        release.SetResult(); Pump(() => s.View.PreviewImage is not null);
        Check(s.View.PreviewPath == latest, "Old preview overwrote latest selection");
        Check(s.View.PreviewImage!.GetPixel(10, 10).B > s.View.PreviewImage.GetPixel(10, 10).R, "Wrong preview pixels");
    }
    private static void LargePreview()
    {
        using var s = new Session(); string path = Path.Combine(s.Root, "large-24MP.png");
        using (var bitmap = new Bitmap(6000, 4000))
        { using var graphics = Graphics.FromImage(bitmap); graphics.Clear(Color.CadetBlue); bitmap.Save(path, ImageFormat.Png); }
        Load(s, new ImageBatchInput(path)); Check(s.View.Items.Single().Image is { Width: 6000, Height: 4000 });
        int ticks = 0; long worst = 0, last = Environment.TickCount64;
        using var timer = new System.Windows.Forms.Timer { Interval = 15 };
        timer.Tick += (_, _) => { long now = Environment.TickCount64; worst = Math.Max(worst, now - last); last = now; ticks++; }; timer.Start();
        var watch = Stopwatch.StartNew(); Select(s, 0); Pump(() => s.View.PreviewImage is not null); watch.Stop();
        // IC-E1: the preview shows real pixels up to the display bound of the engine; a larger image is reduced for display only.
        var preview = s.View.PreviewImage!;
        Check((long)preview.Width * preview.Height <= ImagePreviewRequest.DefaultDisplayPixels && Math.Abs(preview.Width * 4 - preview.Height * 6) <= 6 &&
            s.View.OriginalPreview?.Reduced == true && ticks > 0 && worst < 1000, $"{preview.Width}x{preview.Height}, worst UI gap {worst} ms");
        // The result of the same image renders in the background as well (IC-E1, RH-023).
        var result = Stopwatch.StartNew();
        All(s.View).OfType<ComboBox>().Single(c => c.Name == "PreviewMode").SelectedIndex = (int)CompareMode.SideBySide;
        Pump(() => !s.View.ResultPending && (s.View.ResultPreview is not null || s.View.ResultProblem is not null), 120); result.Stop();
        Check(s.View.ResultPreview is { Succeeded: true, Reduced: true } && worst < 1000, $"result {s.View.ResultProblem}, worst UI gap {worst} ms");
        Measurements.Add(new { Scenario = "24 MP PNG preview", ElapsedMs = watch.Elapsed.TotalMilliseconds, ResultMs = result.Elapsed.TotalMilliseconds, Ticks = ticks, WorstUiGapMs = worst });
    }
    private static void FourPreviews()
    {
        using var s = new Session(); var processor = new ImageProcessor();
        var folder = new ImageSourceCatalog().ReadPreviewAsync(s.Images); Until(folder);
        Check(folder.Result.Png is null && folder.Result.Error?.Code == ImageErrorCode.InvalidStream);
        foreach (var format in new[] { ImageFileFormat.Jpeg, ImageFileFormat.WebP, ImageFileFormat.Avif })
        {
            string path = Path.Combine(s.Images, "format-" + format.ToString().ToLowerInvariant());
            var conversion = processor.ConvertFileAsync(s.A, path, new() { Format = format }); Until(conversion); Check(conversion.Result.Succeeded);
            Load(s, new ImageBatchInput(path));
        }
        Load(s, new ImageBatchInput(s.A)); Check(s.View.Items.Count == 4 && s.View.Items.All(i => i.Image is not null));
        for (int index = 0; index < 4; index++)
        { Select(s, index); Pump(() => s.View.PreviewImage is not null); Check(s.View.PreviewImage!.Width == 320); }
    }
    private static void CancelImport()
    {
        using var s = new Session(); Load(s, new ImageBatchInput(s.A));
        string many = Path.Combine(s.Root, "many"); Directory.CreateDirectory(many);
        for (int i = 0; i < 600; i++) File.Copy(s.A, Path.Combine(many, $"image-{i:D4}.png"));
        s.View.Import([new(many)]); Find<Button>(s.View, "CancelImport").PerformClick();
        Pump(() => !s.View.Importing); Check(s.View.Items.Count == 1);
        Pump(() => s.Tasks.IsQuiescent); Check(s.Tasks.Snapshot.Any(t => t.State == WorkState.Canceled));
    }
    private static void Shutdown()
    {
        using var s = new Session(); Load(s, new ImageBatchInput(s.A));
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        s.View.PreviewGateForTest = _ => { entered.SetResult(); return release.Task; };
        Select(s, 0); Pump(() => entered.Task.IsCompleted);
        using var limit = new CancellationTokenSource(40); Task wait = s.Module.ShutdownAsync(limit.Token);
        Pump(() => wait.IsCompleted); Check(wait.IsCanceled && !s.View.IsQuiescent && !s.View.IsDisposed);
        bool refused = false; try { s.Module.Dispose(); } catch (InvalidOperationException) { refused = true; }
        Check(refused && !s.View.IsDisposed, "Premature Dispose accepted");
        release.SetResult(); Until(s.Module.ShutdownAsync(CancellationToken.None)); Pump(() => s.Tasks.IsQuiescent);
        Check(s.View.IsQuiescent); s.SameSources();
    }
    private static void Navigation()
    {
        using var s = new Session(); Load(s, new ImageBatchInput(s.Images)); Select(s, 0); Pump(() => s.View.PreviewImage is not null);
        var preview = s.View.PreviewImage; var screen = s.Module.Screen; var handle = s.List.Handle;
        Find<ComboBox>(s.View, "OutputFormat").SelectedIndex = 3;
        foreach (var theme in new[] { HubTheme.Light, HubTheme.Dark, HubTheme.Light })
        {
            s.Shell.SetTheme(theme); s.Shell.ShowHome(); s.Shell.OpenModule("Rozcestnik"); s.Shell.OpenModule("ImageConverter");
            Check(ReferenceEquals(screen, s.Module.Screen) && s.List.VirtualListSize == 2 && s.View.Items.Count == 2);
            Check(s.List.Handle == handle && s.View.Settings.Conversion.Format == ImageFileFormat.Avif && s.List.SelectedIndices.Count == 1);
            Check(ReferenceEquals(preview, s.View.PreviewImage));
        }
        s.SameSources();
    }
    private static void ActiveBatch()
    {
        using var s = new Session(); Load(s, new ImageBatchInput(s.A));
        string directory = Path.Combine(s.Root, "batch"); Directory.CreateDirectory(directory);
        for (int i = 0; i < 100; i++) File.Copy(s.A, Path.Combine(directory, $"source-{i:D3}.png"));
        var work = s.Module.Batches.Start(new([new(directory)], new() { OutputDirectory = Path.Combine(s.Root, "output"),
            Conversion = new() { Format = ImageFileFormat.Avif } }));
        Pump(() => !Find<Button>(s.View, "AddImagesMenu").Enabled);
        Check(!Find<ConverterSettingsPanel>(s.View, "ConverterSettings").Enabled);
        s.View.ClearImages(); s.View.Import([new(s.B)]); Check(s.View.Items.Count == 1 && !s.View.Importing);
        s.Module.Batches.Cancel(work.Id); Until(work.Completion);
        Pump(() => Find<Button>(s.View, "AddImagesMenu").Enabled); Check(s.View.Settings.CollisionPolicy == BatchCollisionPolicy.Overwrite);
        s.SameSources();
    }
    private static void Thousands()
    {
        using var s = new Session(); string many = Path.Combine(s.Root, "5000"); Directory.CreateDirectory(many);
        for (int i = 0; i < 5000; i++) File.Copy(s.A, Path.Combine(many, $"photo-{i:D4}.png"));
        int beforeControls = All(s.View).Count(); long worstGap = 0, previous = Environment.TickCount64; int ticks = 0;
        using var heartbeat = new System.Windows.Forms.Timer { Interval = 15 };
        heartbeat.Tick += (_, _) => { long now = Environment.TickCount64; worstGap = Math.Max(worstGap, now - previous); previous = now; ticks++; }; heartbeat.Start();
        var watch = Stopwatch.StartNew(); Load(s, new ImageBatchInput(many)); watch.Stop();
        Check(s.View.Items.Count == 5000 && s.List.VirtualListSize == 5000 && s.View.Items.All(i => i.Image is not null));
        Check(All(s.View).Count() == beforeControls && s.View.PreviewImage is null, "Per-row controls/bitmaps created");
        Check(ticks > 10 && worstGap < 2500, "Message loop stalled during import");
        s.List.TopItem = s.List.Items[4500]; int top = s.List.TopItem!.Index;
        s.Shell.SetTheme(HubTheme.Light); s.Shell.ShowHome(); s.Shell.OpenModule("ImageConverter");
        Check(s.List.TopItem!.Index == top, "Scroll lost on theme/navigation");
        var sort = Stopwatch.StartNew(); s.View.SortBy(4); sort.Stop();
        Measurements.Add(new { Scenario = "5000 real PNG files", ImportMs = watch.Elapsed.TotalMilliseconds, SortMs = sort.Elapsed.TotalMilliseconds, Ticks = ticks, WorstUiGapMs = worstGap,
            ControlsBefore = beforeControls, ControlsAfter = All(s.View).Count(), Bitmaps = 0 });
        s.SameSources();
    }
    private static void Resources()
    {
        using var s = new Session(); Load(s, new ImageBatchInput(s.Images)); Select(s, 0); Pump(() => s.View.PreviewImage is not null && s.Tasks.IsQuiescent);
        using var process = Process.GetCurrentProcess(); int baseline = GetGuiResources(process.Handle, 0); process.Refresh(); int handles = process.HandleCount;
        for (int i = 0; i < 40; i++)
        {
            var old = s.View.PreviewImage; Select(s, (i + 1) % 2); Pump(() => s.View.PreviewImage is not null && !ReferenceEquals(old, s.View.PreviewImage));
            if (old is not null) { bool disposed = false; try { _ = old.Width; } catch (ArgumentException) { disposed = true; } Check(disposed, "Replaced bitmap still alive"); }
        }
        Pump(() => s.Tasks.IsQuiescent); GC.Collect(); GC.WaitForPendingFinalizers(); process.Refresh();
        int final = GetGuiResources(process.Handle, 0); Check(final <= baseline + 12 && process.HandleCount <= handles + 30, "Native resources keep growing");
        Measurements.Add(new { Scenario = "40 preview replacements", GdiBefore = baseline, GdiAfter = final, HandlesBefore = handles, HandlesAfter = process.HandleCount });
    }
    private static void Remote()
    {
        using var s = new Session(); string unc = "\\\\localhost\\" + Path.GetPathRoot(s.A)![..1] + "$\\" + s.A[3..];
        var catalog = new ImageSourceCatalog(); var scan = catalog.ScanAsync([new(unc)]); Until(scan);
        var preview = catalog.ReadPreviewAsync(unc); Until(preview);
        Check(scan.Result.Error is not null && scan.Result.Items.Length == 0 && preview.Result.Png is null && preview.Result.Error is not null);
        Load(s, new ImageBatchInput(unc)); Check(s.View.Items.Count == 0 && Find<Label>(s.View, "WorkspaceStatus").Text.Length > 20);
        Measurements.Add(new { Scenario = "Public UNC refusal", ScanError = scan.Result.Error, PreviewError = preview.Result.Error, ExternalSmbQualified = false });
    }
    private static void Accessibility()
    {
        using var s = new Session(); s.Shell.Size = s.Shell.MinimumSize; Application.DoEvents();
        foreach (Control control in All(s.View).Where(c => c.Parent is not UpDownBase && c is Button or TextBox or ComboBox or NumericUpDown or CheckBox or ListView))
            Check(!string.IsNullOrWhiteSpace(control.AccessibleName), "Unnamed control: " + control.Name);
        Check(s.List.Width > 350 && s.List.Height > 55 && s.View.Controls.Count == 1);
        Check(!All(s.View).Single(control => control.Name == "ModuleBrandArtwork").TabStop);
        Check(s.View.RectangleToClient(s.List.RectangleToScreen(s.List.ClientRectangle)).Right <= s.View.Width);
        Check(s.List.CanSelect && s.List.TabStop);
    }
    private static void Layout(string? screenshots)
    {
        foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
        foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            using var s = new Session(); s.Shell.SetTheme(theme);
            // Logical layout stress, not a physical per-monitor DPI transition.
            s.View.Scale(new SizeF(scale, scale)); s.Shell.ClientSize = new((int)(1200 * scale), (int)(800 * scale));
            s.Shell.PerformLayout(); Application.DoEvents();
            var root = s.View.Controls.OfType<TableLayoutPanel>().Single();
            Check(Math.Abs(root.ColumnStyles[0].Width - ModuleLayoutTokens.SidebarWidth * scale) <= 2, "Sidebar logical width did not scale");
            Check(s.List.Width >= 350 * scale && s.List.Height >= 55 * scale && s.View.Controls.Count == 1, "Layout collapsed");
        }
    }
    private static void Screenshots(string directory)
    {
        Directory.CreateDirectory(directory); using var s = new Session();
        File.WriteAllText(Path.Combine(s.Images, "nepodporovaný-obrázek.png"), "invalid-image");
        Load(s, new ImageBatchInput(s.Images)); Select(s, 0); Pump(() => s.View.PreviewImage is not null);
        s.Shell.ClientSize = new(1360, 850);
        Find<ComboBox>(s.View, "ResizeMode").SelectedIndex = 1; Find<CheckBox>(s.View, "TrimWhite").Checked = true;
        foreach (HubTheme theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            s.Shell.SetTheme(theme); s.Shell.Refresh(); Application.DoEvents();
            using var image = Capture(s.Shell); image.Save(Path.Combine(directory, "workspace-" + theme.ToString().ToLowerInvariant() + ".png"), ImageFormat.Png);
        }
    }
    private static Bitmap Capture(Form form)
    {
        form.Refresh(); Application.DoEvents(); var result = new Bitmap(form.ClientSize.Width, form.ClientSize.Height);
        using Graphics graphics = Graphics.FromImage(result); nint dc = graphics.GetHdc();
        try { Check(PrintWindow(form.Handle, dc, 1), "Live PrintWindow capture failed"); }
        finally { graphics.ReleaseHdc(dc); }
        return result;
    }
    private static void LongNames()
    {
        using var s = new Session(); string path = Path.Combine(s.Images, "Český & dlouhý obrázek " + new string('ž', 100) + ".png");
        File.Copy(s.A, path); Load(s, new ImageBatchInput(path));
        Check(s.List.Items[0].Text == Path.GetFileName(path) && s.List.Items[0].ToolTipText.Contains(path));
        Select(s, 0); Pump(() => s.View.PreviewImage is not null);
        Check(Find<Label>(s.View, "ImageDetails").Text.Contains(path) && !Find<Label>(s.View, "ImageDetails").UseMnemonic);
        s.Shell.Size = s.Shell.MinimumSize; s.Shell.SetTheme(HubTheme.Light); Application.DoEvents();
        Check(s.List.Width > 350 && s.View.Items.Single().Path == path);
    }
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint hwnd, nint dc, uint flags);
    [DllImport("user32.dll")] private static extern int GetGuiResources(nint process, uint flags);
    [DllImport("user32.dll")] private static extern bool GetKeyboardState(byte[] state);
    [DllImport("user32.dll")] private static extern bool SetKeyboardState(byte[] state);
    [DllImport("user32.dll", EntryPoint = "SendMessageW")] private static extern nint SendKeyMessage(nint window, uint message, nint key, nint parameter);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateHardLinkW", SetLastError = true)]
    private static extern bool CreateHardLink(string newName, string existing, nint reserved);
    internal sealed class Session : IDisposable
    {
        internal string Root { get; } = Path.Combine(Path.GetTempPath(), "RadimHub-D1-" + Guid.NewGuid().ToString("N"));
        internal string Images => Path.Combine(Root, "Fotografie");
        internal string A => Path.Combine(Images, "atelier-01.png");
        internal string B => Path.Combine(Images, "modrá-kompozice.png");
        internal TaskService Tasks { get; } = new();
        internal ImageConverterModule Module { get; } = new();
        private RozcestnikModule Links { get; }
        private ModuleHost Host { get; }
        internal MainForm Shell { get; }
        internal ConverterWorkspace View => (ConverterWorkspace)Module.Screen;
        internal ListView List => Find<ListView>(View, "Images");
        private readonly Dictionary<string, byte[]> _hashes = [];
        internal Session(string? imageConverterSettings = null)
        {
            Directory.CreateDirectory(Images); Fixture(A, Color.FromArgb(185, 99, 70)); Fixture(B, Color.FromArgb(57, 112, 189));
            _hashes[A] = SHA256.HashData(File.ReadAllBytes(A)); _hashes[B] = SHA256.HashData(File.ReadAllBytes(B));
            string links = Path.Combine(Root, "links.json"); RozcestnikIntegrationTests.CreateFile(links);
            if (imageConverterSettings is not null)
            {
                string directory = new HubPaths(Root).ModuleDirectory("ImageConverter");
                Directory.CreateDirectory(directory);
                File.WriteAllText(Path.Combine(directory, "image-converter-settings.json"), imageConverterSettings);
            }
            Links = new RozcestnikModule(links); Host = new([Links, Module], new(Root), Tasks);
            Shell = new(Host, Tasks, new(Path.Combine(Root, "settings"))) { ClientSize = new(1280, 820), StartPosition = FormStartPosition.Manual, Location = new(20, 20) };
            Shell.Show(); Shell.OpenModule("ImageConverter"); Application.DoEvents();
        }
        private static void Fixture(string path, Color color)
        {
            using var image = new Bitmap(320, 200); using var g = Graphics.FromImage(image);
            g.Clear(color); using var fill = new LinearGradientBrush(new Rectangle(0, 0, 320, 200), Color.FromArgb(246, 219, 178), color, 35f);
            g.FillEllipse(fill, 75, 28, 185, 144); using var shadow = new SolidBrush(Color.FromArgb(32, 32, 60)); g.FillEllipse(shadow, 94, 160, 146, 12);
            image.Save(path, ImageFormat.Png);
        }
        internal void SameSources() { foreach (var pair in _hashes) Check(SHA256.HashData(File.ReadAllBytes(pair.Key)).AsSpan().SequenceEqual(pair.Value), "Source changed"); }
        public void Dispose()
        {
            if (!Shell.IsDisposed) { Shell.Close(); Pump(() => Shell.IsDisposed, 30); }
            Shell.Dispose(); Host.Dispose(); Module.Dispose(); Links.Dispose(); Tasks.Dispose();
            Check(Path.GetFullPath(Root).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) && Path.GetFileName(Root).StartsWith("RadimHub-D1-"));
            Directory.Delete(Root, true);
        }
    }
}
