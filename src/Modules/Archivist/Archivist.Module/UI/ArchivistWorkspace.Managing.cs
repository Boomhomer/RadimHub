using System.ComponentModel;
using System.Diagnostics;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// Collections, tags, places, the Wishlist and everything that is done with the selected records at once. Every change is
/// first shown with its impact and then written as one commit; before it an unfinished draft has to be decided.
/// </summary>
internal sealed partial class ArchivistWorkspace
{
    internal enum Place { Catalog, Map, Collections, Tags, Places, Labels, Stats, Diagnostics, Settings }

    private const int MostPlaceBytes = 16 << 20;
    private readonly ModuleNavigationItem _collectionsItem = new("Kolekce", "\uE8B7") { Name = "ArchivistNavCollections" };
    private readonly ModuleNavigationItem _wishlistItem = new("Hledám", "\uEB51") { Name = "ArchivistNavWishlist" };
    private readonly ModuleNavigationItem _tagsItem = new("Štítky", "\uE8EC") { Name = "ArchivistNavTags" };
    private readonly ModuleNavigationItem _placesItem = new("Místa", "\uE707") { Name = "ArchivistNavPlaces" };
    private readonly ModuleNavigationItem _statsItem = new("Statistiky", "\uE9D2") { Name = "ArchivistNavStats" };
    private readonly ManagerView _collections = new("ArchivistCollections", "Kolekce", "Hledat kolekci, popis, kód…");
    private readonly ManagerView _tagPage = new("ArchivistTagPage", "Štítky", "Hledat štítek…");
    private readonly ManagerView _placePage = new("ArchivistPlaces", "Slovník míst", "Hledat místo…");
    private readonly StatsView _statsView = new() { Visible = false };
    private readonly FluentButton _batch = new() { Name = "ArchivistBatch", Text = "Hromadně ▾", AccessibleName = "Hromadné akce s vybranými záznamy", Size = new(112, 30), Margin = new(2) };
    private readonly FluentButton _selectPage = new() { Name = "ArchivistSelectPage", Text = "Vybrat stránku", Size = new(118, 30), Margin = new(2) };
    private readonly FluentButton _acquired = new() { Name = "ArchivistAcquired", Text = "Získáno", Size = new(84, 34) };
    private readonly FluentButton _source = new() { Name = "ArchivistSource", Text = "Otevřít zdroj", Size = new(112, 34) };
    private FluentButton _tagOrder = null!, _placeWarnings = null!, _placeFile = null!;
    private FluentComboBox _placeCountryFilter = null!;
    private string? _placeCountryCode; // null = all, "" = without country, ISO-2 = specific country
    private bool _fillingPlaceFilter;
    private Place _place;
    private bool _tagsByCount, _warningsOnly;

    internal Place Shown => _place;
    internal ManagerView CollectionPage => _collections;
    internal ManagerView TagPage => _tagPage;
    internal ManagerView PlacePage => _placePage;
    internal StatsView StatsPage => _statsView;
    private ManagerView? Manager => ManagerOf(_place);
    private ManagerView? ManagerOf(Place place) => place switch { Place.Collections => _collections, Place.Tags => _tagPage, Place.Places => _placePage, _ => null };

    /// <summary>Test seam instead of the browser.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Action<Uri> OpenLink { get; set; } = link => Process.Start(new ProcessStartInfo(link.AbsoluteUri) { UseShellExecute = true })?.Dispose();
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<IWin32Window, Color, Color?> PickColor { get; set; } = (owner, now) =>
    {
        using var dialog = new ColorDialog { Color = now, FullOpen = true };
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.Color : null;
    };

    private void BuildManaging()
    {
        _collectionsItem.Click += (_, _) => _ = NavigateGuarded(Place.Collections);
        _wishlistItem.Click += (_, _) => { if (!Blocked && !_editing) ShowWishlist(); else if (_editing) _ = LeaveForWishlist(); };
        _tagsItem.Click += (_, _) => _ = NavigateGuarded(Place.Tags);
        _placesItem.Click += (_, _) => _ = NavigateGuarded(Place.Places);
        _statsItem.Click += (_, _) => _ = NavigateGuarded(Place.Stats);
        _statsView.DrillDownRequested += apply => _ = DrillDownFromStats(apply);

        _collections.Tool("ArchivistCollectionNew", "Nová kolekce…", 132, () => _ = NewCollection(), primary: true);

        _tagOrder = _tagPage.Tool("ArchivistTagOrder", "Podle počtu", 112, () => { _tagsByCount = !_tagsByCount; ShowManager(); });
        _tagPage.Action("ArchivistTagRename", "Přejmenovat…", 120, t => _ = RenameTag((TagInfo)t), t => ((TagInfo)t).Records > 0);
        _tagPage.Action("ArchivistTagLook", "Vzhled…", 90, t => _ = EditTagStyle((TagInfo)t), t => !((TagInfo)t).Unusual);
        _tagPage.Action("ArchivistTagSearch", "Hledat v katalogu", 138, t => { Navigate(Place.Catalog); Ask(_query.Reset() with { Search = ((TagInfo)t).Name.Trim() }); }, t => ((TagInfo)t).Records > 0);

        _placeCountryFilter = new FluentComboBox { Name = "ArchivistPlaceCountryFilter", AccessibleName = "Filtrovat místa podle země", DropDownStyle = ComboBoxStyle.DropDownList, Width = 172 };
        _placeCountryFilter.SelectedIndexChanged += (_, _) =>
        {
            if (_fillingPlaceFilter) return;
            _placeCountryCode = (_placeCountryFilter.SelectedItem as PlaceCountryFilterItem)?.Code;
            ShowManager();
        };
        _placePage.ListFilter(_placeCountryFilter);
        _placePage.Tool("ArchivistPlaceNew", "Nové místo…", 112, () => _ = EditPlace(null), primary: true);
        _placeWarnings = _placePage.Tool("ArchivistPlaceWarnings", "Upozornění", 128, () => { _warningsOnly = !_warningsOnly; ShowManager(); _placePage.FocusList(); });
        _placeFile = _placePage.Tool("ArchivistPlaceFile", "Soubor ▾", 88, ShowPlaceMenu);
        _placePage.Action("ArchivistPlaceEdit", "Upravit…", 90, p => _ = EditPlace((PlaceEntry)p), p => p is PlaceEntry);
        _placePage.Action("ArchivistPlaceShowRecords", "Zobrazit v galerii", 142, p =>
        {
            var place = (PlaceEntry)p;
            // The same records as the count in the list: the city filter of the gallery, never a full-text search.
            string folded = CatalogSearch.Fold(place.Czech);
            string[] cities = [.. _index!.Search.Entries.Where(e => CatalogSearch.Fold(e.CityLabel) == folded).Select(e => e.CityKey).Distinct(StringComparer.Ordinal)];
            Navigate(Place.Catalog);
            Ask(_query.Reset() with { Cities = cities });
        }, p => p is PlaceEntry pe && _index != null && _index.Search.Entries.Any(e => CatalogSearch.Fold(e.CityLabel) == CatalogSearch.Fold(pe.Czech)));
        _placePage.Action("ArchivistPlaceDelete", "Smazat…", 90, p => _ = DeletePlace((PlaceEntry)p), p => p is PlaceEntry, deletes: true);
        _placePage.Action("ArchivistWarningUnify", "Sjednotit…", 100, w => _ = SettleWarning((PlaceWarning)w, asAliases: false), w => w is PlaceWarning);
        _placePage.Action("ArchivistWarningAlias", "Na aliasy…", 100, w => _ = SettleWarning((PlaceWarning)w, asAliases: true), w => w is PlaceWarning);
        _placePage.Action("ArchivistWarningIgnore", "Ignorovat", 96, w => _ = IgnoreWarning((PlaceWarning)w), w => w is PlaceWarning);

        _batch.Click += (_, _) => OpenMenu(BuildBatchMenu(), _batch, new(0, 0), ToolStripDropDownDirection.AboveRight);
        _selectPage.Click += (_, _) => { _selection.Select(PageIds()); _gallery.Invalidate(); ShowFoot(); };
        _acquired.Click += (_, _) => _ = MarkAcquired();
        _source.Click += (_, _) => { if (SourceOf(ShownEntry?.Item) is { } link) Visit(link); };
        _tips.SetToolTip(_batch, "Upravit vybrané záznamy, přidat je do kolekce nebo mezi hledané");
        _tips.SetToolTip(_selectPage, "Přidat do výběru jen záznamy zobrazené stránky");
        _tips.SetToolTip(_selectAll, "Vybrat všechny záznamy, které odpovídají hledání a filtrům, na všech stránkách (Ctrl+A)");
        _tips.SetToolTip(_acquired, "Odebrat z hledaných. Poznámka a zdroj zůstanou.");
    }

    // ---- Pages ----------------------------------------------------------------------------------------------------------

    internal void Navigate(Place place)
    {
        // The settings belong to the module, so they are there also before the first catalogue; from them leads a way back.
        if (_catalog == null && place != Place.Settings && _place != Place.Settings) return;
        if (_place == Place.Map && place != Place.Map) LeaveMap();
        if (_place == Place.Settings && place != Place.Settings) _settingsPage?.Stop();
        LeaveCollection();
        bool wishlist = place == Place.Catalog && _place == Place.Catalog && _query.Wanted == true;
        _paneOpen = false;
        _aside = _origin = null;
        _place = place;
        ShowManager();
        ShowState();
        if (place == Place.Diagnostics) ShowMedia();
        if (place == Place.Settings) ShowSettings();
        Manager?.FocusList();
        if (wishlist) Ask(_query with { Wanted = null }); // from the Wishlist back to the whole catalogue
    }

    /// <summary>The Wishlist is the gallery of wanted records, so the search, the detail and the bulk changes are the same.</summary>
    private async Task LeaveForWishlist() { if (await LeaveDraft()) ShowWishlist(); }

    internal void ShowWishlist()
    {
        if (_catalog == null) return;
        if (_place != Place.Catalog || _paneOpen || Collection != null) Navigate(Place.Catalog);
        Ask(_query.Reset() with { Wanted = true });
        ShowState();
    }


    /// <summary>Navigates to a page after deciding any unfinished draft.</summary>
    internal async Task<bool> NavigateGuarded(Place place)
    {
        if (_catalog == null && place != Place.Settings || Blocked || !await LeaveDraft()) return false;
        Navigate(place);
        return true;
    }

    /// <summary>Opens the gallery with the explicit filter from a clicked statistic, after deciding any unfinished draft.</summary>
    internal async Task<bool> DrillDownFromStats(Func<CatalogQuery, CatalogQuery> apply)
    {
        if (_catalog == null || Blocked || !await LeaveDraft()) return false;
        var target = apply(_query.Reset());
        _place = Place.Catalog;
        ShowState();
        Ask(target);
        _gallery.Focus();
        return true;
    }

    private void ShowNavigation()
    {
        bool open = _catalog != null, wishlist = _place == Place.Catalog && Collection == null && _query.Wanted == true;
        _catalogItem.IsSelected = !open && _place != Place.Settings || _place == Place.Catalog && !wishlist && Collection == null;
        _mapItem.IsSelected = open && _place == Place.Map;
        _wishlistItem.IsSelected = open && wishlist;
        _collectionsItem.IsSelected = open && (_place == Place.Collections || Collection != null);
        _tagsItem.IsSelected = open && _place == Place.Tags;
        _placesItem.IsSelected = open && _place == Place.Places;
        _printItem.IsSelected = open && _place == Place.Labels;
        _statsItem.IsSelected = open && _place == Place.Stats;
        _diagnosticsItem.IsSelected = open && _place == Place.Diagnostics;
        _settingsItem.IsSelected = _place == Place.Settings;
        // In a low window the items scroll; the chosen one must be seen also when it was not chosen by a click.
        if (_navigation.Controls.OfType<ModuleNavigationItem>().FirstOrDefault(i => i.IsSelected) is { } chosen) _navigation.ScrollControlIntoView(chosen);
    }

    /// <summary>
    /// Gives the shown page the rows of the shown version of the catalogue. The other pages get them when they are opened, so
    /// their descriptions must ask for the current index: a captured one would keep a whole old version of the catalogue alive.
    /// </summary>
    private void ShowManager(string? select = null)
    {
        if (_index is not { } index) return;
        var order = StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("cs-CZ"), ignoreCase: true);
        switch (_place)
        {
            case Place.Collections:
                _collections.Show([.. index.Collections.Select(c => new ManagerRow(c.Id, CatalogText.CollectionTitle(c), CatalogText.CollectionLine(c), c, c.Description))], c => CatalogText.Collection(c, _index!), select);
                break;
            case Place.Tags:
                _tagOrder.Text = _tagsByCount ? "Podle názvu" : "Podle počtu";
                _tagOrder.AccessibleName = _tagsByCount ? "Seřadit podle názvu" : "Seřadit podle počtu záznamů";
                var tags = _tagsByCount ? index.Tags.OrderByDescending(t => t.Records).ThenBy(t => t.Name, order) : index.Tags.OrderBy(t => t.Name, order);
                _tagPage.Show([.. tags.ThenBy(t => t.Name, StringComparer.Ordinal).Select(t => new ManagerRow(t.Name, CatalogText.OneLine(t.Name, 120) is { Length: > 0 } name ? name : "(prázdný text)", t.Records == 0 ? "Jen vzhled" : CatalogText.Records(t.Records), t, "", t.HasStyle && !t.Unusual ? t.Style : null))], t => CatalogText.Tag(t, _index!), select);
                break;
            case Place.Places:
                var warnings = index.PlaceWarnings;
                if (warnings.Count == 0) _warningsOnly = false;
                _placeWarnings.Text = _warningsOnly ? "Všechna místa" : $"Upozornění ({warnings.Count:N0})";
                _placeWarnings.Visible = warnings.Count > 0;
                RefreshPlaceCountryFilter(index);
                var countsByCity = index.Search.Entries.GroupBy(e => CatalogSearch.Fold(e.CityLabel), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
                IEnumerable<PlaceEntry> filteredPlaces = index.Places;
                if (_placeCountryCode == "") filteredPlaces = filteredPlaces.Where(p => p.CountryCode == null);
                else if (_placeCountryCode != null) filteredPlaces = filteredPlaces.Where(p => string.Equals(p.CountryCode, _placeCountryCode, StringComparison.OrdinalIgnoreCase));
                _placePage.Show(_warningsOnly ? [.. warnings.Select(w => new ManagerRow(w.Id, CatalogText.WarningTitle(w), CatalogText.WarningLine(w), w))]
                    : [.. filteredPlaces.OrderBy(p => p.Czech, order).ThenBy(p => p.German, order).ThenBy(p => p.CountryCode ?? "", StringComparer.Ordinal).ThenBy(p => p.Index).Select(p =>
                    {
                        int used = countsByCity.GetValueOrDefault(CatalogSearch.Fold(p.Czech));
                        string cc = p.CountryCode != null ? $" [{p.CountryCode}]" : "";
                        string sub = string.Join(" · ", new[]
                        {
                            CatalogText.OneLine(p.German, 100),
                            p.Aliases.Count > 0 ? CatalogText.OneLine(string.Join(", ", p.Aliases), 80) : "",
                            used > 0 ? CatalogText.Records(used) : ""
                        }.Where(s => s.Length > 0));
                        return new ManagerRow(p.Id + "|" + p.Czech + "|" + p.German + "|" + (p.CountryCode ?? ""), CatalogText.OneLine(p.Czech, 110) + cc, sub, p);
                    })], p => CatalogText.PlaceEntry(p, _index!), select);
                break;
            case Place.Map:
                ShowMap();
                break;
            case Place.Labels:
                ShowPrintPage();
                break;
            case Place.Stats:
                _statsView.Show(index.Stats);
                break;
        }
    }

    // ---- One way to write -----------------------------------------------------------------------------------------------

    /// <summary>The catalogue to work with, or null when something else is in the way. An unfinished draft is decided first.</summary>
    private async Task<OpenCatalog?> Ready() => !Blocked && _catalog != null && await LeaveDraft() && !Blocked ? _catalog : null;

    private bool Confirm(string title, string heading, IReadOnlyList<string> facts, string muted, string ok, bool destructive)
    {
        using var dialog = new ConfirmDialog(_look, title, heading, facts, muted, ok, destructive);
        return Ask(dialog) == DialogResult.OK;
    }

    /// <summary>Writes one change as one commit and shows the new version. The selection keeps every record that is still in the result.</summary>
    /// <param name="query">A change of the shown question that belongs to the result, such as a deleted collection.</param>
    private async Task<bool> Change(OpenCatalog open, string task, string text, string last, Action<NativeCatalog> change, Func<string?>? select = null, Func<CatalogQuery, CatalogQuery>? query = null)
    {
        var before = _query;
        var asked = query?.Invoke(before) ?? before;
        return await Run(task, text, (token, _) => PrepareWritten(_store.Commit(open, change, token), asked), done =>
        {
            _last = last;
            _query = ReferenceEquals(_query, before) ? asked : query?.Invoke(_query) ?? _query;
            ShowCatalog(done);
            if (select != null) ShowManager(select());
        });
    }

    // ---- Collections ----------------------------------------------------------------------------------------------------

    internal async Task NewCollection()
    {
        if (await Ready() is not { } open) return;
        using var dialog = new CollectionDialog(_look, null);
        if (Ask(dialog) != DialogResult.OK) return;
        string id = "", name = dialog.CollectionName, description = dialog.Description;
        await Change(open, "Založení kolekce", "Ukládám kolekci", "nová kolekce uložena", c => id = c.AddCollection(name, description, DateTimeOffset.UtcNow), () => id);
    }

    private async Task EditCollection(CollectionInfo collection)
    {
        if (await Ready() is not { } open) return;
        using var dialog = new CollectionDialog(_look, collection);
        if (Ask(dialog) != DialogResult.OK) return;
        string name = dialog.CollectionName, description = dialog.Description;
        if (name == collection.Name.Trim() && description.Trim() == collection.Description.Trim()) return;
        await Change(open, "Uložení kolekce", "Ukládám kolekci", "kolekce uložena", c => c.EditCollection(collection.Id, name, description, DateTimeOffset.UtcNow));
    }

    private async Task DeleteCollection(CollectionInfo collection)
    {
        if (await Ready() is not { } open) return;
        int undecided = collection.Undecided + (collection.CoverUndecided ? 1 : 0);
        string[] facts =
        [
            collection.Members.Count == 0 ? "Kolekce je prázdná." : $"Členství v ní ztratí {CatalogText.Records(collection.Members.Count)}. Samotné záznamy zůstanou v katalogu.",
            .. undecided > 0 ? [$"Uzavře se {CatalogText.Count(undecided, "nerozhodnutá vazba", "nerozhodnuté vazby", "nerozhodnutých vazeb")} z importu. Původní hodnoty zůstanou v evidenci importu."] : Array.Empty<string>()
        ];
        if (!Confirm("Smazat kolekci", $"{CatalogText.CollectionTitle(collection)}\nKód {CatalogText.OneLine(collection.Code, 30)}", facts, "Záznamy, soubory obrázků ani uložený zdroj importu se nemažou. Smazání kolekce nejde vzít zpět.", "Smazat kolekci", destructive: true)) return;
        await Change(open, "Smazání kolekce", "Mažu kolekci", "kolekce smazána", c => c.DeleteCollection(collection.Id), query: q => q.Without("collection", collection.Id));
    }

    // ---- The selected records ---------------------------------------------------------------------------------------------

    private IEnumerable<string> PageIds() => _selection.Results.Skip(_gallery.Page * GalleryView.PageSize).Take(GalleryView.PageSize).Select(e => e.Id);

    /// <summary>Exactly what the operation will work with: the selected records, never the page or the whole result by itself.</summary>
    private string Scope()
    {
        int elsewhere = _selection.Count - PageIds().Count(_selection.Contains);
        return $"Vybráno: {_selection.Count:N0}" + (elsewhere > 0 ? $", z toho mimo tuto stránku {elsewhere:N0}" : "");
    }

    internal ModuleMenu BuildBatchMenu()
    {
        bool ready = !Blocked && _selection.Count > 0;
        bool member = ready && _selection.Ids.Any(id => _index!.Search.Find(id)!.Collections.Count > 0);
        var menu = new ModuleMenu(_look);
        menu.Add("ArchivistBatchScope", Scope(), () => { }, enabled: false);
        menu.Items.Add(new ToolStripSeparator());
        menu.Add("ArchivistBatchEdit", "Upravit vybrané…", () => _ = EditSelected(), enabled: ready);
        menu.Add("ArchivistBatchCollect", "Přidat do kolekce…", () => _ = CollectSelected(), enabled: ready);
        menu.Add("ArchivistBatchUncollect", "Odebrat z kolekce…", () => _ = UncollectSelected(), enabled: member);
        menu.Add("ArchivistBatchCover", "Nastavit jako titulní záznam kolekce…", () => _ = CoverSelected(), enabled: member && _selection.Count == 1);
        menu.Items.Add(new ToolStripSeparator());
        menu.Add("ArchivistBatchWant", "Přidat mezi hledané…", () => _ = WantSelected(true), enabled: ready);
        menu.Add("ArchivistBatchAcquire", "Označit jako získané…", () => _ = WantSelected(false), enabled: ready);
        menu.Items.Add(new ToolStripSeparator());
        menu.Add("ArchivistBatchRenameImages", "Sjednotit názvy obrázků vybraných (R3)…", () => _ = OpenRenameImagesAsync(RenameScope.SelectedRecords), enabled: ready);
        return menu;
    }

    private IReadOnlyList<CatalogItem> SelectedItems() => [.. _selection.Results.Where(e => _selection.Contains(e.Id)).Select(e => e.Item)];

    internal async Task EditSelected()
    {
        if (await Ready() is not { } open || _selection.Count == 0) return;
        using var dialog = new BulkDialog(_look, Scope() + ". Změní se jen vyplněná pole, prázdná zůstanou beze změny.", SelectedItems());
        if (Ask(dialog) != DialogResult.OK || dialog.Plan is not { } plan) return;
        await ApplyPlan(open, plan, "Hromadná úprava", "Ukládám hromadnou úpravu");
    }

    /// <summary>The whole plan or nothing. What the filters hide afterwards is said, so that nothing seems to be lost.</summary>
    private async Task<bool> ApplyPlan(OpenCatalog open, BulkPlan plan, string task, string text)
    {
        var before = _selection.Ids;
        if (!await Change(open, task, text, $"změněno: {CatalogText.Records(plan.Changed)}", c => c.Apply(plan, DateTimeOffset.UtcNow))) return false;
        int hidden = before.Count(id => _selection.IndexOf(id) < 0);
        ShowNotice($"Uloženo, změněno: {CatalogText.Records(plan.Changed)}." + (hidden > 0 ? $" Hledání nebo filtrům už neodpovídá {CatalogText.Records(hidden)}." : ""), error: false);
        return true;
    }

    private CollectionInfo? PickCollection(string title, string ok, string hint, IReadOnlyList<PickCollectionDialog.Choice> choices, out bool created)
    {
        using var dialog = new PickCollectionDialog(_look, title, hint, choices, ok, Collection?.Id ?? (_query.InCollections is [var only] ? only : null));
        var result = Ask(dialog);
        created = result == DialogResult.OK && dialog.Chosen is { Collection: null };
        return result == DialogResult.OK ? dialog.Chosen?.Collection : null;
    }

    internal async Task CollectSelected()
    {
        if (await Ready() is not { } open || _selection.Count == 0) return;
        var ids = _selection.Ids;
        var choices = _index!.Collections.Select(c =>
        {
            if (c.Fixed) return new PickCollectionDialog.Choice(c, "Neobvyklý seznam, nejde měnit", false);
            var impact = open.Catalog.PreviewMembers(c.Id, ids, add: true);
            return new PickCollectionDialog.Choice(c, Effect(impact, "Přidá", "už obsahuje", "Všechny vybrané už obsahuje"), impact.Changed.Count > 0);
        });
        var chosen = PickCollection("Přidat do kolekce", "Přidat", $"{Scope()}. Do které kolekce?", [.. choices, new(null, $"Založí kolekci a přidá do ní {CatalogText.Records(ids.Count)}", true)], out bool create);
        if (create)
        {
            using var dialog = new CollectionDialog(_look, null);
            if (Ask(dialog) != DialogResult.OK) return;
            string name = dialog.CollectionName, description = dialog.Description;
            // One commit, so there is never a new collection without its records.
            if (await Change(open, "Založení kolekce", "Ukládám kolekci", "nová kolekce uložena", c => c.AddMembers(c.AddCollection(name, description, DateTimeOffset.UtcNow), ids, DateTimeOffset.UtcNow)))
                ShowNotice($"Nová kolekce „{CatalogText.OneLine(name, 60)}“ má {CatalogText.Records(ids.Count)}.", error: false);
            return;
        }
        if (chosen == null) return;
        MembershipImpact? done = null;
        if (await Change(open, "Přidání do kolekce", "Ukládám kolekci", "kolekce uložena", c => done = c.AddMembers(chosen.Id, ids, DateTimeOffset.UtcNow)))
            ShowNotice($"Do kolekce „{CatalogText.CollectionTitle(chosen)}“ přibylo: {CatalogText.Records(done!.Changed.Count)}." + Blocks(done), error: false);
    }

    private static string Effect(MembershipImpact impact, string verb, string same, string none) =>
        impact.Changed.Count == 0 ? impact.Blocked > 0 ? "Brání tomu nerozhodnutá vazba z importu" : none
            : $"{verb} {CatalogText.Records(impact.Changed.Count)}" + (impact.Unchanged > 0 ? $", {same} {impact.Unchanged:N0}" : "") + (impact.Blocked > 0 ? $", nerozhodnuto {impact.Blocked:N0}" : "");
    private static string Blocks(MembershipImpact impact) => impact.Blocked > 0 ? $" Kvůli nerozhodnuté vazbě z importu se nezměnilo: {CatalogText.Records(impact.Blocked)}." : "";

    internal async Task UncollectSelected()
    {
        if (await Ready() is not { } open || _selection.Count == 0) return;
        var ids = _selection.Ids;
        var choices = _index!.Collections.Where(c => !c.Fixed).Select(c => (Collection: c, Impact: open.Catalog.PreviewMembers(c.Id, ids, add: false))).Where(c => c.Impact.Changed.Count > 0).ToArray();
        if (choices.Length == 0) { ShowNotice("Vybrané záznamy nejsou potvrzenými členy žádné kolekce.", error: false); return; }
        var chosen = PickCollection("Odebrat z kolekce", "Pokračovat", $"{Scope()}. Z které kolekce?", [.. choices.Select(c => new PickCollectionDialog.Choice(c.Collection, $"Odebere {CatalogText.Records(c.Impact.Changed.Count)}" + (c.Impact.LosesCover ? ", i titulní" : ""), true))], out _);
        if (chosen == null) return;
        var impact = choices.First(c => c.Collection.Id == chosen.Id).Impact;
        string[] facts = [$"Z kolekce zmizí {CatalogText.Records(impact.Changed.Count)}.", .. impact.LosesCover ? ["Je mezi nimi titulní záznam, kolekce zůstane bez něj."] : Array.Empty<string>()];
        if (!Confirm("Odebrat z kolekce", CatalogText.CollectionTitle(chosen), facts, "Záznamy zůstanou v katalogu i v ostatních kolekcích. Nerozhodnuté vazby z importu se nezmění.", "Odebrat", destructive: true)) return;
        if (await Change(open, "Odebrání z kolekce", "Ukládám kolekci", "kolekce uložena", c => c.RemoveMembers(chosen.Id, ids, DateTimeOffset.UtcNow)))
            ShowNotice($"Z kolekce „{CatalogText.CollectionTitle(chosen)}“ odebráno: {CatalogText.Records(impact.Changed.Count)}.", error: false);
    }

    internal async Task CoverSelected()
    {
        if (await Ready() is not { } open || _selection.Ids is not [var id]) return;
        var choices = _index!.Collections.Where(c => c.Members.Contains(id)).Select(c => new PickCollectionDialog.Choice(c, c.CoverUndecided ? "Titulní záznam z importu není rozhodnutý" : c.Cover == id ? "Už je titulní" : c.Cover == null ? "Zatím bez titulního záznamu" : $"Nahradí {CatalogText.OneLine(c.Cover, 40)}", c.Cover != id)).ToArray();
        if (choices.Length == 0) { ShowNotice("Titulní může být jen potvrzený člen kolekce.", error: false); return; }
        var chosen = PickCollection("Titulní záznam", "Nastavit", $"{CatalogText.OneLine(id, 40)} {CatalogText.Title(_index.Search.Find(id)!.Item)}", choices, out _);
        if (chosen == null) return;
        bool decide = chosen.CoverUndecided;
        if (decide && !Confirm("Rozhodnout titulní záznam", CatalogText.CollectionTitle(chosen), ["Titulní záznam této kolekce je z importu nerozhodnutý.", $"Vaše volba konflikt rozhodne: titulní bude {CatalogText.OneLine(id, 40)}."], "Původní hodnota zůstane v evidenci konfliktu.", "Rozhodnout", destructive: false)) return;
        await Change(open, "Titulní záznam", "Ukládám kolekci", "titulní záznam uložen", c => c.SetCover(chosen.Id, id, DateTimeOffset.UtcNow, decide));
    }

    internal async Task WantSelected(bool wanted)
    {
        if (await Ready() is not { } open || _selection.Count == 0) return;
        var plan = BulkPlan.Create(SelectedItems(), new() { Wanted = wanted });
        int same = plan.Selected - plan.Changed - plan.Kept;
        if (plan.Changed == 0) { ShowNotice(wanted ? "Všechny vybrané záznamy už mezi hledanými jsou." : "Žádný z vybraných záznamů mezi hledanými není.", error: false); return; }
        string[] facts = [$"{(wanted ? "Na seznam hledaných přibude" : "Ze seznamu hledaných zmizí")} {CatalogText.Records(plan.Changed)}.", .. same > 0 ? [$"{(wanted ? "Už v něm je" : "Není v něm")} {CatalogText.Records(same)}, beze změny."] : Array.Empty<string>(),
            .. plan.Kept > 0 ? [$"{CatalogText.Records(plan.Kept)} má příznak v neobvyklé podobě, zůstane beze změny."] : Array.Empty<string>()];
        if (Confirm(wanted ? "Přidat mezi hledané" : "Označit jako získané", Scope(), facts, "Poznámka a zdroj hledaného exempláře zůstanou, ostatní údaje se nemění.", wanted ? "Přidat" : "Označit", destructive: false))
            await ApplyPlan(open, plan, "Hledám", "Ukládám seznam hledaných");
    }

    internal async Task MarkAcquired()
    {
        if (ShownEntry is not { } shown || await Ready() is not { } open || _index!.Search.Find(shown.Id) is not { } entry) return;
        var plan = BulkPlan.Create([entry.Item], new() { Wanted = false });
        if (plan.Changed > 0 && await Change(open, "Hledám", "Ukládám seznam hledaných", $"získáno, ID {CatalogText.OneLine(entry.Id, 60)}", c => c.Apply(plan, DateTimeOffset.UtcNow)))
            ShowNotice($"{CatalogText.Title(entry.Item)} už není mezi hledanými. Poznámka a zdroj zůstaly v záznamu.", error: false);
    }

    /// <summary>The stored source of a wanted record, only when it is a web page. Nothing else is ever opened.</summary>
    internal static Uri? SourceOf(CatalogItem? item) => item != null && Uri.TryCreate(item.Text("wishlistSourceUrl").Trim(), UriKind.Absolute, out var link) && (link.Scheme == Uri.UriSchemeHttp || link.Scheme == Uri.UriSchemeHttps) ? link : null;

    private void Visit(Uri link)
    {
        try { OpenLink(link); }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException) { ShowNotice("Odkaz se nepodařilo otevřít v prohlížeči."); }
    }

    private void ShowWishlistCommands()
    {
        _acquired.Visible = ShownEntry?.Item.IsWishlist == true;
        _source.Visible = SourceOf(ShownEntry?.Item) != null;
        BarOrder.Keep(_paneTools, _back, _earlier, _later, _edit, _more, _delete, _editGeo, _viewImage, _imageActions, _printRecord, _acquired, _source);
    }

    // ---- Tags -------------------------------------------------------------------------------------------------------------

    private async Task RenameTag(TagInfo tag)
    {
        if (await Ready() is not { } open) return;
        using var dialog = new RenameTagDialog(_look, tag.Name, name => open.Catalog.PreviewRename(tag.Name, name));
        if (Ask(dialog) != DialogResult.OK) return;
        string name = dialog.NewName;
        TagImpact? done = null;
        if (await Change(open, "Přejmenování štítku", "Ukládám štítky", "štítek přejmenován", c => done = c.RenameTag(tag.Name, name, DateTimeOffset.UtcNow), () => name))
            ShowNotice($"Štítek „{CatalogText.OneLine(name, 60)}“: změněno {CatalogText.Records(done!.Records)}." + (done.Kept > 0 ? $" Beze změny zůstalo {CatalogText.Records(done.Kept)} se štítky uloženými postaru." : ""), error: false);
    }

    private async Task EditTagStyle(TagInfo tag)
    {
        if (await Ready() is not { } open) return;
        using var dialog = new TagStyleDialog(_look, tag, PickColor);
        var answer = Ask(dialog);
        if (answer is not (DialogResult.OK or DialogResult.No) || answer == DialogResult.OK && dialog.Style == tag.Style) return;
        var style = answer == DialogResult.OK ? dialog.Style : null;
        await Change(open, "Vzhled štítku", "Ukládám vzhled štítku", "vzhled štítku uložen", c => c.SetTagStyle(tag.Name, style));
    }

    // ---- Places -----------------------------------------------------------------------------------------------------------

    private void ShowPlaceMenu()
    {
        var menu = new ModuleMenu(_look);
        menu.Add("ArchivistPlaceImport", "Importovat slovník…", () => _ = ImportPlaces(), enabled: !Blocked);
        menu.Add("ArchivistPlaceExport", "Exportovat slovník…", () => _ = ExportPlaces(), enabled: !Blocked && _index!.Places.Count > 0);
        OpenMenu(menu, _placeFile, new(_placeFile.Width, _placeFile.Height), ToolStripDropDownDirection.BelowLeft);
    }

    private sealed record PlaceCountryFilterItem(string? Code, string Label) { public override string ToString() => Label; }

    private void RefreshPlaceCountryFilter(CatalogIndex index)
    {
        _fillingPlaceFilter = true;
        try
        {
            _placeCountryFilter.BackColor = _look.Tokens.Raised;
            _placeCountryFilter.ForeColor = _look.Tokens.Text;
            _placeCountryFilter.Accent = _look.Accent;
            _placeCountryFilter.Items.Clear();
            _placeCountryFilter.Items.Add(new PlaceCountryFilterItem(null, $"Všechny země ({index.Places.Count:N0})"));
            int without = index.Places.Count(p => p.CountryCode == null);
            if (without > 0) _placeCountryFilter.Items.Add(new PlaceCountryFilterItem("", $"Bez země ({without:N0})"));
            foreach (var g in index.Places.Where(p => p.CountryCode != null).GroupBy(p => p.CountryCode!, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                var info = CountryCatalog.Find(g.Key);
                string label = info != null ? $"{info.Code} – {info.CzechName} ({g.Count():N0})" : $"{g.Key} ({g.Count():N0})";
                _placeCountryFilter.Items.Add(new PlaceCountryFilterItem(g.Key, label));
            }
            int pick = 0;
            for (int i = 0; i < _placeCountryFilter.Items.Count; i++)
                if (_placeCountryFilter.Items[i] is PlaceCountryFilterItem item && item.Code == _placeCountryCode) { pick = i; break; }
            _placeCountryFilter.SelectedIndex = pick;
            _placeCountryCode = (_placeCountryFilter.SelectedItem as PlaceCountryFilterItem)?.Code;
        }
        finally { _fillingPlaceFilter = false; }
    }

    private async Task EditPlace(PlaceEntry? place)
    {
        if (await Ready() is not { } open) return;
        using var dialog = new PlaceDialog(_look, place, (czech, german, countryCode) => open.Catalog.PlaceProblem(czech, german, place, countryCode));
        if (Ask(dialog) != DialogResult.OK) return;
        var (czech, german, aliases, countryCode) = (dialog.Czech, dialog.German, dialog.Aliases, dialog.CountryCode);
        if (place == null) _warningsOnly = false;
        string? key = null;
        await Change(open, "Slovník míst", "Ukládám slovník míst", "slovník míst uložen", c =>
        {
            if (place == null) c.AddPlace(czech, german, aliases, DateTimeOffset.UtcNow, countryCode); else c.EditPlace(place, czech, german, aliases, countryCode);
            var saved = place == null ? c.Places[^1] : c.Places.First(p => p.Index == place.Index);
            key = saved.Id + "|" + saved.Czech + "|" + saved.German + "|" + (saved.CountryCode ?? "");
        }, () => key);
    }

    private async Task DeletePlace(PlaceEntry place)
    {
        if (await Ready() is not { } open) return;
        int used = _index!.Search.Entries.Count(e => CatalogSearch.Fold(e.CityLabel) == CatalogSearch.Fold(place.Czech));
        if (Confirm("Smazat místo", $"{CatalogText.OneLine(place.Czech, 80)} – {CatalogText.OneLine(place.German, 80)}", ["Ze slovníku zmizí tato dvojice" + (place.Aliases.Count > 0 ? $" a její další názvy: {CatalogText.OneLine(string.Join(", ", place.Aliases), 200)}." : ".")],
            (used > 0 ? $"Město má {CatalogText.Records(used)}, zůstanou beze změny. " : "") + "Smazání nejde vzít zpět.", "Smazat místo", destructive: true))
            await Change(open, "Slovník míst", "Ukládám slovník míst", "místo smazáno", c => c.DeletePlace(place));
    }

    private async Task SettleWarning(PlaceWarning warning, bool asAliases)
    {
        if (await Ready() is not { } open) return;
        string kept = CatalogText.OneLine(warning.ValueOf(warning.Kept), 80), others = CatalogText.OneLine(string.Join(", ", warning.Others.Select(warning.ValueOf).Distinct()), 200);
        string[] facts = asAliases ? [$"Zůstane položka „{kept}“.", $"Jako její další názvy se uloží: {others}.", $"Ze slovníku zmizí {CatalogText.Count(warning.Others.Count, "položka", "položky", "položek")}, jejich další názvy se převezmou."]
            : [$"Název „{kept}“ nahradí: {others}.", "Položky, které tím budou shodné, se spojí do jedné i s dalšími názvy."];
        if (Confirm(asAliases ? "Převést na aliasy" : "Sjednotit názvy", CatalogText.WarningTitle(warning), facts, "Mění se jen slovník míst, záznamy zůstanou beze změny. Úpravu nejde vzít zpět.", asAliases ? "Převést" : "Sjednotit", destructive: true))
            await Change(open, "Slovník míst", "Ukládám slovník míst", "slovník míst uložen", c => c.SettlePlaceWarning(warning, asAliases));
    }

    private async Task IgnoreWarning(PlaceWarning warning)
    {
        if (await Ready() is { } open) await Change(open, "Slovník míst", "Ukládám slovník míst", "upozornění se už neukáže", c => c.IgnorePlaceWarning(warning.Id));
    }

    internal async Task ImportPlaces()
    {
        if (await Ready() is not { } open) return;
        string? file;
        _dialog = true;
        try { file = (PickFile ?? AskPlaces)(this); } finally { _dialog = false; }
        if (file == null) return;
        PlaceImport? import = null;
        if (!await Run("Čtení slovníku míst", "Čtu slovník míst", (_, _) =>
        {
            if (new FileInfo(file) is { Exists: true, Length: > MostPlaceBytes }) throw new MigrationException("notPlaces", "Soubor je na slovník míst příliš velký.");
            return open.Catalog.PreviewPlaces(CatalogFolder.ReadSource(file));
        }, done => import = done) || import == null || _catalog != open) return;
        if (import.IsEmpty) { ShowNotice("Slovník v souboru nepřidává nic nového." + (import.Skipped > 0 ? $" Přeskočeno položek bez obou názvů: {import.Skipped}." : ""), error: false); return; }
        string[] facts = [$"Přibude {CatalogText.Count(import.Add, "místo", "místa", "míst")}, další názvy dostane {CatalogText.Count(import.Extend, "stávající položka", "stávající položky", "stávajících položek")}.",
            .. import.Ignored > 0 ? [$"Převezme se {CatalogText.Count(import.Ignored, "ignorované upozornění", "ignorovaná upozornění", "ignorovaných upozornění")}."] : Array.Empty<string>(),
            .. import.Skipped > 0 ? [$"Přeskočí se {CatalogText.Count(import.Skipped, "položka", "položky", "položek")} bez obou názvů."] : Array.Empty<string>()];
        if (Confirm("Importovat slovník míst", CatalogText.OneLine(Path.GetFileName(file), 100), facts, "Stávající položky se nemažou a záznamy se nemění.", "Importovat", destructive: false))
            await Change(open, "Import slovníku míst", "Ukládám slovník míst", "slovník míst importován", c => c.ImportPlaces(import, DateTimeOffset.UtcNow));
    }

    internal async Task ExportPlaces()
    {
        if (_catalog is not { } open || Blocked) return;
        string? folder;
        _dialog = true;
        try { folder = (PickFolder ?? AskPlacesFolder)(this); } finally { _dialog = false; }
        if (folder == null) return;
        string target = Path.Combine(folder, "placeDictionary_export.json");
        for (int i = 2; Path.Exists(target); i++) target = Path.Combine(folder, $"placeDictionary_export ({i}).json");
        await Run("Export slovníku míst", "Exportuji slovník míst", (_, _) => { NewFile.Write(target, open.Catalog.ExportPlaces()); return target; }, done => ShowNotice($"Slovník míst je uložený v souboru „{done}“.", error: false));
    }

    private static string? AskPlaces(IWin32Window owner)
    {
        using var dialog = new OpenFileDialog { Title = "Slovník míst", Filter = "Slovník míst JSON (*.json)|*.json|Všechny soubory (*.*)|*.*", CheckFileExists = true, RestoreDirectory = true, AddToRecent = false };
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.FileName : null;
    }

    private static string? AskPlacesFolder(IWin32Window owner)
    {
        using var dialog = new FolderBrowserDialog { Description = "Kam uložit slovník míst?", UseDescriptionForTitle = true, ShowNewFolderButton = true, AddToRecent = false };
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.SelectedPath : null;
    }

    private void ThemeManaging()
    {
        foreach (var item in (ModuleNavigationItem[])[_collectionsItem, _wishlistItem, _tagsItem, _placesItem, _statsItem]) item.ApplyTheme(ArchivistModule.Id, _look.Dark);
        foreach (var page in (ManagerView[])[_collections, _tagPage, _placePage]) page.ApplyTheme(_look);
        _statsView.ApplyTheme(_look);
        foreach (var button in (FluentButton[])[_batch, _selectPage, _acquired, _source]) _look.Apply(button, _look.Tokens.Canvas);
    }
}
