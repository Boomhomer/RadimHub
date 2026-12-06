using RadimHub.Contracts;

namespace RadimHub.Shell.UI;

public sealed class HubHeader : UserControl
{
    public HubButton HomeButton { get; } = new() { Name = "HomeButton", Text = "Domů", Icon = HubIcon.Back, AccessibleName = "Domů – výběr modulů" };
    public HubIconButton SettingsButton { get; } = new(HubIcon.Settings, "Nastavení RadimNexusu") { Name = "ShellSettings" };
    public HubIconButton AboutButton { get; } = new(HubIcon.Info, "O aplikaci " + BrandingAssets.ProductName) { Name = "ShellAbout" };
    private readonly Label _module = new() { AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label _version = new() { AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolTip _tips = new();
    private readonly Font _headingFont = new("Segoe UI", 10.5f, FontStyle.Bold);
    private readonly LogoCache _logo = new();
    private ShellPalette _palette = ShellPalette.For(HubTheme.Dark);
    private bool _inModule;
    /// <summary>Logical (96 DPI) height of the horizontal logo on the home header.</summary>
    internal const int LogoHeight = 28;
    public HubHeader()
    {
        Dock = DockStyle.Fill; DoubleBuffered = true; TabStop = false;
        Controls.AddRange([HomeButton, _module, _version, SettingsButton, AboutButton]);
        _module.Font = _headingFont;
        HomeButton.TabIndex = 0; SettingsButton.TabIndex = 1; AboutButton.TabIndex = 2;
        AccessibleName = BrandingAssets.ProductName;
        _tips.SetToolTip(HomeButton, "Zpět na výběr modulů");
        _tips.SetToolTip(SettingsButton, SettingsButton.AccessibleName); _tips.SetToolTip(AboutButton, AboutButton.AccessibleName);
    }
    /// <summary>Device bounds of the home logo; empty while a module or the settings are shown.</summary>
    internal Rectangle LogoBounds
    {
        get
        {
            if (_inModule) return Rectangle.Empty;
            float s = DeviceDpi / 96f;
            int height = (int)Math.Round(LogoHeight * s);
            return new((int)Math.Round(22 * s), (Height - height) / 2, _logo.WidthFor(height, _palette.IsDark), height);
        }
    }
    public void ShowModule(ModuleInfo? module)
    {
        _inModule = module is not null;
        HomeButton.Visible = _inModule;
        _module.Visible = _version.Visible = _inModule;
        _module.Text = module?.Name ?? ""; _version.Text = module is null ? "" : "v" + module.Version;
        _tips.SetToolTip(_module, _module.Text); _tips.SetToolTip(_version, _version.Text);
        AccessibleName = module is null ? BrandingAssets.ProductName : module.Name + ", verze " + module.Version;
        PerformLayout(); Invalidate();
    }
    internal void ShowSettings()
    {
        _inModule = true;
        HomeButton.Visible = _module.Visible = true;
        _version.Visible = false;
        _module.Text = AccessibleName = "Nastavení";
        _tips.SetToolTip(_module, _module.Text);
        PerformLayout();
        Invalidate();
    }
    public void ApplyPalette(ShellPalette palette)
    {
        _palette = palette; BackColor = palette.Chrome;
        foreach (HubButton button in Controls.OfType<HubButton>()) { button.BackColor = BackColor; button.Palette = palette; }
        _module.ForeColor = palette.Text; _version.ForeColor = palette.Muted;
        foreach (Label label in Controls.OfType<Label>()) label.BackColor = BackColor;
        Invalidate();
    }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        float s = DeviceDpi / 96f;
        int Px(int n) => (int)Math.Round(n * s);
        int middle = (Height - Px(36)) / 2;
        HomeButton.SetBounds(Px(18), middle, Px(104), Px(36));
        AboutButton.SetBounds(Width - Px(54), middle, Px(36), Px(36));
        SettingsButton.SetBounds(Width - Px(96), middle, Px(36), Px(36));
        int nameWidth = Math.Min(TextRenderer.MeasureText(_module.Text, _module.Font).Width + Px(4),
            Math.Max(Px(100), Width - Px(344)));
        _module.SetBounds(Px(150), 0, nameWidth, Height);
        _version.SetBounds(_module.Right + Px(12), 0, Math.Max(0, SettingsButton.Left - _module.Right - Px(28)), Height);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        float s = DeviceDpi / 96f;
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var line = new Pen(_palette.Border);
        e.Graphics.DrawLine(line, 0, Height - 1, Width, Height - 1);
        if (_inModule) { e.Graphics.DrawLine(line, 134 * s, 18 * s, 134 * s, Height - 18 * s); return; }
        Rectangle logo = LogoBounds;
        // Never draw the logo under the settings and about buttons on a very narrow window.
        if (logo.Right <= SettingsButton.Left - (int)(8 * s))
            e.Graphics.DrawImageUnscaled(_logo.Get(logo.Height, _palette.IsDark), logo.Location);
    }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); PerformLayout(); Invalidate(); }
    protected override void Dispose(bool disposing)
    { if (disposing) { _tips.Dispose(); _headingFont.Dispose(); _logo.Dispose(); } base.Dispose(disposing); }
}

/// <summary>
/// Owns the theme variants of the horizontal logo and one copy pre-scaled to the current device height. Variants load on
/// first use; a theme or DPI change replaces the scaled copy and disposes the previous one.
/// </summary>
internal sealed class LogoCache : IDisposable
{
    private Bitmap? _dark, _light, _scaled;
    private (int Height, bool Dark) _key;
    private Bitmap Source(bool dark) => dark ? _dark ??= BrandingAssets.CreateLogo(true) : _light ??= BrandingAssets.CreateLogo(false);
    public int WidthFor(int height, bool dark)
    {
        Bitmap source = Source(dark);
        return Math.Max(1, (int)Math.Round(height * (double)source.Width / source.Height));
    }
    public Bitmap Get(int height, bool dark)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_scaled is not null && _key == (height, dark)) return _scaled;
        Bitmap next = BrandingAssets.Scale(Source(dark), new Size(WidthFor(height, dark), Math.Max(1, height)));
        _scaled?.Dispose(); _scaled = next; _key = (height, dark);
        return next;
    }
    private bool _disposed;
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _scaled?.Dispose(); _dark?.Dispose(); _light?.Dispose();
        _scaled = _dark = _light = null;
    }
}
