namespace RadimHub.Mastermind;

internal sealed record MapFilter(
    string Text = "",
    string Status = "",
    string Tag = "",
    int? Priority = null,
    bool? Done = null,
    bool HideNonMatching = false)
{
    public bool IsActive =>
        !string.IsNullOrWhiteSpace(Text)
        || !string.IsNullOrWhiteSpace(Status)
        || !string.IsNullOrWhiteSpace(Tag)
        || Priority.HasValue
        || Done.HasValue;

    public MapFilterResult Evaluate(Map map)
    {
        var matches = new HashSet<Guid>();
        var visible = new HashSet<Guid> { map.RootId };
        if (!IsActive)
        {
            foreach (var n in map.Nodes)
            {
                matches.Add(n.Id);
                visible.Add(n.Id);
            }
            return new(matches, visible, matches.Count);
        }

        string q = Text.Trim();
        string st = Status.Trim();
        string tg = Tag.Trim();
        var byId = map.Nodes.ToDictionary(n => n.Id);

        foreach (var n in map.Nodes)
        {
            if (!MatchesNode(n, q, st, tg)) continue;
            matches.Add(n.Id);
            var cur = n;
            int guard = 0;
            while (cur != null && guard++ < 260)
            {
                visible.Add(cur.Id);
                cur = cur.ParentId is Guid pid && byId.TryGetValue(pid, out var p) ? p : null;
            }
        }
        return new(matches, visible, matches.Count);
    }

    private bool MatchesNode(Node n, string q, string st, string tg)
    {
        if (st.Length > 0 && !n.Status.Equals(st, StringComparison.CurrentCultureIgnoreCase))
            return false;
        if (tg.Length > 0 && !n.Tags.Any(t => t.Name.Equals(tg, StringComparison.CurrentCultureIgnoreCase)))
            return false;
        if (Priority.HasValue && n.Priority != Priority.Value)
            return false;
        if (Done.HasValue && n.Done != Done.Value)
            return false;
        if (q.Length > 0)
        {
            bool textHit = n.Text.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                || n.Subtitle.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                || n.Note.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                || n.Status.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                || n.Tags.Any(t => t.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase))
                || n.Fields.Any(f => f.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                    || f.FormatDisplay().Contains(q, StringComparison.CurrentCultureIgnoreCase));
            if (!textHit) return false;
        }
        return true;
    }
}

internal sealed record MapFilterResult(HashSet<Guid> Matches, HashSet<Guid> VisibleWithAncestors, int MatchCount);

internal static class BranchView
{
    /// <summary>
    /// Nedestruktivně promítne aktivní list pro zobrazení jedné větve a/nebo skrytí neodpovídajících uzlů filtru.
    /// Nikdy nemění samotný uložený dokument ani historii Zpět.
    /// </summary>
    public static Map Project(Map source, Guid? focusedBranchId, MapFilter? filter, out MapFilterResult? filterResult)
    {
        var working = source;
        if (focusedBranchId is Guid branchId && branchId != source.RootId
            && source.Nodes.Any(n => n.Id == branchId))
        {
            var keep = source.Branches([branchId]).ToHashSet();
            var projectedNodes = source.Nodes
                .Where(n => keep.Contains(n.Id))
                .Select(n => n.Id == branchId ? n with { ParentId = null, Folded = false } : n)
                .ToArray();
            var projectedRels = source.Relations
                .Where(r => keep.Contains(r.From) && keep.Contains(r.To))
                .ToArray();
            var projectedGraphics = source.Graphics
                .Select(g => g with { Members = g.Members.Where(keep.Contains).ToArray() })
                .Where(g => g.Members.Length > 0)
                .ToArray();
            working = working with
            {
                RootId = branchId,
                Nodes = projectedNodes,
                Relations = projectedRels,
                Graphics = projectedGraphics
            };
        }

        if (filter is { IsActive: true })
        {
            filterResult = filter.Evaluate(working);
            if (filter.HideNonMatching)
            {
                var vis = filterResult.VisibleWithAncestors;
                var filteredNodes = working.Nodes
                    .Where(n => vis.Contains(n.Id))
                    .Select(n => n with { Folded = false })
                    .ToArray();
                var filteredRels = working.Relations
                    .Where(r => vis.Contains(r.From) && vis.Contains(r.To))
                    .ToArray();
                var filteredGraphics = working.Graphics
                    .Select(g => g with { Members = g.Members.Where(vis.Contains).ToArray() })
                    .Where(g => g.Members.Length > 0)
                    .ToArray();
                working = working with
                {
                    Nodes = filteredNodes,
                    Relations = filteredRels,
                    Graphics = filteredGraphics
                };
            }
        }
        else
        {
            filterResult = null;
        }

        return working;
    }
}

internal static class BranchExtractor
{
    /// <summary>
    /// Vyčlení zvolenou ne-kořenovou větev do nové samostatné mapy a v původní mapě nahradí
    /// její podtémata interním odkazem na novou mapu.
    /// </summary>
    public static void ExtractToNewMap(
        Map source,
        Guid branchRootId,
        string newDocumentLocator,
        out Map extractedMap,
        out Map updatedSource)
    {
        if (branchRootId == source.RootId)
            throw new InvalidDataException("Z hlavního kořene mapy nelze vyčlenit podvětev.");
        if (!source.Nodes.Any(n => n.Id == branchRootId))
            throw new InvalidDataException("Vybrané téma v aktivním listu neexistuje.");
        if (string.IsNullOrWhiteSpace(newDocumentLocator))
            throw new InvalidDataException("Chybí lokátor nového dokumentu.");

        var branchIds = source.Branches([branchRootId]).ToHashSet();
        var branchRoot = source.Nodes.Single(n => n.Id == branchRootId);

        var idMap = branchIds.ToDictionary(id => id, _ => Guid.NewGuid());
        Guid newDocId = Guid.NewGuid();
        Guid newSheetId = Guid.NewGuid();
        Guid newRootId = idMap[branchRootId];

        var clonedNodes = source.Nodes
            .Where(n => branchIds.Contains(n.Id))
            .Select(n =>
            {
                Guid mappedId = idMap[n.Id];
                Guid? mappedParent = n.Id == branchRootId
                    ? null
                    : (n.ParentId is Guid p && idMap.TryGetValue(p, out var mp) ? mp : null);
                Guid? mappedPartner = n.PartnerId is Guid part && idMap.TryGetValue(part, out var mpart) ? mpart : null;
                InternalLink? remappedLink = n.InternalLink;
                if (remappedLink is { Kind: InternalLinkKind.Node, TargetNodeId: Guid targetN }
                    && idMap.TryGetValue(targetN, out var newTargetN))
                {
                    remappedLink = remappedLink with { TargetSheetId = newSheetId, TargetNodeId = newTargetN };
                }
                else if (remappedLink is { Kind: InternalLinkKind.Node or InternalLinkKind.Sheet })
                {
                    // Odkaz mířící mimo vyčleněnou větev do starého dokumentu se nepřepíše slepým ID
                    remappedLink = null;
                }
                return n with
                {
                    Id = mappedId,
                    ParentId = mappedParent,
                    PartnerId = mappedPartner,
                    Folded = false,
                    // Free and Network maps need a position on every topic, the root included.
                    Manual = n.Id == branchRootId && !StructureRules.UsesManualPositions(source.Layout) ? null : n.Manual,
                    InternalLink = remappedLink,
                    Attachments = n.Attachments.Select(a => a with { Id = Guid.NewGuid() }).ToArray()
                };
            })
            .ToArray();

        var clonedRelations = source.Relations
            .Where(r => branchIds.Contains(r.From) && branchIds.Contains(r.To))
            .Select(r => r with { From = idMap[r.From], To = idMap[r.To] })
            .ToArray();

        var clonedGraphics = source.Graphics
            .Where(g => g.Members.Length > 0 && g.Members.All(branchIds.Contains))
            .Select(g => g with { Id = Guid.NewGuid(), Members = g.Members.Select(m => idMap[m]).ToArray() })
            .ToArray();

        string title = branchRoot.Text.ReplaceLineEndings(" ").Trim();
        if (title.Length == 0) title = "Vyčleněná větev";
        string sheetName = title.Length > 40 ? title[..40].Trim() : title;
        string linkLabel = title.Length > InternalLink.MaxLabelLength ? title[..InternalLink.MaxLabelLength].Trim() : title;

        extractedMap = (new Map(newDocId, newSheetId, newRootId, clonedNodes)
        {
            Name = sheetName,
            Order = 0,
            Layout = source.Layout == Structure.Matrix ? Structure.Mind : source.Layout,
            Direction = source.Direction,
            AxisLabels = source.Layout == Structure.Matrix ? [] : source.AxisLabels,
            Background = source.Background,
            Relations = clonedRelations,
            Graphics = clonedGraphics,
            Theme = source.Theme,
            ViewMode = source.ViewMode,
            StyleRules = source.StyleRules
        }).PruneGraphics();
        extractedMap.Validate();

        // V původní mapě odstranit potomky větve (ponechat uzel branchRootId) a vložit na něj odkaz na novou mapu
        var descendants = branchIds.Where(id => id != branchRootId).ToHashSet();
        var linkToNew = new InternalLink(
            InternalLinkKind.Document,
            TargetDocumentId: newDocId,
            TargetSheetId: newSheetId,
            TargetNodeId: newRootId,
            DocumentLocator: newDocumentLocator,
            Label: linkLabel);

        var remainingNodes = source.Nodes
            .Where(n => !descendants.Contains(n.Id))
            .Select(n => n.PartnerId is Guid pid && descendants.Contains(pid) ? n with { PartnerId = null } : n)
            .Select(n => n.Id == branchRootId ? n with { Folded = false, InternalLink = linkToNew } : n)
            .ToArray();
        var remainingRelations = source.Relations
            .Where(r => !descendants.Contains(r.From) && !descendants.Contains(r.To))
            .ToArray();
        var remainingGraphics = source.Graphics
            .Select(g => g with { Members = g.Members.Where(m => !descendants.Contains(m)).ToArray() })
            .Where(g => g.Members.Length > 0)
            .ToArray();

        updatedSource = (source with
        {
            Nodes = remainingNodes,
            Relations = remainingRelations,
            Graphics = remainingGraphics
        }).PruneGraphics();
        updatedSource.Validate();
    }
}

internal sealed record NavLocation(Guid DocumentId, string? DocumentPath, Guid SheetId, Guid? NodeId, string Label);

internal sealed class NavigationHistory
{
    private const int MaxEntries = 32;
    private readonly List<NavLocation> stack = [];

    public bool CanGoBack => stack.Count > 0;
    public int Count => stack.Count;
    public NavLocation? Peek => stack.Count > 0 ? stack[^1] : null;

    public void Push(NavLocation loc)
    {
        if (stack.Count > 0 && stack[^1] == loc) return;
        stack.Add(loc);
        if (stack.Count > MaxEntries) stack.RemoveAt(0);
    }

    public NavLocation? Pop()
    {
        if (stack.Count == 0) return null;
        var last = stack[^1];
        stack.RemoveAt(stack.Count - 1);
        return last;
    }

    public void Clear() => stack.Clear();
}
