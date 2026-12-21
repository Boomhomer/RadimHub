using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// AR-06B map layer integration for <see cref="ArchivistWorkspace"/>:
/// Mapa page (P-33), view heading cone (P-34), GPS location picker (P-35) and view heading editor (P-36).
/// Reuses <see cref="ThumbnailManager"/> from AR-06A without creating a second image cache.
/// </summary>
internal sealed partial class ArchivistWorkspace
{
    private readonly ModuleNavigationItem _mapItem = new("Mapa", "\uE826") { Name = "ArchivistNavMap" };
    private readonly FluentButton _editGeo = new() { Name = "ArchivistEditGeo", Text = "Poloha…", AccessibleName = "Upravit GPS polohu a směr pohledu", Size = new(86, 34), Visible = false };
    private MapView _mapView = null!;
    private IMapTileProvider _tileProvider = null!;
    private bool _ownsTileProvider;
    private string? _lastMapCatalog;

    internal MapView MapPage => _mapView;
    internal IMapTileProvider TileProvider => _tileProvider;

    /// <summary>Replaces the map tile provider (used by offline and synthetic-tile UI tests).</summary>
    internal void SetTileProvider(IMapTileProvider provider, bool takeOwnership = false)
    {
        if (_ownsTileProvider && _tileProvider is IDisposable old) old.Dispose();
        _tileProvider = provider;
        _ownsTileProvider = takeOwnership;
        _mapView.SetTileProvider(provider);
    }

    private void BuildMapLayer()
    {
        string moduleDir = _store.ModuleDirectory;
        _tileProvider = new OsmMapTileService(moduleDir);
        _ownsTileProvider = true;

        _mapView = new MapView(_tileProvider) { Visible = false };
        if (_thumbs != null) _mapView.AttachThumbnails(_thumbs);

        _mapItem.Click += (_, _) => _ = NavigateGuarded(Place.Map);
        _mapView.OpenRecordRequested += id => _ = OpenRecordFromMapAsync(id);
        _mapView.OpenImageRequested += id => OpenImageViewer(id);
        _mapView.EditGeoRequested += id => _ = EditGeoForRecordAsync(id, headingMode: false);

        _editor.LocationPickerAsked += headingMode => OpenLocationPickerForDraft(headingMode);
        _editGeo.Click += (_, _) => { if (ShownEntry is { } entry) _ = EditGeoForRecordAsync(entry.Id, headingMode: false); };
        _tips.SetToolTip(_editGeo, "Upravit GPS souřadnice a směr pohledu záznamu");
    }

    private void ShowMap()
    {
        if (_catalog == null || _index == null) return;
        bool fit = !string.Equals(_lastMapCatalog, _catalog.Name, StringComparison.Ordinal);
        _lastMapCatalog = _catalog.Name;
        _mapView.ShowCatalog(_index, _selection.Results, _catalog.Name, _store.MediaFolder(_catalog.Name), fit);
    }

    private void LeaveMap() => _mapView.CancelPendingWork();

    private void ThemeMapLayer()
    {
        _mapItem.ApplyTheme(ArchivistModule.Id, _look.Dark);
        _mapView.ApplyTheme(_look);
        _look.Apply(_editGeo, _look.Tokens.Canvas);
    }

    private void CloseMapLayer()
    {
        _mapView.CancelPendingWork();
        if (_ownsTileProvider && _tileProvider is IDisposable disposable) disposable.Dispose();
        _ownsTileProvider = false;
    }

    private async Task OpenRecordFromMapAsync(string recordId)
    {
        if (_catalog == null || _index == null || Blocked || !await LeaveDraft()) return;
        if (_index.Search.Find(recordId) == null) return;
        LeaveMap();
        _place = Place.Catalog;
        if (_selection.IndexOf(recordId) >= 0)
        {
            _aside = null;
            _selection.Pick(recordId, toggle: false, range: false);
            _gallery.SelectionMoved();
        }
        else
        {
            _aside = recordId;
        }
        _anchor = _gallery.CaptureAnchor();
        _origin = _selection.Current;
        _paneOpen = true;
        ShowDetail();
        ShowState();
        _back.Focus();
    }

    internal async Task<bool> EditGeoForRecordAsync(string recordId, bool headingMode)
    {
        if (await Ready() is not { } open || _index?.Search.Find(recordId) is not { } entry) return false;
        var item = entry.Item;
        var check = RecordDraft.Edit(item);
        if (!check.CanEditLocation && !check.CanEditHeading)
        {
            ShowNotice("Uložená poloha i směr pohledu mají neobvyklou podobu a nelze je zde bezpečně upravit.", error: false);
            return false;
        }
        using var dialog = new LocationPickerDialog(
            _look, _tileProvider, CatalogText.Title(item),
            item.Position?.Latitude, item.Position?.Longitude, item.ViewHeading, item.ViewFov, item.ViewRange,
            startInHeadingMode: headingMode,
            canEditLocation: check.CanEditLocation,
            canEditHeading: check.CanEditHeading);
        if (Ask(dialog) != DialogResult.OK || dialog.Result is not { AnyChanged: true } edit) return false;
        return await Change(open, "Uložení polohy", "Ukládám polohu záznamu", "poloha uložena",
            c => c.SetLocationAndHeading(recordId, edit, DateTimeOffset.UtcNow));
    }

    internal void OpenLocationPickerForDraft(bool headingMode)
    {
        if (!_editing || Blocked || _editor.Draft is not { } draft || (!draft.CanEditLocation && !draft.CanEditHeading)) return;
        string title = draft.Text("title") is { Length: > 0 } t ? t : (draft.IsNew ? "Nový záznam" : draft.Id ?? "Záznam");
        using var dialog = new LocationPickerDialog(
            _look, _tileProvider, title,
            draft.Latitude, draft.Longitude, draft.ViewHeading, draft.ViewFov, draft.ViewRange,
            startInHeadingMode: headingMode,
            canEditLocation: draft.CanEditLocation,
            canEditHeading: draft.CanEditHeading);
        if (Ask(dialog) != DialogResult.OK || dialog.Result is not { AnyChanged: true } edit) return;
        draft.ApplyGeo(edit);
        _editor.RefreshGeo();
    }
}
