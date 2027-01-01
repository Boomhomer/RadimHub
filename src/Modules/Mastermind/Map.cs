using System.Text.Json.Serialization;

namespace RadimHub.Mastermind;

internal enum Structure { Mind, Tree, Organization, Free, Timeline, Ishikawa, Radial, Process, Matrix, Cycle, Network, FamilyTree, Venn, Concentric, PieChart }
internal enum Shape { Rounded, Rectangle, Capsule, Ellipse, Decision, Data, Preparation, Database, Document }
internal enum ConnectorRoute { Curve, Straight, Orthogonal }
internal enum AnchorSide { Auto, Top, Right, Bottom, Left }
internal enum ProcessDirection { TopDown, LeftRight }
internal enum AlignKind { Left, CenterX, Right, Top, CenterY, Bottom }
internal enum DistributeKind { Horizontal, Vertical }
internal enum Stroke { Solid, Dashed, Dotted }
internal enum Link { Curve, Line, Elbow }
internal enum Alignment { Left, Center, Right }

internal sealed record Style
{
    public Shape Shape { get; init; }
    public int Fill { get; init; } = 0xffffff;
    public int Opacity { get; init; } = 100;
    public int Border { get; init; } = 0xcdd9e7;
    public int Weight { get; init; } = 1;
    public Stroke Stroke { get; init; }
    public string Family { get; init; } = "Segoe UI";
    public int Size { get; init; } = 16;
    public int Ink { get; init; } = 0x233555;
    public bool Bold { get; init; }
    public bool Italic { get; init; }
    public Alignment Align { get; init; } = Alignment.Center;
    public bool Wrap { get; init; } = true;
    public int Padding { get; init; } = 10;
    public Link Link { get; init; }
    public int Line { get; init; } = 0x6987c1;
    public int Thickness { get; init; } = 2;

    [JsonIgnore]
    public bool Valid => Enum.IsDefined(Shape) && Enum.IsDefined(Stroke) && Enum.IsDefined(Align)
        && Enum.IsDefined(Link) && Family is { Length: > 0 and <= 128 } && !Family.Any(char.IsControl)
        && Size is >= 8 and <= 96 && Padding is >= 0 and <= 64 && Weight is >= 0 and <= 12
        && Thickness is >= 1 and <= 12 && Opacity is >= 0 and <= 100
        && new[] { Fill, Border, Ink, Line }.All(c => c is >= 0 and <= 0xffffff);

    public static Style Main(int index)
    {
        int[] colors = [0x385ac9, 0x06796f, 0x8841aa, 0xb44b29, 0x286897];
        int color = colors[index % colors.Length];
        return new() { Bold = true, Fill = color, Ink = 0xffffff, Line = color,
            Weight = 0, Size = 18, Thickness = 3, Padding = 14 };
    }
}

internal readonly record struct Position(float X, float Y)
{
    public Position Move(float x, float y) => new(X + x, Y + y);
    [JsonIgnore]
    public bool Valid => float.IsFinite(X) && float.IsFinite(Y) && Math.Abs(X) <= 100000000 && Math.Abs(Y) <= 100000000;
}

internal sealed record Node(Guid Id, Guid? ParentId, int Order, string Text, Style Style)
{
    public string Note { get; init; } = "";
    public string Link { get; init; } = "";
    public Symbol Icon { get; init; }
    public int Priority { get; init; }
    public bool? Done { get; init; }
    public bool HasPicture { get; init; }
    [JsonIgnore] public Picture? Picture { get; init; }
    public bool Folded { get; init; }
    public Position Offset { get; init; }
    public Position? Manual { get; init; }
    public Structure? BranchLayout { get; init; }
    public string Subtitle { get; init; } = "";
    public NodeTag[] Tags { get; init; } = [];
    public string Status { get; init; } = "";
    public int? Progress { get; init; }
    public CustomField[] Fields { get; init; } = [];
    public RichNote? RichNote { get; init; }
    public InternalLink? InternalLink { get; init; }
    public AttachmentRef[] Attachments { get; init; } = [];
    public NodeIcon? GraphicIcon { get; init; }
    public StyleOverride? LocalStyle { get; init; }
    public StyleOverride? BranchStyle { get; init; }
    public bool InheritStyle { get; init; }
    public string IncomingLabel { get; init; } = "";
    public ConnectorRoute? IncomingRoute { get; init; }
    public AnchorSide IncomingStartSide { get; init; }
    public AnchorSide IncomingEndSide { get; init; }
    public float IncomingBendOffset { get; init; }
    public Position IncomingLabelOffset { get; init; }
    public int? IncomingColor { get; init; }
    public Stroke? IncomingStroke { get; init; }
    public ArrowEnds? IncomingArrows { get; init; }
    public string BirthDate { get; init; } = "";
    public string DeathDate { get; init; } = "";
    public Guid? PartnerId { get; init; }
    public double? WeightValue { get; init; }

    public bool Equals(Node? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null) return false;
        return Id == other.Id && ParentId == other.ParentId && Order == other.Order
            && Text == other.Text && Equals(Style, other.Style)
            && Note == other.Note && Link == other.Link && Icon == other.Icon
            && Priority == other.Priority && Done == other.Done
            && HasPicture == other.HasPicture && Equals(Picture, other.Picture)
            && Folded == other.Folded && Offset == other.Offset && Manual == other.Manual
            && BranchLayout == other.BranchLayout
            && Subtitle == other.Subtitle && Status == other.Status && Progress == other.Progress
            && (Tags ?? []).SequenceEqual(other.Tags ?? []) && (Fields ?? []).SequenceEqual(other.Fields ?? [])
            && Equals(RichNote, other.RichNote) && Equals(InternalLink, other.InternalLink)
            && (Attachments ?? []).SequenceEqual(other.Attachments ?? [])
            && Equals(GraphicIcon, other.GraphicIcon)
            && Equals(LocalStyle, other.LocalStyle)
            && Equals(BranchStyle, other.BranchStyle)
            && InheritStyle == other.InheritStyle
            && IncomingLabel == other.IncomingLabel
            && IncomingRoute == other.IncomingRoute
            && IncomingStartSide == other.IncomingStartSide
            && IncomingEndSide == other.IncomingEndSide
            && IncomingBendOffset == other.IncomingBendOffset
            && IncomingLabelOffset == other.IncomingLabelOffset
            && IncomingColor == other.IncomingColor
            && IncomingStroke == other.IncomingStroke
            && IncomingArrows == other.IncomingArrows
            && BirthDate == other.BirthDate
            && DeathDate == other.DeathDate
            && PartnerId == other.PartnerId
            && WeightValue == other.WeightValue;
    }

    public override int GetHashCode() => HashCode.Combine(Id, ParentId, Order, Text, Subtitle, Status, Progress, Folded);
}

internal sealed partial record Map(Guid DocumentId, Guid SheetId, Guid RootId, Node[] Nodes)
{
    public Structure Layout { get; init; }
    public ProcessDirection Direction { get; init; }
    public string[] AxisLabels { get; init; } = [];
    public int Background { get; init; } = 0xf6f8fc;
    public MapTheme? Theme { get; init; }

    public static Map New()
    {
        var root = new Node(Guid.NewGuid(), null, 0, "Centrální téma",
            Style.Main(0) with { Fill = 0x182e53, Size = 24, Padding = 21, Shape = Shape.Capsule })
        {
            InheritStyle = true
        };
        return new(Guid.NewGuid(), Guid.NewGuid(), root.Id, [root]);
    }

    private static void ValidateSheet(Sheet sheet, bool loading)
    {
        var (_, rootId, nodes, _, _, layout, background, relations, theme) = sheet;
        static void Check(bool ok)
        {
            if (!ok) throw new InvalidDataException("Neplatná struktura nebo vlastnosti mapy.");
        }
        Check(Enum.IsDefined(layout) && Enum.IsDefined(sheet.ViewMode) && Enum.IsDefined(sheet.Direction)
            && background is >= 0 and <= 0xffffff && nodes is { Length: > 0 and <= 10000 }
            && theme is not { Valid: false }
            && sheet.StyleRules is not { Valid: false }
            && sheet.AxisLabels is { Length: 0 or 4 });
        var ids = new Dictionary<Guid, Node>();
        var order = new HashSet<(Guid?, int)>();
        long characters = 0;
        foreach (var ax in sheet.AxisLabels)
        {
            Check(ax is { Length: <= 80 } && !ax.Any(char.IsControl));
            characters += ax.Length;
        }
        foreach (var n in nodes)
        {
            if (n is null || n.Text is null) throw new InvalidDataException("Chybí uzel nebo text.");
            Check(n.Note is { Length: <= 32000 } && n.Link is { Length: <= 4096 }
                && n.Priority is >= 0 and <= 5 && Enum.IsDefined(n.Icon) && (loading || n.HasPicture == (n.Picture != null)));
            Check(n.RichNote is null || (n.RichNote.Valid && n.Note == n.RichNote.ToPlainText()));
            Check(n.InternalLink is null || n.InternalLink.Valid);
            Check(n.GraphicIcon is null || n.GraphicIcon.Valid);
            if (!loading && n.GraphicIcon?.Custom is { } customIcon)
                Check(customIcon.Bytes != null && customIcon.Bytes.Length <= CustomIconRef.MaxBytes && AttachmentRules.ComputeSha256(customIcon.Bytes) == customIcon.Sha256);
            Check(n.LocalStyle is null || n.LocalStyle.Valid);
            Check(n.BranchStyle is null || n.BranchStyle.Valid);
            if (n.InternalLink != null) characters += n.InternalLink.Label.Length + (n.InternalLink.DocumentLocator?.Length ?? 0);
            Check(n.Attachments is { Length: <= AttachmentRef.MaxPerNode });
            foreach (var att in n.Attachments)
            {
                Check(att is { Valid: true });
                if (!loading)
                    Check(att.Bytes != null && att.Bytes.Length == att.Size && AttachmentRules.ComputeSha256(att.Bytes) == att.Sha256);
                characters += att.Name.Length + att.MediaType.Length;
            }
            Check(n.Subtitle is { Length: <= NodeContentRules.MaxSubtitleLength } && !n.Subtitle.Any(char.IsControl)
                && n.Status is { Length: <= NodeContentRules.MaxStatusLength } && !n.Status.Any(char.IsControl)
                && (n.Progress is null || n.Progress.Value is >= 0 and <= 100)
                && n.Tags is { Length: <= NodeTag.MaxPerNode }
                && n.Fields is { Length: <= CustomField.MaxPerNode });
            var tagNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var tag in n.Tags)
            {
                Check(tag is { Valid: true } && tagNames.Add(tag.Name));
                characters += tag.Name.Length;
            }
            var fieldNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var field in n.Fields)
            {
                Check(field is { Valid: true } && fieldNames.Add(field.Name));
                characters += field.Name.Length + field.Value.Length;
            }
            characters += n.Text.Length + n.Note!.Length + n.Link!.Length + n.Subtitle.Length + n.Status.Length + (n.IncomingLabel?.Length ?? 0)
                + (n.BirthDate?.Length ?? 0) + (n.DeathDate?.Length ?? 0);
            Check(n.Id != Guid.Empty && ids.TryAdd(n.Id, n) && order.Add((n.ParentId, n.Order))
                && n.Order is >= 0 and < int.MaxValue && n.Text.Length <= 4096 && characters <= 2000000
                && n.Style is { Valid: true } && n.Offset.Valid && n.Manual is not { Valid: false }
                && (n.BranchLayout is null || Enum.IsDefined(n.BranchLayout.Value))
                && (!StructureRules.UsesManualPositions(layout) || n.Manual.HasValue)
                && n.IncomingLabel is { Length: <= 4096 }
                && (n.IncomingRoute is null || Enum.IsDefined(n.IncomingRoute.Value))
                && Enum.IsDefined(n.IncomingStartSide) && Enum.IsDefined(n.IncomingEndSide)
                && float.IsFinite(n.IncomingBendOffset) && MathF.Abs(n.IncomingBendOffset) <= 100000f
                && n.IncomingLabelOffset.Valid
                && (n.IncomingColor is null || n.IncomingColor.Value is >= 0 and <= 0xffffff)
                && (n.IncomingStroke is null || Enum.IsDefined(n.IncomingStroke.Value))
                && (n.IncomingArrows is null || Enum.IsDefined(n.IncomingArrows.Value))
                && n.BirthDate is { Length: <= 40 } && !n.BirthDate.Any(char.IsControl)
                && n.DeathDate is { Length: <= 40 } && !n.DeathDate.Any(char.IsControl)
                && (n.WeightValue is null || (double.IsFinite(n.WeightValue.Value) && n.WeightValue.Value > 0 && n.WeightValue.Value <= 1_000_000_000d)));
        }
        foreach (var n in nodes)
        {
            if (n.PartnerId is Guid partnerId)
                Check(partnerId != n.Id && ids.ContainsKey(partnerId));
        }
        var pairs = new HashSet<(Guid, Guid)>();
        foreach (var r in relations)
        {
            Check(r != null && r.From != r.To && ids.ContainsKey(r.From) && ids.ContainsKey(r.To)
                && pairs.Add(r.From.CompareTo(r.To) < 0 ? (r.From, r.To) : (r.To, r.From))
                && r.Label is { Length: <= 4096 } && r.Color is >= 0 and <= 0xffffff
                && r.Thickness is >= 1 and <= 12 && Enum.IsDefined(r.Stroke) && Enum.IsDefined(r.Arrows)
                && Enum.IsDefined(r.Route) && Enum.IsDefined(r.StartSide) && Enum.IsDefined(r.EndSide)
                && float.IsFinite(r.BendOffset) && MathF.Abs(r.BendOffset) <= 100000f
                && r.LabelOffset.Valid);
            characters += r!.Label.Length;
            Check(characters <= 2000000);
        }
        Check(sheet.Graphics.Length <= 10000);
        foreach (var g in sheet.Graphics)
        {
            Check(g != null && Enum.IsDefined(g.Kind) && g.Members is { Length: > 0 } && g.Members.Distinct().Count() == g.Members.Length
                && g.Members.All(ids.ContainsKey) && g.Text is { Length: <= 4096 } && g.Style is { Valid: true } && g.Offset.Valid
                && (g.Kind != GraphicKind.Callout || g.Members.Length == 1)
                && (g.Kind != GraphicKind.Summary || GraphicMembership.ValidSummary(sheet, g.Members)));
            characters += g!.Text.Length;
            Check(characters <= 2000000);
        }
        Check(ids.TryGetValue(rootId, out var root) && root.ParentId == null);
        foreach (var n in nodes)
        {
            var current = n;
            int depth = 0;
            while (current.ParentId is Guid parent)
            {
                if (++depth > 256 || !ids.TryGetValue(parent, out current))
                    throw new InvalidDataException("Cyklus, příliš hluboká větev nebo chybějící rodič.");
            }
        }
    }

    public Map Change(IEnumerable<Guid> ids, Func<Node, Node> edit)
    {
        var set = ids.ToHashSet();
        return this with { Nodes = Nodes.Select(n => set.Contains(n.Id) ? edit(n) : n).ToArray() };
    }

    public int Next(Guid? parent) => Nodes.Where(n => n.ParentId == parent)
        .Select(n => n.Order).DefaultIfEmpty(-1).Max() + 1;

    public Map Add(Guid? parent, Position at, out Guid id)
    {
        if (Layout == Structure.FamilyTree && parent is Guid pid)
        {
            var parentNode = Nodes.FirstOrDefault(n => n.Id == pid);
            if (parentNode?.PartnerId is Guid primaryId && Nodes.Any(n => n.Id == primaryId))
                parent = primaryId;
        }
        id = Guid.NewGuid();
        int order = Next(parent);
        var style = parent == RootId ? Theme?.Main ?? Style.Main(order) : Theme?.Topic ??
            (parent == null ? new Style() : new Style { Line = Nodes.First(n => n.Id == parent).Style.Line });
        string defaultText = parent == null
            ? "Volné téma"
            : Layout == Structure.FamilyTree ? "Nová osoba"
            : Layout == Structure.PieChart && parent == RootId ? "Nová výseč"
            : "Nové téma";
        var child = new Node(id, parent, order, defaultText, style)
        {
            Offset = parent == null ? at : default,
            Manual = StructureRules.UsesManualPositions(Layout) ? at : null,
            WeightValue = Layout == Structure.PieChart && parent == RootId ? 1.0 : null,
            InheritStyle = true
        };
        return this with { Nodes = [.. Nodes.Select(n => n.Id == parent ? n with { Folded = false } : n), child] };
    }

    public Map AddPartner(Guid personId, out Guid partnerId)
    {
        var person = Nodes.FirstOrDefault(n => n.Id == personId)
            ?? throw new InvalidDataException("Vybraná osoba neexistuje.");
        var primary = person.PartnerId is Guid pid && Nodes.FirstOrDefault(n => n.Id == pid) is { } found
            ? found
            : person;
        partnerId = Guid.NewGuid();
        int order = Next(primary.ParentId);
        var partner = new Node(partnerId, primary.ParentId, order, "Partner", primary.Style)
        {
            PartnerId = primary.Id,
            Manual = StructureRules.UsesManualPositions(Layout) && primary.Manual is { } m ? m.Move(180f, 0f) : null,
            InheritStyle = primary.InheritStyle
        };
        return this with { Nodes = [.. Nodes, partner] };
    }

    public Map UnlinkPartner(Guid personId)
    {
        return this with
        {
            Nodes = Nodes.Select(n =>
                n.Id == personId && n.PartnerId != null ? n with { PartnerId = null }
                : n.PartnerId == personId ? n with { PartnerId = null }
                : n).ToArray()
        };
    }

    public HashSet<Guid> Branches(IEnumerable<Guid> ids)
    {
        var children = Nodes.ToLookup(n => n.ParentId);
        var result = new HashSet<Guid>();
        void Visit(Guid id)
        {
            if (result.Add(id)) foreach (var n in children[id]) Visit(n.Id);
        }
        foreach (var id in ids) Visit(id);
        return result;
    }

    public Guid[] Tops(IEnumerable<Guid> selection)
    {
        var set = selection.ToHashSet();
        var byId = Nodes.ToDictionary(n => n.Id);
        return Nodes.Where(n =>
        {
            if (!set.Contains(n.Id)) return false;
            while (n.ParentId is Guid p)
            {
                if (set.Contains(p)) return false;
                n = byId[p];
            }
            return true;
        }).OrderBy(n => n.Order).Select(n => n.Id).ToArray();
    }

    public const float GridStep = 24f;

    public Map Move(IEnumerable<Guid> ids, float dx, float dy) => StructureRules.UsesManualPositions(Layout)
        ? Change(Branches(ids), n => n with { Manual = n.Manual!.Value.Move(dx, dy) })
        : Change(Tops(ids), n => n with { Offset = n.Offset.Move(dx, dy) });

    public Map MoveSnapped(IEnumerable<Guid> ids, float dx, float dy, Guid anchorId, bool snapToGrid)
    {
        if (!snapToGrid || !StructureRules.UsesManualPositions(Layout)) return Move(ids, dx, dy);
        var anchor = Nodes.FirstOrDefault(n => n.Id == anchorId);
        if (anchor?.Manual is not { } pos) return Move(ids, dx, dy);
        float targetX = MathF.Round((pos.X + dx) / GridStep) * GridStep;
        float targetY = MathF.Round((pos.Y + dy) / GridStep) * GridStep;
        return Move(ids, targetX - pos.X, targetY - pos.Y);
    }

    public Map AlignNodes(IEnumerable<Guid> ids, AlignKind kind, Geometry scene)
    {
        if (!StructureRules.UsesManualPositions(Layout)) return this;
        var boxes = ids.Distinct().Where(scene.Boxes.ContainsKey).Select(id => scene.Boxes[id]).ToArray();
        if (boxes.Length < 2) return this;
        float target = kind switch
        {
            AlignKind.Left => boxes.Min(b => b.Bounds.Left),
            AlignKind.Right => boxes.Max(b => b.Bounds.Right),
            AlignKind.CenterX => (boxes.Min(b => b.Bounds.Left) + boxes.Max(b => b.Bounds.Right)) * 0.5f,
            AlignKind.Top => boxes.Min(b => b.Bounds.Top),
            AlignKind.Bottom => boxes.Max(b => b.Bounds.Bottom),
            AlignKind.CenterY => (boxes.Min(b => b.Bounds.Top) + boxes.Max(b => b.Bounds.Bottom)) * 0.5f,
            _ => 0f
        };
        var deltas = new Dictionary<Guid, Position>();
        foreach (var b in boxes)
        {
            float dx = kind switch
            {
                AlignKind.Left => target - b.Bounds.Left,
                AlignKind.Right => target - b.Bounds.Right,
                AlignKind.CenterX => target - b.Bounds.MidX,
                _ => 0f
            };
            float dy = kind switch
            {
                AlignKind.Top => target - b.Bounds.Top,
                AlignKind.Bottom => target - b.Bounds.Bottom,
                AlignKind.CenterY => target - b.Bounds.MidY,
                _ => 0f
            };
            if (MathF.Abs(dx) > 0.01f || MathF.Abs(dy) > 0.01f) deltas[b.Node.Id] = new(dx, dy);
        }
        if (deltas.Count == 0) return this;
        return Change(deltas.Keys, n => n with { Manual = n.Manual!.Value.Move(deltas[n.Id].X, deltas[n.Id].Y) });
    }

    public Map DistributeNodes(IEnumerable<Guid> ids, DistributeKind kind, Geometry scene)
    {
        if (!StructureRules.UsesManualPositions(Layout)) return this;
        var boxes = ids.Distinct().Where(scene.Boxes.ContainsKey).Select(id => scene.Boxes[id]).ToArray();
        if (boxes.Length < 3) return this;
        bool horiz = kind == DistributeKind.Horizontal;
        var sorted = horiz
            ? boxes.OrderBy(b => b.Bounds.Left).ThenBy(b => b.Bounds.Top).ToArray()
            : boxes.OrderBy(b => b.Bounds.Top).ThenBy(b => b.Bounds.Left).ToArray();
        float firstStart = horiz ? sorted[0].Bounds.Left : sorted[0].Bounds.Top;
        float lastEnd = horiz ? sorted[^1].Bounds.Right : sorted[^1].Bounds.Bottom;
        float totalSize = sorted.Sum(b => horiz ? b.Bounds.Width : b.Bounds.Height);
        float gap = (lastEnd - firstStart - totalSize) / (sorted.Length - 1);
        var deltas = new Dictionary<Guid, Position>();
        float cursor = firstStart + (horiz ? sorted[0].Bounds.Width : sorted[0].Bounds.Height) + gap;
        for (int i = 1; i < sorted.Length - 1; i++)
        {
            var b = sorted[i];
            float d = cursor - (horiz ? b.Bounds.Left : b.Bounds.Top);
            if (MathF.Abs(d) > 0.01f)
                deltas[b.Node.Id] = horiz ? new Position(d, 0f) : new Position(0f, d);
            cursor += (horiz ? b.Bounds.Width : b.Bounds.Height) + gap;
        }
        if (deltas.Count == 0) return this;
        return Change(deltas.Keys, n => n with { Manual = n.Manual!.Value.Move(deltas[n.Id].X, deltas[n.Id].Y) });
    }

    public Map ReorderSibling(Guid id, int delta)
    {
        if (delta == 0 || id == RootId) return this;
        var target = Nodes.FirstOrDefault(n => n.Id == id);
        if (target == null) return this;
        var siblings = Nodes.Where(n => n.ParentId == target.ParentId && n.Id != RootId)
            .OrderBy(n => n.Order)
            .ToArray();
        int idx = Array.FindIndex(siblings, n => n.Id == id);
        int swapIdx = idx + (delta > 0 ? 1 : -1);
        if (idx < 0 || swapIdx < 0 || swapIdx >= siblings.Length) return this;
        var a = siblings[idx];
        var b = siblings[swapIdx];
        return this with
        {
            Nodes = Nodes.Select(n =>
                n.Id == a.Id ? n with { Order = b.Order }
                : n.Id == b.Id ? n with { Order = a.Order }
                : n).ToArray()
        };
    }

    public Map Attach(IEnumerable<Guid> ids, Guid target)
    {
        var tops = Tops(ids);
        if (tops.Contains(RootId) || Branches(tops).Contains(target))
            throw new InvalidDataException("Větev nelze připojit sama k sobě ani přesunout kořen.");
        int index = Next(target);
        var orders = tops.ToDictionary(id => id, _ => index++);
        return Change(tops, n => n with { ParentId = target, Order = orders[n.Id], Offset = default })
            .Change([target], n => n with { Folded = false }).PruneGraphics();
    }

    public Map Delete(IEnumerable<Guid> ids)
    {
        if (Layout == Structure.Process) return DeleteProcessSteps(ids);
        if (Layout == Structure.Network) return DeleteNetworkNodes(ids);
        var removed = Branches(ids.Where(id => id != RootId));
        var keptNodes = Nodes
            .Where(n => !removed.Contains(n.Id))
            .Select(n => n.PartnerId is Guid pid && removed.Contains(pid) ? n with { PartnerId = null } : n)
            .ToArray();
        return (this with { Nodes = keptNodes,
            Relations = Relations.Where(r => !removed.Contains(r.From) && !removed.Contains(r.To)).ToArray() }).PruneGraphics();
    }

    private Map DeleteProcessSteps(IEnumerable<Guid> ids)
    {
        var removed = ids.Where(id => id != RootId).ToHashSet();
        if (removed.Count == 0) return this;
        var byId = Nodes.ToDictionary(n => n.Id);
        Guid? SurvivingParent(Guid? parentId)
        {
            var cur = parentId;
            int guard = 0;
            while (cur is Guid pid && removed.Contains(pid) && guard++ < 256)
                cur = byId.TryGetValue(pid, out var p) ? p.ParentId : null;
            return cur;
        }
        // Sestavit nové seznamy potomků v pořadí: smazaný krok se nahradí svými přeživšími potomky.
        var children = Nodes.OrderBy(n => n.Order).ToLookup(n => n.ParentId);
        var newParents = new Dictionary<Guid, Guid?>();
        var newOrders = new Dictionary<Guid, int>();
        var affectedParents = new HashSet<Guid?>();
        foreach (var remId in removed)
            if (byId.TryGetValue(remId, out var rem)) affectedParents.Add(SurvivingParent(rem.ParentId));

        foreach (var parentKey in affectedParents)
        {
            var flattened = new List<Node>();
            void Collect(Guid? pid)
            {
                foreach (var child in children[pid])
                {
                    if (removed.Contains(child.Id)) Collect(child.Id);
                    else flattened.Add(child);
                }
            }
            Collect(parentKey);
            for (int i = 0; i < flattened.Count; i++)
            {
                newParents[flattened[i].Id] = parentKey;
                newOrders[flattened[i].Id] = i;
            }
        }
        var keptNodes = Nodes.Where(n => !removed.Contains(n.Id))
            .Select(n =>
            {
                var updated = newOrders.TryGetValue(n.Id, out int ord)
                    ? n with { ParentId = newParents[n.Id], Order = ord }
                    : n;
                return updated.PartnerId is Guid pid && removed.Contains(pid) ? updated with { PartnerId = null } : updated;
            })
            .ToArray();
        var keptRelations = Relations.Where(r => !removed.Contains(r.From) && !removed.Contains(r.To)).ToArray();
        return (this with { Nodes = keptNodes, Relations = keptRelations }).PruneGraphics();
    }

    private Map DeleteNetworkNodes(IEnumerable<Guid> ids)
    {
        var removed = ids.ToHashSet();
        if (removed.Count == 0) return this;
        var surviving = Nodes.Where(n => !removed.Contains(n.Id)).ToArray();
        if (surviving.Length == 0)
        {
            removed.Remove(RootId);
            surviving = Nodes.Where(n => !removed.Contains(n.Id)).ToArray();
            if (removed.Count == 0) return this;
        }
        Guid newRoot = removed.Contains(RootId)
            ? (surviving.FirstOrDefault(n => n.ParentId == null || removed.Contains(n.ParentId.Value)) ?? surviving[0]).Id
            : RootId;
        int nextTopOrder = surviving.Where(n => n.ParentId == null).Select(n => n.Order).DefaultIfEmpty(-1).Max() + 1;
        var updated = new List<Node>(surviving.Length);
        foreach (var n in surviving)
        {
            var cur = n.PartnerId is Guid partId && removed.Contains(partId) ? n with { PartnerId = null } : n;
            if (cur.Id == newRoot && cur.ParentId != null)
                updated.Add(cur with { ParentId = null, Order = nextTopOrder++ });
            else if (cur.ParentId is Guid pid && removed.Contains(pid))
                updated.Add(cur with { ParentId = null, Order = nextTopOrder++ });
            else
                updated.Add(cur);
        }
        var keptRelations = Relations.Where(r => !removed.Contains(r.From) && !removed.Contains(r.To)).ToArray();
        return (this with { RootId = newRoot, Nodes = [.. updated], Relations = keptRelations }).PruneGraphics();
    }

    internal Map PruneGraphics()
    {
        var ids = Nodes.Select(n => n.Id).ToHashSet();
        var updated = Graphics.Select(g => g with { Members = g.Members.Where(ids.Contains).ToArray() })
            .Where(g => g.Members.Length > 0).ToArray();
        var sheet = Active with { Graphics = updated };
        return this with { Graphics = updated.Where(g => g.Kind != GraphicKind.Summary || GraphicMembership.ValidSummary(sheet, g.Members)).ToArray() };
    }
}

internal sealed class History(Map initial, bool recovered = false)
{
    private readonly List<Map> undo = [];
    private readonly Stack<Map> redo = [];
    private Map? saved = recovered ? null : initial;
    public Map Current { get; private set; } = initial;
    public bool Dirty => saved == null || !ReferenceEquals(saved, Current)
        && !saved.Sheets.SequenceEqual(Current.Sheets);
    public void MarkSaved() => saved = Current;
    public bool CanUndo => undo.Count > 0;
    public bool CanRedo => redo.Count > 0;

    public void Navigate(Guid sheet)
    {
        Current = Current.OpenSheet(sheet);
    }

    public void Apply(Map next)
    {
        next.Validate();
        if (next.SheetId == Current.SheetId && next.Name == Current.Name && next.Others == Current.Others
            && next.Relations == Current.Relations && next.Graphics == Current.Graphics && next.Layout == Current.Layout
            && next.Direction == Current.Direction && (next.AxisLabels ?? []).SequenceEqual(Current.AxisLabels ?? [])
            && next.Background == Current.Background
            && next.Theme == Current.Theme && next.ViewMode == Current.ViewMode
            && Equals(next.StyleRules, Current.StyleRules)
            && next.Nodes.SequenceEqual(Current.Nodes)) return;
        undo.Add(Current);
        if (undo.Count > 100) undo.RemoveAt(0);
        redo.Clear();
        Current = next;
    }

    public void Undo()
    {
        if (!CanUndo) return;
        redo.Push(Current);
        Current = undo[^1];
        undo.RemoveAt(undo.Count - 1);
    }

    public void Redo()
    {
        if (!CanRedo) return;
        undo.Add(Current);
        Current = redo.Pop();
    }
}
