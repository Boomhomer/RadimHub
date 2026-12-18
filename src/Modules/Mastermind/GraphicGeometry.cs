using SkiaSharp;

namespace RadimHub.Mastermind;

internal sealed record GraphicVisual(GraphicObject Object, SKRect Bounds, SKRect Members, Box Text);

internal sealed partial class Geometry
{
    public Dictionary<Guid, GraphicVisual> GraphicVisuals { get; } = [];

    public static Position DefaultCalloutOffset(Map map, Guid sourceId, GraphicObject item)
    {
        var measure = Box.Measure(new Node(item.Id, null, 0, item.Text, item.Style), false).Bounds;
        var layouts = Enum.GetValues<Structure>().Select(layout => new Geometry(Switch(map, layout), true)).ToArray();
        var best = default(Position);
        int bestScore = int.MaxValue;
        foreach (float x in new[] { 0f, 80f, 160f, 240f, 400f, 600f, 800f })
            foreach (float y in new[] { 0f, 60f, -60f, 120f, -120f, 180f, -180f, 240f, -240f, 300f, -300f })
            {
                int score = 0;
                foreach (var layout in layouts)
                {
                    var sourceBox = layout.Boxes[sourceId].Bounds;
                    var candidate = SKRect.Create(sourceBox.Right + 30 + x, sourceBox.Top + y, measure.Width, measure.Height);
                    score += layout.Boxes.Values.Count(b => b.Bounds.IntersectsWith(candidate));
                    score += layout.GraphicVisuals.Values.Count(v => v.Object.Kind != GraphicKind.Boundary && v.Bounds.IntersectsWith(candidate));
                }
                if (score >= bestScore) continue;
                bestScore = score;
                best = new(x, y);
                if (score == 0) return best;
            }
        return best;
    }

    public Guid? HitGraphic(SKPoint p, bool boundaries, float tolerance)
    {
        foreach (var visual in GraphicVisuals.Values.Reverse())
        {
            if ((visual.Object.Kind == GraphicKind.Boundary) != boundaries ||
                !(boundaries ? SKRect.Inflate(visual.Bounds, tolerance, tolerance) : visual.Bounds).Contains(p)) continue;
            if (!boundaries) return visual.Object.Id;
            var inner = SKRect.Inflate(visual.Bounds, -tolerance, -tolerance);
            if (!inner.Contains(p) || visual.Object.Text.Length > 0 && p.Y <= visual.Bounds.Top + visual.Text.Bounds.Height + 4)
                return visual.Object.Id;
        }
        return null;
    }

    private void BuildGraphics(Map map)
    {
        foreach (var graphic in map.Graphics)
        {
            var visible = graphic.Members.Where(Boxes.ContainsKey).Select(id => Boxes[id]).ToArray();
            if (visible.Length == 0 || graphic.Kind == GraphicKind.Summary && visible.Length < 2) continue;
            var members = visible.Select(b => b.Bounds).Aggregate(SKRect.Union);
            var node = new Node(graphic.Id, null, 0, graphic.Text, graphic.Style);
            var text = Box.Measure(node, false);
            bool left = map.Layout == Structure.Mind && visible[0].Node.ParentId is Guid parent
                && Boxes.TryGetValue(parent, out var parentBox) && members.MidX < parentBox.Center.X;
            var bounds = graphic.Kind switch
            {
                GraphicKind.Boundary => SKRect.Inflate(members, 20, 20 + (graphic.Text.Length > 0 ? text.Bounds.Height : 0)),
                GraphicKind.Callout => SKRect.Create(members.Right + 30 + graphic.Offset.X, members.Top + graphic.Offset.Y, text.Bounds.Width, text.Bounds.Height),
                GraphicKind.Summary when map.Layout == Structure.Organization => SKRect.Create(members.MidX - text.Bounds.Width / 2, members.Bottom + 60, text.Bounds.Width, text.Bounds.Height),
                GraphicKind.Summary when left => SKRect.Create(members.Left - 60 - text.Bounds.Width, members.MidY - text.Bounds.Height / 2, text.Bounds.Width, text.Bounds.Height),
                _ => SKRect.Create(members.Right + 60, members.MidY - text.Bounds.Height / 2, text.Bounds.Width, text.Bounds.Height)
            };
            if (graphic.Kind == GraphicKind.Boundary && graphic.Text.Length > 0 && bounds.Width < text.Bounds.Width + 20)
                bounds.Right = bounds.Left + text.Bounds.Width + 20;
            GraphicVisuals.Add(graphic.Id, new(graphic, bounds, members, text));
        }
    }
}
