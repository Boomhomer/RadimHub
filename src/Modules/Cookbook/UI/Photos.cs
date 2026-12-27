using System.ComponentModel;
using RadimHub.Controls;
using RadimHub.ImageProcessing;
using RadimHub.Modules.Cookbook.Data;

namespace RadimHub.Modules.Cookbook.UI;

/// <summary>Makes the stored copy of a photo: a reduced JPEG without metadata and a small preview. The original file is only read.</summary>
internal static class PhotoImport
{
    public const int LongerSide = 2048, ThumbnailSide = 480;
    private static readonly ImageProcessor Processor = new(new ImageProcessingLimits { MaxInputBytes = 256L * 1024 * 1024 });

    public static async Task<(PhotoImage? Image, string? Error)> ReadAsync(string path, CancellationToken cancellation)
    {
        try
        {
            using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous);
            using var image = new MemoryStream();
            if (await Reduce(source, image, LongerSide, 85, cancellation) is { } problem) return (null, problem);
            using var thumbnail = new MemoryStream();
            image.Position = 0;
            if (await Reduce(image, thumbnail, ThumbnailSide, 82, cancellation) is { } failed) return (null, failed);
            return (new PhotoImage(image.ToArray(), thumbnail.ToArray()), null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return (null, "Soubor nelze přečíst.");
        }
    }

    private static async Task<string?> Reduce(Stream input, Stream output, int side, int quality, CancellationToken cancellation) =>
        (await Processor.ConvertAsync(input, output, new ImageConversionOptions
        {
            Format = ImageFileFormat.Jpeg, Quality = quality,
            Resize = new() { Mode = ImageResizeMode.Fit, Width = side, Height = side }
        }, cancellation)).Error?.Message;
}

/// <summary>Decoded previews of the last shown photos. A stored photo never changes, so its id is enough.</summary>
internal sealed class PhotoCache(Func<long, bool, byte[]?> read) : IDisposable
{
    private const int Limit = 80;
    private readonly Dictionary<long, LinkedListNode<(long Id, Bitmap? Image)>> _images = [];
    private readonly LinkedList<(long Id, Bitmap? Image)> _recent = [];

    /// <summary>The preview, or null when it cannot be read. Draw it at once and do not keep it.</summary>
    public Bitmap? Thumbnail(long id)
    {
        if (_images.TryGetValue(id, out var node)) _recent.Remove(node);
        else _images[id] = node = new((id, Decode(id, thumbnail: true)));
        _recent.AddFirst(node);
        if (_recent.Count > Limit)
        {
            (long old, Bitmap? image) = _recent.Last!.Value;
            _recent.RemoveLast();
            _images.Remove(old);
            image?.Dispose();
        }
        return node.Value.Image;
    }

    /// <summary>The whole photo; the caller disposes it.</summary>
    public Bitmap? Full(long id) => Decode(id, thumbnail: false);

    private Bitmap? Decode(long id, bool thumbnail)
    {
        try { return read(id, thumbnail) is { } bytes ? Decode(bytes) : null; }
        catch (IOException) { return null; }
    }

    /// <summary>A copy independent of the bytes, or null for a damaged image.</summary>
    public static Bitmap? Decode(byte[] bytes)
    {
        try
        {
            using var stream = new MemoryStream(bytes);
            using Image image = Image.FromStream(stream);
            return new Bitmap(image);
        }
        catch (Exception exception) when (exception is ArgumentException or System.Runtime.InteropServices.ExternalException or OutOfMemoryException) { return null; }
    }

    public void Dispose()
    {
        foreach ((_, Bitmap? image) in _recent) image?.Dispose();
        _recent.Clear();
        _images.Clear();
    }
}

/// <summary>The main photo of the detail; a click opens all photos in a window.</summary>
internal sealed class PhotoView : FluentButton, ICookbookSurface
{
    private CookbookLook _look = new(true);
    private Bitmap? _photo, _scaled;

    public PhotoView()
    {
        Name = "RecipePhoto";
        Cursor = Cursors.Hand;
        Font = new Font("Segoe UI", 9);
        Visible = false;
    }

    /// <summary>Takes over the image.</summary>
    public void Show(Bitmap? photo, int count)
    {
        Release();
        _photo = photo;
        Text = count > 1 ? "1 / " + count : "";
        AccessibleName = count > 1 ? $"Fotografie receptu, celkem {count}, otevřít" : "Fotografie receptu, otevřít";
        Invalidate();
    }

    public void ApplyLook(CookbookLook look)
    {
        _look = look;
        Accent = look.Accent;
        BackColor = look.Tokens.Panel;
        ForeColor = look.Tokens.Text;
        _scaled?.Dispose();
        _scaled = null;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Parent?.BackColor ?? _look.Tokens.Canvas);
        var card = new RectangleF(1, 1, Width - 3, Height - 3);
        int radius = LogicalToDeviceUnits(10);
        Paint2.Round(g, card, radius, _look.Tokens.Panel);
        if (_photo is null)
        {
            int icon = LogicalToDeviceUnits(40);
            _look.Icon(g, "ui-image", new((Width - icon) / 2f, (Height - icon) / 2f, icon, icon), _look.Tokens.Muted, _look.Tokens.Panel);
        }
        else
        {
            if (_scaled is null || _scaled.Size != Size)
            {
                _scaled?.Dispose();
                _scaled = new Bitmap(Width, Height);
                using Graphics target = Graphics.FromImage(_scaled);
                Paint2.Cover(target, _photo, new(0, 0, Width, Height));
            }
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var brush = new TextureBrush(_scaled);
            using var shape = Paint2.Rounded(card, radius);
            g.FillPath(brush, shape);
        }
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var outline = Paint2.Rounded(card, radius))
        using (var edge = new Pen(Hovered || Focused ? _look.Accent : _look.Tokens.Border, Focused ? LogicalToDeviceUnits(2) : 1)) g.DrawPath(edge, outline);
        if (Text.Length == 0) return;
        Size text = TextRenderer.MeasureText(g, Text, Font, Size.Empty, TextFormatFlags.NoPadding);
        int pad = LogicalToDeviceUnits(9), height = text.Height + LogicalToDeviceUnits(8);
        var plate = new Rectangle(Width - text.Width - 2 * pad - pad, Height - height - pad, text.Width + 2 * pad, height);
        Paint2.Round(g, plate, height / 2f, _look.Tokens.Panel, CookbookLook.Contrast ? _look.Tokens.Border : null);
        TextRenderer.DrawText(g, Text, Font, plate, _look.Tokens.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    private void Release()
    {
        _photo?.Dispose();
        _scaled?.Dispose();
        _photo = _scaled = null;
    }

    protected override void Dispose(bool disposing) { if (disposing) Release(); base.Dispose(disposing); }
}

/// <summary>All photos of a recipe one by one in a separate window; arrows change the photo and Esc closes it.</summary>
internal sealed class PhotoViewer : Form
{
    private readonly IReadOnlyList<long> _photos;
    private readonly PhotoCache _cache;
    private readonly string _title;
    private readonly FluentButton _previous = new() { Name = "PhotoPrevious", Text = "←  Předchozí", Font = new("Segoe UI", 9.5f) },
        _next = new() { Name = "PhotoNext", Text = "Další  →", Font = new("Segoe UI", 9.5f) };
    private Bitmap? _image;
    private int _index;

    public PhotoViewer(string title, IReadOnlyList<long> photos, PhotoCache cache, CookbookLook look)
    {
        (_title, _photos, _cache) = (title, photos, cache);
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        KeyPreview = true;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        BackColor = look.Tokens.Canvas;
        ForeColor = look.Tokens.Text;
        Controls.AddRange([_previous, _next]);
        look.Apply(_previous);
        look.Apply(_next);
        _previous.Visible = _next.Visible = photos.Count > 1;
        _previous.Click += (_, _) => Go(-1);
        _next.Click += (_, _) => Go(1);
        Go(0);
    }

    internal int Index => _index;

    private void Go(int step)
    {
        _index = (_index + step + _photos.Count) % _photos.Count;
        _image?.Dispose();
        _image = _cache.Full(_photos[_index]);
        Text = _photos.Count > 1 ? $"{_title} – fotografie {_index + 1} z {_photos.Count}" : _title;
        Invalidate();
    }

    private int Bar => _photos.Count > 1 ? LogicalToDeviceUnits(ControlTokens.Height + 24) : 0;

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_photos is null) return;
        int width = LogicalToDeviceUnits(130), height = LogicalToDeviceUnits(ControlTokens.Height), gap = LogicalToDeviceUnits(8), y = ClientSize.Height - height - LogicalToDeviceUnits(12);
        _previous.SetBounds(ClientSize.Width / 2 - width - gap / 2, y, width, height);
        _next.SetBounds(ClientSize.Width / 2 + gap / 2, y, width, height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        int pad = LogicalToDeviceUnits(12);
        var box = new RectangleF(pad, pad, ClientSize.Width - 2 * pad, ClientSize.Height - 2 * pad - Bar);
        if (box.Width < 1 || box.Height < 1) return;
        if (_image is not null) Paint2.Contain(e.Graphics, _image, box);
        else TextRenderer.DrawText(e.Graphics, "Fotografii nelze zobrazit.", Font, Rectangle.Round(box), ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Escape: Close(); return true;
            case Keys.Left or Keys.PageUp when _photos.Count > 1: Go(-1); return true;
            case Keys.Right or Keys.PageDown when _photos.Count > 1: Go(1); return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void Dispose(bool disposing) { if (disposing) _image?.Dispose(); base.Dispose(disposing); }
}

/// <summary>The photos of a recipe in the editor: add files, choose the main one, remove.</summary>
internal sealed class PhotoStrip : Panel, IPageBlock, ICookbookSurface
{
    private readonly PhotoCache _cache;
    private readonly List<Tile> _tiles = [];
    private readonly IconButton _add = new("ui-image", "Přidat fotografie") { Name = "PhotosAdd" };
    private readonly Label _status = new() { Name = "PhotosStatus", UseMnemonic = false, Font = new("Segoe UI", 9.5f), TextAlign = ContentAlignment.MiddleLeft };
    private readonly CancellationTokenSource _closing = new();
    private CookbookLook _look = new(true);
    private int _reading;

    public PhotoStrip(IEnumerable<RecipePhoto> photos, PhotoCache cache)
    {
        Name = "RecipePhotos";
        _cache = cache;
        Controls.AddRange([_add, _status]);
        // Copies: the form must not change the opened recipe.
        foreach (RecipePhoto photo in photos) Insert(new RecipePhoto { Id = photo.Id, Primary = photo.Primary });
        Refill("");
        _add.Click += async (_, _) =>
        {
            using var dialog = new OpenFileDialog { Title = "Přidat fotografie", Multiselect = true, Filter = "Fotografie|*.jpg;*.jpeg;*.png;*.webp;*.avif;*.tif;*.tiff;*.bmp|Všechny soubory|*.*" };
            if (dialog.ShowDialog(FindForm()) == DialogResult.OK) await AddFiles(dialog.FileNames);
        };
    }

    /// <summary>Files are still being read; saving now would lose them.</summary>
    public bool Reading => _reading > 0;
    public List<RecipePhoto> Photos => [.. _tiles.Select(tile => tile.Photo)];
    public string State => string.Join(',', _tiles.Select(tile => (tile.Photo.Id != 0 ? tile.Photo.Id.ToString() : "+") + (tile.Photo.Primary ? "*" : "")));

    /// <summary>Reads the files one by one; a file that is not a usable photo is named and skipped.</summary>
    public async Task AddFiles(IReadOnlyList<string> paths)
    {
        var refused = new List<string>();
        _reading++;
        Refill(paths.Count == 1 ? "Zpracovávám fotografii…" : "Zpracovávám fotografie…");
        try
        {
            foreach (string path in paths)
            {
                (PhotoImage? image, string? error) = await PhotoImport.ReadAsync(path, _closing.Token);
                if (IsDisposed) return;
                if (image is null) refused.Add($"{Path.GetFileName(path)}: {error}");
                else Insert(new RecipePhoto { NewImage = image });
            }
        }
        catch (OperationCanceledException) { return; }
        finally { _reading--; }
        Refill(refused.Count == 0 ? "" : "Nepřidáno. " + string.Join(" ", refused));
    }

    private void Insert(RecipePhoto photo)
    {
        var tile = new Tile(photo, photo.NewImage is { } image ? PhotoCache.Decode(image.Thumbnail) : null, _cache);
        tile.Chosen += chosen => { foreach (Tile other in _tiles) other.Photo.Primary = other == chosen; Refill(""); };
        tile.Removed += removed =>
        {
            _tiles.Remove(removed);
            _add.Focus();
            Controls.Remove(removed);
            Refill("");
            // The tile's own button is still handling its click.
            if (IsHandleCreated) BeginInvoke(removed.Dispose); else removed.Dispose();
        };
        tile.ApplyLook(_look);
        _tiles.Add(tile);
        Controls.Add(tile);
    }

    private void Refill(string status)
    {
        if (_tiles.Count > 0 && !_tiles.Any(tile => tile.Photo.Primary)) _tiles[0].Photo.Primary = true;
        for (int i = 0; i < _tiles.Count; i++) { _tiles[i].Refill(i + 1); _tiles[i].TabIndex = i; }
        _add.TabIndex = _tiles.Count;
        _status.Text = status;
        PageBody.Relayout(this);
        PerformLayout();
    }

    public int HeightFor(int width) => Arrange(width, place: false);
    protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); if (_tiles is not null) Arrange(Width, place: true); }

    private int Arrange(int width, bool place)
    {
        int gap = LogicalToDeviceUnits(10), tileWidth = Math.Min(width, LogicalToDeviceUnits(156)), tileHeight = LogicalToDeviceUnits(104 + 6 + ControlTokens.Height), x = 0, y = 0;
        foreach (Tile tile in _tiles)
        {
            if (x > 0 && x + tileWidth > width) { x = 0; y += tileHeight + gap; }
            if (place) tile.SetBounds(x, y, tileWidth, tileHeight);
            x += tileWidth + gap;
        }
        if (_tiles.Count > 0) y += tileHeight + gap;
        int line = LogicalToDeviceUnits(ControlTokens.Height), button = Math.Min(width, _add.NaturalWidth);
        if (place) _add.SetBounds(0, y, button, line);
        if (place) _status.Visible = _status.Text.Length > 0;
        if (_status.Text.Length == 0) return y + line;
        // The status beside the button, or under it when it is long.
        int beside = width - button - gap, natural = TextRenderer.MeasureText(_status.Text, _status.Font).Width;
        if (natural <= beside)
        {
            if (place) _status.SetBounds(button + gap, y, beside, line);
            return y + line;
        }
        int height = _status.GetPreferredSize(new Size(width, 0)).Height;
        if (place) _status.SetBounds(0, y + line + gap, width, height);
        return y + line + gap + height;
    }

    public void ApplyLook(CookbookLook look)
    {
        _look = look;
        BackColor = _status.BackColor = look.Tokens.Panel;
        _status.ForeColor = look.Tokens.Muted;
        _add.ApplyLook(look);
        foreach (Tile tile in _tiles) tile.ApplyLook(look);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed) { _closing.Cancel(); }
        base.Dispose(disposing);
    }

    /// <summary>One photo with its two buttons.</summary>
    private sealed class Tile : Panel, ICookbookSurface
    {
        private readonly IconButton _primary = new("prio-star", "Hlavní", showText: true) { Name = "PhotoPrimary" }, _remove = new("ui-delete", "Odebrat fotografii", showText: false) { Name = "PhotoRemove" };
        private readonly Bitmap? _own;
        private readonly PhotoCache _cache;
        private CookbookLook _look = new(true);

        public Tile(RecipePhoto photo, Bitmap? own, PhotoCache cache)
        {
            (Photo, _own, _cache) = (photo, own, cache);
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            Controls.AddRange([_primary, _remove]);
            _primary.Click += (_, _) => Chosen?.Invoke(this);
            _remove.Click += (_, _) => Removed?.Invoke(this);
        }

        public RecipePhoto Photo { get; }
        public event Action<Tile>? Chosen;
        public event Action<Tile>? Removed;

        public void Refill(int number)
        {
            _primary.Marked = Photo.Primary;
            _primary.AccessibleName = Photo.Primary ? $"Fotografie {number} je hlavní" : $"Použít fotografii {number} jako hlavní";
            _remove.AccessibleName = "Odebrat fotografii " + number;
        }

        public void ApplyLook(CookbookLook look)
        {
            _look = look;
            BackColor = look.Tokens.Panel;
            _primary.ApplyLook(look);
            _remove.ApplyLook(look);
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_remove is null) return;
            int line = LogicalToDeviceUnits(ControlTokens.Height), gap = LogicalToDeviceUnits(6);
            _primary.SetBounds(0, Height - line, Math.Max(1, Width - line - gap), line);
            _remove.SetBounds(Width - line, Height - line, line, line);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            var box = new RectangleF(.5f, .5f, Width - 2, LogicalToDeviceUnits(104) - 1);
            Paint2.Round(g, box, LogicalToDeviceUnits(6), _look.Tokens.Raised);
            using var shape = Paint2.Rounded(box, LogicalToDeviceUnits(6));
            if ((_own ?? _cache.Thumbnail(Photo.Id)) is { } image)
            {
                var state = g.Save();
                g.SetClip(shape);
                Paint2.Cover(g, image, box);
                g.Restore(state);
            }
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var edge = new Pen(Photo.Primary ? _look.Accent : _look.Tokens.Border, Photo.Primary ? LogicalToDeviceUnits(2) : 1);
            g.DrawPath(edge, shape);
        }

        protected override void Dispose(bool disposing) { if (disposing) _own?.Dispose(); base.Dispose(disposing); }
    }
}
