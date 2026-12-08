using RadimHub.Controls;
using RadimHub.ImageProcessing;

namespace RadimHub.Modules.ImageConverter;

internal sealed partial class ConverterSettingsPanel : Panel
{
    private readonly ComboBox _format = Choice("OutputFormat", Enum.GetValues<ImageFileFormat>().Select(ImageFormats.Label).ToArray());
    private readonly TrackBar _quality = new FluentSlider() { Name = "Quality", Minimum = 1, Maximum = 100, Value = 90, SmallChange = 1, LargeChange = 1, TickStyle = TickStyle.None, Height = 32, AutoSize = false };
    private readonly ComboBox _tiffCompression = Choice("TiffCompression", "Bez komprese", "LZW", "ZIP / Deflate");
    private readonly NumericUpDown _compression = Number("PngCompression", 0, 9, 6);
    private readonly CheckBox _lossless = Check("WebPLossless", "Bezztrátový WebP");
    private readonly ComboBox _resize = Choice("ResizeMode", "Původní rozměry", "Vměstnat do rámečku", "Podle šířky", "Podle výšky", "Procenta", "Doplnit do rámečku", "Vyplnit a oříznout", "Nejkratší strana / pokrýt rámeček", "Přesně s deformací", "Poměr stran");
    private readonly NumericUpDown _width = Number("TargetWidth", 1, 16384, 1000);
    private readonly NumericUpDown _height = Number("TargetHeight", 1, 16384, 1000);
    private readonly NumericUpDown _percent = Number("ResizePercent", 1, 10000, 100);
    private readonly CheckBox _upscale = Check("AllowUpscale", "Povolit zvětšování");
    private readonly CheckBox _trim = Check("TrimWhite", "Oříznout bílé okraje");
    private readonly NumericUpDown _threshold = Number("TrimThreshold", 1, 255, 250);
    private readonly NumericUpDown _padding = Number("TrimPadding", 0, 16384, 2);
    private readonly ComboBox _metadata = Choice("Metadata", "Odstranit metadata", "Zachovat metadata");
    private readonly CheckBox _gps = Check("PreserveGps", "Zachovat také GPS polohu");
    private readonly TextBox _directory = new FluentTextBox() { Name = "OutputDirectory", BorderStyle = BorderStyle.FixedSingle, AccessibleName = "Výstupní složka", PlaceholderText = "Vyberte výstupní složku" };
    private readonly ComboBox _collision = Choice("CollisionPolicy", "Přeskočit", "Číslovat", "Dotázat se na přepis");
    private readonly Label _warning = new ConverterLabel() { AutoSize = true, MaximumSize = new(400, 0) };
    internal ImageBatchSettings Settings { get; private set; } = new();
    // The basic and advanced surfaces own different controls, but every value
    // still goes through this single settings builder. No synchronized copies.
    internal ModuleSidebarStack Basic { get; } = new() { Name = "BasicSettings" };
    internal event EventHandler? SettingsChanged;
    internal event EventHandler? DraftChanged;
    private readonly Label _dimensions = new ConverterLabel { Name = "PredictedSize", AutoSize = true, MaximumSize = new(380, 0) };
    private readonly ImageProcessor _processor = new();
    private ImageInformation? _source;
    private bool _ready;
    private readonly Dictionary<Control, Label> _captions = new();
    private readonly ComboBox _location = Choice("OutputLocation", "Do vybrané složky", "Do podsložky u originálů", "Přímo vedle originálů");
    private readonly FluentTextBox _subfolder = new() { Name = "OutputSubfolder", Text = "Converted" };
    private readonly CheckBox _tree = Check("PreserveTree", "Zachovat strukturu zdrojových složek");
    private readonly FillColorPicker _fill = new("PaddingColor", "Výplň");
    private readonly Label _formatHint = new ConverterLabel { Text = "Kvalitu tohoto formátu upravíte posuvníkem v hlavním okně.", AutoSize = true, MaximumSize = new(360, 0) };
    private readonly AnchorPicker _anchor = new("CropAnchor");
    private readonly FluentTabControl _tabs = new() { Dock = DockStyle.Fill, AccessibleName = "Kategorie nastavení" };
    // IC-B B3: the orderable editing steps between the fixed preparation and the fixed finish. The resize and trim
    // controls edit the selected step of their type; a change of a hidden control edits the first step of its type.
    private readonly List<ImageEditOperation> _steps = [];
    private int _selectedStep = -1;
    private bool _refreshingSteps;
    private readonly PipelineStepList _stepList = new();
    private readonly CheckBox _resizeEnabled = Check("ResizeStepEnabled", "Použít tuto změnu rozměrů");
    private readonly Button _moveUp = StepButton("MoveStepUp", "Nahoru", "Posunout vybraný krok nahoru (Alt+šipka nahoru)");
    private readonly Button _moveDown = StepButton("MoveStepDown", "Dolů", "Posunout vybraný krok dolů (Alt+šipka dolů)");
    private readonly Button _removeStep = StepButton("RemoveStep", "Odebrat", "Odebrat vybraný krok (Delete)");
    private readonly Button _addResize = StepButton("AddResizeStep", "+ Rozměry", "Přidat změnu rozměrů za vybraný krok");
    private readonly Button _addTrim = StepButton("AddTrimStep", "+ Bílý ořez", "Přidat ořez bílých okrajů za vybraný krok");
    private readonly Button _resetSteps = StepButton("ResetPipeline", "Výchozí pořadí", "Obnovit výchozí pořadí: ořez bílých okrajů, potom změna rozměrů");
    private readonly FlowLayoutPanel _stepButtons = new() { Name = "PipelineButtons", AutoSize = true, WrapContents = true, MaximumSize = new(320, 0) };
    private readonly Label _stepProblems = new ConverterLabel { Name = "PipelineProblems", AutoSize = true, MaximumSize = new(320, 0), Visible = false };
    private readonly PipelinePhase _preparation = new("PipelinePreparation", "Pevná příprava",
        "Načtení a kontrola obrázku, otočení podle EXIF a převod do sRGB.");
    private readonly PipelinePhase _finish = new("PipelineFinish", "Pevný závěr",
        "Metadata, uložení ve výstupním formátu, kontrola výsledku a bezpečné uložení souboru.");
    private static readonly System.Globalization.CultureInfo Czech = System.Globalization.CultureInfo.GetCultureInfo("cs-CZ");
    private FlowLayoutPanel _page = null!;
    private Control[] Editors => _tabs.TabPages.Cast<TabPage>().SelectMany(p => p.Controls[0].Controls.Cast<Control>()).ToArray();
    private ImageBatchSettings? _before;
    private readonly List<Action> _restore = new();
    // Conversion options without an editing control (progressive JPEG, AVIF speed, GIF colors, JPEG background)
    // keep their restored values instead of falling back to defaults. Progressive applies to JPEG only.
    private ImageConversionOptions _carried = new();
    // The settings file also remembers the folder while beside-source mode is active.
    // Batch requests only receive the active directory from Committed.
    internal ImageBatchSettings ForStorage(ImageBatchSettings settings) => settings with
    {
        OutputDirectory = string.IsNullOrWhiteSpace(_directory.Text) ? null : _directory.Text
    };
    internal ImageBatchSettings Committed => _before ?? Settings;

    internal ConverterSettingsPanel()
    {
        Name = "ConverterSettings"; Dock = DockStyle.Fill; AutoScroll = true;
        Controls.Add(_tabs);
        _tabs.SelectedIndexChanged += (_, _) => KeepOrder();
        VisibleChanged += (_, _) => KeepOrder();
        Field("Výstupní formát", _format, Basic); Field("Kvalita (1–100)", _quality, Basic);
        Field("Ukládání výsledků", _location, Basic); Field("Výstupní složka", _directory, Basic);
        Group("Formát a kvalita");
        Add(_formatHint);
        _tiffCompression.SelectedIndex = (int)TiffCompression.Lzw;
        Field("Komprese TIFF", _tiffCompression); Field("Komprese PNG (0–9)", _compression); Add(_lossless);
        AddFormatFields();
        Group("Úpravy obrazu");
        Add(_preparation);
        Field("Pořadí úprav (provádí se shora dolů)", _stepList);
        _stepButtons.Controls.AddRange([_moveUp, _moveDown, _removeStep, _resetSteps, _addResize, _addCrop, _addAutoCrop, _addTrim, _addCanvas, _addBorder,
            _addOverlay, _openLibrary]);
        Add(_stepButtons); Add(_stepProblems);
        Add(_resizeEnabled);
        Field("Režim", _resize); Field("Šířka (px)", _width); Field("Výška (px)", _height); Field("Velikost (%)", _percent);
        Field("Poměr stran – předvolba", _ratioPreset); Field("Poměr – šířka", _ratioWidth); Field("Poměr – výška", _ratioHeight);
        Field("Jak dosáhnout poměru", _aspectFit); Field("Cílový rozměr", _aspectTarget);
        Field("Výplň", _fill); Field("Umístění", _anchor); Add(_upscale);
        Field("Algoritmus převzorkování", _filter); Add(_filterHelp);
        Add(_trim); Field("Práh bílé (1–255)", _threshold); Field("Okraj po ořezu (px)", _padding);
        AddGeometryFields();
        AddOverlayFields();
        Add(_dimensions);
        Add(_finish); _finish.Margin = new(0, 14, 0, 8);
        Group("Metadata"); Field("EXIF / ICC / GPS", _metadata); Add(_gps);
        Add(new ConverterLabel { AutoSize = true, MaximumSize = new(234, 0), Text = "Orientace se použije před změnou rozměrů. Výstup vždy používá sRGB a jeho ICC profil. Zachování metadat ponechá podporované EXIF. Bez souhlasu s GPS se odstraní i XMP a IPTC." });
        Group("Výstup"); Add(_tree); Field("Název podsložky u originálů", _subfolder);
        Field("Při shodě názvů", _collision); Add(_warning);
        AddNamingFields();
        AddLibraryPage();
        Control[] resizeControls = [_resize, _width, _height, _percent, _upscale, _resizeEnabled, .. ResizeExtras];
        Control[] trimControls = [_trim, _threshold, _padding];
        Control[] geometryControls = [.. GeometryEditors, .. OverlayEditors];
        foreach (Control control in Editors.Concat(Basic.Controls.Cast<Control>()).Except([.. Presets, _nameVariable]))
        {
            Action changed = resizeControls.Contains(control) ? EditResize : trimControls.Contains(control) ? EditTrim
                : geometryControls.Contains(control) ? EditGeometry : UpdateSettings;
            if (control is ComboBox combo) combo.SelectedIndexChanged += (_, _) => changed();
            if (control is NumericUpDown number) number.ValueChanged += (_, _) => changed();
            if (control is CheckBox check) check.CheckedChanged += (_, _) => changed();
        }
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
        WireGeometry();
        WireNaming();
        SetSteps(ConverterRules.DefaultSequence(new(), new()).Operations);
        _directory.TextChanged += (_, _) => UpdateSettings();
        _quality.ValueChanged += (_, _) => UpdateSettings();
        _subfolder.TextChanged += (_, _) => UpdateSettings();
        _location.SelectedIndex = 1;
        _collision.SelectedIndex = (int)BatchCollisionPolicy.Overwrite;
        _ready = true; UpdateSettings();
    }
    internal void BrowseDirectory()
    {
        using var dialog = new FolderBrowserDialog { Description = "Výstupní složka obrázků", UseDescriptionForTitle = true };
        if (dialog.ShowDialog(Basic.FindForm()) == DialogResult.OK) { _directory.Text = dialog.SelectedPath; _location.SelectedIndex = 0; }
    }
    private void Group(string text)
    {
        var tab = new TabPage(text);
        _page = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, Padding = new(20) };
        tab.Controls.Add(_page);
        _tabs.TabPages.Add(tab);
    }
    private void Field(string caption, Control control, Control? surface = null)
    {
        surface ??= this;
        var label = new ConverterLabel { Text = caption, AutoSize = true, Margin = new(0, 10, 0, 6) };
        control.AccessibleName = caption; _captions.Add(control, label);
        if (surface == this) { Add(label); Add(control); }
        else { control.Margin = new(0, 0, 0, 12); surface.Controls.Add(label); surface.Controls.Add(control); }
    }
    private void Add(Control control)
    {
        if (control is not Label) { control.Width = 320; control.Margin = new(0, 0, 0, 8); }
        _page.Controls.Add(control);
        _order.Add(control);
    }
    // IC-C C3: the intended order of the page fields. A combo box first shown after its page already has a window gets its
    // window created late and WinForms then moves it in the collection to match the native z-order, which scrambles the
    // flow of captions and fields. The order is restored after every visibility change.
    private readonly List<Control> _order = [];
    private void KeepOrder()
    {
        foreach (var page in _order.Select(c => c.Parent).OfType<FlowLayoutPanel>().Distinct())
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
        var mode = (ImageResizeMode)_resize.SelectedIndex;
        bool width = ConverterRules.UsesWidth(mode), height = ConverterRules.UsesHeight(mode);
        bool percent = mode == ImageResizeMode.Percentage, upscale = mode != ImageResizeMode.None;
        bool metadata = _metadata.SelectedIndex == 1, directory = _location.SelectedIndex == 0;
        void ShowField(Control field, bool relevant)
        {
            field.Visible = field.Enabled = relevant;
            if (_captions.TryGetValue(field, out var caption)) caption.Visible = relevant;
        }
        ShowField(_tiffCompression, format == ImageFileFormat.Tiff);
        ShowField(_quality, ImageFormats.UsesQuality(format) && !(format == ImageFileFormat.WebP && _lossless.Checked));
        _formatHint.Visible = format is ImageFileFormat.Jpeg or ImageFileFormat.Avif or ImageFileFormat.Bmp or ImageFileFormat.Gif;
        _formatHint.Text = ImageFormats.UsesQuality(format) ? "Kvalitu tohoto formátu upravíte posuvníkem v hlavním okně." : "Tento formát nemá další parametry.";
        ShowField(_compression, format == ImageFileFormat.Png);
        ShowField(_lossless, format == ImageFileFormat.WebP);
        ShowField(_progressive, format == ImageFileFormat.Jpeg); ShowField(_jpegBackground, format == ImageFileFormat.Jpeg);
        ShowField(_avifSpeed, format == ImageFileFormat.Avif); ShowField(_gifColors, format == ImageFileFormat.Gif);
        // Only the parameters of the selected step are shown; the step list shows all steps.
        bool resizeStep = SelectedStep is ResizeOperation, trimStep = SelectedStep is WhiteBorderTrimOperation;
        bool aspect = mode == ImageResizeMode.AspectRatio;
        var fit = (AspectFit)Math.Max(0, _aspectFit.SelectedIndex);
        width |= aspect && _aspectTarget.SelectedIndex == 1; height |= aspect && _aspectTarget.SelectedIndex == 2;
        ShowField(_resizeEnabled, resizeStep); ShowField(_resize, resizeStep);
        ShowField(_width, resizeStep && width); ShowField(_height, resizeStep && height);
        ShowField(_percent, resizeStep && percent); ShowField(_upscale, resizeStep && upscale);
        ShowField(_fill, resizeStep && (mode == ImageResizeMode.Pad || aspect && fit == AspectFit.Pad));
        ShowField(_anchor, resizeStep && (mode is ImageResizeMode.FillCrop or ImageResizeMode.Pad || aspect && fit is AspectFit.Crop or AspectFit.Pad));
        _captions[_anchor].Text = mode == ImageResizeMode.Pad || aspect && fit == AspectFit.Pad ? "Umístění obrázku na plátně" : "Umístění výřezu";
        ShowGeometry(ShowField, resizeStep, mode);
        ShowOverlay(ShowField);
        ShowField(_trim, trimStep);
        ShowField(_threshold, trimStep && _trim.Checked); ShowField(_padding, trimStep && _trim.Checked);
        var pipeline = new ImageEditPipeline(_steps);
        bool fixedOrder = ConverterRules.IsDefaultOrder(pipeline);
        _moveUp.Enabled = _selectedStep > 0;
        _moveDown.Enabled = _selectedStep >= 0 && _selectedStep < _steps.Count - 1;
        _removeStep.Enabled = SelectedStep is not null;
        foreach (var add in new[] { _addResize, _addTrim, _addCrop, _addAutoCrop, _addCanvas, _addBorder, _addOverlay }) add.Enabled = _steps.Count < ImageEditPipeline.MaxOperations;
        _resetSteps.Enabled = !fixedOrder;
        ShowField(_gps, metadata); ShowField(_directory, directory);
        _tree.Enabled = directory;
        ShowField(_subfolder, _location.SelectedIndex == 1);
        _subfolder.InvalidInput = !ImageBatchSettings.ValidSubfolder(_subfolder.Text);
        _captions[_quality].Text = $"Kvalita · {_quality.Value}";
        var conversion = _carried with
        {
            TiffCompression = format == ImageFileFormat.Tiff ? (TiffCompression)_tiffCompression.SelectedIndex : TiffCompression.Lzw,
            Format = format, Quality = (int)_quality.Value, PngCompression = (int)_compression.Value,
            WebPLossless = format == ImageFileFormat.WebP && _lossless.Checked,
            JpegProgressive = format == ImageFileFormat.Jpeg && _progressive.Checked,
            AvifSpeed = (int)_avifSpeed.Value, GifColors = (int)_gifColors.Value, JpegBackground = _jpegBackground.Color,
            // The default sequence goes to the engine as the fixed options exactly as before IC-B; any other as a pipeline.
            Resize = fixedOrder ? ((ResizeOperation)_steps[1]).Resize : new(),
            WhiteBorderTrim = fixedOrder && _steps[0] is WhiteBorderTrimOperation trim
                ? new() { Enabled = trim.Enabled, Threshold = trim.Threshold, Padding = trim.Padding } : new(),
            Metadata = (ImageMetadataMode)_metadata.SelectedIndex, PreserveGps = metadata && _gps.Checked,
        };
        var target = ReadTarget(conversion);
        ShowTarget(ShowField, conversion, target);
        KeepOrder();
        Settings = new()
        {
            Conversion = conversion,
            Pipeline = fixedOrder ? null : pipeline,
            TargetSize = target,
            SubfolderName = _subfolder.Text,
            RememberTree = _tree.Checked,
            OutputMode = _location.SelectedIndex switch
            {
                1 => BatchOutputMode.ConvertedBesideSource,
                2 => BatchOutputMode.BesideSource,
                _ => _tree.Checked ? BatchOutputMode.PreserveDirectoryTree : BatchOutputMode.CommonDirectory
            },
            OutputDirectory = directory && !string.IsNullOrWhiteSpace(_directory.Text) ? _directory.Text : null,
            CollisionPolicy = (BatchCollisionPolicy)_collision.SelectedIndex,
            Naming = ReadNaming(),
        };
        ShowNaming(ShowField, Settings); KeepOrder();
        _warning.Text = Settings.CollisionPolicy == BatchCollisionPolicy.Overwrite
            ? "Kolize se zobrazí najednou před konverzí; existující výstup se nahradí jen po potvrzení. Nahrazení vyžaduje místní NTFS s podporou TxF."
            : "";
        _warning.Visible = Settings.CollisionPolicy == BatchCollisionPolicy.Overwrite;
        var problem = Settings.Pipeline is null ? null : _processor.ValidateOptions(Settings.Conversion, Settings.Pipeline);
        _stepProblems.Text = problem is null ? "" : "Pořadí úprav nelze použít: " + problem.Message;
        _stepProblems.Visible = problem is not null;
        _dimensions.Text = _source is null ? "Rozměry se určí pro každý obrázek zvlášť."
            : _steps.Any(step => step is WhiteBorderTrimOperation { Enabled: true }) ? "Výsledné rozměry se určí po ořezu bílých okrajů."
            : _steps.Any(step => step is AutoCropOperation { Enabled: true }) ? "Předpokládaný rozměr je neznámý: určí ho až automatický ořez podle obsahu."
            : (Settings.Pipeline is null ? _processor.PredictSize(_source, Settings.Conversion)
                : _processor.PredictSize(_source, Settings.Conversion, Settings.Pipeline)) is { } size ? $"Vybraný obrázek → {size.Width} × {size.Height} px"
            : "Vybraný obrázek nelze převést se zadanými rozměry.";
        if (_before is null) SettingsChanged?.Invoke(this, EventArgs.Empty);
        else DraftChanged?.Invoke(this, EventArgs.Empty);
    }

    internal void Restore(ImageBatchSettings saved)
    {
        var conversion = saved.Conversion;
        _ready = false;
        _carried = conversion;
        _format.SelectedIndex = (int)conversion.Format;
        _tiffCompression.SelectedIndex = (int)conversion.TiffCompression;
        _quality.Value = conversion.Quality; _compression.Value = conversion.PngCompression;
        _lossless.Checked = conversion.WebPLossless;
        _progressive.Checked = conversion.JpegProgressive; _jpegBackground.Color = conversion.JpegBackground;
        _avifSpeed.Value = Math.Clamp(conversion.AvifSpeed, 0, 9); _gifColors.Value = Math.Clamp(conversion.GifColors, 2, 256);
        // Steps keep what the controls can show, exactly as ConverterRules.Effective describes.
        SetSteps((saved.Pipeline?.Operations ?? ConverterRules.DefaultSequence(conversion.WhiteBorderTrim, conversion.Resize).Operations)
            .Select(step => step is ResizeOperation resize ? resize with { Resize = ConverterRules.NormalizeResize(resize.Resize) } : step));
        _metadata.SelectedIndex = (int)conversion.Metadata; _gps.Checked = conversion.PreserveGps;
        _location.SelectedIndex = saved.OutputMode switch { BatchOutputMode.ConvertedBesideSource => 1, BatchOutputMode.BesideSource => 2, _ => 0 };
        _tree.Checked = saved.OutputMode == BatchOutputMode.PreserveDirectoryTree || saved.RememberTree;
        _subfolder.Text = ImageBatchSettings.ValidSubfolder(saved.SubfolderName) ? saved.SubfolderName : "Converted";
        _directory.Text = saved.OutputDirectory ?? "";
        _collision.SelectedIndex = (int)saved.CollisionPolicy;
        LoadTarget(saved.TargetSize);
        LoadNaming(saved.Naming);
        _ready = true;
        UpdateSettings();
    }

    internal void BeginEdit(ImageInformation? source)
    {
        // The library may have changed meanwhile (a profile package import, another window); it is not part of the draft.
        if (_assets is not null) { AssetsChanged(); _library.Reload(); }
        _before = Settings;
        _source = source;
        UpdateSettings();
        // IC-C C3: the panel is non-modal, so the basic settings edit the same draft; Cancel restores them first.
        int format = _format.SelectedIndex, location = _location.SelectedIndex, quality = _quality.Value; string directory = _directory.Text;
        _restore.Add(() => { _format.SelectedIndex = format; _location.SelectedIndex = location; _quality.Value = quality; _directory.Text = directory; });
        int targetPlaces = _targetValue.DecimalPlaces;
        _restore.Add(() => _targetValue.DecimalPlaces = targetPlaces);
        foreach (Control control in Editors)
        {
            switch (control)
            {
                // The asset choice lists the library, which a draft does not own; the restored steps select its entry again.
                case ComboBox combo when combo != _overlayAsset:
                    int index = combo.SelectedIndex; _restore.Add(() => combo.SelectedIndex = index); break;
                case TextBox text:
                    string original = text.Text; _restore.Add(() => text.Text = original); break;
                case CheckBox check:
                    bool value = check.Checked; _restore.Add(() => check.Checked = value); break;
                case NumericUpDown number:
                    decimal amount = number.Value; _restore.Add(() => number.Value = amount); break;
                case FillColorPicker picker:
                    var color = picker.Color; _restore.Add(() => picker.Color = color); break;
                case AnchorPicker anchor:
                    var place = anchor.Value; _restore.Add(() => anchor.Value = place); break;
            }
        }
        // Last: the steps, which also bring the step controls back in line with them.
        var steps = _steps.ToArray(); int selected = _selectedStep;
        _restore.Add(() => SetSteps(steps, selected));
    }

    internal void EndEdit(bool accept)
    {
        if (_before is null) return;
        if (!accept)
        {
            _ready = false;
            try { foreach (var restore in _restore) restore(); }
            finally { _ready = true; }
        }
        _restore.Clear();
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
        RefreshSteps();
        LoadStepControls();
    }

    private void RefreshSteps()
    {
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
        bool ready = _ready;
        _ready = false;
        try
        {
            int resizeIndex = Target<ResizeOperation>();
            if (resizeIndex >= 0 && _steps[resizeIndex] is ResizeOperation step)
            {
                var resize = step.Resize;
                _resizeEnabled.Checked = step.Enabled;
                _resize.SelectedIndex = (int)resize.Mode;
                _width.Value = resize.Width ?? 1000; _height.Value = resize.Height ?? 1000;
                _percent.Value = (decimal)(resize.Percent ?? 100);
                _upscale.Checked = resize.AllowUpscale;
                LoadResizeExtras(step);
            }
            int trimIndex = Target<WhiteBorderTrimOperation>();
            if (trimIndex >= 0 && _steps[trimIndex] is WhiteBorderTrimOperation trim)
            {
                _trim.Checked = trim.Enabled;
                _threshold.Value = trim.Threshold; _padding.Value = trim.Padding;
            }
            LoadGeometry(SelectedStep);
        }
        finally { _ready = ready; }
    }

    private void EditResize()
    {
        if (!_ready) return;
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
        if (!_ready) return;
        int index = Target<WhiteBorderTrimOperation>();
        if (index >= 0 && _steps[index] is WhiteBorderTrimOperation step)
        {
            _steps[index] = step with { Enabled = _trim.Checked, Threshold = (byte)_threshold.Value, Padding = (int)_padding.Value };
            RefreshSteps();
        }
        UpdateSettings();
    }

    private void StepsChanged(int select)
    {
        _selectedStep = _steps.Count == 0 ? -1 : Math.Clamp(select, 0, _steps.Count - 1);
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
