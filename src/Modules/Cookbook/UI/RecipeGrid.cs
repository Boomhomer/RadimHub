using RadimHub.Controls;
using RadimHub.Modules.Cookbook.Data;

namespace RadimHub.Modules.Cookbook.UI;

/// <summary>One recipe of the list: a picture area, the title, time, servings, status and tags. The whole card opens the recipe.</summary>
internal sealed class RecipeCard : FluentButton
{
    private readonly Font _title = new("Segoe UI", 11, FontStyle.Bold), _small = new("Segoe UI", 9);
    private CookbookLook _look = new(true);
    private RecipeSummary? _recipe;
    private RecipeCollection? _collection;

    public RecipeCard()
    {
        Name = "RecipeCard";
        Font = _small;
        UseMnemonic = false;
        Cursor = Cursors.Hand;
    }

    public RecipeSummary Recipe => _recipe!;

    /// <summary>The preview of a stored photo, drawn at once.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Func<long, Image?>? Photo { get; set; }

    public void Show(RecipeSummary recipe, RecipeCollection? collection)
    {
        (_recipe, _collection) = (recipe, collection);
        AccessibleName = recipe.Title;
        AccessibleDescription = string.Join(", ", new[] { CookbookCatalog.StatusLabel(recipe.Status), Time, Servings }.Concat(recipe.Tags).Where(part => part.Length > 0));
        Invalidate();
    }

    private string Time => Recipe.TotalMinutes > 0 ? Czech.Minutes(Recipe.TotalMinutes) : "";
    private string Servings => Recipe.Servings > 0 ? Czech.Servings(Recipe.Servings) : "";
    private int Picture => LogicalToDeviceUnits(116);
    /// <summary>The picture, two lines of the title, one line of facts and one of tags.</summary>
    public int NaturalHeight => Picture + LogicalToDeviceUnits(34) + 2 * _title.Height + 2 * _small.Height;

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
        if (_recipe is null) return;
        Graphics g = e.Graphics;
        Color canvas = Parent?.BackColor ?? _look.Tokens.Canvas, panel = _look.Tokens.Panel;
        g.Clear(canvas);
        bool active = Hovered || Focused;
        int radius = LogicalToDeviceUnits(10), pad = LogicalToDeviceUnits(14), icon = LogicalToDeviceUnits(14);
        var card = new RectangleF(1, 1, Width - 3, Height - 3);
        Paint2.Round(g, card, radius, Hovered && !CookbookLook.Contrast ? _look.Tokens.Raised : panel);

        // Without a photo the picture area carries the icon of the recipe's collection.
        Color ink = _collection is null ? _look.Accent : _look.CollectionColor(_collection.Color);
        Color picture = CookbookLook.Contrast ? panel : CookbookLook.Mix(panel, ink, _look.Dark ? 18 : 14);
        var state = g.Save();
        using (var clip = Paint2.Rounded(card, radius)) g.SetClip(clip);
        using (var fill = new SolidBrush(picture)) g.FillRectangle(fill, 0, 0, Width, Picture);
        Image? photo = Recipe.PhotoId is { } photoId ? Photo?.Invoke(photoId) : null;
        if (photo is not null) Paint2.Cover(g, photo, new(0, 0, Width, Picture));
        g.Restore(state);
        if (photo is null)
        {
            int large = LogicalToDeviceUnits(52);
            string glyph = _collection is null ? "food-recipe" : CookbookWorkspace.IconOf(_collection);
            _look.Icon(g, glyph, new((Width - large) / 2f, (Picture - large) / 2f, large, large), ink, picture);
        }
        (string badge, string label) = Recipe.Status switch
        {
            RecipeStatus.Favorite => ("prio-star", "Oblíbené"), RecipeStatus.Verified => ("status-check", "Ověřeno"), _ => ("ui-bookmark", "Chci zkusit")
        };
        int badgeWidth = TextRenderer.MeasureText(g, label, _small, Size.Empty, TextFormatFlags.NoPadding).Width + icon + LogicalToDeviceUnits(22);
        int badgeHeight = _small.Height + LogicalToDeviceUnits(8);
        var plate = new Rectangle(Width - badgeWidth - LogicalToDeviceUnits(10), LogicalToDeviceUnits(10), badgeWidth, badgeHeight);
        Paint2.Round(g, plate, badgeHeight / 2f, panel, CookbookLook.Contrast ? _look.Tokens.Border : null);
        _look.Icon(g, badge, new(plate.X + LogicalToDeviceUnits(8), plate.Y + (badgeHeight - icon) / 2f, icon, icon), _look.Ink, panel);
        TextRenderer.DrawText(g, label, _small, new Rectangle(plate.X + LogicalToDeviceUnits(8) + icon + LogicalToDeviceUnits(5), plate.Y, badgeWidth, badgeHeight),
            _look.Tokens.Text, TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
        int y = Picture + LogicalToDeviceUnits(11), width = Width - 2 * pad;
        TextRenderer.DrawText(g, Recipe.Title, _title, new Rectangle(pad, y, width, 2 * _title.Height), _look.Tokens.Text,
            flags | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
        y += 2 * _title.Height + LogicalToDeviceUnits(5);
        int x = pad;
        foreach ((string id, string text) in new[] { ("plan-clock", Time), ("food-servings", Servings) })
        {
            if (text.Length == 0) continue;
            _look.Icon(g, id, new(x, y + (_small.Height - icon) / 2f, icon, icon), _look.Tokens.Muted, panel);
            x += icon + LogicalToDeviceUnits(5);
            TextRenderer.DrawText(g, text, _small, new Point(x, y), _look.Tokens.Muted, flags);
            x += TextRenderer.MeasureText(g, text, _small, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + LogicalToDeviceUnits(14);
        }
        y += _small.Height + LogicalToDeviceUnits(4);
        TextRenderer.DrawText(g, string.Join(" · ", Recipe.Tags), _small, new Rectangle(pad, y, width, _small.Height), _look.Ink, flags | TextFormatFlags.SingleLine);

        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var outline = Paint2.Rounded(card, radius);
        using var edge = new Pen(active ? _look.Accent : _look.Tokens.Border, Focused ? LogicalToDeviceUnits(2) : 1);
        g.DrawPath(edge, outline);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) { _title.Dispose(); _small.Dispose(); }
    }
}

/// <summary>The scrolling grid of recipe cards. Cards are kept and only filled again, so a search does not create controls.</summary>
internal sealed class RecipeGrid : Panel, ICookbookSurface
{
    private readonly List<RecipeCard> _cards = [];
    private readonly WorkspaceBackdrop _backdrop;
    private CookbookLook _look = new(true);
    private int _count, _columns = 1;
    private bool _arranging;

    public RecipeGrid()
    {
        Name = "RecipeGrid";
        AccessibleName = "Recepty";
        DoubleBuffered = true;
        PanelScroll.Attach(this);
        _backdrop = new WorkspaceBackdrop(this, CookbookModule.Id);
    }

    public event Action<long>? Opened;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Func<long, Image?>? Photo { get; set; }

    public IReadOnlyList<RecipeCard> Cards => [.. _cards.Take(_count)];

    public void Show(IReadOnlyList<RecipeSummary> recipes, Func<RecipeSummary, RecipeCollection?> collection)
    {
        SuspendLayout();
        while (_cards.Count < recipes.Count)
        {
            var card = new RecipeCard { Visible = false, TabIndex = _cards.Count, Photo = Photo };
            card.ApplyLook(_look);
            card.Click += (_, _) => Opened?.Invoke(card.Recipe.Id);
            _cards.Add(card);
            Controls.Add(card);
        }
        _count = recipes.Count;
        for (int i = 0; i < _cards.Count; i++)
        {
            if (i < _count) _cards[i].Show(recipes[i], collection(recipes[i]));
            _cards[i].Visible = i < _count;
        }
        ResumeLayout(true);
    }

    public void FocusRecipe(long id)
    {
        if (Cards.FirstOrDefault(card => card.Recipe.Id == id) is not { } card) return;
        card.Focus();
        ScrollControlIntoView(card);
    }

    public void ApplyLook(CookbookLook look)
    {
        _look = look;
        BackColor = look.Tokens.Canvas;
        PanelScroll.ApplyTheme(this, look.Dark);
        _backdrop.ApplyTheme(look.Dark);
        foreach (RecipeCard card in _cards) card.ApplyLook(look);
        Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        // The cards go first: the scroll bars are computed from their places.
        if (_arranging || _cards is null) { base.OnLayout(e); return; }
        _arranging = true;
        try
        {
            for (int pass = 0; pass < 2; pass++)
            {
                int viewport = ClientSize.Width, side = LogicalToDeviceUnits(24), gap = LogicalToDeviceUnits(16);
                int width = Math.Max(1, viewport - 2 * side);
                _columns = Math.Max(1, (width + gap) / (LogicalToDeviceUnits(236) + gap));
                int card = Math.Min(LogicalToDeviceUnits(340), (width - (_columns - 1) * gap) / _columns), top = LogicalToDeviceUnits(4), height = 0;
                for (int i = 0; i < _count; i++)
                {
                    height = _cards[i].NaturalHeight;
                    _cards[i].SetBounds(side + i % _columns * (card + gap), top + i / _columns * (height + gap) + AutoScrollPosition.Y, card, height);
                }
                int lines = (_count + _columns - 1) / _columns;
                AutoScrollMinSize = new(0, lines == 0 ? 0 : top + lines * (height + gap) - gap + side);
                base.OnLayout(e);
                if (viewport == ClientSize.Width) break;
            }
        }
        finally { _arranging = false; }
    }

    // Up and Down move by a line of the grid; Left and Right by one card.
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        int step = keyData switch { Keys.Left => -1, Keys.Right => 1, Keys.Up => -_columns, Keys.Down => _columns, _ => 0 };
        int index = step == 0 ? -1 : _cards.FindIndex(card => card.Focused);
        if (index < 0) return base.ProcessCmdKey(ref msg, keyData);
        if (index + step >= 0 && index + step < _count) _cards[index + step].Focus();
        return true;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _backdrop.Dispose();
        base.Dispose(disposing);
    }
}
