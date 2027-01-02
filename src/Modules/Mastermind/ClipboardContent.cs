namespace RadimHub.Mastermind;

internal static class ClipboardContent
{
    internal const string Format = "RadimHub.Mastermind.Branches.v1";

    internal static Map Cut(Map source, IEnumerable<Guid> selection, Func<byte[], bool> writeAndVerify)
    {
        var ids = selection.ToArray();
        if (ids.Contains(source.RootId)) throw new InvalidDataException("Kořen nelze vyjmout.");
        var bytes = MapFile.ClipboardBytes(Copy(source, ids));
        if (!writeAndVerify(bytes)) throw new InvalidDataException("Zápis do schránky se nepodařilo ověřit.");
        return source.Delete(ids);
    }

    internal static Map Copy(Map source, IEnumerable<Guid> selection)
    {
        var rawTops = source.Tops(selection);
        if (rawTops.Length == 0) throw new InvalidDataException("Není vybráno žádné téma.");
        var byId = source.Nodes.ToDictionary(n => n.Id);
        var tops = rawTops.GroupBy(id => byId[id].ParentId)
            .SelectMany(group => group.OrderBy(id => byId[id].Order))
            .ToArray();
        var ids = source.Branches(tops);
        var fragment = Map.New() with { DocumentId = source.DocumentId };
        var sourceGeometry = new Geometry(source, true);
        var root = fragment.Nodes[0] with { Manual = StructureRules.UsesManualPositions(source.Layout) ? new Position(0, 0) : null };
        var topOrder = tops.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
        var nodes = source.Nodes.Where(n => ids.Contains(n.Id)).Select(n =>
        {
            var positioned = n with { Manual = n.Manual ?? sourceGeometry.Boxes[n.Id].Center,
                PartnerId = n.PartnerId is Guid partner && ids.Contains(partner) ? partner : null };
            return topOrder.TryGetValue(n.Id, out var i) ? positioned with { ParentId = root.Id, Order = i } : positioned;
        }).ToArray();
        var result = (fragment with { Layout = StructureRules.UsesManualPositions(source.Layout) ? Structure.Free : Structure.Tree, Nodes = [root, .. nodes],
            Relations = source.Relations.Where(r => ids.Contains(r.From) && ids.Contains(r.To)).ToArray(),
            Graphics = source.Graphics.Where(g => g.Members.All(ids.Contains)).ToArray() }).PruneGraphics();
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
        var topNodes = original.Where(n => n.ParentId == fragment.RootId).OrderBy(n => n.Order).ToArray();
        var topOrders = topNodes.ToDictionary(n => n.Id, _ => nextOrder++);
        var firstTop = topNodes[0];
        bool manualTarget = StructureRules.UsesManualPositions(target.Layout);
        var parentCenter = manualTarget ? new Geometry(target, true).Boxes[parent].Center : default;
        float shiftX = manualTarget ? parentCenter.X + 180 - firstTop.Manual!.Value.X : 0;
        float shiftY = manualTarget ? parentCenter.Y - firstTop.Manual!.Value.Y : 0;
        var nodes = original.Select(n =>
        {
            bool top = n.ParentId == fragment.RootId;
            return n with { Id = identities[n.Id], ParentId = top ? parent : identities[n.ParentId!.Value],
                PartnerId = n.PartnerId is Guid partner && identities.TryGetValue(partner, out var copied) ? copied : null,
                Order = top ? topOrders[n.Id] : n.Order,
                Manual = manualTarget ? n.Manual!.Value.Move(shiftX, shiftY) : n.Manual,
                InternalLink = InternalLinkResolver.Remap(n.InternalLink, identities, target.SheetId),
                Attachments = n.Attachments.Select(a => a with { Id = Guid.NewGuid() }).ToArray() };
        }).ToArray();
        inserted = topNodes.Select(n => identities[n.Id]).ToArray();
        var relations = fragment.Relations.Select(r => r with { From = identities[r.From], To = identities[r.To] }).ToArray();
        var graphics = fragment.Graphics.Select(g => g with { Id = Guid.NewGuid(), Members = g.Members.Select(id => identities[id]).ToArray() }).ToArray();
        var result = (target with { Nodes = [.. target.Nodes.Select(n => n.Id == parent ? n with { Folded = false } : n), .. nodes],
            Relations = [.. target.Relations, .. relations], Graphics = [.. target.Graphics, .. graphics] }).PruneGraphics();
        result.Validate();
        return result;
    }

    internal static Map Duplicate(Map source, IEnumerable<Guid> selection, out Guid[] inserted)
    {
        var tops = source.Tops(selection);
        if (tops.Length == 0 || tops.Contains(source.RootId)) throw new InvalidDataException("Kořen nelze duplikovat.");
        var topSet = tops.ToHashSet();
        var ids = source.Branches(tops);
        var identities = ids.ToDictionary(id => id, _ => Guid.NewGuid());
        var originals = source.Nodes.Where(n => ids.Contains(n.Id)).ToArray();
        var copies = originals.Select(n => n with
        {
            Id = identities[n.Id],
            ParentId = topSet.Contains(n.Id) ? n.ParentId : identities[n.ParentId!.Value],
            // A partner duplicated alone stays with the same person.
            PartnerId = n.PartnerId is Guid partner && identities.TryGetValue(partner, out var copied) ? copied : n.PartnerId,
            Manual = StructureRules.UsesManualPositions(source.Layout) ? n.Manual!.Value.Move(40, 40) : n.Manual,
            InternalLink = InternalLinkResolver.Remap(n.InternalLink, identities, source.SheetId),
            Attachments = n.Attachments.Select(a => a with { Id = Guid.NewGuid() }).ToArray()
        }).ToArray();
        var revised = source.Nodes.ToDictionary(n => n.Id);
        var newNodes = copies.ToDictionary(n => n.Id);
        var affectedParents = source.Nodes.Where(n => topSet.Contains(n.Id)).Select(n => n.ParentId).ToHashSet();
        foreach (var group in source.Nodes.Where(n => affectedParents.Contains(n.ParentId))
                     .GroupBy(n => n.ParentId))
        {
            int order = 0;
            var siblings = group.OrderBy(n => n.Order).ToArray();
            int lastSelected = Array.FindLastIndex(siblings, n => topSet.Contains(n.Id));
            for (int i = 0; i < siblings.Length; i++)
            {
                var node = siblings[i];
                revised[node.Id] = node with { Order = order++ };
                if (i == lastSelected)
                {
                    foreach (var selectedNode in siblings.Where(n => topSet.Contains(n.Id)))
                    {
                        var copyId = identities[selectedNode.Id];
                        newNodes[copyId] = newNodes[copyId] with { Order = order++ };
                    }
                }
            }
        }
        var relations = source.Relations.Where(r => ids.Contains(r.From) && ids.Contains(r.To))
            .Select(r => r with { From = identities[r.From], To = identities[r.To] }).ToArray();
        var graphics = source.Graphics.Where(g => g.Members.All(ids.Contains))
            .Select(g => g with { Id = Guid.NewGuid(), Members = g.Members.Select(id => identities[id]).ToArray() }).ToArray();
        var result = source with { Nodes = [.. source.Nodes.Select(n => revised[n.Id]), .. copies.Select(n => newNodes[n.Id])],
            Relations = [.. source.Relations, .. relations], Graphics = [.. source.Graphics, .. graphics] };
        result = result.PruneGraphics();
        result.Validate();
        inserted = tops.Select(id => identities[id]).ToArray();
        return result;
    }
}
