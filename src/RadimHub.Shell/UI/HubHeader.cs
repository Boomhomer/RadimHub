using RadimHub.Contracts;

namespace RadimHub.Shell.UI;

public sealed class HubHeader : UserControl
{
    public HubButton HomeButton { get; } = new() { Name = "HomeButton", Text = "Domů", Icon = HubIcon.Back, AccessibleName = "Domů – výběr modulů" };
    public HubIconButton SettingsButton { get; } = new(HubIcon.Settings, "Nastavení RadimHubu") { Name = "ShellSettings" };
    public HubIconButton AboutButton { get; } = new(HubIcon.Info, "O aplikaci RadimHub") { Name = "ShellAbout" };
    private readonly Label _brand = new() { Text = "RadimHub", AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label _module = new() { AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label _version = new() { AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolTip _tips = new();
    private readonly Font _headingFont = new("Segoe UI", 10.5f, FontStyle.Bold);
    private readonly Bitmap _brandSymbol = BrandingAssets.CreateSymbol();
    private ShellPalette _palette = ShellPalette.For(HubTheme.Dark);
    private bool _inModule;
    public HubHeader()
    {
        Dock = DockStyle.Fill; DoubleBuffered = true; TabStop = false;
        Controls.AddRange([HomeButton, _brand, _module, _version, SettingsButton, AboutButton]);
        _brand.Font = _module.Font = _headingFont;
        HomeButton.TabIndex = 0; SettingsButton.TabIndex = 1; AboutButton.TabIndex = 2;
        _tips.SetToolTip(HomeButton, "Zpět na výběr modulů");
        _tips.SetToolTip(SettingsButton, SettingsButton.AccessibleName); _tips.SetToolTip(AboutButton, AboutButton.AccessibleName);
    }
    public void ShowModule(ModuleInfo? module)
    {
        _inModule = module is not null;
        HomeButton.Visible = _inModule; _brand.Visible = !_inModule;
        _module.Visible = _version.Visible = _inModule;
        _module.Text = module?.Name ?? ""; _version.Text = module is null ? "" : "v" + module.Version;
        _tips.SetToolTip(_module, _module.Text); _tips.SetToolTip(_version, _version.Text);
        AccessibleName = module is null ? "RadimHub" : module.Name + ", verze " + module.Version;
        PerformLayout(); Invalidate();
    }
    internal void ShowSettings()
    {
        _inModule = true;
        HomeButton.Visible = _module.Visible = true;
        _brand.Visible = _version.Visible = false;
        _module.Text = AccessibleName = "Nastavení";
        _tips.SetToolTip(_module, _module.Text);
        PerformLayout();
        Invalidate();
    }
    public void ApplyPalette(ShellPalette palette)
    {
        _palette = palette; BackColor = palette.Chrome;
        foreach (HubButton button in Controls.OfType<HubButton>()) { button.BackColor = BackColor; button.Palette = palette; }
        _brand.ForeColor = _module.ForeColor = palette.Text; _version.ForeColor = palette.Muted;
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
        _brand.SetBounds(Px(62), 0, Px(180), Height);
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
        if (_inModule) e.Graphics.DrawLine(line, 134 * s, 18 * s, 134 * s, Height - 18 * s);
        else BrandingAssets.DrawImage(e.Graphics, _brandSymbol, new(22 * s, (Height - 30 * s) / 2, 30 * s, 30 * s));
    }
    protected override void Dispose(bool disposing)
    { if (disposing) { _tips.Dispose(); _headingFont.Dispose(); _brandSymbol.Dispose(); } base.Dispose(disposing); }
}
