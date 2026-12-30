using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>AR-07A: the settings of the module, see <see cref="SettingsView"/>.</summary>
internal sealed partial class ArchivistWorkspace
{
    private readonly ModuleNavigationItem _settingsItem = new("Nastavení", "\uE713") { Name = "ArchivistNavSettings" };
    private SettingsView? _settingsPage;

    internal SettingsView SettingsPage => _settingsPage ??= MakeSettingsPage();

    private void BuildSettings()
    {
        _settingsItem.Click += (_, _) => _ = NavigateGuarded(Place.Settings);
    }

    private SettingsView MakeSettingsPage()
    {
        var page = Late(new SettingsView());
        page.Look.Changed += () => { _gallery.Look = (CardLook)page.Look.Selected; Remember(); };
        page.Choose.Click += (_, _) => ChooseMedia();
        page.Resolve.Click += async (_, _) => await ResolveRenamesAsync();
        BuildMediaBackup(page);
        page.ApplyTheme(_look);
        return page;
    }

    private void ThemeSettings()
    {
        _settingsItem.ApplyTheme(ArchivistModule.Id, _look.Dark);
        _settingsPage?.ApplyTheme(_look);
    }

    /// <summary>
    /// The way out of an unfinished rename of images, also when its catalogue cannot be opened: first the recovery of R3, and
    /// only for what it cannot finish the question whether the journal may be set aside. See <see cref="PendingRenames"/>.
    /// </summary>
    internal async Task ResolveRenamesAsync()
    {
        if (Blocked || !await LeaveDraft() || Blocked) return;
        IReadOnlyList<RenameResolution> found = [];
        if (!await Run("Zotavení přejmenování", "Dokončuji přejmenování obrázků", (token, _) => (IReadOnlyList<RenameResolution>)[.. PendingRenames.Find(_store).Select(r => PendingRenames.Resolve(_store, r, token))], done => found = done))
        {
            string? failure = _noticeText.Text;
            if (_place == Place.Settings) ShowSettings();
            ShowNotice(failure);
            return;
        }
        _thumbs?.ClearMemory();
        if (_catalog != null) await Reload(); // the recovery may have saved the names of the files
        var said = new List<string>();
        bool left = false;
        foreach (var one in found)
        {
            if (one.Obstacle == null) { said.Add(one.Message); continue; }
            string name = one.Rename.Catalog is { } known ? $"Katalog „{CatalogText.OneLine(known, 60)}“" : "Neznámý katalog";
            if (one.OnlyJournalLeft) { left = true; said.Add($"{name}: {one.Message}"); continue; } // nothing to decide, only to repeat
            bool agreed = Confirm("Odložit záznam o přejmenování", $"{name}: přejmenování nejde dokončit", [one.Obstacle,
                "Záznam se nesmaže. Přesune se beze změny stranou a Heritage už ho sám nepoužije. Názvy obrázků a vazby pak může být potřeba srovnat ručně, v nabídce Diagnostika a párování obrázků."],
                "Odložte ho, jen když překážku nejde odstranit, například před obnovou poškozeného katalogu ze zálohy. Obrázky ani katalog se teď nezmění.", "Odložit záznam", destructive: true);
            if (agreed && await Run("Odložení záznamu o přejmenování", "Odkládám záznam o přejmenování", (token, _) => PendingRenames.SetAside(_store, one.Rename, token), _ => { }))
                said.Add($"{name}: záznam o přejmenování je odložený vedle katalogů ve složce „{Path.GetFileName(PendingRenames.AsideFolder(_store))}“. Katalogy teď můžete obnovit ze zálohy.");
            else { left = true; said.Add(agreed ? _noticeText.Text : $"{name}: přejmenování zůstalo nedokončené. {one.Obstacle}"); }
        }
        if (IsDisposed) return;
        if (_place == Place.Settings) ShowSettings();
        ShowNotice(said.Count == 0 ? "Žádné nedokončené přejmenování tu už není." : string.Join('\n', said), error: left);
    }

    private void ShowSettings()
    {
        SettingsPage.Look.Select((int)_gallery.Look, false);
        SettingsPage.Show(_store, _catalog?.Name, CheckMedia);
        SettingsPage.ShowMedia(_store);
    }
}
