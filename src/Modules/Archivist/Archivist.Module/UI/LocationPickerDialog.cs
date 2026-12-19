using System.Globalization;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// Native GPS location picker and directional view-cone editor (AR-06B-05 / P-35 &amp; AR-06B-06 / P-36).
/// Tracks per-field edits so confirming without changes produces <see cref="GeoEdit.AnyChanged"/> == false,
/// never invents missing optional FOV/range values, preserves original coordinate precision, and respects
/// unusual stored shapes via <c>canEditLocation</c>/<c>canEditHeading</c>.
/// </summary>
internal sealed class LocationPickerDialog : ArchivistDialog
{
    private readonly MapCanvas _map;
    private readonly FluentButton _modePin = new() { Name = "ArchivistGeoModePin", Text = "Režim: vybrat polohu", Primary = true, Size = new(168, 32) };
    private readonly FluentButton _modeHeading = new() { Name = "ArchivistGeoModeHeading", Text = "Režim: táhnout směr", Size = new(164, 32) };
    private readonly FluentButton _zoomIn = new() { Name = "ArchivistGeoZoomIn", Text = "+", Size = new(34, 32) };
    private readonly FluentButton _zoomOut = new() { Name = "ArchivistGeoZoomOut", Text = "−", Size = new(34, 32) };

    private readonly FluentTextBox _latBox = new() { Name = "ArchivistGeoLat", Width = 132 };
    private readonly FluentTextBox _lonBox = new() { Name = "ArchivistGeoLon", Width = 132 };
    private readonly FluentButton _clearGps = new() { Name = "ArchivistGeoClearGps", Text = "Odebrat GPS", Size = new(112, 32) };

    private readonly FluentTextBox _headBox = new() { Name = "ArchivistGeoHeading", Width = 80 };
    private readonly FluentTextBox _fovBox = new() { Name = "ArchivistGeoFov", Width = 70, PlaceholderText = "60" };
    private readonly FluentTextBox _rangeBox = new() { Name = "ArchivistGeoRange", Width = 80, PlaceholderText = "800" };
    private readonly FluentButton _flip180 = new() { Name = "ArchivistGeoFlip180", Text = "Otočit o 180°", Size = new(118, 32) };
    private readonly FluentButton _clearHead = new() { Name = "ArchivistGeoClearHeading", Text = "Vymazat směr", Size = new(118, 32) };

    private readonly Label _error = new() { Name = "ArchivistGeoError", AutoSize = true, UseMnemonic = false, Visible = false };
    private readonly FluentButton _ok = new() { Name = "ArchivistGeoOk", Text = "Použít", Primary = true, Size = new(96, 34) };
    private readonly FluentButton _cancel = new() { Name = "ArchivistGeoCancel", Text = "Zrušit", Size = new(86, 34), DialogResult = DialogResult.Cancel };

    private readonly double? _origLat, _origLon, _origHeading, _origFov, _origRange;
    private readonly bool _canEditLocation, _canEditHeading;
    private bool _locEdited, _headEdited, _fovEdited, _rangeEdited;
    private bool _syncing;

    public GeoEdit? Result { get; private set; }

    public LocationPickerDialog(
        DialogTheme look,
        IMapTileProvider tiles,
        string title,
        double? lat,
        double? lon,
        double? heading,
        double? fov,
        double? range,
        bool startInHeadingMode = false,
        bool canEditLocation = true,
        bool canEditHeading = true)
        : base("ArchivistLocationPicker", $"Poloha a směr – {title}", look, new(900, 620), sizable: true)
    {
        _origLat = lat;
        _origLon = lon;
        _origHeading = heading;
        _origFov = fov;
        _origRange = range;
        _canEditLocation = canEditLocation;
        _canEditHeading = canEditHeading;

        _map = new MapCanvas(tiles) { Dock = DockStyle.Fill, MinimumSize = new(300, 260) };
        _map.ApplyTheme(look);

        var topTools = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new(0, 0, 0, 6) };
        topTools.Controls.AddRange([_modePin, _modeHeading, _zoomIn, _zoomOut]);

        var gpsRow = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new(0, 8, 0, 4) };
        gpsRow.Controls.AddRange([Lbl("Šířka (lat):"), _latBox, Lbl("Délka (lon):"), _lonBox, _clearGps]);

        var headRow = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new(0, 2, 0, 4) };
        headRow.Controls.AddRange([Lbl("Azimut (°):"), _headBox, Lbl("Úhel (30–120°):"), _fovBox, Lbl("Dosah (0–5000 m):"), _rangeBox, _flip180, _clearHead]);

        var actions = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Anchor = AnchorStyles.Right, WrapContents = false, Margin = new(0, 6, 0, 0) };
        actions.Controls.AddRange([_cancel, _ok]);

        Row(topTools);
        Row(_map, fill: true);
        Row(gpsRow);
        Row(headRow);
        Row(_error);
        Row(actions);

        var t = look.Tokens;
        topTools.BackColor = gpsRow.BackColor = headRow.BackColor = actions.BackColor = t.Canvas;
        _error.ForeColor = t.Error;
        foreach (var box in (FluentTextBox[])[_latBox, _lonBox, _headBox, _fovBox, _rangeBox])
        {
            box.Accent = look.Accent; box.BackColor = t.Raised; box.ForeColor = t.Text;
        }
        _latBox.TextChanged += (_, _) => { if (!_syncing) { _locEdited = true; SyncFromInputs(); } };
        _lonBox.TextChanged += (_, _) => { if (!_syncing) { _locEdited = true; SyncFromInputs(); } };
        _headBox.TextChanged += (_, _) => { if (!_syncing) { _headEdited = true; SyncFromInputs(); } };
        _fovBox.TextChanged += (_, _) => { if (!_syncing) { _fovEdited = true; SyncFromInputs(); } };
        _rangeBox.TextChanged += (_, _) => { if (!_syncing) { _rangeEdited = true; SyncFromInputs(); } };

        _latBox.Enabled = _lonBox.Enabled = _clearGps.Enabled = _modePin.Enabled = canEditLocation;
        _headBox.Enabled = _fovBox.Enabled = _rangeBox.Enabled = _flip180.Enabled = _clearHead.Enabled = _modeHeading.Enabled = canEditHeading;

        foreach (var b in (FluentButton[])[_modePin, _modeHeading, _zoomIn, _zoomOut, _clearGps, _flip180, _clearHead, _ok, _cancel])
            look.Apply(b, t.Canvas);

        _zoomIn.Click += (_, _) => _map.ZoomIn();
        _zoomOut.Click += (_, _) => _map.ZoomOut();
        _modePin.Click += (_, _) => { if (_canEditLocation) SetEditMode(MapInteractionMode.PickLocation); };
        _modeHeading.Click += (_, _) => { if (_canEditHeading) SetEditMode(MapInteractionMode.EditHeading); };
        _clearGps.Click += (_, _) =>
        {
            if (!_canEditLocation) return;
            _syncing = true; _latBox.Text = ""; _lonBox.Text = ""; _syncing = false;
            _locEdited = true;
            SyncFromInputs();
        };
        _clearHead.Click += (_, _) =>
        {
            if (!_canEditHeading) return;
            _syncing = true; _headBox.Text = ""; _fovBox.Text = ""; _rangeBox.Text = ""; _syncing = false;
            _headEdited = _fovEdited = _rangeEdited = true;
            SyncFromInputs();
        };
        _flip180.Click += (_, _) => FlipHeading180();
        _ok.Click += (_, _) => ConfirmAndClose();

        _map.LocationPicked += (la, lo) =>
        {
            if (!_canEditLocation) return;
            _syncing = true;
            _latBox.Text = la.ToString("0.######", CultureInfo.InvariantCulture);
            _lonBox.Text = lo.ToString("0.######", CultureInfo.InvariantCulture);
            _syncing = false;
            _locEdited = true;
            SyncFromInputs();
        };
        _map.HeadingDragged += (h, r) =>
        {
            if (!_canEditHeading) return;
            _syncing = true;
            _headBox.Text = h.ToString("0.#", CultureInfo.InvariantCulture);
            _rangeBox.Text = r.ToString("0", CultureInfo.InvariantCulture);
            _syncing = false;
            _headEdited = true;
            _rangeEdited = true;
            SyncFromInputs();
        };

        // Initialize fields from existing values without rounding precision or inventing missing optional values
        _syncing = true;
        if (lat is { } la0 && lon is { } lo0)
        {
            _latBox.Text = la0.ToString("G15", CultureInfo.InvariantCulture);
            _lonBox.Text = lo0.ToString("G15", CultureInfo.InvariantCulture);
            _map.CenterOn(la0, lo0, 15);
        }
        if (heading is { } h0)
            _headBox.Text = GeoMath.NormalizeHeading(h0).ToString("G15", CultureInfo.InvariantCulture);
        if (fov is { } f0)
            _fovBox.Text = f0.ToString("G15", CultureInfo.InvariantCulture);
        if (range is { } r0)
            _rangeBox.Text = r0.ToString("G15", CultureInfo.InvariantCulture);
        _syncing = false;

        var initialMode = startInHeadingMode && canEditHeading && lat.HasValue && lon.HasValue
            ? MapInteractionMode.EditHeading
            : canEditLocation ? MapInteractionMode.PickLocation : canEditHeading ? MapInteractionMode.EditHeading : MapInteractionMode.Browse;
        SetEditMode(initialMode);
        SyncFromInputs();
        Ready();

        Label Lbl(string text) => new() { Text = text, AutoSize = true, UseMnemonic = false, ForeColor = look.Tokens.Muted, Margin = new(6, 7, 4, 0) };
    }

    internal MapCanvas Map => _map;

    private void SetEditMode(MapInteractionMode mode)
    {
        _map.SetMode(mode);
        _modePin.Primary = mode == MapInteractionMode.PickLocation;
        _modeHeading.Primary = mode == MapInteractionMode.EditHeading;
        Look.Apply(_modePin, Look.Tokens.Canvas);
        Look.Apply(_modeHeading, Look.Tokens.Canvas);
    }

    private void FlipHeading180()
    {
        if (!_canEditHeading) return;
        double cur = GeoMath.TryParseHeading(_headBox.Text, out double h) ? h : 0;
        _syncing = true;
        _headBox.Text = GeoMath.FlipHeading(cur).ToString("0.#", CultureInfo.InvariantCulture);
        _syncing = false;
        _headEdited = true;
        SyncFromInputs();
    }

    private bool TryBuildEdit(out GeoEdit? edit, out string? error)
    {
        edit = null; error = null;

        // 1. Location
        double? lat = _origLat, lon = _origLon;
        bool locChanged = false;
        if (_locEdited && _canEditLocation)
        {
            bool hasLat = !string.IsNullOrWhiteSpace(_latBox.Text);
            bool hasLon = !string.IsNullOrWhiteSpace(_lonBox.Text);
            if (hasLat || hasLon)
            {
                if (!hasLat || !hasLon) { error = "Vyplňte obě souřadnice (šířku i délku), nebo obě vymažte."; return false; }
                if (!GeoMath.TryParseLatitude(_latBox.Text, out double la)) { error = "Zeměpisná šířka musí být číslo v rozsahu -90 až 90."; return false; }
                if (!GeoMath.TryParseLongitude(_lonBox.Text, out double lo)) { error = "Zeměpisná délka musí být číslo v rozsahu -180 až 180."; return false; }
                lat = la; lon = lo;
            }
            else { lat = null; lon = null; }
            locChanged = lat != _origLat || lon != _origLon;
        }

        // 2. Heading / FOV / Range — never invent missing FOV/Range values!
        double? heading = _origHeading, fov = _origFov, range = _origRange;
        bool headChanged = false, fovChanged = false, rangeChanged = false;
        if (_canEditHeading)
        {
            if (_headEdited)
            {
                if (string.IsNullOrWhiteSpace(_headBox.Text)) heading = null;
                else if (!GeoMath.TryParseHeading(_headBox.Text, out double h)) { error = "Azimut musí být číslo v rozsahu 0 až 360°."; return false; }
                else heading = h;
                double? origNorm = _origHeading is { } oh ? GeoMath.NormalizeHeading(oh) : null;
                headChanged = heading != origNorm;
            }

            if (_fovEdited)
            {
                if (string.IsNullOrWhiteSpace(_fovBox.Text)) fov = null;
                else if (!GeoMath.TryParseFov(_fovBox.Text, out double f)) { error = "Úhel záběru musí být 30 až 120°."; return false; }
                else fov = f;
                fovChanged = fov != _origFov;
            }

            if (_rangeEdited)
            {
                if (string.IsNullOrWhiteSpace(_rangeBox.Text)) range = null;
                else if (!GeoMath.TryParseRange(_rangeBox.Text, out double r)) { error = "Dosah směru musí být 0 až 5 000 m."; return false; }
                else range = r;
                rangeChanged = range != _origRange;
            }
        }

        edit = new GeoEdit(lat, lon, heading, fov, range, locChanged, headChanged, fovChanged, rangeChanged);
        return true;
    }

    private void SyncFromInputs()
    {
        if (TryBuildEdit(out var edit, out var err) && edit != null)
        {
            _error.Visible = false;
            _ok.Enabled = true;
            // Use defaults only for visual preview on the map, never persisted unless explicitly set
            _map.SetEditableGeo(
                edit.Latitude, edit.Longitude,
                edit.ViewHeading,
                edit.ViewHeading.HasValue ? (edit.ViewFov ?? GeoMath.DefaultFovDegrees) : null,
                edit.ViewHeading.HasValue ? (edit.ViewRange ?? GeoMath.DefaultRangeMeters) : null);
        }
        else
        {
            _error.Text = err ?? "";
            _error.Visible = true;
            _ok.Enabled = false;
        }
        Look.Apply(_ok, Look.Tokens.Canvas);
    }

    private void ConfirmAndClose()
    {
        if (!TryBuildEdit(out var edit, out _)) return;
        Result = edit;
        DialogResult = DialogResult.OK;
        Close();
    }
}
