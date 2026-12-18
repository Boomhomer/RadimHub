using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.ImageProcessing;
using RadimHub.Modules.ImageConverter;

#pragma warning disable CS0436
internal static class PrismPcBench
{
    private sealed class BenchTasks : ITaskService
    {
        public IReadOnlyList<WorkInfo> Snapshot => [];
        public Guid Start(string moduleId, string name, Func<CancellationToken, IProgress<double>, Task> operation)
        {
            var id = Guid.NewGuid();
            _ = Task.Run(() => operation(CancellationToken.None, new Progress<double>()));
            return id;
        }
        public bool Cancel(Guid id) => false;
    }

    private sealed record OpenMetrics(double InitMs, double PaintMs, double TotalMs, double AdvancedOpenMs, double StepTabMs, int Controls, int Handles);

    internal static void Run()
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        ApplicationConfiguration.Initialize();

        string root = Path.Combine(Path.GetTempPath(), "RadimHub-prism-pc-bench-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            Console.WriteLine("=== PRISM-PC BENCHMARK (Release) ===");
            // 1. Warmup JIT minimally with a tiny empty form so WinForms base JIT does not skew run 1 artificially,
            //    while still measuring genuine cold-ish module open.
            using (var warm = new Form { Size = new(1200, 800), StartPosition = FormStartPosition.Manual, Location = new(-2000, -2000) })
            {
                warm.Show();
                warm.Refresh();
                Application.DoEvents();
            }

            // 2. Component breakdown: ConverterSettingsPanel alone vs data load alone (5 runs)
            var settingsTimes = new List<double>();
            int settingsControls = 0, settingsHandles = 0;
            for (int i = 0; i < 5; i++)
            {
                var sw = Stopwatch.StartNew();
                using var panel = new ConverterSettingsPanel();
                sw.Stop();
                settingsTimes.Add(sw.Elapsed.TotalMilliseconds);
                settingsControls = CountControls(panel) + CountControls(panel.Basic);
                settingsHandles = CountHandles(panel) + CountHandles(panel.Basic);
            }
            PrintStats("Component: new ConverterSettingsPanel()", settingsTimes, $"controls={settingsControls}, handles={settingsHandles}");

            // Seed 200-item worklist directory once
            string seed200Data = Path.Combine(root, "data-200-template");
            string seed200Images = Path.Combine(root, "images-200");
            SeedWorklist200(seed200Data, seed200Images);

            // Data load timing (0 items vs 200 items, 5 runs)
            var data0Times = new List<double>();
            var data200Times = new List<double>();
            for (int i = 0; i < 5; i++)
            {
                string d0 = Path.Combine(root, $"data0-load-{i}");
                Directory.CreateDirectory(d0);
                var sw0 = Stopwatch.StartNew();
                var svc0 = new ImageConverterServices(d0);
                _ = new ConverterSettingsStore(svc0).Load();
                _ = new PrismWorklistStore(svc0).Load();
                sw0.Stop();
                data0Times.Add(sw0.Elapsed.TotalMilliseconds);

                var sw200 = Stopwatch.StartNew();
                var svc200 = new ImageConverterServices(seed200Data);
                _ = new ConverterSettingsStore(svc200).Load();
                _ = new PrismWorklistStore(svc200).Load();
                sw200.Stop();
                data200Times.Add(sw200.Elapsed.TotalMilliseconds);
            }
            PrintStats("Component: data load (0 items)", data0Times);
            PrintStats("Component: data load (200 items)", data200Times);

            // 3. First open & repeated open (0 items, 5 runs)
            var first0 = new List<OpenMetrics>();
            var repeat0 = new List<OpenMetrics>();
            for (int i = 0; i < 5; i++)
            {
                string d = Path.Combine(root, $"run0-{i}");
                Directory.CreateDirectory(d);
                var (m1, m2) = MeasureOpenPair(d);
                first0.Add(m1);
                repeat0.Add(m2);
            }
            PrintOpenMetrics("First open (0 items)", first0);
            PrintOpenMetrics("Repeated open (0 items)", repeat0);

            // 4. First open & repeated open (200 items, 5 runs)
            var first200 = new List<OpenMetrics>();
            var repeat200 = new List<OpenMetrics>();
            for (int i = 0; i < 5; i++)
            {
                string d = Path.Combine(root, $"run200-{i}");
                CopyDirectory(seed200Data, d);
                var (m1, m2) = MeasureOpenPair(d);
                first200.Add(m1);
                repeat200.Add(m2);
            }
            PrintOpenMetrics("First open (200 items)", first200);
            PrintOpenMetrics("Repeated open (200 items)", repeat200);

            // 5. Capacity reproduction (PC-00): ~15 MB PNG, 45.4 Mpx (8256x5504) PNG, 17000x1000 PNG
            Console.WriteLine();
            Console.WriteLine("=== CAPACITY REPRODUCTION ===");
            string capDir = Path.Combine(root, "capacity");
            Directory.CreateDirectory(capDir);

            string png15 = Path.Combine(capDir, "synthetic-15mb.png");
            CreateNoisyPng(png15, 2500, 2100); // ~15.7 MB compressed RGB PNG (5.25 Mpx)
            TestCapacitySample("~15 MB PNG (2500x2100, 5.25 Mpx)", png15, capDir);

            string png45 = Path.Combine(capDir, "synthetic-45mpx-8256x5504.png");
            CreateGradientBandPng(png45, 8256, 5504); // 45.44 Mpx (8256 x 5504)
            TestCapacitySample("45.4 Mpx PNG (8256x5504)", png45, capDir);

            string pngWide = Path.Combine(capDir, "synthetic-17000x1000.png");
            CreateGradientBandPng(pngWide, 17000, 1000); // 17 Mpx, width > 16384
            TestCapacitySample("Wide PNG (17000x1000, width > 16384)", pngWide, capDir);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    private static (OpenMetrics First, OpenMetrics Repeat) MeasureOpenPair(string dataDir)
    {
        var tasks = new BenchTasks();
        var ctx = new ModuleContext(dataDir, tasks, CancellationToken.None);
        using var module = new ImageConverterModule();
        using var form = new Form { ClientSize = new(1360, 860), StartPosition = FormStartPosition.Manual, Location = new(20, 20) };
        form.Show();
        Application.DoEvents();

        OpenMetrics MeasureOne(bool measureAdvanced)
        {
            var swTotal = Stopwatch.StartNew();
            var swInit = Stopwatch.StartNew();
            module.Initialize(ctx);
            module.ApplyTheme(HubTheme.Dark);
            swInit.Stop();

            var swPaint = Stopwatch.StartNew();
            var screen = module.Screen;
            screen.Dock = DockStyle.Fill;
            form.Controls.Add(screen);
            form.PerformLayout();
            screen.Refresh();
            Application.DoEvents();
            swPaint.Stop();
            swTotal.Stop();

            int controls = CountControls(screen);
            int handles = CountHandles(screen);

            double advMs = 0, stepTabMs = 0;
            if (measureAdvanced && screen is ConverterWorkspace ws)
            {
                var swAdv = Stopwatch.StartNew();
                ws.OpenAdvanced();
                form.PerformLayout();
                screen.Refresh();
                Application.DoEvents();
                swAdv.Stop();
                advMs = swAdv.Elapsed.TotalMilliseconds;

                // Switch to "Úpravy obrazu" tab (index 1)
                var tabs = FindAll<TabControl>(screen).FirstOrDefault();
                if (tabs is not null && tabs.TabPages.Count > 1)
                {
                    var swTab = Stopwatch.StartNew();
                    tabs.SelectedIndex = 1;
                    tabs.SelectedTab!.Refresh();
                    Application.DoEvents();
                    swTab.Stop();
                    stepTabMs = swTab.Elapsed.TotalMilliseconds;
                }
                ws.CloseAdvanced(false);
                Application.DoEvents();
            }

            form.Controls.Remove(screen);
            module.CloseAsync().GetAwaiter().GetResult();
            Application.DoEvents();
            return new(swInit.Elapsed.TotalMilliseconds, swPaint.Elapsed.TotalMilliseconds, swTotal.Elapsed.TotalMilliseconds, advMs, stepTabMs, controls, handles);
        }

        OpenMetrics first = MeasureOne(measureAdvanced: true);
        OpenMetrics repeat = MeasureOne(measureAdvanced: false);
        module.ShutdownAsync(CancellationToken.None).GetAwaiter().GetResult();
        return (first, repeat);
    }

    private static void SeedWorklist200(string dataDir, string imgDir)
    {
        Directory.CreateDirectory(dataDir);
        Directory.CreateDirectory(imgDir);
        byte[] tinyPng;
        using (var bmp = new Bitmap(32, 32, PixelFormat.Format24bppRgb))
        using (var ms = new MemoryStream())
        {
            bmp.Save(ms, ImageFormat.Png);
            tinyPng = ms.ToArray();
        }
        var items = new List<WorklistItem>(200);
        var info = new WorklistImage(ImageFileFormat.Png, 32, 32, 8, false, 1, "sRGB", true, 1);
        for (int i = 0; i < 200; i++)
        {
            string p = Path.Combine(imgDir, $"img_{i:D3}.png");
            File.WriteAllBytes(p, tinyPng);
            var fi = new FileInfo(p);
            items.Add(new WorklistItem(p, imgDir, fi.Length) { WriteUtc = fi.LastWriteTimeUtc, Image = info });
        }
        var services = new ImageConverterServices(dataDir);
        var store = new PrismWorklistStore(services);
        _ = store.Load();
        var doc = new WorklistDocument(PrismWorklistStore.FormatName, PrismWorklistStore.FormatVersion, items);
        var saved = store.Save(doc);
        if (!saved.Published) throw new InvalidOperationException("Failed to seed 200-item worklist: " + saved.Error);
    }

    private static void TestCapacitySample(string label, string pngPath, string outDir)
    {
        long bytes = new FileInfo(pngPath).Length;
        Console.WriteLine($"Sample: {label} -> file size = {bytes / (1024.0 * 1024.0):F2} MiB ({bytes:N0} B)");
        var processor = new ImageProcessor();

        var swInsp = Stopwatch.StartNew();
        var insp = processor.InspectFileAsync(pngPath).GetAwaiter().GetResult();
        swInsp.Stop();
        Console.WriteLine($"  Inspect: ok={insp.Succeeded} ({swInsp.ElapsedMilliseconds} ms) " +
            (insp.Succeeded ? $"{insp.Image!.Width}x{insp.Image.Height} {insp.Image.Format}" : $"{insp.Error!.Code}: {insp.Error.Message} {insp.Error.Detail}"));

        string jpgOut = Path.Combine(outDir, Path.GetFileNameWithoutExtension(pngPath) + ".jpg");
        var swJpg = Stopwatch.StartNew();
        var jpg = processor.ConvertFileAsync(pngPath, jpgOut, new ImageConversionOptions { Format = ImageFileFormat.Jpeg, Quality = 88 }).GetAwaiter().GetResult();
        swJpg.Stop();
        Console.WriteLine($"  Convert->JPEG: ok={jpg.Succeeded} ({swJpg.ElapsedMilliseconds} ms) " +
            (jpg.Succeeded ? $"{jpg.Image!.Width}x{jpg.Image.Height}, {jpg.Image.BytesWritten / (1024.0 * 1024.0):F2} MiB" : $"{jpg.Error!.Code}: {jpg.Error.Message} {jpg.Error.Detail}"));

        string pngOut = Path.Combine(outDir, Path.GetFileNameWithoutExtension(pngPath) + "-out.png");
        var swPng = Stopwatch.StartNew();
        var png = processor.ConvertFileAsync(pngPath, pngOut, new ImageConversionOptions { Format = ImageFileFormat.Png, PngCompression = 3 }).GetAwaiter().GetResult();
        swPng.Stop();
        Console.WriteLine($"  Convert->PNG:  ok={png.Succeeded} ({swPng.ElapsedMilliseconds} ms) " +
            (png.Succeeded ? $"{png.Image!.Width}x{png.Image.Height}, {png.Image.BytesWritten / (1024.0 * 1024.0):F2} MiB" : $"{png.Error!.Code}: {png.Error.Message} {png.Error.Detail}"));
    }

    private static void CreateNoisyPng(string path, int width, int height)
    {
        using var bmp = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        var rect = new Rectangle(0, 0, width, height);
        var data = bmp.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
        try
        {
            int stride = data.Stride;
            byte[] row = new byte[stride];
            var rng = new Random(42);
            for (int y = 0; y < height; y++)
            {
                rng.NextBytes(row);
                Marshal.Copy(row, 0, data.Scan0 + (nint)y * stride, stride);
            }
        }
        finally { bmp.UnlockBits(data); }
        bmp.Save(path, ImageFormat.Png);
    }

    private static void CreateGradientBandPng(string path, int width, int height)
    {
        using var bmp = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        var rect = new Rectangle(0, 0, width, height);
        var data = bmp.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
        try
        {
            int stride = data.Stride;
            byte[] row = new byte[stride];
            for (int y = 0; y < height; y++)
            {
                byte gy = (byte)((y * 255) / Math.Max(1, height - 1));
                for (int x = 0; x < width; x++)
                {
                    int o = x * 3;
                    row[o] = (byte)((x * 255) / Math.Max(1, width - 1));
                    row[o + 1] = gy;
                    row[o + 2] = (byte)((x ^ y) & 0xFF);
                }
                Marshal.Copy(row, 0, data.Scan0 + (nint)y * stride, stride);
            }
        }
        finally { bmp.UnlockBits(data); }
        bmp.Save(path, ImageFormat.Png);
    }

    private static void CopyDirectory(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (string f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), overwrite: true);
    }

    private static int CountControls(Control root) => 1 + root.Controls.Cast<Control>().Sum(CountControls);
    private static int CountHandles(Control root) => (root.IsHandleCreated ? 1 : 0) + root.Controls.Cast<Control>().Sum(CountHandles);
    private static IEnumerable<T> FindAll<T>(Control root) where T : Control =>
        (root is T t ? new[] { t } : []).Concat(root.Controls.Cast<Control>().SelectMany(FindAll<T>));

    private static double Median(IEnumerable<double> values)
    {
        double[] sorted = values.Order().ToArray();
        return sorted[sorted.Length / 2];
    }

    private static void PrintStats(string name, List<double> values, string? extra = null)
    {
        Console.WriteLine($"{name}: median={Median(values):F1} ms, max={values.Max():F1} ms (runs: {string.Join(", ", values.Select(v => v.ToString("F1")))})" + (extra is null ? "" : $" [{extra}]"));
    }

    private static void PrintOpenMetrics(string name, List<OpenMetrics> list)
    {
        Console.WriteLine($"{name}:");
        Console.WriteLine($"  Init+Theme:  median={Median(list.Select(x => x.InitMs)):F1} ms, max={list.Max(x => x.InitMs):F1} ms");
        Console.WriteLine($"  FirstPaint:  median={Median(list.Select(x => x.PaintMs)):F1} ms, max={list.Max(x => x.PaintMs):F1} ms");
        Console.WriteLine($"  TotalOpen:   median={Median(list.Select(x => x.TotalMs)):F1} ms, max={list.Max(x => x.TotalMs):F1} ms");
        Console.WriteLine($"  Controls={list[0].Controls}, Handles={list[0].Handles}");
        if (list[0].AdvancedOpenMs > 0)
        {
            Console.WriteLine($"  OpenAdvanced: median={Median(list.Select(x => x.AdvancedOpenMs)):F1} ms, max={list.Max(x => x.AdvancedOpenMs):F1} ms");
            Console.WriteLine($"  StepTabOpen:  median={Median(list.Select(x => x.StepTabMs)):F1} ms, max={list.Max(x => x.StepTabMs):F1} ms");
        }
    }
}
