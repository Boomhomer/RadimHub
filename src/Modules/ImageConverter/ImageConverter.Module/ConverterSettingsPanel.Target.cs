using RadimHub.ImageProcessing;

namespace RadimHub.Modules.ImageConverter;

// IC-D (RH-024): compression to a maximum file size on the format page. Shown only for the formats whose encoder can trade
// quality for size (JPEG, lossy WebP, AVIF); for any other format the settings carry no target size, as
// ConverterRules.Effective describes. Sizes use decimal units: 1 kB = 1 000 B, 1 MB = 1 000 000 B.
internal sealed partial class ConverterSettingsPanel
{
    private const decimal Kilo = 1000, Mega = 1_000_000;

    private readonly CheckBox _targetEnabled = Check("TargetSizeEnabled", "Omezit velikost souboru");
    // One range for both units; the engine reports a value outside 1 000 B – 128 MiB (the restore of a cancelled draft sets
    // the value before the unit, so the range must not depend on the unit).
    private readonly NumericUpDown _targetValue = Decimal("TargetSizeValue", 0.001m, 134_217.728m, 250);
    private readonly ComboBox _targetUnit = Choice("TargetSizeUnit", "kB (1 000 B)", "MB (1 000 000 B)");
    private readonly NumericUpDown _targetMinQuality = Number("TargetMinQuality", 1, 100, 40);
    private readonly CheckBox _targetCustomMax = Check("TargetMaxQualityEnabled", "Vlastní nejvyšší kvalita (jinak kvalita z posuvníku)");
    private readonly NumericUpDown _targetMaxQuality = Number("TargetMaxQuality", 1, 100, 90);
    private readonly CheckBox _targetDownscale = Check("TargetAllowDownscale", "Když kvalita nestačí, zmenšit rozměry");
    private readonly NumericUpDown _targetMinScale = Number("TargetMinScale", 1, 100, 50);
    private readonly ComboBox _targetPolicy = Choice("TargetPolicy", "Uložit nejmenší výsledek s varováním", "Neukládat – položka skončí chybou");
    private readonly Label _targetHelp = new ConverterLabel
    {
        Name = "TargetSizeHelp", AutoSize = true, MaximumSize = new(320, 0),
        Text = "Prism zkusí nejvyšší kvalitu a snižuje ji až po minimum; uloží se nejvyšší kvalita, která se vejde. Úpravy obrazu " +
            "proběhnou jen jednou. Formát ani bezztrátový režim se nemění. 1 kB = 1 000 B."
    };
    private readonly Label _targetProblem = new ConverterLabel { Name = "TargetSizeProblem", AutoSize = true, MaximumSize = new(320, 0), Visible = false };

    private void AddTargetFields()
    {
        Add(_targetEnabled);
        Field("Největší velikost souboru", _targetValue); Field("Jednotka", _targetUnit);
        Field("Nejnižší kvalita (1–100)", _targetMinQuality);
        Add(_targetCustomMax); Field("Nejvyšší kvalita (1–100)", _targetMaxQuality);
        Add(_targetDownscale); Field("Nejmenší měřítko (% hotového obrázku)", _targetMinScale);
        Field("Když se soubor nevejde", _targetPolicy);
        Add(_targetHelp); Add(_targetProblem);
        _targetValue.DecimalPlaces = 0;
    }

    private void WireTarget()
    {
        // The value keeps its size when the unit changes; a restore (not ready) sets both values itself.
        int unit = _targetUnit.SelectedIndex;
        _targetUnit.SelectedIndexChanged += (_, _) =>
        {
            int previous = unit; unit = _targetUnit.SelectedIndex;
            if (!_ready || previous == unit) return;
            long bytes = (long)Math.Round(_targetValue.Value * (previous == 1 ? Mega : Kilo));
            ShowTargetBytes(bytes, unit);
            UpdateSettings();
        };
    }

    /// <summary>Shows <paramref name="bytes"/> in the unit with the fewest decimals that keep the exact value.</summary>
    private void ShowTargetBytes(long bytes, int? unit = null)
    {
        int chosen = unit ?? (bytes >= Mega && bytes % 10_000 == 0 ? 1 : 0);
        decimal divisor = chosen == 1 ? Mega : Kilo;
        decimal value = bytes / divisor;
        int places = 0;
        while (places < 6 && decimal.Round(value, places) != value) places++;
        bool ready = _ready; _ready = false;
        try
        {
            _targetUnit.SelectedIndex = chosen;
            _targetValue.DecimalPlaces = places;
            _targetValue.Value = Math.Clamp(value, _targetValue.Minimum, _targetValue.Maximum);
        }
        finally { _ready = ready; }
    }

    private void LoadTarget(ImageTargetSize? target)
    {
        _targetEnabled.Checked = target is not null;
        if (target is null) return;
        ShowTargetBytes(target.MaxBytes);
        _targetMinQuality.Value = Math.Clamp(target.MinQuality, 1, 100);
        _targetCustomMax.Checked = target.MaxQuality is not null;
        if (target.MaxQuality is { } max) _targetMaxQuality.Value = Math.Clamp(max, 1, 100);
        _targetDownscale.Checked = target.AllowDownscale;
        _targetMinScale.Value = Math.Clamp(target.MinScalePercent, 1, 100);
        _targetPolicy.SelectedIndex = (int)target.Policy;
    }

    /// <summary>The target of the controls, or null when it is off or the format cannot use it.</summary>
    private ImageTargetSize? ReadTarget(ImageConversionOptions conversion) =>
        !_targetEnabled.Checked || !ImageTargetSize.Supports(conversion) ? null : new()
        {
            MaxBytes = (long)Math.Round(_targetValue.Value * (_targetUnit.SelectedIndex == 1 ? Mega : Kilo)),
            MinQuality = (int)_targetMinQuality.Value,
            MaxQuality = _targetCustomMax.Checked ? (int)_targetMaxQuality.Value : null,
            AllowDownscale = _targetDownscale.Checked,
            MinScalePercent = (int)_targetMinScale.Value,
            Policy = (TargetSizePolicy)Math.Max(0, _targetPolicy.SelectedIndex),
        };

    private void ShowTarget(Action<Control, bool> show, ImageConversionOptions conversion, ImageTargetSize? target)
    {
        bool supported = ImageTargetSize.Supports(conversion), on = supported && _targetEnabled.Checked;
        show(_targetEnabled, supported);
        foreach (var control in new Control[] { _targetValue, _targetUnit, _targetMinQuality, _targetCustomMax, _targetDownscale, _targetPolicy })
            show(control, on);
        show(_targetMaxQuality, on && _targetCustomMax.Checked);
        show(_targetMinScale, on && _targetDownscale.Checked);
        _targetHelp.Visible = on;
        var problem = target is null ? null : _processor.ValidateTargetSize(conversion, target);
        _targetProblem.Text = problem is null ? "" : "Cílovou velikost nelze použít: " + problem.Message;
        _targetProblem.Visible = problem is not null;
    }
}
