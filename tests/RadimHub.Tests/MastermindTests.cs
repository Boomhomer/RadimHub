using RadimHub.Mastermind;

internal static class MastermindTests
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
            Check(history.Current.Layout == Structure.Organization);
            history.Redo();
            var free = history.Current.Move(ids, 70, 20);
            Check(Geometry.Switch(free with { Layout = Structure.Tree }, Structure.Free).Nodes.SequenceEqual(free.Nodes));
            Check(new Geometry(free.Change([map.RootId], n => n with { Folded = true })).Boxes.Count == 1);
        }
        var view = new Viewport();
        view.Pan(-35, 40);
        var p = new Point(85, 100);
        var anchor = view.World(p);
        view.Zoom(p, 2);
        Check(anchor == view.World(p));
    }

    public static void Storage()
    {
        string dir = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N"))).FullName;
        string path = Path.Combine(dir, "Žluťoučký.mmind");
        string copy = Path.Combine(dir, "recovery.mmind");
        var map = Sample(200);
        var source = MapFile.Write(path, map, null);
        Check(new FileInfo(path).Length < 10000000);
        var doc = MapFile.Read(path, out var actual);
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

    public static void Model()
    {
        var map = Sample(25);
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
