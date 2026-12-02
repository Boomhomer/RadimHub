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
    private readonly TableLayoutPanel _results = new() { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 3, Margin = Padding.Empty };
    private IReadOnlyList<RecentFeedUpdate> _recent = [];
    private ControlTokens _colors = ControlTokens.Dark;
    private bool _dark = true;

    public OverviewSection(Action<Guid, string> openIssue, Action structure) : base("Přehled", "Stav feedů a poslední výsledky aktualizací.")
    {
        _openIssue = openIssue;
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
        _structure.LinkClicked += (_, _) => structure();
        Append(_metrics);
        Append(_structure);
        Append(_recentTitle);
        Append(_results);
        Append(_empty);
        _metrics.Visible = _recentTitle.Visible = _results.Visible = _empty.Visible = _structure.Visible = false;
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

    public void ShowSnapshot(FeedOverview snapshot, UpdateQueueItem[] queue)
    {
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
                Control state = ResultCell(StateText(result.State));
                if (result.FeedId != Guid.Empty && result.State is UpdateState.Failed or UpdateState.Unavailable or UpdateState.Review or UpdateState.PendingIndex or UpdateState.Stale)
                {
                    state.Dispose();
                    var link = new LinkLabel { Name = $"OverviewIssue{row}", Text = StateText(result.State),
                        AccessibleName = $"{StateText(result.State)} · {result.FeedName}", AutoSize = true, Padding = new(10, 7, 10, 7), Margin = Padding.Empty };
                    link.LinkClicked += (_, _) => _openIssue(result.FeedId,
                        result.State == UpdateState.Review ? "Aktualizace" : result.State == UpdateState.PendingIndex ? "Indexace" : "Historie");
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
        ThemeResults();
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
            state.ForeColor = _recent[row].State switch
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
