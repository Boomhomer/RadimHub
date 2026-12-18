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

    private void EditGraphicInline(Guid id)
    {
        if (editing != null || !scene.GraphicVisuals.TryGetValue(id, out var visual)) return;
        var graphic = visual.Object;
        editId = id;
        editingGraphic = true;
        var field = editing = new TextBox
        {
            Multiline = true, Text = graphic.Text, MaxLength = 4096, BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.FromArgb(255, Color.FromArgb(graphic.Style.Fill)),
            ForeColor = Color.FromArgb(255, Color.FromArgb(graphic.Style.Ink)),
            Font = new Font(graphic.Style.Family, Math.Clamp(graphic.Style.Size * .72f, 9f, 22f)),
            ScrollBars = ScrollBars.Vertical, AccessibleName = "Text komentáře"
        };
        canvas.Controls.Add(field);
        RepositionInlineEditor();
        field.TextChanged += (_, _) => timer.Start();
        field.LostFocus += (_, _) => { if (!IsDisposed && editing == field && !suppressFinishOnLostFocus) Finish(); };
        field.Focus();
        field.SelectAll();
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
            var measure = Box.Measure(new Node(item.Id, null, 0, item.Text, item.Style), false).Bounds;
            var layouts = Enum.GetValues<Structure>().Select(layout => new Geometry(Geometry.Switch(Document, layout), true)).ToArray();
            var offsets = new List<Position>();
            foreach (float x in new[] { 0f, 80f, 160f, 240f })
                foreach (float y in new[] { 0f, 60f, -60f, 120f, -120f, 180f, -180f }) offsets.Add(new(x, y));
            int bestScore = int.MaxValue;
            foreach (var offset in offsets)
            {
                int score = 0;
                foreach (var layout in layouts)
                {
                    var sourceBox = layout.Boxes[members[0]].Bounds;
                    var candidate = SkiaSharp.SKRect.Create(sourceBox.Right + 30 + offset.X, sourceBox.Top + offset.Y, measure.Width, measure.Height);
                    score += layout.Boxes.Values.Count(b => b.Bounds.IntersectsWith(candidate));
                    score += layout.GraphicVisuals.Values.Count(v => v.Object.Kind != GraphicKind.Boundary && v.Bounds.IntersectsWith(candidate));
                }
                if (score >= bestScore) continue;
                bestScore = score;
                item = item with { Offset = offset };
                if (score == 0) break;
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

    private void EditGraphicMembers()
    {
        if (selectedGraphic is not Guid id || Document.Graphics.FirstOrDefault(g => g.Id == id) is not { } item
            || item.Kind == GraphicKind.Callout) return;
        using var dialog = Dialog("Členství objektu", new Size(450, 450));
        var choices = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false, AccessibleName = "Členové objektu" };
        var nodes = Document.Nodes.OrderBy(n => n.Order).ToArray();
        foreach (var node in nodes) choices.Items.Add(node.Text.ReplaceLineEndings(" "), item.Members.Contains(node.Id));
        var accept = new RadimHub.Controls.FluentButton { Text = "Potvrdit", AutoSize = true, Primary = true };
        accept.Click += (_, _) =>
        {
            var members = choices.CheckedIndices.Cast<int>().Select(i => nodes[i].Id).ToArray();
            if (members.Length == 0 || item.Kind == GraphicKind.Summary && !GraphicMembership.ValidSummary(Document.Active, members))
            {
                MessageBox.Show(dialog, item.Kind == GraphicKind.Summary
                    ? "Vyberte alespoň dva souvislé sourozence ve stejné větvi."
                    : "Vyberte alespoň jedno téma.", "Členství objektu", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            EditGraphic(g => g with { Members = members });
            dialog.Close();
        };
        dialog.Controls.Add(choices);
        var actions = Actions(dialog, accept);
        actions.Dock = DockStyle.Bottom;
        dialog.Controls.Add(actions);
        dialog.ShowDialog(this);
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
