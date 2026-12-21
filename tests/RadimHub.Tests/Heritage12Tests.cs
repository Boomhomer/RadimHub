using System.Text.Json.Nodes;
using RadimHub.Archivist;
using RadimHub.Controls;
using RadimHub.Modules.Archivist.UI;

internal static partial class ArchivistTests
{
    private static void Heritage12CheckpointA()
    {
        // --- RV-04B: Natural title generator (individual + bulk) & legacy pattern detection ---
        var d1 = RecordDraft.New();
        d1.SetText("city", "Vzorov");
        d1.SetText(RecordSchema.Place + "label", "Náměstí");
        d1.SetText("year", "1912");
        Check(BulkPlan.TitleOf(d1) == "Vzorov – Náměstí (1912)", $"RV-04B postcard title: '{BulkPlan.TitleOf(d1)}'");

        var d2 = RecordDraft.New();
        d2.SetType("letter");
        d2.SetText("city", "Brno");
        d2.SetText("category", "1918–1945");
        Check(BulkPlan.TitleOf(d2) == "Brno – Dopis (1918–1945)", $"RV-04B letter title: '{BulkPlan.TitleOf(d2)}'");

        var d3 = RecordDraft.New();
        Check(BulkPlan.TitleOf(d3) == "", $"RV-04B empty draft must not invent title: '{BulkPlan.TitleOf(d3)}'");

        var d4 = RecordDraft.New();
        d4.SetType("invoice");
        d4.SetText("city", "Praha");
        d4.SetText(RecordSchema.Details + "subject", "Oprava střechy");
        d4.SetText("year", "1931");
        string t4 = BulkPlan.TitleOf(d4, "P000099");
        Check(t4 == "Praha – Oprava střechy (1931)" && !t4.Contains("P000099") && !t4.Contains('_'), $"RV-04B invoice title: '{t4}'");

        Check(BulkPlan.IsLegacyGeneratedTitle("P000001", "P000001_Vzorov_Cesko_1900-1918"), "legacy title detected");
        Check(!BulkPlan.IsLegacyGeneratedTitle("P000001", "Vzorov – Náměstí (1912)"), "natural title not flagged as legacy");
        Check(!BulkPlan.IsLegacyGeneratedTitle("P000001", ""), "empty title not flagged as legacy");

        // --- UI session for RV-04A, RV-04B overwrite confirm, RV-08, RV-10, RV-12 ---
        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        string media = Path.Combine(env.Root, "media");
        session.Import(HeritageFixture(media, 12), "Sbírka");
        var view = session.View;
        view.Store.SetMediaFolder("Sbírka", media);
        view.Thumbnails!.ClearMemory();
        Press(view, "ArchivistDismiss");
        var gallery = view.Gallery;

        // RV-04B in editor: overwrite confirmation (Cancel keeps existing, OK replaces) + works for new records too
        view.Pick("P000001");
        view.StartEdit();
        var titleBox = Find<FluentTextBox>(view.Editor, "ArchivistEdit.title");
        string originalTitle = titleBox.Text;
        view.ShowOverride = _ => DialogResult.Cancel;
        Press(view.Editor, "ArchivistMakeTitle");
        Check(titleBox.Text == originalTitle, "RV-04B: cancelling overwrite keeps existing title");
        view.ShowOverride = _ => DialogResult.OK;
        Press(view.Editor, "ArchivistMakeTitle");
        view.ShowOverride = null;
        Check(titleBox.Text != originalTitle && !titleBox.Text.Contains('_') && !titleBox.Text.Contains("P000001"), $"RV-04B: natural title applied '{titleBox.Text}'");
        view.ShowOverride = _ => DialogResult.No;
        session.Await(view.LeaveDraft());
        view.ShowOverride = null;

        // RV-10: Clear selection button & counter always visible in gallery footer; Esc clears selection in gallery context
        var clearBtn = Find<FluentButton>(view, "ArchivistClearSelection");
        var chosenLbl = Find<Label>(view, "ArchivistSelected");
        view.Pick("P000001");
        view.Pick("P000002", toggle: true);
        Check(clearBtn.Visible && clearBtn.Enabled && chosenLbl.Visible && view.Selection.Count == 2, "RV-10: clear button & counter active with selection");
        Check(Command(session, Keys.Escape), "RV-10: Esc handled in gallery");
        Check(view.Selection.Count == 0 && clearBtn.Visible && !clearBtn.Enabled && chosenLbl.Text == "Vybráno: 0", $"RV-10: Esc cleared selection, clear visible+disabled, text='{chosenLbl.Text}'");

        // RV-08: R3 dialog scope ordering and preselection
        // 1) No selection => Whole catalog first and preselected, with count
        using (var dNoSel = new RenameImagesDialog(new DialogTheme(true), view.Store, view.Catalog!, media, "P000001", [], RenameScope.WholeCatalog))
        {
            var box = Find<FluentComboBox>(dNoSel, "ArchivistRenameScope");
            Check(box.Items.Count == 2 && box.SelectedIndex == 0 && box.SelectedItem!.ToString()!.StartsWith("Celý katalog (12)", StringComparison.Ordinal),
                $"RV-08 no-selection scope: idx={box.SelectedIndex}, item='{box.SelectedItem}'");
        }
        // 2) Active selection => Selected records FIRST and preselected, Whole catalog second with count, Current record third with count
        using (var dSel = new RenameImagesDialog(new DialogTheme(true), view.Store, view.Catalog!, media, "P000001", ["P000001", "P000002"], RenameScope.SelectedRecords))
        {
            var box = Find<FluentComboBox>(dSel, "ArchivistRenameScope");
            Check(box.Items.Count == 3 && box.SelectedIndex == 0
                && box.Items[0]!.ToString()!.StartsWith("Vybrané záznamy (2)", StringComparison.Ordinal)
                && box.Items[1]!.ToString()!.StartsWith("Celý katalog (12)", StringComparison.Ordinal)
                && box.Items[2]!.ToString()!.Contains("P000001", StringComparison.Ordinal),
                $"RV-08 selected scope: [{string.Join(" | ", box.Items.Cast<object>())}] idx={box.SelectedIndex}");
        }
        // 3) From detail => Current record preselected
        using (var dCur = new RenameImagesDialog(new DialogTheme(true), view.Store, view.Catalog!, media, "P000003", ["P000001", "P000002"], RenameScope.CurrentRecord))
        {
            var box = Find<FluentComboBox>(dCur, "ArchivistRenameScope");
            Check(box.SelectedIndex == 2 && box.SelectedItem!.ToString()!.Contains("P000003", StringComparison.Ordinal),
                $"RV-08 current scope: idx={box.SelectedIndex}, item='{box.SelectedItem}'");
        }

        // RV-12: Card click/dblclick interaction (R-12)
        // 1) Checkbox click toggles selection only, does NOT schedule preview or open profile
        var tick = gallery.CardTickRect(0);
        gallery.SimulateMouseDown(new MouseEventArgs(MouseButtons.Left, 1, tick.X + tick.Width / 2, tick.Y + tick.Height / 2, 0));
        Check(!gallery.HasPendingClick && !view.PaneOpen && view.Selection.Contains(gallery[0].Id), "RV-12: checkbox click must not schedule preview or open profile");

        // 2) Flip pill click toggles back/front only, does NOT schedule preview or open profile
        var flip = gallery.CardFlipRect(0);
        gallery.SimulateMouseDown(new MouseEventArgs(MouseButtons.Left, 1, flip.X + flip.Width / 2, flip.Y + flip.Height / 2, 0));
        Check(!gallery.HasPendingClick && !view.PaneOpen && gallery.IsFlipped(gallery[0].Id), "RV-12: flip pill click must not schedule preview or open profile");
        gallery.ToggleFlip(gallery[0].Id); // reset to front

        // 3) Single-click schedules preview timer; double-click cancels timer and opens profile directly (never opens viewer!)
        int viewerOpens = 0;
        view.ShowOverride = form =>
        {
            if (form is ImageViewerForm) { viewerOpens++; return DialogResult.Cancel; }
            return DialogResult.Cancel;
        };
        var card0 = gallery.Shown(0);
        int cx = card0.X + card0.Width / 2, cy = card0.Y + 40;
        gallery.SimulateMouseDown(new MouseEventArgs(MouseButtons.Left, 1, cx, cy, 0));
        Check(gallery.HasPendingClick && !view.PaneOpen && viewerOpens == 0, "RV-12: single click schedules delayed preview");
        gallery.SimulateMouseDown(new MouseEventArgs(MouseButtons.Left, 2, cx, cy, 0));
        session.Settle();
        Check(!gallery.HasPendingClick && view.PaneOpen && viewerOpens == 0, $"RV-12: double click cancels preview and opens profile (viewerOpens={viewerOpens})");
        Press(view, "ArchivistBack");
        session.Settle();

        // 4) Single-click without second click fires ImageViewerForm after system double-click interval
        gallery.SimulateMouseDown(new MouseEventArgs(MouseButtons.Left, 1, cx, cy, 0));
        Check(gallery.HasPendingClick, "RV-12: single click timer armed");
        Pump(() => viewerOpens == 1, "RV-12: single click opens enlarged image preview");
        Check(!view.PaneOpen && viewerOpens == 1, "RV-12: single click opened viewer without opening profile");

        // 5) Context change cancels pending single-click (switching to Collections before timer fires)
        gallery.SimulateMouseDown(new MouseEventArgs(MouseButtons.Left, 1, cx, cy, 0));
        Check(gallery.HasPendingClick, "RV-12: timer armed before context switch");
        view.Navigate(ArchivistWorkspace.Place.Collections);
        session.Settle();
        Check(!gallery.HasPendingClick && viewerOpens == 1, "RV-12: context switch cancels pending preview");
        view.ShowOverride = null;
    }

    private static void Heritage12CheckpointB()
    {
        // --- RV-07B: Offline ISO 3166-1 alpha-2 catalog ---
        Check(CountryCatalog.All.Count == 249, $"RV-07B: expected 249 ISO-2 codes, got {CountryCatalog.All.Count}");
        Check(CountryCatalog.NormalizeCode("cz") == "CZ" && CountryCatalog.NormalizeCode("  DE ") == "DE", "RV-07B normalize valid");
        Check(CountryCatalog.NormalizeCode("XX") == null && CountryCatalog.NormalizeCode("CZE") == null && CountryCatalog.NormalizeCode("") == null, "RV-07B reject invalid");
        Check(CountryCatalog.Find("CZ")?.CzechName == "Česko" && CountryCatalog.Find("DE")?.EnglishName == "Germany", "RV-07B Czech & English names");
        Check(CountryCatalog.Search("rakousko").Any(c => c.Code == "AT") && CountryCatalog.Search("austria").Any(c => c.Code == "AT") && CountryCatalog.Search("AT").First().Code == "AT", "RV-07B search by CZ/EN/ISO-2");

        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        string media = Path.Combine(env.Root, "media");
        session.Import(HeritageFixture(media, 12), "Sbírka");
        var view = session.View;
        view.Store.SetMediaFolder("Sbírka", media);
        Press(view, "ArchivistDismiss");

        // --- RV-07B: Homonymous places in different countries + 1.1.0 compatibility (unknown field preservation) ---
        view.Store.Commit(view.Catalog!, c =>
        {
            c.AddPlace("Frýdlant", "Friedland", ["Frýdlant v Čechách"], DateTimeOffset.UtcNow, "CZ");
            c.AddPlace("Frýdlant", "Friedland", ["Friedland (Mecklenburg)"], DateTimeOffset.UtcNow, "DE");
            c.AddPlace("Neznámé", "Unbekannt", [], DateTimeOffset.UtcNow, null);
        }, default);
        session.Await(view.Reload());
        Check(view.Catalog!.Catalog.Places.Count(p => p.Czech == "Frýdlant") == 2, "RV-07B: homonymous places distinguished by countryCode");

        // Simulate 1.1.0 editing the place (1.1.0 modifies only cz/de/aliases on the JsonObject, preserving countryCode)
        var opened = view.Store.Open("Sbírka");
        var rawItems = opened.Catalog.Catalog["placeDictionary"]!["items"]!.AsArray();
        var czItem = rawItems.OfType<JsonObject>().First(o => o["cz"]?.GetValue<string>() == "Frýdlant" && o["countryCode"]?.GetValue<string>() == "CZ");
        czItem["de"] = "Friedland in Böhmen"; // exact mutation 1.1.0 EditPlace performs
        view.Store.Save(opened);
        var reopened = view.Store.Open("Sbírka");
        var reloadedCz = reopened.Catalog.Places.First(p => p.Czech == "Frýdlant" && p.CountryCode == "CZ");
        Check(reloadedCz.German == "Friedland in Böhmen" && reloadedCz.CountryCode == "CZ", "RV-07B: 1.1.0 write preserves countryCode");
        session.Await(view.Reload());

        // --- RV-07B: Editor auto-fill empty country/germanName + conflict confirmation ---
        view.Pick("P000001");
        view.StartEdit();
        var cityBox = Find<FluentTextBox>(view.Editor, "ArchivistEdit.city");
        var deBox = Find<FluentTextBox>(view.Editor, "ArchivistEdit.germanName");
        var countryBox = Find<FluentTextBox>(view.Editor, "ArchivistEdit.country");
        deBox.Text = "";
        countryBox.Text = "";
        cityBox.Text = "Frýdlant";
        Application.DoEvents();
        var hints = Find<FlowLayoutPanel>(view.Editor, "ArchivistPlaceHints");
        Check(hints.Controls.Count >= 2 && hints.Controls.Cast<Control>().Any(c => c.Text.Contains("(CZ)")) && hints.Controls.Cast<Control>().Any(c => c.Text.Contains("(DE)")),
            $"RV-07B: editor hints distinguish CZ/DE: [{string.Join(" | ", hints.Controls.Cast<Control>().Select(c => c.Text))}]");
        // Click CZ hint when empty => fills germanName and country automatically without confirmation
        int confirmCalls = 0;
        view.ShowOverride = _ => { confirmCalls++; return DialogResult.Cancel; };
        hints.Controls.Cast<FluentButton>().First(b => b.Text.Contains("(CZ)")).PerformClick();
        Application.DoEvents();
        Check(deBox.Text == "Friedland in Böhmen" && countryBox.Text == "Česko" && confirmCalls == 0,
            $"RV-07B: empty fields auto-filled without confirm (de='{deBox.Text}', country='{countryBox.Text}', confirms={confirmCalls})");
        // Now trigger DE hint while fields are non-empty => must ask confirmation; Cancel preserves existing
        cityBox.Text = "Frýd";
        Application.DoEvents();
        hints.Controls.Cast<FluentButton>().First(b => b.Text.Contains("(DE)")).PerformClick();
        Application.DoEvents();
        Check(confirmCalls > 0 && countryBox.Text == "Česko", $"RV-07B: conflict required confirm and Cancel preserved 'Česko', got '{countryBox.Text}'");
        view.ShowOverride = _ => DialogResult.No;
        session.Await(view.LeaveDraft());
        view.ShowOverride = null;

        // --- RV-07A: Places page header "Místa", country filter, record count, filtered gallery jump ---
        view.Navigate(ArchivistWorkspace.Place.Places);
        session.Settle();
        Check(Find<Label>(view, "ArchivistTitle").Text == "Místa", $"RV-07A: page title must be 'Místa', got '{Find<Label>(view, "ArchivistTitle").Text}'");
        var countryFilter = Find<FluentComboBox>(view, "ArchivistPlaceCountryFilter");
        Check(countryFilter.Visible && countryFilter.Items.Count >= 4, $"RV-07A: country filter populated ({countryFilter.Items.Count})");
        // Filter by DE => shows only Frýdlant [DE]
        int deIdx = Enumerable.Range(0, countryFilter.Items.Count).First(i => countryFilter.Items[i]!.ToString()!.StartsWith("DE", StringComparison.Ordinal));
        countryFilter.SelectedIndex = deIdx;
        session.Settle();
        Check(view.PlacePage.Shown.Count() == 1 && view.PlacePage.Shown.First().First.Contains("[DE]"), "RV-07A: country filter DE narrows list");
        countryFilter.SelectedIndex = 0; // All countries
        session.Settle();
        // "Zobrazit v galerii" uses the city filter of the gallery: the same records as the count, no full-text search.
        string city = view.Catalog!.Catalog.Items.Single(i => i.Id == "P000001").Text("city");
        int withCity = view.Catalog.Catalog.Items.Count(i => CatalogSearch.Fold(i.Text("city")) == CatalogSearch.Fold(city));
        view.Store.Commit(view.Catalog, c => c.AddPlace(city, city + " (de)", [], DateTimeOffset.UtcNow, "CZ"), default);
        session.Await(view.Reload());
        view.Navigate(ArchivistWorkspace.Place.Places);
        session.Settle();
        static IEnumerable<Control> Descendants(Control c) => c.Controls.Cast<Control>().SelectMany(x => Descendants(x).Prepend(x));
        var placeList = Descendants(view.PlacePage).OfType<ListBox>().Single();
        placeList.SelectedIndex = view.PlacePage.Shown.Select((r, i) => (r, i)).First(x => x.r.Item is PlaceEntry pe && pe.Czech == city).i;
        session.Settle();
        Press(view, "ArchivistPlaceShowRecords");
        session.Settle();
        Check(view.Shown == ArchivistWorkspace.Place.Catalog && view.Query.Cities.Count > 0 && string.IsNullOrEmpty(view.Query.Search) && view.Selection.Results.Count == withCity && withCity > 0,
            $"RV-07A: show in gallery filters by city ({view.Selection.Results.Count} of {withCity}, search '{view.Query.Search}')");
        view.Ask(view.Query.Reset());
        session.Settle();

        // --- RV-05: Profile hero header, single image (no empty half for missing back), single vertical scroll, Delete available ---
        // Remove back image from P000001 to verify single-side layout uses 1 picture box (not 2)
        view.Store.Commit(view.Catalog!, c =>
        {
            var raw = c.Items.Single(i => i.Id == "P000001").Raw;
            raw.Remove("imageBackRelativePath");
            raw["notes"] = string.Join("\n", Enumerable.Range(1, 20).Select(n => $"Dlouhá poznámka řádek {n} pro ověření jednoho hlavního scrollbaru bez ořezu."));
        }, default);
        session.Await(view.Reload());
        view.Navigate(ArchivistWorkspace.Place.Catalog);
        view.Pick("P000001");
        Key(view.Gallery, Keys.Enter);
        session.Settle();
        var profile = Find<RecordProfile>(view, "RecordProfile");
        // HER-DETAIL: the cards of the stage instead of the picture boxes, the badges of the header, Delete in •••.
        int cards = profile.Stage.Cards.Count(c => c.Visible);
        Check(cards == 1 && profile.Stage.Prompt.Visible && profile.Stage.Prompt.Width < profile.Stage.Cards[0].Width / 2, $"RV-05: missing back must not occupy half the canvas (cards={cards}, prompt={profile.Stage.Prompt.Bounds})");
        Check(profile.Info.Head.AccessibleDescription!.Contains("ID P000001", StringComparison.Ordinal), $"RV-05: the header names the ID, got '{profile.Info.Head.AccessibleDescription}'");
        Check(!All(profile).OfType<ScrollableControl>().Any(c => c != profile.Scroller && c.VerticalScroll.Visible) && !All(profile).OfType<TextBoxBase>().Any(), "RV-05: the profile has the only vertical scroll bar");
        Check(Offers(view, "ProfileDelete"), "RV-05: Delete accessible in the detail");
        Press(view, "ArchivistBack");
        session.Settle();
    }
}
