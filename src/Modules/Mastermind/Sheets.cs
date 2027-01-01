using System.Text.Json.Serialization;
using SkiaSharp;

namespace RadimHub.Mastermind;

internal enum Symbol { None, Star, Flag, Idea, Heart, Question, Warning }
internal sealed record Relation(Guid From, Guid To)
{
    public string Label { get; init; } = "";
    public int Color { get; init; } = 0xbb5481;
    public int Thickness { get; init; } = 2;
    public Stroke Stroke { get; init; } = Stroke.Dashed;
    public ArrowEnds Arrows { get; init; } = ArrowEnds.End;
    public ConnectorRoute Route { get; init; } = ConnectorRoute.Curve;
    public AnchorSide StartSide { get; init; } = AnchorSide.Auto;
    public AnchorSide EndSide { get; init; } = AnchorSide.Auto;
    public float BendOffset { get; init; }
    public Position LabelOffset { get; init; }
}
internal sealed record Sheet(Guid SheetId, Guid RootId, Node[] Nodes, string Name, int Order,
    Structure Layout, int Background, Relation[] Relations, MapTheme? Theme = null)
{
    public GraphicObject[] Graphics { get; init; } = [];
    public ViewMode ViewMode { get; init; } = ViewMode.Standard;
    public SheetStyleRules? StyleRules { get; init; }
    public ProcessDirection Direction { get; init; }
    public string[] AxisLabels { get; init; } = [];
}

internal sealed partial record Map
{
    public string Name { get; init; } = "List 1";
    public int Order { get; init; }
    public Relation[] Relations { get; init; } = [];
    public GraphicObject[] Graphics { get; init; } = [];
    public ViewMode ViewMode { get; init; } = ViewMode.Standard;
    public SheetStyleRules? StyleRules { get; init; }
    public Sheet[] Others { get; init; } = [];

    [JsonIgnore]
    public Sheet Active => new(SheetId, RootId, Nodes, Name, Order, Layout, Background, Relations, Theme)
    {
        Graphics = Graphics, ViewMode = ViewMode, StyleRules = StyleRules,
        Direction = Direction, AxisLabels = AxisLabels
    };
    [JsonIgnore]
    public IEnumerable<Sheet> Sheets => Others.Append(Active).OrderBy(s => s.Order);

    public Map OpenSheet(Guid id)
    {
        if (id == SheetId) return this;
        var sheet = Others.Single(s => s.SheetId == id);
        return this with { SheetId = id, Name = sheet.Name, Order = sheet.Order, RootId = sheet.RootId,
            Nodes = sheet.Nodes, Relations = sheet.Relations, Graphics = sheet.Graphics, Layout = sheet.Layout, Background = sheet.Background, Theme = sheet.Theme,
            ViewMode = sheet.ViewMode, StyleRules = sheet.StyleRules,
            Direction = sheet.Direction, AxisLabels = sheet.AxisLabels,
            Others = Sheets.Where(s => s.SheetId != id).ToArray() };
    }

    public Map AddSheet(string name) => New() with { DocumentId = DocumentId, Name = name,
        Order = Sheets.Max(s => s.Order) + 1, Others = Sheets.ToArray() };

    public Map RemoveSheet()
    {
        if (Others.Length == 0) return this;
        var next = OpenSheet(Others[0].SheetId);
        return next with { Others = next.Others.Where(s => s.SheetId != SheetId).ToArray() };
    }

    public Map ToggleRelation(Guid a, Guid b)
    {
        var old = Relations.FirstOrDefault(r => r.From == a && r.To == b || r.From == b && r.To == a);
        return this with { Relations = old == null ? [.. Relations, new(a,b)] : Relations.Except([old]).ToArray() };
    }

    public Map RemoveRelation(Relation relation) => this with
    {
        Relations = Relations.Where(r => r != relation).ToArray()
    };

    public Map ReverseRelation(Relation relation) => this with
    {
        Relations = Relations.Select(r => r == relation
            ? r with { From = r.To, To = r.From, StartSide = r.EndSide, EndSide = r.StartSide, BendOffset = -r.BendOffset }
            : r).ToArray()
    };

    public IEnumerable<(Guid Sheet, Node Node)> Find(string query) => Sheets.SelectMany(s =>
        s.Nodes.Where(n => NodeMatchesQuery(n, query)).Select(n => (s.SheetId, n)));

    private static bool NodeMatchesQuery(Node n, string query)
    {
        if (n.Text.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || n.Subtitle.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || n.Note.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || n.Link.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || n.Status.Contains(query, StringComparison.CurrentCultureIgnoreCase))
            return true;
        foreach (var tag in n.Tags)
            if (tag.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)) return true;
        foreach (var field in n.Fields)
            if (field.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                || field.Value.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                || field.FormatDisplay().Contains(query, StringComparison.CurrentCultureIgnoreCase))
                return true;
        return false;
    }

    public void Validate(bool loading = false)
    {
        if (Others == null || Others.Any(s => s == null) || DocumentId == Guid.Empty)
            throw new InvalidDataException("Neplatný dokument.");
        var ids = new HashSet<Guid> { DocumentId };
        var orders = new HashSet<int>();
        int total = 0;
        int totalAttachments = 0;
        var uniqueAttachmentSizes = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var sheet in Sheets)
        {
            if (sheet.SheetId == Guid.Empty || !ids.Add(sheet.SheetId) || !orders.Add(sheet.Order)
                || sheet.Order is < 0 or >= int.MaxValue || string.IsNullOrWhiteSpace(sheet.Name)
                || sheet.Name.Length > 80 || sheet.Nodes == null || (total += sheet.Nodes.Length) > 10000
                || sheet.Relations == null || sheet.Graphics == null)
                throw new InvalidDataException("Chybná identita, velikost nebo název listu.");
            ValidateSheet(sheet, loading);
            foreach (var node in sheet.Nodes)
            {
                if (!ids.Add(node.Id)) throw new InvalidDataException("Duplicitní identita tématu.");
                foreach (var att in node.Attachments)
                {
                    if (++totalAttachments > AttachmentRef.MaxPerDocument || !ids.Add(att.Id))
                        throw new InvalidDataException("Překročen limit příloh nebo duplicitní identita přílohy.");
                    if (uniqueAttachmentSizes.TryGetValue(att.Sha256, out var existingSize))
                    {
                        if (existingSize != att.Size)
                            throw new InvalidDataException("Nekonzistentní velikost sdílené přílohy.");
                    }
                    else
                    {
                        uniqueAttachmentSizes[att.Sha256] = att.Size;
                    }
                }
            }
            foreach (var graphic in sheet.Graphics)
                if (graphic is null || graphic.Id == Guid.Empty || !ids.Add(graphic.Id))
                    throw new InvalidDataException("Duplicitní identita grafického objektu.");
        }
        if (uniqueAttachmentSizes.Values.Sum() > AttachmentRef.MaxTotalUniqueBytes)
            throw new InvalidDataException($"Součet příloh v dokumentu překračuje limit {AttachmentRef.MaxTotalUniqueBytes / (1024 * 1024)} MiB.");
    }
}

internal sealed record Picture(byte[] Bytes, byte[] Preview)
{
    public bool IsSvg => SafeSvg.LooksLikeSvg(Bytes);

    public static Picture Load(byte[] bytes)
    {
        if (bytes == null || bytes.Length == 0)
            throw new InvalidDataException("Obrázek je prázdný.");
        if (SafeSvg.LooksLikeSvg(bytes))
        {
            var svg = SafeSvg.Parse(bytes, SafeSvg.MaxPictureBytes);
            byte[] preview = SafeSvg.RenderPreviewPng(svg, 320, 200, new SKColor(0x23, 0x35, 0x55));
            return new(bytes.ToArray(), preview);
        }
        using var codec = SKCodec.Create(new MemoryStream(bytes));
        if (codec == null || codec.EncodedFormat is not (SKEncodedImageFormat.Png or SKEncodedImageFormat.Jpeg)
            || (long)codec.Info.Width * codec.Info.Height > 16000000)
            throw new InvalidDataException("Vyberte obrázek PNG, JPEG (do 16 megapixelů) nebo statické SVG (do 512 KiB).");
        using var full = new SKBitmap(codec.Info.Width, codec.Info.Height);
        if (codec.GetPixels(full.Info, full.GetPixels()) != SKCodecResult.Success)
            throw new InvalidDataException("Poškozený obrázek.");
        float scale = Math.Min(1, Math.Min(320f / full.Width, 200f / full.Height));
        using var thumb = full.Resize(new SKImageInfo(Math.Max(1,(int)(full.Width * scale)),
            Math.Max(1,(int)(full.Height * scale))), new SKSamplingOptions(SKFilterMode.Linear));
        using var encoded = thumb.Encode(SKEncodedImageFormat.Png, 100);
        return new(bytes, encoded.ToArray());
    }
}
