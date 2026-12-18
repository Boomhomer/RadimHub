using RadimHub.Controls;
using RadimHub.ImageProcessing;

namespace RadimHub.Modules.ImageConverter;

internal sealed partial class ConverterSettingsPanel : Panel
{
    private sealed record EditSnapshot(
        ImageBatchSettings Settings,
        ImageEditOperation[] Steps,
        int SelectedStep,
        string DirectoryText,
        ImageConversionOptions Carried,
        ImageTargetSize? TargetSize,
        ImageOutputNaming? Naming,
        string SubfolderText,
        bool TreeChecked,
        BatchCollisionPolicy CollisionPolicy,
        ImageMetadataMode MetadataMode,
        bool PreserveGps);

    // ---- Basic sidebar controls (always visible on Prism startup — only 4 fields) ----
    private readonly ComboBox _format = Choice("OutputFormat", Enum.GetValues<ImageFileFormat>().Select(ImageFormats.Label).ToArray());
    private readonly TrackBar _quality = new FluentSlider() { Name = "Quality", Minimum = 1, Maximum = 100, Value = 90, SmallChange = 1, LargeChange = 1, TickStyle = TickStyle.None, Height = 32, AutoSize = false };
    private readonly ComboBox _location = Choice("OutputLocation", "Do vybrané složky", "Do podsložky u originálů", "Přímo vedle originálů");
    private readonly TextBox _directory = new FluentTextBox() { Name = "OutputDirectory", BorderStyle = BorderStyle.FixedSingle, AccessibleName = "Výstupní složka", PlaceholderText = "Vyberte výstupní složku" };

    // ---- Authoritative pure domain state (never requires advanced controls to be built) ----
    private ImageConversionOptions _carried = new();
    private ImageTargetSize? _targetSize;
    private ImageOutputNaming? _naming;
    private ImageMetadataMode _metadataMode = ImageMetadataMode.Remove;
    private bool _preserveGps;
    private string _subfolderText = "Converted";
    private bool _treeChecked;
    private BatchCollisionPolicy _collisionPolicy = BatchCollisionPolicy.Overwrite;
    private readonly List<ImageEditOperation> _steps = [];
    private int _selectedStep = -1;

    // ---- Lazy Advanced UI state (PF-01: built per tab and per step type on first real use) ----
    private FluentTabControl? _tabs;
    private bool _advancedShellBuilt;
    private readonly bool[] _tabBuilt = new bool[5];
    private readonly FlowLayoutPanel?[] _tabPages = new FlowLayoutPanel?[5];
    private Action<Control>? _themeApplier;
    private FlowLayoutPanel _page = null!;
    private int _insertOrderBefore = -1;

    // Tab 0: Formát a kvalita
    private Label? _formatHint;
    private ComboBox? _tiffCompression;
    private NumericUpDown? _compression;
    private CheckBox? _lossless;

    // Tab 1: Úpravy obrazu (shell + Resize/Trim; Crop/AutoCrop/Canvas/Border/Overlay built lazily on first selection)
    private PipelinePhase? _preparation;
    private PipelinePhase? _finish;
    private PipelineStepList? _stepList;
    private FlowLayoutPanel? _stepButtons;
    private Button? _moveUp, _moveDown, _removeStep, _resetSteps, _addResize, _addTrim;
    private Label? _stepProblems, _dimensions;
    private CheckBox? _resizeEnabled;
    private ComboBox? _resize;
    private NumericUpDown? _width, _height, _percent;
    private CheckBox? _upscale;
    private FillColorPicker? _fill;
    private AnchorPicker? _anchor;
    private CheckBox? _trim;
    private NumericUpDown? _threshold, _padding;

    // Tab 2: Metadata
    private ComboBox? _metadata;
    private CheckBox? _gps;

    // Tab 3: Výstup
    private CheckBox? _tree;
    private FluentTextBox? _subfolder;
    private ComboBox? _collision;
    private Label? _warning;

    internal ImageBatchSettings Settings { get; private set; } = new();
    // The basic and advanced surfaces own different controls, but every value
    // still goes through this single settings builder. No synchronized copies.
    internal ModuleSidebarStack Basic { get; } = new() { Name = "BasicSettings" };
    internal event EventHandler? SettingsChanged;
    internal event EventHandler? DraftChanged;

    private readonly ImageProcessor _processor = new();
    private ImageInformation? _source;
    private bool _ready;
    private bool _refreshingSteps;
    private readonly Dictionary<Control, Label> _captions = new();
    private static readonly System.Globalization.CultureInfo Czech = System.Globalization.CultureInfo.GetCultureInfo("cs-CZ");
    private ImageBatchSettings? _before;
    private EditSnapshot? _beforeSnapshot;

    // The settings file also remembers the folder while beside-source mode is active.
    // Batch requests only receive the active directory from Committed.
    internal ImageBatchSettings ForStorage(ImageBatchSettings settings) => settings with
    {
        OutputDirectory = string.IsNullOrWhiteSpace(_directory.Text) ? null : _directory.Text
    };
    internal ImageBatchSettings Committed => _before ?? Settings;

    /// <summary>Registers the workspace theme applier so lazily created tabs/step editors inherit the active theme.</summary>
    internal void SetThemeApplier(Action<Control> applier) => _themeApplier = applier;

    internal ConverterSettingsPanel()
    {
        Name = "ConverterSettings"; Dock = DockStyle.Fill; AutoScroll = true;
        Basic.SuspendLayout();
        try
        {
            Field("Výstupní formát", _format, Basic);
            Field("Kvalita (1–100)", _quality, Basic);
            Field("Ukládání výsledků", _location, Basic);
            Field("Výstupní složka", _directory, Basic);
        }
        finally { Basic.ResumeLayout(false); }

        _format.SelectedIndexChanged += (_, _) => UpdateSettings();
        _location.SelectedIndexChanged += (_, _) => UpdateSettings();
        _directory.TextChanged += (_, _) => UpdateSettings();
        _quality.ValueChanged += (_, _) => UpdateSettings();

        VisibleChanged += (_, _) =>
        {
            if (Visible && !IsDisposed) { EnsureAdvancedShell(); KeepOrder(); }
        };

        SetSteps(ConverterRules.DefaultSequence(new(), new()).Operations);
        _location.SelectedIndex = 1;
        _ready = true;
        UpdateSettings();
    }

    /// <summary>Creates the tab container (5 tab headers) and populates only the active tab on first use.</summary>
    internal void EnsureAdvancedShell()
    {
        if (_advancedShellBuilt || IsDisposed) return;
        _advancedShellBuilt = true;
        SuspendLayout();
        try
        {
            _tabs = new FluentTabControl { Dock = DockStyle.Fill, AccessibleName = "Kategorie nastavení" };
            string[] titles = ["Formát a kvalita", "Úpravy obrazu", "Metadata", "Výstup", "Grafika"];
            for (int i = 0; i < titles.Length; i++)
            {
                var tab = new TabPage(titles[i]);
                var page = new FlowLayoutPanel
                {
                    Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown,
                    WrapContents = false, Padding = new(20)
                };
                tab.Controls.Add(page);
                _tabPages[i] = page;
                _tabs.TabPages.Add(tab);
            }
            _libraryPage = _tabs.TabPages[4];
            _tabs.SelectedIndexChanged += (_, _) =>
            {
                if (_tabs is null || IsDisposed) return;
                EnsureTabBuilt(_tabs.SelectedIndex);
                KeepOrder();
            };
            Controls.Add(_tabs);
            EnsureTabBuilt(0);
            EnsureTabBuilt(1);
            EnsureTabBuilt(2);
            EnsureTabBuilt(3);
        }
        finally { ResumeLayout(false); }
        _themeApplier?.Invoke(this);
    }

    private void EnsureTabBuilt(int index)
    {
        if (index < 0 || index >= _tabBuilt.Length || _tabBuilt[index] || IsDisposed) return;
        EnsureAdvancedShell();
        FlowLayoutPanel page = _tabPages[index]!;
        _tabBuilt[index] = true;
        bool ready = _ready;
        _ready = false;
        page.SuspendLayout();
        try
        {
            _page = page;
            _insertOrderBefore = -1;
            switch (index)
            {
                case 0: BuildFormatTab(); SyncFormatTab(); break;
                case 1: BuildStepsTab(); SyncStepsTab(); break;
                case 2: BuildMetadataTab(); SyncMetadataTab(); break;
                case 3: BuildOutputTab(); SyncOutputTab(); break;
                case 4: BuildLibraryTab(); break;
            }
            KeepOrder(page);
        }
        finally
        {
            page.ResumeLayout(false);
            _ready = ready;
        }
        _themeApplier?.Invoke(page);
        if (_ready) UpdateSettings();
    }

    private void BuildFormatTab()
    {
        _formatHint = new ConverterLabel { Text = "Kvalitu tohoto formátu upravíte posuvníkem v hlavním okně.", AutoSize = true, MaximumSize = new(360, 0) };
        _tiffCompression = Choice("TiffCompression", "Bez komprese", "LZW", "ZIP / Deflate");
        _compression = Number("PngCompression", 0, 9, 6);
        _lossless = Check("WebPLossless", "Bezztrátový WebP");
        Add(_formatHint);
        Field("Komprese TIFF", _tiffCompression);
        Field("Komprese PNG (0–9)", _compression);
        Add(_lossless);
        AddFormatFields();

        WireUpdate(_tiffCompression, _compression, _lossless, _progressive!, _avifSpeed!, _gifColors!,
            _targetEnabled!, _targetValue!, _targetMinQuality!, _targetCustomMax!, _targetMaxQuality!, _targetDownscale!, _targetMinScale!, _targetPolicy!);
        _jpegBackground!.ColorChanged += (_, _) => UpdateSettings();
        WireTarget();
    }

    private void SyncFormatTab()
    {
        if (!_tabBuilt[0]) return;
        _tiffCompression!.SelectedIndex = (int)_carried.TiffCompression;
        _compression!.Value = Math.Clamp(_carried.PngCompression, 0, 9);
        _lossless!.Checked = _carried.WebPLossless;
        _progressive!.Checked = _carried.JpegProgressive;
        _jpegBackground!.Color = _carried.JpegBackground;
        _avifSpeed!.Value = Math.Clamp(_carried.AvifSpeed, 0, 9);
        _gifColors!.Value = Math.Clamp(_carried.GifColors, 2, 256);
        LoadTarget(_targetSize);
    }

    private void BuildStepsTab()
    {
        _preparation = new PipelinePhase("PipelinePreparation", "Pevná příprava",
            "Načtení a kontrola obrázku, otočení podle EXIF a převod do sRGB.");
        _finish = new PipelinePhase("PipelineFinish", "Pevný závěr",
            "Metadata, uložení ve výstupním formátu, kontrola výsledku a bezpečné uložení souboru.");
        _stepList = new PipelineStepList();
        _moveUp = StepButton("MoveStepUp", "Nahoru", "Posunout vybraný krok nahoru (Alt+šipka nahoru)");
        _moveDown = StepButton("MoveStepDown", "Dolů", "Posunout vybraný krok dolů (Alt+šipka dolů)");
        _removeStep = StepButton("RemoveStep", "Odebrat", "Odebrat vybraný krok (Delete)");
        _resetSteps = StepButton("ResetPipeline", "Výchozí pořadí", "Obnovit výchozí pořadí: ořez bílých okrajů, potom změna rozměrů");
        _addResize = StepButton("AddResizeStep", "+ Rozměry", "Přidat změnu rozměrů za vybraný krok");
        _addTrim = StepButton("AddTrimStep", "+ Bílý ořez", "Přidat ořez bílých okrajů za vybraný krok");
        CreateStepActionButtons();
        _stepButtons = new FlowLayoutPanel { Name = "PipelineButtons", AutoSize = true, WrapContents = true, MaximumSize = new(320, 0) };
        _stepProblems = new ConverterLabel { Name = "PipelineProblems", AutoSize = true, MaximumSize = new(320, 0), Visible = false };
        _dimensions = new ConverterLabel { Name = "PredictedSize", AutoSize = true, MaximumSize = new(380, 0) };

        _resizeEnabled = Check("ResizeStepEnabled", "Použít tuto změnu rozměrů");
        _resize = Choice("ResizeMode", "Původní rozměry", "Vměstnat do rámečku", "Podle šířky", "Podle výšky", "Procenta", "Doplnit do rámečku", "Vyplnit a oříznout", "Nejkratší strana / pokrýt rámeček", "Přesně s deformací", "Poměr stran");
        _width = Number("TargetWidth", 1, ImageProcessingLimits.DefaultMaxDimension, 1000);
        _height = Number("TargetHeight", 1, ImageProcessingLimits.DefaultMaxDimension, 1000);
        _percent = Number("ResizePercent", 1, 10000, 100);
        _upscale = Check("AllowUpscale", "Povolit zvětšování");
        _fill = new FillColorPicker("PaddingColor", "Výplň");
        _anchor = new AnchorPicker("CropAnchor");
        CreateResizeExtraControls();

        _trim = Check("TrimWhite", "Oříznout bílé okraje");
        _threshold = Number("TrimThreshold", 1, 255, 250);
        _padding = Number("TrimPadding", 0, ImageProcessingLimits.DefaultMaxDimension, 2);

        Add(_preparation);
        Field("Pořadí úprav (provádí se shora dolů)", _stepList);
        _stepButtons.Controls.AddRange([_moveUp, _moveDown, _removeStep, _resetSteps, _addResize, _addCrop!, _addAutoCrop!, _addTrim, _addCanvas!, _addBorder!,
            _addOverlay!, _openLibrary!]);
        Add(_stepButtons);
        Add(_stepProblems);
        Add(_resizeEnabled);
        Field("Režim", _resize); Field("Šířka (px)", _width); Field("Výška (px)", _height); Field("Velikost (%)", _percent);
        Field("Poměr stran – předvolba", _ratioPreset!); Field("Poměr – šířka", _ratioWidth!); Field("Poměr – výška", _ratioHeight!);
        Field("Jak dosáhnout poměru", _aspectFit!); Field("Cílový rozměr", _aspectTarget!);
        Field("Výplň", _fill); Field("Umístění", _anchor); Add(_upscale);
        Field("Algoritmus převzorkování", _filter!); Add(_filterHelp!);
        Add(_trim); Field("Práh bílé (1–255)", _threshold); Field("Okraj po ořezu (px)", _padding);
        Add(_dimensions);
        Add(_finish); _finish.Margin = new(0, 14, 0, 8);

        WireResizeAndTrim();
        WireStepButtons();
        _stepList.Describe = index => index < _steps.Count ? StepText(_steps[index]) : "";
        _stepList.IsEnabledStep = index => index < _steps.Count && _steps[index].Enabled;
        _stepList.SelectedIndexChanged += (_, _) => { if (!_refreshingSteps) SelectStep(_stepList.SelectedIndex); };
        _stepList.MoveRequested += MoveStep;
        _stepList.MoveByKey += delta => MoveStep(_selectedStep, _selectedStep + delta);
        _stepList.RemoveRequested += RemoveStep;
        _stepList.ToggleRequested += ToggleStep;
        _moveUp.Click += (_, _) => MoveStep(_selectedStep, _selectedStep - 1);
        _moveDown.Click += (_, _) => MoveStep(_selectedStep, _selectedStep + 1);
        _removeStep.Click += (_, _) => RemoveStep();
        _addResize.Click += (_, _) => AddStep(new ResizeOperation(Guid.NewGuid(), new() { Mode = ImageResizeMode.Fit, Width = 1000, Height = 1000 }));
        _addTrim.Click += (_, _) => AddStep(new WhiteBorderTrimOperation(Guid.NewGuid()));
        _resetSteps.Click += (_, _) => ResetSteps();
    }

    private void SyncStepsTab()
    {
        if (!_tabBuilt[1]) return;
        EnsureAssetsLoaded();
        if (SelectedStep is { } sel) EnsureStepEditorBuilt(sel.Type);
        RefreshSteps();
        LoadStepControls();
    }

    private void BuildMetadataTab()
    {
        _metadata = Choice("Metadata", "Odstranit metadata", "Zachovat metadata");
        _gps = Check("PreserveGps", "Zachovat také GPS polohu");
        Field("EXIF / ICC / GPS", _metadata);
        Add(_gps);
        Add(new ConverterLabel { AutoSize = true, MaximumSize = new(234, 0), Text = "Orientace se použije před změnou rozměrů. Výstup vždy používá sRGB a jeho ICC profil. Zachování metadat ponechá podporované EXIF. Bez souhlasu s GPS se odstraní i XMP a IPTC." });
        WireUpdate(_metadata, _gps);
    }

    private void SyncMetadataTab()
    {
        if (!_tabBuilt[2]) return;
        _metadata!.SelectedIndex = (int)_metadataMode;
        _gps!.Checked = _preserveGps;
    }

    private void BuildOutputTab()
    {
        _tree = Check("PreserveTree", "Zachovat strukturu zdrojových složek");
        _subfolder = new FluentTextBox { Name = "OutputSubfolder", Text = "Converted" };
        _collision = Choice("CollisionPolicy", "Přeskočit", "Číslovat", "Dotázat se na přepis");
        _warning = new ConverterLabel { AutoSize = true, MaximumSize = new(400, 0) };
        Add(_tree);
        Field("Název podsložky u originálů", _subfolder);
        Field("Při shodě názvů", _collision);
        Add(_warning);
        AddNamingFields();

        WireUpdate(_tree, _collision, _counterStart!, _counterDigits!);
        _subfolder.TextChanged += (_, _) => UpdateSettings();
        WireNaming();
    }

    private void SyncOutputTab()
    {
        if (!_tabBuilt[3]) return;
        _tree!.Checked = _treeChecked;
        _subfolder!.Text = _subfolderText;
        _collision!.SelectedIndex = (int)_collisionPolicy;
        LoadNaming(_naming);
    }

    private void WireUpdate(params Control[] controls) => WireAction(UpdateSettings, controls);

    private static void WireAction(Action handler, params Control[] controls)
    {
        foreach (Control control in controls)
        {
            if (control is ComboBox combo) combo.SelectedIndexChanged += (_, _) => handler();
            else if (control is NumericUpDown number) number.ValueChanged += (_, _) => handler();
            else if (control is CheckBox check) check.CheckedChanged += (_, _) => handler();
        }
    }

    private void WireResizeAndTrim()
    {
        WireAction(EditResize, _resize!, _width!, _height!, _percent!, _upscale!, _resizeEnabled!, _filter!, _ratioWidth!, _ratioHeight!, _aspectFit!, _aspectTarget!);
        WireAction(EditTrim, _trim!, _threshold!, _padding!);
        WireRatioPreset(_ratioPreset!, _ratioWidth!, _ratioHeight!);
        _anchor!.ValueChanged += (_, _) => EditResize();
        _fill!.ColorChanged += (_, _) => EditResize();
    }

    internal void BrowseDirectory()
    {
        using var dialog = new FolderBrowserDialog { Description = "Výstupní složka obrázků", UseDescriptionForTitle = true };
        if (dialog.ShowDialog(Basic.FindForm()) == DialogResult.OK) { _directory.Text = dialog.SelectedPath; _location.SelectedIndex = 0; }
    }

    private void Field(string caption, Control control, Control? surface = null)
    {
        surface ??= this;
        var label = new ConverterLabel { Text = caption, AutoSize = true, Margin = new(0, 10, 0, 6) };
        control.AccessibleName = caption; _captions[control] = label;
        if (surface == this) { Add(label); Add(control); }
        else { control.Margin = new(0, 0, 0, 12); surface.Controls.Add(label); surface.Controls.Add(control); }
    }

    private void Add(Control control)
    {
        if (control is not Label) { control.Width = 320; control.Margin = new(0, 0, 0, 8); }
        _page.Controls.Add(control);
        if (_insertOrderBefore >= 0 && _insertOrderBefore <= _order.Count)
            _order.Insert(_insertOrderBefore++, control);
        else
            _order.Add(control);
    }

    // IC-C C3: the intended order of the page fields. A combo box first shown after its page already has a window gets its
    // window created late and WinForms then moves it in the collection to match the native z-order, which scrambles the
    // flow of captions and fields. The order is restored after every visibility change.
    private readonly List<Control> _order = [];
    private void KeepOrder(FlowLayoutPanel? onlyPage = null)
    {
        if (!_advancedShellBuilt) return;
        IEnumerable<FlowLayoutPanel> pages = onlyPage is not null
            ? [onlyPage]
            : _order.Select(c => c.Parent).OfType<FlowLayoutPanel>().Distinct();
        foreach (var page in pages)
        {
            var wanted = _order.Where(c => c.Parent == page).ToList();
            if (page.Controls.Cast<Control>().SequenceEqual(wanted)) continue;
            page.SuspendLayout();
            for (int i = 0; i < wanted.Count; i++)
                if (page.Controls.GetChildIndex(wanted[i]) != i) page.Controls.SetChildIndex(wanted[i], i);
            page.ResumeLayout();
        }
    }

    private static ComboBox Choice(string name, params string[] entries)
    {
        var result = new FluentComboBox { Name = name, DropDownStyle = ComboBoxStyle.DropDownList, IntegralHeight = true };
        result.Items.AddRange(entries); result.SelectedIndex = 0; return result;
    }
    private static NumericUpDown Number(string name, int min, int max, int value) => new()
    { Name = name, Minimum = min, Maximum = max, Value = value, BorderStyle = BorderStyle.FixedSingle, ThousandsSeparator = true };
    private static CheckBox Check(string name, string text) => new FluentCheckBox { Name = name, Text = text, AutoSize = true, AccessibleName = text };

    private void UpdateSettings()
    {
        if (!_ready) return;
        var format = (ImageFileFormat)_format.SelectedIndex;
        bool directory = _location.SelectedIndex == 0;

        void ShowField(Control field, bool relevant)
        {
            field.Visible = field.Enabled = relevant;
            if (_captions.TryGetValue(field, out var caption)) caption.Visible = relevant;
        }

        // Sync domain state from any built advanced tabs
        if (_tabBuilt[0])
        {
            _carried = _carried with
            {
                TiffCompression = format == ImageFileFormat.Tiff ? (TiffCompression)_tiffCompression!.SelectedIndex : TiffCompression.Lzw,
                PngCompression = (int)_compression!.Value,
                WebPLossless = format == ImageFileFormat.WebP && _lossless!.Checked,
                JpegProgressive = format == ImageFileFormat.Jpeg && _progressive!.Checked,
                AvifSpeed = (int)_avifSpeed!.Value,
                GifColors = (int)_gifColors!.Value,
                JpegBackground = _jpegBackground!.Color,
            };
        }
        if (_tabBuilt[2])
        {
            _metadataMode = (ImageMetadataMode)_metadata!.SelectedIndex;
            _preserveGps = _metadataMode == ImageMetadataMode.Preserve && _gps!.Checked;
        }
        if (_tabBuilt[3])
        {
            _subfolderText = _subfolder!.Text;
            _treeChecked = _tree!.Checked;
            _collisionPolicy = (BatchCollisionPolicy)_collision!.SelectedIndex;
            _naming = ReadNaming();
        }

        bool losslessWebP = format == ImageFileFormat.WebP && _carried.WebPLossless;
        ShowField(_quality, ImageFormats.UsesQuality(format) && !losslessWebP);
        ShowField(_directory, directory);
        _captions[_quality].Text = $"Kvalita · {_quality.Value}";

        var pipeline = new ImageEditPipeline(_steps);
        bool fixedOrder = ConverterRules.IsDefaultOrder(pipeline);
        bool metadata = _metadataMode == ImageMetadataMode.Preserve;

        var conversion = _carried with
        {
            TiffCompression = format == ImageFileFormat.Tiff ? _carried.TiffCompression : TiffCompression.Lzw,
            Format = format,
            Quality = (int)_quality.Value,
            WebPLossless = losslessWebP,
            JpegProgressive = format == ImageFileFormat.Jpeg && _carried.JpegProgressive,
            // The default sequence goes to the engine as the fixed options exactly as before IC-B; any other as a pipeline.
            Resize = fixedOrder ? ((ResizeOperation)_steps[1]).Resize : new(),
            WhiteBorderTrim = fixedOrder && _steps[0] is WhiteBorderTrimOperation trim
                ? new() { Enabled = trim.Enabled, Threshold = trim.Threshold, Padding = trim.Padding } : new(),
            Metadata = _metadataMode,
            PreserveGps = metadata && _preserveGps,
        };

        if (_tabBuilt[0]) _targetSize = ReadTarget(conversion);
        ImageTargetSize? effectiveTarget = _targetSize is not null && ImageTargetSize.Supports(conversion) ? _targetSize : null;

        Settings = new()
        {
            Conversion = conversion,
            Pipeline = fixedOrder ? null : pipeline,
            TargetSize = effectiveTarget,
            SubfolderName = _subfolderText,
            RememberTree = _treeChecked,
            OutputMode = _location.SelectedIndex switch
            {
                1 => BatchOutputMode.ConvertedBesideSource,
                2 => BatchOutputMode.BesideSource,
                _ => _treeChecked ? BatchOutputMode.PreserveDirectoryTree : BatchOutputMode.CommonDirectory
            },
            OutputDirectory = directory && !string.IsNullOrWhiteSpace(_directory.Text) ? _directory.Text : null,
            CollisionPolicy = _collisionPolicy,
            Naming = _naming,
        };

        // Update visibility/hints ONLY on already-built advanced tabs (wrapped in SuspendLayout to prevent layout storms)
        if (_tabBuilt[0])
        {
            FlowLayoutPanel p0 = _tabPages[0]!;
            p0.SuspendLayout();
            try
            {
                ShowField(_tiffCompression!, format == ImageFileFormat.Tiff);
                _formatHint!.Visible = format is ImageFileFormat.Jpeg or ImageFileFormat.Avif or ImageFileFormat.Bmp or ImageFileFormat.Gif;
                _formatHint.Text = ImageFormats.UsesQuality(format) ? "Kvalitu tohoto formátu upravíte posuvníkem v hlavním okně." : "Tento formát nemá další parametry.";
                ShowField(_compression!, format == ImageFileFormat.Png);
                ShowField(_lossless!, format == ImageFileFormat.WebP);
                ShowField(_progressive!, format == ImageFileFormat.Jpeg); ShowField(_jpegBackground!, format == ImageFileFormat.Jpeg);
                ShowField(_avifSpeed!, format == ImageFileFormat.Avif); ShowField(_gifColors!, format == ImageFileFormat.Gif);
                ShowTarget(ShowField, conversion, effectiveTarget);
            }
            finally { p0.ResumeLayout(false); }
            KeepOrder(p0);
        }

        if (_tabBuilt[1])
        {
            FlowLayoutPanel p1 = _tabPages[1]!;
            p1.SuspendLayout();
            try
            {
                var mode = (ImageResizeMode)_resize!.SelectedIndex;
                bool width = ConverterRules.UsesWidth(mode), height = ConverterRules.UsesHeight(mode);
                bool percent = mode == ImageResizeMode.Percentage, upscale = mode != ImageResizeMode.None;
                bool resizeStep = SelectedStep is ResizeOperation, trimStep = SelectedStep is WhiteBorderTrimOperation;
                bool aspect = mode == ImageResizeMode.AspectRatio;
                var fit = (AspectFit)Math.Max(0, _aspectFit!.SelectedIndex);
                width |= aspect && _aspectTarget!.SelectedIndex == 1; height |= aspect && _aspectTarget!.SelectedIndex == 2;
                ShowField(_resizeEnabled!, resizeStep); ShowField(_resize, resizeStep);
                ShowField(_width!, resizeStep && width); ShowField(_height!, resizeStep && height);
                ShowField(_percent!, resizeStep && percent); ShowField(_upscale!, resizeStep && upscale);
                ShowField(_fill!, resizeStep && (mode == ImageResizeMode.Pad || aspect && fit == AspectFit.Pad));
                ShowField(_anchor!, resizeStep && (mode is ImageResizeMode.FillCrop or ImageResizeMode.Pad || aspect && fit is AspectFit.Crop or AspectFit.Pad));
                _captions[_anchor!].Text = mode == ImageResizeMode.Pad || aspect && fit == AspectFit.Pad ? "Umístění obrázku na plátně" : "Umístění výřezu";
                ShowGeometry(ShowField, resizeStep, mode);
                ShowOverlay(ShowField);
                ShowField(_trim!, trimStep);
                ShowField(_threshold!, trimStep && _trim!.Checked); ShowField(_padding!, trimStep && _trim!.Checked);

                _moveUp!.Enabled = _selectedStep > 0;
                _moveDown!.Enabled = _selectedStep >= 0 && _selectedStep < _steps.Count - 1;
                _removeStep!.Enabled = SelectedStep is not null;
                foreach (var add in new[] { _addResize!, _addTrim!, _addCrop!, _addAutoCrop!, _addCanvas!, _addBorder!, _addOverlay! })
                    add.Enabled = _steps.Count < ImageEditPipeline.MaxOperations;
                _resetSteps!.Enabled = !fixedOrder;

                var problem = Settings.Pipeline is null ? null : _processor.ValidateOptions(Settings.Conversion, Settings.Pipeline);
                _stepProblems!.Text = problem is null ? "" : "Pořadí úprav nelze použít: " + problem.Message;
                _stepProblems.Visible = problem is not null;
                _dimensions!.Text = _source is null ? "Rozměry se určí pro každý obrázek zvlášť."
                    : _steps.Any(step => step is WhiteBorderTrimOperation { Enabled: true }) ? "Výsledné rozměry se určí po ořezu bílých okrajů."
                    : _steps.Any(step => step is AutoCropOperation { Enabled: true }) ? "Předpokládaný rozměr je neznámý: určí ho až automatický ořez podle obsahu."
                    : (Settings.Pipeline is null ? _processor.PredictSize(_source, Settings.Conversion)
                        : _processor.PredictSize(_source, Settings.Conversion, Settings.Pipeline)) is { } size ? $"Vybraný obrázek → {size.Width} × {size.Height} px"
                    : "Vybraný obrázek nelze převést se zadanými rozměry.";
            }
            finally { p1.ResumeLayout(false); }
            KeepOrder(p1);
        }

        if (_tabBuilt[2]) ShowField(_gps!, metadata);

        if (_tabBuilt[3])
        {
            FlowLayoutPanel p3 = _tabPages[3]!;
            p3.SuspendLayout();
            try
            {
                _tree!.Enabled = directory;
                ShowField(_subfolder!, _location.SelectedIndex == 1);
                _subfolder!.InvalidInput = !ImageBatchSettings.ValidSubfolder(_subfolder.Text);
                ShowNaming(ShowField, Settings);
                _warning!.Text = Settings.CollisionPolicy == BatchCollisionPolicy.Overwrite
                    ? "Kolize se zobrazí najednou před konverzí; existující výstup se nahradí jen po potvrzení. Nahrazení vyžaduje místní NTFS s podporou TxF."
                    : "";
                _warning.Visible = Settings.CollisionPolicy == BatchCollisionPolicy.Overwrite;
            }
            finally { p3.ResumeLayout(false); }
            KeepOrder(p3);
        }

        if (_before is null) SettingsChanged?.Invoke(this, EventArgs.Empty);
        else DraftChanged?.Invoke(this, EventArgs.Empty);
    }

    internal void Restore(ImageBatchSettings saved)
    {
        var conversion = saved.Conversion;
        _ready = false;
        try
        {
            _carried = conversion;
            _metadataMode = conversion.Metadata;
            _preserveGps = conversion.PreserveGps;
            _targetSize = saved.TargetSize;
            _naming = saved.Naming;
            _subfolderText = ImageBatchSettings.ValidSubfolder(saved.SubfolderName) ? saved.SubfolderName : "Converted";
            _treeChecked = saved.OutputMode == BatchOutputMode.PreserveDirectoryTree || saved.RememberTree;
            _collisionPolicy = saved.CollisionPolicy;

            _format.SelectedIndex = (int)conversion.Format;
            _quality.Value = Math.Clamp(conversion.Quality, 1, 100);
            _location.SelectedIndex = saved.OutputMode switch { BatchOutputMode.ConvertedBesideSource => 1, BatchOutputMode.BesideSource => 2, _ => 0 };
            _directory.Text = saved.OutputDirectory ?? "";

            // Steps keep what the controls can show, exactly as ConverterRules.Effective describes.
            SetSteps((saved.Pipeline?.Operations ?? ConverterRules.DefaultSequence(conversion.WhiteBorderTrim, conversion.Resize).Operations)
                .Select(step => step is ResizeOperation resize ? resize with { Resize = ConverterRules.NormalizeResize(resize.Resize) } : step));

            if (_tabBuilt[0]) SyncFormatTab();
            if (_tabBuilt[2]) SyncMetadataTab();
            if (_tabBuilt[3]) SyncOutputTab();
        }
        finally { _ready = true; }
        UpdateSettings();
    }

    internal void BeginEdit(ImageInformation? source)
    {
        EnsureAdvancedShell();
        // The library may have changed meanwhile (a profile package import, another window); it is not part of the draft.
        if (_assets is not null)
        {
            if (_tabBuilt[4]) _library!.Reload();
            if (_overlayBuilt || _tabBuilt[1]) AssetsChanged();
            else _assetsLoaded = false;
        }
        _before = Settings;
        _beforeSnapshot = new EditSnapshot(
            Settings,
            _steps.ToArray(),
            _selectedStep,
            _directory.Text,
            _carried,
            _targetSize,
            _naming,
            _subfolderText,
            _treeChecked,
            _collisionPolicy,
            _metadataMode,
            _preserveGps);
        _source = source;
        UpdateSettings();
    }

    internal void EndEdit(bool accept)
    {
        if (_before is null) return;
        EditSnapshot? snap = _beforeSnapshot;
        if (!accept && snap is not null)
        {
            _ready = false;
            try
            {
                _carried = snap.Carried;
                _targetSize = snap.TargetSize;
                _naming = snap.Naming;
                _subfolderText = snap.SubfolderText;
                _treeChecked = snap.TreeChecked;
                _collisionPolicy = snap.CollisionPolicy;
                _metadataMode = snap.MetadataMode;
                _preserveGps = snap.PreserveGps;

                _format.SelectedIndex = (int)snap.Settings.Conversion.Format;
                _quality.Value = Math.Clamp(snap.Settings.Conversion.Quality, 1, 100);
                _location.SelectedIndex = snap.Settings.OutputMode switch { BatchOutputMode.ConvertedBesideSource => 1, BatchOutputMode.BesideSource => 2, _ => 0 };
                _directory.Text = snap.DirectoryText;

                SetSteps(snap.Steps, snap.SelectedStep);
                if (_tabBuilt[0]) SyncFormatTab();
                if (_tabBuilt[2]) SyncMetadataTab();
                if (_tabBuilt[3]) SyncOutputTab();
            }
            finally { _ready = true; }
        }
        _beforeSnapshot = null;
        _before = null;
        _source = null;
        UpdateSettings();
    }

    // ---- editing steps (IC-B B3) ------------------------------------------------------------------------------------

    private static Button StepButton(string name, string text, string description) => new FluentButton
    {
        Name = name, Text = text, AccessibleName = description, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Margin = new(0, 0, 6, 6), Padding = new(6, 2, 6, 2)
    };

    private string StepText(ImageEditOperation step) => step switch
    {
        OverlayOperation overlay => OverlayText(overlay),
        WhiteBorderTrimOperation trim => $"Bílý ořez · práh {trim.Threshold}, okraj {trim.Padding} px",
        ResizeOperation resize => "Rozměry · " + GeometryText.Resize(resize, Czech),
        _ => GeometryText.Step(step, Czech) is { } text ? char.ToUpper(text[0], Czech) + text[1..] : "Neznámá úprava"
    };

    private ImageEditOperation? SelectedStep => _selectedStep >= 0 && _selectedStep < _steps.Count ? _steps[_selectedStep] : null;

    /// <summary>The step edited by the controls of type <typeparamref name="T"/>: the selected one, else the first of the type.</summary>
    private int Target<T>() where T : ImageEditOperation => SelectedStep is T ? _selectedStep : _steps.FindIndex(step => step is T);

    /// <summary>Replaces all steps; selects <paramref name="select"/>, by default the first resize (the most common edit).</summary>
    private void SetSteps(IEnumerable<ImageEditOperation> steps, int? select = null)
    {
        _steps.Clear();
        _steps.AddRange(steps);
        int preferred = select ?? Math.Max(0, _steps.FindIndex(step => step is ResizeOperation));
        _selectedStep = _steps.Count == 0 ? -1 : Math.Clamp(preferred, 0, _steps.Count - 1);
        if (_tabBuilt[1])
        {
            if (SelectedStep is { } sel) EnsureStepEditorBuilt(sel.Type);
            RefreshSteps();
            LoadStepControls();
        }
    }

    private void RefreshSteps()
    {
        if (!_tabBuilt[1] || _stepList is null) return;
        _refreshingSteps = true;
        try
        {
            _stepList.BeginUpdate();
            while (_stepList.Items.Count > _steps.Count) _stepList.Items.RemoveAt(_stepList.Items.Count - 1);
            for (int i = 0; i < _steps.Count; i++)
            {
                string text = StepText(_steps[i]) + (_steps[i].Enabled ? "" : " · vypnuto");
                if (i < _stepList.Items.Count) _stepList.Items[i] = text; else _stepList.Items.Add(text);
            }
            _stepList.SelectedIndex = _selectedStep;
            _stepList.EndUpdate();
        }
        finally { _refreshingSteps = false; }
        _stepList.Invalidate();
    }

    /// <summary>Shows the edited step of each type in its controls without writing anything back.</summary>
    private void LoadStepControls()
    {
        if (!_tabBuilt[1]) return;
        bool ready = _ready;
        _ready = false;
        try
        {
            int resizeIndex = Target<ResizeOperation>();
            if (resizeIndex >= 0 && _steps[resizeIndex] is ResizeOperation step)
            {
                var resize = step.Resize;
                _resizeEnabled!.Checked = step.Enabled;
                _resize!.SelectedIndex = (int)resize.Mode;
                _width!.Value = Math.Clamp(resize.Width ?? 1000, (int)_width.Minimum, (int)_width.Maximum);
                _height!.Value = Math.Clamp(resize.Height ?? 1000, (int)_height.Minimum, (int)_height.Maximum);
                _percent!.Value = Math.Clamp((decimal)(resize.Percent ?? 100), _percent.Minimum, _percent.Maximum);
                _upscale!.Checked = resize.AllowUpscale;
                LoadResizeExtras(step);
            }
            int trimIndex = Target<WhiteBorderTrimOperation>();
            if (trimIndex >= 0 && _steps[trimIndex] is WhiteBorderTrimOperation trim)
            {
                _trim!.Checked = trim.Enabled;
                _threshold!.Value = Math.Clamp((int)trim.Threshold, 1, 255);
                _padding!.Value = Math.Clamp(trim.Padding, (int)_padding.Minimum, (int)_padding.Maximum);
            }
            LoadGeometry(SelectedStep);
        }
        finally { _ready = ready; }
    }

    private void EditResize()
    {
        if (!_ready || !_tabBuilt[1]) return;
        int index = Target<ResizeOperation>();
        if (index >= 0 && _steps[index] is ResizeOperation step)
        {
            _steps[index] = ReadResize(step);
            RefreshSteps();
        }
        UpdateSettings();
    }

    private void EditTrim()
    {
        if (!_ready || !_tabBuilt[1]) return;
        int index = Target<WhiteBorderTrimOperation>();
        if (index >= 0 && _steps[index] is WhiteBorderTrimOperation step)
        {
            _steps[index] = step with { Enabled = _trim!.Checked, Threshold = (byte)_threshold!.Value, Padding = (int)_padding!.Value };
            RefreshSteps();
        }
        UpdateSettings();
    }

    private void StepsChanged(int select)
    {
        _selectedStep = _steps.Count == 0 ? -1 : Math.Clamp(select, 0, _steps.Count - 1);
        if (_tabBuilt[1] && SelectedStep is { } sel) EnsureStepEditorBuilt(sel.Type);
        RefreshSteps();
        LoadStepControls();
        UpdateSettings();
    }

    private void SelectStep(int index)
    {
        if (!_ready || index < 0 || index >= _steps.Count || index == _selectedStep) return;
        StepsChanged(index);
    }

    private void MoveStep(int from, int to)
    {
        if (!_ready || from < 0 || from >= _steps.Count || to < 0 || to >= _steps.Count || from == to) return;
        var step = _steps[from];
        _steps.RemoveAt(from);
        _steps.Insert(to, step);
        StepsChanged(to);
    }

    private void AddStep(ImageEditOperation step)
    {
        if (!_ready || _steps.Count >= ImageEditPipeline.MaxOperations) return;
        int at = _selectedStep < 0 ? _steps.Count : _selectedStep + 1;
        _steps.Insert(at, step);
        StepsChanged(at);
    }

    private void RemoveStep()
    {
        if (!_ready || SelectedStep is null) return;
        _steps.RemoveAt(_selectedStep);
        StepsChanged(Math.Min(_selectedStep, _steps.Count - 1));
    }

    private void ToggleStep()
    {
        if (!_ready || SelectedStep is not { } step) return;
        _steps[_selectedStep] = step with { Enabled = !step.Enabled };
        StepsChanged(_selectedStep);
    }

    /// <summary>The default order again; the parameters of the first trim and the first resize are kept.</summary>
    private void ResetSteps()
    {
        if (!_ready) return;
        var trim = _steps.OfType<WhiteBorderTrimOperation>().FirstOrDefault();
        var resize = _steps.OfType<ResizeOperation>().FirstOrDefault();
        _steps.Clear();
        _steps.AddRange(ConverterRules.DefaultSequence(
            trim is null ? new() : new() { Enabled = trim.Enabled, Threshold = trim.Threshold, Padding = trim.Padding },
            resize?.Resize ?? new()).Operations);
        // The resize keeps its IC-C parameters (filter, placement, ratio).
        if (resize is not null) _steps[1] = resize with { Id = ConverterRules.DefaultResizeId, Enabled = true };
        StepsChanged(1);
    }

    /// <summary>The steps in their order, for tests and for the workspace.</summary>
    internal IReadOnlyList<ImageEditOperation> Steps => _steps;
    internal int SelectedStepIndex => _selectedStep;
}
