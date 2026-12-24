using System.Drawing.Drawing2D;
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
    private CancellationTokenSource? _loading;
    private bool _hover;
    private string _state = "";
    private string? _storedPath;

    public ImageDropSlot(string role, string caption)
    {
        Role = role;
        Caption = caption;
        Name = "ArchivistEditorImage." + role;
        AccessibleName = caption + " – cíl pro přetažení obrázku";
        AccessibleRole = AccessibleRole.Grouping;
        AllowDrop = true;
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        _pick = new() { Name = Name + ".pick", Text = "Vybrat soubor…", AccessibleName = caption + ": vybrat soubor" };
        _remove = new() { Name = Name + ".remove", Text = "Odebrat", AccessibleName = caption + ": odebrat obrázek", Visible = false };
        _undo = new() { Name = Name + ".undo", Text = "Vrátit", AccessibleName = caption + ": vrátit změnu obrázku", Visible = false };
        _pick.Click += (_, _) => PickAsked?.Invoke(this);
        _remove.Click += (_, _) => RequestRemove();
        _undo.Click += (_, _) => { Clear(); Changed?.Invoke(); };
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

    /// <summary>A file was dropped; the editor decides whether it replaces anything.</summary>
    public event Action<ImageDropSlot, string>? FileOffered;
    public event Action<ImageDropSlot>? PickAsked;
    public event Action? Changed;

    /// <summary>Gives a bitmap of a file for the preview; null when it cannot be shown.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Func<string, bool, CancellationToken, Task<Bitmap?>>? LoadPreview { get; set; }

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

    public void End() { Pending = null; PendingRemove = false; Stored = null; _storedPath = null; _loading?.Cancel(); SetPreview(null); }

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
        SetPreview(null);
        _remove.Visible = Stored != null && Pending == null && !PendingRemove;
        _undo.Visible = Pending != null || PendingRemove;
        _state = Pending != null ? $"Nový: {CatalogText.OneLine(Path.GetFileName(Pending), 60)} · připojí se po uložení"
            : PendingRemove ? "Obrázek se po uložení odpojí (soubor na disku zůstane)"
            : Stored != null ? $"Uloženo: {CatalogText.OneLine(Stored, 60)}"
            : $"Přetáhněte sem obrázek pro {Caption.ToLowerInvariant()}";
        AccessibleDescription = _state;
        PlaceButtons(); Invalidate();
        if (path == null || LoadPreview == null) return;
        var cts = _loading = new CancellationTokenSource();
        _ = Load();
        async Task Load()
        {
            Bitmap? bitmap = null;
            try { bitmap = await LoadPreview(path, relative, cts.Token); } catch (OperationCanceledException) { } catch (Exception) { }
            if (cts.IsCancellationRequested || IsDisposed) { bitmap?.Dispose(); return; }
            SetPreview(bitmap);
            if (bitmap == null && Pending != null) { _state += " · náhled nelze zobrazit"; Invalidate(); }
        }
    }

    private void SetPreview(Bitmap? bitmap) { _preview?.Dispose(); _preview = bitmap; Invalidate(); }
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
    private Rectangle Frame => new(0, Line + Px(4), Width - 1, Math.Max(Px(40), Height - Line - Px(4) - Px(40)));
    public int PreferredHeight => Line + Px(4) + Px(132) + Px(40);
    /// <summary>The height for a width: the frame keeps roughly the shape of a postcard.</summary>
    public int HeightFor(int width) => Line + Px(4) + Math.Clamp(width * 3 / 5, Px(132), Px(320)) + Px(40);

    private void PlaceButtons()
    {
        int y = Height - Px(34);
        _pick.SetBounds(0, y, Px(128), Px(34));
        _remove.SetBounds(_pick.Right + Px(6), y, Px(84), Px(34));
        _undo.SetBounds(_pick.Right + Px(6), y, Px(76), Px(34));
    }

    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); PlaceButtons(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var tokens = _look.Tokens;
        using (var bold = new Font(Font, FontStyle.Bold))
            TextRenderer.DrawText(g, Caption, bold, new Rectangle(0, 0, Width, Line), _look.Ink, TextFormatFlags.Left | TextFormatFlags.NoPrefix);
        var frame = Frame;
        Color fill = _hover ? Mix(tokens.Raised, _look.Accent, 28) : tokens.Raised;
        using (var brush = new SolidBrush(fill)) g.FillRectangle(brush, frame);
        using (var pen = new Pen(_hover ? _look.Accent : tokens.Muted, _hover ? Px(2) : 1) { DashStyle = _preview == null || _hover ? DashStyle.Dash : DashStyle.Solid })
            g.DrawRectangle(pen, frame);
        var inner = Rectangle.Inflate(frame, -Px(6), -Px(6));
        int text = Line * 2 + Px(4);
        if (_preview != null && !_hover)
        {
            var room = new Rectangle(inner.X, inner.Y, inner.Width, Math.Max(1, inner.Height - text));
            float scale = Math.Min((float)room.Width / _preview.Width, (float)room.Height / _preview.Height);
            var size = new Size(Math.Max(1, (int)(_preview.Width * scale)), Math.Max(1, (int)(_preview.Height * scale)));
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(_preview, new Rectangle(room.X + (room.Width - size.Width) / 2, room.Y + (room.Height - size.Height) / 2, size.Width, size.Height));
            TextRenderer.DrawText(g, _state, Font, new Rectangle(inner.X, inner.Bottom - text, inner.Width, text), tokens.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.Bottom | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
        else
        {
            string message = _hover ? $"Pustit jako {Caption.ToLowerInvariant()} tohoto záznamu" : _state;
            TextRenderer.DrawText(g, message, Font, inner, _hover ? tokens.Text : tokens.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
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
        if (Enabled && OneImage(e.Data) is { } file) FileOffered?.Invoke(this, file);
    }

    /// <summary>The same steps as a drop from Explorer, for a test.</summary>
    internal void SimulateDrop(IDataObject data)
    {
        var at = PointToScreen(new Point(Width / 2, Height / 2));
        OnDragEnter(new DragEventArgs(data, 1, at.X, at.Y, DragDropEffects.Copy | DragDropEffects.Link, DragDropEffects.None));
        OnDragDrop(new DragEventArgs(data, 1, at.X, at.Y, DragDropEffects.Copy | DragDropEffects.Link, DragDropEffects.Copy));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _loading?.Cancel(); _preview?.Dispose(); _preview = null; }
        base.Dispose(disposing);
    }
}
