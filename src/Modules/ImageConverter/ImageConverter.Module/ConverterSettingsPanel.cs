using RadimHub.ImageProcessing;

namespace RadimHub.Modules.ImageConverter;

internal sealed class ConverterSettingsPanel : FlowLayoutPanel
{
    private readonly ComboBox _format = Choice("OutputFormat", "JPG", "PNG", "WebP", "AVIF");
    private readonly NumericUpDown _quality = Number("Quality", 1, 100, 90);
    private readonly NumericUpDown _compression = Number("PngCompression", 0, 9, 6);
    private readonly CheckBox _lossless = Check("WebPLossless", "Bezztrátový WebP");
    private readonly ComboBox _resize = Choice("ResizeMode", "Původní rozměry", "Vměstnat do rámečku", "Podle šířky", "Podle výšky", "Procenta", "Doplnit do rámečku", "Vyplnit a oříznout");
    private readonly NumericUpDown _width = Number("TargetWidth", 1, 16384, 1000);
    private readonly NumericUpDown _height = Number("TargetHeight", 1, 16384, 1000);
    private readonly NumericUpDown _percent = Number("ResizePercent", 1, 10000, 100);
    private readonly CheckBox _upscale = Check("AllowUpscale", "Povolit zvětšování");
    private readonly CheckBox _trim = Check("TrimWhite", "Oříznout bílé okraje");
    private readonly NumericUpDown _threshold = Number("TrimThreshold", 1, 255, 250);
    private readonly NumericUpDown _padding = Number("TrimPadding", 0, 16384, 2);
    private readonly ComboBox _metadata = Choice("Metadata", "Odstranit metadata", "Zachovat metadata");
    private readonly CheckBox _gps = Check("PreserveGps", "Zachovat také GPS polohu");
    private readonly ComboBox _structure = Choice("OutputMode", "Společná výstupní složka", "Converted vedle zdrojů", "Zachovat strukturu složek");
    private readonly TextBox _directory = new() { Name = "OutputDirectory", AccessibleName = "Výstupní složka", PlaceholderText = "Vyberte výstupní složku" };
    private readonly Button _browse = new ConverterButton { Text = "Vybrat výstupní složku…", AutoSize = true, Name = "BrowseOutput", AccessibleName = "Vybrat výstupní složku" };
    private readonly ComboBox _collision = Choice("CollisionPolicy", "Přeskočit (Skip)", "Číslovat (Number)", "Nahradit (Overwrite)");
    private readonly Label _warning = new ConverterLabel() { AutoSize = true, MaximumSize = new(234, 0), Text = "Existující cíle se nepřepisují. Síťová úložiště čekají na kvalifikaci C4d." };
    internal ImageBatchSettings Settings { get; private set; } = new();
    // The basic and advanced surfaces own different controls, but every value
    // still goes through this single settings builder. No synchronized copies.
    internal FlowLayoutPanel Basic { get; } = new() { Name = "BasicSettings", Dock = DockStyle.Fill,
        FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new(16, 8, 12, 16) };
    internal event EventHandler? SettingsChanged;
    private bool _ready;
    private readonly Font _headingFont = new("Segoe UI", 9, FontStyle.Bold);

    internal ConverterSettingsPanel()
    {
        Name = "ConverterSettings"; Dock = DockStyle.Fill; AutoScroll = true;
        FlowDirection = FlowDirection.TopDown; WrapContents = false; Padding = new(16, 8, 12, 16);
        Field("Výstupní formát", _format, Basic); Field("Kvalita (1–100)", _quality, Basic);
        Field("Rozměry", _resize, Basic);
        Group("FORMÁTOVÉ PARAMETRY");
        Field("Komprese PNG (0–9)", _compression); Add(_lossless);
        Group("ROZMĚRY A OŘEZ");
        Field("Šířka (px)", _width); Field("Výška (px)", _height); Field("Velikost (%)", _percent);
        Add(_upscale); Add(_trim); Field("Práh bílé (1–255)", _threshold); Field("Okraj po ořezu (px)", _padding);
        Group("METADATA"); Field("EXIF / ICC / GPS", _metadata); Add(_gps);
        Add(new ConverterLabel { AutoSize = true, MaximumSize = new(234, 0), Text = "Orientace a převod do sRGB jsou automatické. Pozadí JPG a doplnění: bílé." });
        Group("UMÍSTĚNÍ VÝSLEDKŮ"); Field("Struktura adresářů", _structure); Add(_directory); Add(_browse);
        Field("Při shodě názvů", _collision); Add(_warning);
        foreach (Control control in Controls.Cast<Control>().Concat(Basic.Controls.Cast<Control>()))
        {
            if (control is ComboBox combo) combo.SelectedIndexChanged += (_, _) => UpdateSettings();
            if (control is NumericUpDown number) number.ValueChanged += (_, _) => UpdateSettings();
            if (control is CheckBox check) check.CheckedChanged += (_, _) => UpdateSettings();
        }
        _directory.TextChanged += (_, _) => UpdateSettings();
        _browse.Click += (_, _) => BrowseDirectory();
        _ready = true; UpdateSettings();
    }
    internal void BrowseDirectory()
    {
        using var dialog = new FolderBrowserDialog { Description = "Výstupní složka obrázků", UseDescriptionForTitle = true };
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK) _directory.Text = dialog.SelectedPath;
    }
    private void Group(string text) => Add(new ConverterLabel { Text = text, AutoSize = true,
        Font = _headingFont, Margin = new(0, 20, 0, 10) });
    private void Field(string caption, Control control, FlowLayoutPanel? surface = null)
    {
        surface ??= this;
        var label = new ConverterLabel { Text = caption, AutoSize = true, Margin = new(0, 10, 0, 6) };
        control.AccessibleName = caption;
        if (surface == this) { Add(label); Add(control); }
        else { control.Width = 228; control.Margin = new(0, 0, 0, 12); surface.Controls.Add(label); surface.Controls.Add(control); }
    }
    private void Add(Control control)
    {
        if (control is not Label) { control.Width = 234; control.Margin = new(0, 0, 0, 8); }
        Controls.Add(control);
    }
    private static ComboBox Choice(string name, params string[] entries)
    {
        var result = new ConverterChoice { Name = name, DropDownStyle = ComboBoxStyle.DropDownList, IntegralHeight = true };
        result.Items.AddRange(entries); result.SelectedIndex = 0; return result;
    }
    private static NumericUpDown Number(string name, int min, int max, int value) => new()
    { Name = name, Minimum = min, Maximum = max, Value = value, ThousandsSeparator = true };
    private static CheckBox Check(string name, string text) => new ConverterCheckBox { Name = name, Text = text, AutoSize = true, AccessibleName = text };
    private void UpdateSettings()
    {
        if (!_ready) return;
        var format = (ImageFileFormat)_format.SelectedIndex;
        var mode = (ImageResizeMode)_resize.SelectedIndex;
        bool width = mode is ImageResizeMode.Fit or ImageResizeMode.Pad or ImageResizeMode.FillCrop or ImageResizeMode.Width;
        bool height = mode is ImageResizeMode.Fit or ImageResizeMode.Pad or ImageResizeMode.FillCrop or ImageResizeMode.Height;
        bool percent = mode == ImageResizeMode.Percentage, upscale = mode != ImageResizeMode.None;
        bool metadata = _metadata.SelectedIndex == 1, directory = _structure.SelectedIndex != (int)BatchOutputMode.ConvertedBesideSource;
        _quality.Enabled = format != ImageFileFormat.Png && !(format == ImageFileFormat.WebP && _lossless.Checked);
        _compression.Enabled = format == ImageFileFormat.Png; _lossless.Enabled = format == ImageFileFormat.WebP;
        _width.Enabled = width; _height.Enabled = height;
        _percent.Enabled = percent; _upscale.Enabled = upscale;
        _threshold.Enabled = _padding.Enabled = _trim.Checked; _gps.Enabled = metadata;
        _directory.Enabled = _browse.Enabled = directory;
        Settings = new()
        {
            Conversion = new()
            {
                Format = format, Quality = (int)_quality.Value, PngCompression = (int)_compression.Value,
                WebPLossless = format == ImageFileFormat.WebP && _lossless.Checked,
                Resize = new()
                {
                    Mode = mode, Width = width ? (int)_width.Value : null,
                    Height = height ? (int)_height.Value : null, Percent = percent ? (double)_percent.Value : null,
                    AllowUpscale = upscale && _upscale.Checked,
                },
                WhiteBorderTrim = new() { Enabled = _trim.Checked, Threshold = (byte)_threshold.Value, Padding = (int)_padding.Value },
                Metadata = (ImageMetadataMode)_metadata.SelectedIndex, PreserveGps = metadata && _gps.Checked,
            },
            OutputMode = (BatchOutputMode)_structure.SelectedIndex,
            OutputDirectory = directory && !string.IsNullOrWhiteSpace(_directory.Text) ? _directory.Text : null,
            CollisionPolicy = (BatchCollisionPolicy)_collision.SelectedIndex,
        };
        _warning.Text = Settings.CollisionPolicy == BatchCollisionPolicy.Overwrite
            ? "Nahrazení existujícího cíle vyžaduje ověřené místní NTFS a TxF. Zdroj celé dávky nelze přepsat."
            : "Existující cíle se nepřepisují. Síťová úložiště čekají na kvalifikaci C4d.";
        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _headingFont.Dispose();
    }
}
