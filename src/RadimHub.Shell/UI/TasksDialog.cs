using System.Globalization;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;

namespace RadimHub.Shell.UI;

/// <summary>
/// PLAT-F03: live central task overview over the existing <see cref="TaskService"/>.
/// Shows active and recent tasks with module name, progress/result, full non-truncated error details,
/// and safe cancellation of cancelable running tasks without stealing focus or flickering.
/// </summary>
internal sealed class TasksDialog : Form
{
    private sealed class BufferedListView : ListView
    {
        public BufferedListView() { DoubleBuffered = true; }
    }

    private readonly TaskService _tasks;
    private readonly Func<string, string> _resolveModule;
    private readonly Func<(string? Text, bool Warning)> _readNotice;
    private readonly ShellPalette _palette;
    private readonly ControlTokens _tokens;
    private readonly System.Windows.Forms.Timer _refreshTimer = new() { Interval = 200 };
    private readonly ToolTip _tips = new() { AutoPopDelay = 15000 };

    private readonly Label _titleLabel = new() { AutoSize = true, Text = "Stav a úlohy RadimNexusu" };
    private readonly Label _summaryLabel = new() { AutoSize = true, Name = "TasksSummary" };
    private readonly Label _noticeBanner = new() { AutoSize = false, Height = 30, Dock = DockStyle.Top, Visible = false, TextAlign = ContentAlignment.MiddleLeft, Padding = new(10, 0, 10, 0) };
    private readonly Label _emptyLabel = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Text = "Žádné aktivní ani nedávné úlohy.", Visible = false };
    private readonly BufferedListView _list = new()
    {
        Name = "TasksList",
        AccessibleName = "Seznam aktivních a nedávných úloh",
        Dock = DockStyle.Fill,
        View = View.Details,
        FullRowSelect = true,
        MultiSelect = false,
        HideSelection = false,
        HeaderStyle = ColumnHeaderStyle.Nonclickable,
        BorderStyle = BorderStyle.None,
        OwnerDraw = true,
    };
    private readonly ProgressBar _progress = new()
    {
        Name = "TaskProgressBar",
        Dock = DockStyle.Top,
        Height = 6,
        Minimum = 0,
        Maximum = 100,
        Visible = false,
    };
    private readonly Label _detailHeader = new() { Dock = DockStyle.Top, Height = 22, Text = "Podrobnosti vybrané úlohy", TextAlign = ContentAlignment.MiddleLeft };
    // Keep Name = "StatusDetailsText" and a single TextBox in the dialog for compatibility with existing Shell/Tray UI tests.
    private readonly FluentTextBox _detailsText = new()
    {
        Name = "StatusDetailsText",
        AccessibleName = "Úplné znění stavu a chyb",
        Dock = DockStyle.Fill,
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        WordWrap = true,
        BorderStyle = BorderStyle.FixedSingle,
    };
    private readonly Label _cancelNote = new() { AutoSize = true, TextAlign = ContentAlignment.MiddleLeft, Name = "TaskCancelNote" };
    private readonly FluentButton _cancelTask = new() { Name = "CancelTaskButton", Text = "Zrušit úlohu", Width = 132, Height = 32, Enabled = false, AccessibleName = "Zrušit vybranou úlohu" };
    private readonly FluentButton _closeButton = new() { Name = "CloseTasksButton", Text = "Zavřít", Width = 104, Height = 32, AccessibleName = "Zavřít přehled úloh" };

    private long _renderedVersion = -1;
    private string? _renderedNotice;
    private bool _renderedNoticeWarning;
    private Guid? _selectedId;
    private readonly HashSet<Guid> _cancelRequested = [];
    private WorkInfo[] _ordered = [];
    private readonly Font _titleFont;
    private readonly Font _sectionFont;

    internal TasksDialog(
        TaskService tasks,
        Func<string, string> resolveModule,
        Func<(string? Text, bool Warning)> readNotice,
        ShellPalette palette,
        Font baseFont)
    {
        _tasks = tasks;
        _resolveModule = resolveModule;
        _readNotice = readNotice;
        _palette = palette;
        _tokens = ControlTokens.For(palette.IsDark);

        Text = "Stav a úlohy RadimNexusu";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(740, 490);
        MinimumSize = new Size(520, 360);
        MinimizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = baseFont;
        _titleFont = new Font(baseFont.FontFamily, baseFont.Size + 2.5f, FontStyle.Bold);
        _sectionFont = new Font(baseFont.FontFamily, baseFont.Size, FontStyle.Bold);
        KeyPreview = true;

        BuildLayout();
        ApplyPalette();
        RefreshIfChanged(force: true);

        _refreshTimer.Tick += (_, _) => RefreshIfChanged(force: false);
        Shown += (_, _) => _refreshTimer.Start();
        FormClosed += (_, _) => _refreshTimer.Stop();
    }

    private void BuildLayout()
    {
        Padding = new Padding(18, 14, 18, 14);
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Header
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Optional notice banner
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 58)); // Task list
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 42)); // Detail box
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Footer buttons

        // Header
        var header = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new(0, 0, 0, 10) };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _titleLabel.Font = _titleFont;
        _titleLabel.Margin = Padding.Empty;
        _summaryLabel.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
        _summaryLabel.Margin = new(12, 0, 0, 2);
        header.Controls.Add(_titleLabel, 0, 0);
        header.Controls.Add(_summaryLabel, 1, 0);

        // List container with subtle border
        var listFrame = new Panel { Dock = DockStyle.Fill, Padding = new(1), Margin = new(0, 0, 0, 10) };
        _list.Columns.Add("Stav", 104);
        _list.Columns.Add("Modul", 124);
        _list.Columns.Add("Úloha", 280);
        _list.Columns.Add("Průběh / výsledek", 170);
        _list.DrawColumnHeader += DrawListHeader;
        _list.DrawSubItem += DrawListSubItem;
        _list.SelectedIndexChanged += (_, _) => OnSelectionChanged();
        _list.Resize += (_, _) => FitColumns();
        listFrame.Controls.Add(_list);
        listFrame.Controls.Add(_emptyLabel);
        _list.Tag = listFrame;

        // Detail panel
        var detailPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = new(0, 0, 0, 10) };
        detailPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        detailPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        detailPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        detailPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _detailHeader.Font = _sectionFont;
        detailPanel.Controls.Add(_detailHeader, 0, 0);
        detailPanel.Controls.Add(_progress, 0, 1);
        detailPanel.Controls.Add(_detailsText, 0, 2);

        // Footer
        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, Margin = Padding.Empty };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _cancelNote.Anchor = AnchorStyles.Left;
        _cancelNote.Margin = new(0, 6, 8, 0);
        _cancelTask.Margin = new(0, 0, 8, 0);
        _closeButton.Margin = Padding.Empty;
        _cancelTask.Click += (_, _) => CancelSelectedTask();
        _closeButton.Click += (_, _) => Close();
        CancelButton = _closeButton;
        footer.Controls.Add(_cancelNote, 0, 0);
        footer.Controls.Add(_cancelTask, 1, 0);
        footer.Controls.Add(_closeButton, 2, 0);

        root.Controls.Add(header, 0, 0);
        root.Controls.Add(_noticeBanner, 0, 1);
        root.Controls.Add(listFrame, 0, 2);
        root.Controls.Add(detailPanel, 0, 3);
        root.Controls.Add(footer, 0, 4);
        Controls.Add(root);
    }

    private void ApplyPalette()
    {
        BackColor = _palette.Canvas;
        ForeColor = _palette.Text;
        _titleLabel.ForeColor = _palette.Text;
        _summaryLabel.ForeColor = _palette.Muted;
        _emptyLabel.BackColor = _palette.Chrome;
        _emptyLabel.ForeColor = _palette.Muted;
        _list.BackColor = _palette.Chrome;
        _list.ForeColor = _palette.Text;
        if (_list.Tag is Panel frame) frame.BackColor = _palette.Border;
        _detailHeader.ForeColor = _palette.Text;
        _detailsText.BackColor = _palette.Chrome;
        _detailsText.ForeColor = _palette.Text;
        _detailsText.Accent = _palette.Accent;
        _cancelNote.ForeColor = _palette.Muted;
        ApplyButton(_cancelTask, primary: false);
        ApplyButton(_closeButton, primary: true);
    }

    private void ApplyButton(FluentButton button, bool primary)
    {
        button.Primary = primary;
        button.Accent = _palette.Accent;
        button.BackColor = primary ? _palette.Accent : _tokens.Panel;
        button.ForeColor = primary ? (_palette.IsDark ? Color.Black : Color.White) : _palette.Text;
        button.Invalidate();
    }

    private static Color Blend(Color baseColor, Color tint, int percent)
    {
        int p = Math.Clamp(percent, 0, 100);
        int q = 100 - p;
        return Color.FromArgb(
            (baseColor.R * q + tint.R * p) / 100,
            (baseColor.G * q + tint.G * p) / 100,
            (baseColor.B * q + tint.B * p) / 100);
    }

    private void FitColumns()
    {
        if (_list.Columns.Count < 4) return;
        int avail = Math.Max(320, _list.ClientSize.Width);
        int c0 = Math.Min(108, avail / 5);
        int c1 = Math.Min(132, avail / 5);
        int c3 = Math.Min(185, avail / 4);
        int c2 = Math.Max(140, avail - c0 - c1 - c3);
        _list.Columns[0].Width = c0;
        _list.Columns[1].Width = c1;
        _list.Columns[2].Width = c2;
        _list.Columns[3].Width = c3;
    }

    internal void RefreshNow() => RefreshIfChanged(force: true);

    private void RefreshIfChanged(bool force)
    {
        if (IsDisposed) return;
        long version = _tasks.Version;
        var notice = _readNotice();
        if (!force && version == _renderedVersion && notice.Text == _renderedNotice && notice.Warning == _renderedNoticeWarning)
            return;

        _renderedVersion = version;
        _renderedNotice = notice.Text;
        _renderedNoticeWarning = notice.Warning;

        if (!string.IsNullOrWhiteSpace(notice.Text))
        {
            _noticeBanner.Text = notice.Text;
            _noticeBanner.BackColor = notice.Warning
                ? Blend(_palette.Canvas, _palette.Error, 28)
                : Blend(_palette.Canvas, _palette.Accent, 24);
            _noticeBanner.ForeColor = _palette.Text;
            _noticeBanner.Visible = true;
        }
        else
        {
            _noticeBanner.Visible = false;
        }

        IReadOnlyList<WorkInfo> snapshot = _tasks.Snapshot;
        // Order: running tasks first (newest first), then recent finished tasks (newest first).
        WorkInfo[] running = snapshot.Where(w => w.State == WorkState.Running).Reverse().ToArray();
        WorkInfo[] finished = snapshot.Where(w => w.State != WorkState.Running).Reverse().ToArray();
        WorkInfo[] ordered = [.. running, .. finished];
        _ordered = ordered;

        int failedCount = finished.Count(w => w.State == WorkState.Failed);
        _summaryLabel.Text = running.Length > 0
            ? $"Běžící úlohy: {running.Length} · Celkem: {ordered.Length}"
            : failedCount > 0
                ? $"Chyby: {failedCount} · Celkem: {ordered.Length}"
                : ordered.Length > 0
                    ? $"Všechny úlohy dokončeny ({ordered.Length})"
                    : "Připraveno";
        _summaryLabel.ForeColor = failedCount > 0 ? _palette.Error : running.Length > 0 ? _palette.Accent : _palette.Muted;

        bool hasItems = ordered.Length > 0;
        _emptyLabel.Visible = !hasItems;
        _list.Visible = hasItems;

        if (hasItems)
        {
            // Keep selection stable if the task still exists; otherwise select first running, else first failed, else newest.
            if (_selectedId is null || !ordered.Any(w => w.Id == _selectedId.Value))
            {
                _selectedId = (running.FirstOrDefault()
                    ?? finished.FirstOrDefault(w => w.State == WorkState.Failed)
                    ?? ordered[0]).Id;
            }

            bool sameOrder = _list.Items.Count == ordered.Length &&
                Enumerable.Range(0, ordered.Length).All(i => _list.Items[i].Tag is Guid id && id == ordered[i].Id);

            _list.BeginUpdate();
            try
            {
                if (sameOrder)
                {
                    for (int i = 0; i < ordered.Length; i++)
                        UpdateRow(_list.Items[i], ordered[i]);
                }
                else
                {
                    _list.Items.Clear();
                    foreach (WorkInfo job in ordered)
                    {
                        var item = new ListViewItem(["", "", "", ""]) { Tag = job.Id };
                        UpdateRow(item, job);
                        _list.Items.Add(item);
                    }
                }
                for (int i = 0; i < _list.Items.Count; i++)
                {
                    bool shouldSelect = _list.Items[i].Tag is Guid id && id == _selectedId;
                    if (_list.Items[i].Selected != shouldSelect) _list.Items[i].Selected = shouldSelect;
                }
            }
            finally { _list.EndUpdate(); }
            FitColumns();
        }
        else
        {
            _selectedId = null;
            _list.Items.Clear();
        }

        UpdateSelectedDetail();
    }

    private void UpdateRow(ListViewItem item, WorkInfo job)
    {
        string stateText = StateLabel(job);
        string moduleName = _resolveModule(job.ModuleId);
        string statusText = ProgressOrOutcome(job);
        if (item.SubItems[0].Text != stateText) item.SubItems[0].Text = stateText;
        if (item.SubItems[1].Text != moduleName) item.SubItems[1].Text = moduleName;
        if (item.SubItems[2].Text != job.Name) item.SubItems[2].Text = job.Name;
        if (item.SubItems[3].Text != statusText) item.SubItems[3].Text = statusText;
    }

    private string StateLabel(WorkInfo job) => job.State switch
    {
        WorkState.Running => _cancelRequested.Contains(job.Id) ? "Ruší se…" : "Probíhá",
        WorkState.Completed => "Dokončeno",
        WorkState.Canceled => "Zrušeno",
        _ => "Chyba"
    };

    private string ProgressOrOutcome(WorkInfo job)
    {
        if (job.State == WorkState.Running)
        {
            if (_cancelRequested.Contains(job.Id)) return "Čeká na bezpečné zrušení…";
            return job.Progress is double p
                ? string.Create(CultureInfo.GetCultureInfo("cs-CZ"), $"{Math.Round(p * 100):0} %")
                : "Probíhá…";
        }
        string? detail = _tasks.GetDetail(job.Id) ?? job.Error;
        if (!string.IsNullOrWhiteSpace(detail)) return StatusText.Line(detail);
        return StateLabel(job);
    }

    private void OnSelectionChanged()
    {
        if (_list.SelectedItems.Count > 0 && _list.SelectedItems[0].Tag is Guid id)
            _selectedId = id;
        UpdateSelectedDetail();
    }

    private void UpdateSelectedDetail()
    {
        WorkInfo? selected = _selectedId is Guid id ? _ordered.FirstOrDefault(w => w.Id == id) : null;
        if (selected is null)
        {
            _progress.Visible = false;
            _cancelTask.Enabled = false;
            _cancelNote.Text = "";
            string empty = !string.IsNullOrWhiteSpace(_renderedNotice) ? _renderedNotice! : "Žádné aktivní ani nedávné úlohy.";
            if (_detailsText.Text != empty) _detailsText.Text = empty;
            return;
        }

        string moduleName = _resolveModule(selected.ModuleId);
        bool isRunning = selected.State == WorkState.Running;
        bool isCritical = ShellShutdownPlan.IsCriticalTask(selected);
        bool canceling = _cancelRequested.Contains(selected.Id);

        if (isRunning)
        {
            _progress.Visible = true;
            if (selected.Progress is double p)
            {
                _progress.Style = ProgressBarStyle.Continuous;
                _progress.Value = Math.Clamp((int)Math.Round(p * 100), 0, 100);
            }
            else
            {
                _progress.Style = ProgressBarStyle.Marquee;
            }
        }
        else
        {
            _progress.Visible = false;
            _cancelRequested.Remove(selected.Id);
        }

        _cancelTask.Enabled = isRunning && !isCritical && !canceling;
        if (isRunning && isCritical)
        {
            _cancelNote.Text = "Kritickou operaci zálohování/obnovy nelze násilně přerušit.";
            _tips.SetToolTip(_cancelTask, _cancelNote.Text);
        }
        else if (isRunning && canceling)
        {
            _cancelNote.Text = "Požadavek na bezpečné zrušení úlohy byl odeslán.";
            _tips.SetToolTip(_cancelTask, _cancelNote.Text);
        }
        else
        {
            _cancelNote.Text = "";
            _tips.SetToolTip(_cancelTask, isRunning ? "Bezpečně zrušit vybranou úlohu" : "Úloha již neběží");
        }

        string? detail = _tasks.GetDetail(selected.Id) ?? selected.Error;
        var lines = new List<string>
        {
            $"{selected.Name}",
            $"Modul: {moduleName} · Stav: {StateLabel(selected)}" +
                (isRunning && selected.Progress is double pct ? $" ({Math.Round(pct * 100):0} %)" : ""),
        };
        if (!string.IsNullOrWhiteSpace(detail))
        {
            lines.Add("");
            lines.Add(detail);
        }
        if (isRunning && isCritical)
        {
            lines.Add("");
            lines.Add("Tato operace zapisuje kritická data a musí bezpečně doběhnout.");
        }
        string text = string.Join(Environment.NewLine, lines);
        if (_detailsText.Text != text) _detailsText.Text = text;
    }

    private void CancelSelectedTask()
    {
        if (_selectedId is not Guid id) return;
        WorkInfo? selected = _ordered.FirstOrDefault(w => w.Id == id);
        if (selected is null || selected.State != WorkState.Running || ShellShutdownPlan.IsCriticalTask(selected)) return;
        if (_tasks.Cancel(id))
        {
            _cancelRequested.Add(id);
            RefreshIfChanged(force: true);
        }
    }

    private void DrawListHeader(object? sender, DrawListViewColumnHeaderEventArgs e)
    {
        using var bg = new SolidBrush(_palette.Canvas);
        e.Graphics.FillRectangle(bg, e.Bounds);
        using var pen = new Pen(_palette.Border);
        e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        var pad = Rectangle.Inflate(e.Bounds, -8, 0);
        TextRenderer.DrawText(e.Graphics, e.Header?.Text ?? "", _sectionFont, pad, _palette.Muted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private void DrawListSubItem(object? sender, DrawListViewSubItemEventArgs e)
    {
        if (e.Item is null) return;
        bool selected = e.Item.Selected;
        Color rowBg = selected
            ? Blend(_palette.Chrome, _palette.Accent, _palette.IsDark ? 42 : 28)
            : e.ItemIndex % 2 == 1
                ? Blend(_palette.Chrome, _palette.Canvas, 40)
                : _palette.Chrome;
        using var bg = new SolidBrush(rowBg);
        e.Graphics.FillRectangle(bg, e.Bounds);

        Color fg = _palette.Text;
        if (!selected && e.ColumnIndex == 0 && e.Item.Tag is Guid id && _ordered.FirstOrDefault(w => w.Id == id) is { } job)
        {
            fg = job.State switch
            {
                WorkState.Running => _palette.Accent,
                WorkState.Failed => _palette.Error,
                WorkState.Canceled => _palette.Muted,
                _ => _palette.Text
            };
        }
        else if (e.ColumnIndex is 1 or 3 && !selected)
        {
            fg = _palette.Muted;
        }

        var pad = Rectangle.Inflate(e.Bounds, -8, 0);
        TextRenderer.DrawText(e.Graphics, e.SubItem?.Text ?? "", Font, pad, fg,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _refreshTimer.Dispose();
            _tips.Dispose();
            _titleFont.Dispose();
            _sectionFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
