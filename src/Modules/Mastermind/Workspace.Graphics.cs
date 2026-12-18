namespace RadimHub.Mastermind;

internal sealed partial class Workspace
{
    private void SelectGraphic(Guid id)
    {
        CommitInspectorContent();
        selected.Clear();
        selectedRelation = null;
        selectedGraphic = id;
        SyncInspector();
        UpdateStatus();
        canvas.Invalidate();
    }

    private void CreateGraphic(GraphicKind kind, bool branch)
    {
        if (selected.Count == 0 || kind == GraphicKind.Callout && selected.Count != 1) return;
        var members = branch ? Document.Branches(selected).ToArray() : selected.ToArray();
        if (kind == GraphicKind.Summary && !GraphicMembership.ValidSummary(Document.Active, members)) return;
        var style = new Style { Fill = 0xe7efff, Border = 0x6987c1, Ink = 0x233555,
            Opacity = kind == GraphicKind.Boundary ? 20 : 100 };
        var item = new GraphicObject(Guid.NewGuid(), kind, members) { Style = style,
            Text = kind == GraphicKind.Summary ? "Souhrn" : kind == GraphicKind.Callout ? "Komentář" : "" };
        if (kind == GraphicKind.Callout)
        {
            var sourceBox = scene.Boxes[members[0]].Bounds;
            var measure = Box.Measure(new Node(item.Id, null, 0, item.Text, item.Style), false).Bounds;
            foreach (var offset in new[] { new Position(0, 0), new Position(0, -60), new Position(0, 60),
                new Position(0, 120), new Position(100, 0), new Position(100, -60), new Position(100, 60) })
            {
                var candidate = SkiaSharp.SKRect.Create(sourceBox.Right + 30 + offset.X, sourceBox.Top + offset.Y, measure.Width, measure.Height);
                if (scene.Boxes.Values.Any(b => b.Bounds.IntersectsWith(candidate)) ||
                    scene.GraphicVisuals.Values.Any(v => v.Object.Kind != GraphicKind.Boundary && v.Bounds.IntersectsWith(candidate))) continue;
                item = item with { Offset = offset };
                break;
            }
        }
        if (Apply(Document with { Graphics = [.. Document.Graphics, item] })) SelectGraphic(item.Id);
    }

    private void DeleteGraphic()
    {
        if (selectedGraphic is not Guid id) return;
        selectedGraphic = null;
        Apply(Document with { Graphics = Document.Graphics.Where(g => g.Id != id).ToArray() });
    }

    private void EditGraphic(Func<GraphicObject, GraphicObject> edit)
    {
        if (syncing || selectedGraphic is not Guid id) return;
        var old = Document.Graphics.FirstOrDefault(g => g.Id == id);
        if (old == null) return;
        var next = edit(old);
        if (next == old) return;
        Apply(Document with { Graphics = Document.Graphics.Select(g => g.Id == id ? next : g).ToArray() });
    }
}
