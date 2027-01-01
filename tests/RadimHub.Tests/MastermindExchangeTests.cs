using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using RadimHub.Controls;
using RadimHub.Mastermind;
using SkiaSharp;

/// <summary>Mastermind 0.8.0: nové ikony, SVG, výměna JSON/Markdown/OPML a tisk s náhledem.</summary>
internal static class MastermindExchangeTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly ExchangeFormat[] Formats = Enum.GetValues<ExchangeFormat>();

    private static void Check(bool ok, [CallerArgumentExpression(nameof(ok))] string? what = null)
    {
        if (!ok) throw new InvalidOperationException("MM-DX: " + what);
    }

    private static string Reject(Action action, [CallerArgumentExpression(nameof(action))] string? what = null)
    {
        try { action(); }
        catch (InvalidDataException e) { return e.Message; }
        throw new InvalidOperationException("MM-DX přijalo neplatná data: " + what);
    }

    private static void InFolder(Action<string> test)
    {
        string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "rh-mmdx-" + Guid.NewGuid().ToString("N"))).FullName;
        try { test(root); }
        finally
        {
            Workspace.Prompt = null;
            Directory.Delete(root, true);
        }
    }

    private static Map Topic(Map map, Guid? parent, string text, out Guid id, Func<Node, Node>? more = null)
    {
        map = map.Add(parent, default, out var added);
        id = added;
        return map.Change([added], n => (more?.Invoke(n) ?? n) with { Text = text });
    }

    private static Map Large(int count)
    {
        var map = Map.New();
        for (int i = 1; i < count; i++) map = Topic(map, map.Nodes[(i - 1) / 5].Id, $"Téma číslo {i}", out _);
        return map;
    }

    /// <summary>Tři malé mapy: plán, zvláštní znaky a mapa s více listy, vztahy a odkazy.</summary>
    internal static Map[] Samples()
    {
        var plan = Map.New().Change([Guid.Empty], n => n);
        plan = plan.Change([plan.RootId], n => n with { Text = "Rekonstrukce chaty", Note = "Rozpočet do jara.\n\nPotvrdit s řemeslníky." });
        foreach (string part in new[] { "Střecha", "Elektřina", "Zahrada" })
        {
            plan = Topic(plan, plan.RootId, part, out var main);
            for (int i = 1; i <= 3; i++) plan = Topic(plan, main, $"{part}: krok {i}", out _, n => n with { Note = i == 2 ? "Domluvit termín" : "" });
        }

        string[] odd = ["# není nadpis", "- není odrážka", "1. není číslo", "2024 rok", "*hvězda* a _podtržení_", "[text](http://a.cz)", "`kód` <b>html</b> &amp; &", "Dva\nřádky", "  mezery na krajích ",
            "Zpětné \\ lomítko \\* a ~~vlny~~", "C#", "---", "***", "+ plus", "> citace", "Emoji 🌲 a „uvozovky“", "a | b | c", "===", "tab\tuvnitř", "<br>", "!", "\\"];
        var signs = Map.New().Change([Guid.Empty], n => n);
        signs = signs.Change([signs.RootId], n => n with { Text = "Příliš žluťoučký kůň & <spol.> \"1\"" });
        foreach (string text in odd) signs = Topic(signs, signs.RootId, text, out _, n => n with { Note = text + "\n\n  odsazený řádek\n" + text + "\n" });
        signs = Topic(signs, signs.RootId, "Prázdný začátek poznámky", out _, n => n with { Note = "\n\nText po prázdných řádcích" });

        var rich = Map.New() with { Name = "Přehled" };
        rich = rich.Change([rich.RootId], n => n with { Text = "Projekt" });
        rich = Topic(rich, rich.RootId, "Úkol", out var task, n => n with
        {
            Subtitle = "do pátku", Tags = [new("důležité", 0xff0000), new("doma")], Status = "Rozpracováno", Progress = 40, Priority = 2, Done = false,
            Fields = [new("Cena", CustomFieldType.Number, "1200"), new("Dodavatel", CustomFieldType.Text, "Novák")],
            Link = "https://example.com/?a=1&b=2", GraphicIcon = NodeIcon.FromBuiltIn(IconLibrary.BuiltIn[0].Id), BranchLayout = Structure.Tree
        });
        rich = Topic(rich, rich.RootId, "Hotovo", out var done, n => n with { Done = true, Icon = Symbol.Star });
        rich = Topic(rich, task, "Podúkol", out _);
        rich = Topic(rich, null, "Volné téma", out var free);
        rich = Topic(rich, free, "Pod volným", out _);
        var second = Map.New() with { Name = "Druhý list", Layout = Structure.Timeline, ViewMode = ViewMode.Expanded };
        second = Topic(second, second.RootId, "Na druhém listu", out var far);
        rich = rich with
        {
            Relations = [new(task, done) { Label = "navazuje", Arrows = ArrowEnds.Both }],
            Others = [second.Active with { Order = 1 }]
        };
        rich = rich.Change([done], n => n with { InternalLink = new(InternalLinkKind.Node, TargetSheetId: second.SheetId, TargetNodeId: far, Label: "detail") });
        rich = rich.Change([free], n => n with { InternalLink = new(InternalLinkKind.Sheet, TargetSheetId: second.SheetId) });
        rich.Validate();
        return [plan, signs, rich];
    }

    private static string Outline(Sheet s, bool notes = true)
    {
        var children = s.Nodes.OrderBy(n => n.Order).ToLookup(n => n.ParentId);
        var text = new StringBuilder();
        void Visit(Node n, int depth)
        {
            text.Append(depth).Append('|').Append(n.Text).Append('|').Append(notes ? n.Note : "").Append('\u0001');
            foreach (var child in children[n.Id]) Visit(child, depth + 1);
        }
        foreach (var top in children[null].OrderBy(n => n.Id == s.RootId ? 0 : 1)) Visit(top, 0);
        return text.ToString();
    }

    private static ImportedMap Again(Map map, ExchangeFormat format) => Exchange.Parse(Exchange.Serialize(map, format, "Zkouška"), format, "Zkouška");

    public static void Icons()
    {
        foreach (var icon in Enum.GetValues<UiIcon>().Where(i => i != UiIcon.None))
            foreach (int size in new[] { 16, 24, 32 })
            {
                using var bitmap = new Bitmap(size + 8, size + 8);
                using (var g = Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.White);
                    UiChrome.DrawIcon(g, icon, new Rectangle(4, 4, size, size), Color.Black);
                }
                int inside = 0, outside = 0, strong = 0;
                for (int y = 0; y < bitmap.Height; y++)
                    for (int x = 0; x < bitmap.Width; x++)
                    {
                        // Jemné okraje šikmých tahů vychází ve Windows a ve Wine různě silné, počítají se proto i slabé body.
                        float light = bitmap.GetPixel(x, y).GetBrightness();
                        if (light < .5f) strong++;
                        if (light < .95f)
                            if (x >= 3 && y >= 3 && x < size + 5 && y < size + 5) inside++; else outside++;
                    }
                Check(inside >= size && strong >= size / 2 && outside == 0, $"Ikona {icon} v {size} px: uvnitř {inside}, výrazných {strong}, mimo {outside}");
                Check(UiChrome.CatalogId(icon) != null ^ UiChrome.OwnData(icon) != null, $"Ikona {icon} nemá právě jednu kresbu");
            }
    }

    public static void RoundTrips()
    {
        foreach (var map in Samples().Append(Large(200)))
        {
            foreach (var format in Formats)
            {
                var back = Again(map, format);
                if (format == ExchangeFormat.Json)
                {
                    Check(back.Notes.Length == 0);
                    Check(back.Map.Sheets.Count() == map.Sheets.Count());
                    foreach (var (a, b) in map.Sheets.Zip(back.Map.Sheets))
                    {
                        Check(Outline(a) == Outline(b), "JSON změnil osnovu");
                        Check(a.Name == b.Name && a.Layout == b.Layout && a.ViewMode == b.ViewMode && a.Relations.Length == b.Relations.Length);
                    }
                    // Druhý zápis je totožný, takže se nic z přenášeného obsahu neztratilo.
                    Check(Exchange.Serialize(map, format, "").AsSpan().SequenceEqual(Exchange.Serialize(back.Map, format, "")), "JSON po návratu není totožný");
                }
                else
                {
                    bool one = map.Nodes.Count(n => n.ParentId == null) == 1;
                    if (one)
                    {
                        string a = Outline(map.Active), b = Outline(back.Map.Active);
                        int at = a.Zip(b).TakeWhile(p => p.First == p.Second).Count();
                        Check(a == b, $"{format} změnil osnovu u: {a[Math.Max(0, at - 40)..Math.Min(a.Length, at + 40)]} => {b[Math.Max(0, at - 40)..Math.Min(b.Length, at + 40)]}");
                        Check(back.Notes.Length == 0, $"{format}: {string.Join("; ", back.Notes)}");
                    }
                    else Check(back.Map.Nodes.Length == map.Nodes.Length + 1 && back.Map.Nodes.Count(n => n.ParentId == null) == 1);
                }
                Check(!back.Map.Nodes.Select(n => n.Id).Intersect(map.Nodes.Select(n => n.Id)).Any() && back.Map.DocumentId != map.DocumentId, "Import nesmí převzít identity");
                var boxes = new Geometry(back.Map).Boxes.Values.ToArray();
                Check(boxes.All(b => float.IsFinite(b.Bounds.Left) && b.Bounds.Width > 0));
            }
        }
        var rich = Samples()[2];
        var node = Again(rich, ExchangeFormat.Json).Map.Nodes.Single(n => n.Text == "Úkol");
        Check(node is { Subtitle: "do pátku", Status: "Rozpracováno", Progress: 40, Priority: 2, Done: false, Tags.Length: 2, Fields.Length: 2, BranchLayout: Structure.Tree });
        foreach (var layout in Enum.GetValues<Structure>())
            Check(Again(Geometry.Switch(Samples()[0], layout), ExchangeFormat.Json).Map.Layout == layout);
        Check(Exchange.Omitted(rich, ExchangeFormat.Opml).Any(l => l.StartsWith("Vztahy: 1")) && Exchange.Omitted(rich, ExchangeFormat.Opml).Any(l => l.StartsWith("Další listy mapy: 1")));
        Check(Exchange.Omitted(rich, ExchangeFormat.Json).Length == 1);
    }

    public static void ForeignFiles()
    {
        Map Md(string text, out string[] notes) { var i = Exchange.Parse(Encoding.UTF8.GetBytes(text), ExchangeFormat.Markdown, "Soubor"); notes = i.Notes; return i.Map; }
        var map = Md("---\ntitle: x\n---\nÚvod\n\nHlavní\n======\n\nText **tučně** a [odkaz](http://a.cz).\n\n## Část\n* a\n    * b\n* c\n\n1. první\n2) druhá\n\n```\nkód\n```\n", out var notes);
        Check(Outline(map.Active, false).Replace('\u0001', ' ') == "0|Soubor| 1|Hlavní| 2|Část| 3|a| 4|b| 3|c| 3|první| 3|druhá| ", Outline(map.Active, false));
        Check(notes.Length == 4, string.Join("; ", notes));
        Check(Reject(() => Md("- a\n    - b\n  - c", out _)).Contains("řádku 3"));
        Reject(() => Md("", out _));
        Reject(() => Md("\n\n", out _));
        Reject(() => Md("# " + new string('x', 5000), out _));
        Reject(() => Exchange.Parse([0xc3, 0x28], ExchangeFormat.Markdown, "x"));
        Check(Exchange.Parse([0xff, 0xfe, .. Encoding.Unicode.GetBytes("# Žába")], ExchangeFormat.Markdown, "x").Map.Nodes[0].Text == "Žába");
        Reject(() => Md(string.Concat(Enumerable.Range(0, 300).Select(i => new string(' ', i * 2) + "- x\n")), out _));

        ImportedMap Opml(string body) => Exchange.Parse(Encoding.UTF8.GetBytes($"<opml version=\"1.0\"><body>{body}</body></opml>"), ExchangeFormat.Opml, "Soubor");
        var foreign = Opml("<outline text=\"A\" type=\"rss\" xmlUrl=\"http://a.cz\"><outline text=\"B\" _note=\"p\"/></outline><outline text=\"C\"/>");
        Check(foreign.Map.Nodes.Length == 4 && foreign.Notes.Length > 0);
        Reject(() => Opml(""));
        Reject(() => Opml("<outline text=\"A\">"));
        Reject(() => Opml(string.Concat(Enumerable.Repeat("<outline text=\"x\">", 400)) + string.Concat(Enumerable.Repeat("</outline>", 400))));
        Reject(() => Exchange.Parse("<!DOCTYPE a [<!ENTITY x \"y\">]><opml><body><outline text=\"&x;\"/></body></opml>"u8.ToArray(), ExchangeFormat.Opml, "x"));
        Reject(() => Exchange.Parse("<html/>"u8.ToArray(), ExchangeFormat.Opml, "x"));

        string good = Encoding.UTF8.GetString(Exchange.Serialize(Samples()[2], ExchangeFormat.Json, ""));
        void Bad(Action<JsonObject> edit, string expected)
        {
            var json = JsonNode.Parse(good)!.AsObject();
            edit(json);
            string message = Reject(() => Exchange.Parse(Encoding.UTF8.GetBytes(json.ToJsonString()), ExchangeFormat.Json, "x"), expected);
            Check(message.Contains(expected), $"čekáno „{expected}“, přišlo „{message}“");
        }
        JsonObject First(JsonObject j) => j["sheets"]![0]!["topics"]![0]!.AsObject();
        Bad(j => j["format"] = "jiný", "není výměnný JSON");
        Bad(j => j["version"] = ExchangeJson.Version + 1, "verzi");
        Bad(j => j["sheets"] = new JsonArray(), "žádný list");
        Bad(j => j["cizí"] = 1, "neznámou položku");
        Bad(j => First(j)["children"]![0]!["id"] = "t1", "opakuje");
        Bad(j => First(j)["children"]![0]!["progress"] = 101, "Průběh");
        Bad(j => First(j)["children"]![0]!["priority"] = 9, "Priorita");
        Bad(j => First(j).Remove("text"), "chybný zápis");
        Bad(j => j["sheets"]![0]!["relations"]![0]!["to"] = "t99", "Vztah");
        Bad(j => First(j)["target"] = new JsonObject { ["topic"] = "t99" }, "neexistující téma");
        Bad(j => First(j)["children"]!.AsArray().Add(null), "prázdnou položku");
        Reject(() => Exchange.Parse(Encoding.UTF8.GetBytes(good[..^20]), ExchangeFormat.Json, "x"));
        Reject(() => Exchange.Parse(Encoding.UTF8.GetBytes(good.Replace($"\"version\": {ExchangeJson.Version}", $"\"version\": {ExchangeJson.Version}, \"version\": {ExchangeJson.Version}")), ExchangeFormat.Json, "x"));
        Reject(() => Exchange.Parse("[]"u8.ToArray(), ExchangeFormat.Json, "x"));
        var soft = JsonNode.Parse(good)!.AsObject();
        First(soft)["icon"] = "neznámá";
        First(soft)["link"] = "file:///c:/tajne.txt";
        var loose = Exchange.Parse(Encoding.UTF8.GetBytes(soft.ToJsonString()), ExchangeFormat.Json, "x");
        Check(loose.Notes.Length == 2 && loose.Map.Nodes[0] is { Link: "", GraphicIcon: null });

        // Příklad z dokumentace formátu se musí načíst beze zbytku.
        string? doc = Find("docs/MASTERMIND_JSON.md");
        if (doc != null)
        {
            string text = File.ReadAllText(doc).ReplaceLineEndings("\n");
            int from = text.IndexOf("```json\n") + 8;
            var example = Exchange.Parse(Encoding.UTF8.GetBytes(text[from..text.IndexOf("\n```", from)]), ExchangeFormat.Json, "x");
            Check(example.Notes.Length == 0 && example.Map.Sheets.Count() == 2);
        }
    }

    private static string? Find(string relative)
    {
        for (var at = new DirectoryInfo(Environment.CurrentDirectory); at != null; at = at.Parent)
            if (File.Exists(Path.Combine(at.FullName, relative))) return Path.Combine(at.FullName, relative);
        return null;
    }

    public static void Files() => InFolder(root =>
    {
        var map = Samples()[2];
        foreach (var format in Formats)
        {
            string path = Path.Combine(root, "mapa" + Exchange.Extension(format));
            Exchange.Write(map, path, format);
            Check(Exchange.Read(path).Map.Nodes.Length >= map.Nodes.Length);
            byte[] before = File.ReadAllBytes(path);
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                bool failed = false;
                try { Exchange.Write(Samples()[0], path, format); }
                catch (Exception e) when (MapFile.Expected(e)) { failed = true; }
                Check(failed, "Zápis do používaného souboru měl selhat");
            }
            Check(File.ReadAllBytes(path).AsSpan().SequenceEqual(before) && Directory.GetFiles(root, "*.tmp").Length == 0, "Chyba zápisu poškodila cíl");
            Reject(() => Exchange.Write(map, Path.Combine(root, "mapa.txt"), format));
        }
        Reject(() => Exchange.Read(Path.Combine(root, "mapa.mmind")));
        using (var big = File.Create(Path.Combine(root, "velky.json"))) big.SetLength(MapFile.Limit + 1);
        Reject(() => Exchange.Read(Path.Combine(root, "velky.json")));
    });

    public static void Svg(string? folder) => InFolder(root =>
    {
        var maps = Samples().Append(Large(200)).Append(Decorated()).ToArray();
        for (int i = 0; i < maps.Length; i++)
        {
            string path = Path.Combine(folder ?? root, $"mapa-{i + 1}.svg");
            Export.WriteSvg(maps[i], path);
            if (folder != null) Export.Write(maps[i], Path.ChangeExtension(path, ".png"), false);
            var svg = XDocument.Load(path).Root!;
            Check(svg.Name.LocalName == "svg" && svg.Attribute("viewBox")!.Value == $"0 0 {svg.Attribute("width")!.Value} {svg.Attribute("height")!.Value}", svg.Attribute("viewBox")?.Value);
            var ground = svg.Elements().First();
            Check(ground.Name.LocalName == "rect" && ground.Attribute("transform") == null && ground.Attribute("width")!.Value == svg.Attribute("width")!.Value
                && ground.Attribute("height")!.Value == svg.Attribute("height")!.Value, "Pozadí nepokrývá celý obrázek");
            var names = svg.Descendants().Select(e => e.Name.LocalName).ToArray();
            Check(!names.Contains("script") && names.Contains("image") == maps[i].Nodes.Any(n => n.HasPicture) && !names.Contains("foreignObject"), "SVG obsahuje obrázek nebo skript");
            Check(names.Contains("text") && names.Count(n => n is "path" or "rect" or "ellipse") >= maps[i].Nodes.Length);
            Check(svg.Descendants().Attributes().Where(a => a.Name.LocalName == "href").All(a => a.Value[0] == '#' || a.Value.StartsWith("data:image/")), "SVG odkazuje ven");
            Check(svg.Descendants().Attributes("font-weight").Select(a => a.Value).Distinct().SequenceEqual(["700"]), "Tučné písmo nemá stejnou váhu jako v mapě");
            Check(svg.Descendants().Where(e => e.Name.LocalName == "text").Attributes("x").All(a => char.IsAsciiDigit(a.Value[^1])));
        }
        var control = maps[0].Change([maps[0].RootId], n => n with { Text = "A\u0002B" });
        Check(XDocument.Load(new MemoryStream(Export.Svg(control))).Descendants().Any(e => e.Name.LocalName == "text"));
    });

    /// <summary>Obrázek, vlastní ikona, grafické objekty, průhlednost a přerušovaný obrys na jednom listu.</summary>
    private static Map Decorated()
    {
        using var bitmap = new SKBitmap(120, 60);
        bitmap.Erase(SKColors.Teal);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        var map = Topic(Samples()[0], null, "Volné", out var free);
        var ids = map.Nodes.Where(n => n.ParentId == map.RootId).Select(n => n.Id).ToArray();
        map = map.Change([ids[0]], n => n with { Picture = Picture.Load(data.ToArray()), HasPicture = true, GraphicIcon = NodeIcon.FromCustom(IconLibrary.LoadAndValidatePng(data.ToArray(), "Vlastní")) });
        map = map.Change([ids[1]], n => n with { GraphicIcon = NodeIcon.FromBuiltIn(IconLibrary.BuiltIn[3].Id), LocalStyle = new() { Fill = 0xffcc00, Ink = 0x222222, Stroke = Stroke.Dashed, Border = 0xcc0000, Weight = 3, Shape = Shape.Ellipse, Opacity = 50 } });
        map = map with { Graphics = [new(Guid.NewGuid(), GraphicKind.Boundary, [ids[2], .. map.Nodes.Where(n => n.ParentId == ids[2]).Select(n => n.Id)]) { Text = "Ohraničení" },
            new(Guid.NewGuid(), GraphicKind.Callout, [free]) { Text = "Komentář" }] };
        map.Validate();
        return map;
    }

    private static PrintTarget Printer(string name = "Zkušební") => new(name,
        [new("A4", 827, 1169), new("A3", 1169, 1654)], 0, _ => (17, 17, 17, 40));

    public static void Pages()
    {
        var a4 = Printer().Papers[0];
        foreach (var map in Samples().Append(Large(200)))
        {
            var scene = new Geometry(map);
            foreach (bool landscape in new[] { false, true })
            {
                var one = PrintLayout.Create(map, scene, a4, landscape, 10, null, (17, 17, 17, 40));
                Check(one.Pages.Length == 1 && one.Scale <= 2 && one.Pages[0].Contains(scene.Bounds), "Celá mapa není na jedné straně");
                Check(one.Paper == (landscape ? new SizeF(1169, 827) : new SizeF(827, 1169)));
                Check(one.Area.Left >= 39 && one.Area.Right <= one.Paper.Width - 39 && one.Area.Bottom <= one.Paper.Height - 39);
                foreach (int percent in new[] { 60, 100 })
                {
                    var plan = PrintLayout.Create(map, scene, a4, landscape, 10, percent, default);
                    Check(plan.Scale == percent / 100f && plan.Pages.Length <= plan.Columns * plan.Rows);
                    Check(Math.Abs(plan.Pages[0].Width * plan.Scale * PrintLayout.Hundredths - plan.Area.Width) < .1f);
                    // Strany se nepřekrývají a bod uvnitř každého tématu leží právě na jedné z nich.
                    foreach (var box in scene.Boxes.Values)
                        Check(plan.Pages.Count(p => p.Contains(box.Bounds.MidX + .37f, box.Bounds.MidY + .37f)) == 1, "Téma není právě na jedné straně");
                    for (int i = 0; i < plan.Pages.Length; i++)
                    {
                        using var picture = plan.Render(map, scene, i, new(300, (int)(300 * plan.Area.Height / plan.Area.Width)));
                        int background = picture.GetPixel(0, 0).ToArgb();
                        bool drawn = false;
                        for (int y = 0; y < picture.Height && !drawn; y++)
                            for (int x = 0; x < picture.Width && !drawn; x++) drawn = picture.GetPixel(x, y).ToArgb() != background;
                        Check(drawn, $"Strana {i + 1} je prázdná");
                    }
                }
            }
        }
        var big = Large(200);
        var place = new Geometry(big);
        Check(PrintLayout.Create(big, place, a4, false, 10, 100).Pages.Length > 1);
        Check(Reject(() => PrintLayout.Create(big, place, a4, false, 50, 400)).Contains("stran"));
        Reject(() => PrintLayout.Create(big, place, new("Štítek", 200, 200), false, 40, null));

        // Tisk kreslí stejný výřez jako náhled a posune ho o okraj, kam tiskárna nedosáhne.
        var sample = Samples()[0];
        var geometry = new Geometry(sample);
        var layout = PrintLayout.Create(sample, geometry, a4, false, 10, null);
        using var paper = new Bitmap(827, 1169);
        paper.SetResolution(100, 100);
        using (var g = Graphics.FromImage(paper))
        {
            g.Clear(Color.White);
            layout.Print(g, sample, geometry, 0, new(17, 17), 100);
        }
        Rectangle area = Rectangle.Round(layout.Area);
        int back = unchecked((int)0xff000000) | sample.Background;
        Check(paper.GetPixel(area.Left - 17 + 3, area.Top - 17 + 3).ToArgb() == back && paper.GetPixel(area.Left - 17 - 3, area.Top).ToArgb() == Color.White.ToArgb());
        Check(paper.GetPixel(area.Right - 17 - 3, area.Bottom - 17 - 3).ToArgb() == back && paper.GetPixel(area.Right - 17 + 3, area.Bottom - 17 - 3).ToArgb() == Color.White.ToArgb());
    }

    private static IEnumerable<Control> Children(Control c) => c.Controls.Cast<Control>().SelectMany(x => Children(x).Prepend(x));

    private static Form Host(string root, out Workspace w, bool dark, Size size)
    {
        var form = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ShowInTaskbar = false, Location = Point.Empty, ClientSize = size };
        w = new Workspace(root);
        form.Controls.Add(w);
        w.Theme(dark);
        form.Show();
        Application.DoEvents();
        return form;
    }

    private static void Settle()
    {
        for (int i = 0; i < 15; i++) { Application.DoEvents(); Thread.Sleep(20); }
    }

    private static void Shot(Form form, string? folder, string name)
    {
        if (folder == null) return;
        form.Activate();
        Settle();
        using var image = new Bitmap(form.Width, form.Height);
        using (var g = Graphics.FromImage(image)) g.CopyFromScreen(form.Location, Point.Empty, form.Size);
        image.Save(Path.Combine(folder, name + ".png"));
    }

    /// <summary>Popisky, tlačítka a pole dialogu musí být celé vidět.</summary>
    private static void Fits(Form dialog, string name)
    {
        foreach (var c in Children(dialog).Where(c => c.Visible && c is ButtonBase or Label or ComboBox or ThemedNumberBox or TextBox && c.Text != ""))
        {
            var parent = c.Parent!;
            Check(parent.ClientRectangle.Contains(c.Bounds) || parent is TableLayoutPanel { AutoScroll: true } or ThemedNumberBox or NumericUpDown, $"{name}: „{c.Text}“ přesahuje {c.Bounds} v {parent.ClientSize}");
            if (c is Label or ButtonBase)
            {
                var need = TextRenderer.MeasureText(c.Text, c.Font, new(c.Width, 0), TextFormatFlags.WordBreak);
                Check(need.Height <= c.Height + 2, $"{name}: text „{c.Text}“ je oříznutý ({need.Height} > {c.Height})");
            }
        }
    }

    public static void Dialogs(string? folder) => InFolder(root =>
    {
        foreach (bool dark in new[] { false, true })
        {
            string look = dark ? "tmavy" : "svetly";
            string data = Directory.CreateDirectory(Path.Combine(root, look)).FullName;
            using var form = Host(data, out var w, dark, new(1500, 860));
            w.LoadMap(Samples()[2], null, false);
            Settle();
            Shot(form, folder, "okno-" + look);
            form.ClientSize = new(900, 640);
            Shot(form, folder, "okno-male-" + look);
            form.ClientSize = new(1500, 860);
            Children(w).OfType<ToolActionButton>().Single(b => b.AccessibleName == "Soubor").PerformClick();
            Shot(form, folder, "nabidka-" + look);
            foreach (var menu in typeof(Workspace).GetFields(Hidden).Select(f => f.GetValue(w)).OfType<ToolStripDropDown>()) menu.Close();

            var foreign = Exchange.Parse(Encoding.UTF8.GetBytes("# Dovolená\n\nText **tučně** a [odkaz](http://a.cz).\n\n- Doprava\n  - Vlak\n- Ubytování\n- Výlety\n  - Hrad\n  - Jezero\n"), ExchangeFormat.Markdown, "Dovolená");
            using (var dialog = w.ImportDialog(foreign, "Dovolená.md"))
            {
                dialog.StartPosition = FormStartPosition.Manual;
                dialog.Location = new(40, 40);
                dialog.Show(form);
                Settle();
                Fits(dialog, "Import");
                Check(Children(dialog).OfType<Label>().Any(l => l.Text.Contains("Počet témat: 7")) && Children(dialog).OfType<PictureBox>().Single().Image != null);
                Check(((Button)dialog.AcceptButton!).Text == "Vytvořit mapu" && ((Button)dialog.CancelButton!).Text == "Zrušit");
                Shot(dialog, folder, "import-" + look);
            }

            w.LoadMap(Large(60), null, false);
            using (var dialog = w.PrintDialog(["Zkušební", "Vypnutá"], name => name == "Vypnutá" ? throw new InvalidDataException("Tiskárna „Vypnutá“ není dostupná.") : Printer(name)))
            {
                dialog.StartPosition = FormStartPosition.Manual;
                dialog.Location = new(40, 40);
                dialog.Show(form);
                Settle();
                var panel = Children(dialog).OfType<PrintPanel>().Single();
                var print = Children(dialog).OfType<FluentButton>().Single(b => b.Text == "Vytisknout");
                T Field<T>(string name) where T : Control => Children(panel).OfType<T>().Single(c => (c as ThemedNumberBox)?.Input.AccessibleName == name || c.AccessibleName == name);
                Fits(dialog, "Tisk");
                Check(panel.Plan is { Pages.Length: 1 } && print.Enabled && panel.Range == (0, 0));
                Shot(dialog, folder, "tisk-" + look);
                Field<FluentComboBox>("Velikost mapy").SelectedIndex = 1;
                Settle();
                int pages = panel.Plan!.Pages.Length;
                Check(pages > 1 && panel.Range == (0, pages - 1), $"Stran {pages}, rozsah {panel.Range}");
                Children(panel).OfType<FluentButton>().Single(b => b.Text.StartsWith("Další")).PerformClick();
                Check(panel.PreviewPage == 1);
                Fits(dialog, "Tisk více stran");
                Shot(dialog, folder, "tisk-vice-" + look);
                Field<ThemedNumberBox>("Tisknout od strany").Input.Value = 2;
                Field<ThemedNumberBox>("Tisknout do strany").Input.Value = 1;
                Check(panel.Range == (0, 0), "Rozsah musí zůstat platný");
                bool wide = panel.Landscape;
                Field<FluentComboBox>("Orientace").SelectedIndex = wide ? 0 : 1;
                Check(panel.Landscape != wide && panel.Plan!.Paper.Width > panel.Plan.Paper.Height != wide);
                Field<FluentComboBox>("Papír").SelectedIndex = 1;
                Check(panel.Plan!.Paper.Width >= 1169);
                Field<FluentComboBox>("Papír").SelectedIndex = 0;
                Field<ThemedNumberBox>("Okraje v milimetrech").Input.Value = 50;
                Field<ThemedNumberBox>("Měřítko v procentech").Input.Value = 400;
                Check(panel.Plan == null && !print.Enabled && panel.Message.Contains("stran"));
                Settle();
                Shot(dialog, folder, "tisk-moc-stran-" + look);
                Field<ThemedNumberBox>("Okraje v milimetrech").Input.Value = 10;
                Field<ThemedNumberBox>("Měřítko v procentech").Input.Value = 100;
                Check(panel.Plan != null && print.Enabled);
                Field<FluentComboBox>("Tiskárna").SelectedIndex = 1;
                Check(panel.Plan == null && !print.Enabled && panel.Message.Contains("není dostupná"));
                dialog.Size = dialog.MinimumSize;
                Field<FluentComboBox>("Tiskárna").SelectedIndex = 0;
                Settle();
                Fits(dialog, "Tisk v malém okně");
                Shot(dialog, folder, "tisk-maly-" + look);
            }
            w.DiscardForAppClose();
        }
    });

    public static void Import() => InFolder(root =>
    {
        using var form = Host(Directory.CreateDirectory(Path.Combine(root, "data")).FullName, out var w, false, new(1200, 800));
        w.LoadMap(Samples()[0], null, false);
        string open = Outline(w.Document.Active), text = "";
        Workspace.Prompt = (message, _) => { text = message; return DialogResult.OK; };
        int Tabs() => ((System.Collections.ICollection)typeof(Workspace).GetField("sessions", Hidden)!.GetValue(w)!).Count;
        int before = Tabs();

        string bad = Path.Combine(root, "vadny.json");
        File.WriteAllText(bad, "{");
        Check(!w.Import(bad, (_, _) => throw new InvalidOperationException("Vadný soubor nesmí dojít k potvrzení")) && text.Contains("JSON"));
        Check(Tabs() == before && Outline(w.Document.Active) == open);
        string good = Path.Combine(root, "dobry.json");
        Exchange.Write(Samples()[2], good, ExchangeFormat.Json);
        Check(!w.Import(good, (_, _) => false) && Tabs() == before && Outline(w.Document.Active) == open);
        byte[] source = File.ReadAllBytes(good);
        Check(w.Import(good, (_, name) => name == "dobry.json") && Tabs() == before + 1);
        Check(w.Document.Sheets.Count() == 2 && w.Document.Nodes.Any(n => n.Text == "Úkol") && File.ReadAllBytes(good).AsSpan().SequenceEqual(source));
        Check(w.ConfirmOmitted(ExchangeFormat.Markdown) && text.Contains("Vztahy: 1") && text.Contains(".mmind"));
        string saved = Path.Combine(root, "ulozena.mmind");
        MapFile.Write(saved, w.Document, null);
        Check(MapFile.Read(saved, out _).Map.Sheets.Count() == 2);
        w.DiscardForAppClose();
    });
}
