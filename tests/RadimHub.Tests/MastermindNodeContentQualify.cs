using System.Diagnostics;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Text;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Mastermind;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Shell;
using SkiaSharp;

internal static class MastermindNodeContentQualify
{
    [DllImport("user32.dll")]
    private static extern bool PrintWindow(nint hwnd, nint hdc, uint flags);

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("MM-NC-06: " + message);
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

    internal static Map BuildDemoMap()
    {
        var map = Map.New();
        var sheet1Id = map.SheetId;

        byte[] txtBytes = Encoding.UTF8.GetBytes("Specifikace etapy Mastermind 0.5.0 – žluťoučký kůň úpěl ďábelské ódy.\n");
        byte[] pdfBytes = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF\n");
        byte[] binBytes = new byte[1024 * 1024];
        new Random(20261219).NextBytes(binBytes);

        var richNote = new RichNote([
            new NoteParagraph([
                new NoteRun("Hlavní cíl: ", Bold: true),
                new NoteRun("přehledný obsah uzlů ", Italic: true),
                new NoteRun("bez ztráty jednoduchosti.", Underline: true)
            ], Bullet: false),
            new NoteParagraph([new NoteRun("Podtitulek, štítky, stav a průběh 0–100 %")], Bullet: true),
            new NoteParagraph([new NoteRun("Vlastní pole, interní odkazy a přenosné přílohy")], Bullet: true)
        ]);

        map = map.Change([map.RootId], n => n with
        {
            Text = "Projekt RadimNexus 0.5",
            Subtitle = "Obsah uzlů a vizuální režimy",
            Status = "Probíhá",
            Progress = 75,
            Tags = [new("Mastermind", 0x2563eb), new("0.5.0", 0x06796f), new("Kvalifikace", 0x8841aa), new("Čeština", 0xd97706)],
            Fields =
            [
                new("Vlastník", CustomFieldType.Text, "Radim"),
                new("Rozpočet", CustomFieldType.Number, "15000.5"),
                new("Termín", CustomFieldType.Date, "2026-12-19"),
                new("Schváleno", CustomFieldType.Boolean, "true")
            ],
            Note = richNote.ToPlainText(),
            RichNote = richNote,
            Attachments =
            [
                AttachmentRules.FromBytes("specifikace.txt", txtBytes),
                AttachmentRules.FromBytes("navrh.pdf", pdfBytes),
                AttachmentRules.FromBytes("priloha-1mib.bin", binBytes)
            ]
        });

        string[] branches = ["Datový model v5", "Formátované poznámky", "Interní odkazy", "Přenosné přílohy", "Režimy zobrazení"];
        var branchIds = new List<Guid>();
        for (int i = 0; i < branches.Length; i++)
        {
            map = map.Add(map.RootId, default, out var bid);
            branchIds.Add(bid);
            map = map.Change([bid], n => n with
            {
                Text = branches[i],
                Subtitle = $"Blok MM-NC-0{i + 1}",
                Status = i < 4 ? "Hotovo" : "Probíhá",
                Progress = i == 0 ? 0 : i < 4 ? 100 : 85,
                Tags = [new($"Blok {i + 1}", i % 2 == 0 ? 0x385ac9 : 0x06796f), new("v5", null)],
                Fields =
                [
                    new("Kód", CustomFieldType.Text, $"MM-NC-0{i + 1}"),
                    new("Hotovo", CustomFieldType.Boolean, i < 4 ? "true" : "false"),
                    new("Datum", CustomFieldType.Date, "2026-12-19")
                ]
            });
            for (int j = 0; j < 2; j++)
            {
                map = map.Add(bid, default, out var cid);
                map = map.Change([cid], n => n with
                {
                    Text = $"{branches[i]} · krok {j + 1}",
                    Subtitle = j == 0 ? "Implementace" : "Ověření žluťoučký",
                    Progress = j == 0 ? 100 : 50
                });
            }
        }

        // Second sheet + cross-sheet internal link
        map = map.AddSheet("Architektura");
        var sheet2Id = map.SheetId;
        map = map.Add(map.RootId, default, out var archNodeId);
        map = map.Change([archNodeId], n => n with { Text = "Bezpečnostní kontrakty", Subtitle = "SHA-256 & izolace" });
        map = map.OpenSheet(sheet1Id);
        map = map.Change([branchIds[2]], n => n with
        {
            InternalLink = new InternalLink(InternalLinkKind.Node, TargetSheetId: sheet2Id, TargetNodeId: archNodeId, Label: "Architektura · Bezpečnostní kontrakty")
        });

        map = MapTheme.Blue.Apply(map);
        map.Validate();
        return map;
    }

    private static Map Build200NodeRichMap(ViewMode mode)
    {
        var map = Map.New() with { ViewMode = mode };
        map = map.Change([map.RootId], n => n with { Text = "Výkonnostní mapa 200 uzlů", Subtitle = "Benchmark MM-NC-06", Status = "Probíhá", Progress = 50 });
        int created = 1;
        for (int b = 0; b < 10 && created < 200; b++)
        {
            map = map.Add(map.RootId, default, out var bid);
            created++;
            map = map.Change([bid], n => n with
            {
                Text = $"Oblast {b + 1}",
                Subtitle = "Podtitulek větve",
                Status = b % 2 == 0 ? "Probíhá" : "Hotovo",
                Progress = (b * 10) % 101,
                Tags = [new("Priorita", 0x2563eb), new($"Skupina {b + 1}", 0x06796f)]
            });
            for (int c = 0; c < 19 && created < 200; c++)
            {
                map = map.Add(bid, default, out var cid);
                created++;
                bool rich = c % 4 == 0;
                map = map.Change([cid], n => n with
                {
                    Text = $"Téma {b + 1}.{c + 1} žluťoučký",
                    Subtitle = rich ? "Krátký podtitulek" : "",
                    Status = rich ? "Probíhá" : "",
                    Progress = rich ? (c * 5) % 101 : null,
                    Tags = rich ? [new("Štítek", 0x8841aa)] : [],
                    Fields = rich ? [new("Kód", CustomFieldType.Text, $"ID-{b}-{c}"), new("Hodnota", CustomFieldType.Number, "42.5")] : []
                });
            }
        }
        return map;
    }

    private static (double MedianMs, double MaxMs) Measure(Action action, int warmup = 3, int runs = 10)
    {
        for (int i = 0; i < warmup; i++) action();
        var times = new double[runs];
        var sw = new Stopwatch();
        for (int i = 0; i < runs; i++)
        {
            sw.Restart();
            action();
            sw.Stop();
            times[i] = sw.Elapsed.TotalMilliseconds;
        }
        Array.Sort(times);
        double median = runs % 2 == 1 ? times[runs / 2] : (times[runs / 2 - 1] + times[runs / 2]) / 2.0;
        return (median, times[^1]);
    }

    private static (double LayoutMed, double LayoutMax, double DrawMed, double DrawMax) Measure040Baseline200()
    {
        string? dir = AppContext.BaseDirectory;
        string? baselineDll = null;
        for (int i = 0; i < 8 && dir != null; i++)
        {
            string candidate = Path.Combine(dir, "artifacts", "mm-nc", "baseline-0.4.0", "RadimHub.Mastermind.dll");
            if (File.Exists(candidate)) { baselineDll = candidate; break; }
            dir = Directory.GetParent(dir)?.FullName;
        }
        Check(baselineDll != null, "Baseline 0.4.0 DLL not found for performance comparison");

        var alc = new BaselinePerfLoadContext(Path.GetDirectoryName(baselineDll!)!);
        try
        {
            var asm = alc.LoadFromAssemblyPath(baselineDll!);
            var mapType = asm.GetType("RadimHub.Mastermind.Map", true)!;
            var geomType = asm.GetType("RadimHub.Mastermind.Geometry", true)!;
            var rendererType = asm.GetType("RadimHub.Mastermind.Renderer", true)!;
            var posType = asm.GetType("RadimHub.Mastermind.Position", true)!;

            // Build 200-node map in 0.4.0
            object map = mapType.GetMethod("New", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null)!;
            var rootId = (Guid)mapType.GetProperty("RootId")!.GetValue(map)!;
            var addMethod = mapType.GetMethod("Add", BindingFlags.Public | BindingFlags.Instance)!;
            object defaultPos = Activator.CreateInstance(posType, [0f, 0f])!;

            int created = 1;
            for (int b = 0; b < 10 && created < 200; b++)
            {
                object?[] argsB = [rootId, defaultPos, Guid.Empty];
                map = addMethod.Invoke(map, argsB)!;
                var bid = (Guid)argsB[2]!;
                created++;
                for (int c = 0; c < 19 && created < 200; c++)
                {
                    object?[] argsC = [bid, defaultPos, Guid.Empty];
                    map = addMethod.Invoke(map, argsC)!;
                    created++;
                }
            }

            var geomCtor = geomType.GetConstructor([mapType, typeof(bool)])!;
            object? lastGeom = null;
            var (lMed, lMax) = Measure(() => { lastGeom = geomCtor.Invoke([map, false]); });

            var drawMethod = rendererType.GetMethod("Draw", BindingFlags.Public | BindingFlags.Static)!;
            using var surface = SKSurface.Create(new SKImageInfo(1600, 1000));
            var emptySel = new HashSet<Guid>();
            float panX = 0f;
            var (dMed, dMax) = Measure(() =>
            {
                panX += 15f;
                surface.Canvas.Save();
                surface.Canvas.Translate(panX, 20f);
                drawMethod.Invoke(null, [surface.Canvas, map, lastGeom, emptySel, 1.0f, null]);
                surface.Canvas.Restore();
            });
            return (lMed, lMax, dMed, dMax);
        }
        finally
        {
            alc.Unload();
        }
    }

    private sealed class BaselinePerfLoadContext(string folder) : AssemblyLoadContext(isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName assemblyName)
        {
            // Share SkiaSharp from default context so SKCanvas type identity matches
            if (assemblyName.Name == "SkiaSharp") return null;
            string path = Path.Combine(folder, assemblyName.Name + ".dll");
            return File.Exists(path) ? LoadFromAssemblyPath(path) : null;
        }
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

        // 1. Sample v5 demo map + PNG/PDF exports in all 3 view modes
        var demo = BuildDemoMap();
        string samplePath = Path.Combine(samples, "NodeContent-Demo.mmind");
        if (File.Exists(samplePath)) File.Delete(samplePath);
        MapFile.Write(samplePath, demo, null);
        Check(new FileInfo(samplePath).Length < 10_000_000, "Demo .mmind exceeds 10 MB");
        var reread = MapFile.Read(samplePath, out _);
        Check(reread.Version == 5 && reread.Map.Nodes.Length == demo.Nodes.Length, "Demo round-trip mismatch");

        foreach (var mode in new[] { ViewMode.Compact, ViewMode.Standard, ViewMode.Expanded })
        {
            var m = demo with { ViewMode = mode };
            string png = Path.Combine(exports, $"NodeContent-{mode}.png");
            string pdf = Path.Combine(exports, $"NodeContent-{mode}.pdf");
            Export.Write(m, png, pdf: false);
            Export.Write(m, pdf, pdf: true);
            Check(new FileInfo(png).Length > 1000 && new FileInfo(pdf).Length > 1000, $"Export failed for {mode}");
        }

        // 2. Performance benchmark: 200 nodes (3 warmup + 10 runs) 0.4.0 vs 0.5.0
        var b040 = Measure040Baseline200();

        (double LayoutMed, double LayoutMax, double DrawMed, double DrawMax) Measure050(ViewMode mode)
        {
            var m200 = Build200NodeRichMap(mode);
            Geometry? scene = null;
            var (lMed, lMax) = Measure(() => { scene = new Geometry(m200); });
            using var surface = SKSurface.Create(new SKImageInfo(1600, 1000));
            var emptySel = new HashSet<Guid>();
            float panX = 0f;
            var (dMed, dMax) = Measure(() =>
            {
                panX += 15f;
                surface.Canvas.Save();
                surface.Canvas.Translate(panX, 20f);
                Renderer.Draw(surface.Canvas, m200, scene!, emptySel, 1.0f);
                surface.Canvas.Restore();
            });
            return (lMed, lMax, dMed, dMax);
        }

        var b050Std = Measure050(ViewMode.Standard);
        var b050Exp = Measure050(ViewMode.Expanded);

        string perfReport =
            $"200-node Performance (3 warmup + 10 runs):\n" +
            $"  0.4.0 baseline       : layout median={b040.LayoutMed:F2} ms (max={b040.LayoutMax:F2} ms) | pan+draw median={b040.DrawMed:F2} ms (max={b040.DrawMax:F2} ms)\n" +
            $"  0.5.0 rich Standard  : layout median={b050Std.LayoutMed:F2} ms (max={b050Std.LayoutMax:F2} ms) | pan+draw median={b050Std.DrawMed:F2} ms (max={b050Std.DrawMax:F2} ms)\n" +
            $"  0.5.0 rich Expanded  : layout median={b050Exp.LayoutMed:F2} ms (max={b050Exp.LayoutMax:F2} ms) | pan+draw median={b050Exp.DrawMed:F2} ms (max={b050Exp.DrawMax:F2} ms)\n";
        Console.WriteLine(perfReport);
        File.WriteAllText(Path.Combine(folder, "perf.txt"), perfReport);

        Check(b050Std.LayoutMed <= 200.0 && b050Std.DrawMed <= 33.0,
            $"0.5.0 Standard perf target missed: layout={b050Std.LayoutMed:F2}ms, draw={b050Std.DrawMed:F2}ms");

        // 3. Live UI screenshots in isolated profile (Light/Dark, Compact/Standard/Expanded, small window)
        string profileRoot = Path.Combine(folder, "qualify-profile-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(profileRoot);
        try
        {
            var paths = new HubPaths(profileRoot);
            string rozFile = Path.Combine(paths.ModuleDirectory("Rozcestnik"), "links.json");
            var composition = ShellComposition.Start(paths, rozFile);
            using var form = composition.CreateShell(new RozcestnikModule(composition.Lifecycle.EnterWriter, rozFile));
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(-32000, -32000);
            form.Size = new Size(1440, 900);
            form.Show();
            Application.DoEvents();
            form.OpenModule(MastermindModule.Id);
            Application.DoEvents();

            Workspace? FindWorkspace(Control root)
            {
                if (root is Workspace w) return w;
                foreach (Control c in root.Controls)
                    if (FindWorkspace(c) is { } found) return found;
                return null;
            }
            var ws = FindWorkspace(form) ?? throw new InvalidOperationException("Mastermind Workspace not found in Shell");

            form.SetTheme(HubTheme.Light);
            ws.LoadMap(demo with { ViewMode = ViewMode.Standard }, null, false);
            Application.DoEvents();
            Capture(form, Path.Combine(shots, "light-standard.png"));

            ws.SetViewMode(ViewMode.Compact);
            Application.DoEvents();
            Capture(form, Path.Combine(shots, "light-compact.png"));

            ws.SetViewMode(ViewMode.Expanded);
            form.SetTheme(HubTheme.Dark);
            Application.DoEvents();
            Capture(form, Path.Combine(shots, "dark-expanded.png"));

            form.SetTheme(HubTheme.Light);
            ws.SetViewMode(ViewMode.Standard);
            form.Size = new Size(960, 680);
            Application.DoEvents();
            Capture(form, Path.Combine(shots, "small-window.png"));

            form.Close();
            composition.Tasks.Dispose();
        }
        finally
        {
            if (Directory.Exists(profileRoot)) Directory.Delete(profileRoot, true);
        }

        Console.WriteLine("PASS: MM-NC-06 qualification, 200-node perf benchmark, demo sample, exports and screenshots");
    }
}
