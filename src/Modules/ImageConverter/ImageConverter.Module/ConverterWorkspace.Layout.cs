using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.ImageProcessing;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.ImageConverter;

// Presentation only. Commands continue to use the existing workspace handlers,
// settings builder and TaskService adapters.
internal sealed partial class ConverterWorkspace
{
    private readonly TableLayoutPanel _layout = new() { Name = "ConverterLayout", Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
    private readonly Panel _surface = new() { Name = "ConverterSurface", Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly TableLayoutPanel _work = new() { Name = "ConverterWork", Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, Padding = new(16, 12, 16, 12), Margin = Padding.Empty };
    private readonly Button _advanced = MakeButton("AdvancedSettings", "⚙  Rozšířená nastavení");
    private readonly Button _add = MakeButton("AddImagesMenu", "Přidat ▾");
    private readonly Button _more = MakeButton("MoreActions", "Další ⋯");
    private readonly Button _changeOutput = MakeButton("ChangeOutput", "Procházet…");
    private readonly Label _outputLocation = new ConverterLabel { Name = "OutputLocationSummary", Height = 64, Margin = new(0, 6, 0, 8),
        AutoEllipsis = true, UseMnemonic = false, AccessibleName = "Umístění výsledků" };
    private readonly Label _phase = new() { Name = "ConversionPhase", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false, AccessibleName = "Fáze práce" };
    private readonly ConverterProgress _progress = new() { Name = "InlineBatchProgress", Dock = DockStyle.Fill, Margin = Padding.Empty, AccessibleName = "Průběh práce Prismu" };
    private readonly ContextMenuStrip _addMenu = new() { Name = "AddImagesOptions", ShowImageMargin = false };
    private readonly ContextMenuStrip _moreMenu = new() { Name = "MoreImageActions", ShowImageMargin = false };
    private Control? _returnFocus;
    private bool _arranging;
    private PreviewLayout _previewSettings = new();
    private readonly Button _togglePreview = MakeButton("TogglePreview", "Skrýt náhled");
    private Orientation? _previewOrientation;
    private readonly TableLayoutPanel _previewLayout = new() { Name = "SourcePreviewPanel", Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty, Padding = new(10, 0, 0, 0) };

    private float LayoutScale => _layout.ColumnStyles.Count == 0 ? 1 : _layout.ColumnStyles[0].Width / ModuleLayoutTokens.SidebarWidth;

    private void InitializeLayout()
    {
        _layout.ColumnStyles.Add(new(SizeType.Absolute, ModuleLayoutTokens.SidebarWidth));
        _layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        // IC-C C3: the single row always fills the workspace, so the docked settings panel never grows past the window.
        _layout.RowStyles.Add(new(SizeType.Percent, 100));
        var sidebar = new ModuleSidebar(new ModuleBrandHeader("ImageConverter", "Prism", "Připravte. Nastavte. Proměňte."),
            _settings.Basic, _advanced) { Name = "ConverterSidebar" };
        _layout.Controls.Add(sidebar, 0, 0); _layout.Controls.Add(_surface, 1, 0); Controls.Add(_layout);
        _surface.Controls.Add(_work);
        _settings.Visible = false; // PF-01: advanced settings host and tabs are wired lazily on first OpenAdvanced().
        _work.ColumnStyles.Add(new(SizeType.Percent, 100));
        foreach (int height in new[] { 34, 46 }) _work.RowStyles.Add(new(SizeType.Absolute, height));
        _work.RowStyles.Add(new(SizeType.Percent, 100));
        foreach (int height in new[] { 24, 22, 38, 6 }) _work.RowStyles.Add(new(SizeType.Absolute, height));
        var heading = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        heading.Controls.Add(new Label { Text = "Vaše obrázky", Font = _titleFont, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft });
        _togglePreview.Dock = DockStyle.Right;
        heading.Controls.Add(_togglePreview);
        _work.Controls.Add(heading, 0, 0);
        _togglePreview.Click += (_, _) => TogglePreview();
        var actions = Flow(); actions.Name = "ImageActions";
        _startBatch.Text = "Spustit konverzi"; _startBatch.AccessibleName = _startBatch.Text;
        _cancelImport.Text = _cancelBatch.Text = "Zrušit";
        _cancelImport.AccessibleName = "Zrušit načítání obrázků"; _cancelBatch.AccessibleName = "Zrušit dávku obrázků";
        // IC-E7: the scope of the batch stands right after its start button, with the number of eligible sources.
        actions.Controls.AddRange([_add, _startBatch, _scope, _scopeInfo, _more, _cancelImport, _cancelBatch]); _work.Controls.Add(actions, 0, 1);
        _addMenu.Items.AddRange([_addFiles, _addFolder, _addUrls, new ToolStripSeparator(), _recursive]);
        _moreMenu.Items.AddRange([_checkPlan, new ToolStripSeparator(), _retry, _exportCsv, _openOutput, _showDetails, _showProgress, new ToolStripSeparator(), _rename, new ToolStripSeparator(), _checkFiles, _remove, _clear]);
        _add.Click += (_, _) => _addMenu.Show(_add, new Point(0, _add.Height));
        _more.Click += (_, _) => _moreMenu.Show(_more, new Point(0, _more.Height));
        _advanced.Click += (_, _) => OpenAdvanced();

        _settings.Basic.Controls.Add(_changeOutput);
        _settings.Basic.Controls.Add(_outputLocation);
        _changeOutput.Click += (_, _) =>
        {
            if (!CanEdit) return;
            _settings.BrowseDirectory();
        };
        _previewLayout.RowStyles.Add(new(SizeType.Percent, 100)); _previewLayout.RowStyles.Add(new(SizeType.Absolute, 156));
        _previewLayout.Controls.Add(_viewerHost, 0, 0); _previewLayout.Controls.Add(_details, 0, 1); _body.Panel2.Controls.Add(_previewLayout);
        _body.Margin = Padding.Empty; _work.Controls.Add(_body, 0, 2); _work.Controls.Add(_status, 0, 3);
        _work.Controls.Add(_phase, 0, 4); _work.Controls.Add(_batchStatus, 0, 5); _work.Controls.Add(_progress, 0, 6);
        _batchStatus.TextAlign = ContentAlignment.TopLeft;

        UpdatePreviewToggle();
        _body.Panel2Collapsed = !_previewSettings.Visible;
        _body.SizeChanged += (_, _) => ArrangeWorkspace();
        DpiChangedAfterParent += (_, _) => ArrangeWorkspace();
        _body.UserDistanceChanged += (_, _) =>
        {
            if (_arranging || _body.Panel2Collapsed) return;
            bool wide = _body.Orientation == Orientation.Vertical;
            double size = (wide ? _body.Panel2.Width : _body.Panel2.Height) / LayoutScale;
            if (size > 0)
                _previewSettings = wide ? _previewSettings with { Width = size } : _previewSettings with { Height = size };
        };
        ArrangeWorkspace();
        UpdateOutputLocation();
    }

    private void UpdatePreviewToggle() =>
        _togglePreview.AccessibleName = _togglePreview.Text = _previewSettings.Visible ? "Skrýt náhled" : "Zobrazit náhled";

    private void TogglePreview()
    {
        _previewSettings = _previewSettings with { Visible = !_previewSettings.Visible };
        _body.Panel2Collapsed = !_previewSettings.Visible;
        UpdatePreviewToggle();
        if (_previewSettings.Visible)
        {
            ArrangeWorkspace();
            SaveSelection();
            SelectPreview();
        }
        else
        {
            _generation++;
            _jobs.Cancel(_previewJob);
            _pendingPreview = _previewPath = null;
            _preview.SetOriginal(null); _originalInfo = null;
            ResetResult();
            if (_previewExpanded) ExpandPreview(false);
        }
    }

    private void ArrangeWorkspace()
    {
        if (_arranging || _body.Panel2Collapsed || _body.ClientSize.IsEmpty) return;
        _arranging = true;
        try
        {
            float scale = LayoutScale;
            bool wide = _body.Width >= 850 * scale;
            var orientation = wide ? Orientation.Vertical : Orientation.Horizontal;
            int extent = (wide ? _body.Width : _body.Height) - _body.SplitterWidth;
            if (extent < 2) return;
            int first = Math.Min((int)((wide ? 350 : 124) * scale), extent / 2);
            // IC-E1: the preview keeps room for its toolbar and image when the list is above it.
            int second = Math.Min((int)((wide ? 280 : 150) * scale), extent / 2);
            if (_previewOrientation != orientation)
            {
                _body.Panel1MinSize = _body.Panel2MinSize = 0;
                _body.Orientation = orientation;
                _previewLayout.SuspendLayout();
                _previewLayout.ColumnCount = wide ? 1 : 2;
                _previewLayout.RowCount = wide ? 2 : 1;
                _previewLayout.ColumnStyles.Clear();
                _previewLayout.RowStyles.Clear();
                _previewLayout.ColumnStyles.Add(new(SizeType.Percent, wide ? 100 : 62));
                if (!wide) _previewLayout.ColumnStyles.Add(new(SizeType.Percent, 38));
                _previewLayout.RowStyles.Add(new(SizeType.Percent, 100));
                if (wide) _previewLayout.RowStyles.Add(new(SizeType.Absolute, 156 * scale));
                _previewLayout.SetCellPosition(_details, wide ? new(0, 1) : new(1, 0));
                _previewLayout.ResumeLayout();
                _previewOrientation = orientation;
            }
            if (_body.Panel1MinSize > first) _body.Panel1MinSize = first;
            if (_body.Panel2MinSize > second) _body.Panel2MinSize = second;
            double? preferred = wide ? _previewSettings.Width : _previewSettings.Height;
            double position = preferred is > 0 ? extent - Math.Round(preferred.Value * scale) : Math.Floor(extent * (wide ? .56 : .65));
            int distance = (int)Math.Clamp(position, first, extent - second);
            if (_body.SplitterDistance != distance) _body.SplitterDistance = distance;
            if (_body.Panel1MinSize != first) _body.Panel1MinSize = first;
            if (_body.Panel2MinSize != second) _body.Panel2MinSize = second;
        }
        finally { _arranging = false; }
    }

    // IC-C C3 (RH-003): the advanced settings are a non-modal panel docked in the workspace instead of a modal window.
    // The panel edits a working draft; the list, import and batch stay usable and a batch always starts from the applied
    // settings (Committed), never from the draft. The basic settings edit the same draft (the format decides which format
    // parameters the panel shows); switching or saving profiles waits until the draft is applied or cancelled.
    private readonly Panel _advancedHost = new() { Name = "AdvancedSettingsPanel", Dock = DockStyle.Right, Visible = false,
        Padding = new(1, 0, 0, 0), AccessibleName = "Rozšířená nastavení", AccessibleRole = AccessibleRole.Pane };
    private readonly Label _advancedTitle = new() { Name = "AdvancedSettingsTitle", Text = "Rozšířená nastavení", Dock = DockStyle.Top,
        Height = 34, TextAlign = ContentAlignment.MiddleLeft, Padding = new(12, 0, 0, 0), UseMnemonic = false };
    private readonly ConverterLabel _advancedState = new() { Name = "AdvancedSettingsState", Dock = DockStyle.Top, Height = 40,
        Padding = new(12, 0, 12, 4), UseMnemonic = false, AccessibleName = "Stav pracovního nastavení" };
    private readonly ConverterLabel _advancedValidation = new() { Name = "AdvancedSettingsValidation", Dock = DockStyle.Bottom, Height = 34,
        Padding = new(12, 2, 12, 2), AccessibleName = "Kontrola nastavení", Visible = false };
    private readonly FlowLayoutPanel _advancedFooter = new() { Name = "AdvancedSettingsFooter", Dock = DockStyle.Bottom, Height = 46,
        FlowDirection = FlowDirection.RightToLeft, Padding = new(8, 6, 8, 0) };
    private readonly FluentButton _applySettings = MakeButton("ApplySettings", "Použít", primary: true);
    private readonly FluentButton _cancelSettings = MakeButton("CloseAdvancedSettings", "Zrušit");
    private Font? _advancedTitleFont;
    private bool _advancedOpen;
    private bool _advancedWired;
    /// <summary>True while the advanced settings panel edits a working draft.</summary>
    internal bool AdvancedOpen => _advancedOpen;
    internal string AdvancedStateText => _advancedState.Text;

    private void WireAdvanced()
    {
        if (_advancedWired) return;
        _advancedWired = true;
        _advancedTitle.Font = _advancedTitleFont = new Font(_bodyFont.FontFamily, 11, FontStyle.Bold);
        _advancedFooter.Controls.AddRange([_cancelSettings, _applySettings]);
        _applySettings.AccessibleDescription = "Použije pracovní nastavení pro další dávky a uloží ho jako pracovní koncept Prismu.";
        _cancelSettings.AccessibleDescription = "Zahodí změny pracovního nastavení a vrátí použité nastavení (Esc).";
        _tips.SetToolTip(_applySettings, "Použít pracovní nastavení (Ctrl+Enter)");
        _tips.SetToolTip(_cancelSettings, "Zahodit změny (Esc)");
        _applySettings.Click += (_, _) => CloseAdvanced(true);
        _cancelSettings.Click += (_, _) => CloseAdvanced(false);
        _settings.DraftChanged += (_, _) => UpdateAdvancedState();
        _settings.SettingsChanged += (_, _) => UpdateAdvancedState();
        _surface.Resize += (_, _) => ArrangeAdvanced();
        // Composed once: moving the settings between parents on every opening scrambles the order of the page fields.
        _settings.EnsureAdvancedShell();
        _settings.Dock = DockStyle.Fill;
        _advancedHost.Controls.AddRange([_settings, _advancedValidation, _advancedFooter, _advancedState, _advancedTitle]);
        _surface.Controls.Add(_advancedHost);
        EnableDrop(_advancedHost);
    }

    internal void OpenAdvanced()
    {
        if (!CanEdit || _advancedOpen) return;
        WireAdvanced();
        _returnFocus = FindFocused(this);
        _advancedOpen = true;
        _settings.Visible = true;
        CommitPendingSearch();
        _settings.BeginEdit(_visible.FirstOrDefault(item => _selectedPaths.Contains(item.Path))?.Image);
        // IC-E1: the work area docks after the panel, so the list and the preview stay visible beside it instead of beneath it.
        _advancedHost.Visible = true; _advancedHost.BringToFront(); _work.BringToFront();
        ArrangeAdvanced();
        ApplyTheme(_dark ? HubTheme.Dark : HubTheme.Light);
        UpdateAdvancedState();
        UpdateActions(); UpdateProfileControls();
        SyncResultSource();
        _settings.SelectNextControl(_settings, true, true, true, true);
    }

    /// <summary>Applies (saves the draft as the working settings) or cancels the open draft and closes the panel.</summary>
    internal bool CloseAdvanced(bool apply)
    {
        if (!_advancedOpen) return true;
        if (apply)
        {
            if (!_applySettings.Enabled) return false;
            try { SaveSettings(_settings.Settings); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _advancedValidation.Text = "Nastavení se nepodařilo uložit: " + ex.Message; _advancedValidation.Visible = true;
                return false;
            }
        }
        _advancedOpen = false;
        _advancedHost.Visible = false;
        _settings.Visible = false;
        _settings.EndEdit(apply);
        ArrangeAdvanced();
        ApplyTheme(_dark ? HubTheme.Dark : HubTheme.Light);
        UpdateActions(); UpdateProfileControls();
        SetStatus(apply ? "Rozšířená nastavení byla použita." : "Změny rozšířených nastavení byly zrušeny.");
        SyncResultSource();
        if (_returnFocus?.CanSelect == true && !_returnFocus.IsDisposed) _returnFocus.Focus(); else _advanced.Focus();
        return true;
    }

    private void UpdateAdvancedState()
    {
        if (!_advancedOpen) return;
        var error = Validate(_settings.Settings);
        string problem = !ImageBatchSettings.ValidSubfolder(_settings.Settings.SubfolderName)
            ? "Zadejte platný název jedné podsložky bez cesty." : error?.Message ?? "";
        bool busy = !CanEdit;
        _advancedValidation.Text = problem.Length > 0 ? problem : busy ? "Během práce Prismu nelze nastavení použít; po dokončení klikněte na Použít." : "";
        _advancedValidation.Visible = _advancedValidation.Text.Length > 0;
        _applySettings.Enabled = problem.Length == 0 && !busy;
        bool changed = ConverterProfile.From(_settings.ForStorage(_settings.Settings)) != ConverterProfile.From(_settings.ForStorage(Settings));
        string draft = changed ? "●  Pracovní nastavení má nepoužité změny. Dávky dál používají použité nastavení."
            : "Pracovní nastavení odpovídá použitému.";
        string profile = ActiveProfileName is not { } name ? "Použité nastavení není uloženo v profilu."
            : ProfileDirty ? $"Použité nastavení se liší od profilu „{name}“." : $"Použité nastavení odpovídá profilu „{name}“.";
        _advancedState.Text = draft + "\n" + profile;
        _advancedState.AccessibleDescription = _advancedState.Text;
        _advancedState.Font = changed ? _profileDirtyFont : _bodyFont;
    }

    /// <summary>Docks the panel at the right of the workspace; a narrow workspace gives the whole surface to the panel.</summary>
    private void ArrangeAdvanced()
    {
        if (!_advancedWired) return;
        float scale = LayoutScale;
        int width = _surface.ClientSize.Width;
        bool narrow = width < 760 * scale;
        // IC-E2: the graphic crop editor needs the preview; a narrow surface hides the panel while it runs (Done returns it).
        bool cropOnly = narrow && _advancedOpen && _cropStep is not null;
        _work.Visible = !_advancedOpen || !narrow || cropOnly;
        if (!_advancedOpen) return;
        _advancedHost.Visible = !cropOnly;
        _advancedHost.Dock = narrow ? DockStyle.Fill : DockStyle.Right;
        if (!narrow) _advancedHost.Width = (int)Math.Clamp(width * .48, 420 * scale, 560 * scale);
        _advancedTitle.Height = (int)(34 * scale); _advancedState.Height = (int)(40 * scale);
        _advancedFooter.Height = (int)(46 * scale); _advancedValidation.Height = (int)(34 * scale);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // IC-E2: Escape in the crop editor ends the graphic editing; the draft keeps its values.
        if (keyData == Keys.Escape && _cropStep is not null && _preview.Focused) { EndCropEdit(); return true; }
        // IC-E7: Ctrl+F searches in the list (outside the open advanced settings, whose fields keep their own keys).
        if (keyData == (Keys.Control | Keys.F) && _work.Visible && !(_advancedOpen && _advancedHost.ContainsFocus)) { _search.Focus(); _search.SelectAll(); return true; }
        if (_advancedOpen && _advancedHost.ContainsFocus)
        {
            if (keyData == Keys.Escape && CloseAdvanced(false)) return true;
            if (keyData == (Keys.Control | Keys.Enter)) { CloseAdvanced(true); return true; }
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
    private static Control? FindFocused(Control root) => root.Focused ? root : root.Controls.Cast<Control>().Select(FindFocused).FirstOrDefault(c => c is not null);
    private void UpdateOutputLocation()
    {
        _changeOutput.Visible = Settings.UsesOutputDirectory;
        _outputLocation.Text = Settings.OutputMode switch
        {
            BatchOutputMode.BesideSource => "Výsledky se uloží přímo do složek původních obrázků.",
            BatchOutputMode.ConvertedBesideSource => $"Výsledky patří do podsložky {Settings.SubfolderName} u každé zdrojové složky. Je-li zdrojem už tato podsložka, použije se přímo.",
            _ when !ValidOutputDirectory(Settings.OutputDirectory) => "Vyberte výstupní složku s úplnou cestou.",
            BatchOutputMode.PreserveDirectoryTree => $"Výsledky včetně struktury zdrojů: {Settings.OutputDirectory}",
            _ => $"Všechny výsledky se uloží do {Settings.OutputDirectory}."
        };
        _outputLocation.AccessibleDescription = _outputLocation.Text; _tips.SetToolTip(_outputLocation, _outputLocation.Text);
    }
    private void UpdatePresentation()
    {
        _advanced.Enabled = CanEdit && !_advancedOpen; _add.Enabled = CanEdit;
        UpdateAdvancedState(); _more.Enabled = !_stopping; _changeOutput.Enabled = CanEdit;
        _cancelImport.Visible = Importing; _cancelBatch.Visible = BatchRunning; ArrangeScope();
        _cancelImport.Enabled &= !_discardImport;
        string phase = Importing ? (_discardImport ? "Ruší se načítání · čekám na dokončení práce" : "Načítání obrázků a inspekce")
            : BatchRunning ? (_cancelRequested ? "Ruší se dávka · čekám na pracovníky a úklid" : _lastProgress is null or { Checking: true } ? "Kontrola zdrojů a cílového úložiště" : "Probíhá konverze")
            : _csvJob is not null ? "Ukládání výsledků CSV" : LastBatchResult is not null ? "Dávka dokončena · výsledky v seznamu" : "Připraveno";
        _phase.Text = phase; _phase.AccessibleDescription = phase;
        bool working = Importing || BatchRunning || _csvJob is not null;
        _progress.Indeterminate = working && (!BatchRunning || _lastProgress is null or { Checking: true, Total: 0 });
        int percent = _lastProgress is { Total: > 0 } p ? (int)(100L * p.Finished / p.Total) : 0;
        _progress.Value = working ? Math.Min(99, percent) : LastBatchResult is null ? 0 : 100;
        _progress.AccessibleDescription = phase + ". " + _batchStatus.Text;
        _progress.Pulse();
        // Keep the full original status and its accessible detail, but avoid
        // rendering the final aggregate twice in adjacent footer rows.
        bool duplicate = _status.Text == _batchStatus.Text;
        _status.Visible = !duplicate;
        float statusHeight = duplicate ? 0 : 24 * LayoutScale;
        if (_work.RowStyles[3].Height != statusHeight) _work.RowStyles[3].Height = statusHeight;
    }
    private void ThemeLayout(Color accent, ThemeColors colors)
    {
        Color surface = RadimHub.Controls.ControlTokens.For(_dark).Panel;
        _startBatch.BackColor = accent; _startBatch.ForeColor = _dark ? Color.FromArgb(16, 29, 43) : Color.White;
        _startBatch.FlatAppearance.BorderColor = accent;
        _progress.ForeColor = accent; _phase.ForeColor = accent;
        foreach (ContextMenuStrip menu in new[] { _addMenu, _moreMenu, _itemMenu })
        {
            menu.BackColor = surface; menu.ForeColor = colors.Text;
            menu.Renderer = new ToolStripProfessionalRenderer(new ConverterMenuColors(surface, accent));
            foreach (ToolStripItem item in menu.Items) { item.BackColor = surface; item.ForeColor = colors.Text; }
        }
        ThemeProfiles(accent, colors, surface);
    }
    private void DisposeLayout()
    {
        if (_advancedOpen) { _advancedOpen = false; _settings.EndEdit(false); }
        _advancedTitleFont?.Dispose();
        if (!_advancedWired)
        {
            _advancedHost.Dispose(); _advancedTitle.Dispose(); _advancedState.Dispose();
            _advancedValidation.Dispose(); _advancedFooter.Dispose(); _applySettings.Dispose(); _cancelSettings.Dispose();
        }
        _settings.Dispose(); _addMenu.Dispose(); _moreMenu.Dispose(); DisposeItemActions(); DisposeProfiles();
    }
}

internal sealed class ConverterMenuColors(Color surface, Color accent) : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground => surface;
    public override Color MenuItemSelected => Color.FromArgb((surface.R * 3 + accent.R) / 4, (surface.G * 3 + accent.G) / 4, (surface.B * 3 + accent.B) / 4);
    public override Color MenuItemBorder => accent;
    public override Color MenuBorder => accent;
}

// SplitterMoved also fires for native layout and programmatic changes. Only a
// distance committed by mouse or keyboard input establishes a user preference.
internal sealed class PreviewSplitContainer : SplitContainer
{
    internal event EventHandler? UserDistanceChanged;

    protected override void WndProc(ref Message message)
    {
        bool input = message.Msg is 0x0202 or 0x0100 or 0x0101; // button up, key down/up
        int previous = SplitterDistance;
        base.WndProc(ref message);
        if (input && SplitterDistance != previous) UserDistanceChanged?.Invoke(this, EventArgs.Empty);
    }
}
