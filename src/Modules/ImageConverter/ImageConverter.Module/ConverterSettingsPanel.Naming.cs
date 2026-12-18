using RadimHub.Controls;
using RadimHub.FileNaming;
using RadimHub.ImageProcessing;

namespace RadimHub.Modules.ImageConverter;

// IC-E3 (RH-045): output names from a template on the output page (built lazily with Tab 3).
internal sealed partial class ConverterSettingsPanel
{
    private FluentTextBox? _nameTemplate;
    private ComboBox? _nameVariable;
    private NumericUpDown? _counterStart;
    private NumericUpDown? _counterDigits;
    private Label? _nameExample;
    private Label? _nameProblem;

    private void AddNamingFields()
    {
        _nameTemplate = new FluentTextBox { Name = "NameTemplate", Text = FileNameTemplate.Default, PlaceholderText = FileNameTemplate.Default };
        _nameVariable = Choice("NameVariable",
            ["Vložit proměnnou…", .. FileNameTemplate.Variables.Select(v => $"{v.Token} – {v.Description}")]);
        _counterStart = Number("CounterStart", 0, 1_000_000, 1);
        _counterDigits = Number("CounterDigits", 1, FileNameTemplate.MaxDigits, 3);
        _nameExample = new ConverterLabel { Name = "NameExample", AutoSize = true, MaximumSize = new(320, 0) };
        _nameProblem = new ConverterLabel { Name = "NameProblem", AutoSize = true, MaximumSize = new(320, 0), Visible = false };

        Field("Šablona názvu (bez přípony)", _nameTemplate); Field("Proměnné", _nameVariable);
        Field("Počáteční pořadové číslo", _counterStart); Field("Počet číslic pořadového čísla", _counterDigits);
        Add(_nameExample); Add(_nameProblem);
    }

    private void WireNaming()
    {
        _nameTemplate!.TextChanged += (_, _) => UpdateSettings();
        _nameVariable!.SelectedIndexChanged += (_, _) =>
        {
            if (!_ready || _nameVariable.SelectedIndex <= 0) return;
            string token = FileNameTemplate.Variables[_nameVariable.SelectedIndex - 1].Token;
            bool ready = _ready; _ready = false;
            try { _nameVariable.SelectedIndex = 0; }
            finally { _ready = ready; }
            int at = Math.Clamp(_nameTemplate.SelectionStart, 0, _nameTemplate.TextLength);
            _nameTemplate.SelectedText = "";
            _nameTemplate.Text = _nameTemplate.Text.Insert(at, token);
            _nameTemplate.SelectionStart = at + token.Length;
            _nameTemplate.Focus();
        };
    }

    private void LoadNaming(ImageOutputNaming? naming)
    {
        if (!_tabBuilt[3]) return;
        _nameTemplate!.Text = naming?.Template ?? FileNameTemplate.Default;
        _counterStart!.Value = Math.Clamp(naming?.CounterStart ?? 1, 0, 1_000_000);
        _counterDigits!.Value = Math.Clamp(naming?.CounterDigits ?? 3, 1, FileNameTemplate.MaxDigits);
    }

    /// <summary>The naming of the controls; null for the default name of the source (also for an empty field).</summary>
    private ImageOutputNaming? ReadNaming()
    {
        if (!_tabBuilt[3]) return _naming;
        string text = _nameTemplate!.Text;
        if (text.Length == 0 || FileNameTemplate.TryParse(text, out var template, out _) && template!.IsDefault) return null;
        return new() { Template = text, CounterStart = (int)_counterStart!.Value, CounterDigits = (int)_counterDigits!.Value };
    }

    private void ShowNaming(Action<Control, bool> show, ImageBatchSettings settings)
    {
        if (!_tabBuilt[3]) return;
        FileNameTemplate.TryParse(_nameTemplate!.Text.Length == 0 ? FileNameTemplate.Default : _nameTemplate.Text, out var template, out _);
        bool counter = template is { UsesCounter: true };
        show(_counterStart!, counter); show(_counterDigits!, counter);
        string? problem = settings.Naming?.Problem(settings);
        _nameTemplate.InvalidInput = problem is not null;
        _nameProblem!.Text = problem is null ? "" : "Šablonu nelze použít: " + problem;
        _nameProblem.Visible = problem is not null;
        if (problem is not null || template is null) { _nameExample!.Text = ""; _nameExample.Visible = false; return; }
        var size = _source is null || !template.UsesDimensions ? null : settings.Pipeline is null
            ? _processor.PredictSize(_source, settings.Conversion) : _processor.PredictSize(_source, settings.Conversion, settings.Pipeline);
        string extension = ImageFormats.Extension(settings.Conversion.Format);
        string example;
        try
        {
            example = template.Expand(new()
            {
                Name = "IMG_0042", Extension = "jpg", Format = extension.TrimStart('.'),
                Counter = (int)_counterStart!.Value, Date = DateOnly.FromDateTime(DateTime.Now),
                Width = size?.Width ?? 1920, Height = size?.Height ?? 1080
            }, (int)_counterDigits!.Value) + extension;
        }
        catch (FileNameTemplateException e) { example = e.Message; }
        _nameExample!.Text = "Příklad: IMG_0042.jpg → " + example +
            (template.UsesDimensions && size is null ? " (rozměry ukázkové, použijí se skutečné rozměry výsledku)" : "") +
            (template.UsesCounter ? ". Pořadové číslo odpovídá pořadí v seznamu obrázků." : "") +
            (template.Distinguishes ? "" : ". Šablona nepoužívá {Name} ani {Counter}: všechny výstupy dostanou stejný název a rozhodne volba Při shodě názvů.");
        _nameExample.Visible = true;
    }
}
