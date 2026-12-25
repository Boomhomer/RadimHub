using RadimHub.Controls;
using System.Collections.Immutable;
using RadimHub.Contracts;
using RadimHub.ImageProcessing;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.ImageConverter;

internal sealed partial class ConverterWorkspace : UserControl
{
    private readonly WorkspaceJobs _jobs;
    private readonly ImageBatchTaskService _batches;
    private readonly PrismConversionService _conversions;
    private readonly IDisposable _draftAssets;
    private readonly ImageSourceCatalog _catalog = new();
    private readonly List<ImageSourceItem> _items = [];
    private List<ImageSourceItem> _visible = [];
    private readonly HashSet<string> _selectedPaths = new(StringComparer.Ordinal);
    private readonly ConverterSettingsStore _store;
    private readonly ConverterBatch _batch;
    private ConverterState _savedState;
    private readonly ConverterSettingsPanel _settings = new();
    private readonly ConverterFileList _list = new()
    {
        Name = "Images", Dock = DockStyle.Fill, View = View.Details, VirtualMode = true,
        FullRowSelect = true, MultiSelect = true, HideSelection = false, ShowItemToolTips = true,
        AccessibleName = "Připravené obrázky", BorderStyle = BorderStyle.None, OwnerDraw = true,
    };
    private readonly ToolStripMenuItem _recursive = new() { Name = "RecursiveImport", Text = "Včetně podsložek", CheckOnClick = true, AccessibleName = "Import včetně podsložek" };
    private readonly ToolStripMenuItem _addFiles = MenuItem("AddFiles", "Přidat obrázky…");
    private readonly ToolStripMenuItem _addFolder = MenuItem("AddFolder", "Přidat složku…");
    private readonly ToolStripMenuItem _remove = MenuItem("RemoveImages", "Odebrat výběr");
    private readonly ToolStripMenuItem _clear = MenuItem("ClearImages", "Vymazat seznam");
    private readonly Button _cancelImport = MakeButton("CancelImport", "Zrušit načítání");
    private readonly Label _summary = new() { Name = "BatchSummary", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, UseMnemonic = false };
    private readonly Label _status = new() { Name = "WorkspaceStatus", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, UseMnemonic = false, AccessibleName = "Stav přípravy obrázků" };
    private readonly Label _details = new() { Name = "ImageDetails", Dock = DockStyle.Fill, Padding = new(16, 8, 8, 8), AutoEllipsis = true,
        Text = "NÁHLED ZDROJE\n\nVyberte položku. Náhled zachovává poměr stran a orientaci EXIF.", UseMnemonic = false };
    private readonly PrismCompareView _preview = new() { Name = "PreviewCompare", Dock = DockStyle.Fill };
    private readonly PreviewSplitContainer _body = new() { Dock = DockStyle.Fill, Orientation = Orientation.Vertical,
        Size = new(700, 400), Panel1MinSize = 56, Panel2MinSize = 32, SplitterDistance = 400, SplitterWidth = 6,
        Name = "ImageWorkspaceSplit", AccessibleName = "Poměr seznamu a náhledu", TabStop = true };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 60 };
    private readonly ToolTip _tips = new();
    private readonly Font _titleFont = new("Segoe UI", 14, FontStyle.Bold);
    private readonly Font _bodyFont = new("Segoe UI", 9);
    private readonly ImageProcessor _validation = new();
    private WorkspaceJobs.Job<ImageSourceCatalogResult>? _import;
    private WorkspaceJobs.Job<PreviewContent>? _previewJob;
    private long _generation, _jobGeneration;
    private string? _previewPath, _pendingPreview;
    private bool _selectionDirty, _refreshing, _stopping, _discardImport;
    private int _sortColumn;
    private bool _descending;
    private Task? _shutdown;
    private bool _dark = true;
    private bool _restoreFrozen;
    private readonly string[] _columns = ["Název", "Cesta", "Formát", "Rozměry", "Velikost", "Stav", "Skutečný výstup"];
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<CancellationToken, Task>? PreviewGateForTest { get; set; }
    internal IReadOnlyList<ImageSourceItem> Items => _items;
    internal IReadOnlyList<ImageSourceItem> VisibleItems => _visible;
    internal ImageBatchSettings Settings => _settings.Committed;
    internal bool IsQuiescent => _jobs.IsQuiescent;
    internal int RunningInternalJobsForTest => _jobs.RunningInternal;
    internal bool Importing => _import is not null;
    internal Bitmap? PreviewImage => _preview.Original?.Bitmap;
    internal string? PreviewPath => _previewPath;

    internal ConverterWorkspace(ModuleContext context, ImageBatchTaskService batches, Func<IDisposable>? enterWriter = null)
        : this(context, batches, new ImageConverterServices(context.DataDirectory, enterWriter)) { }

    internal ConverterWorkspace(ModuleContext context, ImageBatchTaskService batches, ImageConverterServices services)
    {
        if (!string.Equals(Path.GetFullPath(context.DataDirectory), services.DataDirectory, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Sdílené služby Prismu patří k jiné datové složce.");
        // Reads workspace.json or migrates the unversioned image-converter-settings.json once (see ConverterSettingsStore).
        _store = new(services);
        var load = _store.Load();
        _settings.UseAssets(services.Assets);
        _settings.Restore(load.State.ToSettings());
        _previewSettings = load.State.Layout;
        _batch = load.State.Batch;
        _savedState = CurrentState(Settings);
        _batches = batches;
        _batches.ActivityChanged += BatchActivity;
        _conversions = new(batches, services);
        _dataDirectory = services.DataDirectory;
        // IC-D: graphics of the live draft, including unsaved changes, block removing their assets from the library.
        _draftAssets = services.AssetUsage.RegisterDraft(() => Overlays(Settings).Concat(_advancedOpen ? Overlays(_settings.Settings) : []));
        _jobs = new(context.Tasks, context.Lifetime);
        Name = "ImageConverterWorkspace"; Dock = DockStyle.Fill; AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96); Font = _bodyFont;
        AccessibleName = "Pracovní plocha Prismu"; AllowDrop = true;
        SuspendLayout();
        try
        {
        InitializeLayout();
        InitializePreview();
        _list.Columns.AddRange([new() { Text = "Název", Width = 200 }, new() { Text = "Cesta", Width = 240 },
            new() { Text = "Formát", Width = 70 }, new() { Text = "Rozměry", Width = 100 },
            new() { Text = "Velikost", Width = 90 }, new() { Text = "Stav", Width = 164 }, new() { Text = "Skutečný výstup", Width = 280 }]);
        _list.Columns[2].DisplayIndex = 1;
        _list.Columns[3].DisplayIndex = 2;
        _list.Columns[4].DisplayIndex = 3;
        // Keep logical subitem/sort indices; bring the outcome into the initial viewport.
        _list.Columns[5].DisplayIndex = 1;
        _body.Panel1.Padding = new Padding(1);
        _body.Panel1.Controls.Add(_list);
        _summary.Dock = DockStyle.Bottom;
        _summary.Height = 24;
        _summary.Padding = new Padding(ControlTokens.PaddingX, 0, ControlTokens.PaddingX, 0);
        _body.Panel1.Controls.Add(_summary);
        // IC-E7: search and filters above the list (docked first, so the list fills the rest).
        InitializeFilter();
        _body.Panel1.Controls.Add(_filterBar);
        _filterBar.TabIndex = 0; _list.TabIndex = 1; _summary.TabIndex = 2; // search and filters before the list
        _list.GotFocus += (_, _) => UpdateListBorder();
        _list.LostFocus += (_, _) => UpdateListBorder();
        _list.RetrieveVirtualItem += (_, e) => e.Item = Row(e.ItemIndex);
        _list.IsProblem = index => index >= 0 && index < _visible.Count && HasError(_visible[index]);
        _list.ColumnClick += (_, e) => SortBy(e.Column);
        _list.SelectedIndexChanged += (_, _) => { if (!_refreshing) { _selectionDirty = true; Kick(); } };
        _list.KeyDown += (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.A)
            {
                _refreshing = true; _list.BeginUpdate();
                try { for (int i = 0; i < _visible.Count; i++) _list.SelectedIndices.Add(i); }
                finally { _list.EndUpdate(); _refreshing = false; }
                _selectionDirty = true; Kick(); e.Handled = e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Delete) { RemoveSelected(); e.Handled = e.SuppressKeyPress = true; }
        };
        _settings.SettingsChanged += (_, _) => { UpdateSummary(); UpdateActions(); UpdateOutputLocation(); };
        InitializeBatchActions();
        InitializeItemActions();
        InitializeUrls();
        InitializeProfiles(load);
        // The stored association counts as saved; a detached or newly attached profile is written by the next save.
        _savedState = _savedState with { ProfileId = load.Kind is ConverterLoadKind.Current or ConverterLoadKind.Migrated ? load.State.ProfileId : null };
        // IC-E6: the saved work list of an earlier session (list, results, origins), checked in the background.
        string? restored = RestoreWorklist(services);
        _remove.Click += (_, _) => RemoveSelected(); _clear.Click += (_, _) => ClearImages();
        _addFiles.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog { Multiselect = true, Title = "Přidat obrázky", Filter = ImageFormats.FileFilter, CheckFileExists = true };
            if (dialog.ShowDialog(FindForm()) == DialogResult.OK) Import(dialog.FileNames.Select(p => new ImageBatchInput(p)));
        };
        _addFolder.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog { Description = "Přidat složku obrázků", UseDescriptionForTitle = true };
            if (dialog.ShowDialog(FindForm()) == DialogResult.OK) Import([new(dialog.SelectedPath, _recursive.Checked)]);
        };
        _cancelImport.Click += (_, _) => { _discardImport = true; _jobs.Cancel(_import); SetStatus("Ruší se načítání; čekám na skutečné dokončení práce…"); UpdateActions(); };
        EnableDrop(this); _timer.Tick += (_, _) => Poll();
        // IC-B F-04: the poll timer runs only while there is work to observe and the workspace can be seen.
        VisibleChanged += (_, _) => WatchHostForm();
        ParentChanged += (_, _) => WatchHostForm();
        _recursive.ToolTipText = "Platí pro přidávané a přetažené složky.";
        _tips.SetToolTip(_preview, "Originál respektuje orientaci a sRGB. Výsledek vzniká skutečnou konverzí podle zvoleného nastavení; nic se neukládá.");
        SetStatus(string.Join(" ", new[] { load.Message, restored }.Where(m => m is not null)) is { Length: > 0 } message ? message
            : _profileNote ?? "Přidejte obrázky nebo sem přetáhněte soubory a složky. Síťová podpora C4d zůstává uzavřená.");
        // The restored selection is applied once the list exists (a list without a window reports nothing selected).
        if (_items.Count > 0) { _restoredSelection = true; if (_list.IsHandleCreated) Rebuild(); else _list.HandleCreated += RestoredRebuild; }
        UpdateSummary(); UpdateActions();
        }
        finally { ResumeLayout(false); }
        // The central profile management may have renamed, removed or added profiles while the module was hidden.
        VisibleChanged += (_, _) => { if (Visible && !_stopping && !_restoreFrozen && !_advancedOpen) RefreshProfiles(); };
    }
    internal ConverterSettingsStore Store => _store;
    private static FlowLayoutPanel Flow() => new() { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new(0, 2, 0, 2), WrapContents = false };
    private static ToolStripMenuItem MenuItem(string name, string text) => new() { Name = name, Text = text, AccessibleName = text.TrimEnd('…') };
    private static FluentButton MakeButton(string name, string text, bool primary = false) => new()
    {
        Name = name, Text = text, AccessibleName = text.TrimEnd('…'), Primary = primary,
        AutoSize = true, Padding = new(5, 3, 5, 3), Margin = new(0, 0, 8, 6)
    };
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
        // IC-E6: a source the last check did not find stays in the list with its state, outside the scan.
        var snapshot = _items.Where(i => !Unavailable(i.Path)).Select(i => new ImageBatchInput(i.Path)).Concat(inputs).Take(20_001).ToImmutableArray();
        if (snapshot.IsEmpty) { _checkAfterImport = false; StartFileCheck(); return; }
        try
        {
            var catalog = _catalog;
            _discardImport = false;
            var destinations = Settings;
            // Unchanged files keep their inspection; every file is still opened, identified and deduplicated (IC-B F-05).
            var known = _items.ToArray();
            _import = _jobs.Start("Načtení a inspekce obrázků", (ct, progress) => catalog.ScanAsync(snapshot, progress, ct, destinations, known),
                failure: result => result.Error?.Message);
            // IC-E6.1 (E6-R04): no file of the managed store is removed while an import may still take it into the list.
            _importHold ??= _worklist.Gate.Hold();
            SetStatus("Načítám a kontroluji obrázky… Původní seznam zůstane při zrušení zachován.");
        }
        catch (InvalidOperationException e) { SetStatus(e.Message); }
        UpdateActions();
    }
    /// <summary>Work whose completion or progress the poll timer observes (IC-B F-04).</summary>
    private bool HasPollWork => _batchWork is not null || !_batches.IsQuiescent || _import is not null || _previewJob is not null || _pendingPreview is not null || _resultJob is not null || _resultDue is not null ||
        _selectionDirty || _csvJob is not null || _openJob is not null || _planJob is not null || _checkJob is not null || _shellJob is not null;
    /// <summary>A hidden tab or a minimized window is not repainted; an open progress window still is.</summary>
    private bool CanPoll => !_stopping && (Visible && _hostForm?.WindowState != FormWindowState.Minimized || _progressForm is { IsDisposed: false, Visible: true });
    internal bool PollTimerRunningForTest => _timer.Enabled;
    private Form? _hostForm;
    private void WatchHostForm()
    {
        var form = FindForm();
        if (!ReferenceEquals(form, _hostForm))
        {
            if (_hostForm is not null) _hostForm.Resize -= HostResized;
            _hostForm = form;
            if (form is not null) form.Resize += HostResized;
        }
        Kick();
    }
    private void HostResized(object? sender, EventArgs e) => Kick();
    /// <summary>
    /// Engine validation of the fixed options, for another than the default order of the editing steps, of the target
    /// size (IC-D) and of the name template (IC-E3).
    /// </summary>
    private ImageProcessingError? Validate(ImageBatchSettings settings) => (settings.Pipeline is null
        ? _validation.ValidateOptions(settings.Conversion) : _validation.ValidateOptions(settings.Conversion, settings.Pipeline))
        ?? (settings.TargetSize is { } target ? _validation.ValidateTargetSize(settings.Conversion, target) : null)
        ?? (settings.Naming?.Problem(settings) is { } naming ? new(ImageErrorCode.InvalidOptions, "Šablona názvu: " + naming) : null);
    private static IEnumerable<Guid> Overlays(ImageBatchSettings settings) =>
        settings.Pipeline?.Operations.OfType<OverlayOperation>().Select(o => o.AssetId) ?? [];
    /// <summary>A batch started or finished anywhere, possibly without this screen: update the locks and observe it.</summary>
    private void BatchActivity()
    {
        try { if (IsHandleCreated && !IsDisposed) BeginInvoke(() => { if (!_stopping && !IsDisposed) { UpdateActions(); Kick(); } }); }
        catch (Exception error) when (error is InvalidOperationException or ObjectDisposedException) { }
    }
    /// <summary>Starts the poll timer when work is pending; background work itself never depends on the timer.</summary>
    private void Kick()
    {
        bool run = HasPollWork && CanPoll;
        if (run != _timer.Enabled) _timer.Enabled = run;
    }
    private void Poll()
    {
        if (_stopping) return;
        try { PollWork(); }
        finally { if (_stopping || !HasPollWork || !CanPoll) _timer.Stop(); }
    }
    private void PollWork()
    {
        PollBatch();
        PollPlan();
        PollShell();
        UpdateActions();
        if (_selectionDirty) { _selectionDirty = false; SaveSelection(); SelectPreview(); UpdateSummary(); UpdateActions(); MarkWorklist(); }
        if (_import is { Finished.IsCompleted: true } import)
        {
            bool taken = false;
            if (import.HasValue && !_discardImport && import.Error is not OperationCanceledException)
            {
                var result = import.Take();
                if (result.Error is null)
                {
                    var roots = _items.ToDictionary(i => i.Path, i => i.Root, StringComparer.Ordinal);
                    var unavailable = _items.Where(i => Unavailable(i.Path)).ToList();
                    _items.Clear(); _items.AddRange(result.Items.Select(i => roots.TryGetValue(i.Path, out var root) ? i with { Root = root } : i));
                    // IC-E6: the scanned sources are current again; missing ones of the list stay with their state.
                    var scanned = _items.Select(i => i.Path).ToHashSet(StringComparer.Ordinal);
                    _items.AddRange(unavailable.Where(i => !scanned.Contains(i.Path)));
                    foreach (var item in result.Items)
                    {
                        if (item.LastWriteUtc is { } written) _writes[item.Path] = written;
                        if (_checks.TryGetValue(item.Path, out var check))
                            if (check.OutputMissing) _checks[item.Path] = check with { Source = SourceAvailability.Available, Problem = null };
                            else _checks.Remove(item.Path);
                    }
                    taken = true;
                    _previewPath = null; _pendingPreview = null; _generation++; _jobs.Cancel(_previewJob); _preview.SetOriginal(null); ResetResult();
                    Rebuild(); SetStatus($"Načteno {_items.Count:N0} položek · fyzické duplicity: {result.Duplicates:N0} · chybné vstupy zůstávají označené.");
                }
                else SetStatus(Describe(result.Error));
            }
            else SetStatus(_discardImport || import.Error is OperationCanceledException ? "Načítání zrušeno. Původní seznam je zachován." : "Načítání selhalo: " + import.Error?.Message);
            _jobs.Release(import); _import = null; ReleaseImportHold(taken); UpdateActions();
            if (_checkAfterImport) { _checkAfterImport = false; StartFileCheck(); }
        }
        PollFileCheck();
        if (_previewJob is { Finished.IsCompleted: true } job)
        {
            if (job.HasValue && job.Error is not OperationCanceledException)
            {
                var content = job.Take();
                if (_jobGeneration == _generation)
                {
                    _preview.Message = content.Error is null ? "Náhled není dostupný" : Describe(content.Error);
                    _originalInfo = content.Info;
                    _preview.SetOriginal(content.TakeLayer());
                    UpdatePreviewInfo();
                    if (content.Error is not null) _details.Text += "\n\n" + Describe(content.Error);
                }
                content.Dispose();
            }
            else if (_jobGeneration == _generation)
            { _preview.Message = job.Error is OperationCanceledException ? "Náhled zrušen" : "Náhled selhal: " + job.Error?.Message; _preview.Invalidate(); }
            _jobs.Release(job); _previewJob = null;
        }
        PollResult();
        if (_previewJob is null && _pendingPreview is { } path)
        {
            _pendingPreview = null; _jobGeneration = _generation;
            var gate = PreviewGateForTest; var catalog = _catalog;
            var renderer = _renderer;
            try { _previewJob = _jobs.StartInternal(ct => LoadPreview(renderer, path, gate, ct), content => content.Dispose()); }
            catch (InvalidOperationException e) { _preview.Message = e.Message; _preview.Invalidate(); }
        }
    }
    private sealed class PreviewContent(CompareLayer? layer, ImageRenderedPreview? info, ImageProcessingError? error) : IDisposable
    {
        private CompareLayer? _layer = layer;
        internal ImageRenderedPreview? Info { get; } = info;
        internal ImageProcessingError? Error { get; } = error;
        internal CompareLayer? TakeLayer() { var value = _layer; _layer = null; return value; }
        public void Dispose() { _layer?.Dispose(); _layer = null; }
    }
    /// <summary>IC-E1: the original through the engine's preview (orientation, sRGB), in real pixels up to the display bound.</summary>
    private static async Task<PreviewContent> LoadPreview(ImagePreviewRenderer renderer, string path, Func<CancellationToken, Task>? gate, CancellationToken token)
    {
        var result = await renderer.RenderAsync(path, new(ImagePreviewKind.Original), token).ConfigureAwait(false);
        if (gate is not null) await gate(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (result.Png is null) return new(null, null, result.Error);
        // GDI+ sees only the library's bounded PNG, never an unchecked source.
        return new(Layer(result), result, null);
    }
    /// <summary>
    /// Reads the selection of the shown rows. IC-E7: the selection belongs to the items, not to the rows; a selected item
    /// hidden by a filter stays selected (shown again when the filter changes), but selection actions leave it out.
    /// </summary>
    private void SaveSelection()
    {
        if (!_list.IsHandleCreated) return;
        foreach (var item in _visible) _selectedPaths.Remove(item.Path);
        foreach (int index in _list.SelectedIndices) if (index < _visible.Count) _selectedPaths.Add(_visible[index].Path);
    }
    private void SelectPreview()
    {
        int index = _list.FocusedItem?.Index ?? -1;
        if (index < 0 || index >= _visible.Count || !_selectedPaths.Contains(_visible[index].Path))
            index = _list.SelectedIndices.Count > 0 ? _list.SelectedIndices[0] : -1;
        ImageSourceItem? item = index >= 0 && index < _visible.Count ? _visible[index] : null;
        string? path = item?.Path;
        if (!_previewSettings.Visible) { UpdateSelectedDetails(item); return; }
        if (path == _previewPath && item is not null) { UpdateSelectedDetails(item); return; }
        _previewPath = path; _pendingPreview = null; _generation++; _jobs.Cancel(_previewJob); _preview.SetOriginal(null); _originalInfo = null; ResetResult();
        if (item is null) { _preview.Message = "Vyberte obrázek v seznamu"; _details.Text = "NÁHLED ZDROJE\n\nVyberte položku. Náhled zachovává poměr stran a orientaci EXIF."; }
        else
        {
            _details.Text = Path.GetFileName(item.Path) + "\r\n\r\n" + item.Path + (Origin(item.Path) is { } origin ? "\r\nStaženo z: " + origin : "") + "\r\n\r\n" + Details(item);
            if (item.Error is not null) _preview.Message = Describe(item.Error);
            else { _preview.Message = "Načítám náhled…"; _pendingPreview = path; }
        }
        _preview.AccessibleDescription = item is null ? _preview.Message : item.Path + ". " + Details(item); _preview.Invalidate();
        UpdateSelectedDetails(item); RequestResult(150); UpdatePreviewBar(); Kick();
    }
    internal void SortBy(int column)
    {
        _descending = _sortColumn == column && !_descending; _sortColumn = column; Rebuild();
    }
    private bool _restoredSelection;
    private void RestoredRebuild(object? sender, EventArgs e)
    {
        _list.HandleCreated -= RestoredRebuild;
        // After the window is created: the columns cannot change while it is being created.
        _list.BeginInvoke(() => { if (!_stopping && !IsDisposed && _list.VirtualListSize == 0 && _items.Count > 0) Rebuild(); });
    }
    private void Rebuild()
    {
        if (_stopping) return;
        PruneOutcomes();
        // The first rebuild of a restored list applies the saved selection instead of reading the still empty list.
        if (_list.IsHandleCreated && !_restoredSelection) SaveSelection();
        _restoredSelection = false;
        // A selection of an item that left the list goes with it; a selected item hidden by a filter stays selected.
        var present = _items.Select(i => i.Path).ToHashSet(StringComparer.Ordinal);
        _selectedPaths.RemoveWhere(p => !present.Contains(p));
        var visible = _items.ToList();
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
        // IC-E7: the sorted whole list is the order of the batch numbering; the rows show its filtered part.
        _sorted = visible;
        UpdateFormatChoices();
        ShowRows();
        for (int i = 0; i < _list.Columns.Count; i++) _list.Columns[i].Text = _columns[i] + (i == _sortColumn ? _descending ? " ↓" : " ↑" : "");
        SaveSelection(); SelectPreview(); UpdateSummary(); UpdateActions(); _list.Invalidate(); MarkWorklist();
    }
    private ListViewItem Row(int index)
    {
        if (index < 0 || index >= _visible.Count) return new ListViewItem("");
        var item = _visible[index]; var image = item.Image;
        return new([(HasError(item) ? "Chyba: " : "") + Path.GetFileName(item.Path), item.Path, FormatText(item),
            image is null ? "—" : $"{image.OrientedWidth:N0} × {image.OrientedHeight:N0}", $"{item.Bytes / 1024d:N1} KiB", StateText(item), OutputPath(item.Path)])
        { ToolTipText = FullDetails(item) };
    }
    internal void RemoveSelected()
    {
        if (!CanEdit) return;
        // E7-R01: never remove rows a pending search was about to hide or show.
        if (PendingViewChanged("nic se neodebralo")) return;
        SaveSelection();
        // IC-E7: only the selected items that are shown; a selected item hidden by a filter stays in the list.
        var removing = SelectedShown().Select(i => i.Path).ToHashSet(StringComparer.Ordinal);
        int downloads = _items.Count(i => removing.Contains(i.Path) && IsDownloaded(i.Path));
        int removed = _items.RemoveAll(i => removing.Contains(i.Path)); _selectedPaths.ExceptWith(removing); Rebuild();
        if (removed > 0) SetStatus($"Odebráno {removed:N0} položek ze seznamu. Zdrojové soubory zůstaly beze změny." + DownloadsNote(downloads) +
            (HiddenSelected > 0 ? $" Vybrané položky skryté filtrem ({HiddenSelected:N0}) zůstaly v seznamu." : ""));
        ForgetRemoved(downloads);
    }
    internal void ClearImages()
    {
        if (!CanEdit) return;
        int downloads = _items.Count(i => IsDownloaded(i.Path));
        _items.Clear(); _selectedPaths.Clear(); Rebuild(); SetStatus("Seznam vymazán. Zdrojové soubory zůstaly beze změny." + DownloadsNote(downloads));
        ForgetRemoved(downloads);
    }
    private bool IsDownloaded(string path) => _dataDirectory.Length > 0 && PrismUrlImport.IsManaged(_dataDirectory, path);
    private static string DownloadsNote(int downloads) => downloads == 0 ? ""
        : $" Stažené obrázky ({downloads:N0}) už seznam nepotřebuje, Prism je odstraní ze své spravované složky.";
    private void UpdateSummary()
    {
        int errors = _items.Count(HasError);
        _summary.Text = $"{SummaryCounts()}  ·  {errors:N0} chyb  →  {Settings.Conversion.Format.ToString().ToUpperInvariant()}";
        if (Validate(Settings) is { } error) _summary.Text += " · Nastavení: " + error.Message;
        _summary.AccessibleName = _summary.Text; _tips.SetToolTip(_summary, _summary.Text);
    }
    private void UpdateActions()
    {
        Kick();
        _addFiles.Enabled = _addFolder.Enabled = _addUrls.Enabled = _recursive.Enabled = CanEdit;
        _checkFiles.Enabled = CanEdit && _items.Count > 0 && _checkJob is null;
        _remove.Enabled = CanEdit && _visible.Any(i => _selectedPaths.Contains(i.Path));
        _clear.Enabled = CanEdit && _items.Count > 0;
        _settings.Enabled = !_stopping && !_restoreFrozen && _batches.IsQuiescent && !BatchRunning;
        _settings.Basic.Enabled = _settings.Enabled;
        _cancelImport.Enabled = !_stopping && Importing;
        UpdateScopeInfo();
        UpdateBatchActions();
        UpdateItemActions();
        UpdatePresentation();
    }
    private bool CanEdit => !_stopping && !_resolvingAssets && !_restoreFrozen && !Importing && _batches.IsQuiescent && !BatchRunning && _csvJob is null;
    private void SetStatus(string text) { _status.Text = text; _status.AccessibleDescription = text; _lastStatus = text; _tips.SetToolTip(_status, text); }
    private static string Describe(ImageProcessingError error) => error.Message + (error.Detail is null ? "" : " " + error.Detail);
    private static string Details(ImageSourceItem item) => item.Image is { } image
        ? $"{image.Format.ToString().ToUpperInvariant()} · {image.OrientedWidth:N0} × {image.OrientedHeight:N0} px{(image.FrameCount > 1 ? $" · {image.FrameCount} stránek (náhled první)" : "")} · {item.Bytes / 1024d:N1} KiB\r\n{image.BitDepth} bitů · {(image.HasAlpha ? "průhlednost" : "bez průhlednosti")} · {(image.HasColorProfile ? "ICC profil" : "bez ICC profilu")}\r\nÚdaje při importu · náhled respektuje EXIF a sRGB"
        : item.Error is { } error ? Describe(error) : "Informace nejsou dostupné.";
    internal void ApplyTheme(HubTheme theme)
    {
        var colors = ThemeColors.For(theme); bool dark = _dark = theme == HubTheme.Dark;
        var tokens = ControlTokens.For(dark);
        Color background = tokens.Canvas;
        Color surface = tokens.Panel;
        Color accent = ModuleIdentity.For("ImageConverter").AccentFor(dark);
        void Paint(Control control)
        {
            if (control is ModuleBrandHeader) return;
            bool inSidebar = control is ModuleSidebar or ModuleSidebarStack || control.Parent is ModuleSidebarStack;
            control.BackColor = inSidebar || control is TextBoxBase or ComboBox or NumericUpDown or ListView or ListBox or Button or PrismCompareView
                ? surface : background;
            control.ForeColor = control.Enabled ? tokens.Text : tokens.Muted;
            if (control is IAccentControl themed) themed.Accent = accent;
            if (control is Button button) { button.FlatStyle = FlatStyle.Flat; button.FlatAppearance.BorderColor = accent; }
            if (control is ModuleSidebar sidebar) sidebar.ApplyTheme(dark);
            foreach (Control child in control.Controls) Paint(child);
            control.Invalidate();
        }
        _settings.SetThemeApplier(Paint);
        Paint(this);
        _list.ApplyPalette(tokens, accent, dark);
        _preview.Accent = accent;
        UpdateListBorder();
        _summary.BackColor = tokens.Raised;
        _summary.ForeColor = tokens.Muted;
        BackColor = background; ThemeBatchDialogs(theme); ThemeLayout(accent, colors);
    }
    private void UpdateListBorder() => _body.Panel1.BackColor = _list.Focused
        ? ModuleIdentity.For("ImageConverter").AccentFor(_dark) : ControlTokens.For(_dark).Border;

    private ConverterState CurrentState(ImageBatchSettings settings) =>
        new(ConverterProfile.From(_settings.ForStorage(settings)), _batch, _previewSettings, _draft?.Id);

    /// <summary>Autosaves the working draft (never a profile). A store blocked for this session only reports its reason.</summary>
    /// <returns>True when the stored draft equals the current one.</returns>
    private bool SaveSettings(ImageBatchSettings settings)
    {
        var state = CurrentState(settings);
        if (state == _savedState) return true;
        if (Validate(settings) is not null) return false;
        if (_store.BlockReason is { } blocked) { SetStatus(blocked); return false; }
        if (!_store.Save(state, out var saved, out string? error)) throw new IOException(error);
        _savedState = saved;
        // The first save of a new installation attaches the draft to the initial profile it created.
        if (_draft is null && saved.ProfileId is Guid initial && _shutdown is null) RefreshProfiles(attach: initial);
        return true;
    }

    /// <summary>
    /// Prepares closing the module tab (RH-066 RN-02.1) with the same rules as a restore freeze, without freezing: open
    /// advanced settings, a running batch or CSV export keep the tab open, and the working draft is saved first. A draft
    /// that cannot be saved (for example invalid settings) keeps the tab open with the reason; nothing is discarded.
    /// </summary>
    /// <summary>Non-destructive blocker check for two-phase application close (PLAT-F01).</summary>
    internal string? BlockingCloseReason =>
        _stopping ? "Prism se právě ukončuje."
        : _advancedOpen ? "Nejdříve zavřete rozšířená nastavení Prismu."
        : BatchRunning || !_batches.IsQuiescent || _csvJob is not null
            ? "Prism zpracovává dávku nebo export CSV."
        : null;

    internal string? PrepareClose()
    {
        if (_stopping) return "Prism se právě ukončuje.";
        if (_advancedOpen) return "Nejdříve zavřete rozšířená nastavení Prismu.";
        if (BatchRunning || !_batches.IsQuiescent || _csvJob is not null)
            return "Prism zpracovává dávku nebo export CSV. Zavřete ho po jejich dokončení, nebo je nejdřív zrušte v modulu.";
        if (SaveDraftForRestore() is { } problem)
        {
            SetStatus("Pracovní nastavení se nepodařilo uložit, Prism zůstává otevřený. " + problem);
            return "Pracovní nastavení Prismu se nepodařilo uložit, záložka zůstává otevřená. " + problem;
        }
        return null;
    }

    internal Task ShutdownAsync()
    {
        if (_shutdown is not null) return _shutdown;
        // A frozen workspace never writes: the restore may already have replaced its documents.
        if (!_restoreFrozen)
        {
            try { SaveSettings(Settings); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { SetStatus(ex.Message); }
        }
        // IC-E6: the work list is kept also after a restore (it is not restored); a batch running at exit adds its results.
        // A batch still waiting for its start record never starts now; its sources are not saved as interrupted.
        _startingBatch = false;
        var worklist = FinalWorklistAsync(WorklistSnapshotNow(), _batchWork, _runningSources);
        _stopping = true; _timer.Stop(); _saveTimer.Stop(); _pendingPreview = null; _resultDue = null; UpdateActions();
        return _shutdown = Task.WhenAll(_jobs.ShutdownAsync(), worklist);
    }
    internal bool RestoreFrozen => _restoreFrozen;

    /// <summary>
    /// Freezes writing before a data restore. A running batch, CSV export or open advanced settings refuse the restore. The
    /// working draft is saved first, so the restore plans with it and a kept local draft survives; when it cannot be saved
    /// the restore is refused and the draft stays as it is. A store blocked for this session has nothing it could save.
    /// </summary>
    /// <param name="save">False for a workspace created while the module is already frozen: it has no draft of its own yet.</param>
    internal bool TryFreezeForRestore(bool save = true)
    {
        if (_restoreFrozen) return true;
        if (_stopping) return false;
        if (_advancedOpen)
        {
            SetStatus("Před obnovou dat zavřete rozšířená nastavení.");
            return false;
        }
        if (BatchRunning || !_batches.IsQuiescent || _csvJob is not null)
        {
            SetStatus("Před obnovou dat počkejte na dokončení dávky nebo exportu CSV.");
            return false;
        }
        if (save && SaveDraftForRestore() is { } problem)
        {
            SetStatus("Pracovní nastavení se před obnovou dat nepodařilo uložit, obnova se nezahájí. " + problem);
            return false;
        }
        SaveWorklist();
        _restoreFrozen = _store.Frozen = true;
        UpdateActions(); UpdateProfileControls();
        SetStatus("Probíhá obnova dat. Nastavení Prismu je dočasně jen pro čtení.");
        return true;
    }

    /// <summary>
    /// Saves the working draft before a restore is planned (SPB-07E.4), while writers are still allowed, so the plan sees
    /// the saved state and the later freeze has nothing left to save. Returns the reason when the draft cannot be saved.
    /// </summary>
    internal string? SaveDraftForRestore()
    {
        if (_restoreFrozen || _stopping || _store.BlockReason is not null) return null;
        try { return SaveSettings(Settings) ? null : "Nastavení konverze není platné."; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return error.Message; }
    }

    /// <summary>After a restore that was not carried out; documents and revisions are unchanged.</summary>
    internal void UnfreezeAfterRestore()
    {
        if (!_restoreFrozen || _stopping) return;
        _restoreFrozen = _store.Frozen = false;
        MarkWorklist();
        UpdateActions(); UpdateProfileControls();
        SetStatus("Obnova dat neproběhla. Nastavení Prismu lze znovu upravovat.");
    }

    internal void EnsureCanDispose()
    {
        if (!_jobs.IsQuiescent) throw new InvalidOperationException("Načítání nebo náhled ještě používá prostředky modulu.");
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            EnsureCanDispose(); _stopping = true;
            if (_hostForm is not null) { _hostForm.Resize -= HostResized; _hostForm = null; }
            _batches.ActivityChanged -= BatchActivity;
            _draftAssets.Dispose();
            DisposeBatchDialogs(); DisposeLayout(); DisposeWorklist(); DisposeFilter(); _timer.Dispose(); _jobs.Dispose(); _tips.Dispose();
        }
        base.Dispose(disposing);
        if (disposing) { _titleFont.Dispose(); _bodyFont.Dispose(); }
    }
}
