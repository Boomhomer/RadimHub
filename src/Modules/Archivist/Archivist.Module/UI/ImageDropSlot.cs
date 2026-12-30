using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// Heritage 1.2.0 RV-11: the place for one side of a record in the editor. A file dropped from Explorer or chosen with the
/// button is only remembered and previewed; the editor stores it with the record (by the R3 path) after the save, and a
/// cancel leaves no trace. The stored image stays shown until it is replaced.
/// </summary>
internal sealed class ImageDropSlot : Control
{
    private readonly FluentButton _pick, _remove, _undo;
    private DialogTheme _look = new(true);
    private Bitmap? _preview;
    private readonly FittedPicture _fitted = new();
    private readonly System.Windows.Forms.Timer _sharper = new() { Interval = 200 };
    private CancellationTokenSource? _loading;
    private bool _hover, _active, _failed;
    private string _state = "";
    private string? _storedPath, _path;
    private bool _relative;
    /// <summary>The longer side asked for last, and the one the shown preview was asked with; zero when there is none.</summary>
    private int _edge, _shownEdge;

    public ImageDropSlot(string role, string caption)
    {
        Role = role;
        Caption = caption;
        Name = "ArchivistEditorImage." + role;
        AccessibleName = caption + " – cíl pro přetažení obrázku";
        AccessibleRole = AccessibleRole.Grouping;
        AllowDrop = true;
        TabStop = false; // only its buttons take the focus
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        _pick = new() { Name = Name + ".pick", Text = "Vybrat soubor…", AccessibleName = caption + ": vybrat soubor" };
        _remove = new() { Name = Name + ".remove", Text = "Odebrat", AccessibleName = caption + ": odebrat obrázek", Visible = false };
        _undo = new() { Name = Name + ".undo", Text = "Vrátit", AccessibleName = caption + ": vrátit změnu obrázku", Visible = false };
        _pick.Click += (_, _) => PickAsked?.Invoke(this);
        _remove.Click += (_, _) => RequestRemove();
        _undo.Click += (_, _) => { Clear(); Changed?.Invoke(); };
        _sharper.Tick += (_, _) => { _sharper.Stop(); Sharpen(); };
        Controls.AddRange([_pick, _remove, _undo]);
    }

    public string Role { get; }
    public string Caption { get; }
    /// <summary>The file that will be stored with the record, or null.</summary>
    public string? Pending { get; private set; }
    /// <summary>HER-13-01B: true when the user chose to unlink the stored image on save (never deletes disk file).</summary>
    public bool PendingRemove { get; private set; }
    /// <summary>The name of the stored image, or null when the record has none.</summary>
    public string? Stored { get; private set; }
    internal string State => _state;
    internal bool Hovered => _hover;
    /// <summary>No image will belong to this side after the save.</summary>
    internal bool Missing => Pending == null && (Stored == null || PendingRemove);
    internal Bitmap? Preview => _preview;
    /// <summary>The longer side of the shown preview, for a test.</summary>
    internal int PreviewEdge => _preview == null ? 0 : Math.Max(_preview.Width, _preview.Height);

    /// <summary>HER 1.6.0: the side shown large. The other one only feeds its small picture.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Active
    {
        get => _active;
        set { _active = Visible = value; Sharpen(); }
    }

    /// <summary>A file was dropped; the editor decides whether it replaces anything.</summary>
    public event Action<ImageDropSlot, string>? FileOffered;
    public event Action<ImageDropSlot>? PickAsked;
    public event Action? Changed;
    /// <summary>The picture or the state is another one, so the small picture has to be drawn again.</summary>
    internal event Action? Redrawn;
    internal void Offer(string file) => FileOffered?.Invoke(this, file);
    internal void AskPick() => PickAsked?.Invoke(this);

    /// <summary>Gives a bitmap of a file for the preview, with the longer side of at most the given pixels; null when it cannot be shown.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Func<string, bool, int, CancellationToken, Task<Bitmap?>>? LoadPreview { get; set; }

    /// <param name="stored">The name of the stored image or null.</param>
    /// <param name="storedPath">Its path below the media folder, when it is a file.</param>
    public void Begin(string? stored, string? storedPath)
    {
        Stored = stored;
        _storedPath = storedPath;
        Pending = null;
        PendingRemove = false;
        Show(storedPath, relative: true);
    }

    public void End() { Pending = null; PendingRemove = false; Stored = null; _storedPath = _path = null; _sharper.Stop(); _loading?.Cancel(); SetPreview(null, 0); }

    public void Accept(string file)
    {
        Pending = file;
        PendingRemove = false;
        Show(file, relative: false);
        Changed?.Invoke();
    }

    internal void RequestRemove()
    {
        if (Stored == null || PendingRemove) return;
        Pending = null;
        PendingRemove = true;
        Show(null, relative: true);
        Changed?.Invoke();
    }

    private void Clear()
    {
        Pending = null;
        PendingRemove = false;
        Show(_storedPath, relative: true);
    }

    private void Show(string? path, bool relative)
    {
        _loading?.Cancel();
        _loading = null;
        _sharper.Stop();
        (_path, _relative, _failed) = (path, relative, false);
        SetPreview(null, 0);
        _remove.Visible = Stored != null && Pending == null && !PendingRemove;
        _undo.Visible = Pending != null || PendingRemove;
        _pick.Text = Missing ? "Vybrat soubor…" : "Nahradit…";
        _state = Pending != null ? $"Nový: {CatalogText.OneLine(Path.GetFileName(Pending), 60)} · připojí se po uložení"
            : PendingRemove ? "Obrázek se po uložení odpojí (soubor na disku zůstane)"
            : Stored != null ? $"Uloženo: {CatalogText.OneLine(Stored, 60)}"
            : $"Přetáhněte sem obrázek pro {Caption.ToLowerInvariant()}";
        AccessibleDescription = _state;
        PlaceButtons(); Invalidate(); Redrawn?.Invoke();
        Sharpen();
    }

    /// <summary>
    /// Loads the preview as large as the side is shown. The smaller one stays on the screen until the sharper one comes, and
    /// a picture whose original has no more pixels is not read again. The steps keep a resized window from loading every size.
    /// </summary>
    private void Sharpen()
    {
        if (_path is not { } path || LoadPreview is not { } load || _failed || IsDisposed) return;
        const int Step = 256, Largest = 2048;
        int wanted = Px(Thumbnail);
        if (_active) wanted = Math.Max(wanted, Math.Min(Largest, (Math.Max(Frame.Width, Frame.Height) + Step - 1) / Step * Step));
        if (wanted <= _edge || _preview != null && Math.Max(_preview.Width, _preview.Height) < _shownEdge) return;
        _loading?.Cancel();
        var cts = _loading = new CancellationTokenSource();
        _edge = wanted;
        _ = Load();
        async Task Load()
        {
            Bitmap? bitmap = null;
            try { bitmap = await load(path, _relative, wanted, cts.Token); } catch (OperationCanceledException) { } catch (Exception) { }
            if (cts.IsCancellationRequested || IsDisposed) { bitmap?.Dispose(); return; }
            if (bitmap != null) { SetPreview(bitmap, wanted); return; }
            if (_preview != null) return; // the smaller one stays
            _failed = true;
            if (Pending != null) _state += " · náhled nelze zobrazit";
            Invalidate(); Redrawn?.Invoke();
        }
    }

    private const int Thumbnail = 360;
    private void SetPreview(Bitmap? bitmap, int edge) { _fitted.Forget(); _preview?.Dispose(); (_preview, _edge, _shownEdge) = (bitmap, edge, edge); Invalidate(); Redrawn?.Invoke(); }
    internal bool HasPreview => _preview != null;

    public void ApplyTheme(DialogTheme look)
    {
        _look = look;
        BackColor = RecordEditor.Surface(look);
        ForeColor = look.Tokens.Text;
        look.Apply(_pick, BackColor);
        look.Apply(_remove, BackColor);
        look.Apply(_undo, BackColor);
        Invalidate();
    }

    private int Px(int logical) => LogicalToDeviceUnits(logical);
    private int Line => TextRenderer.MeasureText("Ágj", Font).Height;
    private int Head => Math.Max(Px(34), Line);
    private Rectangle Frame => new(0, Head + Px(8), Width - 1, Math.Max(Px(40), Height - Head - Px(8) - 1));
    public int PreferredHeight => Head + Px(8) + Px(132);
    /// <summary>The height for a width: the frame keeps roughly the shape of a postcard.</summary>
    public int HeightFor(int width) => Head + Px(8) + Math.Clamp(width * 2 / 3, Px(132), Px(380));

    private void PlaceButtons()
    {
        int right = Width, h = Px(34);
        if (_remove.Visible || Stored != null && Pending == null && !PendingRemove) { _remove.SetBounds(right - Px(84), 0, Px(84), h); right = _remove.Left - Px(6); }
        else if (Pending != null || PendingRemove) { _undo.SetBounds(right - Px(76), 0, Px(76), h); right = _undo.Left - Px(6); }
        int pick = Px(Missing ? 128 : 96);
        _pick.SetBounds(right - pick, 0, pick, h);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        PlaceButtons();
        if (_active && _path != null) { _sharper.Stop(); _sharper.Start(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var tokens = _look.Tokens;
        int caption;
        using (var bold = new Font(Font, FontStyle.Bold))
        {
            caption = TextRenderer.MeasureText(Caption, bold).Width;
            TextRenderer.DrawText(g, Caption, bold, new Rectangle(0, 0, caption, Head), _look.Ink, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
        bool missing = Missing && !PendingRemove;
        if (!missing) TextRenderer.DrawText(g, _state, Font, new Rectangle(caption + Px(4), 0, Math.Max(0, _pick.Left - caption - Px(12)), Head), tokens.Muted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        var frame = Frame;
        Color fill = _hover ? Mix(tokens.Canvas, _look.Accent, 28) : tokens.Canvas;
        using (var brush = new SolidBrush(fill)) g.FillRectangle(brush, frame);
        using (var pen = new Pen(_hover ? _look.Accent : _preview == null ? tokens.Muted : tokens.Border, _hover ? Px(2) : 1) { DashStyle = _preview == null || _hover ? DashStyle.Dash : DashStyle.Solid })
            g.DrawRectangle(pen, frame);
        var inner = Rectangle.Inflate(frame, -Px(8), -Px(8));
        if (_preview != null && !_hover) { _fitted.Draw(g, _preview, inner); return; }
        string message = _hover ? $"Pustit jako {Caption.ToLowerInvariant()} tohoto záznamu" : _failed ? "Náhled nelze zobrazit." : _path != null ? "Načítám náhled…" : _state;
        TextRenderer.DrawText(g, message, Font, inner, _hover ? tokens.Text : tokens.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
    }

    private static Color Mix(Color a, Color b, int percent) => Color.FromArgb(a.R + (b.R - a.R) * percent / 100, a.G + (b.G - a.G) * percent / 100, a.B + (b.B - a.B) * percent / 100);

    /// <summary>One image file; several files or another kind of data are refused.</summary>
    internal static string? OneImage(IDataObject? data) =>
        data?.GetData(DataFormats.FileDrop) is string[] { Length: 1 } files && ArchivistImageService.IsSupportedExtension(files[0]) && File.Exists(files[0]) ? files[0] : null;

    protected override void OnDragEnter(DragEventArgs e)
    {
        base.OnDragEnter(e);
        bool ok = Enabled && OneImage(e.Data) != null;
        e.Effect = ok ? DragDropEffects.Copy : DragDropEffects.None;
        if (_hover != ok) { _hover = ok; Invalidate(); }
    }

    protected override void OnDragLeave(EventArgs e) { base.OnDragLeave(e); if (_hover) { _hover = false; Invalidate(); } }

    protected override void OnDragDrop(DragEventArgs e)
    {
        base.OnDragDrop(e);
        _hover = false;
        Invalidate();
        if (Enabled && OneImage(e.Data) is { } file) FileDrop.Then(this, () => FileOffered?.Invoke(this, file));
    }

    /// <summary>The same steps as a drop from Explorer, for a test.</summary>
    internal void SimulateDrop(IDataObject data)
    {
        var at = PointToScreen(new Point(Width / 2, Height / 2));
        OnDragEnter(new DragEventArgs(data, 1, at.X, at.Y, DragDropEffects.Copy | DragDropEffects.Link, DragDropEffects.None));
        OnDragDrop(new DragEventArgs(data, 1, at.X, at.Y, DragDropEffects.Copy | DragDropEffects.Link, DragDropEffects.Copy));
        Application.DoEvents();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _sharper.Dispose(); _loading?.Cancel(); _fitted.Dispose(); _preview?.Dispose(); _preview = null; }
        base.Dispose(disposing);
    }
}

/// <summary>
/// What follows a drop runs only after the drop has ended. Explorer waits for its end, so a question asked inside would freeze it,
/// and it would keep the keyboard, so Enter would open the file instead of answering.
/// </summary>
internal static class FileDrop
{
    public static void Then(Control target, Action next) => target.BeginInvoke(() =>
    {
        if (target.IsDisposed) return;
        target.FindForm()?.Activate();
        next();
    });
}

/// <summary>A picture drawn whole into a room. The scaled copy is kept, so that a repaint does not scale a large picture again.</summary>
internal sealed class FittedPicture : IDisposable
{
    private Bitmap? _source, _scaled;

    public void Draw(Graphics g, Bitmap source, Rectangle room)
    {
        if (room.Width < 1 || room.Height < 1) return;
        float scale = Math.Min((float)room.Width / source.Width, (float)room.Height / source.Height);
        var size = new Size(Math.Max(1, (int)(source.Width * scale)), Math.Max(1, (int)(source.Height * scale)));
        if (_scaled == null || !ReferenceEquals(_source, source) || _scaled.Size != size)
        {
            Forget();
            _scaled = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            using var into = Graphics.FromImage(_scaled);
            into.InterpolationMode = InterpolationMode.HighQualityBicubic;
            into.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using var edges = new ImageAttributes();
            edges.SetWrapMode(WrapMode.TileFlipXY); // no half transparent border
            into.DrawImage(source, new Rectangle(Point.Empty, size), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, edges);
            _source = source;
        }
        g.DrawImageUnscaled(_scaled, room.X + (room.Width - size.Width) / 2, room.Y + (room.Height - size.Height) / 2);
    }

    public void Forget() { _scaled?.Dispose(); _scaled = null; _source = null; }
    public void Dispose() => Forget();
}

/// <summary>
/// Heritage 1.6.0: the small picture of one side below the large one. It chooses the side that is shown and takes a dropped
/// file for its own side; a side without an image is a small place with the button.
/// </summary>
internal sealed class ImageSideButton : Control
{
    private readonly ImageDropSlot _slot;
    private readonly FluentButton _pick;
    private readonly FittedPicture _fitted = new();
    private DialogTheme _look = new(true);
    private bool _hover;

    public ImageSideButton(ImageDropSlot slot)
    {
        _slot = slot;
        Name = "ArchivistEditorSide." + slot.Role;
        AccessibleRole = AccessibleRole.RadioButton;
        AllowDrop = true;
        TabStop = true;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.Selectable | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        _pick = new() { Name = Name + ".pick", Text = "Vybrat soubor…", AccessibleName = slot.Caption + ": vybrat soubor", Visible = false };
        _pick.Click += (_, _) => _slot.AskPick();
        Controls.Add(_pick);
        slot.Redrawn += Refreshed;
        Refreshed();
    }

    /// <summary>The user wants to see this side large.</summary>
    public event Action<ImageDropSlot>? Chosen;
    internal ImageDropSlot Slot => _slot;
    private bool Offers => _slot.Missing && !_slot.Active;
    private int Px(int logical) => LogicalToDeviceUnits(logical);
    private int Line => TextRenderer.MeasureText("Ágj", Font).Height;
    private Rectangle Frame => new(Px(1), Px(1), Width - Px(3), Math.Max(1, Height - Line - Px(8)));
    private string Status => _slot.Pending != null ? _slot.Active ? "nový, zobrazeno" : "nový" : _slot.PendingRemove ? "odpojí se" : _slot.Missing ? "chybí" : _slot.Active ? "zobrazeno" : "";

    public Size SizeFor(int frameHeight) => new(Offers ? Math.Max(Px(190), frameHeight * 2) : Math.Max(Px(110), frameHeight * 3 / 2), frameHeight + Line + Px(8));

    internal void Refreshed()
    {
        AccessibleName = Status.Length > 0 ? $"{_slot.Caption}, {Status}" : _slot.Caption;
        _pick.Visible = Offers;
        _fitted.Forget();
        Place();
        Invalidate();
    }

    private void Place()
    {
        var frame = Frame;
        int w = Math.Min(Px(128), Math.Max(1, frame.Width - Px(12))), h = Px(34), text = Line + Px(6);
        _pick.SetBounds(frame.X + (frame.Width - w) / 2, frame.Y + Math.Max(text, (frame.Height + text - h) / 2), w, h);
    }

    public void ApplyTheme(DialogTheme look) { _look = look; BackColor = RecordEditor.Surface(look); ForeColor = look.Tokens.Text; look.Apply(_pick, BackColor); Invalidate(); }

    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Place(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) Focus(); }
    protected override void OnClick(EventArgs e) { base.OnClick(e); Chosen?.Invoke(_slot); }
    protected override bool IsInputKey(Keys key) => key == Keys.Enter || base.IsInputKey(key);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyData is Keys.Enter or Keys.Space) { e.Handled = e.SuppressKeyPress = true; Chosen?.Invoke(_slot); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var tokens = _look.Tokens;
        bool contrast = SystemInformation.HighContrast;
        var frame = Frame;
        using (var fill = new SolidBrush(tokens.Canvas)) g.FillRectangle(fill, frame);
        if (!_slot.Missing && _slot.Preview is { } preview) _fitted.Draw(g, preview, Rectangle.Inflate(frame, -Px(4), -Px(4)));
        else if (Offers)
            TextRenderer.DrawText(g, _hover ? "Pustit jako " + _slot.Caption.ToLowerInvariant() : "Přetáhněte sem " + _slot.Caption.ToLowerInvariant(), Font, Rectangle.FromLTRB(frame.X, frame.Y, frame.Right, _pick.Top), tokens.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        bool strong = _slot.Active || _hover;
        using (var pen = new Pen(strong ? contrast ? SystemColors.Highlight : _look.Accent : Offers ? tokens.Muted : tokens.Border, strong ? Px(2) : 1) { DashStyle = Offers ? DashStyle.Dash : DashStyle.Solid })
            g.DrawRectangle(pen, frame);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(frame, -Px(3), -Px(3)), tokens.Text, tokens.Canvas);
        int top = frame.Bottom + Px(4), width;
        using (var bold = new Font(Font, FontStyle.Bold))
        {
            width = TextRenderer.MeasureText(_slot.Caption, bold).Width;
            TextRenderer.DrawText(g, _slot.Caption, bold, new Point(0, top), _look.Ink, TextFormatFlags.NoPrefix);
        }
        TextRenderer.DrawText(g, Status, Font, new Rectangle(width, top, Math.Max(0, Width - width), Line), tokens.Muted, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    protected override void OnDragEnter(DragEventArgs e)
    {
        base.OnDragEnter(e);
        _hover = Enabled && ImageDropSlot.OneImage(e.Data) != null;
        e.Effect = _hover ? DragDropEffects.Copy : DragDropEffects.None;
        Invalidate();
    }

    protected override void OnDragLeave(EventArgs e) { base.OnDragLeave(e); _hover = false; Invalidate(); }

    protected override void OnDragDrop(DragEventArgs e)
    {
        base.OnDragDrop(e);
        _hover = false;
        Invalidate();
        if (Enabled && ImageDropSlot.OneImage(e.Data) is { } file) FileDrop.Then(this, () => _slot.Offer(file));
    }

    /// <summary>The same steps as a drop from Explorer, for a test.</summary>
    internal void SimulateDrop(IDataObject data)
    {
        var at = PointToScreen(new Point(Width / 2, Height / 2));
        OnDragEnter(new DragEventArgs(data, 1, at.X, at.Y, DragDropEffects.Copy | DragDropEffects.Link, DragDropEffects.None));
        OnDragDrop(new DragEventArgs(data, 1, at.X, at.Y, DragDropEffects.Copy | DragDropEffects.Link, DragDropEffects.Copy));
        Application.DoEvents();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _slot.Redrawn -= Refreshed; _fitted.Dispose(); }
        base.Dispose(disposing);
    }
}
