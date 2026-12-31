namespace RadimHub.Mastermind;

internal sealed partial class Workspace
{
    private void SelectGraphic(Guid id)
    {
        CommitInspectorContent();
        selected.Clear();
        selectedRelation = null;
        selectedIncomingNode = null;
        selectedGraphic = id;
        SyncInspector();
        UpdateStatus();
        UpdateAlignmentBar();
        canvas.Invalidate();
    }

    private void EditGraphicInline(Guid id)
    {
        if (editing != null || !scene.GraphicVisuals.TryGetValue(id, out var visual)) return;
        var graphic = visual.Object;
        editId = id;
        editingGraphic = true;
        int bgRgb = graphic.Kind == GraphicKind.Boundary && graphic.Style.Opacity < 60 ? Document.Background : graphic.Style.Fill;
        var field = editing = new TextBox
        {
            Multiline = true, Text = graphic.Text, MaxLength = 4096, BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.FromArgb(255, Color.FromArgb(bgRgb)),
            ForeColor = Color.FromArgb(255, Color.FromArgb(graphic.Style.Ink)),
            Font = new Font(graphic.Style.Family, Math.Clamp(graphic.Style.Size * .72f, 9f, 22f),
                (graphic.Style.Bold ? FontStyle.Bold : FontStyle.Regular) | (graphic.Style.Italic ? FontStyle.Italic : FontStyle.Regular)),
            ScrollBars = ScrollBars.Vertical,
            AccessibleName = graphic.Kind switch
            {
                GraphicKind.Callout => "Text komentáře",
                GraphicKind.Summary => "Text souhrnu",
                _ => "Nadpis ohraničení"
            }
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
        bool darkBg = Renderer.IsDarkColor(Document.Background);
        var style = darkBg
            ? new Style
            {
                Fill = kind == GraphicKind.Boundary ? 0x3a527a : 0x26324d,
                Border = 0x7aa2f7,
                Line = 0x7aa2f7,
                Ink = 0xe7eaff,
                Opacity = kind == GraphicKind.Boundary ? 25 : 100
            }
            : new Style
            {
                Fill = 0xe7efff,
                Border = 0x6987c1,
                Line = 0x6987c1,
                Ink = 0x233555,
                Opacity = kind == GraphicKind.Boundary ? 20 : 100
            };
        var item = new GraphicObject(Guid.NewGuid(), kind, members) { Style = style,
            Text = kind == GraphicKind.Summary ? "Souhrn" : kind == GraphicKind.Callout ? "Komentář" : "" };
        if (kind == GraphicKind.Callout)
            item = item with { Offset = Geometry.DefaultCalloutOffset(Document, members[0], item) };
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
        var children = Document.Nodes.OrderBy(n => n.Order).ToLookup(n => n.ParentId);
        var ordered = new List<(Node Node, int Depth)>();
        void Visit(Node node, int depth)
        {
            ordered.Add((node, depth));
            foreach (var child in children[node.Id]) Visit(child, depth + 1);
        }
        foreach (var root in children[null]) Visit(root, 0);
        var nodes = ordered.Select(entry => entry.Node).ToArray();
        foreach (var (node, depth) in ordered)
            choices.Items.Add(new string(' ', Math.Min(depth, 16) * 2) + node.Text.ReplaceLineEndings(" "), item.Members.Contains(node.Id));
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
            if (members.Length != item.Members.Length || !members.ToHashSet().SetEquals(item.Members))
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
