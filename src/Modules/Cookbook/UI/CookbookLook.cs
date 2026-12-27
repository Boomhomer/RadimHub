using System.Runtime.InteropServices;
using RadimHub.Controls;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.Cookbook.UI;

/// <summary>A control of the module that takes its colours from the module's look; it applies them to its children itself.</summary>
internal interface ICookbookSurface { void ApplyLook(CookbookLook look); }

/// <summary>Colours of the module in one theme; high contrast takes the colours of the system.</summary>
internal sealed record CookbookLook(bool Dark)
{
    public static bool Contrast => SystemInformation.HighContrast;
    public ControlTokens Tokens { get; } = Contrast
        ? new(SystemColors.Window, SystemColors.Window, SystemColors.Window, SystemColors.WindowText, SystemColors.WindowText, SystemColors.WindowText, SystemColors.WindowText)
        : ControlTokens.For(Dark);
    public Color Accent { get; } = Contrast ? SystemColors.Highlight : ModuleIdentity.For(CookbookModule.Id).AccentFor(Dark);
    /// <summary>Accented text, readable on every surface of the module.</summary>
    public Color Ink { get; } = Contrast ? SystemColors.WindowText : ModuleIdentity.For(CookbookModule.Id).Ink(Dark);
    /// <summary>The bright accent of the dark theme needs dark text.</summary>
    public Color OnAccent { get; } = Contrast ? SystemColors.HighlightText : Dark ? ControlTokens.Dark.Canvas : Color.White;
    /// <summary>A quiet accented surface: a tip, a badge.</summary>
    public Color Tint { get; } = Contrast ? SystemColors.Window : Mix(ControlTokens.For(Dark).Panel, ModuleIdentity.For(CookbookModule.Id).AccentFor(Dark), Dark ? 16 : 10);

    public static Color Mix(Color a, Color b, int percent) => Color.FromArgb(
        (a.R * (100 - percent) + b.R * percent) / 100, (a.G * (100 - percent) + b.G * percent) / 100, (a.B * (100 - percent) + b.B * percent) / 100);

    /// <summary>The colour of a collection icon on the surfaces of the module.</summary>
    public Color CollectionColor(string key) => Contrast ? SystemColors.WindowText : Color.FromArgb(255, Color.FromArgb((key, Dark) switch
    {
        ("orange", false) => 0xB45309, ("orange", true) => 0xF5A45C, ("brown", false) => 0x7C4A21, ("brown", true) => 0xD3A47C,
        ("teal", false) => 0x0E7C74, ("teal", true) => 0x4FD1C5, ("blue", false) => 0x1D5FBF, ("blue", true) => 0x7DB4FF,
        ("purple", false) => 0x6D3FC0, ("purple", true) => 0xC0A0FF, ("red", false) => 0xB42318, ("red", true) => 0xFF9A8F,
        ("yellow", false) => 0x8A6500, ("yellow", true) => 0xF0CF45, ("gray", false) => 0x52617C, ("gray", true) => 0xAFBBD3,
        (_, false) => 0x1B7F36, _ => 0x5FD787
    }));

    /// <summary>Applies the look to a control and its children; a module surface handles its own children.</summary>
    public void Apply(Control control)
    {
        if (control is ICookbookSurface surface) { surface.ApplyLook(this); return; }
        switch (control)
        {
            case FluentButton button:
                button.BackColor = button.Primary ? Accent : Tokens.Raised;
                button.ForeColor = button.Primary ? OnAccent : Tokens.Text;
                break;
            case FluentTextBox or FluentComboBox:
                control.BackColor = Tokens.Raised;
                control.ForeColor = Tokens.Text;
                if (control is FluentComboBox combo) Prepare(combo);
                break;
            case CheckBox:
                control.BackColor = control.Parent?.BackColor ?? Tokens.Panel;
                control.ForeColor = Tokens.Text;
                break;
        }
        if (control is IAccentControl accented) accented.Accent = Accent;
        control.Invalidate();
        foreach (Control child in control.Controls) Apply(child);
    }

    /// <summary>
    /// The native combo box takes its height from its items and adds a frame of 6 pixels, so the default items make it higher
    /// than the other inputs and its lower edge is cut.
    /// </summary>
    private static void Prepare(FluentComboBox combo)
    {
        int item = combo.LogicalToDeviceUnits(ControlTokens.Height) - 6;
        if (combo.ItemHeight != item) combo.ItemHeight = item;
        combo.SelectedIndexChanged -= Repaint;
        combo.SelectedIndexChanged += Repaint;
    }

    // The native list paints a new choice over the drawn field, so the field is painted again.
    private static void Repaint(object? sender, EventArgs e) => ((Control)sender!).Invalidate();

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern int SetWindowTheme(nint window, string? app, string? id);

    [DllImport("user32.dll")] private static extern bool ShowScrollBar(nint window, int bar, bool show);

    /// <summary>
    /// The look of a page that scrolls only up and down. Windows turns on its horizontal bar with the change of the theme although
    /// nothing is wider than the page, so it is hidden again.
    /// </summary>
    public void VerticalPage(ScrollableControl page)
    {
        PanelScroll.ApplyTheme(page, Dark);
        if (page.IsHandleCreated && !page.HorizontalScroll.Visible) ShowScrollBar(page.Handle, 0, false);
    }

    public void ScrollBars(Control control)
    {
        if (control.IsHandleCreated) _ = SetWindowTheme(control.Handle, Contrast ? null : Dark ? "DarkMode_Explorer" : "Explorer", null);
    }

    /// <summary>An icon of the shared catalogue in one colour.</summary>
    public void Icon(Graphics g, string id, RectangleF box, Color ink, Color surface) =>
        CatalogIconRenderer.Draw(g, id, box, new CatalogIconStyle(ink, surface, Dark) { Tint = ink, Mono = Contrast });
}

internal static class Czech
{
    public static string Servings(int n) => Count(n, "porce", "porce", "porcí");
    public static string Recipes(int n) => Count(n, "recept", "recepty", "receptů");
    public static string Foods(int n) => Count(n, "surovina", "suroviny", "surovin");
    public static string Steps(int n) => Count(n, "krok", "kroky", "kroků");
    public static string Minutes(int minutes) => minutes < 60 ? minutes + " min" : minutes % 60 == 0 ? minutes / 60 + " h" : $"{minutes / 60} h {minutes % 60} min";
    private static string Count(int n, string one, string few, string many) => $"{n} {(n == 1 ? one : n is >= 2 and <= 4 ? few : many)}";
}
