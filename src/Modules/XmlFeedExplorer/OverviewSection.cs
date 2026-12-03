using RadimHub.Controls;
using RadimHub.XmlFeeds;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed class OverviewSection : ExplorerSectionView
{
    private readonly Font _valueFont = new("Segoe UI", 16, FontStyle.Bold);
    private readonly Label[] _values = new Label[4];
    private readonly Label[] _captions = new Label[4];
    private readonly TableLayoutPanel _metrics = new() { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 4, Margin = new(0, 0, 0, 16) };
    private readonly Label _empty = new() { AutoSize = true, Margin = Padding.Empty };
    private readonly Label _recentTitle;
    private readonly LinkLabel _structure = new() { AutoSize = true, Name = "OverviewStructureSummary", Margin = new(0, 0, 0, 14) };
    private readonly Action<Guid, string> _openIssue;
    // Fronta práce: feedy vyžadující pozornost s jedním doporučeným krokem.
    private const int AttentionLimit = 10;
    private readonly Func<FeedAttentionItem, Task> _act;
    private readonly Label _attentionTitle;
    private readonly TableLayoutPanel _attention = new() { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 3, Margin = Padding.Empty, Name = "OverviewAttention" };
    private readonly LinkLabel _attentionAll = new() { AutoSize = true, Name = "OverviewAttentionAll", Margin = new(0, 8, 0, 0) };
    private readonly Label _attentionNone = new() { AutoSize = true, Name = "OverviewAttentionNone", Margin = Padding.Empty,
        Text = "Žádný feed teď nevyžaduje pozornost." };
    private readonly Label _attentionStatus = new() { AutoSize = true, Name = "OverviewAttentionStatus", Margin = new(0, 8, 0, 0), UseMnemonic = false };
    private readonly Label _catalogTitle;
    private readonly HashSet<Guid> _acting = [];
    private AttentionRow[] _shown = [];
    private readonly TableLayoutPanel _results = new() { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 3, Margin = Padding.Empty };
    private IReadOnlyList<RecentFeedUpdate> _recent = [];
    private ControlTokens _colors = ControlTokens.Dark;
    private bool _dark = true;

    private sealed record AttentionRow(FeedAttentionItem Item, UpdateState? Scheduled);

    public OverviewSection(Action<Guid, string> openIssue, Action structure, Func<FeedAttentionItem, Task> act, Action showAll)
        : base("Přehled", "Co vyžaduje pozornost, stav katalogu a poslední výsledky aktualizací.")
    {
        _openIssue = openIssue;
        _act = act;
        string[] captions = ["Registrované feedy", "S aktivní generací", "Aktuální / zastaralé", "Čekají / probíhají"];
        for (int i = 0; i < captions.Length; i++)
        {
            _metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            var tile = new TableLayoutPanel
            {
                AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
                Padding = new(12, 8, 12, 10), Margin = new(0, 0, i == captions.Length - 1 ? 0 : 8, 0)
            };
            tile.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            _values[i] = new Label { Font = _valueFont, AutoSize = true, Margin = Padding.Empty };
            _captions[i] = new Label { Text = captions[i], AutoSize = true, Margin = Padding.Empty };
            tile.Controls.Add(_values[i], 0, 0);
            tile.Controls.Add(_captions[i], 0, 1);
            _metrics.Controls.Add(tile, i, 0);
            int item = i;
            tile.SizeChanged += (_, _) => _captions[item].MaximumSize = new(Math.Max(30, tile.Width - tile.Padding.Horizontal), 0);
        }
        Content.SizeChanged += (_, _) => FitMetrics();
        _results.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _results.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _results.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _recentTitle = Heading("Poslední výsledky aktualizací");
        _recentTitle.Margin = new(0, 18, 0, 6);
        _attentionTitle = Heading("Vyžaduje pozornost");
        _attentionTitle.Name = "OverviewAttentionTitle";
        _catalogTitle = Heading("Stav katalogu");
        _catalogTitle.Margin = new(0, 22, 0, 6);
        _attention.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
        _attention.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68));
        _attention.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _attentionAll.LinkClicked += (_, _) => showAll();
        _structure.LinkClicked += (_, _) => structure();
        Append(_attentionTitle);
        Append(_attention);
        Append(_attentionNone);
        Append(_attentionAll);
        Append(_attentionStatus);
        Append(_catalogTitle);
        Append(_metrics);
        Append(_structure);
        Append(_recentTitle);
        Append(_results);
        Append(_empty);
        _metrics.Visible = _recentTitle.Visible = _results.Visible = _empty.Visible = _structure.Visible = false;
        _attentionTitle.Visible = _attention.Visible = _attentionNone.Visible = _attentionAll.Visible = false;
        _attentionStatus.Visible = _catalogTitle.Visible = false;
    }

    /// <summary>Krátké potvrzení výsledku kroku z fronty (např. zařazení aktualizace).</summary>
    public void ShowStatus(string? text)
    {
        _attentionStatus.Text = text ?? "";
        _attentionStatus.Visible = !string.IsNullOrEmpty(text);
    }

    private void ShowAttention(FeedLibrary library, UpdateQueueItem[] queue)
    {
        var scheduled = queue.GroupBy(job => job.Feed).ToDictionary(jobs => jobs.Key,
            jobs => jobs.Any(job => job.State == UpdateState.Running) ? UpdateState.Running : UpdateState.Queued);
        var items = FeedAttention.Queue(library.Feeds);
        _attentionTitle.Text = items.Length == 0 ? "Vyžaduje pozornost" : $"Vyžaduje pozornost ({items.Length:N0})";
        _attentionTitle.Visible = true;
        _attentionNone.Visible = items.Length == 0 && library.Feeds.Length > 0;
        _attention.Visible = items.Length > 0;
        _attentionAll.Visible = items.Length > AttentionLimit;
        _attentionAll.Text = $"Zobrazit všechny v Knihovně ({items.Length:N0})";
        var rows = items.Take(AttentionLimit).Select(item => new AttentionRow(item,
            scheduled.TryGetValue(item.Feed, out var state) ? state : null)).ToArray();
        if (_shown.SequenceEqual(rows)) return;
        _shown = rows;
        _attention.SuspendLayout();
        try
        {
            foreach (Control control in _attention.Controls.Cast<Control>().ToArray()) control.Dispose();
            _attention.RowCount = 0;
            foreach (var shown in rows)
            {
                var item = shown.Item;
                int row = _attention.RowCount++;
                var name = ResultCell(item.Name);
                name.Name = $"OverviewAttentionFeed{row}";
                name.AutoSize = false;
                name.AutoEllipsis = true;
                name.Dock = DockStyle.Fill;
                var reason = ResultCell(item.Reason);
                reason.Name = $"OverviewAttentionReason{row}";
                reason.AutoSize = false;
                reason.AutoEllipsis = true;
                reason.Dock = DockStyle.Fill;
                // Zařazení úlohy nemá smysl opakovat, dokud předchozí čeká nebo běží.
                bool busy = item.Queues && shown.Scheduled is not null;
                string text = busy ? shown.Scheduled == UpdateState.Running ? "Probíhá…" : "Ve frontě…" : item.Action;
                var action = ExplorerUi.Button(text, $"OverviewAttentionAction{row}", 176);
                action.AccessibleName = $"{text} · {item.Name}";
                action.AccessibleDescription = item.Reason;
                action.Margin = Padding.Empty;
                action.Enabled = !busy && !_acting.Contains(item.Feed);
                action.Click += async (_, _) =>
                {
                    if (!_acting.Add(item.Feed)) return;
                    action.Enabled = false;
                    try { await _act(item); }
                    finally
                    {
                        _acting.Remove(item.Feed);
                        if (!action.IsDisposed) action.Enabled = true;
                    }
                };
                _attention.Controls.Add(name, 0, row);
                _attention.Controls.Add(reason, 1, row);
                // Buňka nese barvu řádku, aby pruh pokračoval i pod tlačítkem.
                var cell = new Panel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill,
                    Padding = new(10, 4, 10, 4), Margin = Padding.Empty };
                cell.Controls.Add(action);
                _attention.Controls.Add(cell, 2, row);
            }
            ThemeAttention();
        }
        finally { _attention.ResumeLayout(); }
    }

    private void FitMetrics()
    {
        int columns = Content.ClientSize.Width < LogicalToDeviceUnits(650) ? 2 : 4;
        if (_metrics.ColumnCount == columns) return;
        _metrics.SuspendLayout();
        try
        {
            var tiles = _metrics.Controls.Cast<Control>().ToArray();
            _metrics.ColumnCount = columns;
            _metrics.ColumnStyles.Clear();
            for (int i = 0; i < columns; i++) _metrics.ColumnStyles.Add(new(SizeType.Percent, 100f/columns));
            for (int i = 0; i < tiles.Length; i++) _metrics.SetCellPosition(tiles[i], new(i%columns,i/columns));
        }
        finally { _metrics.ResumeLayout(); }
    }

    public void ShowSnapshot(FeedOverview snapshot, UpdateQueueItem[] queue, FeedLibrary library)
    {
        ShowAttention(library, queue);
        _catalogTitle.Visible = true;
        _values[0].Text = snapshot.Registered.ToString("N0");
        _values[1].Text = snapshot.Active.ToString("N0");
        _values[2].Text = $"{snapshot.Current:N0} / {snapshot.Stale:N0}";
        _values[3].Text = $"{queue.Count(item => item.State == UpdateState.Queued):N0} / {queue.Count(item => item.State == UpdateState.Running):N0}";
        _metrics.Visible = true;
        _structure.Visible = snapshot.Structure?.Unreviewed > 0;
        if(snapshot.Structure is {} monitor)
            _structure.Text=$"Feedy se změnami {monitor.Feeds:N0}   ·   Nezkontrolované {monitor.Unreviewed:N0}   ·   Kritické {monitor.Critical:N0}";
        _recentTitle.Visible = _results.Visible = snapshot.Recent.Count > 0;
        _empty.Visible = snapshot.Recent.Count == 0;
        _empty.Text = snapshot.Registered == 0 ? "Katalog zatím neobsahuje žádné feedy." : "Zatím nejsou k dispozici výsledky aktualizací.";
        if (_recent.SequenceEqual(snapshot.Recent)) return;

        _recent = snapshot.Recent;
        _results.SuspendLayout();
        try
        {
            foreach (Control control in _results.Controls.Cast<Control>().ToArray()) control.Dispose();
            _results.RowCount = 0;
            foreach (var result in _recent)
            {
                int row = _results.RowCount++;
                var feed = ResultCell(result.FeedName);
                feed.AutoEllipsis = true;
                feed.AutoSize = false;
                feed.Dock = DockStyle.Fill;
                _results.Controls.Add(feed, 0, row);
                string caption = result.HasWarnings ? FeedText.CompletedWithWarnings : StateText(result.State);
                Control state = ResultCell(caption);
                if (result.FeedId != Guid.Empty && (result.HasWarnings || result.State is UpdateState.Failed or UpdateState.Unavailable or
                    UpdateState.Review or UpdateState.PendingIndex or UpdateState.Stale))
                {
                    state.Dispose();
                    var link = new LinkLabel { Name = $"OverviewIssue{row}", Text = caption,
                        AccessibleName = $"{caption} · {result.FeedName}", AutoSize = true, Padding = new(10, 7, 10, 7), Margin = Padding.Empty };
                    link.LinkClicked += (_, _) => _openIssue(result.FeedId,
                        result.HasWarnings || result.State == UpdateState.Review ? "Aktualizace" : result.State == UpdateState.PendingIndex ? "Indexace" : "Historie");
                    state = link;
                }
                _results.Controls.Add(state, 1, row);
                _results.Controls.Add(ResultCell($"{result.Ended.ToLocalTime():g}"), 2, row);
            }
            ThemeResults();
        }
        finally { _results.ResumeLayout(); }
    }

    public override void ApplyTheme(ControlTokens colors, bool dark)
    {
        base.ApplyTheme(colors, dark);
        _colors = colors;
        _dark = dark;
        foreach (Control tile in _metrics.Controls) tile.BackColor = colors.Panel;
        foreach (Label caption in _captions) caption.ForeColor = colors.Muted;
        _empty.ForeColor = colors.Muted;
        _structure.LinkColor = _structure.ActiveLinkColor = Ink(0xFCD34D, 0x92400E);
        _attentionNone.ForeColor = _attentionStatus.ForeColor = colors.Muted;
        ThemeResults();
        ThemeAttention();
    }

    private void ThemeAttention()
    {
        for (int row = 0; row < _shown.Length; row++)
        {
            Color surface = row % 2 == 0 ? _colors.Panel : _colors.Raised;
            Control name = _attention.GetControlFromPosition(0, row)!;
            Control reason = _attention.GetControlFromPosition(1, row)!;
            Control cell = _attention.GetControlFromPosition(2, row)!;
            ExplorerUi.Theme(cell, _dark);
            name.BackColor = reason.BackColor = cell.BackColor = surface;
            foreach (Control button in cell.Controls) button.BackColor = surface;
            name.ForeColor = _colors.Text;
            reason.ForeColor = _shown[row].Item.Severe ? Ink(0xFCA5A5, 0xB42318) : Ink(0xFDE68A, 0x854D0E);
        }
    }

    private static Label ResultCell(string text) => new()
    {
        Text = text, AutoSize = true, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty,
        Padding = new(10, 7, 10, 7), UseMnemonic = false
    };

    private void ThemeResults()
    {
        for (int row = 0; row < _recent.Count; row++)
        {
            Color surface = row % 2 == 0 ? _colors.Panel : _colors.Raised;
            Control feed = _results.GetControlFromPosition(0, row)!;
            Control state = _results.GetControlFromPosition(1, row)!;
            Control date = _results.GetControlFromPosition(2, row)!;
            feed.BackColor = state.BackColor = date.BackColor = surface;
            feed.ForeColor = _colors.Text;
            date.ForeColor = _colors.Muted;
            state.ForeColor = (_recent[row].HasWarnings ? UpdateState.Review : _recent[row].State) switch
            {
                UpdateState.Current or UpdateState.Unchanged => Ink(0x86EFAC, 0x166534),
                UpdateState.Failed or UpdateState.Unavailable => Ink(0xFCA5A5, 0xB42318),
                UpdateState.Stale or UpdateState.Review or UpdateState.PendingIndex => Ink(0xFDE68A, 0x854D0E),
                _ => _colors.Muted
            };
            if (state is LinkLabel link) link.LinkColor = link.ActiveLinkColor = state.ForeColor;
        }
    }

    private Color Ink(int dark, int light) => Color.FromArgb(255, Color.FromArgb(_dark ? dark : light));

    private static string StateText(UpdateState state) => state switch
    {
        UpdateState.Current => "Aktualizováno",
        UpdateState.Unchanged => "Beze změny",
        UpdateState.PendingIndex => "Čeká na indexaci",
        UpdateState.Review => "Ke kontrole",
        UpdateState.Stale => "Zastaralé",
        UpdateState.Unavailable => "Nedostupné",
        UpdateState.Failed => "Selhalo",
        UpdateState.Canceled => "Zrušeno",
        UpdateState.Queued => "Čeká",
        UpdateState.Running => "Probíhá",
        _ => state.ToString()
    };

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _valueFont.Dispose();
    }
}
