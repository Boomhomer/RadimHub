using RadimHub.Contracts;

namespace RadimHub.Shell.UI;

/// <summary>
/// Shell header: logo, Home and the tabs of the open modules on the left (RH-066 RN-02.1), a free middle area reserved
/// for context and the future command palette (RH-017), and the system actions on the right. The header only presents the
/// open tabs and raises requests; opening, switching and closing modules stays with <c>MainForm</c> and
/// <c>ModuleHost</c>. The tab list is session state: nothing is persisted.
/// </summary>
public sealed class HubHeader : UserControl
{
    public HubButton HomeButton { get; } = new()
    { Name = "HomeButton", Text = "Domů", Icon = HubIcon.Home, AccessibleName = "Domů – výběr modulů", Chrome = true };
    public HubIconButton SearchButton { get; } = new(HubIcon.Search, "Příkazová paleta a hledání (Ctrl+P)") { Name = "ShellSearch", Chrome = true };
    public HubIconButton ThemeButton { get; } = new(HubIcon.Sun, "Přepnout barevný motiv") { Name = "ShellTheme", Chrome = true };
    public HubIconButton TasksButton { get; } = new(HubIcon.Tasks, "Přehled úloh a stavu") { Name = "ShellTasks", Chrome = true };
    public HubIconButton SettingsButton { get; } = new(HubIcon.Settings, "Nastavení RadimNexusu") { Name = "ShellSettings", Chrome = true };
    public HubIconButton AboutButton { get; } = new(HubIcon.Info, "O aplikaci " + BrandingAssets.ProductName) { Name = "ShellAbout", Chrome = true };
    /// <summary>Opens the menu of open tabs that do not fit the header.</summary>
    public HubIconButton OverflowButton { get; } = new(HubIcon.More, "Další otevřené moduly") { Name = "TabOverflow", Chrome = true, Visible = false };
    /// <summary>A tab, an overflow item or a shortcut asks to show the module with this ID.</summary>
    public event Action<string>? ModuleRequested;
    /// <summary>The user asks to close the tab of this module.</summary>
    public event Action<string>? CloseRequested;
    /// <summary>The user asks to close every module tab except this one.</summary>
    public event Action<string>? CloseOthersRequested;
    /// <summary>The user asks to close every module tab.</summary>
    public event Action? CloseAllRequested;
    private readonly List<HubTab> _tabs = [];
    private readonly Dictionary<string, ModuleInfo> _info = new(StringComparer.Ordinal);
    private readonly Label _context = new() { Name = "HeaderContext", AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, TabStop = false };
    private readonly Panel _dropMarker = new() { Name = "TabDropMarker", Visible = false, TabStop = false };
    private readonly ContextMenuStrip _tabMenu = new() { Name = "TabMenu", ShowImageMargin = false };
    private readonly ToolStripMenuItem _closeItem = new("Zavřít záložku") { Name = "TabMenuClose" };
    private readonly ToolStripMenuItem _closeOthersItem = new("Zavřít ostatní záložky") { Name = "TabMenuCloseOthers" };
    private readonly ToolStripMenuItem _closeAllItem = new("Zavřít všechny záložky") { Name = "TabMenuCloseAll" };
    private readonly ContextMenuStrip _overflowMenu = new() { Name = "TabOverflowMenu", ShowImageMargin = false, ShowItemToolTips = true };
    private readonly ToolTip _tips = new();
    private readonly Font _contextFont = new("Segoe UI", 10f, FontStyle.Bold);
    private readonly LogoCache _logo = new();
    private ShellPalette _palette = ShellPalette.For(HubTheme.Dark);
    private HubTab? _menuTarget;
    private int _dropIndex = -1;
    private bool _logoVisible = true;
    private bool _inSettings;
    private string? _active;
    private int _divider;
    private string _tasksTip = "Přehled úloh a stavu";
    /// <summary>Logical (96 DPI) height of the horizontal logo.</summary>
    internal const int LogoHeight = 24;
    /// <summary>Logical height of the header row and of its buttons.</summary>
    internal const int BarHeight = 52, ItemHeight = 34;
    public HubHeader()
    {
        Dock = DockStyle.Fill; DoubleBuffered = true; TabStop = false;
        Controls.AddRange([HomeButton, OverflowButton, _context, SearchButton, ThemeButton, TasksButton, SettingsButton, AboutButton, _dropMarker]);
        _context.Font = _contextFont;
        _context.Visible = false;
        AccessibleName = BrandingAssets.ProductName;
        HomeButton.Selected = true; HomeButton.AccessibleDescription = "Aktivní, vždy první záložka";
        _tips.SetToolTip(HomeButton, "Domů – výběr modulů (Ctrl+1)");
        _tips.SetToolTip(SearchButton, "Příkazová paleta a hledání (Ctrl+P)");
        _tips.SetToolTip(ThemeButton, "Přepnout na světlý motiv");
        _tips.SetToolTip(TasksButton, _tasksTip);
        _tips.SetToolTip(SettingsButton, SettingsButton.AccessibleName); _tips.SetToolTip(AboutButton, AboutButton.AccessibleName);
        _tips.SetToolTip(OverflowButton, OverflowButton.AccessibleName);
        HomeButton.TextChanged += (_, _) => PerformLayout();
        _tabMenu.Items.AddRange([_closeItem, _closeOthersItem, _closeAllItem]);
        _tabMenu.Opening += (_, e) =>
        {
            _menuTarget = _tabMenu.SourceControl as HubTab;
            if (_menuTarget is null || _menuTarget.Closing) { e.Cancel = true; return; }
            _closeItem.ShortcutKeyDisplayString = _menuTarget.ModuleId == _active ? "Ctrl+W" : null;
            _closeItem.Enabled = true;
            _closeOthersItem.Enabled = _tabs.Count > 1;
            _closeAllItem.Enabled = _tabs.Count > 0;
        };
        _closeItem.Click += (_, _) => { if (_menuTarget is { } tab) CloseRequested?.Invoke(tab.ModuleId); };
        _closeOthersItem.Click += (_, _) => { if (_menuTarget is { } tab) CloseOthersRequested?.Invoke(tab.ModuleId); };
        _closeAllItem.Click += (_, _) => CloseAllRequested?.Invoke();
        OverflowButton.Click += (_, _) => ShowOverflow();
        _overflowMenu.KeyDown += (_, e) =>
        {
            // Delete closes the highlighted hidden tab without activating it (RN-02.1 review P3-01).
            if (e.KeyCode != Keys.Delete || e.Modifiers != Keys.None) return;
            if (_overflowMenu.Items.OfType<ToolStripMenuItem>().FirstOrDefault(item => item.Selected)?.Tag is not string id) return;
            e.Handled = true;
            CloseFromOverflow(id);
        };
        UpdateTabOrder();
    }
    /// <summary>The module tabs in their order, including those in the overflow menu.</summary>
    internal IReadOnlyList<HubTab> Tabs => _tabs;
    /// <summary>IDs of the open module tabs in their order.</summary>
    public IReadOnlyList<string> TabOrder => _tabs.Select(tab => tab.ModuleId).ToArray();
    /// <summary>Visible navigation items in visual order: Home first, then the module tabs that fit.</summary>
    internal IReadOnlyList<HubButton> NavigationButtons => [HomeButton, .. _tabs.Where(tab => tab.Visible)];
    /// <summary>Module tabs moved to the overflow menu for lack of room.</summary>
    internal IReadOnlyList<HubTab> OverflowTabs => _tabs.Where(tab => !tab.Visible).ToArray();
    /// <summary>The header actions in visual order.</summary>
    internal IReadOnlyList<HubButton> ActionButtons => [SearchButton, ThemeButton, TasksButton, SettingsButton, AboutButton];
    internal ContextMenuStrip TabMenu => _tabMenu;
    internal ContextMenuStrip OverflowMenu => _overflowMenu;
    internal Control DropMarker => _dropMarker;
    internal HubTab? Tab(string id) => _tabs.FirstOrDefault(tab => tab.ModuleId == id);

    /// <summary>Shows Home or the module, creating its tab after the last module tab when it is not open yet.</summary>
    public void ShowModule(ModuleInfo? module)
    {
        RestoreHome();
        _inSettings = false;
        _active = module?.Id;
        if (module is not null && Tab(module.Id) is null) AddTab(module);
        HomeButton.Selected = module is null;
        HomeButton.AccessibleDescription = module is null ? "Aktivní, vždy první záložka" : "Vždy první záložka";
        foreach (HubTab tab in _tabs) Select(tab, tab.ModuleId == module?.Id);
        SettingsButton.Selected = false;
        AccessibleName = module is null ? BrandingAssets.ProductName : module.Name + ", verze " + module.Version;
        PerformLayout(); Invalidate();
    }

    /// <summary>Removes the tab of a closed module. The caller has already chosen the next active item.</summary>
    public void RemoveTab(string id)
    {
        if (Tab(id) is not { } tab) return;
        bool focused = tab.ContainsFocus;
        _tabs.Remove(tab);
        _tips.SetToolTip(tab, null);
        Controls.Remove(tab);
        tab.Dispose();
        if (_active == id) _active = null;
        UpdateTabOrder();
        PerformLayout(); Invalidate();
        if (focused) (_active is { } active && Tab(active) is { Visible: true } next ? next : (Control)HomeButton).Focus();
    }

    /// <summary>Marks the tab while its module closes: it is disabled and cannot be closed twice.</summary>
    internal void SetClosing(string id, bool closing)
    {
        if (Tab(id) is not { } tab) return;
        tab.Closing = closing;
        tab.Enabled = !closing;
    }

    /// <summary>
    /// Tab ID of the Shell settings (MEM-01B, ADX-F05). Settings are a tab like a module's: one instance, switching away
    /// keeps it, it closes only by the usual close means. The character keeps it apart from every module ID.
    /// </summary>
    internal const string SettingsId = "#Settings";

    /// <summary>Shows the settings tab, creating it after the last tab when it is not open yet.</summary>
    internal void ShowSettings(string version)
    {
        RestoreHome();
        if (Tab(SettingsId) is null) AddTab(new ModuleInfo(SettingsId, "Nastavení", "Vzhled, moduly a zálohování.", "", version, ModuleApi.Version));
        HomeButton.Selected = false; HomeButton.AccessibleDescription = "Vždy první záložka";
        _active = SettingsId;
        foreach (HubTab tab in _tabs) Select(tab, tab.ModuleId == SettingsId);
        SettingsButton.Selected = true;
        _inSettings = true;
        AccessibleName = "Nastavení";
        PerformLayout();
        Invalidate();
    }

    private void RestoreHome()
    {
        HomeButton.Text = "Domů"; HomeButton.Icon = HubIcon.Home;
        HomeButton.AccessibleName = "Domů – výběr modulů";
        _tips.SetToolTip(HomeButton, "Domů – výběr modulů (Ctrl+1)");
    }

    private void AddTab(ModuleInfo module)
    {
        _info[module.Id] = module;
        var profile = ModuleVisualProfile.For(module.Id);
        bool settings = module.Id == SettingsId;
        var tab = new HubTab(module.Id)
        {
            Name = settings ? "TabSettings" : "Tab" + module.Id, Text = module.Name, AccessibleName = module.Name,
            // SET-R17: the Settings tab carries the coloured gear of its identity like the module tabs.
            Glyph = (g, box, palette) => ModuleIllustration.DrawGlyph(g, box, profile, palette),
            ContextMenuStrip = _tabMenu, BackColor = BackColor, Palette = _palette, Indicator = profile.Ink(_palette)
        };
        tab.Click += (_, _) => ModuleRequested?.Invoke(tab.ModuleId);
        tab.CloseRequested += (_, _) => { if (!tab.Closing) CloseRequested?.Invoke(tab.ModuleId); };
        tab.DragMoved += OnDragMoved;
        tab.DragEnded += OnDragEnded;
        bool closeTip = false;
        tab.MouseMove += (_, _) =>
        {
            if (tab.CloseHovered == closeTip) return;
            closeTip = tab.CloseHovered;
            _tips.SetToolTip(tab, closeTip ? CloseTip(module) : TabTip(module));
        };
        _tips.SetToolTip(tab, TabTip(module));
        _tabs.Add(tab);
        Controls.Add(tab);
        UpdateTabOrder();
    }

    private static string TabTip(ModuleInfo module) =>
        module.Id == SettingsId ? "Nastavení RadimNexusu" : $"{module.Name} – verze {module.Version}";

    /// <summary>Ctrl+W closes only the active tab; other close buttons do not offer it.</summary>
    private string CloseTip(ModuleInfo module) =>
        module.Id == _active ? $"Zavřít {module.Name} (Ctrl+W)" : $"Zavřít {module.Name}";

    private void Select(HubTab tab, bool active)
    {
        tab.Selected = active;
        ModuleInfo info = _info[tab.ModuleId];
        string kind = tab.ModuleId == SettingsId ? "Nastavení" : $"Modul, verze {info.Version}";
        tab.AccessibleDescription = $"{kind}{(active ? ", aktivní" : "")}. " +
            $"Zavřít: Delete{(active ? " nebo Ctrl+W" : "")}, nabídka: Shift+F10, přesun: přetažení myší.";
    }

    private void UpdateTabOrder()
    {
        int index = 0;
        foreach (Control control in new Control[] { HomeButton }.Concat(_tabs).Append(OverflowButton).Concat(ActionButtons))
            control.TabIndex = index++;
    }

    private void ShowOverflow()
    {
        foreach (ToolStripItem old in _overflowMenu.Items.Cast<ToolStripItem>().ToArray()) old.Dispose();
        _overflowMenu.Items.Clear();
        foreach (HubTab tab in OverflowTabs)
        {
            string id = tab.ModuleId;
            var item = new ToolStripMenuItem(tab.Text)
            {
                Name = "Overflow" + id, Tag = id, Checked = id == _active,
                ToolTipText = "Otevřít; zavřít bez otevření: prostřední tlačítko myši nebo Delete",
                AccessibleDescription = "Zavřít bez otevření: Delete nebo prostřední tlačítko myši"
            };
            item.Click += (_, _) => ModuleRequested?.Invoke(id);
            item.MouseUp += (_, e) => { if (e.Button == MouseButtons.Middle) CloseFromOverflow(id); };
            _overflowMenu.Items.Add(item);
        }
        _overflowMenu.Show(OverflowButton, new Point(0, OverflowButton.Height));
    }

    /// <summary>Closes a tab hidden in the overflow menu; the active module stays active.</summary>
    private void CloseFromOverflow(string id)
    {
        _overflowMenu.Close(ToolStripDropDownCloseReason.ItemClicked);
        if (Tab(id) is { Closing: false }) CloseRequested?.Invoke(id);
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
        ThemeButton.Icon = palette.IsDark ? HubIcon.Sun : HubIcon.Moon;
        string themeTip = palette.IsDark ? "Přepnout na světlý motiv" : "Přepnout na tmavý motiv";
        ThemeButton.AccessibleName = themeTip;
        _tips.SetToolTip(ThemeButton, themeTip);
        foreach (HubButton button in Controls.OfType<HubButton>()) { button.BackColor = BackColor; button.Palette = palette; }
        foreach (HubTab tab in _tabs) tab.Indicator = ModuleVisualProfile.For(tab.ModuleId).Ink(palette);
        HomeButton.Indicator = palette.AccentLight;
        _context.ForeColor = palette.Text;
        foreach (Label label in Controls.OfType<Label>()) label.BackColor = BackColor;
        _dropMarker.BackColor = palette.AccentLight;
        HubMenuRenderer.Apply(_tabMenu, palette);
        HubMenuRenderer.Apply(_overflowMenu, palette);
        Invalidate();
    }

    /// <summary>Test seam: layout scale instead of the device DPI, to verify 125–200 % without a second monitor.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal float? ScaleOverride { get; set { field = value; PerformLayout(); } }
    private int Px(float logical) => (int)Math.Round(logical * (ScaleOverride ?? DeviceDpi / 96f));

    /// <summary>
    /// Device bounds of the logo; empty only when the header is narrower than any Shell window allows (logo hidden as the
    /// very last fallback).
    /// </summary>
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
    /// Free middle area between the navigation (and its context text) and the actions. It stays empty and is the place for
    /// the command palette of RH-017; the layout shrinks and overflows the tabs before this area vanishes.
    /// </summary>
    internal Rectangle CommandArea { get; private set; }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int item = Px(ItemHeight), top = (Height - item) / 2, gap = Px(2), edge = Px(14);
        int right = Width - edge;
        foreach (HubButton action in ActionButtons.Reverse())
        { action.SetBounds(right - item, top, item, item); right -= item + gap; }
        int actionsLeft = SearchButton.Left;
        int limit = actionsLeft - Px(12);
        int logoWidth = _logo.WidthFor(Px(LogoHeight), _palette.IsDark);
        int logoBlock = Px(18) + logoWidth + Px(29);
        int home = Px(HomeButton.ChromeWidth(false));
        int overflow = item + gap;
        HubTab? activeTab = _active is { } id ? Tab(id) : null;

        // The logo stays; it gives way only when even Home with the active tab and the overflow button do not fit.
        int minimal = home + gap + (activeTab is null ? 0 : Px(activeTab.ChromeMinimumWidth()) + gap) + (_tabs.Count > 0 ? overflow : 0);
        _logoVisible = logoBlock + minimal <= limit;
        int x = _logoVisible ? logoBlock : edge;
        _divider = _logoVisible ? Px(18) + logoWidth + Px(14) : -1;
        HomeButton.SetBounds(x, top, Math.Min(home, Math.Max(item, limit - x)), item);
        x = HomeButton.Right + gap;

        // Tabs keep their full width while they fit; then their names shorten down to a readable start; then the tabs that
        // still do not fit move into the overflow menu. The active tab is always visible.
        int room = limit - x;
        List<HubTab> shown = [.. _tabs];
        int[]? widths = Fit(shown, room, gap);
        if (widths is null)
        {
            shown.Clear();
            foreach (HubTab tab in _tabs)
            {
                shown.Add(tab);
                if (Fit(shown, room - overflow, gap) is null) { shown.RemoveAt(shown.Count - 1); break; }
            }
            if (activeTab is not null && !shown.Contains(activeTab))
            {
                while (shown.Count > 0 && Fit([.. shown, activeTab], room - overflow, gap) is null) shown.RemoveAt(shown.Count - 1);
                shown.Add(activeTab);
            }
            widths = Fit(shown, room - overflow, gap) ?? shown.Select(tab => Px(tab.ChromeMinimumWidth())).ToArray();
        }
        foreach (HubTab tab in _tabs)
        {
            int index = shown.IndexOf(tab);
            tab.Visible = index >= 0;
            if (index < 0) continue;
            tab.SetBounds(x, top, widths[index], item);
            x += widths[index] + gap;
        }
        bool overflowing = shown.Count < _tabs.Count;
        OverflowButton.Visible = overflowing;
        if (overflowing)
        {
            OverflowButton.SetBounds(x, top, item, item);
            OverflowButton.AccessibleName = $"Další otevřené moduly: {_tabs.Count - shown.Count}";
            _tips.SetToolTip(OverflowButton, OverflowButton.AccessibleName);
            x += item + gap;
        }
        int navigationRight = x - gap;

        // The settings title follows the navigation while it fits. The active module's version is in the status bar (RN-06).
        Label context = _context;
        int textLeft = navigationRight + Px(14);
        int textWidth = !_inSettings || context.Text.Length == 0 ? 0 : TextRenderer.MeasureText(context.Text, context.Font).Width + Px(4);
        int space = actionsLeft - Px(16) - textLeft;
        bool show = textWidth > 0 && space >= Math.Min(textWidth, Px(48));
        if (show) context.SetBounds(textLeft, 0, Math.Min(textWidth, space), Height - 1); // keep the bottom border visible
        if (context.Visible != show) context.Visible = show;
        int commandLeft = (show ? context.Right : navigationRight) + Px(16);
        CommandArea = actionsLeft - Px(16) > commandLeft
            ? Rectangle.FromLTRB(commandLeft, top, actionsLeft - Px(16), top + item) : Rectangle.Empty;
        Invalidate();
    }

    /// <summary>
    /// Widths for the tabs within <paramref name="room"/>: full widths, or one common cap on the longer tabs that never goes
    /// below a tab's readable minimum. Null when even the minimums do not fit.
    /// </summary>
    private int[]? Fit(IReadOnlyList<HubTab> tabs, int room, int gap)
    {
        if (tabs.Count == 0) return [];
        int[] full = tabs.Select(tab => Px(tab.ChromeWidth(false))).ToArray();
        int[] min = tabs.Select((tab, i) => Math.Min(full[i], Px(tab.ChromeMinimumWidth()))).ToArray();
        int gaps = gap * (tabs.Count - 1);
        if (full.Sum() + gaps <= room) return full;
        if (min.Sum() + gaps > room) return null;
        int low = min.Min(), high = full.Max();
        while (low < high)
        {
            int cap = (low + high + 1) / 2;
            if (full.Select((width, i) => Math.Max(min[i], Math.Min(width, cap))).Sum() + gaps <= room) low = cap;
            else high = cap - 1;
        }
        return full.Select((width, i) => Math.Max(min[i], Math.Min(width, low))).ToArray();
    }

    private void OnDragMoved(HubTab tab, Point screen)
    {
        HubTab[] visible = _tabs.Where(item => item.Visible).ToArray();
        Point point = PointToClient(screen);
        int slot = visible.Length;
        for (int i = 0; i < visible.Length; i++)
            if (point.X < visible[i].Left + visible[i].Width / 2) { slot = i; break; }
        _dropIndex = slot < visible.Length ? _tabs.IndexOf(visible[slot]) : _tabs.IndexOf(visible[^1]) + 1;
        int markerX = slot < visible.Length ? visible[slot].Left - Px(2) : visible[^1].Right;
        int width = Math.Max(2, Px(2));
        _dropMarker.SetBounds(markerX, HomeButton.Top + Px(4), width, HomeButton.Height - Px(8));
        _dropMarker.Visible = true;
        _dropMarker.BringToFront();
    }

    private void OnDragEnded(HubTab tab, bool apply)
    {
        _dropMarker.Visible = false;
        int target = _dropIndex;
        _dropIndex = -1;
        if (!apply || target < 0) return;
        MoveTab(tab.ModuleId, target);
    }

    /// <summary>
    /// Moves a module tab before the tab now at <paramref name="index"/> (or to the end). Home is not part of the list, so it
    /// always stays first. Moving never changes the active tab or the module.
    /// </summary>
    internal void MoveTab(string id, int index)
    {
        if (Tab(id) is not { } tab) return;
        int from = _tabs.IndexOf(tab);
        index = Math.Clamp(index, 0, _tabs.Count);
        if (index > from) index--;
        if (index == from) return;
        _tabs.RemoveAt(from);
        _tabs.Insert(index, tab);
        UpdateTabOrder();
        PerformLayout(); Invalidate();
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
        // Arrow keys move between the visible navigation items, like a tab strip; Tab keeps the normal order.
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
    {
        if (disposing)
        {
            _tips.Dispose(); _contextFont.Dispose(); _logo.Dispose();
            _tabMenu.Dispose(); _overflowMenu.Dispose();
        }
        base.Dispose(disposing);
    }
}

/// <summary>Context and overflow menus in the Shell palette (RN-02.1); one renderer per palette change.</summary>
internal sealed class HubMenuRenderer(ShellPalette palette) : ToolStripProfessionalRenderer(new Colors(palette))
{
    public static void Apply(ToolStrip menu, ShellPalette palette)
    {
        menu.Renderer = new HubMenuRenderer(palette) { RoundedEdges = false };
        menu.BackColor = palette.Surface;
        menu.ForeColor = palette.Text;
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? palette.Text : palette.Muted;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) { }

    private sealed class Colors(ShellPalette palette) : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => palette.Surface;
        public override Color MenuBorder => palette.Border;
        public override Color MenuItemBorder => palette.AccentLight;
        public override Color MenuItemSelected => palette.Hover;
        public override Color MenuItemSelectedGradientBegin => palette.Hover;
        public override Color MenuItemSelectedGradientEnd => palette.Hover;
        public override Color ImageMarginGradientBegin => palette.Surface;
        public override Color ImageMarginGradientMiddle => palette.Surface;
        public override Color ImageMarginGradientEnd => palette.Surface;
        public override Color SeparatorDark => palette.Border;
    }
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
