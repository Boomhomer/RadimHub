using RadimHub.Modules.Memoir.Data;

namespace RadimHub.Modules.Memoir.UI;

/// <summary>
/// The zoom of the board, remembered for every page. It belongs to the way of showing: the stored places and sizes stay in
/// the units of 100 % and the text keeps its own. A flowing page and Home are always at 100 %.
/// </summary>
internal sealed partial class MemoirWorkspace
{
    private readonly QuietButton _zoomOut = new() { Name = "MemoirZoomOut", Icon = MemoirIcon.Minus, AccessibleName = "Zmenšit", KeepsFocus = true },
        _zoomValue = new() { Name = "MemoirZoomValue", Text = "100 %", Longest = "100 %", KeepsFocus = true },
        _zoomIn = new() { Name = "MemoirZoomIn", Icon = MemoirIcon.Plus, AccessibleName = "Zvětšit", KeepsFocus = true },
        _zoomFit = new() { Name = "MemoirZoomFit", Icon = MemoirIcon.Fit, AccessibleName = "Zobrazit vše", KeepsFocus = true };
    private int _wheel;

    internal FloatingBar ZoomBar => _zoomBar;
    internal int ZoomPercent => _page is { } page && !Flowing ? _session.Zoom(page) : 100;
    private float Zoom => ZoomPercent / 100f;

    /// <summary>The pixels of one unit of the board: the scale of the screen times the zoom.</summary>
    private float BoardScale => DpiScale * Zoom;
    private int At(int unit) => (int)Math.Round(unit * BoardScale);
    private int OnBoard(int device) => (int)Math.Round(device / BoardScale);
    private static int OnGrid(float unit) => (int)Math.Round(unit / GridStep) * GridStep;

    /// <summary>Where a moved edge belongs. One that stayed keeps its exact place, on a small zoom several units share a pixel.</summary>
    private int Landed(int device, int current) => device == At(current) ? current : _grid ? OnGrid(device / BoardScale) : OnBoard(device);

    private FloatingBar BuildZoomBar()
    {
        _zoomOut.Click += (_, _) => StepZoom(-1);
        _zoomIn.Click += (_, _) => StepZoom(1);
        _zoomValue.Click += (_, _) => SetZoom(100);
        _zoomFit.Click += (_, _) => FitBoard();
        foreach (var (button, tip) in new[] { (_zoomOut, "Zmenšit (Ctrl+minus)"), (_zoomValue, "Zpět na 100 %"), (_zoomIn, "Zvětšit (Ctrl+plus)"), (_zoomFit, "Zobrazit vše") }) _tips.SetToolTip(button, tip);
        return new FloatingBar([_zoomOut, _zoomValue, _zoomIn], [_zoomFit]) { Name = "MemoirZoomBar", AccessibleName = "Měřítko nástěnky", Visible = false };
    }

    private void UpdateZoomBar()
    {
        int percent = ZoomPercent;
        _zoomValue.Text = percent + " %";
        _zoomValue.AccessibleName = $"Měřítko {percent} %, zpět na 100 %";
        _zoomOut.Enabled = percent > MemoirSession.ZoomLevels[0];
        _zoomIn.Enabled = percent < MemoirSession.ZoomLevels[^1];
        _zoomFit.Enabled = _blocks.Count > 0;
    }

    /// <summary>In the right corner next to the insert bar, or above it when the window is too narrow for both.</summary>
    private void PlaceZoomBar()
    {
        _zoomBar.Visible = _boardBar.Visible;
        Size bar = _zoomBar.Arrange();
        int left = _stage.Width - bar.Width - Px(20);
        bool beside = left >= _boardBar.Right + Px(12);
        _zoomBar.SetBounds(beside ? left : Math.Min(left, _boardBar.Right - bar.Width), beside ? _boardBar.Top : _boardBar.Top - bar.Height - Px(8), bar.Width, bar.Height);
    }

    /// <summary>Ctrl with plus or minus, also while writing. Ctrl+0 stays with the format of the text.</summary>
    private bool RunZoomKey(Keys keys)
    {
        if (Flowing || _page is null || (keys & Keys.Modifiers) is not (Keys.Control or (Keys.Control | Keys.Shift))) return false;
        int step = (keys & Keys.KeyCode) switch { Keys.Add or Keys.Oemplus => 1, Keys.Subtract or Keys.OemMinus => -1, _ => 0 };
        if (step == 0) return false;
        StepZoom(step);
        return true;
    }

    /// <summary>One notch of the wheel is one step; a fine wheel or a touchpad adds its parts up.</summary>
    private void WheelZoom(int turn, Point screen)
    {
        if (Flowing) return;
        if (Math.Sign(turn) != Math.Sign(_wheel)) _wheel = 0;
        _wheel += turn;
        int steps = _wheel / 120;
        _wheel %= 120;
        if (steps != 0) StepZoom(steps, _canvas.PointToClient(screen));
    }

    private void StepZoom(int steps, Point? anchor = null)
    {
        int[] levels = MemoirSession.ZoomLevels;
        SetZoom(levels[Math.Clamp(Array.IndexOf(levels, ZoomPercent) + steps, 0, levels.Length - 1)], anchor);
    }

    /// <summary>Changes the zoom so that the board stays in its place under the anchor, or in the middle of the window.</summary>
    internal void SetZoom(int percent, Point? anchor = null)
    {
        if (percent == ZoomPercent) return;
        Point fixedAt = anchor ?? new(_canvas.ClientSize.Width / 2, _canvas.ClientSize.Height / 2), scroll = _canvas.AutoScrollPosition;
        float x = (fixedAt.X - scroll.X) / BoardScale, y = (fixedAt.Y - scroll.Y) / BoardScale;
        ShowZoom(percent, () => new((int)Math.Round(x * BoardScale) - fixedAt.X, (int)Math.Round(y * BoardScale) - fixedAt.Y));
    }

    /// <summary>The largest zoom up to 100 % that shows every note, or as many as the smallest one can, from where the notes begin.</summary>
    internal void FitBoard()
    {
        if (Flowing || _blocks.Count == 0) return;
        Rectangle notes = _blocks.Select(block => new Rectangle(block.Note.X, block.Note.Y, block.Note.Width, block.Note.Height)).Aggregate(Rectangle.Union);
        bool Fits(int percent)
        {
            float scale = DpiScale * percent / 100;
            int width = _canvas.Width, height = _canvas.Height;
            // A scroll bar takes its place only when the board needs it, and may bring the other one.
            bool below = notes.Bottom * scale + Px(72) > height, beside = notes.Right * scale + Px(24) > width - (below ? SystemInformation.VerticalScrollBarWidth : 0);
            if (beside) height -= SystemInformation.HorizontalScrollBarHeight;
            if (below || beside && notes.Bottom * scale + Px(72) > height) width -= SystemInformation.VerticalScrollBarWidth;
            // The commands at the bottom must not cover the last notes.
            return notes.Width * scale + Px(24 + 8) <= width && notes.Height * scale + Px(24 + 72) <= height;
        }
        int[] levels = [.. MemoirSession.ZoomLevels.Where(level => level <= 100)];
        int percent = levels.LastOrDefault(Fits, levels[0]);
        ShowZoom(percent, () => new(At(notes.X) - Px(24), At(notes.Y) - Px(24)));
    }

    private void ShowZoom(int percent, Func<Point> scroll)
    {
        // The mouse holds a note or a rectangle: the scale must not change under it.
        if (_page is not { } page || Flowing || _marquee is not null || _blocks.Any(block => block.Moving)) return;
        if (percent != _session.Zoom(page))
        {
            _session.SetZoom(page, percent);
            _layoutDirty = true;
        }
        NativeTheme.DrawOnce(_canvas, () =>
        {
            _canvas.SuspendLayout();
            foreach (NoteBlock block in _blocks) block.Zoom = Zoom;
            _canvas.ResumeLayout();
            PlaceBlocks();
            Point to = scroll();
            _canvas.AutoScrollPosition = new(Math.Max(0, to.X), Math.Max(0, to.Y));
        });
        UpdateZoomBar();
        UpdateSelectionBar();
        UpdateFormatBar();
        UpdateTableBar();
        UpdatePictureBar(); // the board moved after its notes were placed
    }
}
