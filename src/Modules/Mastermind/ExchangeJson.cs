using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RadimHub.Mastermind;

/// <summary>Veřejný výměnný JSON. Je oddělený od vnitřního map.json a má vlastní verzi (docs/MASTERMIND_JSON.md).</summary>
internal static class ExchangeJson
{
    internal const string FormatName = "radimnexus-mastermind";
    internal const int Version = 1;

    private sealed record Document(string Format, int Version, SheetData[] Sheets);
    private sealed record SheetData(string Name, TopicData[] Topics)
    {
        public string? Id { get; init; }
        public Structure Structure { get; init; }
        public ViewMode? View { get; init; }
        public RelationData[]? Relations { get; init; }
    }
    private sealed record TopicData(string Text)
    {
        public string? Id { get; init; }
        public string? Subtitle { get; init; }
        public string? Note { get; init; }
        public string? Link { get; init; }
        public TargetData? Target { get; init; }
        public string? Status { get; init; }
        public int? Progress { get; init; }
        public int? Priority { get; init; }
        public bool? Done { get; init; }
        public TagData[]? Tags { get; init; }
        public FieldData[]? Fields { get; init; }
        public string? Icon { get; init; }
        public Symbol? Symbol { get; init; }
        public Structure? Structure { get; init; }
        public bool? Collapsed { get; init; }
        public TopicData[]? Children { get; init; }
    }
    private sealed record TagData(string Name) { public string? Color { get; init; } }
    private sealed record FieldData(string Name, CustomFieldType Type, string Value);
    private sealed record TargetData
    {
        public string? Topic { get; init; }
        public string? Sheet { get; init; }
        public string? Label { get; init; }
    }
    private sealed record RelationData(string From, string To)
    {
        public string? Label { get; init; }
        public ArrowEnds? Arrows { get; init; }
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        AllowDuplicateProperties = false,
        // Každá úroveň osnovy přidá objekt a pole.
        MaxDepth = 2 * 256 + 16,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static byte[] Write(Map map)
    {
        var sheets = map.Sheets.ToArray();
        var topicIds = new Dictionary<Guid, string>();
        var sheetIds = sheets.Select((s, i) => (s.SheetId, Id: $"s{i + 1}")).ToDictionary(x => x.SheetId, x => x.Id);
        var children = sheets.ToDictionary(s => s.SheetId, s => s.Nodes.OrderBy(n => n.Order).ToLookup(n => n.ParentId));
        IEnumerable<Node> Tops(Sheet s) => children[s.SheetId][null].OrderBy(n => n.Id == s.RootId ? 0 : 1);
        void Number(Sheet s, Node n)
        {
            topicIds[n.Id] = $"t{topicIds.Count + 1}";
            foreach (var child in children[s.SheetId][n.Id]) Number(s, child);
        }
        foreach (var s in sheets) foreach (var top in Tops(s)) Number(s, top);

        static string? Some(string text) => text.Length == 0 ? null : Exchange.Lines(text);
        TargetData? Target(InternalLink? link)
        {
            if (link == null) return null;
            var id = Exchange.TargetOf(link);
            string? topic = link.Kind == InternalLinkKind.Node ? topicIds.GetValueOrDefault(id) : null;
            string? sheet = link.Kind == InternalLinkKind.Sheet ? sheetIds.GetValueOrDefault(id) : null;
            return topic == null && sheet == null ? null : new() { Topic = topic, Sheet = sheet, Label = Some(link.Label) };
        }
        TopicData Topic(Sheet s, Node n)
        {
            var below = children[s.SheetId][n.Id].Select(c => Topic(s, c)).ToArray();
            return new(Exchange.Lines(n.Text))
            {
                Id = topicIds[n.Id], Subtitle = Some(n.Subtitle), Note = Some(n.Note),
                Link = Exchange.IsWeb(n.Link) ? n.Link : null, Target = Target(n.InternalLink),
                Status = Some(n.Status), Progress = n.Progress, Priority = n.Priority > 0 ? n.Priority : null, Done = n.Done,
                Tags = n.Tags.Length == 0 ? null : [.. n.Tags.Select(t => new TagData(t.Name) { Color = t.Color is int c ? $"#{c:X6}" : null })],
                Fields = n.Fields.Length == 0 ? null : [.. n.Fields.Select(f => new FieldData(f.Name, f.Type, f.Value))],
                Icon = n.GraphicIcon?.BuiltInId, Symbol = n.Icon == Symbol.None ? null : n.Icon,
                Structure = n.BranchLayout, Collapsed = n.Folded ? true : null,
                Children = below.Length == 0 ? null : below
            };
        }
        var document = new Document(FormatName, Version, [.. sheets.Select(s => new SheetData(s.Name, [.. Tops(s).Select(n => Topic(s, n))])
        {
            Id = sheetIds[s.SheetId], Structure = s.Layout, View = s.ViewMode,
            Relations = s.Relations.Length == 0 ? null : [.. s.Relations.Select(r =>
                new RelationData(topicIds[r.From], topicIds[r.To]) { Label = Some(r.Label), Arrows = r.Arrows })]
        })]);
        return JsonSerializer.SerializeToUtf8Bytes(document, Options);
    }

    private static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }

    public static ImportedMap Read(byte[] bytes)
    {
        string text = Exchange.DecodeText(bytes);
        Document document;
        try
        {
            using (var head = JsonDocument.Parse(text, new() { MaxDepth = Options.MaxDepth }))
            {
                Need(head.RootElement.ValueKind == JsonValueKind.Object && head.RootElement.TryGetProperty("format", out var format)
                    && format.ValueKind == JsonValueKind.String && format.GetString() == FormatName,
                    $"Soubor není výměnný JSON Mastermindu. Na začátku musí být \"format\": \"{FormatName}\".");
                Need(head.RootElement.TryGetProperty("version", out var version) && version.ValueKind == JsonValueKind.Number
                    && version.TryGetInt32(out int number) && number == Version,
                    $"Tuto verzi výměnného JSON neumí Mastermind načíst. Podporovaná je verze {Version}.");
            }
            document = JsonSerializer.Deserialize<Document>(text, Options)!;
        }
        catch (JsonException e)
        {
            string place = string.IsNullOrEmpty(e.Path) || e.Path == "$" ? "" : $", místo {e.Path}";
            throw new InvalidDataException($"Soubor JSON má chybný zápis nebo neznámou položku (řádek {(e.LineNumber ?? 0) + 1}{place}).", e);
        }

        Need(document.Sheets.Length > 0, "Soubor neobsahuje žádný list.");
        var notes = new ImportNotes();
        var topics = new Dictionary<string, (int Sheet, Guid Id)>(StringComparer.Ordinal);
        var sheetNames = new Dictionary<string, int>(StringComparer.Ordinal);
        var targets = new Dictionary<Guid, TargetData>();
        var maps = new List<Map>();
        for (int at = 0; at < document.Sheets.Length; at++)
        {
            var sheet = document.Sheets[at];
            Need(sheet != null && !string.IsNullOrWhiteSpace(sheet.Name) && sheet.Name.Length <= 80, "Název listu musí mít 1 až 80 znaků.");
            Need(sheet!.Topics.Length > 0, $"List „{sheet.Name}“ nemá žádné téma.");
            if (sheet.Id != null) Need(sheetNames.TryAdd(sheet.Id, at), $"Identita listu „{sheet.Id}“ se opakuje.");
            var builder = new SheetBuilder();
            void Visit(TopicData? data, Node? parent, int order, int depth)
            {
                Need(data != null, $"List „{sheet.Name}“ obsahuje prázdnou položku místo tématu.");
                var node = builder.Add(parent, order, depth, data!.Text);
                if (data.Id != null) Need(topics.TryAdd(data.Id, (at, node.Id)), $"Identita tématu „{data.Id}“ se opakuje.");
                builder.Fill(Content(node, data, notes));
                if (data.Target != null) targets[node.Id] = data.Target;
                var below = data.Children ?? [];
                for (int i = 0; i < below.Length; i++) Visit(below[i], node, i, depth + 1);
            }
            for (int i = 0; i < sheet.Topics.Length; i++) Visit(sheet.Topics[i], null, i, 0);
            maps.Add(builder.ToMap(sheet.Name, sheet.Structure) with { ViewMode = sheet.View ?? ViewMode.Standard, Order = at });
        }

        for (int at = 0; at < maps.Count; at++)
        {
            var pairs = new HashSet<(Guid, Guid)>();
            var relations = new List<Relation>();
            foreach (var r in document.Sheets[at].Relations ?? [])
            {
                Need(r != null, "Vztah nesmí být prázdný.");
                Need(topics.TryGetValue(r!.From, out var from) && topics.TryGetValue(r.To, out var to) && from.Sheet == at && to.Sheet == at,
                    $"Vztah „{r.From}“ – „{r.To}“ odkazuje na téma, které na listu „{maps[at].Name}“ není.");
                topics.TryGetValue(r.To, out to);
                Need(from.Id != to.Id && pairs.Add(from.Id.CompareTo(to.Id) < 0 ? (from.Id, to.Id) : (to.Id, from.Id)),
                    $"Vztah „{r.From}“ – „{r.To}“ se opakuje nebo vede na totéž téma.");
                relations.Add(new(from.Id, to.Id) { Label = Exchange.Lines(r.Label ?? ""), Arrows = r.Arrows ?? ArrowEnds.End });
            }
            maps[at] = maps[at] with
            {
                Relations = [.. relations],
                Nodes = [.. maps[at].Nodes.Select(n => targets.TryGetValue(n.Id, out var target) ? n with { InternalLink = Link(target) } : n)]
            };
        }
        var map = maps[0] with { Others = [.. maps.Skip(1).Select(m => m.Active)] };
        return new(map, ExchangeFormat.Json, notes.ToArray());

        InternalLink Link(TargetData target)
        {
            Need(target.Topic == null ^ target.Sheet == null, "Interní odkaz musí mít buď téma, nebo list.");
            string label = target.Label ?? "";
            if (target.Topic != null)
            {
                Need(topics.TryGetValue(target.Topic, out var found), $"Interní odkaz vede na neexistující téma „{target.Topic}“.");
                return new(InternalLinkKind.Node, TargetSheetId: maps[found.Sheet].SheetId, TargetNodeId: found.Id, Label: label);
            }
            Need(sheetNames.TryGetValue(target.Sheet!, out int index), $"Interní odkaz vede na neexistující list „{target.Sheet}“.");
            return new(InternalLinkKind.Sheet, TargetSheetId: maps[index].SheetId, Label: label);
        }
    }

    private static Node Content(Node node, TopicData data, ImportNotes notes)
    {
        string topic = SheetBuilder.Short(data.Text);
        NodeTag Tag(TagData? t)
        {
            int color = 0;
            bool ok = t != null && (t.Color == null || t.Color is ['#', ..] && t.Color.Length == 7
                && int.TryParse(t.Color.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out color));
            Need(ok, $"Neplatný štítek u tématu: {topic}");
            return new(t!.Name, t.Color == null ? null : color);
        }
        var tags = (data.Tags ?? []).Select(Tag).ToArray();
        Need(tags.Length <= NodeTag.MaxPerNode && tags.All(t => t.Valid)
            && tags.Select(t => t.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == tags.Length, $"Neplatný nebo opakovaný štítek u tématu: {topic}");
        var fields = (data.Fields ?? []).Select(f => f == null ? new("", CustomFieldType.Text, "") : new CustomField(f.Name, f.Type, f.Value)).ToArray();
        Need(fields.Length <= CustomField.MaxPerNode && fields.All(f => f.Valid)
            && fields.Select(f => f.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == fields.Length, $"Neplatné nebo opakované vlastní pole u tématu: {topic}");
        Need(data.Progress is null or (>= 0 and <= 100), $"Průběh musí být 0 až 100 u tématu: {topic}");
        Need(data.Priority is null or (>= 0 and <= 5), $"Priorita musí být 1 až 5 u tématu: {topic}");
        string subtitle = data.Subtitle ?? "", status = data.Status ?? "", link = data.Link ?? "";
        Need(subtitle.Length <= NodeContentRules.MaxSubtitleLength && !subtitle.Any(char.IsControl), $"Neplatný podtitulek u tématu: {topic}");
        Need(status.Length <= NodeContentRules.MaxStatusLength && !status.Any(char.IsControl), $"Neplatný stav u tématu: {topic}");
        if (link.Length > 0 && (link.Length > 4096 || !Exchange.IsWeb(link))) { notes.Add("Odkaz, který není webová adresa, se nepřevzal"); link = ""; }
        if (data.Icon != null && !IconLibrary.IsBuiltIn(data.Icon)) notes.Add("Neznámá ikona se nepřevzala");
        return node with
        {
            Subtitle = subtitle, Note = SheetBuilder.CheckNote(data.Note ?? "", data.Text), Link = link, Status = status,
            Progress = data.Progress, Priority = data.Priority ?? 0, Done = data.Done, Tags = tags, Fields = fields,
            GraphicIcon = IconLibrary.IsBuiltIn(data.Icon) ? NodeIcon.FromBuiltIn(data.Icon!) : null,
            Icon = data.Symbol ?? Symbol.None, BranchLayout = data.Structure, Folded = data.Collapsed ?? false
        };
    }
}
