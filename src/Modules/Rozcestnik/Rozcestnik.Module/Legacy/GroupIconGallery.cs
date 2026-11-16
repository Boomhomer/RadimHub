using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace Rozcestnik;

internal sealed class GroupIconGallery : Control
{
    private const int TileSize = 38;
    private const int TileGap = 6;
    private const int MaximumColumns = 7;
    private const int OuterPadding = 5;

    private readonly ToolTip _toolTip = new()
    {
        InitialDelay = 350,
        ReshowDelay = 100,
        AutoPopDelay = 4000
    };

    private GroupIconType _selectedIcon = GroupIconType.Folder;
    private int _hoveredIndex = -1;

    public GroupIconGallery()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.Selectable,
            true);

        BackColor = UiTheme.For(this).Surface;
        ForeColor = UiTheme.For(this).Text;
        Cursor = Cursors.Hand;
        TabStop = true;
        AccessibleName = "Galerie ikon skupiny";
        AccessibleDescription = GetSelectedOption().DisplayName;
    }

    [DefaultValue(GroupIconType.Folder)]
    internal GroupIconType SelectedIcon
    {
        get => _selectedIcon;
        set
        {
            GroupIconType normalizedIcon = GroupIconCatalog.All.Any(
                option => option.Icon == value)
                ? value
                : GroupIconType.Folder;

            if (_selectedIcon == normalizedIcon)
            {
                return;
            }

            _selectedIcon = normalizedIcon;
            AccessibleDescription = GetSelectedOption().DisplayName;
            Invalidate();
            SelectedIconChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    internal event EventHandler? SelectedIconChanged;

    protected override bool IsInputKey(Keys keyData)
    {
        Keys keyCode = keyData & Keys.KeyCode;

        return keyCode is Keys.Left or Keys.Right or Keys.Up or Keys.Down
            or Keys.Home or Keys.End
            || base.IsInputKey(keyData);
    }

    protected override void OnPaint(PaintEventArgs eventArgs)
    {
        base.OnPaint(eventArgs);
        eventArgs.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        eventArgs.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

        for (int index = 0; index < GroupIconCatalog.All.Count; index++)
        {
            DrawTile(eventArgs.Graphics, index);
        }
    }

    protected override void OnMouseMove(MouseEventArgs eventArgs)
    {
        base.OnMouseMove(eventArgs);
        int hoveredIndex = HitTest(eventArgs.Location);

        if (_hoveredIndex == hoveredIndex)
        {
            return;
        }

        int previousIndex = _hoveredIndex;
        _hoveredIndex = hoveredIndex;
        InvalidateTile(previousIndex);
        InvalidateTile(_hoveredIndex);

        string tooltipText = _hoveredIndex >= 0
            ? GroupIconCatalog.All[_hoveredIndex].DisplayName
            : string.Empty;
        _toolTip.SetToolTip(this, tooltipText);
    }

    protected override void OnMouseLeave(EventArgs eventArgs)
    {
        base.OnMouseLeave(eventArgs);
        int previousIndex = _hoveredIndex;
        _hoveredIndex = -1;
        InvalidateTile(previousIndex);
        _toolTip.SetToolTip(this, string.Empty);
    }

    protected override void OnMouseDown(MouseEventArgs eventArgs)
    {
        base.OnMouseDown(eventArgs);

        if (eventArgs.Button != MouseButtons.Left)
        {
            return;
        }

        Focus();
        SelectIndex(HitTest(eventArgs.Location));
    }

    protected override void OnKeyDown(KeyEventArgs eventArgs)
    {
        base.OnKeyDown(eventArgs);

        int currentIndex = GetSelectedIndex();
        int columnCount = GetColumnCount();
        int targetIndex = eventArgs.KeyCode switch
        {
            Keys.Left => currentIndex - 1,
            Keys.Right => currentIndex + 1,
            Keys.Up => currentIndex - columnCount,
            Keys.Down => currentIndex + columnCount,
            Keys.Home => 0,
            Keys.End => GroupIconCatalog.All.Count - 1,
            _ => currentIndex
        };

        if (targetIndex == currentIndex ||
            targetIndex < 0 ||
            targetIndex >= GroupIconCatalog.All.Count)
        {
            return;
        }

        SelectIndex(targetIndex);
        eventArgs.Handled = true;
    }

    protected override void OnGotFocus(EventArgs eventArgs)
    {
        base.OnGotFocus(eventArgs);
        InvalidateSelectedTile();
    }

    protected override void OnLostFocus(EventArgs eventArgs)
    {
        base.OnLostFocus(eventArgs);
        InvalidateSelectedTile();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip.Dispose();
        }

        base.Dispose(disposing);
    }

    private void DrawTile(Graphics graphics, int index)
    {
        GroupIconOption option = GroupIconCatalog.All[index];
        Rectangle bounds = GetTileBounds(index);
        bool selected = option.Icon == SelectedIcon;
        bool hovered = index == _hoveredIndex;

        Color fillColor = selected
            ? UiTheme.For(this).AccentSoft
            : hovered
                ? UiTheme.For(this).SurfaceHover
                : UiTheme.For(this).Surface;
        Color borderColor = selected
            ? UiTheme.For(this).Accent
            : hovered
                ? UiTheme.For(this).BorderStrong
                : UiTheme.For(this).Border;
        Color iconColor = selected
            ? UiTheme.For(this).AccentHover
            : UiTheme.For(this).TextMuted;

        using GraphicsPath path = RoundedDrawing.CreatePath(
            bounds,
            ScaleLogical(9));
        using var fillBrush = new SolidBrush(fillColor);
        using var borderPen = new Pen(
            borderColor,
            ScaleLogical(selected ? 2F : 1F))
        {
            Alignment = PenAlignment.Inset
        };
        graphics.FillPath(fillBrush, path);
        graphics.DrawPath(borderPen, path);

        int iconSize = ScaleLogical(21);
        var iconBounds = new Rectangle(
            bounds.Left + (bounds.Width - iconSize) / 2,
            bounds.Top + (bounds.Height - iconSize) / 2,
            iconSize,
            iconSize);
        UiIconRenderer.Draw(
            graphics,
            iconBounds,
            GroupIconCatalog.ToUiIcon(option.Icon),
            iconColor,
            strokeWidth: 1.75F);

        if (selected && Focused && ShowFocusCues)
        {
            int focusInset = ScaleLogical(4);
            Rectangle focusBounds = Rectangle.Inflate(
                bounds,
                -focusInset,
                -focusInset);
            using GraphicsPath focusPath = RoundedDrawing.CreatePath(
                focusBounds,
                ScaleLogical(6));
            using var focusPen = new Pen(UiTheme.For(this).Accent)
            {
                DashStyle = DashStyle.Dot
            };
            graphics.DrawPath(focusPen, focusPath);
        }
    }

    private void SelectIndex(int index)
    {
        if (index < 0 || index >= GroupIconCatalog.All.Count)
        {
            return;
        }

        SelectedIcon = GroupIconCatalog.All[index].Icon;
    }

    private int HitTest(Point location)
    {
        for (int index = 0; index < GroupIconCatalog.All.Count; index++)
        {
            if (GetTileBounds(index).Contains(location))
            {
                return index;
            }
        }

        return -1;
    }

    private Rectangle GetTileBounds(int index)
    {
        int tileSize = ScaleLogical(TileSize);
        int tileGap = ScaleLogical(TileGap);
        int outerPadding = ScaleLogical(OuterPadding);
        int columnCount = GetColumnCount();
        int row = index / columnCount;
        int column = index % columnCount;
        int gridWidth = columnCount * tileSize +
            Math.Max(0, columnCount - 1) * tileGap;
        int left = Math.Max(
            outerPadding,
            (ClientSize.Width - gridWidth) / 2);

        return new Rectangle(
            left + column * (tileSize + tileGap),
            outerPadding + row * (tileSize + tileGap),
            tileSize,
            tileSize);
    }

    private int GetColumnCount()
    {
        int tileSize = ScaleLogical(TileSize);
        int tileGap = ScaleLogical(TileGap);
        int outerPadding = ScaleLogical(OuterPadding);
        int availableWidth = Math.Max(
            tileSize,
            ClientSize.Width - outerPadding * 2);

        return Math.Clamp(
            (availableWidth + tileGap) / (tileSize + tileGap),
            1,
            MaximumColumns);
    }

    private int ScaleLogical(int value)
    {
        return Math.Max(
            1,
            (int)Math.Round(value * DeviceDpi / 96F));
    }

    private float ScaleLogical(float value)
    {
        return Math.Max(1F, value * DeviceDpi / 96F);
    }

    private GroupIconOption GetSelectedOption()
    {
        return GroupIconCatalog.All.First(option =>
            option.Icon == SelectedIcon);
    }

    private void InvalidateSelectedTile()
    {
        InvalidateTile(GetSelectedIndex());
    }

    private int GetSelectedIndex()
    {
        for (int index = 0; index < GroupIconCatalog.All.Count; index++)
        {
            if (GroupIconCatalog.All[index].Icon == SelectedIcon)
            {
                return index;
            }
        }

        return -1;
    }

    private void InvalidateTile(int index)
    {
        if (index >= 0 && index < GroupIconCatalog.All.Count)
        {
            Invalidate(Rectangle.Inflate(GetTileBounds(index), 2, 2));
        }
    }
}
