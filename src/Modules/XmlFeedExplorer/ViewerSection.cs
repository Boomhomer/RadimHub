using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed partial class ViewerSection : ExplorerSectionView
{
    private sealed record Candidate(PathStatistics Stats, string Label)
    {
        public override string ToString() => Label;
    }
    private sealed record Statistic(Guid Id, string Group, string Metric, string Value);

    private readonly ExplorerOperations _operations;
    private readonly CancellationToken _lifetime;
    private readonly ExplorerSplit _split = new("ViewerSplit", Orientation.Vertical, 150, 270, 28);
    private readonly FluentButton _toggleTree = ExplorerUi.Button("Skrýt strom", "ViewerToggleTree", 122);
    private readonly FluentComboBox _pageSize = ViewerChoice("ViewerPageSize", "Počet záznamů na stránku");
    private readonly TreeView _tree = new() { Dock = DockStyle.Fill, Name = "ViewerStructure", AccessibleName = "Struktura XML", HideSelection = false, ShowNodeToolTips = true };
    private readonly TreeView _detail = new() { Dock = DockStyle.Fill, Name = "ViewerDetail", AccessibleName = "Obsah záznamu", HideSelection = false };
    private readonly FluentTabControl _tabs = new() { Dock = DockStyle.Fill, Name = "ViewerTabs", AccessibleName = "Zobrazení dokumentu" };
    private readonly FluentComboBox _candidates = ViewerChoice("ViewerRecordPath", "Cesta k záznamu");
    private readonly DataGridView _table = new()
    {
        Name = "ViewerTable", AccessibleName = "Tabulka XML", Dock = DockStyle.Fill, VirtualMode = true, ReadOnly = true,
        AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, EnableHeadersVisualStyles = false,
        RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.CellSelect, ClipboardCopyMode = DataGridViewClipboardCopyMode.Disable
    };
    private readonly FluentTextBox _ordinal = ExplorerUi.TextBox("ViewerOrdinal", maxLength: 15);
    private readonly FluentTextBox _path = ExplorerUi.TextBox("ViewerSelectedPath");
    private readonly FluentTextBox _detailValue = ExplorerUi.TextBox("ViewerDetailValue", height: 84);
    private readonly FluentTextBox _detailPath = ExplorerUi.TextBox("ViewerDetailPath");
    private readonly FluentButton _cancel = ExplorerUi.Button("Zrušit", "ViewerCancel", 80);
    private readonly FluentButton _closeDocument = ExplorerUi.Button("Zavřít dokument", "ViewerCloseDocument", 138);
    private readonly FluentButton _snapshot = ExplorerUi.Button("Snapshot…", "ViewerOpenSnapshot", 100);
    private readonly FluentButton _register = ExplorerUi.Button("Do knihovny…", "ViewerRegisterSource", 114);
    private readonly FluentButton _fields = ExplorerUi.Button("Sloupce…", "ViewerColumns", 100);
    private readonly FluentButton _first = ExplorerUi.Button("První", "ViewerFirst", 56);
    private readonly FluentButton _previous = ExplorerUi.Button("Předchozí", "ViewerPrevious", 87);
    private readonly FluentButton _next = ExplorerUi.Button("Další", "ViewerNext", 57);
    private readonly FluentButton _last = ExplorerUi.Button("Poslední", "ViewerLast", 77);
    private readonly FluentButton _jump = ExplorerUi.Button("Přejít", "ViewerJump", 59);
    private readonly Label _document = ExplorerUi.Label("Otevřete soubor, zdroj nebo snapshot.");
    private readonly Label _status = ExplorerUi.Label("");
    private readonly Label _pageLabel = ExplorerUi.Label("");
    private readonly Label _detailLabel = ExplorerUi.Label("");
    private readonly Label _xmlLabel = ExplorerUi.Label("");
    private readonly FluentComboBox _xmlMode = ViewerChoice("ViewerXmlMode", "Obsah XML náhledu");
    private readonly ViewerXmlText _xml = new();
    private readonly ExplorerGrid<Statistic> _statistics = new("ViewerStatistics", "Statistiky struktury XML", row => row.Id,
        [new("Oblast", 139, row => row.Group), new("Ukazatel", 236, row => row.Metric), new("Hodnota", 400, row => row.Value)]);
    private readonly System.Windows.Forms.Timer _poll = new() { Interval = 220 };
    private readonly Dictionary<string, PathStatistics> _stats = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PathStatistics[]> _children = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _displayPaths = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _aliases = new(StringComparer.Ordinal);
    private ViewerDocument? _current;
    private PathStatistics? _record, _selectedPath;
    private PathStatistics[] _availableFields = [], _columns = [];
    private ViewerFragment[] _page = [];
    private Dictionary<string, ViewerCell>[] _cells = [];
    private ViewerFragment? _inspection;
    private long? _selectedRecord;
    private long _firstRow = 1, _generation, _pageVersion;
    private bool _dark, _settingPath, _presenting, _stopping, _choosingSnapshot;
    private Task _opening = Task.CompletedTask, _reading = Task.CompletedTask;
    private Task _exportWork=Task.CompletedTask;
    private CancellationTokenSource? _openCancel, _readCancel;
    private WorkerProgress? _workerProgress;
    private AcquisitionProgress? _transferProgress;
    internal event EventHandler? PageSizeChanged;
    internal int RowsPerPage { get; private set; } = ViewerDocument.PageSize;

    public ViewerSection(ExplorerOperations operations, CancellationToken lifetime, Func<Control, SourceDraft, Task<bool>> register)
        : base("Prohlížeč XML", "Struktura dokumentu, záznamy a XML zdroj.", fill: true)
    {
        _operations = operations;
        _lifetime = lifetime;
        var tools = ExplorerUi.Actions();
        var file = ExplorerUi.Button("Soubor…", "ViewerOpenFile", 92, primary: true);
        var source = ExplorerUi.Button("URL / zdroj…", "ViewerOpenSource", 116);
        tools.Controls.AddRange([file, source, _snapshot, _register, _toggleTree, _cancel, _closeDocument]);
        _register.Visible = false;
        _register.Click += async (_, _) =>
        {
            if (_registration is not {} draft) return;
            long generation = _generation;
            _register.Enabled = false;
            try
            {
                if (await register(this, draft) && generation == _generation && !_stopping)
                {
                    _registration = null;
                    _register.Visible = false;
                    _status.Text = "Zdroj je registrovaný v Knihovně.";
                }
            }
            finally { if (!IsDisposed && !_stopping) _register.Enabled = true; }
        };
        MappingPresentation.Action(tools,"Exportovat…","ViewerExport",110,()=>{if(_exportWork.IsCompleted)_exportWork=ExportDocument();});
        file.Click += (_, _) =>
        {
            using var picker = new OpenFileDialog { Filter = "XML a archivy|*.xml;*.zip;*.gz;*.gzip|Všechny soubory|*.*" };
            if (picker.ShowDialog(this) == DialogResult.OK) OpenFile(picker.FileName);
        };
        source.Click += (_, _) =>
        {
            if (SourceEditor.Show(this, null, _dark, SourceKind.Http) is { } draft) OpenSource(draft.Source, draft.Secret);
        };
        _snapshot.Click += async (_, _) => await ChooseSnapshot();
        _closeDocument.Click += async (_, _) => await CloseDocument();
        _toggleTree.Click += (_, _) =>
        {
            _split.HidePane(1, !_split.Preference.HideFirst);
            RefreshLayout();
        };
        _cancel.Click += (_, _) =>
        {
            _openCancel?.Cancel();
            _readCancel?.Cancel();
            _xmlCancel?.Cancel();
            _sampleCancel?.Cancel();
        };

        var structure = ConfigureStructure();
        structure.Padding = new(0, 0, 4, 0);
        _path.ReadOnly = true;
        _path.Dock = DockStyle.Top;
        _path.AccessibleName = "Úplná cesta vybraného uzlu";
        _tree.BeforeExpand += (_, e) => ExpandStructure(e.Node);
        _tree.AfterSelect += (_, e) => SelectPath(e.Node?.Tag as PathStatistics);
        _tree.NodeMouseClick += (_, e) => { if (e.Button == MouseButtons.Right) _tree.SelectedNode = e.Node; };
        _tree.ContextMenuStrip = MakeStructureMenu();
        _tree.KeyDown += (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.C && _tree.SelectedNode?.Tag is PathStatistics value)
            { e.SuppressKeyPress = true; Copy(FullPath(value.Path)); }
        };
        _split.Panel1.Controls.Add(structure);
        _split.Panel2.Controls.Add(_tabs);
        _tabs.TabPages.AddRange([ConfigureTable(), ConfigureDetail(), ConfigureXml(), ConfigureStatistics()]);
        _tabs.SelectedIndexChanged += (_, _) => RenderActive();
        _document.Name = "ViewerDocument";
        _status.Name = "ViewerStatus";
        _detailLabel.Name = "ViewerDetailLabel";
        Append(tools);
        Append(_document);
        Append(_split, fill: true);
        Append(_status);
        Content.SizeChanged += (_, _) =>
            _document.MaximumSize = _status.MaximumSize = new(Math.Max(120, Content.Width - 10), 0);
        foreach (Control control in new Control[] { this, _table, _tree, _detail, _xml, _statistics })
        {
            control.AllowDrop = true;
            control.DragEnter += (_, e) =>
            {
                e.Effect = e.Data?.GetData(DataFormats.FileDrop) is string[] { Length: 1 } && !_stopping
                    ? DragDropEffects.Copy : DragDropEffects.None;
            };
            control.DragDrop += (_, e) => { if (e.Data?.GetData(DataFormats.FileDrop) is string[] { Length: 1 } files) OpenFile(files[0]); };
        }
        _poll.Tick += (_, _) =>
        {
            if (_openCancel is not null) ShowProgress();
            _snapshot.Enabled = _operations.Scheduler is not null && !_choosingSnapshot;
        };
        VisibleChanged += (_, _) => { if (!_stopping) _poll.Enabled = Visible; };
        EnableNavigation();
    }

    private static FluentComboBox ViewerChoice(string name, string description)
    {
        var choice = ExplorerUi.Choice(name, description);
        choice.Dock = DockStyle.Top;
        return choice;
    }

    private TabPage ConfigureTable()
    {
        var selection = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true, Margin = Padding.Empty };
        selection.ColumnStyles.Add(new(SizeType.Percent, 100));
        selection.ColumnStyles.Add(new(SizeType.AutoSize));
        selection.Controls.Add(_candidates, 0, 0);
        selection.Controls.Add(_fields, 1, 0);
        _candidates.SelectedIndexChanged += (_, _) =>
        {
            if (!_settingPath && _candidates.SelectedItem is Candidate candidate) SetRecord(candidate.Stats);
        };
        _fields.Click += (_, _) => ChooseFields();

        var paging = ExplorerUi.Actions();
        _ordinal.Width = 90;
        _ordinal.AccessibleName = "Pořadové číslo záznamu";
        _ordinal.Margin = new(0, 0, 6, 4);
        _pageSize.Dock = DockStyle.None;
        _pageSize.Width = 92;
        _pageSize.Items.AddRange([5, 10, 15, 20, ViewerDocument.PageSize]);
        _pageSize.SelectedItem = RowsPerPage;
        _pageSize.SelectedIndexChanged += (_, _) =>
        {
            if (_pageSize.SelectedItem is int value && value != RowsPerPage) SetPageSize(value);
        };
        paging.Controls.AddRange([_first, _previous, _next, _last, _ordinal, _jump, ExplorerUi.Label("Na stránku"), _pageSize, _pageLabel]);
        _first.Click += (_, _) => GoToRecord(1);
        _previous.Click += (_, _) => ReadPage(Math.Max(1, _firstRow - RowsPerPage));
        _next.Click += (_, _) => ReadPage(_firstRow + RowsPerPage);
        _last.Click += (_, _) =>
        {
            if (_record is not null) GoToRecord(_record.Occurrences);
        };
        _jump.Click += (_, _) => Jump();
        _ordinal.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Jump(); } };

        _table.RowTemplate.Height = 28;
        _table.ColumnHeadersHeight = 32;
        _table.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None;
        _table.CellValueNeeded += (_, e) =>
        {
            if (e.RowIndex < 0 || e.RowIndex >= _page.Length) return;
            if (e.ColumnIndex == 0) e.Value = _page[e.RowIndex].Ordinal;
            else if (e.ColumnIndex <= _columns.Length)
                e.Value = Cell(e.RowIndex, e.ColumnIndex, compact: true);
        };
        _table.CellEnter += (_, e) =>
        {
            if (_presenting || e.RowIndex < 0 || e.RowIndex >= _page.Length) return;
            ShowRecord(e.RowIndex);
        };
        _table.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0 && e.RowIndex < _page.Length) _tabs.SelectedIndex = 1; };
        _table.KeyDown += (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.C) { e.SuppressKeyPress = true; CopyCells(); }
            if (e.KeyCode == Keys.Enter && _inspection is not null) { e.SuppressKeyPress = true; _tabs.SelectedIndex = 1; }
        };
        _table.CellMouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Right && e.RowIndex >= 0 && e.ColumnIndex >= 0 && !_table[e.ColumnIndex, e.RowIndex].Selected)
                _table.CurrentCell = _table[e.ColumnIndex, e.RowIndex];
        };
        _table.ContextMenuStrip = new();
        _table.ContextMenuStrip.Items.Add("Kopírovat výběr", null, (_, _) => CopyCells());
        _table.ContextMenuStrip.Items.Add("Zobrazit detail", null, (_, _) => _tabs.SelectedIndex = 1);
        return ExplorerUi.Tab("Tabulka", ExplorerUi.Rows((ExplorerUi.Label("Cesta k záznamům"), false),
            (selection, false), (_table, true), (paging, false)));
    }

    private TabPage ConfigureDetail()
    {
        _detailValue.ReadOnly = true;
        _detailValue.Dock = DockStyle.Top;
        _detailValue.AccessibleName = "Původní textová hodnota";
        _detailPath.ReadOnly = true;
        _detailPath.Dock = DockStyle.Top;
        _detailPath.AccessibleName = "Úplná cesta v detailu";
        _detail.AfterSelect += (_, e) =>
        {
            var value = e.Node?.Tag as ViewerValue;
            _detailValue.Text = value is null ? "" : ViewerPresentation.Completeness(value) + (value.Text ?? "");
            _detailPath.Text = value is null ? "" : FullPath(value.Path);
        };
        _detail.NodeMouseClick += (_, e) => { if (e.Button == MouseButtons.Right) _detail.SelectedNode = e.Node; };
        _detail.ContextMenuStrip = new();
        _detail.ContextMenuStrip.Items.Add("Kopírovat hodnotu", null, (_, _) => Copy(_detailValue.Text));
        _detail.KeyDown += (_, e) => { if (e.Control && e.KeyCode == Keys.C) { e.SuppressKeyPress = true; Copy(_detailValue.Text); } };
        _detail.ContextMenuStrip.Items.Add("Kopírovat cestu", null, (_, _) =>
        {
            if (_detail.SelectedNode?.Tag is ViewerValue value) Copy(FullPath(value.Path));
        });
        return ExplorerUi.Tab("Detail", ExplorerUi.Rows((_detailLabel, false), (_detailPath, false), (_detail, true), (_detailValue, false)));
    }

    private TabPage ConfigureXml()
    {
        var controls = ExplorerUi.Actions();
        _xmlLabel.Name = "ViewerXmlSummary";
        _xmlMode.Dock = DockStyle.None;
        _xmlMode.Width = 218;
        _xmlMode.Items.AddRange(["Rekonstruované záznamy", "Původní zdrojový text"]);
        _xmlMode.SelectedIndex = 0;
        var wrap = new FluentCheckBox { Text = "Zalamovat řádky", AutoSize = true, Margin = new(6, 7, 14, 4) };
        var copy = ExplorerUi.Button("Kopírovat XML", "ViewerCopyXml", 114);
        _xmlCount.Items.AddRange([1, 5, 10, 25, 50, 100]);
        _xmlCount.SelectedIndex = 0;
        _xmlCount.Dock = DockStyle.None;
        _xmlCount.Width = 86;
        controls.Controls.AddRange([_xmlMode, _xmlCount, _xmlPrevious, _xmlNext, wrap, copy]);
        _xmlMode.SelectedIndexChanged += (_, _) => RenderXml();
        _xmlCount.SelectedIndexChanged += (_, _) => { ResetXmlPage(); RenderXml(); };
        _xmlPrevious.Click += (_, _) =>
        {
            if (_xmlBack.Count == 0) return;
            _xmlFirst = _xmlBack[^1];
            _xmlBack.RemoveAt(_xmlBack.Count - 1);
            RenderXml();
        };
        _xmlNext.Click += (_, _) =>
        {
            if (_xmlNextOrdinal is not long next) return;
            if (_xmlBack.Count == 64) _xmlBack.RemoveAt(0);
            _xmlBack.Add(_xmlFirst ?? 1);
            _xmlFirst = next;
            RenderXml();
        };
        wrap.CheckedChanged += (_, _) => _xml.SetWrap(wrap.Checked);
        copy.Click += (_, _) => Copy(_xml.CopyText);
        _xml.CopyRequested += (_, _) => Copy(_xml.CopyText);
        return ExplorerUi.Tab("XML", ExplorerUi.Rows((controls, false), (_xmlLabel, false), (_xml, true)));
    }

    private TabPage ConfigureStatistics()
    {
        _statistics.MultiSelect = false;
        _statistics.Columns[2].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        _statistics.CellToolTipTextNeeded += (_, e) =>
        {
            if (e.RowIndex >= 0 && _statistics.TryItemAt(e.RowIndex, out var stat)) e.ToolTipText = stat.Value;
        };
        return ExplorerUi.Tab("Statistiky", _statistics);
    }

    internal void RefreshLayout() => _toggleTree.Text = _split.Preference.HideFirst ? "Zobrazit strom" : "Skrýt strom";

    internal void SetPageSize(int size)
    {
        if (size == RowsPerPage || !_pageSize.Items.Contains(size)) return;
        RowsPerPage = size;
        _pageSize.SelectedItem = size;
        long selected = _selectedRecord ?? Math.Max(1, _firstRow);
        ReadPage((selected - 1) / size * size + 1, selected);
        PageSizeChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override bool ProcessCmdKey(ref Message message, Keys key)
    {
        if (key == Keys.Escape && (_openCancel is not null || _readCancel is not null || _xmlCancel is not null || _sampleCancel is not null))
        {
            _openCancel?.Cancel();
            _readCancel?.Cancel();
            _xmlCancel?.Cancel();
            _sampleCancel?.Cancel();
            return true;
        }
        return base.ProcessCmdKey(ref message, key);
    }

    private void Jump()
    {
        if (_record is null || !long.TryParse(_ordinal.Text, out long value) || value < 1 || value > _record.Occurrences)
        {
            _ordinal.InvalidInput = true;
            _status.Text = "Zadejte existující pořadové číslo záznamu.";
            return;
        }
        _ordinal.InvalidInput = false;
        GoToRecord(value);
    }

    private void EnableNavigation()
    {
        bool ready = _record is not null;
        _fields.Enabled = ready && _availableFields.Length != 0;
        _candidates.Enabled = _current is not null && _candidates.Items.Count > 0;
        _first.Enabled = ready && _selectedRecord is > 1;
        _last.Enabled = _record is not null && _selectedRecord is long ordinal && ordinal < _record.Occurrences;
        _previous.Enabled = ready && _firstRow > 1;
        _next.Enabled = _record is not null && _firstRow + RowsPerPage <= _record.Occurrences;
        _jump.Enabled = _ordinal.Enabled = ready;
        _cancel.Enabled = _openCancel is not null || _readCancel is not null || _xmlCancel is not null || _sampleCancel is not null;
        _closeDocument.Enabled = _current is not null || _openCancel is not null;
    }

    public override void ApplyTheme(ControlTokens colors, bool dark)
    {
        _dark = dark;
        ExplorerUi.Theme(Content, dark);
        base.ApplyTheme(colors, dark);
        _tree.BackColor = _detail.BackColor = colors.Panel;
        _status.ForeColor = _pageLabel.ForeColor = _xmlLabel.ForeColor = colors.Muted;
        _xml.ApplyTheme(colors, dark);
    }

    private async Task ExportDocument()
    {
        try
        {
            if(_current is not {} document || _record is not {} record)return;
            var scopes=new Dictionary<string,ExportSource>
            {
                ["Všechny dostupné záznamy vybrané XML cesty"]=ExportSources.Viewer(document,record.Path.Canonical,_columns),
                ["Aktuální stránka tabulky"]=ExportSources.Viewer(document,record.Path.Canonical,_columns,_firstRow,_firstRow+_page.Length-1)
            };
            var columns=new ExportColumn[]{new("path","XML cesta"),new("count","Výskytů",ExportCellType.Number)};
            scopes["Struktura otevřeného XML"]=ExportSources.Snapshot("xml-structure","Struktura XML",columns,
                document.Structure.Select(p=>new ExportRecord(p.Path.Canonical,new Dictionary<string,ExportValue>{["path"]=new(p.Path.Canonical),
                    ["count"]=new(p.Occurrences.ToString(),ExportCellType.Number)})).ToArray());
            await ExportCenter.Show(this,_operations,_lifetime,_dark,scopes);
        }
        catch(Exception e) when(e is not OutOfMemoryException){_status.Text="Export se nezdařil: "+e.Message;}
    }
}
