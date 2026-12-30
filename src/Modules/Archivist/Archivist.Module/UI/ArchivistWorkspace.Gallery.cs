using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>The gallery part: the question, its result, the selection, the detail next to it and the look kept in this computer.</summary>
internal sealed partial class ArchivistWorkspace
{
    private static readonly (string Text, CatalogSort Sort)[] Sorts = [("Podle ID", CatalogSort.Id), ("Nejnovější první", CatalogSort.NewestFirst), ("Nejstarší první", CatalogSort.OldestFirst),
        ("ID sestupně", CatalogSort.IdDown), ("Název A–Z", CatalogSort.Title), ("Název Z–A", CatalogSort.TitleDown), ("Město A–Z", CatalogSort.City), ("Město Z–A", CatalogSort.CityDown),
        ("Období ▲", CatalogSort.Period), ("Období ▼", CatalogSort.PeriodDown)];

    private readonly TableLayoutPanel _tools = new() { Name = "ArchivistTools", Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 2, Margin = Padding.Empty, Padding = new(16, 0, 16, 4), Visible = false };
    private readonly TableLayoutPanel _searchRow = new() { Name = "ArchivistSearchRow", AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
    // HER-12-REVIEW-FIX (FIX-02): the selection and the way to clear it are always in the top bar of the gallery.
    private readonly FlowLayoutPanel _picked = new() { Name = "ArchivistSelectionBar", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Anchor = AnchorStyles.Right, Margin = new(8, 0, 0, 0) };
    private bool _toolsInOneRow = true;
    private readonly FlowLayoutPanel _options = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Anchor = AnchorStyles.Left, Margin = Padding.Empty };
    private readonly FluentTextBox _search = new() { Name = "ArchivistSearch", AccessibleName = "Hledat v katalogu", PlaceholderText = "Hledat v názvu, místě, poznámkách, štítcích…", Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new(0, 0, 8, 4) };
    private readonly FluentButton _filterToggle = new() { Name = "ArchivistFilterToggle", Text = "Filtry", Size = new(96, 36), Margin = new(0, 0, 8, 4) };
    private readonly FluentComboBox _sort = new() { Name = "ArchivistSort", AccessibleName = "Řazení", DropDownStyle = ComboBoxStyle.DropDownList, Width = 152, Margin = new(0, 1, 8, 3) };
    private readonly FluentSlider _size = new() { Name = "ArchivistCardSize", AccessibleName = "Velikost karet v procentech", Minimum = GalleryPreferences.SmallestCard, Maximum = GalleryPreferences.LargestCard, SmallChange = 5, LargeChange = 10, TickStyle = TickStyle.None, Size = new(112, 34), Margin = new(0, 1, 8, 4) };
    private readonly ViewSwitch _view = new() { Name = "ArchivistViewSwitch", AccessibleName = "Zobrazení katalogu", Size = new(80, 36), Margin = new(0, 0, 0, 4) };
    private readonly FilterStrip _filters = new();
    private readonly ChipBar _chips = new();
    private readonly GallerySelection _selection = new();
    private readonly GalleryView _gallery;
    private readonly TableLayoutPanel _left = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
    private readonly FlowLayoutPanel _foot = new() { Name = "ArchivistGalleryFoot", AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new(9, 4, 4, 6) };
    private readonly Label _found = new() { Name = "ArchivistFound", AutoSize = true, UseMnemonic = false, Margin = new(3, 8, 8, 0) };
    private readonly FluentButton _previous = new() { Name = "ArchivistPreviousPage", Text = "‹", AccessibleName = "Předchozí stránka", Size = new(34, 30), Margin = new(0, 2, 2, 2) };
    private readonly Label _page = new() { Name = "ArchivistPage", AutoSize = true, UseMnemonic = false, Margin = new(2, 8, 2, 0) };
    private readonly FluentButton _next = new() { Name = "ArchivistNextPage", Text = "›", AccessibleName = "Další stránka", Size = new(34, 30), Margin = new(2, 2, 10, 2) };
    private readonly FluentButton _selectAll = new() { Name = "ArchivistSelectAll", Text = "Vybrat vše", Size = new(98, 30), Margin = new(2) };
    private readonly Label _chosen = new() { Name = "ArchivistSelected", AutoSize = true, UseMnemonic = false, Margin = new(0, 10, 8, 0) };
    private readonly FluentButton _clear = new() { Name = "ArchivistClearSelection", Text = "Zrušit výběr", Size = new(118, 36), Margin = new(0, 0, 0, 4) };
    private readonly TableLayoutPanel _pane = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
    private readonly Panel _paneTools = new RecordBar { Name = "ArchivistDetailTools", Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly FluentButton _back = new() { Name = "ArchivistBack", Text = "‹ Katalog", Size = new(96, 34), Visible = false };
    private readonly System.Windows.Forms.Timer _typing = new() { Interval = 200 };
    private readonly System.Windows.Forms.Timer _remember = new() { Interval = 500 };
    private CatalogQuery _query = new();
    private CancellationTokenSource? _asking;
    private CatalogItem? _shown;
    private readonly RecordProfile _profile;
    private readonly FluentButton _earlier = new() { Name = "ProfilePrevious", Text = "‹", AccessibleName = "Předchozí záznam", Size = new(42, 34) };
    private readonly FluentButton _later = new() { Name = "ProfileNext", Text = "›", AccessibleName = "Další záznam", Size = new(42, 34) };
    private readonly FluentButton _more = new() { Name = "ProfileMore", Text = "•••", AccessibleName = "Další akce záznamu", Size = new(44, 34) };
    private readonly Label _scaleText = new() { AutoSize = true, Margin = new(0, 8, 8, 0) };
    private (string? Id, int Offset, Size Size) _anchor;
    private string? _origin;
    private bool _showFilters, _paneOpen, _settling, _narrow;

    internal GalleryView Gallery => _gallery;
    internal GallerySelection Selection => _selection;
    internal CatalogQuery Query => _query;
    internal bool Searching => _typing.Enabled || _asking != null;
    internal string FoundText => _found.Text;

    /// <summary>What the screen should show, also while the whole module is hidden.</summary>
    private bool GalleryShown => _index is { Records: > 0 } && _place == Place.Catalog;

    /// <summary>In a narrow window the form needs the place of the search, which has nothing to show next to it anyway.</summary>
    private bool ToolsShown => GalleryShown && !_paneOpen && !_editing;

    private void ShowTools()
    {
        _tools.Visible = ToolsShown;
        _filters.Visible = ToolsShown && _showFilters;
        _split.Visible = _catalog != null && _place == Place.Catalog && !FiltersOnly;
        if (ToolsShown) ShowQuery();
        else ShowNavigation();
        ArrangeTools();
    }

    private void BuildGallery()
    {
        var look = _store.Gallery;
        _query = new() { Sort = look.Sort };
        _settling = true;
        _sort.Items.AddRange([.. Sorts.Select(s => s.Text)]);
        _sort.SelectedIndex = Array.FindIndex(Sorts, s => s.Sort == look.Sort);
        _size.Value = look.CardPercent;
        _settling = false;
        _gallery.Look = look.Look;
        _gallery.Arrange(look.CardPercent, look.AsList);

        _tools.ColumnStyles.Add(new(SizeType.Percent, 100));
        _tools.ColumnStyles.Add(new(SizeType.AutoSize));
        _searchRow.ColumnStyles.Add(new(SizeType.Percent, 100));
        _searchRow.ColumnStyles.Add(new(SizeType.AutoSize));
        _options.Controls.AddRange([_filterToggle, _sort, _size, _scaleText, _view, _picked]);
        _picked.Controls.AddRange([_chosen, _clear]);
        _searchRow.Controls.Add(_search, 0, 0);
        _tools.Controls.Add(_searchRow, 0, 0); _tools.Controls.Add(_options, 1, 0);
        _tools.SizeChanged += (_, _) => ArrangeTools();
        _foot.Controls.AddRange(FootOrder);
        _left.ColumnStyles.Add(new(SizeType.Percent, 100));
        _left.RowStyles.Add(new(SizeType.Percent, 100)); _left.RowStyles.Add(new(SizeType.AutoSize));
        _gallery.Dock = DockStyle.Fill;
        _left.Controls.Add(_gallery, 0, 0); _left.Controls.Add(_foot, 0, 1);
        _split.First.Padding = new(4, 0, 0, 0);
        _split.First.Controls.Add(_left);
        _pane.ColumnStyles.Add(new(SizeType.Percent, 100));
        _pane.RowStyles.Add(new(SizeType.AutoSize));
        _pane.RowStyles.Add(new(SizeType.Percent, 100));
        _pane.Controls.Add(_paneTools, 0, 0);
        _pane.Controls.Add(_profile, 0, 1);
        _paneHost.Controls.AddRange([_editor, _pane, _imageStrip]);
        _imageStrip.Visible = false;
        _profile.Enlarge += OpenImageViewer;
        _earlier.Click += (_, _) => Browse(-1);
        _later.Click += (_, _) => Browse(1);
        _edit.Primary = true;
        _split.Second.Controls.Add(_paneHost);
        _tips.SetToolTip(_search, "Ctrl+F; Esc hledání zruší. Na velikosti písmen a diakritice nezáleží.");
        _tips.SetToolTip(_size, "Velikost karet");
        _tips.SetToolTip(_view, "Dlaždice nebo seznam. Vzhled dlaždic se volí v Nastavení.");

        _search.TextChanged += (_, _) => { if (!_settling) { _typing.Stop(); _typing.Start(); } };
        _search.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape && _search.TextLength > 0) { _search.Clear(); Typed(); }
            else if (e.KeyCode is Keys.Enter or Keys.Down) { Typed(); _gallery.Focus(); }
            else return;
            e.Handled = e.SuppressKeyPress = true;
        };
        _typing.Tick += (_, _) => Typed();
        _filterToggle.Click += (_, _) => { _showFilters = !_showFilters; ShowState(); };
        _filters.Asked += Ask; _chips.Asked += Ask;
        _chips.Emptied += () => _gallery.Focus();
        _sort.SelectedIndexChanged += (_, _) => { if (!_settling) { Remember(); Ask(_query with { Sort = Sorts[_sort.SelectedIndex].Sort }); } };
        void Resize() { if (_settling || _closingGallery || _size.Value == _gallery.Percent) return; _gallery.Arrange(_size.Value, _gallery.AsList); ShowLook(); Remember(); }
        _size.ValueChanged += (_, _) => Resize();
        // The painted slider reads its value before Windows announces a move by a key, and the change is then never raised.
        _size.KeyDown += (_, _) => BeginInvoke(Resize);
        _view.Changed += () => { if (_view.Selected == 1 != _gallery.AsList) { _gallery.Arrange(_gallery.Percent, _view.Selected == 1); ShowLook(); Remember(); } };
        _gallery.OrderAsked += order => { if (Collection == null) _sort.SelectedIndex = Array.FindIndex(Sorts, s => s.Sort == order); };
        _remember.Tick += (_, _) => SaveLook();
        _gallery.Picked += (id, toggle, range) => Pick(id, toggle, range);
        _gallery.Opened += OpenPane;
        _gallery.PreviewAsked += (id, role) => OpenImageViewer(id, role);
        _gallery.PageChanged += ShowFoot;
        _gallery.KeyDown += (_, e) =>
        {
            if (e.KeyData == (Keys.Control | Keys.A)) SelectAll();
            else if (e.KeyData == Keys.Escape && _selection.Count > 0) ClearSelection();
            else return;
            e.Handled = e.SuppressKeyPress = true;
        };
        _previous.Click += (_, _) => _gallery.GoToPage(_gallery.Page - 1);
        _next.Click += (_, _) => _gallery.GoToPage(_gallery.Page + 1);
        _selectAll.Click += (_, _) => SelectAll();
        _clear.Click += (_, _) => ClearSelection();
        _back.Click += (_, _) => ReturnToGallery();
        ShowLook();
    }

    // ---- The question ---------------------------------------------------------------------------------------------------

    private void Typed()
    {
        _typing.Stop();
        if (_search.Text.Trim() != _query.Search) Ask(_query with { Search = _search.Text.Trim() });
    }

    /// <summary>Another question of the user. The answer comes from the background; an answer to an older question is thrown away.</summary>
    internal void Ask(CatalogQuery query)
    {
        // A filter chosen before the typed text was asked takes the text along; taking everything off does not.
        if (_typing.Enabled && query.Search == _query.Search && query.Active.Count > 0) query = query with { Search = _search.Text.Trim() };
        _typing.Stop();
        if (!_paneOpen) _aside = null;
        if (_notice.Visible && _noticeText.Tag is false) ShowNotice(null); // what was said about the last operation is read by now
        _query = query;
        ShowQuery();
        _ = Answer();
    }

    private async Task Answer()
    {
        _asking?.Cancel();
        if (_index is not { } index) return;
        var asking = _asking = new CancellationTokenSource();
        var query = _query;
        try
        {
            var results = await Task.Run(() => index.Search.Run(query, asking.Token));
            if (IsDisposed || _asking != asking || !ReferenceEquals(index, _index)) return;
            ShowResults(results, page: 0);
        }
        catch (OperationCanceledException) { }
        finally { if (_asking == asking) _asking = null; asking.Dispose(); }
    }

    /// <summary>The controls say what is being asked.</summary>
    private void ShowQuery()
    {
        if (_catalog != null && _place == Place.Catalog && Collection == null) _title.Text = _query.Wanted == true ? "Hledám do sbírky" : _catalog.Name;
        _settling = true;
        if (!_typing.Enabled && _search.Text.Trim() != _query.Search) _search.Text = _query.Search;
        _sort.SelectedIndex = Array.FindIndex(Sorts, s => s.Sort == _query.Sort);
        _settling = false;
        ShowNavigation();
        _filters.Show(_query);
        _chips.Show(_index?.Search, _query, ToolsShown && Collection == null);
        ShowToggle();
    }

    /// <summary>In a narrow window the filters take the place of the gallery, so the button that leads back says how much is there.</summary>
    private bool FiltersOnly => _narrow && _showFilters && ToolsShown;

    private void ShowToggle()
    {
        int filters = _query.Active.Count(a => a.Group != "search");
        _filterToggle.Width = LogicalToDeviceUnits(FiltersOnly ? 136 : 96);
        if (FiltersOnly) { _filterToggle.Text = _filterToggle.AccessibleName = $"Zobrazit ({_selection.Results.Count:N0})"; return; }
        _filterToggle.Text = (filters > 0 ? $"Filtry ({filters})" : "Filtry") + (_showFilters ? " ▴" : " ▾");
        _filterToggle.AccessibleName = $"{(_showFilters ? "Skrýt" : "Zobrazit")} filtry, aktivní: {filters}";
    }

    private void ShowResults(IReadOnlyList<CatalogEntry> results, int? page, string? goTo = null)
    {
        var collection = Collection;
        if (_collectionId != null && collection == null)
        {
            _collectionId = null;
            _catalogResults = [];
            _catalogSelection = [];
            _catalogCurrent = null;
        }
        if (collection != null)
        {
            _catalogResults = results;
            results = collection.Members.Select(_index!.Search.Find).OfType<CatalogEntry>().ToArray();
        }
        _gallery.SetScope(_index!, collection == null && _query.Wanted == true, collection != null);
        _gallery.Order = collection == null ? _query.Sort : null;
        _selection.Show(results);
        _selection.Go(goTo);
        if (_paneOpen)
        {
            string? keep = goTo ?? _aside;
            _aside = keep != null && _index!.Search.Find(keep) != null ? keep : null;
            if (ShownEntry == null) { _paneOpen = false; _origin = null; }
        }
        else
        {
            _aside = goTo != null && _selection.IndexOf(goTo) < 0 && _index!.Search.Find(goTo) != null ? goTo : null;
        }
        _gallery.Show(collection != null ? "Kolekce je prázdná. Přidejte záznamy přes Členství." : _index!.Records == 0 ? "Katalog je zatím prázdný." : "Hledání a filtrům neodpovídá žádný záznam.\nUpravte podmínky nebo je zrušte tlačítkem Zrušit vše.", page);
        ShowFoot();
        ShowToggle();
        ShowDetail();
    }

    // ---- The selection and the detail -----------------------------------------------------------------------------------

    /// <summary>The record of the detail. Right after a save it may be one that the filters hide from the gallery.</summary>
    private CatalogEntry? ShownEntry => _index?.Search.Find(_aside ?? _selection.Current);
    internal string? ShownId => ShownEntry?.Id;
    internal bool PaneOpen => _paneOpen;
    private string? _aside;

    internal void Pick(string id, bool toggle = false, bool range = false)
    {
        // Ctrl and Shift only select. A plain pick goes to another record, so an unfinished draft has to be decided first.
        if (_editing && (toggle || range)) { string? current = _selection.Current; _selection.Pick(id, toggle, range); _selection.Go(current); _gallery.Invalidate(); ShowFoot(); return; }
        if (_editing && _editor.Draft?.Id != id) { if (DraftDirty) BeginInvoke(() => _ = PickAfterDraft(id)); else _ = PickAfterDraft(id); return; }
        _aside = null;
        _selection.Pick(id, toggle, range);
        _gallery.SelectionMoved();
        ShowFoot();
        ShowDetail();
    }

    private void SelectAll() { _selection.SelectAll(); _gallery.Invalidate(); ShowFoot(); }
    private void ClearSelection() { bool focused = _clear.Focused; _selection.Clear(); _gallery.Invalidate(); ShowFoot(); if (focused) _gallery.Focus(); }

    private void OpenPane()
    {
        if (_editing || ShownEntry == null) return;
        if (Blocked || Searching) return;
        _origin = _selection.Current;
        _anchor = _gallery.CaptureAnchor();
        _paneOpen = true;
        _thumbs?.CancelPending();
        ShowDetail();
        ShowState();
        _back.Focus();
    }

    internal void Browse(int delta)
    {
        if (Blocked || !_paneOpen) return;
        int at = _selection.IndexOf(ShownEntry?.Id);
        if (at < 0) return;
        int next = at + delta;
        if (next < 0 || next >= _selection.Results.Count) return;
        _aside = _selection.Results[next].Id;
        ShowDetail();
    }

    private void ReturnToGallery()
    {
        _paneOpen = false;
        _aside = null;
        _selection.Go(_origin);
        ShowState();
        ShowDetail();
        _gallery.Focus();
        if (_selection.IndexOf(_origin) >= 0) _gallery.Restore(_anchor);
        else _gallery.SelectionMoved();
        _origin = null;
    }

    private void ShowDetail()
    {
        if (_index == null) return;
        UpdateRecordCommands();
        ShowWishlistCommands();
        RefreshRecordImages();
        _editGeo.Visible = _printRecord.Visible = false;
        RefreshProfile();
        if (ShownEntry is { } entry)
        {
            if (ReferenceEquals(_shown, entry.Item)) return;
            _shown = entry.Item;
            _detailReport = CatalogText.Item(entry.Item, _index);
            return;
        }
        _shown = null;
        var report = new ReportText();
        report.Title(_index.Records == 0 ? "Katalog je prázdný" : "Nic nenalezeno");
        report.Text(_index.Records == 0 ? "První záznam založí tlačítko Nový záznam. Sbírku z PostcardCollectoru 1.7.0 převede Importovat v nabídce Katalog, vždy do nového katalogu."
            : $"Katalog má {CatalogText.Records(_index.Records)}, hledání a filtrům neodpovídá žádný.");
        _detailReport = report;
        _detail.Show(report);
    }

    private void RefreshProfile()
    {
        bool show = _place == Place.Catalog && _paneOpen && !_editing;
        var entry = ShownEntry;
        int at = _selection.IndexOf(entry?.Id);
        _earlier.Enabled = at > 0;
        _later.Enabled = at >= 0 && at + 1 < _selection.Results.Count;
        string? folder = _catalog != null && (show || _editing) ? _store.MediaFolder(_catalog.Name) : null;
        _profile.Present(_catalog, show ? entry : null, _index, folder, _imageService);
        ArrangeBar();
    }

    private Control[] FootOrder => [_found, _previous, _page, _next, _selectPage, _selectAll, _batch];

    private void ShowFoot()
    {
        if (_index == null) return;
        int count = _selection.Results.Count, start = _gallery.Page * GalleryView.PageSize;
        _found.Text = Collection == null && _query.Active.Count > 0 ? $"Odpovídá {count:N0} z {_index.Records:N0}" : CatalogText.Records(count);
        bool pages = _gallery.Pages > 1;
        _previous.Visible = _next.Visible = _page.Visible = pages;
        _page.Text = $"{start + 1:N0}–{start + Math.Max(0, _gallery.Count):N0}";
        _previous.Enabled = _gallery.Page > 0;
        _next.Enabled = _gallery.Page < _gallery.Pages - 1;
        _selectAll.Visible = count > 1 && _selection.Count < count;
        _selectAll.Text = $"Vybrat vše ({count:N0})";
        _selectAll.Width = TextRenderer.MeasureText(_selectAll.Text, Font).Width + LogicalToDeviceUnits(20);
        _selectPage.Visible = pages && PageIds().Any(id => !_selection.Contains(id));
        _batch.Visible = _selection.Count > 0;
        _clear.Enabled = _selection.Count > 0;
        string chosen = _selection.Count > 0 ? Scope() : "Vybráno: 0";
        bool longer = chosen.Length != _chosen.Text.Length;
        _chosen.Text = chosen;
        foreach (var button in (FluentButton[])[_previous, _next, _clear]) _look.Apply(button, _look.Tokens.Canvas);
        BarOrder.Keep(_foot, FootOrder);
        if (longer) ArrangeTools();
    }

    /// <summary>
    /// Search, options and selection in one row when there is room, the selection at its end. Otherwise the selection is
    /// next to the search and the options go to a second row.
    /// </summary>
    private void ArrangeTools()
    {
        // Hidden controls say they are not visible: only a bar that is seen can be measured.
        if (!_tools.Visible || _tools.ClientSize.Width == 0) return;
        int room = _tools.ClientSize.Width - _tools.Padding.Horizontal;
        int options = _options.Controls.Cast<Control>().Where(c => c != _picked && c.Visible).Sum(c => c.Width + c.Margin.Horizontal);
        int need = (_search.Visible ? LogicalToDeviceUnits(260) : 0) + options + _picked.PreferredSize.Width + _picked.Margin.Horizontal;
        bool one = need <= room;
        if (one == _toolsInOneRow && _picked.Parent == (one ? (Control)_options : _searchRow)) return;
        _toolsInOneRow = one;
        _tools.SuspendLayout();
        if (one) { _options.Controls.Add(_picked); _options.Controls.SetChildIndex(_picked, _options.Controls.Count - 1); }
        else _searchRow.Controls.Add(_picked, 1, 0);
        _tools.SetCellPosition(_options, one ? new(1, 0) : new(0, 1));
        _tools.ResumeLayout(true);
    }

    /// <summary>One full working page at a time. In a narrow window wrap the query controls.</summary>
    private void ArrangePanes()
    {
        bool narrow = _main.ClientSize.Width < LogicalToDeviceUnits(SinglePane), empty = _index is { Records: 0 };
        if (ShownEntry == null) _paneOpen = false;
        _split.Panels = empty || _paneOpen || _editing ? RatioSplitPanels.Second : RatioSplitPanels.First;
        _back.Visible = !empty;
        _profile.Visible = !empty;
        _paneTools.Visible = !empty;
        // The text page is only for an empty catalogue; a record has its own profile with sections (FIX-03).
        bool message = empty && !_editing;
        if (message && _detail.Parent != _paneHost)
        {
            _detail.Dock = DockStyle.Fill;
            _paneHost.Controls.Add(_detail);
        }
        _detail.Visible = message;
        if (message) _detail.BringToFront();
        _header.Visible = _catalog != null && (_place != Place.Catalog || !(_paneOpen || _editing) || _work.Busy);
        RefreshProfile();
        if (narrow == _narrow) return;
        _narrow = narrow;
        ArrangeTools();
        ShowTools();
    }

    // ---- The look -------------------------------------------------------------------------------------------------------

    private void ShowLook()
    {
        _scaleText.Text = $"{_gallery.Percent} %";
        _view.Select(_gallery.AsList ? 1 : 0, false);
        _size.Enabled = !_gallery.AsList;
    }

    private void Remember() { _remember.Stop(); _remember.Start(); }

    private bool _closingGallery;

    private void SaveLook()
    {
        _remember.Stop();
        if (_mediaWork.Busy && !_closingGallery) { Remember(); return; } // a size of the cards must not spoil a running backup of the media
        if (!_store.RememberGallery(new(_gallery.Percent, _query.Sort, _gallery.AsList, _gallery.Look)) && !_closingGallery) Remember(); // a backup or a rename has the catalogues now
    }

    private void CloseGallery()
    {
        _closingGallery = true;
        if (_remember.Enabled) SaveLook();
        _asking?.Cancel();
        _typing.Dispose();
        _remember.Dispose();
    }

    private void ThemeGallery()
    {
        var tokens = _look.Tokens;
        foreach (Control surface in (Control[])[_tools, _searchRow, _options, _picked, _left, _foot, _pane, _paneTools, _paneHost, _size]) surface.BackColor = tokens.Canvas;
        _found.ForeColor = _page.ForeColor = tokens.Muted;
        _scaleText.ForeColor = _chosen.ForeColor = tokens.Text;
        _profile.Apply(_look);
        _search.Accent = _sort.Accent = _size.Accent = _look.Accent;
        _search.BackColor = _sort.BackColor = tokens.Raised;
        _search.ForeColor = _sort.ForeColor = tokens.Text;
        foreach (var button in (FluentButton[])[_filterToggle, _previous, _next, _selectAll, _clear, _back, _earlier, _later, _more, _portfolioBack, _membership]) _look.Apply(button, tokens.Canvas);
        _view.Theme = _look; _view.BackColor = tokens.Canvas; _view.Invalidate();
        _filters.ApplyTheme(_look);
        _chips.ApplyTheme(_look);
        _gallery.ApplyTheme(_look);
        ThemeDetail();
    }
}
