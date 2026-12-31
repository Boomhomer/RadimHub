using RadimHub.Mastermind;
using RadimHub.Core;
using RadimHub.Contracts;
using RadimHub.Shell;
using RadimHub.Shell.UI;

internal static partial class MastermindTests
{
    static void Check(bool condition)
    {
        if (!condition) throw new Exception("Mastermind assertion failed.");
    }

    static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new Exception("Invalid map accepted.");
    }

    public static void SystemClipboard()
    {
        if (Clipboard.GetDataObject()?.GetFormats().Length > 0)
            throw new InvalidOperationException("Systémová schránka není prázdná; test ji nesmí přepsat.");
        byte[]? owned = null;
        try
        {
            var source = Sample(9);
            var first = source.Nodes[1].Id;
            var child = source.Nodes.First(n => n.ParentId == first).Id;
            using var png = new MemoryStream();
            using (var bitmap = new Bitmap(4, 4)) { bitmap.SetPixel(0, 0, Color.Blue); bitmap.Save(png, System.Drawing.Imaging.ImageFormat.Png); }
            var bytes = png.ToArray();
            source = source.Change([first], n => n with { Picture = Picture.Load(bytes), HasPicture = true,
                Note = "Poznámka", Link = "https://example.org", Icon = Symbol.Star, Priority = 2,
                BranchLayout = Structure.Organization });
            var firstKids = source.Nodes.Where(n => n.ParentId == first).OrderBy(n => n.Order).ToArray();
            source = source.ToggleRelation(first, child);
            source = source with { Graphics = [
                new GraphicObject(Guid.NewGuid(), GraphicKind.Callout, [first]) { Text = "Žluťoučký" },
                new GraphicObject(Guid.NewGuid(), GraphicKind.Boundary, [first, child]) { Text = "Ohraničení" },
                .. (firstKids.Length >= 2 ? [new GraphicObject(Guid.NewGuid(), GraphicKind.Summary, firstKids.Take(2).Select(n => n.Id).ToArray()) { Text = "Souhrn" }] : Array.Empty<GraphicObject>())
            ] };
            bool WriteAndVerify(byte[] value)
            {
                var data = new DataObject();
                data.SetData(ClipboardContent.Format, false, value);
                Clipboard.SetDataObject(data, true);
                owned = value;
                var actual = Clipboard.GetDataObject()?.GetData(ClipboardContent.Format, false);
                var result = actual switch { byte[] b => b, MemoryStream s => s.ToArray(), _ => [] };
                return result.AsSpan().SequenceEqual(value);
            }
            var cut = ClipboardContent.Cut(source, [first], WriteAndVerify);
            Check(!cut.Nodes.Any(n => n.Id == first));
            var actualData = Clipboard.GetDataObject()?.GetData(ClipboardContent.Format, false);
            var payload = actualData switch { byte[] b => b, MemoryStream s => s.ToArray(), _ => throw new Exception("Schránka nevrátila data") };
            using var stream = new MemoryStream(payload, false);
            var fragment = MapFile.Read(stream).Map;
            foreach (var destination in new[] { Map.New(), MapTheme.Night.Apply(Map.New()) })
            {
                var result = ClipboardContent.Paste(destination, fragment, destination.RootId, out var tops);
                Check(tops.Length == 1 && result.Relations.Length == 1 && result.Graphics.Length == source.Graphics.Length);
                Check(result.Nodes.Single(n => n.Id == tops[0]).BranchLayout == Structure.Organization);
                Check(result.Nodes.Single(n => n.Id == tops[0]).Picture!.Bytes.SequenceEqual(bytes));
                Check(result.Nodes.Single(n => n.Id == tops[0]).Style == source.Nodes.Single(n => n.Id == first).Style);
                Check(result.Nodes.Single(n => n.Id == tops[0]) is { Note: "Poznámka", Link: "https://example.org", Icon: Symbol.Star, Priority: 2 });
            }
            var sheetSource = Map.New();
            var secondSheet = sheetSource.AddSheet("Druhý list");
            var acrossSheets = ClipboardContent.Paste(secondSheet, fragment, secondSheet.RootId, out _);
            Check(acrossSheets.Graphics.Length == source.Graphics.Length && acrossSheets.OpenSheet(sheetSource.SheetId).Graphics.Length == 0);
            var rootFragment = ClipboardContent.Copy(source, [source.RootId]);
            var rootTarget = Map.New();
            var rootCopy = ClipboardContent.Paste(rootTarget, rootFragment, rootTarget.RootId, out _);
            Check(rootCopy.Nodes.Count(n => n.ParentId == null) == 1);
        }
        finally
        {
            var current = Clipboard.GetDataObject()?.GetData(ClipboardContent.Format, false);
            var bytes = current switch { byte[] b => b, MemoryStream s => s.ToArray(), _ => null };
            if (owned != null && bytes != null && bytes.AsSpan().SequenceEqual(owned)) Clipboard.Clear();
        }
    }

    internal static Map Sample(int count)
    {
        var map = Map.New();
        for (int i = 1; i < count; i++)
            map = map.Add(map.Nodes[(i - 1) / 4].Id, default, out _);
        map.Validate();
        return map;
    }

    public static void Layouts()
    {
        foreach (var count in new[] { 25, 200 })
        {
            var map = Sample(count);
            var ids = map.Nodes.Take(3).Select(n => n.Id).ToArray();
            map = map.Change(ids, n => n with { Text = "Příliš žluťoučký kůň úpěl ďábelské ódy",
                Style = n.Style with { Size = 24, Italic = true, Shape = Shape.Ellipse } });
            map = map with { Nodes = map.Nodes.Select((n,i) => i < 3 ? n : n with {
                Text = i % 3 == 0 ? "Široký uzel\nDruhý řádek" : n.Text,
                Style = n.Style with { Size = 9 + i % 40, Padding = i % 35 } }).ToArray() };
            var history = new History(map);
            foreach (var mode in Enum.GetValues<Structure>())
            {
                history.Apply(Geometry.Switch(history.Current, mode));
                var scene = new Geometry(history.Current);
                Check(scene.Boxes.Count == count);
                foreach (var n in map.Nodes)
                {
                    var b = scene.Boxes[n.Id];
                    Check(b.Node.Style == n.Style && b.Node.Text == n.Text);
                    Check(scene.Hit(new(b.Center.X, b.Center.Y)) == b);
                    Check(!scene.Boxes.Values.Any(o => b != o && b.Bounds.IntersectsWith(o.Bounds)));
                }
            }
            history.Undo();
            Check(history.Current.Layout == Enum.GetValues<Structure>()[^2]);
            history.Redo();
            var free = Geometry.Switch(history.Current, Structure.Free).Move(ids, 70, 20);
            var roundTrip = free;
            foreach (var mode in new[] { Structure.Tree, Structure.Organization, Structure.Mind, Structure.Free })
                roundTrip = Geometry.Switch(roundTrip, mode);
            Check(roundTrip.Nodes.SequenceEqual(free.Nodes));
            Check(new Geometry(free.Change([map.RootId], n => n with { Folded = true })).Boxes.Count == 1);
        }
        var view = new Viewport();
        view.Pan(-35, 40);
        var p = new Point(85, 100);
        var anchor = view.World(p);
        view.Zoom(p, 2);
        Check(anchor == view.World(p));

        // MM-UX-06: Organization chart level alignment for differently sized sibling nodes + subtree gap separation.
        var org = Geometry.Switch(Sample(13), Structure.Organization);
        var tall = org.Nodes[1];
        var shortSib = org.Nodes[2];
        org = org.Change([tall.Id], n => n with { Text = "Vysoký uzel\nDruhý řádek\nTřetí řádek", Style = n.Style with { Size = 26, Padding = 18 } });
        var orgScene = new Geometry(org);
        Check(Math.Abs(orgScene.Boxes[tall.Id].Bounds.Top - orgScene.Boxes[shortSib.Id].Bounds.Top) < 0.01f);
        var tallChild = org.Nodes.First(n => n.ParentId == tall.Id);
        var shortChild = org.Nodes.First(n => n.ParentId == shortSib.Id);
        Check(Math.Abs(orgScene.Boxes[tallChild.Id].Bounds.Top - orgScene.Boxes[shortChild.Id].Bounds.Top) < 0.01f);
        Check(orgScene.Boxes[tallChild.Id].Bounds.Top >= orgScene.Boxes[tall.Id].Bounds.Bottom + Geometry.VerticalGap - 0.5f);
        // Subtree separation between adjacent branches exceeds direct sibling gap
        var branch1Right = org.Nodes.Where(n => n.ParentId == tall.Id).Max(n => orgScene.Boxes[n.Id].Bounds.Right);
        var branch2Left = org.Nodes.Where(n => n.ParentId == shortSib.Id).Min(n => orgScene.Boxes[n.Id].Bounds.Left);
        Check(branch2Left - branch1Right >= Geometry.BranchGap - 0.5f);
    }

    public static void Storage()
    {
        string dir = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N"))).FullName;
        foreach (var (fixture, expectedVersion) in new[] { ("mastermind-0.1.mmind", 1), ("mastermind-0.2.mmind", 2) })
        {
            var oldPath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mastermind", fixture);
            var old = MapFile.Read(oldPath, out _);
            Check(old.Version == expectedVersion && old.Map.Nodes.Length == 4);
            if (expectedVersion == 2) Check(old.Map.Relations.Length == 1 && old.Map.Relations[0].Stroke == Stroke.Dashed);
            string migrated = Path.Combine(dir, fixture);
            MapFile.Write(migrated, old.Map, null);
            var reread = MapFile.Read(migrated, out _);
            Check(reread.Version == MapFile.CurrentVersion && reread.Map.Nodes.SequenceEqual(old.Map.Nodes)
                && reread.Map.Relations.SequenceEqual(old.Map.Relations));
            File.Delete(migrated);
        }
        string path = Path.Combine(dir, "Žluťoučký.mmind");
        string copy = Path.Combine(dir, "recovery.mmind");
        var map = Sample(200);
        var objectId = Guid.NewGuid();
        map = map with { Graphics = [new GraphicObject(objectId, GraphicKind.Callout, [map.Nodes[1].Id]) { Text = "Test" }] };
        map = map.ToggleRelation(map.Nodes[1].Id, map.Nodes[2].Id);
        map = map with { Relations = [map.Relations[0] with { Label = "Vztah", Stroke = Stroke.Dotted, Arrows = ArrowEnds.Start, Thickness = 4 }] };
        var source = MapFile.Write(path, map, null);
        string future = Path.Combine(dir, "future.mmind");
        using (var inputZip = System.IO.Compression.ZipFile.OpenRead(path))
        using (var outputZip = System.IO.Compression.ZipFile.Open(future, System.IO.Compression.ZipArchiveMode.Create))
        {
            foreach (var entry in inputZip.Entries)
            {
                using var input = entry.Open();
                using var output = outputZip.CreateEntry(entry.FullName).Open();
                if (entry.FullName == "map.json")
                {
                    using var reader = new StreamReader(input);
                    var json = reader.ReadToEnd().Replace($"\"version\":{MapFile.CurrentVersion}", $"\"version\":{MapFile.CurrentVersion + 1}");
                    using var writer = new StreamWriter(output);
                    writer.Write(json);
                }
                else input.CopyTo(output);
            }
        }
        var futureHash = System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(future));
        Reject(() => MapFile.Read(future, out _));
        Check(futureHash.SequenceEqual(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(future))));
        File.Delete(future);
        Check(new FileInfo(path).Length < 10000000);
        var doc = MapFile.Read(path, out var actual);
        Check(doc.Version == MapFile.CurrentVersion);
        Check(doc.Map.Graphics.Length == 1 && doc.Map.Graphics[0].Id == objectId && doc.Map.Graphics[0].Text == "Test");
        Check(doc.Map.Relations.SequenceEqual(map.Relations));
        Check(source == actual && doc.Map.Nodes.SequenceEqual(map.Nodes) && doc.Map.SheetId == map.SheetId
            && doc.Map.DocumentId == map.DocumentId);
        var edited = map with { Background = 0xff0000 };
        MapFile.Write(copy, edited, null, source);
        var recovered = MapFile.Read(copy, out _, true);
        Check(!recovered.Original!.Conflicts() && recovered.Map.Background == edited.Background);
        using (File.OpenRead(path))
        {
            try { MapFile.Write(path, edited, source.Revision); throw new Exception("Lock ignored"); }
            catch (IOException) { }
        }
        Check(!source.Conflicts());
        var changed = MapFile.Write(path, edited, source.Revision);
        Check(recovered.Original.Conflicts());
        try { MapFile.Write(path, map, source.Revision); throw new Exception("Conflict ignored"); }
        catch (IOException) { }
        Check(!changed.Conflicts());
        var candidate = MapFile.Write(Path.Combine(dir,"candidate.mmind"), map, null);
        try
        {
            MapFile.Exchange(candidate.Path, path, source.Revision, candidate.Revision);
            throw new Exception("Late change lost");
        }
        catch (IOException) { }
        Check(!changed.Conflicts());
        File.Delete(copy);
        using (var zip = System.IO.Compression.ZipFile.Open(copy, System.IO.Compression.ZipArchiveMode.Create))
            zip.CreateEntry("../map.json").Open().Dispose();
        Reject(() => MapFile.Read(copy, out _));
        File.WriteAllText(copy, "broken");
        Reject(() => MapFile.Read(copy, out _));
        File.Delete(copy);
        File.Delete(path);
        Directory.Delete(dir);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool PrintWindow(nint window, nint dc, uint flags);

    private static Map Content(string folder, Map sample)
    {
        var image = Picture.Load(File.ReadAllBytes(Path.Combine(folder, "Identity.png")));
        var ids = sample.Nodes.Skip(1).Take(3).Select(n => n.Id).ToArray();
        var decorated = sample.Change(ids, n => n with { Picture = image, HasPicture = true,
            Icon = Symbol.Star, Note = "Sraz v pátek", Done = false, Priority = 2, Link = "https://example.org/" })
            .ToggleRelation(ids[0], ids[2]);
        Check(decorated.Delete([ids[0]]).Relations.Length == 0);
        Reject(() => (decorated with { Relations = [new(ids[0], Guid.NewGuid())] }).Validate());
        var history = new History(decorated);
        history.Apply(decorated.AddSheet("Rozpočet"));
        var second = history.Current;
        Check(second.Find("pátek").Count() == 3 && second.Sheets.Count() == 2);
        history.Undo();
        Check(!history.Dirty);
        history.Redo();
        history.Navigate(sample.SheetId);
        Check(history.Current.RemoveSheet().SheetId == second.SheetId);
        history.Undo();
        Check(!history.Dirty);
        history.Navigate(sample.SheetId);
        history.Apply(history.Current.AddSheet("Znovu"));
        history.MarkSaved();
        history.Navigate(sample.SheetId);
        Check(!history.Dirty);
        string file = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".mmind");
        MapFile.Write(file, second, null);
        Check(new FileInfo(file).Length < 10000000);
        var read = MapFile.Read(file, out _).Map.OpenSheet(sample.SheetId);
        Check(read.Relations.SequenceEqual(decorated.Relations) && read.Nodes[1].Picture!.Bytes.SequenceEqual(image.Bytes)
            && read.Nodes[1].Done == false && read.Nodes[1].Link == "https://example.org/");
        File.Delete(file);
        Export.Write(read, Path.Combine(folder, "Export.png"), false);
        Export.Write(read, Path.Combine(folder, "Export.pdf"), true);
        using var bitmap = new Bitmap(Path.Combine(folder, "Export.png"));
        Check(bitmap.Width > 100 && File.ReadAllBytes(Path.Combine(folder,"Export.pdf")).AsSpan().StartsWith("%PDF"u8));
        return read;
    }

    public static void Editor(string folder)
    {
        folder = Directory.CreateDirectory(Path.GetFullPath(folder)).FullName;
        using (var icons = new Bitmap(400,200))
        using (var graphics = Graphics.FromImage(icons))
        {
            var profile = ModuleVisualProfile.For("Mastermind");
            int y = 0;
            foreach (var theme in new[] { HubTheme.Light, HubTheme.Dark })
            {
                var palette = ShellPalette.For(theme);
                using var brush = new SolidBrush(palette.Surface);
                graphics.FillRectangle(brush,0,y,400,100);
                int x = 0;
                foreach (int side in new[] { 40,50,60,80 })
                {
                    int pad = (100 - side) / 2;
                    ModuleIllustration.DrawCompact(graphics, new(x+pad,y+pad,side,side),profile,palette);
                    x += 100;
                }
                y += 100;
            }
            icons.Save(Path.Combine(folder, "Identity.png"));
        }
        var root = Path.Combine(folder, Guid.NewGuid().ToString("N"));
        using var module = new MastermindModule();
        using var tasks = new TaskService();
        var host = new ModuleHost([module], new HubPaths(root), tasks);
        var form = new MainForm(host, tasks, new(Path.Combine(root,"shell")));
        form.Show();
        form.Size = new(1480, 960);
        form.OpenModule("Mastermind");
        Application.DoEvents();
        var workspace = (Workspace)module.Screen;
        var map = Sample(21);
        string[] labels = ["Víkend v horách", "Trasa", "Výbava", "Ubytování", "Doprava",
            "Výchozí bod", "Rozhledna", "Horská chata", "Návrat", "Batoh", "Pláštěnka", "Lékárnička", "Mapa",
            "Rezervace", "Večeře", "Snídaně", "Klíče", "Jízdenky", "Odjezd", "Přestup", "Zpáteční vlak"];
        map = map with { Nodes = map.Nodes.Select((n,i) => n with { Text = labels[i] }).ToArray() };
        string sample = Path.Combine(folder, "Víkend v horách.mmind");
        if (!File.Exists(sample))
        {
            using var zip = System.IO.Compression.ZipFile.Open(sample, System.IO.Compression.ZipArchiveMode.Create);
            using var data = zip.CreateEntry("map.json").Open();
            System.Text.Json.JsonSerializer.Serialize(data, new
            {
                Version = 1,
                Map = new { map.DocumentId, map.SheetId, map.RootId, map.Layout, map.Background,
                    Nodes = map.Nodes.Select(n => new { n.Id, n.ParentId, n.Order, n.Text, n.Style, n.Folded, n.Offset, n.Manual }) },
                Original = (object?)null
            }, new System.Text.Json.JsonSerializerOptions
            {
                PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase
            });
        }
        var legacy = MapFile.Read(sample, out _);
        Check(legacy.Map.Nodes.Length == 21);
        Console.WriteLine($"Opened document version {legacy.Version}");
        var content = Content(folder, legacy.Map);
        static void Capture(Form target, string file)
        {
            target.Refresh();
            using var image = new Bitmap(target.ClientSize.Width, target.ClientSize.Height);
            using (var graphics = Graphics.FromImage(image))
            {
                var dc = graphics.GetHdc();
                try { Check(PrintWindow(target.Handle, dc, 3)); }
                finally { graphics.ReleaseHdc(dc); }
            }
            image.Save(file);
        }
        static IEnumerable<Control> Children(Control parent) =>
            parent.Controls.Cast<Control>().SelectMany(c => Children(c).Prepend(c));
        void Key(Keys key)
        {
            var method = typeof(Workspace).GetMethod("ProcessCmdKey",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            Check((bool)method.Invoke(workspace, [new Message(), key])!);
        }

        foreach (var mode in Enum.GetValues<Structure>())
        {
            form.SetTheme((int)mode % 2 == 0 ? HubTheme.Light : HubTheme.Dark);
            var next = Geometry.Switch(map, mode);
            if (mode == Structure.Organization)
                next = next.Change(next.Nodes.Select(n => n.Id), n => n with { Style = n.Style with { Link = Link.Elbow } });
            if (mode == Structure.Free)
                next = next.Move([next.Nodes[1].Id], 65, -65).Move([next.Nodes[4].Id], -100, 100);
            workspace.LoadMap(next, null, false);
            Application.DoEvents();
            Check(workspace.Visible && form.ActiveModuleId == "Mastermind");
            Capture(form, Path.Combine(folder, mode + ".png"));
        }

        // Marquee uses screen-to-world conversion, adds/removes visible nodes and cancels without changing history.
        workspace.LoadMap(Geometry.Switch(map, Structure.Tree), null, false);
        Application.DoEvents();
        var fields = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var type = typeof(Workspace);
        var marqueeView = (Viewport)type.GetField("view", fields)!.GetValue(workspace)!;
        var marqueeScene = (Geometry)type.GetField("scene", fields)!.GetValue(workspace)!;
        var targetBox = marqueeScene.Boxes[map.Nodes[1].Id].Bounds;
        Point Screen(float x, float y) => new((int)(x * marqueeView.Scale + marqueeView.Origin.X), (int)(y * marqueeView.Scale + marqueeView.Origin.Y));
        var originalSelection = new[] { map.RootId };
        type.GetMethod("SelectNodes", fields)!.Invoke(workspace, [originalSelection]);
        type.GetField("start", fields)!.SetValue(workspace, Screen(targetBox.Left - 5, targetBox.Top - 5));
        type.GetField("marqueeOriginal", fields)!.SetValue(workspace, originalSelection);
        type.GetField("marquee", fields)!.SetValue(workspace, true);
        type.GetMethod("UpdateMarquee", fields)!.Invoke(workspace, [Screen(targetBox.Right + 5, targetBox.Bottom + 5)]);
        var marqueeSelection = (HashSet<Guid>)type.GetField("selected", fields)!.GetValue(workspace)!;
        Check(marqueeSelection.Contains(map.RootId) && marqueeSelection.Contains(map.Nodes[1].Id));
        Application.DoEvents();
        Capture(form, Path.Combine(folder, "Marquee.png"));
        Key(Keys.Escape);
        Check(marqueeSelection.SetEquals(originalSelection));
        type.GetMethod("SelectNodes", fields)!.Invoke(workspace, [new[] { map.RootId, map.Nodes[1].Id }]);
        type.GetField("marqueeOriginal", fields)!.SetValue(workspace, new[] { map.RootId, map.Nodes[1].Id });
        type.GetField("marqueeSubtract", fields)!.SetValue(workspace, true);
        type.GetField("marquee", fields)!.SetValue(workspace, true);
        type.GetMethod("UpdateMarquee", fields)!.Invoke(workspace, [Screen(targetBox.Right + 5, targetBox.Bottom + 5)]);
        Check(marqueeSelection.SetEquals(originalSelection));
        type.GetMethod("EndMarquee", fields)!.Invoke(workspace, [false]);

        foreach (var mode in Enum.GetValues<Structure>())
        {
            workspace.LoadMap(Geometry.Switch(map, mode), null, false);
            var modeGeometry = (Geometry)type.GetField("scene", fields)!.GetValue(workspace)!;
            var target = modeGeometry.Boxes[map.Nodes[1].Id].Bounds;
            var selectionCanvas = (Control)type.GetField("canvas", fields)!.GetValue(workspace)!;
            foreach (float zoom in new[] { .3f, 1f, 2f })
            {
                var middle = new Point(selectionCanvas.Width / 2, selectionCanvas.Height / 2);
                marqueeView.Zoom(middle, zoom / marqueeView.Scale);
                marqueeView.Pan(middle.X - target.MidX * marqueeView.Scale - marqueeView.Origin.X,
                    middle.Y - target.MidY * marqueeView.Scale - marqueeView.Origin.Y);
                type.GetField("start", fields)!.SetValue(workspace, Screen(target.Left - 5, target.Top - 5));
                type.GetField("marqueeOriginal", fields)!.SetValue(workspace, originalSelection);
                type.GetField("marqueeSubtract", fields)!.SetValue(workspace, false);
                type.GetField("marquee", fields)!.SetValue(workspace, true);
                type.GetMethod("UpdateMarquee", fields)!.Invoke(workspace, [Screen(target.Right + 5, target.Bottom + 5)]);
                Check(marqueeSelection.Contains(map.Nodes[1].Id) && marqueeSelection.Contains(map.RootId));
                if (mode == Structure.Tree)
                {
                    Application.DoEvents();
                    Capture(form, Path.Combine(folder, $"Marquee-{zoom:0.0}.png"));
                }
                Key(Keys.Escape);
                Check(marqueeSelection.SetEquals(originalSelection));
                Check(!((History)type.GetProperty("history", fields)!.GetValue(workspace)!).CanUndo);
            }
        }
        workspace.LoadMap(Geometry.Switch(map, Structure.Tree), null, false);

        // Graphic objects use the common geometry and editor context, without changing node hierarchy.
        var graphicMembers = map.Nodes.Where(n => n.ParentId == map.Nodes[1].Id).Take(2).Select(n => n.Id).ToArray();
        type.GetMethod("SelectNodes", fields)!.Invoke(workspace, [graphicMembers]);
        type.GetMethod("CreateGraphic", fields)!.Invoke(workspace, [GraphicKind.Boundary, false]);
        type.GetMethod("SelectNodes", fields)!.Invoke(workspace, [graphicMembers]);
        type.GetMethod("CreateGraphic", fields)!.Invoke(workspace, [GraphicKind.Summary, false]);
        type.GetMethod("SelectNodes", fields)!.Invoke(workspace, [new[] { graphicMembers[0] }]);
        type.GetMethod("CreateGraphic", fields)!.Invoke(workspace, [GraphicKind.Callout, false]);
        Check(workspace.Document.Graphics.Length == 3 && workspace.Document.Nodes.Length == map.Nodes.Length);
        var graphicsScene = new Geometry(workspace.Document);
        Check(graphicsScene.GraphicVisuals.Count == 3);
        Application.DoEvents();
        Capture(form, Path.Combine(folder, "GraphicsContext.png"));
        var graphicDocument = workspace.Document;
        form.SetTheme(HubTheme.Light);
        foreach (var mode in Enum.GetValues<Structure>())
        {
            workspace.LoadMap(Geometry.Switch(graphicDocument, mode), null, false);
            Application.DoEvents();
            var modeScene = new Geometry(workspace.Document);
            Check(mode == Structure.Matrix
                ? modeScene.GraphicVisuals.Count == 1 && workspace.Document.Graphics.Length == 3
                : modeScene.GraphicVisuals.Count == 3);
            var commentBounds = modeScene.GraphicVisuals.Values.Single(v => v.Object.Kind == GraphicKind.Callout).Bounds;
            Check(!modeScene.Boxes.Values.Any(b => b.Bounds.IntersectsWith(commentBounds)));
            Capture(form, Path.Combine(folder, "Graphics-" + mode + ".png"));
        }
        form.SetTheme(HubTheme.Dark);
        workspace.LoadMap(graphicDocument, null, false);
        type.GetMethod("SelectGraphic", fields)!.Invoke(workspace, [graphicDocument.Graphics.Single(g => g.Kind == GraphicKind.Callout).Id]);
        Application.DoEvents();
        var calloutBeforeDrag = workspace.Document.Graphics.Single(g => g.Kind == GraphicKind.Callout);
        var dragScene = (Geometry)type.GetField("scene", fields)!.GetValue(workspace)!;
        var dragView = (Viewport)type.GetField("view", fields)!.GetValue(workspace)!;
        var calloutBounds = dragScene.GraphicVisuals[calloutBeforeDrag.Id].Bounds;
        var dragStart = new Point((int)(calloutBounds.MidX * dragView.Scale + dragView.Origin.X), (int)(calloutBounds.MidY * dragView.Scale + dragView.Origin.Y));
        var dragCanvas = (Control)type.GetField("canvas", fields)!.GetValue(workspace)!;
        void Mouse(string eventName, Point point) => typeof(Control).GetMethod(eventName, fields)!.Invoke(dragCanvas,
            [new MouseEventArgs(MouseButtons.Left, 1, point.X, point.Y, 0)]);
        Mouse("OnMouseDown", dragStart);
        var dragEnd = new Point(dragStart.X + 40, dragStart.Y + 20);
        Mouse("OnMouseMove", dragEnd);
        Mouse("OnMouseUp", dragEnd);
        Check(workspace.Document.Graphics.Single(g => g.Id == calloutBeforeDrag.Id).Offset != calloutBeforeDrag.Offset);
        Key(Keys.Control | Keys.Z);
        Check(workspace.Document.Graphics.Single(g => g.Id == calloutBeforeDrag.Id).Offset == calloutBeforeDrag.Offset);
        var boundaryBefore = workspace.Document.Graphics.Single(g => g.Kind == GraphicKind.Boundary);
        type.GetMethod("SelectGraphic", fields)!.Invoke(workspace, [boundaryBefore.Id]);
        workspace.BeginInvoke(() =>
        {
            var dialog = Application.OpenForms.Cast<Form>().Single(f => f.Text == "Členství objektu");
            var list = Children(dialog).OfType<CheckedListBox>().Single();
            list.Refresh(); Application.DoEvents();
            Capture(dialog, Path.Combine(folder, "GraphicMembers.png"));
            string name = map.Nodes.Single(n => n.Id == boundaryBefore.Members[0]).Text;
            int index = list.Items.Cast<string>().ToList().FindIndex(text => text.Trim() == name);
            list.SetItemChecked(index, false);
            Children(dialog).OfType<Button>().Single(b => b.Text == "Potvrdit").PerformClick();
        });
        type.GetMethod("EditGraphicMembers", fields)!.Invoke(workspace, null);
        Check(workspace.Document.Graphics.Single(g => g.Id == boundaryBefore.Id).Members.Length == 1);
        Key(Keys.Control | Keys.Z);
        Check(workspace.Document.Graphics.Single(g => g.Id == boundaryBefore.Id).Members.Length == 2);
        type.GetMethod("SelectGraphic", fields)!.Invoke(workspace, [calloutBeforeDrag.Id]);
        Export.Write(workspace.Document, Path.Combine(folder, "Graphics.png"), false);
        Export.Write(workspace.Document, Path.Combine(folder, "Graphics.pdf"), true);
        var callout = workspace.Document.Graphics.Single(g => g.Kind == GraphicKind.Callout);
        type.GetMethod("EditGraphicInline", fields)!.Invoke(workspace, [callout.Id]);
        var calloutText = Children(workspace).OfType<TextBox>().Single(t => t.AccessibleName == "Text komentáře");
        calloutText.Text = "Přímá úprava";
        workspace.WriteDraft();
        var calloutRecovery = Path.Combine(new HubPaths(root).ModuleDirectory("Mastermind"), "recovery.mmind");
        Check(MapFile.Read(calloutRecovery, out _, true).Map.Graphics.Single(g => g.Id == callout.Id).Text == "Přímá úprava");
        Key(Keys.Enter);
        Check(workspace.Document.Graphics.Single(g => g.Id == callout.Id).Text == "Přímá úprava");
        Key(Keys.Control | Keys.Z);
        Check(workspace.Document.Graphics.Single(g => g.Id == callout.Id).Text == callout.Text);
        type.GetMethod("SelectGraphic", fields)!.Invoke(workspace, [callout.Id]);
        var graphicField = (TextBox)type.GetField("graphicText", fields)!.GetValue(workspace)!;
        graphicField.Focus(); graphicField.Text = "Rozepsaný komentář";
        var beforeTextShortcut = workspace.Document;
        type.GetMethod("ProcessCmdKey", fields)!.Invoke(workspace, [new Message(), Keys.Control | Keys.Z]);
        Check(ReferenceEquals(beforeTextShortcut, workspace.Document));
        workspace.WriteDraft();
        Check(MapFile.Read(calloutRecovery, out _, true).Map.Graphics.Single(g => g.Id == callout.Id).Text == "Rozepsaný komentář");
        Check(workspace.Document.Graphics.Single(g => g.Id == callout.Id).Text == callout.Text);
        workspace.CommitInspectorContent();
        Check(workspace.Document.Graphics.Single(g => g.Id == callout.Id).Text == "Rozepsaný komentář");
        dragCanvas.Focus();
        Key(Keys.Control | Keys.Z);
        Check(workspace.Document.Graphics.Single(g => g.Id == callout.Id).Text == callout.Text);
        var graphicNumber = (ThemedNumberBox)type.GetField("graphicSize", fields)!.GetValue(workspace)!;
        graphicNumber.Input.Focus();
        graphicNumber.Input.Value = 17; graphicNumber.Input.Value = 18; graphicNumber.Input.Value = 19;
        workspace.CommitInspectorContent();
        Check(workspace.Document.Graphics.Single(g => g.Id == callout.Id).Style.Size == 19);
        dragCanvas.Focus();
        Key(Keys.Control | Keys.Z);
        Check(workspace.Document.Graphics.Single(g => g.Id == callout.Id).Style.Size == callout.Style.Size);
        graphicField.Focus(); graphicField.Text = "Zrušit editaci";
        Key(Keys.Escape);
        Check(graphicField.Text == callout.Text && workspace.Document.Graphics.Single(g => g.Id == callout.Id).Text == callout.Text);

        // Capture 200-node Organization chart (compact hanging subtrees) + verify practical readability & navigation
        form.SetTheme(HubTheme.Light);
        var large200 = Geometry.Switch(Sample(200), Structure.Organization);
        large200 = large200.Change(large200.Nodes.Select(n => n.Id), n => n with { Style = n.Style with { Link = Link.Elbow } });
        var large200Scene = new Geometry(large200);
        Check(large200Scene.Bounds.Width <= 4200f && large200Scene.Hanging.Count > 0);
        workspace.LoadMap(large200, null, false);
        Application.DoEvents();
        Capture(form, Path.Combine(folder, "Large200-Org.png"));
        // Verify Home / Ctrl+1 jumps cleanly to 100 % on root and arrow keys navigate between nodes
        var canvasCtrl = Children(workspace).Single(c => c.AccessibleName == "Plátno mapy");
        form.Activate();
        canvasCtrl.Focus();
        Key(Keys.Control | Keys.D1);
        Application.DoEvents();
        Capture(form, Path.Combine(folder, "Large200-Org-100pct.png"));
        var beforeNav = workspace.Document.RootId;
        Key(Keys.Down);
        var selectedField = typeof(Workspace).GetField("selected",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var currentSel = (HashSet<Guid>)selectedField.GetValue(workspace)!;
        Check(currentSel.Count == 1 && !currentSel.Contains(beforeNav));
        Export.Write(large200, Path.Combine(folder, "Large200-Org.pdf"), true);

        // Verify dot grid does not leak into PNG export even when grid is enabled in editor
        workspace.SetGridVisible(true);
        string cleanPng = Path.Combine(folder, "CleanExport.png");
        Export.Write(map, cleanPng, false);
        using (var exported = new Bitmap(cleanPng))
        {
            var bg = Color.FromArgb(255, Color.FromArgb(map.Background));
            // Check 40px outer border margin where grid dots would appear if leaked
            for (int px = 4; px < 36; px += 4)
                for (int py = 4; py < 36; py += 4)
                    Check(exported.GetPixel(px, py).ToArgb() == bg.ToArgb());
        }

        // Multi-sheet navigation via bottom sheet bar + direct content editing in contextual inspector
        workspace.LoadMap(content.AddSheet("Harmonogram").OpenSheet(content.SheetId), null, false);
        Application.DoEvents();
        Children(workspace).OfType<Button>().Single(b => b.AccessibleName == "List Harmonogram").PerformClick();
        Check(workspace.Document.Name == "Harmonogram");

        // Direct inspector content editing (no modal needed) + preserving pending edits across panel/focus switches
        var noteBox = Children(workspace).OfType<RichTextBox>().Single(t => t.Parent is RichNoteEditor);
        noteBox.Focus();
        noteBox.Text = "Česká poznámka";
        workspace.ToggleInspectorPanel();
        workspace.ToggleInspectorPanel();
        var doneCombo = Children(workspace).OfType<ComboBox>().Single(c => c.AccessibleName == "Zaškrtávátko");
        doneCombo.SelectedIndex = 2;
        typeof(ComboBox).GetMethod("OnSelectionChangeCommitted",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(doneCombo, [EventArgs.Empty]);
        Check(workspace.Document.Nodes.Single() is { Note: "Česká poznámka", Done: true });

        // Inline non-blocking search across sheets (UX-E01)
        Key(Keys.Control | Keys.F);
        var searchBox = Children(workspace).OfType<TextBox>().Single(t => t.AccessibleName == "Hledaný text");
        searchBox.Text = "pátek";
        Application.DoEvents();
        Check(workspace.Document.SheetId == content.SheetId);
        Key(Keys.Escape);

        // Relation selection, context inspector, reverse and delete (UX-E04)
        var relMap = content.ToggleRelation(content.Nodes[1].Id, content.Nodes[4].Id);
        relMap = relMap with { Relations = relMap.Relations.Select((r, i) => i == relMap.Relations.Length - 1
            ? r with { Label = "Důležitý vztah", Color = 0x286897, Thickness = 4, Stroke = Stroke.Dotted, Arrows = ArrowEnds.Both } : r).ToArray() };
        workspace.LoadMap(relMap, null, false);
        var relScene = new Geometry(relMap);
        var rel = relMap.Relations.Last();
        Check(relScene.TryRelationCurve(rel, out var rp0, out var rp1, out var rp2));
        Check(relScene.TryRelationLabel(rel, out var relationLabelBounds) && relScene.Bounds.Contains(relationLabelBounds));
        var midCurve = new SkiaSharp.SKPoint(0.25f * rp0.X + 0.5f * rp1.X + 0.25f * rp2.X,
            0.25f * rp0.Y + 0.5f * rp1.Y + 0.25f * rp2.Y);
        Check(relScene.HitRelation(relMap, midCurve, 8f) == rel);
        typeof(Workspace).GetMethod("SelectRelation",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(workspace, [rel]);
        Application.DoEvents();
        Capture(form, Path.Combine(folder, "RelationContext.png"));
        var relationText = Children(workspace).OfType<TextBox>().Single(t => t.AccessibleName == "Popisek");
        relationText.Focus();
        relationText.Text = "Upravený vztah";
        workspace.WriteDraft();
        Check(MapFile.Read(calloutRecovery, out _, true).Map.Relations.Last().Label == "Upravený vztah");
        Check(workspace.Document.Relations.Contains(rel));
        workspace.CommitInspectorContent();
        rel = rel with { Label = "Upravený vztah" };
        Check(workspace.Document.Relations.Contains(rel));
        Children(workspace).OfType<Button>().Single(b => b.Text == "Prohodit směr").PerformClick();
        Check(workspace.Document.Relations.Contains(rel with { From = rel.To, To = rel.From }));

        // Canvas context (0 nodes selected) showing Structure & Theme visual galleries in Dark mode
        form.SetTheme(HubTheme.Dark);
        typeof(Workspace).GetMethod("SelectNodes",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(workspace, [Array.Empty<Guid>()]);
        Application.DoEvents();
        Capture(form, Path.Combine(folder, "CanvasContext.png"));

        // Visual theme gallery + saving and deleting custom theme without damaging existing/open document
        Children(workspace).OfType<Button>().Single(b => b.AccessibleName == "Motiv Lesní").PerformClick();
        Check(workspace.Document.Theme == MapTheme.Forest);
        var store = new ManagedMaps(new HubPaths(root).ModuleDirectory(MastermindModule.Id));
        var customTheme = MapTheme.Forest with { Background = 0xe8f3ea };
        workspace.LoadMap(customTheme.Apply(workspace.Document), null, false);
        string customSavedPath = Path.Combine(folder, "CustomThemeDoc.mmind");
        MapFile.Write(customSavedPath, workspace.Document, MapFile.Revision(customSavedPath));
        var lib = store.ReadLibrary();
        store.WriteLibrary(lib with { Themes = [new NamedTheme("Můj les", customTheme)] });
        // Delete custom theme from library: open and saved documents must stay untouched!
        store.WriteLibrary(store.ReadLibrary() with { Themes = [] });
        Check(store.ReadLibrary().Themes.Length == 0);
        Check(workspace.Document.Background == 0xe8f3ea && workspace.Document.Theme == customTheme);
        var rereadCustom = MapFile.Read(customSavedPath, out _).Map;
        Check(rereadCustom.Background == 0xe8f3ea && rereadCustom.Theme == customTheme);

        // Focus mode: hides toolbar and panels, Esc restores exact previous panel layout
        workspace.ToggleFocusMode();
        Application.DoEvents();
        Capture(form, Path.Combine(folder, "FocusMode.png"));
        // Escape postupně schová plovoucí paletu a hledání (po něm se paleta vrátí), teprve potom ukončí soustředění.
        var toolbar = Children(workspace).Single(c => c.AccessibleName == "Nástrojová lišta Mastermindu");
        for (int i = 0; i < 5 && !toolbar.Visible; i++) Key(Keys.Escape);
        Application.DoEvents();
        Check(toolbar.Visible && workspace.CurrentLayoutPreferences.InspectorOpen);

        // Workspace layout persistence across restart (workspace.json) + corrupted file protection
        workspace.ToggleLibraryPanel();
        workspace.SetGridVisible(false);
        var moduleDir = new HubPaths(root).ModuleDirectory(MastermindModule.Id);
        string layoutFile = Path.Combine(moduleDir, WorkspaceLayoutStore.FileName);
        Check(File.Exists(layoutFile));
        var library = store.ReadLibrary().Remember(sample);
        store.WriteLibrary(library.Change(library.Maps.Single() with { Group = "Výlety", Favorite = true }));
        using (var reopened = new Workspace(moduleDir))
        using (var preview = new Form { ClientSize = new(1150, 710) })
        {
            preview.Controls.Add(reopened);
            preview.Show();
            reopened.Theme(false);
            Check(!reopened.CurrentLayoutPreferences.LibraryOpen && !reopened.CurrentLayoutPreferences.ShowGrid);
            reopened.ToggleLibraryPanel();
            var list = Children(reopened).OfType<ListBox>().Single(l => l.Items.Count > 0 && l.Items[0] is LibraryEntry);
            Check(list.Items.Count == 1 && list.Items[0] is LibraryEntry { Group: "Výlety", Favorite: true } entry
                && entry.Path == sample);
            reopened.BeginInvoke(() =>
            {
                var modal = Application.OpenForms.Cast<Form>().Single(f => f.Text == "Knihovna map");
                var groups = Children(modal).OfType<ListBox>().Single();
                groups.SelectedIndex = groups.Items.Cast<object>().ToList().FindIndex(i => i.ToString() == "Výlety (1)");
                Check(Children(modal).OfType<MapBrowser>().Single().Cards.Count == 1);
                using var shot = new Bitmap(modal.Width, modal.Height);
                modal.DrawToBitmap(shot, new(Point.Empty, shot.Size));
                shot.Save(Path.Combine(folder, "Knihovna.png"));
                ((Button)modal.AcceptButton!).PerformClick();
            });
            Children(reopened).OfType<Button>().Single(b => b.Text == "Správa knihovny…").PerformClick();
            Check(reopened.Document.Nodes.Length == 21);
            preview.Close();
        }
        // Corrupted workspace.json must fall back to defaults without overwriting the file
        string corruptDir = Path.Combine(root, "corrupt-layout");
        Directory.CreateDirectory(corruptDir);
        string corruptFile = Path.Combine(corruptDir, WorkspaceLayoutStore.FileName);
        File.WriteAllText(corruptFile, "{ not valid json");
        var corruptStore = new WorkspaceLayoutStore(corruptDir);
        var corruptLoad = corruptStore.Load();
        Check(corruptLoad.Error != null && !corruptLoad.CanSave && corruptLoad.Layout == WorkspaceLayout.Default);
        Check(!corruptStore.Save(WorkspaceLayout.Default with { ShowGrid = false }, out _));
        Check(File.ReadAllText(corruptFile) == "{ not valid json");

        var template = MapTemplates.Plan();
        Check(template.Nodes.Length == 5 && template.Nodes[0].Text == "Plán projektu");
        string themed = Path.Combine(folder, "Projekt.mmind");
        MapFile.Write(themed, template, MapFile.Revision(themed));
        var themeRoundTrip = MapFile.Read(themed, out _).Map;
        Check(themeRoundTrip.Theme == MapTheme.Forest
            && themeRoundTrip.Add(themeRoundTrip.RootId, default, out _).Nodes[^1].Style == MapTheme.Forest.Main);
        Capture(form, Path.Combine(folder, "Editor-MMUX.png"));

        // Inline editing must survive toggling panels & Focus Mode without losing uncommitted text
        workspace.LoadMap(Geometry.Switch(map, Structure.Free), null, false);
        var surface = Children(workspace).Single(c => c.AccessibleName == "Plátno mapy");
        form.Activate();
        Application.DoEvents();
        Check(surface.Focus());
        Key(Keys.Tab);
        var field = surface.Controls.OfType<TextBox>().Single();
        field.Text = "Žďár nad Sázavou";
        Key(Keys.Control | Keys.I);
        Key(Keys.F11);
        Key(Keys.F11);
        Key(Keys.Control | Keys.I);
        Check(surface.Controls.OfType<TextBox>().Single().Text == "Žďár nad Sázavou");
        Key(Keys.Enter);
        Check(workspace.Document.Nodes.Last().Text == "Žďár nad Sázavou");
        Key(Keys.Control | Keys.A);
        var size = Children(workspace).OfType<NumericUpDown>().Single(n => n.AccessibleName == "Velikost");
        size.Value = 29;
        bool Sized(int value) => StyleResolver.ResolveSheet(workspace.Document.Active).Values.All(s => s.Size == value);
        Check(Sized(29));
        Check(module.TryFreezeForRestore() == null);
        Key(Keys.Control | Keys.Z);
        Check(!Sized(29) && workspace.Document.Nodes[0].Style.Size == 24);
        Key(Keys.Control | Keys.Y);
        var copy = Path.Combine(new HubPaths(root).ModuleDirectory("Mastermind"),"recovery.mmind");
        Directory.CreateDirectory(copy);
        workspace.WriteDraft();
        Directory.Delete(copy);
        var until = Environment.TickCount64 + 7500;
        while (!File.Exists(copy) && Environment.TickCount64 < until) { Application.DoEvents(); Thread.Sleep(25); }
        Check(MapFile.Read(copy, out _, true).Map.Nodes.SequenceEqual(workspace.Document.Nodes));
        Key(Keys.Control | Keys.Z);
        Key(Keys.Control | Keys.Z);
        Check(workspace.Document.Nodes.Last().Text == "Nové téma");
        Key(Keys.Control | Keys.Z);
        Check(!File.Exists(copy) && workspace.Document.Nodes.Length == 21);
        using (var freeze = module.TryFreezeForRestore())
        {
            Check(freeze != null && !workspace.Enabled);
        }
        Check(workspace.Enabled);
        form.Size = form.MinimumSize;
        form.SetTheme(HubTheme.Dark);
        Application.DoEvents();
        Capture(form, Path.Combine(folder, "Minimum.png"));
        form.SetTheme(HubTheme.Light);
        Application.DoEvents();
        Capture(form, Path.Combine(folder, "Minimum-Light.png"));
        form.Close();
        Application.DoEvents();
        Check(form.IsDisposed);
    }

    public static void Model()
    {
        var map = Sample(25);
        var siblings = map.Nodes.Where(n => n.ParentId == map.Nodes[1].Id).OrderBy(n => n.Order).ToArray();
        var boundary = new GraphicObject(Guid.NewGuid(), GraphicKind.Boundary, [siblings[0].Id, siblings[1].Id]);
        var summary = new GraphicObject(Guid.NewGuid(), GraphicKind.Summary, [siblings[0].Id, siblings[1].Id]);
        var callout = new GraphicObject(Guid.NewGuid(), GraphicKind.Callout, [siblings[0].Id]);
        var decorated = map with { Graphics = [boundary, summary, callout] };
        decorated.Validate();
        var copySource = decorated.ToggleRelation(siblings[0].Id, siblings[1].Id);
        var fragment = ClipboardContent.Copy(copySource, [map.Nodes[1].Id, siblings[0].Id]);
        Check(fragment.Nodes.Length == copySource.Branches([map.Nodes[1].Id]).Count + 1);
        var clipBytes = MapFile.ClipboardBytes(fragment);
        using var clipStream = new MemoryStream(clipBytes, false);
        var clipRead = MapFile.Read(clipStream).Map;
        var destination = Map.New();
        var pasted = ClipboardContent.Paste(destination, clipRead, destination.RootId, out var pastedTops);
        Check(pastedTops.Length == 1 && pasted.Graphics.Length == 3 && pasted.Relations.Length == 1);
        Check(!pasted.Nodes.Skip(1).Any(n => copySource.Nodes.Any(old => old.Id == n.Id)));
        pasted.Validate();
        var duplicated = ClipboardContent.Duplicate(copySource, [map.Nodes[1].Id, siblings[0].Id], out var duplicatedTops);
        Check(duplicatedTops.Length == 1 && duplicated.Graphics.Length == 6 && duplicated.Relations.Length == 2);
        var duplicateHistory = new History(copySource);
        duplicateHistory.Apply(duplicated);
        duplicateHistory.Undo();
        Check(ReferenceEquals(duplicateHistory.Current, copySource));
        Reject(() => ClipboardContent.Duplicate(copySource, [copySource.RootId], out _));
        var cutHistory = new History(copySource);
        Reject(() => cutHistory.Apply(ClipboardContent.Cut(copySource, [map.Nodes[1].Id], _ => false)));
        Check(ReferenceEquals(cutHistory.Current, copySource) && !cutHistory.CanUndo);
        var cut = ClipboardContent.Cut(copySource, [map.Nodes[1].Id], _ => true);
        Check(!cut.Nodes.Any(n => n.Id == map.Nodes[1].Id));
        var reordered = map.Change([map.Nodes[1].Id], n => n with { Text = "první" })
            .Change([map.Nodes[2].Id], n => n with { Text = "druhé" });
        reordered = reordered with { Nodes = reordered.Nodes.Reverse().ToArray() };
        var reorderedFragment = ClipboardContent.Copy(reordered, [map.Nodes[1].Id, map.Nodes[2].Id]);
        var orderResult = ClipboardContent.Paste(destination, reorderedFragment, destination.RootId, out _);
        Check(orderResult.Nodes.Where(n => n.ParentId == destination.RootId).OrderBy(n => n.Order)
            .Select(n => n.Text).SequenceEqual(["první", "druhé"]));
        Reject(() => (decorated with { Graphics = [summary with { Members = [siblings[0].Id, siblings[2].Id] }] }).Validate());
        Reject(() => (decorated with { Graphics = [callout with { Members = [Guid.NewGuid()] }] }).Validate());
        Reject(() => (decorated with { Graphics = [boundary, boundary] }).Validate());
        var graphicHistory = new History(decorated);
        graphicHistory.Apply(decorated.Delete([siblings[0].Id]));
        Check(graphicHistory.Current.Graphics.Length == 1 && graphicHistory.Current.Graphics[0].Members.SequenceEqual([siblings[1].Id]));
        graphicHistory.Undo();
        Check(graphicHistory.Current.Graphics.Length == 3);
        var otherSheet = decorated.AddSheet("Other");
        Check(otherSheet.Graphics.Length == 0 && otherSheet.OpenSheet(decorated.SheetId).Graphics.Length == 3);
        var rootSummary = new GraphicObject(Guid.NewGuid(), GraphicKind.Summary, [map.Nodes[1].Id, map.Nodes[2].Id]);
        var tree = map with { Layout = Structure.Tree, Graphics = [rootSummary] };
        tree.Validate();
        var mindWithSummary = Geometry.Switch(tree, Structure.Mind);
        Check(mindWithSummary.Graphics.Length == 1);
        mindWithSummary.Validate();
        var mindScene = new Geometry(mindWithSummary);
        Check((mindScene.Boxes[rootSummary.Members[0]].Center.X > mindScene.Boxes[map.RootId].Center.X) ==
            (mindScene.Boxes[rootSummary.Members[1]].Center.X > mindScene.Boxes[map.RootId].Center.X));
        var copiedRootGroup = ClipboardContent.Copy(tree, rootSummary.Members);
        var mindTarget = Map.New();
        var pastedRootGroup = ClipboardContent.Paste(mindTarget, copiedRootGroup, mindTarget.RootId, out _);
        Check(pastedRootGroup.Graphics.Length == 1);
        pastedRootGroup.Validate();

        // MM-GO-01: Nested & overlapping boundaries + fill pass-through vs border/title hit-testing
        var outerBoundary = new GraphicObject(Guid.NewGuid(), GraphicKind.Boundary, [map.Nodes[1].Id, siblings[0].Id, siblings[1].Id])
        {
            Text = "Nadřazená oblast",
            Style = new Style { Opacity = 20, Stroke = Stroke.Dashed, Shape = Shape.Rectangle }
        };
        var innerBoundary = new GraphicObject(Guid.NewGuid(), GraphicKind.Boundary, [siblings[0].Id, siblings[1].Id])
        {
            Text = "Vnořená oblast",
            Style = new Style { Opacity = 25, Stroke = Stroke.Dotted, Shape = Shape.Rounded }
        };
        var nestedMap = map with { Layout = Structure.Tree, Graphics = [outerBoundary, innerBoundary] };
        nestedMap.Validate();
        var nestedScene = new Geometry(nestedMap);
        var outerVisual = nestedScene.GraphicVisuals[outerBoundary.Id];
        var innerVisual = nestedScene.GraphicVisuals[innerBoundary.Id];
        Check(!outerVisual.TitleBounds.IntersectsWith(innerVisual.TitleBounds));
        Check(nestedScene.HitGraphic(new(outerVisual.Bounds.Left, outerVisual.Bounds.MidY), true, 6f) == outerBoundary.Id);
        Check(nestedScene.HitGraphic(new(outerVisual.TitleBounds.MidX, outerVisual.TitleBounds.MidY), true, 6f) == outerBoundary.Id);
        // Nested boundary titles also remain separated when Mind Map places the branch to the left
        var nestedMindScene = new Geometry(Geometry.Switch(nestedMap, Structure.Mind));
        Check(!nestedMindScene.GraphicVisuals[outerBoundary.Id].TitleBounds.IntersectsWith(
            nestedMindScene.GraphicVisuals[innerBoundary.Id].TitleBounds));
        // Empty interior inside boundary (away from outline & title) must not capture hits
        var innerCenter = new SkiaSharp.SKPoint(outerVisual.Bounds.MidX, outerVisual.Bounds.MidY);
        if (!SkiaSharp.SKRect.Inflate(nestedScene.GraphicVisuals[innerBoundary.Id].Bounds, 6f, 6f).Contains(innerCenter))
            Check(nestedScene.HitGraphic(innerCenter, true, 6f) == null);

        // MM-GO-02: Summary over non-leaf siblings clears visible descendants across Mind, Tree, and Organization
        var parentSiblings = map.Nodes.Where(n => n.ParentId == map.RootId).OrderBy(n => n.Order).Take(2).ToArray();
        var branchSummary = new GraphicObject(Guid.NewGuid(), GraphicKind.Summary, parentSiblings.Select(n => n.Id).ToArray()) { Text = "Souhrn větví" };
        foreach (var layoutMode in new[] { Structure.Tree, Structure.Organization, Structure.Mind })
        {
            var layoutMap = Geometry.Switch(map with { Layout = Structure.Tree, Graphics = [branchSummary] }, layoutMode);
            layoutMap.Validate();
            var layoutScene = new Geometry(layoutMap);
            var sumBounds = layoutScene.GraphicVisuals[branchSummary.Id].Bounds;
            Check(!layoutScene.Boxes.Values.Any(b => b.Bounds.IntersectsWith(sumBounds)));
        }

        // Deleting 1 member from a 3-member root Summary in Mind Map preserves the 2-member Summary on one side
        var threeRoot = map.Nodes.Where(n => n.ParentId == map.RootId).OrderBy(n => n.Order).Take(3).Select(n => n.Id).ToArray();
        var threeSummary = new GraphicObject(Guid.NewGuid(), GraphicKind.Summary, threeRoot) { Text = "Tři větve" };
        var mindThree = Geometry.Switch(map with { Layout = Structure.Tree, Graphics = [threeSummary] }, Structure.Mind);
        var afterOneDeleted = mindThree.Delete([threeRoot[1]]);
        Check(afterOneDeleted.Graphics.Length == 1 && afterOneDeleted.Graphics[0].Members.SequenceEqual([threeRoot[0], threeRoot[2]]));
        afterOneDeleted.Validate();
        // Reparenting one of the remaining members invalidates and removes Summary in one Undo step
        var reparentHistory = new History(afterOneDeleted);
        var fourthRoot = map.Nodes.Where(n => n.ParentId == map.RootId).OrderBy(n => n.Order).ElementAt(3).Id;
        reparentHistory.Apply(afterOneDeleted.Attach([threeRoot[0]], fourthRoot));
        Check(reparentHistory.Current.Graphics.Length == 0);
        reparentHistory.Undo();
        Check(reparentHistory.Current.Graphics.Length == 1);

        // Folding hides Boundary (0 visible), Summary (<2 visible), and Callout while preserving membership
        var folded = decorated.Change([map.Nodes[1].Id], n => n with { Folded = true });
        Check(folded.Graphics.Length == 3);
        var foldedScene = new Geometry(folded);
        Check(foldedScene.GraphicVisuals.Count == 0);
        var unfoldedScene = new Geometry(folded.Change([map.Nodes[1].Id], n => n with { Folded = false }));
        Check(unfoldedScene.GraphicVisuals.Count == 3);

        // MM-GO-03: Multiple callouts on the same node avoid overlap and delete atomically with source node
        var c1 = new GraphicObject(Guid.NewGuid(), GraphicKind.Callout, [siblings[0].Id]) { Text = "První komentář" };
        c1 = c1 with { Offset = Geometry.DefaultCalloutOffset(map, siblings[0].Id, c1) };
        var withC1 = map with { Graphics = [c1] };
        var c2 = new GraphicObject(Guid.NewGuid(), GraphicKind.Callout, [siblings[0].Id]) { Text = "Druhý komentář" };
        c2 = c2 with { Offset = Geometry.DefaultCalloutOffset(withC1, siblings[0].Id, c2) };
        var withTwoCallouts = withC1 with { Graphics = [c1, c2] };
        var twoCalloutsScene = new Geometry(withTwoCallouts);
        Check(!twoCalloutsScene.GraphicVisuals[c1.Id].Bounds.IntersectsWith(twoCalloutsScene.GraphicVisuals[c2.Id].Bounds));
        var calloutDelHistory = new History(withTwoCallouts);
        calloutDelHistory.Apply(withTwoCallouts.Delete([siblings[0].Id]));
        Check(calloutDelHistory.Current.Graphics.Length == 0);
        calloutDelHistory.Undo();
        Check(calloutDelHistory.Current.Graphics.Length == 2);

        // MM-GO-04: All 4 ArrowEnds variants + ReverseRelation preserves style & label
        foreach (var arrow in Enum.GetValues<ArrowEnds>())
        {
            var rMap = map.ToggleRelation(siblings[0].Id, siblings[1].Id);
            var styledRel = rMap.Relations[0] with { Label = "Vazba", Color = 0x1155aa, Thickness = 5, Stroke = Stroke.Dotted, Arrows = arrow };
            rMap = rMap with { Relations = [styledRel] };
            rMap.Validate();
            var reversedMap = rMap.ReverseRelation(styledRel);
            var rev = reversedMap.Relations[0];
            Check(rev.From == styledRel.To && rev.To == styledRel.From && rev.Label == "Vazba"
                && rev.Color == 0x1155aa && rev.Thickness == 5 && rev.Stroke == Stroke.Dotted && rev.Arrows == arrow);
        }

        // MM-GO-06: Mixed-branch selection containing a Summary + unrelated branch copies and pastes without error
        var otherBranchChild = map.Nodes.First(n => n.ParentId == map.Nodes[2].Id).Id;
        var mixedCopy = ClipboardContent.Copy(decorated, [siblings[0].Id, otherBranchChild, siblings[1].Id]);
        Check(mixedCopy.Graphics.Any(g => g.Kind == GraphicKind.Summary));
        var mixedPasted = ClipboardContent.Paste(destination, mixedCopy, destination.RootId, out var mixedTops);
        Check(mixedTops.Length == 3 && mixedPasted.Graphics.Any(g => g.Kind == GraphicKind.Summary));
        // Partial selection of boundary members excludes the boundary (no dangling references)
        var partialCopy = ClipboardContent.Copy(decorated, [siblings[0].Id]);
        Check(partialCopy.Graphics.All(g => g.Kind == GraphicKind.Callout));

        var a = map.Nodes[1].Id;
        var b = map.Nodes[5].Id;
        Reject(() => map.Attach([a], b));
        Reject(() => map.Change([a], n => n with { ParentId = b, Order = 99 }).Validate());
        Reject(() => map.Change([b], n => n with { ParentId = Guid.NewGuid() }).Validate());
        var h = new History(map);
        h.Apply(map.Move([a, b], 12, 13).Attach([a,b], map.Nodes[2].Id));
        Check(h.Current.Nodes[5].ParentId == a && h.Current.Nodes[1].ParentId == map.Nodes[2].Id);
        h.Apply(h.Current.Delete([a]));
        Check(h.Dirty && !h.Current.Nodes.Any(n => n.Id == b));
        h.Undo();
        h.Undo();
        Check(!h.Dirty && h.Current == map);
        h.Redo();
        Check(h.Dirty && h.Current.Nodes.Length == 25);
    }
}
