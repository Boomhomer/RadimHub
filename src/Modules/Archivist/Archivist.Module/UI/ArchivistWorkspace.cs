using System.ComponentModel;
using System.Globalization;
using RadimHub.Archivist;
using RadimHub.Contracts;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// The first working screen of Archivist (AR-04): the records of one catalogue with a read-only detail, and the diagnostics
/// of the catalogue and its import. Reading, importing and exporting run in the background; every refusal of the data layer
/// is shown as it is and leaves the files alone.
/// </summary>
internal sealed class ArchivistWorkspace : UserControl
{
    internal const int RowHeight = 46, ListMinimum = 230, DetailMinimum = 280;

    private readonly CatalogStore _store;
    private readonly ModuleWork _work;
    private readonly ToolTip _tips = new();
    private readonly TableLayoutPanel _layout = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
    private readonly ModuleSidebar _sidebar;
    private readonly ModuleSidebarStack _navigation = new() { Padding = new(0, 4, 0, 0) };
    private readonly ModuleNavigationItem _catalogItem = new("Katalog", "\uE8A9") { Name = "ArchivistNavCatalog" };
    private readonly ModuleNavigationItem _diagnosticsItem = new("Diagnostika", "\uE9D9") { Name = "ArchivistNavDiagnostics" };
    private readonly Label _footer = new() { Name = "ArchivistDevelopment", Text = "Vývojová verze. Katalogy zatím nejsou součástí zálohy.", Font = new Font("Segoe UI", 9f), UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft };
    private readonly TableLayoutPanel _main = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = Padding.Empty };
    private readonly TableLayoutPanel _header = new() { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 2, Margin = Padding.Empty, Padding = new(16, 12, 16, 8) };
    private readonly Label _title = new() { Name = "ArchivistTitle", Font = new Font("Segoe UI", 13f, FontStyle.Bold), AutoSize = true, AutoEllipsis = true, UseMnemonic = false, Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly Label _state = new() { Name = "ArchivistState", AutoSize = true, AutoEllipsis = true, UseMnemonic = false, Dock = DockStyle.Fill, Margin = new(0, 2, 0, 0) };
    private readonly FluentButton _stop = new() { Name = "ArchivistStop", Text = "Přerušit", Size = new(96, 34), Visible = false, Margin = new(8, 0, 0, 0) };
    private readonly FlowLayoutPanel _toolbar = new() { Name = "ArchivistToolbar", AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new(13, 0, 13, 8) };
    private readonly FluentButton _open = new() { Name = "ArchivistOpenButton", Text = "Otevřít…", Size = new(100, 34) };
    private readonly FluentButton _import = new() { Name = "ArchivistImportButton", Text = "Importovat…", Size = new(116, 34) };
    private readonly FluentButton _new = new() { Name = "ArchivistNewButton", Text = "Nový katalog…", Size = new(128, 34) };
    private readonly FluentButton _export = new() { Name = "ArchivistExportButton", Text = "Exportovat…", Size = new(116, 34) };
    private readonly TableLayoutPanel _notice = new() { Name = "ArchivistNotice", AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 3, Visible = false, Margin = new(16, 0, 16, 8), Padding = new(10, 4, 6, 4) };
    private readonly Label _noticeText = new() { Name = "ArchivistNoticeText", AutoSize = true, UseMnemonic = false, Anchor = AnchorStyles.Left, Margin = new(0, 6, 6, 6) };
    private readonly FluentButton _reload = new() { Name = "ArchivistReload", Text = "Načíst znovu", Size = new(116, 32), Margin = new(4, 2, 0, 2) };
    private readonly FluentButton _dismiss = new() { Name = "ArchivistDismiss", Text = "✕", AccessibleName = "Zavřít hlášení", Size = new(34, 32), Margin = new(4, 2, 0, 2) };
    private readonly Panel _body = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly RatioSplitContainer _split = new() { Dock = DockStyle.Fill, DefaultRatio = .4, Ratio = .4, FirstMinimum = ListMinimum, SecondMinimum = DetailMinimum, SplitterName = "Dělič seznamu a detailu" };
    private readonly ListBox _list = new() { Name = "ArchivistList", AccessibleName = "Záznamy katalogu", Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, DrawMode = DrawMode.OwnerDrawFixed, IntegralHeight = false, Margin = Padding.Empty };
    private readonly ReportView _detail = new("ArchivistDetail", "Detail záznamu") { Dock = DockStyle.Fill };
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
    private Font? _bold;
    private Form? _window;
    private OpenCatalog? _catalog;
    private CatalogIndex? _index;
    private bool _showDiagnostics, _dialog, _checking, _filling, _started, _cancelable;

    public ArchivistWorkspace(CatalogStore store, ITaskService tasks)
    {
        _store = store;
        _work = new(tasks);
        Name = "ArchivistWorkspace";
        SuspendLayout(); // a layout before the controls are in place would use up the automatic scaling
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10f);
        MinimumSize = new(ModuleLayoutTokens.SidebarWidth + ListMinimum + DetailMinimum + 10, 420);

        _navigation.Controls.AddRange([_catalogItem, _diagnosticsItem]);
        _sidebar = new ModuleSidebar(new ModuleBrandHeader(ArchivistModule.Id, "Archivist", "Katalog pohlednic a dokumentů"), _navigation, _footer);

        _header.ColumnStyles.Add(new(SizeType.Percent, 100)); _header.ColumnStyles.Add(new(SizeType.AutoSize));
        _header.Controls.Add(_title, 0, 0); _header.Controls.Add(_state, 0, 1); _header.Controls.Add(_stop, 1, 0);
        _header.SetRowSpan(_stop, 2);
        _toolbar.Controls.AddRange([_open, _import, _new, _export]);
        _notice.ColumnStyles.Add(new(SizeType.Percent, 100)); _notice.ColumnStyles.Add(new(SizeType.AutoSize)); _notice.ColumnStyles.Add(new(SizeType.AutoSize));
        _notice.Controls.Add(_noticeText, 0, 0); _notice.Controls.Add(_reload, 1, 0); _notice.Controls.Add(_dismiss, 2, 0);

        _split.First.Padding = new(16, 0, 0, 12);
        _split.First.Controls.Add(_list);
        _split.Second.Controls.Add(_detail);
        _welcome.Controls.Add(_welcomeTitle); _welcome.Controls.Add(_welcomeText); _welcome.Controls.Add(_welcomeImport); _welcome.Controls.Add(_welcomeNew); _welcome.Controls.Add(_welcomeOpen);
        _empty.Controls.Add(_welcome);
        _body.Controls.AddRange([_split, _diagnostics, _empty]);

        _main.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (int i = 0; i < 3; i++) _main.RowStyles.Add(new(SizeType.AutoSize));
        _main.RowStyles.Add(new(SizeType.Percent, 100));
        _main.Controls.Add(_header, 0, 0); _main.Controls.Add(_toolbar, 0, 1); _main.Controls.Add(_notice, 0, 2); _main.Controls.Add(_body, 0, 3);
        _layout.ColumnStyles.Add(new(SizeType.Absolute, ModuleLayoutTokens.SidebarWidth)); // scaled with the screen
        _layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        _layout.RowStyles.Add(new(SizeType.Percent, 100));
        _layout.Controls.Add(_sidebar, 0, 0); _layout.Controls.Add(_main, 1, 0);
        Controls.Add(_layout);

        _backdrop = new WorkspaceBackdrop(_empty, ArchivistModule.Id);
        foreach (var (control, tip) in new (Control, string)[]
        {
            (_open, "Otevřít jiný katalog tohoto profilu (Ctrl+O)"), (_import, "Převést export PostcardCollectoru 1.7.0 do nového katalogu (Ctrl+I)"),
            (_new, "Založit prázdný katalog (Ctrl+N)"), (_export, "Zkopírovat soubory katalogu do nové složky, bez obrázků"), (_reload, "Otevřít katalog znovu z disku (F5)")
        }) _tips.SetToolTip(control, tip);

        _catalogItem.Click += (_, _) => Navigate(false);
        _diagnosticsItem.Click += (_, _) => Navigate(true);
        _open.Click += async (_, _) => await OpenOther();
        _welcomeOpen.Click += async (_, _) => await OpenOther();
        _import.Click += (_, _) => ImportFile();
        _welcomeImport.Click += (_, _) => ImportFile();
        _new.Click += async (_, _) => await CreateNew();
        _welcomeNew.Click += async (_, _) => await CreateNew();
        _export.Click += async (_, _) => await ExportCopy();
        _reload.Click += async (_, _) => await Reload();
        _dismiss.Click += (_, _) => ShowNotice(null);
        _stop.Click += (_, _) => _work.Cancel();
        _slow.Tick += (_, _) => { _slow.Stop(); _stop.Visible = _work.Busy && _cancelable; };
        _list.DrawItem += (_, e) => { if (e.Index >= 0 && _list.Items[e.Index] is CatalogRow row) RowPaint.Draw(e, _list, _look, row.Title, row.Subtitle, _bold ??= new Font(_list.Font, FontStyle.Bold)); };
        _list.SelectedIndexChanged += (_, _) => { if (!_filling) ShowDetail(); };
        _list.HandleCreated += (_, _) => { ReportView.Scrollbars(_list, _look.Dark); UpdateMetrics(); };
        _list.FontChanged += (_, _) => { _bold?.Dispose(); _bold = null; };
        _main.SizeChanged += (_, _) => UpdateMetrics();
        DpiChangedAfterParent += (_, _) => { _bold?.Dispose(); _bold = null; UpdateMetrics(); };
        VisibleChanged += (_, _) => CheckOutside();
        ApplyTheme(dark: true);
        ShowState();
        ResumeLayout(true);
    }

    internal OpenCatalog? Catalog => _catalog;
    internal CatalogStore Store => _store;
    internal bool Busy => _work.Busy;
    internal bool Checking => _checking;
    internal ListBox List => _list;
    internal ReportView Detail => _detail;
    internal ReportView Diagnostics => _diagnostics;
    internal string StateText => _state.Text;
    internal string? NoticeText => _notice.Visible ? _noticeText.Text : null;

    /// <summary>Test seams instead of the system dialogs; null opens the real one.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<IWin32Window, string?>? PickFile { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<IWin32Window, string?>? PickFolder { get; set; }
    /// <summary>Test seam: shows a dialog of the module instead of <see cref="Form.ShowDialog(IWin32Window)"/>.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<Form, DialogResult>? ShowOverride { get; set; }

    /// <summary>Why the tab has to stay open, or null.</summary>
    public string? CloseRefusal => _dialog ? "Archivist má otevřené dialogové okno. Dokončete ho nebo zavřete."
        : _work.Busy ? "Archivist ještě dokončuje operaci s katalogem." : null;

    protected override async void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        if (_started) return;
        _started = true;
        _window = FindForm();
        if (_window != null) _window.Activated += WindowActivated;
        if (_store.Last is { } last) await Open(last);
    }

    private void WindowActivated(object? sender, EventArgs e) => CheckOutside();

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (_work.Busy || _dialog) return base.ProcessCmdKey(ref msg, keyData);
        switch (keyData)
        {
            case Keys.Control | Keys.O: _ = OpenOther(); return true;
            case Keys.Control | Keys.N: _ = CreateNew(); return true;
            case Keys.Control | Keys.I: ImportFile(); return true;
            case Keys.F5: _ = Reload(); return true;
            default: return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    // ---- Operations ---------------------------------------------------------------------------------------------------

    internal async Task Open(string name) => await Run("Otevření katalogu", $"Otevírám katalog {name}", (token, _) =>
    {
        var open = _store.Open(name);
        token.ThrowIfCancellationRequested();
        return (open, new CatalogIndex(open.Catalog));
    }, done => ShowCatalog(done.open, done.Item2));

    /// <summary>Opens the same catalogue again. When that fails, the shown content stays and the notice says why.</summary>
    internal async Task Reload() { if (_catalog is { } current) await Open(current.Name); }

    internal async Task OpenOther()
    {
        if (_work.Busy || _dialog) return;
        var names = _store.Names();
        if (names.Count == 0) { ShowNotice("V tomto profilu zatím není žádný katalog.", error: false); return; }
        using var dialog = new OpenDialog(_look, names, _catalog?.Name);
        if (Ask(dialog) == DialogResult.OK && dialog.CatalogName is { } name) await Open(name);
    }

    internal async Task CreateNew()
    {
        if (_work.Busy || _dialog) return;
        using var dialog = new NameDialog(_look, _store.SuggestName(), _store.NameProblem);
        if (Ask(dialog) != DialogResult.OK) return;
        string name = dialog.CatalogName;
        await Run("Založení katalogu", "Zakládám prázdný katalog", (token, _) =>
        {
            var open = _store.CreateEmpty(name, token);
            return (open, new CatalogIndex(open.Catalog));
        }, done => ShowCatalog(done.open, done.Item2));
    }

    internal void ImportFile()
    {
        if (_work.Busy || _dialog) return;
        using var dialog = new ImportDialog(_look, _store, _work, PickFile ?? AskFile);
        if (Ask(dialog) != DialogResult.OK || dialog.Result is not { } open || dialog.ResultIndex is not { } index) { CheckOutside(); return; }
        ShowCatalog(open, index);
        ShowNotice($"Import dokončen: {CatalogText.Records(index.Rows.Length)}" + (index.OpenConflicts > 0 ? $", {CatalogText.Count(index.OpenConflicts, "konflikt", "konflikty", "konfliktů")} k rozhodnutí" : "") + ". Podrobnosti jsou v Diagnostice.", error: false);
    }

    internal async Task ExportCopy()
    {
        if (_catalog is not { } open || _work.Busy || _dialog) return;
        string? parent;
        _dialog = true;
        try { parent = (PickFolder ?? AskFolder)(this); } finally { _dialog = false; }
        if (parent == null) return;
        string name = $"{open.Name} – export {DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}", target = Path.Combine(parent, name);
        for (int i = 2; Path.Exists(target); i++) target = Path.Combine(parent, $"{name} ({i})");
        await Run("Export katalogu", "Exportuji katalog", (token, _) => { _store.Export(open, target, token); return target; },
            done => ShowNotice($"Katalog je zkopírovaný do složky „{done}“. Obrázky součástí exportu nejsou.", error: false));
    }

    private async Task Run<T>(string task, string text, Func<CancellationToken, IProgress<double>, T> work, Action<T> done)
    {
        if (_work.Busy || IsDisposed) return;
        ShowNotice(null);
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
            if (IsDisposed) return;
            done(result); // first the result: restoring the state before it would show the page for no catalogue for a moment
            Finish();
        }
        catch (OperationCanceledException) { if (!IsDisposed) { Finish(); ShowNotice("Operace byla zrušena, nic se nezměnilo.", error: false); } }
        catch (Exception error) { if (!IsDisposed) { Finish(); ShowNotice(ModuleWork.Describe(error), reload: _catalog != null && error is MigrationException { Code: "changedOutside" }); } }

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

    // ---- Content ------------------------------------------------------------------------------------------------------

    private void ShowCatalog(OpenCatalog open, CatalogIndex index)
    {
        bool same = _catalog?.Name == open.Name;
        string? selected = same ? (_list.SelectedItem as CatalogRow)?.Item.Id : null;
        _catalog = open;
        _index = index;
        _filling = true;
        try
        {
            _ = _list.Handle; // filled before its window exists, the list would add every row again with a repaint
            _list.BeginUpdate();
            _list.Items.Clear();
            _list.Items.AddRange(index.Rows);
            int at = selected == null ? 0 : Math.Max(0, Array.FindIndex(index.Rows, r => r.Item.Id == selected));
            _list.SelectedIndex = index.Rows.Length == 0 ? -1 : at;
        }
        finally { _list.EndUpdate(); _filling = false; }
        if (!same) _showDiagnostics = false;
        _diagnostics.Show(CatalogText.Diagnostics(open, index, _store.Unfinished));
        ShowDetail();
        ShowState();
        if (!_showDiagnostics && index.Rows.Length > 0 && ContainsFocus) _list.Focus();
    }

    private void ShowDetail()
    {
        if (_index == null) return;
        if (_list.SelectedItem is CatalogRow row) { _detail.Show(CatalogText.Item(row.Item, _index)); return; }
        var report = new ReportText();
        report.Title("Katalog je prázdný");
        report.Text("Záznamy sem zatím nejde přidávat ručně. Sbírku z PostcardCollectoru 1.7.0 převede Importovat, vždy do nového katalogu.");
        _detail.Show(report);
    }

    internal void Navigate(bool diagnostics)
    {
        if (_catalog == null) return;
        _showDiagnostics = diagnostics;
        ShowState();
    }

    private void ShowState()
    {
        bool open = _catalog != null;
        if (!open)
        {
            bool others = _store.Names().Count > 0;
            _title.Text = "";
            _state.Text = "";
            _welcomeOpen.Visible = others;
            _welcomeText.Text = "Sbírku z PostcardCollectoru 1.7.0 převedete importem jejího exportu JSON.\nPůvodní soubor ani původní aplikace se nezmění.";
        }
        else
        {
            _title.Text = _catalog!.Name;
            _state.Text = string.Join(" · ", new[] { CatalogText.Records(_index!.Rows.Length), CatalogText.Origin(_catalog.Origin), _index.OpenConflicts > 0 ? CatalogText.Count(_index.OpenConflicts, "konflikt", "konflikty", "konfliktů") + " k rozhodnutí" : "" }.Where(p => p.Length > 0));
        }
        // Without a catalogue the page speaks for itself; the header appears only to say what is being done.
        _empty.Visible = !open;
        _welcome.Visible = true; // after its page, so that it does not appear for a moment
        _header.Visible = open;
        _toolbar.Visible = open;
        _split.Visible = open && !_showDiagnostics;
        _diagnostics.Visible = open && _showDiagnostics;
        _split.Panels = _index?.Rows.Length == 0 ? RatioSplitPanels.Second : RatioSplitPanels.Both;
        _catalogItem.IsSelected = !(open && _showDiagnostics);
        _diagnosticsItem.IsSelected = open && _showDiagnostics;
        UpdateCommands();
        _backdrop.Update();
    }

    private void UpdateCommands()
    {
        bool ready = !_work.Busy;
        foreach (var button in (FluentButton[])[_open, _import, _new, _export, _welcomeImport, _welcomeNew, _welcomeOpen, _reload])
        {
            button.Enabled = ready;
            _look.Apply(button, button == _reload ? _look.Tokens.Panel : _look.Tokens.Canvas);
        }
        _diagnosticsItem.Enabled = _catalog != null;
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
        if (_catalog is not { } open || !Visible || _dialog || _work.Busy || _checking || IsDisposed || _reload.Visible && _notice.Visible) return;
        _checking = true;
        try
        {
            var state = await Task.Run(() => _store.CheckOutside(open, _closing.Token));
            if (IsDisposed || _work.Busy || !ReferenceEquals(open, _catalog)) return;
            if (state == OutsideState.Changed) ShowNotice("Soubory katalogu se změnily mimo Archivist. Zobrazený obsah už nemusí být platný.", reload: true);
        }
        catch (OperationCanceledException) { }
        finally { _checking = false; }
    }

    private void UpdateMetrics()
    {
        int height = LogicalToDeviceUnits(RowHeight);
        if (_list.ItemHeight != height) _list.ItemHeight = height;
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
        _navigation.BackColor = _footer.BackColor = tokens.Panel;
        _footer.ForeColor = _state.ForeColor = tokens.Muted;
        _catalogItem.ApplyTheme(ArchivistModule.Id, dark);
        _diagnosticsItem.ApplyTheme(ArchivistModule.Id, dark);
        foreach (Control surface in (Control[])[_main, _header, _toolbar, _body, _empty, _welcome, _split.First, _split.Second]) surface.BackColor = tokens.Canvas;
        _title.ForeColor = _welcomeTitle.ForeColor = tokens.Text;
        _welcomeText.ForeColor = tokens.Muted;
        _notice.BackColor = tokens.Panel;
        _noticeText.ForeColor = _noticeText.Tag is true ? tokens.Error : tokens.Text;
        _look.Apply(_stop, tokens.Canvas);
        _look.Apply(_dismiss, tokens.Panel);
        _list.BackColor = tokens.Canvas;
        _list.ForeColor = tokens.Text;
        if (_list.IsHandleCreated) ReportView.Scrollbars(_list, dark);
        _split.ApplyTheme(tokens, _look.Accent);
        _detail.ApplyTheme(tokens, _look.Ink, dark);
        _diagnostics.ApplyTheme(tokens, _look.Ink, dark);
        _backdrop.ApplyTheme(dark);
        UpdateCommands();
        Invalidate(true);
    }

    protected override void Dispose(bool disposing)
    {
        Font[] fonts = [Font, _title.Font, _welcomeTitle.Font, _footer.Font];
        if (disposing)
        {
            if (_window != null) _window.Activated -= WindowActivated;
            _closing.Cancel(); // not disposed: a running check may still look at it
            _slow.Dispose();
            _backdrop.Dispose();
            _tips.Dispose();
            _bold?.Dispose();
        }
        base.Dispose(disposing);
        if (disposing) foreach (Font font in fonts) font.Dispose();
    }
}
