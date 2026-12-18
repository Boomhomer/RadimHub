using RadimHub.Controls;
using RadimHub.ImageProcessing;

namespace RadimHub.Modules.ImageConverter;

// IC-C + PF-01: lazy editors of the geometry steps. Each step type's controls are created only when a step
// of that type is first selected in the advanced editing tab.
internal sealed partial class ConverterSettingsPanel
{
    private static readonly (string Text, decimal Width, decimal Height)[] RatioPresets =
        [("Vlastní", 0, 0), ("1 : 1", 1, 1), ("4 : 3", 4, 3), ("3 : 2", 3, 2), ("16 : 9", 16, 9), ("5 : 4", 5, 4), ("2 : 3", 2, 3), ("3 : 4", 3, 4), ("9 : 16", 9, 16)];

    // ---- resize additions (RH-005, RH-051) — built with Tab 1 ----
    private ComboBox? _filter;
    private Label? _filterHelp;
    private ComboBox? _ratioPreset;
    private NumericUpDown? _ratioWidth, _ratioHeight;
    private ComboBox? _aspectFit, _aspectTarget;

    // ---- shared enabled toggle for Crop/AutoCrop/Canvas/Border/Overlay (lazy) ----
    private CheckBox? _stepEnabled;

    // ---- manual crop (RH-006) — lazy ----
    private bool _cropBuilt;
    private ComboBox? _cropMode, _cropUnit, _cropRatioPreset;
    private NumericUpDown? _cropA, _cropB, _cropC, _cropD, _cropRatioWidth, _cropRatioHeight;
    private AnchorPicker? _cropAnchor;
    private Button? _editCrop;
    private Label? _cropHint;

    // ---- automatic crop (RH-006) — lazy ----
    private bool _autoCropBuilt;
    private ComboBox? _autoMode;
    private FillColorPicker? _autoColor;
    private NumericUpDown? _autoTolerance, _autoPadding;

    // ---- canvas (RH-028) — lazy ----
    private bool _canvasBuilt;
    private ComboBox? _canvasMode, _canvasRatioPreset;
    private NumericUpDown? _canvasWidth, _canvasHeight, _canvasRatioWidth, _canvasRatioHeight;
    private AnchorPicker? _canvasAnchor;
    private FillColorPicker? _canvasFill;
    private CheckBox? _canvasShrink;

    // ---- border (RH-028) — lazy ----
    private bool _borderBuilt;
    private ComboBox? _borderUnit;
    private NumericUpDown? _borderLeft, _borderTop, _borderRight, _borderBottom;
    private FillColorPicker? _borderFill;

    // ---- format parameters without a control before IC-C (U-04) — built with Tab 0 ----
    private CheckBox? _progressive;
    private FillColorPicker? _jpegBackground;
    private NumericUpDown? _avifSpeed, _gifColors;

    // ---- step action buttons (built with Tab 1) ----
    private Button? _addCrop, _addAutoCrop, _addCanvas, _addBorder;

    private static NumericUpDown Decimal(string name, decimal min, decimal max, decimal value) => new()
    { Name = name, Minimum = min, Maximum = max, Value = value, DecimalPlaces = 2, BorderStyle = BorderStyle.FixedSingle, ThousandsSeparator = true };

    private void CreateStepActionButtons()
    {
        _addCrop = StepButton("AddCropStep", "+ Ruční ořez", "Přidat ruční ořez za vybraný krok");
        _addAutoCrop = StepButton("AddAutoCropStep", "+ Automatický ořez", "Přidat automatický ořez okrajů za vybraný krok");
        _addCanvas = StepButton("AddCanvasStep", "+ Plátno", "Přidat změnu plátna za vybraný krok");
        _addBorder = StepButton("AddBorderStep", "+ Okraje", "Přidat okraje za vybraný krok");
        CreateOverlayActionButtons();
    }

    private void CreateResizeExtraControls()
    {
        _filter = Choice("ResampleFilter", "Lanczos (výchozí)", "Mitchell", "Bikubický (Catmull-Rom)", "Bilineární", "Nejbližší soused");
        _filterHelp = new ConverterLabel { Name = "ResampleFilterHelp", AutoSize = true, MaximumSize = new(320, 0) };
        _ratioPreset = Choice("RatioPreset", RatioPresets.Select(p => p.Text).ToArray());
        _ratioWidth = Decimal("RatioWidth", 0.01m, 10_000, 16);
        _ratioHeight = Decimal("RatioHeight", 0.01m, 10_000, 9);
        _aspectFit = Choice("AspectFit", "Zachovat celý obsah", "Oříznout", "Doplnit plátno", "Deformovat");
        _aspectTarget = Choice("AspectTarget", "Bez cílového rozměru", "Cílová šířka", "Cílová výška");
    }

    /// <summary>Adds the format parameters of U-04 to the format page (Tab 0).</summary>
    private void AddFormatFields()
    {
        _progressive = Check("JpegProgressive", "Progresivní JPEG");
        _jpegBackground = new FillColorPicker("JpegBackground", "Pozadí JPEG pod průhlednými místy", opaque: true);
        _avifSpeed = Number("AvifSpeed", 0, 9, 8);
        _gifColors = Number("GifColors", 2, 256, 256);
        Add(_progressive);
        Field("Pozadí JPEG (pod průhlednými místy)", _jpegBackground);
        Field("Rychlost AVIF (0 = nejmenší soubor, 9 = nejrychlejší)", _avifSpeed);
        Field("Počet barev GIF (2–256)", _gifColors);
        AddTargetFields();
    }

    private void WireStepButtons()
    {
        _addCrop!.Click += (_, _) => AddStep(new CropOperation(Guid.NewGuid()));
        _addAutoCrop!.Click += (_, _) => AddStep(new AutoCropOperation(Guid.NewGuid()));
        _addCanvas!.Click += (_, _) => AddStep(new CanvasOperation(Guid.NewGuid()) { Mode = CanvasMode.AspectRatio, Ratio = new(1, 1), Fill = RgbaColor.White });
        _addBorder!.Click += (_, _) => AddStep(new BorderOperation(Guid.NewGuid()) { Edges = new(10, 10, 10, 10) });
        WireOverlayActionButtons();
    }

    private void WireRatioPreset(ComboBox preset, NumericUpDown width, NumericUpDown height)
    {
        preset.SelectedIndexChanged += (_, _) =>
        {
            if (preset.SelectedIndex <= 0) return;
            var (_, w, h) = RatioPresets[preset.SelectedIndex];
            bool ready = _ready; _ready = false;
            try { width.Value = w; } finally { _ready = ready; }
            height.Value = h; // one edit, raised by the second value
        };
        void Match(object? sender, EventArgs e)
        {
            int index = Array.FindIndex(RatioPresets, p => p.Width == width.Value && p.Height == height.Value);
            if (preset.SelectedIndex != Math.Max(0, index)) preset.SelectedIndex = Math.Max(0, index);
        }
        width.ValueChanged += Match; height.ValueChanged += Match;
    }

    private void EnsureStepEnabledControl()
    {
        if (_stepEnabled is not null) return;
        _stepEnabled = Check("StepEnabled", "Použít tento krok");
        Add(_stepEnabled);
        WireAction(EditGeometry, _stepEnabled);
    }

    /// <summary>Lazily builds the controls of one IC-C/IC-D step type when a step of that type is first selected.</summary>
    private void EnsureStepEditorBuilt(ImageEditOperationType type)
    {
        if (!_tabBuilt[1] || IsDisposed) return;
        bool already = type switch
        {
            ImageEditOperationType.WhiteBorderTrim or ImageEditOperationType.Resize => true,
            ImageEditOperationType.Crop => _cropBuilt,
            ImageEditOperationType.AutoCrop => _autoCropBuilt,
            ImageEditOperationType.Canvas => _canvasBuilt,
            ImageEditOperationType.Border => _borderBuilt,
            ImageEditOperationType.Overlay => _overlayBuilt,
            _ => true,
        };
        if (already) return;

        FlowLayoutPanel page = _tabPages[1]!;
        bool ready = _ready;
        _ready = false;
        var added = new List<Control>();
        page.SuspendLayout();
        try
        {
            int countBefore = page.Controls.Count;
            _page = page;
            _insertOrderBefore = _order.IndexOf(_dimensions!);
            EnsureStepEnabledControl();
            switch (type)
            {
                case ImageEditOperationType.Crop: BuildCropEditor(); break;
                case ImageEditOperationType.AutoCrop: BuildAutoCropEditor(); break;
                case ImageEditOperationType.Canvas: BuildCanvasEditor(); break;
                case ImageEditOperationType.Border: BuildBorderEditor(); break;
                case ImageEditOperationType.Overlay: BuildOverlayEditor(); break;
            }
            for (int i = countBefore; i < page.Controls.Count; i++) added.Add(page.Controls[i]);
            _insertOrderBefore = -1;
            KeepOrder(page);
        }
        finally
        {
            page.ResumeLayout(false);
            _ready = ready;
        }
        if (_themeApplier is not null)
            foreach (Control c in added) _themeApplier(c);
    }

    private void BuildCropEditor()
    {
        _cropBuilt = true;
        _cropMode = Choice("CropMode", "Okraje", "Obdélník", "Poměr stran");
        _cropUnit = Choice("CropUnit", "Pixely (px)", "Procenta (%)");
        _cropA = Decimal("CropA", 0, ImageProcessingLimits.DefaultMaxDimension, 0);
        _cropB = Decimal("CropB", 0, ImageProcessingLimits.DefaultMaxDimension, 0);
        _cropC = Decimal("CropC", 0, ImageProcessingLimits.DefaultMaxDimension, 0);
        _cropD = Decimal("CropD", 0, ImageProcessingLimits.DefaultMaxDimension, 0);
        _cropRatioPreset = Choice("CropRatioPreset", RatioPresets.Select(p => p.Text).ToArray());
        _cropRatioWidth = Decimal("CropRatioWidth", 0.01m, 10_000, 1);
        _cropRatioHeight = Decimal("CropRatioHeight", 0.01m, 10_000, 1);
        _cropAnchor = new AnchorPicker("CropRatioAnchor");
        _editCrop = StepButton("EditCropInPreview", "Upravit výřez v náhledu", "Upravit výřez myší v náhledu nad vstupem tohoto kroku");
        _cropHint = new ConverterLabel { Name = "CropUnitHint", AutoSize = true, MaximumSize = new(320, 0) };

        Field("Způsob ořezu", _cropMode); Field("Jednotky", _cropUnit);
        Add(_editCrop); Add(_cropHint);
        Field("Vlevo", _cropA); Field("Nahoře", _cropB); Field("Vpravo", _cropC); Field("Dole", _cropD);
        Field("Poměr stran – předvolba", _cropRatioPreset); Field("Poměr – šířka", _cropRatioWidth); Field("Poměr – výška", _cropRatioHeight);
        Field("Umístění výřezu", _cropAnchor);

        WireAction(EditGeometry, _cropMode, _cropUnit, _cropA, _cropB, _cropC, _cropD, _cropRatioWidth, _cropRatioHeight);
        WireRatioPreset(_cropRatioPreset, _cropRatioWidth, _cropRatioHeight);
        _cropAnchor.ValueChanged += (_, _) => EditGeometry();
        _editCrop.Click += (_, _) => { if (SelectedStep is CropOperation { Mode: not CropMode.AspectRatio } crop) CropEditRequested?.Invoke(this, crop.Id); };
    }

    private void BuildAutoCropEditor()
    {
        _autoCropBuilt = true;
        _autoMode = Choice("AutoCropMode", "Jednobarevné okraje (barva rohu)", "Okraje zadané barvy", "Průhledné okraje");
        _autoColor = new FillColorPicker("AutoCropColor", "Barva okraje", opaque: false);
        _autoTolerance = Number("AutoCropTolerance", 0, 255, 8);
        _autoPadding = Number("AutoCropPadding", 0, ImageProcessingLimits.DefaultMaxDimension, 0);

        Field("Co je okraj", _autoMode); Field("Barva okraje", _autoColor);
        Field("Tolerance barvy (0–255)", _autoTolerance); Field("Ponechat okraj (px)", _autoPadding);

        WireAction(EditGeometry, _autoMode, _autoTolerance, _autoPadding);
        _autoColor.ColorChanged += (_, _) => EditGeometry();
    }

    private void BuildCanvasEditor()
    {
        _canvasBuilt = true;
        _canvasMode = Choice("CanvasMode", "Přesná velikost", "Přidat nebo ubrat", "Procenta", "Poměr stran");
        _canvasWidth = Decimal("CanvasWidth", -ImageProcessingLimits.DefaultMaxDimension, ImageProcessingLimits.DefaultMaxDimension, 1000);
        _canvasHeight = Decimal("CanvasHeight", -ImageProcessingLimits.DefaultMaxDimension, ImageProcessingLimits.DefaultMaxDimension, 1000);
        _canvasRatioPreset = Choice("CanvasRatioPreset", RatioPresets.Select(p => p.Text).ToArray());
        _canvasRatioWidth = Decimal("CanvasRatioWidth", 0.01m, 10_000, 1);
        _canvasRatioHeight = Decimal("CanvasRatioHeight", 0.01m, 10_000, 1);
        _canvasAnchor = new AnchorPicker("CanvasAnchor");
        _canvasFill = new FillColorPicker("CanvasFill", "Výplň plátna");
        _canvasShrink = Check("CanvasShrink", "Menší plátno obrázek ořízne (jinak se konverze odmítne)");

        Field("Velikost plátna", _canvasMode); Field("Šířka plátna", _canvasWidth); Field("Výška plátna", _canvasHeight);
        Field("Poměr stran plátna – předvolba", _canvasRatioPreset); Field("Poměr – šířka", _canvasRatioWidth); Field("Poměr – výška", _canvasRatioHeight);
        Field("Umístění obrázku na plátně", _canvasAnchor); Field("Výplň plátna", _canvasFill); Add(_canvasShrink);

        WireAction(EditGeometry, _canvasMode, _canvasWidth, _canvasHeight, _canvasRatioWidth, _canvasRatioHeight, _canvasShrink);
        WireRatioPreset(_canvasRatioPreset, _canvasRatioWidth, _canvasRatioHeight);
        _canvasAnchor.ValueChanged += (_, _) => EditGeometry();
        _canvasFill.ColorChanged += (_, _) => EditGeometry();
    }

    private void BuildBorderEditor()
    {
        _borderBuilt = true;
        _borderUnit = Choice("BorderUnit", "Pixely (px)", "Procenta (%)");
        _borderLeft = Decimal("BorderLeft", 0, ImageProcessingLimits.DefaultMaxDimension, 10);
        _borderTop = Decimal("BorderTop", 0, ImageProcessingLimits.DefaultMaxDimension, 10);
        _borderRight = Decimal("BorderRight", 0, ImageProcessingLimits.DefaultMaxDimension, 10);
        _borderBottom = Decimal("BorderBottom", 0, ImageProcessingLimits.DefaultMaxDimension, 10);
        _borderFill = new FillColorPicker("BorderFill", "Výplň okrajů");

        Field("Jednotky okrajů", _borderUnit);
        Field("Okraj vlevo", _borderLeft); Field("Okraj nahoře", _borderTop); Field("Okraj vpravo", _borderRight); Field("Okraj dole", _borderBottom);
        Field("Výplň okrajů", _borderFill);

        WireAction(EditGeometry, _borderUnit, _borderLeft, _borderTop, _borderRight, _borderBottom);
        _borderFill.ColorChanged += (_, _) => EditGeometry();
    }

    private static string FilterHelp(ResampleFilter filter) => filter switch
    {
        ResampleFilter.Mitchell => "Měkčí přechody s méně artefakty; vhodný pro zvětšování fotografií.",
        ResampleFilter.Bicubic => "Kompromis mezi ostrostí a hladkostí; univerzální volba.",
        ResampleFilter.Bilinear => "Rychlý a hladký, ale méně ostrý; vhodný pro náhledy.",
        ResampleFilter.NearestNeighbor => "Bez vyhlazení – zachová ostré pixely; pro pixel art a zvětšení celým násobkem.",
        _ => "Ostrý a věrný výsledek; nejlepší pro fotografie a zmenšování. Výchozí volba."
    };

    /// <summary>Visibility and captions of the resize additions and of any already-built IC-C step editors.</summary>
    private void ShowGeometry(Action<Control, bool> show, bool resizeStep, ImageResizeMode mode)
    {
        bool aspect = resizeStep && mode == ImageResizeMode.AspectRatio;
        show(_filter!, resizeStep && mode != ImageResizeMode.None); _filterHelp!.Visible = resizeStep && mode != ImageResizeMode.None;
        _filterHelp.Text = FilterHelp((ResampleFilter)Math.Max(0, _filter!.SelectedIndex));
        foreach (var control in new Control[] { _ratioPreset!, _ratioWidth!, _ratioHeight!, _aspectFit!, _aspectTarget! }) show(control, aspect);

        var step = SelectedStep;
        bool crop = step is CropOperation, auto = step is AutoCropOperation, canvas = step is CanvasOperation, border = step is BorderOperation;
        if (_stepEnabled is not null) show(_stepEnabled, crop || auto || canvas || border || step is OverlayOperation);

        if (_cropBuilt)
        {
            var cropMode = (CropMode)Math.Max(0, _cropMode!.SelectedIndex);
            bool ratioCrop = crop && cropMode == CropMode.AspectRatio;
            show(_cropMode, crop); show(_cropUnit!, crop && !ratioCrop);
            foreach (var control in new[] { _cropA!, _cropB!, _cropC!, _cropD! }) show(control, crop && !ratioCrop);
            foreach (var control in new Control[] { _cropRatioPreset!, _cropRatioWidth!, _cropRatioHeight!, _cropAnchor! }) show(control, ratioCrop);
            show(_editCrop!, crop && !ratioCrop);
            _cropHint!.Visible = crop && !ratioCrop;
            _cropHint.Text = _cropUnit!.SelectedIndex == 1
                ? "Procenta se přepočítají podle rozměrů každého obrázku a zaokrouhlí na celé pixely."
                : "Pixely platí pro všechny obrázky dávky stejně. U obrázku jiných rozměrů může výřez přesahovat a konverze ho odmítne; pro obrázky různých rozměrů zvolte procenta.";
            string unit = _cropUnit.SelectedIndex == 1 ? " (%)" : " (px)";
            string[] names = cropMode == CropMode.Rectangle ? ["X – od levého okraje", "Y – od horního okraje", "Šířka výřezu", "Výška výřezu"] : ["Vlevo", "Nahoře", "Vpravo", "Dole"];
            foreach (var (control, name) in new[] { _cropA!, _cropB!, _cropC!, _cropD! }.Zip(names)) _captions[control].Text = "Ořez – " + name + unit;
            foreach (var control in new[] { _cropA!, _cropB!, _cropC!, _cropD! }) control.DecimalPlaces = _cropUnit.SelectedIndex == 1 ? 2 : 0;
        }

        if (_autoCropBuilt)
        {
            var autoMode = (AutoCropMode)Math.Max(0, _autoMode!.SelectedIndex);
            show(_autoMode, auto); show(_autoColor!, auto && autoMode == AutoCropMode.ReferenceColor);
            show(_autoTolerance!, auto); show(_autoPadding!, auto);
            _captions[_autoTolerance!].Text = autoMode == AutoCropMode.Transparent ? "Největší krytí okraje (0–255)" : "Tolerance barvy (0–255)";
        }

        if (_canvasBuilt)
        {
            var canvasMode = (CanvasMode)Math.Max(0, _canvasMode!.SelectedIndex);
            bool ratioCanvas = canvas && canvasMode == CanvasMode.AspectRatio;
            show(_canvasMode, canvas); show(_canvasWidth!, canvas && !ratioCanvas); show(_canvasHeight!, canvas && !ratioCanvas);
            foreach (var control in new Control[] { _canvasRatioPreset!, _canvasRatioWidth!, _canvasRatioHeight! }) show(control, ratioCanvas);
            show(_canvasAnchor!, canvas); show(_canvasFill!, canvas); show(_canvasShrink!, canvas && !ratioCanvas);
            string canvasUnit = canvasMode switch { CanvasMode.Percent => " (%)", CanvasMode.Relative => " (± px)", _ => " (px)" };
            _captions[_canvasWidth!].Text = "Šířka plátna" + canvasUnit; _captions[_canvasHeight!].Text = "Výška plátna" + canvasUnit;
            foreach (var control in new[] { _canvasWidth!, _canvasHeight! }) control.DecimalPlaces = canvasMode == CanvasMode.Percent ? 2 : 0;
        }

        if (_borderBuilt)
        {
            show(_borderUnit!, border); show(_borderFill!, border);
            string borderUnit = _borderUnit!.SelectedIndex == 1 ? " (%)" : " (px)";
            foreach (var (control, name) in new[] { _borderLeft!, _borderTop!, _borderRight!, _borderBottom! }.Zip(new[] { "vlevo", "nahoře", "vpravo", "dole" }))
            {
                show(control, border); _captions[control].Text = "Okraj " + name + borderUnit;
                control.DecimalPlaces = _borderUnit.SelectedIndex == 1 ? 2 : 0;
            }
        }
    }

    private static AspectRatio Ratio(NumericUpDown width, NumericUpDown height) => new((double)width.Value, (double)height.Value);
    private static void Ratio(AspectRatio? ratio, NumericUpDown width, NumericUpDown height)
    {
        if (ratio is not { } r) return;
        width.Value = Math.Clamp((decimal)r.Width, width.Minimum, width.Maximum);
        height.Value = Math.Clamp((decimal)r.Height, height.Minimum, height.Maximum);
    }
    private static void Set(NumericUpDown control, double value) => control.Value = Math.Clamp((decimal)value, control.Minimum, control.Maximum);
    private static double Value(NumericUpDown control, bool whole) => whole ? (double)Math.Round(control.Value) : (double)control.Value;

    /// <summary>Shows the selected IC-C step in its editor without writing anything back.</summary>
    private void LoadGeometry(ImageEditOperation? step)
    {
        switch (step)
        {
            case CropOperation c when _cropBuilt:
                _stepEnabled!.Checked = c.Enabled;
                _cropMode!.SelectedIndex = (int)c.Mode; _cropUnit!.SelectedIndex = (int)c.Unit;
                double[] values = c.Mode == CropMode.Rectangle ? [c.X, c.Y, c.Width, c.Height] : [c.Margins.Left, c.Margins.Top, c.Margins.Right, c.Margins.Bottom];
                foreach (var (control, value) in new[] { _cropA!, _cropB!, _cropC!, _cropD! }.Zip(values)) Set(control, value);
                Ratio(c.Ratio, _cropRatioWidth!, _cropRatioHeight!); _cropAnchor!.Value = c.Anchor;
                break;
            case AutoCropOperation a when _autoCropBuilt:
                _stepEnabled!.Checked = a.Enabled;
                _autoMode!.SelectedIndex = (int)a.Mode; _autoColor!.Color = a.Mode == AutoCropMode.ReferenceColor ? a.Color : RgbaColor.White;
                _autoTolerance!.Value = a.Tolerance; _autoPadding!.Value = Math.Clamp(a.Padding, (int)_autoPadding.Minimum, (int)_autoPadding.Maximum);
                break;
            case CanvasOperation c when _canvasBuilt:
                _stepEnabled!.Checked = c.Enabled;
                _canvasMode!.SelectedIndex = (int)c.Mode;
                if (c.Mode != CanvasMode.AspectRatio) { Set(_canvasWidth!, c.Width); Set(_canvasHeight!, c.Height); }
                Ratio(c.Ratio, _canvasRatioWidth!, _canvasRatioHeight!);
                _canvasAnchor!.Value = c.Anchor; _canvasFill!.Color = c.Fill; _canvasShrink!.Checked = c.Shrink == CanvasShrink.Crop;
                break;
            case OverlayOperation o when _overlayBuilt:
                LoadOverlay(o);
                break;
            case BorderOperation b when _borderBuilt:
                _stepEnabled!.Checked = b.Enabled;
                _borderUnit!.SelectedIndex = (int)b.Unit;
                Set(_borderLeft!, b.Edges.Left); Set(_borderTop!, b.Edges.Top); Set(_borderRight!, b.Edges.Right); Set(_borderBottom!, b.Edges.Bottom);
                _borderFill!.Color = b.Fill;
                break;
        }
    }

    /// <summary>The selected IC-C step with the values of its editor: only the fields of the chosen mode are set.</summary>
    private ImageEditOperation ReadGeometry(ImageEditOperation step)
    {
        switch (step)
        {
            case CropOperation c when _cropBuilt:
            {
                var mode = (CropMode)_cropMode!.SelectedIndex;
                bool percent = _cropUnit!.SelectedIndex == 1;
                double A = Value(_cropA!, !percent), B = Value(_cropB!, !percent), C = Value(_cropC!, !percent), D = Value(_cropD!, !percent);
                return new CropOperation(c.Id, _stepEnabled!.Checked)
                {
                    Mode = mode, Unit = mode == CropMode.AspectRatio ? GeometryUnit.Pixels : percent ? GeometryUnit.Percent : GeometryUnit.Pixels,
                    Margins = mode == CropMode.Margins ? new(A, B, C, D) : default,
                    X = mode == CropMode.Rectangle ? A : 0, Y = mode == CropMode.Rectangle ? B : 0,
                    Width = mode == CropMode.Rectangle ? C : 0, Height = mode == CropMode.Rectangle ? D : 0,
                    Ratio = mode == CropMode.AspectRatio ? Ratio(_cropRatioWidth!, _cropRatioHeight!) : null,
                    Anchor = mode == CropMode.AspectRatio ? _cropAnchor!.Value : CropAnchor.Center,
                };
            }
            case AutoCropOperation a when _autoCropBuilt:
            {
                var mode = (AutoCropMode)_autoMode!.SelectedIndex;
                return new AutoCropOperation(a.Id, _stepEnabled!.Checked)
                {
                    Mode = mode, Color = mode == AutoCropMode.ReferenceColor ? _autoColor!.Color : RgbaColor.Transparent,
                    Tolerance = (byte)_autoTolerance!.Value, Padding = (int)_autoPadding!.Value
                };
            }
            case CanvasOperation c when _canvasBuilt:
            {
                var mode = (CanvasMode)_canvasMode!.SelectedIndex;
                bool ratio = mode == CanvasMode.AspectRatio;
                return new CanvasOperation(c.Id, _stepEnabled!.Checked)
                {
                    Mode = mode, Width = ratio ? 0 : Value(_canvasWidth!, mode != CanvasMode.Percent), Height = ratio ? 0 : Value(_canvasHeight!, mode != CanvasMode.Percent),
                    Ratio = ratio ? Ratio(_canvasRatioWidth!, _canvasRatioHeight!) : null, Anchor = _canvasAnchor!.Value, Fill = _canvasFill!.Color,
                    Shrink = !ratio && _canvasShrink!.Checked ? CanvasShrink.Crop : CanvasShrink.Reject
                };
            }
            case BorderOperation b when _borderBuilt:
            {
                bool percent = _borderUnit!.SelectedIndex == 1;
                return new BorderOperation(b.Id, _stepEnabled!.Checked)
                {
                    Unit = percent ? GeometryUnit.Percent : GeometryUnit.Pixels,
                    Edges = new(Value(_borderLeft!, !percent), Value(_borderTop!, !percent), Value(_borderRight!, !percent), Value(_borderBottom!, !percent)),
                    Fill = _borderFill!.Color
                };
            }
            case OverlayOperation o when _overlayBuilt: return ReadOverlay(o);
            default: return step;
        }
    }

    /// <summary>The graphic editor asks to edit the manual crop of this ID (IC-E2).</summary>
    internal event EventHandler<Guid>? CropEditRequested;

    /// <summary>The manual crop of the draft with this stable ID, or null when it no longer exists.</summary>
    internal CropOperation? DraftCrop(Guid id) => _steps.OfType<CropOperation>().FirstOrDefault(step => step.Id == id);

    /// <summary>
    /// Replaces the manual crop of the same ID in the draft (IC-E2): the numeric editor shows the new values and the draft
    /// changes exactly as with a numeric edit. Only while the panel edits a draft; false when the step no longer exists.
    /// </summary>
    internal bool SetDraftCrop(CropOperation crop)
    {
        int index = _steps.FindIndex(step => step.Id == crop.Id);
        if (!_ready || _before is null || index < 0 || _steps[index] is not CropOperation) return false;
        _steps[index] = crop;
        if (index == _selectedStep && _cropBuilt)
        {
            _ready = false;
            try { LoadGeometry(crop); } finally { _ready = true; }
        }
        RefreshSteps();
        UpdateSettings();
        return true;
    }

    private void EditGeometry()
    {
        if (!_ready || !_tabBuilt[1]) return;
        if (SelectedStep is CropOperation or AutoCropOperation or CanvasOperation or BorderOperation or OverlayOperation)
        {
            _steps[_selectedStep] = ReadGeometry(_steps[_selectedStep]);
            RefreshSteps();
        }
        UpdateSettings();
    }

    /// <summary>The resize step with the values of the controls; hidden values of other modes are kept as stored.</summary>
    private ResizeOperation ReadResize(ResizeOperation step)
    {
        var mode = (ImageResizeMode)_resize!.SelectedIndex;
        bool aspect = mode == ImageResizeMode.AspectRatio;
        int target = aspect ? _aspectTarget!.SelectedIndex : 0;
        bool width = ConverterRules.UsesWidth(mode) || target == 1, height = ConverterRules.UsesHeight(mode) || target == 2;
        var resize = new ImageResizeOptions
        {
            Mode = mode, Width = width ? (int)_width!.Value : null, Height = height ? (int)_height!.Value : null,
            Percent = mode == ImageResizeMode.Percentage ? (double)_percent!.Value : null,
            AllowUpscale = mode != ImageResizeMode.None && _upscale!.Checked,
            // Pad never used this field; it keeps what it stored and is placed by PadAnchor.
            Anchor = mode is ImageResizeMode.FillCrop or ImageResizeMode.AspectRatio ? _anchor!.Value : step.Resize.Anchor,
            PaddingColor = _fill!.Color,
        };
        return step with
        {
            Resize = resize, Enabled = _resizeEnabled!.Checked,
            Filter = (ResampleFilter)Math.Max(0, _filter!.SelectedIndex),
            PadAnchor = mode == ImageResizeMode.Pad ? _anchor!.Value : CropAnchor.Center,
            Ratio = aspect ? Ratio(_ratioWidth!, _ratioHeight!) : null,
            Fit = aspect ? (AspectFit)_aspectFit!.SelectedIndex : AspectFit.Crop,
        };
    }

    private void LoadResizeExtras(ResizeOperation step)
    {
        var r = step.Resize;
        _anchor!.Value = r.Mode == ImageResizeMode.Pad ? step.PadAnchor : r.Anchor;
        _fill!.Color = r.PaddingColor;
        _filter!.SelectedIndex = (int)step.Filter;
        Ratio(step.Ratio, _ratioWidth!, _ratioHeight!);
        _aspectFit!.SelectedIndex = (int)step.Fit;
        _aspectTarget!.SelectedIndex = r.Mode != ImageResizeMode.AspectRatio ? _aspectTarget.SelectedIndex : r.Width is not null ? 1 : r.Height is not null ? 2 : 0;
    }
}
