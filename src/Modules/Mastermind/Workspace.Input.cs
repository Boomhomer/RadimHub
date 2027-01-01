using SkiaSharp;

namespace RadimHub.Mastermind;

internal sealed partial class Workspace
{
    private Guid Primary => selected.LastOrDefault(Document.RootId);
    private TextBox? editing;
    private bool editingGraphic;
    private Guid editId;
    private Point start, last;
    private bool pan, dragging, spaceDown, spacePanned;
    private Map? preview;
    private bool draggingCallout;
    private bool draggingRelationBend, draggingRelationLabel;
    private bool draggingIncomingBend, draggingIncomingLabel;
    private Guid? dragIncomingNodeId;
    private float dragRelInitialBend;
    private Position dragRelInitialLabelOffset;
    private SKPoint dragRelInitialWorld;
    private ConnectorPath dragRelPath;
    private Relation? dragRelOriginal;
    private bool draggingNewConnector;
    private Guid connectorDragSourceId;
    private AnchorSide connectorDragStartSide;
    private SKPoint connectorDragStartWorld, connectorDragCurrentWorld;
    private bool marquee, marqueeSubtract;
    private Point marqueeEnd;
    private Guid[] marqueeOriginal = [];
    private Relation? marqueeOriginalRelation;
    private Guid? marqueeOriginalGraphic;

    private Rectangle MarqueeRectangle => Rectangle.FromLTRB(
        Math.Min(start.X, marqueeEnd.X), Math.Min(start.Y, marqueeEnd.Y),
        Math.Max(start.X, marqueeEnd.X), Math.Max(start.Y, marqueeEnd.Y));

    private void UpdateMarquee(Point point)
    {
        marqueeEnd = point;
        var rect = MarqueeRectangle;
        var a = view.World(rect.Location);
        var b = view.World(new Point(rect.Right, rect.Bottom));
        var world = new SKRect(a.X, a.Y, b.X, b.Y);
        var hits = scene.Boxes.Values.Where(box => box.Bounds.IntersectsWith(world)).Select(box => box.Node.Id);
        var next = marqueeOriginal.ToHashSet();
        if (marqueeSubtract) next.ExceptWith(hits); else next.UnionWith(hits);
        if (selected.SetEquals(next) && selectedRelation == null && selectedGraphic == null)
        {
            canvas.Invalidate();
            return;
        }
        SelectNodes(next.ToArray());
    }

    private void EndMarquee(bool cancel)
    {
        if (!marquee) return;
        marquee = false;
        canvas.Capture = false;
        if (cancel)
        {
            if (marqueeOriginalGraphic is Guid graphic) SelectGraphic(graphic);
            else if (marqueeOriginalRelation != null) SelectRelation(marqueeOriginalRelation);
            else SelectNodes(marqueeOriginal);
        }
        canvas.Invalidate();
    }

    internal void SelectNodes(params Guid[] ids)
    {
        CommitInspectorContent();
        selectedRelation = null;
        selectedIncomingNode = null;
        selectedGraphic = null;
        selected.Clear();
        selected.UnionWith(ids);
        SyncInspector();
        UpdateStatus();
        UpdateAlignmentBar();
        canvas.Invalidate();
    }

    private void SelectRelation(Relation? relation)
    {
        CommitInspectorContent();
        selected.Clear();
        selectedIncomingNode = null;
        selectedGraphic = null;
        selectedRelation = relation;
        SyncInspector();
        UpdateStatus();
        UpdateAlignmentBar();
        canvas.Invalidate();
    }

    internal void SelectIncomingEdge(Guid? childId)
    {
        CommitInspectorContent();
        selected.Clear();
        selectedRelation = null;
        selectedGraphic = null;
        selectedIncomingNode = childId;
        SyncInspector();
        UpdateStatus();
        UpdateAlignmentBar();
        canvas.Invalidate();
    }

    private void ReverseSelectedRelation()
    {
        if (selectedRelation is not { } rel || !Document.Relations.Contains(rel)) return;
        var reversed = rel with { From = rel.To, To = rel.From, StartSide = rel.EndSide, EndSide = rel.StartSide, BendOffset = -rel.BendOffset };
        if (Apply(Document.ReverseRelation(rel)))
        {
            selectedRelation = reversed;
            SyncInspector();
            canvas.Invalidate();
        }
    }

    private void ReorderSelectedSibling(int delta)
    {
        if (selected.Count != 1) return;
        var next = Document.ReorderSibling(Primary, delta);
        if (!ReferenceEquals(next, Document)) Apply(next);
    }

    private void DeleteSelectedRelation()
    {
        if (selectedIncomingNode is Guid incId && Document.Layout == Structure.Process)
        {
            selectedIncomingNode = null;
            int nextTop = Document.Next(null);
            Apply(Document.Change([incId], n => n with { ParentId = null, Order = nextTop }));
            return;
        }
        if (selectedRelation is not { } rel || !Document.Relations.Contains(rel)) return;
        selectedRelation = null;
        Apply(Document.RemoveRelation(rel));
    }

    private bool TryHitEdgeDot(SKPoint worldPoint, out Guid sourceId, out AnchorSide side, out SKPoint dotWorld)
    {
        sourceId = Guid.Empty;
        side = AnchorSide.Auto;
        dotWorld = default;
        if (Document.Layout is not (Structure.Process or Structure.Network or Structure.Free) || selected.Count != 1)
            return false;
        var pid = Primary;
        if (!scene.Boxes.TryGetValue(pid, out var box)) return false;
        float r = 10f / Math.Max(.45f, view.Scale);
        float rSq = r * r;
        foreach (var s in new[] { AnchorSide.Top, AnchorSide.Right, AnchorSide.Bottom, AnchorSide.Left })
        {
            var pt = NodeShapes.SidePoint(box.Bounds, box.ResolvedStyle.Shape, s);
            float dx = worldPoint.X - pt.X, dy = worldPoint.Y - pt.Y;
            if (dx * dx + dy * dy <= rSq)
            {
                sourceId = pid;
                side = s;
                dotWorld = pt;
                return true;
            }
        }
        return false;
    }

    internal void CompleteConnectorDrag(Guid sourceId, AnchorSide startSide, SKPoint dropWorld)
    {
        var targetBox = scene.Hit(dropWorld);
        if (targetBox != null && targetBox.Node.Id != sourceId)
        {
            var target = targetBox.Node;
            if (target.ParentId == null && target.Id != Document.RootId && !Document.Branches([target.Id]).Contains(sourceId))
            {
                try { Apply(Document.Attach([target.Id], sourceId)); }
                catch (InvalidDataException ex) { Warn(ex.Message); }
                return;
            }
            var existingForward = Document.Relations.FirstOrDefault(r => r.From == sourceId && r.To == target.Id);
            if (existingForward != null)
            {
                SelectRelation(existingForward);
                return;
            }
            var existingReverse = Document.Relations.FirstOrDefault(r => r.From == target.Id && r.To == sourceId);
            if (existingReverse != null)
            {
                var both = existingReverse with { Arrows = ArrowEnds.Both };
                if (Apply(Document with { Relations = Document.Relations.Select(r => r == existingReverse ? both : r).ToArray() }))
                    SelectRelation(both);
                return;
            }
            var created = new Relation(sourceId, target.Id)
            {
                Route = Document.Layout == Structure.Process ? ConnectorRoute.Orthogonal : ConnectorRoute.Curve,
                Stroke = Document.Layout is Structure.Process or Structure.Network ? Stroke.Solid : Stroke.Dashed,
                Color = Document.Layout is Structure.Process or Structure.Network ? 0x475569 : 0xbb5481,
                StartSide = Document.Layout == Structure.Process ? AnchorSide.Auto : startSide,
                Arrows = ArrowEnds.End
            };
            if (Apply(Document with { Relations = [.. Document.Relations, created] }))
                SelectRelation(created);
            return;
        }
        // Puštění do prázdna založí nový uzel a rovnou ho připojí (1 krok Zpět).
        var pos = new Position(dropWorld.X, dropWorld.Y);
        if (Document.Layout == Structure.Network)
        {
            var withNode = Document.Add(null, pos, out var newId);
            var rel = new Relation(sourceId, newId)
            {
                Route = ConnectorRoute.Curve,
                Stroke = Stroke.Solid,
                Color = 0x475569,
                Arrows = ArrowEnds.End
            };
            if (Apply(withNode with { Relations = [.. withNode.Relations, rel] }) && scene.Boxes.ContainsKey(newId))
            {
                SelectNodes(newId);
                Edit();
            }
        }
        else
        {
            var next = Document.Add(sourceId, pos, out var newId);
            if (Apply(next) && scene.Boxes.ContainsKey(newId))
            {
                SelectNodes(newId);
                Edit();
            }
        }
    }

    private void Add(Guid? parent, Point? at = null)
    {
        var p = view.World(at ?? Middle);
        if (parent is Guid id && scene.Boxes.TryGetValue(id, out var box))
        {
            p = new(box.Bounds.Right + 150, box.Center.Y);
            while (scene.Hit(p) != null) p.Y += 90;
        }
        var next = Document.Add(parent, new(p.X, p.Y), out var added);
        Apply(next);
        if (!scene.Boxes.ContainsKey(added)) return;
        SelectNodes(added);
        Edit();
    }

    private void Edit()
    {
        if (selected.Count != 1 || editing != null) return;
        HideFloatingPalette();
        editingGraphic = false;
        editId = Primary;
        var b = scene.Boxes[editId];
        int w = Math.Min(canvas.Width, Math.Max(LogicalToDeviceUnits(200), (int)(b.Bounds.Width * view.Scale)));
        int h = Math.Min(canvas.Height, Math.Clamp((int)(b.Bounds.Height * view.Scale), 56, 240));
        int x = (int)(b.Center.X * view.Scale + view.Origin.X);
        int y = (int)(b.Center.Y * view.Scale + view.Origin.Y);
        if (!canvas.ClientRectangle.Contains(x,y))
        {
            view.Pan(Middle.X - x, Middle.Y - y);
            autoFit = false;
            x = Middle.X;
            y = Middle.Y;
            canvas.Invalidate();
        }
        var field = editing = new TextBox
        {
            Multiline = true, Text = b.Node.Text, MaxLength = 4096,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.FromArgb(255, Color.FromArgb(b.ResolvedStyle.Fill)),
            ForeColor = Color.FromArgb(255, Color.FromArgb(b.ResolvedStyle.Ink)),
            Font = new Font(b.ResolvedStyle.Family, Math.Clamp(b.ResolvedStyle.Size * 0.72f, 9f, 22f),
                (b.ResolvedStyle.Bold ? FontStyle.Bold : FontStyle.Regular) | (b.ResolvedStyle.Italic ? FontStyle.Italic : FontStyle.Regular)),
            ScrollBars = ScrollBars.Vertical, AccessibleName = "Text tématu",
            Bounds = new(Math.Clamp(x - w/2, 0, Math.Max(0, canvas.Width - w)), Math.Clamp(y - h/2, 0, Math.Max(0, canvas.Height - h)), w, h)
        };
        canvas.Controls.Add(field);
        field.TextChanged += (_, _) => timer.Start();
        field.LostFocus += (_, _) =>
        {
            // Keep inline edit alive if focus moved transiently to a toolbar/panel toggle
            if (!IsDisposed && editing == field && !suppressFinishOnLostFocus) Finish();
        };
        field.Focus();
        field.SelectAll();
    }

    private bool suppressFinishOnLostFocus;

    private void RepositionInlineEditor()
    {
        if (editing is not { } field) return;
        SKRect bounds;
        if (editingGraphic)
        {
            if (!scene.GraphicVisuals.TryGetValue(editId, out var visual)) return;
            bounds = visual.Object.Kind == GraphicKind.Boundary
                ? (!visual.TitleBounds.IsEmpty
                    ? SKRect.Create(visual.TitleBounds.Left, visual.TitleBounds.Top,
                        Math.Max(visual.TitleBounds.Width, 180), Math.Max(visual.TitleBounds.Height, 28))
                    : SKRect.Create(visual.Bounds.Left + 10, visual.Bounds.Top + 3, 180, 28))
                : visual.Bounds;
        }
        else
        {
            if (!scene.Boxes.TryGetValue(editId, out var box)) return;
            bounds = box.Bounds;
        }
        int w = Math.Min(canvas.Width, Math.Max(LogicalToDeviceUnits(200), (int)(bounds.Width * view.Scale)));
        int h = Math.Min(canvas.Height, Math.Clamp((int)(bounds.Height * view.Scale), 56, 240));
        int x = (int)(bounds.MidX * view.Scale + view.Origin.X);
        int y = (int)(bounds.MidY * view.Scale + view.Origin.Y);
        field.Bounds = new(Math.Clamp(x - w / 2, 0, Math.Max(0, canvas.Width - w)),
            Math.Clamp(y - h / 2, 0, Math.Max(0, canvas.Height - h)), w, h);
    }

    private void Finish(bool cancel = false)
    {
        if (editing is not { } field) return;
        editing = null;
        string text = field.Text;
        field.Dispose();
        if (cancel) RefreshMap();
        else if (editingGraphic)
            Apply(Document with { Graphics = Document.Graphics.Select(g => g.Id == editId ? g with { Text = text } : g).ToArray() });
        else Apply(Document.Change([editId], n => n with { Text = text }));
        editingGraphic = false;
    }

    private void Fold() => Apply(Document.Change(selected.Where(id => scene.Boxes[id].HasChildren),
        n => n with { Folded = !n.Folded }));

    private void BindInput()
    {
        canvas.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Space && editing == null && !spaceDown)
            {
                spaceDown = true;
                spacePanned = false;
                canvas.Cursor = Cursors.SizeAll;
            }
        };
        canvas.KeyUp += (_, e) =>
        {
            if (e.KeyCode == Keys.Space)
            {
                bool didPan = spacePanned;
                spaceDown = spacePanned = false;
                canvas.Cursor = Cursors.Default;
                if (!didPan && editing == null && canvas.Focused && selected.Count > 0) Fold();
            }
        };
        canvas.MouseWheel += (_, e) => { Finish(); Zoom(e.Location, e.Delta > 0 ? 1.15f : 1/1.15f); };
        canvas.MouseDown += (_, e) =>
        {
            canvas.Focus();
            Finish();
            if (spaceDown && e.Button == MouseButtons.Left)
            {
                start = last = e.Location;
                pan = true;
                spacePanned = true;
                canvas.Cursor = Cursors.SizeAll;
                return;
            }
            var point = view.World(e.Location);
            var box = scene.Hit(point);
            var topGraphic = scene.HitGraphic(point, false, 6 / Math.Max(.005f, view.Scale));
            var borderGraphic = box == null ? scene.HitGraphic(point, true, 6 / Math.Max(.005f, view.Scale)) : null;
            var hitGraphic = topGraphic ?? borderGraphic;
            if (hitGraphic is Guid graphicId && e.Button is MouseButtons.Left or MouseButtons.Right)
            {
                SelectGraphic(graphicId);
                if (e.Button == MouseButtons.Right) Context(e.Location);
                else if (e.Clicks > 1)
                {
                    EditGraphicInline(graphicId);
                }
                else if (Document.Graphics.First(g => g.Id == graphicId).Kind == GraphicKind.Callout)
                {
                    start = e.Location;
                    draggingCallout = true;
                    canvas.Capture = true;
                }
                return;
            }
            if (e.Button == MouseButtons.Left)
            {
                var foldBox = scene.Boxes.Values.LastOrDefault(b => b.HasChildren &&
                    (b.Node.Folded || hoveredNode == b.Node.Id || selected.Contains(b.Node.Id)) &&
                    HitFoldBadge(b, point));
                if (foldBox != null) { SelectNodes(foldBox.Node.Id); Fold(); return; }
            }
            if (e.Button == MouseButtons.Left && TryHitEdgeDot(point, out var dotSrc, out var dotSide, out var dotPt))
            {
                draggingNewConnector = true;
                connectorDragSourceId = dotSrc;
                connectorDragStartSide = dotSide;
                connectorDragStartWorld = dotPt;
                connectorDragCurrentWorld = point;
                start = e.Location;
                canvas.Capture = true;
                canvas.Cursor = Cursors.Cross;
                return;
            }
            if (e.Button == MouseButtons.Left && selectedIncomingNode is Guid activeInc && scene.TryProcessEdge(activeInc, out var activePEdge))
            {
                float handleTol = 10f / Math.Max(.4f, view.Scale);
                var incNode = Document.Nodes.FirstOrDefault(n => n.Id == activeInc);
                if (incNode != null && scene.HitProcessEdgeBendHandle(activeInc, point, handleTol))
                {
                    draggingIncomingBend = true;
                    dragIncomingNodeId = activeInc;
                    dragRelInitialBend = incNode.IncomingBendOffset;
                    dragRelInitialWorld = point;
                    dragRelPath = activePEdge.Path;
                    start = e.Location;
                    canvas.Capture = true;
                    return;
                }
                if (incNode != null && scene.HitProcessEdgeLabel(activeInc, point))
                {
                    draggingIncomingLabel = true;
                    dragIncomingNodeId = activeInc;
                    dragRelInitialLabelOffset = incNode.IncomingLabelOffset == default && !activePEdge.LabelBounds.IsEmpty
                        ? new Position(activePEdge.LabelBounds.MidX - activePEdge.Path.MidPoint.X, activePEdge.LabelBounds.MidY - activePEdge.Path.MidPoint.Y)
                        : incNode.IncomingLabelOffset;
                    dragRelInitialWorld = point;
                    dragRelPath = activePEdge.Path;
                    start = e.Location;
                    canvas.Capture = true;
                    return;
                }
            }
            if (e.Button == MouseButtons.Left && selectedRelation is { } activeRel && Document.Relations.Contains(activeRel))
            {
                float handleTol = 10f / Math.Max(.4f, view.Scale);
                if (scene.HitRelationBendHandle(activeRel, point, handleTol) && scene.TryRelationPath(activeRel, out var rPath))
                {
                    draggingRelationBend = true;
                    dragRelOriginal = activeRel;
                    dragRelInitialBend = activeRel.BendOffset;
                    dragRelInitialWorld = point;
                    dragRelPath = rPath;
                    start = e.Location;
                    canvas.Capture = true;
                    return;
                }
                if (scene.HitRelationLabel(activeRel, point) && scene.TryRelationPath(activeRel, out var lPath))
                {
                    draggingRelationLabel = true;
                    dragRelOriginal = activeRel;
                    dragRelInitialLabelOffset = activeRel.LabelOffset == default && scene.TryRelationLabel(activeRel, out var lr)
                        ? new Position(lr.MidX - lPath.MidPoint.X, lr.MidY - lPath.MidPoint.Y)
                        : activeRel.LabelOffset;
                    dragRelInitialWorld = point;
                    dragRelPath = lPath;
                    start = e.Location;
                    canvas.Capture = true;
                    return;
                }
            }
            var hitRel = box == null ? scene.HitRelation(Document, point, 8f / Math.Max(.3f, view.Scale)) : null;
            var hitInc = box == null && hitRel == null ? scene.HitProcessEdge(point, 8f / Math.Max(.3f, view.Scale)) : null;
            if (e.Button == MouseButtons.Left && box == null && hitRel == null && hitInc == null && ModifierKeys.HasFlag(Keys.Shift))
            {
                start = marqueeEnd = e.Location;
                marqueeOriginal = selected.ToArray();
                marqueeOriginalRelation = selectedRelation;
                marqueeOriginalGraphic = selectedGraphic;
                marqueeSubtract = ModifierKeys.HasFlag(Keys.Control);
                marquee = true;
                canvas.Capture = true;
                return;
            }
            if (e.Button == MouseButtons.Right)
            {
                if (hitRel != null) { SelectRelation(hitRel); Context(e.Location); return; }
                if (hitInc is Guid rightInc) { SelectIncomingEdge(rightInc); Context(e.Location); return; }
                if (box == null) SelectNodes();
                else if (!selected.Contains(box.Node.Id)) SelectNodes(box.Node.Id);
                Context(e.Location);
                return;
            }
            if (e.Button == MouseButtons.Left && hitRel != null)
            {
                SelectRelation(hitRel);
                return;
            }
            if (e.Button == MouseButtons.Left && hitInc is Guid leftInc)
            {
                SelectIncomingEdge(leftInc);
                return;
            }
            start = last = e.Location;
            pan = e.Button == MouseButtons.Middle || box == null;
            if (pan)
            {
                if (e.Button == MouseButtons.Left) SelectNodes();
                if (e.Clicks == 2 && e.Button == MouseButtons.Left) { pan = false; Add(null, e.Location); }
                else canvas.Cursor = Cursors.SizeAll;
                return;
            }
            var id = box!.Node.Id;
            if (e.Button == MouseButtons.Left && e.Clicks == 1 && !ModifierKeys.HasFlag(Keys.Control) && !ModifierKeys.HasFlag(Keys.Shift))
            {
                Renderer.GetNodeLinkHitRects(box, out var ilRect, out var extRect);
                if (ilRect is SKRect ir && ir.Contains(point))
                {
                    FollowNodeBadgeLink(box.Node, externalLink: false);
                    return;
                }
                if (extRect is SKRect er && er.Contains(point))
                {
                    FollowNodeBadgeLink(box.Node, externalLink: true);
                    return;
                }
            }
            if (ModifierKeys.HasFlag(Keys.Control))
            {
                if (!selected.Add(id)) selected.Remove(id);
                SelectNodes(selected.ToArray());
            }
            else if (!selected.Contains(id) || e.Clicks == 2) SelectNodes(id);
            if (e.Clicks == 2) Edit();
            else dragging = selected.Contains(id);
        };
        canvas.MouseMove += (_, e) =>
        {
            if (marquee) { UpdateMarquee(e.Location); return; }
            if (draggingNewConnector)
            {
                connectorDragCurrentWorld = view.World(e.Location);
                var hoverBox = scene.Hit(connectorDragCurrentWorld);
                dropTargetNode = hoverBox != null && hoverBox.Node.Id != connectorDragSourceId ? hoverBox.Node.Id : null;
                canvas.Invalidate();
                return;
            }
            if (draggingIncomingBend && dragIncomingNodeId is Guid bendIncId)
            {
                if (preview == null && Math.Abs(start.X - e.X) + Math.Abs(start.Y - e.Y) < 3) return;
                var cur = view.World(e.Location);
                float dx = cur.X - dragRelInitialWorld.X, dy = cur.Y - dragRelInitialWorld.Y;
                float delta = dragRelPath.HorizontalBend ? dx : dy;
                if (dragRelPath.Route == ConnectorRoute.Curve && dragRelPath.Points.Length >= 2)
                {
                    var p0 = dragRelPath.Points[0];
                    var p2 = dragRelPath.Points[^1];
                    float vx = p2.X - p0.X, vy = p2.Y - p0.Y;
                    float len = MathF.Max(1f, MathF.Sqrt(vx * vx + vy * vy));
                    delta = ((-vy / len) * dx + (vx / len) * dy) * 2f;
                }
                float nextBend = Math.Clamp(dragRelInitialBend + delta, -5000f, 5000f);
                preview = Document.Change([bendIncId], n => n with { IncomingBendOffset = nextBend });
                canvas.Invalidate();
                return;
            }
            if (draggingIncomingLabel && dragIncomingNodeId is Guid lblIncId)
            {
                if (preview == null && Math.Abs(start.X - e.X) + Math.Abs(start.Y - e.Y) < 3) return;
                var cur = view.World(e.Location);
                float dx = cur.X - dragRelInitialWorld.X, dy = cur.Y - dragRelInitialWorld.Y;
                var nextOff = dragRelInitialLabelOffset.Move(dx, dy);
                preview = Document.Change([lblIncId], n => n with { IncomingLabelOffset = nextOff });
                canvas.Invalidate();
                return;
            }
            if (draggingRelationBend && dragRelOriginal is { } bendRel)
            {
                if (preview == null && Math.Abs(start.X - e.X) + Math.Abs(start.Y - e.Y) < 3) return;
                var cur = view.World(e.Location);
                float dx = cur.X - dragRelInitialWorld.X, dy = cur.Y - dragRelInitialWorld.Y;
                float delta;
                if (bendRel.Route == ConnectorRoute.Curve && dragRelPath.Points.Length >= 2)
                {
                    var p0 = dragRelPath.Points[0];
                    var p2 = dragRelPath.Points[^1];
                    float vx = p2.X - p0.X, vy = p2.Y - p0.Y;
                    float len = MathF.Max(1f, MathF.Sqrt(vx * vx + vy * vy));
                    delta = ((-vy / len) * dx + (vx / len) * dy) * 2f;
                }
                else
                {
                    delta = dragRelPath.HorizontalBend ? dx : dy;
                }
                var updated = bendRel with { BendOffset = Math.Clamp(dragRelInitialBend + delta, -5000f, 5000f) };
                preview = Document with { Relations = Document.Relations.Select(r => r == bendRel ? updated : r).ToArray() };
                selectedRelation = updated;
                canvas.Invalidate();
                return;
            }
            if (draggingRelationLabel && dragRelOriginal is { } lblRel)
            {
                if (preview == null && Math.Abs(start.X - e.X) + Math.Abs(start.Y - e.Y) < 3) return;
                var cur = view.World(e.Location);
                float dx = cur.X - dragRelInitialWorld.X, dy = cur.Y - dragRelInitialWorld.Y;
                var updated = lblRel with { LabelOffset = dragRelInitialLabelOffset.Move(dx, dy) };
                preview = Document with { Relations = Document.Relations.Select(r => r == lblRel ? updated : r).ToArray() };
                selectedRelation = updated;
                canvas.Invalidate();
                return;
            }
            if (draggingCallout && selectedGraphic is Guid graphicId)
            {
                if (preview == null && Math.Abs(start.X - e.X) + Math.Abs(start.Y - e.Y) < 4) return;
                float dx = (e.X - start.X) / view.Scale, dy = (e.Y - start.Y) / view.Scale;
                preview = Document with { Graphics = Document.Graphics.Select(g => g.Id == graphicId
                    ? g with { Offset = g.Offset.Move(dx, dy) } : g).ToArray() };
                canvas.Invalidate();
                return;
            }
            if (e.Button == MouseButtons.None)
            {
                ResetDrag();
                UpdateHover(e.Location);
                return;
            }
            if (pan)
            {
                autoFit = false;
                view.Pan(e.X - last.X, e.Y - last.Y);
                last = e.Location;
                UpdateMinimap();
                canvas.Invalidate();
            }
            else if (dragging && Math.Abs(start.X-e.X) + Math.Abs(start.Y-e.Y) >= 5)
            {
                bool useSnap = snapToGrid && !ModifierKeys.HasFlag(Keys.Alt);
                preview = Document.MoveSnapped(selected, (e.X-start.X)/view.Scale, (e.Y-start.Y)/view.Scale, Primary, useSnap);
                var dropWorld = view.World(e.Location);
                Guid? candTarget = Document.Layout == Structure.Matrix
                    ? scene.HitMatrixQuadrant(dropWorld)
                    : scene.Hit(dropWorld)?.Node.Id;
                dropTargetNode = candTarget is Guid tid && !selected.Contains(tid)
                    && !Document.Tops(selected).Contains(Document.RootId)
                    && !Document.Branches(selected).Contains(tid)
                    ? tid : null;
                canvas.Invalidate();
            }
        };
        canvas.MouseLeave += (_, _) =>
        {
            if (hoveredNode != null || hoveredRelation != null)
            {
                hoveredNode = null;
                hoveredRelation = null;
                canvas.Cursor = Cursors.Default;
                canvas.Invalidate();
            }
        };
        canvas.MouseUp += (_, e) =>
        {
            if (marquee && e.Button == MouseButtons.Left) { UpdateMarquee(e.Location); EndMarquee(false); return; }
            if (draggingNewConnector)
            {
                var src = connectorDragSourceId;
                var side = connectorDragStartSide;
                var movedPx = Math.Abs(start.X - e.X) + Math.Abs(start.Y - e.Y);
                var dropWorld = view.World(e.Location);
                ResetDrag();
                canvas.Capture = false;
                if (movedPx >= 10) CompleteConnectorDrag(src, side, dropWorld);
                return;
            }
            if (draggingIncomingBend || draggingIncomingLabel)
            {
                var incMove = preview;
                ResetDrag();
                canvas.Capture = false;
                if (incMove != null) Apply(incMove);
                return;
            }
            if (draggingRelationBend || draggingRelationLabel)
            {
                var relMove = preview;
                var updatedRel = selectedRelation;
                var origRel = dragRelOriginal;
                ResetDrag();
                canvas.Capture = false;
                if (relMove != null)
                {
                    selectedRelation = updatedRel;
                    if (!Apply(relMove)) selectedRelation = origRel;
                }
                return;
            }
            if (draggingCallout)
            {
                var calloutMove = preview;
                ResetDrag();
                canvas.Capture = false;
                if (calloutMove != null) Apply(calloutMove);
                return;
            }
            var move = preview;
            ResetDrag();
            if (move == null) return;
            autoFit = false;
            var upDropWorld = view.World(e.Location);
            Guid? targetId = Document.Layout == Structure.Matrix
                ? scene.HitMatrixQuadrant(upDropWorld)
                : scene.Hit(upDropWorld)?.Node.Id;
            if (targetId is not Guid tid || selected.Contains(tid)) Apply(move);
            else
            {
                try { Apply(Document.Attach(selected, tid)); }
                catch (InvalidDataException ex) { Warn(ex.Message); }
            }
        };
    }

    private bool HitFoldBadge(Box b, SKPoint worldPoint)
    {
        var c = Renderer.FoldBadgeCenter(Document, scene, b);
        float dx = c.X - worldPoint.X, dy = c.Y - worldPoint.Y;
        return dx * dx + dy * dy <= 100f;
    }

    private void UpdateHover(Point location)
    {
        var point = view.World(location);
        var foldHit = scene.Boxes.Values.LastOrDefault(b => b.HasChildren &&
            (b.Node.Folded || hoveredNode == b.Node.Id || selected.Contains(b.Node.Id)) &&
            HitFoldBadge(b, point));
        var box = scene.Hit(point);
        Guid? nextNode = box?.Node.Id;
        var topGraphic = scene.HitGraphic(point, false, 6 / Math.Max(.005f, view.Scale));
        var borderGraphic = box == null && topGraphic == null ? scene.HitGraphic(point, true, 6 / Math.Max(.005f, view.Scale)) : null;
        var hitGraphic = topGraphic ?? borderGraphic;
        Relation? nextRel = box == null && foldHit == null && hitGraphic == null
            ? scene.HitRelation(Document, point, 8f / Math.Max(.3f, view.Scale)) : null;
        Guid? nextInc = box == null && foldHit == null && hitGraphic == null && nextRel == null
            ? scene.HitProcessEdge(point, 8f / Math.Max(.3f, view.Scale)) : null;
        Guid? nextLinkNode = null;
        if (box != null)
        {
            Renderer.GetNodeLinkHitRects(box, out var ilRect, out var extRect);
            if ((ilRect is SKRect ir && ir.Contains(point)) || (extRect is SKRect er && er.Contains(point)))
                nextLinkNode = box.Node.Id;
        }
        if (TryHitEdgeDot(point, out _, out _, out _))
        {
            canvas.Cursor = Cursors.Cross;
        }
        else if (nextLinkNode != null)
        {
            canvas.Cursor = Cursors.Hand;
        }
        else if ((selectedRelation is { } selRel && Document.Relations.Contains(selRel)
            && (scene.HitRelationBendHandle(selRel, point, 10f / Math.Max(.4f, view.Scale)) || scene.HitRelationLabel(selRel, point)))
            || (selectedIncomingNode is Guid selInc && scene.ProcessEdges.ContainsKey(selInc)
            && (scene.HitProcessEdgeBendHandle(selInc, point, 10f / Math.Max(.4f, view.Scale)) || scene.HitProcessEdgeLabel(selInc, point))))
        {
            canvas.Cursor = Cursors.SizeAll;
        }
        else if (hitGraphic is Guid gid && scene.GraphicVisuals.TryGetValue(gid, out var graphicVisual))
            canvas.Cursor = graphicVisual.Object.Kind == GraphicKind.Callout ? Cursors.SizeAll : Cursors.Hand;
        else
            canvas.Cursor = foldHit != null || nextRel != null || nextInc != null ? Cursors.Hand : Cursors.Default;
        if (nextNode != hoveredNode || nextRel != hoveredRelation || nextInc != hoveredIncomingNode || nextLinkNode != hoveredLinkNode)
        {
            hoveredNode = nextNode;
            hoveredRelation = nextRel;
            hoveredIncomingNode = nextInc;
            hoveredLinkNode = nextLinkNode;
            canvas.Invalidate();
        }
    }

    private void NavigateDirection(int dx, int dy)
    {
        if (!scene.Boxes.TryGetValue(Primary, out var current))
        {
            SelectNodes(Document.RootId);
            EnsureVisible(Document.RootId);
            return;
        }
        if (Document.Layout is Structure.Timeline or Structure.Ishikawa or Structure.Radial)
        {
            if (TryNavigateStructured(current.Node, dx, dy, out var targetId))
            {
                SelectNodes(targetId);
                EnsureVisible(targetId);
                return;
            }
        }
        Box? best = null;
        float bestScore = float.MaxValue;
        foreach (var candidate in scene.Boxes.Values)
        {
            if (candidate.Node.Id == current.Node.Id) continue;
            float vx = candidate.Center.X - current.Center.X;
            float vy = candidate.Center.Y - current.Center.Y;
            float along = vx * dx + vy * dy;
            if (along <= 1f) continue;
            float perp = MathF.Abs(vx * dy - vy * dx);
            // Strongly prefer nodes aligned along the requested axis so stepping siblings/levels feels predictable.
            float score = along + perp * 2.4f;
            if (score < bestScore) { bestScore = score; best = candidate; }
        }
        if (best == null) return;
        SelectNodes(best.Node.Id);
        EnsureVisible(best.Node.Id);
    }

    internal bool TryNavigateStructured(Node current, int dx, int dy, out Guid targetId)
    {
        targetId = Guid.Empty;
        var visibleChildren = Document.Nodes
            .Where(n => n.ParentId == current.Id && scene.Boxes.ContainsKey(n.Id))
            .OrderBy(n => n.Order)
            .ToArray();
        var visibleSiblings = current.ParentId is Guid pid
            ? Document.Nodes.Where(n => n.ParentId == pid && scene.Boxes.ContainsKey(n.Id)).OrderBy(n => n.Order).ToArray()
            : [];
        int sibIdx = Array.FindIndex(visibleSiblings, n => n.Id == current.Id);

        bool StepSibling(int delta, out Guid id)
        {
            int next = sibIdx + delta;
            if (sibIdx >= 0 && next >= 0 && next < visibleSiblings.Length)
            {
                id = visibleSiblings[next].Id;
                return true;
            }
            id = Guid.Empty;
            return false;
        }

        if (Document.Layout == Structure.Timeline)
        {
            if (current.Id == Document.RootId)
            {
                if (dx > 0 && visibleChildren.Length > 0) { targetId = visibleChildren[0].Id; return true; }
                return false;
            }
            int side = scene.TimelineSides.TryGetValue(current.Id, out int s) ? s : -1;
            if (dx != 0)
            {
                if (StepSibling(dx > 0 ? 1 : -1, out targetId)) return true;
                if (dx < 0 && current.ParentId == Document.RootId) { targetId = Document.RootId; return true; }
                return false;
            }
            if (dy == side) // moving away from axis -> first child
            {
                if (visibleChildren.Length > 0) { targetId = visibleChildren[0].Id; return true; }
                return false;
            }
            if (dy == -side && current.ParentId is Guid parent) // moving toward axis -> parent
            {
                targetId = parent;
                return true;
            }
            return false;
        }
        if (Document.Layout == Structure.Ishikawa)
        {
            if (current.Id == Document.RootId)
            {
                if (dx < 0 && visibleChildren.Length > 0) { targetId = visibleChildren[0].Id; return true; }
                return false;
            }
            if (current.ParentId == Document.RootId)
            {
                // Level-1 ribs are ordered right-to-left along the spine
                if (dx != 0)
                {
                    if (StepSibling(dx < 0 ? 1 : -1, out targetId)) return true;
                    if (dx > 0) { targetId = Document.RootId; return true; }
                    return false;
                }
                int side = scene.IshikawaSides.TryGetValue(current.Id, out int s) ? s : -1;
                if (dy == -side && visibleChildren.Length > 0) { targetId = visibleChildren[0].Id; return true; }
                return false;
            }
            // Level 2+ branches extend leftward
            if (dy != 0) return StepSibling(dy > 0 ? 1 : -1, out targetId);
            if (dx < 0 && visibleChildren.Length > 0) { targetId = visibleChildren[0].Id; return true; }
            if (dx > 0 && current.ParentId is Guid p) { targetId = p; return true; }
            return false;
        }
        if (Document.Layout == Structure.Radial)
        {
            if (current.Id == Document.RootId)
            {
                if (dx > 0 && visibleChildren.Length > 0) { targetId = visibleChildren[0].Id; return true; }
                return false;
            }
            if (dy != 0) return StepSibling(dy > 0 ? 1 : -1, out targetId);
            if (dx > 0 && visibleChildren.Length > 0) { targetId = visibleChildren[0].Id; return true; }
            if (dx < 0 && current.ParentId is Guid p) { targetId = p; return true; }
            return false;
        }
        return false;
    }

    private void ResetDrag()
    {
        dragging = pan = draggingCallout = draggingRelationBend = draggingRelationLabel
            = draggingIncomingBend = draggingIncomingLabel = draggingNewConnector = false;
        dragRelOriginal = null;
        dragIncomingNodeId = null;
        dropTargetNode = null;
        canvas.Cursor = Cursors.Default;
        if (preview != null) { preview = null; canvas.Invalidate(); }
    }

    private void Context(Point p)
    {
        menu.Items.Clear();
        void Item(string text, Action action) => menu.Items.Add(text, null, (_, _) => action());
        if (selectedIncomingNode != null)
        {
            Item("Odpojit krok    Del", DeleteSelectedRelation);
            menu.Show(canvas, p);
            return;
        }
        if (selectedRelation != null)
        {
            Item("Prohodit směr vztahu", ReverseSelectedRelation);
            Item("Odstranit vztah    Del", DeleteSelectedRelation);
            menu.Show(canvas, p);
            return;
        }
        if (selectedGraphic is Guid graphicId)
        {
            Item("Upravit text    F2", () => EditGraphicInline(graphicId));
            if (Document.Graphics.FirstOrDefault(g => g.Id == graphicId) is { Kind: not GraphicKind.Callout })
                Item("Upravit členství…", EditGraphicMembers);
            Item("Odstranit grafický objekt    Del", DeleteGraphic);
            menu.Show(canvas, p);
            return;
        }
        Item("Hlavní téma", () => Add(Document.RootId));
        Item("Volné téma", () => Add(null, p));
        if (selected.Count > 0)
        {
            Item("Ohraničení z výběru", () => CreateGraphic(GraphicKind.Boundary, false));
            if (selected.Count == 1) Item("Ohraničení větve", () => CreateGraphic(GraphicKind.Boundary, true));
            if (GraphicMembership.ValidSummary(Document.Active, selected)) Item("Přidat souhrn", () => CreateGraphic(GraphicKind.Summary, false));
            if (selected.Count == 1) Item("Přidat komentář", () => CreateGraphic(GraphicKind.Callout, false));
            Item("Podtéma    Tab", () => Add(Primary));
            if (selected.Count == 1 && Document.Layout == Structure.FamilyTree)
            {
                Item("Přidat partnera", AddPartnerToSelected);
                var famNode = Document.Nodes.FirstOrDefault(n => n.Id == Primary);
                if (famNode != null && (famNode.PartnerId != null || Document.Nodes.Any(o => o.PartnerId == famNode.Id)))
                    Item("Odpojit partnera", UnlinkPartnerFromSelected);
            }
            if (selected.Count == 1) Item("Upravit text    F2", Edit);
            if (selected.Count == 1)
            {
                Item("Obsah tématu…", EditContent);
                if (Document.Nodes.First(n => n.Id == Primary).Link.Length > 0) Item("Otevřít odkaz…", OpenLink);
                if (Document.Nodes.First(n => n.Id == Primary).InternalLink is { } ctxLink)
                    Item("Přejít na interní odkaz", () => NavigateInternalLink(ctxLink));
                if (Primary != Document.RootId)
                {
                    Item("Zobrazit jen tuto větev    Ctrl+Shift+B", () => FocusBranch(Primary));
                    Item("Vytvořit novou mapu z větve…", () => ExtractBranchToNewMap(Primary));
                }
            }
            if (focusedBranchId != null) Item("Zobrazit celou mapu", () => FocusBranch(null));
            if (selected.Count == 2) Item("Přidat / odstranit vztah", ToggleSelectedRelation);
            Item("Kopírovat    Ctrl+C", () => CopySelection(false));
            if (!selected.Contains(Document.RootId)) Item("Vyjmout    Ctrl+X", () => CopySelection(true));
            if (selected.Count == 1) Item("Vložit    Ctrl+V", PasteSelection);
            if (!selected.Contains(Document.RootId)) Item("Duplikovat    Ctrl+D", DuplicateSelection);
            Item("Sbalit / rozbalit    Mezerník", Fold);
            if (selected.Any(id => id != Document.RootId)) Item("Odstranit větev    Del", () => Apply(Document.Delete(selected)));
        }
        else
        {
            Item("Vložit    Ctrl+V", PasteSelection);
        }
        Item("Přizpůsobit    Ctrl+0", Fit);
        menu.Show(canvas, p);
    }

    private static bool HasFocusedTextInput(Control control)
    {
        if (control.Focused && (control is TextBoxBase || control is ComboBox { DropDownStyle: not ComboBoxStyle.DropDownList })) return true;
        return control.Controls.Cast<Control>().Any(child => child.ContainsFocus && HasFocusedTextInput(child));
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key)
    {
        if (key == Keys.F1)
        {
            MessageBox.Show(this,
                "Dokument: Ctrl+N nový, Ctrl+O otevřít, Ctrl+S uložit, Ctrl+Shift+S uložit jako, Ctrl+PageDown a Ctrl+PageUp další a předchozí mapa, Ctrl+F4 zavřít mapu.\n\n" +
                "Témata a objekty: Tab nebo Insert podtéma, Enter sourozenec, Alt+šipky přesun pořadí, F2 upravit text, Delete odstranit, mezerník sbalit nebo rozbalit, šipky a Home navigace.\n\n" +
                "Výběr a schránka: Ctrl+klik přepne výběr, Shift+tažení přidá, Ctrl+Shift+tažení odebere, Ctrl+A vybere vše; Ctrl+C kopíruje, Ctrl+X vyjme, Ctrl+V vloží, Ctrl+D duplikuje.\n\n" +
                "Zobrazení: kolečko nebo Ctrl+kolečko přiblíží, Ctrl++ / Ctrl+- přiblíží/oddálí, Ctrl+0 přizpůsobí, Ctrl+1 nastaví 100 %, Space+tažení posune plátno, Ctrl+F hledá, Ctrl+B knihovna, Ctrl+I inspektor, Ctrl+G mřížka, F11 nebo Ctrl+Shift+F soustředění.\n\n" +
                "Historie a nápověda: Ctrl+Z zpět, Ctrl+Y nebo Ctrl+Shift+Z znovu, Escape zruší probíhající akci, F1 zobrazí tento přehled.",
                "Klávesové zkratky Mastermindu", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return true;
        }
        if (key == Keys.Escape && marquee) { EndMarquee(true); return true; }
        if (key == Keys.Escape && (dragging || pan || draggingCallout || draggingRelationBend || draggingRelationLabel
            || draggingIncomingBend || draggingIncomingLabel || draggingNewConnector)) { ResetDrag(); canvas.Capture = false; return true; }
        if (editing != null && key is Keys.Enter or Keys.Escape)
        {
            Finish(key == Keys.Escape);
            canvas.Focus();
            return true;
        }
        if (key == Keys.Escape && (graphicText.ContainsFocus || relationLabel.ContainsFocus || contentNote.ContainsFocus || contentLink.ContainsFocus
            || metaSubtitle.ContainsFocus || metaStatus.ContainsFocus || metaProgressValue.ContainsFocus
            || familyBirthBox.ContainsFocus || familyDeathBox.ContainsFocus || pieWeightBox.ContainsFocus
            || graphicOpacity.ContainsFocus || graphicWeight.ContainsFocus || graphicSize.ContainsFocus || graphicThickness.ContainsFocus || relationWidth.ContainsFocus))
        {
            SyncInspector();
            return true;
        }
        if (key == Keys.Escape)
        {
            if (floatingPalette is { Visible: true }) { HideFloatingPalette(); return true; }
            if (searchBarVisible) { CloseSearchBar(); return true; }
            if (filterBarVisible) { ToggleFilterBar(false); return true; }
            if (focusedBranchId != null) { FocusBranch(null); return true; }
            if (focusMode) { ToggleFocusMode(); return true; }
        }
        if (key is (Keys.Control | Keys.S) or (Keys.Control | Keys.Shift | Keys.S))
        {
            Finish(); Save(key.HasFlag(Keys.Shift)); return true;
        }
        if (key == (Keys.Control | Keys.PageDown)) { StepSession(1); return true; }
        if (key == (Keys.Control | Keys.PageUp)) { StepSession(-1); return true; }
        if (key == (Keys.Control | Keys.F4)) { CloseSession(active); canvas.Focus(); return true; }
        if (editing != null)
        {
            if (key is (Keys.Control | Keys.B) or (Keys.Control | Keys.I) or (Keys.Control | Keys.G)
                or Keys.F11 or (Keys.Control | Keys.Shift | Keys.F))
            {
                suppressFinishOnLostFocus = true;
                try
                {
                    if (key == (Keys.Control | Keys.B)) ToggleLibraryPanel();
                    else if (key == (Keys.Control | Keys.I)) ToggleInspectorPanel();
                    else if (key == (Keys.Control | Keys.G)) ToggleGrid();
                    else ToggleFocusMode();
                    editing?.Focus();
                }
                finally { suppressFinishOnLostFocus = false; }
                return true;
            }
            return base.ProcessCmdKey(ref msg, key);
        }
        if (contentNote.ContainsFocus && key is (Keys.Control | Keys.B) or (Keys.Control | Keys.I)
            or (Keys.Control | Keys.U) or (Keys.Control | Keys.Shift | Keys.L))
            return base.ProcessCmdKey(ref msg, key);
        if (HasFocusedTextInput(this) && key is (Keys.Control | Keys.C) or (Keys.Control | Keys.X) or (Keys.Control | Keys.V)
            or (Keys.Control | Keys.A) or (Keys.Control | Keys.Z) or (Keys.Control | Keys.Y) or (Keys.Control | Keys.Shift | Keys.Z))
            return base.ProcessCmdKey(ref msg, key);
        switch (key)
        {
            case Keys.Control | Keys.C when canvas.Focused: CopySelection(false); break;
            case Keys.Control | Keys.X when canvas.Focused: CopySelection(true); break;
            case Keys.Control | Keys.V when canvas.Focused: PasteSelection(); break;
            case Keys.Control | Keys.D when canvas.Focused: DuplicateSelection(); break;
            case Keys.Control | Keys.N: Replace(false); break;
            case Keys.Control | Keys.O: Replace(true); break;
            case Keys.Control | Keys.P: PrintSheet(); break;
            case Keys.Control | Keys.F: OpenSearch(); break;
            case Keys.Control | Keys.B: ToggleLibraryPanel(); break;
            case Keys.Control | Keys.I: ToggleInspectorPanel(); break;
            case Keys.Control | Keys.Shift | Keys.O: ToggleOutlineMode(); break;
            case Keys.Control | Keys.Shift | Keys.L: ToggleFilterBar(); break;
            case Keys.Control | Keys.Shift | Keys.B:
                if (focusedBranchId != null && (selected.Count != 1 || Primary == focusedBranchId)) FocusBranch(null);
                else if (selected.Count == 1 && Primary != Document.RootId) FocusBranch(Primary);
                break;
            case Keys.Alt | Keys.Back:
            case Keys.BrowserBack:
                if (navHistory.CanGoBack) NavigateBack();
                break;
            case Keys.Control | Keys.G: ToggleGrid(); break;
            case Keys.Control | Keys.M: ToggleMinimap(); break;
            case Keys.F11:
            case Keys.Control | Keys.Shift | Keys.F: ToggleFocusMode(); break;
            case Keys.Control | Keys.Z: Travel(false); break;
            case Keys.Control | Keys.Shift | Keys.Z:
            case Keys.Control | Keys.Y: Travel(true); break;
            case Keys.Control | Keys.D0: Fit(); break;
            case Keys.Control | Keys.D1: SetZoom(Dpi); break;
            case Keys.Control | Keys.Oemplus:
            case Keys.Control | Keys.Add: Zoom(Middle, 1.25f); break;
            case Keys.Control | Keys.OemMinus:
            case Keys.Control | Keys.Subtract: Zoom(Middle, .8f); break;
            case Keys.Control | Keys.A when canvas.Focused: SelectNodes(scene.Boxes.Keys.ToArray()); break;
            case Keys.Home when canvas.Focused:
                SelectNodes(Document.RootId);
                if (view.Scale < Dpi * 0.75f) SetZoom(Dpi);
                else CenterOn(Document.RootId);
                break;
            case Keys.Alt | Keys.Up when canvas.Focused:
            case Keys.Alt | Keys.Left when canvas.Focused:
                ReorderSelectedSibling(-1); break;
            case Keys.Alt | Keys.Down when canvas.Focused:
            case Keys.Alt | Keys.Right when canvas.Focused:
                ReorderSelectedSibling(1); break;
            case Keys.Up when canvas.Focused: NavigateDirection(0, -1); break;
            case Keys.Down when canvas.Focused: NavigateDirection(0, 1); break;
            case Keys.Left when canvas.Focused: NavigateDirection(-1, 0); break;
            case Keys.Right when canvas.Focused: NavigateDirection(1, 0); break;
            case Keys.F2 when canvas.Focused:
                if (selectedGraphic is Guid editGraphicId) EditGraphicInline(editGraphicId);
                else Edit();
                break;
            case Keys.Space when canvas.Focused: break;
            case Keys.Delete when canvas.Focused:
                if (selectedRelation != null || selectedIncomingNode != null) DeleteSelectedRelation();
                else if (selectedGraphic != null) DeleteGraphic();
                else Apply(Document.Delete(selected));
                break;
            case Keys.Enter when canvas.Focused:
                Add(Primary == Document.RootId ? Primary : scene.Boxes[Primary].Node.ParentId); break;
            case Keys.Insert when canvas.Focused:
            case Keys.Tab when canvas.Focused: Add(Primary); break;
            default: return base.ProcessCmdKey(ref msg, key);
        }
        return true;
    }
}
