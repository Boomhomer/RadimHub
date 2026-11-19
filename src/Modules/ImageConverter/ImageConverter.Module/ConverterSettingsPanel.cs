using RadimHub.Controls;
using RadimHub.ImageProcessing;

namespace RadimHub.Modules.ImageConverter;

internal sealed class ConverterSettingsPanel : Panel
{
    private readonly ComboBox _format = Choice("OutputFormat", Enum.GetValues<ImageFileFormat>().Select(ImageFormats.Label).ToArray());
    private readonly TrackBar _quality = new FluentSlider() { Name = "Quality", Minimum = 1, Maximum = 100, Value = 90, SmallChange = 1, LargeChange = 1, TickStyle = TickStyle.None, Height = 32, AutoSize = false };
    private readonly ComboBox _tiffCompression = Choice("TiffCompression", "Bez komprese", "LZW", "ZIP / Deflate");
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
    private readonly TextBox _directory = new FluentTextBox() { Name = "OutputDirectory", BorderStyle = BorderStyle.FixedSingle, AccessibleName = "Výstupní složka", PlaceholderText = "Vyberte výstupní složku" };
    private readonly ComboBox _collision = Choice("CollisionPolicy", "Přeskočit (Skip)", "Číslovat (Number)", "Nahradit (Overwrite)");
    private readonly Label _warning = new ConverterLabel() { AutoSize = true, MaximumSize = new(400, 0), Text = "Existující cíle se nepřepisují. Síťová úložiště čekají na kvalifikaci C4d." };
    internal ImageBatchSettings Settings { get; private set; } = new();
    // The basic and advanced surfaces own different controls, but every value
    // still goes through this single settings builder. No synchronized copies.
    internal FlowLayoutPanel Basic { get; } = new() { Name = "BasicSettings", Dock = DockStyle.Fill,
        FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new(16, 8, 12, 16) };
    internal event EventHandler? SettingsChanged;
    internal event EventHandler? DraftChanged;
    private readonly Label _dimensions = new ConverterLabel { AutoSize = true, MaximumSize = new(380, 0) };
    private readonly ImageProcessor _processor = new();
    private ImageInformation? _source;
    private bool _ready;
    private readonly Dictionary<Control, Label> _captions = new();
    private readonly ComboBox _location = Choice("OutputLocation", "Do vybrané složky", "Do podsložky u originálů", "Přímo vedle originálů");
    private readonly FluentTextBox _subfolder = new() { Name = "OutputSubfolder", Text = "Converted" };
    private readonly CheckBox _tree = Check("PreserveTree", "Zachovat strukturu zdrojových složek");
    private readonly ComboBox _fill = Choice("PaddingColor", "Bílá", "Černá", "Průhledná");
    private readonly Label _formatHint = new ConverterLabel { Text = "Kvalitu tohoto formátu upravíte posuvníkem v hlavním okně.", AutoSize = true, MaximumSize = new(360, 0) };
    private readonly ComboBox _anchor = Choice("CropAnchor", "Střed", "Vlevo nahoře", "Vpravo dole");
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private FlowLayoutPanel _page = null!;
    private Control[] Editors => _tabs.TabPages.Cast<TabPage>().SelectMany(p => p.Controls[0].Controls.Cast<Control>()).ToArray();
    private ImageBatchSettings? _before;
    private readonly List<Action> _restore = new();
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
        _tabs.DrawMode = TabDrawMode.OwnerDrawFixed;
        _tabs.Padding = new(16, 8);
        _tabs.DrawItem += (_, e) =>
        {
            var page = _tabs.TabPages[e.Index];
            using var brush = new SolidBrush(page.BackColor);
            e.Graphics.FillRectangle(brush, e.Bounds);
            TextRenderer.DrawText(e.Graphics, page.Text, _tabs.Font, e.Bounds, page.ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            if (_tabs.SelectedIndex == e.Index)
            {
                using var line = new Pen(page.ForeColor, LogicalToDeviceUnits(2));
                e.Graphics.DrawLine(line, e.Bounds.Left + 4, e.Bounds.Bottom - 2, e.Bounds.Right - 4, e.Bounds.Bottom - 2);
                if (_tabs.Focused) e.DrawFocusRectangle();
            }
        };
        Controls.Add(_tabs);
        Field("Výstupní formát", _format, Basic); Field("Kvalita (1–100)", _quality, Basic);
        Field("Ukládání výsledků", _location, Basic); Field("Výstupní složka", _directory, Basic);
        Group("Formát a kvalita");
        Add(_formatHint);
        _tiffCompression.SelectedIndex = (int)TiffCompression.Lzw;
        Field("Komprese TIFF", _tiffCompression); Field("Komprese PNG (0–9)", _compression); Add(_lossless);
        Group("Rozměry a ořez");
        Field("Režim", _resize); Field("Šířka (px)", _width); Field("Výška (px)", _height); Field("Velikost (%)", _percent);
        Field("Výplň", _fill); Field("Umístění ořezu", _anchor); Add(_upscale); Add(_trim); Field("Práh bílé (1–255)", _threshold); Field("Okraj po ořezu (px)", _padding); Add(_dimensions);
        Group("Metadata"); Field("EXIF / ICC / GPS", _metadata); Add(_gps);
        Add(new ConverterLabel { AutoSize = true, MaximumSize = new(234, 0), Text = "Orientace se použije před změnou rozměrů. Výstup vždy používá sRGB a jeho ICC profil. Zachování metadat ponechá podporované EXIF. Bez souhlasu s GPS se odstraní i XMP a IPTC." });
        Group("Výstup"); Add(_tree); Field("Název podsložky u originálů", _subfolder);
        Field("Při shodě názvů", _collision); Add(_warning);
        foreach (Control control in Editors.Concat(Basic.Controls.Cast<Control>()))
        {
            if (control is ComboBox combo) combo.SelectedIndexChanged += (_, _) => UpdateSettings();
            if (control is NumericUpDown number) number.ValueChanged += (_, _) => UpdateSettings();
            if (control is CheckBox check) check.CheckedChanged += (_, _) => UpdateSettings();
        }
        _directory.TextChanged += (_, _) => UpdateSettings();
        _quality.ValueChanged += (_, _) => UpdateSettings();
        _subfolder.TextChanged += (_, _) => UpdateSettings();
        _location.SelectedIndex = 1;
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
        else { control.Width = 228; control.Margin = new(0, 0, 0, 12); surface.Controls.Add(label); surface.Controls.Add(control); }
    }
    private void Add(Control control)
    {
        if (control is not Label) { control.Width = 320; control.Margin = new(0, 0, 0, 8); }
        _page.Controls.Add(control);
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
        bool width = mode is ImageResizeMode.Fit or ImageResizeMode.Pad or ImageResizeMode.FillCrop or ImageResizeMode.Width;
        bool height = mode is ImageResizeMode.Fit or ImageResizeMode.Pad or ImageResizeMode.FillCrop or ImageResizeMode.Height;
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
        ShowField(_width, width); ShowField(_height, height);
        ShowField(_percent, percent); ShowField(_upscale, upscale);
        ShowField(_fill, mode == ImageResizeMode.Pad);
        ShowField(_anchor, mode == ImageResizeMode.FillCrop);
        ShowField(_threshold, _trim.Checked); ShowField(_padding, _trim.Checked);
        ShowField(_gps, metadata); ShowField(_directory, directory);
        _tree.Enabled = directory;
        ShowField(_subfolder, _location.SelectedIndex == 1);
        _subfolder.InvalidInput = !ImageBatchSettings.ValidSubfolder(_subfolder.Text);
        _captions[_quality].Text = $"Kvalita · {_quality.Value}";
        Settings = new()
        {
            Conversion = new()
            {
                TiffCompression = format == ImageFileFormat.Tiff ? (TiffCompression)_tiffCompression.SelectedIndex : TiffCompression.Lzw,
                Format = format, Quality = (int)_quality.Value, PngCompression = (int)_compression.Value,
                WebPLossless = format == ImageFileFormat.WebP && _lossless.Checked,
                Resize = new()
                {
                    PaddingColor = _fill.SelectedIndex switch { 1 => new(0, 0, 0), 2 => RgbaColor.Transparent, _ => RgbaColor.White },
                    Anchor = (CropAnchor)_anchor.SelectedIndex,
                    Mode = mode, Width = width ? (int)_width.Value : null,
                    Height = height ? (int)_height.Value : null, Percent = percent ? (double)_percent.Value : null,
                    AllowUpscale = upscale && _upscale.Checked,
                },
                WhiteBorderTrim = new() { Enabled = _trim.Checked, Threshold = (byte)_threshold.Value, Padding = (int)_padding.Value },
                Metadata = (ImageMetadataMode)_metadata.SelectedIndex, PreserveGps = metadata && _gps.Checked,
            },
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
        };
        _warning.Text = Settings.CollisionPolicy == BatchCollisionPolicy.Overwrite
            ? "Nahrazení existujícího cíle vyžaduje ověřené místní NTFS a TxF. Zdroj celé dávky nelze přepsat."
            : "Existující cíle se nepřepisují. Síťová úložiště čekají na kvalifikaci C4d.";
        _dimensions.Text = _source is null ? "Rozměry se určí pro každý obrázek zvlášť."
            : _trim.Checked ? "Výsledné rozměry se určí po ořezu bílých okrajů."
            : _processor.PredictSize(_source, Settings.Conversion) is { } size ? $"Vybraný obrázek → {size.Width} × {size.Height} px"
            : "Vybraný obrázek nelze převést se zadanými rozměry.";
        if (_before is null) SettingsChanged?.Invoke(this, EventArgs.Empty);
        else DraftChanged?.Invoke(this, EventArgs.Empty);
    }

    internal void Restore(ImageBatchSettings saved)
    {
        var conversion = saved.Conversion;
        var resize = conversion.Resize;
        _ready = false;
        _format.SelectedIndex = (int)conversion.Format;
        _tiffCompression.SelectedIndex = (int)conversion.TiffCompression;
        _quality.Value = conversion.Quality; _compression.Value = conversion.PngCompression;
        _lossless.Checked = conversion.WebPLossless;
        _resize.SelectedIndex = (int)resize.Mode;
        _width.Value = resize.Width ?? 1000; _height.Value = resize.Height ?? 1000;
        _percent.Value = (decimal)(resize.Percent ?? 100);
        _upscale.Checked = resize.AllowUpscale;
        _fill.SelectedIndex = resize.PaddingColor == RgbaColor.Transparent ? 2 : resize.PaddingColor == RgbaColor.White ? 0 : 1;
        _anchor.SelectedIndex = (int)resize.Anchor;
        _trim.Checked = conversion.WhiteBorderTrim.Enabled;
        _threshold.Value = conversion.WhiteBorderTrim.Threshold; _padding.Value = conversion.WhiteBorderTrim.Padding;
        _metadata.SelectedIndex = (int)conversion.Metadata; _gps.Checked = conversion.PreserveGps;
        _location.SelectedIndex = saved.OutputMode switch { BatchOutputMode.ConvertedBesideSource => 1, BatchOutputMode.BesideSource => 2, _ => 0 };
        _tree.Checked = saved.OutputMode == BatchOutputMode.PreserveDirectoryTree || saved.RememberTree;
        _subfolder.Text = ImageBatchSettings.ValidSubfolder(saved.SubfolderName) ? saved.SubfolderName : "Converted";
        _directory.Text = saved.OutputDirectory ?? "";
        _collision.SelectedIndex = (int)saved.CollisionPolicy;
        _ready = true;
        UpdateSettings();
    }

    internal void BeginEdit(ImageInformation? source)
    {
        _before = Settings;
        _source = source;
        UpdateSettings();
        foreach (Control control in Editors)
        {
            switch (control)
            {
                case ComboBox combo:
                    int index = combo.SelectedIndex; _restore.Add(() => combo.SelectedIndex = index); break;
                case TextBox text:
                    string original = text.Text; _restore.Add(() => text.Text = original); break;
                case CheckBox check:
                    bool value = check.Checked; _restore.Add(() => check.Checked = value); break;
                case NumericUpDown number:
                    decimal amount = number.Value; _restore.Add(() => number.Value = amount); break;
            }
        }
    }

    internal void EndEdit(bool accept)
    {
        if (_before is null) return;
        if (!accept)
            foreach (var restore in _restore) restore();
        _restore.Clear();
        _before = null;
        _source = null;
        UpdateSettings();
    }
}
