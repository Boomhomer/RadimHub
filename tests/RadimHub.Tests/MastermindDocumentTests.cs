using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using RadimHub.Mastermind;

/// <summary>Mastermind 0.7.0: více otevřených map, zotavení, knihovna, archiv, koš a hledání.</summary>
internal static class MastermindDocumentTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    private static void Check(bool ok, [CallerArgumentExpression(nameof(ok))] string? what = null)
    {
        if (!ok) throw new InvalidOperationException("MM-DM: " + what);
    }

    private static void Reject(Action action, [CallerArgumentExpression(nameof(action))] string? what = null)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("MM-DM přijalo neplatná data: " + what);
    }

    private static void InFolder(Action<string> test)
    {
        string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "rh-mmdm-" + Guid.NewGuid().ToString("N"))).FullName;
        try { test(root); }
        finally
        {
            Workspace.Prompt = null;
            Directory.Delete(root, true);
        }
    }

    private static Form Host(string directory, out Workspace workspace, Size? size = null, bool dark = false, bool show = false)
    {
        var form = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ShowInTaskbar = false,
            Location = new(show ? 0 : -32000, show ? 0 : -32000), ClientSize = size ?? new(1280, 860) };
        workspace = new Workspace(directory);
        form.Controls.Add(workspace);
        form.CreateControl();
        workspace.Theme(dark);
        if (show) form.Show();
        form.PerformLayout();
        Application.DoEvents();
        return form;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);

    private static void Wheel(Control control, int delta)
    {
        SendMessage(control.Handle, 0x020A, delta << 16, 0);
        Application.DoEvents();
    }

    private static void DoubleClick(Control control)
    {
        const int Down = 0x0201, Up = 0x0202, Double = 0x0203;
        nint at = control.Height / 2 << 16 | control.Width / 2;
        foreach (int message in new[] { Down, Up, Double, Up }) SendMessage(control.Handle, message, message == Up ? 0 : 1, at);
        Application.DoEvents();
    }

    private static Map Topics(string root, int count)
    {
        var map = Map.New();
        map = map.Change([map.RootId], n => n with { Text = root });
        for (int i = 1; i < count; i++)
            map = map.Add(map.Nodes[(i - 1) / 5].Id, default, out var id).Change([id], n => n with { Text = $"{root} {i}" });
        return map;
    }

    private static void Edit(Workspace w, string text) =>
        w.ApplyForTest(w.Document.Change([w.Document.RootId], n => n with { Text = text }));

    private static string Root(Map map) => map.Nodes.First(n => n.Id == map.RootId).Text;
    private static bool Save(Workspace w) => (bool)typeof(Workspace).GetMethod("Save", Hidden)!.Invoke(w, [false])!;
    private static void Key(Workspace w, Keys key)
    {
        var message = new Message();
        typeof(Workspace).GetMethod("ProcessCmdKey", Hidden)!.Invoke(w, [message, key]);
    }

    private static IEnumerable<Control> Children(Control parent) =>
        parent.Controls.Cast<Control>().SelectMany(c => Children(c).Prepend(c));

    private static void Answers(params DialogResult[] answers)
    {
        var queue = new Queue<DialogResult>(answers);
        Workspace.Prompt = (message, buttons) => queue.TryDequeue(out var next) ? next
            : throw new InvalidOperationException("MM-DM: neočekávaný dotaz: " + message);
    }

    /// <summary>Povolí jen oznámení s tlačítkem OK a spočítá je.</summary>
    private static List<string> Notices()
    {
        var messages = new List<string>();
        Workspace.Prompt = (message, buttons) =>
        {
            if (buttons != MessageBoxButtons.OK) throw new InvalidOperationException("MM-DM: neočekávaný dotaz: " + message);
            messages.Add(message);
            return DialogResult.OK;
        };
        return messages;
    }

    private static void Wait(Func<bool> done, int milliseconds = 20000)
    {
        long until = Environment.TickCount64 + milliseconds;
        while (!done())
        {
            if (Environment.TickCount64 > until) throw new TimeoutException("MM-DM: vypršel čas čekání");
            Application.DoEvents();
            Thread.Sleep(10);
        }
    }

    public static void Sessions() => InFolder(root =>
    {
        string data = Path.Combine(root, "data"), a = Path.Combine(root, "Prvni.mmind"), b = Path.Combine(root, "Druha.mmind");
        MapFile.Write(a, Topics("První", 12), null);
        var big = Topics("Druhá", 200).AddSheet("Další list");
        MapFile.Write(b, big, null);
        var notices = Notices();
        using var form = Host(data, out var w);
        Check(w.Sessions.Count == 1 && w.ActiveSession.Untouched);
        Check(w.OpenMap(a) && w.Sessions.Count == 1 && Root(w.Document) == "První");
        Check(w.OpenMap(b) && w.Sessions.Count == 2 && w.ActiveSession == w.Sessions[1]);
        Key(w, Keys.Control | Keys.N);
        Check(w.Sessions.Count == 3 && w.ActiveSession.Source == null);

        // Tři mapy (dvě uložené, jedna nová) mají vlastní historii, výběr a pohled; Ctrl+S uloží jen aktivní.
        Edit(w, "Nová");
        w.Activate(w.Sessions[0]);
        Edit(w, "První změna");
        w.SelectNodesForTest(w.Document.Nodes[3].Id);
        var center = new SkiaSharp.SKPoint(120, 80);
        w.CenterOnWorldPoint(center);
        w.Activate(w.Sessions[1]);
        Check(!w.ActiveSession.History.Dirty && !w.ActiveSession.History.CanUndo);
        Edit(w, "Druhá změna");
        var sum = MapFile.Revision(b);
        w.Activate(w.Sessions[0]);
        Check(w.ActiveSession.Selected.SequenceEqual([w.Document.Nodes[3].Id]));
        var view = (Viewport)typeof(Workspace).GetField("view", Hidden)!.GetValue(w)!;
        var canvas = Children(w).Single(c => c.AccessibleName == "Plátno mapy");
        var middle = view.World(new(canvas.Width / 2, canvas.Height / 2));
        Check(Math.Abs(middle.X - center.X) < 2 && Math.Abs(middle.Y - center.Y) < 2);
        Key(w, Keys.Control | Keys.S);
        Check(!w.Sessions[0].History.Dirty && w.Sessions[1].History.Dirty && w.Sessions[2].History.Dirty);
        Check(MapFile.Revision(b) == sum && Root(MapFile.Read(a, out _).Map) == "První změna");
        Key(w, Keys.Control | Keys.Z);
        Check(Root(w.Document) == "První" && Root(w.Sessions[1].Document) == "Druhá změna");
        Key(w, Keys.Control | Keys.Y);

        // Tentýž soubor jinak zapsaný aktivuje svou záložku.
        w.Activate(w.Sessions[2]);
        Check(w.OpenMap(a.ToUpperInvariant()) && w.Sessions.Count == 3 && w.ActiveSession == w.Sessions[0]);
        Key(w, Keys.Control | Keys.PageDown);
        Check(w.ActiveSession == w.Sessions[1]);
        Key(w, Keys.Control | Keys.PageUp);
        Key(w, Keys.Control | Keys.PageUp);
        Check(w.ActiveSession == w.Sessions[2]);

        // Dvě kopie se stejným GUID jsou samostatné mapy.
        string copy = Path.Combine(root, "Kopie.mmind");
        File.Copy(b, copy);
        Check(w.OpenMap(copy) && w.Sessions.Count == 4 && w.Document.DocumentId == w.Sessions[1].Document.DocumentId);

        // Odkaz do jiné mapy ji aktivuje; nedostupný cíl nic nezmění.
        var target = w.Sessions[0].Document;
        var link = new InternalLink(InternalLinkKind.Document, target.DocumentId, target.SheetId, target.Nodes[2].Id, a, "Cíl");
        Check(w.NavigateInternalLink(link) && w.ActiveSession == w.Sessions[0] && w.Sessions.Count == 4);
        Check(!w.NavigateInternalLink(link with { DocumentLocator = Path.Combine(root, "Neni.mmind") }, silent: true));
        Check(w.ActiveSession == w.Sessions[0] && w.Sessions.Count == 4);

        // Limit osmi map nic nezavře.
        for (int i = 0; i < 4; i++) Key(w, Keys.Control | Keys.N);
        Check(w.Sessions.Count == Workspace.MaxOpenMaps && notices.Count == 0);
        Key(w, Keys.Control | Keys.N);
        Check(w.Sessions.Count == Workspace.MaxOpenMaps && notices.Count == 1 && w.Sessions.Count(s => s.History.Dirty) == 2);

        // Zavření jedné mapy: Zrušit ji nechá, Neukládat nezmění soubor ani ostatní mapy.
        w.Activate(w.Sessions.Single(s => s.Source?.Path == b));
        Answers(DialogResult.Cancel, DialogResult.No);
        Key(w, Keys.Control | Keys.F4);
        Check(w.Sessions.Count == 8);
        Key(w, Keys.Control | Keys.F4);
        Check(w.Sessions.Count == 7 && MapFile.Revision(b) == sum && w.Sessions.Any(s => s.History.Dirty));
    });

    public static void SavingAndRecovery() => InFolder(root =>
    {
        string data = Path.Combine(root, "data"), a = Path.Combine(root, "A.mmind"), b = Path.Combine(root, "B.mmind"), c = Path.Combine(root, "C.mmind");
        foreach (var (path, name) in new[] { (a, "A"), (b, "B"), (c, "C") }) MapFile.Write(path, Topics(name, 10), null);
        string[] sums = [MapFile.Revision(a)!, MapFile.Revision(b)!];
        Notices();
        using (var form = Host(data, out var w))
        {
            w.OpenMap(a);
            w.OpenMap(b);
            w.OpenMap(c);
            w.Activate(w.Sessions[0]);
            Edit(w, "A rozepsaná");
            w.Activate(w.Sessions[1]);
            Edit(w, "B rozepsaná");
            w.Activate(w.Sessions[2]);
            Check(!w.TryFreeze());
            w.WriteDraft();
            Check(File.Exists(Path.Combine(data, "recovery.mmind")) && File.Exists(Path.Combine(data, "recovery-2.mmind")) && !File.Exists(Path.Combine(data, "recovery-3.mmind")));
            // Novější úprava přepíše jen svou kopii.
            w.Activate(w.Sessions[1]);
            Edit(w, "B novější");
            var first = MapFile.Revision(w.Sessions[0].Recovery);
            w.WriteDraft();
            Check(MapFile.Revision(w.Sessions[0].Recovery) == first && Root(MapFile.Read(w.Sessions[1].Recovery, out _, true).Map) == "B novější");
        }
        // Pád: proces skončil bez zavření map.
        Answers(DialogResult.Yes, DialogResult.Yes);
        using (var form = Host(data, out var w))
        {
            Check(w.Sessions.Count == 2 && w.Sessions.All(s => s.History.Dirty));
            Check(w.Sessions.Select(s => Root(s.Document)).SequenceEqual(["A rozepsaná", "B novější"]));
            Check(MapFile.Revision(a) == sums[0] && MapFile.Revision(b) == sums[1]);

            // Zrušené zavření aplikace nic nezahodí, ani mapu, u které už padlo Neukládat.
            Answers(DialogResult.No, DialogResult.Cancel);
            Check(!w.PrepareClose() && w.Sessions.All(s => s.History.Dirty) && w.Sessions.All(s => File.Exists(s.Recovery)));

            // Neúspěšný zápis jedné mapy nechá mapu i kopii a ostatní se neztratí.
            var notices = Notices();
            w.Activate(w.Sessions[0]);
            using (new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.Read))
                Check(!Save(w));
            Check(notices.Count == 1 && w.Sessions[0].History.Dirty && File.Exists(w.Sessions[0].Recovery) && MapFile.Revision(a) == sums[0]);
            Check(Save(w) && !File.Exists(Path.Combine(data, "recovery.mmind")) && File.Exists(Path.Combine(data, "recovery-2.mmind")));

            // Konflikt: Zrušit nic nezmění, Ne načte verzi z disku.
            string outside = MapFile.Write(b, Topics("B zvenku", 5), MapFile.Revision(b)).Revision;
            w.Activate(w.Sessions[1]);
            Answers(DialogResult.Cancel, DialogResult.No);
            Check(!Save(w) && Root(w.Document) == "B novější" && MapFile.Revision(b) == outside);
            Check(Save(w) && Root(w.Document) == "B zvenku" && !w.ActiveSession.History.Dirty && MapFile.Revision(b) == outside);
            Check(!File.Exists(Path.Combine(data, "recovery-2.mmind")));
            Check(w.TryFreeze() && !w.Enabled);
            w.Thaw();

            Edit(w, "B třetí");
            w.WriteDraft();
            Check(Directory.GetFiles(data, "recovery*").Length == 1);
        }
        // Konflikt po pádu: obnovená mapa ztratí vazbu na změněný soubor, takže ho nemůže přepsat.
        string changed = MapFile.Write(b, Topics("B znovu", 5), MapFile.Revision(b)).Revision;
        Answers(DialogResult.Cancel);
        using (var form = Host(data, out var w)) Check(w.ActiveSession.Untouched && Directory.GetFiles(data, "recovery*").Length == 1);
        Answers(DialogResult.Yes);
        using (var form = Host(data, out var w))
        {
            Check(Root(w.Document) == "B třetí" && w.ActiveSession.Source == null && MapFile.Revision(b) == changed);
            w.DiscardForAppClose();
            Check(Directory.GetFiles(data, "recovery*").Length == 0 && !w.HasUnsavedChanges);
        }

        // Kopie z 0.6.2 má stejný název; Ne ji odstraní.
        MapFile.Write(Path.Combine(data, "recovery.mmind"), Topics("Stará", 4), null, null);
        Answers(DialogResult.No);
        using (var form = Host(data, out var w)) Check(w.ActiveSession.Untouched && Directory.GetFiles(data, "recovery*").Length == 0);
    });

    /// <summary>library.json tak, jak ho zapisuje 0.6.2.</summary>
    internal static string LegacyCatalogue(params string[] paths) => JsonSerializer.Serialize(new
    {
        FavoriteIcons = Array.Empty<string>(), CustomIcons = Array.Empty<object>(), Palettes = Array.Empty<object>(),
        Presets = Array.Empty<object>(), Templates = Array.Empty<object>(),
        Maps = paths.Select((p, i) => new { Path = p, Group = i % 3 == 0 ? "Výlety" : i % 3 == 1 ? "Práce" : "", Favorite = i == 0,
            Opened = new DateTimeOffset(2026, 12, 1, 10, i, 0, TimeSpan.Zero) }),
        Themes = Array.Empty<object>()
    });

    public static void Catalogue() => InFolder(root =>
    {
        // Převod je stabilní a beze ztrát.
        string old = LegacyCatalogue("A.mmind", "B.mmind", "C.mmind", "D.mmind");
        Library Read(string json) => Library.Read(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)));
        var library = Read(old);
        var again = Read(old);
        Check(library.Maps.Length == 4 && library.Groups.Select(g => g.Name).SequenceEqual(["Výlety", "Práce"]));
        Check(library.Maps.Select(m => (m.Id, m.GroupId)).SequenceEqual(again.Maps.Select(m => (m.Id, m.GroupId))));
        Check(library.Maps.Select(m => m.Group).SequenceEqual(["Výlety", "Práce", "", "Výlety"]) && library.Maps[0].Favorite);
        string written = System.Text.Encoding.UTF8.GetString(library.SerializeValidatedBytes());
        using (var json = JsonDocument.Parse(written))
        {
            // 0.6.2 čte Maps a chybějící pole odmítne, takže nové údaje nemůže tiše zahodit.
            Check(!json.RootElement.TryGetProperty("Maps", out _) && json.RootElement.GetProperty("Schema").GetInt32() == 2);
        }
        Check(Read(written).Maps.Select(m => m.Id).SequenceEqual(library.Maps.Select(m => m.Id)));
        Reject(() => Read(written.Replace("\"Schema\":2", "\"Schema\":3")));
        Reject(() => Read("{\"Schema\":2,\"Themes\":[]}"));

        // Dvě úrovně skupin, cyklus, přejmenování, odstranění.
        string trips = library.Groups[0].Id, work = library.Groups[1].Id, a = library.Maps[0].Id;
        library = library.AddGroup("Hory", trips, out string hills).Assign(a, hills);
        Check(library.GroupPath(hills) == "Výlety › Hory" && library.Within(trips).Contains(hills) && library.ById(a)!.Path == "A.mmind");
        Reject(() => library.MoveGroup(trips, hills));
        Reject(() => library.MoveGroup(trips, trips));
        Reject(() => library.AddGroup("hory", trips, out _));
        Reject(() => library.AddGroup("  ", null, out _));
        var cyclic = library with { Groups = library.Groups.Select(g => g.Id == trips ? g with { ParentId = hills } : g).ToArray() };
        Reject(() => cyclic.SerializeValidatedBytes());
        library = library.RenameGroup(hills, "Vrcholy").MoveGroup(work, trips);
        Check(library.ById(a)!.Group == "Vrcholy" && library.GroupTree().Select(g => (g.Group.Name, g.Depth))
            .SequenceEqual([("Výlety", 0), ("Práce", 1), ("Vrcholy", 1)]));
        var removed = library.RemoveGroup(trips);
        Check(removed.Groups.All(g => g.ParentId == null) && removed.ById(library.Maps[3].Id)!.GroupId == null && removed.ById(a)!.GroupId == hills);
        removed.SerializeValidatedBytes();

        // Štítky, archiv, koš a shoda názvů při obnově.
        Check(Library.ParseTags("plán, 2027; plán").SequenceEqual(["plán", "2027"]));
        Reject(() => Library.ParseTags(new string('x', 60)));
        string b = library.Maps[1].Id;
        library = library.Edit(a, m => m with { Tags = ["léto"] }).Trash(a).Rename(b, "A");
        Check(!library.Find("").Any(m => m.Id == a) && library.Find("", EntryState.Trashed).Single().Tags is ["léto"]);
        library = library.Restore(a);
        Check(library.ById(a) is { State: EntryState.Active, Name: "A (2)", Path: "A.mmind", Group: "Vrcholy" } && library.Find("LÉTO").Count() == 1);
        library = library.Remember(Path.Combine(root, "Venku.mmind"));
        Reject(() => library.Trash(library.Maps[^1].Id));
        Reject(() => library.Edit(Library.NewId(), m => m));

        // Převod na disku v obou podobách katalogu a kopie originálu mimo spravovanou složku.
        foreach (bool pack in new[] { false, true })
        {
            var store = new ManagedMaps(Path.Combine(root, pack ? "pack" : "json"));
            store.EnsureStore();
            string file = Path.Combine(store.Folder, ManagedMaps.Catalogue);
            if (pack)
            {
                store.SaveCustomTemplateTransactional(MapTemplates.Plan(), "Moje šablona", "Plánování", null, out _);
                file = Path.Combine(store.Folder, ManagedMaps.LibraryPack);
                Downgrade(file, "A.mmind", "B.mmind");
            }
            else File.WriteAllText(file, LegacyCatalogue("A.mmind", "B.mmind"));
            byte[] original = File.ReadAllBytes(file);
            string copies = Path.Combine(root, pack ? "pack" : "json", ManagedMaps.OriginalCatalogues);
            var read = store.ReadLibrary();
            Check(!Directory.Exists(copies) && File.ReadAllBytes(file).SequenceEqual(original));
            store.WriteLibrary(read.Trash(read.Maps[0].Id));
            Check(Directory.GetFiles(copies) is [var kept] && File.ReadAllBytes(kept).SequenceEqual(original));
            var next = store.ReadLibrary();
            Check(next.Maps.Select(m => m.Id).SequenceEqual(read.Maps.Select(m => m.Id)) && next.Maps[0].State == EntryState.Trashed
                && next.Templates.Length == (pack ? 1 : 0));
            store.WriteLibrary(next.Restore(next.Maps[0].Id));
            Check(Directory.GetFiles(copies).Length == 1 && Directory.GetFiles(store.Folder).Length == 1);
        }
    });

    /// <summary>Vrátí balíček knihovny do podoby 0.6.2.</summary>
    private static void Downgrade(string file, params string[] paths)
    {
        using var zip = System.IO.Compression.ZipFile.Open(file, System.IO.Compression.ZipArchiveMode.Update);
        var entry = zip.GetEntry(ManagedMaps.Catalogue)!;
        System.Text.Json.Nodes.JsonObject json;
        using (var input = entry.Open()) json = System.Text.Json.Nodes.JsonNode.Parse(input)!.AsObject();
        json.Remove("Schema");
        json.Remove("Entries");
        json.Remove("Groups");
        json["Maps"] = System.Text.Json.Nodes.JsonNode.Parse(LegacyCatalogue(paths))!["Maps"]!.DeepClone();
        entry.Delete();
        using var output = zip.CreateEntry(ManagedMaps.Catalogue).Open();
        output.Write(System.Text.Encoding.UTF8.GetBytes(json.ToJsonString()));
    }

    public static void Documents() => InFolder(root =>
    {
        string data = Path.Combine(root, "data"), outside = Path.Combine(root, "Výlet na hory.mmind");
        var map = Topics("Hory", 12);
        map = map.Change([map.Nodes[1].Id], n => n with { InternalLink = new(InternalLinkKind.Node, TargetSheetId: map.SheetId, TargetNodeId: map.Nodes[4].Id) });
        MapFile.Write(outside, map, null);
        string sum = MapFile.Revision(outside)!;
        var notices = Notices();
        using var form = Host(data, out var w);

        // Kopie a odkaz téhož souboru jsou dvě různé položky; zdroj se nemění.
        string link = w.AddLink(outside)!, copy = w.AddCopy(outside)!;
        Check(link != copy && w.CurrentLibrary.ById(link) is { Managed: false, Name: "Výlet na hory" });
        var entry = w.CurrentLibrary.ById(copy)!;
        string file = w.Store.Resolve(entry.Path);
        Check(entry is { Managed: true, Name: "Výlet na hory (2)", Path: "Vylet-na-hory.mmind" } && MapFile.Revision(file) == sum);

        // Přejmenování mění jen knihovnu.
        Check(w.RenameEntry(copy, "Léto 2027") && w.CurrentLibrary.ById(copy)!.Name == "Léto 2027" && MapFile.Revision(file) == sum);

        // Duplikát má nové identity a vnitřní odkaz vede do něj.
        string twin = w.DuplicateEntry(copy)!;
        var duplicate = MapFile.Read(w.Store.Resolve(w.CurrentLibrary.ById(twin)!.Path), out _).Map;
        Check(w.CurrentLibrary.ById(twin)!.Name == "Léto 2027 – kopie" && duplicate.DocumentId != map.DocumentId && duplicate.Nodes.Length == 12);
        Check(duplicate.Nodes.Single(n => n.InternalLink != null).InternalLink!.TargetNodeId is Guid moved
            && duplicate.Nodes.Any(n => n.Id == moved) && !map.Nodes.Any(n => n.Id == moved));
        var self = map.Change([map.Nodes[2].Id], n => n with { InternalLink = new(InternalLinkKind.Document, map.DocumentId, map.SheetId, map.Nodes[3].Id, "Stara.mmind") });
        var renamed = MapTemplates.Duplicate(self, "Nova.mmind");
        Check(renamed.Nodes[2].InternalLink is { DocumentLocator: "Nova.mmind" } own && own.TargetDocumentId == renamed.DocumentId
            && own.TargetNodeId == renamed.Nodes[3].Id && own.TargetSheetId == renamed.SheetId);

        // Archiv a koš zavřou otevřenou mapu až po vyřešení změn a soubor nemění.
        Check(w.OpenEntry(copy) && w.ActiveSession.Source!.Path == file);
        Edit(w, "Rozepsané");
        Answers(DialogResult.Cancel);
        Check(!w.ArchiveEntry(copy) && w.CurrentLibrary.ById(copy)!.State == EntryState.Active && Root(w.Document) == "Rozepsané");
        Answers(DialogResult.No);
        Check(w.ArchiveEntry(copy) && w.CurrentLibrary.ById(copy)!.State == EntryState.Archived && w.Sessions.All(s => s.Source?.Path != file));
        Check(MapFile.Revision(file) == sum && w.RestoreEntry(copy) && w.TrashEntry(copy) && File.Exists(file));

        // Mapa z koše se otevře až po obnovení.
        Answers(DialogResult.No, DialogResult.Yes);
        Check(!w.OpenEntry(copy) && w.CurrentLibrary.ById(copy)!.State == EntryState.Trashed);
        Check(w.OpenEntry(copy) && w.CurrentLibrary.ById(copy)!.State == EntryState.Active && w.ActiveSession.Source!.Path == file);

        // Obnova při shodě názvu nic nepřepíše.
        notices = Notices();
        Check(w.TrashEntry(copy) && w.RenameEntry(twin, "Léto 2027") && w.RestoreEntry(copy));
        Check(w.CurrentLibrary.ById(copy)!.Name == "Léto 2027 (2)" && MapFile.Revision(file) == sum && Directory.GetFiles(w.Store.Folder, "*.mmind").Length == 2);

        // Trvale smazat jde jen z koše, po potvrzení s názvem; při zamčeném souboru se položka vrátí.
        Check(!w.DeleteEntry(copy) && File.Exists(file) && w.TrashEntry(copy));
        string asked = "";
        Workspace.Prompt = (message, _) => { asked = message; return DialogResult.No; };
        Check(!w.DeleteEntry(copy) && asked.Contains("Léto 2027 (2)") && File.Exists(file));
        Workspace.Prompt = (_, buttons) => buttons == MessageBoxButtons.OK ? DialogResult.OK : DialogResult.Yes;
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            Check(!w.DeleteEntry(copy) && w.CurrentLibrary.ById(copy) != null && File.Exists(file));
        Check(w.Store.ReadLibrary().ById(copy) is { State: EntryState.Trashed } && w.DeleteEntry(copy) && !File.Exists(file));
        Check(w.Store.ReadLibrary().ById(copy) == null);

        // Odebrání odkazu soubor nesmaže.
        Check(!w.TrashEntry(link) && !w.DeleteEntry(link) && w.RemoveLink(link) && MapFile.Revision(outside) == sum && w.CurrentLibrary.ById(link) == null);

        // Soubor bez položky v katalogu se jen ohlásí.
        File.Copy(outside, Path.Combine(w.Store.Folder, "Zapomenuta.mmind"));
        Check(w.Store.Unlisted(w.CurrentLibrary).SequenceEqual(["Zapomenuta.mmind"]));

        // Limit zahrnuje archiv i koš a hlásí ho srozumitelně.
        while (Directory.GetFiles(w.Store.Folder, "*.mmind").Length < ManagedMaps.MapLimit)
            File.Copy(outside, Path.Combine(w.Store.Folder, $"Plno-{Guid.NewGuid():N}.mmind"));
        notices = Notices();
        Check(w.AddCopy(outside) == null && notices.Single().Contains("včetně archivu a koše") && !Directory.GetFiles(w.Store.Parent).Any());
    });

    /// <summary>Knihovna z testovacího zadání: 20 spravovaných map včetně archivu a koše a 3 odkazy, z toho 1 nedostupný a 1 poškozený.</summary>
    private static (string Hit, string Trashed, string Damaged) Fill(string root, string data)
    {
        var store = new ManagedMaps(data);
        store.EnsureStore();
        var library = Library.Empty.AddGroup("Práce", null, out string work).AddGroup("Roadmapy", work, out string roadmaps).AddGroup("Výlety", null, out string trips);
        string[] names = ["Architektura", "Roadmapa-2027", "Porada", "Rozpocet", "Dovolena", "Krkonose", "Sumava", "Knihy", "Zahrada", "Dilna"];
        var built = MapTemplates.BuiltIn;
        for (int i = 0; i < 20; i++)
        {
            string name = i < names.Length ? names[i] + ".mmind" : $"Projekt-{i}.mmind";
            var map = i == 1 ? Topics("Roadmapa", 200).AddSheet("Etapy") : built[i % built.Length].Create();
            if (i == 5) map = map.Change([map.Nodes[2].Id], n => n with { Note = "Chata pod Sněžkou, sraz v pátek" });
            if (i == 6) map = map.Change([map.Nodes[1].Id], n => n with { Fields = [new("Rezervace", CustomFieldType.Text, "Sněžka 42")] });
            if (i == 19) map = map.Change([map.Nodes[1].Id], n => n with { Text = "Sněžka v koši" });
            MapFile.Write(Path.Combine(store.Folder, name), map, null, staging: store.Parent);
            library = library.Remember(name);
            string id = library.Maps[^1].Id;
            library = library.Assign(id, i < 2 ? roadmaps : i < 4 ? work : i is 4 or 5 or 6 ? trips : null)
                .Edit(id, m => m with { Favorite = i is 1 or 5, Tags = i is 5 or 6 ? ["hory", "2027"] : [],
                    Title = i == 1 ? "Roadmapa domácích projektů a dlouhodobých plánů na rok 2027" : i == 5 ? "Krkonoše" : "" });
            if (i is 16 or 17) library = library.Archive(id);
            if (i is 18 or 19) library = library.Trash(id);
        }
        string external = Path.Combine(root, "Mimo zálohu.mmind"), broken = Path.Combine(root, "Poškozená.mmind");
        MapFile.Write(external, MapTemplates.Study(), null);
        File.WriteAllText(broken, "tohle není mapa");
        library = library.Remember(external).Remember(broken).Remember(Path.Combine(root, "Odpojený disk", "Chybí.mmind"));
        store.WriteLibrary(library);
        return (library.At("Krkonose.mmind")!.Id, library.At("Projekt-19.mmind")!.Id, library.At(broken)!.Id);
    }

    public static void SearchAndThumbnails() => InFolder(root =>
    {
        string data = Path.Combine(root, "data");
        var (hit, trashed, damaged) = Fill(root, data);
        Notices();
        using var form = Host(data, out var w);
        using var reader = new LibraryReader();
        List<LibraryHit> found = [];
        List<(string, MapState)> failed = [];
        void Search(string text)
        {
            found.Clear();
            failed.Clear();
            var task = Task.Run(() => reader.SearchAsync(w.CurrentLibrary.Maps.Where(m => m.State != EntryState.Trashed).ToArray(),
                e => w.Store.Resolve(e.Path), text, w.OpenDocuments(), found.AddRange, (e, s) => failed.Add((e.Id, s)), CancellationToken.None));
            task.GetAwaiter().GetResult();
        }
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Search("sněžk");
        long cold = watch.ElapsedMilliseconds;
        watch.Restart();
        Search("sněžk");
        Console.WriteLine($"  [MM-DM] hledání v 21 mapách: poprvé {cold} ms, znovu {watch.ElapsedMilliseconds} ms");
        Check(found.Count == 2 && found.All(h => h.Node != null) && found.Any(h => h.Entry == hit && h.Detail.Contains("Poznámka")) && !found.Any(h => h.Entry == trashed));
        Check(failed.Count == 2 && failed.Contains((damaged, MapState.Damaged)));
        var target = found.Single(h => h.Entry == hit);
        Check(w.OpenEntry(target.Entry, target.Sheet, target.Node) && w.ActiveSession.Source!.Path.EndsWith("Krkonose.mmind"));
        Check(((HashSet<Guid>)typeof(Workspace).GetField("selected", Hidden)!.GetValue(w)!).SetEquals([target.Node!.Value]));

        // Neuložená změna otevřené mapy se hledá také; změna na disku zneplatní cache.
        Edit(w, "Lyžařský kurz");
        Search("lyžařský");
        Check(found.Single().Entry == hit);
        string changed = w.Store.Resolve("Porada.mmind");
        MapFile.Write(changed, Topics("Xylofon", 3), MapFile.Revision(changed), staging: w.Store.Parent);
        Search("xylofon");
        Check(found.Count == 3);
        Search("hory");
        Check(found.Count(h => h.Detail.StartsWith("Štítek mapy")) == 2);
        Search("etapy");
        Check(found.Any(h => h.Sheet != null && h.Node == null));

        // Zastaralý nález otevře mapu a nic nerozbije.
        var notices = Notices();
        Check(w.OpenEntry(w.CurrentLibrary.At("Porada.mmind")!.Id, Guid.NewGuid(), Guid.NewGuid()) && notices.Count == 1);

        var size = new Size(180, 110);
        var (first, state) = reader.ThumbnailAsync(changed, size, CancellationToken.None).GetAwaiter().GetResult();
        Check(first is { Width: 180, Height: 110 } && state == MapState.Available);
        Check(ReferenceEquals(first, reader.ThumbnailAsync(changed, size, CancellationToken.None).GetAwaiter().GetResult().Image));
        MapFile.Write(changed, Topics("Jiná", 9), MapFile.Revision(changed), staging: w.Store.Parent);
        File.SetLastWriteTimeUtc(changed, DateTime.UtcNow.AddSeconds(3));
        Check(!ReferenceEquals(first, reader.ThumbnailAsync(changed, size, CancellationToken.None).GetAwaiter().GetResult().Image));
        Check(reader.ThumbnailAsync(w.Store.Resolve(w.CurrentLibrary.ById(damaged)!.Path), size, CancellationToken.None).GetAwaiter().GetResult() == (null, MapState.Damaged));
        w.DiscardForAppClose();
    });

    /// <summary>Žádný řádek inspektoru nezakrývá jiný a nic nepřečnívá přes okraj svého panelu.</summary>
    private static void InspectorFits(Workspace w, int sections = 8)
    {
        var grids = Children(w).OfType<TableLayoutPanel>().Where(g => g.Visible && g.ColumnCount == 2).ToArray();
        Check(grids.Length >= sections, "Inspektor není vidět");
        foreach (var grid in grids)
        {
            var cells = grid.Controls.Cast<Control>().Where(c => c.Visible).ToArray();
            Check(cells.All(c => c is not (ColorSwatchButton or ThemedNumberBox or TextBoxBase) || c.Height <= c.LogicalToDeviceUnits(40)), "Řádek je zbytečně vysoký");
            for (int i = 0; i < cells.Length; i++)
                for (int j = i + 1; j < cells.Length; j++)
                    Check(!cells[i].Bounds.IntersectsWith(cells[j].Bounds), $"{Name(cells[i])} zakrývá {Name(cells[j])}");
            for (Control inner = grid; inner.Parent is { } outer; inner = outer)
            {
                bool scrolls = outer is ScrollableControl { AutoScroll: true };
                int room = scrolls ? outer.DisplayRectangle.Height : outer.ClientSize.Height;
                Check((scrolls ? inner.Height : inner.Bottom) <= room, $"{Name(inner)} se nevejde na výšku {room}");
                if (scrolls) break;
            }
            foreach (var part in Children(grid).Where(c => c.Visible && c.Parent is TableLayoutPanel or FlowLayoutPanel))
                Check(part.Right <= part.Parent!.ClientSize.Width && part.Bottom <= part.Parent.ClientSize.Height, $"{Name(part)} přečnívá");
        }
        static string Name(Control c) => $"{c.GetType().Name} {c.AccessibleName ?? c.Text} {c.Bounds}";
    }

    public static void Dialog(string? screenshots) => InFolder(root =>
    {
        string data = Path.Combine(root, "data");
        var (hit, _, _) = Fill(root, data);
        if (screenshots != null) Directory.CreateDirectory(screenshots);
        Notices();
        void Shoot(Control control, string name)
        {
            if (screenshots == null) return;
            Application.DoEvents();
            using var image = new Bitmap(control.Width, control.Height);
            control.DrawToBitmap(image, new(Point.Empty, control.Size));
            image.Save(Path.Combine(screenshots, name + ".png"));
        }
        foreach (bool dark in new[] { false, true })
        {
            string theme = dark ? "tmavy" : "svetly";
            using var form = Host(data, out var w, new(1280, 800), dark, show: true);
            foreach (string name in new[] { "Roadmapa-2027", "Architektura", "Krkonose" }) Check(w.OpenMap(w.Store.Resolve(name + ".mmind")));
            Edit(w, "Neuložená změna");
            Shoot(w, $"editor-{theme}");
            InspectorFits(w);
            // Výšku výběrového pole určují Windows podle písma a měřítka, řádek se jí musí přizpůsobit.
            var choices = Children(w).OfType<TableLayoutPanel>().Where(g => g.Visible).SelectMany(g => g.Controls.OfType<ComboBox>()).ToArray();
            foreach (var choice in choices) choice.ItemHeight += 15;
            Application.DoEvents();
            InspectorFits(w);
            form.ClientSize = new(840, 600);
            for (int i = 0; i < 5; i++) Key(w, Keys.Control | Keys.N);
            Shoot(w, $"editor-maly-8-map-{theme}");
            using var dialog = new LibraryDialog(w, dark);
            dialog.Show();
            Application.DoEvents();
            var maps = Children(dialog).OfType<MapBrowser>().Single();
            var nav = Children(dialog).OfType<ListBox>().Single();
            var query = Children(dialog).OfType<TextBox>().Single();
            Button Button(string name) => Children(dialog).OfType<Button>().Single(b => b.AccessibleName == name || b.Text == name);
            Check(maps.Cards.Count == 19 && nav.Items.Cast<object>().Select(i => i.ToString()).Contains("Roadmapy (2)"));
            Wait(() => maps.Cards.Count(c => c.State == MapState.Missing) == 1);
            Shoot(dialog, $"knihovna-seznam-{theme}");
            Button("Zobrazit jako dlaždice").PerformClick();
            Wait(() => maps.Cards.Where(c => c.Requested).All(c => c.HasThumbnail || c.State is MapState.Missing or MapState.Damaged));
            Check(maps.Cards.Count(c => c.HasThumbnail) >= 5);
            Check(maps.Cards.Count(c => c.Requested) < maps.Cards.Count);
            Shoot(dialog, $"knihovna-dlazdice-{theme}");
            foreach (var (label, count) in new[] { ("Práce (4)", 4), ("Archiv (2)", 2), ("Koš (2)", 2), ("Oblíbené (2)", 2) })
            {
                nav.SelectedIndex = nav.Items.Cast<object>().ToList().FindIndex(i => i.ToString() == label);
                Check(maps.Cards.Count == count, label);
            }
            Button("Zobrazit jako seznam").PerformClick();
            query.Text = "sněžk";
            Wait(() => maps.Cards.Count == 2 && Children(dialog).OfType<Label>().Any(l => l.Text.StartsWith("Nálezů: 2")));
            Shoot(dialog, $"knihovna-hledani-{theme}");
            dialog.Size = dialog.MinimumSize;
            Application.DoEvents();
            Check(!maps.HorizontalScroll.Visible && maps.Cards.All(c => c.Right <= maps.ClientSize.Width));
            Shoot(dialog, $"knihovna-hledani-mala-{theme}");
            maps.Select(maps.Cards.Single(c => c.Item.Target.Entry == hit));
            Button("Otevřít").PerformClick();
            Check(dialog.Chosen is { } chosen && chosen.Entry == hit && chosen.Node != null);
            dialog.Close();
            if (!w.CurrentLibrary.Groups.Any(g => g.Name == "Prázdná")) Check(w.ChangeLibrary(l => l.AddGroup("Prázdná", null, out _)));
            using (var second = new LibraryDialog(w, dark))
            {
                second.Show();
                var views = Children(second).OfType<ListBox>().Single();
                var cards = Children(second).OfType<MapBrowser>().Single();
                var buttons = Children(second).OfType<Button>().ToArray();
                views.SelectedIndex = views.Items.Cast<object>().ToList().FindIndex(i => i.ToString() == "Prázdná (0)");
                Check(cards.Selected == null && !buttons.Single(b => b.Text == "Otevřít").Enabled
                    && Children(second).OfType<Label>().All(l => !l.Text.Contains(".mmind")), "Prázdný pohled ukazuje předchozí mapu");
                views.SelectedIndex = 0;
                var target = cards.Cards.Single(c => c.Item.Head == "Krkonoše");
                DoubleClick(target);
                Check(second.Chosen?.Text == "Krkonoše" && second.DialogResult == DialogResult.OK, "Dvojklik mapu neotevřel");
                second.Close();
            }
            foreach (var (typed, name) in new[] { ("Krkono", "Krkonoše"), ("sněžk", null) })
            {
                using var quick = new LibraryDialog(w, dark);
                quick.Show();
                Children(quick).OfType<TextBox>().Single().Text = typed;
                ((Button)quick.AcceptButton!).PerformClick();
                Check(quick.Chosen?.Text == name, "Enter hned po psaní otevřel mapu z předchozího výpisu");
                var results = Children(quick).OfType<MapBrowser>().Single();
                if (name == null) Wait(() => results.Cards.Count == 2);
                quick.Close();
            }
            w.DiscardForAppClose();
        }
        // Aplikace vkládá modul až do zobrazeného okna, pole tam dostanou skutečnou výšku v jiném pořadí.
        using var shell = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ShowInTaskbar = false,
            Location = Point.Empty, ClientSize = new(1600, 900) };
        shell.Show();
        Application.DoEvents();
        using var module = new Workspace(Path.Combine(root, "data-modul")) { Dock = DockStyle.Fill };
        shell.Controls.Add(module);
        module.Theme(true);
        Application.DoEvents();
        InspectorFits(module);
        Shoot(module, "editor-v-okne");
        void Call(string method, params object[] arguments)
        {
            typeof(Workspace).GetMethod(method, Hidden)!.Invoke(module, arguments);
            Application.DoEvents();
        }
        var map = Topics("Kořen", 4);
        map = map.ToggleRelation(map.Nodes[1].Id, map.Nodes[2].Id);
        module.LoadMap(map, null, false);
        Call("SelectNodes", new[] { new[] { map.Nodes[1].Id, map.Nodes[2].Id } });
        InspectorFits(module, 5);
        Shoot(module, "inspektor-vyber");
        Call("SelectNodes", new[] { new[] { map.RootId, map.Nodes[1].Id, map.Nodes[2].Id } });
        Check(Children(module).OfType<Label>().Any(l => l.Visible && l.Text.StartsWith("Smíšené hodnoty", StringComparison.Ordinal)), "Chybí upozornění na smíšené hodnoty");
        InspectorFits(module, 5);
        Shoot(module, "inspektor-smiseny-vyber");
        Call("CreateGraphic", GraphicKind.Boundary, false);
        InspectorFits(module, 1);
        Shoot(module, "inspektor-objekt");
        Call("SelectRelation", map.Relations.Single());
        InspectorFits(module, 1);
        Shoot(module, "inspektor-vztah");
        Call("SelectNodes", new[] { Array.Empty<Guid>() });
        InspectorFits(module, 1);
        Shoot(module, "inspektor-platno");
        Call("SelectNodes", new[] { new[] { map.Nodes[1].Id } });
        InspectorFits(module);
        // Dlouhé texty se zalomí a oddíl jim musí nechat místo.
        string longText = "Velmi dlouhý název cílového tématu, který se do jednoho řádku inspektoru nevejde";
        map = (map with { Name = "Velmi dlouhý název listu, který se do jednoho řádku nevejde" })
            .Change([map.Nodes[1].Id], n => n with { InternalLink = new(InternalLinkKind.Node, TargetNodeId: Guid.NewGuid(), Label: longText) });
        module.LoadMap(map, null, false);
        Call("SelectNodes", new[] { Array.Empty<Guid>() });
        InspectorFits(module, 1);
        Call("SelectNodes", new[] { new[] { map.Nodes[1].Id } });
        InspectorFits(module);
        module.LoadMap(map with { Layout = Structure.Timeline }, null, false);
        Call("SelectNodes", new[] { new[] { map.Nodes[2].Id } });
        InspectorFits(module);
        // Kolečko nad seznamem, poznámkou nebo polem, které samo nemá co posouvat, posune inspektor.
        var scroll = Children(module).OfType<Panel>().Single(p => p.Visible && p.AutoScroll && Children(p).OfType<ColorSwatchButton>().Any());
        var swallow = Children(scroll).Where(c => c.Visible && c is ListBox or TextBoxBase).ToArray();
        Check(swallow.OfType<ListBox>().Any() && swallow.OfType<RichTextBox>().Any() && swallow.Length >= 10);
        foreach (var field in swallow)
        {
            scroll.AutoScrollPosition = Point.Empty;
            Wheel(field, -120);
            Check(scroll.AutoScrollPosition.Y < 0, $"Kolečko uvázlo nad {field.GetType().Name} {field.AccessibleName}");
        }
        var list = swallow.OfType<ListBox>().First();
        list.Items.AddRange(Enumerable.Range(0, 60).Select(i => (object)$"Položka {i}").ToArray());
        scroll.AutoScrollPosition = Point.Empty;
        Wheel(list, -120);
        Check(list.TopIndex > 0 && scroll.AutoScrollPosition.Y == 0, "Dlouhý seznam se má posouvat sám");
        // Dlouhá poznámka se posune sama až na kraj a teprve potom předá kolečko inspektoru, dolů i nahoru.
        module.LoadMap(map.Change([map.Nodes[1].Id], n => n with { Note = string.Join("\n", Enumerable.Range(1, 40).Select(i => $"Řádek {i}")) }), null, false);
        Call("SelectNodes", new[] { new[] { map.Nodes[1].Id } });
        var note = Children(scroll).OfType<RichTextBox>().Single(c => c.Visible);
        int First() => note.GetPositionFromCharIndex(0).Y;
        int middle = scroll.PointToClient(note.PointToScreen(Point.Empty)).Y - scroll.AutoScrollPosition.Y - scroll.ClientSize.Height / 2;
        int longest = -First();
        foreach (int delta in new[] { -120, 120 })
        {
            scroll.AutoScrollPosition = new(0, middle);
            Application.DoEvents();
            int start = scroll.AutoScrollPosition.Y, turns = 0;
            for (; turns < 40 && scroll.AutoScrollPosition.Y == start; turns++)
            {
                Wheel(note, delta);
                // Windows posouvají poznámku plynule, až po chvíli.
                for (var time = System.Diagnostics.Stopwatch.StartNew(); time.ElapsedMilliseconds < 150; Thread.Sleep(5)) Application.DoEvents();
                longest = Math.Max(longest, -First());
            }
            Check(start < 0 && turns > 3 && turns < 40, $"Kolečko nad dlouhou poznámkou {delta}: otočení {turns}, začátek textu {First()}");
        }
        Check(longest > note.Height && First() >= 0, $"Dlouhá poznámka nedojela na kraj: {longest}, {First()}");
        module.DiscardForAppClose();
    });

    /// <summary>Zotavovací kopie uložená uprostřed psaní nesmí v poznámce ani odkazu pohnout kurzorem nebo textem.</summary>
    public static void TypingDuringDraft() => InFolder(root =>
    {
        using var form = Host(root, out var w, show: true);
        var map = Topics("Kořen", 3);
        w.LoadMap(map, null, false);
        void Select(int index)
        {
            typeof(Workspace).GetMethod("SelectNodes", Hidden)!.Invoke(w, [new[] { map.Nodes[index].Id }]);
            Application.DoEvents();
        }
        Node Saved(int index) => w.Document.Nodes.Single(n => n.Id == map.Nodes[index].Id);
        Select(1);
        var note = Children(w).OfType<RichTextBox>().Single();
        var link = (TextBoxBase)typeof(Workspace).GetField("contentLink", Hidden)!.GetValue(w)!;
        void Type(Control field, string text)
        {
            foreach (char c in text) SendMessage(field.Handle, c == '\r' ? 0x0100 : 0x0102, c, 0);
            Application.DoEvents();
        }
        note.Focus();
        Type(note, "první ");
        w.WriteDraft();
        Check(Saved(1).Note == "první " && note.SelectionStart == 6, $"Kurzor v poznámce skočil na {note.SelectionStart}");
        Type(note, "druhý\rdalsi");
        w.WriteDraft();
        Type(note, " konec");
        Check(note.Text == "první druhý\ndalsi konec", "Poznámka je zpřeházená: " + note.Text);
        // Kurzor uprostřed textu a formátovaná poznámka.
        note.Select(6, 5);
        note.SelectionFont = new Font(note.Font, FontStyle.Bold);
        note.Select(6, 0);
        Type(note, "a");
        w.WriteDraft();
        Type(note, "b");
        w.WriteDraft();
        Check(note.Text == "první abdruhý\ndalsi konec" && note.SelectionStart == 8 && Saved(1).Note == note.Text && Saved(1).RichNote is { HasFormatting: true }, "Formátovaná poznámka: " + note.Text);
        link.Focus();
        Type(link, "C:\\Moje ");
        w.WriteDraft();
        Type(link, "mapy");
        Check(link.Text == "C:\\Moje mapy", "Odkaz je zpřeházený: " + link.Text);
        // Jiné téma se načte znovu a změna dokumentu zvenčí se v poli projeví.
        Select(2);
        Check(note.Text == "" && link.Text == "" && Saved(1).Link == "C:\\Moje mapy", "Jiné téma ukazuje cizí obsah");
        Select(1);
        Check(note.Text == Saved(1).Note && note.SelectionStart == 0 && link.Text == "C:\\Moje mapy");
        note.Focus();
        note.Select(note.TextLength, 0);
        Type(note, "!");
        w.WriteDraft();
        w.UndoForTest();
        Application.DoEvents();
        Check(note.Text == Saved(1).Note && !note.Text.EndsWith('!'), "Zpět se v poznámce neprojevilo: " + note.Text);
        w.DiscardForAppClose();
    });

    /// <summary>Každá nabídka lišty ukáže celý svůj obsah, i při opakovaném otevření a po změně motivu.</summary>
    public static void ToolbarMenus() => InFolder(root =>
    {
        using var form = Host(root, out var w, new(1600, 900), show: true);
        w.LoadMap(Topics("Kořen", 3), null, false);
        var menus = typeof(Workspace).GetFields(Hidden).Select(f => f.GetValue(w)).OfType<ToolStripDropDown>().ToArray();
        var problems = new List<string>();
        foreach (bool dark in new[] { false, true, true })
        {
            w.Theme(dark);
            foreach (string name in new[] { "Soubor", "Grafické objekty", "Struktura mapy", "Motivy listu", "Režim zobrazení" })
            {
                var button = Children(w).OfType<ToolActionButton>().Single(b => b.AccessibleName == name);
                Check(button.Visible, "Tlačítko není vidět: " + name);
                button.PerformClick();
                Application.DoEvents();
                var open = menus.Where(m => m.Visible).ToArray();
                Check(open.Length == 1, $"{name}: otevřených nabídek {open.Length}");
                var inside = open[0].ClientRectangle;
                // U galerií se měří dlaždice a tlačítka, u obyčejné nabídky její řádky.
                var parts = Children(open[0]).OfType<Button>().Select(b => (b.Text, Bounds: open[0].RectangleToClient(b.RectangleToScreen(b.ClientRectangle)))).ToArray();
                if (parts.Length == 0) parts = open[0].Items.OfType<ToolStripMenuItem>().Select(i => (i.Text ?? "", i.Bounds)).ToArray();
                var bad = parts.Where(p => p.Bounds.Width < 40 || p.Bounds.Height < 15 || !inside.Contains(p.Bounds)).ToArray();
                if (parts.Length < 3 || bad.Length > 0)
                    problems.Add($"{name}: nabídka {inside.Size}, mimo {bad.Length} z {parts.Length}: {string.Join("; ", bad.Take(3))}");
                open[0].Close();
                Application.DoEvents();
            }
        }
        Check(problems.Count == 0, string.Join(Environment.NewLine, problems));
        // Dlaždice nabídky změní list a nabídku zavře.
        void Pick(string menu, string tile)
        {
            Children(w).OfType<ToolActionButton>().Single(b => b.AccessibleName == menu).PerformClick();
            Application.DoEvents();
            Children(menus.Single(m => m.Visible)).OfType<Button>().Single(b => b.AccessibleName == tile).PerformClick();
            Application.DoEvents();
            Check(!menus.Any(m => m.Visible), $"{menu}: nabídka po volbě zůstala otevřená");
        }
        Pick("Struktura mapy", StructureRules.DisplayName(Structure.Timeline, compact: false));
        Check(w.Document.Layout == Structure.Timeline);
        var (themeName, theme) = MapTheme.BuiltIn.Last();
        Pick("Motivy listu", "Motiv " + themeName);
        Check(w.Document.Theme == theme);
        // S mnoha vlastními motivy se galerie posouvá, tlačítko pod ní zůstává vidět.
        Func<Library, Library> many = l => l with { Themes = [.. Enumerable.Range(1, 12).Select(i => new NamedTheme($"Vlastní {i}", theme))] };
        typeof(Workspace).GetMethod("ChangeLibrary", Hidden)!.Invoke(w, [many, true]);
        Children(w).OfType<ToolActionButton>().Single(b => b.AccessibleName == "Motivy listu").PerformClick();
        Application.DoEvents();
        var gallery = menus.Single(m => m.Visible);
        var buttons = Children(gallery).OfType<Button>().ToArray();
        Rectangle In(Control c) => gallery.RectangleToClient(c.RectangleToScreen(c.ClientRectangle));
        var scroller = Children(gallery).OfType<Panel>().Single(p => p.VerticalScroll.Visible);
        Check(buttons.Length == MapTheme.BuiltIn.Length + 14 && !scroller.HorizontalScroll.Visible);
        Check(gallery.ClientRectangle.Contains(In(buttons.Single(b => b.Text.StartsWith("+ Uložit")))), "Tlačítko pro uložení motivu není vidět");
        Check(buttons.All(b => In(b).Left >= 0 && In(b).Right <= gallery.ClientSize.Width));
        gallery.Close();
        w.DiscardForAppClose();
    });

    public static void Backup() => InFolder(root =>
    {
        BackupLab.MastermindDmRoundTrip(Path.Combine(root, "nova"));
        BackupLab.MastermindLegacyCatalogueRoundTrip(Path.Combine(root, "stara"));
    });
}
