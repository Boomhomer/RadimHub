using RadimHub.Contracts;

namespace RadimHub.Shell.UI;

/// <summary>
/// Shell header (RN-02): logo, Home and the module navigation on the left, a free middle area reserved for context and
/// the future command palette (RH-017), and the system actions on the right. Navigation only raises
/// <see cref="ModuleRequested"/>; opening, keeping and leaving modules stays with <c>MainForm</c> and <c>ModuleHost</c>.
/// </summary>
public sealed class HubHeader : UserControl
{
    public HubButton HomeButton { get; } = new()
    { Name = "HomeButton", Text = "Domů", Icon = HubIcon.Home, AccessibleName = "Domů – výběr modulů", Chrome = true };
    public HubIconButton TasksButton { get; } = new(HubIcon.Tasks, "Přehled úloh a stavu") { Name = "ShellTasks", Chrome = true };
    public HubIconButton SettingsButton { get; } = new(HubIcon.Settings, "Nastavení RadimNexusu") { Name = "ShellSettings", Chrome = true };
    public HubIconButton AboutButton { get; } = new(HubIcon.Info, "O aplikaci " + BrandingAssets.ProductName) { Name = "ShellAbout", Chrome = true };
    /// <summary>Raised when a module tab is activated; the id of the module.</summary>
    public event Action<string>? ModuleRequested;
    private readonly List<(ModuleInfo Info, HubButton Button)> _modules = [];
    private readonly Label _context = new() { Name = "HeaderContext", AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, TabStop = false };
    private readonly Label _version = new() { Name = "HeaderVersion", AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, TabStop = false };
    private readonly ToolTip _tips = new();
    private readonly Font _contextFont = new("Segoe UI", 10f, FontStyle.Bold);
    private readonly LogoCache _logo = new();
    private ShellPalette _palette = ShellPalette.For(HubTheme.Dark);
    private bool _logoVisible = true;
    private bool _inSettings;
    private int _divider;
    private string _tasksTip = "Přehled úloh a stavu";
    /// <summary>Logical (96 DPI) height of the horizontal logo.</summary>
    internal const int LogoHeight = 24;
    /// <summary>Logical height of the header row and of its buttons.</summary>
    internal const int BarHeight = 52, ItemHeight = 34;
    public HubHeader()
    {
        Dock = DockStyle.Fill; DoubleBuffered = true; TabStop = false;
        Controls.AddRange([HomeButton, _context, _version, TasksButton, SettingsButton, AboutButton]);
        _context.Font = _contextFont;
        _context.Visible = _version.Visible = false;
        AccessibleName = BrandingAssets.ProductName;
        HomeButton.Selected = true; HomeButton.AccessibleDescription = "Aktivní";
        _tips.SetToolTip(HomeButton, "Domů – výběr modulů");
        _tips.SetToolTip(TasksButton, _tasksTip);
        _tips.SetToolTip(SettingsButton, SettingsButton.AccessibleName); _tips.SetToolTip(AboutButton, AboutButton.AccessibleName);
        HomeButton.TextChanged += (_, _) => PerformLayout();
        UpdateTabOrder();
    }
    /// <summary>Navigation buttons in visual order: Home first, then one tab per registered module.</summary>
    internal IReadOnlyList<HubButton> NavigationButtons => [HomeButton, .. _modules.Select(module => module.Button)];
    internal IReadOnlyList<HubButton> ModuleButtons => _modules.Select(module => module.Button).ToArray();
    /// <summary>The header actions in visual order.</summary>
    internal IReadOnlyList<HubButton> ActionButtons => [TasksButton, SettingsButton, AboutButton];
    /// <summary>Creates one tab for each registered module. Planned modules are never navigation items.</summary>
    public void SetModules(IEnumerable<ModuleInfo> modules)
    {
        foreach (var (_, button) in _modules) { Controls.Remove(button); button.Dispose(); }
        _modules.Clear();
        foreach (ModuleInfo info in modules)
        {
            var profile = ModuleVisualProfile.For(info.Id);
            var button = new HubButton
            {
                Name = "Nav" + info.Id, Text = info.Name, Chrome = true, AccessibleName = info.Name,
                AccessibleDescription = "Modul, verze " + info.Version,
                Glyph = (g, box, palette) => ModuleIllustration.DrawGlyph(g, box, profile, palette)
            };
            string id = info.Id;
            button.Click += (_, _) => ModuleRequested?.Invoke(id);
            _tips.SetToolTip(button, $"{info.Name} – verze {info.Version}");
            _modules.Add((info, button));
            Controls.Add(button);
        }
        UpdateTabOrder();
        ApplyPalette(_palette);
        PerformLayout();
    }
    private void UpdateTabOrder()
    {
        int index = 0;
        foreach (HubButton button in NavigationButtons.Concat(ActionButtons)) button.TabIndex = index++;
    }
    /// <summary>Device bounds of the logo; empty when a narrow header hides it.</summary>
    internal Rectangle LogoBounds
    {
        get
        {
            if (!_logoVisible) return Rectangle.Empty;
            int height = Px(LogoHeight);
            return new(Px(18), (Height - height) / 2, _logo.WidthFor(height, _palette.IsDark), height);
        }
    }
    /// <summary>
    /// Free middle area between the navigation (and its context text) and the actions. It stays empty in RN-02 and is
    /// the place for the command palette of RH-017; the layout already shrinks the navigation before this area vanishes.
    /// </summary>
    internal Rectangle CommandArea { get; private set; }
    public void ShowModule(ModuleInfo? module)
    {
        RestoreHome();
        HomeButton.Selected = module is null;
        HomeButton.AccessibleDescription = module is null ? "Aktivní" : null;
        foreach (var (info, button) in _modules)
        {
            bool active = info.Id == module?.Id;
            button.Selected = active;
            button.AccessibleDescription = "Modul, verze " + info.Version + (active ? ", aktivní" : "");
        }
        SettingsButton.Selected = false;
        _inSettings = false;
        _version.Text = module is null ? "" : "v" + module.Version;
        _tips.SetToolTip(_version, module is null ? "" : $"{module.Name} – verze {module.Version}");
        AccessibleName = module is null ? BrandingAssets.ProductName : module.Name + ", verze " + module.Version;
        PerformLayout(); Invalidate();
    }
    internal void ShowSettings()
    {
        HomeButton.Text = "Zpět"; HomeButton.Icon = HubIcon.Back;
        HomeButton.AccessibleName = "Zpět z nastavení";
        _tips.SetToolTip(HomeButton, "Zpět z nastavení (Esc)");
        HomeButton.Selected = false; HomeButton.AccessibleDescription = null;
        foreach (var (_, button) in _modules) button.Selected = false;
        SettingsButton.Selected = true;
        _inSettings = true;
        _context.Text = AccessibleName = "Nastavení";
        PerformLayout();
        Invalidate();
    }
    private void RestoreHome()
    {
        HomeButton.Text = "Domů"; HomeButton.Icon = HubIcon.Home;
        HomeButton.AccessibleName = "Domů – výběr modulů";
        _tips.SetToolTip(HomeButton, "Domů – výběr modulů");
    }
    /// <summary>Reflects the real availability of the task overview and marks running or failed work.</summary>
    internal void SetTasks(int running, bool failed, bool available)
    {
        Color? badge = failed ? _palette.Error : running > 0 ? _palette.Accent : null;
        string tip = !available ? "Přehled úloh – žádné úlohy" : failed ? "Přehled úloh – některá úloha selhala"
            : running > 0 ? $"Přehled úloh – běžící úlohy: {running}" : "Přehled úloh a stavu";
        if (TasksButton.Enabled != available) TasksButton.Enabled = available;
        if (TasksButton.Badge != badge) { TasksButton.Badge = badge; TasksButton.Invalidate(); }
        if (tip != _tasksTip) { _tasksTip = tip; _tips.SetToolTip(TasksButton, tip); TasksButton.AccessibleDescription = tip; }
    }
    public void ApplyPalette(ShellPalette palette)
    {
        _palette = palette; BackColor = palette.Chrome;
        foreach (HubButton button in Controls.OfType<HubButton>()) { button.BackColor = BackColor; button.Palette = palette; }
        foreach (var (info, button) in _modules) button.Indicator = ModuleVisualProfile.For(info.Id).Ink(palette);
        HomeButton.Indicator = palette.AccentLight;
        _context.ForeColor = palette.Text; _version.ForeColor = palette.Muted;
        foreach (Label label in Controls.OfType<Label>()) label.BackColor = BackColor;
        Invalidate();
    }
    /// <summary>Test seam: layout scale instead of the device DPI, to verify 125–200 % without a second monitor.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal float? ScaleOverride { get; set { field = value; PerformLayout(); } }
    private int Px(float logical) => (int)Math.Round(logical * (ScaleOverride ?? DeviceDpi / 96f));
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int item = Px(ItemHeight), top = (Height - item) / 2, gap = Px(2), edge = Px(14);
        int right = Width - edge;
        foreach (HubButton action in ActionButtons.Reverse())
        { action.SetBounds(right - item, top, item, item); right -= item + gap; }
        int actionsLeft = TasksButton.Left;

        // Room for the logo, divider and navigation. Inactive tabs lose their text first, then the logo is hidden.
        IReadOnlyList<HubButton> navigation = NavigationButtons;
        int logoWidth = _logo.WidthFor(Px(LogoHeight), _palette.IsDark);
        int NavigationWidth(bool compact) => navigation.Sum(b => Px(b.ChromeWidth(compact && !b.Selected)) + gap) - gap;
        int limit = actionsLeft - Px(24);
        int logoBlock = Px(18) + logoWidth + Px(29);
        bool compact = logoBlock + NavigationWidth(false) > limit;
        _logoVisible = !compact || logoBlock + NavigationWidth(true) <= limit;
        int x = _logoVisible ? logoBlock : edge;
        _divider = _logoVisible ? Px(18) + logoWidth + Px(14) : -1;
        foreach (HubButton button in navigation)
        {
            button.Compact = compact && !button.Selected;
            int width = Math.Min(Px(button.ChromeWidth(button.Compact)), Math.Max(item, limit - x));
            button.SetBounds(x, top, width, item);
            x += width + gap;
        }
        int navigationRight = x - gap;

        // Context text (settings title or module version) follows the navigation while it fits.
        Label context = _inSettings ? _context : _version;
        Label other = _inSettings ? _version : _context;
        other.Visible = false;
        int textLeft = navigationRight + Px(14);
        int textWidth = context.Text.Length == 0 ? 0 : TextRenderer.MeasureText(context.Text, context.Font).Width + Px(4);
        int room = actionsLeft - Px(16) - textLeft;
        bool show = textWidth > 0 && room >= Math.Min(textWidth, Px(48));
        if (show) context.SetBounds(textLeft, 0, Math.Min(textWidth, room), Height - 1); // keep the bottom border visible
        if (context.Visible != show) context.Visible = show;
        int commandLeft = (show ? context.Right : navigationRight) + Px(16);
        CommandArea = actionsLeft - Px(16) > commandLeft
            ? Rectangle.FromLTRB(commandLeft, top, actionsLeft - Px(16), top + item) : Rectangle.Empty;
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var line = new Pen(_palette.Border);
        e.Graphics.DrawLine(line, 0, Height - 1, Width, Height - 1);
        if (_divider >= 0)
        {
            int inset = Px(17);
            e.Graphics.DrawLine(line, _divider, inset, _divider, Height - inset);
        }
        Rectangle logo = LogoBounds;
        if (!logo.IsEmpty && logo.Right <= HomeButton.Left)
            e.Graphics.DrawImageUnscaled(_logo.Get(logo.Height, _palette.IsDark), logo.Location);
    }
    protected override bool ProcessDialogKey(Keys keyData)
    {
        // Arrow keys move between the navigation items, like a tab strip; Tab keeps the normal order.
        IReadOnlyList<HubButton> navigation = NavigationButtons;
        int index = navigation.ToList().FindIndex(button => button.Focused);
        if (index >= 0 && (keyData & Keys.Modifiers) == Keys.None)
        {
            int next = (keyData & Keys.KeyCode) switch
            {
                Keys.Left => (index - 1 + navigation.Count) % navigation.Count,
                Keys.Right => (index + 1) % navigation.Count,
                Keys.Home => 0,
                Keys.End => navigation.Count - 1,
                _ => -1
            };
            if (next >= 0) { navigation[next].Focus(); return true; }
        }
        return base.ProcessDialogKey(keyData);
    }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); PerformLayout(); Invalidate(); }
    protected override void Dispose(bool disposing)
    { if (disposing) { _tips.Dispose(); _contextFont.Dispose(); _logo.Dispose(); } base.Dispose(disposing); }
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
