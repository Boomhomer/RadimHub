using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using RadimHub.Controls;
using RadimHub.Harvester;

namespace RadimHub.Modules.Harvester.UI;

/// <summary>Reads pictures of the working folder; an unreadable one is null and is drawn as a text.</summary>
internal static class PictureFile
{
    /// <summary>A copy no larger than the box, with the size of the file. The file does not stay open.</summary>
    public static (Bitmap Image, Size Full)? Read(string path, Size box)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var image = Image.FromStream(stream, false, false);
            var place = Fit(image.Size, new(Point.Empty, box));
            var copy = new Bitmap(place.Width, place.Height, PixelFormat.Format32bppPArgb);
            using var g = Graphics.FromImage(copy);
            g.Clear(Color.White);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(image, 0, 0, place.Width, place.Height);
            return (copy, image.Size);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or ExternalException or OutOfMemoryException) { return null; }
    }

    /// <summary>The whole picture in the middle of the box, never enlarged.</summary>
    public static Rectangle Fit(Size picture, Rectangle box)
    {
        double scale = Math.Min(1, Math.Min((double)box.Width / picture.Width, (double)box.Height / picture.Height));
        int width = Math.Max(1, (int)(picture.Width * scale)), height = Math.Max(1, (int)(picture.Height * scale));
        return new(box.X + (box.Width - width) / 2, box.Y + (box.Height - height) / 2, width, height);
    }
}

/// <summary>Pictures of one product as tiles. A click or Space chooses, a double click or Enter opens the large preview.</summary>
internal sealed class PictureGrid : Panel
{
    private sealed record Thumb(Bitmap? Image, Size Full);
    private HarvesterLook _look = new(true);
    private PickStore? _store;
    private Pick? _pick;
    private IReadOnlyList<int?> _numbers = [];
    private Thumb?[] _thumbs = [];
    private CancellationTokenSource _loading = new();
    private int _current;

    public event Action<int>? Toggle;
    public event Action<int>? Open;
    public event Action<int, Point>? Menu;

    public PictureGrid()
    {
        Name = "HarvesterPictures";
        AccessibleName = "Fotky produktu";
        AccessibleRole = AccessibleRole.List;
        DoubleBuffered = ResizeRedraw = true;
        SetStyle(ControlStyles.Selectable | ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, true);
        TabStop = true;
        AutoScroll = true;
    }

    public int Current => _current;
    /// <summary>Every thumbnail was read or refused.</summary>
    internal bool Loaded => _thumbs.All(thumb => thumb != null);
    internal Bitmap? Thumbnail(int index) => index < _thumbs.Length ? _thumbs[index]?.Image : null;
    private int Px(int value) => LogicalToDeviceUnits(value);

    public void ApplyTheme(HarvesterLook look) { _look = look; BackColor = look.Tokens.Panel; look.ScrollBars(this); Invalidate(); }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); _look.ScrollBars(this); }

    public void Show(PickStore store, Pick? pick)
    {
        bool same = pick != null && _pick != null && pick.Pictures.Select(picture => picture.File).SequenceEqual(_pick.Pictures.Select(picture => picture.File));
        (_store, _pick, _numbers) = (store, pick, pick?.Numbers() ?? []);
        if (!same)
        {
            Forget();
            _current = 0;
            _thumbs = new Thumb?[pick?.Pictures.Count ?? 0];
            AutoScrollPosition = Point.Empty;
            if (_thumbs.Length > 0) _ = LoadAsync(store, pick!, _thumbs, _loading.Token);
        }
        Measure();
        Describe();
        Invalidate();
    }

    private async Task LoadAsync(PickStore store, Pick pick, Thumb?[] target, CancellationToken token)
    {
        var box = new Size(Px(320), Px(240));
        for (int i = 0; i < target.Length; i++)
        {
            string path = store.PathOf(pick.Pictures[i].File);
            var read = await Task.Run(() => PictureFile.Read(path, box));
            if (token.IsCancellationRequested || IsDisposed) { read?.Image.Dispose(); return; }
            target[i] = new(read?.Image, read?.Full ?? Size.Empty);
            Invalidate();
            if (i == _current) Describe();
        }
    }

    private void Forget()
    {
        _loading.Cancel();
        _loading = new();
        foreach (var thumb in _thumbs) thumb?.Image?.Dispose();
        _thumbs = [];
    }

    private int Columns => Math.Max(1, (ClientSize.Width - Px(16) * 2 + Px(12)) / Px(126 + 12));
    private Size Tile => new(Math.Max(Px(60), Math.Min(Px(260), (ClientSize.Width - Px(16) * 2 - (Columns - 1) * Px(12)) / Columns)), 0);
    private int Foot => Px(28);
    private int RowHeight => Tile.Width * 3 / 4 + Foot + Px(12);

    private Rectangle Place(int index)
    {
        int width = Tile.Width;
        return new(Px(16) + index % Columns * (width + Px(12)), Px(6) + index / Columns * RowHeight + AutoScrollPosition.Y, width, RowHeight - Px(12));
    }

    private void Measure()
    {
        if (_look is null) return;
        int rows = (_numbers.Count + Columns - 1) / Columns;
        AutoScrollMinSize = new(0, rows == 0 ? 0 : rows * RowHeight + Px(6));
    }
    protected override void OnClientSizeChanged(EventArgs e) { base.OnClientSizeChanged(e); Measure(); }

    private int At(Point point)
    {
        for (int i = 0; i < _numbers.Count; i++) if (Place(i).Contains(point)) return i;
        return -1;
    }

    public void MoveTo(int index)
    {
        if (_numbers.Count == 0) return;
        _current = Math.Clamp(index, 0, _numbers.Count - 1);
        var place = Place(_current);
        int top = -AutoScrollPosition.Y;
        if (place.Top < Px(6) && top > 0) AutoScrollPosition = new(0, top + place.Top - Px(6));
        else if (place.Bottom > ClientSize.Height) AutoScrollPosition = new(0, top + place.Bottom - ClientSize.Height + Px(4));
        Describe();
        Invalidate();
    }

    private void Describe()
    {
        AccessibleDescription = _pick == null || _numbers.Count == 0 ? "" : $"Obrázek {_current + 1} z {_numbers.Count}, " + Caption(_current) + (SizeText(_current) is { Length: > 0 } size ? ", " + size : "");
        if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.DescriptionChange, -1);
    }

    private string Caption(int index) => _numbers[index] switch { null => "nebrat", 0 => "Hlavní", { } number => number.ToString() };
    private string SizeText(int index) => index < _thumbs.Length && _thumbs[index] is { Image: not null } thumb ? $"{thumb.Full.Width} × {thumb.Full.Height}" : "";

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.Enter || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Modifiers != Keys.None || _numbers.Count == 0) return;
        e.Handled = true;
        switch (e.KeyCode)
        {
            case Keys.Left: MoveTo(_current - 1); break;
            case Keys.Right: MoveTo(_current + 1); break;
            case Keys.Up: if (_current >= Columns) MoveTo(_current - Columns); break;
            case Keys.Down: if (_current / Columns < (_numbers.Count - 1) / Columns) MoveTo(_current + Columns); break;
            case Keys.Home: MoveTo(0); break;
            case Keys.End: MoveTo(_numbers.Count - 1); break;
            case Keys.Space: Toggle?.Invoke(_current); break;
            case Keys.Enter: Open?.Invoke(_current); break;
            case Keys.Apps: Menu?.Invoke(_current, new(Place(_current).Left + Px(20), Place(_current).Top + Px(20))); break;
            default: e.Handled = false; break;
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        int index = At(e.Location);
        if (index < 0) return;
        MoveTo(index);
        if (e.Button == MouseButtons.Right) Menu?.Invoke(index, e.Location);
        if (e.Button != MouseButtons.Left) return;
        Toggle?.Invoke(index); // the second press of a double click takes the first choice back
        if (e.Clicks == 2) Open?.Invoke(index);
    }

    protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); Invalidate(); }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        for (int i = 0; i < _numbers.Count; i++)
        {
            var box = Place(i);
            if (box.Bottom < 0 || box.Top > ClientSize.Height) continue;
            bool chosen = _numbers[i] != null;
            var round = new Size(Px(8), Px(8));
            var paper = new Rectangle(box.X, box.Y, box.Width, box.Height - Foot);
            using (var foot = new SolidBrush(_look.Tokens.Raised)) g.FillRoundedRectangle(foot, box, round);
            using (var white = new SolidBrush(Color.White)) g.FillRoundedRectangle(white, paper, round);
            if (_thumbs[i] is { Image: { } image })
            {
                var place = PictureFile.Fit(image.Size, Rectangle.Inflate(paper, -Px(8), -Px(6)));
                using var faded = new ImageAttributes();
                if (!chosen) faded.SetColorMatrix(new ColorMatrix { Matrix33 = .35f });
                g.DrawImage(image, place, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, faded);
            }
            else TextRenderer.DrawText(g, _thumbs[i] == null ? "…" : "Nejde zobrazit", Font, paper, ControlTokens.Light.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            using (var edge = new Pen(chosen ? _look.Accent : _look.Tokens.Border, Px(chosen ? 2 : 1))) g.DrawRoundedRectangle(edge, box, round);
            if (i == _current && Focused)
                using (var focus = new Pen(HarvesterLook.Contrast ? SystemColors.WindowText : _look.Tokens.Text, Px(2))) g.DrawRoundedRectangle(focus, Rectangle.Inflate(box, Px(4), Px(4)), new Size(Px(12), Px(12)));

            var mark = new Rectangle(box.X + Px(7), box.Y + Px(7), Px(22), Px(22));
            using (var fill = new SolidBrush(chosen ? _look.Accent : Color.White)) g.FillRoundedRectangle(fill, mark, new Size(Px(5), Px(5)));
            if (chosen)
                using (var tick = new Pen(_look.OnAccent, Px(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLines(tick, [new Point(mark.X + Px(6), mark.Y + Px(11)), new Point(mark.X + Px(10), mark.Y + Px(15)), new Point(mark.X + Px(16), mark.Y + Px(7))]);
            else using (var frame = new Pen(ControlTokens.Light.Muted, Px(1))) g.DrawRoundedRectangle(frame, mark, new Size(Px(5), Px(5)));

            const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
            var line = new Rectangle(box.X + Px(9), box.Bottom - Foot, box.Width - Px(18), Foot);
            string caption = Caption(i), size = SizeText(i);
            int width = TextRenderer.MeasureText(caption, Font, Size.Empty, flags & ~TextFormatFlags.EndEllipsis).Width;
            if (_numbers[i] == 0)
            {
                var badge = new Rectangle(line.X - Px(3), line.Y + Px(4), width + Px(10), Foot - Px(8));
                using (var fill = new SolidBrush(_look.Accent)) g.FillRoundedRectangle(fill, badge, new Size(Px(5), Px(5)));
                TextRenderer.DrawText(g, caption, Font, badge, _look.OnAccent, flags | TextFormatFlags.HorizontalCenter);
                width = badge.Width;
            }
            else TextRenderer.DrawText(g, caption, Font, line with { Width = Math.Min(line.Width, width + Px(4)) }, chosen ? _look.Tokens.Text : _look.Tokens.Muted, flags);
            TextRenderer.DrawText(g, size, Font, new Rectangle(line.X + width + Px(2), line.Y, Math.Max(0, line.Width - width + Px(1)), line.Height), _look.Tokens.Muted, flags | TextFormatFlags.Right);
        }
    }

    protected override void Dispose(bool disposing) { if (disposing) Forget(); base.Dispose(disposing); }
}

/// <summary>The card beside the list: the pictures of the selected product, what was found and the way to the next one.</summary>
internal sealed class PickPanel : Panel
{
    private readonly Font _bold = new("Segoe UI", 11, FontStyle.Bold);
    private HarvesterLook _look = new(true);
    private string _title = "", _info = "", _documents = "", _empty = "";

    public PictureGrid Grid { get; } = new();
    public QuietButton All { get; } = new() { Name = "HarvesterPickAll", Text = "Vybrat vše" };
    public QuietButton None { get; } = new() { Name = "HarvesterPickNone", Text = "Nic" };
    public FluentButton Web { get; } = new() { Name = "HarvesterPickWeb", Text = "Otevřít web" };
    public FluentButton Next { get; } = new() { Name = "HarvesterPickNext", Text = "Další produkt" };
    private FluentButton[] Actions => [Web, None, All];

    public PickPanel()
    {
        Name = "HarvesterPick";
        DoubleBuffered = ResizeRedraw = true;
        Controls.AddRange([All, None, Web, Grid, Next]);
    }

    internal string Info => _info;
    internal string Documents => _documents;
    private int Px(int value) => LogicalToDeviceUnits(value);

    public void ApplyTheme(HarvesterLook look)
    {
        _look = look;
        BackColor = look.Tokens.Panel;
        foreach (var button in Actions.Append(Next)) look.Apply(button);
        Grid.ApplyTheme(look);
        Invalidate();
    }

    public void Show(PickStore store, string code, Pick? pick, string info, string documents, string empty, bool web, bool next)
    {
        (_title, _info, _documents, _empty) = (code, info, documents, empty);
        AccessibleName = $"{code} {info}".Trim();
        bool pictures = pick is { Pictures.Count: > 0 };
        All.Visible = None.Visible = Grid.Visible = pictures;
        Web.Visible = web;
        Next.Visible = next;
        Grid.Show(store, pick);
        PerformLayout();
        Invalidate();
    }

    private int WidthOf(Control button) => TextRenderer.MeasureText(button.Text, button.Font).Width + Px(26);
    private int ButtonsWidth => Actions.Where(button => button.Visible).Sum(button => WidthOf(button) + Px(6));
    /// <summary>Without enough room the buttons go below the title.</summary>
    private bool Stacked => ClientSize.Width - ButtonsWidth - Px(32) < Px(300);
    private int Head => Px(Stacked && ButtonsWidth > 0 ? 92 : 56);
    private int FootHeight => Next.Visible || _documents.Length > 0 ? Px(54) : 0;

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_look is null || Grid is null || Next is null) return;
        int x = ClientSize.Width - Px(12), y = Px(Stacked ? 48 : 11), height = Px(34);
        foreach (var button in Actions.Where(button => button.Visible))
        {
            button.SetBounds(x - WidthOf(button), y, WidthOf(button), height);
            x = button.Left - Px(6);
        }
        Grid.SetBounds(1, Head, Math.Max(1, ClientSize.Width - 2), Math.Max(1, ClientSize.Height - Head - FootHeight - Px(6)));
        if (Next.Visible) Next.SetBounds(ClientSize.Width - Px(12) - WidthOf(Next), ClientSize.Height - Px(10) - height, WidthOf(Next), height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var box = new Rectangle(0, 0, Width - 1, Height - 1);
        var round = new Size(Px(10), Px(10));
        using (var fill = new SolidBrush(_look.Tokens.Panel)) g.FillRoundedRectangle(fill, box, round);
        using (var pen = new Pen(_look.Tokens.Border))
        {
            g.DrawRoundedRectangle(pen, box, round);
            if (FootHeight > 0) g.DrawLine(pen, 1, Height - FootHeight, Width - 2, Height - FootHeight);
        }
        const TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
        int left = Px(16), right = Stacked ? Width - left : Actions.Where(button => button.Visible).Select(button => button.Left).DefaultIfEmpty(Width - left).Min() - Px(6);
        int title = Math.Min(TextRenderer.MeasureText(_title, _bold, Size.Empty, flags & ~TextFormatFlags.EndEllipsis).Width + Px(4), Math.Max(0, right - left));
        TextRenderer.DrawText(g, _title, _bold, new Rectangle(left, Px(8), title, Px(40)), _look.Tokens.Text, flags);
        TextRenderer.DrawText(g, _info, Font, new Rectangle(left + title + Px(10), Px(8), Math.Max(0, right - left - title - Px(10)), Px(40)), _look.Tokens.Muted, flags);
        if (FootHeight > 0) TextRenderer.DrawText(g, _documents, Font, new Rectangle(left, Height - FootHeight, (Next.Visible ? Next.Left : Width) - left - Px(8), FootHeight), _look.Tokens.Muted, flags);
        if (!Grid.Visible) TextRenderer.DrawText(g, _empty, Font, new Rectangle(left, Head, Width - 2 * left, Height - Head - FootHeight), _look.Tokens.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
    }

    protected override void Dispose(bool disposing) { base.Dispose(disposing); if (disposing) _bold.Dispose(); }
}

/// <summary>One picture over the whole module. Arrows move, Space chooses, Escape or Enter closes.</summary>
internal sealed class PictureView : Panel
{
    private readonly Font _bold = new("Segoe UI", 12, FontStyle.Bold);
    private readonly PictureGrid _grid;
    private HarvesterLook _look = new(true);
    private PickStore? _store;
    private Pick? _pick;
    private int _index;
    private string? _shown;
    private (Bitmap Image, Size Full)? _picture;

    public FluentButton Choose { get; } = new() { Name = "HarvesterViewChoose" };
    public FluentButton Main { get; } = new() { Name = "HarvesterViewMain", Text = "Nastavit jako hlavní" };
    public FluentButton Exit { get; } = new() { Name = "HarvesterViewClose", Text = "Zavřít" };
    public event Action<int>? Toggle;
    public event Action<int>? MakeMain;

    public PictureView(PictureGrid grid)
    {
        _grid = grid;
        Name = "HarvesterView";
        AccessibleName = "Velký náhled";
        Dock = DockStyle.Fill;
        Visible = false;
        DoubleBuffered = ResizeRedraw = true;
        SetStyle(ControlStyles.Selectable, true);
        TabStop = true;
        Controls.AddRange([Choose, Main, Exit]);
        Choose.Click += (_, _) => Toggle?.Invoke(_index);
        Main.Click += (_, _) => MakeMain?.Invoke(_index);
        Exit.Click += (_, _) => Close();
    }

    internal int Index => _index;
    private int Px(int value) => LogicalToDeviceUnits(value);
    public void ApplyTheme(HarvesterLook look)
    {
        _look = look;
        BackColor = look.Tokens.Canvas;
        foreach (var button in new[] { Choose, Main, Exit }) look.Apply(button);
        Invalidate();
    }

    public void Show(PickStore store, Pick pick, int index)
    {
        (_store, _pick, _index) = (store, pick, index);
        string path = store.PathOf(pick.Pictures[index].File);
        if (_shown != path)
        {
            _picture?.Image.Dispose();
            (_shown, _picture) = (path, PictureFile.Read(path, new(4000, 4000)));
        }
        bool chosen = pick.Pictures[index].Chosen;
        Choose.Text = chosen ? "Nebrat" : "Vybrat";
        Main.Enabled = pick.Numbers()[index] != 0;
        AccessibleDescription = Info;
        if (!Visible) { Visible = true; BringToFront(); Select(); }
        PerformLayout();
        Invalidate();
    }

    public void Close()
    {
        if (!Visible) return;
        Visible = false;
        _picture?.Image.Dispose();
        (_picture, _shown) = (null, null);
        _grid.MoveTo(_index);
        _grid.Select();
    }

    private string Info => _pick == null ? "" : $"obrázek {_index + 1} z {_pick.Pictures.Count}" + (_picture is { } picture ? $" · {picture.Full.Width} × {picture.Full.Height}" : "") +
        (_pick.Numbers()[_index] switch { null => " · nebrat", 0 => " · hlavní", { } number => $" · číslo {number}" });

    private void Go(int index) { if (_pick != null && index >= 0 && index < _pick.Pictures.Count) Show(_store!, _pick, index); }

    /// <summary>The keys work with the focus on a button too.</summary>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Left or Keys.Up: Go(_index - 1); return true;
            case Keys.Right or Keys.Down: Go(_index + 1); return true;
            case Keys.Escape: Close(); return true;
            case Keys.Enter when Focused: Close(); return true;
            case Keys.Space when Focused: Toggle?.Invoke(_index); return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private Rectangle Paper => new(Px(20), Px(64), Math.Max(1, ClientSize.Width - Px(40)), Math.Max(1, ClientSize.Height - Px(64 + 92)));
    private Rectangle Small(int index)
    {
        int count = _pick!.Pictures.Count, width = Math.Min(Px(78), Math.Max(Px(20), (ClientSize.Width - Px(40)) / count - Px(6)));
        return new((ClientSize.Width - count * (width + Px(6)) + Px(6)) / 2 + index * (width + Px(6)), ClientSize.Height - Px(78), width, Px(60));
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (Exit is null) return;
        int x = ClientSize.Width - Px(20);
        foreach (var button in new[] { Exit, Main, Choose })
        {
            int width = TextRenderer.MeasureText(button == Choose ? "Nebrat" : button.Text, button.Font).Width + Px(28);
            button.SetBounds(x - width, Px(14), width, Px(36));
            x -= width + Px(8);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Select();
        if (_pick == null || e.Button != MouseButtons.Left) return;
        for (int i = 0; i < _pick.Pictures.Count; i++) if (Small(i).Contains(e.Location)) { Go(i); return; }
        if (!Paper.Contains(e.Location)) return;
        Go(_index + (e.X < Paper.X + Paper.Width / 2 ? -1 : 1));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        if (_pick == null) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        const TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
        int left = Px(20), room = Math.Max(0, Choose.Left - left - Px(10)), title = Math.Min(room, TextRenderer.MeasureText(_pick.Code, _bold, Size.Empty, flags & ~TextFormatFlags.EndEllipsis).Width + Px(4));
        TextRenderer.DrawText(g, _pick.Code, _bold, new Rectangle(left, Px(12), title, Px(40)), _look.Tokens.Text, flags);
        TextRenderer.DrawText(g, Info, Font, new Rectangle(left + title + Px(10), Px(12), Math.Max(0, room - title - Px(10)), Px(40)), _look.Tokens.Muted, flags);
        var round = new Size(Px(10), Px(10));
        using (var white = new SolidBrush(Color.White)) g.FillRoundedRectangle(white, Paper, round);
        if (_picture is { } picture) g.DrawImage(picture.Image, PictureFile.Fit(picture.Image.Size, Rectangle.Inflate(Paper, -Px(50), -Px(14))));
        else TextRenderer.DrawText(g, "Obrázek nejde zobrazit", Font, Paper, ControlTokens.Light.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        using (var arrow = new Pen(ControlTokens.Light.Muted, Px(3)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            int y = Paper.Y + Paper.Height / 2, size = Px(9);
            if (_index > 0) g.DrawLines(arrow, [new Point(Paper.X + Px(26), y - size), new Point(Paper.X + Px(26) - size, y), new Point(Paper.X + Px(26), y + size)]);
            if (_index < _pick.Pictures.Count - 1) g.DrawLines(arrow, [new Point(Paper.Right - Px(26), y - size), new Point(Paper.Right - Px(26) + size, y), new Point(Paper.Right - Px(26), y + size)]);
        }
        for (int i = 0; i < _pick.Pictures.Count; i++)
        {
            var box = Small(i);
            bool chosen = _pick.Pictures[i].Chosen;
            using (var white = new SolidBrush(Color.White)) g.FillRoundedRectangle(white, box, new Size(Px(6), Px(6)));
            if (_grid.Thumbnail(i) is { } thumb)
            {
                using var faded = new ImageAttributes();
                if (!chosen) faded.SetColorMatrix(new ColorMatrix { Matrix33 = .35f });
                g.DrawImage(thumb, PictureFile.Fit(thumb.Size, Rectangle.Inflate(box, -Px(4), -Px(4))), 0, 0, thumb.Width, thumb.Height, GraphicsUnit.Pixel, faded);
            }
            using (var edge = new Pen(chosen ? _look.Accent : _look.Tokens.Border, Px(chosen ? 2 : 1))) g.DrawRoundedRectangle(edge, box, new Size(Px(6), Px(6)));
            if (i == _index) using (var here = new Pen(_look.Tokens.Text, Px(2))) g.DrawRoundedRectangle(here, Rectangle.Inflate(box, Px(3), Px(3)), new Size(Px(8), Px(8)));
        }
    }

    protected override void Dispose(bool disposing) { base.Dispose(disposing); if (disposing) { _bold.Dispose(); _picture?.Image.Dispose(); } }
}
