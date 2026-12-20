using System.Diagnostics;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Mastermind;
using RadimHub.Shell;
using SkiaSharp;

internal static class MastermindDiagramQualify
{
    [DllImport("user32.dll")]
    private static extern bool PrintWindow(nint hwnd, nint hdc, uint flags);

    private static void Check(bool condition, string message = "Assertion failed")
    {
        if (!condition) throw new InvalidOperationException("MM-DS-06: " + message);
    }

    private static void Capture(Form form, string path)
    {
        form.Refresh();
        Application.DoEvents();
        using var bmp = new Bitmap(form.ClientSize.Width, form.ClientSize.Height);
        using (var g = Graphics.FromImage(bmp))
        {
            nint dc = g.GetHdc();
            try { Check(PrintWindow(form.Handle, dc, 3), "PrintWindow failed for " + path); }
            finally { g.ReleaseHdc(dc); }
        }
        bmp.Save(path, ImageFormat.Png);
    }

    private static Map BuildDemoMap(Structure layout, bool mixed = false)
    {
        var map = Map.New();
        map = map.Change([map.RootId], n => n with
        {
            Text = layout switch
            {
                Structure.Timeline => "Plán vydání 2026",
                Structure.Ishikawa => "Pomalé načítání sestavy",
                Structure.Radial => "Strategie produktu",
                _ when mixed => "Smíšená mapa projektu",
                _ => "Hlavní téma"
            }
        });

        string[] branchNames = layout switch
        {
            Structure.Timeline => ["Q1 Příprava", "Q2 Vývoj jádra", "Q3 Kvalifikace", "Q4 Vydání"],
            Structure.Ishikawa => ["Lidé a tým", "Procesy", "Technologie", "Prostředí"],
            Structure.Radial => ["Vývoj", "Kvalita", "Dokumentace", "Podpora", "Uživatelé"],
            _ => ["Architektura", "Rozhraní", "Kvalifikace", "Nasazení"]
        };

        var rootKids = new List<Guid>();
        var firstBranchSubs = new List<Guid>();
        foreach (var bName in branchNames)
        {
            map = map.Add(map.RootId, default, out var bId);
            map = map.Change([bId], n => n with { Text = bName });
            rootKids.Add(bId);
            for (int j = 0; j < 2; j++)
            {
                map = map.Add(bId, default, out var sId);
                map = map.Change([sId], n => n with { Text = $"{bName} · úkol {j + 1}" });
                if (rootKids.Count == 1) firstBranchSubs.Add(sId);
                if (j == 0)
                {
                    map = map.Add(sId, default, out var dId);
                    map = map.Change([dId], n => n with { Text = "Detailní krok žluťoučký" });
                }
            }
        }

        map = Geometry.Switch(map, layout);
        if (mixed)
        {
            map = map
                .Change([rootKids[0]], n => n with { BranchLayout = Structure.Organization })
                .Change([rootKids[1]], n => n with { BranchLayout = Structure.Tree });
        }

        // Add Boundary, Summary, Callout and Relation with Czech diacritics
        var callout = new GraphicObject(Guid.NewGuid(), GraphicKind.Callout, [rootKids[^1]]) { Text = "Poznámka k fázi" };
        callout = callout with { Offset = Geometry.DefaultCalloutOffset(map, rootKids[^1], callout) };
        var summaryMembers = layout == Structure.Timeline || layout == Structure.Ishikawa
            ? firstBranchSubs.ToArray()
            : rootKids.Take(2).ToArray();
        map = map with
        {
            Graphics =
            [
                new GraphicObject(Guid.NewGuid(), GraphicKind.Boundary, [rootKids[0], .. firstBranchSubs]) { Text = "Klíčová oblast", Style = new Style { Opacity = 16 } },
                new GraphicObject(Guid.NewGuid(), GraphicKind.Summary, summaryMembers) { Text = "Souhrn fáze" },
                callout
            ]
        };
        map = map.ToggleRelation(rootKids[0], rootKids[^1]);
        map = map with { Relations = [map.Relations[0] with { Label = "Závislost", Stroke = Stroke.Dashed }] };
        map.Validate();
        return map;
    }

    public static void Run(string folder)
    {
        folder = Path.GetFullPath(folder);
        string shots = Path.Combine(folder, "screenshots");
        string exports = Path.Combine(folder, "exports");
        string samples = Path.Combine(folder, "samples");
        Directory.CreateDirectory(shots);
        Directory.CreateDirectory(exports);
        Directory.CreateDirectory(samples);

        // 1. Save sample v4 docs and verify authentic 0.3.0 rejects v4 without touching the file
        var demos = new (string Name, Map Map)[]
        {
            ("Timeline", BuildDemoMap(Structure.Timeline)),
            ("Ishikawa", BuildDemoMap(Structure.Ishikawa)),
            ("Radial", BuildDemoMap(Structure.Radial)),
            ("Mixed", BuildDemoMap(Structure.Mind, mixed: true))
        };

        foreach (var (name, demo) in demos)
        {
            string mmindPath = Path.Combine(samples, name + ".mmind");
            if (File.Exists(mmindPath)) File.Delete(mmindPath);
            MapFile.Write(mmindPath, demo, null);
            var reread = MapFile.Read(mmindPath, out _);
            Check(reread.Version == MapFile.CurrentVersion && reread.Map.Layout == demo.Layout && reread.Map.Graphics.Length == demo.Graphics.Length,
                $"Sample {name} round-trip failed");

            string pngPath = Path.Combine(exports, name + ".png");
            string pdfPath = Path.Combine(exports, name + ".pdf");
            Export.Write(demo, pngPath, pdf: false);
            Export.Write(demo, pdfPath, pdf: true);
            Check(new FileInfo(pngPath).Length > 1000 && new FileInfo(pdfPath).Length > 1000, $"Export failed for {name}");
        }

        VerifyOld030RejectsV4(Path.Combine(samples, "Timeline.mmind"));

        // 2. Live UI verification: screenshots (Light & Dark), keyboard navigation, minimap zoom/pan, small window
        string profileRoot = Path.Combine(folder, "qualify-profile-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(profileRoot);
        try
        {
            using var module = new MastermindModule();
            using var tasks = new TaskService();
            var host = new ModuleHost([module], new HubPaths(profileRoot), tasks);
            using var form = new MainForm(host, tasks, new(Path.Combine(profileRoot, "shell")));
            try
            {
            form.Show();
            form.Size = new Size(1380, 880);
            form.OpenModule("Mastermind");
            Application.DoEvents();
            var ws = (Workspace)module.Screen;

            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var wsType = typeof(Workspace);
            var canvas = (Control)wsType.GetField("canvas", flags)!.GetValue(ws)!;
            var minimap = (MinimapControl)wsType.GetField("minimap", flags)!.GetValue(ws)!;
            var minimapPill = (Control)wsType.GetField("minimapPill", flags)!.GetValue(ws)!;
            var setZoom = wsType.GetMethod("SetZoom", flags)!;
            var view = (Viewport)wsType.GetField("view", flags)!.GetValue(ws)!;
            var selectNodes = wsType.GetMethod("SelectNodes", flags)!;

            foreach (var (name, demo) in demos)
            {
                ws.LoadMap(demo, null, false);
                ws.SetMinimapVisible(true);
                Application.DoEvents();

                // Verify structured keyboard navigation on new structures
                if (demo.Layout is Structure.Timeline or Structure.Ishikawa or Structure.Radial)
                {
                    var rootNode = demo.Nodes.Single(n => n.Id == demo.RootId);
                    int enterDx = demo.Layout == Structure.Ishikawa ? -1 : 1;
                    Check(ws.TryNavigateStructured(rootNode, enterDx, 0, out var firstKid)
                        && demo.Nodes.Single(n => n.Id == firstKid).ParentId == demo.RootId,
                        $"Keyboard navigation from root failed in {name}");
                    var firstNode = demo.Nodes.Single(n => n.Id == firstKid);
                    int sibDx = demo.Layout == Structure.Timeline ? 1 : demo.Layout == Structure.Ishikawa ? -1 : 0;
                    int sibDy = demo.Layout == Structure.Radial ? 1 : 0;
                    Check(ws.TryNavigateStructured(firstNode, sibDx, sibDy, out var secondKid)
                        && secondKid != firstKid,
                        $"Keyboard sibling navigation failed in {name}");
                }

                // Light theme capture
                form.SetTheme(HubTheme.Light);
                Application.DoEvents();
                Capture(form, Path.Combine(shots, $"{name.ToLowerInvariant()}-light.png"));

                // Dark theme capture
                form.SetTheme(HubTheme.Dark);
                Application.DoEvents();
                Capture(form, Path.Combine(shots, $"{name.ToLowerInvariant()}-dark.png"));
            }

            // Minimap zoom & pan capture (on Radial)
            ws.LoadMap(demos[2].Map, null, false);
            form.SetTheme(HubTheme.Dark);
            Application.DoEvents();
            setZoom.Invoke(ws, [1.5f]);
            view.Pan(-160f, -90f);
            ws.UpdateMinimap();
            canvas.Refresh();
            Application.DoEvents();
            Check(minimap.Visible, "Minimap should be visible on full-size window");
            var originBeforeClick = view.Origin;
            ws.CenterOnWorldPoint(new SKPoint(250, 180));
            Check(view.Origin != originBeforeClick, "Minimap CenterOnWorldPoint did not move viewport");
            Capture(form, Path.Combine(shots, "minimap-zoomed.png"));

            // Focus mode hides minimap
            ws.ToggleFocusMode();
            Application.DoEvents();
            Check(!minimap.Visible && !minimapPill.Visible, "Minimap must be hidden in focus mode");
            ws.ToggleFocusMode();
            Application.DoEvents();

            // Small window: minimap collapses to pill, 7-structure gallery fits
            ws.LoadMap(demos[3].Map, null, false);
            selectNodes.Invoke(ws, [Array.Empty<Guid>()]); // show canvas context with 7-structure gallery
            form.SetTheme(HubTheme.Light);
            form.Size = new Size(784, 540);
            Application.DoEvents();
            Check(!minimap.Visible && minimapPill.Visible, $"Minimap should collapse to pill on small window (canvas={canvas.ClientSize}, mini={minimap.Visible}, pill={minimapPill.Visible})");
            Capture(form, Path.Combine(shots, "small-window.png"));

            // 3. 200-node performance benchmarks for EVERY structure (5 warmup + 20 measured runs)
            form.Size = new Size(1400, 880);
            ws.SetMinimapVisible(true);
            Application.DoEvents();

            Console.WriteLine();
            Console.WriteLine("=== MM-DS-06 PERFORMANCE (200 nodes, 5 warmup + 20 measured, Release) ===");
            var base200 = MastermindTests.Sample(200);
            var benchCases = new List<(string Label, Map Map)>();
            foreach (var st in StructureRules.All)
                benchCases.Add((st.ToString(), Geometry.Switch(base200, st)));
            var rk = base200.Nodes.Where(n => n.ParentId == base200.RootId).OrderBy(n => n.Order).ToArray();
            var mixed200 = Geometry.Switch(base200, Structure.Mind)
                .Change([rk[0].Id], n => n with { BranchLayout = Structure.Organization })
                .Change([rk[1].Id], n => n with { BranchLayout = Structure.Tree });
            benchCases.Add(("Mixed(Mind+Org+Tree)", mixed200));

            (double Median, double Max) Bench(Action act)
            {
                for (int i = 0; i < 5; i++) act();
                var runs = new double[20];
                for (int i = 0; i < runs.Length; i++)
                {
                    var sw = Stopwatch.StartNew();
                    act();
                    sw.Stop();
                    runs[i] = sw.Elapsed.TotalMilliseconds;
                }
                Array.Sort(runs);
                return (runs[runs.Length / 2], runs[^1]);
            }

            foreach (var (label, m200) in benchCases)
            {
                var lay = Bench(() => _ = new Geometry(m200));
                ws.LoadMap(m200, null, false);
                Application.DoEvents();
                int step = 0;
                var panRedraw = Bench(() =>
                {
                    view.Pan((step++ % 2 == 0) ? 12f : -12f, 0f);
                    canvas.Refresh();
                });
                var miniRedraw = Bench(() =>
                {
                    ws.UpdateMinimap();
                    minimap.Refresh();
                });
                Console.WriteLine($"  {label,-22} | Layout: med={lay.Median,6:F2} ms max={lay.Max,6:F2} ms | Pan+Draw: med={panRedraw.Median,6:F2} ms max={panRedraw.Max,6:F2} ms | Minimap: med={miniRedraw.Median,5:F2} ms max={miniRedraw.Max,5:F2} ms");
            }

            }
            finally
            {
                if (!form.IsDisposed) { form.Close(); Application.DoEvents(); }
            }
        }
        finally
        {
            try { if (Directory.Exists(profileRoot)) Directory.Delete(profileRoot, true); } catch { }
        }
    }

    private static void VerifyOld030RejectsV4(string v4File)
    {
        // Locate authentic production 0.3.0 RadimHub.Mastermind.dll in artifacts/current
        string? oldDll = null;
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            string candidate = Path.Combine(dir.FullName, "artifacts", "current", "RadimHub.Mastermind.dll");
            if (File.Exists(candidate)) { oldDll = candidate; break; }
            dir = dir.Parent;
        }
        if (oldDll == null)
        {
            Console.WriteLine("WARN: artifacts/current/RadimHub.Mastermind.dll not found for 0.3.0 rejection check.");
            return;
        }

        var beforeHash = SHA256.HashData(File.ReadAllBytes(v4File));
        var alc = new AssemblyLoadContext("OldMastermind030", isCollectible: true);
        try
        {
            var oldAsm = alc.LoadFromAssemblyPath(oldDll);
            var version = oldAsm.GetName().Version;
            Console.WriteLine($"Loaded authentic old editor assembly: {oldDll} (v{version})");
            var mapFileType = oldAsm.GetType("RadimHub.Mastermind.MapFile")
                ?? throw new InvalidOperationException("MapFile type not found in 0.3.0 assembly");
            var readMethod = mapFileType.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Single(m => m.Name == "Read" && m.GetParameters().Length == 3);
            bool rejected = false;
            string rejectedMessage = "";
            try
            {
                object?[] args = [v4File, null, false];
                readMethod.Invoke(null, args);
            }
            catch (TargetInvocationException tie) when (tie.InnerException is InvalidDataException or System.Text.Json.JsonException)
            {
                rejected = true;
                rejectedMessage = $"{tie.InnerException.GetType().Name}: {tie.InnerException.Message}";
            }
            Check(rejected, "Authentic 0.3.0 editor MUST reject version 4 .mmind file!");
            var afterHash = SHA256.HashData(File.ReadAllBytes(v4File));
            Check(beforeHash.SequenceEqual(afterHash), "0.3.0 rejection modified original v4 file!");
            Console.WriteLine($"PASS: Authentic 0.3.0 cleanly rejected v4 file without modifying original: '{rejectedMessage}'");
        }
        finally
        {
            alc.Unload();
        }
    }
}
