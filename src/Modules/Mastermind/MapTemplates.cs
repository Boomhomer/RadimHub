namespace RadimHub.Mastermind;

internal sealed record BuiltInTemplate(string Id, string Name, string Category, string Description, Func<Map> Create);

internal sealed record TemplateExportOptions(
    Guid[] SheetIds,
    bool KeepText = true,
    bool KeepStyles = true,
    bool IncludeNotes = false,
    bool IncludeAttachments = false,
    bool IncludePictures = true);

internal static class MapTemplates
{
    public static readonly BuiltInTemplate[] BuiltIn =
    [
        new("plan", "Plán projektu", "Plánování", "Cíl, milníky, úkoly a rizika projektu.", Plan),
        new("meeting", "Porada", "Organizace", "Program, rozhodnutí a další kroky.", Meeting),
        new("brainstorming", "Brainstorming", "Kreativita", "Paprsková mapa pro rychlé generování nápadů.", Brainstorming),
        new("decision", "Rozhodování", "Analýza", "Možnosti, kritéria, přínosy a rizika.", Decision),
        new("study", "Studijní přehled", "Kreativita", "Klíčové pojmy, zdroje, příklady a otázky.", Study),
        new("organization", "Organizační struktura", "Organizace", "Vedení, oddělení a odpovědnosti týmu.", Organization),
        new("ishikawa", "Ishikawa – příčiny", "Analýza", "Diagram rybí kosti pro analýzu kořenových příčin.", Ishikawa),
        new("timeline", "Časová osa / Roadmapa", "Plánování", "Etapy Q1–Q4 na přehledné časové ose.", Timeline)
    ];

    public static Map Plan() => Create("Plán projektu", Structure.Mind, MapTheme.Forest,
        ["Cíl", "Milníky", "Úkoly", "Rizika"], BranchPalette.BuiltIn[0]);

    public static Map Meeting() => Create("Porada", Structure.Tree, MapTheme.Blue,
        ["Program", "Rozhodnutí", "Další kroky"]);

    public static Map Brainstorming() => Create("Hlavní myšlenka", Structure.Radial, MapTheme.Nordic,
        ["Nápady", "Inspirace", "Příležitosti", "Otázky", "Další směry"], BranchPalette.BuiltIn[3]);

    public static Map Decision() => Create("Rozhodnutí", Structure.Tree, MapTheme.Slate,
        ["Varianta A", "Varianta B", "Kritéria", "Rizika a dopady"]);

    public static Map Study() => Create("Studijní téma", Structure.Mind, MapTheme.Sand,
        ["Klíčové pojmy", "Zdroje", "Příklady", "Otázky ke zkoušce"], BranchPalette.BuiltIn[2]);

    public static Map Organization() => Create("Organizace", Structure.Organization, MapTheme.Blue,
        ["Vedení", "Vývoj", "Provoz", "Podpora"]);

    public static Map Ishikawa() => Create("Problém / Efekt", Structure.Ishikawa, MapTheme.Rose,
        ["Lidé", "Procesy", "Technologie", "Prostředí", "Materiál"]);

    public static Map Timeline() => Create("Roadmapa", Structure.Timeline, MapTheme.Night,
        ["Q1 – Příprava", "Q2 – Realizace", "Q3 – Ověření", "Q4 – Vydání"], BranchPalette.BuiltIn[1]);

    private static Map Create(string title, Structure layout, MapTheme theme, string[] topics, BranchPalette? palette = null)
    {
        var map = Map.New();
        map = map.Change([map.RootId], n => n with { Text = title, InheritStyle = true });
        foreach (var topic in topics)
            map = map.Add(map.RootId, default, out var id).Change([id], n => n with { Text = topic, InheritStyle = true });
        map = theme.Apply(Geometry.Switch(map, layout));
        if (palette != null)
            map = map with { StyleRules = new SheetStyleRules([], palette) };
        return map;
    }

    public static Map CreateTemplateFromMap(Map source, TemplateExportOptions options)
    {
        var selectedSheetIds = (options.SheetIds is { Length: > 0 } ? options.SheetIds : source.Sheets.Select(s => s.SheetId).ToArray()).ToHashSet();
        var keptSheets = source.Sheets.Where(s => selectedSheetIds.Contains(s.SheetId)).ToArray();
        if (keptSheets.Length == 0) keptSheets = [source.Active];
        return CloneWithFreshIdentities(keptSheets, options);
    }

    public static Map Instantiate(Map template)
    {
        var allSheets = template.Sheets.ToArray();
        var fullOptions = new TemplateExportOptions(
            allSheets.Select(s => s.SheetId).ToArray(),
            KeepText: true, KeepStyles: true, IncludeNotes: true, IncludeAttachments: true, IncludePictures: true);
        return CloneWithFreshIdentities(allSheets, fullOptions);
    }

    /// <summary>Nezávislá kopie dokumentu: nové identity, odkazy na sebe sama vedou do kopie, ostatní zůstanou.</summary>
    public static Map Duplicate(Map source, string locator)
    {
        var sheets = source.Sheets.ToArray();
        return CloneWithFreshIdentities(sheets, new(sheets.Select(s => s.SheetId).ToArray(),
            IncludeNotes: true, IncludeAttachments: true), (source.DocumentId, locator));
    }

    private static Map CloneWithFreshIdentities(Sheet[] sheets, TemplateExportOptions opt, (Guid Document, string Locator)? self = null)
    {
        var newDocId = Guid.NewGuid();
        var sheetIdMap = sheets.ToDictionary(s => s.SheetId, _ => Guid.NewGuid());
        var nodeIdMap = new Dictionary<Guid, Guid>();
        foreach (var s in sheets)
            foreach (var n in s.Nodes)
                nodeIdMap[n.Id] = Guid.NewGuid();

        var clonedSheets = new List<Sheet>(sheets.Length);
        for (int i = 0; i < sheets.Length; i++)
        {
            var s = sheets[i];
            Guid newSheetId = sheetIdMap[s.SheetId];
            Guid newRootId = nodeIdMap[s.RootId];

            var newNodes = s.Nodes.Select(n =>
            {
                Guid newId = nodeIdMap[n.Id];
                Guid? newParent = n.ParentId is Guid p && nodeIdMap.TryGetValue(p, out var np) ? np : null;
                InternalLink? link = RemapTemplateLink(n.InternalLink, sheetIdMap, nodeIdMap) ?? (self == null ? null : n.InternalLink);
                if (self is { } own && link is { Kind: InternalLinkKind.Document } && link.TargetDocumentId == own.Document)
                    link = link with
                    {
                        TargetDocumentId = newDocId,
                        DocumentLocator = own.Locator,
                        TargetSheetId = link.TargetSheetId is Guid sid && sheetIdMap.TryGetValue(sid, out var ns) ? ns : link.TargetSheetId,
                        TargetNodeId = link.TargetNodeId is Guid nid && nodeIdMap.TryGetValue(nid, out var nn) ? nn : link.TargetNodeId
                    };
                var cloned = n with
                {
                    Id = newId,
                    ParentId = newParent,
                    Text = opt.KeepText ? n.Text : (n.Id == s.RootId ? "Centrální téma" : "Téma"),
                    Subtitle = opt.KeepText ? n.Subtitle : "",
                    Note = opt.IncludeNotes ? n.Note : "",
                    RichNote = opt.IncludeNotes ? n.RichNote : null,
                    Attachments = opt.IncludeAttachments
                        ? n.Attachments.Select(a => a with { Id = Guid.NewGuid() }).ToArray()
                        : [],
                    HasPicture = opt.IncludePictures && n.HasPicture,
                    Picture = opt.IncludePictures ? n.Picture : null,
                    InternalLink = link
                };
                if (!opt.KeepStyles)
                {
                    cloned = cloned with
                    {
                        Style = n.Id == s.RootId ? MapTheme.Blue.Root : n.ParentId == s.RootId ? MapTheme.Blue.Main : MapTheme.Blue.Topic,
                        InheritStyle = true,
                        LocalStyle = null,
                        BranchStyle = null
                    };
                }
                return cloned;
            }).ToArray();

            var newRelations = s.Relations
                .Where(r => nodeIdMap.ContainsKey(r.From) && nodeIdMap.ContainsKey(r.To))
                .Select(r => r with { From = nodeIdMap[r.From], To = nodeIdMap[r.To] })
                .ToArray();

            var newGraphics = s.Graphics
                .Select(g => g with
                {
                    Id = Guid.NewGuid(),
                    Members = g.Members.Where(nodeIdMap.ContainsKey).Select(m => nodeIdMap[m]).ToArray()
                })
                .Where(g => g.Members.Length > 0)
                .ToArray();

            var clonedSheet = new Sheet(
                newSheetId, newRootId, newNodes, s.Name, i, s.Layout,
                opt.KeepStyles ? s.Background : MapTheme.Blue.Background,
                newRelations,
                opt.KeepStyles ? s.Theme : MapTheme.Blue)
            {
                Graphics = newGraphics,
                ViewMode = s.ViewMode,
                StyleRules = opt.KeepStyles ? s.StyleRules : null
            };
            clonedSheets.Add(clonedSheet);
        }

        var first = clonedSheets[0];
        var map = new Map(newDocId, first.SheetId, first.RootId, first.Nodes)
        {
            Name = first.Name,
            Order = first.Order,
            Layout = first.Layout,
            Background = first.Background,
            Relations = first.Relations,
            Graphics = first.Graphics,
            Theme = first.Theme,
            ViewMode = first.ViewMode,
            StyleRules = first.StyleRules,
            Others = clonedSheets.Skip(1).ToArray()
        };
        map.Validate();
        return map;
    }

    private static InternalLink? RemapTemplateLink(InternalLink? link, Dictionary<Guid, Guid> sheetMap, Dictionary<Guid, Guid> nodeMap)
    {
        if (link == null) return null;
        return link.Kind switch
        {
            InternalLinkKind.Node => link.TargetNodeId is Guid nid && nodeMap.TryGetValue(nid, out var newNid)
                ? link with
                {
                    TargetNodeId = newNid,
                    TargetSheetId = link.TargetSheetId is Guid sid && sheetMap.TryGetValue(sid, out var newSid) ? newSid : null
                }
                : null,
            InternalLinkKind.Sheet => link.TargetSheetId is Guid sid && sheetMap.TryGetValue(sid, out var newSid)
                ? link with { TargetSheetId = newSid }
                : null,
            _ => link
        };
    }
}
