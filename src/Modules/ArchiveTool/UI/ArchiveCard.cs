using System.ComponentModel;
using System.Drawing.Drawing2D;
using RadimHub.Controls;

namespace RadimHub.Modules.ArchiveTool.UI;

internal enum CardState { Idle, Plan, Blocked, Done, Partial, Cancelled, Failed }

internal sealed record CardLine(string Text, string Icon, Tone Tone = Tone.Muted);

/// <summary>What the card under the list says: what will be made, or how it ended.</summary>
internal sealed record CardContent(CardState State, string Title, string Detail = "", string? Icon = null)
{
    public IReadOnlyList<CardLine> Lines { get; init; } = [];
    /// <summary>The result the button Otevřít složku shows.</summary>
    public string? OpenPath { get; init; }
    /// <summary>Longer explanation shown as a tip.</summary>
    public string? Tip { get; init; }

    public string AllText => string.Join(Environment.NewLine, new[] { Title, Detail }.Where(s => s.Length > 0).Concat(Lines.Select(l => "• " + l.Text)));
}

/// <summary>
/// The card under the list: an icon, a title, a detail, a scrolling list of lines and the actions of the page.
/// While a job runs, its progress takes the place of the content, which comes back or is replaced by the result.
/// </summary>
internal sealed class ArchiveCard : Control
{
    private readonly Font _bold = new("Segoe UI", 9.5f, FontStyle.Bold);
    private readonly CardLines _lines = new();
    private readonly ThinProgress _progress = new() { Visible = false };
    private readonly ToolTip _tips = new();
    private readonly ContextMenuStrip _menu = new() { ShowImageMargin = false };
    private ArchiveLook _look = new(true);
    private string? _jobTitle, _jobDetail;
    private Rectangle _title, _detail;

    public CardContent Content { get; private set; } = new(CardState.Idle, "");
    public IconButton Open { get; }
    /// <summary>The actions of the page in the card, from the left.</summary>
    public List<IconButton> Actions { get; } = [];

    public ArchiveCard(string prefix)
    {
        Name = prefix + "Card";
        DoubleBuffered = true;
        ResizeRedraw = true;
        SetStyle(ControlStyles.Selectable, false);
        AccessibleRole = AccessibleRole.StatusBar;
        Open = new(prefix + "OpenResult", "Otevřít složku", ArchiveIcons.OpenFolder) { Offered = false };
        _lines.Name = prefix + "CardLines";
        _progress.Name = prefix + "Progress";
        Controls.AddRange([_lines, _progress, Open]);
        _menu.Items.Add("Kopírovat text", null, (_, _) => Copy());
        ContextMenuStrip = _menu;
        _lines.CopyRequested += Copy;
    }

    private int Px(int value) => LogicalToDeviceUnits(value);
    public bool JobShown => _jobTitle is not null;
    public string TitleText => _jobTitle ?? Content.Title;
    public string DetailText => _jobTitle is null ? Content.Detail : _jobDetail ?? "";
    /// <summary>Everything the card says, for the clipboard, assistive tools and tests.</summary>
    public string AllText => JobShown ? TitleText + Environment.NewLine + DetailText : Content.AllText;

    private void Copy()
    {
        try { if (AllText.Length > 0) Clipboard.SetText(AllText); }
        catch (System.Runtime.InteropServices.ExternalException) { } // the clipboard is held by another program
    }

    public void Show(CardContent content)
    {
        Content = content;
        Open.Offered = !JobShown && content.OpenPath is not null;
        _lines.SetLines(content.Lines);
        Changed();
    }

    public void ShowJob(string title, string detail, double? value)
    {
        bool started = !JobShown, moved = started || _jobTitle != title;
        _jobTitle = title;
        _jobDetail = detail;
        _progress.Value = value;
        if (started) { _progress.Visible = true; Open.Offered = false; }
        if (moved) Changed();
        else { AccessibleName = AllText; Invalidate(_detail); }
    }

    public void EndJob()
    {
        if (!JobShown) return;
        _jobTitle = _jobDetail = null;
        _progress.Visible = false;
        Open.Offered = Content.OpenPath is not null;
        Changed();
    }

    private void Changed()
    {
        AccessibleName = AllText;
        _tips.SetToolTip(this, JobShown ? "" : Content.Tip ?? (Content.Detail.Length > 0 ? Content.Detail : ""));
        Parent?.PerformLayout();
        PerformLayout();
        Invalidate();
    }

    public void ApplyTheme(ArchiveLook look)
    {
        _look = look;
        BackColor = look.Tokens.Panel;
        ForeColor = look.Tokens.Text;
        _lines.ApplyTheme(look);
        _progress.ApplyTheme(look);
        look.Apply(Open);
        look.Apply(_menu);
        Invalidate(true);
    }

    // ---- Layout: one method measures and places, so the page asks for exactly the height the card then uses. ---------------

    private const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

    /// <summary>The height the card needs for the width; a long list of lines is limited and scrolls.</summary>
    public int MeasureHeight(int width, int limit) => Place(width, limit, apply: false);

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_lines is not null && Width > 0) Place(Width, Height, apply: true);
    }

    private int Place(int width, int limit, bool apply)
    {
        int pad = Px(16), icon = Px(24), left = pad + icon + Px(14), gap = Px(10);
        var buttons = new[] { Open }.Concat(Actions).Where(b => b.Offered).ToArray();
        int actions = buttons.Sum(b => b.FitWidth) + gap * Math.Max(0, buttons.Length - 1), button = Px(ControlTokens.Height);
        int text = width - left - pad - (actions > 0 ? actions + Px(16) : 0);
        // Narrow: the actions go under the text, so neither of them is cut.
        bool below = actions > 0 && text < Px(240);
        if (below) text = width - left - pad;
        text = Math.Max(Px(40), text);

        int y = Px(14), title = _bold.Height + Px(3);
        if (apply) _title = new(left, y, text, title);
        y += title;
        if (JobShown)
        {
            if (apply) _progress.SetBounds(left, y + Px(4), text, Px(7));
            y += Px(16);
        }
        string detail = DetailText;
        int rows = detail.Length == 0 ? 0 : TextRenderer.MeasureText(detail, Font, new(text, 0), Wrap).Height;
        rows = Math.Min(rows, 4 * Font.Height);
        if (apply) _detail = new(left, y, text, rows + Px(1));
        y += rows;
        int footer = below ? Px(12) + button : 0;
        bool lines = !JobShown && Content.Lines.Count > 0;
        if (lines)
        {
            y += Px(4);
            int all = _lines.MeasureHeight(text);
            int free = apply ? Height - y - footer - Px(14) : limit - y - footer - Px(14);
            int shown = Math.Max(Px(24), Math.Min(Math.Min(all, Px(120)), free));
            if (apply) _lines.SetBounds(left, y, text, Math.Max(shown, Math.Min(all, free)));
            y += shown;
        }
        if (apply) _lines.Visible = lines;
        int height = Math.Max(y + footer + Px(14), Math.Max(Px(68), button + Px(28)));
        if (!apply) return height;

        int x = below ? left : width - pad - actions;
        int top = below ? Height - Px(14) - button : (Height - button) / 2;
        foreach (var b in buttons)
        {
            b.SetBounds(x, top, b.FitWidth, button);
            x += b.Width + gap;
        }
        return height;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        using (var pen = new Pen(_look.Tokens.Border)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        (string icon, Tone tone) = JobShown ? (Content.Icon ?? ArchiveIcons.Archive, Tone.Accent) : Content.State switch
        {
            CardState.Done => (ArchiveIcons.Done, Tone.Done),
            CardState.Partial => (ArchiveIcons.Partial, Tone.Warning),
            CardState.Blocked => (ArchiveIcons.Attention, Tone.Warning),
            CardState.Failed => (ArchiveIcons.Failed, Tone.Error),
            CardState.Cancelled => (ArchiveIcons.Cancelled, Tone.Muted),
            _ => (Content.Icon ?? ArchiveIcons.Archive, Tone.Accent)
        };
        int size = Px(24);
        float top = Height <= Px(120) ? (Height - size) / 2f : Px(16);
        ArchiveIcons.Draw(g, icon, new RectangleF(Px(16), top, size, size), _look.Of(tone), BackColor);
        const TextFormatFlags line = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        TextRenderer.DrawText(g, TitleText, _bold, _title, _look.Tokens.Text, line);
        TextRenderer.DrawText(g, DetailText, Font, _detail, !JobShown && Content.State is CardState.Blocked or CardState.Failed ? _look.Of(Tone.Error) : _look.Tokens.Muted, Wrap | TextFormatFlags.EndEllipsis);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _tips.Dispose(); _menu.Dispose(); _bold.Dispose(); }
        base.Dispose(disposing);
    }

    /// <summary>The scrolling lines of the card; arrows scroll them and Ctrl+C copies the whole card.</summary>
    private sealed class CardLines : Panel
    {
        private IReadOnlyList<CardLine> _items = [];
        private ArchiveLook _look = new(true);
        public event Action? CopyRequested;

        public CardLines()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            AutoScroll = true;
            SetStyle(ControlStyles.Selectable | ControlStyles.UserMouse, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.List;
        }

        private int Px(int value) => LogicalToDeviceUnits(value);
        private int TextLeft => Px(23);

        private int RowHeight(CardLine line, int width) =>
            Math.Max(Px(20), TextRenderer.MeasureText(line.Text, Font, new(Math.Max(Px(20), width - TextLeft), 0), Wrap).Height + Px(3));

        public int MeasureHeight(int width) => _items.Sum(l => RowHeight(l, width));

        public void SetLines(IReadOnlyList<CardLine> items)
        {
            _items = items;
            AccessibleName = string.Join(Environment.NewLine, items.Select(l => l.Text));
            AutoScrollPosition = Point.Empty;
            Invalidate();
        }

        public void ApplyTheme(ArchiveLook look)
        {
            _look = look;
            BackColor = look.Tokens.Panel;
            PanelScroll.ApplyTheme(this, look.Dark);
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            int scroll = SystemInformation.GetVerticalScrollBarWidthForDpi(DeviceDpi);
            int height = MeasureHeight(Width);
            AutoScrollMinSize = height <= Height ? Size.Empty : new(0, MeasureHeight(Width - scroll));
            base.OnLayout(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            int y = AutoScrollPosition.Y, width = ClientSize.Width, icon = Px(14);
            foreach (var line in _items)
            {
                int height = RowHeight(line, width);
                if (y + height > 0 && y < ClientSize.Height)
                {
                    ArchiveIcons.Draw(e.Graphics, line.Icon, new RectangleF(0, y + Px(1), icon, icon), _look.Of(line.Tone), BackColor);
                    TextRenderer.DrawText(e.Graphics, line.Text, Font, new Rectangle(TextLeft, y, width - TextLeft, height), _look.Of(line.Tone is Tone.Done or Tone.Accent ? Tone.Muted : line.Tone), Wrap);
                }
                y += height;
            }
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, ClientRectangle, _look.Tokens.Text, BackColor);
        }

        protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override bool IsInputKey(Keys keyData) => keyData is Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyData == (Keys.Control | Keys.C)) { CopyRequested?.Invoke(); e.Handled = true; return; }
            int step = e.KeyCode switch { Keys.Up => -Px(20), Keys.Down => Px(20), Keys.PageUp => -Height, Keys.PageDown => Height, _ => 0 };
            if (step == 0) return;
            AutoScrollPosition = new(0, -AutoScrollPosition.Y + step);
            Invalidate();
            e.Handled = true;
        }
    }
}
