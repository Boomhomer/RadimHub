using System.ComponentModel;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.PdfConverter.Data;
using RadimHub.PdfProcessing;
using RadimHub.Profiles;

namespace RadimHub.Modules.PdfConverter.UI;

/// <summary>The window of Scribe: the modes on the left, the files in the middle, the settings, the output and the main action on the right.</summary>
internal sealed partial class ScribeWorkspace : UserControl
{
    private const string NextToFirst = "vedle prvního souboru";

    private readonly ScribeServices _services;
    private readonly ITaskService _tasks;
    // Every mode keeps its own files, profile and last result.
    private readonly ModeState[] _states =
    [
        new(ScribeMode.PdfToImages), new(ScribeMode.Compose), new(ScribeMode.ExtractImages),
        new(ScribeMode.EditPages), new(ScribeMode.Compress), new(ScribeMode.PdfToText)
    ];
    private ModeState _state;
    private ScribeLook _look = new(true);

    // Sidebar
    private readonly ModuleSidebar _sidebar;
    private readonly ModuleSidebarStack _nav = new();
    private readonly ModuleSidebarStack _stack = new() { Name = "ScribeSettings" }; // of the right panel
    private readonly SettingsPanel _settings;
    private readonly TableLayoutPanel _root;
    private readonly FluentComboBox _profile = new() { Name = "ScribeProfile", AccessibleName = "Profil", DropDownStyle = ComboBoxStyle.DropDownList, Margin = new(0, 0, 0, 8) };
    private readonly ModuleNavigationItem[] _modes;
    private readonly Label _rule = new() { Height = 1, Margin = new(0, 4, 0, 14) };
    // Every field belongs to one mode, so its text stays while another mode is shown.
    private readonly FluentComboBox _format = Choice("ScribeFormat", "Formát", "JPEG", "PNG");
    private readonly FluentTextBox _dpi = Field("ScribeDpi", "Rozlišení (DPI)"), _quality = Field("ScribeQuality", "Kvalita JPEG");
    private readonly Label _dpiError = Note($"Rozlišení: zadejte {PdfLimits.MinDpi} až {PdfLimits.MaxDpi}."), _qualityError = Note("Kvalita: zadejte 1 až 100.");
    private readonly FluentComboBox _pages = Choice("ScribePages", "Stránky", "Všechny", "Jen první", "Rozsah");
    private readonly FluentTextBox _range = Field("ScribeRange", "Rozsah stránek", 200);
    private readonly Label _rangeError = Note("Zadejte například 1-3, 7.");
    private readonly FluentComboBox _result = Choice("ScribeResult", "Výsledek", "Jedno PDF", "Z každého souboru PDF");
    private readonly FluentTextBox _name = Field("ScribeName", "Název PDF", 120);
    private readonly Label _nameError = Note("Název má nepovolený znak.");
    private readonly FluentComboBox _pageSize = Choice("ScribePageSize", "Velikost stránky obrázku", "A4 s okrajem", "Podle obrázku");
    private readonly FluentTextBox _margin = Field("ScribeMargin", "Okraj (mm)");
    private readonly Label _marginError = Note($"Zadejte 0 až {PdfCompositionOptions.MaxMargin}.");
    private readonly FluentTextBox _minSize = Field("ScribeMinSize", "Nejmenší velikost (px)");
    private readonly Label _minSizeError = Note($"Zadejte 1 až {PdfExtractionOptions.LargestMinSize}.");
    private readonly Label _names;
    private readonly Control[] _order; // of the sidebar
    private readonly FieldPair _resolution;
    private readonly List<(Control[] Controls, Func<bool> Visible)> _groups = [];
    private readonly FluentButton _saveChanges = new() { Name = "ScribeSaveChanges", Text = "Uložit změny profilu", Height = 36, Margin = new(0, 0, 0, 8), Visible = false };
    private readonly QuietButton _saveAs = new() { Name = "ScribeSaveAs", Text = "Uložit jako profil…", Height = 32, Margin = new(0, 0, 0, 4), TextAlign = ContentAlignment.MiddleLeft };
    private readonly List<Label> _captions = [], _headings = [];
    private bool _syncing;

    // Main area
    private readonly MainArea _main;
    private readonly WorkspaceBackdrop _backdrop;
    private readonly Label _title = Line("ScribeTitle", "");
    private readonly FluentButton _add = new() { Name = "ScribeAdd", Text = "+ Přidat", AccessibleName = "Přidat soubory nebo složku" };
    private readonly FluentButton _convert = new() { Name = "ScribeConvert", Text = "Převést", Primary = true };
    private readonly FluentButton _cancel = new() { Name = "ScribeCancel", Text = "Zrušit" };
    private readonly FluentButton _open = new() { Name = "ScribeOpen", Text = "Otevřít", AccessibleName = "Otevřít výstup" };
    private readonly QuietButton _clear = new() { Name = "ScribeClear", Text = "Vyprázdnit" };
    private readonly QuietButton _up = new() { Name = "ScribeUp", Text = "↑", AccessibleName = "Posunout výš" };
    private readonly QuietButton _down = new() { Name = "ScribeDown", Text = "↓", AccessibleName = "Posunout níž" };
    private readonly Label _output = new() { Name = "ScribeOutput", Height = 54, Margin = new(0, 0, 0, 6), UseMnemonic = false, AutoEllipsis = true };
    private readonly FluentButton _change = new() { Name = "ScribeChange", Text = "Změnit…", AccessibleName = "Změnit výstupní složku" };
    private readonly PdfTable _table = new();
    private readonly ScribeProgress _progress = new() { Visible = false };
    private readonly Label _status = Line("ScribeStatus", "");
    private readonly ToolTip _tips = new(); // the own tip of a label does not show for a text on two lines
    private readonly ContextMenuStrip _addMenu = new(), _changeMenu = new();
    private readonly ToolStripMenuItem _nextToFirst, _chosen, _files;
    private string? _outputDirectory; // null: next to the first file
    private bool _inspecting;

    /// <summary>What one mode keeps while another one is shown.</summary>
    private sealed class ModeState(ScribeMode mode)
    {
        public readonly ScribeMode Mode = mode;
        public readonly List<PdfItem> Items = [];
        public Guid? Selected; // null is the built-in profile
        public ScribeProfile Saved = ScribeProfile.BuiltInOf(mode);
        public bool ProfilesLoaded;
        public string? LastFolder, LastOutput; // of the last batch; the output is its folder or the common PDF
        public bool ShowLastOutput;
        public string Status = "";
        public bool StatusIsError, ProgressVisible;
    }

    private List<PdfItem> _items => _state.Items;

    public ScribeWorkspace(ScribeServices services, ITaskService tasks)
    {
        _services = services;
        _tasks = tasks;
        _state = _states[0];
        SuspendLayout();
        Name = "ScribeWorkspace";
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9.5f);
        AllowDrop = true;
        MinimumSize = new(ModuleLayoutTokens.SidebarWidth + NarrowPanel + 340, 470); // the Shell keeps it also at a larger scale

        ModuleNavigationItem Mode(ScribeMode mode, string text, string icon)
        {
            var item = new ModuleNavigationItem(text, (g, box, ink) => CatalogIconRenderer.Draw(g, icon, box, new(ink, _look.Tokens.Panel, _look.Dark) { Tint = ink, Mono = ScribeLook.Contrast }))
                { Name = "ScribeMode" + mode, TabIndex = (int)mode };
            item.Click += (_, _) => SetMode(mode);
            return item;
        }
        _modes =
        [
            Mode(ScribeMode.PdfToImages, "PDF na obrázky", "ui-image"),
            Mode(ScribeMode.Compose, "Složit do PDF", "ui-copy"),
            Mode(ScribeMode.ExtractImages, "Vytáhnout obrázky", "ui-export"),
            Mode(ScribeMode.EditPages, "Upravit stránky", "ui-grid"),
            Mode(ScribeMode.Compress, "Zmenšit PDF", "ui-archive"),
            Mode(ScribeMode.PdfToText, "PDF na text", "ui-file")
        ];
        _names = Caption("");
        _names.Name = "ScribeNames";
        var qualityCaption = Caption("Kvalita JPEG");
        _resolution = new(Caption("DPI"), _dpi, qualityCaption, _quality);
        _name.PlaceholderText = "podle prvního souboru";
        _range.PlaceholderText = "1-3, 7";
        bool In(ScribeMode mode) => _state.Mode == mode;
        void Group(Func<bool> visible, params Control[] controls) { _groups.Add((controls, visible)); _stack.Controls.AddRange(controls); }
        _stack.Controls.Add(Heading("Nastavení"));
        Group(() => !In(ScribeMode.EditPages), Caption("Profil"), _profile);
        Group(() => In(ScribeMode.PdfToImages), Caption("Formát"), _format, _resolution);
        _groups.Add(([qualityCaption, _quality], () => In(ScribeMode.PdfToImages) && _format.SelectedIndex == 0));
        _stack.Controls.AddRange([_dpiError, _qualityError]);
        Group(() => In(ScribeMode.PdfToImages) || In(ScribeMode.PdfToText), Caption("Stránky"), _pages);
        Group(() => (In(ScribeMode.PdfToImages) || In(ScribeMode.PdfToText)) && _pages.SelectedIndex == 2, _range);
        _stack.Controls.Add(_rangeError);
        Group(() => In(ScribeMode.Compose), Caption("Výsledek"), _result);
        Group(() => In(ScribeMode.Compose), Caption("Velikost stránky obrázku"), _pageSize);
        Group(() => In(ScribeMode.Compose) && _pageSize.SelectedIndex == 0, Caption("Okraj (mm)"), _margin);
        _stack.Controls.Add(_marginError);
        Group(() => In(ScribeMode.ExtractImages), Caption("Nejmenší velikost (px)"), _minSize);
        _stack.Controls.Add(_minSizeError);
        Group(() => In(ScribeMode.EditPages), Caption("Rozdělit"), _splitMode);
        Group(() => In(ScribeMode.EditPages) && _splitMode.SelectedIndex == 2, Caption("Stránek v souboru"), _splitCount);
        _stack.Controls.Add(_splitCountError);
        Group(() => In(ScribeMode.EditPages) && _splitMode.SelectedIndex == 3, Caption("Rozsahy stránek"), _splitRanges);
        _stack.Controls.Add(_splitRangesError);
        Group(() => In(ScribeMode.Compress), Caption("Úroveň zmenšení"), _compressPreset);
        Group(() => In(ScribeMode.PdfToText), Caption("Záhlaví stránek"), _textHeaders);
        Group(() => !In(ScribeMode.EditPages), _saveChanges, _saveAs);
        _stack.Controls.AddRange([_passwordBtn, _rule, Heading("Uložení")]);
        Group(() => (In(ScribeMode.Compose) && _result.SelectedIndex == 0) || In(ScribeMode.EditPages), Caption("Název PDF"), _name);
        _stack.Controls.Add(_nameError);
        _stack.Controls.AddRange([Caption("Uložit do"), _output, new ButtonPair(_change, _open)]);
        Group(() => !In(ScribeMode.Compose) && !In(ScribeMode.EditPages), _names);
        _order = [.. _stack.Controls.Cast<Control>()];
        _sidebar = new ModuleSidebar(new ModuleBrandHeader(ScribeModule.Id, "Scribe", "Převody PDF"), _nav);
        _nav.Controls.AddRange(_modes);
        _settings = new SettingsPanel(_stack, _cancel, _convert) { Dock = DockStyle.Fill, Margin = Padding.Empty };

        _title.Font = new Font("Segoe UI", 14f, FontStyle.Bold);
        _up.Font = _down.Font = new Font("Segoe UI", 12f);
        _convert.Font = new Font("Segoe UI", 11f, FontStyle.Bold);
        _main = new MainArea(ArrangeMain) { Dock = DockStyle.Fill, Margin = Padding.Empty };
        _main.Controls.AddRange([_title, _table, _pageEditor, _progress, _status]);
        _table.SetTools(_up, _down, _clear, _add);
        _backdrop = new WorkspaceBackdrop(_main, ScribeModule.Id);

        _root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
        _root.ColumnStyles.Add(new(SizeType.Absolute, ModuleLayoutTokens.SidebarWidth));
        _root.ColumnStyles.Add(new(SizeType.Percent, 100));
        _root.ColumnStyles.Add(new(SizeType.Absolute, WidePanel));
        _root.RowStyles.Add(new(SizeType.Percent, 100));
        _root.Controls.Add(_sidebar, 0, 0);
        _root.Controls.Add(_main, 1, 0);
        _root.Controls.Add(_settings, 2, 0);
        Controls.Add(_root);

        _files = (ToolStripMenuItem)_addMenu.Items.Add("Soubory PDF…", null, (_, _) => PickFiles());
        _addMenu.Items.Add("Složku…", null, (_, _) => PickFolder());
        _chosen = (ToolStripMenuItem)_changeMenu.Items.Add("Vybrat složku…", null, (_, _) => PickOutput());
        _nextToFirst = (ToolStripMenuItem)_changeMenu.Items.Add("Vedle prvního souboru", null, (_, _) => SetOutput(null));
        _add.Click += (_, _) => _addMenu.Show(_add, new Point(0, _add.Height));
        _change.Click += (_, _) => _changeMenu.Show(_change, new Point(_change.Width, _change.Height), ToolStripDropDownDirection.BelowLeft);
        _convert.Click += (_, _) => _ = ConvertAsync();
        _cancel.Click += (_, _) => CancelBatch();
        _open.Click += (_, _) => _ = OpenOutputAsync();
        _clear.Click += (_, _) => Remove([.. _items]);
        _up.Click += (_, _) => MoveSelected(-1);
        _down.Click += (_, _) => MoveSelected(1);
        _table.List.KeyDown += OnListKeyDown;
        _table.List.ItemDrag += (_, _) => DragRows();
        _table.List.SelectedIndexChanged += (_, _) => UpdateMoves();
        _tips.SetToolTip(_up, "Posunout výš (Alt+šipka nahoru)");
        _tips.SetToolTip(_down, "Posunout níž (Alt+šipka dolů)");
        foreach (var label in (Label[])[_output, _status]) label.TextChanged += (_, _) => _tips.SetToolTip(label, label.Text);
        _profile.SelectedIndexChanged += (_, _) => { if (!_syncing) SelectProfile(((ProfileChoice)_profile.SelectedItem!).Id); };
        foreach (var box in Boxes) box.TextChanged += (_, _) => FieldsChanged();
        foreach (var box in Choices) box.SelectedIndexChanged += (_, _) => FieldsChanged();
        _saveChanges.Click += (_, _) => SaveChanges();
        _saveAs.Click += (_, _) => SaveAs();
        _timer.Tick += (_, _) => ShowProgress();
        WirePagesAndTools();

        ApplyTheme(true);
        foreach (var state in _states) ShowValues(state.Saved);
        LoadSettings();
        ShowMode();
        ResumeLayout(true);
    }

    private FluentTextBox[] Boxes => [_dpi, _quality, _range, _name, _margin, _minSize, _splitCount, _splitRanges];
    private FluentComboBox[] Choices => [_format, _pages, _result, _pageSize, _splitMode, _compressPreset, _textHeaders];

    private static FluentTextBox Field(string name, string caption, int length = 5) => new() { Name = name, AccessibleName = caption, MaxLength = length, Margin = new(0, 0, 0, 8) };
    private static FluentComboBox Choice(string name, string caption, params string[] items)
    {
        var box = new FluentComboBox { Name = name, AccessibleName = caption, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new(0, 0, 0, 8) };
        box.Items.AddRange(items);
        box.SelectedIndex = 0;
        return box;
    }
    private static Label Note(string text) => new() { Text = text, Height = 22, Margin = new(0, -5, 0, 4), UseMnemonic = false, Visible = false };
    private static Label Line(string name, string text) => new() { Name = name, Text = text, UseMnemonic = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private Label Caption(string text)
    {
        var label = new Label { Text = text, Height = 22, Margin = Padding.Empty, UseMnemonic = false, AutoEllipsis = true };
        _captions.Add(label);
        return label;
    }

    private Label Heading(string text)
    {
        var label = new Label { Text = text, Height = 28, Margin = Padding.Empty, UseMnemonic = false, Font = new Font("Segoe UI", 10.5f, FontStyle.Bold) };
        _headings.Add(label);
        return label;
    }

    /// <summary>Two short fields side by side with their captions above.</summary>
    private sealed class FieldPair : Panel
    {
        private readonly Control _first, _firstBox, _second, _secondBox;

        public FieldPair(Control first, Control firstBox, Control second, Control secondBox)
        {
            (_first, _firstBox, _second, _secondBox) = (first, firstBox, second, secondBox);
            Margin = new(0, 0, 0, 8);
            TabStop = false;
            Controls.AddRange([first, firstBox, second, secondBox]);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_first is null) return;
            int gap = LogicalToDeviceUnits(10), caption = LogicalToDeviceUnits(22), width = (Width - gap) / 2;
            _first.SetBounds(0, 0, width, caption);
            _firstBox.SetBounds(0, caption, width, _firstBox.Height);
            _second.SetBounds(width + gap, 0, width, caption);
            _secondBox.SetBounds(width + gap, caption, width, _secondBox.Height);
            Height = caption + _firstBox.Height;
        }
    }

    /// <summary>The surface of the main area; its owner places the controls, so the table can end below its last row.</summary>
    private sealed class MainArea(Action arrange) : Panel
    {
        protected override void OnCreateControl() { DoubleBuffered = true; base.OnCreateControl(); }
        protected override void OnLayout(LayoutEventArgs e) { arrange(); base.OnLayout(e); }
    }

    private const int WidePanel = 296, NarrowPanel = 248;

    protected override void OnLayout(LayoutEventArgs e)
    {
        // In a small window the list needs the space more than the settings.
        if (_root is { ColumnStyles.Count: 3 })
        {
            int panel = LogicalToDeviceUnits(Width < LogicalToDeviceUnits(1000) ? NarrowPanel : WidePanel);
            if (_root.ColumnStyles[2].Width != panel) _root.ColumnStyles[2].Width = panel;
        }
        base.OnLayout(e);
    }

    private void ArrangeMain()
    {
        if (_main is null) return; // the base constructor may lay out before the fields are set
        int Px(int value) => _main.LogicalToDeviceUnits(value);
        int left = Px(_main.ClientSize.Width < Px(520) ? 14 : 26), width = _main.ClientSize.Width - 2 * left, y = Px(18);
        if (width < Px(100)) return;
        _title.SetBounds(left - Px(3), y, width, Px(32));
        y += Px(32 + 12);
        int below = Px(14 + 7 + 8 + 42 + 10);
        int avail = Math.Max(Px(110), _main.ClientSize.Height - y - below);
        if (_pageEditor.Visible)
        {
            _pageEditor.SetBounds(left, y, width, avail);
            y += avail + Px(14);
        }
        else
        {
            int height = _table.FitHeight(avail);
            _table.SetBounds(left, y, width, height);
            y += height + Px(14);
        }
        _progress.SetBounds(left, y, width, Px(7));
        if (_progress.Visible) y += Px(7 + 8);
        _status.SetBounds(left - Px(3), y, width, Px(42));
    }

    public void ApplyTheme(bool dark)
    {
        var look = _look = new ScribeLook(dark);
        var tokens = look.Tokens;
        BackColor = tokens.Canvas;
        ForeColor = tokens.Text;
        _sidebar.ApplyTheme(dark);
        _nav.BackColor = ControlTokens.For(dark).Panel; // the shared sidebar keeps its panel colour in every mode
        PanelScroll.ApplyTheme(_nav, dark);
        _settings.ApplyTheme(look);
        PanelScroll.ApplyTheme(_stack, dark);
        foreach (var label in _captions) label.ForeColor = tokens.Muted;
        foreach (var label in _headings) label.ForeColor = tokens.Text;
        _rule.BackColor = tokens.Border;
        foreach (var item in _modes) item.ApplyTheme(ScribeModule.Id, dark);
        foreach (var label in (Label[])[_dpiError, _qualityError, _rangeError, _nameError, _marginError, _minSizeError, _splitCountError, _splitRangesError]) label.ForeColor = tokens.Error;
        foreach (var box in Boxes) look.Apply(box);
        foreach (var box in (FluentComboBox[])[_profile, .. Choices])
        {
            box.Accent = look.Accent;
            box.BackColor = tokens.Raised;
            box.ForeColor = tokens.Text;
        }
        foreach (var button in (FluentButton[])[_add, _convert, _cancel, _open, _clear, _up, _down, _passwordBtn, _change, _saveAs, _saveChanges]) look.Apply(button);
        _saveAs.ForeColor = look.Accent;
        foreach (var menu in (ContextMenuStrip[])[_addMenu, _changeMenu]) look.Apply(menu);
        _main.BackColor = tokens.Canvas;
        _title.ForeColor = _output.ForeColor = tokens.Text;
        _status.ForeColor = _state.StatusIsError ? tokens.Error : tokens.Muted;
        _table.ApplyTheme(look);
        _pageEditor.ApplyTheme(look);
        _progress.ApplyTheme(look);
        _backdrop.ApplyTheme(dark);
        Invalidate(true);
    }

    // ---- Modes -------------------------------------------------------------------------------------------------------

    /// <summary>Only in this mode the order of the files matters.</summary>
    private bool Ordered => _state.Mode == ScribeMode.Compose;
    internal ScribeMode Mode => _state.Mode;

    /// <summary>Shows another mode with its own files, profile and last result. Not while a batch runs.</summary>
    internal void SetMode(ScribeMode mode)
    {
        if (IsRunning || mode == _state.Mode) return;
        (_state.Status, _state.ProgressVisible) = (_status.Text, _progress.Visible);
        _state = _states[(int)mode];
        ShowMode();
        try { _services.SaveMode(mode); }
        catch (Exception error) when (IsDataError(error)) { ShowStatus("Zvolený režim si Scribe nezapamatuje. " + error.Message, true); }
        _ = InspectAsync();
    }

    private void ShowMode()
    {
        var mode = _state.Mode;
        foreach (var item in _modes) item.IsSelected = item == _modes[(int)mode];
        _title.Text = _modes[(int)mode].Text;
        _convert.Text = mode switch
        {
            ScribeMode.Compose => "Vytvořit PDF",
            ScribeMode.ExtractImages => "Vytáhnout obrázky",
            ScribeMode.EditPages => CurrentSplitMode == PdfSplitMode.None ? "Uložit PDF" : "Rozdělit PDF",
            ScribeMode.Compress => "Zmenšit PDF",
            ScribeMode.PdfToText => "Vytáhnout text",
            _ => "Převést"
        };
        _files.Text = Ordered ? "Soubory PDF a obrázky…" : "Soubory PDF…";
        _up.Visible = _down.Visible = Ordered;
        _pageEditor.Visible = mode == ScribeMode.EditPages;
        _table.Visible = !(_pageEditor.Visible);
        _table.SetMode(Ordered);
        _progress.Value = 1;
        _progress.Visible = _state.ProgressVisible;
        ShowStatus(_state.Status, _state.StatusIsError);
        if (mode != ScribeMode.EditPages) LoadProfiles();
        ItemsChanged();
    }

    // ---- Profiles ----------------------------------------------------------------------------------------------------

    private sealed record ProfileChoice(Guid? Id, string Name) { public override string ToString() => Name; }

    private static bool IsDataError(Exception error) =>
        error is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or KeyNotFoundException;

    /// <summary>Reads the profiles again; profiles can change in Settings. Values edited here stay.</summary>
    private void LoadProfiles()
    {
        var mode = _state.Mode;
        bool dirty = _state.ProfilesLoaded && Values() != _state.Saved;
        List<ProfileChoice> choices = [new(null, ScribeProfile.BuiltInNameOf(mode))];
        Guid? selected = null;
        var saved = ScribeProfile.BuiltInOf(mode);
        try
        {
            _services.Profiles.Reload();
            var library = _services.Profiles.Inspect();
            choices.AddRange(library.Profiles.Where(p => _services.Profiles.BeginDraft(p.Id).Value.Mode == mode).Select(p => new ProfileChoice(p.Id, p.Name)));
            Guid? wanted = _state.ProfilesLoaded ? _state.Selected : _services.LastProfile(mode);
            if (wanted is not null && choices.Any(c => c.Id == wanted))
            {
                selected = wanted;
                saved = _services.Profiles.BeginDraft(wanted!.Value).Value;
            }
            _state.ProfilesLoaded = true;
        }
        catch (Exception error) when (IsDataError(error)) { ShowStatus("Vlastní profily nelze načíst. " + error.Message, true); }
        _state.Selected = selected;
        _state.Saved = saved;
        _syncing = true;
        _profile.BeginUpdate();
        _profile.Items.Clear();
        _profile.Items.AddRange([.. choices]);
        _profile.SelectedIndex = choices.FindIndex(c => c.Id == selected);
        _profile.EndUpdate();
        _syncing = false;
        if (!dirty) ShowValues(saved); else UpdateState();
    }

    private void SelectProfile(Guid? id)
    {
        try
        {
            _state.Saved = id is { } own ? _services.Profiles.BeginDraft(own).Value : ScribeProfile.BuiltInOf(_state.Mode);
            _state.Selected = id;
            ShowValues(_state.Saved);
            _services.SaveLastProfile(_state.Mode, id);
        }
        catch (Exception error) when (IsDataError(error)) { ShowStatus("Výběr profilu se nepodařilo uložit. " + error.Message, true); }
    }

    private void ShowValues(ScribeProfile profile)
    {
        _syncing = true;
        switch (profile.Mode)
        {
            case ScribeMode.PdfToImages:
                _format.SelectedIndex = profile.Format == PdfImageFormat.Png ? 1 : 0;
                _dpi.Text = profile.Dpi.ToString();
                _quality.Text = profile.Quality.ToString();
                _pages.SelectedIndex = profile.Pages switch { "" => 0, "1" => 1, _ => 2 };
                _range.Text = _pages.SelectedIndex == 2 ? profile.Pages : "";
                break;
            case ScribeMode.Compose:
                _result.SelectedIndex = profile.OnePdf ? 0 : 1;
                _pageSize.SelectedIndex = profile.PageSize == PdfPageSize.A4 ? 0 : 1;
                _margin.Text = profile.Margin.ToString();
                break;
            case ScribeMode.ExtractImages:
                _minSize.Text = profile.MinSize.ToString();
                break;
            case ScribeMode.Compress:
                _compressPreset.SelectedIndex = profile.CompressionPreset switch
                {
                    PdfCompressionPreset.Email => 0,
                    PdfCompressionPreset.Print => 2,
                    _ => 1
                };
                break;
            case ScribeMode.PdfToText:
                _pages.SelectedIndex = profile.Pages switch { "" => 0, "1" => 1, _ => 2 };
                _range.Text = _pages.SelectedIndex == 2 ? profile.Pages : "";
                _textHeaders.SelectedIndex = profile.TextPageHeaders ? 0 : 1;
                break;
            default:
                break;
        }
        _syncing = false;
        UpdateState();
    }

    private void FieldsChanged() { if (!_syncing) UpdateState(); }

    private static int? Number(string text, int min, int max) => int.TryParse(text.Trim(), out int value) && value >= min && value <= max ? value : null;

    /// <summary>The value of a field; a hidden one does not matter and keeps the value of the profile.</summary>
    private static int? Number(FluentTextBox box, bool used, int kept, int min, int max) => used ? Number(box.Text, min, max) : kept;

    private string? PageText() => _pages.SelectedIndex switch { 0 => "", 1 => "1", _ => PageRange.TryParse(_range.Text, out var range) ? range!.ToString() : null };

    /// <summary>The entered values of the shown mode, or null when one of them is not valid. The name of the PDF is not a part of a profile.</summary>
    private ScribeProfile? Values()
    {
        var saved = _state.Saved;
        switch (_state.Mode)
        {
            case ScribeMode.PdfToImages:
                return Number(_dpi.Text, PdfLimits.MinDpi, PdfLimits.MaxDpi) is { } dpi && Number(_quality, _format.SelectedIndex == 0, saved.Quality, 1, 100) is { } quality && PageText() is { } pages
                    ? saved with { Dpi = dpi, Quality = quality, Format = _format.SelectedIndex == 1 ? PdfImageFormat.Png : PdfImageFormat.Jpeg, Pages = pages } : null;
            case ScribeMode.Compose:
                return Number(_margin, _pageSize.SelectedIndex == 0, saved.Margin, 0, PdfCompositionOptions.MaxMargin) is { } margin
                    ? saved with { OnePdf = _result.SelectedIndex == 0, PageSize = _pageSize.SelectedIndex == 0 ? PdfPageSize.A4 : PdfPageSize.ByImage, Margin = margin } : null;
            case ScribeMode.ExtractImages:
                return Number(_minSize.Text, 1, PdfExtractionOptions.LargestMinSize) is { } size ? saved with { MinSize = size } : null;
            case ScribeMode.Compress:
                PdfCompressionPreset preset = _compressPreset.SelectedIndex switch
                {
                    0 => PdfCompressionPreset.Email,
                    2 => PdfCompressionPreset.Print,
                    _ => PdfCompressionPreset.Reading
                };
                return saved with { CompressionPreset = preset };
            case ScribeMode.PdfToText:
                return PageText() is { } textPages ? saved with { Pages = textPages, TextPageHeaders = _textHeaders.SelectedIndex == 0 } : null;
            default:
                return saved;
        }
    }

    private bool NameIsValid => !(Ordered && _result.SelectedIndex == 0 || EditingPages) || _name.Text.Trim().Length == 0 || PdfCompositionOptions.IsName(_name.Text);

    /// <summary>The name of the used settings for the log; edited values are not the profile any more.</summary>
    private string ProfileText(ScribeProfile values) =>
        $"{(_profile.SelectedItem as ProfileChoice)?.Name}{(values == _state.Saved ? "" : " (upraveno)")} · {values.Describe()}";

    private void SaveChanges()
    {
        if (_state.Selected is not { } id || Values() is not { } values) return;
        try
        {
            var draft = _services.Profiles.BeginDraft(id);
            draft.Value = values;
            draft.Save();
            _state.Saved = values;
            ShowStatus("Profil uložen.");
        }
        catch (Exception error) when (IsDataError(error)) { ShowStatus("Profil se nepodařilo uložit. " + error.Message, true); }
        UpdateState();
    }

    private void SaveAs()
    {
        if (Values() is not { } values) return;
        using var dialog = new ProfileNameDialog(_look, values.Describe(), name => SaveProfile(name, values));
        dialog.ShowDialog(FindForm());
    }

    /// <summary>Creates and selects an own profile; returns the reason when it cannot be saved.</summary>
    internal string? SaveProfile(string name, ScribeProfile values)
    {
        if (Enum.GetValues<ScribeMode>().Any(mode => name.Trim().Equals(ScribeProfile.BuiltInNameOf(mode), StringComparison.OrdinalIgnoreCase))) return "Tento název má vestavěný profil.";
        try
        {
            _state.Selected = _services.Profiles.Create(name, values).Id;
            _services.SaveLastProfile(_state.Mode, _state.Selected);
        }
        catch (Exception error) when (IsDataError(error)) { return error.Message; }
        ShowValues(values);
        LoadProfiles();
        ShowStatus("Profil uložen.");
        return null;
    }

    // ---- Files and output --------------------------------------------------------------------------------------------

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, int> CountPages { get; set; } = path => { using var pdf = new PdfDocument(path); return pdf.PageCount; }; // tests let it fail
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, string?> OpenFolder { get; set; } = ShellLocations.OpenFolder; // tests do not open Explorer
    internal IReadOnlyList<PdfItem> Items => _items;

    private void PickFiles()
    {
        using var dialog = new OpenFileDialog { Title = Ordered ? "Přidat PDF a obrázky" : "Přidat soubory PDF", Filter = Ordered ? $"PDF a obrázky|*.pdf;{PdfComposition.ImagePattern}" : "PDF (*.pdf)|*.pdf", Multiselect = true };
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK) _ = AddAsync(dialog.FileNames);
    }

    private void PickFolder()
    {
        using var dialog = new FolderBrowserDialog { Description = Ordered ? "Přidat všechna PDF a obrázky ze složky" : "Přidat všechna PDF ze složky", UseDescriptionForTitle = true, ShowNewFolderButton = false };
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK) _ = AddAsync([dialog.SelectedPath]);
    }

    private void PickOutput()
    {
        using var dialog = new FolderBrowserDialog { Description = "Kam ukládat výsledky", UseDescriptionForTitle = true, SelectedPath = _outputDirectory ?? "" };
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK) SetOutput(dialog.SelectedPath);
    }

    private void LoadSettings()
    {
        try
        {
            var settings = _services.ReadSettings();
            _outputDirectory = settings.OutputDirectory;
            _state = _states[(int)settings.Mode];
        }
        catch (Exception error) when (IsDataError(error)) { (_state.Status, _state.StatusIsError) = ("Výstupní složku nelze načíst. " + error.Message, true); }
    }

    internal void SetOutput(string? directory)
    {
        _outputDirectory = directory;
        _state.ShowLastOutput = false;
        try { _services.SaveOutputDirectory(directory); }
        catch (Exception error) when (IsDataError(error)) { ShowStatus("Výstupní složku si Scribe nezapamatuje. " + error.Message, true); }
        UpdateState();
    }

    /// <summary>Adds usable files and those directly in folders. Files already in the list are not added again.</summary>
    internal async Task AddAsync(IReadOnlyList<string> paths)
    {
        if (IsRunning) return;
        var state = _state;
        var (files, skipped, problem) = await Task.Run(() => Find(paths, state.Mode)); // a folder can be on a slow network
        if (IsDisposed || IsRunning || state != _state) return;
        var known = _items.Select(item => item.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int before = _items.Count;
        foreach (string file in files) if (known.Add(file)) _items.Add(new(file, state.Mode));
        _state.ShowLastOutput = false;
        _progress.Visible = false;
        ShowStatus(problem ?? (skipped > 0 ? $"Vynecháno, není PDF{(Ordered ? " ani obrázek" : "")}: {Czech.Files(skipped)}."
            : files.Count == 0 ? $"Ve složce není žádné PDF{(Ordered ? " ani obrázek" : "")}." : _items.Count == before ? "Soubory už v seznamu jsou." : ""), problem is not null);
        ItemsChanged();
        await InspectAsync();
    }

    [System.Runtime.InteropServices.DllImport("shlwapi.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int StrCmpLogicalW(string a, string b);
    /// <summary>The order of Windows Explorer: foto2 is before foto10.</summary>
    private static readonly IComparer<string> Natural = Comparer<string>.Create((a, b) => StrCmpLogicalW(Path.GetFileName(a), Path.GetFileName(b)));

    private static (List<string> Files, int Skipped, string? Problem) Find(IReadOnlyList<string> paths, ScribeMode mode)
    {
        bool ordered = mode == ScribeMode.Compose;
        List<string> single = [], files = [];
        int skipped = 0;
        string? problem = null;
        foreach (string path in paths)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    var found = Directory.EnumerateFiles(path).Where(Usable);
                    files.AddRange(ordered ? found.Order(Natural) : found.Order(StringComparer.CurrentCultureIgnoreCase));
                }
                else if (Usable(path)) (ordered ? single : files).Add(Path.GetFullPath(path));
                else skipped++;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { problem = $"Složku „{path}“ nelze přečíst. {error.Message}"; }
        }
        // Windows hands dropped files over from the one under the mouse, so their order says nothing.
        return ([.. single.Order(Natural), .. files], skipped, problem);
        bool Usable(string file) => PdfComposition.IsPdf(file) || ordered && PdfComposition.IsImage(file);
    }

    /// <summary>Finds the page counts and unusable files one by one in the background. A batch interrupts it.</summary>
    private async Task InspectAsync()
    {
        if (_inspecting) return;
        _inspecting = true;
        try
        {
            while (!IsDisposed && !IsRunning && _items.Find(item => !item.Inspected) is { } item)
            {
                var (pages, info, error, needsPwd) = await Task.Run<(int, string, string?, bool)>(() =>
                {
                    _passwords.TryGetValue(item.Path, out string? pwd);
                    try
                    {
                        if (item.Mode != ScribeMode.Compose)
                        {
                            if (pwd is null) return (CountPages(item.Path), "", null, false);
                            using var pdf = new PdfDocument(item.Path, pwd);
                            return (pdf.PageCount, "otevřeno heslem", null, false);
                        }
                        var (count, details) = PdfComposition.Inspect(item.Path, pwd);
                        string extra = pwd is not null ? (string.IsNullOrEmpty(details) ? "otevřeno heslem" : $"otevřeno heslem, {details}") : details;
                        return (count, extra, null, false);
                    }
                    catch (PdfException e) { return (0, "", e.Message, e.Code == PdfErrorCode.Password); }
                    catch (Exception e) { return (0, "", "Soubor nelze zkontrolovat. " + e.Message, false); } // one file must not end the others
                });
                item.Inspected = true;
                if (IsDisposed || IsRunning || item.State is not null) continue; // the batch knows better
                (item.Pages, item.Info, item.Error, item.NeedsPassword) = (pages, info, error, needsPwd);
                if (_items.IndexOf(item) is >= 0 and var index) _table.Update(index);
                UpdateState();
            }
        }
        finally { _inspecting = false; }
    }

    private void Remove(IReadOnlyCollection<PdfItem> items)
    {
        if (IsRunning || items.Count == 0) return;
        foreach (PdfItem item in items) _passwords.Remove(item.Path);
        _items.RemoveAll(items.Contains);
        if (_items.Count == 0) { _progress.Visible = false; ShowStatus(""); }
        ItemsChanged();
    }

    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Delete) Remove([.. _table.List.SelectedItems.Cast<ListViewItem>().Select(row => (PdfItem)row.Tag!)]);
        else if (e.KeyData == (Keys.Control | Keys.A)) foreach (ListViewItem row in _table.List.Items) row.Selected = true;
        else if (Ordered && e.KeyData == (Keys.Alt | Keys.Up)) MoveSelected(-1);
        else if (Ordered && e.KeyData == (Keys.Alt | Keys.Down)) MoveSelected(1);
        else return;
        e.Handled = e.SuppressKeyPress = true;
    }

    // ---- Order of the files ------------------------------------------------------------------------------------------

    private const string RowsFormat = "RadimNexus.Scribe.Rows";
    private List<PdfItem>? _dragged; // the rows dragged inside this window

    private List<PdfItem> SelectedItems => [.. _table.List.SelectedIndices.Cast<int>().Order().Select(index => _items[index])];

    /// <summary>Moves the selected files by one row; files at the edge stay there and keep their order.</summary>
    internal void MoveSelected(int step)
    {
        var selected = SelectedItems;
        if (IsRunning || !Ordered || selected.Count == 0) return;
        var order = new List<PdfItem>(_items);
        if (step > 0) order.Reverse();
        for (int i = 1; i < order.Count; i++)
            if (selected.Contains(order[i]) && !selected.Contains(order[i - 1])) (order[i - 1], order[i]) = (order[i], order[i - 1]);
        if (step > 0) order.Reverse();
        SetOrder(order, selected, step < 0 ? selected[0] : selected[^1]);
    }

    /// <summary>Moves files before the given row, or to the end.</summary>
    internal void MoveTo(IReadOnlyList<PdfItem> moved, int index)
    {
        if (IsRunning || !Ordered || moved.Count == 0) return;
        var before = _items.Take(index).Except(moved);
        var after = _items.Skip(index).Except(moved);
        SetOrder([.. before, .. moved, .. after], moved, moved[^1]);
    }

    private void SetOrder(List<PdfItem> order, IReadOnlyList<PdfItem> selected, PdfItem visible)
    {
        if (order.SequenceEqual(_items)) return;
        _items.Clear();
        _items.AddRange(order);
        _state.ShowLastOutput = false;
        ItemsChanged();
        _table.Select(selected, visible);
        ShowStatus("");
    }

    private void DragRows()
    {
        if (IsRunning || !Ordered) return;
        _dragged = SelectedItems;
        try { _table.List.DoDragDrop(new DataObject(RowsFormat, "1"), DragDropEffects.Move); }
        finally { _dragged = null; _table.ShowInsertion(null); }
    }

    protected override void OnDragEnter(DragEventArgs e) { base.OnDragEnter(e); e.Effect = Effect(e); }

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        e.Effect = Effect(e);
        if (IsRows(e)) _table.ShowInsertion(_table.InsertionAt(new(e.X, e.Y), scroll: true));
    }

    protected override void OnDragLeave(EventArgs e) { base.OnDragLeave(e); _table.ShowInsertion(null); }

    protected override void OnDragDrop(DragEventArgs e)
    {
        base.OnDragDrop(e);
        _table.ShowInsertion(null);
        if (IsRows(e)) MoveTo(_dragged!, _table.InsertionAt(new(e.X, e.Y)));
        else if (e.Data?.GetData(DataFormats.FileDrop) is string[] paths)
        {
            if (EditingPages)
            {
                string? pdf = paths.FirstOrDefault(PdfComposition.IsPdf);
                if (pdf is not null) _ = OpenPdfInPageEditorAsync(pdf);
                else ShowStatus("Přetáhněte soubor PDF.", true);
            }
            else _ = AddAsync(paths);
        }
    }

    private bool IsRows(DragEventArgs e) => _dragged is not null && e.Data?.GetDataPresent(RowsFormat) == true;
    private DragDropEffects Effect(DragEventArgs e) => IsRunning ? DragDropEffects.None : IsRows(e) ? DragDropEffects.Move
        : e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;

    private async Task OpenOutputAsync()
    {
        if (_state.LastFolder is not { } folder) return;
        string? problem = await Task.Run(() => OpenFolder(folder));
        if (problem is not null && !IsDisposed) ShowStatus(problem, true);
    }

    internal string Tip(Control control) => _tips.GetToolTip(control) ?? "";

    // ---- State -------------------------------------------------------------------------------------------------------

    private void ItemsChanged()
    {
        _table.SetItems(_items);
        UpdateState();
        _main.PerformLayout();
    }

    private void ShowStatus(string text, bool error = false)
    {
        _state.StatusIsError = error;
        _status.Text = text;
        _status.ForeColor = error ? _look.Tokens.Error : _look.Tokens.Muted;
        _main?.PerformLayout();
    }

    private void UpdateState()
    {
        bool idle = !IsRunning, images = _state.Mode == ScribeMode.PdfToImages, textMode = _state.Mode == ScribeMode.PdfToText, edit = EditingPages;
        var values = Values();
        _stack.SuspendLayout();
        foreach (var (controls, visible) in _groups) foreach (var control in controls) control.Visible = visible();
        void Mark(FluentTextBox box, Label note, bool wrong) => box.InvalidInput = note.Visible = wrong;
        Mark(_dpi, _dpiError, images && Number(_dpi.Text, PdfLimits.MinDpi, PdfLimits.MaxDpi) is null);
        Mark(_quality, _qualityError, images && _format.SelectedIndex == 0 && Number(_quality.Text, 1, 100) is null);
        Mark(_range, _rangeError, (images || textMode) && PageText() is null);
        Mark(_name, _nameError, !NameIsValid);
        Mark(_margin, _marginError, Ordered && _pageSize.SelectedIndex == 0 && Number(_margin.Text, 0, PdfCompositionOptions.MaxMargin) is null);
        Mark(_minSize, _minSizeError, _state.Mode == ScribeMode.ExtractImages && values is null);
        Mark(_splitCount, _splitCountError, edit && CurrentSplitMode == PdfSplitMode.EveryNPages && Number(_splitCount.Text, 1, PdfLimits.MaxPages) is null);
        Mark(_splitRanges, _splitRangesError, edit && CurrentSplitMode == PdfSplitMode.ByRanges && !PdfSplitRanges.TryParse(_splitRanges.Text, out _));
        _names.Text = "Např. " + (_state.Mode switch
        {
            ScribeMode.PdfToImages => _format.SelectedIndex == 1 ? "stitek.png, stitek_2.png" : "stitek.jpg, stitek_2.jpg",
            ScribeMode.ExtractImages => "stitek_1.jpg, stitek_2.png",
            ScribeMode.Compress => "navod.pdf",
            ScribeMode.PdfToText => "navod.txt",
            _ => ""
        });
        if (edit)
            _convert.Text = CurrentSplitMode == PdfSplitMode.None ? "Uložit PDF" : "Rozdělit PDF";
        _saveChanges.Visible = !edit && _state.Selected is not null && values is not null && values != _state.Saved;
        // A control that is shown for the first time gets a new window on top of the others, and with it another place.
        for (int i = 0; i < _order.Length; i++) if (_stack.Controls[i] != _order[i]) _stack.Controls.SetChildIndex(_order[i], i);
        _stack.ResumeLayout();
        _saveAs.Enabled = _saveChanges.Enabled = !edit && idle && values is not null;
        foreach (var control in (Control[])[_profile, _add, _change, .. Boxes, .. Choices]) control.Enabled = idle;
        foreach (var item in _modes) item.Enabled = idle || item.IsSelected;
        _convert.Enabled = edit
            ? idle && _pageEditor.SourcePath is not null && _pageEditor.Pages.Count > 0 && SplitOptionsValid && NameIsValid
            : idle && values is not null && NameIsValid && _items.Count > 0;
        _clear.Enabled = idle && _items.Count > 0;
        bool hasPasswordFiles = !edit && _items.Any(i => i.NeedsPassword);
        _passwordBtn.Visible = hasPasswordFiles;
        _passwordBtn.Enabled = idle && hasPasswordFiles;
        _cancel.Enabled = !idle && !_canceling;
        _cancel.Visible = !idle;
        _table.AcceptsFiles = idle;
        _open.Enabled = _state.LastFolder is not null;
        if (Ordered) _table.SetCommon(_result.SelectedIndex == 0);
        UpdateMoves();
        _nextToFirst.Checked = _outputDirectory is null;
        _chosen.Checked = _outputDirectory is not null;
        string? parent = _outputDirectory ?? (edit ? (_pageEditor.SourcePath is { } sp ? Path.GetDirectoryName(sp) : null) : (_items.Count > 0 ? Path.GetDirectoryName(_items[0].Path) : null));
        _output.Text = _state.ShowLastOutput && _state.LastOutput is not null ? _state.LastOutput
            : parent is null ? NextToFirst : Path.Combine(parent, "Scribe_<datum a čas>", CommonName is { } name ? name + ".pdf" : "");
    }

    /// <summary>The name of the common PDF, or null when each file has its own result.</summary>
    private string? CommonName
    {
        get
        {
            if (EditingPages && CurrentSplitMode == PdfSplitMode.None && _pageEditor.SourcePath is { } sp && NameIsValid)
                return _name.Text.Trim() is { Length: > 0 } nm ? nm : Path.GetFileNameWithoutExtension(sp);
            return !Ordered || _result.SelectedIndex != 0 || _items.Count == 0 || !NameIsValid ? null
                : _name.Text.Trim() is { Length: > 0 } name ? name : Path.GetFileNameWithoutExtension(_items[0].Path);
        }
    }

    private void UpdateMoves()
    {
        if (!Ordered) return;
        var selected = _table.List.SelectedIndices.Cast<int>().Order().ToArray();
        // Nothing moves when the selected rows already fill the edge.
        _up.Enabled = !IsRunning && selected.Length > 0 && selected[^1] >= selected.Length;
        _down.Enabled = !IsRunning && selected.Length > 0 && selected[0] < _items.Count - selected.Length;
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible && _state.ProfilesLoaded && !IsRunning && !Disposing && !IsDisposed) LoadProfiles();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _passwords.Clear();
            CancelBatch();
            _timer.Dispose();
            _backdrop.Dispose();
            _tips.Dispose();
            _addMenu.Dispose();
            _changeMenu.Dispose();
        }
        base.Dispose(disposing);
    }
}
