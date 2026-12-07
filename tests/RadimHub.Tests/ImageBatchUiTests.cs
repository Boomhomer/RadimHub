using System.Collections.Immutable;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using RadimHub.Contracts;
using RadimHub.ImageProcessing;
using RadimHub.Modules.ImageConverter;
using static ImageWorkspaceTests;

internal static class ImageBatchUiTests
{
    private static readonly List<object> Evidence = [];
    private static void Check(bool value, string message = "Assertion failed") { if (!value) throw new InvalidOperationException(message); }
    private static T Find<T>(Control control, string name) where T : Control => control.Controls.Find(name, true).OfType<T>().Single();
    internal static void Register(Action<string, Action> run, string? screenshots)
    {
        run("D2a UI starts real batch and displays actual outputs", Start);
        run("D2a UI rejects missing output and invalid options", Validation);
        run("D2a missing source after import produces accessible global error without outputs", Missing);
        run("D2a materialized tree excludes removed and newly added siblings", Tree);
        run("D2a changed input bytes are rechecked before conversion", Changed);
        run("D2a file replacing output directory is safely refused", OutputFile);
        run("D2a immutable request and locked composition during native work", Snapshot);
        run("D2b real Skip Number and confirmed overwrite preserve source bytes", Collisions);
        run("IC-B one conflict dialog can skip or replace all conflicts and cancel a batch", () => ConfirmedCollisions(screenshots));
        run("IC-B same output name of two inputs is decided before conversion", () => DuplicateOutputs(screenshots));
        run("D2b output equal to original is never overwritten", SourceConflict);
        run("D2b hiding progress does not cancel native work or tracking", Progress);
        run("D2b explicit cancel waits for real workers and cleanup", Cancel);
        run("D2b retry plans only selected errors with all originals protected", Retry);
        run("D2b PublicationUncertain blocks retry and ordinary rerun", Uncertain);
        run("D2b UI CSV uses tracked atomic export and preserves previous report", Csv);
        run("E1a UI CSV rejection is accessible tracked and preserves completed image results", CsvRejection);
        run("D2b open output uses actual published directory", Open);
        run("D2c selected path survives sorting", SelectionAfterSort);
        run("D2c complete long error accessible in selectable scrolling detail", LongError);
        run("D2c list and preview splitter preserves user ratio during navigation and themes", Splitter);
        run("D2c minimum workspace keeps the list inside its bounds", MinimumLayout);
        run("D2c navigation and theme changes preserve active native batch", Navigation);
        run("IC-B F-04 poll timer stops when idle, hidden or minimized and resumes", PollTimer);
        run("D2c real application close cancels and releases sources only after completion", Close);
        if (screenshots is not null) run("D2c actual result and progress captures in both themes", () => Screenshots(screenshots));
        Directory.CreateDirectory("TestResults/image-batch-ui");
        File.WriteAllText("TestResults/image-batch-ui/evidence.json", JsonSerializer.Serialize(Evidence, new JsonSerializerOptions { WriteIndented = true }));
    }
    private static void Output(Session s, string? path = null)
    {
        Find<ComboBox>(s.View, "OutputLocation").SelectedIndex = 0;
        Find<TextBox>(s.View, "OutputDirectory").Text = path ?? Path.Combine(s.Root, "output");
    }
    private static void Finish(Session s)
    { Pump(() => !s.View.BatchRunning, 120); Pump(() => s.Tasks.IsQuiescent, 120); Check(s.View.LastBatchResult is not null); }
    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    private static void Start()
    {
        using var s = new Session(); Load(s, new ImageBatchInput(s.Images)); Output(s);
        Find<Button>(s.View, "StartBatch").PerformClick(); Finish(s);
        Check(s.View.Outcomes.Count == 2 && s.View.Outcomes.Values.All(r => r.Result.State == BatchItemState.Completed && File.Exists(r.Result.Image!.OutputPath)));
        Check(s.View.LastBatchRequest!.Inputs.All(i => i.ImportRoot == s.Images && !i.Recursive) && s.View.LastBatchRequest.Settings.ValidateBeforeProcessing);
        Check(s.Tasks.Snapshot.Any(t => t.Name == "Dávková konverze obrázků" && t.State == WorkState.Completed)); s.SameSources();
    }
    private static void Validation()
    {
        using var s = new Session(); Load(s, new ImageBatchInput(s.A));
        Find<ComboBox>(s.View, "OutputLocation").SelectedIndex = 0;
        s.View.StartBatch(); Check(s.View.LastBatchRequest is null);
        Output(s); Find<ComboBox>(s.View, "ResizeMode").SelectedIndex = 5;
        Find<NumericUpDown>(s.View, "TargetWidth").Value = 16384; Find<NumericUpDown>(s.View, "TargetHeight").Value = 16384;
        s.View.StartBatch(); Check(s.View.LastBatchRequest is null && !Directory.Exists(Path.Combine(s.Root, "output")));
    }
    private static void Missing()
    {
        using var s = new Session(); string path = Path.Combine(s.Images, "removed.png"); File.Copy(s.A, path); Load(s, new ImageBatchInput(path)); File.Delete(path); Output(s);
        s.View.StartBatch(); Finish(s); Check(s.View.LastBatchResult!.Error is not null && s.View.Outcomes[path].Result.State == BatchItemState.Failed);
        Check(!Directory.Exists(Path.Combine(s.Root, "output")) && Find<Label>(s.View, "WorkspaceStatus").AccessibleDescription!.Contains("Chyba"));
        s.View.ShowFullDetails(); Check(s.Shell.OwnedForms.Any(f => f.Controls.Find("FullImageDetails", true).Length == 1));
    }
    private static void Tree()
    {
        using var s = new Session(); string sub = Path.Combine(s.Images, "sub"); Directory.CreateDirectory(sub);
        string kept = Path.Combine(sub, "kept.png"), removed = Path.Combine(sub, "removed.png"); File.Copy(s.A, kept); File.Copy(s.A, removed);
        Load(s, new ImageBatchInput(s.Images, true)); int index = s.View.VisibleItems.ToList().FindIndex(i => i.Path == removed);
        Select(s, index); s.View.RemoveSelected(); File.Copy(s.A, Path.Combine(sub, "new-after-import.png"));
        Output(s); Find<CheckBox>(s.View, "PreserveTree").Checked = true; s.View.StartBatch(); Finish(s);
        Check(s.View.LastBatchRequest!.Inputs.Length == 3 && s.View.LastBatchRequest.Inputs.All(i => i.ImportRoot == s.Images));
        string output = Path.Combine(s.Root, "output", "Fotografie", "sub"); Check(File.Exists(Path.Combine(output, "kept.jpg")) && !File.Exists(Path.Combine(output, "removed.jpg")) && !File.Exists(Path.Combine(output, "new-after-import.jpg")));
    }
    private static void Changed()
    {
        using var s = new Session(); string bad = Path.Combine(s.Images, "changed.png"); File.Copy(s.A, bad); Load(s, new ImageBatchInput(s.Images));
        File.WriteAllText(bad, "changed invalid bytes"); string hash = Hash(bad); Output(s); s.View.StartBatch(); Finish(s);
        Check(s.View.Outcomes[bad].Result.State == BatchItemState.Failed && s.View.Outcomes[s.A].Result.State == BatchItemState.Completed && hash == Hash(bad));
    }
    private static void OutputFile()
    {
        using var s = new Session(); Load(s, new ImageBatchInput(s.A)); string path = Path.Combine(s.Root, "blocked"); File.WriteAllText(path, "old");
        Output(s, Path.Combine(path, "child")); s.View.StartBatch(); Finish(s); Check(s.View.LastBatchResult!.Error is not null && File.ReadAllText(path) == "old");
    }
    private static void Many(Session s, int count = 180)
    {
        string folder = Path.Combine(s.Root, "many"); Directory.CreateDirectory(folder);
        for (int i = 0; i < count; i++) File.Copy(s.A, Path.Combine(folder, $"image-{i:D4}.png"));
        Load(s, new ImageBatchInput(folder)); Output(s); Find<ComboBox>(s.View, "OutputFormat").SelectedIndex = 3;
    }
    private static void Active(Session s) { s.View.StartBatch(); Pump(() => s.View.CurrentProgress is { Active: > 0 }, 30); }
    private static void Snapshot()
    {
        using var s = new Session(); Many(s); Active(s); var request = s.View.LastBatchRequest!;
        Check(!Find<Button>(s.View, "AddImagesMenu").Enabled && !Find<ConverterSettingsPanel>(s.View, "ConverterSettings").Enabled);
        Find<TrackBar>(s.View, "Quality").Value = 12; s.View.ClearImages(); Check(request.Settings.Conversion.Quality == 90 && s.View.Items.Count == 180);
        s.View.CancelBatch(); Finish(s);
    }
    private static void Collisions()
    {
        foreach (int policy in new[] { 0, 1, 2 })
        {
            using var s = new Session(); Load(s, new ImageBatchInput(s.A)); Output(s);
            string output = Path.Combine(s.Root, "output"); Directory.CreateDirectory(output); string target = Path.Combine(output, "atelier-01.jpg"); File.WriteAllText(target, "old target");
            Find<ComboBox>(s.View, "CollisionPolicy").SelectedIndex = policy;
            RunCollisionBatch(s, policy == 2 ? "OverwriteSelected" : null);
            var r = s.View.Outcomes[s.A].Result;
            Check(policy == 0 ? r.State == BatchItemState.Skipped : r.State == BatchItemState.Completed);
            if (policy != 2) Check(File.ReadAllText(target) == "old target");
            if (policy == 1) Check(r.Image!.OutputPath!.EndsWith("atelier-01 (1).jpg", StringComparison.Ordinal)); s.SameSources();
        }
    }
    private static void ConfirmedCollisions(string? screenshots)
    {
        using var s = new Session("""{"OutputMode":1,"CollisionPolicy":0}""");
        Check(s.View.Settings.CollisionPolicy == BatchCollisionPolicy.Overwrite);
        Load(s, new ImageBatchInput(s.Images)); Output(s);
        string output = Path.Combine(s.Root, "output");
        Directory.CreateDirectory(output);
        string[] targets = s.View.Items.Select(i => Path.Combine(output, Path.GetFileNameWithoutExtension(i.Path) + ".jpg")).ToArray();
        foreach (string target in targets) File.WriteAllText(target, "old target");
        s.Shell.SetTheme(HubTheme.Light);
        Check(RunCollisionBatch(s, "SkipSelected", screenshots, "overwrite-light", targets.Length) == 1);
        Check(s.View.Outcomes.Values.All(row => row.Result.State == BatchItemState.Skipped));
        Check(targets.All(target => File.ReadAllText(target) == "old target"));
        s.Shell.SetTheme(HubTheme.Dark);
        Check(RunCollisionBatch(s, "CancelConflictBatch", screenshots, "overwrite-dark", targets.Length) == 1);
        Check(s.View.LastBatchResult!.Canceled && targets.All(target => File.ReadAllText(target) == "old target"));
        Check(RunCollisionBatch(s, "OverwriteSelected", conflicts: targets.Length) == 1);
        Check(s.View.Outcomes.Values.All(row => row.Result.State == BatchItemState.Completed));
        Check(targets.All(target => new FileInfo(target).Length > "old target".Length));
        s.SameSources();
    }
    private static int RunCollisionBatch(Session s, string? answer, string? screenshots = null, string? name = null, int conflicts = -1, Action<Form>? inspect = null)
    {
        using var timer = new System.Windows.Forms.Timer { Interval = 25 };
        int prompts = 0;
        timer.Tick += (_, _) =>
        {
            if (Application.OpenForms["ResolveOutputConflicts"] is not { Visible: true } dialog) return;
            timer.Stop();
            prompts++;
            var list = Find<ListView>(dialog, "OutputConflicts");
            // One dialog for all conflicts of the batch; everything starts selected for a single bulk decision.
            Check(list.VirtualListSize > 0 && list.SelectedIndices.Count == list.VirtualListSize);
            if (conflicts >= 0) Check(list.VirtualListSize == conflicts, "Conflicts: " + list.VirtualListSize);
            string detail = Find<TextBox>(dialog, "ConflictDetail").Text;
            Check(detail.Contains("Cíl: ") && Path.IsPathFullyQualified(detail[(detail.IndexOf("Cíl: ", StringComparison.Ordinal) + 5)..].Split(Environment.NewLine)[0]));
            Check(dialog.AcceptButton == Find<Button>(dialog, "ContinueBatch") && dialog.CancelButton == Find<Button>(dialog, "CancelConflictBatch"));
            inspect?.Invoke(dialog);
            if (screenshots is not null)
            {
                Directory.CreateDirectory(screenshots);
                using var image = Capture(dialog);
                image.Save(Path.Combine(screenshots, name + ".png"), ImageFormat.Png);
            }
            if (answer is null or "CancelConflictBatch") Find<Button>(dialog, "CancelConflictBatch").PerformClick();
            else { Find<Button>(dialog, answer).PerformClick(); Find<Button>(dialog, "ContinueBatch").PerformClick(); }
            timer.Start();
        };
        timer.Start();
        s.View.StartBatch(); Finish(s);
        if (answer is null) Check(prompts == 0);
        return prompts;
    }
    private static void DuplicateOutputs(string? screenshots)
    {
        // IC-B F-01: two inputs with the same output name are found before conversion; the default keeps both results.
        using var s = new Session("""{"OutputMode":1,"CollisionPolicy":0}""");
        string second = Path.Combine(s.Root, "second"); Directory.CreateDirectory(second);
        string copy = Path.Combine(second, Path.GetFileName(s.A)); File.Copy(s.A, copy);
        Load(s, new ImageBatchInput(s.A)); Load(s, new ImageBatchInput(copy)); Output(s);
        s.Shell.SetTheme(HubTheme.Light);
        Check(RunCollisionBatch(s, "NumberSelected", screenshots, "conflicts-light", conflicts: 1) == 1);
        var outputs = new[] { s.View.Outcomes[s.A].Result, s.View.Outcomes[copy].Result };
        Check(outputs.All(r => r.State == BatchItemState.Completed) && outputs[1].Image!.OutputPath!.EndsWith(" (1).jpg", StringComparison.Ordinal));
        s.Shell.SetTheme(HubTheme.Dark);
        foreach (var r in outputs) File.Delete(r.Image!.OutputPath!);
        Check(RunCollisionBatch(s, "SkipSelected", screenshots, "conflicts-dark", conflicts: 1) == 1);
        Check(s.View.Outcomes[s.A].Result.State == BatchItemState.Completed && s.View.Outcomes[copy].Result.State == BatchItemState.Skipped &&
            s.View.Outcomes[copy].Result.Error!.Message.Contains("položka č. 1"));
        s.SameSources();
    }
    private static void SourceConflict()
    {
        using var s = new Session(); Load(s, new ImageBatchInput(s.Images)); Output(s, s.Images);
        Find<ComboBox>(s.View, "OutputFormat").SelectedIndex = 1; Find<ComboBox>(s.View, "CollisionPolicy").SelectedIndex = 2;
        // IC-B: the conflict dialog offers only numbering or skipping for an original; replacing it is never offered.
        Check(RunCollisionBatch(s, "SkipSelected", conflicts: 2, inspect: dialog => Check(!Find<Button>(dialog, "OverwriteSelected").Enabled)) == 1);
        Check(s.View.Outcomes.Values.All(r => r.Result.State != BatchItemState.Completed && r.Result.Error?.Code == ImageErrorCode.SourceDestinationConflict)); s.SameSources();
    }
    private static void Progress()
    {
        using var s = new Session(); Many(s); Active(s); s.View.ShowBatchProgress(); var dialog = s.View.ProgressForm!;
        dialog.Close(); Check(!dialog.Visible && !dialog.IsDisposed && s.View.BatchRunning); s.View.ShowBatchProgress(); Check(ReferenceEquals(dialog, s.View.ProgressForm));
        Finish(s); Check(s.View.LastBatchResult!.Items.All(i => i.State == BatchItemState.Completed));
        Evidence.Add(new { test = "close-progress-without-cancel", result = s.View.LastBatchResult });
    }
    private static void Cancel()
    {
        using var s = new Session(); Many(s, 240); Active(s); s.View.CancelBatch(); Check(s.View.BatchRunning);
        Finish(s); var result = s.View.LastBatchResult!; Check(result.Canceled && result.Items.Any(i => i.State == BatchItemState.Canceled));
        Check(!Directory.GetFiles(s.Root, ".radimhub-*.tmp", SearchOption.AllDirectories).Any());
        foreach (var source in s.View.Items.Take(3)) using (new FileStream(source.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        Evidence.Add(new { test = "cancel-real-workers", result, serviceQuiescent = s.Tasks.IsQuiescent });
    }
    private static void Retry()
    {
        using var s = new Session(); string b = Path.Combine(s.Images, "retry-b.png"), c = Path.Combine(s.Images, "retry-c.png");
        File.Copy(s.A, b); File.Copy(s.A, c); Load(s, new ImageBatchInput(s.Images)); File.WriteAllText(b, "bad b"); File.WriteAllText(c, "bad c");
        Output(s); s.View.StartBatch(); Finish(s); string previous = Hash(s.View.Outcomes[s.A].Result.Image!.OutputPath!);
        File.Copy(s.A, b, true); File.Copy(s.A, c, true);
        int index = s.View.VisibleItems.ToList().FindIndex(i => i.Path == b); Select(s, index); s.View.StartBatch(retry: true); Finish(s);
        Check(s.View.LastBatchRequest!.Inputs.Single().Path == b && s.View.LastBatchRequest.ProtectedSources.Length == 4);
        Check(s.View.Outcomes[b].Result.State == BatchItemState.Completed && s.View.Outcomes[c].Result.State == BatchItemState.Failed && Hash(s.View.Outcomes[s.A].Result.Image!.OutputPath!) == previous);
    }
    private static void Inject(Session s, ImageProcessingError error)
    {
        var items = s.View.Items.ToImmutableArray(); var result = new ImageBatchResult(items.Select((i, n) => new ImageBatchItemResult(n, i.Path, Path.Combine(s.Root, "not-confirmed.jpg"), BatchItemState.Failed, null, error)).ToImmutableArray(), 0, false, 0, 0);
        typeof(ConverterWorkspace).GetMethod("ApplyResults", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(s.View, [result, items, s.View.Settings]);
    }
    private static void Uncertain()
    {
        using var s = new Session(); Load(s, new ImageBatchInput(s.A)); Output(s);
        Inject(s, new(ImageErrorCode.PublicationUncertain, "Neurčitý výsledek – test UI politiky", "Synthetic unit result, not a real SMB fault"));
        Select(s, 0); int before = s.Tasks.Snapshot.Count; s.View.StartBatch(retry: true); s.View.StartBatch();
        Check(!s.View.BatchRunning && s.View.LastBatchRequest is null && s.Tasks.Snapshot.Count == before);
        Check(!ConverterWorkspace.CanRetry(s.View.Outcomes[s.A].Result));
    }
    private static void Csv()
    {
        using var s = new Session(); Load(s, new ImageBatchInput(s.Images)); Output(s); s.View.StartBatch(); Finish(s);
        string csv = Path.Combine(s.Root, "výsledky.csv"); s.View.ExportCsv(csv); Pump(() => s.View.ExportCompletion is null && File.Exists(csv));
        byte[] before = File.ReadAllBytes(csv); Check(System.Text.Encoding.UTF8.GetString(before).Contains("modrá-kompozice"));
        s.View.ExportCsv(csv); Pump(() => s.View.ExportCompletion is null); Check(before.AsSpan().SequenceEqual(File.ReadAllBytes(csv)));
        Pump(() => s.Tasks.IsQuiescent); Check(s.Tasks.Snapshot.Count(t => t.Name.Contains("CSV")) == 2); s.SameSources();
    }
    private static void CsvRejection()
    {
        foreach (var theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            using var s = new Session(); s.Shell.SetTheme(theme);
            string source = Path.Combine(s.Images, "=1+1.png"); File.Copy(s.A, source);
            Load(s, new ImageBatchInput(source)); Output(s); s.View.StartBatch(); Finish(s);
            string image = s.View.Outcomes[source].Result.Image!.OutputPath!;
            string originalHash = Hash(source), resultHash = Hash(image), csv = Path.Combine(s.Root, "rejected.csv");
            s.View.ExportCsv(csv); Pump(() => s.View.ExportCompletion is null && s.Tasks.IsQuiescent);
            var status = Find<Label>(s.View, "WorkspaceStatus");
            Check(!File.Exists(csv) && status.Text.Contains("řádek 2, sloupec „Název“") && status.AccessibleDescription == status.Text);
            Check(s.Tasks.Snapshot.Any(t => t.Name.Contains("CSV") && t.State == WorkState.Failed && t.Error!.Contains("Název")));
            Check(Hash(source) == originalHash && Hash(image) == resultHash && !s.View.BatchRunning);
            Check(!Directory.GetFiles(s.Root, ".radimhub-*.tmp", SearchOption.AllDirectories).Any());
            Evidence.Add(new { test = "CSV refusal through real UI", theme = theme.ToString(), status = status.Text,
                originalHash, resultHash, noCsv = true, taskFailed = true }); s.SameSources();
        }
    }
    private static void Open()
    {
        using var s = new Session(); Load(s, new ImageBatchInput(s.A)); Output(s); s.View.StartBatch(); Finish(s);
        string? actual = null; s.View.OpenFolderForTest = directory => actual = directory; s.View.OpenOutput(); Pump(() => actual is not null);
        Check(actual == Path.GetDirectoryName(s.View.Outcomes[s.A].Result.Image!.OutputPath));
    }
    private static void SelectionAfterSort()
    {
        using var s = new Session(); Load(s, new ImageBatchInput(s.Images)); Select(s, 1); string path = s.View.VisibleItems[1].Path;
        s.View.SortBy(0);
        Check(s.List.SelectedIndices.Count == 1 && s.View.VisibleItems[s.List.SelectedIndices[0]].Path == path);
    }
    private static void LongError()
    {
        using var s = new Session(); Load(s, new ImageBatchInput(s.A)); string detail = "Chyba; \"citace\"\r\n" + new string('ž', 15_000) + "KONEC";
        Inject(s, new(ImageErrorCode.Io, "Dlouhá chyba", detail)); Select(s, 0); s.View.ShowFullDetails();
        var text = s.Shell.OwnedForms.SelectMany(f => f.Controls.Find("FullImageDetails", true)).OfType<TextBox>().Single();
        Check(text.ReadOnly && text.ScrollBars == ScrollBars.Both && text.Text.Contains(detail) && text.AccessibleDescription!.Contains(detail));
    }
    private static void Splitter()
    {
        using var s = new Session(); var split = s.View.Controls.Cast<Control>().SelectMany(All).OfType<SplitContainer>().Single();
        split.SplitterDistance = Math.Max(split.Panel1MinSize, (split.Orientation == Orientation.Vertical ? split.Width : split.Height) / 2); int position = split.SplitterDistance;
        s.Shell.SetTheme(HubTheme.Light); s.Shell.ShowHome(); s.Shell.OpenModule("ImageConverter"); Check(split.SplitterDistance == position);
        static IEnumerable<Control> All(Control control) => new[] { control }.Concat(control.Controls.Cast<Control>().SelectMany(All));
    }
    private static void Navigation()
    {
        using var s = new Session(); Many(s); Active(s); var screen = s.View; var request = s.View.LastBatchRequest;
        s.Shell.ShowHome(); s.Shell.OpenModule("Rozcestnik"); s.Shell.SetTheme(HubTheme.Light); s.Shell.OpenModule("ImageConverter");
        Check(ReferenceEquals(screen, s.View) && ReferenceEquals(request, s.View.LastBatchRequest)); Finish(s);
        Check(s.View.LastBatchResult!.Items.All(i => i.State == BatchItemState.Completed));
    }
    private static void PollTimer()
    {
        // IC-B F-04: no periodic repaint while idle, in a hidden tab or a minimized window; the batch itself never pauses.
        using var s = new Session(); Many(s, 240);
        Find<ComboBox>(s.View, "CollisionPolicy").SelectedIndex = 1; // the second batch numbers instead of asking
        Pump(() => !s.View.PollTimerRunningForTest, 30);
        Active(s); Check(s.View.PollTimerRunningForTest, "Timer does not observe an active batch");
        s.Shell.ShowHome(); Application.DoEvents(); Check(!s.View.PollTimerRunningForTest, "Timer runs in a hidden tab");
        Pump(() => s.View.CurrentProgress is { Total: > 0 } p && p.Finished == p.Total, 120);
        Check(s.View.BatchRunning && !s.View.PollTimerRunningForTest);
        // The finished batch is picked up only by the resumed timer.
        s.Shell.OpenModule("ImageConverter"); Finish(s); Check(s.View.LastBatchResult!.Items.All(i => i.State == BatchItemState.Completed));
        Pump(() => !s.View.PollTimerRunningForTest, 30);
        Active(s); s.Shell.WindowState = FormWindowState.Minimized; Application.DoEvents();
        Check(!s.View.PollTimerRunningForTest, "Timer runs in a minimized window");
        Pump(() => s.View.CurrentProgress is { Total: > 0 } p && p.Finished == p.Total, 120);
        Check(s.View.BatchRunning);
        s.Shell.WindowState = FormWindowState.Normal; Finish(s); Pump(() => !s.View.PollTimerRunningForTest, 30);
        Evidence.Add(new { test = "icb-f04-poll-timer", hiddenPaused = true, minimizedPaused = true, idleStopped = true });
    }
    internal static void MinimumLayout()
    {
        using var s = new Session(); s.Shell.Size = s.Shell.MinimumSize; Application.DoEvents();
        var bounds = s.View.RectangleToClient(s.List.RectangleToScreen(s.List.ClientRectangle));
        var controls = All(s.View).Where(c => c is TableLayoutPanel or SplitContainer or FlowLayoutPanel or ListView)
            .Select(c => new { type = c.GetType().Name, c.Name, c.Bounds, c.MinimumSize }).ToArray();
        Directory.CreateDirectory("TestResults/image-batch-ui");
        File.WriteAllText("TestResults/image-batch-ui/minimum-layout.json", JsonSerializer.Serialize(controls));
        using (var image = Capture(s.Shell)) image.Save("TestResults/image-batch-ui/minimum.png");
        Check(s.View.ClientRectangle.Contains(bounds), JsonSerializer.Serialize(new { view = s.View.Size, bounds }));
        static IEnumerable<Control> All(Control control) => new[] { control }.Concat(control.Controls.Cast<Control>().SelectMany(All));
    }
    private static void Close()
    {
        using var s = new Session(); Many(s, 300); Active(s); var work = (ImageBatchWork)typeof(ConverterWorkspace).GetField("_batchWork", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(s.View)!;
        s.View.ShowBatchProgress(); s.Shell.Close(); Pump(() => s.Shell.IsDisposed, 45); Check(work.Completion.IsCompleted && s.Tasks.IsQuiescent);
        var result = work.Completion.GetAwaiter().GetResult(); Check(result.Canceled && result.Items.Any(i => i.State == BatchItemState.Canceled));
        Check(!Directory.GetFiles(s.Root, ".radimhub-*.tmp", SearchOption.AllDirectories).Any());
        Evidence.Add(new { test = "actual-shell-close", result, serviceQuiescent = s.Tasks.IsQuiescent });
    }
    private static void Screenshots(string directory)
    {
        Directory.CreateDirectory(directory); using var s = new Session(); string bad = Path.Combine(s.Images, "changed-after-import.png"); File.Copy(s.A, bad);
        Load(s, new ImageBatchInput(s.Images)); File.WriteAllText(bad, "invalid after import"); Output(s); s.View.StartBatch(); Finish(s);
        Select(s, s.View.VisibleItems.ToList().FindIndex(i => i.Path == bad)); s.Shell.ClientSize = new(1440, 900);
        foreach (var theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            s.Shell.SetTheme(theme); using (var image = Capture(s.Shell)) image.Save(Path.Combine(directory, "results-" + theme.ToString().ToLowerInvariant() + ".png"), ImageFormat.Png);
            s.View.ShowBatchProgress(); using (var image = Capture(s.View.ProgressForm!)) image.Save(Path.Combine(directory, "progress-" + theme.ToString().ToLowerInvariant() + ".png"), ImageFormat.Png);
            s.View.ProgressForm!.Hide();
        }
    }
    private static Bitmap Capture(Form form)
    {
        form.Refresh(); Application.DoEvents(); var bitmap = new Bitmap(form.ClientSize.Width, form.ClientSize.Height);
        using var graphics = Graphics.FromImage(bitmap); nint dc = graphics.GetHdc();
        try { Check(PrintWindow(form.Handle, dc, 1)); } finally { graphics.ReleaseHdc(dc); } return bitmap;
    }
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint form, nint dc, uint flags);
}
