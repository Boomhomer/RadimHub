using System.Text;

namespace RadimHub.Mastermind;

internal enum ExchangeFormat { Json, Markdown, Opml }

/// <summary>Načtený výměnný soubor. Mapa je nová a na zdroji nezávislá; Notes říkají, co se nepřevzalo.</summary>
internal sealed record ImportedMap(Map Map, ExchangeFormat Format, string[] Notes);

/// <summary>
/// Výměna map s jinými programy (docs/MASTERMIND_0_8_0_PLAN.md). Úplným dokumentem zůstává .mmind;
/// tyto formáty nesou obsah a o vynechaném vždy řeknou.
/// </summary>
internal static class Exchange
{
    internal const string ImportFilter = "Výměnné soubory (*.json;*.md;*.markdown;*.opml)|*.json;*.md;*.markdown;*.opml";

    public static string Name(ExchangeFormat format) => format switch
    {
        ExchangeFormat.Json => "JSON", ExchangeFormat.Markdown => "Markdown", _ => "OPML"
    };

    public static string Extension(ExchangeFormat format) => format switch
    {
        ExchangeFormat.Json => ".json", ExchangeFormat.Markdown => ".md", _ => ".opml"
    };

    /// <summary>Webový odkaz se přenáší, místní cesta k souboru ne.</summary>
    internal static bool IsWeb(string link) => Uri.TryCreate(link, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";

    /// <summary>Co výstup vynechá, s počtem tam, kde ho mapa má.</summary>
    public static string[] Omitted(Map map, ExchangeFormat format)
    {
        bool json = format == ExchangeFormat.Json;
        var sheets = json ? map.Sheets.ToArray() : [map.Active];
        var nodes = sheets.SelectMany(s => s.Nodes).ToArray();
        var ids = map.Sheets.SelectMany(s => s.Nodes).Select(n => n.Id).Concat(map.Sheets.Select(s => s.SheetId)).ToHashSet();
        var lines = new List<string>();
        void Add(string what, int count) { if (count > 0) lines.Add($"{what}: {count}"); }
        if (!json) Add("Další listy mapy", map.Others.Length);
        Add("Obrázky", nodes.Count(n => n.HasPicture));
        Add("Přílohy", nodes.Sum(n => n.Attachments.Length));
        Add("Vlastní ikony", nodes.Count(n => n.GraphicIcon?.Custom != null));
        Add("Ohraničení, souhrny a komentáře", sheets.Sum(s => s.Graphics.Length));
        Add("Poznámky s formátováním (přenese se jen text)", nodes.Count(n => n.RichNote is { HasFormatting: true }));
        if (json)
        {
            Add("Odkazy na soubory v počítači", nodes.Count(n => n.Link.Length > 0 && !IsWeb(n.Link)));
            Add("Interní odkazy do jiných map nebo na chybějící cíl", nodes.Count(n => n.InternalLink is { } link && !ids.Contains(TargetOf(link))));
        }
        else
        {
            Add("Podtitulky", nodes.Count(n => n.Subtitle.Length > 0));
            Add("Štítky", nodes.Sum(n => n.Tags.Length));
            Add("Stavy", nodes.Count(n => n.Status.Length > 0));
            Add("Průběhy", nodes.Count(n => n.Progress != null));
            Add("Priority", nodes.Count(n => n.Priority > 0));
            Add("Zaškrtávátka", nodes.Count(n => n.Done != null));
            Add("Vlastní pole", nodes.Sum(n => n.Fields.Length));
            Add("Ikony z galerie", nodes.Count(n => n.GraphicIcon?.BuiltInId != null || n.Icon != Symbol.None));
            Add("Odkazy", nodes.Count(n => n.Link.Length > 0) + nodes.Count(n => n.InternalLink != null));
            Add("Vztahy", sheets.Sum(s => s.Relations.Length));
            Add("Popisky vstupních šipek", nodes.Count(n => !string.IsNullOrEmpty(n.IncomingLabel)));
            Add("Popisky os matice", sheets.Count(s => s.AxisLabels.Length > 0));
            Add("Volná témata (po načtení se připojí ke společnému kořeni)", nodes.Count(n => n.ParentId == null) - 1);
        }
        lines.Add("Barvy, písma, motiv a ruční rozmístění");
        return [.. lines];
    }

    internal static Guid TargetOf(InternalLink link) => link.Kind switch
    {
        InternalLinkKind.Node => link.TargetNodeId ?? default,
        InternalLinkKind.Sheet => link.TargetSheetId ?? default,
        _ => default
    };

    public static byte[] Serialize(Map map, ExchangeFormat format, string title) => format switch
    {
        ExchangeFormat.Json => ExchangeJson.Write(map),
        ExchangeFormat.Markdown => Encoding.UTF8.GetBytes(ExchangeMarkdown.Write(map.Active)),
        _ => ExchangeOpml.Write(map.Active, title)
    };

    public static void Write(Map map, string path, ExchangeFormat format)
    {
        map.Validate();
        byte[] bytes = Serialize(map, format, Path.GetFileNameWithoutExtension(path));
        Export.Publish(path, Extension(format), output => output.Write(bytes));
    }

    /// <summary>Načte soubor do nové mapy. Na disk nic nezapisuje a vadný vstup odmítne celý.</summary>
    public static ImportedMap Read(string path)
    {
        RadimHub.Restore.LocalStoragePath.Require(path);
        ExchangeFormat format = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".json" => ExchangeFormat.Json,
            ".md" or ".markdown" => ExchangeFormat.Markdown,
            ".opml" => ExchangeFormat.Opml,
            _ => throw new InvalidDataException("Vyberte soubor JSON, Markdown nebo OPML.")
        };
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length > MapFile.Limit) throw new InvalidDataException("Soubor je větší než 16 MiB.");
        byte[] bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return Parse(bytes, format, Path.GetFileNameWithoutExtension(path));
    }

    internal static ImportedMap Parse(byte[] bytes, ExchangeFormat format, string name)
    {
        var result = format switch
        {
            ExchangeFormat.Json => ExchangeJson.Read(bytes),
            ExchangeFormat.Markdown => ExchangeMarkdown.Read(DecodeText(bytes), name),
            _ => ExchangeOpml.Read(bytes, name)
        };
        result.Map.Validate();
        MapFile.CheckContentSize(result.Map, null);
        return result;
    }

    /// <summary>Obrázek prvního listu do náhledu importu.</summary>
    internal static Bitmap Picture(Map map, Size size)
    {
        var scene = new Geometry(map);
        var bounds = SkiaSharp.SKRect.Inflate(scene.Bounds, 40, 40);
        float scale = Math.Min(1.5f, Math.Min(size.Width / bounds.Width, size.Height / bounds.Height));
        return new PrintLayout(default, default, 1, 1, 1, [bounds]).Render(map, scene, 0,
            new(Math.Max(1, (int)(bounds.Width * scale)), Math.Max(1, (int)(bounds.Height * scale))));
    }

    internal static string DecodeText(byte[] bytes)
    {
        try
        {
            if (bytes is [0xff, 0xfe, ..]) return new UnicodeEncoding(false, true, true).GetString(bytes, 2, bytes.Length - 2);
            if (bytes is [0xfe, 0xff, ..]) return new UnicodeEncoding(true, true, true).GetString(bytes, 2, bytes.Length - 2);
            int skip = bytes is [0xef, 0xbb, 0xbf, ..] ? 3 : 0;
            return new UTF8Encoding(false, true).GetString(bytes, skip, bytes.Length - skip);
        }
        catch (DecoderFallbackException) { throw new InvalidDataException("Soubor není v kódování UTF-8. Uložte ho v něm a import zopakujte."); }
    }

    internal static string Lines(string text) => text.ReplaceLineEndings("\n");
}

/// <summary>Téma osnovy při importu.</summary>
internal sealed class OutlineItem(string text)
{
    public string Text { get; set; } = text;
    public string Note { get; set; } = "";
    public List<OutlineItem> Children { get; } = [];
}

/// <summary>Sbírá, co se z cizího souboru nepřevzalo, i s místem prvního výskytu.</summary>
internal sealed class ImportNotes
{
    private readonly List<(string What, int Count, int Line)> found = [];

    public void Add(string what, int line = 0)
    {
        int at = found.FindIndex(f => f.What == what);
        if (at < 0) found.Add((what, 1, line));
        else found[at] = found[at] with { Count = found[at].Count + 1 };
    }

    public string[] ToArray() => [.. found.Select(f =>
        f.What + (f.Count > 1 ? $" (výskytů: {f.Count}{(f.Line > 0 ? $", první na řádku {f.Line}" : "")})" : f.Line > 0 ? $" (řádek {f.Line})" : ""))];
}

/// <summary>Skládá nový list z cizího obsahu. Témata dostanou stejný výchozí vzhled jako při ručním přidávání.</summary>
internal sealed class SheetBuilder
{
    private const int MaxDepth = 256, MaxTopics = 10000;
    private readonly List<Node> nodes = [];

    public Node Add(Node? parent, int order, int depth, string text)
    {
        text = Exchange.Lines(text);
        if (depth > MaxDepth) throw new InvalidDataException($"Osnova je příliš hluboká, nejvíc může mít {MaxDepth} úrovní.");
        if (nodes.Count >= MaxTopics) throw new InvalidDataException($"Soubor má víc než {MaxTopics} témat.");
        if (text.Length > 4096) throw new InvalidDataException($"Název tématu je delší než 4096 znaků: {Short(text)}");
        bool root = nodes.Count == 0;
        var style = root ? Map.New().Nodes[0].Style : parent == null ? new Style()
            : parent.Id == nodes[0].Id ? Style.Main(order) : new Style { Line = parent.Style.Line };
        var node = new Node(Guid.NewGuid(), parent?.Id, order, text, style) { InheritStyle = true };
        nodes.Add(node);
        return node;
    }

    /// <summary>Doplní obsah naposledy přidaného tématu.</summary>
    public void Fill(Node content) => nodes[^1] = content;

    public static string CheckNote(string note, string topic)
    {
        note = Exchange.Lines(note);
        if (note.Length > 32000) throw new InvalidDataException($"Poznámka je delší než 32 000 znaků u tématu: {Short(topic)}");
        return note;
    }

    internal static string Short(string text)
    {
        text = text.Replace('\n', ' ');
        return text.Length > 60 ? text[..60] + "…" : text;
    }

    public Map ToMap(string? name, Structure layout)
    {
        var map = Map.New() with { RootId = nodes[0].Id, Nodes = [.. nodes] };
        if (!string.IsNullOrWhiteSpace(name)) map = map with { Name = name };
        map.Validate();
        return Geometry.Switch(PlaceFree(map), layout);
    }

    /// <summary>Volná témata se bez uložené pozice srovnají pod hlavní větev, aby se nepřekrývala.</summary>
    private static Map PlaceFree(Map map)
    {
        var free = map.Nodes.Where(n => n.ParentId == null && n.Id != map.RootId).ToArray();
        if (free.Length == 0) return map;
        var scene = new Geometry(map, true);
        SkiaSharp.SKRect Around(Guid top) => map.Branches([top]).Select(id => scene.Boxes[id].Bounds).Aggregate(SkiaSharp.SKRect.Union);
        var main = Around(map.RootId);
        float y = main.Bottom + Geometry.VerticalGap;
        var moves = new Dictionary<Guid, Position>();
        foreach (var node in free)
        {
            var bounds = Around(node.Id);
            moves[node.Id] = node.Offset.Move(main.Left - bounds.Left, y - bounds.Top);
            y += bounds.Height + Geometry.BranchGap;
        }
        return map.Change(moves.Keys, n => n with { Offset = moves[n.Id] });
    }

    public static Map FromOutline(OutlineItem root)
    {
        var builder = new SheetBuilder();
        void Visit(OutlineItem item, Node? parent, int order, int depth)
        {
            var node = builder.Add(parent, order, depth, item.Text);
            if (item.Note.Length > 0) builder.Fill(node with { Note = CheckNote(item.Note, item.Text) });
            for (int i = 0; i < item.Children.Count; i++) Visit(item.Children[i], node, i, depth + 1);
        }
        Visit(root, null, 0, 0);
        return builder.ToMap(null, Structure.Mind);
    }

    /// <summary>Jediné nejvyšší téma je kořen mapy. Víc nejvyšších témat se připojí k novému kořeni.</summary>
    public static OutlineItem Root(List<OutlineItem> tops, string note, string name)
    {
        if (tops.Count == 1 && note.Length == 0) return tops[0];
        if (tops.Count == 0 && note.Length == 0) throw new InvalidDataException("Soubor neobsahuje žádné téma.");
        var root = new OutlineItem(string.IsNullOrWhiteSpace(name) ? "Importovaná osnova" : name.Trim()) { Note = note };
        root.Children.AddRange(tops);
        return root;
    }
}
