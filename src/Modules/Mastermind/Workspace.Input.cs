using SkiaSharp;

namespace RadimHub.Mastermind;

internal sealed partial class Workspace
{
    private Guid Primary => selected.LastOrDefault(Document.RootId);
    private TextBox? editing;
    private Guid editId;
    private Point start, last;
    private bool pan, dragging;
    private Map? preview;

    private void SelectNodes(params Guid[] ids)
    {
        selected.Clear();
        selected.UnionWith(ids);
        SyncInspector();
        UpdateStatus();
        canvas.Invalidate();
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
        var field = editing = new TextBox { Multiline = true, Text = b.Node.Text, MaxLength = 4096,
            ScrollBars = ScrollBars.Vertical, AccessibleName = "Text tématu",
            Bounds = new(Math.Clamp(x - w/2, 0, canvas.Width-w), Math.Clamp(y-h/2,0,canvas.Height-h), w,h) };
        canvas.Controls.Add(field);
        field.TextChanged += (_, _) => timer.Start();
        field.LostFocus += (_, _) => Finish();
        field.Focus();
        field.SelectAll();
    }

    private void Finish(bool cancel = false)
    {
        if (editing is not { } field) return;
        editing = null;
        string text = field.Text;
        field.Dispose();
        if (cancel) RefreshMap();
        else Apply(Document.Change([editId], n => n with { Text = text }));
    }

    private void Fold() => Apply(Document.Change(selected.Where(id => scene.Boxes[id].HasChildren),
        n => n with { Folded = !n.Folded }));

    private void BindInput()
    {
        canvas.MouseWheel += (_, e) => { Finish(); Zoom(e.Location, e.Delta > 0 ? 1.15f : 1/1.15f); };
        canvas.MouseDown += (_, e) =>
        {
            canvas.Focus();
            Finish();
            var point = view.World(e.Location);
            var box = scene.Hit(point);
            if (e.Button == MouseButtons.Left)
            {
                var plus = scene.Boxes.Values.LastOrDefault(b => b.HasChildren && b.Node.Folded &&
                    Math.Abs(b.Bounds.Right - point.X) <= 9 && Math.Abs(b.Center.Y - point.Y) <= 9);
                if (plus != null) { SelectNodes(plus.Node.Id); Fold(); return; }
            }
            if (e.Button == MouseButtons.Right)
            {
                if (box == null) SelectNodes();
                else if (!selected.Contains(box.Node.Id)) SelectNodes(box.Node.Id);
                Context(e.Location);
                return;
            }
            start = last = e.Location;
            pan = e.Button == MouseButtons.Middle || box == null;
            if (pan)
            {
                if (e.Button == MouseButtons.Left) SelectNodes();
                if (e.Clicks == 2 && e.Button == MouseButtons.Left) { pan = false; Add(null, e.Location); }
                return;
            }
            var id = box!.Node.Id;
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
            if (e.Button == MouseButtons.None) { ResetDrag(); return; }
            if (pan)
            {
                autoFit = false;
                view.Pan(e.X - last.X, e.Y - last.Y);
                last = e.Location;
                canvas.Invalidate();
            }
            else if (dragging && Math.Abs(start.X-e.X) + Math.Abs(start.Y-e.Y) >= 5)
            {
                preview = Document.Move(selected, (e.X-start.X)/view.Scale, (e.Y-start.Y)/view.Scale);
                canvas.Invalidate();
            }
        };
        canvas.MouseUp += (_, e) =>
        {
            var move = preview;
            ResetDrag();
            if (move == null) return;
            autoFit = false;
            var target = scene.Hit(view.World(e.Location));
            if (target == null || selected.Contains(target.Node.Id)) Apply(move);
            else
            {
                try { Apply(Document.Attach(selected, target.Node.Id)); }
                catch (InvalidDataException ex) { Warn(ex.Message); }
            }
        };
    }

    private void ResetDrag()
    {
        dragging = pan = false;
        if (preview != null) { preview = null; canvas.Invalidate(); }
    }

    private void Context(Point p)
    {
        menu.Items.Clear();
        void Item(string text, Action action) => menu.Items.Add(text, null, (_, _) => action());
        Item("Hlavní téma", () => Add(Document.RootId));
        Item("Volné téma", () => Add(null, p));
        if (selected.Count > 0)
        {
            Item("Podtéma    Tab", () => Add(Primary));
            if (selected.Count == 1) Item("Upravit text    F2", Edit);
            if (selected.Count == 1)
            {
                Item("Obsah tématu…", EditContent);
                if (Document.Nodes.First(n => n.Id == Primary).Link.Length > 0) Item("Otevřít odkaz…", OpenLink);
            }
            if (selected.Count == 2) Item("Přidat / odstranit vztah", ToggleSelectedRelation);
            Item("Sbalit / rozbalit    Mezerník", Fold);
            if (selected.Any(id => id != Document.RootId)) Item("Odstranit větev    Del", () => Apply(Document.Delete(selected)));
        }
        Item("Přizpůsobit    Ctrl+0", Fit);
        menu.Show(canvas, p);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key)
    {
        if (editing != null && key is Keys.Enter or Keys.Escape)
        {
            Finish(key == Keys.Escape);
            canvas.Focus();
            return true;
        }
        if (key is (Keys.Control | Keys.S) or (Keys.Control | Keys.Shift | Keys.S))
        {
            Finish(); Save(key.HasFlag(Keys.Shift)); return true;
        }
        if (editing != null) return base.ProcessCmdKey(ref msg, key);
        switch (key)
        {
            case Keys.Control | Keys.N: Replace(false); break;
            case Keys.Control | Keys.O: Replace(true); break;
            case Keys.Control | Keys.F: OpenSearch(); break;
            case Keys.Control | Keys.B: ToggleLibraryPanel(); break;
            case Keys.Control | Keys.I: ToggleInspectorPanel(); break;
            case Keys.Control | Keys.G: ToggleGrid(); break;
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
            case Keys.F2 when canvas.Focused: Edit(); break;
            case Keys.Space when canvas.Focused: Fold(); break;
            case Keys.Delete when canvas.Focused: Apply(Document.Delete(selected)); break;
            case Keys.Enter when canvas.Focused:
                Add(Primary == Document.RootId ? Primary : scene.Boxes[Primary].Node.ParentId); break;
            case Keys.Insert when canvas.Focused:
            case Keys.Tab when canvas.Focused: Add(Primary); break;
            default: return base.ProcessCmdKey(ref msg, key);
        }
        return true;
    }
}
