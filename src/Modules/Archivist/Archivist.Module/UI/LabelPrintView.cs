using System.Globalization;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// The page of the label print: which records, how their labels look and the paper as it will be printed. It only asks; the
/// workspace prints and writes. Changed settings are a draft that the preview already uses and that only the user saves.
/// </summary>
internal sealed partial class LabelPrintView : UserControl
{
    internal enum Zoom { Page, Actual, Label }
    private const int LeftWidth = 440, Narrow = 780;

    private sealed record Choice(string Text, string Value) { public override string ToString() => Text; }

    private readonly TableLayoutPanel _columns = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
    private readonly FluentTabControl _tabs = new() { Name = "ArchivistLabelTabs", AccessibleName = "Tisk štítků", Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly TabPage _choosePage = new("Výběr"), _settingsPage = new("Nastavení"), _previewPage = new("Náhled");

    private readonly FluentTextBox _place = TextField("ArchivistLabelPlace", "Místo", "Místo nebo část názvu"), _from = TextField("ArchivistLabelFrom", "ID od", "ID od"), _to = TextField("ArchivistLabelTo", "ID do", "ID do");
    private readonly FluentComboBox _tag = Combo("ArchivistLabelTag", "Štítek záznamu"), _status = Combo("ArchivistLabelStatus", "Stav vytištění");
    private readonly Label _hint = Info("ArchivistLabelHint"), _counts = Info("ArchivistLabelCounts");
    private readonly FluentButton _all = Button("ArchivistLabelAll", "Zaškrtnout vše", 124), _invert = Button("ArchivistLabelInvert", "Obrátit", 80), _none = Button("ArchivistLabelNone", "Zrušit výběr", 108), _clear = Button("ArchivistLabelClearFilter", "Zrušit filtry", 108);
    private readonly ListBox _list = new() { Name = "ArchivistLabelList", AccessibleName = "Záznamy pro štítky", Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed, Margin = new(0, 4, 0, 4) };
    private readonly FluentButton _mark = Button("ArchivistLabelMark", "Označit vytištěné", 196), _unmark = Button("ArchivistLabelUnmark", "Zrušit označení", 186);

    private readonly TableLayoutPanel _preview = new() { Name = "ArchivistLabelPreview", Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = Padding.Empty };
    private readonly FlowLayoutPanel _previewTools = new() { AutoSize = true, Dock = DockStyle.Fill, Padding = new(10, 4, 10, 2), Margin = Padding.Empty };
    private readonly FluentButton _zoomPage = Button("ArchivistLabelZoomPage", "Celá strana", 100), _zoomActual = Button("ArchivistLabelZoomActual", "100 %", 66), _zoomLabel = Button("ArchivistLabelZoomLabel", "Štítek", 72);
    private readonly FluentButton _previous = Button("ArchivistLabelPrevious", "‹", 34), _next = Button("ArchivistLabelNext", "›", 34);
    private readonly Label _position = new() { Name = "ArchivistLabelPosition", AutoSize = true, UseMnemonic = false, Margin = new(6, 10, 6, 0) };
    private readonly PrintCanvas _canvas = new("ArchivistLabelCanvas");
    private readonly TableLayoutPanel _sent = new() { Name = "ArchivistLabelSent", Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, Visible = false, Margin = new(10, 4, 10, 4), Padding = new(10, 6, 10, 6) };
    private readonly Label _sentText = Info("ArchivistLabelSentText");
    private readonly FluentButton _confirm = Button("ArchivistLabelConfirm", "Označit jako vytištěné", 220), _leave = Button("ArchivistLabelLeave", "Ponechat stav", 120);
    private readonly TableLayoutPanel _foot = new() { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = Padding.Empty, Padding = new(10, 4, 10, 10) };
    private readonly Label _summary = Info("ArchivistLabelSummary");
    private readonly FluentButton _test = Button("ArchivistLabelTest", "Zkušební strana…", 136), _print = Button("ArchivistLabelPrintButton", "Tisk…", 96);
    private readonly System.Windows.Forms.Timer _later = new() { Interval = 180 };
    private readonly ToolTip _tips = new();

    private DialogTheme _look = new(true);
    private LabelCatalog? _labels;
    private string _catalog = "";
    private IReadOnlyList<LabelRecord> _found = [];
    private readonly HashSet<string> _checked = new(StringComparer.Ordinal);
    private LabelPrintSource? _source;
    private IReadOnlyList<string> _sentIds = [];
    private int _page, _label, _shortened;
    private Zoom _zoom;
    private bool _filling, _ready = true, _narrow;

    public LabelPrintView()
    {
        Name = "ArchivistLabelPrint";
        AccessibleName = "Tisk štítků";
        Dock = DockStyle.Fill;
        _print.Primary = _save.Primary = _confirm.Primary = true;
        BuildChoice();
        BuildForm();
        BuildPreview();
        _tabs.TabPages.AddRange([_choosePage, _settingsPage]);
        _columns.ColumnStyles.Add(new(SizeType.Absolute, LeftWidth));
        _columns.ColumnStyles.Add(new(SizeType.Percent, 100));
        _columns.RowStyles.Add(new(SizeType.Percent, 100));
        _columns.Controls.Add(_tabs, 0, 0);
        _columns.Controls.Add(_preview, 1, 0);
        Controls.Add(_columns);
        _later.Tick += (_, _) => Refilter();
        SizeChanged += (_, _) => Arrange();
        Fill(_saved);
    }

    public event Action? PrintAsked;
    public event Action? TestAsked;
    public event Action? SaveAsked;
    /// <summary>The records and the wanted state. True as the last value: the user confirms what has just been printed.</summary>
    public event Action<IReadOnlyList<string>, bool, bool>? StateAsked;

    /// <summary>What a print would send now, or null when there is nothing to print, the settings cannot be used or an ID has no room.</summary>
    internal LabelPrintSource? Source => _source is { PageCount: > 0, Refusal: null } ? _source : null;
    internal IReadOnlyList<LabelRecord> Found => _found;
    internal int Page => _page;
    internal int Shortened => _shortened;
    internal bool IsNarrow => _narrow;
    internal PrintCanvas Canvas => _canvas;
    internal string SummaryText => _summary.Text;
    internal string HintText => _hint.Text;
    internal bool AsksForConfirmation => _sentIds.Count > 0;

    private static FluentTextBox TextField(string name, string label, string placeholder) => new() { Name = name, AccessibleName = label, PlaceholderText = placeholder, Dock = DockStyle.Fill, Margin = new(3, 2, 3, 2) };
    private static FluentComboBox Combo(string name, string label) => new() { Name = name, AccessibleName = label, DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, Margin = new(3, 2, 3, 2), MaxDropDownItems = 14 };
    private static Label Info(string name) => new() { Name = name, AutoSize = true, UseMnemonic = false, Dock = DockStyle.Fill, Margin = new(3, 2, 3, 2) };
    private static FluentButton Button(string name, string text, int width) => new() { Name = name, Text = text, Size = new(width, 32), Margin = new(2) };
    private static FlowLayoutPanel Bar(params Control[] controls)
    {
        var bar = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, Margin = Padding.Empty };
        bar.Controls.AddRange(controls);
        return bar;
    }

    private void BuildChoice()
    {
        var rows = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 0, Padding = new(9, 8, 9, 8), Margin = Padding.Empty };
        rows.ColumnStyles.Add(new(SizeType.Percent, 50)); rows.ColumnStyles.Add(new(SizeType.Percent, 50));
        void Put(Control first, Control? second = null, bool fill = false)
        {
            int row = rows.RowCount++;
            rows.RowStyles.Add(fill ? new(SizeType.Percent, 100) : new(SizeType.AutoSize));
            rows.Controls.Add(first, 0, row);
            if (second != null) rows.Controls.Add(second, 1, row); else rows.SetColumnSpan(first, 2);
        }
        Put(_place, _tag);
        Put(_from, _to);
        Put(_status, _clear);
        _clear.Dock = DockStyle.Fill; _clear.Margin = new(3, 2, 3, 2);
        Put(_hint);
        Put(_counts);
        Put(Bar(_all, _invert, _none));
        Put(_list, fill: true);
        Put(Bar(_mark, _unmark));
        _choosePage.Controls.Add(rows);
        _status.Items.AddRange([new Choice("Stav: všechny", nameof(PrintedFilter.All)), new Choice("Nevytištěné", nameof(PrintedFilter.Unprinted)), new Choice("Vytištěné", nameof(PrintedFilter.Printed))]);
        _status.SelectedIndex = 0;

        foreach (var box in (FluentTextBox[])[_place, _from, _to]) box.TextChanged += (_, _) => { if (!_filling) { _later.Stop(); _later.Start(); } };
        foreach (var box in (FluentComboBox[])[_tag, _status]) box.SelectedIndexChanged += (_, _) => { if (!_filling) Refilter(); };
        _clear.Click += (_, _) => { Reset(); Refilter(); };
        _all.Click += (_, _) => { Complete(); foreach (var r in _found) _checked.Add(r.RecordId); Chosen(); };
        _invert.Click += (_, _) => { Complete(); foreach (var r in _found) if (!_checked.Remove(r.RecordId)) _checked.Add(r.RecordId); Chosen(); };
        _none.Click += (_, _) => { Complete(); _checked.Clear(); Chosen(); };
        _list.HandleCreated += (_, _) => { _list.ItemHeight = LogicalToDeviceUnits(30); ReportView.Scrollbars(_list, _look.Dark); };
        _list.DrawItem += DrawRow;
        _list.MouseDown += (_, e) =>
        {
            int index = _list.IndexFromPoint(e.Location);
            if (e.Button == MouseButtons.Left && index >= 0 && index < _found.Count && e.X < LogicalToDeviceUnits(34)) Toggle(index);
        };
        _list.MouseDoubleClick += (_, e) => { if (e.X >= LogicalToDeviceUnits(34) && _list.SelectedIndex >= 0) Toggle(_list.SelectedIndex); };
        _list.KeyDown += (_, e) =>
        {
            if (e.KeyData == Keys.Space && _list.SelectedIndex >= 0) Toggle(_list.SelectedIndex);
            else if (e.KeyData == (Keys.Control | Keys.A)) _all.PerformClick();
            else return;
            e.Handled = e.SuppressKeyPress = true;
        };
        _list.SelectedIndexChanged += (_, _) => { if (!_filling) { ShowStateCommands(); GoTo((_list.SelectedItem as Row)?.Record); } };
        _mark.Click += (_, _) => { Complete(); StateAsked?.Invoke(Targets(), true, false); };
        _unmark.Click += (_, _) => { Complete(); StateAsked?.Invoke(Targets(), false, false); };
        _tips.SetToolTip(_all, "Zaškrtnout všechny záznamy, které odpovídají filtrům (Ctrl+A)");
        _tips.SetToolTip(_none, "Zrušit zaškrtnutí všech záznamů, také skrytých filtrem");
        _tips.SetToolTip(_invert, "Obrátit zaškrtnutí záznamů, které odpovídají filtrům");
    }

    private void BuildPreview()
    {
        _previewTools.Controls.AddRange([_zoomPage, _zoomActual, _zoomLabel, _previous, _position, _next]);
        _previous.AccessibleName = "Předchozí"; _next.AccessibleName = "Další";
        _previous.Margin = new(12, 2, 2, 2);
        _sent.Controls.Add(_sentText, 0, 0);
        _sent.Controls.Add(Bar(_confirm, _leave), 0, 1);
        _foot.ColumnStyles.Add(new(SizeType.Percent, 100)); _foot.ColumnStyles.Add(new(SizeType.AutoSize));
        var actions = Bar(_test, _print);
        actions.WrapContents = false;
        actions.Dock = DockStyle.None;
        actions.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
        _foot.Controls.Add(_summary, 0, 0); _foot.Controls.Add(actions, 1, 0);
        _preview.ColumnStyles.Add(new(SizeType.Percent, 100));
        _preview.RowStyles.Add(new(SizeType.AutoSize)); _preview.RowStyles.Add(new(SizeType.Percent, 100)); _preview.RowStyles.Add(new(SizeType.AutoSize)); _preview.RowStyles.Add(new(SizeType.AutoSize));
        _preview.Controls.Add(_previewTools, 0, 0); _preview.Controls.Add(_canvas, 0, 1); _preview.Controls.Add(_sent, 0, 2); _preview.Controls.Add(_foot, 0, 3);

        _zoomPage.Click += (_, _) => SetZoom(Zoom.Page);
        _zoomActual.Click += (_, _) => SetZoom(Zoom.Actual);
        _zoomLabel.Click += (_, _) => SetZoom(Zoom.Label);
        _previous.Click += (_, _) => Turn(-1);
        _next.Click += (_, _) => Turn(1);
        _canvas.KeyDown += (_, e) => { if (e.KeyCode is Keys.PageUp or Keys.PageDown) { Turn(e.KeyCode == Keys.PageUp ? -1 : 1); e.Handled = true; } };
        _print.Click += (_, _) => PrintAsked?.Invoke();
        _test.Click += (_, _) => TestAsked?.Invoke();
        _confirm.Click += (_, _) => StateAsked?.Invoke(_sentIds, true, true);
        _leave.Click += (_, _) => { ForgetSent(); _list.Focus(); };
        _tips.SetToolTip(_zoomPage, "Celá strana v okně");
        _tips.SetToolTip(_zoomActual, "Skutečná velikost podle měřítka Windows");
        _tips.SetToolTip(_zoomLabel, "Jeden štítek zvětšený do okna");
        _tips.SetToolTip(_test, "Strana s očíslovanými štítky a úsečkou 100 mm pro kontrolu tiskárny");
        _tips.SetToolTip(_print, "Vybrat tiskárnu a vytisknout");
    }

    // ---- Data -----------------------------------------------------------------------------------------------------------

    /// <summary>Another version of the catalogue. The same one keeps the filters, the checked records and an unsaved draft.</summary>
    public void Show(LabelCatalog? labels, string catalog)
    {
        bool same = labels != null && _labels != null && catalog == _catalog, dirty = same && SettingsDirty;
        (_labels, _catalog) = (labels, catalog);
        _saved = labels?.Settings ?? LabelSettings.Default;
        if (!same)
        {
            _checked.Clear();
            (_page, _label) = (0, 0);
            ForgetSent();
            Reset();
        }
        else
        {
            var known = labels!.Records.Select(r => r.RecordId).ToHashSet(StringComparer.Ordinal);
            _checked.IntersectWith(known);
            if (_sentIds.Any(id => !known.Contains(id))) ForgetSent();
        }
        _filling = true;
        string tag = (_tag.SelectedItem as Choice)?.Value ?? "";
        _tag.BeginUpdate();
        _tag.Items.Clear();
        _tag.Items.Add(new Choice("Štítek: všechny", ""));
        foreach (string name in labels?.Tags ?? []) _tag.Items.Add(new Choice(CatalogText.OneLine(name, 80), name));
        _tag.SelectedIndex = Math.Max(0, _tag.Items.Cast<Choice>().ToList().FindIndex(c => c.Value == tag));
        _tag.EndUpdate();
        _filling = false;
        if (dirty) ShowSettingsState(); else Fill(_saved);
        Refilter();
    }

    private void Reset()
    {
        _filling = true;
        _place.Text = _from.Text = _to.Text = "";
        if (_tag.Items.Count > 0) _tag.SelectedIndex = 0;
        _status.SelectedIndex = 0;
        _filling = false;
    }

    private LabelFilter Filter => new(_place.Text, (_tag.SelectedItem as Choice)?.Value ?? "", Enum.Parse<PrintedFilter>(((Choice)_status.SelectedItem!).Value), _from.Text, _to.Text);

    /// <summary>
    /// The texts of the filters wait a moment before they are used. Every command that works with the choice ends the wait
    /// first, so it never uses a choice that the filters no longer show.
    /// </summary>
    internal void Complete() { if (_later.Enabled) Refilter(); }

    internal void Refilter()
    {
        _later.Stop();
        var filter = Filter;
        var (from, to, swapped, fromInvalid, toInvalid) = filter.Range();
        _from.InvalidInput = fromInvalid; _to.InvalidInput = toInvalid;
        bool bad = fromInvalid || toInvalid;
        _hint.Text = bad ? "V rozsahu ID chybí číslo, proto neodpovídá žádný záznam." : swapped ? $"Meze jsou obráceně, použije se rozsah {from:0} až {to:0}." : "";
        _hint.ForeColor = bad ? _look.Tokens.Error : _look.Tokens.Muted;
        _hint.Visible = _hint.Text.Length > 0;
        string? selected = (_list.SelectedItem as Row)?.Record.RecordId;
        _found = _labels?.Choose(filter) ?? [];
        _filling = true;
        _list.BeginUpdate();
        _list.Items.Clear();
        _list.Items.AddRange([.. _found.Select(r => new Row(r, _checked))]);
        _list.SelectedIndex = selected == null ? -1 : _found.ToList().FindIndex(r => r.RecordId == selected);
        _list.EndUpdate();
        _filling = false;
        Rebuild();
    }

    /// <summary>The checked records are printed, also those that the filters hide; with none checked, everything that is found.</summary>
    private IReadOnlyList<LabelRecord> ToPrint() => _checked.Count == 0 ? _found : [.. _labels!.Records.Where(r => _checked.Contains(r.RecordId))];

    private void Chosen() { _list.Invalidate(); Rebuild(); }

    internal void Toggle(int index)
    {
        // The row that the user sees is meant, also when a waiting filter is just about to hide it.
        string id = _found[index].RecordId;
        Complete();
        if (!_checked.Remove(id)) _checked.Add(id);
        Chosen();
    }

    private sealed class Row(LabelRecord record, HashSet<string> chosen)
    {
        public LabelRecord Record => record;
        /// <summary>For a screen reader; the row itself is painted.</summary>
        public override string ToString() => string.Join(", ", new[] { record.Id, record.Place, record.Year, record.Printed ? "vytištěno" : "nevytištěno", chosen.Contains(record.RecordId) ? "zaškrtnuto" : "" }.Where(t => t.Length > 0));
    }

    private void DrawRow(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _found.Count) return;
        int Px(int logical) => LogicalToDeviceUnits(logical);
        var record = _found[e.Index];
        bool contrast = SystemInformation.HighContrast, selected = (e.State & DrawItemState.Selected) != 0;
        string state = record.Printed ? record.PrintedAt is { } at ? "✓ " + at.ToLocalTime().ToString("d. M. yyyy", CultureInfo.GetCultureInfo("cs-CZ")) : "✓ vytištěno" : record.Unusual ? "neobvyklý stav" : "";
        string first = string.Join("   ", new[] { CatalogText.OneLine(record.Id, 40), record.Place.Length > 0 ? CatalogText.OneLine(record.Place, 60) : "–", record.Year }.Where(t => t.Length > 0));
        using (var back = new SolidBrush(contrast ? selected ? SystemColors.Highlight : SystemColors.Window : selected ? _look.Tokens.Raised : _list.BackColor)) e.Graphics.FillRectangle(back, e.Bounds);
        var inner = new DrawItemEventArgs(e.Graphics, e.Font, new(e.Bounds.X + Px(26), e.Bounds.Y, e.Bounds.Width - Px(26), e.Bounds.Height), e.Index, e.State & ~DrawItemState.Focus | DrawItemState.NoFocusRect);
        RowPaint.Draw(inner, _list, _look, first, state.Length > 0 ? state : null);
        if (selected && !contrast)
        {
            // The mark of the current row belongs to the edge of the list, not between the box and the text.
            using var back = new SolidBrush(_look.Tokens.Raised); using var mark = new SolidBrush(_look.Accent);
            e.Graphics.FillRectangle(back, inner.Bounds.X, e.Bounds.Y, Px(4), e.Bounds.Height);
            e.Graphics.FillRectangle(mark, e.Bounds.X, e.Bounds.Y + Px(7), Px(3), e.Bounds.Height - Px(14));
        }
        var box = new Rectangle(e.Bounds.X + Px(8), e.Bounds.Y + (e.Bounds.Height - Px(16)) / 2, Px(16), Px(16));
        bool on = _checked.Contains(record.RecordId);
        Color ink = contrast ? selected ? SystemColors.HighlightText : SystemColors.WindowText : on ? _look.Accent : _look.Tokens.Muted;
        using (var pen = new Pen(ink, Math.Max(1, Px(1)))) e.Graphics.DrawRectangle(pen, box);
        if (on)
        {
            var mode = e.Graphics.SmoothingMode;
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var pen = new Pen(ink, Px(2));
            e.Graphics.DrawLines(pen, [new Point(box.X + Px(3), box.Y + Px(8)), new(box.X + Px(7), box.Y + Px(12)), new(box.X + Px(13), box.Y + Px(4))]);
            e.Graphics.SmoothingMode = mode;
        }
        if ((e.State & DrawItemState.Focus) != 0 && (e.State & DrawItemState.NoFocusRect) == 0) ControlPaint.DrawFocusRectangle(e.Graphics, e.Bounds, _look.Tokens.Text, _list.BackColor);
    }

    // ---- Preview ------------------------------------------------------------------------------------------------------------

    private void Rebuild()
    {
        IReadOnlyList<LabelRecord> records = _labels == null ? [] : ToPrint();
        _source = _draft != null && _problems.Count == 0 ? new(new(_draft), records) : null;
        _shortened = _source?.Shortened() ?? 0;
        _page = Math.Clamp(_page, 0, Math.Max(0, (_source?.PageCount ?? 1) - 1));
        _label = Math.Clamp(_label, 0, Math.Max(0, records.Count - 1));
        int hidden = _checked.Count == 0 ? 0 : _checked.Count - _found.Count(r => _checked.Contains(r.RecordId));
        _counts.Text = $"Odpovídá {CatalogText.Records(_found.Count)}" + (_checked.Count > 0 ? $", zaškrtnuto {_checked.Count:N0}" + (hidden > 0 ? $" (z toho skryto filtrem {hidden:N0})" : "") : "") + ".";
        string pages = _source == null ? "" : $", {CatalogText.Count(_source.PageCount, "strana", "strany", "stran")} A4";
        _summary.Text = _labels == null ? "" : records.Count == 0 ? "Výběru neodpovídá žádný záznam."
            : $"{(_checked.Count > 0 ? "Zaškrtnuto" : "Podle filtru")}: {CatalogText.Records(records.Count)}, {CatalogText.Count(records.Count, "štítek", "štítky", "štítků")}{pages}."
                + (_source is { Unfit.Count: > 0 } ? $" Celé ID se nevejde na {CatalogText.Count(_source.Unfit.Count, "štítek", "štítky", "štítků")}, tisk čeká na úpravu." : _shortened > 0 ? $" Zkrácený text má {CatalogText.Count(_shortened, "štítek", "štítky", "štítků")}." : "");
        ShowPage();
        ShowStateCommands();
        ShowSettingsState();
    }

    private void ShowPage()
    {
        if (_source == null) { _position.Text = ""; _canvas.Say("Náhled čeká na opravu nastavení.\n\n" + string.Join("\n", _problems.Take(3).Select(p => p.Message)), bad: true); }
        else if (_source.Records.Count == 0) { _position.Text = ""; _canvas.Say(_labels?.Records.Count == 0 ? "Katalog zatím nemá žádné záznamy." : "Žádné štítky k tisku.\n\nUpravte filtry, nebo zaškrtněte záznamy."); }
        else if (_source.Refusal is { } refusal) { _position.Text = ""; _canvas.Say("Náhled čeká na místo pro celé ID.\n\n" + refusal, bad: true); }
        else if (_zoom == Zoom.Label)
        {
            _position.Text = $"Štítek {_label + 1:N0} z {_source.Records.Count:N0}";
            var record = _source.Records[_label];
            _canvas.Show(_source.Single(_label), _draft!.Width, _draft.Height, actual: false, $"Náhled štítku {record.Id} {record.Place} {record.Year}".TrimEnd());
        }
        else
        {
            _position.Text = $"Strana {_page + 1:N0} z {_source.PageCount:N0}";
            _canvas.Show(_source.Page(_page), LabelSettings.PageWidth, LabelSettings.PageHeight, _zoom == Zoom.Actual, $"Náhled tisku, {_position.Text}, štítky " + string.Join(", ", _source.OnPage(_page).Select(r => r.Id)));
        }
        Commands();
    }

    internal void SetZoom(Zoom zoom)
    {
        Complete();
        if (_zoom == zoom) return;
        if (zoom == Zoom.Label && _source != null && _label / _source.Sheet.PerPage != _page) _label = Math.Clamp(_page * _source.Sheet.PerPage, 0, Math.Max(0, _source.Records.Count - 1));
        _zoom = zoom;
        ShowPage();
    }

    internal void Turn(int by)
    {
        Complete();
        if (_source == null) return;
        if (_zoom == Zoom.Label) { _label = Math.Clamp(_label + by, 0, Math.Max(0, _source.Records.Count - 1)); _page = _label / _source.Sheet.PerPage; }
        else _page = Math.Clamp(_page + by, 0, Math.Max(0, _source.PageCount - 1));
        ShowPage();
    }

    /// <summary>Shows the page with the label of a record that was chosen in the list.</summary>
    private void GoTo(LabelRecord? record)
    {
        if (record == null || _source == null) return;
        int at = _source.Records.ToList().FindIndex(r => r.RecordId == record.RecordId);
        if (at < 0) return;
        int page = at / _source.Sheet.PerPage;
        bool turn = _zoom == Zoom.Label ? at != _label : page != _page;
        (_label, _page) = (at, page);
        if (turn) ShowPage();
    }

    // ---- State ----------------------------------------------------------------------------------------------------------------

    /// <summary>The checked records, or the one under the cursor.</summary>
    internal IReadOnlyList<string> Targets() => _checked.Count > 0 ? [.. _labels!.Records.Where(r => _checked.Contains(r.RecordId)).Select(r => r.RecordId)] : _list.SelectedItem is Row row ? [row.Record.RecordId] : [];

    private void ShowStateCommands()
    {
        string of = _checked.Count > 0 ? $" ({_checked.Count:N0})" : _list.SelectedItem is Row row ? " " + CatalogText.OneLine(row.Record.Id, 10) : "";
        _mark.Text = "Označit vytištěné" + of;
        _unmark.Text = "Zrušit označení" + of;
        Commands();
    }

    /// <summary>The job is in the queue. Whether the labels are on paper knows only the user.</summary>
    public void AskAfterPrint(IReadOnlyList<string> ids, string text)
    {
        _sentIds = ids;
        _sentText.Text = text;
        _confirm.Text = $"Označit jako vytištěné ({ids.Count:N0})";
        _sent.Visible = true;
        if (_narrow) _tabs.SelectedTab = _previewPage;
        Commands();
        _confirm.Focus();
    }

    public void ForgetSent() { _sentIds = []; _sent.Visible = false; }
    /// <summary>After a change of the state of many records: they are done. Others that were checked meanwhile stay so.</summary>
    public void Uncheck(IReadOnlyList<string> ids) { _checked.ExceptWith(ids); Chosen(); }

    public void Allow(bool ready) { if (_ready != ready) { _ready = ready; Commands(); } }

    private void Commands()
    {
        bool any = Source != null, targets = _checked.Count > 0 || _list.SelectedItem != null;
        Set(_print, _ready && any); Set(_test, _ready && _labels != null && _source != null);
        Set(_save, _ready && SettingsDirty && _problems.Count == 0); Set(_revert, _ready && SettingsDirty); Set(_defaults, _ready && _draft != LabelSettings.Default);
        Set(_mark, _ready && targets); Set(_unmark, _ready && targets); Set(_confirm, _ready); Set(_leave, _ready);
        Set(_all, _found.Count > 0); Set(_invert, _found.Count > 0); Set(_none, _checked.Count > 0); Set(_clear, Filter != new LabelFilter());
        int at = _zoom == Zoom.Label ? _label : _page, count = !any ? 0 : _zoom == Zoom.Label ? _source!.Records.Count : _source!.PageCount;
        Set(_previous, any && at > 0); Set(_next, at < count - 1);
        foreach (var (button, zoom) in new[] { (_zoomPage, Zoom.Page), (_zoomActual, Zoom.Actual), (_zoomLabel, Zoom.Label) })
        {
            button.Primary = _zoom == zoom;
            button.AccessibleDescription = _zoom == zoom ? "Zvoleno" : "";
            Set(button, any);
        }
    }

    private void Set(FluentButton button, bool enabled)
    {
        button.Enabled = enabled;
        _look.Apply(button, button == _confirm || button == _leave ? _look.Tokens.Panel : _look.Tokens.Canvas);
    }

    // ---- Look -----------------------------------------------------------------------------------------------------------------

    /// <summary>In a narrow window the preview becomes the third tab, otherwise it stands beside the other two.</summary>
    private void Arrange()
    {
        if (Width == 0) return;
        bool narrow = Width < LogicalToDeviceUnits(Narrow);
        int left = narrow ? Width : LogicalToDeviceUnits(LeftWidth), right = narrow ? Width : Width - left;
        _hint.MaximumSize = _counts.MaximumSize = _problem.MaximumSize = new(Math.Max(100, left - LogicalToDeviceUnits(40)), 0);
        _sentText.MaximumSize = new(Math.Max(100, right - LogicalToDeviceUnits(60)), 0);
        _summary.MaximumSize = new(Math.Max(100, right - LogicalToDeviceUnits(280)), 0);
        if (narrow == _narrow) return;
        _narrow = narrow;
        _columns.SuspendLayout();
        if (narrow)
        {
            _columns.Controls.Remove(_preview);
            _previewPage.Controls.Add(_preview);
            _tabs.TabPages.Add(_previewPage);
            _columns.ColumnStyles[0] = new(SizeType.Percent, 100); _columns.ColumnStyles[1] = new(SizeType.Absolute, 0);
        }
        else
        {
            _previewPage.Controls.Remove(_preview);
            _tabs.TabPages.Remove(_previewPage);
            _columns.ColumnStyles[0] = new(SizeType.Absolute, left); _columns.ColumnStyles[1] = new(SizeType.Percent, 100);
            _columns.Controls.Add(_preview, 1, 0);
        }
        _columns.ResumeLayout(true);
    }

    public void ApplyTheme(DialogTheme look)
    {
        _look = look;
        var t = look.Tokens;
        BackColor = t.Canvas;
        foreach (Control surface in (Control[])[_columns, _tabs, _choosePage, _settingsPage, _previewPage, _form, _fields, _preview, _previewTools, _foot]) surface.BackColor = t.Canvas;
        _tabs.Accent = look.Accent; _tabs.ForeColor = t.Text;
        foreach (var box in (FluentTextBox[])[_place, _from, _to, .. _numbers.Select(n => n.Box)]) { box.BackColor = t.Raised; box.ForeColor = t.Text; box.Accent = look.Accent; }
        foreach (var box in (FluentComboBox[])[_tag, _status, .. _weights.Select(w => w.Box)]) { box.BackColor = t.Raised; box.ForeColor = t.Text; box.Accent = look.Accent; }
        foreach (var (control, muted) in _texts) control.ForeColor = muted ? t.Muted : t.Text;
        foreach (var toggle in (FluentToggle[])[_marks, _guide]) { toggle.BackColor = t.Canvas; toggle.ForeColor = t.Text; toggle.Accent = look.Accent; }
        _counts.ForeColor = _position.ForeColor = t.Muted;
        _summary.ForeColor = _sentText.ForeColor = t.Text;
        _hint.ForeColor = _from.InvalidInput || _to.InvalidInput ? t.Error : t.Muted;
        _list.BackColor = t.Panel; _list.ForeColor = t.Text;
        if (_list.IsHandleCreated) ReportView.Scrollbars(_list, look.Dark);
        PanelScroll.ApplyTheme(_form, look.Dark);
        _sent.BackColor = t.Panel;
        foreach (Control inner in _sent.Controls) inner.BackColor = t.Panel;
        _canvas.ApplyTheme(look);
        ShowSettingsState();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _later.Dispose(); _tips.Dispose(); if (!_narrow) _previewPage.Dispose(); }
        base.Dispose(disposing);
    }
}
