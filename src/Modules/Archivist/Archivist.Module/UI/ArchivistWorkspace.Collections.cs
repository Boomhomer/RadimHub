using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

internal sealed partial class ArchivistWorkspace
{
    private readonly FluentButton _portfolioBack = new() { Name = "PortfolioBack", Text = "‹ Kolekce", Visible = false, Width = 104 };
    private readonly FluentButton _membership = new() { Name = "CollectionMembers", Text = "Členství ▾", Visible = false, Width = 112 };
    private string? _collectionId;
    private CollectionInfo? Collection => _collectionId == null ? null : _index?.Collections.FirstOrDefault(c => c.Id == _collectionId);
    private IReadOnlyList<CatalogEntry> _catalogResults = [];
    private string[] _catalogSelection = [];
    private string? _catalogCurrent;
    private CollectionPortfolio _portfolio = null!;

    private void BuildPortfolio()
    {
        _portfolio = new(ShowCollection, CollectionMenu, Cover);
        _collections.UsePortfolio(_portfolio);
        _thumbs!.Ready += _ => { if (_portfolio.Visible) _portfolio.Invalidate(true); };
        _options.Controls.AddRange([_portfolioBack, _membership]);
        _options.Controls.SetChildIndex(_portfolioBack, 0);
        _options.Controls.SetChildIndex(_membership, 1);
        _portfolioBack.Click += (_, _) => BackToCollections();
        _membership.Click += (_, _) =>
        {
            if (Blocked || Collection is not { } collection) return;
            var menu = new ModuleMenu(_look);
            menu.Add("MembersAdd", "Vybrat v katalogu pro přidání…", () =>
            {
                Navigate(Place.Catalog);
                ShowNotice("Vyberte záznamy a v nabídce Hromadně zvolte Přidat do kolekce.", error: false);
            });
            menu.Add("MembersRemove", "Odebrat vybrané…", () => _ = UncollectSelected(), enabled: _selection.Count > 0);
            menu.Add("MembersCover", "Nastavit titulní záznam…", () => _ = CoverSelected(), enabled: _selection.Count == 1);
            menu.Add("MembersEdit", "Upravit kolekci…", () => _ = EditCollection(collection));
            OpenMenu(menu, _membership, new(0, _membership.Height), ToolStripDropDownDirection.BelowRight);
        };
        _gallery.MemberMenu += (id, point) =>
        {
            if (Blocked || Collection == null) return;
            Pick(id);
            var menu = new ModuleMenu(_look);
            menu.Add("MemberProfile", "Otevřít profil", OpenPane);
            menu.Add("MemberCover", "Nastavit jako titulní záznam…", () => _ = CoverSelected());
            menu.Add("MemberRemove", "Odebrat z kolekce…", () => _ = UncollectSelected());
            OpenMenu(menu, _gallery, point, ToolStripDropDownDirection.BelowRight);
        };
        _gallery.Acquire += id =>
        {
            if (Blocked || _index?.Search.Find(id) is not { Item.IsWishlist: true } entry) return;
            if (!Confirm("Označit jako získané", CatalogText.Title(entry.Item), ["Záznam zmizí z hledaných exemplářů."],
                "Zdroj a poznámka zůstanou v záznamu.", "Získáno", false)) return;
            _selection.Go(id);
            _aside = null;
            _ = MarkAcquired();
        };
    }

    private (Bitmap?, string) Cover(CollectionInfo collection)
    {
        if (collection.CoverUndecided) return (null, "Nerozhodnutý titulní záznam");
        if (collection.Members.Count == 0) return (null, "Prázdná kolekce");
        if (collection.Cover == null) return (null, "Bez titulního snímku");
        if (_catalog == null || _index?.Search.Find(collection.Cover) is not { } entry ||
            RecordImageStrip.ExtractSlots(entry.Item).FirstOrDefault(s => s.Role == "front") is not { } slot)
            return (null, "Titulní snímek není dostupný");
        var (image, status, loading) = _thumbs!.GetOrRequest(_catalog.Name, _galleryFolder,
            slot.RelativePath, slot.EmbeddedDataUrl, 768);
        return (image, loading ? "Načítám…" : "Titulní snímek · " + RecordImageStrip.StatusText(status));
    }

    private void CollectionMenu(CollectionInfo collection, Control card)
    {
        if (Blocked) return;
        OpenMenu(BuildCollectionMenu(collection), card, new(card.Width, card.Height), ToolStripDropDownDirection.BelowLeft);
    }

    internal ModuleMenu BuildCollectionMenu(CollectionInfo collection)
    {
        var menu = new ModuleMenu(_look);
        menu.Add("OpenCollection", "Otevřít kolekci", () => ShowCollection(collection));
        menu.Add("EditCollection", "Upravit…", () => _ = EditCollection(collection));
        menu.Add("DeleteCollection", "Smazat…", () => _ = DeleteCollection(collection));
        return menu;
    }

    internal void ShowCollection(CollectionInfo collection)
    {
        if (Blocked || _place != Place.Collections || _index == null) return;
        _typing.Stop();
        _asking?.Cancel();
        _asking = null;
        _catalogResults = _selection.Results;
        _catalogSelection = [.. _selection.Ids];
        _catalogCurrent = _selection.Current;
        _selection.Reset();
        _collectionId = collection.Id;
        _place = Place.Catalog;
        _showFilters = false;
        ShowResults(_catalogResults, 0);
        ShowState();
        _gallery.Focus();
    }

    private void LeaveCollection()
    {
        if (_collectionId == null) return;
        _collectionId = null;
        _selection.Reset();
        IReadOnlyList<CatalogEntry> results = _index != null ? _index.Search.Run(_query) : _catalogResults;
        string? current = _catalogCurrent != null && results.Any(e => e.Id == _catalogCurrent) ? _catalogCurrent : null;
        ShowResults(results, null, current);
        _selection.Select(_catalogSelection.Where(id => _selection.IndexOf(id) >= 0));
        _catalogResults = [];
        _catalogSelection = [];
        _catalogCurrent = null;
        ShowFoot();
    }

    private void BackToCollections()
    {
        string? id = _collectionId;
        Navigate(Place.Collections);
        _portfolio.Controls.OfType<Button>().FirstOrDefault(b => Equals(b.Tag, id))?.Focus();
    }

    private void ScopeHeader()
    {
        bool detail = Collection != null;
        _portfolioBack.Visible = _membership.Visible = detail;
        if (detail) BarOrder.Keep(_options, _portfolioBack, _membership);
        _search.Visible = _sort.Visible = _filterToggle.Visible = !detail;
        _back.Text = _backLabel = detail ? "‹ Kolekce" : _query.Wanted == true ? "‹ Hledám" : "‹ Katalog";
        ArrangeBar();
        if (Collection is { } c)
        {
            _create.Visible = false;
            _title.Text = $"{CatalogText.CollectionTitle(c)}    ·    {c.Code}    ·    {CatalogText.Records(c.Members.Count)}";
            _state.Text = CatalogText.OneLine(c.Description, 90) + (c.Cover == null ? "" : $"    ·    Titulní záznam {c.Cover}");
            _tips.SetToolTip(_state, c.Description);
        }
        else
        {
            _tips.SetToolTip(_state, null);
            if (_place == Place.Catalog && _query.Wanted == true) _title.Text = "Hledám do sbírky";
            if (_place == Place.Collections) _title.Text = "Kolekce";
            if (_place == Place.Tags) _title.Text = "Štítky";
            if (_place == Place.Places) _title.Text = "Místa";
        }
    }
}
