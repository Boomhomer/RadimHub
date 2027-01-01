using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using RadimHub.Controls;

namespace RadimHub.Shell.UI;

/// <summary>
/// Shell Command Palette (RH-017, Ctrl+P / Ctrl+Shift+P): instant launcher for modules, Shell actions,
/// and read-only global search across local module data.
/// </summary>
internal sealed class CommandPaletteDialog : Form
{
    private readonly ShellPalette _palette;
    private readonly IReadOnlyList<PaletteEntry> _staticEntries;
    private readonly Func<string, CancellationToken, List<PaletteEntry>>? _localSearch;
    private readonly FluentTextBox _input;
    private readonly PaletteList _list;
    private readonly Label _hint;
    private readonly System.Windows.Forms.Timer _debounce = new() { Interval = 90 };
    private CancellationTokenSource? _searchCts;
    private List<PaletteEntry> _shown = [];
    private List<PaletteEntry> _localHits = [];

    public PaletteEntry? SelectedEntry { get; private set; }
    internal FluentTextBox SearchInput => _input;
    internal IReadOnlyList<PaletteEntry> ShownEntries => _shown;

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

    public CommandPaletteDialog(
        ShellPalette palette,
        IReadOnlyList<PaletteEntry> staticEntries,
        Func<string, CancellationToken, List<PaletteEntry>>? localSearch)
    {
        _palette = palette;
        _staticEntries = staticEntries;
        _localSearch = localSearch;

        Text = "Příkazová paleta";
        Name = "ShellCommandPalette";
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.Manual;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        Font = new Font("Segoe UI", 10f);
        ClientSize = new Size(640, 440);
        BackColor = palette.Surface;
        ForeColor = palette.Text;
        KeyPreview = true;

        _input = new FluentTextBox
        {
            Name = "CommandPaletteInput",
            AccessibleName = "Hledat moduly, akce nebo obsah",
            PlaceholderText = "Hledat moduly, akce, poznámky, mapy, události, recepty…",
            Location = new Point(14, 14),
            Width = 612,
            Accent = palette.Accent,
            BackColor = palette.Chrome,
            ForeColor = palette.Text,
            MaxLength = 120
        };

        _list = new PaletteList(palette)
        {
            Name = "CommandPaletteList",
            AccessibleName = "Výsledky příkazové palety",
            Location = new Point(14, 58),
            Size = new Size(612, 344)
        };

        _hint = new Label
        {
            Name = "CommandPaletteHint",
            Text = "↑↓ Výběr  ·  Enter Otevřít  ·  Esc Zavřít",
            Location = new Point(16, 410),
            Size = new Size(608, 22),
            AutoSize = false,
            ForeColor = palette.Muted,
            Font = new Font("Segoe UI", 8.8f),
            TextAlign = ContentAlignment.MiddleLeft
        };

        Controls.AddRange([_input, _list, _hint]);

        _list.ItemActivated += ConfirmSelection;
        _list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { ConfirmSelection(); e.Handled = true; }
            else if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); e.Handled = true; }
        };
        _input.TextChanged += (_, _) => OnQueryChanged();
        _input.KeyDown += OnInputKeyDown;
        _debounce.Tick += (_, _) => { _debounce.Stop(); StartLocalSearch(); };

        Shown += (_, _) =>
        {
            int dark = _palette.IsDark && !SystemInformation.HighContrast ? 1 : 0;
            _ = DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
            _input.Focus();
        };

        RefreshList();
    }

    public void PositionOver(Form owner)
    {
        if (owner is null) return;
        int x = owner.Left + Math.Max(0, (owner.Width - Width) / 2);
        int y = owner.Top + Math.Max(48, Math.Min(96, owner.Height / 6));
        Rectangle wa = Screen.FromControl(owner).WorkingArea;
        x = Math.Clamp(x, wa.Left + 8, Math.Max(wa.Left + 8, wa.Right - Width - 8));
        y = Math.Clamp(y, wa.Top + 8, Math.Max(wa.Top + 8, wa.Bottom - Height - 8));
        Location = new Point(x, y);
    }

    internal void SetQueryForTest(string query, bool waitLocal = false)
    {
        _input.Text = query;
        _debounce.Stop();
        if (waitLocal && _localSearch is not null && query.Trim().Length >= 2)
        {
            _localHits = _localSearch(query.Trim(), CancellationToken.None);
            RefreshList();
        }
    }

    internal void ConfirmSelection()
    {
        if (_list.SelectedIndex < 0 || _list.SelectedIndex >= _shown.Count) return;
        SelectedEntry = _shown[_list.SelectedIndex];
        DialogResult = DialogResult.OK;
        Close();
    }

    private void OnInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Down)
        {
            if (_shown.Count > 0) _list.SelectIndex((_list.SelectedIndex + 1) % _shown.Count);
            e.Handled = e.SuppressKeyPress = true;
        }
        else if (e.KeyCode == Keys.Up)
        {
            if (_shown.Count > 0) _list.SelectIndex((_list.SelectedIndex - 1 + _shown.Count) % _shown.Count);
            e.Handled = e.SuppressKeyPress = true;
        }
        else if (e.KeyCode == Keys.Enter)
        {
            ConfirmSelection();
            e.Handled = e.SuppressKeyPress = true;
        }
        else if (e.KeyCode == Keys.Escape)
        {
            DialogResult = DialogResult.Cancel;
            Close();
            e.Handled = e.SuppressKeyPress = true;
        }
    }

    private void OnQueryChanged()
    {
        _localHits = [];
        RefreshList();
        _debounce.Stop();
        CancelSearch();
        if (_localSearch is not null && _input.Text.Trim().Length >= 2)
            _debounce.Start();
    }

    private void StartLocalSearch()
    {
        if (_localSearch is null || IsDisposed) return;
        string query = _input.Text.Trim();
        if (query.Length < 2) return;
        CancelSearch();
        var cts = _searchCts = new CancellationTokenSource();
        CancellationToken ct = cts.Token;
        _ = Task.Run(() => _localSearch(query, ct), ct).ContinueWith(t =>
        {
            if (t.IsCanceled || t.IsFaulted || IsDisposed) return;
            List<PaletteEntry> hits = t.Result;
            try
            {
                BeginInvoke(() =>
                {
                    if (IsDisposed || ct.IsCancellationRequested || _input.Text.Trim() != query) return;
                    _localHits = hits;
                    RefreshList();
                });
            }
            catch { }
        }, TaskScheduler.Default);
    }

    private void RefreshList()
    {
        string q = _input.Text.Trim();
        IEnumerable<PaletteEntry> combined = _localHits.Count > 0 ? _staticEntries.Concat(_localHits) : _staticEntries;
        _shown = [.. CommandPaletteSearch.FilterAndRank(combined, q, maxResults: 32)];
        _list.SetEntries(_shown);

        _hint.Text = _shown.Count == 0
            ? "Nic nenalezeno — zkuste jiný výraz nebo název modulu."
            : $"{CountLabel(_shown.Count)}  ·  ↑↓ Výběr  ·  Enter Otevřít  ·  Esc Zavřít";
    }

    private static string CountLabel(int count) => count switch
    {
        1 => "Zobrazena 1 položka",
        >= 2 and <= 4 => $"Zobrazeny {count} položky",
        _ => $"Zobrazeno {count} položek"
    };

    private void CancelSearch()
    {
        try { _searchCts?.Cancel(); } catch { }
        _searchCts?.Dispose();
        _searchCts = null;
    }

    protected override void Dispose(bool disposing)
    {
        Font f = Font, hf = _hint.Font;
        if (disposing)
        {
            _debounce.Dispose();
            CancelSearch();
        }
        base.Dispose(disposing);
        if (disposing) { f.Dispose(); hf.Dispose(); }
    }

    /// <summary>Double-buffered owner-painted list of palette entries without Win32 ListBox draw/clip artifacts.</summary>
    private sealed class PaletteList : Control
    {
        private const int LogicalItemHeight = 48;
        private readonly ShellPalette _palette;
        private IReadOnlyList<PaletteEntry> _entries = [];
        private int _selected = -1;
        private int _hovered = -1;
        private int _scrollY;

        public event Action? ItemActivated;
        public int SelectedIndex => _selected;

        public PaletteList(ShellPalette palette)
        {
            _palette = palette;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = palette.Surface;
            Cursor = Cursors.Hand;
        }

        private float DpiScale => DeviceDpi / 96f;
        private int RowHeight => (int)Math.Round(LogicalItemHeight * DpiScale);
        private int MaxScroll => Math.Max(0, _entries.Count * RowHeight - Math.Max(0, ClientSize.Height - 2));

        public void SetEntries(IReadOnlyList<PaletteEntry> entries)
        {
            _entries = entries;
            _selected = entries.Count > 0 ? 0 : -1;
            _hovered = -1;
            _scrollY = 0;
            Invalidate();
        }

        public void SelectIndex(int index)
        {
            if (_entries.Count == 0) { _selected = -1; Invalidate(); return; }
            _selected = Math.Clamp(index, 0, _entries.Count - 1);
            EnsureVisible(_selected);
            Invalidate();
        }

        private void EnsureVisible(int index)
        {
            int rh = RowHeight;
            int top = index * rh;
            int bottom = top + rh;
            int viewH = Math.Max(rh, ClientSize.Height - 2);
            if (top < _scrollY) _scrollY = top;
            else if (bottom > _scrollY + viewH) _scrollY = bottom - viewH;
            _scrollY = Math.Clamp(_scrollY, 0, MaxScroll);
        }

        private int IndexAt(int y)
        {
            int idx = (y - 1 + _scrollY) / Math.Max(1, RowHeight);
            return idx >= 0 && idx < _entries.Count ? idx : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = IndexAt(e.Y);
            if (idx != _hovered) { _hovered = idx; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hovered >= 0) { _hovered = -1; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int idx = IndexAt(e.Y);
            if (idx >= 0)
            {
                _selected = idx;
                Invalidate();
            }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left && IndexAt(e.Y) >= 0)
                ItemActivated?.Invoke();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (MaxScroll <= 0) return;
            _scrollY = Math.Clamp(_scrollY - Math.Sign(e.Delta) * RowHeight, 0, MaxScroll);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(_palette.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            float s = DpiScale;
            int rh = RowHeight;
            int maxScroll = MaxScroll;
            bool hasScroll = maxScroll > 0;
            int scrollTrackW = hasScroll ? (int)Math.Round(10 * s) : 0;
            int contentW = Math.Max(1, ClientSize.Width - 2 - scrollTrackW);

            Rectangle clipRect = new(1, 1, Math.Max(1, ClientSize.Width - 2), Math.Max(1, ClientSize.Height - 2));
            var state = g.Save();
            g.SetClip(clipRect);

            using var pillFont = HubDrawing.Font(11f * s, FontStyle.Bold);
            using var keyFont = HubDrawing.Font(11.5f * s);
            using var titleFont = HubDrawing.Font(13f * s, FontStyle.Bold);
            using var subFont = HubDrawing.Font(11.5f * s);

            if (_entries.Count == 0)
            {
                HubDrawing.Text(g, "Žádné odpovídající výsledky.", subFont, _palette.Muted,
                    new RectangleF(16 * s, 18 * s, contentW - 32 * s, 24 * s));
            }
            else
            {
                int first = Math.Max(0, _scrollY / rh);
                int last = Math.Min(_entries.Count - 1, (_scrollY + clipRect.Height) / rh + 1);
                for (int i = first; i <= last; i++)
                {
                    PaletteEntry entry = _entries[i];
                    int rowTop = 1 + i * rh - _scrollY;
                    Rectangle rowBounds = new(1, rowTop, contentW, rh);
                    bool selected = i == _selected;
                    bool hovered = i == _hovered && !selected;
                    Color bg = selected
                        ? ModuleCard.Blend(_palette.Surface, _palette.Accent, _palette.IsDark ? 24 : 14)
                        : hovered ? _palette.Hover : _palette.Surface;
                    using (var fill = new SolidBrush(bg)) g.FillRectangle(fill, rowBounds);

                    if (selected)
                    {
                        using var bar = new SolidBrush(_palette.Accent);
                        g.FillRectangle(bar, rowBounds.Left, rowBounds.Top + (int)(5 * s), Math.Max(2, (int)(3 * s)), rowBounds.Height - (int)(10 * s));
                    }

                    Color pillColor = entry.AccentModuleId is { } mid
                        ? ModuleVisualProfile.For(mid).Ink(_palette)
                        : _palette.AccentLight;
                    float pillW = 84 * s, pillH = 22 * s;
                    RectangleF pillRect = new(rowBounds.Left + 10 * s, rowBounds.Top + (rowBounds.Height - pillH) / 2f, pillW, pillH);
                    using (var pPath = HubDrawing.Rounded(pillRect, 5 * s))
                    using (var pFill = new SolidBrush(ModuleCard.Blend(bg, pillColor, _palette.IsDark ? 26 : 16)))
                        g.FillPath(pFill, pPath);
                    HubDrawing.Text(g, entry.Category, pillFont, pillColor, pillRect, alignment: StringAlignment.Center);

                    float rightEdge = rowBounds.Right - 10 * s;
                    if (!string.IsNullOrEmpty(entry.Shortcut))
                    {
                        float kw = g.MeasureString(entry.Shortcut, keyFont).Width + 10 * s;
                        RectangleF kr = new(rightEdge - kw, rowBounds.Top + (rowBounds.Height - 20 * s) / 2f, kw, 20 * s);
                        HubDrawing.Text(g, entry.Shortcut, keyFont, _palette.Muted, kr, alignment: StringAlignment.Center);
                        rightEdge = kr.Left - 8 * s;
                    }

                    float tx = pillRect.Right + 10 * s;
                    float tw = Math.Max(40 * s, rightEdge - tx);
                    HubDrawing.Text(g, entry.Title, titleFont, _palette.Text, new RectangleF(tx, rowBounds.Top + 5 * s, tw, 20 * s));
                    HubDrawing.Text(g, entry.Subtitle, subFont, _palette.Muted, new RectangleF(tx, rowBounds.Top + 25 * s, tw, 18 * s));
                }
            }

            if (hasScroll)
            {
                int trackH = clipRect.Height - (int)(8 * s);
                int totalH = _entries.Count * rh;
                int thumbH = Math.Max((int)(28 * s), (int)(trackH * (double)clipRect.Height / totalH));
                int thumbY = clipRect.Top + (int)(4 * s) + (int)((trackH - thumbH) * (_scrollY / (double)maxScroll));
                RectangleF thumb = new(ClientSize.Width - scrollTrackW + 2 * s, thumbY, Math.Max(3, 5 * s), thumbH);
                using var thumbPath = HubDrawing.Rounded(thumb, 2.5f * s);
                using var thumbBrush = new SolidBrush(ModuleCard.Blend(_palette.Surface, _palette.Muted, 55));
                g.FillPath(thumbBrush, thumbPath);
            }

            g.Restore(state);

            using var border = new Pen(_palette.Border);
            g.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }
    }
}
