using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.ImageProcessing;
using RadimHub.Modules.Memoir.Data;

namespace RadimHub.Modules.Memoir.UI;

/// <summary>
/// An image or a file ready to be stored and what its note will know about it, or only the target of a link. A link that was
/// not asked for (<paramref name="Ask"/>, a file too large to be stored) has to be confirmed.
/// </summary>
internal sealed record Picture(MediaContent? Content, MemoirMedia? Media, string? Target = null, string? Title = null, bool Ask = false);

/// <summary>
/// Makes the stored copy of an image. A PNG or JPEG up to <see cref="MemoirMedia.MaxSide"/> stays as it is, anything else is
/// converted without metadata and reduced. The original file is only read.
/// </summary>
internal static class PictureImport
{
    public const int PreviewSide = 1024;
    private static readonly ImageProcessor Processor = new(new ImageProcessingLimits { MaxInputBytes = 256L * 1024 * 1024 });

    public static async Task<(Picture? Picture, string? Error)> ReadFileAsync(string path, CancellationToken cancellation)
    {
        try
        {
            using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous);
            return await ReadAsync(source, Path.GetFileName(path), cancellation).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return (null, "Soubor nelze přečíst.");
        }
    }

    public static async Task<(Picture? Picture, string? Error)> ReadAsync(Stream source, string name, CancellationToken cancellation)
    {
        ImageInspectionResult inspected = await Processor.InspectAsync(source, cancellation).ConfigureAwait(false);
        if (inspected.Image is not { } info) return (null, inspected.Error?.Message ?? "Obrázek nelze přečíst.");
        bool jpeg = info.Format == ImageFileFormat.Jpeg;
        byte[] data;
        source.Position = 0;
        // Windows draws a CMYK photo with wrong colours.
        if ((jpeg || info.Format == ImageFileFormat.Png) && Math.Max(info.Width, info.Height) <= MemoirMedia.MaxSide && !info.ColorSpace.Contains("CMYK", StringComparison.OrdinalIgnoreCase))
        {
            using var copy = new MemoryStream();
            await source.CopyToAsync(copy, cancellation).ConfigureAwait(false);
            data = copy.ToArray();
        }
        else
        {
            jpeg = !info.HasAlpha && info.Format is not (ImageFileFormat.Png or ImageFileFormat.Bmp or ImageFileFormat.Gif);
            var (converted, error) = await Convert(source, jpeg, MemoirMedia.MaxSide, 90, cancellation).ConfigureAwait(false);
            if (converted is null) return (null, error);
            data = converted;
        }
        using var stored = new MemoryStream(data);
        ImageInspectionResult result = await Processor.InspectAsync(stored, cancellation).ConfigureAwait(false);
        if (result.Image is not { } final) return (null, result.Error?.Message ?? "Obrázek nelze přečíst.");
        // The preview is made even when it is not needed: only a full decoding finds a damaged image.
        stored.Position = 0;
        var (preview, damaged) = await Convert(stored, jpeg, PreviewSide, 85, cancellation).ConfigureAwait(false);
        if (preview is null) return (null, damaged);
        string type = jpeg ? "jpg" : "png";
        var content = new MediaContent(type, data, Math.Max(final.Width, final.Height) > PreviewSide ? preview : null);
        return (new(content, new(content.Sha256, NameFor(name, type), type, data.Length, final.OrientedWidth, final.OrientedHeight)), null);
    }

    private static async Task<(byte[]? Data, string? Error)> Convert(Stream input, bool jpeg, int side, int quality, CancellationToken cancellation)
    {
        using var output = new MemoryStream();
        ImageProcessingError? error = (await Processor.ConvertAsync(input, output, new ImageConversionOptions
        {
            Format = jpeg ? ImageFileFormat.Jpeg : ImageFileFormat.Png, Quality = quality, Resize = new() { Mode = ImageResizeMode.Fit, Width = side, Height = side }
        }, cancellation).ConfigureAwait(false)).Error;
        return error is null ? (output.ToArray(), null) : (null, error.Message);
    }

    /// <summary>The name of the original file with the extension of what is really stored.</summary>
    private static string NameFor(string name, string type)
    {
        string extension = Path.GetExtension(name), stem = Path.GetFileNameWithoutExtension(name).Trim();
        if (!(type == "png" ? extension.Equals(".png", StringComparison.OrdinalIgnoreCase)
            : extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) || extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase))) extension = "." + type;
        if (stem.Length == 0) stem = "Obrázek";
        return stem[..Math.Min(stem.Length, MemoirMedia.MaxFileName - extension.Length)] + extension;
    }
}

/// <summary>Decoded images of the last shown notes within a limit of memory. A stored content never changes, so its SHA-256 is enough.</summary>
internal sealed class PictureCache(Func<string, bool, byte[]?> read) : IDisposable
{
    internal const long Budget = 96L * 1024 * 1024;
    private readonly record struct Key(string Sha256, bool Preview);
    private readonly Dictionary<Key, LinkedListNode<(Key Key, Bitmap? Image)>> _images = [];
    private readonly LinkedList<(Key Key, Bitmap? Image)> _recent = [];
    private long _size;

    private static long SizeOf(Bitmap? image) => image is null ? 0 : 4L * image.Width * image.Height;

    /// <summary>The image, or null when its content is missing. Draw it at once and do not keep it.</summary>
    public Bitmap? Get(string sha256, bool preview)
    {
        var key = new Key(sha256, preview);
        if (_images.TryGetValue(key, out var node)) _recent.Remove(node);
        else
        {
            _images[key] = node = new((key, read(sha256, preview) is { } bytes ? Decode(bytes) : null));
            _size += SizeOf(node.Value.Image);
        }
        _recent.AddFirst(node);
        while (_size > Budget && _recent.Count > 1) Drop(_recent.Last!);
        return node.Value.Image;
    }

    /// <summary>The content was stored just now: an earlier failure to read it does not count.</summary>
    public void Forget(string sha256)
    {
        foreach (bool preview in new[] { false, true }) if (_images.TryGetValue(new(sha256, preview), out var node)) Drop(node);
    }

    /// <summary>The contents that could not be read are tried again.</summary>
    public void ForgetMissing() { foreach (var node in _images.Values.Where(node => node.Value.Image is null).ToArray()) Drop(node); }

    private void Drop(LinkedListNode<(Key Key, Bitmap? Image)> node)
    {
        _recent.Remove(node);
        _images.Remove(node.Value.Key);
        _size -= SizeOf(node.Value.Image);
        node.Value.Image?.Dispose();
    }

    /// <summary>A copy independent of the bytes and turned the way it was taken, or null for a damaged image.</summary>
    public static Bitmap? Decode(byte[] bytes)
    {
        try
        {
            using var stream = new MemoryStream(bytes);
            using Image image = Image.FromStream(stream);
            const int orientation = 0x112;
            RotateFlipType turn = image.PropertyIdList.Contains(orientation) && image.GetPropertyItem(orientation)?.Value is { Length: >= 1 } value ? value[0] switch
            {
                2 => RotateFlipType.RotateNoneFlipX, 3 => RotateFlipType.Rotate180FlipNone, 4 => RotateFlipType.Rotate180FlipX, 5 => RotateFlipType.Rotate90FlipX,
                6 => RotateFlipType.Rotate90FlipNone, 7 => RotateFlipType.Rotate270FlipX, 8 => RotateFlipType.Rotate270FlipNone, _ => RotateFlipType.RotateNoneFlipNone
            } : RotateFlipType.RotateNoneFlipNone;
            var copy = new Bitmap(image.Width, image.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            // By pixels, not by the resolution written in the file.
            using (Graphics g = Graphics.FromImage(copy)) g.DrawImage(image, new Rectangle(0, 0, copy.Width, copy.Height), 0, 0, copy.Width, copy.Height, GraphicsUnit.Pixel);
            if (turn != RotateFlipType.RotateNoneFlipNone) copy.RotateFlip(turn);
            return copy;
        }
        catch (Exception exception) when (exception is ArgumentException or System.Runtime.InteropServices.ExternalException or OutOfMemoryException) { return null; }
    }

    public void Dispose()
    {
        foreach ((_, Bitmap? image) in _recent) image?.Dispose();
        _recent.Clear();
        _images.Clear();
        _size = 0;
    }
}

/// <summary>Copies of stored contents outside Memoir: for another program in the temporary folder, or where the user wants one.</summary>
internal static class MediaCopies
{
    internal static string Folder { get; } = Path.Combine(Path.GetTempPath(), "RadimHub.Memoir");

    /// <summary>Test seam: receives the file instead of the program that Windows opens it with.</summary>
    internal static Action<string>? OpenOverride { get; set; }

    /// <summary>Opens a read-only copy in the usual program, so nobody expects its changes to come back to Memoir.</summary>
    public static void Open(MemoirMedia media, byte[] data)
    {
        string folder = Path.Combine(Folder, Guid.NewGuid().ToString("N")), path = Path.Combine(folder, SafeName(media));
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(path, data);
        File.SetAttributes(path, FileAttributes.ReadOnly);
        Start(path);
    }

    /// <summary>Lets Windows open a file or a folder.</summary>
    public static void Start(string path)
    {
        if (OpenOverride is { } open) { open(path); return; }
        using Process? program = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    /// <summary>Removes the copies of the last run; one that another program still holds waits for the next time.</summary>
    public static void Clean()
    {
        try
        {
            if (!Directory.Exists(Folder)) return;
            foreach (DirectoryInfo copy in new DirectoryInfo(Folder).EnumerateDirectories())
                try
                {
                    if (!Guid.TryParseExact(copy.Name, "N", out _) || copy.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                    foreach (FileInfo file in copy.EnumerateFiles()) { file.IsReadOnly = false; file.Delete(); }
                    copy.Delete();
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The name of the content as a file name of Windows, always with the extension of its type.</summary>
    public static string SafeName(MemoirMedia media)
    {
        HashSet<char> invalid = [.. Path.GetInvalidFileNameChars(), '<', '>', ':', '"', '/', '\\', '|', '?', '*'];
        string stem = new string([.. Path.GetFileNameWithoutExtension(media.Name).Select(c => invalid.Contains(c) || char.IsControl(c) ? '_' : c)]).Trim(' ', '.');
        if (media.Type.Length == 0) stem = new string([.. media.Name.Select(c => invalid.Contains(c) || char.IsControl(c) ? '_' : c)]).Trim(' ', '.');
        if (stem.Length > 120) stem = stem[..120].TrimEnd(' ', '.');
        string device = stem.Split('.')[0].TrimEnd().ToUpperInvariant();
        if (stem.Length == 0) stem = media.IsFile ? "Soubor" : "Obrázek";
        else if (device is "CON" or "PRN" or "AUX" or "NUL" || device.Length == 4 && device[..3] is "COM" or "LPT") stem = "_" + stem;
        return media.Type.Length == 0 ? stem : stem + "." + media.Type;
    }
}

/// <summary>
/// The image of a note, whole and with its own proportions. On the board it can be dragged like the handle of the note; a
/// double click or Enter opens it larger. Without its content it says so and the note keeps everything else.
/// </summary>
internal sealed class PictureView : NoteHandle
{
    internal const string MissingText = "Obsah tu není, obnovte\nMemoir – obrázky a soubory";
    private readonly MemoirNote _note;
    private MemoirPalette _palette = MemoirPalette.For(true);
    private Bitmap? _scaled;
    private MemoirMedia? _shown;

    public PictureView(MemoirNote note)
    {
        _note = note;
        Name = "NotePicture";
        AccessibleRole = AccessibleRole.Graphic;
    }

    private MemoirMedia Media => _note.Media!;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public PictureCache? Source { get; set { field = value; Reload(); } }
    /// <summary>The part at the bottom right that belongs to the resizing of the card.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<Rectangle>? Corner { get; set; }
    /// <summary>The image lies in a frame of its own on a page, inside the card elsewhere.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Framed { get; set { if (field == value) return; field = value; Reload(); } }
    /// <summary>A double click or Enter.</summary>
    public event Action? Opened;

    public void Colour(MemoirPalette palette, Color surface)
    {
        _palette = palette;
        ApplyPalette(palette, surface);
        Reload();
    }

    public void Reload()
    {
        _scaled?.Dispose();
        _scaled = null;
        _shown = null;
        Invalidate();
    }

    private int Dp(float logical) => (int)Math.Round(logical * Zoom * DeviceDpi / 96f);
    /// <summary>The space around the image for its focus ring.</summary>
    internal static int Ring(float zoom, int dpi) => (int)Math.Ceiling(5 * zoom * dpi / 96f);

    /// <summary>The image inside the control, never stretched.</summary>
    internal Rectangle Area()
    {
        int ring = Framed ? Ring(Zoom, DeviceDpi) : 0;
        Rectangle room = Rectangle.Inflate(ClientRectangle, -ring, -ring);
        if (room.Width < 1 || room.Height < 1) return Rectangle.Empty;
        float scale = Math.Min((float)room.Width / Media.Width, (float)room.Height / Media.Height);
        int width = Math.Clamp((int)Math.Round(Media.Width * scale), 1, room.Width), height = Math.Clamp((int)Math.Round(Media.Height * scale), 1, room.Height);
        // A rounding by a pixel must not leave a line of the background.
        if (room.Width - width <= 2) width = room.Width;
        if (room.Height - height <= 2) height = room.Height;
        return new(room.X + (room.Width - width) / 2, room.Y + (room.Height - height) / 2, width, height);
    }

    private Bitmap? Scaled(Size size)
    {
        if (_scaled is not null && _scaled.Size == size && _shown == Media) return _scaled;
        _scaled?.Dispose();
        _scaled = null;
        _shown = Media;
        // The preview is enough up to a quarter over its size.
        if (Source?.Get(Media.Sha256, Math.Max(size.Width, size.Height) <= PictureImport.PreviewSide * 5 / 4) is not { } image) return null;
        _scaled = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using Graphics g = Graphics.FromImage(_scaled);
        Draw(g, image, new(Point.Empty, size));
        return _scaled;
    }

    internal static void Draw(Graphics g, Image image, Rectangle area)
    {
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        using var edges = new System.Drawing.Imaging.ImageAttributes();
        edges.SetWrapMode(WrapMode.TileFlipXY); // no pale line at the edges
        g.DrawImage(image, area, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, edges);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle area = Area();
        if (area.IsEmpty) return;
        int radius = Dp(Framed ? 8 : 9);
        using (GraphicsPath shape = MemoirIcons.Rounded(area, radius))
        {
            if (Scaled(area.Size) is { } image)
            {
                using var brush = new TextureBrush(image);
                brush.TranslateTransform(area.X, area.Y);
                g.FillPath(brush, shape);
            }
            else
            {
                using (var fill = new SolidBrush(_palette.Nav)) g.FillPath(fill, shape);
                using (var edge = new Pen(_palette.Line)) g.DrawPath(edge, shape);
                TextRenderer.DrawText(g, MissingText, Font, Rectangle.Inflate(area, -Dp(8), -Dp(4)), _palette.Muted, _palette.Nav,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            }
        }
        if (Framed && Focused)
        {
            float width = Math.Max(1, Dp(2)), gap = Dp(3);
            using GraphicsPath ring = MemoirIcons.Rounded(RectangleF.Inflate(area, gap, gap), radius + Dp(3));
            using var pen = new Pen(_palette.Accent, width);
            g.DrawPath(pen, ring);
        }
        if (Corner is not null && CanDrag) DrawCorner(g);
        if (Framed || !_note.Pinned) return;
        var plate = new Rectangle(Dp(7), Dp(7), Dp(24), Dp(24));
        using (GraphicsPath path = MemoirIcons.Rounded(plate, Dp(6))) using (var fill = new SolidBrush(_palette.Card)) g.FillPath(fill, path);
        NoteBlock.DrawPin(g, RectangleF.Inflate(plate, -Dp(5), -Dp(5)), _palette.Accent);
    }

    /// <summary>The corner of the card is drawn over the image, readable on a light and a dark one.</summary>
    private void DrawCorner(Graphics g)
    {
        Rectangle corner = Corner!();
        if (corner.Bottom - Dp(6) > Bottom) return; // it lies in the caption
        int r = corner.Right - Left - Dp(6), b = corner.Bottom - Top - Dp(6);
        foreach (var (color, width) in new[] { (Color.FromArgb(150, Color.Black), 3.2f), (Color.White, 1.4f) })
        {
            using var pen = new Pen(color, Math.Max(1, Dp(width))) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(pen, r, b - Dp(8), r - Dp(8), b);
            g.DrawLine(pen, r, b - Dp(4), r - Dp(4), b);
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x84 && CanDrag && Corner is { } corner && Parent is { } card) // WM_NCHITTEST: the corner belongs to the card
        {
            var at = new Point((short)(m.LParam & 0xFFFF), (short)((m.LParam >> 16) & 0xFFFF));
            if (corner().Contains(card.PointToClient(at))) { m.Result = -1; return; } // HTTRANSPARENT
        }
        base.WndProc(ref m);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Focused) Focus();
        if (e is { Button: MouseButtons.Left, Clicks: 2 } && IsHandleCreated) BeginInvoke(() => Opened?.Invoke());
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        if (e is not MouseEventArgs) Opened?.Invoke(); // Enter or Space
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void Dispose(bool disposing) { if (disposing) _scaled?.Dispose(); base.Dispose(disposing); }
}

/// <summary>A dashed frame where something is being placed: the progress of an import or the place of a drop.</summary>
internal sealed class MediaFrame : Control
{
    private MemoirPalette _palette = MemoirPalette.For(true);
    private string _heading = "", _text = "";
    public QuietButton Cancel { get; } = new() { Name = "MemoirImportCancel", Text = "Zrušit", AccessibleName = "Zrušit vkládání" };

    public MediaFrame()
    {
        AccessibleRole = AccessibleRole.StatusBar;
        TabStop = false;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        Controls.Add(Cancel);
    }

    private int Px(float logical) => (int)Math.Round(logical * DeviceDpi / 96f);

    public void Show(string heading, string text, bool cancel)
    {
        (_heading, _text) = (heading, text);
        AccessibleName = heading + ". " + text;
        Cancel.Visible = cancel;
        Invalidate();
    }

    public void ApplyPalette(MemoirPalette palette)
    {
        _palette = palette;
        BackColor = palette.Page;
        Cancel.ApplyPalette(palette, palette.Card);
        Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (Cancel is null) return;
        int width = Cancel.ContentWidth();
        Cancel.SetBounds(Width - width - Px(12), (Height - Px(30)) / 2, width, Px(30));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using GraphicsPath path = MemoirIcons.Rounded(new RectangleF(Px(1), Px(1), Width - 2 * Px(1) - 1, Height - 2 * Px(1) - 1), Px(10));
        using (var fill = new SolidBrush(_palette.Card)) g.FillPath(fill, path);
        using (var pen = new Pen(_palette.Accent, Px(1.5f)) { DashPattern = [4, 3] }) g.DrawPath(pen, path);
        int icon = Px(20), x = Px(18);
        MemoirIcons.Draw(g, MemoirIcon.Image, new RectangleF(x, (Height - icon) / 2f, icon, icon), _palette.Accent);
        x += icon + Px(14);
        int width = Math.Max(1, (Cancel.Visible ? Cancel.Left : Width) - x - Px(8));
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
        using var bold = new Font(Font, FontStyle.Bold);
        TextRenderer.DrawText(g, _heading, bold, new Rectangle(x, Height / 2 - bold.Height, width, bold.Height), _palette.Text, flags);
        TextRenderer.DrawText(g, _text, Font, new Rectangle(x, Height / 2 + Px(1), width, Font.Height), _palette.Muted, flags);
    }
}

/// <summary>One image over the whole page. A click or Escape closes it.</summary>
internal sealed class PictureViewer : Control
{
    private MemoirPalette _palette = MemoirPalette.For(true);
    private Bitmap? _image, _scaled;
    private string _caption = "";
    private bool _pressed;
    public QuietButton CloseButton { get; } = new() { Name = "MemoirViewerClose", Icon = MemoirIcon.Close, AccessibleName = "Zavřít obrázek (Esc)" };
    public event Action? Closed;

    public PictureViewer()
    {
        Name = "MemoirPictureViewer";
        Visible = false;
        AccessibleRole = AccessibleRole.Graphic;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Controls.Add(CloseButton);
        CloseButton.Click += (_, _) => Close();
        Cursor = Cursors.Hand;
    }

    private int Px(float logical) => (int)Math.Round(logical * DeviceDpi / 96f);

    /// <summary>Takes over the image.</summary>
    public void Open(Bitmap? image, string caption)
    {
        Release();
        (_image, _caption, _pressed) = (image, caption, false);
        AccessibleName = "Obrázek: " + caption;
        Visible = true;
        BringToFront();
        Focus();
        Invalidate();
    }

    public void Close()
    {
        if (!Visible) return;
        Closed?.Invoke(); // moves the keyboard back before the viewer hides
        Visible = false;
        Release();
    }

    public void ApplyPalette(MemoirPalette palette)
    {
        _palette = palette;
        BackColor = palette.Page;
        CloseButton.ApplyPalette(palette, palette.Page);
        Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); CloseButton?.SetBounds(Width - Px(44), Px(10), Px(34), Px(34)); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _pressed = e.Button == MouseButtons.Left; }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_pressed) return; // the end of the double click that opened the image
        _pressed = false;
        Close();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        int pad = Px(20), text = Font.Height + Px(14);
        var room = new Rectangle(pad, Px(50), Width - 2 * pad, Height - Px(50) - text - Px(8));
        const TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
        TextRenderer.DrawText(g, _caption, Font, new Rectangle(pad, Height - text - Px(4), room.Width, text), _palette.Muted, flags);
        if (room.Width < 1 || room.Height < 1) return;
        if (_image is null) { TextRenderer.DrawText(g, PictureView.MissingText, Font, room, _palette.Muted, flags); return; }
        // Up to its own size at the scale of the screen, so a small picture stays sharp.
        float scale = Math.Min(Math.Min((float)room.Width / _image.Width, (float)room.Height / _image.Height), Math.Max(1, DeviceDpi / 96f));
        var size = new Size(Math.Max(1, (int)(_image.Width * scale)), Math.Max(1, (int)(_image.Height * scale)));
        if (_scaled?.Size != size)
        {
            _scaled?.Dispose();
            _scaled = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using Graphics target = Graphics.FromImage(_scaled);
            PictureView.Draw(target, _image, new(Point.Empty, size));
        }
        g.DrawImageUnscaled(_scaled, room.X + (room.Width - size.Width) / 2, room.Y + (room.Height - size.Height) / 2);
    }

    private void Release() { _image?.Dispose(); _scaled?.Dispose(); _image = _scaled = null; }
    protected override void Dispose(bool disposing) { if (disposing) Release(); base.Dispose(disposing); }
}
