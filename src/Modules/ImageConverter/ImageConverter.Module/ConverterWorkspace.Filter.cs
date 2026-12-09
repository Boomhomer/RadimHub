using System.Collections.Immutable;
using RadimHub.Controls;
using RadimHub.ImageProcessing;

namespace RadimHub.Modules.ImageConverter;

/// <summary>The processing states a view of the list can show (IC-E7, RH-075).</summary>
internal enum ItemFilter { All, Pending, Completed, Warning, Error, Unavailable }

/// <summary>The sources a batch takes: the whole list, the selected or the shown items (IC-E7).</summary>
internal enum BatchScope { All, Selected, Shown }

// IC-E7 (RH-075, K-06): search and filters are a view of the list only. They never remove, reorder or change an item, its
// result, its origin or its record in the managed store; the work list keeps the whole list and the whole selection. The
// sorted list (_sorted) is the order of the whole list; the shown rows (_visible) are its filtered part. A keystroke only
// filters the sorted list again (after a short pause), it neither sorts nor reads files.
internal sealed partial class ConverterWorkspace
{
    private static readonly string[] FilterNames = ["Všechny stavy", "Čekající", "Dokončené", "S varováním", "Chybové", "Nedostupné zdroje"];
    private static readonly string[] ScopeNames = ["Rozsah: celý seznam", "Rozsah: vybrané", "Rozsah: zobrazené"];
    private static readonly string[] ScopeShortNames = ["Celý seznam", "Vybrané", "Zobrazené"];
    private const string AllFormats = "Všechny formáty";
    private bool _arrangingScope;
    private List<ImageSourceItem> _sorted = [];
    private readonly TableLayoutPanel _filterBar = new() { Name = "ImageFilterBar", Dock = DockStyle.Top, ColumnCount = 4, RowCount = 1, Margin = Padding.Empty, Padding = new(0, 0, 0, 4) };
    private readonly FluentTextBox _search = new() { Name = "ImageSearch", Dock = DockStyle.Fill, Margin = new(0, 0, 6, 0),
        PlaceholderText = "Hledat název, cestu, formát, výstup nebo chybu", AccessibleName = "Hledat v seznamu obrázků" };
    private readonly FluentComboBox _stateFilter = new() { Name = "StateFilter", Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList,
        Margin = new(0, 0, 6, 0), AccessibleName = "Filtr podle stavu zpracování" };
    private readonly FluentComboBox _formatFilter = new() { Name = "FormatFilter", Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList,
        Margin = new(0, 0, 6, 0), AccessibleName = "Filtr podle formátu zdroje" };
    private readonly FluentButton _clearFilters = MakeButton("ClearFilters", "Zrušit filtry");
    private readonly FluentComboBox _scope = new() { Name = "BatchScope", Width = 180, DropDownStyle = ComboBoxStyle.DropDownList,
        Margin = new(0, 0, 6, 6), AccessibleName = "Rozsah dávky" };
    // The height of the buttons and the text centered: the whole row shares one top edge.
    private readonly Label _scopeInfo = new() { Name = "BatchScopeInfo", AutoSize = false, Margin = new(0, 0, 4, 6), Padding = new(0, 0, 8, 0),
        TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false, AccessibleName = "Zdroje v rozsahu dávky" };
    private readonly System.Windows.Forms.Timer _searchTimer = new() { Interval = 200 };
    private string _query = "";
    private ItemFilter _filter;
    private string? _format;
    private bool _filterRefreshing;

    internal bool FilterActive => _query.Length > 0 || _filter != ItemFilter.All || _format is not null;
    internal BatchScope Scope => (BatchScope)Math.Max(0, _scope.SelectedIndex);
    internal IReadOnlyList<ImageSourceItem> SortedItems => _sorted;
    internal string ScopeText => _scopeInfo.Text;

    private void InitializeFilter()
    {
        _filterBar.ColumnStyles.Add(new(SizeType.Percent, 100));
        _filterBar.ColumnStyles.Add(new(SizeType.Absolute, 146));
        _filterBar.ColumnStyles.Add(new(SizeType.Absolute, 156));
        _filterBar.ColumnStyles.Add(new(SizeType.AutoSize));
        _filterBar.RowStyles.Add(new(SizeType.Percent, 100));
        _filterBar.Height = ControlTokens.Height + 6;
        _clearFilters.Margin = Padding.Empty; _clearFilters.Dock = DockStyle.Fill; _clearFilters.AutoSize = false; _clearFilters.Width = 104;
        _filterBar.Controls.Add(_search, 0, 0); _filterBar.Controls.Add(_stateFilter, 1, 0);
        _filterBar.Controls.Add(_formatFilter, 2, 0); _filterBar.Controls.Add(_clearFilters, 3, 0);
        _stateFilter.Items.AddRange(FilterNames); _stateFilter.SelectedIndex = 0;
        _formatFilter.Items.Add(AllFormats); _formatFilter.SelectedIndex = 0;
        _scope.Items.AddRange(ScopeNames); _scope.SelectedIndex = 0;
        _tips.SetToolTip(_search, "Hledá v názvu, cestě, příponě a formátu zdroje, ve skutečném výstupu a ve stavu nebo chybě (Ctrl+F, Esc vymaže).");
        _tips.SetToolTip(_stateFilter, "Zobrazí jen položky v daném stavu. Skryté položky zůstávají v seznamu i v pracovním seznamu.");
        _tips.SetToolTip(_clearFilters, "Zobrazí znovu celý seznam; výběr i řazení zůstanou.");
        _search.TextChanged += (_, _) => { if (!_filterRefreshing) { _searchTimer.Stop(); _searchTimer.Start(); } };
        _search.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape && _search.TextLength > 0) { _search.Clear(); ApplySearchNow(); e.Handled = e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Enter) { ApplySearchNow(); e.Handled = e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Down && _visible.Count > 0) { _list.Focus(); e.Handled = e.SuppressKeyPress = true; }
        };
        _searchTimer.Tick += (_, _) => ApplySearchNow();
        _stateFilter.SelectedIndexChanged += (_, _) =>
        {
            if (_filterRefreshing) return;
            _filter = (ItemFilter)Math.Max(0, _stateFilter.SelectedIndex); ApplyFilter();
        };
        _formatFilter.SelectedIndexChanged += (_, _) =>
        {
            if (_filterRefreshing) return;
            _format = _formatFilter.SelectedIndex <= 0 ? null : _formatFilter.SelectedItem as string; ApplyFilter();
        };
        _clearFilters.Click += (_, _) => ClearFilters();
        _scope.SelectedIndexChanged += (_, _) => { if (!_arrangingScope) { UpdateScopeInfo(); UpdateActions(); } };
        if (_scope.Parent is { } bar) bar.Resize += (_, _) => ArrangeScope();
    }

    private void ApplySearchNow()
    {
        _searchTimer.Stop();
        string query = _search.Text.Trim();
        if (query == _query) return;
        _query = query; ApplyFilter();
    }

    /// <summary>
    /// IC-E7.1 (E7-R01): applies a search typed but still waiting for its pause, so the text, the applied filter, the
    /// shown rows and the selection agree before an action reads them. True when that changed the shown rows.
    /// </summary>
    private bool CommitPendingSearch()
    {
        if (_search.Text.Trim() == _query) { _searchTimer.Stop(); return false; }
        var before = _shownPaths;
        ApplySearchNow();
        return !_shownPaths.SetEquals(before);
    }

    /// <summary>
    /// Commits a pending search before an action over the shown rows. When it changed them, the action stops with the
    /// reason: it never acts on rows the user has not seen yet. True when the action must stop.
    /// </summary>
    private bool PendingViewChanged(string outcome)
    {
        if (!CommitPendingSearch()) return false;
        SetStatus($"Hledání se právě uplatnilo a změnilo zobrazené položky, {outcome}. Zkontrolujte seznam a akci zopakujte.");
        return true;
    }

    /// <summary>Sets the search text and filters at once (a test or a keyboard command does not wait for the pause).</summary>
    internal void SetSearch(string text) { _search.Text = text; ApplySearchNow(); }
    internal void SetStateFilter(ItemFilter filter) => _stateFilter.SelectedIndex = (int)filter;
    internal void SetFormatFilter(string? format) => _formatFilter.SelectedIndex = format is null ? 0 : Math.Max(0, _formatFilter.Items.IndexOf(format));
    internal void SetScope(BatchScope scope) => _scope.SelectedIndex = (int)scope;
    internal IReadOnlyList<string> FormatChoices => _formatFilter.Items.Cast<string>().Skip(1).ToArray();

    /// <summary>Shows the whole list again; the selection, the sorting and the batch scope stay.</summary>
    internal void ClearFilters()
    {
        _filterRefreshing = true;
        try { _search.Clear(); _stateFilter.SelectedIndex = 0; _formatFilter.SelectedIndex = 0; }
        finally { _filterRefreshing = false; }
        _searchTimer.Stop(); _query = ""; _filter = ItemFilter.All; _format = null;
        ApplyFilter();
    }

    /// <summary>Filters the sorted list again after a change of the search or a filter; nothing in the list changes.</summary>
    private void ApplyFilter()
    {
        if (_stopping) return;
        SaveSelection();
        ShowRows();
        SelectPreview(); UpdateSummary(); UpdateActions(); _list.Invalidate();
    }

    /// <summary>The shown part of <see cref="_sorted"/> into the list, keeping the selection, focus and top row by identity.</summary>
    private void ShowRows()
    {
        string? top = _list.IsHandleCreated && _list.TopItem?.Index is int t && t < _visible.Count ? _visible[t].Path : null;
        string? focused = _list.IsHandleCreated && _list.FocusedItem?.Index is int f && f < _visible.Count ? _visible[f].Path : null;
        var visible = FilterActive ? _sorted.Where(Matches).ToList() : _sorted.ToList();
        _refreshing = true; _list.BeginUpdate();
        try
        {
            _list.SelectedIndices.Clear(); _visible = visible; _list.VirtualListSize = visible.Count;
            _shownPaths = visible.Select(i => i.Path).ToHashSet(StringComparer.Ordinal);
            for (int i = 0; i < visible.Count; i++)
            {
                if (_selectedPaths.Contains(visible[i].Path)) _list.SelectedIndices.Add(i);
                if (visible[i].Path == focused) _list.Items[i].Focused = true;
            }
            int scroll = top is null ? -1 : visible.FindIndex(i => i.Path == top);
            if (scroll >= 0) _list.TopItem = _list.Items[scroll];
        }
        finally { _list.EndUpdate(); _refreshing = false; }
        _clearFilters.Enabled = FilterActive;
        _list.AccessibleDescription = FilterActive ? $"Zobrazeno {visible.Count:N0} z {_items.Count:N0} položek podle hledání a filtrů." : null;
    }

    /// <summary>Whether an item passes the search and both filters; reads only the facts already in memory.</summary>
    private bool Matches(ImageSourceItem item)
    {
        if (_format is not null && !string.Equals(FormatText(item), _format, StringComparison.Ordinal)) return false;
        if (_filter != ItemFilter.All && !Category(item, _filter)) return false;
        if (_query.Length == 0) return true;
        string name = Path.GetFileName(item.Path);
        return item.Path.Contains(_query, StringComparison.CurrentCultureIgnoreCase)
            || FormatText(item).Contains(_query, StringComparison.CurrentCultureIgnoreCase)
            || OutputPath(item.Path) is { Length: > 0 } output && output.Contains(_query, StringComparison.CurrentCultureIgnoreCase)
            || StateText(item).Contains(_query, StringComparison.CurrentCultureIgnoreCase)
            || name.Contains(_query, StringComparison.CurrentCultureIgnoreCase)
            || Origin(item.Path) is { } origin && origin.Contains(_query, StringComparison.CurrentCultureIgnoreCase);
    }

    private static string FormatText(ImageSourceItem item) =>
        item.Image?.Format.ToString().ToUpperInvariant() ?? Path.GetExtension(item.Path).TrimStart('.').ToUpperInvariant();

    /// <summary>
    /// The state of an item by the result model: a current result of this session first, then the kept result of earlier
    /// work. An interrupted or not yet processed source is pending; an unavailable source is also an error.
    /// </summary>
    private bool Category(ImageSourceItem item, ItemFilter filter)
    {
        bool error = HasError(item);
        return filter switch
        {
            ItemFilter.Error => error,
            ItemFilter.Unavailable => Unavailable(item.Path),
            ItemFilter.Pending => !error && Finished(item) is null,
            ItemFilter.Completed => !error && Finished(item) == false,
            ItemFilter.Warning => !error && Finished(item) == true,
            _ => true,
        };
    }

    /// <summary>Null without a final result; otherwise whether the result has a warning (skipped, canceled, target missed).</summary>
    private bool? Finished(ImageSourceItem item)
    {
        if (_outcomes.TryGetValue(item.Path, out var row)) return row.Result.State switch
        {
            BatchItemState.Completed => row.Result.Image is { } image && (image.TargetSize is { Met: false } || !image.Warnings.IsDefaultOrEmpty),
            BatchItemState.Skipped or BatchItemState.Canceled => true,
            _ => null,
        };
        if (_history.TryGetValue(item.Path, out var earlier) && !earlier.Interrupted) return earlier.State switch
        {
            BatchItemState.Completed => earlier.TargetMet == false || HistoryStale(item, earlier),
            BatchItemState.Skipped or BatchItemState.Canceled => true,
            _ => null,
        };
        return null;
    }

    /// <summary>The formats of the list for the format filter; a chosen format that is gone stays until it is changed.</summary>
    private void UpdateFormatChoices()
    {
        var formats = _items.Select(FormatText).Where(f => f.Length > 0).Append(_format).OfType<string>()
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        if (formats.SequenceEqual(_formatFilter.Items.Cast<string>().Skip(1))) return;
        _filterRefreshing = true;
        try
        {
            _formatFilter.BeginUpdate();
            _formatFilter.Items.Clear(); _formatFilter.Items.Add(AllFormats); _formatFilter.Items.AddRange(formats);
            _formatFilter.SelectedIndex = _format is null ? 0 : _formatFilter.Items.IndexOf(_format);
            _formatFilter.EndUpdate();
        }
        finally { _filterRefreshing = false; }
    }

    /// <summary>The selected items in the current view: selection actions act on these only.</summary>
    private List<ImageSourceItem> SelectedShown() => _visible.Where(i => _selectedPaths.Contains(i.Path)).ToList();
    private int HiddenSelected => _selectedPaths.Count - _visible.Count(i => _selectedPaths.Contains(i.Path));

    private static bool Eligible(ImageSourceItem item, Func<string, bool> unavailable) => item.Error is null && item.Image is not null && !unavailable(item.Path);

    /// <summary>
    /// The candidate sources of the chosen scope, in list order. The whole list includes items hidden by a filter; the
    /// selected scope takes only the selected items that are shown. An empty scope stays empty, it never becomes the list.
    /// </summary>
    private IEnumerable<ImageSourceItem> ScopeItems(BatchScope scope) => scope switch
    {
        BatchScope.Selected => _items.Where(i => _selectedPaths.Contains(i.Path) && _shownPaths.Contains(i.Path)),
        BatchScope.Shown => _items.Where(i => _shownPaths.Contains(i.Path)),
        _ => _items,
    };
    private HashSet<string> _shownPaths = new(StringComparer.Ordinal);

    private int ScopeEligible() => ScopeItems(Scope).Count(i => Eligible(i, Unavailable));

    private void UpdateScopeInfo()
    {
        int eligible = ScopeEligible();
        string scope = Scope switch
        {
            BatchScope.Selected => "vybrané zobrazené položky",
            BatchScope.Shown => "všechny zobrazené položky",
            _ => FilterActive ? "celý seznam včetně položek skrytých filtrem" : "celý seznam",
        };
        // Short beside the start button (the combo names the scope); the full wording is in the description and tooltip.
        _scopeInfo.Text = eligible == 0 ? "Žádný platný obrázek" : $"{eligible:N0} ke konverzi" + (Scope == BatchScope.All && FilterActive ? " vč. skrytých" : "");
        string full = eligible == 0 ? $"Rozsah ({scope}) neobsahuje žádný platný obrázek; dávka se nespustí."
            : $"Dávka zpracuje {eligible:N0} platných obrázků: {scope}.";
        _scopeInfo.Size = new(TextRenderer.MeasureText(_scopeInfo.Text, _scopeInfo.Font).Width + _scopeInfo.Padding.Horizontal + 2, _startBatch.Height);
        _scopeInfo.AccessibleDescription = full;
        _tips.SetToolTip(_scopeInfo, full + " Při spuštění se rozsah zafixuje; pozdější změna filtru ani výběru běžící dávku neovlivní.");
        _scope.AccessibleDescription = full;
        _tips.SetToolTip(_scope, "Které zdroje dávka a kontrola plánu zpracují. " + full);
        ArrangeScope();
    }

    /// <summary>
    /// Fits the scope into the row of actions: the full names with the number of sources when there is room, then the
    /// short names, then without the number (it stays in the tooltip and the accessible description of the scope).
    /// </summary>
    private void ArrangeScope()
    {
        if (_arrangingScope || _scope.Parent is not { } bar || bar.ClientSize.Width <= 0) return;
        _arrangingScope = true;
        try
        {
            int Fit(string[] names) => names.Max(n => TextRenderer.MeasureText(n, _scope.Font).Width) + (int)Math.Ceiling(52 * LayoutScale);
            int others = bar.Controls.Cast<Control>().Where(c => c.Visible && c != _scope && c != _scopeInfo).Sum(c => c.Width + c.Margin.Horizontal);
            int available = bar.ClientSize.Width - bar.Padding.Horizontal - others - _scope.Margin.Horizontal;
            int full = Fit(ScopeNames), compact = Fit(ScopeShortNames), info = _scopeInfo.Width + _scopeInfo.Margin.Horizontal;
            (bool Full, bool Info) choice = full + info <= available ? (true, true) : compact + info <= available ? (false, true)
                : full <= available ? (true, false) : (false, false);
            var names = choice.Full ? ScopeNames : ScopeShortNames;
            if (!names.SequenceEqual(_scope.Items.Cast<string>()))
            {
                int index = _scope.SelectedIndex;
                _scope.BeginUpdate(); _scope.Items.Clear(); _scope.Items.AddRange(names); _scope.SelectedIndex = index; _scope.EndUpdate();
            }
            _scope.Width = choice.Full ? full : compact;
            if (_scopeInfo.Visible != choice.Info) _scopeInfo.Visible = choice.Info;
        }
        finally { _arrangingScope = false; }
    }

    private string ScopeEmptyText => Scope switch
    {
        BatchScope.Selected => "Rozsah „Vybrané“ neobsahuje žádný platný zobrazený obrázek. Vyberte položky v seznamu, nebo změňte rozsah; dávka se nespustí.",
        BatchScope.Shown => "Rozsah „Zobrazené“ neobsahuje žádný platný obrázek. Upravte hledání nebo filtry, nebo změňte rozsah; dávka se nespustí.",
        _ => "Seznam neobsahuje platné připravené obrázky.",
    };

    private string SummaryCounts()
    {
        int hidden = HiddenSelected;
        string selected = $"{_selectedPaths.Count:N0} vybráno" + (hidden > 0 ? $" ({hidden:N0} skryto filtrem, akce je nezahrnou)" : "");
        return FilterActive
            ? $"{_items.Count:N0} obrázků  ·  zobrazeno {_visible.Count:N0}  ·  {selected}"
            : $"{_items.Count:N0} obrázků  ·  {selected}";
    }

    private void DisposeFilter() { _searchTimer.Dispose(); }
}
