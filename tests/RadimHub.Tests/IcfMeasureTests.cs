using System.Collections.Immutable;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using RadimHub.Core;
using RadimHub.ImageProcessing;
using RadimHub.Modules.ImageConverter;
using RadimHub.Shell;

/// <summary>
/// IC-F measurements of resources and performance (synthetic data in temporary folders). Every measurement prints one
/// "MEASURE:" JSON line; managed memory (GC heap and committed) is reported apart from the process private bytes, whose
/// difference is native memory (Magick.NET, GDI+, the CLR itself). A collection is forced only where retention is the
/// question; otherwise peaks are sampled while work runs.
/// </summary>
internal static class IcfMeasureTests
{
    internal static void Register(Action<string, Action> run, string? only)
    {
        void Add(string name, Action action) { if (only is null || name.Contains(only, StringComparison.OrdinalIgnoreCase)) run(name, action); }
        Add("ICF-M1 snapshot of assets in a programmatic session: kept while the session is referenced, released after", Snapshot);
        Add("ICF-M2 concurrent programmatic batches with 32 Mpx of assets each: peak and residual memory", Concurrent);
        Add("ICF-M3 large sources and target size with several attempts", LargeSources);
        Add("ICF-M4 long batch of 1000 images: time and memory trend", LongBatch);
        Add("ICF-M5 opening and closing Prism 30 times with a list: memory, handles, GDI and USER objects", OpenClose);
        Add("ICF-M6 repeated preview and settings changes: memory trend and UI responsiveness", PreviewChurn);
        Add("ICF-M7 work list of 5000 items: import, save, restore after restart, filter", LargeWorklist);
        Add("ICF-M8 failed programmatic session (damaged sources, unwritable output): snapshot released", FailedSession);
        Add("ICF-M9 result previews in the workspace while a programmatic batch runs: latency and memory", PreviewWithBatch);
    }

    private static void Check(bool condition, string message = "Assertion failed") { if (!condition) throw new InvalidOperationException(message); }
    private static T Find<T>(Control root, string name) where T : Control => root.Controls.Find(name, true).OfType<T>().Single();
    private static void Report(string name, object values) =>
        Console.WriteLine("MEASURE: " + JsonSerializer.Serialize(new { name, values }));

    [DllImport("user32.dll")] private static extern int GetGuiResources(nint process, int flags);

    internal sealed record Memory(double GcHeapMiB, double GcCommittedMiB, double PrivateMiB, double NativeMiB, double WorkingSetMiB, int Handles, int Gdi, int User);

    internal static Memory Sample(bool collect)
    {
        if (collect) { for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); } GC.Collect(); }
        using var p = Process.GetCurrentProcess();
        p.Refresh();
        var info = GC.GetGCMemoryInfo();
        double mib(long v) => Math.Round(v / 1048576.0, 1);
        long committed = info.TotalCommittedBytes;
        return new(mib(GC.GetTotalMemory(false)), mib(committed), mib(p.PrivateMemorySize64), mib(p.PrivateMemorySize64 - committed), mib(p.WorkingSet64),
            p.HandleCount, GetGuiResources(p.Handle, 0), GetGuiResources(p.Handle, 1));
    }

    /// <summary>Samples peaks of private bytes and the managed heap while work runs (25 ms).</summary>
    private sealed class Peak : IDisposable
    {
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _task;
        internal long Private, Managed;
        internal Peak()
        {
            _task = Task.Run(async () =>
            {
                using var p = Process.GetCurrentProcess();
                while (!_stop.IsCancellationRequested)
                {
                    p.Refresh();
                    Private = Math.Max(Private, p.PrivateMemorySize64);
                    Managed = Math.Max(Managed, GC.GetTotalMemory(false));
                    try { await Task.Delay(25, _stop.Token); } catch (OperationCanceledException) { }
                }
            });
        }
        internal object Values => new { peakPrivateMiB = Math.Round(Private / 1048576.0, 1), peakManagedMiB = Math.Round(Managed / 1048576.0, 1) };
        public void Dispose() { _stop.Cancel(); _task.Wait(); _stop.Dispose(); }
    }

    internal sealed class Fixture : IDisposable
    {
        internal readonly string Root = Directory.CreateTempSubdirectory("RadimHub-ICF-").FullName;
        internal readonly TaskService Tasks = new();
        internal readonly CancellationTokenSource Lifetime = new();
        internal readonly ImageBatchTaskService Batches;
        internal readonly ImageConverterServices Services;
        internal readonly PrismConversionService Conversions;
        internal Fixture()
        {
            Batches = new(Tasks, Lifetime.Token);
            Services = new(Path.Combine(Root, "data"), () => new Lease());
            Conversions = new(Batches, Services);
        }
        internal string Image(string name, int width, int height, Color color, bool noise = false)
        {
            string path = Path.GetFullPath(Path.Combine(Root, "in", name)); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
            if (noise) Noise(bitmap, name.GetHashCode());
            else using (var g = Graphics.FromImage(bitmap)) { g.Clear(color); using var b = new SolidBrush(Color.White); g.FillEllipse(b, width / 8, height / 8, width / 2, height / 2); }
            bitmap.Save(path, ImageFormat.Png); return path;
        }
        internal PrismAsset Asset(string name, int width, int height, Color color)
        {
            using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bitmap)) { g.Clear(Color.FromArgb(160, color)); using var b = new SolidBrush(Color.White); g.FillRectangle(b, 10, 10, width / 3, height / 3); }
            using var stream = new MemoryStream(); bitmap.Save(stream, ImageFormat.Png);
            var result = Services.Assets.ImportAsync(stream.ToArray(), name, null, "Logo").GetAwaiter().GetResult();
            Check(result.Succeeded, result.Error ?? "asset");
            return result.Asset!;
        }
        internal ImageBatchSettings Settings(ImageFileFormat format, string output, params Guid[] assets) =>
            Settings(format, output, BatchCollisionPolicy.Number, assets);
        internal ImageBatchSettings Settings(ImageFileFormat format, string output, BatchCollisionPolicy policy, params Guid[] assets)
        {
            var overlays = assets.Select((id, n) => new OverlayOperation(Guid.NewGuid(), id)
            {
                SizeMode = OverlaySizeMode.PercentOfImage, Percent = 20, Reference = OverlayReference.ShorterSide, Measured = OverlayDimension.Width,
                Anchor = n % 2 == 0 ? CropAnchor.BottomLeft : CropAnchor.TopRight, OffsetUnit = GeometryUnit.Percent, OffsetX = 2, OffsetY = 2,
                OffsetReference = OverlayOffsetReference.ShorterSide,
            }).ToArray();
            var profile = IcdPrismTests.WithOverlay(ConverterRules.Factory, overlays) with
            {
                Conversion = ConverterRules.Factory.Conversion with { Format = format, Quality = 85 },
                Output = new(BatchOutputMode.CommonDirectory, output, "Converted", false, policy)
            };
            return profile.ToSettings(ConverterBatch.Default);
        }
        public void Dispose()
        {
            Lifetime.Cancel();
            try { Directory.Delete(Root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        private sealed class Lease : IDisposable { public void Dispose() { } }
    }

    private static void Noise(Bitmap bitmap, int seed)
    {
        var random = new Random(seed);
        var data = bitmap.LockBits(new(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
        var row = new byte[data.Stride];
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width * 3; x++) row[x] = (byte)((x * 7 + y * 3) % 256 / 2 + random.Next(128));
            Marshal.Copy(row, 0, data.Scan0 + y * data.Stride, row.Length);
        }
        bitmap.UnlockBits(data);
    }

    // ---- M1 ------------------------------------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference[] Assets, WeakReference Session, ImageBatchResult Result) RunSession(Fixture f, Guid[] assets, ImmutableArray<ImageBatchInput> inputs, string output)
    {
        var session = f.Conversions.StartAsync(new(inputs, f.Settings(ImageFileFormat.Jpeg, output, assets))).GetAwaiter().GetResult();
        var weak = session.Request.Settings.Pipeline!.Assets.Values.Select(a => new WeakReference(a)).ToArray();
        var result = session.Completion.WaitAsync(TimeSpan.FromMinutes(5)).GetAwaiter().GetResult();
        return (weak, new WeakReference(session), result);
    }

    /// <summary>Runs a session and samples while the caller still holds it; the session is unreachable after the return.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference[] Assets, Memory WhileHeld, bool AliveWhileHeld) RunHeldSession(Fixture f, Guid[] assets, ImmutableArray<ImageBatchInput> inputs, string output)
    {
        var session = f.Conversions.StartAsync(new(inputs, f.Settings(ImageFileFormat.Jpeg, output, assets))).GetAwaiter().GetResult();
        var weak = session.Request.Settings.Pipeline!.Assets.Values.Select(a => new WeakReference(a)).ToArray();
        session.Completion.WaitAsync(TimeSpan.FromMinutes(5)).GetAwaiter().GetResult();
        var memory = Sample(true);
        bool alive = weak.All(w => w.IsAlive);
        GC.KeepAlive(session);
        return (weak, memory, alive);
    }

    private static void Snapshot()
    {
        using var f = new Fixture();
        var a = f.Asset("velky-a.png", 4000, 4000, Color.Red);
        var b = f.Asset("velky-b.png", 4000, 4000, Color.Blue);
        var inputs = Enumerable.Range(0, 4).Select(i => new ImageBatchInput(f.Image($"s{i}.png", 1600, 1200, Color.SteelBlue))).ToImmutableArray();
        var baseline = Sample(true);

        // Held by the caller: the snapshot lives with the session (documented behavior).
        var held = RunHeldSession(f, [a.Id, b.Id], inputs, Path.Combine(f.Root, "out1"));
        var whileHeld = held.WhileHeld;
        bool aliveWhileHeld = held.AliveWhileHeld;
        var heldAssets = held.Assets;
        var afterHeldDropped = Sample(true);
        bool releasedAfterDrop = heldAssets.All(w => !w.IsAlive);

        // Not held: nothing of the engine, the batch service or TaskService keeps the snapshot after the end.
        var (weak, session, result) = RunSession(f, [a.Id, b.Id], inputs, Path.Combine(f.Root, "out2"));
        Check(result.Items.All(i => i.State == BatchItemState.Completed), "batch");
        var after = Sample(true);
        bool released = weak.All(w => !w.IsAlive) && !session.IsAlive;

        // Canceled and failed sessions release the same way.
        var cancelInputs = Enumerable.Range(0, 30).Select(i => new ImageBatchInput(f.Image($"c{i}.png", 1600, 1200, Color.Olive))).ToImmutableArray();
        var canceledWeak = CancelSession(f, [a.Id, b.Id], cancelInputs, Path.Combine(f.Root, "out3"));
        var afterCancel = Sample(true);
        bool canceledReleased = canceledWeak.All(w => !w.IsAlive);

        Report("M1 snapshot", new { assetsMpx = 32, baseline, whileHeld, aliveWhileHeld, afterHeldDropped, releasedAfterDrop, after, released, afterCancel, canceledReleased });
        Check(aliveWhileHeld, "snapshot released while the session is held");
        Check(releasedAfterDrop && released && canceledReleased, "snapshot retained after the session ended");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] CancelSession(Fixture f, Guid[] assets, ImmutableArray<ImageBatchInput> inputs, string output)
    {
        var session = f.Conversions.StartAsync(new(inputs, f.Settings(ImageFileFormat.Jpeg, output, assets))).GetAwaiter().GetResult();
        var weak = session.Request.Settings.Pipeline!.Assets.Values.Select(a => new WeakReference(a)).ToArray();
        var spin = Stopwatch.StartNew();
        while (session.Progress is not { Finished: > 0 } && spin.Elapsed.TotalSeconds < 60) Thread.Sleep(10);
        session.Cancel();
        var result = session.Completion.WaitAsync(TimeSpan.FromMinutes(5)).GetAwaiter().GetResult();
        Check(result.Canceled || result.Items.Any(i => i.State == BatchItemState.Canceled), "not canceled");
        return weak;
    }

    // ---- M2 ------------------------------------------------------------------------------------------------------

    private static void Concurrent()
    {
        using var f = new Fixture();
        var assets = new[] { f.Asset("a.png", 4000, 4000, Color.Red), f.Asset("b.png", 4000, 4000, Color.Blue) }.Select(x => x.Id).ToArray();
        var inputs = Enumerable.Range(0, 8).Select(i => new ImageBatchInput(f.Image($"k{i}.png", 2000, 1500, Color.Teal))).ToImmutableArray();
        var rows = new List<object>();
        foreach (int count in new[] { 1, 2, 4 })
        {
            var baseline = Sample(true);
            var watch = Stopwatch.StartNew();
            object peak = RunConcurrent(f, assets, inputs, count);
            double seconds = Math.Round(watch.Elapsed.TotalSeconds, 2);
            var residual = Sample(true);
            rows.Add(new { concurrentBatches = count, images = count * inputs.Length, seconds, baseline, peak, residual });
        }
        Report("M2 concurrent", rows);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static object RunConcurrent(Fixture f, Guid[] assets, ImmutableArray<ImageBatchInput> inputs, int count)
    {
        using var p = new Peak();
        var sessions = Enumerable.Range(0, count).Select(n => f.Conversions.StartAsync(new(inputs,
            f.Settings(ImageFileFormat.Jpeg, Path.Combine(f.Root, $"out-{count}-{n}"), assets)))).ToArray();
        var results = Task.WhenAll(sessions.Select(async s => await (await s).Completion)).WaitAsync(TimeSpan.FromMinutes(10)).GetAwaiter().GetResult();
        Check(results.All(r => r.Items.All(i => i.State == BatchItemState.Completed)), "concurrent batch failed");
        return p.Values;
    }

    // ---- M3 ------------------------------------------------------------------------------------------------------

    private static void LargeSources()
    {
        using var f = new Fixture();
        var asset = f.Asset("logo.png", 1200, 600, Color.Green);
        var rows = new List<object>();
        foreach (var (w, h) in new[] { (6000, 4000), (8000, 4000) })
        {
            string source = f.Image($"big-{w}x{h}.png", w, h, Color.Brown);
            var baseline = Sample(true);
            var watch = Stopwatch.StartNew();
            ImageBatchResult result; object peak;
            using (var p = new Peak())
            {
                var session = f.Conversions.StartAsync(new([new ImageBatchInput(source)], f.Settings(ImageFileFormat.Jpeg, Path.Combine(f.Root, $"big-out-{w}"), asset.Id))).GetAwaiter().GetResult();
                result = session.Completion.WaitAsync(TimeSpan.FromMinutes(5)).GetAwaiter().GetResult();
                peak = p.Values;
            }
            var item = result.Items.Single();
            rows.Add(new { source = $"{w}×{h}", mpx = w * h / 1e6, state = item.State.ToString(), error = item.Error?.Message, seconds = Math.Round(watch.Elapsed.TotalSeconds, 2), baseline, peak, residual = Sample(true) });
        }
        // Target size: noisy 12 Mpx JPEG searched down to 900 kB (several attempts), with and without downscaling.
        string noisy = f.Image("noise-12mpx.png", 4200, 2850, Color.Black, noise: true);
        foreach (bool downscale in new[] { false, true })
        {
            var settings = f.Settings(ImageFileFormat.Jpeg, Path.Combine(f.Root, "target-" + downscale)) with
            { TargetSize = new() { MaxBytes = downscale ? 300_000 : 900_000, MinQuality = 30, AllowDownscale = downscale } };
            var watch = Stopwatch.StartNew();
            ImageBatchResult result; object peak;
            using (var p = new Peak())
            {
                var session = f.Conversions.StartAsync(new([new ImageBatchInput(noisy)], settings)).GetAwaiter().GetResult();
                result = session.Completion.WaitAsync(TimeSpan.FromMinutes(5)).GetAwaiter().GetResult();
                peak = p.Values;
            }
            var report = result.Items.Single().Image?.TargetSize;
            rows.Add(new { source = "4200×2850 šum, cíl", downscale, report?.MaxBytes, report?.Bytes, report?.Quality, report?.Attempts, report?.Scale, report?.Met,
                state = result.Items.Single().State.ToString(), seconds = Math.Round(watch.Elapsed.TotalSeconds, 2), peak, residual = Sample(true) });
        }
        Report("M3 large and target", rows);
    }

    // ---- M4 ------------------------------------------------------------------------------------------------------

    private static void LongBatch()
    {
        using var f = new Fixture();
        string seed = f.Image("seed.png", 800, 600, Color.Coral);
        string folder = Path.Combine(f.Root, "long");
        Directory.CreateDirectory(folder);
        for (int i = 0; i < 1000; i++) File.Copy(seed, Path.Combine(folder, $"img-{i:D4}.png"));
        var asset = f.Asset("logo.png", 400, 200, Color.Green);
        var baseline = Sample(true);
        var trend = new List<object>();
        var watch = Stopwatch.StartNew();
        ImageBatchResult result; object peak;
        using (var p = new Peak())
        {
            var session = f.Conversions.StartAsync(new([new ImageBatchInput(folder)], f.Settings(ImageFileFormat.WebP, Path.Combine(f.Root, "long-out"), asset.Id))).GetAwaiter().GetResult();
            int next = 0;
            while (!session.Completion.IsCompleted)
            {
                if (session.Progress is { Total: > 0 } progress && progress.Finished * 4 >= next * progress.Total)
                { trend.Add(new { finished = progress.Finished, seconds = Math.Round(watch.Elapsed.TotalSeconds, 1), memory = Sample(false) }); next++; }
                Thread.Sleep(50);
            }
            result = session.Completion.GetAwaiter().GetResult();
            peak = p.Values;
        }
        double seconds = watch.Elapsed.TotalSeconds;
        Check(result.Items.Length == 1000 && result.Items.All(i => i.State == BatchItemState.Completed), "long batch");
        Report("M4 long batch", new { images = 1000, format = "PNG 800×600 → WebP + grafika", seconds = Math.Round(seconds, 1), imagesPerSecond = Math.Round(1000 / seconds, 1), baseline, peak, trend, residual = Sample(true) });
    }

    // ---- UI measurements -------------------------------------------------------------------------------------------

    private sealed class App : IDisposable
    {
        internal TaskService Tasks { get; } = new();
        internal ImageConverterModule Module { get; } = new();
        private readonly ModuleHost _host;
        internal MainForm Shell { get; }
        internal ConverterWorkspace View => (ConverterWorkspace)Module.Screen;
        internal string Data { get; }
        internal App(string root)
        {
            var paths = new HubPaths(root);
            Data = paths.ModuleDirectory("ImageConverter");
            _host = new([Module], paths, Tasks);
            Shell = new(_host, Tasks, new(Path.Combine(root, "settings"))) { ClientSize = new(1280, 820), StartPosition = FormStartPosition.Manual, Location = new(20, 20) };
            Shell.Show(); Shell.OpenModule("ImageConverter"); Application.DoEvents();
        }
        internal void CloseTab()
        {
            var closing = Shell.CloseModulesAsync(["ImageConverter"]);
            ImageWorkspaceTests.Pump(() => closing.IsCompleted, 60);
            Check(closing.Result, "tab did not close");
        }
        internal void ReopenTab() { Shell.OpenModule("ImageConverter"); Application.DoEvents(); }
        public void Dispose()
        {
            if (!Shell.IsDisposed) { Shell.Close(); ImageWorkspaceTests.Pump(() => Shell.IsDisposed, 60); }
            Shell.Dispose(); _host.Dispose(); Module.Dispose(); Tasks.Dispose();
        }
    }

    /// <summary>Pumps the UI until <paramref name="done"/>, returning the longest single message-processing pause (ms).</summary>
    private static double Responsive(Func<bool> done, int seconds = 120)
    {
        var watch = Stopwatch.StartNew(); double worst = 0;
        while (!done())
        {
            Check(watch.Elapsed.TotalSeconds < seconds, "UI timeout");
            var step = Stopwatch.StartNew(); Application.DoEvents(); worst = Math.Max(worst, step.Elapsed.TotalMilliseconds);
            Thread.Sleep(3);
        }
        return Math.Round(worst, 1);
    }

    private static string Root(string name)
    {
        string root = Path.Combine(Path.GetTempPath(), "RadimHub-ICF-" + name + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "img"));
        return root;
    }

    private static void Delete(string root)
    {
        Check(Path.GetFileName(root).StartsWith("RadimHub-ICF-") && root.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase));
        try { Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static string[] Files(string root, int count, int width, int height)
    {
        string seed = Path.Combine(root, "seed.png");
        using (var bitmap = new Bitmap(width, height)) { using (var g = Graphics.FromImage(bitmap)) g.Clear(Color.SlateBlue); bitmap.Save(seed, ImageFormat.Png); }
        var paths = new string[count];
        for (int i = 0; i < count; i++) { paths[i] = Path.Combine(root, "img", $"foto-{i:D5}.png"); File.Copy(seed, paths[i]); }
        return paths;
    }

    private static void OpenClose()
    {
        string root = Root("open");
        try
        {
            var files = Files(root, 200, 640, 480);
            var trend = new List<object>();
            using var app = new App(root);
            app.View.Import([new ImageBatchInput(Path.Combine(root, "img"))]);
            ImageWorkspaceTests.Pump(() => !app.View.Importing, 120);
            Check(app.View.Items.Count == 200, "import");
            trend.Add(new { cycle = 0, memory = Sample(true) });
            var times = new List<double>(); var opens = new List<double>();
            for (int cycle = 1; cycle <= 30; cycle++)
            {
                app.CloseTab();
                var watch = Stopwatch.StartNew();
                app.Shell.OpenModule("ImageConverter");
                opens.Add(watch.Elapsed.TotalMilliseconds);
                Application.DoEvents();
                ImageWorkspaceTests.Pump(() => app.View.Items.Count == 200 && !app.View.CheckingFiles, 60);
                times.Add(watch.Elapsed.TotalMilliseconds);
                if (cycle % 10 == 0) trend.Add(new { cycle, memory = Sample(true) });
            }
            Report("M5 open/close", new { items = 200, cycles = 30, reopenMsMedian = Math.Round(times.Order().ElementAt(times.Count / 2), 0), reopenMsMax = Math.Round(times.Max(), 0),
                openModuleCallMsMedian = Math.Round(opens.Order().ElementAt(opens.Count / 2), 0), trend });
        }
        finally { Delete(root); }
    }

    private static void PreviewChurn()
    {
        string root = Root("preview");
        try
        {
            Files(root, 30, 3000, 2000);
            var trend = new List<object>();
            using var app = new App(root);
            app.View.Import([new ImageBatchInput(Path.Combine(root, "img"))]);
            ImageWorkspaceTests.Pump(() => !app.View.Importing, 120);
            var list = Find<ListView>(app.View, "Images");
            var quality = Find<TrackBar>(app.View, "Quality");
            Find<ComboBox>(app.View, "PreviewMode").SelectedIndex = (int)CompareMode.Result; Application.DoEvents();
            trend.Add(new { step = 0, memory = Sample(true) });
            double worst = 0; var times = new List<double>();
            for (int step = 1; step <= 60; step++)
            {
                list.SelectedIndices.Clear(); list.SelectedIndices.Add(step % 30); list.Items[step % 30].Focused = true;
                quality.Value = 50 + step % 40;
                var watch = Stopwatch.StartNew();
                worst = Math.Max(worst, Responsive(() => app.View.PreviewImage is not null && !app.View.ResultPending && app.View.ResultPreview is not null));
                times.Add(watch.Elapsed.TotalMilliseconds);
                if (step % 20 == 0) trend.Add(new { step, memory = Sample(true) });
            }
            Report("M6 preview churn", new { images = "30 × 3000×2000 PNG", steps = 60, resultMsMedian = Math.Round(times.Order().ElementAt(times.Count / 2), 0), resultMsMax = Math.Round(times.Max(), 0), worstUiPauseMs = worst, trend });
        }
        finally { Delete(root); }
    }

    private static void LargeWorklist()
    {
        string root = Root("list");
        try
        {
            Files(root, 5000, 64, 48);
            object first;
            string worklist;
            using (var app = new App(root))
            {
                var watch = Stopwatch.StartNew();
                app.View.Import([new ImageBatchInput(Path.Combine(root, "img"))]);
                double pause = Responsive(() => !app.View.Importing, 300);
                double importSeconds = watch.Elapsed.TotalSeconds;
                Check(app.View.Items.Count == 5000, "import " + app.View.Items.Count);
                // The list is saved in the background at most every 2 s: the time until the file holds all items.
                watch.Restart();
                worklist = Path.Combine(app.Data, PrismWorklistStore.FileName);
                var store = new PrismWorklistStore(app.Data, null);
                ImageWorkspaceTests.Pump(() =>
                {
                    try { return File.Exists(worklist) && store.Load().Document?.Items.Count == 5000; }
                    catch (IOException) { return false; }
                }, 60);
                double saveMs = watch.Elapsed.TotalMilliseconds;
                var load = Stopwatch.StartNew(); store.Load(); double loadMs = load.Elapsed.TotalMilliseconds;
                var keys = new List<double>();
                foreach (string text in new[] { "f", "fo", "foto-0", "foto-04", "foto-049", "" })
                { var k = Stopwatch.StartNew(); app.View.SetSearch(text); Application.DoEvents(); keys.Add(k.Elapsed.TotalMilliseconds); }
                first = new { importSeconds = Math.Round(importSeconds, 1), worstUiPauseDuringImportMs = pause, savedAfterMs = Math.Round(saveMs, 0), storeLoadMs = Math.Round(loadMs, 0),
                    worklistKiB = new FileInfo(worklist).Length / 1024, filterMsMax = Math.Round(keys.Max(), 1), memory = Sample(true) };
            }
            // The list is restored synchronously while the tab opens (the shell, the module and the workspace are created in the
            // constructor of App); the check of the files then runs in the background: both times are measured.
            var open = Stopwatch.StartNew();
            using (var app = new App(root))
            {
                double openMs = open.Elapsed.TotalMilliseconds;
                bool checkingAfterOpen = app.View.CheckingFiles;
                double pause = Responsive(() => app.View.Items.Count == 5000 && !app.View.CheckingFiles, 300);
                Check(app.View.Items.Count == 5000, "restored " + app.View.Items.Count);
                Report("M7 large work list", new { items = 5000, first, openWithRestoreMs = Math.Round(openMs, 0), checkingAfterOpen,
                    restoreAndCheckMs = Math.Round(open.Elapsed.TotalMilliseconds, 0), worstUiPauseAfterOpenMs = pause, afterRestore = Sample(true) });
            }
            // Reference: the same opening with an empty list.
            string empty = Root("empty");
            try
            {
                var bare = Stopwatch.StartNew();
                using var app = new App(empty);
                Report("M7 reference", new { openEmptyMs = Math.Round(bare.Elapsed.TotalMilliseconds, 0) });
            }
            finally { Delete(empty); }
        }
        finally { Delete(root); }
    }
    private static void FailedSession()
    {
        using var f = new Fixture();
        var a = f.Asset("velky-a.png", 4000, 4000, Color.Red);
        var b = f.Asset("velky-b.png", 4000, 4000, Color.Blue);
        // Damaged sources and an output folder that cannot be created (a file of the same name stands in its way).
        var inputs = Enumerable.Range(0, 3).Select(i =>
        {
            string path = Path.Combine(f.Root, "in", $"poskozeny{i}.png"); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, [0x89, 0x50, 0x4E, 0x47, 1, 2, 3, 4, 5]); return new ImageBatchInput(path);
        }).Concat(Enumerable.Range(0, 3).Select(i => new ImageBatchInput(f.Image($"ok{i}.png", 1600, 1200, Color.Teal)))).ToImmutableArray();
        string blocked = Path.Combine(f.Root, "blokovano"); File.WriteAllText(blocked, "soubor");
        var baseline = Sample(true);
        var (weak, states, error) = RunFailing(f, [a.Id, b.Id], inputs, Path.Combine(blocked, "out"));
        var atEnd = Sample(true);
        bool aliveAtEnd = weak.Any(w => w.IsAlive);
        // The result is published just before the task unwinds (continuations run asynchronously): retention for a few
        // milliseconds after the result is not a leak; release is awaited for at most 5 s.
        var wait = Stopwatch.StartNew();
        while (weak.Any(w => w.IsAlive) && wait.ElapsedMilliseconds < 5000) { Thread.Sleep(20); Sample(true); }
        long releasedAfterMs = aliveAtEnd ? wait.ElapsedMilliseconds : 0;
        var after = Sample(true);
        bool released = weak.All(w => !w.IsAlive);
        Report("M8 failed session", new { baseline, states, error, atEnd, aliveAtEnd, releasedAfterMs, after, released });
        Check(states.Length == 0 || states.All(s => s != nameof(BatchItemState.Completed)), "a failing item completed");
        Check(released, "snapshot retained after a failed session");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference[] Weak, string[] States, string? Error) RunFailing(Fixture f, Guid[] assets, ImmutableArray<ImageBatchInput> inputs, string output)
    {
        PrismConversionSession session;
        try { session = f.Conversions.StartAsync(new(inputs, f.Settings(ImageFileFormat.Jpeg, output, assets))).GetAwaiter().GetResult(); }
        catch (Exception error) when (error is InvalidOperationException or IOException or ArgumentException) { return ([], [], "start: " + error.GetType().Name + ": " + error.Message); }
        var weak = session.Request.Settings.Pipeline!.Assets.Values.Select(x => new WeakReference(x)).ToArray();
        var result = session.Completion.WaitAsync(TimeSpan.FromMinutes(5)).GetAwaiter().GetResult();
        return (weak, result.Items.Select(i => i.State.ToString()).ToArray(), result.Items.Select(i => i.Error?.Message).FirstOrDefault(m => m is not null));
    }

    private static void PreviewWithBatch()
    {
        string root = Root("concurrent");
        try
        {
            Files(root, 12, 3000, 2000);
            using var f = new Fixture();
            var a = f.Asset("velky-a.png", 4000, 4000, Color.Red);
            var inputs = Enumerable.Range(0, 40).Select(i => new ImageBatchInput(f.Image($"b{i}.png", 3000, 2000, Color.SteelBlue))).ToImmutableArray();
            using var app = new App(root);
            app.View.Import([new ImageBatchInput(Path.Combine(root, "img"))]);
            ImageWorkspaceTests.Pump(() => !app.View.Importing, 120);
            var list = Find<ListView>(app.View, "Images");
            var quality = Find<TrackBar>(app.View, "Quality");
            Find<ComboBox>(app.View, "PreviewMode").SelectedIndex = (int)CompareMode.Result; Application.DoEvents();
            List<double> Steps(int count, Func<bool>? stop = null)
            {
                var times = new List<double>();
                for (int step = 1; step <= count && (stop is null || !stop()); step++)
                {
                    list.SelectedIndices.Clear(); list.SelectedIndices.Add(step % 12); list.Items[step % 12].Focused = true;
                    quality.Value = 50 + step % 40;
                    var watch = Stopwatch.StartNew();
                    Responsive(() => app.View.PreviewImage is not null && !app.View.ResultPending && app.View.ResultPreview is not null);
                    times.Add(watch.Elapsed.TotalMilliseconds);
                }
                return times;
            }
            var alone = Steps(12);
            var snapshot = BatchWithPreviews(f, inputs, a.Id, alone, Steps);
            // The batch runs on a batch service of its own (not the workspace's): nothing of the workspace can hold it. The
            // result is published just before the task unwinds, so release is awaited (at most 5 s, as in M8).
            var wait = Stopwatch.StartNew();
            while (snapshot.Any(w => w.IsAlive) && wait.ElapsedMilliseconds < 5000) { Thread.Sleep(20); Sample(true); }
            long releasedAfterMs = wait.ElapsedMilliseconds;
            var after = Sample(true);
            // What stays is the workspace with its previews (the list and the shown images), not the snapshot of the batch.
            Report("M9 after", new { after, snapshotReleased = snapshot.All(w => !w.IsAlive), releasedAfterMs });
            Check(snapshot.All(w => !w.IsAlive), "snapshot of the programmatic batch retained");
        }
        finally { Delete(root); }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] BatchWithPreviews(Fixture f, ImmutableArray<ImageBatchInput> inputs, Guid asset, List<double> alone, Func<int, Func<bool>?, List<double>> steps)
    {
        var session = f.Conversions.StartAsync(new(inputs, f.Settings(ImageFileFormat.Jpeg, Path.Combine(f.Root, "out"), asset))).GetAwaiter().GetResult();
        var snapshot = session.Request.Settings.Pipeline!.Assets.Values.Select(x => new WeakReference(x)).ToArray();
        using var peak = new Peak();
        var watch = Stopwatch.StartNew();
        var during = steps(30, () => session.Completion.IsCompleted);
        double worst = Responsive(() => session.Completion.IsCompleted, 600);
        var result = session.Completion.GetAwaiter().GetResult();
        Check(result.Items.All(i => i.State == BatchItemState.Completed), "batch");
        Report("M9 preview with batch", new { batch = "40 × 3000×2000 PNG → JPEG + 16 Mpx overlay", previewMsMedianAlone = Median(alone), previewMsMaxAlone = Math.Round(alone.Max(), 0),
            previewsDuringBatch = during.Count, previewMsMedianDuring = Median(during), previewMsMaxDuring = Math.Round(during.Max(), 0),
            batchSeconds = Math.Round(watch.Elapsed.TotalSeconds, 1), worstUiPauseWaitingMs = worst,
            peakPrivateMiB = Math.Round(peak.Private / 1048576.0, 1), peakManagedMiB = Math.Round(peak.Managed / 1048576.0, 1) });
        return snapshot;
    }

    private static double Median(List<double> values) => values.Count == 0 ? 0 : Math.Round(values.Order().ElementAt(values.Count / 2), 0);

}
