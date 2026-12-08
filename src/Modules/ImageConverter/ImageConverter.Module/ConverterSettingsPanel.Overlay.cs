using System.Globalization;
using RadimHub.ImageProcessing;

namespace RadimHub.Modules.ImageConverter;

// IC-D (RH-026): the editor of the "Insert graphic" step and the library page. The editor always shows the selected
// instance; two graphic steps are two independent editors. Library changes are saved at once and are not part of the
// working draft (Cancel does not undo an import); the steps only reference assets by their ID.
internal sealed partial class ConverterSettingsPanel
{
    private readonly Button _addOverlay = StepButton("AddOverlayStep", "+ Vložit grafiku", "Přidat vložení grafiky z knihovny za vybraný krok");
    private readonly Button _openLibrary = StepButton("OpenAssetLibrary", "Knihovna grafiky…", "Otevřít knihovnu grafických podkladů Prismu");
    private readonly ComboBox _overlayAsset = Choice("OverlayAsset", "(knihovna je prázdná)");
    private readonly Label _overlayAssetInfo = new ConverterLabel { Name = "OverlayAssetInfo", AutoSize = true, MaximumSize = new(320, 0) };
    private readonly ComboBox _overlaySize = Choice("OverlaySizeMode", "Původní velikost podkladu", "Pixely", "Procenta obrázku", "Procenta podkladu");
    private readonly NumericUpDown _overlayWidth = Number("OverlayWidth", 0, 16_384, 200);
    private readonly NumericUpDown _overlayHeight = Number("OverlayHeight", 0, 16_384, 0);
    private readonly NumericUpDown _overlayPercent = Decimal("OverlayPercent", 0.01m, (decimal)OverlayOperation.MaxPercent, 20);
    private readonly ComboBox _overlayReference = Choice("OverlayReference", "Šířky obrázku", "Výšky obrázku", "Kratší strany obrázku", "Delší strany obrázku");
    private readonly ComboBox _overlayMeasured = Choice("OverlayMeasured", "Šířka grafiky", "Výška grafiky");
    private readonly AnchorPicker _overlayAnchor = new("OverlayAnchor");
    private readonly ComboBox _overlayOffsetUnit = Choice("OverlayOffsetUnit", "Pixely (px)", "Procenta (%)");
    private readonly NumericUpDown _overlayOffsetX = Decimal("OverlayOffsetX", -16_384, 16_384, 0);
    private readonly NumericUpDown _overlayOffsetY = Decimal("OverlayOffsetY", -16_384, 16_384, 0);
    private readonly ComboBox _overlayOffsetReference = Choice("OverlayOffsetReference", "Příslušné strany (X ze šířky, Y z výšky)", "Kratší strany obrázku");
    private readonly NumericUpDown _overlayOpacity = Number("OverlayOpacity", 0, 100, 100);
    private readonly ComboBox _overlayFilter = Choice("OverlayFilter", "Lanczos (výchozí)", "Mitchell", "Bikubický (Catmull-Rom)", "Bilineární", "Nejbližší soused");
    private readonly CheckBox _overlayClip = Check("OverlayClip", "Přesah přes okraj oříznout (jinak se konverze odmítne)");
    private readonly Label _overlayHelp = new ConverterLabel
    {
        Name = "OverlayHelp", AutoSize = true, MaximumSize = new(320, 0),
        Text = "Grafika se vloží v pořadí kroků a zachová svůj poměr stran. Odsazení míří od zvoleného okraje dovnitř obrázku."
    };
    private readonly PrismAssetPanel _library = new();
    private readonly List<Guid> _assetIds = [];
    private PrismAssetLibrary? _assets;
    private TabPage? _libraryPage;

    private Control[] OverlayEditors => [_overlayAsset, _overlaySize, _overlayWidth, _overlayHeight, _overlayPercent, _overlayReference,
        _overlayMeasured, _overlayOffsetUnit, _overlayOffsetX, _overlayOffsetY, _overlayOffsetReference, _overlayOpacity, _overlayFilter, _overlayClip];

    /// <summary>Adds the editor of the graphic step to the editing page, below the IC-C editors.</summary>
    private void AddOverlayFields()
    {
        Field("Grafika z knihovny", _overlayAsset); Add(_overlayAssetInfo);
        Field("Velikost grafiky", _overlaySize);
        Field("Šířka grafiky (px, 0 = podle poměru)", _overlayWidth); Field("Výška grafiky (px, 0 = podle poměru)", _overlayHeight);
        Field("Velikost (%)", _overlayPercent); Field("Procenta z", _overlayReference); Field("Měřený rozměr grafiky", _overlayMeasured);
        Field("Umístění grafiky", _overlayAnchor);
        Field("Jednotky odsazení", _overlayOffsetUnit); Field("Odsazení vodorovně", _overlayOffsetX); Field("Odsazení svisle", _overlayOffsetY);
        Field("Procenta odsazení z", _overlayOffsetReference);
        Field("Krytí (0–100 %)", _overlayOpacity); Field("Algoritmus převzorkování grafiky", _overlayFilter); Add(_overlayClip);
        Add(_overlayHelp);
    }

    /// <summary>The library page: management of the assets, saved immediately.</summary>
    private void AddLibraryPage()
    {
        Group("Grafika");
        _libraryPage = _tabs.TabPages[^1];
        Add(_library);
    }

    private void WireOverlay()
    {
        _overlayAnchor.ValueChanged += (_, _) => EditGeometry();
        _overlayAsset.SelectedIndexChanged += (_, _) => ShowAssetInfo();
        _addOverlay.Click += (_, _) => AddOverlay();
        _openLibrary.Click += (_, _) => OpenLibrary();
        _library.Changed += (_, _) => AssetsChanged();
    }

    /// <summary>Connects the library of the module; the editor lists its assets and the library page manages them.</summary>
    internal void UseAssets(PrismAssetLibrary library)
    {
        _assets = library;
        _library.Attach(library);
        AssetsChanged();
    }

    internal PrismAssetPanel Library => _library;

    internal void OpenLibrary()
    {
        if (_libraryPage is not null) _tabs.SelectedTab = _libraryPage;
        _library.Reload();
    }

    private IReadOnlyList<PrismAsset> _assetList = [];

    /// <summary>The assets read at the last library change; the editor does not read the library on every edit.</summary>
    private IReadOnlyList<PrismAsset> ListAssets() => _assetList;

    private void ReloadAssets()
    {
        if (_assets is null) { _assetList = []; return; }
        try { _assetList = _assets.List(); }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException) { _assetList = []; }
    }

    /// <summary>Fills the asset choice again and shows the selected step; the steps keep their asset IDs.</summary>
    private void AssetsChanged()
    {
        ReloadAssets();
        bool ready = _ready; _ready = false;
        try { FillAssets(SelectedStep is OverlayOperation overlay ? overlay.AssetId : null); }
        finally { _ready = ready; }
        RefreshSteps();
        UpdateSettings();
    }

    private void FillAssets(Guid? selected)
    {
        var assets = ListAssets();
        _assetIds.Clear();
        _overlayAsset.BeginUpdate();
        _overlayAsset.Items.Clear();
        foreach (var asset in assets) { _assetIds.Add(asset.Id); _overlayAsset.Items.Add($"{asset.Name} · {asset.Category}"); }
        // A step whose asset is not in the library keeps its reference and says so.
        if (selected is { } id && !_assetIds.Contains(id)) { _assetIds.Add(id); _overlayAsset.Items.Add("Chybí v knihovně (" + id.ToString()[..8] + "…)"); }
        if (_overlayAsset.Items.Count == 0) _overlayAsset.Items.Add("(knihovna je prázdná)");
        _overlayAsset.EndUpdate();
        int index = selected is { } wanted ? _assetIds.IndexOf(wanted) : -1;
        _overlayAsset.SelectedIndex = Math.Max(0, index);
        ShowAssetInfo();
    }

    private Guid SelectedAssetId => _overlayAsset.SelectedIndex >= 0 && _overlayAsset.SelectedIndex < _assetIds.Count ? _assetIds[_overlayAsset.SelectedIndex] : Guid.Empty;

    private void ShowAssetInfo()
    {
        var id = SelectedAssetId;
        var asset = id == Guid.Empty ? null : ListAssets().FirstOrDefault(a => a.Id == id);
        _overlayAssetInfo.Text = asset is null
            ? id == Guid.Empty ? "Nejdříve importujte grafiku do knihovny." : "Podklad v knihovně není; konverze se nespustí, dokud nevyberete jiný."
            : $"{ImageFormats.Label(asset.Format)} · {asset.Width} × {asset.Height} px · {(asset.HasAlpha ? "s průhledností" : "bez průhlednosti")}";
    }

    private void AddOverlay()
    {
        if (!_ready) return;
        ReloadAssets();
        var assets = ListAssets();
        if (assets.Count == 0)
        {
            OpenLibrary();
            _library.ShowMessage("Knihovna je prázdná. Importujte grafiku (PNG s průhledností, JPEG, WebP…) a pak krok přidejte znovu.");
            return;
        }
        // A common start: a logo in the bottom right corner, a fifth of the shorter side, 3 % from the edges.
        AddStep(new OverlayOperation(Guid.NewGuid(), assets[0].Id)
        {
            SizeMode = OverlaySizeMode.PercentOfImage, Percent = 20, Reference = OverlayReference.ShorterSide,
            Anchor = CropAnchor.BottomRight, OffsetUnit = GeometryUnit.Percent, OffsetX = 3, OffsetY = 3,
            OffsetReference = OverlayOffsetReference.ShorterSide,
        });
    }

    private void ShowOverlay(Action<Control, bool> show)
    {
        bool overlay = SelectedStep is OverlayOperation;
        var mode = (OverlaySizeMode)Math.Max(0, _overlaySize.SelectedIndex);
        bool percentOffset = _overlayOffsetUnit.SelectedIndex == 1;
        show(_overlayAsset, overlay); _overlayAssetInfo.Visible = overlay;
        show(_overlaySize, overlay);
        show(_overlayWidth, overlay && mode == OverlaySizeMode.Pixels); show(_overlayHeight, overlay && mode == OverlaySizeMode.Pixels);
        show(_overlayPercent, overlay && mode is OverlaySizeMode.PercentOfImage or OverlaySizeMode.PercentOfAsset);
        show(_overlayReference, overlay && mode == OverlaySizeMode.PercentOfImage);
        show(_overlayMeasured, overlay && mode == OverlaySizeMode.PercentOfImage);
        _captions[_overlayPercent].Text = mode == OverlaySizeMode.PercentOfAsset ? "Velikost (% původní velikosti podkladu)" : "Velikost (%)";
        show(_overlayAnchor, overlay); show(_overlayOffsetUnit, overlay);
        show(_overlayOffsetX, overlay); show(_overlayOffsetY, overlay);
        show(_overlayOffsetReference, overlay && percentOffset);
        string unit = percentOffset ? " (%)" : " (px)";
        _captions[_overlayOffsetX].Text = "Odsazení vodorovně" + unit; _captions[_overlayOffsetY].Text = "Odsazení svisle" + unit;
        foreach (var control in new[] { _overlayOffsetX, _overlayOffsetY }) control.DecimalPlaces = percentOffset ? 2 : 0;
        show(_overlayOpacity, overlay); show(_overlayFilter, overlay && mode != OverlaySizeMode.Original); show(_overlayClip, overlay);
        _overlayHelp.Visible = overlay;
    }

    private void LoadOverlay(OverlayOperation o)
    {
        _stepEnabled.Checked = o.Enabled;
        FillAssets(o.AssetId);
        _overlaySize.SelectedIndex = (int)o.SizeMode;
        _overlayWidth.Value = Math.Clamp(o.Width ?? 0, 0, 16_384); _overlayHeight.Value = Math.Clamp(o.Height ?? 0, 0, 16_384);
        if (o.SizeMode is OverlaySizeMode.PercentOfImage or OverlaySizeMode.PercentOfAsset) Set(_overlayPercent, o.Percent);
        _overlayReference.SelectedIndex = (int)o.Reference; _overlayMeasured.SelectedIndex = (int)o.Measured;
        _overlayAnchor.Value = o.Anchor;
        _overlayOffsetUnit.SelectedIndex = (int)o.OffsetUnit;
        _overlayOffsetX.DecimalPlaces = _overlayOffsetY.DecimalPlaces = o.OffsetUnit == GeometryUnit.Percent ? 2 : 0;
        Set(_overlayOffsetX, o.OffsetX); Set(_overlayOffsetY, o.OffsetY);
        _overlayOffsetReference.SelectedIndex = (int)o.OffsetReference;
        _overlayOpacity.Value = Math.Clamp(o.Opacity, 0, 100);
        _overlayFilter.SelectedIndex = (int)o.Filter;
        _overlayClip.Checked = o.Overflow == OverlayOverflow.Clip;
    }

    /// <summary>The selected graphic step with the values of its editor: only the fields of the chosen mode are set.</summary>
    private OverlayOperation ReadOverlay(OverlayOperation o)
    {
        var mode = (OverlaySizeMode)Math.Max(0, _overlaySize.SelectedIndex);
        bool pixels = mode == OverlaySizeMode.Pixels, percent = mode is OverlaySizeMode.PercentOfImage or OverlaySizeMode.PercentOfAsset;
        bool ofImage = mode == OverlaySizeMode.PercentOfImage, percentOffset = _overlayOffsetUnit.SelectedIndex == 1;
        var asset = SelectedAssetId;
        return new OverlayOperation(o.Id, asset == Guid.Empty ? o.AssetId : asset, _stepEnabled.Checked)
        {
            SizeMode = mode,
            Width = pixels && _overlayWidth.Value > 0 ? (int)_overlayWidth.Value : null,
            Height = pixels && _overlayHeight.Value > 0 ? (int)_overlayHeight.Value : null,
            Percent = percent ? (double)_overlayPercent.Value : 0,
            Reference = ofImage ? (OverlayReference)Math.Max(0, _overlayReference.SelectedIndex) : OverlayReference.ImageWidth,
            Measured = ofImage ? (OverlayDimension)Math.Max(0, _overlayMeasured.SelectedIndex) : OverlayDimension.Width,
            Anchor = _overlayAnchor.Value,
            OffsetUnit = percentOffset ? GeometryUnit.Percent : GeometryUnit.Pixels,
            OffsetX = Value(_overlayOffsetX, !percentOffset), OffsetY = Value(_overlayOffsetY, !percentOffset),
            OffsetReference = percentOffset ? (OverlayOffsetReference)Math.Max(0, _overlayOffsetReference.SelectedIndex) : OverlayOffsetReference.MatchingSide,
            Opacity = (int)_overlayOpacity.Value,
            Filter = (ResampleFilter)Math.Max(0, _overlayFilter.SelectedIndex),
            Overflow = _overlayClip.Checked ? OverlayOverflow.Clip : OverlayOverflow.Reject,
        };
    }

    /// <summary>Name of the asset of a step for the step list; the ID when it is not in the library.</summary>
    private string AssetName(Guid id)
    {
        var asset = ListAssets().FirstOrDefault(a => a.Id == id);
        return asset?.Name ?? "chybějící podklad";
    }

    private static readonly CultureInfo PanelCulture = CultureInfo.GetCultureInfo("cs-CZ");
    private string OverlayText(OverlayOperation overlay)
    {
        string text = GeometryText.Overlay(overlay, AssetName(overlay.AssetId));
        return char.ToUpper(text[0], PanelCulture) + text[1..];
    }
}
