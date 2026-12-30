using System.ComponentModel;
using System.Drawing.Drawing2D;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// Heritage 1.7.0: the pages of the edited document. The selected one is large, all of them are in the strip below it. Every
/// change stays in the <see cref="PageDraft"/> until the record is saved.
/// </summary>
internal sealed class PageStage : Control
{
    private readonly FluentButton _prev = new() { Name = "ArchivistPagePrev", Text = "‹", AccessibleName = "Předchozí strana" };
    private readonly FluentButton _next = new() { Name = "ArchivistPageNext", Text = "›", AccessibleName = "Další strana" };
    private readonly FluentButton _pick = new() { Name = "ArchivistPagePick", Text = "Nahradit…", AccessibleName = "Vybrat soubor pro tuto stranu" };
    private readonly FluentButton _return = new() { Name = "ArchivistPageReturn", Text = "Vrátit obrázek", AccessibleName = "Vrátit uložený obrázek této strany" };
    private readonly FluentButton _more = new() { Name = "ArchivistPageMenu", Text = "Další akce ▾", AccessibleName = "Další akce se stranou" };
    private readonly FluentButton _start = new() { Name = "ArchivistPagesPick", Text = "Vybrat soubory…", AccessibleName = "Vybrat soubory všech stran", Primary = true };
    private readonly PagePicture _picture = new();
    private readonly PageTiles _tiles = new("ArchivistPageStrip", "Strany dokumentu", strip: true) { AddText = "Přidat strany" };
    private readonly ToolTip _tips = new();
    private readonly PagePictures _pictures = new();
    private DocumentPageView[] _shown = [];
    private PageDraft? _pages;
    private PageRef? _selected;
    private DialogTheme _look = new(true);
    private ModuleMenu? _menu;
    private bool _dropping;

    public PageStage()
    {
        Name = "ArchivistPageStage";
        AccessibleName = "Strany dokumentu";
        AccessibleRole = AccessibleRole.Grouping;
        AllowDrop = true;
        TabStop = false;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Controls.AddRange([_prev, _next, _pick, _return, _more, _picture, _tiles, _start]);
        for (int i = 0; i < Controls.Count; i++) Controls[i].TabIndex = i;
        _tiles.Pictures = _pictures;
        _pictures.Ready += () => { if (!IsDisposed) ShowPicture(); };
        _prev.Click += (_, _) => Step(-1);
        _next.Click += (_, _) => Step(1);
        _pick.Click += (_, _) => { if (_selected is { } page && PickFiles?.Invoke(false) is { Length: > 0 } files) Offer(page, files[0]); };
        _return.Click += (_, _) => { if (_selected is { } page) Change(p => p.ReturnScan(page)); };
        _more.Click += (_, _) => Open(_more, new(0, _more.Height));
        _start.Click += (_, _) => PickMore();
        _tiles.AddAsked += PickMore;
        _tiles.Picked += tile => Select(_shown[tile].Ref);
        _tiles.Moved += (from, to) => Change(p => p.Move(_shown[from].Ref, _shown[to].Ref));
        _tiles.StepAsked += Shift;
        _tiles.RemoveAsked += _ => RemoveSelected(whole: true);
        _tiles.MenuAsked += (_, at) => Open(_tiles, at);
        _tiles.FilesOffered += (files, tile) => { if (tile >= 0) Offer(_shown[tile].Ref, files[0]); else FilesAdded?.Invoke(files); };
        _picture.FilesOffered += files => { if (files.Length == 1 && _selected is { } page) Offer(page, files[0]); else FilesAdded?.Invoke(files); };
        _tips.SetToolTip(_tiles, "Stranu přesunete myší nebo Ctrl + šipka, Delete ji odebere");
    }

    /// <summary>The pages have changed.</summary>
    public event Action? Changed;
    public event Action? SelectionMoved;
    /// <summary>Files for new pages.</summary>
    public event Action<string[]>? FilesAdded;
    /// <summary>Asks for files (several or one); null when nothing was chosen or can be chosen now.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<bool, string[]?>? PickFiles { get; set; }
    /// <summary>Whether a scan may be put to a page now; says why not.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<bool>? MayChange { get; set; }
    /// <summary>A question before a picture is replaced or a page with something in it removed (heading, detail, answer).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<string, string, string, bool>? Ask { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<string, bool, int, CancellationToken, Task<Bitmap?>>? LoadPreview { set => _pictures.Load = _picture.Load = value; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<string, string?, (Bitmap? Picture, bool Loading)>? Thumbnail { set => _pictures.Thumbnail = value; }

    internal PageTiles Tiles => _tiles;
    internal PagePicture Picture => _picture;
    internal DocumentPageView? Selected => _selected is { } page ? _shown.FirstOrDefault(p => p.Ref == page) : null;
    internal bool Empty => _pages != null && _shown.Length == 0;
    internal void Came() { if (_pages != null) { _tiles.Invalidate(); ShowPicture(); } }

    public void Begin(PageDraft pages)
    {
        _pages = pages;
        _selected = null;
        Refreshed();
    }

    public void End() { _pages = null; _selected = null; _shown = []; _menu?.Close(); _tiles.Show([], -1); _picture.Show(null, false, null, ""); _pictures.Forget(); }

    /// <summary>Shows the present pages; the selected one stays, or the one that took its place.</summary>
    public void Refreshed(PageRef? select = null)
    {
        if (_pages is not { } pages) return;
        int before = _selected is { } was ? Array.FindIndex(_shown, p => p.Ref == was) : 0;
        var view = pages.View;
        var groups = new List<PageGroup>();
        var shown = new List<DocumentPageView>();
        foreach (var unit in pages.IsAccordion ? view.Panels.Select(p => new[] { p.SideA, p.SideB }.OfType<DocumentPageView>().ToArray()) : view.MainPages.Select(p => new[] { p }))
        {
            groups.Add(new(unit.Length > 1 ? Panel(unit[0].Label) : unit[0].Label, [.. unit.Select(Tile)]));
            shown.AddRange(unit);
        }
        foreach (var page in view.MainPages.Where(p => !shown.Any(s => s.Ref == p.Ref))) { groups.Add(new(page.Label, [Tile(page)])); shown.Add(page); }
        foreach (var part in view.AttachmentPages.GroupBy(p => p.Ref.ComponentId)) { groups.Add(new(part.First().ComponentLabel, [.. part.Select(Tile)])); shown.AddRange(part); }
        _shown = [.. shown];
        if (select != null) _selected = select;
        if (_selected is not { } page2 || !_shown.Any(p => p.Ref == page2)) _selected = _shown.Length == 0 ? null : _shown[Math.Clamp(before, 0, _shown.Length - 1)].Ref;
        _tiles.Show(groups, _selected is { } now ? Array.FindIndex(_shown, p => p.Ref == now) : -1);
        ShowSelected();

        PageTile Tile(DocumentPageView p) => pages.Files.TryGetValue(p.Ref, out string? file) ? new(p.Label, file, Spoken: p.Label + ", nový") : new(p.Label, null, p.RelativePath, pages.Embedded(p.Ref), p.Existence == PageExistence.Missing ? "chybí" : "bez skenu");
        static string Panel(string label) => label.EndsWith(" – líc", StringComparison.Ordinal) ? label[..^6] : label;
    }

    public void Select(PageRef page)
    {
        if (_selected == page) return;
        _selected = page;
        _tiles.Pick(Array.FindIndex(_shown, p => p.Ref == page));
        ShowSelected();
    }

    private void Step(int by)
    {
        int at = Array.FindIndex(_shown, p => p.Ref == _selected) + by;
        if (at >= 0 && at < _shown.Length) Select(_shown[at].Ref);
    }

    private void ShowSelected()
    {
        bool any = Selected != null;
        foreach (Control control in new Control[] { _prev, _next, _pick, _more, _picture, _tiles }) control.Visible = any;
        _start.Visible = !any && _pages != null;
        if (Selected is { } page)
        {
            int at = Array.FindIndex(_shown, p => p.Ref == page.Ref);
            bool has = _pages!.HasScan(page);
            _pick.Text = has ? "Nahradit…" : "Vybrat soubor…";
            _return.Visible = _pages.ScanChanged(page.Ref) && _pages.HadScan(page.Ref);
            (_prev.Enabled, _next.Enabled) = (at > 0, at < _shown.Length - 1);
            foreach (var button in (FluentButton[])[_prev, _next]) _look.Apply(button, BackColor);
        }
        else _return.Visible = false;
        ShowPicture();
        Place();
        Invalidate();
        SelectionMoved?.Invoke();
    }

    private void ShowPicture()
    {
        if (_pages is not { } pages || Selected is not { } page) { _picture.Show(null, false, null, ""); return; }
        string? file = pages.Files.GetValueOrDefault(page.Ref);
        var tile = new PageTile(page.Label, file, page.RelativePath, pages.Embedded(page.Ref));
        string noun = page.IsMainDocument && pages.IsAccordion ? "panel" : "stranu";
        _picture.Show(file ?? (page.RelativePath.Length > 0 ? page.RelativePath : null), file == null, tile.HasPicture ? _pictures.Get(tile).Picture : null,
            page.Existence == PageExistence.Missing ? "Tato strana v exempláři chybí." : $"Přetáhněte sem obrázek pro {noun} „{CatalogText.OneLine(page.Label, 60)}“,\nnebo použijte Vybrat soubor…");
    }

    // ---- Changes -----------------------------------------------------------------------------------------------------------------

    private void Change(Action<PageDraft> change, PageRef? select = null)
    {
        if (_pages is not { } pages || !Enabled) return;
        change(pages);
        Refreshed(select);
        Changed?.Invoke();
    }

    internal void Shift(int by)
    {
        if (_selected is { } page && _pages?.Neighbour(page, by) is { } other) Change(p => p.Move(page, other));
    }

    internal void Offer(PageRef page, string file)
    {
        if (MayChange?.Invoke() == false || _shown.FirstOrDefault(p => p.Ref == page) is not { } view || _pages is not { } pages) return;
        if (pages.HasScan(view) && Ask != null)
        {
            string now = pages.Files.TryGetValue(page, out string? waiting) ? Path.GetFileName(waiting) : view.FileName.Length > 0 ? view.FileName : view.RelativePath;
            if (!Ask($"Nahradit obrázek strany „{CatalogText.OneLine(view.Label, 60)}“?", $"Obrázek „{CatalogText.OneLine(now, 60)}“ nahradí „{CatalogText.OneLine(Path.GetFileName(file), 60)}“. Původní soubor zůstane na disku beze změny.", "Nahradit")) return;
        }
        Change(p => p.SetFile(page, file), page);
    }

    internal void FocusPages() { if (_start.Visible) _start.Focus(); else _tiles.Focus(); }

    internal void PickMore() { if (PickFiles?.Invoke(true) is { Length: > 0 } files) FilesAdded?.Invoke(files); }

    internal void RemoveSelected(bool whole)
    {
        if (Selected is not { } page || _pages is not { } pages) return;
        var other = whole && page.IsMainDocument ? pages.OtherSide(page.Ref) : null;
        var gone = _shown.Where(p => p.Ref == page.Ref || p.Ref == other).ToArray();
        if (gone.Any(p => pages.HasScan(p) || p.Note.Length > 0) && Ask != null &&
            !Ask(other != null ? "Odebrat celý panel?" : $"Odebrat „{CatalogText.OneLine(page.Label, 60)}“?", (other != null ? "Z dokumentu zmizí líc i rub panelu. " : "Z dokumentu zmizí tato strana i s poznámkou. ") + "Soubory na disku zůstanou. Do uložení jde změnu vrátit.", "Odebrat")) return;
        Change(p => p.Remove(page.Ref, whole && page.IsMainDocument));
    }

    internal ModuleMenu? BuildMenu()
    {
        if (_pages is not { } pages || Selected is not { } page) return null;
        var menu = new ModuleMenu(_look);
        bool main = page.IsMainDocument, panel = main && pages.IsAccordion;
        var pageRef = page.Ref;
        string noun = panel ? "panel" : "stranu";
        if (main) menu.Add("ArchivistPageTitle", page.IsCover ? "Titulní strana ✓" : "Nastavit jako titulní", () => Change(p => p.SetCover(pageRef)), enabled: !page.IsCover);
        menu.Add("ArchivistPageLeft", $"Přesunout {noun} vlevo", () => Shift(-1), "Ctrl+←", pages.Neighbour(pageRef, -1) != null);
        menu.Add("ArchivistPageRight", $"Přesunout {noun} vpravo", () => Shift(1), "Ctrl+→", pages.Neighbour(pageRef, 1) != null);
        if (panel)
        {
            if (pages.OtherSide(pageRef) != null) menu.Add("ArchivistPageSwap", "Prohodit líc a rub", () => Change(p => p.SwapSides(pageRef)));
            else menu.Add("ArchivistPageAddBack", "Přidat rub panelu", () => { if (_pages?.AddBack(pageRef) is { } back) { Refreshed(back); Changed?.Invoke(); } });
        }
        if (main) menu.Add("ArchivistPageAddEmpty", panel ? "Přidat panel bez skenu" : "Přidat stranu bez skenu", () => { if (_pages?.AddEmpty(pageRef) is { } added) { Refreshed(added); Changed?.Invoke(); } });
        menu.Items.Add(new ToolStripSeparator());
        menu.Add("ArchivistPageUnlink", "Odpojit obrázek", () => Change(p => p.Unlink(pageRef)), enabled: pages.HasScan(page));
        if (panel && pages.OtherSide(pageRef) != null) menu.Add("ArchivistPageRemoveSide", page.Side == "B" ? "Odebrat jen rub…" : "Odebrat jen líc…", () => RemoveSelected(whole: false));
        menu.Add("ArchivistPageRemove", panel ? "Odebrat panel…" : "Odebrat stranu…", () => RemoveSelected(whole: true), "Delete");
        return menu;
    }

    private void Open(Control over, Point at) { _menu?.Dispose(); _menu = BuildMenu(); _menu?.Show(over, at); }

    // ---- Layout -------------------------------------------------------------------------------------------------------------------

    private int Px(int logical) => LogicalToDeviceUnits(logical);
    private int Line => TextRenderer.MeasureText("Ágj", Font).Height;
    private bool Counts => Width >= Px(560);
    /// <summary>The height for a width when the form is in one column.</summary>
    public int HeightFor(int width) => Px(42) + Math.Clamp(width * 2 / 3, Px(170), Px(420)) + Px(12) + StripHeight(Px(700));
    private int StripHeight(int height) => Px(height >= Px(640) ? 132 : height >= Px(440) ? 108 : 92) + Px(10);

    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Place(); }

    private Rectangle Room => new(0, Px(42), Math.Max(1, Width - 1), Math.Max(Px(60), Height - Px(42) - 1));

    private void Place()
    {
        int h = Px(34), right = Width;
        _more.SetBounds(right - Px(116), 0, Px(116), h); right = _more.Left - Px(8);
        int pick = Px(_pick.Text.Length > 10 ? 132 : 98);
        _pick.SetBounds(right - pick, 0, pick, h); right = _pick.Left - Px(8);
        if (_return.Visible) { _return.SetBounds(right - Px(118), 0, Px(118), h); right = _return.Left - Px(8); }
        bool counts = Counts && Selected != null;
        _prev.Visible = _next.Visible = counts;
        if (counts)
        {
            _next.SetBounds(right - h, 0, h, h);
            _prev.SetBounds(_next.Left - CountWidth - h, 0, h, h);
        }
        int strip = StripHeight(Height);
        _tiles.SetBounds(0, Math.Max(0, Height - strip), Width, strip);
        _picture.SetBounds(0, Px(42), Width, Math.Max(Px(40), _tiles.Top - Px(12) - Px(42)));
        var room = Room;
        int middle = room.Y + room.Height / 2;
        _start.SetBounds((Width - Px(158)) / 2, middle + Px(46), Px(158), Px(38));
    }

    private const string Help = "Seřadí se podle názvu souboru. Pořadí zkontrolujete před přidáním a kdykoli později ho změníte myší.";
    private const TextFormatFlags Centre = TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;

    private Rectangle HelpArea(Rectangle room, int bottom)
    {
        int width = Math.Max(Px(60), Math.Min(room.Width - Px(24), Px(460)));
        int height = TextRenderer.MeasureText(Help, Font, new Size(width, int.MaxValue), Centre).Height;
        return new(room.X + (room.Width - width) / 2, bottom - height, width, height);
    }

    private string CountText => $"{Array.FindIndex(_shown, p => p.Ref == _selected) + 1} z {_shown.Length}";
    private int CountWidth => TextRenderer.MeasureText($"{_shown.Length} z {_shown.Length}", Font).Width + Px(12);

    public void ApplyTheme(DialogTheme look)
    {
        _look = look;
        BackColor = RecordEditor.Surface(look);
        ForeColor = look.Tokens.Text;
        foreach (var button in (FluentButton[])[_prev, _next, _pick, _return, _more, _start]) look.Apply(button, BackColor);
        _picture.ApplyTheme(look);
        _tiles.ApplyTheme(look, BackColor);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var tokens = _look.Tokens;
        if (_pages is not { } pages) return;
        const TextFormatFlags Row = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        using var bold = new Font(Font, FontStyle.Bold);
        string caption, note;
        int end = Width;
        if (Selected is { } page)
        {
            bool fresh = pages.Files.TryGetValue(page.Ref, out string? file);
            caption = page.IsMainDocument ? page.Label : page.ComponentLabel == page.Label ? page.Label : $"{page.ComponentLabel}: {page.Label}";
            note = fresh ? $"Nový: {Path.GetFileName(file)}" : page.FileName.Length > 0 ? page.FileName : page.RelativePath.Length > 0 ? Path.GetFileName(page.RelativePath) : pages.Embedded(page.Ref) != null ? "obrázek vložený v katalogu" : "bez skenu";
            if (page.IsCover) note = "titulní · " + note;
            end = (_prev.Visible ? _prev.Left : _return.Visible ? _return.Left : _pick.Left) - Px(8);
            if (_prev.Visible) TextRenderer.DrawText(g, CountText, Font, Rectangle.FromLTRB(_prev.Right, 0, _next.Left, Px(34)), tokens.Muted, Row | TextFormatFlags.HorizontalCenter);
        }
        else (caption, note) = (pages.Kind switch { "accordionFold" => "Panely leporela", "booklet" => "Strany brožury", "book" => "Strany knihy", _ => "Strany dokumentu" }, "zatím žádné");
        int width = Math.Min(TextRenderer.MeasureText(caption, bold).Width, Math.Max(0, end));
        TextRenderer.DrawText(g, caption, bold, new Rectangle(0, 0, width, Px(34)), _look.Ink, Row);
        if (end - width > Px(40)) TextRenderer.DrawText(g, CatalogText.OneLine(note, 120), Font, new Rectangle(width + Px(4), 0, end - width - Px(4), Px(34)), tokens.Muted, Row);
        if (Selected != null) return;

        var room = Room;
        using (var fill = new SolidBrush(_dropping ? GalleryView.Mix(tokens.Canvas, _look.Accent, 24) : tokens.Canvas)) g.FillRectangle(fill, room);
        using (var pen = new Pen(_dropping ? _look.Accent : tokens.Muted, Px(_dropping ? 2 : 1)) { DashStyle = DashStyle.Dash }) g.DrawRectangle(pen, room);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int line = Line, above = _start.Top - Px(12);
        // Measured from the button up, so that a narrow window wraps the texts instead of drawing them over each other.
        using var large = new Font(Font.FontFamily, Font.SizeInPoints * 1.45f, FontStyle.Bold);
        var help = HelpArea(room, above);
        string title = _dropping ? "Pustit jako strany tohoto dokumentu" : pages.IsAccordion ? "Přetáhněte sem všechny panely najednou" : "Přetáhněte sem všechny strany najednou";
        int tall = TextRenderer.MeasureText(g, title, large, new Size(room.Width - Px(16), int.MaxValue), Centre).Height;
        var head = new Rectangle(room.X + Px(8), help.Top - Px(6) - tall, room.Width - Px(16), tall);
        if (head.Top - room.Top > Px(84)) PageGlyph.Draw(g, new(room.X + room.Width / 2 - Px(34), head.Top - Px(74), Px(68), Px(60)), pages.Kind, _look.Ink, Px(3));
        TextRenderer.DrawText(g, title, large, head, tokens.Text, Centre);
        TextRenderer.DrawText(g, Help, Font, help, tokens.Muted, Centre);
        TextRenderer.DrawText(g, "Skeny nemáte? Záznam uložíte i bez nich a strany přidáte později.", Font, new Rectangle(room.X + Px(8), _start.Bottom + Px(12), room.Width - Px(16), 2 * line), tokens.Muted, Centre);
    }

    protected override void OnDragEnter(DragEventArgs e)
    {
        base.OnDragEnter(e);
        bool ok = Enabled && PageTiles.Images(e.Data).Length > 0;
        e.Effect = ok ? DragDropEffects.Copy : DragDropEffects.None;
        if (ok != _dropping) { _dropping = ok; Invalidate(); }
    }
    protected override void OnDragLeave(EventArgs e) { base.OnDragLeave(e); _dropping = false; Invalidate(); }
    protected override void OnDragDrop(DragEventArgs e)
    {
        base.OnDragDrop(e);
        _dropping = false;
        Invalidate();
        if (Enabled && PageTiles.Images(e.Data) is { Length: > 0 } files) FileDrop.Then(this, () => FilesAdded?.Invoke(files));
    }

    /// <summary>The same steps as a drop from Explorer, for a test.</summary>
    internal void SimulateDrop(IDataObject data)
    {
        var at = PointToScreen(new Point(Width / 2, Height / 2));
        OnDragEnter(new DragEventArgs(data, 1, at.X, at.Y, DragDropEffects.Copy, DragDropEffects.None));
        OnDragDrop(new DragEventArgs(data, 1, at.X, at.Y, DragDropEffects.Copy, DragDropEffects.Copy));
        Application.DoEvents();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _menu?.Dispose(); _tips.Dispose(); }
        base.Dispose(disposing);
        if (disposing) _pictures.Dispose();
    }
}

/// <summary>One picture as large as its room. The small one is shown until the sharp one is loaded.</summary>
internal sealed class PagePicture : Control
{
    private const int Step = 256, Largest = 2048;
    private readonly FittedPicture _fitted = new();
    private readonly System.Windows.Forms.Timer _later = new() { Interval = 200 };
    private DialogTheme _look = new(true);
    private Bitmap? _sharp, _small;
    private CancellationTokenSource? _loading;
    private string? _path;
    private string _text = "";
    private bool _relative, _failed, _dropping;
    private int _edge;

    public PagePicture()
    {
        Name = "ArchivistPagePicture";
        AccessibleRole = AccessibleRole.Graphic;
        AllowDrop = true;
        TabStop = false;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        _later.Tick += (_, _) => { _later.Stop(); Sharpen(); };
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<string, bool, int, CancellationToken, Task<Bitmap?>>? Load { get; set; }
    public event Action<string[]>? FilesOffered;
    /// <summary>The longer side of the loaded picture, for a test.</summary>
    internal int SharpEdge => _sharp == null ? 0 : Math.Max(_sharp.Width, _sharp.Height);

    /// <param name="small">A thumbnail that belongs to its owner, shown for the moment.</param>
    /// <param name="text">What is said when there is no picture.</param>
    public void Show(string? path, bool relative, Bitmap? small, string text)
    {
        _small = small;
        bool same = path == _path && relative == _relative;
        AccessibleName = path == null ? text : "Obrázek strany";
        if (!same)
        {
            _loading?.Cancel();
            (_path, _relative, _failed, _edge) = (path, relative, false, 0);
            _fitted.Forget();
            _sharp?.Dispose();
            _sharp = null;
            Sharpen();
        }
        if (same && _sharp != null && _text == text) return;
        _text = text;
        Invalidate();
    }

    private void Sharpen()
    {
        if (_path is not { } path || Load is not { } load || _failed || IsDisposed || Width < 2) return;
        int wanted = Math.Min(Largest, (Math.Max(Width, Height) + Step - 1) / Step * Step);
        if (wanted <= _edge || _sharp != null && SharpEdge < _edge) return;
        _loading?.Cancel();
        var stop = _loading = new CancellationTokenSource();
        _edge = wanted;
        _ = Read();
        async Task Read()
        {
            Bitmap? bitmap = null;
            try { bitmap = await load(path, _relative, wanted, stop.Token); } catch (Exception) { } // shown below as a picture that cannot be read
            if (stop.IsCancellationRequested || IsDisposed) { bitmap?.Dispose(); return; }
            if (bitmap == null) _failed = _sharp == null;
            else { _fitted.Forget(); _sharp?.Dispose(); _sharp = bitmap; }
            Invalidate();
        }
    }

    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); _later.Stop(); _later.Start(); }

    public void ApplyTheme(DialogTheme look) { _look = look; BackColor = RecordEditor.Surface(look); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var tokens = _look.Tokens;
        var frame = new Rectangle(0, 0, Width - 1, Height - 1);
        bool picture = _sharp != null || _small != null;
        using (var fill = new SolidBrush(_dropping ? GalleryView.Mix(tokens.Canvas, _look.Accent, 24) : tokens.Canvas)) g.FillRectangle(fill, frame);
        var inner = Rectangle.Inflate(frame, -LogicalToDeviceUnits(10), -LogicalToDeviceUnits(10));
        if (_sharp != null) _fitted.Draw(g, _sharp, inner);
        else if (_small != null) RecordImageStrip.DrawAspectFit(g, _small, inner);
        else TextRenderer.DrawText(g, _path == null ? _text : _failed ? "Náhled nelze zobrazit." : "Načítám náhled…", Font, inner, tokens.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        using var pen = new Pen(_dropping ? _look.Accent : picture ? tokens.Border : tokens.Muted, LogicalToDeviceUnits(_dropping ? 2 : 1)) { DashStyle = picture && !_dropping ? DashStyle.Solid : DashStyle.Dash };
        g.DrawRectangle(pen, frame);
    }

    protected override void OnDragEnter(DragEventArgs e)
    {
        base.OnDragEnter(e);
        _dropping = Enabled && PageTiles.Images(e.Data).Length > 0;
        e.Effect = _dropping ? DragDropEffects.Copy : DragDropEffects.None;
        Invalidate();
    }
    protected override void OnDragLeave(EventArgs e) { base.OnDragLeave(e); _dropping = false; Invalidate(); }
    protected override void OnDragDrop(DragEventArgs e)
    {
        base.OnDragDrop(e);
        _dropping = false;
        Invalidate();
        if (Enabled && PageTiles.Images(e.Data) is { Length: > 0 } files) FileDrop.Then(this, () => FilesOffered?.Invoke(files));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _later.Dispose(); _loading?.Cancel(); _fitted.Dispose(); _sharp?.Dispose(); _sharp = null; }
        base.Dispose(disposing);
    }
}

/// <summary>Simple signs of the kinds of a multi-page document.</summary>
internal static class PageGlyph
{
    public static void Draw(Graphics g, Rectangle area, string kind, Color ink, float stroke)
    {
        float h = area.Height, w = Math.Min(area.Width, h * 1.25f), x = area.X + (area.Width - w) / 2, y = area.Y;
        using var pen = new Pen(ink, stroke) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        PointF At(float px, float py) => new(x + w * px, y + h * py);
        void Shape(params float[] p) => g.DrawPolygon(pen, [.. Enumerable.Range(0, p.Length / 2).Select(i => At(p[2 * i], p[2 * i + 1]))]);
        void Stroke(params float[] p) => g.DrawLines(pen, [.. Enumerable.Range(0, p.Length / 2).Select(i => At(p[2 * i], p[2 * i + 1]))]);
        switch (kind)
        {
            case "accordionFold": Shape(0, .2f, .33f, .05f, .67f, .2f, 1, .05f, 1, .8f, .67f, .95f, .33f, .8f, 0, .95f); Stroke(.33f, .05f, .33f, .8f); Stroke(.67f, .2f, .67f, .95f); break;
            case "booklet": Shape(.5f, .2f, .3f, .1f, 0, .1f, 0, .82f, .3f, .82f, .5f, .92f, .7f, .82f, 1, .82f, 1, .1f, .7f, .1f); Stroke(.5f, .2f, .5f, .92f); break;
            case "book": Shape(.14f, .04f, .86f, .04f, .86f, .96f, .14f, .96f); Stroke(.3f, .04f, .3f, .8f); Stroke(.14f, .8f, .86f, .8f); break;
            case "image": Shape(0, .12f, 1, .12f, 1, .88f, 0, .88f); Stroke(.04f, .74f, .3f, .46f, .5f, .66f, .68f, .4f, .96f, .74f); break;
            default: Shape(.3f, .04f, .9f, .04f, .9f, .78f, .3f, .78f); Stroke(.3f, .2f, .12f, .2f, .12f, .96f, .7f, .96f, .7f, .78f); break;
        }
    }
}
