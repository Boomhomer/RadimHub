using System.Collections.Immutable;
using RadimHub.Contracts;
using RadimHub.ImageProcessing;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.ImageConverter;

internal sealed partial class ConverterWorkspace : UserControl
{
    private readonly WorkspaceJobs _jobs;
    private readonly ImageBatchTaskService _batches;
    private readonly ImageSourceCatalog _catalog = new();
    private readonly List<ImageSourceItem> _items = [];
    private List<ImageSourceItem> _visible = [];
    private readonly HashSet<string> _selectedPaths = new(StringComparer.Ordinal);
    private readonly ConverterSettingsPanel _settings = new();
    private readonly ListView _list = new()
    {
        Name = "Images", Dock = DockStyle.Fill, View = View.Details, VirtualMode = true,
        FullRowSelect = true, MultiSelect = true, HideSelection = false, ShowItemToolTips = true,
        AccessibleName = "Připravené obrázky", BorderStyle = BorderStyle.None, OwnerDraw = true,
    };
    private readonly TextBox _search = new() { Name = "ImageSearch", Width = 220, PlaceholderText = "Hledat název nebo cestu…", AccessibleName = "Hledat obrázky" };
    private readonly ComboBox _filter = new ConverterChoice { Name = "ImageFilter", Width = 150, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Filtrovat obrázky" };
    private readonly CheckBox _recursive = new ConverterCheckBox { Name = "RecursiveImport", Text = "Včetně podsložek", AutoSize = true, AccessibleName = "Import včetně podsložek" };
    private readonly Button _addFiles = MakeButton("AddFiles", "Přidat obrázky…");
    private readonly Button _addFolder = MakeButton("AddFolder", "Přidat složku…");
    private readonly Button _remove = MakeButton("RemoveImages", "Odebrat výběr");
    private readonly Button _clear = MakeButton("ClearImages", "Vymazat seznam");
    private readonly Button _cancelImport = MakeButton("CancelImport", "Zrušit načítání");
    private readonly Label _summary = new() { Name = "BatchSummary", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, UseMnemonic = false };
    private readonly Label _status = new() { Name = "WorkspaceStatus", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, UseMnemonic = false, AccessibleName = "Stav přípravy obrázků" };
    private readonly Label _details = new() { Name = "ImageDetails", Dock = DockStyle.Fill, Padding = new(16, 8, 8, 8), AutoEllipsis = true,
        Text = "NÁHLED ZDROJE\n\nVyberte položku. Náhled zachovává poměr stran a orientaci EXIF.", UseMnemonic = false };
    private readonly ConverterPreview _preview = new();
    private readonly SplitContainer _body = new() { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal,
        Size = new(700, 400), Panel1MinSize = 56, Panel2MinSize = 32, SplitterDistance = 260, SplitterWidth = 6,
        AccessibleName = "Poměr výšky seznamu a náhledu", TabStop = true };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 60 };
    private readonly ToolTip _tips = new();
    private readonly Font _titleFont = new("Segoe UI", 14, FontStyle.Bold);
    private readonly Font _bodyFont = new("Segoe UI", 9);
    private readonly ImageProcessor _validation = new();
    private WorkspaceJobs.Job<ImageSourceCatalogResult>? _import;
    private WorkspaceJobs.Job<PreviewContent>? _previewJob;
    private long _generation, _jobGeneration, _filterDue;
    private string? _previewPath, _pendingPreview;
    private bool _selectionDirty, _refreshing, _stopping, _discardImport;
    private int _sortColumn;
    private bool _descending;
    private Task? _shutdown;
    private bool _dark = true;
    private readonly string[] _columns = ["Název", "Cesta", "Formát", "Rozměry", "Velikost", "Stav", "Skutečný výstup"];
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<CancellationToken, Task>? PreviewGateForTest { get; set; }
    internal IReadOnlyList<ImageSourceItem> Items => _items;
    internal IReadOnlyList<ImageSourceItem> VisibleItems => _visible;
    internal ImageBatchSettings Settings => _settings.Settings;
    internal bool IsQuiescent => _jobs.IsQuiescent;
    internal bool Importing => _import is not null;
    internal Bitmap? PreviewImage => _preview.Image;
    internal string? PreviewPath => _previewPath;

    internal ConverterWorkspace(ModuleContext context, ImageBatchTaskService batches)
    {
        _batches = batches;
        _jobs = new(context.Tasks, context.Lifetime);
        Name = "ImageConverterWorkspace"; Dock = DockStyle.Fill; AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96); Font = _bodyFont;
        AccessibleName = "Pracovní plocha Image Converteru"; AllowDrop = true;
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        root.ColumnStyles.Add(new(SizeType.Absolute, 280)); root.ColumnStyles.Add(new(SizeType.Percent, 100));
        var sidebar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        sidebar.RowStyles.Add(new(SizeType.Absolute, 106)); sidebar.RowStyles.Add(new(SizeType.Percent, 100));
        sidebar.Controls.Add(new ConverterBrandPanel { Name = "ConverterBrand", Font = _titleFont, Dock = DockStyle.Fill, Margin = Padding.Empty }, 0, 0);
        sidebar.Controls.Add(_settings, 0, 1); root.Controls.Add(sidebar, 0, 0);
        var work = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, Padding = new(18, 14, 18, 10), Margin = Padding.Empty };
        work.ColumnStyles.Add(new(SizeType.Percent, 100));
        work.RowStyles.Add(new(SizeType.Absolute, 40));
        work.RowStyles.Add(new(SizeType.AutoSize)); work.RowStyles.Add(new(SizeType.AutoSize));
        work.RowStyles.Add(new(SizeType.Absolute, 32)); work.RowStyles.Add(new(SizeType.Percent, 100));
        work.RowStyles.Add(new(SizeType.Absolute, 26)); work.RowStyles.Add(new(SizeType.Absolute, 24));
        work.Controls.Add(new Label { Text = "Vaše obrázky", Font = _titleFont, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        var actions = Flow(); actions.Controls.AddRange([_addFiles, _addFolder, _recursive, _cancelImport,
            _startBatch, _cancelBatch, _showProgress, _retry, _exportCsv, _openOutput, _showDetails]);
        work.Controls.Add(actions, 0, 1);
        var tools = Flow(); _filter.Items.AddRange(["Všechny položky", "Připravené", "Chybné / nepodporované", "Chyby konverze"]); _filter.DropDownWidth = 235; _filter.SelectedIndex = 0;
        tools.Controls.AddRange([_search, _filter, _remove, _clear]); work.Controls.Add(tools, 0, 2);
        work.Controls.Add(_summary, 0, 3);
        _list.Columns.AddRange([new() { Text = "Název", Width = 170 }, new() { Text = "Cesta", Width = 240 },
            new() { Text = "Formát", Width = 70 }, new() { Text = "Rozměry", Width = 100 },
            new() { Text = "Velikost", Width = 90 }, new() { Text = "Stav", Width = 240 }, new() { Text = "Skutečný výstup", Width = 280 }]);
        _body.Panel1.Controls.Add(_list);
        var preview = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new(0, 12, 0, 0) };
        preview.ColumnStyles.Add(new(SizeType.Percent, 45)); preview.ColumnStyles.Add(new(SizeType.Percent, 55));
        preview.Controls.Add(_preview, 0, 0); preview.Controls.Add(_details, 1, 0); _body.Panel2.Controls.Add(preview);
        work.Controls.Add(_body, 0, 4); work.Controls.Add(_status, 0, 5);
        work.Controls.Add(_batchStatus, 0, 6);
        root.Controls.Add(work, 1, 0); Controls.Add(root);
        _list.RetrieveVirtualItem += (_, e) => e.Item = Row(e.ItemIndex);
        _list.DrawColumnHeader += (_, e) =>
        {
            using var background = new SolidBrush(_list.BackColor); e.Graphics.FillRectangle(background, e.Bounds);
            TextRenderer.DrawText(e.Graphics, e.Header?.Text, _list.Font, Rectangle.Inflate(e.Bounds, -5, 0), _list.ForeColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        };
        _list.DrawSubItem += (_, e) =>
        {
            if (e.ItemIndex < 0 || e.ItemIndex >= _visible.Count) return;
            bool selected = _list.SelectedIndices.Contains(e.ItemIndex);
            Color background = selected ? (_dark ? Color.FromArgb(58, 57, 105) : Color.FromArgb(226, 224, 250)) : _list.BackColor;
            Color text = HasError(_visible[e.ItemIndex]) ? (_dark ? Color.FromArgb(255, 184, 174) : Color.FromArgb(154, 38, 32)) : _list.ForeColor;
            using var fill = new SolidBrush(background); e.Graphics.FillRectangle(fill, e.Bounds);
            TextRenderer.DrawText(e.Graphics, e.SubItem?.Text, _list.Font, Rectangle.Inflate(e.Bounds, -4, 0), text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            if (e.Item?.Focused == true && _list.Focused) ControlPaint.DrawFocusRectangle(e.Graphics, e.Bounds, text, background);
        };
        _list.ColumnClick += (_, e) => SortBy(e.Column);
        _list.SelectedIndexChanged += (_, _) => { if (!_refreshing) _selectionDirty = true; };
        _list.KeyDown += (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.A)
            {
                _refreshing = true; _list.BeginUpdate();
                try { for (int i = 0; i < _visible.Count; i++) _list.SelectedIndices.Add(i); }
                finally { _list.EndUpdate(); _refreshing = false; }
                _selectionDirty = true; e.Handled = e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Delete) { RemoveSelected(); e.Handled = e.SuppressKeyPress = true; }
        };
        _search.TextChanged += (_, _) => _filterDue = Environment.TickCount64 + 180;
        _filter.SelectedIndexChanged += (_, _) => Rebuild();
        _settings.SettingsChanged += (_, _) => { UpdateSummary(); UpdateActions(); };
        InitializeBatchActions();
        _remove.Click += (_, _) => RemoveSelected(); _clear.Click += (_, _) => ClearImages();
        _addFiles.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog { Multiselect = true, Title = "Přidat obrázky", Filter = "Obrázky|*.jpg;*.jpeg;*.png;*.webp;*.avif|Všechny soubory|*.*", CheckFileExists = true };
            if (dialog.ShowDialog(FindForm()) == DialogResult.OK) Import(dialog.FileNames.Select(p => new ImageBatchInput(p)));
        };
        _addFolder.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog { Description = "Přidat složku obrázků", UseDescriptionForTitle = true };
            if (dialog.ShowDialog(FindForm()) == DialogResult.OK) Import([new(dialog.SelectedPath, _recursive.Checked)]);
        };
        _cancelImport.Click += (_, _) => { _discardImport = true; _jobs.Cancel(_import); SetStatus("Ruší se načítání; čekám na skutečné dokončení práce…"); };
        EnableDrop(this); _timer.Tick += (_, _) => Poll(); _timer.Start();
        _tips.SetToolTip(_recursive, "Platí pro přidávané a přetažené složky.");
        _tips.SetToolTip(_preview, "Náhled respektuje orientaci a sRGB. Zobrazuje zdroj, nikoli budoucí výsledek nastavení.");
        SetStatus("Přidejte obrázky nebo sem přetáhněte soubory a složky. Síťová podpora C4d zůstává uzavřená.");
        UpdateSummary(); UpdateActions();
    }
    private static FlowLayoutPanel Flow() => new() { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty, Padding = new(0, 2, 0, 2), WrapContents = true };
    private static Button MakeButton(string name, string text) => new ConverterButton { Name = name, Text = text, AccessibleName = text.TrimEnd('…'), AutoSize = true, Padding = new(5, 3, 5, 3), Margin = new(0, 0, 8, 6) };
    private void EnableDrop(Control control)
    {
        control.AllowDrop = true;
        control.DragEnter += (_, e) => e.Effect = CanEdit && e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        control.DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] paths)
                Import(paths.Select(p => new ImageBatchInput(p, _recursive.Checked)));
        };
        foreach (Control child in control.Controls) EnableDrop(child);
    }
    internal void Import(IEnumerable<ImageBatchInput> inputs)
    {
        if (!CanEdit) return;
        // Existing materialized files are rescanned too: dedup is physical, never
        // a UI pathname approximation. Removed folder children stay removed.
        var snapshot = _items.Select(i => new ImageBatchInput(i.Path)).Concat(inputs).Take(20_001).ToImmutableArray();
        try
        {
            var catalog = _catalog;
            _discardImport = false;
            _import = _jobs.Start("Načtení a inspekce obrázků", (ct, progress) => catalog.ScanAsync(snapshot, progress, ct),
                failure: result => result.Error?.Message);
            SetStatus("Načítám a kontroluji obrázky… Původní seznam zůstane při zrušení zachován.");
        }
        catch (InvalidOperationException e) { SetStatus(e.Message); }
        UpdateActions();
    }
    private void Poll()
    {
        if (_stopping) return;
        PollBatch();
        UpdateActions();
        if (_filterDue != 0 && Environment.TickCount64 >= _filterDue) { _filterDue = 0; Rebuild(); }
        if (_selectionDirty) { _selectionDirty = false; SaveSelection(); SelectPreview(); UpdateSummary(); UpdateActions(); }
        if (_import is { Finished.IsCompleted: true } import)
        {
            if (import.HasValue && !_discardImport && import.Error is not OperationCanceledException)
            {
                var result = import.Take();
                if (result.Error is null)
                {
                    var roots = _items.ToDictionary(i => i.Path, i => i.Root, StringComparer.Ordinal);
                    _items.Clear(); _items.AddRange(result.Items.Select(i => roots.TryGetValue(i.Path, out var root) ? i with { Root = root } : i));
                    _previewPath = null; _pendingPreview = null; _generation++; _jobs.Cancel(_previewJob); _preview.SetImage(null);
                    Rebuild(); SetStatus($"Načteno {_items.Count:N0} položek · fyzické duplicity: {result.Duplicates:N0} · chybné vstupy zůstávají označené.");
                }
                else SetStatus(Describe(result.Error));
            }
            else SetStatus(_discardImport || import.Error is OperationCanceledException ? "Načítání zrušeno. Původní seznam je zachován." : "Načítání selhalo: " + import.Error?.Message);
            _jobs.Release(import); _import = null; UpdateActions();
        }
        if (_previewJob is { Finished.IsCompleted: true } job)
        {
            if (job.HasValue && job.Error is not OperationCanceledException)
            {
                var content = job.Take();
                if (_jobGeneration == _generation)
                {
                    _preview.Message = content.Error is null ? "Náhled není dostupný" : Describe(content.Error);
                    _preview.SetImage(content.TakeBitmap());
                    if (content.Error is not null) _details.Text += "\n\n" + Describe(content.Error);
                }
                content.Dispose();
            }
            else if (_jobGeneration == _generation)
            { _preview.Message = job.Error is OperationCanceledException ? "Náhled zrušen" : "Náhled selhal: " + job.Error?.Message; _preview.Invalidate(); }
            _jobs.Release(job); _previewJob = null;
        }
        if (_previewJob is null && _pendingPreview is { } path)
        {
            _pendingPreview = null; _jobGeneration = _generation;
            var gate = PreviewGateForTest; var catalog = _catalog;
            try { _previewJob = _jobs.Start("Náhled · " + Path.GetFileName(path), (ct, _) => LoadPreview(catalog, path, gate, ct), content => content.Dispose(), content => content.Error?.Message); }
            catch (InvalidOperationException e) { _preview.Message = e.Message; _preview.Invalidate(); }
        }
    }
    private sealed class PreviewContent(Bitmap? bitmap, ImageProcessingError? error) : IDisposable
    {
        private Bitmap? _bitmap = bitmap;
        internal ImageProcessingError? Error { get; } = error;
        internal Bitmap? TakeBitmap() { var value = _bitmap; _bitmap = null; return value; }
        public void Dispose() { _bitmap?.Dispose(); _bitmap = null; }
    }
    private static async Task<PreviewContent> LoadPreview(ImageSourceCatalog catalog, string path, Func<CancellationToken, Task>? gate, CancellationToken token)
    {
        var result = await catalog.ReadPreviewAsync(path, token).ConfigureAwait(false);
        if (gate is not null) await gate(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (result.Png is null) return new(null, result.Error);
        using var bytes = new MemoryStream(result.Png, writable: false);
        using var decoded = new Bitmap(bytes);
        // GDI+ sees only the library's bounded PNG, never an unchecked source.
        return new(new Bitmap(decoded), null);
    }
    private void SaveSelection()
    {
        // Replace only the visible part of the selection. Hidden selected rows
        // remain selected until explicitly removed or deselected when visible.
        foreach (var item in _visible) _selectedPaths.Remove(item.Path);
        foreach (int index in _list.SelectedIndices) if (index < _visible.Count) _selectedPaths.Add(_visible[index].Path);
        _selectedPaths.IntersectWith(_items.Select(i => i.Path));
    }
    private void SelectPreview()
    {
        int index = _list.FocusedItem?.Index ?? -1;
        if (index < 0 || index >= _visible.Count || !_selectedPaths.Contains(_visible[index].Path))
            index = _list.SelectedIndices.Count > 0 ? _list.SelectedIndices[0] : -1;
        ImageSourceItem? item = index >= 0 && index < _visible.Count ? _visible[index] : null;
        string? path = item?.Path;
        if (path == _previewPath) { UpdateSelectedDetails(item); return; }
        _previewPath = path; _pendingPreview = null; _generation++; _jobs.Cancel(_previewJob); _preview.SetImage(null);
        if (item is null) { _preview.Message = "Vyberte obrázek v seznamu"; _details.Text = "NÁHLED ZDROJE\n\nVyberte položku. Náhled zachovává poměr stran a orientaci EXIF."; }
        else
        {
            _details.Text = Path.GetFileName(item.Path) + "\n\n" + item.Path + "\n\n" + Details(item);
            if (item.Error is not null) _preview.Message = Describe(item.Error);
            else { _preview.Message = "Načítám náhled…"; _pendingPreview = path; }
        }
        _preview.AccessibleDescription = item is null ? _preview.Message : item.Path + ". " + Details(item); _preview.Invalidate();
        UpdateSelectedDetails(item);
    }
    internal void SortBy(int column)
    {
        _descending = _sortColumn == column && !_descending; _sortColumn = column; Rebuild();
    }
    private void Rebuild()
    {
        if (_stopping) return;
        PruneOutcomes();
        SaveSelection(); string? top = _list.TopItem?.Index is int t && t < _visible.Count ? _visible[t].Path : null;
        string? focused = _list.FocusedItem?.Index is int f && f < _visible.Count ? _visible[f].Path : null;
        string text = _search.Text.Trim(); int filter = _filter.SelectedIndex;
        var visible = _items.Where(i => (text.Length == 0 || i.Path.Contains(text, StringComparison.OrdinalIgnoreCase)) &&
            (filter == 0 || (filter == 1 ? i.Error is null : filter == 3 ? _outcomes.TryGetValue(i.Path, out var result) && result.Result.State == BatchItemState.Failed : HasError(i)))).ToList();
        visible.Sort((a, b) =>
        {
            int result = _sortColumn switch
            {
                0 => StringComparer.CurrentCultureIgnoreCase.Compare(Path.GetFileName(a.Path), Path.GetFileName(b.Path)),
                2 => StringComparer.Ordinal.Compare(a.Image?.Format.ToString(), b.Image?.Format.ToString()),
                3 => ((long)(a.Image?.OrientedWidth ?? 0) * (a.Image?.OrientedHeight ?? 0)).CompareTo((long)(b.Image?.OrientedWidth ?? 0) * (b.Image?.OrientedHeight ?? 0)),
                4 => a.Bytes.CompareTo(b.Bytes),
                5 => StringComparer.CurrentCulture.Compare(StateText(a), StateText(b)),
                6 => StringComparer.OrdinalIgnoreCase.Compare(OutputPath(a.Path), OutputPath(b.Path)),
                _ => StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path),
            };
            if (result == 0) result = StringComparer.Ordinal.Compare(a.Path, b.Path);
            return _descending ? -Math.Sign(result) : Math.Sign(result);
        });
        _refreshing = true; _list.BeginUpdate();
        try
        {
            _list.SelectedIndices.Clear(); _visible = visible; _list.VirtualListSize = visible.Count;
            for (int i = 0; i < visible.Count; i++)
            {
                if (_selectedPaths.Contains(visible[i].Path)) _list.SelectedIndices.Add(i);
                if (visible[i].Path == focused) _list.Items[i].Focused = true;
            }
            int scroll = top is null ? -1 : visible.FindIndex(i => i.Path == top);
            if (scroll >= 0) _list.TopItem = _list.Items[scroll];
            for (int i = 0; i < _list.Columns.Count; i++) _list.Columns[i].Text = _columns[i] + (i == _sortColumn ? _descending ? " ↓" : " ↑" : "");
        }
        finally { _list.EndUpdate(); _refreshing = false; }
        SaveSelection(); SelectPreview(); UpdateSummary(); UpdateActions(); _list.Invalidate();
    }
    private ListViewItem Row(int index)
    {
        if (index < 0 || index >= _visible.Count) return new ListViewItem("");
        var item = _visible[index]; var image = item.Image;
        return new([(HasError(item) ? "Chyba: " : "") + Path.GetFileName(item.Path), item.Path, image?.Format.ToString().ToUpperInvariant() ?? Path.GetExtension(item.Path).TrimStart('.').ToUpperInvariant(),
            image is null ? "—" : $"{image.OrientedWidth:N0} × {image.OrientedHeight:N0}", $"{item.Bytes / 1024d:N1} KiB", StateText(item), OutputPath(item.Path)])
        { ToolTipText = FullDetails(item) };
    }
    internal void RemoveSelected()
    {
        if (!CanEdit) return;
        SaveSelection(); _items.RemoveAll(i => _selectedPaths.Contains(i.Path)); _selectedPaths.Clear(); Rebuild();
    }
    internal void ClearImages()
    {
        if (!CanEdit) return;
        _items.Clear(); _selectedPaths.Clear(); Rebuild(); SetStatus("Seznam vymazán. Zdrojové soubory zůstaly beze změny.");
    }
    private void UpdateSummary()
    {
        int errors = _items.Count(HasError);
        var visiblePaths = _visible.Select(i => i.Path).ToHashSet(StringComparer.Ordinal);
        int hidden = _selectedPaths.Count(p => !visiblePaths.Contains(p));
        _summary.Text = $"{_items.Count:N0} obrázků  ·  {_visible.Count:N0} zobrazeno  ·  {_selectedPaths.Count:N0} vybráno ({hidden:N0} skryto)  ·  {errors:N0} chyb  →  {Settings.Conversion.Format.ToString().ToUpperInvariant()}";
        if (_validation.ValidateOptions(Settings.Conversion) is { } error) _summary.Text += " · Nastavení: " + error.Message;
        _summary.AccessibleName = _summary.Text; _tips.SetToolTip(_summary, _summary.Text);
    }
    private void UpdateActions()
    {
        _addFiles.Enabled = _addFolder.Enabled = _recursive.Enabled = CanEdit;
        _remove.Enabled = CanEdit && _selectedPaths.Count > 0;
        _clear.Enabled = CanEdit && _items.Count > 0;
        _settings.Enabled = !_stopping && _batches.IsQuiescent && _batchWork is null;
        _cancelImport.Enabled = !_stopping && Importing;
        UpdateBatchActions();
    }
    private bool CanEdit => !_stopping && !Importing && _batches.IsQuiescent && _batchWork is null && _csvJob is null;
    private void SetStatus(string text) { _status.Text = text; _status.AccessibleDescription = text; _lastStatus = text; _tips.SetToolTip(_status, text); }
    private static string Describe(ImageProcessingError error) => error.Message + (error.Detail is null ? "" : " " + error.Detail);
    private static string Details(ImageSourceItem item) => item.Image is { } image
        ? $"{image.Format.ToString().ToUpperInvariant()} · {image.OrientedWidth:N0} × {image.OrientedHeight:N0} px · {item.Bytes / 1024d:N1} KiB\n{image.BitDepth} bitů · {(image.HasAlpha ? "průhlednost" : "bez průhlednosti")} · {(image.HasColorProfile ? "ICC profil" : "bez ICC profilu")}\nÚdaje při importu · náhled respektuje EXIF a sRGB"
        : item.Error is { } error ? Describe(error) : "Informace nejsou dostupné.";
    internal void ApplyTheme(HubTheme theme)
    {
        var colors = ThemeColors.For(theme); bool dark = _dark = theme == HubTheme.Dark;
        Color background = dark ? Color.FromArgb(16, 29, 43) : Color.FromArgb(244, 247, 250);
        Color surface = dark ? Color.FromArgb(29, 46, 64) : Color.White;
        Color accent = ModuleIdentity.For("ImageConverter").AccentFor(dark);
        void Paint(Control control)
        {
            control.BackColor = control is TextBoxBase or ComboBox or NumericUpDown or ListView or Button or ConverterPreview ? surface : background;
            control.ForeColor = control.Enabled ? colors.Text : colors.Muted;
            if (control is Button button) { button.FlatStyle = FlatStyle.Flat; button.FlatAppearance.BorderColor = accent; }
            if (control is ConverterBrandPanel) control.ForeColor = ModuleIdentity.For("ImageConverter").Ink(dark);
            foreach (Control child in control.Controls) Paint(child);
            control.Invalidate();
        }
        Paint(this); BackColor = colors.Background; ThemeBatchDialogs(theme);
    }
    internal Task ShutdownAsync()
    {
        if (_shutdown is not null) return _shutdown;
        _stopping = true; _timer.Stop(); _pendingPreview = null; UpdateActions();
        return _shutdown = _jobs.ShutdownAsync();
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.F)) { _search.Focus(); _search.SelectAll(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
    internal void EnsureCanDispose()
    {
        if (!_jobs.IsQuiescent) throw new InvalidOperationException("Načítání nebo náhled ještě používá prostředky modulu.");
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            EnsureCanDispose(); _stopping = true; DisposeBatchDialogs(); _timer.Dispose(); _jobs.Dispose(); _tips.Dispose();
        }
        base.Dispose(disposing);
        if (disposing) { _titleFont.Dispose(); _bodyFont.Dispose(); }
    }
}
