using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using RadimHub.Controls;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.ArchiveTool.UI;

/// <summary>Meaning of a text or a state; the look gives it a colour.</summary>
internal enum Tone { Text, Muted, Accent, Done, Warning, Error }

/// <summary>Colours of the module in one theme; high contrast takes the colours of the system.</summary>
internal sealed record ArchiveLook(bool Dark)
{
    internal static bool? ContrastForTests { get; set; }
    public static bool Contrast => ContrastForTests ?? SystemInformation.HighContrast;
    public ControlTokens Tokens { get; } = Contrast
        ? new(SystemColors.Window, SystemColors.Window, SystemColors.Window, SystemColors.WindowText, SystemColors.WindowText, SystemColors.WindowText, SystemColors.WindowText)
        : ControlTokens.For(Dark);
    public Color Accent { get; } = Contrast ? SystemColors.Highlight : ModuleIdentity.For(ArchiveToolModule.Id).AccentFor(Dark);
    /// <summary>The ink of the module artwork, readable on the panel and on the canvas.</summary>
    public Color Ink { get; } = Contrast ? SystemColors.WindowText : ModuleIdentity.For(ArchiveToolModule.Id).Ink(Dark);
    /// <summary>The bright accent of the dark theme needs dark text.</summary>
    public Color OnAccent { get; } = Contrast ? SystemColors.HighlightText : Dark ? ControlTokens.Dark.Canvas : Color.White;

    public Color Of(Tone tone) => Contrast ? SystemColors.WindowText : tone switch
    {
        Tone.Muted => Tokens.Muted,
        Tone.Accent => Ink,
        Tone.Done => Dark ? Color.FromArgb(0x5B, 0xC9, 0x7F) : Color.FromArgb(0x1B, 0x7A, 0x37),
        Tone.Warning => Dark ? Color.FromArgb(0xF2, 0xB1, 0x4C) : Color.FromArgb(0x9A, 0x4A, 0x05),
        // The error colour of the shared tokens is meant for lines; text on a dark surface needs a lighter one.
        Tone.Error => Dark ? Color.FromArgb(0xFF, 0x7B, 0x7B) : Tokens.Error,
        _ => Tokens.Text
    };

    public void Apply(FluentButton button)
    {
        button.Accent = Accent;
        button.BackColor = button.Primary ? Accent : Tokens.Raised;
        button.ForeColor = button.Primary ? OnAccent : Tokens.Text;
        button.Invalidate();
    }

    public void Apply(FluentTextBox box)
    {
        box.Accent = Accent;
        box.BackColor = Tokens.Raised;
        box.ForeColor = Tokens.Text;
    }

    public void Apply(FluentComboBox box)
    {
        box.Accent = Accent;
        box.BackColor = Tokens.Raised;
        box.ForeColor = Tokens.Text;
    }

    public void Apply(ContextMenuStrip menu)
    {
        if (Contrast) { menu.RenderMode = ToolStripRenderMode.System; menu.ForeColor = SystemColors.MenuText; return; }
        menu.Renderer = new MenuRenderer(this);
        menu.ForeColor = Tokens.Text;
    }

    public static Color Mix(Color a, Color b, int percent) => Color.FromArgb(
        (a.R * (100 - percent) + b.R * percent) / 100, (a.G * (100 - percent) + b.G * percent) / 100, (a.B * (100 - percent) + b.B * percent) / 100);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern int SetWindowTheme(nint window, string? app, string? id);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

    public void ScrollBars(Control control)
    {
        if (control.IsHandleCreated) _ = SetWindowTheme(control.Handle, Contrast ? null : Dark ? "DarkMode_Explorer" : "Explorer", null);
    }

    /// <summary>Keeps the title bar of a dialog in the theme; showing a modal dialog sets it back to light, so it is set again.</summary>
    public void TitleBar(Form form)
    {
        void Set(object? sender, EventArgs e)
        {
            int dark = Dark && !Contrast ? 1 : 0;
            _ = DwmSetWindowAttribute(form.Handle, 20, ref dark, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
        }
        form.HandleCreated += Set;
        form.Load += Set;
        form.Shown += Set;
    }

    private sealed class MenuRenderer(ArchiveLook look) : ToolStripProfessionalRenderer(new MenuColors(look))
    {
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? look.Tokens.Text : Mix(look.Tokens.Raised, look.Tokens.Muted, 60);
            base.OnRenderItemText(e);
        }
    }

    private sealed class MenuColors(ArchiveLook look) : ProfessionalColorTable
    {
        private readonly Color _hover = Mix(look.Tokens.Raised, look.Accent, 25);
        public override Color ToolStripDropDownBackground => look.Tokens.Raised;
        public override Color ImageMarginGradientBegin => look.Tokens.Raised;
        public override Color ImageMarginGradientMiddle => look.Tokens.Raised;
        public override Color ImageMarginGradientEnd => look.Tokens.Raised;
        public override Color MenuBorder => look.Tokens.Border;
        public override Color MenuItemBorder => _hover;
        public override Color MenuItemSelected => _hover;
        public override Color MenuItemSelectedGradientBegin => _hover;
        public override Color MenuItemSelectedGradientEnd => _hover;
    }
}

/// <summary>Icons of the module on the 16-unit grid (docs/SINGULARITY_ARTWORK.md), drawn with the line of the artwork.</summary>
internal static class ArchiveIcons
{
    public const string Compress = "M8 1.5v4.2M5.8 3.5 8 5.7l2.2-2.2M8 14.5v-4.2M5.8 12.5 8 10.3l2.2 2.2M2.5 8h11";
    public const string Extract = "M2.5 8.5h11v5a1 1 0 0 1-1 1h-9a1 1 0 0 1-1-1zM6.5 11.5h3M8 6V1.5M5.8 3.7 8 1.5l2.2 2.2";
    public const string Browse = "M2 3h7.5M2 6.5h5M2 10h3.5M10.75 7.5a2.75 2.75 0 1 0 0 5.5a2.75 2.75 0 1 0 0-5.5zM12.8 12.8l1.7 1.7";
    public const string Verify = "M8 1.5l5.5 2v4.2c0 3.2-2.3 5.6-5.5 6.8-3.2-1.2-5.5-3.6-5.5-6.8V3.5zM5.6 8.1l1.7 1.7 3.2-3.4";
    public const string AddFiles = "M8.5 14.5h-5v-13h5l3 3v4M8.5 1.5v3h3M12 10.5v4M10 12.5h4";
    public const string AddFolder = "M8 13.5H2.5a1 1 0 0 1-1-1V3a1 1 0 0 1 1-1H6l1.5 2h6a1 1 0 0 1 1 1v3M12 10v4.5M9.75 12.25h4.5";
    public const string AddArchives = "M2 2.5h9v3H2zM2.75 5.5v6.5a1 1 0 0 0 1 1H8M5.5 8.5h2M12 9.5v5M9.5 12h5";
    public const string Remove = "M3.5 8h9";
    public const string Clear = "M2 3.5h9M2 7h6.5M2 10.5h4M10 9.5l4.5 4.5M14.5 9.5 10 14";
    public const string Cancel = "M8 1.75a6.25 6.25 0 1 0 0 12.5a6.25 6.25 0 1 0 0-12.5zM6 6h4v4H6z";
    public const string OpenFolder = "M1.5 12.5V3a1 1 0 0 1 1-1H6l1.5 2h5a1 1 0 0 1 1 1v2M1.5 12.5l2.2-5h11l-2.2 5z";
    public const string Settings = "M2 4h5.5M10.5 4h3.5M2 12h2.5M7.5 12h6.5M9 2.5a1.5 1.5 0 1 0 0 3a1.5 1.5 0 1 0 0-3zM6 10.5a1.5 1.5 0 1 0 0 3a1.5 1.5 0 1 0 0-3z";
    public const string Recover = "M13.5 8A5.5 5.5 0 1 1 11.9 4.1M13.5 1.8v3.4h-3.4M6 8.2l1.5 1.5 2.7-3";
    public const string Folder = "M1.5 12.5V3.5a1 1 0 0 1 1-1H6l1.5 2h6a1 1 0 0 1 1 1v7a1 1 0 0 1-1 1h-11a1 1 0 0 1-1-1z";
    public const string File = "M3.5 1.5h6l3 3v10h-9zM9.5 1.5v3h3";
    public const string Archive = "M2 2.5h12v3H2zM3 5.5v7a1 1 0 0 0 1 1h8a1 1 0 0 0 1-1v-7M6.5 8.5h3";
    public const string Drop = "M8 2v7M5 6.2 8 9.2l3-3M2.5 10.5v3h11v-3";
    public const string Up = "M8 13V3M4 7l4-4 4 4";
    public const string Chevron = "M4 6l4 4 4-4";
    public const string More = "M2.7 8h1.2M7.4 8h1.2M12.1 8h1.2";

    private const string Badge = "M8 1.4a6.6 6.6 0 1 0 0 13.2a6.6 6.6 0 1 0 0-13.2z";
    /// <summary>States: a badge with a sign; the sign makes the state readable without its colour.</summary>
    public const string Done = "*M5 8.3l2 2 4-4.3";
    public const string Failed = "*M5.6 5.6l4.8 4.8M10.4 5.6l-4.8 4.8";
    public const string Attention = "*M8 4.6v4.2M8 11.1v.4";
    public const string Cancelled = "-M4.2 11.8l7.6-7.6";
    public const string Unverified = "-M8 7.8v.4";
    public const string Partial = "-M8 4.5v7M9.6 5v6M11 6.2v3.6";

    /// <param name="paper">The surface under the icon; the sign of a filled badge takes it.</param>
    public static void Draw(Graphics g, string icon, RectangleF box, Color ink, Color paper)
    {
        var state = g.Save();
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            float unit = Math.Min(box.Width, box.Height) / 16f;
            using var matrix = new Matrix(unit, 0, 0, unit, box.X + (box.Width - 16 * unit) / 2, box.Y + (box.Height - 16 * unit) / 2);
            if (icon[0] is '*' or '-')
            {
                Stroke(Badge, ink, icon[0] == '*');
                Stroke(icon[1..], icon[0] == '*' ? paper : ink, false);
            }
            else Stroke(icon, ink, false);

            void Stroke(string data, Color color, bool fill)
            {
                using var path = CatalogIconRenderer.CreatePath(data);
                path.Transform(matrix);
                if (fill) { using var brush = new SolidBrush(color); g.FillPath(brush, path); }
                using var pen = new Pen(color, 1.5f * unit) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                g.DrawPath(pen, path);
            }
        }
        finally { g.Restore(state); }
    }
}

/// <summary>Czech counts used by the pages.</summary>
internal static class Czech
{
    public static string Count(int n, string one, string few, string many) => $"{n:N0} {Form(n, one, few, many)}";
    public static string Form(int n, string one, string few, string many) => n == 1 ? one : n is >= 2 and <= 4 ? few : many;
    public static string Inputs(int n) => Count(n, "vstup", "vstupy", "vstupů");
    /// <summary>„z 1 vstupu“, „ze 3 vstupů“</summary>
    public static string FromInputs(int n) => $"{From(n)} {(n == 1 ? "vstupu" : "vstupů")}";
    public static string Archives(int n) => Count(n, "archiv", "archivy", "archivů");
    public static string Items(int n) => Count(n, "položka", "položky", "položek");
    public static string From(int n) => $"{(n is 2 or 3 or 4 or 6 or 7 ? "ze" : "z")} {n:N0}";
}
