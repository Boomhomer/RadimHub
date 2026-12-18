using System.Drawing.Imaging;
using System.Reflection;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Mastermind;
using RadimHub.Shell;

internal static partial class MastermindTests
{
    public static void Qualify(string artifactRoot)
    {
        artifactRoot = Path.GetFullPath(artifactRoot);
        string demoDir = Directory.CreateDirectory(Path.Combine(artifactRoot, "demo")).FullName;
        string shotsDir = Directory.CreateDirectory(Path.Combine(artifactRoot, "screenshots")).FullName;
        string exportsDir = Directory.CreateDirectory(Path.Combine(artifactRoot, "exports")).FullName;
        string profileDir = Directory.CreateDirectory(Path.Combine(artifactRoot, "qualify-profile", Guid.NewGuid().ToString("N"))).FullName;

        // Build representative Czech demonstration map with all MM-GO objects, relation styles, and embedded images.
        byte[] pngBytes, jpegBytes;
        using (var png = new MemoryStream())
        using (var jpeg = new MemoryStream())
        using (var bmp = new Bitmap(96, 60))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.FromArgb(40, 104, 151));
                using var brush = new SolidBrush(Color.FromArgb(245, 200, 76));
                g.FillEllipse(brush, 14, 10, 40, 40);
                using var accent = new SolidBrush(Color.FromArgb(220, 240, 255));
                g.FillRectangle(accent, 60, 16, 24, 28);
            }
            bmp.Save(png, ImageFormat.Png);
            bmp.Save(jpeg, ImageFormat.Jpeg);
            pngBytes = png.ToArray();
            jpegBytes = jpeg.ToArray();
        }

        var map = Map.New();
        map = map.Change([map.RootId], n => n with { Text = "Mastermind 0.3.0\nGrafické objekty" });
        map = map.Add(map.RootId, default, out var bPlan);
        map = map.Add(map.RootId, default, out var bDesign);
        map = map.Add(map.RootId, default, out var bVerify);
        map = map.Add(map.RootId, default, out var bRelease);

        map = map.Add(bPlan, default, out var pScope);
        map = map.Add(bPlan, default, out var pSchema);
        map = map.Add(bPlan, default, out var pCompat);
        map = map.Add(bDesign, default, out var dBoundary);
        map = map.Add(bDesign, default, out var dSummary);
        map = map.Add(bDesign, default, out var dCallout);
        map = map.Add(bVerify, default, out var vTests);
        map = map.Add(bVerify, default, out var vBackup);
        map = map.Add(bRelease, default, out var rCandidate);
        map = map.Add(bRelease, default, out var rDocs);

        var labels = new Dictionary<Guid, string>
        {
            [bPlan] = "Návrh a schéma",
            [bDesign] = "Grafické objekty",
            [bVerify] = "Kvalifikace",
            [bRelease] = "Vydání 0.3.0",
            [pScope] = "Příliš žluťoučký kůň",
            [pSchema] = "Formát .mmind v3",
            [pCompat] = "Kompatibilita 0.1 / 0.2",
            [dBoundary] = "Ohraničení skupin",
            [dSummary] = "Souhrny sourozenců",
            [dCallout] = "Připojené komentáře",
            [vTests] = "Vizuální matice a výkon",
            [vBackup] = "Záloha Backup V2",
            [rCandidate] = "Izolovaný kandidát",
            [rDocs] = "Dokumentace a předání"
        };
        map = map.Change(labels.Keys, n => n with { Text = labels[n.Id] });
        map = map.Change([pScope], n => n with { Picture = Picture.Load(pngBytes), HasPicture = true, Icon = Symbol.Idea, Note = "Ukázka PNG a diakritiky: ěščřžýáíéůú" });
        map = map.Change([vBackup], n => n with { Picture = Picture.Load(jpegBytes), HasPicture = true, Icon = Symbol.Flag, Done = true, Priority = 1 });

        var outerBoundary = new GraphicObject(Guid.NewGuid(), GraphicKind.Boundary, [bDesign, dBoundary, dSummary, dCallout])
        {
            Text = "Jádro grafické vrstvy",
            Style = new Style { Fill = 0xe7efff, Border = 0x385ac9, Ink = 0x1e3566, Opacity = 18, Weight = 2, Stroke = Stroke.Dashed, Shape = Shape.Rounded }
        };
        var nestedBoundary = new GraphicObject(Guid.NewGuid(), GraphicKind.Boundary, [dBoundary, dSummary])
        {
            Text = "Skupinové objekty",
            Style = new Style { Fill = 0xddf5ec, Border = 0x06796f, Ink = 0x104c47, Opacity = 24, Weight = 2, Stroke = Stroke.Dotted, Shape = Shape.Rectangle }
        };
        var summaryDesign = new GraphicObject(Guid.NewGuid(), GraphicKind.Summary, [dBoundary, dSummary, dCallout])
        {
            Text = "Společná vrstva MM-GO-00B",
            Style = new Style { Fill = 0xfef5e7, Border = 0xb44b29, Line = 0xb44b29, Ink = 0x5c2614, Thickness = 2, Stroke = Stroke.Solid }
        };
        var summaryVerify = new GraphicObject(Guid.NewGuid(), GraphicKind.Summary, [vTests, vBackup])
        {
            Text = "Ověření před vydáním",
            Style = new Style { Fill = 0xeef6ff, Border = 0x286897, Line = 0x286897, Ink = 0x1b4565, Thickness = 2, Stroke = Stroke.Dashed }
        };
        map = map with { Layout = Structure.Tree, Graphics = [outerBoundary, nestedBoundary, summaryDesign, summaryVerify] };

        var callout1 = new GraphicObject(Guid.NewGuid(), GraphicKind.Callout, [pSchema])
        {
            Text = "Starší editor 0.2.0\nschéma v3 odmítne",
            Style = new Style { Fill = 0xfff8dc, Border = 0xc58b17, Line = 0xc58b17, Ink = 0x4a3508, Thickness = 2 }
        };
        callout1 = callout1 with { Offset = Geometry.DefaultCalloutOffset(map, pSchema, callout1) };
        map = map with { Graphics = [.. map.Graphics, callout1] };

        var callout2 = new GraphicObject(Guid.NewGuid(), GraphicKind.Callout, [dCallout])
        {
            Text = "Tažitelný komentář\ns relativní polohou",
            Style = new Style { Fill = 0xf3ecff, Border = 0x8841aa, Line = 0x8841aa, Ink = 0x3b1a4d, Thickness = 2 }
        };
        callout2 = callout2 with { Offset = Geometry.DefaultCalloutOffset(map, dCallout, callout2) };
        map = map with { Graphics = [.. map.Graphics, callout2] };

        map = map.ToggleRelation(pSchema, dBoundary)
            .ToggleRelation(dSummary, vTests)
            .ToggleRelation(vBackup, rCandidate)
            .ToggleRelation(pCompat, rDocs);
        map = map with
        {
            Relations =
            [
                map.Relations[0] with { Label = "Schéma → UI", Color = 0x385ac9, Thickness = 2, Stroke = Stroke.Solid, Arrows = ArrowEnds.End },
                map.Relations[1] with { Label = "Obousměrná kontrola", Color = 0x06796f, Thickness = 3, Stroke = Stroke.Dashed, Arrows = ArrowEnds.Both },
                map.Relations[2] with { Label = "Vstup pro kandidáta", Color = 0xbb5481, Thickness = 3, Stroke = Stroke.Dotted, Arrows = ArrowEnds.Start },
                map.Relations[3] with { Label = "Bez šipky", Color = 0x6b7280, Thickness = 2, Stroke = Stroke.Dashed, Arrows = ArrowEnds.None }
            ]
        };
        map.Validate();

        string demoPath = Path.Combine(demoDir, "Demonstracni-mapa.mmind");
        MapFile.Write(demoPath, map, MapFile.Revision(demoPath));
        Export.Write(map, Path.Combine(exportsDir, "Demonstracni-mapa.png"), false);
        Export.Write(map, Path.Combine(exportsDir, "Demonstracni-mapa.pdf"), true);

        try
        {
            using var module = new MastermindModule();
            using var tasks = new TaskService();
            var host = new ModuleHost([module], new HubPaths(profileDir), tasks);
            using var form = new MainForm(host, tasks, new(Path.Combine(profileDir, "shell")));
            form.Show();
            form.Size = new(1480, 960);
            form.OpenModule(MastermindModule.Id);
            Application.DoEvents();

            static void Capture(Form target, string file)
            {
                target.Refresh();
                using var image = new Bitmap(target.ClientSize.Width, target.ClientSize.Height);
                using (var g = Graphics.FromImage(image))
                {
                    var dc = g.GetHdc();
                    try { Check(PrintWindow(target.Handle, dc, 3)); }
                    finally { g.ReleaseHdc(dc); }
                }
                image.Save(file, ImageFormat.Png);
            }

            var workspace = (Workspace)module.Screen;
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(Workspace);

            // 1. All four structures in Light theme with all new graphic objects
            form.SetTheme(HubTheme.Light);
            foreach (var mode in Enum.GetValues<Structure>())
            {
                var switched = Geometry.Switch(map, mode);
                workspace.LoadMap(switched, null, false);
                Application.DoEvents();
                Capture(form, Path.Combine(shotsDir, $"{mode}-Light.png"));
            }

            // 2. Dark theme with dark-background map and all new objects
            form.SetTheme(HubTheme.Dark);
            var darkMap = MapTheme.Night.Apply(map) with
            {
                Graphics = map.Graphics.Select(g => g.Kind == GraphicKind.Boundary
                    ? g with { Style = g.Style with { Fill = 0x3a527a, Border = 0x7aa2f7, Ink = 0xe7eaff, Opacity = 26 } }
                    : g with { Style = g.Style with { Fill = 0x26324d, Border = 0x7aa2f7, Line = 0x7aa2f7, Ink = 0xe7eaff } }).ToArray()
            };
            workspace.LoadMap(darkMap, null, false);
            Application.DoEvents();
            Capture(form, Path.Combine(shotsDir, "Demo-Dark.png"));

            // 3. Marquee selection at low (30%), standard (100%), and high (200%) zoom
            form.SetTheme(HubTheme.Light);
            workspace.LoadMap(map, null, false);
            Application.DoEvents();
            var marqueeView = (Viewport)type.GetField("view", flags)!.GetValue(workspace)!;
            var marqueeScene = (Geometry)type.GetField("scene", flags)!.GetValue(workspace)!;
            var marqueeCanvas = (Control)type.GetField("canvas", flags)!.GetValue(workspace)!;
            var targetBounds = marqueeScene.Boxes[bDesign].Bounds;
            Point ToScreen(float x, float y) => new((int)(x * marqueeView.Scale + marqueeView.Origin.X), (int)(y * marqueeView.Scale + marqueeView.Origin.Y));
            foreach (var (zoom, name) in new[] { (0.3f, "Marquee-Low.png"), (1.0f, "Marquee-Standard.png"), (2.0f, "Marquee-High.png") })
            {
                var middle = new Point(marqueeCanvas.Width / 2, marqueeCanvas.Height / 2);
                marqueeView.Zoom(middle, zoom / marqueeView.Scale);
                marqueeView.Pan(middle.X - targetBounds.MidX * marqueeView.Scale - marqueeView.Origin.X,
                    middle.Y - targetBounds.MidY * marqueeView.Scale - marqueeView.Origin.Y);
                type.GetField("start", flags)!.SetValue(workspace, ToScreen(targetBounds.Left - 10, targetBounds.Top - 10));
                type.GetField("marqueeOriginal", flags)!.SetValue(workspace, new[] { map.RootId });
                type.GetField("marqueeSubtract", flags)!.SetValue(workspace, false);
                type.GetField("marquee", flags)!.SetValue(workspace, true);
                type.GetMethod("UpdateMarquee", flags)!.Invoke(workspace, [ToScreen(targetBounds.Right + 10, targetBounds.Bottom + 10)]);
                Application.DoEvents();
                Capture(form, Path.Combine(shotsDir, name));
                type.GetMethod("EndMarquee", flags)!.Invoke(workspace, [true]);
            }

            // 4. Minimum window size (toolbar, inspector, and graphic object actions)
            workspace.LoadMap(map, null, false);
            type.GetMethod("SelectGraphic", flags)!.Invoke(workspace, [summaryDesign.Id]);
            form.Size = form.MinimumSize;
            Application.DoEvents();
            Capture(form, Path.Combine(shotsDir, "Minimum-Window.png"));

            form.Close();
            Application.DoEvents();
        }
        finally
        {
            try { if (Directory.Exists(profileDir)) Directory.Delete(profileDir, true); }
            catch (IOException) { }
        }

        // 5. Large 200-node map with graphic objects + performance measurement
        Performance(shotsDir);
        Console.WriteLine($"Qualification artifacts written to {artifactRoot}");
    }
}
