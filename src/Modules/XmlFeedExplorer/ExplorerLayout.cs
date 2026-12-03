namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed record SplitLayout(int FirstPercent, bool HideFirst, bool HideSecond);
internal sealed record ColumnLayout(string Key, int Width, bool Visible);
internal sealed record WorkLayout(Dictionary<string, SplitLayout>? Panels, Dictionary<string, ColumnLayout[]>? Tables,
    int ViewerPageSize = 25, Guid? LibraryFeed = null, RadimHub.XmlFeeds.ComparisonRequest? Analysis = null,
    AnalyticsPreferences? Analytics = null, LibraryUpdateScope? UpdateScope = null, Dictionary<string, bool>? XmlTreeModes = null,
    int MappingLayoutRevision = 0, bool MappingHideMapped = false, WorkingFeed? WorkingFeed = null);

/// <summary>
/// Pracovní feed vybraný v Knihovně. Předvyplní rozsah ostatních sekcí; jejich vlastní volby zůstávají,
/// dokud uživatel pracovní feed nezmění.
/// </summary>
internal sealed record WorkingFeed(Guid Id, string Name);

// Each splitter remembers a ratio. The current client area and DPI determine the usable distance.
internal sealed class ExplorerSplit : SplitContainer
{
    private readonly int _firstMinimum, _secondMinimum, _defaultPercent;
    private SplitLayout _layout;
    private bool _fitting, _dragging, _configured;
    private bool _both = true, _second = true;
    public string Key => Name;
    public SplitLayout Preference => _layout;
    public event EventHandler? PreferenceChanged;

    public ExplorerSplit(string key, Orientation orientation, int firstMinimum, int secondMinimum, int defaultPercent)
    {
        _firstMinimum = firstMinimum;
        _secondMinimum = secondMinimum;
        _defaultPercent = defaultPercent;
        _layout = new(defaultPercent, false, false);
        Name = key;
        Size = new(720, 455);
        Panel1MinSize = Panel2MinSize = 0;
        Orientation = orientation;
        Dock = DockStyle.Fill;
        SplitterWidth = LogicalToDeviceUnits(7);
        SplitterMoving += (_, e) => _dragging = !e.Cancel;
        SplitterMoved += (_, _) => RecordPosition();
        _configured = true;
        ApplyPosition();
    }

    public void SetLayout(SplitLayout? layout)
    {
        var value = layout ?? new(_defaultPercent, false, false);
        _layout = value with { FirstPercent = Math.Clamp(value.FirstPercent, 8, 92), HideSecond = value.HideSecond && !value.HideFirst };
        ApplyPosition();
    }

    public void HidePane(int pane, bool hide)
    {
        SetLayout(pane == 1 ? _layout with { HideFirst = hide, HideSecond = false } :
            _layout with { HideSecond = hide, HideFirst = false });
        PreferenceChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RecordPosition()
    {
        if (_fitting || Panel1Collapsed || Panel2Collapsed || Available <= 0 || (!_dragging && !Focused)) return;
        _dragging = false;
        int percent = Math.Clamp((int)Math.Round(100d * SplitterDistance / Available), 8, 92);
        if (_layout.FirstPercent == percent) return;
        _layout = _layout with { FirstPercent = percent };
        PreferenceChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        ApplyPosition();
    }

    protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified)
    {
        int axis = Orientation == Orientation.Vertical ? width : height;
        if (_configured && !_fitting && axis - SplitterWidth < Panel1MinSize + Panel2MinSize)
        {
            Panel1MinSize = 0;
            Panel2MinSize = 0;
        }
        base.SetBoundsCore(x, y, width, height, specified);
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        ApplyPosition();
    }

    // Panel collapse for a different display mode leaves the saved workspace layout alone.
    public void ShowBoth(bool enabled)
    {
        if (_both == enabled) return;
        _both = enabled;
        ApplyPosition();
    }

    public void ShowSecond(bool enabled)
    {
        if (_second == enabled) return;
        _second = enabled;
        ApplyPosition();
    }

    private int Available => Math.Max(0, (Orientation == Orientation.Vertical ? ClientSize.Width : ClientSize.Height) - SplitterWidth);

    private void ApplyPosition()
    {
        if (_fitting || !_configured) return;
        _fitting = true;
        try
        {
            Panel1MinSize = Panel2MinSize = 0;
            bool hideFirst = !_both || _layout.HideFirst;
            bool hideSecond = !hideFirst && (!_second || _layout.HideSecond);
            if (!hideFirst) Panel1Collapsed = false;
            if (!hideSecond) Panel2Collapsed = false;
            if (hideFirst) Panel1Collapsed = true;
            if (hideSecond) Panel2Collapsed = true;
            int space = Available;
            if (Panel1Collapsed || Panel2Collapsed || space < 2) return;
            int first = Math.Min(LogicalToDeviceUnits(_firstMinimum), space / 2);
            int second = Math.Min(LogicalToDeviceUnits(_secondMinimum), space - first);
            // At smaller sizes reserve a fair share for both panels.
            second = Math.Min(second, space * 2 / 3);
            int target = Math.Clamp(space * _layout.FirstPercent / 100, first, space - second);
            if (SplitterDistance != target) SplitterDistance = target;
            Panel1MinSize = first;
            Panel2MinSize = second;
        }
        finally { _fitting = false; }
    }
}

internal sealed class ExplorerWorkLayout(Action changed)
{
    internal const int MappingWorkAreaPercent = 78;
    internal const string MappingResultsSplit = "MappingEditorResults";
    private readonly Dictionary<string, SplitLayout> _panels = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ColumnLayout[]> _tables = new(StringComparer.Ordinal);
    private readonly Dictionary<ExplorerSplit, Action> _splitControls = [];
    private readonly Dictionary<DataGridView, Action> _tableControls = [];
    private readonly Dictionary<string, bool> _treeModes = new(StringComparer.Ordinal);
    private readonly HashSet<XmlTreePane> _trees = [];
    private bool _applying;
    private bool _ready;
    private bool _hideMapped;
    public int ViewerPageSize { get; private set; } = 25;

    public void Load(WorkLayout? data)
    {
        _panels.Clear();
        _tables.Clear();
        _treeModes.Clear();
        foreach (var (key, panel) in data?.Panels?.Take(24) ?? [])
            if (panel is not null)
                _panels[key] = key == MappingResultsSplit && data?.MappingLayoutRevision == 0 && panel.FirstPercent < 75
                    ? panel with { FirstPercent = MappingWorkAreaPercent } : panel;
        foreach (var (key, columns) in data?.Tables?.Take(24) ?? [])
            if (columns is not null) _tables[key] = columns.Where(c => c is not null && !string.IsNullOrEmpty(c.Key)).Take(32).ToArray();
        foreach (var (key, mode) in data?.XmlTreeModes?.Take(8) ?? []) _treeModes[key] = mode;
        _hideMapped = data?.MappingHideMapped == true;
        ViewerPageSize = data?.ViewerPageSize is 5 or 10 or 15 or 20 or 25 ? data.ViewerPageSize : 25;
        ApplyAll();
        _ready = true;
    }

    public WorkLayout Snapshot() => new(new(_panels), new(_tables), ViewerPageSize, XmlTreeModes: new(_treeModes),
        MappingLayoutRevision: 1, MappingHideMapped: _hideMapped);

    public void SetViewerPageSize(int size)
    {
        if (size == ViewerPageSize) return;
        ViewerPageSize = size;
        Changed();
    }

    public void Reset()
    {
        _panels.Clear();
        _tables.Clear();
        _treeModes.Clear();
        _hideMapped = false;
        ViewerPageSize = 25;
        ApplyAll();
        Changed();
    }

    public void Bind(Control root)
    {
        if (root is XmlTreePane tree && _trees.Add(tree))
        {
            ApplyTree(tree);
            tree.ModeChanged += (_, _) =>
            {
                _treeModes[tree.Name] = tree.SampleMode;
                Changed();
            };
            if (tree.CanHideMapped)
                tree.HideMappedChanged += (_, _) =>
                {
                    if (_applying) return;
                    _hideMapped = tree.HideMapped;
                    Changed();
                };
            tree.Disposed += (_, _) => _trees.Remove(tree);
        }
        if (root is ExplorerSplit split && !_splitControls.ContainsKey(split))
        {
            void Apply() => split.SetLayout(_panels.GetValueOrDefault(split.Key));
            _splitControls.Add(split, Apply);
            split.PreferenceChanged += (_, _) =>
            {
                if (_applying) return;
                _panels[split.Key] = split.Preference;
                Changed();
            };
            split.Disposed += (_, _) => _splitControls.Remove(split);
            Apply();
        }
        if (root is DataGridView grid && grid.ColumnCount > 0 && grid.Columns.Cast<DataGridViewColumn>().All(c => c.Name.Length > 0) &&
            !_tableControls.ContainsKey(grid))
            BindTable(grid);
        foreach (Control child in root.Controls) Bind(child);
    }

    private void ApplyTree(XmlTreePane tree)
    {
        tree.SetHideMapped(_hideMapped);
        tree.SetMode(_treeModes.GetValueOrDefault(tree.Name));
    }

    private void BindTable(DataGridView grid)
    {
        bool visibility = grid.Name != "SearchResults";
        bool Required(DataGridViewColumn col) => col.Index == 0 || grid.Name == "FeedLibraryGrid" && col.Name == "feed-name";
        var defaults = Read(false);
        _tableControls.Add(grid, Apply);
        grid.Disposed += (_, _) => _tableControls.Remove(grid);
        grid.ColumnWidthChanged += (_, _) => Capture();
        grid.ColumnDisplayIndexChanged += (_, _) => Capture();
        if (visibility)
            grid.ColumnStateChanged += (_, e) => { if (e.StateChanged == DataGridViewElementStates.Visible) Capture(); };
        grid.DpiChangedAfterParent += (_, _) =>
        {
            bool applying = _applying;
            _applying = true;
            try { Apply(); }
            finally { _applying = applying; }
        };
        if (visibility)
        {
            var menu = new ContextMenuStrip();
            foreach (DataGridViewColumn col in grid.Columns) col.HeaderCell.ContextMenuStrip = menu;
            grid.Disposed += (_, _) => menu.Dispose();
            menu.Opening += (_, _) =>
            {
                foreach (var item in menu.Items.Cast<ToolStripItem>().ToArray()) item.Dispose();
                foreach (var col in grid.Columns.Cast<DataGridViewColumn>().OrderBy(c => c.DisplayIndex))
                {
                    var item = new ToolStripMenuItem(col.HeaderText) { Checked = col.Visible, Enabled = !Required(col) };
                    item.Click += (_, _) => col.Visible = !col.Visible;
                    menu.Items.Add(item);
                }
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add("Výchozí sloupce", null, (_, _) =>
                {
                    _tables.Remove(grid.Name);
                    _applying = true;
                    try { Apply(); }
                    finally { _applying = false; }
                    Changed();
                });
                ExplorerUi.ThemeMenu(menu, grid.BackgroundColor.GetBrightness() < .5f);
            };
        }
        bool wasApplying = _applying;
        _applying = true;
        try { Apply(); }
        finally { _applying = wasApplying; }

        ColumnLayout[] Read(bool normalize = true) => grid.Columns.Cast<DataGridViewColumn>().OrderBy(c => c.DisplayIndex)
            .Select(c => new ColumnLayout(c.Name, Math.Clamp(normalize?(int)Math.Round(c.Width * 96d / grid.DeviceDpi):c.Width, 36, 1100),
                c.Visible)).ToArray();

        void Capture()
        {
            if (_applying || !_ready || !grid.IsHandleCreated) return;
            var data = Read();
            if (_tables.TryGetValue(grid.Name, out var old) && old.SequenceEqual(data)) return;
            _tables[grid.Name] = data;
            Changed();
        }

        void Apply()
        {
            var saved = (_tables.GetValueOrDefault(grid.Name) ?? []).DistinctBy(c => c.Key).ToDictionary(c => c.Key);
            var order = saved.Keys.Concat(defaults.Select(c => c.Key)).Distinct().Where(grid.Columns.Contains).ToArray();
            var initial = defaults.ToDictionary(c => c.Key);
            for (int i = 0; i < order.Length; i++)
            {
                var col = grid.Columns[order[i]]!;
                var state = saved.GetValueOrDefault(col.Name) ?? initial[col.Name];
                col.DisplayIndex = i;
                col.Width = Math.Max(col.MinimumWidth, grid.LogicalToDeviceUnits(Math.Clamp(state.Width, 36, 1100)));
                if (visibility) col.Visible = Required(col) || state.Visible;
            }
        }
    }

    private void ApplyAll()
    {
        _applying = true;
        try
        {
            foreach (var tree in _trees) ApplyTree(tree);
            foreach (var apply in _splitControls.Values) apply();
            foreach (var apply in _tableControls.Values) apply();
        }
        finally { _applying = false; }
    }

    private void Changed() { if (_ready && !_applying) changed(); }
}
