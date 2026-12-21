using System.ComponentModel;
using System.Globalization;
using RadimHub.Archivist;
using RadimHub.Contracts;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// The screen of Archivist: the gallery of one catalogue with search, filters and the detail of the current record, and the
/// diagnostics of the catalogue and its import. Reading, importing and exporting run in the background; every refusal of the
/// data layer is shown as it is and leaves the files alone. This part holds the catalogue, the gallery has its own one.
/// </summary>
internal sealed partial class ArchivistWorkspace : UserControl
{
    internal const int ListMinimum = 240, DetailMinimum = 300, SinglePane = 700;

    private readonly CatalogStore _store;
    private readonly ModuleWork _work, _mediaWork;
    private readonly ToolTip _tips = new();
    private readonly TableLayoutPanel _layout = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
    private readonly ModuleSidebar _sidebar;
    private readonly ModuleSidebarStack _navigation = new() { Padding = new(0, 4, 0, 0) };
    private readonly ModuleNavigationItem _catalogItem = new("Katalog", "\uE8A9") { Name = "ArchivistNavCatalog" };
    private readonly ModuleNavigationItem _diagnosticsItem = new("Diagnostika", "\uE9D9") { Name = "ArchivistNavDiagnostics" };
    private readonly TableLayoutPanel _main = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Margin = Padding.Empty };
    private readonly TableLayoutPanel _header = new() { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, RowCount = 2, Margin = Padding.Empty, Padding = new(16, 12, 16, 8) };
    private readonly Label _title = new() { Name = "ArchivistTitle", Font = new Font("Segoe UI", 13f, FontStyle.Bold), AutoSize = false, Height = 28, AutoEllipsis = true, UseMnemonic = false, Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly Label _state = new() { Name = "ArchivistState", AutoSize = true, AutoEllipsis = true, UseMnemonic = false, Dock = DockStyle.Fill, Margin = new(0, 2, 0, 0) };
    private readonly FluentButton _stop = new() { Name = "ArchivistStop", Text = "Přerušit", Size = new(96, 34), Visible = false, Margin = new(8, 0, 0, 0) };
    private readonly FluentButton _menu = new() { Name = "ArchivistMenu", Text = "Katalog ▾", AccessibleName = "Katalog, nabídka", Size = new(110, 34), Margin = new(8, 0, 0, 0) };
    private readonly FluentButton _create = new() { Name = "ArchivistCreate", Text = "Nový záznam", Primary = true, Size = new(122, 34), Margin = new(8, 0, 0, 0) };
    private readonly TableLayoutPanel _notice = new() { Name = "ArchivistNotice", AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 3, Visible = false, Margin = new(16, 0, 16, 8), Padding = new(10, 4, 6, 4) };
    private readonly Label _noticeText = new() { Name = "ArchivistNoticeText", AutoSize = true, UseMnemonic = false, Anchor = AnchorStyles.Left, Margin = new(0, 6, 6, 6) };
    private readonly FluentButton _reload = new() { Name = "ArchivistReload", Text = "Načíst znovu", Size = new(116, 32), Margin = new(4, 2, 0, 2) };
    private readonly FluentButton _dismiss = new() { Name = "ArchivistDismiss", Text = "✕", AccessibleName = "Zavřít hlášení", Size = new(34, 32), Margin = new(4, 2, 0, 2) };
    private readonly Panel _body = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly RatioSplitContainer _split = new() { Dock = DockStyle.Fill, DefaultRatio = .6, Ratio = .6, FirstMinimum = ListMinimum, SecondMinimum = DetailMinimum, SplitterName = "Dělič galerie a detailu" };
    private readonly ReportView _detail = new("ArchivistDetail", "Detail záznamu") { Dock = DockStyle.Fill };
    private ReportText _detailReport = new();
    private readonly ReportView _diagnostics = new("ArchivistDiagnostics", "Diagnostika katalogu") { Dock = DockStyle.Fill, Visible = false };
    private readonly Panel _empty = new() { Name = "ArchivistEmpty", Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty, Visible = false };
    private readonly TableLayoutPanel _welcome = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Location = new(16, 16), Margin = Padding.Empty };
    private readonly Label _welcomeTitle = new() { Text = "Zatím není otevřený žádný katalog", Font = new Font("Segoe UI", 13f, FontStyle.Bold), AutoSize = true, UseMnemonic = false, Margin = new(0, 0, 0, 6) };
    private readonly Label _welcomeText = new() { AutoSize = true, UseMnemonic = false, Margin = new(0, 0, 0, 14) };
    private readonly FluentButton _welcomeImport = new() { Name = "ArchivistWelcomeImport", Text = "Importovat z PostcardCollectoru 1.7.0…", Size = new(310, 38), Primary = true };
    private readonly FluentButton _welcomeNew = new() { Name = "ArchivistWelcomeNew", Text = "Vytvořit prázdný katalog…", Size = new(310, 38) };
    private readonly FluentButton _welcomeOpen = new() { Name = "ArchivistWelcomeOpen", Text = "Otevřít existující katalog…", Size = new(310, 38) };
    private readonly WorkspaceBackdrop _backdrop;
    private readonly System.Windows.Forms.Timer _slow = new() { Interval = 400 };
    private readonly CancellationTokenSource _closing = new();
    private DialogTheme _look = new(true);
    private Form? _window;
    private OpenCatalog? _catalog;
    private CatalogIndex? _index;
    private bool _dialog, _checking, _started, _cancelable, _frozen;

    public ArchivistWorkspace(CatalogStore store, ITaskService tasks)
    {
        _store = store;
        (_work, _mediaWork) = (new(tasks), new(tasks));
        _gallery = new(_selection);
        _profile = new() { Dock = DockStyle.Fill };
        Name = "ArchivistWorkspace";
        SuspendLayout(); // a layout before the controls are in place would use up the automatic scaling
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10f);
        MinimumSize = new(ModuleLayoutTokens.SidebarWidth + 520, 460); // the list and the description of the managers side by side

        _navigation.Controls.AddRange([_catalogItem, _mapItem, _collectionsItem, _wishlistItem, _tagsItem, _placesItem, _printItem, _statsItem, _diagnosticsItem, _settingsItem]);
        _sidebar = new ModuleSidebar(new ModuleBrandHeader(ArchivistModule.Id, "Heritage", "Katalog pohlednic a dokumentů"), _navigation);

        _header.ColumnStyles.Add(new(SizeType.Percent, 100)); _header.ColumnStyles.Add(new(SizeType.AutoSize)); _header.ColumnStyles.Add(new(SizeType.AutoSize)); _header.ColumnStyles.Add(new(SizeType.AutoSize));
        _header.Controls.Add(_title, 0, 0); _header.Controls.Add(_state, 0, 1); _header.Controls.Add(_stop, 1, 0); _header.Controls.Add(_create, 2, 0); _header.Controls.Add(_menu, 3, 0);
        _header.SetRowSpan(_stop, 2); _header.SetRowSpan(_create, 2); _header.SetRowSpan(_menu, 2);
        _notice.ColumnStyles.Add(new(SizeType.Percent, 100)); _notice.ColumnStyles.Add(new(SizeType.AutoSize)); _notice.ColumnStyles.Add(new(SizeType.AutoSize));
        _notice.Controls.Add(_noticeText, 0, 0); _notice.Controls.Add(_reload, 1, 0); _notice.Controls.Add(_dismiss, 2, 0);

        BuildGallery();
        BuildEditing();
        BuildManaging();
        BuildMediaLayer();
        BuildPortfolio();
        BuildMapLayer();
        BuildPrintLayer();
        BuildSettings();
        BuildDetail();
        _welcome.Controls.Add(_welcomeTitle); _welcome.Controls.Add(_welcomeText); _welcome.Controls.Add(_welcomeImport); _welcome.Controls.Add(_welcomeNew); _welcome.Controls.Add(_welcomeOpen);
        _empty.Controls.Add(_welcome);
        _body.Controls.AddRange([_split, _mapView, _collections, _tagPage, _placePage, _statsView, _diagnostics, _empty]);

        _main.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (int i = 0; i < 5; i++) _main.RowStyles.Add(new(SizeType.AutoSize));
        _main.RowStyles.Add(new(SizeType.Percent, 100));
        _main.Controls.Add(_header, 0, 0); _main.Controls.Add(_tools, 0, 1); _main.Controls.Add(_filters, 0, 2); _main.Controls.Add(_chips, 0, 3); _main.Controls.Add(_notice, 0, 4); _main.Controls.Add(_body, 0, 5);
        _layout.ColumnStyles.Add(new(SizeType.Absolute, ModuleLayoutTokens.SidebarWidth)); // scaled with the screen
        _layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        _layout.RowStyles.Add(new(SizeType.Percent, 100));
        _layout.Controls.Add(_sidebar, 0, 0); _layout.Controls.Add(_main, 1, 0);
        Controls.Add(_layout);

        _backdrop = new WorkspaceBackdrop(_empty, ArchivistModule.Id);
        _tips.SetToolTip(_menu, "Otevřít, importovat, založit nebo exportovat katalog");
        _tips.SetToolTip(_reload, "Otevřít katalog znovu z disku (F5)");

        _catalogItem.Click += (_, _) => _ = NavigateGuarded(Place.Catalog);
        _diagnosticsItem.Click += (_, _) => _ = NavigateGuarded(Place.Diagnostics);
        _menu.Click += (_, _) => ShowMenu();
        _welcomeOpen.Click += async (_, _) => await OpenOther();
        _welcomeImport.Click += (_, _) => ImportFile();
        _welcomeNew.Click += async (_, _) => await CreateNew();
        _reload.Click += async (_, _) => await Reload();
        _dismiss.Click += (_, _) => ShowNotice(null);
        _stop.Click += (_, _) => _work.Cancel();
        _slow.Tick += (_, _) => { _slow.Stop(); _stop.Visible = _work.Busy && _cancelable; };
        _main.SizeChanged += (_, _) => UpdateMetrics();
        DpiChangedAfterParent += (_, _) => UpdateMetrics();
        VisibleChanged += (_, _) => CheckOutside();
        ApplyTheme(dark: true);
        ShowState();
        ResumeLayout(true);
    }

    internal OpenCatalog? Catalog => _catalog;
    internal CatalogStore Store => _store;
    internal bool Busy => _work.Busy;
    internal bool Checking => _checking;
    internal ReportView Detail => _detail;
    /// <summary>What the detail says: the record that is shown, or why there is none.</summary>
    internal ReportText DetailReport => _detailReport;
    internal RecordProfile Profile => _profile;
    internal ReportView Diagnostics => _diagnostics;
    internal string StateText => _state.Text;
    internal string? NoticeText => _notice.Visible ? _noticeText.Text : null;

    /// <summary>Test seams instead of the system dialogs; null opens the real one.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<IWin32Window, string?>? PickFile { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<IWin32Window, string?>? PickFolder { get; set; }
    /// <summary>Test seam: what the disk says about the media folder, for one that does not answer.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string?, MediaFolderState> CheckMedia { get; set; } = CatalogStore.CheckMediaFolder;
    /// <summary>Test seam: called between a finished write and the preparation of its display.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Action? AfterWrite { get; set; }
    /// <summary>Test seam: shows a dialog of the module instead of <see cref="Form.ShowDialog(IWin32Window)"/>.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<Form, DialogResult>? ShowOverride { get; set; }

    /// <summary>Why the tab has to stay open, or null.</summary>
    public string? CloseRefusal => _dialog ? "Heritage má otevřené dialogové okno. Dokončete ho nebo zavřete."
        : _work.Busy ? "Heritage ještě dokončuje operaci s katalogem."
        : _mediaWork.Busy ? "Heritage ještě pracuje s médii. Počkejte na konec, nebo operaci přerušte v Nastavení." : null;

    /// <summary>Nothing new may start: an operation runs, a dialog waits for its answer, or data are being restored.</summary>
    private bool Blocked => _work.Busy || _dialog || _frozen;

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        _window ??= FindForm();
        if (_window != null) { _window.Activated -= WindowActivated; _window.Activated += WindowActivated; }
        OpenLast();
    }

    private async void OpenLast()
    {
        if (_started || _frozen || !IsHandleCreated) return;
        _started = true;
        // A restore replaces all catalogues but not this note of the computer, and a new computer has none.
        var names = _store.Names();
        string? last = _store.Last;
        bool gone = names.Count > 0 && (last == null || !names.Contains(last, StringComparer.OrdinalIgnoreCase));
        if (gone && names.Count == 1) await Open(names[0]);
        else if (gone) { if (last != null) ShowNotice($"Naposledy otevřený katalog „{CatalogText.OneLine(last, 60)}“ v tomto profilu už není. Otevřete jiný.", error: false); }
        else if (last != null && names.Count == 0 && _store.Problem == null) ShowNotice($"Naposledy otevřený katalog „{CatalogText.OneLine(last, 60)}“ v tomto profilu už není. Není tu teď žádný katalog.", error: false);
        else if (last != null) await Open(last);
        if (!IsDisposed && !_frozen) RemindRestore();
    }

    /// <summary>
    /// Before a restore of the application, which ends by a restart without saving. False refuses the restore and changes
    /// nothing: a draft with changes belongs to the user, and a running operation or an open dialog first has to finish.
    /// Waiting for a running save here would stop the thread that the save needs for its end.
    /// </summary>
    internal bool TryFreeze()
    {
        if (Blocked || _mediaWork.Busy || DraftDirty) return false;
        _frozen = true;
        _openMenu?.Close();
        _rememberLater = _remember.Enabled;
        _remember.Stop();
        Enabled = false;
        return true;
    }

    /// <summary>The restore did not happen: the screen goes on where it was.</summary>
    internal void Thaw()
    {
        if (!_frozen || IsDisposed) return;
        _frozen = false;
        Enabled = true;
        if (_rememberLater) Remember();
        OpenLast();
        CheckOutside();
    }
    private bool _rememberLater;

    private void WindowActivated(object? sender, EventArgs e)
    {
        _thumbs?.InvalidateStamps();
        if (_catalog != null && _place == Place.Catalog) { _gallery.Invalidate(); _imageStrip.Invalidate(); }
        CheckOutside();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (Blocked) return base.ProcessCmdKey(ref msg, keyData);
        if (EditingKey(keyData)) return true;
        if (_paneOpen && !_editing && _place == Place.Catalog && keyData is Keys.Escape or (Keys.Alt | Keys.Left))
        {
            ReturnToGallery();
            return true;
        }
        if (!_editing && !_paneOpen && _place == Place.Catalog && _selection.Count > 0 && !_search.Focused && keyData == Keys.Escape)
        {
            ClearSelection();
            return true;
        }
        if (Collection != null && !_editing && keyData is Keys.Escape or (Keys.Alt | Keys.Left))
        {
            BackToCollections();
            return true;
        }
        switch (keyData)
        {
            case Keys.Control | Keys.O: _ = OpenOther(); return true;
            case Keys.Control | Keys.I: ImportFile(); return true;
            case Keys.Control | Keys.F when _tools.Visible: _search.Focus(); _search.SelectAll(); return true;
            case Keys.F5: _ = Reload(); return true;
            default: return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    // ---- Operations ---------------------------------------------------------------------------------------------------

    private ModuleMenu? _openMenu;

    internal ModuleMenu BuildMenu()
    {
        bool ready = !Blocked, open = _catalog != null;
        var menu = new ModuleMenu(_look);
        menu.Add("ArchivistMenuOpen", "Otevřít katalog…", () => _ = OpenOther(), "Ctrl+O", ready);
        menu.Add("ArchivistMenuImport", "Importovat z PostcardCollectoru 1.7.0…", ImportFile, "Ctrl+I", ready);
        menu.Add("ArchivistMenuNew", "Nový katalog…", () => _ = CreateNew(), enabled: ready);
        menu.Items.Add(new ToolStripSeparator());
        menu.Add("ArchivistMenuExport", "Exportovat kopii katalogu…", () => _ = ExportCopy(), enabled: ready && open);
        menu.Add("ArchivistMenuMedia", "Složka médií…", ChooseMedia, enabled: ready && open);
        menu.Add("ArchivistMenuFromImages", "Založit záznamy z obrázků…", () => _ = CreateRecordsFromImagesAsync(), enabled: ready && open);
        menu.Add("ArchivistMenuMediaDiag", "Diagnostika a párování obrázků…", () => _ = OpenMediaDiagnosticsAsync(), enabled: ready && open);
        menu.Add("ArchivistMenuRenameImages", "Sjednotit názvy obrázků (R3)…", () => _ = OpenRenameImagesAsync(_paneOpen ? RenameScope.CurrentRecord : _selection.Count > 0 ? RenameScope.SelectedRecords : RenameScope.WholeCatalog), enabled: ready && open);
        menu.Add("ArchivistMenuReload", "Načíst znovu z disku", () => _ = Reload(), "F5", ready && open);
        return menu;
    }

    private void ShowMenu() => OpenMenu(BuildMenu(), _menu, new(_menu.Width, _menu.Height), ToolStripDropDownDirection.BelowLeft);

    private void OpenMenu(ModuleMenu menu, Control at, Point point, ToolStripDropDownDirection direction)
    {
        _openMenu?.Dispose();
        _openMenu = menu;
        menu.Show(at, point, direction);
    }

    /// <summary>One version of a catalogue with everything that the screen asks it for, prepared outside the UI thread.</summary>
    private sealed record Loaded(OpenCatalog Open, CatalogIndex Index, CatalogQuery Query, IReadOnlyList<CatalogEntry> Results);

    private static Loaded Prepare(OpenCatalog open, CatalogQuery query, CancellationToken token)
    {
        var index = new CatalogIndex(open.Catalog, token);
        return new(open, index, query, index.Search.Run(query, token));
    }

    /// <summary>
    /// After a write, only showing its result can still fail. Such a failure must not sound as if nothing had been saved, or
    /// the user would do the same again.
    /// </summary>
    private Loaded PrepareWritten(OpenCatalog written, CatalogQuery query)
    {
        try { AfterWrite?.Invoke(); return Prepare(written, query, CancellationToken.None); }
        catch (Exception error) { throw new MigrationException("notShown", NotShown, error) { Published = true }; }
    }
    private const string NotShown = "Změna je uložená, ale její zobrazení selhalo. Načtěte katalog znovu.";

    /// <summary>The same catalogue keeps its filters; another one starts with everything, only the order stays.</summary>
    private CatalogQuery QueryFor(string name) => _catalog?.Name == name ? _query : _query.Reset();

    internal async Task Open(string name)
    {
        if (!await LeaveDraft() || name != _catalog?.Name && !await LeavePrintSettings()) return;
        var query = QueryFor(name);
        await Run("Otevření katalogu", $"Otevírám katalog {name}", (token, _) =>
        {
            var open = _store.Open(name);
            token.ThrowIfCancellationRequested();
            return Prepare(open, query, token);
        }, ShowCatalog);
    }

    /// <summary>Opens the same catalogue again. When that fails, the shown content stays and the notice says why.</summary>
    internal async Task Reload() { if (_catalog is { } current) await Open(current.Name); }

    internal async Task OpenOther()
    {
        if (Blocked || !await LeaveDraft()) return;
        var names = _store.Names();
        if (names.Count == 0) { ShowNotice("V tomto profilu zatím není žádný katalog.", error: false); return; }
        using var dialog = new OpenDialog(_look, names, _catalog?.Name);
        if (Ask(dialog) == DialogResult.OK && dialog.CatalogName is { } name) await Open(name);
    }

    internal async Task CreateNew()
    {
        if (Blocked || !await LeaveDraft() || !await LeavePrintSettings()) return;
        // Asked before a name is looked for: no name would help a store that is damaged or full (AR07A-RV-03).
        if (_store.CreationProblem() is { } problem) { ShowNotice(problem); return; }
        using var dialog = new NameDialog(_look, _store.SuggestName(), _store.NameProblem);
        if (Ask(dialog) != DialogResult.OK) return;
        string name = dialog.CatalogName;
        var query = QueryFor(name);
        // Once the catalogue is on the disk, only a failure can stop it from being shown.
        await Run("Založení katalogu", "Zakládám prázdný katalog", (token, _) => PrepareWritten(_store.CreateEmpty(name, token), query), ShowCatalog);
    }

    internal async void ImportFile()
    {
        if (Blocked || !await LeaveDraft() || !await LeavePrintSettings()) return;
        if (_store.CreationProblem(3) is { } problem) { ShowNotice(problem); return; }
        using var dialog = new ImportDialog(_look, _store, _work, PickFile ?? AskFile);
        if (Ask(dialog) != DialogResult.OK || dialog.Result is not { } open || dialog.ResultIndex is not { } index) { CheckOutside(); return; }
        var query = QueryFor(open.Name);
        ShowCatalog(new(open, index, query, index.Search.Run(query)));
        ShowNotice($"Import dokončen: {CatalogText.Records(index.Records)}" + (index.OpenConflicts > 0 ? $", {CatalogText.Count(index.OpenConflicts, "konflikt", "konflikty", "konfliktů")} k rozhodnutí" : "") + ". Podrobnosti jsou v Diagnostice.", error: false);
    }

    internal async Task ExportCopy()
    {
        if (_catalog is not { } open || Blocked) return;
        string? parent;
        _dialog = true;
        try { parent = (PickFolder ?? AskFolder)(this); } finally { _dialog = false; }
        if (parent == null) return;
        string name = $"{open.Name} – export {DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}", target = Path.Combine(parent, name);
        for (int i = 2; Path.Exists(target); i++) target = Path.Combine(parent, $"{name} ({i})");
        await Run("Export katalogu", "Exportuji katalog", (token, _) => { _store.Export(open, target, token); return target; },
            done => ShowNotice($"Katalog je zkopírovaný do složky „{done}“. Obrázky součástí exportu nejsou." + (DraftDirty ? " Rozepsané změny v něm také nejsou." : ""), error: false));
    }

    /// <summary>The folder with the originals belongs to this computer, not to the catalogue, so it can change also during an edit.</summary>
    internal void ChooseMedia()
    {
        if (_catalog is not { } open || Blocked) return;
        using (var dialog = new MediaDialog(_look, _store, open.Name, PickFolder ?? AskMedia, CheckMedia)) Ask(dialog);
        _thumbs?.ClearMemory();
        _gallery.Invalidate();
        RefreshRecordImages();
        ShowMedia();
        if (_place == Place.Settings) ShowSettings();
    }

    /// <summary>The state of the media folder for the diagnostics. The disk answers in the background, or never.</summary>
    private async void ShowMedia()
    {
        if (_catalog is not { } open) return;
        string? folder = _store.MediaFolder(open.Name);
        int turn = ++_mediaTurn;
        Say(folder == null ? "Nenastavena" : $"{folder} – ověřuji dostupnost…");
        if (folder == null) return;
        var state = await Task.Run(() => CheckMedia(folder));
        if (!IsDisposed && turn == _mediaTurn) Say($"{folder} – {(state switch { MediaFolderState.Available => "dostupná", MediaFolderState.Missing => "teď není dostupná", MediaFolderState.Refused => "nejde použít", _ => "bez přístupu" })}");

        void Say(string text) { if (_mediaText == text) return; _mediaText = text; ShowDiagnostics(); }
    }
    private string _mediaText = "Nenastavena";
    private int _mediaTurn;

    private void ShowDiagnostics() { if (_catalog != null) _diagnostics.Show(CatalogText.Diagnostics(_catalog, _index!, _store.Unfinished, _mediaText)); }

    /// <summary>How the last operation that writes ended. Saved also when only a later step failed, see <see cref="MigrationException.Published"/>.</summary>
    private enum Outcome { NotSaved, Uncertain, SavedBefore, Saved }
    private Outcome _outcome;

    /// <returns>True when the work succeeded and its result is shown.</returns>
    private async Task<bool> Run<T>(string task, string text, Func<CancellationToken, IProgress<double>, T> work, Action<T> done)
    {
        if (_work.Busy || _frozen || IsDisposed) return false;
        ShowNotice(null);
        _last = "";
        _outcome = Outcome.NotSaved;
        bool worked = false;
        try
        {
            var running = _work.Run(task, work);
            _cancelable = true;
            _state.Text = text + "…";
            _header.Visible = true;
            _welcome.Visible = _catalog != null;
            _slow.Start();
            UpdateCommands();
            T result = await running;
            worked = true;
            _outcome = Outcome.Saved;
            if (IsDisposed) return true;
            done(result); // first the result: restoring the state before it would show the page for no catalogue for a moment
            Finish();
            return true;
        }
        catch (OperationCanceledException) { if (!IsDisposed) { Finish(); ShowNotice("Operace byla zrušena, nic se nezměnilo.", error: false); } }
        catch (Exception error)
        {
            var refusal = error as MigrationException;
            if (!worked) _outcome = refusal is { Published: true } ? Outcome.Saved : refusal?.Code is "saveUncertain" ? Outcome.Uncertain : refusal?.Code is "alreadySaved" ? Outcome.SavedBefore : Outcome.NotSaved;
            if (!IsDisposed)
            {
                Finish();
                ShowNotice(worked ? "Operace se dokončila, ale její výsledek se nepodařilo zobrazit. Načtěte katalog znovu." : ModuleWork.Describe(error),
                    reload: _catalog != null && (worked || refusal is { Published: true } or { Code: "saveUncertain" or "alreadySaved" or "changedOutside" or "recordMissing" }));
            }
        }
        return false;

        void Finish() { _slow.Stop(); _stop.Visible = _cancelable = false; ShowState(); }
    }

    private DialogResult Ask(Form dialog)
    {
        _dialog = true;
        try { return ShowOverride?.Invoke(dialog) ?? dialog.ShowDialog(FindForm()); }
        finally { _dialog = false; }
    }

    private static string? AskFile(IWin32Window owner)
    {
        using var dialog = new OpenFileDialog { Title = "Export PostcardCollectoru 1.7.0", Filter = "Export JSON (*.json)|*.json|Všechny soubory (*.*)|*.*", CheckFileExists = true, RestoreDirectory = true, AddToRecent = false };
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.FileName : null;
    }

    private static string? AskFolder(IWin32Window owner)
    {
        using var dialog = new FolderBrowserDialog { Description = "Kam exportovat katalog? Vznikne tam nová složka.", UseDescriptionForTitle = true, ShowNewFolderButton = true, AddToRecent = false };
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.SelectedPath : null;
    }

    private static string? AskMedia(IWin32Window owner)
    {
        using var dialog = new FolderBrowserDialog { Description = "Složka s originály obrázků", UseDescriptionForTitle = true, ShowNewFolderButton = false, AddToRecent = false };
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.SelectedPath : null;
    }

    // ---- Content ------------------------------------------------------------------------------------------------------

    private void ShowCatalog(Loaded done) => ShowCatalog(done, null);

    /// <param name="goTo">The record to show, also when the filters hide it from the gallery.</param>
    private void ShowCatalog(Loaded done, string? goTo)
    {
        bool same = _catalog?.Name == done.Open.Name, changed = _query != done.Query && same;
        (_catalog, _index) = (done.Open, done.Index);
        if (!same) { _collectionId = null; _catalogResults = []; _catalogSelection = []; _catalogCurrent = null; _place = Place.Catalog; _paneOpen = _warningsOnly = false; _aside = _origin = null; _query = done.Query; _selection.Reset(); _gallery.ResetFlips(); _thumbs?.ClearMemory(); }
        ShowDiagnostics();
        ShowMedia();
        _filters.Fill(done.Index.Search);
        ShowQuery();
        ShowResults(done.Results, page: null, goTo);
        ShowManager();
        ShowState();
        CheckPendingRenameJournal();
        if (changed) _ = Answer(); // the user typed while the catalogue was being read
        if (!same && _place == Place.Catalog && done.Index.Records > 0 && ContainsFocus) _gallery.Focus();
    }

    internal void Navigate(bool diagnostics) => Navigate(diagnostics ? Place.Diagnostics : Place.Catalog);

    private void ShowState()
    {
        bool open = _catalog != null;
        if (!open)
        {
            bool others = _store.Names().Count > 0;
            _title.Text = "";
            _state.Text = "";
            _welcomeOpen.Visible = others;
            _welcomeText.Text = _store.Problem ?? "Sbírku z PostcardCollectoru 1.7.0 převedete importem jejího exportu JSON.\nPůvodní soubor ani původní aplikace se nezmění.";
        }
        else
        {
            _title.Text = _catalog!.Name;
            _tips.SetToolTip(_title, _catalog.Name);
            _state.Text = string.Join(" · ", new[] { CatalogText.Records(_index!.Records), CatalogText.Origin(_catalog.Origin), _index.OpenConflicts > 0 ? CatalogText.Count(_index.OpenConflicts, "konflikt", "konflikty", "konfliktů") + " k rozhodnutí" : "", _last }.Where(p => p.Length > 0));
        }
        // Without a catalogue the page speaks for itself; the header appears only to say what is being done.
        _empty.Visible = !open && _place != Place.Settings;
        _welcome.Visible = true; // after its page, so that it does not appear for a moment
        _header.Visible = open;
        _menu.Visible = open;
        _create.Visible = open && Manager == null && _place is not (Place.Labels or Place.Settings); // a page with its own new things would offer two of them
        _split.Visible = open && _place == Place.Catalog && !FiltersOnly;
        _mapView.Visible = open && _place == Place.Map;
        ShowLate(ref _printPage, MakePrintPage, open && _place == Place.Labels);
        _statsView.Visible = open && _place == Place.Stats;
        _diagnostics.Visible = open && _place == Place.Diagnostics;
        ShowLate(ref _settingsPage, MakeSettingsPage, _place == Place.Settings);
        foreach (var place in (Place[])[Place.Collections, Place.Tags, Place.Places]) ManagerOf(place)!.Visible = open && _place == place;
        ScopeHeader();
        ArrangePanes();
        ShowTools();
        ShowNavigation();
        UpdateCommands();
        _backdrop.Update();
    }

    /// <summary>
    /// AR-08C: the pages with many choices are made when they are first needed. Every list of choices costs milliseconds of
    /// the UI thread, and the window would not answer for longer than a second when the module opens.
    /// </summary>
    private T Late<T>(T page) where T : Control
    {
        // The module is scaled once, when it opens, so a later page is scaled here.
        var host = new Panel { Margin = Padding.Empty, Visible = false };
        host.Controls.Add(page);
        host.Scale(new SizeF(DeviceDpi / 96f, DeviceDpi / 96f));
        host.Dock = DockStyle.Fill;
        _body.Controls.Add(host);
        return page;
    }

    private static void ShowLate<T>(ref T? page, Func<T> make, bool visible) where T : Control
    {
        if (page == null && !visible) return;
        (page ??= make()).Parent!.Visible = visible;
    }

    private void UpdateCommands()
    {
        bool ready = !_work.Busy;
        foreach (var button in (FluentButton[])[_menu, _create, _edit, _delete, _welcomeImport, _welcomeNew, _welcomeOpen, _reload])
        {
            button.Enabled = ready;
            _look.Apply(button, button == _reload ? _look.Tokens.Panel : _look.Tokens.Canvas);
        }
        _edit.Enabled = _delete.Enabled = _editGeo.Enabled = _printRecord.Enabled = ready && ShownEntry != null;
        foreach (var button in (FluentButton[])[_edit, _delete, _editGeo, _printRecord]) _look.Apply(button, _look.Tokens.Canvas);
        _printPage?.Allow(ready);
        foreach (var item in (ModuleNavigationItem[])[_mapItem, _collectionsItem, _wishlistItem, _tagsItem, _placesItem, _printItem, _statsItem, _diagnosticsItem]) item.Enabled = _catalog != null;
        foreach (var button in (FluentButton[])[_batch, _acquired]) { button.Enabled = ready; _look.Apply(button, _look.Tokens.Canvas); }
        foreach (var page in (ManagerView[])[_collections, _tagPage, _placePage]) page.Allow(ready);
    }

    private void ShowNotice(string? text, bool error = true, bool reload = false)
    {
        _noticeText.Text = text ?? "";
        _noticeText.ForeColor = error ? _look.Tokens.Error : _look.Tokens.Text;
        _noticeText.Tag = error;
        _reload.Visible = reload;
        _notice.Visible = text != null;
        UpdateMetrics();
        if (text != null) _noticeText.AccessibilityObject.RaiseAutomationNotification(System.Windows.Forms.Automation.AutomationNotificationKind.Other, System.Windows.Forms.Automation.AutomationNotificationProcessing.ImportantMostRecent, text);
    }

    /// <summary>
    /// When the user returns to the screen: a catalogue changed by somebody else must not look current. The files are read in
    /// the background, one check at a time. A result for a catalogue that is no longer the shown one is thrown away.
    /// </summary>
    internal async void CheckOutside()
    {
        if (_catalog is not { } open || !Visible || Blocked || _checking || IsDisposed || _reload.Visible && _notice.Visible) return;
        _checking = true;
        try
        {
            var state = await Task.Run(() => _store.CheckOutside(open, _closing.Token));
            if (IsDisposed || _work.Busy || !ReferenceEquals(open, _catalog)) return;
            if (state == OutsideState.Changed) ShowNotice("Soubory katalogu se změnily mimo Heritage. Zobrazený obsah už nemusí být platný.", reload: true);
        }
        catch (OperationCanceledException) { }
        finally { _checking = false; }
    }

    private void UpdateMetrics()
    {
        ArrangePanes();
        int wide = Math.Max(120, _main.ClientSize.Width - LogicalToDeviceUnits(64));
        _noticeText.MaximumSize = new(Math.Max(120, wide - LogicalToDeviceUnits(_reload.Visible ? 170 : 50)), 0);
        _welcomeText.MaximumSize = new(wide, 0);
    }

    public void ApplyTheme(bool dark)
    {
        _look = new(dark);
        var tokens = _look.Tokens;
        BackColor = tokens.Canvas;
        ForeColor = tokens.Text;
        _sidebar.ApplyTheme(dark);
        _navigation.BackColor = tokens.Panel;
        _state.ForeColor = tokens.Muted;
        _catalogItem.ApplyTheme(ArchivistModule.Id, dark);
        _diagnosticsItem.ApplyTheme(ArchivistModule.Id, dark);
        foreach (Control surface in (Control[])[_main, _header, _body, _empty, _welcome, _split.First, _split.Second]) surface.BackColor = tokens.Canvas;
        _title.ForeColor = _welcomeTitle.ForeColor = tokens.Text;
        _welcomeText.ForeColor = tokens.Muted;
        _notice.BackColor = tokens.Panel;
        _noticeText.ForeColor = _noticeText.Tag is true ? tokens.Error : tokens.Text;
        _look.Apply(_stop, tokens.Canvas);
        _look.Apply(_dismiss, tokens.Panel);
        ThemeGallery();
        ThemeManaging();
        ThemeMediaLayer();
        ThemeMapLayer();
        ThemePrintLayer();
        ThemeSettings();
        _editor.ApplyTheme(_look);
        _split.ApplyTheme(tokens, _look.Accent);
        _detail.ApplyTheme(tokens, _look.Ink, dark);
        _diagnostics.ApplyTheme(tokens, _look.Ink, dark);
        _backdrop.ApplyTheme(dark);
        UpdateCommands();
        Invalidate(true);
    }

    protected override void Dispose(bool disposing)
    {
        Font[] fonts = [Font, _title.Font, _welcomeTitle.Font];
        if (disposing)
        {
            if (_window != null) _window.Activated -= WindowActivated;
            _closing.Cancel(); // not disposed: a running check may still look at it
            _slow.Dispose();
            _backdrop.Dispose();
            _tips.Dispose();
            _openMenu?.Dispose();
            CloseMapLayer();
            CloseMediaLayer();
            CloseGallery();
        }
        base.Dispose(disposing);
        if (disposing) foreach (Font font in fonts) font.Dispose();
    }
}
