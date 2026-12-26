using System.ComponentModel;
using RadimHub.Controls;
using RadimHub.Modules.Cookbook.Data;

namespace RadimHub.Modules.Cookbook.UI;

/// <summary>One choice of an icon or a colour.</summary>
internal sealed class ChoiceTile : RadioButton
{
    private readonly string? _icon;
    private readonly string _key;
    private CookbookLook _look = new(true);
    private string _color = "green";

    public ChoiceTile(string key, string label, string? icon)
    {
        (_key, _icon) = (key, icon);
        Text = label;
        UseMnemonic = false;
        AutoSize = false;
        Font = new Font("Segoe UI", 9.5f);
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
    }

    public string Key => _key;

    /// <summary>The colour of the collection, shown on its icons.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string CollectionColor { set { _color = value; Invalidate(); } }

    public void ApplyLook(CookbookLook look)
    {
        _look = look;
        BackColor = look.Tokens.Panel;
        ForeColor = look.Tokens.Text;
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        Color surface = Checked ? _look.Tint : _look.Tokens.Raised;
        Paint2.Round(g, new(1, 1, Width - 3, Height - 3), LogicalToDeviceUnits(6), surface, Checked || Focused ? _look.Accent : _look.Tokens.Border,
            Focused ? LogicalToDeviceUnits(2) : Checked ? LogicalToDeviceUnits(1) + .5f : 1);
        int icon = LogicalToDeviceUnits(18), pad = LogicalToDeviceUnits(10);
        var box = new RectangleF(pad, (Height - icon) / 2f, icon, icon);
        if (_icon is not null) _look.Icon(g, _icon, box, _look.CollectionColor(_color), surface);
        // High contrast shows one colour for all; the label tells them apart.
        else Paint2.Round(g, RectangleF.Inflate(box, -1, -1), icon / 2f, _look.CollectionColor(_key));
        int left = pad + icon + LogicalToDeviceUnits(8);
        TextRenderer.DrawText(g, Text, Font, Rectangle.FromLTRB(left, 0, Width - LogicalToDeviceUnits(6), Height), ForeColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
    }
}

/// <summary>Choices side by side, one of them selected.</summary>
internal sealed class ChoiceTiles : Panel, IPageBlock, ICookbookSurface
{
    private readonly ChoiceTile[] _tiles;

    public ChoiceTiles(string name, string label, IEnumerable<ChoiceTile> tiles, string selected)
    {
        Name = name;
        AccessibleName = label;
        AccessibleRole = AccessibleRole.Grouping;
        _tiles = [.. tiles];
        Controls.AddRange(_tiles);
        foreach (ChoiceTile tile in _tiles) tile.Name = name + tile.Key;
        (_tiles.FirstOrDefault(tile => tile.Key == selected) ?? _tiles[0]).Checked = true;
        foreach (ChoiceTile tile in _tiles) tile.CheckedChanged += (_, _) => { if (tile.Checked) Changed?.Invoke(); };
    }

    public event Action? Changed;
    public string Value => _tiles.First(tile => tile.Checked).Key;
    public void ShowColor(string color) { foreach (ChoiceTile tile in _tiles) tile.CollectionColor = color; }

    public int HeightFor(int width) => Arrange(width, place: false);
    protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); if (_tiles is not null) Arrange(Width, place: true); }

    private int Arrange(int width, bool place)
    {
        int gap = LogicalToDeviceUnits(8), height = LogicalToDeviceUnits(ControlTokens.Height);
        int columns = Math.Clamp((width + gap) / (LogicalToDeviceUnits(132) + gap), 1, 6), column = (width - (columns - 1) * gap) / columns;
        if (place) for (int i = 0; i < _tiles.Length; i++) _tiles[i].SetBounds(i % columns * (column + gap), i / columns * (height + gap), column, height);
        return (_tiles.Length + columns - 1) / columns * (height + gap) - gap;
    }

    public void ApplyLook(CookbookLook look)
    {
        BackColor = look.Tokens.Panel;
        foreach (ChoiceTile tile in _tiles) tile.ApplyLook(look);
    }
}

/// <summary>The form of one collection.</summary>
internal sealed class CollectionEditor : FormPage
{
    private readonly RecipeCollection _original;
    private readonly FluentTextBox _name = Box("CollectionName", "Název kolekce", 100);
    private readonly TextArea _description = new("CollectionDescription", "Popis", 2);
    private readonly ChoiceTiles _icon, _color;

    public CollectionEditor(RecipeCollection collection)
    {
        Name = "CollectionEditor";
        _original = collection;
        _name.Text = collection.Name;
        _description.Value = collection.Description;
        _icon = new ChoiceTiles("CollectionIcon", "Ikona", CookbookCatalog.CollectionIcons.Select(choice => new ChoiceTile(choice.Key, choice.Label, choice.Icon)), collection.Icon);
        _color = new ChoiceTiles("CollectionColor", "Barva", CookbookCatalog.CollectionColors.Select(color => new ChoiceTile(color.Key, color.Label, null)), collection.Color);
        _icon.ShowColor(_color.Value);
        _color.Changed += () => _icon.ShowColor(_color.Value);
        Show(new FormSection("Kolekce", new Field("Název", _name), new Field("Popis", _description), new Field("Ikona", _icon), new Field("Barva", _color)));
    }

    public override string Heading => _original.Id == 0 ? "Nová kolekce" : "Úprava kolekce";
    public override string Question => "Kolekce má neuložené změny. Uložit je?";
    public override bool CanDelete => _original.Id != 0;
    public RecipeCollection Collection => _original;
    protected override string State => string.Join('\u001f', _name.Text, _description.Value, _icon.Value, _color.Value);
    public override void FocusFirst() => _name.Focus();

    public override string? Save(CookbookStore store)
    {
        _name.InvalidInput = false;
        if (_name.Text.Trim().Length == 0)
        {
            _name.InvalidInput = true;
            _name.Focus();
            return "Vyplňte název kolekce.";
        }
        var collection = new RecipeCollection { Id = _original.Id, Name = _name.Text.Trim(), Description = _description.Value.Trim(), Icon = _icon.Value, Color = _color.Value };
        return store.SaveCollection(collection, out string? error) ? null : error;
    }
}

/// <summary>All collections in the order of the sidebar.</summary>
internal sealed class CollectionList : Panel, IPageBlock, ICookbookSurface
{
    private readonly List<Line> _lines = [];
    private CookbookLook _look = new(true);

    public CollectionList() => Name = "CollectionList";

    public event Action<RecipeCollection>? Opened;
    /// <summary>The ids in the new order.</summary>
    public event Action<IReadOnlyList<long>>? Ordered;

    public void Show(IReadOnlyList<RecipeCollection> collections, Func<long, int> recipes)
    {
        (long id, string? button) = _lines.FirstOrDefault(line => line.ContainsFocus) is { } focused
            ? (focused.Collection.Id, focused.Controls.Cast<Control>().First(control => control.Focused).Name) : (0, null);
        Line[] old = [.. _lines];
        _lines.Clear();
        SuspendLayout();
        for (int i = 0; i < collections.Count; i++)
        {
            var line = new Line(collections[i], recipes(collections[i].Id), i == 0, i == collections.Count - 1) { TabIndex = i };
            line.ApplyLook(_look);
            line.Opened += collection => Opened?.Invoke(collection);
            line.Moved += Shift;
            _lines.Add(line);
            Controls.Add(line);
        }
        ResumeLayout(true);
        PageBody.Relayout(this);
        // Keep the focus on the same button, or on the collection when its button is disabled at the end of the list.
        if (_lines.FirstOrDefault(line => line.Collection.Id == id) is { } again)
            (again.Controls.Cast<Control>().First(control => control.Name == button) is { Enabled: true } same ? same : again.Controls[0]).Focus();
        foreach (Line line in old)
        {
            Controls.Remove(line);
            // A button of an old line may still be handling its click.
            if (IsHandleCreated) BeginInvoke(line.Dispose); else line.Dispose();
        }
    }

    private void Shift(Line line, int step)
    {
        int index = _lines.IndexOf(line);
        List<long> ids = [.. _lines.Select(item => item.Collection.Id)];
        (ids[index], ids[index + step]) = (ids[index + step], ids[index]);
        Ordered?.Invoke(ids);
    }

    public int HeightFor(int width) => _lines.Count * LogicalToDeviceUnits(60);

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_lines is null) return;
        int height = LogicalToDeviceUnits(60);
        for (int i = 0; i < _lines.Count; i++) _lines[i].SetBounds(0, i * height, Width, height - LogicalToDeviceUnits(8));
    }

    public void ApplyLook(CookbookLook look)
    {
        _look = look;
        BackColor = look.Tokens.Canvas;
        foreach (Line line in _lines) line.ApplyLook(look);
    }

    private sealed class Line : Panel, ICookbookSurface
    {
        private readonly CollectionButton _open;
        private readonly IconButton _up = new("ui-up", "Posunout nahoru", showText: false) { Name = "CollectionUp" }, _down = new("ui-down", "Posunout dolů", showText: false) { Name = "CollectionDown" };

        public Line(RecipeCollection collection, int recipes, bool first, bool last)
        {
            Name = "CollectionLine" + collection.Id;
            Collection = collection;
            _open = new CollectionButton(collection, recipes);
            (_up.Enabled, _down.Enabled) = (!first, !last);
            Controls.AddRange([_open, _up, _down]);
            _open.Click += (_, _) => Opened?.Invoke(collection);
            _up.Click += (_, _) => Moved?.Invoke(this, -1);
            _down.Click += (_, _) => Moved?.Invoke(this, 1);
        }

        public RecipeCollection Collection { get; }
        public event Action<RecipeCollection>? Opened;
        public event Action<Line, int>? Moved;

        public void ApplyLook(CookbookLook look)
        {
            BackColor = look.Tokens.Canvas;
            _open.ApplyLook(look);
            _up.ApplyLook(look);
            _down.ApplyLook(look);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_open is null) return;
            int button = LogicalToDeviceUnits(ControlTokens.Height), gap = LogicalToDeviceUnits(4), top = (Height - button) / 2;
            _down.SetBounds(Width - button, top, button, button);
            _up.SetBounds(Width - 2 * button - gap, top, button, button);
            _open.SetBounds(0, 0, Math.Max(1, Width - 2 * button - gap - LogicalToDeviceUnits(10)), Height);
        }
    }

    private sealed class CollectionButton : FluentButton
    {
        private readonly RecipeCollection _collection;
        private readonly Font _small = new("Segoe UI", 9);
        private readonly string _about;
        private CookbookLook _look = new(true);

        public CollectionButton(RecipeCollection collection, int recipes)
        {
            _collection = collection;
            Name = "CollectionOpen";
            Text = collection.Name;
            Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            UseMnemonic = false;
            Cursor = Cursors.Hand;
            _about = Czech.Recipes(recipes) + (collection.Description.Length == 0 ? "" : " · " + collection.Description.ReplaceLineEndings(" "));
            AccessibleName = "Upravit kolekci " + collection.Name;
            AccessibleDescription = _about;
        }

        public void ApplyLook(CookbookLook look)
        {
            _look = look;
            Accent = look.Accent;
            BackColor = look.Tokens.Panel;
            ForeColor = look.Tokens.Text;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent?.BackColor ?? BackColor);
            Paint2.Round(g, new(1, 1, Width - 3, Height - 3), LogicalToDeviceUnits(8), BackColor, Hovered || Focused ? _look.Accent : _look.Tokens.Border, Focused ? LogicalToDeviceUnits(2) : 1);
            int icon = LogicalToDeviceUnits(24), pad = LogicalToDeviceUnits(14), left = 2 * pad + icon, width = Width - left - pad, top = (Height - Font.Height - _small.Height) / 2;
            _look.Icon(g, CookbookWorkspace.IconOf(_collection), new(pad, (Height - icon) / 2f, icon, icon), _look.CollectionColor(_collection.Color), BackColor);
            const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g, Text, Font, new Rectangle(left, top, width, Font.Height), ForeColor, flags);
            TextRenderer.DrawText(g, _about, _small, new Rectangle(left, top + Font.Height, width, _small.Height), _look.Tokens.Muted, flags);
        }

        protected override void Dispose(bool disposing) { base.Dispose(disposing); if (disposing) _small.Dispose(); }
    }
}
