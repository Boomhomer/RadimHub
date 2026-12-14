using RadimHub.VisualIdentity;

namespace RadimHub.Controls;

public static class ModuleLayoutTokens
{
    public const int SidebarWidth = 232;
    public const int SidebarPadding = 14;
    public const int ArtworkHeight = 112;
    public const int HeaderPadding = 10;
    public const int TitleGap = 8;
    public const int TitleHeight = 26;
    public const int CaptionHeight = 20;
    public const int HeaderHeight = 2 * HeaderPadding + ArtworkHeight + TitleGap + TitleHeight + CaptionHeight;
    public const int NavigationHeight = 42;
    public const int NavigationGap = 4;
    public const int NavigationIcon = 19;
    public const int NavigationPadding = 12;
    public const int NavigationIconGap = 10;
}

/// <summary>Module-owned sidebar with a common brand row and room for module-specific controls.</summary>
public sealed class ModuleSidebar : TableLayoutPanel
{
    private readonly ModuleBrandHeader _brand;

    public ModuleSidebar(ModuleBrandHeader brand, Control body, Control? footer = null)
    {
        _brand = brand;
        AccessibleName = "Postranní panel modulu";
        TabStop = false;
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        Padding = new(ModuleLayoutTokens.SidebarPadding, 0, ModuleLayoutTokens.SidebarPadding, ModuleLayoutTokens.SidebarPadding);
        ColumnCount = 1;
        RowCount = footer is null ? 2 : 3;
        ColumnStyles.Add(new(SizeType.Percent, 100));
        RowStyles.Add(new(SizeType.Absolute, ModuleLayoutTokens.HeaderHeight));
        RowStyles.Add(new(SizeType.Percent, 100));
        Controls.Add(brand, 0, 0);
        body.Dock = DockStyle.Fill;
        body.Margin = Padding.Empty;
        body.TabIndex = 1;
        Controls.Add(body, 0, 1);
        if (footer is not null)
        {
            RowStyles.Add(new(SizeType.Absolute, ModuleLayoutTokens.NavigationHeight + ModuleLayoutTokens.NavigationGap));
            footer.Dock = DockStyle.Fill;
            footer.Margin = new(0, ModuleLayoutTokens.NavigationGap, 0, 0);
            footer.TabIndex = 2;
            Controls.Add(footer, 0, 2);
        }
        ApplyTheme(dark: true);
    }

    public void ApplyTheme(bool dark)
    {
        ControlTokens tokens = ControlTokens.For(dark);
        BackColor = tokens.Panel;
        ForeColor = tokens.Text;
        _brand.ApplyTheme(dark, tokens);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var edge = new Pen(ControlTokens.On(BackColor).Border);
        e.Graphics.DrawLine(edge, Width - 1, 0, Width - 1, Height);
    }
}

public sealed class ModuleBrandHeader : TableLayoutPanel
{
    private readonly Font _titleFont = new("Segoe UI", 13, FontStyle.Bold);
    private readonly Font _captionFont = new("Segoe UI", 9);
    private readonly Label _title;
    private readonly Label _caption;
    private readonly BrandArtwork _artwork;

    public ModuleBrandHeader(string moduleId, string title, string? caption = null)
        : this(moduleId, title, caption, false) { }

    public ModuleBrandHeader(string moduleId, string title, string? caption, bool wrapTitle)
    {
        Name = "ModuleBrandHeader";
        AccessibleName = title;
        AccessibleRole = AccessibleRole.Grouping;
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        Padding = new(0, ModuleLayoutTokens.HeaderPadding, 0, ModuleLayoutTokens.HeaderPadding);
        ColumnCount = 1;
        RowCount = 3;
        ColumnStyles.Add(new(SizeType.Percent, 100));
        RowStyles.Add(new(SizeType.Absolute, ModuleLayoutTokens.ArtworkHeight + ModuleLayoutTokens.TitleGap));
        RowStyles.Add(new(SizeType.Absolute, ModuleLayoutTokens.TitleHeight));
        RowStyles.Add(new(SizeType.Absolute, ModuleLayoutTokens.CaptionHeight));
        _artwork = new(ModuleIdentity.For(moduleId))
        {
            Name = "ModuleBrandArtwork",
            AccessibleName = $"Ilustrace modulu {title}",
            AccessibleRole = AccessibleRole.Graphic,
            Dock = DockStyle.Fill,
            Margin = new(0, 0, 0, ModuleLayoutTokens.TitleGap),
            TabStop = false
        };
        _title = new Label
        {
            Name = "ModuleBrandTitle", Text = title, Font = _titleFont, UseMnemonic = false,
            TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill, Margin = Padding.Empty, AutoEllipsis = true
        };
        _caption = new Label
        {
            Name = "ModuleBrandCaption", Text = caption, Font = _captionFont, UseMnemonic = false,
            TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill, Margin = Padding.Empty, AutoEllipsis = true
        };
        Controls.Add(_artwork, 0, 0);
        Controls.Add(_title, 0, 1);
        if (caption is not null) Controls.Add(_caption, 0, 2);
        else if (wrapTitle)
        {
            _title.AutoEllipsis = false;
            SetRowSpan(_title, 2);
        }
    }

    internal void ApplyTheme(bool dark, ControlTokens tokens)
    {
        _artwork.ApplyTheme(dark);
        BackColor = tokens.Panel;
        _title.ForeColor = tokens.Text;
        _caption.ForeColor = tokens.Muted;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _caption.Dispose();
            _titleFont.Dispose();
            _captionFont.Dispose();
        }
    }

    private sealed class BrandArtwork : Control
    {
        private readonly ModuleIdentity _identity;
        private bool _dark;

        public BrandArtwork(ModuleIdentity identity)
        {
            _identity = identity;
            DoubleBuffered = true;
            ResizeRedraw = true;
        }

        public void ApplyTheme(bool dark)
        {
            _dark = dark;
            Invalidate();
        }

        private Bitmap? _source, _scaled;
        private (Size Size, bool Dark) _scaledKey;
        private bool _vectorOnly;
        // Raster artwork rendered once per size and theme; null when the module has only vector artwork.
        private Bitmap? Raster(RectangleF bounds)
        {
            if (_vectorOnly) return null;
            _source ??= ModuleArtworkImage.CreateSource(_identity.Motif);
            if (_source is null) { _vectorOnly = true; return null; }
            Size size = Rectangle.Round(ModuleArtworkImage.Target(bounds, _source.Size)).Size;
            if (_scaled is not null && _scaledKey == (size, _dark)) return _scaled;
            _scaled?.Dispose();
            _scaledKey = (size, _dark);
            return _scaled = ModuleArtworkImage.Render(_source, size, _dark);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _scaled?.Dispose(); _source?.Dispose(); _scaled = _source = null; }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            const float aspect = 224f / 144f;
            float height = Math.Min(Height, Width / aspect);
            if (height <= 0) return;
            float width = height * aspect;
            var bounds = new RectangleF((Width - width) / 2, (Height - height) / 2, width, height);
            if (Raster(bounds) is { } image)
            {
                e.Graphics.DrawImage(image, Rectangle.Round(ModuleArtworkImage.Target(bounds, _source!.Size)));
                return;
            }
            ModuleArtworkDrawing.Draw(e.Graphics, bounds, _identity.Motif, _identity.Ink(_dark), _identity.AccentFor(_dark),
                ArtworkMode.Hero, emphasized: true);
        }
    }
}

/// <summary>Scrollable list for navigation items or contextual controls, fitted to its viewport.</summary>
public sealed class ModuleSidebarStack : FlowLayoutPanel
{
    private bool _arranging;

    public ModuleSidebarStack()
    {
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        AutoScroll = true;
        FlowDirection = FlowDirection.TopDown;
        WrapContents = false;
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        if (_arranging) return;
        _arranging = true;
        try
        {
            for (int pass = 0; pass < 2; pass++)
            {
                Size viewport = ClientSize;
                // Anticipate a vertical scrollbar on the first overflowing layout.
                int height = Padding.Vertical + Controls.Cast<Control>().Where(child => child.Visible)
                    .Sum(child => child.Margin.Vertical + (child.AutoSize ? child.GetPreferredSize(Size.Empty).Height : child.Height));
                int gutter = !VerticalScroll.Visible && height > viewport.Height ? LogicalToDeviceUnits(17) : 0;
                int width = viewport.Width - Padding.Horizontal - gutter;
                foreach (Control child in Controls)
                    if (!child.AutoSize) child.Width = Math.Max(1, width - child.Margin.Horizontal);
                base.OnLayout(levent);
                if (viewport == ClientSize) break;
            }
        }
        finally { _arranging = false; }
    }
}
