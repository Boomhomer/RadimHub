using RadimHub.Contracts;
using RadimHub.ImageProcessing;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.ImageConverter;

// Presentation only. Commands continue to use the existing workspace handlers,
// settings builder and TaskService adapters.
internal sealed partial class ConverterWorkspace
{
    private readonly TableLayoutPanel _layout = new() { Name = "ConverterLayout", Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
    private readonly TableLayoutPanel _sidebar = new() { Name = "ConverterSidebar", Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty };
    private readonly Panel _surface = new() { Name = "ConverterSurface", Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly TableLayoutPanel _work = new() { Name = "ConverterWork", Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 9, Padding = new(16, 12, 16, 12), Margin = Padding.Empty };
    private Form? _settingsDialog;
    private readonly Button _advanced = MakeButton("AdvancedSettings", "⚙  Rozšířená nastavení");
    private readonly Button _add = MakeButton("AddImagesMenu", "Přidat ▾");
    private readonly Button _more = MakeButton("MoreActions", "Další ⋯");
    private readonly Button _changeOutput = MakeButton("ChangeOutput", "Procházet…");
    private readonly Label _outputLocation = new ConverterLabel { Name = "OutputLocationSummary", Width = 228, Height = 64, Margin = new(0, 6, 0, 8),
        AutoEllipsis = true, UseMnemonic = false, AccessibleName = "Umístění výsledků" };
    private readonly Label _phase = new() { Name = "ConversionPhase", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false, AccessibleName = "Fáze práce" };
    private readonly ConverterProgress _progress = new() { Name = "InlineBatchProgress", Dock = DockStyle.Fill, Margin = Padding.Empty, AccessibleName = "Průběh práce Image Converteru" };
    private readonly ContextMenuStrip _addMenu = new() { Name = "AddImagesOptions", ShowImageMargin = false };
    private readonly ContextMenuStrip _moreMenu = new() { Name = "MoreImageActions", ShowImageMargin = false };
    private Control? _returnFocus;
    private bool _arranging;
    private double _wideRatio = .56, _narrowRatio = .65;
    private readonly TableLayoutPanel _previewLayout = new() { Name = "SourcePreviewPanel", Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty, Padding = new(10, 0, 0, 0) };

    private float LayoutScale => _layout.ColumnStyles.Count == 0 ? 1 : _layout.ColumnStyles[0].Width / 264f;

    private void InitializeLayout()
    {
        _layout.ColumnStyles.Add(new(SizeType.Absolute, 264)); _layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        _sidebar.RowStyles.Add(new(SizeType.Absolute, 106)); _sidebar.RowStyles.Add(new(SizeType.Percent, 100)); _sidebar.RowStyles.Add(new(SizeType.Absolute, 62));
        _sidebar.Controls.Add(new ConverterBrandPanel { Name = "ConverterBrand", Font = _titleFont, Dock = DockStyle.Fill, Margin = Padding.Empty }, 0, 0);
        _sidebar.Controls.Add(_settings.Basic, 0, 1);
        _advanced.Dock = DockStyle.Fill; _advanced.Margin = new(16, 8, 16, 16); _sidebar.Controls.Add(_advanced, 0, 2);
        _layout.Controls.Add(_sidebar, 0, 0); _layout.Controls.Add(_surface, 1, 0); Controls.Add(_layout);
        _surface.Controls.Add(_work);
        _settings.Visible = false; _surface.Controls.Add(_settings);
        _work.ColumnStyles.Add(new(SizeType.Percent, 100));
        foreach (int height in new[] { 34, 46, 42, 28 }) _work.RowStyles.Add(new(SizeType.Absolute, height));
        _work.RowStyles.Add(new(SizeType.Percent, 100));
        foreach (int height in new[] { 24, 22, 38, 6 }) _work.RowStyles.Add(new(SizeType.Absolute, height));
        _work.Controls.Add(new Label { Text = "Vaše obrázky", Font = _titleFont, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        var actions = Flow(); actions.Name = "ImageActions";
        _startBatch.Text = "Spustit konverzi"; _startBatch.AccessibleName = _startBatch.Text;
        _cancelImport.Text = _cancelBatch.Text = "Zrušit";
        _cancelImport.AccessibleName = "Zrušit načítání obrázků"; _cancelBatch.AccessibleName = "Zrušit dávku obrázků";
        actions.Controls.AddRange([_add, _startBatch, _more, _cancelImport, _cancelBatch]); _work.Controls.Add(actions, 0, 1);
        _addMenu.Items.AddRange([_addFiles, _addFolder, new ToolStripSeparator(), _recursive]);
        _moreMenu.Items.AddRange([_retry, _exportCsv, _openOutput, _showDetails, _showProgress, new ToolStripSeparator(), _remove, _clear]);
        _list.ContextMenuStrip = _moreMenu;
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
        var tools = Flow(); tools.Name = "ImageFilters";
        _filter.Items.AddRange(["Všechny položky", "Připravené", "Chybné / nepodporované", "Chyby konverze"]); _filter.DropDownWidth = 235; _filter.SelectedIndex = 0;
        _search.TabIndex = 0; _filter.TabIndex = 1;
        tools.Controls.AddRange([_search, _filter]); _work.Controls.Add(tools, 0, 2); _work.Controls.Add(_summary, 0, 3);
        _previewLayout.RowStyles.Add(new(SizeType.Percent, 100)); _previewLayout.RowStyles.Add(new(SizeType.Absolute, 156));
        _previewLayout.Controls.Add(_preview, 0, 0); _previewLayout.Controls.Add(_details, 0, 1); _body.Panel2.Controls.Add(_previewLayout);
        _body.Margin = Padding.Empty; _work.Controls.Add(_body, 0, 4); _work.Controls.Add(_status, 0, 5);
        _work.Controls.Add(_phase, 0, 6); _work.Controls.Add(_batchStatus, 0, 7); _work.Controls.Add(_progress, 0, 8);
        _batchStatus.TextAlign = ContentAlignment.TopLeft;

        _surface.SizeChanged += (_, _) => ArrangeWorkspace(); _body.SizeChanged += (_, _) => ArrangeWorkspace();
        _body.SplitterMoved += (_, _) =>
        {
            if (_arranging) return;
            int extent = _body.Orientation == Orientation.Vertical ? _body.Width : _body.Height;
            if (extent <= _body.SplitterWidth) return;
            double ratio = _body.SplitterDistance / (double)(extent - _body.SplitterWidth);
            if (_body.Orientation == Orientation.Vertical) _wideRatio = ratio; else _narrowRatio = ratio;
        };
        UpdateOutputLocation();
    }

    private void ArrangeWorkspace()
    {
        if (_arranging || _surface.Width < 1) return;
        _arranging = true;
        try
        {
            float scale = LayoutScale;
            // Reflow only the presentation; retain both user-selected ratios.
            bool wide = _body.Width >= 850 * scale;
            _body.Panel1MinSize = _body.Panel2MinSize = 0;
            _body.Orientation = wide ? Orientation.Vertical : Orientation.Horizontal;
            _previewLayout.ColumnCount = wide ? 1 : 2; _previewLayout.RowCount = wide ? 2 : 1;
            _previewLayout.ColumnStyles.Clear(); _previewLayout.RowStyles.Clear();
            if (wide)
            {
                _previewLayout.ColumnStyles.Add(new(SizeType.Percent, 100));
                _previewLayout.RowStyles.Add(new(SizeType.Percent, 100)); _previewLayout.RowStyles.Add(new(SizeType.Absolute, 156 * scale));
                _previewLayout.SetCellPosition(_details, new(0, 1));
            }
            else
            {
                _previewLayout.ColumnStyles.Add(new(SizeType.Percent, 48)); _previewLayout.ColumnStyles.Add(new(SizeType.Percent, 52));
                _previewLayout.RowStyles.Add(new(SizeType.Percent, 100)); _previewLayout.SetCellPosition(_details, new(1, 0));
            }
            int extent = (wide ? _body.Width : _body.Height) - _body.SplitterWidth;
            if (extent > 2)
            {
                int first = Math.Min((int)((wide ? 350 : 56) * scale), extent / 2);
                int second = Math.Min((int)((wide ? 280 : 70) * scale), extent / 2);
                _body.SplitterDistance = Math.Clamp((int)(extent * (wide ? _wideRatio : _narrowRatio)), first, extent - second);
                _body.Panel1MinSize = first; _body.Panel2MinSize = second;
            }
        }
        finally { _arranging = false; }
    }

    internal void OpenAdvanced()
    {
        if (!CanEdit || _settingsDialog is not null) return;
        _returnFocus = FindFocused(this);
        var dialog = new Form { Name = "AdvancedSettingsDialog", Text = "Rozšířená nastavení", ShowInTaskbar = false,
            StartPosition = FormStartPosition.CenterParent, AutoScaleDimensions = new(96, 96), AutoScaleMode = AutoScaleMode.Dpi, MinimumSize = new(540, 440), ClientSize = new(620, 560) };
        _settingsDialog = dialog;
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 54, FlowDirection = FlowDirection.RightToLeft, Padding = new(8) };
        var ok = MakeButton("ApplySettings", "OK");
        var cancel = MakeButton("CloseAdvancedSettings", "Zrušit");
        footer.Controls.AddRange([cancel, ok]);
        _settings.Visible = true; dialog.Controls.Add(_settings); dialog.Controls.Add(footer);
        var validation = new ConverterLabel { Dock = DockStyle.Bottom, Height = 34, Padding = new(12, 2, 12, 2), AccessibleName = "Kontrola nastavení" };
        dialog.Controls.Add(validation);
        validation.BringToFront();
        _settings.BringToFront();
        void ValidateDraft(object? sender, EventArgs e)
        {
            var error = _validation.ValidateOptions(_settings.Settings.Conversion);
            validation.Text = !ImageBatchSettings.ValidSubfolder(_settings.Settings.SubfolderName)
                ? "Zadejte platný název jedné podsložky bez cesty." : error?.Message ?? "";
            validation.Visible = validation.Text.Length > 0;
            ok.Enabled = validation.Text.Length == 0;
        }
        _settings.DraftChanged += ValidateDraft;
        dialog.AcceptButton = ok; dialog.CancelButton = cancel;
        bool accepted = false;
        ok.Click += (_, _) =>
        {
            try { SaveSettings(_settings.Settings); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { MessageBox.Show(dialog, ex.Message, "Nastavení se nepodařilo uložit"); return; }
            accepted = true; dialog.Close();
        };
        cancel.Click += (_, _) => dialog.Close();
        _settings.BeginEdit(_visible.FirstOrDefault(item => _selectedPaths.Contains(item.Path))?.Image);
        ApplyTheme(_dark ? HubTheme.Dark : HubTheme.Light);
        dialog.FormClosed += (_, _) =>
        {
            _settings.DraftChanged -= ValidateDraft;
            _settings.Visible = false; _surface.Controls.Add(_settings);
            _settings.EndEdit(accepted);
            _settingsDialog = null;
        };
        using (dialog) dialog.ShowDialog(FindForm());
        if (_returnFocus?.CanSelect == true) _returnFocus.Focus();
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
        _advanced.Enabled = CanEdit; _add.Enabled = CanEdit; _more.Enabled = !_stopping; _changeOutput.Enabled = CanEdit;
        _cancelImport.Visible = Importing; _cancelBatch.Visible = BatchRunning;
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
        if (_work.RowStyles[5].Height != statusHeight) _work.RowStyles[5].Height = statusHeight;
    }
    private void ThemeLayout(Color accent, ThemeColors colors)
    {
        Color surface = RadimHub.Controls.ControlTokens.For(_dark).Panel;
        _startBatch.BackColor = accent; _startBatch.ForeColor = _dark ? Color.FromArgb(16, 29, 43) : Color.White;
        _startBatch.FlatAppearance.BorderColor = accent;
        _progress.ForeColor = accent; _phase.ForeColor = accent;
        foreach (ContextMenuStrip menu in new[] { _addMenu, _moreMenu })
        {
            menu.BackColor = surface; menu.ForeColor = colors.Text;
            menu.Renderer = new ToolStripProfessionalRenderer(new ConverterMenuColors(surface, accent));
            foreach (ToolStripItem item in menu.Items) { item.BackColor = surface; item.ForeColor = colors.Text; }
        }
    }
    private void DisposeLayout() { _settingsDialog?.Close(); _settings.Dispose(); _addMenu.Dispose(); _moreMenu.Dispose(); }
}

internal sealed class ConverterMenuColors(Color surface, Color accent) : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground => surface;
    public override Color MenuItemSelected => Color.FromArgb((surface.R * 3 + accent.R) / 4, (surface.G * 3 + accent.G) / 4, (surface.B * 3 + accent.B) / 4);
    public override Color MenuItemBorder => accent;
    public override Color MenuBorder => accent;
}
