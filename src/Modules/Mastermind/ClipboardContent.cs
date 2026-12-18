namespace RadimHub.Mastermind;

internal static class ClipboardContent
{
    internal const string Format = "RadimHub.Mastermind.Branches.v1";

    internal static Map Copy(Map source, IEnumerable<Guid> selection)
    {
        var tops = source.Tops(selection);
        if (tops.Length == 0) throw new InvalidDataException("Není vybráno žádné téma.");
        var ids = source.Branches(tops);
        var fragment = Map.New();
        var sourceGeometry = new Geometry(source, true);
        var root = fragment.Nodes[0] with { Manual = source.Layout == Structure.Free ? new Position(0, 0) : null };
        var topOrder = tops.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
        var nodes = source.Nodes.Where(n => ids.Contains(n.Id)).Select(n =>
        {
            var positioned = n with { Manual = n.Manual ?? sourceGeometry.Boxes[n.Id].Center };
            return topOrder.TryGetValue(n.Id, out var i) ? positioned with { ParentId = root.Id, Order = i } : positioned;
        }).ToArray();
        var result = fragment with { Layout = source.Layout, Nodes = [root, .. nodes],
            Relations = source.Relations.Where(r => ids.Contains(r.From) && ids.Contains(r.To)).ToArray(),
            Graphics = source.Graphics.Where(g => g.Members.All(ids.Contains)).ToArray() };
        result.Validate();
        return result;
    }

    internal static Map Paste(Map target, Map fragment, Guid parent, out Guid[] inserted)
    {
        fragment.Validate();
        if (!target.Nodes.Any(n => n.Id == parent)) throw new InvalidDataException("Cílové téma neexistuje.");
        var original = fragment.Nodes.Where(n => n.Id != fragment.RootId).ToArray();
        if (original.Length == 0 || fragment.Others.Length != 0 || original.Any(n => n.ParentId == null || n.Manual == null))
            throw new InvalidDataException("Schránka neobsahuje platný obsah témat.");
        var identities = original.ToDictionary(n => n.Id, _ => Guid.NewGuid());
        int nextOrder = target.Next(parent);
        var firstTop = original.First(n => n.ParentId == fragment.RootId);
        var parentCenter = target.Layout == Structure.Free ? new Geometry(target, true).Boxes[parent].Center : default;
        float shiftX = target.Layout == Structure.Free ? parentCenter.X + 180 - firstTop.Manual!.Value.X : 0;
        float shiftY = target.Layout == Structure.Free ? parentCenter.Y - firstTop.Manual!.Value.Y : 0;
        var nodes = original.Select(n =>
        {
            bool top = n.ParentId == fragment.RootId;
            return n with { Id = identities[n.Id], ParentId = top ? parent : identities[n.ParentId!.Value],
                Order = top ? nextOrder++ : n.Order,
                Manual = target.Layout == Structure.Free ? n.Manual!.Value.Move(shiftX, shiftY) : n.Manual };
        }).ToArray();
        inserted = original.Where(n => n.ParentId == fragment.RootId).Select(n => identities[n.Id]).ToArray();
        var relations = fragment.Relations.Select(r => r with { From = identities[r.From], To = identities[r.To] }).ToArray();
        var graphics = fragment.Graphics.Select(g => g with { Id = Guid.NewGuid(), Members = g.Members.Select(id => identities[id]).ToArray() }).ToArray();
        var result = target with { Nodes = [.. target.Nodes.Select(n => n.Id == parent ? n with { Folded = false } : n), .. nodes],
            Relations = [.. target.Relations, .. relations], Graphics = [.. target.Graphics, .. graphics] };
        result.Validate();
        return result;
    }
}
