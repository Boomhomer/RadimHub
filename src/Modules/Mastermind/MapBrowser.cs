using System.ComponentModel;
using System.Drawing.Drawing2D;
using RadimHub.Controls;

namespace RadimHub.Mastermind;

/// <summary>Jedna karta: mapa nebo nález hledání. Path má jen mapa, které se kreslí miniatura.</summary>
internal sealed record MapCardItem(string Key, string Head, string Detail, LibraryHit Target, string? Path = null, bool Favorite = false);

/// <summary>
/// Seznam nebo dlaždice map. Karty jsou samostatné ovladače, takže fungují s klávesnicí i čtečkou obrazovky.
/// O miniatury žádá až pro karty, které jsou vidět.
/// </summary>
internal sealed class MapBrowser : Panel
{
    private readonly List<MapCard> cards = [];
    private bool tiles;

    public event Action? SelectionChanged;
    public event Action? Opened;
    public event Action<Point>? MenuRequested;
    public event Action<MapCard>? ThumbnailNeeded;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Placeholder { get; set; } = "";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color Accent { get; set; } = SystemColors.Highlight;
    public MapCard? Selected { get; private set; }
    public IReadOnlyList<MapCard> Cards => cards;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Tiles
    {
        get => tiles;
        set
        {
            if (tiles == value) return;
            tiles = value;
            foreach (var card in cards) card.Tile = value;
            Arrange();
            if (Selected != null) ScrollControlIntoView(Selected);
        }
    }

    public MapBrowser()
    {
        DoubleBuffered = true;
        AutoScroll = true;
        AccessibleRole = AccessibleRole.List;
        AccessibleName = "Mapy v knihovně";
    }

    /// <summary>Vymění karty. Výběr zůstane na stejném klíči, jinak na první kartě.</summary>
    public void Show(IReadOnlyList<MapCardItem> items)
    {
        string? key = Selected?.Item.Key;
        SuspendLayout();
        AutoScrollPosition = Point.Empty;
        foreach (var card in cards) { Controls.Remove(card); card.Dispose(); }
        cards.Clear();
        Selected = null;
        Add(items, arrange: false);
        ResumeLayout(false);
        Arrange();
        Select(cards.FirstOrDefault(c => c.Item.Key == key) ?? cards.FirstOrDefault());
        if (Selected == null) SelectionChanged?.Invoke();
    }

    public void Append(IReadOnlyList<MapCardItem> items)
    {
        Add(items, arrange: true);
        if (Selected == null) Select(cards.FirstOrDefault());
    }

    private void Add(IReadOnlyList<MapCardItem> items, bool arrange)
    {
        foreach (var item in items)
        {
            var card = new MapCard(item) { Tile = tiles, Accent = Accent, BackColor = BackColor, ForeColor = ForeColor, TabIndex = cards.Count };
            card.GotFocus += (_, _) => Select(card);
            card.MouseDown += (_, _) => { card.Focus(); Select(card); };
            card.OpenRequested += () => Opened?.Invoke();
            card.MouseUp += (_, e) => { if (e.Button == MouseButtons.Right) MenuRequested?.Invoke(card.PointToScreen(e.Location)); };
            card.KeyDown += CardKey;
            cards.Add(card);
            Controls.Add(card);
        }
        if (arrange) Arrange();
        Invalidate();
    }

    private void CardKey(object? sender, KeyEventArgs e)
    {
        if (sender is not MapCard card) return;
        if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Opened?.Invoke(); return; }
        if (e.KeyCode == Keys.Apps || e.KeyCode == Keys.F10 && e.Shift)
        {
            e.Handled = true;
            MenuRequested?.Invoke(card.PointToScreen(new(LogicalToDeviceUnits(24), card.Height / 2)));
            return;
        }
        int index = cards.IndexOf(card), row = Columns;
        int next = e.KeyCode switch
        {
            Keys.Left => index - 1, Keys.Right => index + 1, Keys.Up => index - row, Keys.Down => index + row,
            Keys.Home => 0, Keys.End => cards.Count - 1, _ => -1
        };
        if (next < 0 || next >= cards.Count) return;
        e.Handled = true;
        cards[next].Focus();
    }

    public void Select(MapCard? card)
    {
        if (ReferenceEquals(card, Selected)) return;
        if (Selected is { IsDisposed: false } old) old.Chosen = false;
        Selected = card;
        if (card != null) card.Chosen = true;
        SelectionChanged?.Invoke();
    }

    private int Gap => LogicalToDeviceUnits(6);
    private int Columns => tiles ? Math.Max(1, (ClientSize.Width - Gap) / (LogicalToDeviceUnits(196) + Gap)) : 1;

    private void Arrange()
    {
        int rows = (cards.Count + Columns - 1) / Columns, gap = Gap;
        AutoScrollMinSize = new(0, rows == 0 ? 0 : rows * (CardHeight + gap) + gap);
        PerformLayout();
    }

    private int CardHeight => LogicalToDeviceUnits(tiles ? 168 : 48);

    private void PlaceCards()
    {
        int gap = Gap, columns = Columns, height = CardHeight;
        int width = Math.Max(LogicalToDeviceUnits(80), (ClientSize.Width - gap * (columns + 1)) / columns);
        var origin = AutoScrollPosition;
        SuspendLayout();
        for (int i = 0; i < cards.Count; i++)
            cards[i].Bounds = new(origin.X + gap + i % columns * (width + gap), origin.Y + gap + i / columns * (height + gap), width, height);
        ResumeLayout(false);
    }

    private void RequestThumbnails()
    {
        if (!tiles || !IsHandleCreated) return;
        var visible = Rectangle.Inflate(ClientRectangle, 0, LogicalToDeviceUnits(80));
        foreach (var card in cards)
            if (!card.Requested && card.Item.Path != null && card.Bounds.IntersectsWith(visible))
            {
                card.Requested = true;
                ThumbnailNeeded?.Invoke(card);
            }
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Arrange(); }
    protected override void OnClientSizeChanged(EventArgs e) { base.OnClientSizeChanged(e); Arrange(); }
    protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); RequestThumbnails(); }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); RequestThumbnails(); }

    /// <summary>Karty se přizpůsobí dřív, než základ spočítá posuvníky; jinak by po zúžení okna zůstal vodorovný.</summary>
    protected override void OnLayout(LayoutEventArgs e)
    {
        PlaceCards();
        base.OnLayout(e);
        RequestThumbnails();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (cards.Count > 0 || Placeholder.Length == 0) return;
        TextRenderer.DrawText(e.Graphics, Placeholder, Font, Rectangle.Inflate(ClientRectangle, -LogicalToDeviceUnits(24), 0),
            ControlTokens.For(BackColor.GetBrightness() < .5f).Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
    }
}

internal sealed class MapCard : FluentButton
{
    private bool tile, chosen;
    private Bitmap? thumbnail;
    private MapState state;

    public MapCardItem Item { get; }
    /// <summary>Miniatura už byla vyžádána.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Requested { get; set; }
    public bool HasThumbnail => thumbnail != null;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Tile { get => tile; set { tile = value; Invalidate(); } }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Chosen { get => chosen; set { if (chosen == value) return; chosen = value; Describe(); Invalidate(); } }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MapState State { get => state; set { if (state == value) return; state = value; Describe(); Invalidate(); } }

    public MapCard(MapCardItem item)
    {
        Item = item;
        Text = item.Head;
        AccessibleRole = AccessibleRole.ListItem;
        Describe();
    }

    public event Action? OpenRequested;
    private bool doubleClicked;

    /// <summary>Tlačítko událost DoubleClick nehlásí. Otevírá se až po uvolnění myši, aby ho nedostalo okno pod dialogem.</summary>
    protected override void OnMouseDown(MouseEventArgs e)
    {
        doubleClicked = e.Button == MouseButtons.Left && e.Clicks == 2;
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!doubleClicked) return;
        doubleClicked = false;
        if (ClientRectangle.Contains(e.Location)) OpenRequested?.Invoke();
    }

    public void SetThumbnail(Bitmap? image, MapState result)
    {
        thumbnail = image;
        State = result;
        Invalidate();
    }

    private string Problem => state switch { MapState.Missing => "Nedostupná", MapState.Damaged => "Poškozená", _ => "" };

    private void Describe() => AccessibleName = string.Join(", ", new[]
        { Item.Head, Item.Favorite ? "oblíbená" : "", Item.Detail, Problem, chosen ? "vybráno" : "" }.Where(t => t.Length > 0));

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode)
        is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Enter or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bool contrast = SystemInformation.HighContrast;
        Color back = Parent?.BackColor ?? BackColor;
        var tokens = ControlTokens.For(back.GetBrightness() < .5f);
        Color ink = contrast ? chosen ? SystemColors.HighlightText : SystemColors.ControlText : tokens.Text;
        Color muted = contrast ? ink : tokens.Muted;
        g.Clear(contrast ? SystemColors.Control : back);
        var box = Rectangle.Inflate(ClientRectangle, -1, -1);
        int curve = LogicalToDeviceUnits(10), pad = LogicalToDeviceUnits(10);
        using (var fill = new SolidBrush(contrast ? chosen ? SystemColors.Highlight : SystemColors.Control
            : chosen ? UiChrome.Blend(tokens.Raised, Accent, 22) : Hovered ? UiChrome.Blend(tokens.Raised, Accent, 8) : tile ? tokens.Raised : back))
            g.FillRoundedRectangle(fill, box, new Size(curve, curve));
        if (chosen || tile || Hovered || contrast)
        {
            using var edge = new Pen(contrast ? ink : chosen ? Accent : tokens.Border, Focused && chosen ? LogicalToDeviceUnits(2) : 1);
            g.DrawRoundedRectangle(edge, box, new Size(curve, curve));
        }
        const TextFormatFlags Flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        int line = LogicalToDeviceUnits(19), top = LogicalToDeviceUnits(5);
        if (tile)
        {
            var frame = PictureBounds;
            if (thumbnail != null) g.DrawImage(thumbnail, frame);
            else
            {
                using var empty = new SolidBrush(contrast ? SystemColors.Control : UiChrome.Blend(tokens.Raised, tokens.Border, 30));
                g.FillRectangle(empty, frame);
                TextRenderer.DrawText(g, Problem.Length > 0 ? Problem : "Načítá se…", Font, frame, muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            top = frame.Bottom + LogicalToDeviceUnits(4);
        }
        using var bold = new Font(Font, FontStyle.Bold);
        string head = (Item.Favorite ? "★ " : "") + Item.Head;
        TextRenderer.DrawText(g, head, bold, new Rectangle(pad, top, Math.Max(1, Width - 2 * pad), line), ink, Flags);
        int x = pad;
        if (Problem.Length > 0 && !tile)
        {
            int width = TextRenderer.MeasureText(Problem, Font).Width;
            TextRenderer.DrawText(g, Problem, Font, new Rectangle(x, top + line, width, line), contrast ? ink : tokens.Error, Flags);
            x += width + LogicalToDeviceUnits(4);
        }
        TextRenderer.DrawText(g, Item.Detail, Font, new Rectangle(x, top + line, Math.Max(1, Width - x - pad), line), muted, Flags);
    }

    public Rectangle PictureBounds
    {
        get
        {
            int pad = LogicalToDeviceUnits(8);
            return new(pad, pad, Math.Max(1, Width - 2 * pad), Math.Max(1, Height - LogicalToDeviceUnits(56)));
        }
    }
}
