using System.ComponentModel;
using System.Drawing.Drawing2D;
using RadimHub.Controls;

namespace Rozcestnik;

internal enum ItemCardLayout
{
    Tile,
    List,
    Condensed
}

internal enum ItemCardPart
{
    None,
    Body,
    Icon,
    Name,
    Path,
    Metadata,
    Group,
    Favorite,
    Location,
    Copy,
    Menu
}

/// <summary>
/// Položka Rozcestníku vykreslená jediným oknem. Ikonu, texty, skupinu a tlačítka
/// kreslí přímo, takže vytvoření karty nestojí desítky oken a rozložení.
/// Rozměry a barvy odpovídají dřívější kartě složené z vnořených prvků.
/// </summary>
internal sealed class ItemCard : RoundedPanel
{
    internal const string CopyToolTip = "Kopírovat cestu (Ctrl+C)";
    internal const string CopiedToolTip = "Zkopírováno";
    internal const string MetadataLoadingToolTip =
        "Rekurzivně počítám podsložky, soubory a jejich velikost.";
    internal const string IncompleteText = "Neúplný odkaz · doplňte cíl";
    internal const string IncompleteBadge = "· neúplný";
    internal const string IncompleteToolTip =
        "Neúplný odkaz: citlivou část adresy záloha nepřenáší. Doplňte cíl v úpravě položky.";
    internal const string MissingLabel = "Chybí";
    internal const string UnavailableLabel = "Nedostupné";
    internal const string MissingToolTip =
        "Cíl na tomto místě není (byl přesunut, přejmenován nebo smazán). Odkaz zůstává uložený. F5 ověří znovu.";
    internal const string UnavailableToolTip =
        "Umístění teď není dostupné (síť, disk nebo oprávnění) nebo neodpovědělo včas. Existenci nelze potvrdit. F5 ověří znovu.";

    private static readonly Font TileNameFont = UiTheme.CreateFont(11.5F, FontStyle.Bold);
    private static readonly Font ListNameFont = UiTheme.CreateFont(10.8F, FontStyle.Bold);
    private static readonly Font CondensedNameFont = UiTheme.CreateFont(9.5F, FontStyle.Bold);
    private static readonly Font PathFont = UiTheme.CreateFont(8.8F);
    private static readonly Font SmallFont = UiTheme.CreateFont(8F);
    private static readonly Font TileGroupFont = UiTheme.CreateFont(8.2F);

    private const TextFormatFlags LabelFlags =
        TextFormatFlags.WordBreak |
        TextFormatFlags.TextBoxControl |
        TextFormatFlags.EndEllipsis |
        TextFormatFlags.HidePrefix;

    private const TextFormatFlags GroupFlags =
        TextFormatFlags.Left |
        TextFormatFlags.VerticalCenter |
        TextFormatFlags.SingleLine |
        TextFormatFlags.EndEllipsis |
        TextFormatFlags.NoPadding;

    private readonly ItemCardLayout _layout;
    private readonly ToolTip _toolTip;
    private readonly string _groupName;
    private readonly string _pathText;
    private readonly bool _isFolder;
    private readonly bool _incomplete;
    private readonly ItemColorScheme _scheme;
    private string _metadataText = FolderMetadataFormatter.LoadingText;
    private string? _metadataToolTip;
    private PathAvailability _availability;
    private bool _highlighted;
    private bool _copyFeedback;
    private ItemCardPart _hotPart;
    private ItemCardPart _pressedPart;
    private ItemCardPart _mouseDownPart;
    private Point _dragStart;
    private bool _dragged;
    private int _dropEdge;
    private string? _activeToolTip;
    private int _geometryWidth = -1;
    private Geometry _geometry;

    internal ItemCard(
        ItemCardLayout layout,
        LinkItem item,
        string groupName,
        string pathText,
        ToolTip toolTip)
    {
        _layout = layout;
        _toolTip = toolTip;
        _groupName = groupName;
        _pathText = pathText;
        _isFolder = item.IconType == ItemIconType.Folder;
        _incomplete = item.IncompleteTarget;
        _scheme = ItemColorPalette.GetScheme(item.ColorId);
        Item = item;
        Tag = item;
        Cursor = Cursors.Hand;
        TabStop = false;
        BorderWidth = 1;
        AccentColor = _scheme.BaseColor;
        AccessibleName = _incomplete ? item.Name + ", neúplný odkaz" : item.Name;
        AccessibleRole = AccessibleRole.ListItem;

        switch (layout)
        {
            case ItemCardLayout.List:
                Height = 96;
                CornerRadius = 13;
                ShadowDepth = 2;
                AccentWidth = 4;
                Margin = new Padding(0, 0, 14, 11);
                Padding = new Padding(20, 9, 11, 11);
                break;
            case ItemCardLayout.Condensed:
                Height = 40;
                CornerRadius = 8;
                AccentWidth = 3;
                Margin = new Padding(0, 0, 14, 5);
                Padding = new Padding(11, 3, 7, 3);
                break;
            default:
                Height = 164;
                CornerRadius = 15;
                ShadowDepth = 2;
                AccentWidth = 4;
                Margin = new Padding(0, 0, 14, 14);
                Padding = new Padding(21, 15, 15, 16);
                break;
        }
    }

    internal LinkItem Item { get; }

    internal ItemCardLayout CardLayout => _layout;

    internal bool ShowsMetadata => _isFolder && _layout != ItemCardLayout.Condensed;

    internal string MetadataText => _metadataText;

    /// <summary>Kliknutí mimo tlačítka.</summary>
    internal event EventHandler? OpenRequested;
    /// <summary>Tah myší z plochy karty; pak se položka po uvolnění neotevře.</summary>
    internal event EventHandler? DragRequested;
    /// <summary>Indikátor cíle přetažení: −1/1 nad/pod kartou, −2/2 vlevo/vpravo, 0 žádný.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int DropEdge { get => _dropEdge; set { if (_dropEdge != value) { _dropEdge = value; Invalidate(); } } }

    internal event EventHandler? FavoriteRequested;
    internal event EventHandler? LocationRequested;
    internal event EventHandler? CopyRequested;

    internal void RefreshFavorite()
    {
        Invalidate(CurrentGeometry.Favorite);
        if (_hotPart == ItemCardPart.Favorite) UpdateToolTip(force: true);
        AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
    }

    internal event EventHandler? MenuRequested;

    internal event EventHandler? HoverChanged;

    /// <summary>Změna údajů o složce, včetně tooltipu.</summary>
    internal event EventHandler? MetadataChanged;

    internal bool IsHovered { get; private set; }

    /// <summary>Najetí myší nebo výběr klávesnicí zvýrazní vedlejší texty.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool Highlighted
    {
        get => _highlighted;
        set
        {
            if (_highlighted == value) return;
            _highlighted = value;
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool CopyFeedback
    {
        get => _copyFeedback;
        set
        {
            if (_copyFeedback == value) return;
            _copyFeedback = value;
            Invalidate(CurrentGeometry.Copy);
            if (_hotPart == ItemCardPart.Copy) UpdateToolTip(force: true);
        }
    }

    /// <summary>Bod pod tlačítkem Nabídka, kde se otevře nabídka položky.</summary>
    internal Point MenuAnchor
    {
        get
        {
            Rectangle menu = CurrentGeometry.Menu;
            return new Point(menu.Left, menu.Bottom);
        }
    }

    internal Rectangle CopyBounds => CurrentGeometry.Copy;

    internal Color NameColor => UiTheme.For(this).Text;

    internal Color SecondaryTextColor =>
        _highlighted ? UiTheme.For(this).Text : UiTheme.For(this).TextMuted;

    /// <summary>RH-021: stav dostupnosti cíle. Mění jen zobrazení, nikdy uložený odkaz ani spuštění.</summary>
    internal PathAvailability Availability => _availability;

    internal void SetAvailability(PathAvailability state)
    {
        if (_availability == state) return;
        _availability = state;
        AccessibleName = Item.Name + (_incomplete ? ", neúplný odkaz" : "") + state switch
        {
            PathAvailability.Missing => ", cíl chybí",
            PathAvailability.Unavailable => ", cíl je nedostupný",
            _ => ""
        };
        Invalidate();
        if (_hotPart is ItemCardPart.Path or ItemCardPart.Name or ItemCardPart.Icon) UpdateToolTip(force: true);
    }

    private string? AvailabilityLabel => _incomplete ? null : _availability switch
    {
        PathAvailability.Missing => MissingLabel,
        PathAvailability.Unavailable => UnavailableLabel,
        _ => null
    };

    private string? AvailabilityToolTip => AvailabilityLabel is null ? null :
        (_availability == PathAvailability.Missing ? MissingToolTip : UnavailableToolTip) + "\n" + Item.Path;

    internal void SetFolderMetadata(string text, string toolTip)
    {
        if (_metadataText == text && _metadataToolTip == toolTip) return;
        bool textChanged = _metadataText != text;
        _metadataText = text;
        _metadataToolTip = toolTip;
        if (textChanged && ShowsMetadata) Invalidate(CurrentGeometry.Metadata);
        if (_hotPart is ItemCardPart.Metadata or ItemCardPart.Name) UpdateToolTip(force: true);
        MetadataChanged?.Invoke(this, EventArgs.Empty);
    }

    internal string? GetToolTip(ItemCardPart part)
    {
        string incomplete = IncompleteToolTip + "\n" + Item.Path;
        return (_layout, part) switch
        {
            (_, ItemCardPart.Favorite) => Item.Favorite ? "Odebrat z oblíbených" : "Přidat do oblíbených",
            (_, ItemCardPart.Location) => "Otevřít umístění",
            (_, ItemCardPart.Copy) => _copyFeedback ? CopiedToolTip : CopyToolTip,
            (not ItemCardLayout.Condensed, ItemCardPart.Path) when _incomplete => incomplete,
            (ItemCardLayout.Condensed, ItemCardPart.Icon or ItemCardPart.Name) when _incomplete => incomplete,
            (not ItemCardLayout.Condensed, ItemCardPart.Path) when AvailabilityToolTip is { } state => state,
            (ItemCardLayout.Condensed, ItemCardPart.Icon or ItemCardPart.Name) when AvailabilityToolTip is { } state => state,
            (ItemCardLayout.Tile, ItemCardPart.Path) => Item.Path.Length > 38 ? Item.Path : null,
            (ItemCardLayout.List, ItemCardPart.Path) => Item.Path,
            (not ItemCardLayout.Condensed, ItemCardPart.Metadata) => _metadataToolTip ?? MetadataLoadingToolTip,
            (ItemCardLayout.Condensed, ItemCardPart.Icon) => Item.Path,
            (ItemCardLayout.Condensed, ItemCardPart.Name) => _isFolder
                ? Item.Path + "\n" + (_metadataToolTip ?? FolderMetadataFormatter.LoadingText)
                : Item.Path,
            (ItemCardLayout.Condensed, ItemCardPart.Group) => _groupName,
            _ => null
        };
    }

    internal ItemCardPart HitTest(Point point)
    {
        if (!ClientRectangle.Contains(point)) return ItemCardPart.None;
        Geometry g = CurrentGeometry;
        if (g.Favorite.Contains(point)) return ItemCardPart.Favorite;
        if (g.Location.Contains(point)) return ItemCardPart.Location;
        if (g.Copy.Contains(point)) return ItemCardPart.Copy;
        if (g.Menu.Contains(point)) return ItemCardPart.Menu;
        if (g.Icon.Contains(point)) return ItemCardPart.Icon;
        if (g.Name.Contains(point)) return ItemCardPart.Name;
        if (g.Path.Contains(point)) return ItemCardPart.Path;
        if (ShowsMetadata && g.Metadata.Contains(point)) return ItemCardPart.Metadata;
        if (g.Group.Contains(point)) return ItemCardPart.Group;
        return ItemCardPart.Body;
    }

    /// <summary>Pro testy vzhledu: stav najetí na část karty bez skutečné myši.</summary>
    internal void HoverPartForTest(string? part)
    {
        if (part is null)
        {
            OnMouseLeave(EventArgs.Empty);
            return;
        }

        OnMouseEnter(EventArgs.Empty);
        SetHotPart(Enum.Parse<ItemCardPart>(part, ignoreCase: true));
    }

    /// <summary>Provede akci tlačítka karty, například z čtečky obrazovky.</summary>
    internal void Activate(ItemCardPart part)
    {
        switch (part)
        {
            case ItemCardPart.Favorite:
                FavoriteRequested?.Invoke(this, EventArgs.Empty);
                break;
            case ItemCardPart.Location:
                if (Item.HasLocation) LocationRequested?.Invoke(this, EventArgs.Empty);
                break;
            case ItemCardPart.Copy:
                CopyRequested?.Invoke(this, EventArgs.Empty);
                break;
            case ItemCardPart.Menu:
                MenuRequested?.Invoke(this, EventArgs.Empty);
                break;
            default:
                OpenRequested?.Invoke(this, EventArgs.Empty);
                break;
        }
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        // Každý vstup myši obnoví stav karty, stejně jako dřív u vnořených prvků.
        IsHovered = true;
        HoverChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        SetHotPart(ItemCardPart.None);
        _pressedPart = ItemCardPart.None;
        SetHovered(false);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_dragged && e.Button == MouseButtons.Left && !IsButton(_mouseDownPart) &&
            (Math.Abs(e.X - _dragStart.X) >= SystemInformation.DragSize.Width / 2 ||
             Math.Abs(e.Y - _dragStart.Y) >= SystemInformation.DragSize.Height / 2))
        {
            _dragged = true;
            DragRequested?.Invoke(this, EventArgs.Empty);
        }
        if (!IsHovered) SetHovered(true);
        SetHotPart(HitTest(e.Location));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _mouseDownPart = HitTest(e.Location);
        _dragStart = e.Location;
        _dragged = false;
        if (e.Button == MouseButtons.Left && IsButton(_mouseDownPart))
        {
            _pressedPart = _mouseDownPart;
            Invalidate(PartBounds(_pressedPart));
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        ItemCardPart pressed = _pressedPart;
        if (pressed != ItemCardPart.None)
        {
            _pressedPart = ItemCardPart.None;
            Invalidate(PartBounds(pressed));
        }
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left && pressed != ItemCardPart.None &&
            HitTest(e.Location) == pressed && !IsDisposed)
        {
            Activate(pressed);
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture && _pressedPart != ItemCardPart.None)
        {
            Rectangle bounds = PartBounds(_pressedPart);
            _pressedPart = ItemCardPart.None;
            Invalidate(bounds);
        }
        base.OnMouseCaptureChanged(e);
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        // Stisk začal na tlačítku: jeho akci řeší OnMouseUp, položka se neotevírá.
        if (!IsButton(_mouseDownPart) && !IsDisposed && !_dragged)
        {
            OpenRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnPaint(PaintEventArgs eventArgs)
    {
        base.OnPaint(eventArgs);

        Graphics graphics = eventArgs.Graphics;
        ModulePalette palette = UiTheme.For(this);
        Geometry g = CurrentGeometry;
        Color secondary = _highlighted ? palette.Text : palette.TextMuted;
        GraphicsState state = graphics.Save();

        try
        {
            ResetQuality(graphics);
            if (_dropEdge != 0)
            {
                using var dropPen = new Pen(palette.Accent, 4);
                if (Math.Abs(_dropEdge) == 2)
                {
                    int x = _dropEdge < 0 ? 2 : Width - 3;
                    graphics.DrawLine(dropPen, x, 7, x, Height - 7);
                }
                else
                {
                    int y = _dropEdge < 0 ? 2 : Height - 3;
                    graphics.DrawLine(dropPen, 7, y, Width - 7, y);
                }
            }
            ItemIconRenderer.Draw(graphics, g.Icon, Item.IconType, _scheme, Item.Path);

            switch (_layout)
            {
                case ItemCardLayout.List:
                    DrawLabel(graphics, Item.Name, ListNameFont, g.Name, palette.Text, TextFormatFlags.Bottom | TextFormatFlags.Left);
                    DrawGroup(graphics, g.Group, SmallFont, secondary);
                    if (ShowsMetadata)
                        DrawLabel(graphics, _metadataText, SmallFont, g.Metadata, secondary, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
                    DrawLabel(graphics, PathText, PathFont, g.Path, PathColor(palette, secondary), TextFormatFlags.Top | TextFormatFlags.Left);
                    break;
                case ItemCardLayout.Condensed:
                    DrawCondensedName(graphics, palette, g.Name);
                    DrawGroup(graphics, g.Group, SmallFont, secondary);
                    break;
                default:
                    DrawLabel(graphics, Item.Name, TileNameFont, g.Name, palette.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
                    DrawLabel(graphics, PathText, PathFont, g.Path, PathColor(palette, secondary), TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
                    if (ShowsMetadata)
                        DrawLabel(graphics, _metadataText, SmallFont, g.Metadata, secondary, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
                    DrawGroup(graphics, g.Group, TileGroupFont, secondary);
                    break;
            }

            DrawButton(graphics, palette, g.Favorite, Item.Favorite ? UiIcon.StarFilled : UiIcon.Star,
                Item.Favorite ? palette.Accent : palette.TextMuted, ItemCardPart.Favorite);
            if (!g.Location.IsEmpty)
                DrawButton(graphics, palette, g.Location, UiIcon.Folder, palette.TextMuted, ItemCardPart.Location);
            DrawButton(graphics, palette, g.Copy, _copyFeedback ? UiIcon.Check : UiIcon.Copy,
                _copyFeedback ? palette.Accent : palette.TextMuted, ItemCardPart.Copy);
            DrawButton(graphics, palette, g.Menu, UiIcon.More, palette.TextMuted, ItemCardPart.Menu);
        }
        finally
        {
            graphics.Restore(state);
        }
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        _geometryWidth = -1;
        base.OnSizeChanged(e);
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new CardAccessibleObject(this);

    private static bool IsButton(ItemCardPart part) => part is ItemCardPart.Favorite or ItemCardPart.Location or ItemCardPart.Copy or ItemCardPart.Menu;

    private string PathText => _incomplete ? IncompleteText : AvailabilityLabel is { } state ? state + " · " + _pathText : _pathText;
    private Color PathColor(ModulePalette palette, Color secondary) =>
        _incomplete || _availability == PathAvailability.Missing ? palette.Danger : secondary;

    /// <summary>
    /// Condensed cards have no path row: an incomplete link, or a missing or unavailable target (RH-021), gets a short
    /// badge after its name.
    /// </summary>
    private void DrawCondensedName(Graphics graphics, ModulePalette palette, Rectangle bounds)
    {
        const TextFormatFlags alignment = TextFormatFlags.VerticalCenter | TextFormatFlags.Left;
        string? text = _incomplete ? IncompleteBadge : AvailabilityLabel is { } state ? "· " + state.ToLowerInvariant() : null;
        if (text is null)
        {
            DrawLabel(graphics, Item.Name, CondensedNameFont, bounds, palette.Text, alignment);
            return;
        }
        Color badgeColor = _incomplete || _availability == PathAvailability.Missing ? palette.Danger : palette.TextMuted;
        const TextFormatFlags measure = TextFormatFlags.SingleLine | TextFormatFlags.TextBoxControl | TextFormatFlags.HidePrefix;
        int badge = TextRenderer.MeasureText(graphics, text, PathFont, Size.Empty, measure).Width;
        var name = bounds with { Width = Math.Max(0, bounds.Width - badge) };
        DrawLabel(graphics, Item.Name, CondensedNameFont, name, palette.Text, alignment | TextFormatFlags.SingleLine);
        int used = Math.Min(name.Width, TextRenderer.MeasureText(graphics, Item.Name, CondensedNameFont, Size.Empty, measure).Width);
        DrawLabel(graphics, text, PathFont,
            Rectangle.FromLTRB(name.Left + used, bounds.Top, bounds.Right, bounds.Bottom), badgeColor, alignment | TextFormatFlags.SingleLine);
    }

    private static void ResetQuality(Graphics graphics)
    {
        graphics.SmoothingMode = SmoothingMode.Default;
        graphics.PixelOffsetMode = PixelOffsetMode.Default;
    }

    private static void DrawLabel(
        Graphics graphics,
        string text,
        Font font,
        Rectangle bounds,
        Color color,
        TextFormatFlags alignment)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        TextRenderer.DrawText(graphics, text, font, bounds, color, LabelFlags | alignment);
    }

    private void DrawGroup(Graphics graphics, Rectangle bounds, Font font, Color color)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        int dotSize = Math.Clamp(bounds.Height / 4, 6, 8);
        int dotTop = bounds.Top + (bounds.Height - dotSize) / 2;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var brush = new SolidBrush(_scheme.BaseColor))
            graphics.FillEllipse(brush, bounds.Left + 1, dotTop, dotSize, dotSize);
        ResetQuality(graphics);
        TextRenderer.DrawText(
            graphics,
            _groupName,
            font,
            new Rectangle(
                bounds.Left + dotSize + 8,
                bounds.Top,
                Math.Max(1, bounds.Width - dotSize - 8),
                bounds.Height),
            color,
            GroupFlags);
    }

    /// <summary>Stejné kreslení jako RoundedButton nad FluentButton.</summary>
    private void DrawButton(
        Graphics graphics,
        ModulePalette palette,
        Rectangle bounds,
        UiIcon icon,
        Color ink,
        ItemCardPart part)
    {
        if (bounds.Width < 8 || bounds.Height < 8) return;

        bool hovered = _hotPart == part;
        bool pressed = _pressedPart == part;
        Color fill = palette.Surface;
        Color accent = palette.Accent;
        Color parent = BackColor;
        Color surface = pressed
            ? Blend(fill, Color.Black, 22)
            : Blend(fill, accent, hovered ? 18 : 0);
        Color edge = hovered
            ? accent
            : Blend(ControlTokens.For(parent.GetBrightness() < .5f).Border, ink, 20);

        GraphicsState state = graphics.Save();
        try
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.Default;
            int inset = LogicalToDeviceUnits(pressed ? 3 : 2);
            Rectangle box = Rectangle.Inflate(bounds, -inset, -inset);
            if (box.Width >= 2 && box.Height >= 2)
            {
                int curve = Math.Min(LogicalToDeviceUnits(ControlTokens.CornerDiameter), Math.Min(box.Width, box.Height));
                var radius = new Size(curve, curve);
                using (var brush = new LinearGradientBrush(
                           box,
                           Blend(surface, Color.White, 10),
                           Blend(surface, Color.Black, pressed ? 20 : 7),
                           90f))
                {
                    graphics.FillRoundedRectangle(brush, box, radius);
                }

                using var border = new Pen(edge, LogicalToDeviceUnits(1));
                graphics.DrawRoundedRectangle(border, box, radius);
            }

            if (pressed) graphics.TranslateTransform(0, LogicalToDeviceUnits(1));

            Rectangle inner = RoundedDrawing.GetInnerBounds(bounds);
            int iconSize = Math.Min(18, Math.Max(10, inner.Height - 12));
            Rectangle content = Rectangle.Inflate(inner, -6, 0);
            int left = content.Left + Math.Max(0, (content.Width - iconSize) / 2);
            int top = inner.Top + (inner.Height - iconSize) / 2;
            UiIconRenderer.Draw(graphics, new Rectangle(left, top, iconSize, iconSize), icon, ink);
        }
        finally
        {
            graphics.Restore(state);
        }
    }

    private static Color Blend(Color a, Color b, int percent) => Color.FromArgb(
        (a.R * (100 - percent) + b.R * percent) / 100,
        (a.G * (100 - percent) + b.G * percent) / 100,
        (a.B * (100 - percent) + b.B * percent) / 100);

    private void SetHovered(bool hovered)
    {
        if (IsHovered == hovered) return;
        IsHovered = hovered;
        HoverChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SetHotPart(ItemCardPart part)
    {
        if (_hotPart == part) return;
        ItemCardPart previous = _hotPart;
        _hotPart = part;
        if (IsButton(previous)) Invalidate(PartBounds(previous));
        if (IsButton(part)) Invalidate(PartBounds(part));
        UpdateToolTip(force: false);
    }

    private void UpdateToolTip(bool force)
    {
        string? text = GetToolTip(_hotPart);
        if (!force && text == _activeToolTip) return;
        if (text == _activeToolTip && text is not null &&
            _toolTip.GetToolTip(this) == text)
        {
            return;
        }

        _activeToolTip = text;
        // Odebrání a nové přidání nástroje se chová jako odchod a příchod myši,
        // takže tooltip další oblasti se ukáže po obvyklé prodlevě.
        _toolTip.SetToolTip(this, null);
        if (text is not null) _toolTip.SetToolTip(this, text);
    }

    private Rectangle PartBounds(ItemCardPart part)
    {
        Geometry g = CurrentGeometry;
        return part switch
        {
            ItemCardPart.Favorite => g.Favorite,
            ItemCardPart.Location => g.Location,
            ItemCardPart.Copy => g.Copy,
            ItemCardPart.Menu => g.Menu,
            ItemCardPart.Icon => g.Icon,
            ItemCardPart.Name => g.Name,
            ItemCardPart.Path => g.Path,
            ItemCardPart.Metadata => g.Metadata,
            ItemCardPart.Group => g.Group,
            _ => ClientRectangle
        };
    }

    private Geometry CurrentGeometry
    {
        get
        {
            if (_geometryWidth != Width)
            {
                _geometry = CreateGeometry(Width);
                _geometryWidth = Width;
            }

            return _geometry;
        }
    }

    // Rozměry odpovídají dřívějšímu rozložení TableLayoutPanel uvnitř odsazení karty.
    private Geometry CreateGeometry(int width)
    {
        bool location = Item.HasLocation;
        int extra = location ? 2 : 1;
        switch (_layout)
        {
            case ItemCardLayout.List:
            {
                int details = Math.Max(0, width - 159 - extra * 36);
                return new Geometry(
                    Icon: new Rectangle(20, 26, 42, 42),
                    Name: new Rectangle(76, 9, details, 26),
                    Path: new Rectangle(76, 61, details, 24),
                    Metadata: _isFolder ? new Rectangle(192, 35, Math.Max(0, details - 116), 26) : Rectangle.Empty,
                    Group: new Rectangle(76, 35, _isFolder ? Math.Min(116, details) : details, 26),
                    Favorite: new Rectangle(width - 81 - extra * 36, 31, 32, 32),
                    Location: location ? new Rectangle(width - 117, 31, 32, 32) : Rectangle.Empty,
                    Copy: new Rectangle(width - 81, 31, 32, 32),
                    Menu: new Rectangle(width - 45, 31, 32, 32));
            }
            case ItemCardLayout.Condensed:
            {
                int name = Math.Max(0, width - 202 - extra * 32);
                return new Geometry(
                    Icon: new Rectangle(11, 8, 24, 24),
                    Name: new Rectangle(43, 3, Math.Max(0, name - 6), 34),
                    Path: Rectangle.Empty,
                    Metadata: Rectangle.Empty,
                    Group: new Rectangle(43 + name, 3, 84, 34),
                    Favorite: new Rectangle(43 + name + 90, 6, 28, 28),
                    Location: location ? new Rectangle(width - 101, 6, 28, 28) : Rectangle.Empty,
                    Copy: new Rectangle(width - 69, 6, 28, 28),
                    Menu: new Rectangle(width - 37, 6, 28, 28));
            }
            default:
            {
                int content = Math.Max(0, width - 36);
                int iconColumn = Math.Max(0, content - 70);
                return new Geometry(
                    Icon: new Rectangle(21, 15, 43, 43),
                    Name: _isFolder ? new Rectangle(21, 58, content, 27) : new Rectangle(21, 63, content, 32),
                    Path: _isFolder ? new Rectangle(21, 85, content, 18) : new Rectangle(21, 95, content, 24),
                    Metadata: _isFolder ? new Rectangle(21, 103, content, 19) : Rectangle.Empty,
                    Group: new Rectangle(21, 125, 108, 23),
                    Favorite: new Rectangle(21 + iconColumn - extra * 36, 15, 36, 32),
                    Location: location ? new Rectangle(21 + iconColumn - 36, 15, 36, 32) : Rectangle.Empty,
                    Copy: new Rectangle(21 + iconColumn, 15, 36, 32),
                    Menu: new Rectangle(21 + iconColumn + 36, 15, 34, 32));
            }
        }
    }

    private readonly record struct Geometry(
        Rectangle Icon,
        Rectangle Name,
        Rectangle Path,
        Rectangle Metadata,
        Rectangle Group,
        Rectangle Favorite,
        Rectangle Location,
        Rectangle Copy,
        Rectangle Menu);

    private sealed class CardAccessibleObject : ControlAccessibleObject
    {
        private readonly ItemCard _owner;
        private readonly PartAccessibleObject[] _parts;

        public CardAccessibleObject(ItemCard owner) : base(owner)
        {
            _owner = owner;
            List<ItemCardPart> parts = [];
            if (owner.ShowsMetadata) parts.Add(ItemCardPart.Metadata);
            parts.Add(ItemCardPart.Favorite);
            if (owner.Item.HasLocation) parts.Add(ItemCardPart.Location);
            parts.Add(ItemCardPart.Copy);
            parts.Add(ItemCardPart.Menu);
            _parts = parts.Select(part => new PartAccessibleObject(owner, part)).ToArray();
        }

        public override string? Name => _owner.Item.Name;

        public override AccessibleRole Role => AccessibleRole.ListItem;

        public override string? Description => _owner.Item.Path;

        public override string? DefaultAction => "Otevřít";

        public override void DoDefaultAction() => _owner.Activate(ItemCardPart.Body);

        public override int GetChildCount() => _parts.Length;

        public override AccessibleObject? GetChild(int index) =>
            index >= 0 && index < _parts.Length ? _parts[index] : null;

        public override AccessibleObject? HitTest(int x, int y)
        {
            if (_owner.IsDisposed) return null;
            ItemCardPart part = _owner.HitTest(_owner.PointToClient(new Point(x, y)));
            if (part == ItemCardPart.None) return null;
            return Array.Find(_parts, child => child.Part == part) ?? (AccessibleObject)this;
        }
    }

    private sealed class PartAccessibleObject(ItemCard owner, ItemCardPart part) : AccessibleObject
    {
        public ItemCardPart Part => part;

        public override string? Name => part switch
        {
            ItemCardPart.Favorite or ItemCardPart.Location => $"{owner.GetToolTip(part)} – {owner.Item.Name}",
            ItemCardPart.Copy => $"Kopírovat cestu položky {owner.Item.Name}",
            ItemCardPart.Menu => $"Nabídka položky {owner.Item.Name}",
            _ => $"Metadata složky {owner.Item.Name}"
        };

        public override string? Value
        {
            get => part == ItemCardPart.Metadata ? owner.MetadataText : null;
            set { }
        }

        public override AccessibleRole Role =>
            part == ItemCardPart.Metadata ? AccessibleRole.StaticText :
            part == ItemCardPart.Favorite ? AccessibleRole.CheckButton : AccessibleRole.PushButton;

        public override string? DefaultAction => part == ItemCardPart.Metadata ? null : "Stisknout";

        public override string? Description => part == ItemCardPart.Copy ? owner.GetToolTip(part) : null;

        public override AccessibleObject? Parent => owner.AccessibilityObject;

        public override AccessibleStates State
        {
            get
            {
                AccessibleStates states = AccessibleStates.None;
                if (owner.IsDisposed || !owner.Visible) states |= AccessibleStates.Invisible;
                if (part != ItemCardPart.Metadata && owner._hotPart == part) states |= AccessibleStates.HotTracked;
                if (part == ItemCardPart.Favorite && owner.Item.Favorite) states |= AccessibleStates.Checked;
                if (part == ItemCardPart.Metadata) states |= AccessibleStates.ReadOnly;
                return states;
            }
        }

        public override Rectangle Bounds => owner.IsDisposed || !owner.IsHandleCreated
            ? Rectangle.Empty
            : owner.RectangleToScreen(owner.PartBounds(part));

        public override void DoDefaultAction()
        {
            if (part != ItemCardPart.Metadata && !owner.IsDisposed) owner.Activate(part);
        }
    }
}
