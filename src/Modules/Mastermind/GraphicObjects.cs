namespace RadimHub.Mastermind;

internal enum GraphicKind { Boundary, Summary, Callout }
internal enum ArrowEnds { None, Start, End, Both }

// Membership is explicit and belongs to the same sheet as the object.
internal sealed record GraphicObject(Guid Id, GraphicKind Kind, Guid[] Members)
{
    public string Text { get; init; } = "";
    public Style Style { get; init; } = new();
    public Position Offset { get; init; }
}

internal static class GraphicMembership
{
    // Keep an existing root-level summary on one side when switching to a mind map
    // or pasting from another layout. With no summaries, sides alternate as before.
    public static Dictionary<Guid, int> RootSides(Sheet sheet)
    {
        var siblings = sheet.Nodes.Where(n => n.ParentId == sheet.RootId).OrderBy(n => n.Order).ToArray();
        var positions = siblings.Select((node, i) => (node.Id, Index: i)).ToDictionary(x => x.Id, x => x.Index);
        var ranges = new List<(int Start, int End)>();
        foreach (var graphic in sheet.Graphics.Where(g => g != null && g.Kind == GraphicKind.Summary && g.Members is { Length: >= 2 }))
        {
            if (graphic.Members.Any(id => !positions.ContainsKey(id))) continue;
            var indexes = graphic.Members.Select(id => positions[id]).Distinct().Order().ToArray();
            if (indexes.Length == graphic.Members.Length && indexes[^1] - indexes[0] + 1 == indexes.Length)
                ranges.Add((indexes[0], indexes[^1]));
        }
        var sides = new Dictionary<Guid, int>();
        int group = 0;
        for (int start = 0; start < siblings.Length;)
        {
            int end = start;
            bool expanded;
            do
            {
                expanded = false;
                foreach (var range in ranges)
                    if (range.Start <= end && range.End >= start && range.End > end)
                    {
                        end = range.End;
                        expanded = true;
                    }
            } while (expanded);
            for (int i = start; i <= end; i++) sides[siblings[i].Id] = group % 2 == 0 ? 1 : -1;
            start = end + 1;
            group++;
        }
        return sides;
    }

    public static bool ValidSummary(Sheet sheet, IReadOnlyCollection<Guid> members)
    {
        if (members.Count < 2) return false;
        var set = members.ToHashSet();
        if (set.Count != members.Count) return false;
        var nodes = sheet.Nodes.Where(n => set.Contains(n.Id)).ToArray();
        if (nodes.Length != set.Count || nodes[0].ParentId is not Guid parent || nodes.Any(n => n.ParentId != parent))
            return false;
        var siblings = sheet.Nodes.Where(n => n.ParentId == parent).OrderBy(n => n.Order).ToArray();
        var indexes = siblings.Select((n, i) => (n, i)).Where(x => set.Contains(x.n.Id)).Select(x => x.i).ToArray();
        if (indexes[^1] - indexes[0] + 1 != indexes.Length) return false;
        if (sheet.Layout != Structure.Mind || parent != sheet.RootId) return true;
        var sides = RootSides(sheet);
        return nodes.All(n => sides[n.Id] == sides[nodes[0].Id]);
    }
}
