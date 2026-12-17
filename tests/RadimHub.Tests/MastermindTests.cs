using RadimHub.Mastermind;
using RadimHub.Core;
using RadimHub.Contracts;
using RadimHub.Shell;
using RadimHub.Shell.UI;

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
            Check(history.Current.Layout == Structure.Organization);
            history.Redo();
            var free = history.Current.Move(ids, 70, 20);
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
        foreach (var mode in Enum.GetValues<Structure>())
        {
            form.SetTheme((int)mode % 2 == 0 ? HubTheme.Light : HubTheme.Dark);
            var next = Geometry.Switch(map, mode);
            if (mode == Structure.Free)
                next = next.Move([next.Nodes[1].Id], 65, -65).Move([next.Nodes[4].Id], -100, 100);
            workspace.LoadMap(next, null, false);
            Application.DoEvents();
            Check(workspace.Visible && form.ActiveModuleId == "Mastermind");
            form.Refresh();
            using var image = new Bitmap(form.ClientSize.Width, form.ClientSize.Height);
            using (var graphics = Graphics.FromImage(image))
            {
                var dc = graphics.GetHdc();
                try { Check(PrintWindow(form.Handle,dc,3)); }
                finally { graphics.ReleaseHdc(dc); }
            }
            image.Save(Path.Combine(folder, mode + ".png"));
        }
        static IEnumerable<Control> Children(Control parent) =>
            parent.Controls.Cast<Control>().SelectMany(c => Children(c).Prepend(c));
        workspace.LoadMap(content.AddSheet("Harmonogram").OpenSheet(content.SheetId), null, false);
        var toolstrip = Children(workspace).OfType<ToolStrip>().Single(t => t.Items.OfType<ToolStripDropDownButton>()
            .Any(b => b.Text == "List"));
        var sheets = toolstrip.Items.OfType<ToolStripDropDownButton>().Single(b => b.Text == "List");
        sheets.ShowDropDown();
        sheets.DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Text == "Harmonogram").PerformClick();
        sheets.HideDropDown();
        Check(workspace.Document.Name == "Harmonogram");
        var editContent = Children(workspace).OfType<Button>().Single(b => b.Text == "Obsah tématu…");
        workspace.BeginInvoke(() =>
        {
            var modal = Application.OpenForms.Cast<Form>().Single(f => f.Text == "Obsah tématu");
            Children(modal).OfType<TextBox>().Single(t => t.AccessibleName == "Poznámka").Text = "Česká poznámka";
            Children(modal).OfType<ComboBox>().Single(c => c.AccessibleName == "Zaškrtávátko").SelectedIndex = 2;
            using var shot = new Bitmap(modal.Width, modal.Height);
            modal.DrawToBitmap(shot, new(Point.Empty, shot.Size));
            shot.Save(Path.Combine(folder, "Obsah.png"));
            ((Button)modal.AcceptButton!).PerformClick();
        });
        editContent.PerformClick();
        Check(workspace.Document.Nodes.Single() is { Note: "Česká poznámka", Done: true });
        workspace.BeginInvoke(() =>
        {
            var modal = Application.OpenForms.Cast<Form>().Single(f => f.Text == "Hledat v mapě");
            Children(modal).OfType<TextBox>().Single().Text = "pátek";
            ((Button)modal.AcceptButton!).PerformClick();
        });
        toolstrip.Items.OfType<ToolStripButton>().Single(b => b.Text == "Hledat").PerformClick();
        Check(workspace.Document.SheetId == content.SheetId);
        var themes = toolstrip.Items.OfType<ToolStripDropDownButton>().Single(b => b.Text == "Motiv");
        themes.ShowDropDown();
        themes.DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Text == "Lesní").PerformClick();
        themes.HideDropDown();
        Check(workspace.Document.Theme == MapTheme.Forest);
        themes.ShowDropDown();
        workspace.BeginInvoke(() =>
        {
            var modal = Application.OpenForms.Cast<Form>().Single(f => f.Text == "Vlastní motiv");
            Children(modal).OfType<TextBox>().Single().Text = "Můj les";
            ((Button)modal.AcceptButton!).PerformClick();
        });
        themes.DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Text == "Uložit vlastní motiv…").PerformClick();
        themes.HideDropDown();
        var store = new ManagedMaps(new HubPaths(root).ModuleDirectory(MastermindModule.Id));
        var library = store.ReadLibrary();
        Check(library.Themes.Single().Theme == MapTheme.Forest);
        library = library.Remember(sample);
        store.WriteLibrary(library.Change(library.Maps.Single() with { Group = "Výlety", Favorite = true }));
        using (var reopened = new Workspace(new HubPaths(root).ModuleDirectory(MastermindModule.Id)))
        using (var preview = new Form { ClientSize = new(1150, 710) })
        {
            preview.Controls.Add(reopened);
            preview.Show();
            reopened.Theme(false);
            var list = Children(reopened).OfType<ListBox>().Single();
            Check(list.Items.Count == 1 && list.Items[0] is LibraryEntry { Group: "Výlety", Favorite: true } entry
                && entry.Path == sample);
            reopened.BeginInvoke(() =>
            {
                var modal = Application.OpenForms.Cast<Form>().Single(f => f.Text == "Knihovna map");
                Children(modal).OfType<TextBox>().Single().Text = "horách";
                Children(modal).OfType<ComboBox>().Single().SelectedIndex = 2;
                Check(Children(modal).OfType<ListBox>().Single().Items.Count == 1);
                using var shot = new Bitmap(modal.Width, modal.Height);
                modal.DrawToBitmap(shot, new(Point.Empty, shot.Size));
                shot.Save(Path.Combine(folder, "Knihovna.png"));
                ((Button)modal.AcceptButton!).PerformClick();
            });
            Children(reopened).OfType<Button>().Single(b => b.Text == "Knihovna…").PerformClick();
            Check(reopened.Document.Nodes.Length == 21);
            preview.Close();
        }
        var template = MapTemplates.Plan();
        Check(template.Nodes.Length == 5 && template.Nodes[0].Text == "Plán projektu");
        string themed = Path.Combine(folder, "Projekt.mmind");
        MapFile.Write(themed, template, MapFile.Revision(themed));
        var themeRoundTrip = MapFile.Read(themed, out _).Map;
        Check(themeRoundTrip.Theme == MapTheme.Forest
            && themeRoundTrip.Add(themeRoundTrip.RootId, default, out _).Nodes[^1].Style == MapTheme.Forest.Main);
        form.Refresh();
        using (var shot = new Bitmap(form.ClientSize.Width, form.ClientSize.Height))
        using (var graphics = Graphics.FromImage(shot))
        {
            var dc = graphics.GetHdc();
            try { Check(PrintWindow(form.Handle, dc, 3)); }
            finally { graphics.ReleaseHdc(dc); }
            shot.Save(Path.Combine(folder, "Editor-MM02.png"));
        }
        workspace.LoadMap(Geometry.Switch(map, Structure.Free), null, false);
        var surface = Children(workspace).Single(c => c.AccessibleName == "Plátno mapy");
        form.Activate();
        Application.DoEvents();
        Check(surface.Focus());
        void Key(Keys key)
        {
            var method = typeof(Workspace).GetMethod("ProcessCmdKey",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            Check((bool)method.Invoke(workspace, [new Message(), key])!);
        }
        Key(Keys.Tab);
        var field = surface.Controls.OfType<TextBox>().Single();
        field.Text = "Žďár nad Sázavou";
        Key(Keys.Enter);
        Check(workspace.Document.Nodes.Last().Text == "Žďár nad Sázavou");
        Key(Keys.Control | Keys.A);
        var size = Children(workspace).OfType<NumericUpDown>().Single(n => n.AccessibleName == "Velikost");
        size.Value = 29;
        Check(workspace.Document.Nodes.All(n => n.Style.Size == 29));
        Check(module.TryFreezeForRestore() == null);
        Key(Keys.Control | Keys.Z);
        Check(workspace.Document.Nodes[0].Style.Size == 24);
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
        Application.DoEvents();
        form.Refresh();
        using (var shot = new Bitmap(form.ClientSize.Width, form.ClientSize.Height))
        using (var graphics = Graphics.FromImage(shot))
        {
            var dc = graphics.GetHdc();
            try { Check(PrintWindow(form.Handle, dc, 3)); }
            finally { graphics.ReleaseHdc(dc); }
            shot.Save(Path.Combine(folder, "Minimum.png"));
        }
        form.Close();
        Application.DoEvents();
        Check(form.IsDisposed);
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
