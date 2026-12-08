using System.Globalization;
using RadimHub.Controls;
using RadimHub.ImageProcessing;

namespace RadimHub.Modules.ImageConverter;

// IC-E2: the graphic editor of a manual crop. It is part of the result preview: the preview shows the input of the edited
// step (the previous enabled steps rendered by the engine, later steps not applied) with PrismCropOverlay over it. The
// editor changes the same CropOperation of the draft by its stable ID as the numeric editor does, so Apply and Cancel of
// the panel decide about it (Cancel also returns the crop). The engine converts the pixel area to the values of the step
// (CropGeometry), with its rounding and validation.
internal sealed partial class ConverterWorkspace
{
    private static readonly (string Text, double Ratio)[] CropRatios =
        [("Volný poměr", 0), ("Zamknout současný", -1), ("1 : 1", 1), ("4 : 3", 4 / 3d), ("3 : 2", 1.5), ("16 : 9", 16 / 9d),
         ("2 : 3", 2 / 3d), ("3 : 4", .75), ("9 : 16", 9 / 16d), ("Vlastní poměr", -2)];
    private readonly FlowLayoutPanel _cropBar = new() { Name = "CropToolbar", Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        WrapContents = true, Padding = new(0, 0, 0, 4), Margin = Padding.Empty, Visible = false };
    private readonly FluentComboBox _cropRatio = new() { Name = "CropEditorRatio", DropDownStyle = ComboBoxStyle.DropDownList, Width = 150,
        AccessibleName = "Poměr stran výřezu", Margin = new(0, 0, 6, 4) };
    private readonly NumericUpDown _cropRatioW = CropNumber("CropEditorRatioWidth", "Vlastní poměr – šířka");
    private readonly NumericUpDown _cropRatioH = CropNumber("CropEditorRatioHeight", "Vlastní poměr – výška");
    private readonly FluentComboBox _cropUnits = new() { Name = "CropEditorUnit", DropDownStyle = ComboBoxStyle.DropDownList, Width = 70,
        AccessibleName = "Jednotky uložených hodnot ořezu", Margin = new(0, 0, 6, 4) };
    private readonly FluentButton _cropWhole = PreviewButton("CropEditorWhole", "Celý obrázek", "Výřez přes celý vstup kroku");
    private readonly FluentButton _cropRevert = PreviewButton("CropEditorRevert", "Vrátit", "Vrátit výřez na hodnoty před grafickou úpravou");
    private readonly FluentButton _cropDone = PreviewButton("CropEditorDone", "Hotovo", "Ukončit grafickou úpravu; změny zůstávají v rozpracovaném nastavení");
    private Guid? _cropStep;
    private CropOperation? _cropStart;
    private PrismCropOverlay? _cropOverlay;
    private string? _cropProblem;
    private bool _syncingCrop;
    private bool _cropExpanded;

    internal Guid? CropEditStepForTest => _cropStep;
    internal PrismCropOverlay? CropOverlayForTest => _cropOverlay;
    internal string? CropProblemForTest => _cropProblem;

    private static NumericUpDown CropNumber(string name, string description) => new()
    {
        Name = name, AccessibleName = description, Minimum = .01m, Maximum = 100, DecimalPlaces = 2, Value = 1, Width = 64,
        BorderStyle = BorderStyle.FixedSingle, Margin = new(0, 1, 6, 4), Visible = false
    };

    private void InitializeCrop()
    {
        _cropRatio.Items.AddRange(CropRatios.Select(r => (object)r.Text).ToArray());
        _cropRatio.SelectedIndex = 0;
        _cropUnits.Items.AddRange(["px", "%"]);
        _cropUnits.SelectedIndex = 0;
        _cropBar.Controls.AddRange([_cropRatio, _cropRatioW, _cropRatioH, _cropUnits, _cropWhole, _cropRevert, _cropDone]);
        _viewerHost.Controls.Add(_cropBar);
        _cropBar.BringToFront(); _preview.BringToFront();
        _tips.SetToolTip(_cropRatio, "Volný výřez, zamknutí současného tvaru, předvolba nebo vlastní poměr. Shift při tažení zamkne současný tvar.");
        _tips.SetToolTip(_cropUnits, "Pixely platí pro všechny obrázky stejně; procenta se přepočítají podle rozměrů každého obrázku.");
        foreach (var button in new[] { _cropWhole, _cropRevert, _cropDone }) _tips.SetToolTip(button, button.AccessibleName);
        _cropRatio.SelectedIndexChanged += (_, _) => CropRatioChanged();
        _cropRatioW.ValueChanged += (_, _) => CropRatioChanged();
        _cropRatioH.ValueChanged += (_, _) => CropRatioChanged();
        _cropUnits.SelectedIndexChanged += (_, _) => CropUnitChanged();
        _cropWhole.Click += (_, _) => { if (_cropOverlay is { ImageWidth: > 0 } o) StoreCrop(Constrain(new(0, 0, o.ImageWidth, o.ImageHeight))); };
        _cropRevert.Click += (_, _) => { if (_cropStart is { } start) { _settings.SetDraftCrop(start); SyncCropFromDraft(); } };
        _cropDone.Click += (_, _) => EndCropEdit();
        _settings.CropEditRequested += (_, id) => BeginCropEdit(id);
    }

    /// <summary>Starts the graphic editing of the manual crop <paramref name="id"/> of the open draft.</summary>
    internal bool BeginCropEdit(Guid id)
    {
        if (_stopping || !_advancedOpen || _settings.DraftCrop(id) is not { Mode: not CropMode.AspectRatio } crop) return false;
        if (!_previewSettings.Visible) TogglePreview();
        _cropStep = id; _cropStart = crop; _cropProblem = null;
        _cropOverlay = new PrismCropOverlay(_preview) { Accent = _preview.Accent };
        _cropOverlay.AreaChanged += CropAreaChanged;
        _preview.Overlay = null;
        _preview.SetMode(CompareMode.Result);
        _syncingCrop = true;
        try { _cropUnits.SelectedIndex = crop.Unit == GeometryUnit.Percent ? 1 : 0; _cropRatio.SelectedIndex = 0; }
        finally { _syncingCrop = false; }
        // The editor uses the whole height of the work area; a narrow surface also hides the panel meanwhile.
        _cropExpanded = !_previewExpanded;
        if (_cropExpanded) ExpandPreview(true);
        ArrangeAdvanced();
        ResetResult(); RequestResult(0); UpdatePreviewBar();
        _preview.Focus();
        return true;
    }

    /// <summary>Ends the graphic editing; the draft keeps what was edited until Apply or Cancel of the panel.</summary>
    internal void EndCropEdit()
    {
        if (_cropStep is null) return;
        _cropStep = null; _cropStart = null; _cropProblem = null;
        if (_cropOverlay is not null) _cropOverlay.AreaChanged -= CropAreaChanged;
        _cropOverlay = null; _preview.Overlay = null;
        _preview.SetMode((CompareMode)Math.Max(0, _viewMode.SelectedIndex));
        if (_cropExpanded && _previewExpanded) ExpandPreview(false);
        _cropExpanded = false;
        ArrangeAdvanced();
        if (!_stopping) { ResetResult(); RequestResult(0); }
        UpdatePreviewBar();
    }

    /// <summary>The settings whose result is the input of the edited step: only the steps before it decide the key.</summary>
    private ImageBatchSettings? CropInputSettings(Guid id)
    {
        var draft = _settings.Settings;
        if (draft.Pipeline is not { } pipeline || !pipeline.Operations.Any(o => o.Id == id)) return null;
        return new ImageBatchSettings { Pipeline = new ImageEditPipeline(pipeline.Operations.TakeWhile(o => o.Id != id)).WithAssets(pipeline.Assets) };
    }

    /// <summary>A rendered step input: the editor gets its real size and the area of the step for it.</summary>
    private void CropInputShown(ImageRenderedPreview? preview)
    {
        if (_cropOverlay is null) return;
        if (preview is not { Succeeded: true }) { _preview.Overlay = null; return; }
        _cropOverlay.SetImage(preview.Width, preview.Height);
        _preview.Overlay = _cropOverlay;
        SyncCropFromDraft();
    }

    /// <summary>The draft changed (numeric editor, Cancel, removal): the editor follows the step or ends.</summary>
    private void SyncCropFromDraft()
    {
        if (_cropStep is not { } id || _cropOverlay is null || _syncingCrop) return;
        if (!_advancedOpen || _settings.DraftCrop(id) is not { } crop) { EndCropEdit(); return; }
        _cropOverlay.ReadOnly = crop.Mode == CropMode.AspectRatio;
        if (_cropOverlay.ImageWidth > 0)
        {
            var area = CropGeometry.Area(crop, _cropOverlay.ImageWidth, _cropOverlay.ImageHeight, out var problem);
            _cropProblem = problem is null ? null : Describe(problem);
            if (!_cropOverlay.Dragging) _cropOverlay.SetArea(area);
        }
        _syncingCrop = true;
        try { if (crop.Mode != CropMode.AspectRatio) _cropUnits.SelectedIndex = crop.Unit == GeometryUnit.Percent ? 1 : 0; }
        finally { _syncingCrop = false; }
        UpdatePreviewBar(); UpdatePreviewInfo();
    }

    private void CropAreaChanged(ImageCropArea area, bool final)
    {
        if (final) StoreCrop(area);
        else UpdatePreviewInfo();
    }

    /// <summary>Writes the area into the step of the draft with its mode and unit (exact percentages from the engine).</summary>
    private void StoreCrop(ImageCropArea area)
    {
        if (_cropStep is not { } id || _cropOverlay is not { ImageWidth: > 0 } overlay || _settings.DraftCrop(id) is not { } crop) return;
        if (CropGeometry.FromArea(crop, area, overlay.ImageWidth, overlay.ImageHeight) is not { } stored)
        {
            _cropProblem = "Výřez nelze uložit v tomto režimu ořezu.";
            UpdatePreviewInfo();
            return;
        }
        _syncingCrop = true;
        try { _settings.SetDraftCrop(stored); }
        finally { _syncingCrop = false; }
        SyncCropFromDraft();
    }

    /// <summary>The ratio of the toolbar: null free, else width / height.</summary>
    private double? CropRatioValue()
    {
        int index = Math.Max(0, _cropRatio.SelectedIndex);
        double ratio = CropRatios[index].Ratio;
        return ratio switch
        {
            0 => null,
            -1 => _cropOverlay is { HasArea: true } o ? o.Area.Width / (double)o.Area.Height : null,
            -2 => (double)(_cropRatioW.Value / _cropRatioH.Value),
            _ => ratio,
        };
    }

    private ImageCropArea Constrain(ImageCropArea area) => _cropOverlay?.Ratio is { } q ? PrismCropOverlay.Inner(area, q) : area;

    private void CropRatioChanged()
    {
        bool custom = _cropRatio.SelectedIndex == CropRatios.Length - 1;
        _cropRatioW.Visible = _cropRatioH.Visible = custom;
        if (_syncingCrop || _cropOverlay is null) return;
        _cropOverlay.Ratio = CropRatioValue();
        // A new ratio applies at once: the largest area of that shape centred in the current one.
        if (_cropOverlay is { HasArea: true, Ratio: { } q } o && Math.Abs(o.Area.Width / (double)o.Area.Height - q) > 1e-9 && _cropRatio.SelectedIndex != 1)
            StoreCrop(PrismCropOverlay.Inner(o.Area, q));
    }

    private void CropUnitChanged()
    {
        if (_syncingCrop || _cropStep is not { } id || _cropOverlay is not { ImageWidth: > 0 } overlay || _settings.DraftCrop(id) is not { } crop) return;
        var unit = _cropUnits.SelectedIndex == 1 ? GeometryUnit.Percent : GeometryUnit.Pixels;
        if (crop.Unit == unit) return;
        // The same pixels of this input in the other unit; without a valid area the unit alone changes.
        var area = CropGeometry.Area(crop, overlay.ImageWidth, overlay.ImageHeight, out _) ?? new(0, 0, overlay.ImageWidth, overlay.ImageHeight);
        if (CropGeometry.FromArea(crop with { Unit = unit }, area, overlay.ImageWidth, overlay.ImageHeight) is { } converted)
        {
            _syncingCrop = true;
            try { _settings.SetDraftCrop(converted); } finally { _syncingCrop = false; }
        }
        SyncCropFromDraft();
    }

    /// <summary>The lines of the information panel while the crop is edited.</summary>
    private void CropInfo(List<string> lines)
    {
        if (_cropStep is not { } id || _settings.DraftCrop(id) is not { } crop) return;
        var culture = CultureInfo.GetCultureInfo("cs-CZ");
        if (_resultInfo is { Kind: ImagePreviewKind.StepInput } input)
            lines.Add($"Vstup kroku ořezu · {input.Width.ToString("N0", culture)} × {input.Height.ToString("N0", culture)} px · výsledek předchozích zapnutých kroků, další kroky se nepoužijí" +
                (input.Reduced ? $" · zobrazení zmenšeno na {input.DisplayWidth:N0} × {input.DisplayHeight:N0} px, výřez se ukládá ve skutečných pixelech" : ""));
        if (_cropOverlay is { HasArea: true } o)
            lines.Add($"Výřez · od {o.Area.X.ToString("N0", culture)}, {o.Area.Y.ToString("N0", culture)} · {o.Area.Width.ToString("N0", culture)} × {o.Area.Height.ToString("N0", culture)} px" +
                (crop.Unit == GeometryUnit.Percent ? " · uloženo v % (přesně tyto pixely u tohoto vstupu)" : " · uloženo v px"));
        if (_cropProblem is { } problem) lines.Add("Ořez: " + problem);
        if (crop.Unit == GeometryUnit.Pixels)
            lines.Add("Pixely platí pro všechny obrázky dávky stejně; u jiných rozměrů může výřez přesahovat. Pro obrázky různých rozměrů zvolte %.");
        if (!_advancedHost.Visible && _advancedOpen) lines.Add("Panel rozšířených nastavení je během úpravy skrytý; Hotovo ho vrátí. Použít a Zrušit rozhodnou i o ořezu.");
        lines.Add("Myš: tažení mimo výřez kreslí nový, uvnitř posouvá, úchyty mění velikost; Shift zamkne tvar. Klávesy: šipky posun, Ctrl+šipky velikost, Shift ×10.");
    }
}
