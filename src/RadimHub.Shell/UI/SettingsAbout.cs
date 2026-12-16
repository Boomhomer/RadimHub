using System.ComponentModel;
using System.Drawing.Drawing2D;
using RadimHub.Contracts;
using RadimHub.Controls;

namespace RadimHub.Shell.UI;

/// <summary>
/// Settings › O aplikaci (SET-D). Two inner cards: Přehled aplikace (logo, the Shell version, the module API number, module
/// and system component tiles in 1–3 columns) and Historie změn (the bundled CHANGELOG.md files, newest first, filtered by
/// component). Versions come from the loaded assemblies and the XmlWorker file metadata; nothing is loaded dynamically.
/// </summary>
internal sealed class SettingsAbout : UserControl
{
    private readonly List<AboutTile> _tiles = [];
    private readonly List<(FlowLayoutPanel Flow, SettingsCard Card)> _grids = [];
    private readonly SettingsPage _history;
    private readonly FluentComboBox _filter = SettingsPage.Choice("SettingsChangelogFilter", "Součást");
    private readonly TableLayoutPanel _entries = new()
    {
        Name = "SettingsChangelogEntries", ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Dock = DockStyle.Top, Margin = Padding.Empty, Padding = Padding.Empty, GrowStyle = TableLayoutPanelGrowStyle.AddRows
    };
    private readonly Label _count;
    private readonly Bitmap _logoDark = BrandingAssets.CreateLogo(true), _logoLight = BrandingAssets.CreateLogo(false);
    private readonly Font _bold = new("Segoe UI", 10.5f, FontStyle.Bold), _category = new("Segoe UI", 9.5f, FontStyle.Bold),
        _version = new("Segoe UI", 16f, FontStyle.Bold);
    private readonly LogoView _logo;
    private IReadOnlyList<ChangelogEntry>? _changes;
    private ShellPalette _palette = ShellPalette.For(HubTheme.Dark);

    internal SettingsAbout(IReadOnlyList<ModuleInfo> modules, bool synthetic)
    {
        Name = "SettingsAbout";
        var tabs = new FluentTabControl { Name = "SettingsAboutTabs", Dock = DockStyle.Fill };

        var overview = new SettingsPage("Přehled aplikace") { Name = "SettingsAboutOverview" };
        overview.Section("RadimNexus", HubIcon.Info);
        _logo = new LogoView(this) { Name = "SettingsAboutLogo", AccessibleName = "Logo " + BrandingAssets.ProductName,
            AccessibleRole = AccessibleRole.Graphic, Height = 72, Margin = new(0, 2, 0, 10) };
        overview.Add(_logo);
        // SET-R09: the real version, large under the logo; the module API number stays in Technické údaje.
        overview.Note("Verze " + ComponentVersion.Of(typeof(MainForm)), "SettingsAboutVersions").Font = _version;
        if (synthetic) overview.Hint("Izolovaný testovací host používá syntetická data.");
        overview.BeginDetails("SettingsAboutTechnical", "Technické údaje");
        overview.Note("Společné API modulů: " + ModuleApi.Version, "SettingsAboutApi");
        overview.EndDetails();

        overview.Section("Moduly", HubIcon.Cards, "SettingsAboutModules");
        if (modules.Count == 0) overview.Hint("Žádný modul není nainstalovaný.");
        else Grid(overview, modules.Select(module => new AboutTile(module.Name, module.Version, module.Description,
            ModuleVisualProfile.For(module.Id), null) { Name = "SettingsModule" + module.Id }));

        overview.Section("Systémové součásti", HubIcon.Settings, "SettingsAboutComponents");
        Grid(overview, ChangelogCatalog.Components().Select(component => new AboutTile(component.Name, component.Version,
            component.Description, null, component.Icon) { Name = "SettingsComponent" + component.Name }));
        overview.Hint("Verze se čtou z nainstalovaných souborů aplikace.");
        overview.EndSection();

        _history = new SettingsPage("Historie změn") { Name = "SettingsAboutHistory" };
        _history.Section("Vydané verze", HubIcon.History);
        _filter.Items.Add("Všechny součásti");
        foreach (string component in ChangelogCatalog.Available()) _filter.Items.Add(component);
        _history.Row("Součást", _filter, "Zobrazí historii jedné součásti nebo všech najednou.");
        _count = _history.Hint("", "SettingsChangelogCount");
        _history.Add(_entries);
        _history.EndSection();
        _entries.ColumnStyles.Add(new(SizeType.Percent, 100));
        _entries.Parent!.SizeChanged += (_, _) => WrapEntries();
        _filter.SelectedIndexChanged += (_, _) => ShowChanges();
        _history.VisibleChanged += (_, _) => { if (_history.Visible && _filter.SelectedIndex < 0) _filter.SelectedIndex = 0; };

        foreach (var (title, page) in new[] { ("Přehled aplikace", overview), ("Historie změn", _history) })
        {
            var tab = new TabPage(title) { Name = "SettingsAboutTab" + page.Name["SettingsAbout".Length..] };
            page.Dock = DockStyle.Fill;
            tab.Controls.Add(page);
            tabs.TabPages.Add(tab);
        }
        Controls.Add(tabs);
    }

    /// <summary>The loaded change history (null until Historie změn is shown).</summary>
    internal IReadOnlyList<ChangelogEntry>? Changes => _changes;
    internal FluentComboBox Filter => _filter;
    internal TableLayoutPanel Entries => _entries;

    private void Grid(SettingsPage page, IEnumerable<AboutTile> tiles)
    {
        var flow = new TileGrid { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true,
            Margin = new(0, 2, 0, 6), Padding = Padding.Empty };
        foreach (var tile in tiles) { _tiles.Add(tile); flow.Controls.Add(tile); }
        page.Add(flow);
        flow.Dock = DockStyle.None;
        var card = (SettingsCard)flow.Parent!.Parent!;
        _grids.Add((flow, card));
        card.Body.SizeChanged += (_, _) => Columns(flow, card);
    }

    /// <summary>SET-10: three columns in a wide page, two in a normal one, one in a very narrow window.</summary>
    private void Columns(FlowLayoutPanel flow, SettingsCard card)
    {
        int width = card.Body.ClientSize.Width - flow.Margin.Horizontal;
        if (width <= 0) return;
        int gap = LogicalToDeviceUnits(10);
        int columns = width >= LogicalToDeviceUnits(690) ? 3 : width >= LogicalToDeviceUnits(420) ? 2 : 1;
        // The last column has no right gap, so the tiles span the full row of the card.
        int tile = (width - gap * (columns - 1)) / columns;
        var size = new Size(width, 0);
        // A fixed width (minimum = maximum): the card measures its height without a width constraint, and the grid must
        // then still wrap at the real width of the card.
        bool changed = flow.MaximumSize != size || flow.MinimumSize != size;
        if (changed) { flow.MinimumSize = Size.Empty; flow.MaximumSize = size; flow.MinimumSize = size; }
        for (int i = 0; i < flow.Controls.Count; i++)
        {
            var control = flow.Controls[i];
            var margin = new Padding(0, 0, i % columns == columns - 1 ? 0 : gap, gap);
            if (control.Margin != margin) { control.Margin = margin; changed = true; }
            if (control.Width != tile) { control.Width = tile; changed = true; }
        }
        if (!changed) return;
        // Changed inside the card's own layout pass: lay out again afterwards, so the card also shrinks to the new rows.
        flow.PerformLayout();
        if (IsHandleCreated) BeginInvoke(() => { if (!card.IsDisposed) { flow.PerformLayout(); card.Body.PerformLayout(); card.PerformLayout(); card.Parent?.PerformLayout(card, nameof(Bounds)); } });
    }

    /// <summary>Builds the list for the chosen component; the history is parsed once, on first use.</summary>
    private void ShowChanges()
    {
        _changes ??= ChangelogCatalog.Load();
        string? component = _filter.SelectedIndex > 0 ? _filter.SelectedItem as string : null;
        var shown = _changes.Where(entry => component is null || entry.Component == component).ToArray();
        _count.Text = shown.Length switch
        {
            0 => "Pro tuto součást není přibalená žádná vydaná verze.",
            1 => "1 vydaná verze",
            < 5 => shown.Length + " vydané verze",
            _ => shown.Length + " vydaných verzí"
        };
        _entries.SuspendLayout();
        var old = _entries.Controls.Cast<Control>().ToArray();
        _entries.Controls.Clear();
        foreach (var control in old) control.Dispose();
        foreach (var entry in shown)
        {
            var heading = new Label { Text = entry.Component + "  " + entry.Version, AutoSize = true, UseMnemonic = false,
                Font = _bold, Margin = new(0, 14, 3, 0), Name = "SettingsChange" + entry.Component + "_" + entry.Version };
            var meta = new MutedLabel { Text = ChangelogCatalog.FormatDate(entry.Date) + (entry.Title.Length > 0 ? "  ·  " + ChangelogCatalog.Readable(entry.Title) : ""),
                Margin = new(0, 0, 3, 4) };
            _entries.Controls.Add(heading);
            _entries.Controls.Add(meta);
            var body = new List<string>();
            void FlushBody()
            {
                if (body.Count == 0) return;
                _entries.Controls.Add(new Label { Text = string.Join("\r\n", body), AutoSize = true, UseMnemonic = false, Margin = new(0, 0, 3, 2) });
                body.Clear();
            }
            foreach (string line in entry.Lines)
            {
                if (!line.StartsWith('§')) { body.Add(ChangelogCatalog.Readable(line)); continue; }
                FlushBody();
                _entries.Controls.Add(new Label { Text = ChangelogCatalog.Readable(line[1..]), AutoSize = true, UseMnemonic = false, Font = _category, Margin = new(0, 6, 3, 2) });
            }
            FlushBody();
        }
        SettingsPage.PaintTree(_entries, _palette, _entries.Parent?.BackColor ?? _palette.Chrome);
        WrapEntries();
        _entries.ResumeLayout(true);
    }

    private void WrapEntries()
    {
        int width = Math.Max(60, (_entries.Parent?.ClientSize.Width ?? 0) - _entries.Margin.Horizontal);
        foreach (Control control in _entries.Controls)
        {
            var size = new Size(Math.Max(30, width - control.Margin.Horizontal), 0);
            if (control.MaximumSize != size) control.MaximumSize = size;
        }
    }

    internal void ApplyTheme(ShellPalette palette)
    {
        _palette = palette;
        foreach (var tile in _tiles) tile.Palette = palette;
        _logo.Invalidate();
    }

    internal Image Logo => _palette.IsDark ? _logoDark : _logoLight;

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _logoDark.Dispose(); _logoLight.Dispose(); _bold.Dispose(); _category.Dispose(); _version.Dispose(); }
        base.Dispose(disposing);
    }

    /// <summary>The official logo on the card surface, left aligned.</summary>
    private sealed class LogoView : Control
    {
        private readonly SettingsAbout _owner;
        internal LogoView(SettingsAbout owner)
        {
            _owner = owner;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            var image = _owner.Logo;
            float height = Height, width = Math.Min(Width, height * image.Width / image.Height);
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            BrandingAssets.DrawImage(e.Graphics, image, new RectangleF(0, 0, width, height));
        }
    }
}

/// <summary>A wrapping row of tiles that sizes its own columns (SET-10); the generic Settings wrapping leaves it alone.</summary>
internal sealed class TileGrid : FlowLayoutPanel;

/// <summary>
/// One module or system component in O aplikaci: its vector artwork or icon, name, version and a short description. The
/// text of the label carries the same information for automation and screen readers.
/// </summary>
internal sealed class AboutTile : Label
{
    private readonly ModuleVisualProfile? _profile;
    private readonly HubIcon? _icon;
    private ShellPalette _palette = ShellPalette.For(HubTheme.Dark);

    internal AboutTile(string name, string version, string description, ModuleVisualProfile? profile, HubIcon? icon)
    {
        DisplayName = name;
        Version = version;
        Description = description;
        _profile = profile;
        _icon = icon;
        Text = name + "  ·  " + version + "\r\n" + description;
        AccessibleName = name + " " + version;
        AccessibleDescription = description;
        AutoSize = false;
        UseMnemonic = false;
        Size = new(240, 96);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
    }

    internal string DisplayName { get; }
    internal string Version { get; }
    internal string Description { get; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal ShellPalette Palette { get => _palette; set { _palette = value; Invalidate(); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        bool contrast = SystemInformation.HighContrast;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = DeviceDpi / 96f;
        var box = new RectangleF(.5f, .5f, Width - 1.5f, Height - 1.5f);
        using (var path = HubDrawing.Rounded(box, 8 * s))
        {
            using (var fill = new SolidBrush(contrast ? SystemColors.Window : _palette.Surface)) g.FillPath(fill, path);
            using var edge = new Pen(contrast ? SystemColors.WindowText : _palette.Border);
            g.DrawPath(edge, path);
        }
        float art = _profile is null ? 40 * s : 76 * s, left = 12 * s;
        var artBounds = new RectangleF(left, (Height - (_profile is null ? art : 60 * s)) / 2, art, _profile is null ? art : 60 * s);
        if (_profile is { } profile) ModuleIllustration.DrawFitted(g, artBounds, profile, _palette, false);
        else if (_icon is { } icon)
        {
            using (var plate = HubDrawing.Rounded(artBounds, 10 * s))
            using (var tint = new SolidBrush(Color.FromArgb(_palette.IsDark ? 40 : 28, _palette.Accent))) g.FillPath(tint, plate);
            HubDrawing.Icon(g, icon, RectangleF.Inflate(artBounds, -9 * s, -9 * s), contrast ? SystemColors.Highlight : _palette.AccentLight, 1.6f);
        }
        float x = artBounds.Right + 12 * s, width = Width - x - 10 * s;
        Color ink = contrast ? SystemColors.WindowText : _palette.Text, muted = contrast ? SystemColors.GrayText : _palette.Muted;
        using var title = HubDrawing.Font(14 * s, FontStyle.Bold);
        using var small = HubDrawing.Font(12 * s);
        using var strong = HubDrawing.Font(12 * s, FontStyle.Bold);
        float y = 10 * s;
        HubDrawing.Text(g, DisplayName, title, ink, new RectangleF(x, y, width, 20 * s));
        HubDrawing.Text(g, "verze " + Version, strong, contrast ? SystemColors.Highlight : _palette.AccentLight, new RectangleF(x, y + 20 * s, width, 17 * s));
        HubDrawing.Text(g, Description, small, muted, new RectangleF(x, y + 38 * s, width, Height - y - 38 * s - 6 * s), wrap: true, top: true);
    }
}
