using System.Drawing.Drawing2D;
using RadimHub.Controls;
using SkiaSharp;

namespace RadimHub.Mastermind;

internal sealed class IconGalleryDialog : Form
{
    private readonly ManagedMaps store;
    private readonly Func<Library> readLibrary;
    private readonly Func<Func<Library, Library>, bool> updateLibrary;
    private readonly bool dark;
    private readonly Color accent;

    private readonly FluentTextBox searchBox = new() { Dock = DockStyle.Fill, PlaceholderText = "Hledat ikonu…", Height = 30 };
    private readonly FluentComboBox categoryBox = new() { Dock = DockStyle.Right, Width = 170, DropDownStyle = ComboBoxStyle.DropDownList, Height = 30 };
    private readonly FlowLayoutPanel grid = new() { Dock = DockStyle.Fill, AutoScroll = true, WrapContents = true, Padding = new(6) };
    private readonly Label statusLabel = new() { Dock = DockStyle.Left, AutoSize = true, TextAlign = ContentAlignment.MiddleLeft };

    public NodeIcon? SelectedIcon { get; private set; }
    public bool RemoveRequested { get; private set; }

    public IconGalleryDialog(
        ManagedMaps store,
        Func<Library> readLibrary,
        Func<Func<Library, Library>, bool> updateLibrary,
        NodeIcon? currentIcon,
        bool dark,
        Color accent)
    {
        this.store = store;
        this.readLibrary = readLibrary;
        this.updateLibrary = updateLibrary;
        this.dark = dark;
        this.accent = accent;
        SelectedIcon = currentIcon;

        Text = "Knihovna ikon";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(640, 480);

        var t = ControlTokens.For(dark);
        BackColor = t.Panel;
        ForeColor = t.Text;

        categoryBox.Items.AddRange([
            "Všechny kategorie",
            "★ Oblíbené",
            "Vlastní PNG",
            "Stav",
            "Priority",
            "Myšlenky",
            "Plánování",
            "Technologie",
            "Organizace"
        ]);
        categoryBox.SelectedIndex = 0;

        var topBar = new Panel { Dock = DockStyle.Top, Height = 44, Padding = new(10, 8, 10, 6), BackColor = t.Panel };
        var spacer = new Panel { Dock = DockStyle.Right, Width = 8, BackColor = t.Panel };
        topBar.Controls.AddRange([searchBox, spacer, categoryBox]);

        var bottomBar = new Panel { Dock = DockStyle.Bottom, Height = 48, Padding = new(10, 8, 10, 8), BackColor = t.Panel };
        var importBtn = new FluentButton { Text = "Importovat PNG…", AutoSize = true, Height = 30, Dock = DockStyle.Left };
        var removeBtn = new FluentButton { Text = "Odebrat ikonu z uzlu", AutoSize = true, Height = 30, Dock = DockStyle.Right };
        var cancelBtn = new FluentButton { Text = "Zavřít", AutoSize = true, Height = 30, Dock = DockStyle.Right, DialogResult = DialogResult.Cancel };
        var gap1 = new Panel { Dock = DockStyle.Right, Width = 8, BackColor = t.Panel };
        var gap2 = new Panel { Dock = DockStyle.Left, Width = 10, BackColor = t.Panel };

        importBtn.Click += (_, _) => ImportPng();
        removeBtn.Click += (_, _) => { SelectedIcon = null; RemoveRequested = true; DialogResult = DialogResult.OK; Close(); };

        bottomBar.Controls.AddRange([statusLabel, gap2, importBtn, removeBtn, gap1, cancelBtn]);
        CancelButton = cancelBtn;

        grid.BackColor = t.Canvas;
        Controls.AddRange([grid, topBar, bottomBar]);

        searchBox.TextChanged += (_, _) => RebuildGrid();
        categoryBox.SelectedIndexChanged += (_, _) => RebuildGrid();

        RebuildGrid();
    }

    private void ImportPng()
    {
        using var open = new OpenFileDialog
        {
            Title = "Importovat vlastní PNG ikonu",
            Filter = "PNG obrázky (*.png)|*.png",
            CheckFileExists = true
        };
        if (open.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            byte[] bytes = File.ReadAllBytes(open.FileName);
            string baseName = Path.GetFileNameWithoutExtension(open.FileName);
            var validated = IconLibrary.LoadAndValidatePng(bytes, baseName);
            store.WriteCustomIcon(validated);
            var entry = new LibraryIconEntry(validated.Sha256, validated.Name, validated.Width, validated.Height);
            if (updateLibrary(l =>
            {
                var existing = (l.CustomIcons ?? []).FirstOrDefault(i => i.Sha256 == entry.Sha256);
                if (existing != null) return l;
                if ((l.CustomIcons?.Length ?? 0) >= ManagedMaps.IconLimit)
                    throw new InvalidDataException($"Knihovna pojme nejvýše {ManagedMaps.IconLimit} vlastních ikon.");
                return l with { CustomIcons = [.. (l.CustomIcons ?? []), entry] };
            }))
            {
                RebuildGrid();
            }
        }
        catch (Exception ex) when (MapFile.Expected(ex))
        {
            MessageBox.Show(this, $"Ikonu nelze importovat.\n{ex.Message}", "Mastermind", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void DeleteCustomIcon(LibraryIconEntry entry)
    {
        if (MessageBox.Show(this,
            $"Odebrat vlastní ikonu „{entry.Name}“ z knihovny?\nExistující mapy, které ji již obsahují, zůstanou nezměněny.",
            "Mastermind", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;
        if (updateLibrary(l => l with
        {
            CustomIcons = (l.CustomIcons ?? []).Where(i => i.Sha256 != entry.Sha256).ToArray(),
            FavoriteIcons = (l.FavoriteIcons ?? []).Where(k => k != "custom:" + entry.Sha256).ToArray()
        }))
        {
            try { store.DeleteCustomIcon(entry.Sha256); } catch { }
            RebuildGrid();
        }
    }

    private void RebuildGrid()
    {
        grid.SuspendLayout();
        try
        {
            while (grid.Controls.Count > 0)
            {
                var c = grid.Controls[0];
                grid.Controls.RemoveAt(0);
                c.Dispose();
            }

            var lib = readLibrary();
            string q = searchBox.Text.Trim();
            int catIdx = categoryBox.SelectedIndex;
            int shown = 0;

            void AddTile(string key, string label, NodeIcon icon, bool isCustom, LibraryIconEntry? customEntry = null)
            {
                bool fav = lib.IsFavoriteIcon(key);
                if (catIdx == 1 && !fav) return;
                bool active = SelectedIcon != null && SelectedIcon.FavoriteKey == key;
                var tile = new IconTile(label, icon, fav, active, isCustom, dark, accent,
                    onSelect: () => { SelectedIcon = icon; RemoveRequested = false; DialogResult = DialogResult.OK; Close(); },
                    onToggleFav: () => { updateLibrary(l => l.ToggleFavoriteIcon(key)); RebuildGrid(); },
                    onDelete: customEntry != null ? () => DeleteCustomIcon(customEntry) : null);
                grid.Controls.Add(tile);
                shown++;
            }

            // Custom icons first if showing all, favorites, or custom
            if (catIdx is 0 or 1 or 2)
            {
                foreach (var ci in lib.CustomIcons ?? [])
                {
                    if (q.Length > 0 && !ci.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)) continue;
                    var bytes = store.ReadCustomIconBytes(ci.Sha256);
                    if (bytes == null) continue;
                    var icon = NodeIcon.FromCustom(ci.ToRef(bytes));
                    AddTile("custom:" + ci.Sha256, ci.Name, icon, isCustom: true, customEntry: ci);
                }
            }

            // Built-in vector icons
            if (catIdx != 2)
            {
                IconCategory? filterCat = catIdx switch
                {
                    3 => IconCategory.Status,
                    4 => IconCategory.Priority,
                    5 => IconCategory.Ideas,
                    6 => IconCategory.Planning,
                    7 => IconCategory.Technology,
                    8 => IconCategory.Organization,
                    _ => null
                };
                foreach (var bi in IconLibrary.BuiltIn)
                {
                    if (filterCat.HasValue && bi.Category != filterCat.Value) continue;
                    if (q.Length > 0
                        && !bi.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                        && !bi.Keywords.Contains(q, StringComparison.CurrentCultureIgnoreCase))
                        continue;
                    AddTile("builtin:" + bi.Id, bi.Name, NodeIcon.FromBuiltIn(bi.Id), isCustom: false);
                }
            }

            statusLabel.Text = $"{shown} ikon";
        }
        finally { grid.ResumeLayout(); }
    }

    private sealed class IconTile : Control
    {
        private readonly string label;
        private readonly NodeIcon icon;
        private readonly bool favorite;
        private readonly bool selected;
        private readonly bool isCustom;
        private readonly bool dark;
        private readonly Color accent;
        private readonly Action onSelect;
        private readonly Action onToggleFav;
        private readonly Action? onDelete;
        private bool hovered;
        private bool hoverFav;
        private bool hoverDel;
        private Bitmap? cachedPreview;

        public IconTile(string label, NodeIcon icon, bool favorite, bool selected, bool isCustom, bool dark, Color accent,
            Action onSelect, Action onToggleFav, Action? onDelete)
        {
            this.label = label;
            this.icon = icon;
            this.favorite = favorite;
            this.selected = selected;
            this.isCustom = isCustom;
            this.dark = dark;
            this.accent = accent;
            this.onSelect = onSelect;
            this.onToggleFav = onToggleFav;
            this.onDelete = onDelete;
            Size = new Size(92, 74);
            Margin = new Padding(4);
            Cursor = Cursors.Hand;
            AccessibleName = label;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        }

        private Rectangle FavRect => new(4, 4, 18, 18);
        private Rectangle DelRect => new(Width - 22, 4, 18, 18);

        protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = hoverFav = hoverDel = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool f = FavRect.Contains(e.Location);
            bool d = isCustom && DelRect.Contains(e.Location);
            if (f != hoverFav || d != hoverDel) { hoverFav = f; hoverDel = d; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            if (FavRect.Contains(e.Location)) { onToggleFav(); return; }
            if (isCustom && onDelete != null && DelRect.Contains(e.Location)) { onDelete(); return; }
            onSelect();
        }

        private Bitmap RenderPreview()
        {
            if (cachedPreview != null) return cachedPreview;
            var info = new SKImageInfo(32, 32, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var surface = SKSurface.Create(info);
            surface.Canvas.Clear(SKColors.Transparent);
            var t = ControlTokens.For(dark);
            var ink = new SKColor(t.Text.R, t.Text.G, t.Text.B);
            IconLibrary.DrawNodeIcon(surface.Canvas, icon, SKRect.Create(2, 2, 28, 28), ink);
            using var img = surface.Snapshot();
            using var data = img.Encode(SKEncodedImageFormat.Png, 100);
            using var ms = new MemoryStream(data.ToArray());
            using var loaded = Image.FromStream(ms);
            cachedPreview = new Bitmap(loaded);
            return cachedPreview;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var t = ControlTokens.For(dark);
            g.Clear(t.Canvas);

            var card = Rectangle.Inflate(ClientRectangle, -1, -1);
            Color fill = selected ? UiChrome.Blend(t.Raised, accent, 24) : hovered ? UiChrome.Blend(t.Raised, accent, 10) : t.Raised;
            Color border = selected ? accent : hovered ? UiChrome.Blend(t.Border, accent, 55) : t.Border;
            using (var bg = new SolidBrush(fill)) g.FillRoundedRectangle(bg, card, new Size(8, 8));
            using (var pen = new Pen(border, selected ? 1.8f : 1f)) g.DrawRoundedRectangle(pen, card, new Size(8, 8));

            var bmp = RenderPreview();
            g.DrawImage(bmp, new Rectangle((Width - 28) / 2, 12, 28, 28));

            if (favorite || hovered)
            {
                using var starFont = new Font("Segoe UI Symbol", 9.5f);
                TextRenderer.DrawText(g, favorite ? "★" : "☆", starFont, FavRect,
                    favorite ? Color.Goldenrod : (hoverFav ? accent : t.Muted),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            if (isCustom && hovered)
            {
                using var delFont = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                TextRenderer.DrawText(g, "×", delFont, DelRect, hoverDel ? t.Error : t.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }

            var textRect = new Rectangle(4, Height - 24, Width - 8, 20);
            using var font = new Font("Segoe UI", 8f, selected ? FontStyle.Bold : FontStyle.Regular);
            TextRenderer.DrawText(g, label, font, textRect, t.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { cachedPreview?.Dispose(); cachedPreview = null; }
            base.Dispose(disposing);
        }
    }
}
