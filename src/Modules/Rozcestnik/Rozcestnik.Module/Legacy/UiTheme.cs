using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace Rozcestnik;

internal static partial class UiTheme
{
    public static Color Canvas => ModulePalette.Light.Canvas;
    public static Color Surface => ModulePalette.Light.Surface;
    public static Color SurfaceMuted => ModulePalette.Light.SurfaceMuted;
    public static Color SurfaceHover => ModulePalette.Light.SurfaceHover;
    public static Color Border => ModulePalette.Light.Border;
    public static Color BorderStrong => ModulePalette.Light.BorderStrong;
    public static Color CardShadow => ModulePalette.Light.CardShadow;
    public static Color CardShadowHover => ModulePalette.Light.CardShadowHover;
    public static Color Text => ModulePalette.Light.Text;
    public static Color TextMuted => ModulePalette.Light.TextMuted;
    public static Color TextSubtle => ModulePalette.Light.TextSubtle;
    public static Color Accent => ModulePalette.Light.Accent;
    public static Color AccentHover => ModulePalette.Light.AccentHover;
    public static Color AccentSoft => ModulePalette.Light.AccentSoft;
    public static Color Danger => ModulePalette.Light.Danger;
    public static Color Sidebar => ModulePalette.Light.Sidebar;
    public static Color SidebarHover => ModulePalette.Light.SidebarHover;
    public static Color SidebarSelected => ModulePalette.Light.SidebarSelected;
    public static Color SidebarText => ModulePalette.Light.SidebarText;
    public static Color SidebarMuted => ModulePalette.Light.SidebarMuted;

    public static Font CreateFont(
        float size,
        FontStyle style = FontStyle.Regular)
    {
        return new Font("Segoe UI", size, style);
    }

    public static void StylePrimaryButton(RoundedButton button, Control owner)
    {
        button.BackColor = Accent;
        button.ForeColor = ModulePalette.Light.AccentText;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = AccentHover;
        button.FlatAppearance.MouseDownBackColor = ModulePalette.Light.AccentPressed;
        button.Font = CreateFont(9.5F, FontStyle.Bold);
        button.CornerRadius = 10;
        button.Cursor = Cursors.Hand;
        button.BorderColor = Color.Transparent;
        button.BorderWidth = 0;
        Bind(owner, button, "StylePrimaryButton", (c, p) => { c.BackColor = p.Accent; c.ForeColor = p.AccentText; c.FlatAppearance.MouseOverBackColor = p.AccentHover; c.FlatAppearance.MouseDownBackColor = p.AccentPressed; });
    }

    public static void StyleSecondaryButton(RoundedButton button, Control owner)
    {
        button.BackColor = Surface;
        button.ForeColor = Text;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = SurfaceHover;
        button.FlatAppearance.MouseDownBackColor = ModulePalette.Light.SurfaceHover;
        button.Font = CreateFont(9.5F, FontStyle.Bold);
        button.CornerRadius = 10;
        button.Cursor = Cursors.Hand;
        button.BorderColor = Border;
        button.BorderWidth = 1;
        Bind(owner, button, "StyleSecondaryButton", (c, p) => { c.BackColor = p.Surface; c.ForeColor = p.Text; c.BorderColor = p.Border; c.FlatAppearance.MouseOverBackColor = p.SurfaceHover; c.FlatAppearance.MouseDownBackColor = p.SurfaceHover; });
    }

    public static void StyleContextMenu(ContextMenuStrip menu, Control owner)
    {
        menu.BackColor = Surface;
        menu.ForeColor = Text;
        menu.Font = CreateFont(9.5F);
        menu.Padding = new Padding(6);
        menu.ShowImageMargin = true;
        menu.ShowCheckMargin = false;
        menu.DropShadowEnabled = true;
        StyleDropDown(menu, owner);
    }

    private static void StyleDropDown(ToolStripDropDown menu, Control owner)
    {
        menu.Renderer = new SleekMenuRenderer(() => For(menu));
        Bind(owner, menu, "Menu", (c, p) => { c.BackColor = p.Surface; c.ForeColor = p.Text; });
        void Register(ToolStripItem item)
        {
            Bind(owner, item, "MenuText", (c, p) => c.ForeColor = p.Text);
            if (item is ToolStripDropDownItem nested) StyleDropDown(nested.DropDown, owner);
        }
        foreach (ToolStripItem item in menu.Items) Register(item);
        menu.ItemAdded += (_, e) => { if (e.Item is ToolStripItem item) Register(item); };
    }

    public static void StyleComboBox(ComboBox comboBox, Control owner)
    {
        comboBox.DropDownStyle = ComboBoxStyle.DropDownList;
        comboBox.FlatStyle = FlatStyle.Flat;
        comboBox.DrawMode = DrawMode.OwnerDrawFixed;
        comboBox.ItemHeight = 27;
        comboBox.IntegralHeight = false;
        comboBox.DropDownHeight = 180;
        comboBox.DrawItem += DrawComboBoxItem;
        Bind(owner, comboBox, "StyleComboBox", (c, p) => { c.BackColor = p.Surface; c.ForeColor = p.Text; });
    }

    private static void DrawComboBoxItem(
        object? sender,
        DrawItemEventArgs eventArgs)
    {
        if (sender is not ComboBox comboBox)
        {
            return;
        }

        bool selected =
            (eventArgs.State & DrawItemState.Selected) != 0;
        ModulePalette palette = For(comboBox);
        Color background = selected ? palette.AccentSoft : palette.Surface;
        Color foreground = selected ? palette.AccentInk : palette.Text;

        using var brush = new SolidBrush(background);
        eventArgs.Graphics.FillRectangle(brush, eventArgs.Bounds);

        string text = (eventArgs.Index >= 0
            ? comboBox.GetItemText(comboBox.Items[eventArgs.Index])
            : comboBox.Text) ?? string.Empty;
        Rectangle textBounds = Rectangle.Inflate(
            eventArgs.Bounds,
            -8,
            0);
        TextRenderer.DrawText(
            eventArgs.Graphics,
            text,
            comboBox.Font,
            textBounds,
            foreground,
            TextFormatFlags.Left |
            TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPadding);
    }
}

internal enum UiIcon
{
    None,
    Brand,
    Home,
    Work,
    Feeds,
    Tools,
    Personal,
    Settings,
    Plus,
    Grid,
    List,
    Sort,
    ChevronDown,
    More,
    Copy,
    Check,
    Condensed,
    Search,
    Folder,
    Document,
    Code,
    Globe,
    Mail,
    Calendar,
    Clock,
    Bookmark,
    Heart,
    Music,
    Image,
    Video,
    Game,
    Shopping,
    Finance,
    School,
    Travel,
    Health,
    Cloud,
    Database,
    Team,
    Idea
}

internal static class UiIconRenderer
{
    public static void Draw(
        Graphics graphics,
        Rectangle bounds,
        UiIcon icon,
        Color color,
        float strokeWidth = 1.8F)
    {
        if (icon == UiIcon.None || bounds.Width <= 2 || bounds.Height <= 2)
        {
            return;
        }

        GraphicsState state = graphics.Save();

        try
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

            float scale = Math.Min(bounds.Width, bounds.Height) / 24F;
            float offsetX = bounds.Left + (bounds.Width - 24F * scale) / 2F;
            float offsetY = bounds.Top + (bounds.Height - 24F * scale) / 2F;
            graphics.TranslateTransform(offsetX, offsetY);
            graphics.ScaleTransform(scale, scale);

            using var pen = new Pen(color, strokeWidth)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            using var brush = new SolidBrush(color);

            switch (icon)
            {
                case UiIcon.Brand:
                    DrawBrand(graphics, brush);
                    break;
                case UiIcon.Home:
                    DrawHome(graphics, pen);
                    break;
                case UiIcon.Work:
                    DrawWork(graphics, pen);
                    break;
                case UiIcon.Feeds:
                    DrawFeeds(graphics, pen, brush);
                    break;
                case UiIcon.Tools:
                    DrawTools(graphics, pen);
                    break;
                case UiIcon.Personal:
                    DrawStar(graphics, pen);
                    break;
                case UiIcon.Settings:
                    DrawSettings(graphics, pen);
                    break;
                case UiIcon.Plus:
                    graphics.DrawLine(pen, 12, 6, 12, 18);
                    graphics.DrawLine(pen, 6, 12, 18, 12);
                    break;
                case UiIcon.Grid:
                    DrawGrid(graphics, pen);
                    break;
                case UiIcon.List:
                    DrawList(graphics, pen, brush);
                    break;
                case UiIcon.Sort:
                    graphics.DrawLine(pen, 5, 7, 19, 7);
                    graphics.DrawLine(pen, 7, 12, 17, 12);
                    graphics.DrawLine(pen, 9, 17, 15, 17);
                    break;
                case UiIcon.ChevronDown:
                    graphics.DrawLines(
                        pen,
                        [new PointF(7, 9), new PointF(12, 14), new PointF(17, 9)]);
                    break;
                case UiIcon.More:
                    graphics.FillEllipse(brush, 4.5F, 10.5F, 3, 3);
                    graphics.FillEllipse(brush, 10.5F, 10.5F, 3, 3);
                    graphics.FillEllipse(brush, 16.5F, 10.5F, 3, 3);
                    break;
                case UiIcon.Search:
                    graphics.DrawEllipse(pen, 4.5F, 4.5F, 10.5F, 10.5F);
                    graphics.DrawLine(pen, 14.2F, 14.2F, 19.5F, 19.5F);
                    break;
                case UiIcon.Copy:
                    graphics.DrawLines(pen,
                        [new PointF(8, 16), new PointF(5, 16),
                         new PointF(5, 4), new PointF(15, 4), new PointF(15, 7)]);
                    graphics.DrawRectangle(pen, 9, 8, 10, 12);
                    break;
                case UiIcon.Condensed:
                    for (int y = 5; y <= 20; y += 5)
                    {
                        graphics.FillEllipse(brush, 3, y - 1, 2, 2);
                        graphics.DrawLine(pen, 8, y, 21, y);
                    }
                    break;
                case UiIcon.Check:
                    graphics.DrawLines(pen,
                        [new PointF(5, 12), new PointF(10, 17), new PointF(19, 7)]);
                    break;
                case UiIcon.Folder:
                    DrawFolder(graphics, pen);
                    break;
                case UiIcon.Document:
                    DrawDocument(graphics, pen);
                    break;
                case UiIcon.Code:
                    DrawCode(graphics, pen);
                    break;
                case UiIcon.Globe:
                    DrawGlobe(graphics, pen);
                    break;
                case UiIcon.Mail:
                    DrawMail(graphics, pen);
                    break;
                case UiIcon.Calendar:
                    DrawCalendar(graphics, pen);
                    break;
                case UiIcon.Clock:
                    DrawClock(graphics, pen);
                    break;
                case UiIcon.Bookmark:
                    DrawBookmark(graphics, pen);
                    break;
                case UiIcon.Heart:
                    DrawHeart(graphics, pen);
                    break;
                case UiIcon.Music:
                    DrawMusic(graphics, pen);
                    break;
                case UiIcon.Image:
                    DrawImage(graphics, pen);
                    break;
                case UiIcon.Video:
                    DrawVideo(graphics, pen);
                    break;
                case UiIcon.Game:
                    DrawGame(graphics, pen, brush);
                    break;
                case UiIcon.Shopping:
                    DrawShopping(graphics, pen, brush);
                    break;
                case UiIcon.Finance:
                    DrawFinance(graphics, pen);
                    break;
                case UiIcon.School:
                    DrawSchool(graphics, pen);
                    break;
                case UiIcon.Travel:
                    DrawTravel(graphics, pen);
                    break;
                case UiIcon.Health:
                    DrawHealth(graphics, pen);
                    break;
                case UiIcon.Cloud:
                    DrawCloud(graphics, pen);
                    break;
                case UiIcon.Database:
                    DrawDatabase(graphics, pen);
                    break;
                case UiIcon.Team:
                    DrawTeam(graphics, pen);
                    break;
                case UiIcon.Idea:
                    DrawIdea(graphics, pen);
                    break;
            }
        }
        finally
        {
            graphics.Restore(state);
        }
    }

    private static void DrawBrand(Graphics graphics, Brush brush)
    {
        graphics.FillPolygon(
            brush,
            [
                new PointF(12, 2),
                new PointF(16, 8),
                new PointF(22, 12),
                new PointF(16, 16),
                new PointF(12, 22),
                new PointF(8, 16),
                new PointF(2, 12),
                new PointF(8, 8)
            ]);
    }

    private static void DrawHome(Graphics graphics, Pen pen)
    {
        graphics.DrawLines(
            pen,
            [
                new PointF(4, 11),
                new PointF(12, 4),
                new PointF(20, 11)
            ]);
        graphics.DrawLines(
            pen,
            [
                new PointF(6.5F, 10),
                new PointF(6.5F, 19),
                new PointF(17.5F, 19),
                new PointF(17.5F, 10)
            ]);
        graphics.DrawLine(pen, 10, 19, 10, 14);
        graphics.DrawLine(pen, 10, 14, 14, 14);
        graphics.DrawLine(pen, 14, 14, 14, 19);
    }

    private static void DrawWork(Graphics graphics, Pen pen)
    {
        graphics.DrawRectangle(pen, 3.5F, 7, 17, 12);
        graphics.DrawLines(
            pen,
            [
                new PointF(9, 7),
                new PointF(9, 4.5F),
                new PointF(15, 4.5F),
                new PointF(15, 7)
            ]);
        graphics.DrawLine(pen, 3.5F, 12, 20.5F, 12);
        graphics.DrawLine(pen, 10, 12, 14, 12);
    }

    private static void DrawFeeds(Graphics graphics, Pen pen, Brush brush)
    {
        graphics.FillEllipse(brush, 4, 16, 3.5F, 3.5F);
        graphics.DrawArc(pen, 4, 10, 10, 10, 270, 90);
        graphics.DrawArc(pen, 4, 4, 16, 16, 270, 90);
    }

    private static void DrawTools(Graphics graphics, Pen pen)
    {
        graphics.DrawLine(pen, 6, 5, 19, 18);
        graphics.DrawLine(pen, 18, 5, 5, 18);
        graphics.DrawEllipse(pen, 3.5F, 16.5F, 3, 3);
        graphics.DrawEllipse(pen, 16.5F, 16.5F, 3, 3);
        graphics.DrawLine(pen, 4.5F, 4.5F, 8, 8);
        graphics.DrawLine(pen, 15.5F, 4.5F, 12, 8);
    }

    private static void DrawStar(Graphics graphics, Pen pen)
    {
        var points = new PointF[10];

        for (int index = 0; index < points.Length; index++)
        {
            double angle = -Math.PI / 2 + index * Math.PI / 5;
            float radius = index % 2 == 0 ? 8.5F : 3.8F;
            points[index] = new PointF(
                12 + (float)Math.Cos(angle) * radius,
                12 + (float)Math.Sin(angle) * radius);
        }

        graphics.DrawPolygon(pen, points);
    }

    private static void DrawSettings(Graphics graphics, Pen pen)
    {
        graphics.DrawEllipse(pen, 8.5F, 8.5F, 7, 7);
        graphics.DrawEllipse(pen, 5, 5, 14, 14);

        for (int index = 0; index < 8; index++)
        {
            double angle = index * Math.PI / 4;
            var inner = new PointF(
                12 + (float)Math.Cos(angle) * 7,
                12 + (float)Math.Sin(angle) * 7);
            var outer = new PointF(
                12 + (float)Math.Cos(angle) * 9.5F,
                12 + (float)Math.Sin(angle) * 9.5F);
            graphics.DrawLine(pen, inner, outer);
        }
    }

    private static void DrawGrid(Graphics graphics, Pen pen)
    {
        graphics.DrawRectangle(pen, 4, 4, 6, 6);
        graphics.DrawRectangle(pen, 14, 4, 6, 6);
        graphics.DrawRectangle(pen, 4, 14, 6, 6);
        graphics.DrawRectangle(pen, 14, 14, 6, 6);
    }

    private static void DrawList(Graphics graphics, Pen pen, Brush brush)
    {
        foreach (float y in new[] { 6F, 12F, 18F })
        {
            graphics.FillEllipse(brush, 3.5F, y - 1.25F, 2.5F, 2.5F);
            graphics.DrawLine(pen, 9, y, 20, y);
        }
    }

    private static void DrawFolder(Graphics graphics, Pen pen)
    {
        using var path = new GraphicsPath();
        path.AddLines(
        [
            new PointF(3, 7),
            new PointF(3, 19),
            new PointF(21, 19),
            new PointF(21, 8),
            new PointF(12, 8),
            new PointF(10, 5),
            new PointF(3, 5)
        ]);
        path.CloseFigure();
        graphics.DrawPath(pen, path);
    }

    private static void DrawDocument(Graphics graphics, Pen pen)
    {
        using var path = new GraphicsPath();
        path.AddLines(
        [
            new PointF(6, 3.5F),
            new PointF(14.5F, 3.5F),
            new PointF(19, 8),
            new PointF(19, 20.5F),
            new PointF(6, 20.5F)
        ]);
        path.CloseFigure();
        graphics.DrawPath(pen, path);
        graphics.DrawLines(
            pen,
            [new PointF(14.5F, 3.5F), new PointF(14.5F, 8), new PointF(19, 8)]);
        graphics.DrawLine(pen, 9, 12, 16, 12);
        graphics.DrawLine(pen, 9, 16, 16, 16);
    }

    private static void DrawCode(Graphics graphics, Pen pen)
    {
        graphics.DrawLines(
            pen,
            [new PointF(9, 6), new PointF(4, 12), new PointF(9, 18)]);
        graphics.DrawLines(
            pen,
            [new PointF(15, 6), new PointF(20, 12), new PointF(15, 18)]);
        graphics.DrawLine(pen, 13.5F, 4.5F, 10.5F, 19.5F);
    }

    private static void DrawGlobe(Graphics graphics, Pen pen)
    {
        graphics.DrawEllipse(pen, 3.5F, 3.5F, 17, 17);
        graphics.DrawEllipse(pen, 8, 3.5F, 8, 17);
        graphics.DrawLine(pen, 4.5F, 9, 19.5F, 9);
        graphics.DrawLine(pen, 4.5F, 15, 19.5F, 15);
    }

    private static void DrawMail(Graphics graphics, Pen pen)
    {
        graphics.DrawRectangle(pen, 3.5F, 5.5F, 17, 13);
        graphics.DrawLines(
            pen,
            [new PointF(4, 7), new PointF(12, 13), new PointF(20, 7)]);
        graphics.DrawLine(pen, 4, 18, 9.5F, 12);
        graphics.DrawLine(pen, 20, 18, 14.5F, 12);
    }

    private static void DrawCalendar(Graphics graphics, Pen pen)
    {
        graphics.DrawRectangle(pen, 4, 5.5F, 16, 15);
        graphics.DrawLine(pen, 4, 10, 20, 10);
        graphics.DrawLine(pen, 8, 3.5F, 8, 7.5F);
        graphics.DrawLine(pen, 16, 3.5F, 16, 7.5F);
        graphics.DrawLine(pen, 8, 14, 10, 14);
        graphics.DrawLine(pen, 14, 14, 16, 14);
        graphics.DrawLine(pen, 8, 17, 10, 17);
        graphics.DrawLine(pen, 14, 17, 16, 17);
    }

    private static void DrawClock(Graphics graphics, Pen pen)
    {
        graphics.DrawEllipse(pen, 3.5F, 3.5F, 17, 17);
        graphics.DrawLine(pen, 12, 7, 12, 12.5F);
        graphics.DrawLine(pen, 12, 12.5F, 16, 15);
    }

    private static void DrawBookmark(Graphics graphics, Pen pen)
    {
        using var path = new GraphicsPath();
        path.AddLines(
        [
            new PointF(7, 3.5F),
            new PointF(17, 3.5F),
            new PointF(17, 20.5F),
            new PointF(12, 16.5F),
            new PointF(7, 20.5F)
        ]);
        path.CloseFigure();
        graphics.DrawPath(pen, path);
    }

    private static void DrawHeart(Graphics graphics, Pen pen)
    {
        using var path = new GraphicsPath();
        path.StartFigure();
        path.AddBezier(12, 20, 10, 18, 4, 14, 4, 9);
        path.AddBezier(4, 9, 4, 4, 10, 3, 12, 7);
        path.AddBezier(12, 7, 14, 3, 20, 4, 20, 9);
        path.AddBezier(20, 9, 20, 14, 14, 18, 12, 20);
        path.CloseFigure();
        graphics.DrawPath(pen, path);
    }

    private static void DrawMusic(Graphics graphics, Pen pen)
    {
        graphics.DrawLine(pen, 10, 6, 19, 4);
        graphics.DrawLine(pen, 10, 6, 10, 17);
        graphics.DrawLine(pen, 19, 4, 19, 15);
        graphics.DrawLine(pen, 10, 9, 19, 7);
        graphics.DrawEllipse(pen, 5.5F, 15, 4.5F, 4);
        graphics.DrawEllipse(pen, 14.5F, 13, 4.5F, 4);
    }

    private static void DrawImage(Graphics graphics, Pen pen)
    {
        graphics.DrawRectangle(pen, 3.5F, 4.5F, 17, 15);
        graphics.DrawEllipse(pen, 7, 7, 3, 3);
        graphics.DrawLines(
            pen,
            [
                new PointF(5, 18),
                new PointF(10, 13),
                new PointF(13, 16),
                new PointF(16, 12),
                new PointF(20, 17)
            ]);
    }

    private static void DrawVideo(Graphics graphics, Pen pen)
    {
        graphics.DrawRectangle(pen, 3.5F, 5, 17, 14);
        graphics.DrawPolygon(
            pen,
            [new PointF(10, 9), new PointF(16, 12), new PointF(10, 15)]);
    }

    private static void DrawGame(Graphics graphics, Pen pen, Brush brush)
    {
        using var path = new GraphicsPath();
        path.StartFigure();
        path.AddBezier(8, 8, 4, 8, 3, 14, 4, 18);
        path.AddBezier(4, 18, 5, 21, 8, 18, 10, 16);
        path.AddLine(10, 16, 14, 16);
        path.AddBezier(14, 16, 16, 18, 19, 21, 20, 18);
        path.AddBezier(20, 18, 21, 14, 20, 8, 16, 8);
        path.CloseFigure();
        graphics.DrawPath(pen, path);
        graphics.DrawLine(pen, 7, 12, 11, 12);
        graphics.DrawLine(pen, 9, 10, 9, 14);
        graphics.FillEllipse(brush, 15, 10, 2.2F, 2.2F);
        graphics.FillEllipse(brush, 17.5F, 12.5F, 2.2F, 2.2F);
    }

    private static void DrawShopping(Graphics graphics, Pen pen, Brush brush)
    {
        graphics.DrawLines(
            pen,
            [
                new PointF(3, 5),
                new PointF(6, 5),
                new PointF(8, 15.5F),
                new PointF(18, 15.5F),
                new PointF(20, 8),
                new PointF(7, 8)
            ]);
        graphics.DrawLine(pen, 8, 18, 18, 18);
        graphics.FillEllipse(brush, 7.3F, 19, 2.5F, 2.5F);
        graphics.FillEllipse(brush, 16.3F, 19, 2.5F, 2.5F);
    }

    private static void DrawFinance(Graphics graphics, Pen pen)
    {
        graphics.DrawLine(pen, 4, 20, 20, 20);
        graphics.DrawRectangle(pen, 5, 13, 3.5F, 7);
        graphics.DrawRectangle(pen, 10.2F, 9, 3.5F, 11);
        graphics.DrawRectangle(pen, 15.5F, 4, 3.5F, 16);
    }

    private static void DrawSchool(Graphics graphics, Pen pen)
    {
        graphics.DrawPolygon(
            pen,
            [
                new PointF(3, 9),
                new PointF(12, 4.5F),
                new PointF(21, 9),
                new PointF(12, 13.5F)
            ]);
        graphics.DrawLines(
            pen,
            [new PointF(7, 11), new PointF(7, 16), new PointF(12, 19), new PointF(17, 16), new PointF(17, 11)]);
        graphics.DrawLine(pen, 21, 9, 21, 16);
    }

    private static void DrawTravel(Graphics graphics, Pen pen)
    {
        graphics.DrawLines(
            pen,
            [
                new PointF(3, 13),
                new PointF(10, 11),
                new PointF(10, 5),
                new PointF(12, 3.5F),
                new PointF(14, 11),
                new PointF(20, 13),
                new PointF(20, 15),
                new PointF(14, 14),
                new PointF(14, 18),
                new PointF(17, 20),
                new PointF(12, 19),
                new PointF(7, 20),
                new PointF(10, 18),
                new PointF(10, 14),
                new PointF(3, 15)
            ]);
    }

    private static void DrawHealth(Graphics graphics, Pen pen)
    {
        graphics.DrawRectangle(pen, 5, 5, 14, 14);
        graphics.DrawLine(pen, 12, 8, 12, 16);
        graphics.DrawLine(pen, 8, 12, 16, 12);
    }

    private static void DrawCloud(Graphics graphics, Pen pen)
    {
        using var path = new GraphicsPath();
        path.StartFigure();
        path.AddBezier(7, 19, 3, 19, 2.5F, 15, 5, 12.5F);
        path.AddBezier(5, 12.5F, 5, 8, 9, 6, 12, 8);
        path.AddBezier(12, 8, 15, 5, 20, 7, 19.5F, 12);
        path.AddBezier(19.5F, 12, 23, 13, 22, 19, 18, 19);
        path.CloseFigure();
        graphics.DrawPath(pen, path);
    }

    private static void DrawDatabase(Graphics graphics, Pen pen)
    {
        graphics.DrawEllipse(pen, 5, 3.5F, 14, 5);
        graphics.DrawArc(pen, 5, 8, 14, 5, 0, 180);
        graphics.DrawArc(pen, 5, 13, 14, 5, 0, 180);
        graphics.DrawArc(pen, 5, 16, 14, 5, 0, 180);
        graphics.DrawLine(pen, 5, 6, 5, 18.5F);
        graphics.DrawLine(pen, 19, 6, 19, 18.5F);
    }

    private static void DrawTeam(Graphics graphics, Pen pen)
    {
        graphics.DrawEllipse(pen, 8.5F, 4, 7, 7);
        graphics.DrawArc(pen, 6, 11, 12, 10, 190, 160);
        graphics.DrawEllipse(pen, 3, 7, 5, 5);
        graphics.DrawEllipse(pen, 16, 7, 5, 5);
        graphics.DrawArc(pen, 2, 12, 7, 7, 190, 130);
        graphics.DrawArc(pen, 15, 12, 7, 7, 220, 130);
    }

    private static void DrawIdea(Graphics graphics, Pen pen)
    {
        graphics.DrawArc(pen, 5.5F, 3, 13, 14, 200, 140);
        graphics.DrawLines(
            pen,
            [new PointF(7.5F, 13), new PointF(9.5F, 17), new PointF(14.5F, 17), new PointF(16.5F, 13)]);
        graphics.DrawLine(pen, 9.5F, 20, 14.5F, 20);
        graphics.DrawLine(pen, 10, 17, 10, 20);
        graphics.DrawLine(pen, 14, 17, 14, 20);
    }
}

internal sealed class UiIconControl : Control
{
    private UiIcon _icon;
    private Color _iconColor = Color.Empty;

    [DefaultValue(UiIcon.None)]
    internal UiIcon Icon
    {
        get => _icon;
        set
        {
            _icon = value;
            Invalidate();
        }
    }

    [DefaultValue(typeof(Color), "24, 32, 48")]
    internal Color IconColor
    {
        get => _iconColor == Color.Empty ? UiTheme.For(this).Text : _iconColor;
        set
        {
            _iconColor = value;
            Invalidate();
        }
    }

    public UiIconControl()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        TabStop = false;
    }

    protected override void OnPaint(PaintEventArgs eventArgs)
    {
        base.OnPaint(eventArgs);
        UiIconRenderer.Draw(
            eventArgs.Graphics,
            ClientRectangle,
            Icon,
            IconColor);
    }
}

internal sealed class PillLabel : Control
{
    private Color _fillColor = Color.Empty;
    private Color _borderColor = Color.Empty;
    private int _cornerRadius = 9;

    [DefaultValue(typeof(Color), "249, 250, 252")]
    internal Color FillColor
    {
        get => _fillColor == Color.Empty ? UiTheme.For(this).SurfaceMuted : _fillColor;
        set
        {
            _fillColor = value;
            Invalidate();
        }
    }

    [DefaultValue(typeof(Color), "227, 232, 240")]
    internal Color BorderColor
    {
        get => _borderColor == Color.Empty ? UiTheme.For(this).Border : _borderColor;
        set
        {
            _borderColor = value;
            Invalidate();
        }
    }

    [DefaultValue(9)]
    internal int CornerRadius
    {
        get => _cornerRadius;
        set
        {
            _cornerRadius = Math.Max(0, value);
            Invalidate();
        }
    }

    public PillLabel()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        ForeColor = UiTheme.For(this).TextMuted;
        Font = UiTheme.CreateFont(8.5F, FontStyle.Bold);
        TabStop = false;
    }

    protected override void OnPaint(PaintEventArgs eventArgs)
    {
        RoundedDrawing.PaintParentBackground(this, eventArgs.Graphics);
        Rectangle bounds = RoundedDrawing.GetInnerBounds(ClientRectangle);
        eventArgs.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

        using GraphicsPath path = RoundedDrawing.CreatePath(bounds, CornerRadius);
        using var brush = new SolidBrush(FillColor);
        using var pen = new Pen(BorderColor);
        eventArgs.Graphics.FillPath(brush, path);

        if (BorderColor != Color.Transparent)
        {
            eventArgs.Graphics.DrawPath(pen, path);
        }

        TextRenderer.DrawText(
            eventArgs.Graphics,
            Text,
            Font,
            bounds,
            ForeColor,
            TextFormatFlags.HorizontalCenter |
            TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPadding);
    }
}

internal sealed class GroupIndicator : Control
{
    private Color _accentColor = Color.Empty;

    [DefaultValue(typeof(Color), "72, 101, 244")]
    internal Color AccentColor
    {
        get => _accentColor == Color.Empty ? UiTheme.For(this).Accent : _accentColor;
        set
        {
            _accentColor = value;
            Invalidate();
        }
    }

    public GroupIndicator()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        ForeColor = UiTheme.For(this).TextMuted;
        Font = UiTheme.CreateFont(8.3F);
        TabStop = false;
    }

    protected override void OnPaint(PaintEventArgs eventArgs)
    {
        base.OnPaint(eventArgs);
        eventArgs.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

        int dotSize = Math.Clamp(Height / 4, 6, 8);
        int dotTop = (Height - dotSize) / 2;
        using var brush = new SolidBrush(AccentColor);
        eventArgs.Graphics.FillEllipse(
            brush,
            1,
            dotTop,
            dotSize,
            dotSize);

        TextRenderer.DrawText(
            eventArgs.Graphics,
            Text,
            Font,
            new Rectangle(
                dotSize + 8,
                0,
                Math.Max(1, Width - dotSize - 8),
                Height),
            ForeColor,
            TextFormatFlags.Left |
            TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPadding);
    }
}

internal sealed class NavigationButton : Button
{
    private bool _mouseOver;
    private bool _mouseDown;
    private bool _selected;
    private UiIcon _icon;

    [DefaultValue(false)]
    internal bool IsSelected
    {
        get => _selected;
        set
        {
            _selected = value;
            Invalidate();
        }
    }

    [DefaultValue(UiIcon.None)]
    internal UiIcon Icon
    {
        get => _icon;
        set
        {
            _icon = value;
            Invalidate();
        }
    }

    public NavigationButton()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);

        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = UiTheme.For(this).Sidebar;
        ForeColor = UiTheme.For(this).SidebarText;
        Font = UiTheme.CreateFont(9.5F, FontStyle.Bold);
        Cursor = Cursors.Hand;
        TextAlign = ContentAlignment.MiddleLeft;
        TabStop = true;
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
        _mouseDown = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs eventArgs)
    {
        base.OnMouseDown(eventArgs);
        _mouseDown = eventArgs.Button == MouseButtons.Left;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs eventArgs)
    {
        base.OnMouseUp(eventArgs);
        _mouseDown = false;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs eventArgs)
    {
        eventArgs.Graphics.Clear(UiTheme.For(this).Sidebar);
        eventArgs.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

        Rectangle bounds = RoundedDrawing.GetInnerBounds(
            Rectangle.Inflate(ClientRectangle, -2, -1));
        Color fill = IsSelected
            ? UiTheme.For(this).SidebarSelected
            : _mouseDown
                ? UiTheme.For(this).SidebarSelected
                : _mouseOver
                    ? UiTheme.For(this).SidebarHover
                    : UiTheme.For(this).Sidebar;

        using GraphicsPath path = RoundedDrawing.CreatePath(bounds, 9);
        using var fillBrush = new SolidBrush(fill);
        eventArgs.Graphics.FillPath(fillBrush, path);

        if (IsSelected)
        {
            var accentBounds = new Rectangle(bounds.Left, bounds.Top + 10, 3, bounds.Height - 20);
            using GraphicsPath accentPath = RoundedDrawing.CreatePath(accentBounds, 2);
            using var accentBrush = new SolidBrush(UiTheme.For(this).SidebarAccent);
            eventArgs.Graphics.FillPath(accentBrush, accentPath);
        }

        Color contentColor = UiTheme.For(this).SidebarText;
        UiIconRenderer.Draw(
            eventArgs.Graphics,
            new Rectangle(bounds.Left + 15, bounds.Top + (bounds.Height - 20) / 2, 20, 20),
            Icon,
            contentColor,
            1.65F);

        TextRenderer.DrawText(
            eventArgs.Graphics,
            Text,
            Font,
            new Rectangle(bounds.Left + 47, bounds.Top, bounds.Width - 58, bounds.Height),
            contentColor,
            TextFormatFlags.Left |
            TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPadding);

        if (Focused && ShowFocusCues)
        {
            using var focusPen = new Pen(UiTheme.For(this).SidebarAccent)
            {
                DashStyle = DashStyle.Dot
            };
            eventArgs.Graphics.DrawPath(focusPen, path);
        }
    }
}

internal sealed class FieldSurface : RoundedPanel
{
    private readonly Control _content;

    public FieldSurface(Control content)
    {
        _content = content;
        Dock = DockStyle.Fill;
        BackColor = UiTheme.For(this).Surface;
        BorderColor = UiTheme.For(this).Border;
        BorderWidth = 1;
        CornerRadius = 9;
        Padding = content is ComboBox
            ? new Padding(8, 4, 5, 3)
            : new Padding(11, 9, 11, 7);
        Margin = Padding.Empty;

        content.Dock = DockStyle.Fill;
        content.Margin = Padding.Empty;
        content.BackColor = UiTheme.For(this).Surface;
        content.ForeColor = UiTheme.For(this).Text;

        if (content is TextBox textBox)
        {
            textBox.BorderStyle = BorderStyle.None;
        }
        else if (content is ComboBox comboBox)
        {
            comboBox.FlatStyle = FlatStyle.Flat;
        }

        content.Enter += (_, _) => SetFocused(true);
        content.Leave += (_, _) => SetFocused(false);
        Controls.Add(content);
    }

    internal Control Content => _content;

    private void SetFocused(bool focused)
    {
        BorderColor = focused ? UiTheme.For(this).Accent : UiTheme.For(this).Border;
        BorderWidth = focused ? 2 : 1;
        Invalidate();
    }
}

internal sealed class SleekMenuRenderer : ToolStripProfessionalRenderer
{
    private readonly Func<ModulePalette> _palette;
    public SleekMenuRenderer(Func<ModulePalette> palette)
        : base(new SleekMenuColorTable(palette))
    {
        _palette = palette;
        RoundedEdges = true;
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    { e.ArrowColor = _palette().Text; base.OnRenderArrow(e); }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    { if (!e.Item.Enabled) e.TextColor = _palette().TextMuted; base.OnRenderItemText(e); }

    protected override void OnRenderMenuItemBackground(
        ToolStripItemRenderEventArgs eventArgs)
    {
        Rectangle bounds = new(
            2,
            1,
            Math.Max(1, eventArgs.Item.Width - 4),
            Math.Max(1, eventArgs.Item.Height - 2));
        Color color = eventArgs.Item.Selected
            ? _palette().AccentSoft
            : _palette().Surface;

        using GraphicsPath path = RoundedDrawing.CreatePath(bounds, 6);
        using var brush = new SolidBrush(color);
        eventArgs.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        eventArgs.Graphics.FillPath(brush, path);
    }

    protected override void OnRenderSeparator(
        ToolStripSeparatorRenderEventArgs eventArgs)
    {
        int y = eventArgs.Item.Height / 2;
        using var pen = new Pen(_palette().Border);
        eventArgs.Graphics.DrawLine(
            pen,
            eventArgs.Item.ContentRectangle.Left + 4,
            y,
            eventArgs.Item.ContentRectangle.Right - 4,
            y);
    }
}

internal sealed class SleekMenuColorTable(Func<ModulePalette> palette) : ProfessionalColorTable
{
    private readonly Func<ModulePalette> _palette = palette;
    public override Color ToolStripDropDownBackground => _palette().Surface;
    public override Color ImageMarginGradientBegin => _palette().Surface;
    public override Color ImageMarginGradientMiddle => _palette().Surface;
    public override Color ImageMarginGradientEnd => _palette().Surface;
    public override Color MenuBorder => _palette().BorderStrong;
    public override Color CheckBackground => _palette().AccentSoft;
    public override Color CheckSelectedBackground => _palette().AccentSoft;
    public override Color CheckPressedBackground => _palette().AccentSoft;
    public override Color MenuItemBorder => Color.Transparent;
    public override Color MenuItemSelected => _palette().AccentSoft;
    public override Color MenuItemSelectedGradientBegin => _palette().AccentSoft;
    public override Color MenuItemSelectedGradientEnd => _palette().AccentSoft;
    public override Color SeparatorDark => _palette().Border;
    public override Color SeparatorLight => _palette().Border;
}
