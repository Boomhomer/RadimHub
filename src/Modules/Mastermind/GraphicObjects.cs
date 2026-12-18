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
        return sheet.Layout != Structure.Mind || parent != sheet.RootId || indexes.All(i => i % 2 == indexes[0] % 2);
    }
}
