using RadimHub.Controls;
using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace Rozcestnik;

internal enum ItemIconType
{
    File,
    Folder
}

internal sealed record ItemColorOption(
    string Id,
    string DisplayName,
    Color BaseColor);

internal readonly record struct ItemColorScheme(
    Color BaseColor,
    Color IconOutline,
    Color IconFill,
    Color BoxBorder,
    Color BoxFill,
    Color BoxHighlight);

internal static class ItemColorPalette
{
    public const string DefaultId = "blue";

    private static readonly IReadOnlyList<ItemColorOption> Palette =
    [
        new("gray", "Šedá", Color.FromArgb(0x64, 0x74, 0x8B)),
        new("blue", "Modrá", Color.FromArgb(0x25, 0x63, 0xEB)),
        new("cyan", "Tyrkysová", Color.FromArgb(0x08, 0x91, 0xB2)),
        new("green", "Zelená", Color.FromArgb(0x16, 0xA3, 0x4A)),
        new("yellow", "Žlutá", Color.FromArgb(0xD7, 0x9A, 0x00)),
        new("orange", "Oranžová", Color.FromArgb(0xEA, 0x58, 0x0C)),
        new("red", "Červená", Color.FromArgb(0xDC, 0x26, 0x26)),
        new("purple", "Fialová", Color.FromArgb(0x7C, 0x3A, 0xED))
    ];

    public static IReadOnlyList<ItemColorOption> All => Palette;

    public static bool IsValidId(string? colorId)
    {
        return Palette.Any(option =>
            option.Id.Equals(colorId, StringComparison.OrdinalIgnoreCase));
    }

    public static ItemColorOption Get(string? colorId)
    {
        return Palette.FirstOrDefault(option =>
                   option.Id.Equals(
                       colorId,
                       StringComparison.OrdinalIgnoreCase))
               ?? Palette.Single(option => option.Id == DefaultId);
    }

    public static ItemColorScheme GetScheme(string? colorId)
    {
        Color baseColor = Get(colorId).BaseColor;

        return new ItemColorScheme(
            baseColor,
            Mix(baseColor, Color.Black, 0.20),
            Mix(baseColor, Color.White, 0.55),
            MixToLuminance(baseColor, 0.52),
            Mix(baseColor, Color.White, 0.90),
            Mix(baseColor, Color.White, 0.95));
    }

    public static string FindNearestId(Color color)
    {
        ItemColorOption nearest = Palette
            .OrderBy(option => ColorDistanceSquared(
                option.BaseColor,
                color))
            .First();

        return nearest.Id;
    }

    public static Color GetContrastingTextColor(Color color)
    {
        double luminance =
            0.2126 * color.R +
            0.7152 * color.G +
            0.0722 * color.B;

        return luminance >= 145 ? Color.FromArgb(35, 42, 55) : Color.White;
    }

    private static Color Mix(Color source, Color target, double targetAmount)
    {
        double amount = Math.Clamp(targetAmount, 0, 1);

        return Color.FromArgb(
            Interpolate(source.R, target.R, amount),
            Interpolate(source.G, target.G, amount),
            Interpolate(source.B, target.B, amount));
    }

    private static int Interpolate(int source, int target, double amount)
    {
        return (int)Math.Round(
            source + (target - source) * amount,
            MidpointRounding.AwayFromZero);
    }

    private static Color MixToLuminance(
        Color source,
        double targetLuminance)
    {
        double sourceLuminance = GetRelativeLuminance(source);
        Color target = sourceLuminance > targetLuminance
            ? Color.Black
            : Color.White;
        double low = 0;
        double high = 1;
        Color closest = source;

        for (int iteration = 0; iteration < 18; iteration++)
        {
            double amount = (low + high) / 2;
            Color candidate = Mix(source, target, amount);
            double candidateLuminance = GetRelativeLuminance(candidate);
            closest = candidate;

            if (target == Color.White)
            {
                if (candidateLuminance < targetLuminance)
                {
                    low = amount;
                }
                else
                {
                    high = amount;
                }
            }
            else if (candidateLuminance > targetLuminance)
            {
                low = amount;
            }
            else
            {
                high = amount;
            }
        }

        return closest;
    }

    private static double GetRelativeLuminance(Color color)
    {
        return
            0.2126 * ToLinear(color.R) +
            0.7152 * ToLinear(color.G) +
            0.0722 * ToLinear(color.B);
    }

    private static double ToLinear(int channel)
    {
        double value = channel / 255D;
        return value <= 0.04045
            ? value / 12.92
            : Math.Pow((value + 0.055) / 1.055, 2.4);
    }

    private static int ColorDistanceSquared(Color first, Color second)
    {
        int red = first.R - second.R;
        int green = first.G - second.G;
        int blue = first.B - second.B;

        return red * red + green * green + blue * blue;
    }
}

internal static class ItemIconRenderer
{
    public static void Draw(
        Graphics graphics,
        Rectangle bounds,
        ItemIconType iconType,
        ItemColorScheme scheme,
        string? path = null)
    {
        if (bounds.Width <= 2 || bounds.Height <= 2)
        {
            return;
        }

        // RH-053: a chosen folder stays a folder; a file gets its format icon by the extension of the path text,
        // otherwise the generic file icon. Nothing is read from disk.
        if (iconType == ItemIconType.File && FileTypeIcons.FromPath(path) is { } format)
        {
            FileTypeIcons.Draw(graphics, FitSquare(bounds), format, scheme.IconOutline, ControlPaint.Light(scheme.IconFill, 0.85F));
            return;
        }

        GraphicsState state = graphics.Save();

        try
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.CompositingQuality = CompositingQuality.HighQuality;

            RectangleF iconBounds = FitSquare(bounds);

            if (iconType == ItemIconType.Folder)
            {
                DrawFolder(graphics, iconBounds, scheme);
            }
            else
            {
                DrawFile(graphics, iconBounds, scheme);
            }
        }
        finally
        {
            graphics.Restore(state);
        }
    }

    private static RectangleF FitSquare(Rectangle bounds)
    {
        float side = Math.Min(bounds.Width, bounds.Height);
        float left = bounds.Left + (bounds.Width - side) / 2F;
        float top = bounds.Top + (bounds.Height - side) / 2F;

        return new RectangleF(left, top, side, side);
    }

    private static void DrawFile(
        Graphics graphics,
        RectangleF bounds,
        ItemColorScheme scheme)
    {
        float left = bounds.Left + bounds.Width * 0.18F;
        float top = bounds.Top + bounds.Height * 0.07F;
        float width = bounds.Width * 0.64F;
        float height = bounds.Height * 0.86F;
        float fold = width * 0.28F;

        PointF[] page =
        [
            new(left, top),
            new(left + width - fold, top),
            new(left + width, top + fold),
            new(left + width, top + height),
            new(left, top + height)
        ];

        using var pagePath = new GraphicsPath();
        pagePath.AddPolygon(page);

        Color highlight = ControlPaint.Light(scheme.IconFill, 0.75F);
        Color shade = ControlPaint.Light(scheme.IconFill, 0.52F);
        using var fillBrush = new LinearGradientBrush(
            new RectangleF(left, top, width, height),
            highlight,
            shade,
            LinearGradientMode.Vertical);
        using var outlinePen = new Pen(
            scheme.IconOutline,
            Math.Max(1.45F, bounds.Width * 0.038F))
        {
            LineJoin = LineJoin.Round,
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };

        graphics.FillPath(fillBrush, pagePath);
        graphics.DrawPath(outlinePen, pagePath);

        PointF[] foldedCorner =
        [
            new(left + width - fold, top),
            new(left + width, top + fold),
            new(left + width - fold, top + fold)
        ];
        using var foldPath = new GraphicsPath();
        foldPath.AddPolygon(foldedCorner);
        using var foldBrush = new SolidBrush(
            ControlPaint.Light(scheme.IconFill, 0.82F));
        graphics.FillPath(foldBrush, foldPath);
        graphics.DrawLines(
            outlinePen,
            [
                new PointF(left + width - fold, top),
                new PointF(left + width - fold, top + fold),
                new PointF(left + width, top + fold)
            ]);

        using var detailPen = new Pen(
            ControlPaint.Light(scheme.IconOutline, 0.45F),
            Math.Max(1F, bounds.Width * 0.025F))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
        graphics.DrawLine(
            detailPen,
            left + width * 0.20F,
            top + height * 0.59F,
            left + width * 0.72F,
            top + height * 0.59F);
        graphics.DrawLine(
            detailPen,
            left + width * 0.20F,
            top + height * 0.72F,
            left + width * 0.60F,
            top + height * 0.72F);
    }

    private static void DrawFolder(
        Graphics graphics,
        RectangleF bounds,
        ItemColorScheme scheme)
    {
        float scale = Math.Min(bounds.Width, bounds.Height);
        float left = bounds.Left + bounds.Width * 0.04F;
        float top = bounds.Top + bounds.Height * 0.17F;
        float width = bounds.Width * 0.92F;
        float height = bounds.Height * 0.71F;
        float right = left + width;
        float bottom = top + height;
        float frontTop = top + height * 0.33F;
        float backBottom = frontTop + height * 0.10F;
        float outlineWidth = Math.Clamp(
            scale * 0.044F,
            1.05F,
            2.60F);
        float innerWidth = Math.Clamp(
            scale * 0.025F,
            0.70F,
            1.45F);
        float frontRadius = Math.Clamp(
            scale * 0.09F,
            1.80F,
            6.00F);
        float backRadius = Math.Clamp(
            scale * 0.10F,
            2.00F,
            6.50F);

        Color baseColor = scheme.BaseColor;
        Color outlineColor = BlendIconColor(
            baseColor,
            Color.Black,
            0.27F);
        Color backTopColor = BlendIconColor(
            baseColor,
            Color.White,
            0.78F);
        Color backBottomColor = BlendIconColor(
            baseColor,
            Color.White,
            0.56F);
        Color frontTopColor = BlendIconColor(
            baseColor,
            Color.White,
            0.91F);
        Color frontBottomColor = BlendIconColor(
            baseColor,
            Color.White,
            0.68F);
        Color innerHighlightColor = Color.FromArgb(
            150,
            BlendIconColor(baseColor, Color.White, 0.98F));
        Color shadowColor = Color.FromArgb(
            42,
            BlendIconColor(baseColor, Color.Black, 0.42F));

        using GraphicsPath backPath = new();
        backPath.StartFigure();
        backPath.AddLine(
            left,
            backBottom,
            left,
            top + backRadius);
        backPath.AddBezier(
            left,
            top + backRadius,
            left,
            top,
            left + backRadius,
            top,
            left + backRadius,
            top);
        backPath.AddLine(
            left + backRadius,
            top,
            left + width * 0.32F,
            top);
        backPath.AddBezier(
            left + width * 0.32F,
            top,
            left + width * 0.38F,
            top,
            left + width * 0.40F,
            top + height * 0.03F,
            left + width * 0.45F,
            top + height * 0.08F);
        backPath.AddLine(
            left + width * 0.45F,
            top + height * 0.08F,
            left + width * 0.52F,
            top + height * 0.14F);
        backPath.AddBezier(
            left + width * 0.52F,
            top + height * 0.14F,
            left + width * 0.55F,
            top + height * 0.17F,
            left + width * 0.58F,
            top + height * 0.17F,
            left + width * 0.64F,
            top + height * 0.17F);
        backPath.AddLine(
            left + width * 0.64F,
            top + height * 0.17F,
            right - backRadius,
            top + height * 0.17F);
        backPath.AddBezier(
            right - backRadius,
            top + height * 0.17F,
            right - backRadius * 0.25F,
            top + height * 0.17F,
            right,
            top + height * 0.20F,
            right,
            top + height * 0.23F);
        backPath.AddLine(right, top + height * 0.23F, right, backBottom);
        backPath.CloseFigure();

        var frontBounds = new RectangleF(
            left,
            frontTop,
            width,
            bottom - frontTop);
        using GraphicsPath frontPath = CreateRoundedRectangle(
            frontBounds,
            frontRadius);

        float shadowOffset = Math.Clamp(
            scale * 0.035F,
            0.70F,
            2.20F);
        RectangleF shadowBounds = frontBounds;
        shadowBounds.Offset(0, shadowOffset);
        using GraphicsPath shadowPath = CreateRoundedRectangle(
            shadowBounds,
            frontRadius);
        using var shadowBrush = new SolidBrush(shadowColor);
        graphics.FillPath(shadowBrush, shadowPath);

        using var backBrush = new LinearGradientBrush(
            new RectangleF(left, top, width, backBottom - top),
            backTopColor,
            backBottomColor,
            LinearGradientMode.Vertical);
        using var outlinePen = new Pen(outlineColor, outlineWidth)
        {
            LineJoin = LineJoin.Round,
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
        graphics.FillPath(backBrush, backPath);
        graphics.DrawPath(outlinePen, backPath);

        using var frontBrush = new LinearGradientBrush(
            frontBounds,
            frontTopColor,
            frontBottomColor,
            LinearGradientMode.Vertical);
        graphics.FillPath(frontBrush, frontPath);

        float innerInset = Math.Clamp(
            scale * 0.065F,
            1.35F,
            4.00F);
        var innerBounds = new RectangleF(
            frontBounds.Left + innerInset,
            frontBounds.Top + innerInset,
            Math.Max(1, frontBounds.Width - innerInset * 2),
            Math.Max(1, frontBounds.Height - innerInset * 2));
        using GraphicsPath innerPath = CreateRoundedRectangle(
            innerBounds,
            Math.Max(1, frontRadius - innerInset * 0.35F));
        using var innerPen = new Pen(innerHighlightColor, innerWidth)
        {
            Alignment = PenAlignment.Inset,
            LineJoin = LineJoin.Round
        };
        graphics.DrawPath(innerPen, innerPath);

        if (scale >= 26F)
        {
            var glossBounds = new RectangleF(
                frontBounds.Left + innerInset,
                frontBounds.Top + innerInset,
                Math.Max(1, frontBounds.Width - innerInset * 2),
                Math.Max(1, frontBounds.Height * 0.42F));
            Color glossTopColor = Color.FromArgb(
                42,
                BlendIconColor(baseColor, Color.White, 0.99F));
            Color glossBottomColor = Color.FromArgb(
                0,
                glossTopColor.R,
                glossTopColor.G,
                glossTopColor.B);
            using GraphicsPath glossPath = CreateRoundedRectangle(
                glossBounds,
                Math.Max(1, frontRadius - innerInset * 0.35F));
            using var glossBrush = new LinearGradientBrush(
                glossBounds,
                glossTopColor,
                glossBottomColor,
                LinearGradientMode.Vertical);
            GraphicsState glossState = graphics.Save();

            try
            {
                graphics.SetClip(frontPath);
                graphics.FillPath(glossBrush, glossPath);
            }
            finally
            {
                graphics.Restore(glossState);
            }
        }

        graphics.DrawPath(outlinePen, frontPath);
    }

    private static GraphicsPath CreateRoundedRectangle(
        RectangleF rectangle,
        float radius)
    {
        var path = new GraphicsPath();

        if (rectangle.Width <= 0 || rectangle.Height <= 0)
        {
            return path;
        }

        float safeRadius = Math.Min(
            Math.Max(0, radius),
            Math.Min(rectangle.Width, rectangle.Height) / 2F);
        float diameter = safeRadius * 2F;

        if (diameter <= 0)
        {
            path.AddRectangle(rectangle);
            return path;
        }

        var arc = new RectangleF(
            rectangle.Left,
            rectangle.Top,
            diameter,
            diameter);
        path.AddArc(arc, 180, 90);
        arc.X = rectangle.Right - diameter;
        path.AddArc(arc, 270, 90);
        arc.Y = rectangle.Bottom - diameter;
        path.AddArc(arc, 0, 90);
        arc.X = rectangle.Left;
        path.AddArc(arc, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static Color BlendIconColor(
        Color source,
        Color target,
        float targetAmount)
    {
        float amount = Math.Clamp(targetAmount, 0F, 1F);

        return Color.FromArgb(
            InterpolateColorChannel(source.R, target.R, amount),
            InterpolateColorChannel(source.G, target.G, amount),
            InterpolateColorChannel(source.B, target.B, amount));
    }

    private static int InterpolateColorChannel(
        int source,
        int target,
        float amount)
    {
        return (int)Math.Round(
            source + (target - source) * amount,
            MidpointRounding.AwayFromZero);
    }
}

internal sealed class ItemIconControl : Control
{
    private ItemIconType _iconType;
    private string _colorId = ItemColorPalette.DefaultId;

    [DefaultValue(ItemIconType.File)]
    internal ItemIconType IconType
    {
        get => _iconType;
        set
        {
            _iconType = value;
            Invalidate();
        }
    }

    [DefaultValue(ItemColorPalette.DefaultId)]
    internal string ColorId
    {
        get => _colorId;
        set
        {
            _colorId = ItemColorPalette.Get(value).Id;
            Invalidate();
        }
    }

    public ItemIconControl()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);

        BackColor = Color.Transparent;
        AccessibleRole = AccessibleRole.Graphic;
        TabStop = false;
    }

    protected override void OnPaint(PaintEventArgs eventArgs)
    {
        base.OnPaint(eventArgs);

        ItemIconRenderer.Draw(
            eventArgs.Graphics,
            ClientRectangle,
            IconType,
            ItemColorPalette.GetScheme(ColorId));
    }
}

internal sealed class ItemAppearancePreview : Control
{
    private string? _targetPath;

    /// <summary>Cíl položky pro ikonu formátu (RH-053).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal string? TargetPath
    {
        get => _targetPath;
        set { if (_targetPath != value) { _targetPath = value; Invalidate(); } }
    }

    private ItemIconType _iconType;
    private string _colorId = ItemColorPalette.DefaultId;

    [DefaultValue(ItemIconType.File)]
    internal ItemIconType IconType
    {
        get => _iconType;
        set
        {
            _iconType = value;
            Invalidate();
        }
    }

    [DefaultValue(ItemColorPalette.DefaultId)]
    internal string ColorId
    {
        get => _colorId;
        set
        {
            _colorId = ItemColorPalette.Get(value).Id;
            Invalidate();
        }
    }

    public ItemAppearancePreview()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);

        Font = UiTheme.CreateFont(9.2F);
        AccessibleName = "Živý náhled vzhledu položky";
        MinimumSize = new Size(320, 78);
    }

    protected override void OnPaint(PaintEventArgs eventArgs)
    {
        base.OnPaint(eventArgs);

        Rectangle bounds = RoundedDrawing.GetInnerBounds(ClientRectangle);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        ItemColorScheme scheme = ItemColorPalette.GetScheme(ColorId);
        eventArgs.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        eventArgs.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

        bounds.Width = Math.Max(0, bounds.Width - 1);
        bounds.Height = Math.Max(0, bounds.Height - 2);
        Rectangle shadowBounds = bounds;
        shadowBounds.Offset(1, 2);

        using GraphicsPath shadowPath = RoundedDrawing.CreatePath(
            shadowBounds,
            14);
        using var shadowBrush = new SolidBrush(UiTheme.For(this).CardShadow);
        eventArgs.Graphics.FillPath(shadowBrush, shadowPath);

        using GraphicsPath path = RoundedDrawing.CreatePath(bounds, 14);
        using var fillBrush = new LinearGradientBrush(
            bounds,
            UiTheme.For(this).Surface,
            UiTheme.For(this).Surface,
            LinearGradientMode.Vertical);
        using var borderPen = new Pen(UiTheme.For(this).BorderStrong, 1F)
        {
            Alignment = PenAlignment.Inset
        };

        eventArgs.Graphics.FillPath(fillBrush, path);

        GraphicsState accentState = eventArgs.Graphics.Save();

        try
        {
            eventArgs.Graphics.SetClip(path);
            using var accentBrush = new SolidBrush(scheme.BaseColor);
            eventArgs.Graphics.FillRectangle(
                accentBrush,
                bounds.Left,
                bounds.Top,
                4,
                bounds.Height);
        }
        finally
        {
            eventArgs.Graphics.Restore(accentState);
        }

        eventArgs.Graphics.DrawPath(borderPen, path);

        int iconSize = Math.Min(50, Math.Max(38, bounds.Height - 22));
        var iconBounds = new Rectangle(
            bounds.Left + 21,
            bounds.Top + (bounds.Height - iconSize) / 2,
            iconSize,
            iconSize);

        ItemIconRenderer.Draw(
            eventArgs.Graphics,
            iconBounds,
            IconType,
            scheme,
            TargetPath);

        int textLeft = iconBounds.Right + 16;
        var nameBounds = new Rectangle(
            textLeft,
            bounds.Top + 15,
            Math.Max(1, bounds.Right - textLeft - 14),
            24);
        var pathBounds = new Rectangle(
            textLeft,
            nameBounds.Bottom,
            nameBounds.Width,
            22);

        using var nameFont = new Font(Font, FontStyle.Bold);

        TextRenderer.DrawText(
            eventArgs.Graphics,
            "Náhled položky",
            nameFont,
            nameBounds,
            UiTheme.For(this).Text,
            TextFormatFlags.Left |
            TextFormatFlags.VerticalCenter |
            TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(
            eventArgs.Graphics,
            IconType == ItemIconType.Folder
                ? "Složka"
                : "Soubor nebo aplikace",
            Font,
            pathBounds,
            UiTheme.For(this).TextMuted,
            TextFormatFlags.Left |
            TextFormatFlags.VerticalCenter |
            TextFormatFlags.EndEllipsis);
    }
}

internal sealed class ColorSwatchButton : Button
{
    private bool _selected;
    private bool _mouseOver;

    public ColorSwatchButton(ItemColorOption option)
    {
        Option = option;
        AccessibleName = option.DisplayName;
        AccessibleDescription = $"Vybrat barvu {option.DisplayName}";
        TabStop = true;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
    }

    internal ItemColorOption Option { get; }

    [DefaultValue(false)]
    internal bool IsSelected
    {
        get => _selected;
        set
        {
            _selected = value;
            AccessibleDescription = value
                ? $"Vybraná barva {Option.DisplayName}"
                : $"Vybrat barvu {Option.DisplayName}";
            Invalidate();
        }
    }

    protected override void OnMouseEnter(EventArgs eventArgs)
    {
        base.OnMouseEnter(eventArgs);
        _mouseOver = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs eventArgs)
    {
        base.OnMouseLeave(eventArgs);
        _mouseOver = false;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs eventArgs)
    {
        RoundedDrawing.PaintParentBackground(this, eventArgs.Graphics);

        Rectangle bounds = RoundedDrawing.GetInnerBounds(
            Rectangle.Inflate(
                ClientRectangle,
                IsSelected ? -3 : _mouseOver || Focused ? -4 : -5,
                IsSelected ? -3 : _mouseOver || Focused ? -4 : -5));
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        eventArgs.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        eventArgs.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

        using GraphicsPath path = RoundedDrawing.CreatePath(bounds, 12);
        using var brush = new SolidBrush(Option.BaseColor);
        using var pen = new Pen(
            IsSelected || Focused
                ? UiTheme.For(this).Text
                : ItemColorPalette.GetScheme(Option.Id).BoxBorder,
            IsSelected ? 3F : Focused ? 2F : _mouseOver ? 1.5F : 1F);

        eventArgs.Graphics.FillPath(brush, path);
        eventArgs.Graphics.DrawPath(pen, path);

        if (!IsSelected)
        {
            return;
        }

        Color checkColor =
            ItemColorPalette.GetContrastingTextColor(Option.BaseColor);
        using var checkPen = new Pen(checkColor, 2.5F)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };

        float centerX = bounds.Left + bounds.Width / 2F;
        float centerY = bounds.Top + bounds.Height / 2F;
        eventArgs.Graphics.DrawLines(
            checkPen,
            [
                new PointF(centerX - 7, centerY),
                new PointF(centerX - 2, centerY + 5),
                new PointF(centerX + 8, centerY - 6)
            ]);
    }
}
