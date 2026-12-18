using System.Diagnostics;
using System.Drawing.Imaging;
using System.Reflection;
using RadimHub.Core;
using RadimHub.Mastermind;
using RadimHub.Shell;
using SkiaSharp;

internal static partial class MastermindTests
{
    public static void Performance(string folder)
    {
        folder = Path.GetFullPath(folder);
        Directory.CreateDirectory(folder);
        var map = Sample(200);
        var rootKids = map.Nodes.Where(n => n.ParentId == map.RootId).Take(4).ToArray();
        var siblings = map.Nodes.Where(n => n.ParentId == rootKids[0].Id).Take(3).ToArray();
        var otherSiblings = map.Nodes.Where(n => n.ParentId == rootKids[1].Id).Take(2).ToArray();
        map = map with { Graphics = [
            new(Guid.NewGuid(), GraphicKind.Boundary, rootKids.Take(2).Select(n => n.Id).ToArray()) { Text = "Hlavní oblasti", Style = new Style { Opacity = 15 } },
            new(Guid.NewGuid(), GraphicKind.Boundary, siblings.Select(n => n.Id).ToArray()) { Text = "Podrobnosti", Style = new Style { Opacity = 15 } },
            new(Guid.NewGuid(), GraphicKind.Summary, siblings.Take(2).Select(n => n.Id).ToArray()) { Text = "Český souhrn" },
            new(Guid.NewGuid(), GraphicKind.Summary, otherSiblings.Select(n => n.Id).ToArray()) { Text = "Souhrn větve" }
        ] };
        foreach (var (id, text) in new[] { (siblings[0].Id, "Žluťoučký kůň"), (rootKids[2].Id, "Komentář") })
        {
            var callout = new GraphicObject(Guid.NewGuid(), GraphicKind.Callout, [id]) { Text = text };
            callout = callout with { Offset = Geometry.DefaultCalloutOffset(map, id, callout) };
            map = map with { Graphics = [.. map.Graphics, callout] };
        }
        map = map.ToggleRelation(rootKids[0].Id, rootKids[2].Id);
        map = map.ToggleRelation(rootKids[1].Id, rootKids[3].Id);
        map = map with { Relations = map.Relations.Select(r => r with { Label = "Důležitý vztah", Stroke = Stroke.Dotted }).ToArray() };
        map.Validate();
        var initialScene = new Geometry(map);
        foreach (var visual in initialScene.GraphicVisuals.Values.Where(v => v.Object.Kind == GraphicKind.Callout))
            Check(!initialScene.Boxes.Values.Any(b => b.Bounds.IntersectsWith(visual.Bounds)));
        Console.WriteLine($"Environment: {Environment.OSVersion}; logical processors: {Environment.ProcessorCount}; .NET {Environment.Version}; Release; 200 nodes, {map.Graphics.Length} objects, {map.Relations.Length} relations");
        void Measure(string name, Action operation)
        {
            for (int i = 0; i < 3; i++) operation();
            var times = new double[10];
            for (int i = 0; i < times.Length; i++)
            {
                var watch = Stopwatch.StartNew(); operation(); watch.Stop(); times[i] = watch.Elapsed.TotalMilliseconds;
            }
            Array.Sort(times);
            Console.WriteLine($"{name}: n={times.Length}, median={times[times.Length / 2]:F2} ms, worst={times[^1]:F2} ms");
        }
        Measure("Layout", () => _ = new Geometry(map));
        string file = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".mmind");
        var revision = MapFile.Write(file, map, null);
        try
        {
            Measure("Save", () => revision = MapFile.Write(file, map, revision.Revision));
            Measure("Load", () => _ = MapFile.Read(file, out _));
            string root = Path.Combine(folder, Guid.NewGuid().ToString("N"));
            using var module = new MastermindModule();
            using var tasks = new TaskService();
            var host = new ModuleHost([module], new HubPaths(root), tasks);
            using var form = new MainForm(host, tasks, new(Path.Combine(root, "shell")));
            form.Show(); form.Size = new(1480, 960); form.OpenModule("Mastermind"); Application.DoEvents();
            var workspace = (Workspace)module.Screen;
            workspace.LoadMap(map, null, false); Application.DoEvents();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(Workspace);
            var canvas = (Control)type.GetField("canvas", flags)!.GetValue(workspace)!;
            type.GetField("start", flags)!.SetValue(workspace, new Point(50, 50));
            type.GetField("marqueeOriginal", flags)!.SetValue(workspace, Array.Empty<Guid>());
            type.GetField("marquee", flags)!.SetValue(workspace, true);
            var update = type.GetMethod("UpdateMarquee", flags)!;
            Measure("Marquee update", () => update.Invoke(workspace, [new Point(canvas.Width / 2, canvas.Height / 2)]));
            type.GetMethod("EndMarquee", flags)!.Invoke(workspace, [true]);
            type.GetField("preview", flags)!.SetValue(workspace, map.Move([rootKids[0].Id], 15, 15));
            Measure("Drag redraw", () => canvas.Refresh());
            type.GetField("preview", flags)!.SetValue(workspace, null);
            canvas.Refresh(); Application.DoEvents();
            using var image = new Bitmap(form.ClientSize.Width, form.ClientSize.Height);
            using (var graphics = Graphics.FromImage(image))
            {
                var dc = graphics.GetHdc();
                try { Check(PrintWindow(form.Handle, dc, 3)); }
                finally { graphics.ReleaseHdc(dc); }
            }
            image.Save(Path.Combine(folder, "200-nodes.png"), ImageFormat.Png);
            type.GetMethod("SelectNodes", flags)!.Invoke(workspace, [new[] { siblings[0].Id }]);
            type.GetMethod("SetZoom", flags)!.Invoke(workspace, [1f]);
            Application.DoEvents();
            using (var graphics = Graphics.FromImage(image))
            {
                var dc = graphics.GetHdc();
                try { Check(PrintWindow(form.Handle, dc, 3)); }
                finally { graphics.ReleaseHdc(dc); }
            }
            image.Save(Path.Combine(folder, "200-detail.png"), ImageFormat.Png);
            form.Close(); Application.DoEvents();
        }
        finally { File.Delete(file); }
    }
}
