using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using RadimHub.Archivist;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.Archivist.UI;

/// <summary>AR-05A-01/02: the gallery, the selection, search and filters, driven through the real controls.</summary>
internal static partial class ArchivistTests
{
    private static readonly string[] SyntheticTypes = ["postcard", "letter", "photograph", "invoice", "correspondenceCard"];

    /// <summary>Synthetic records P000001 to n. City, type, position and the other properties follow from the number.</summary>
    private static string Many(Env env, int count)
    {
        var records = new JsonArray();
        for (int i = 1; i <= count; i++)
            records.Add((JsonNode)new JsonObject
            {
                ["id"] = $"P{i:D6}", ["title"] = $"Záznam číslo {i}", ["city"] = i % 10 == 0 ? "" : $"Město {i % 7}", ["country"] = "Země", ["year"] = $"{1900 + i % 60}", ["documentType"] = SyntheticTypes[i % 5],
                ["tags"] = new JsonArray($"štítek {i % 4}"), ["wishlist"] = i % 50 == 0, ["createdAt"] = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000L + (i * 7919L) % 1_000_000).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture),
                ["location"] = i % 3 == 0 ? new JsonObject { ["latitude"] = 50.0 + i / 1000.0, ["longitude"] = 14.5 } : null, ["viewHeading"] = i % 6 == 0 ? i % 360 : null, ["imageFrontRelativePath"] = i % 2 == 0 ? $"A/{i}.jpg" : ""
            });
        string[] first = [.. Enumerable.Range(1, Math.Min(20, count)).Select(i => $"P{i:D6}")];
        var source = new JsonObject { ["postcards"] = records, ["collections"] = new JsonArray(new JsonObject { ["id"] = "k1", ["name"] = "První dvacítka", ["postcardIds"] = new JsonArray([.. first.Select(f => (JsonNode)f)]) }) };
        string file = Path.Combine(env.Root, $"mnoho-{count}.json");
        File.WriteAllText(file, source.ToJsonString());
        return file;
    }

    private static void Answered(Session session) { Pump(() => !session.View.Searching && !session.View.Busy); Application.DoEvents(); }

    /// <summary>Chooses an item whose text starts so, as a click in the open list would.</summary>
    private static void Filter(Session session, string name, string text)
    {
        var box = Find<FluentComboBox>(session.View, "ArchivistFilter" + name);
        int at = box.Items.Cast<object>().ToList().FindIndex(o => o.ToString()!.StartsWith(text, StringComparison.Ordinal));
        Check(at >= 0, $"{name} does not offer {text}: {string.Join(" | ", box.Items.Cast<object>().Take(8))}");
        box.SelectedIndex = at;
        typeof(ComboBox).GetMethod("OnSelectionChangeCommitted", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(box, [EventArgs.Empty]);
        Application.DoEvents();
        Answered(session);
    }

    private static void Key(Control target, Keys key)
    {
        typeof(Control).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, [new KeyEventArgs(key)]);
        Application.DoEvents();
    }

    private static string Chips(Control view) => string.Join('|', All(view).OfType<ChipBar>().Single().Texts);

    private static void GalleryPages()
    {
        using var env = new Env();
        using var session = new Session(env);
        int fixedControls = All(session.View).Count();
        session.Import(Many(env, 650), "Mnoho");
        var view = session.View;
        var gallery = view.Gallery;
        Check(view.Selection.Results.Count == 650 && gallery.Pages == 3 && gallery.Count == 300 && view.FoundText == "650 záznamů" && Find<Label>(view, "ArchivistPage").Text == "1–300", $"first page {gallery.Count} {view.FoundText} {Find<Label>(view, "ArchivistPage").Text}");
        int controls = All(view).Count();
        Check(controls < fixedControls + 40, $"{controls} controls for 650 records, {fixedControls} for none"); // the pages of the module are fixed, records are painted
        Check(!Find<FluentButton>(view, "ArchivistPreviousPage").Enabled, "a page before the first one");
        // A range over the pages, one record out of it, the whole result.
        Choose(view, 9);
        Find<FluentButton>(view, "ArchivistNextPage").PerformClick();
        Find<FluentButton>(view, "ArchivistNextPage").PerformClick();
        Check(gallery.Page == 2 && gallery.Count == 50 && !Find<FluentButton>(view, "ArchivistNextPage").Enabled && view.Selection.Current == "P000010" && view.Selection.Count == 1, "turning pages changed the selection");
        view.Pick("P000640", range: true);
        Check(view.Selection.Count == 631 && view.Selection.Contains("P000010") && view.Selection.Contains("P000333") && !view.Selection.Contains("P000641") && Find<Label>(view, "ArchivistSelected").Text == "Vybráno: 631, z toho mimo tuto stránku 591", "range over three pages " + Find<Label>(view, "ArchivistSelected").Text);
        view.Pick("P000333", toggle: true);
        Check(view.Selection.Count == 630 && !view.Selection.Contains("P000333") && gallery.Page == 1 && view.Detail.Report.ToString().StartsWith("Záznam číslo 333", StringComparison.Ordinal), "one record out");
        // Another order and page keep the selection, a filter drops what it hides, and taking it off brings nothing back.
        Find<FluentComboBox>(view, "ArchivistSort").SelectedIndex = 1;
        Answered(session);
        Check(view.Selection.Count == 630 && gallery.Page == 0 && view.Selection.Current == "P000333" && view.Query.Sort == CatalogSort.NewestFirst && view.Selection.Results[0].Id != "P000001", "another order");
        Filter(session, "City", "Město 3");
        int visible = view.Selection.Results.Count;
        Check(visible == Enumerable.Range(1, 650).Count(i => i % 7 == 3 && i % 10 != 0) && view.Selection.Count == view.Selection.Results.Count(e => int.Parse(e.Id[1..]) is >= 10 and <= 640 and not 333), $"selection inside the filter {view.Selection.Count} of {visible}");
        int kept = view.Selection.Count;
        Find<FluentButton>(view, "ArchivistResetFilters").PerformClick();
        Application.DoEvents(); Answered(session);
        Check(view.Selection.Results.Count == 650 && view.Selection.Count == kept, "hidden records came back into the selection");
        Find<FluentButton>(view, "ArchivistSelectAll").PerformClick();
        Check(view.Selection.Count == 650 && !Find<FluentButton>(view, "ArchivistSelectAll").Visible, "all on all pages");
        Find<FluentButton>(view, "ArchivistClearSelection").PerformClick();
        Check(view.Selection.Count == 0 && view.Selection.Current != null && Find<Label>(view, "ArchivistSelected") is { Visible: true, Text: "Vybráno: 0" } && !Find<FluentButton>(view, "ArchivistClearSelection").Enabled, "clearing (RV-10: the counter stays, clearing is disabled)");
        // Painting does not collect handles.
        gallery.Update();
        int before = GetGuiResources(System.Diagnostics.Process.GetCurrentProcess().Handle, 0);
        for (int i = 0; i < 150; i++) { gallery.GoToPage(i % 3); gallery.Arrange(80 + i % 60, i % 5 == 0); gallery.AutoScrollPosition = new(0, i * 40); gallery.Update(); Application.DoEvents(); }
        int after = GetGuiResources(System.Diagnostics.Process.GetCurrentProcess().Handle, 0);
        Check(after - before < 20, $"GDI handles {before} → {after}");
        // Another catalogue starts without the old selection and filters.
        Filter(session, "Type", "Dopis");
        session.Import(env.Copy("typical.json"), "Jiný");
        Check(view.Selection is { Count: 0, Current: "P000001" } && view.Query.Active.Count == 0 && Chips(view) == "" && view.Selection.Results.Count == 6 && view.Query.Sort == CatalogSort.NewestFirst, "the other catalogue");
        Check(Math.Abs(All(view).Count() - controls) < 10, $"the number of controls follows the number of records: {controls} and {All(view).Count()}");
    }

    private static void GalleryFilters()
    {
        using var env = new Env();
        using var session = new Session(env);
        session.Import(Many(env, 650), "Mnoho");
        var view = session.View;
        int Expect(Func<int, bool> rule) => Enumerable.Range(1, 650).Count(rule);
        var search = Find<TextBox>(view, "ArchivistSearch");
        // Only the last of the quickly typed texts is asked.
        foreach (string text in (string[])["z", "za", "ZAZN", "ZAZNAM cislo 64"]) { search.Text = text; Application.DoEvents(); }
        Check(view.Searching && view.Selection.Results.Count == 650, "the search did not wait");
        Answered(session);
        Check(view.Selection.Results.Count == 11 && view.FoundText == "Odpovídá 11 z 650" && Chips(view) == "Hledat: ZAZNAM cislo 64", view.FoundText + " " + Chips(view));
        Key(search, Keys.Escape); Answered(session);
        Check(search.Text == "" && view.Selection.Results.Count == 650 && Chips(view) == "", "Esc");

        Find<FluentButton>(view, "ArchivistFilterToggle").PerformClick();
        Check(Find<Control>(view, "ArchivistFilters").Visible, "filters are hidden");
        Filter(session, "Type", "Dopis"); Check(view.Selection.Results.Count == Expect(i => i % 5 == 1), "type");
        Filter(session, "Gps", "S GPS"); Check(view.Selection.Results.Count == Expect(i => i % 5 == 1 && i % 3 == 0), "type and position");
        search.Text = "stitek 2"; Answered(session); Check(view.Selection.Results.Count == Expect(i => i % 5 == 1 && i % 3 == 0 && i % 4 == 2), "and a tag");
        Filter(session, "City", "Město 1"); Filter(session, "City", "Město 2");
        Check(view.Selection.Results.Count == Expect(i => i % 5 == 1 && i % 3 == 0 && i % 4 == 2 && i % 7 is 1 or 2 && i % 10 != 0 && i % 5 == 1 && i % 3 == 0 && i % 4 == 2), "and one of two cities " + view.Selection.Results.Count);
        Check(Chips(view) == "Hledat: stitek 2|Typ: Dopis|Město: Město 1|Město: Město 2|S polohou GPS" && Find<FluentButton>(view, "ArchivistFilterToggle").Text.Contains("(4)", StringComparison.Ordinal), Chips(view));
        // While the module is hidden, a change of the theme keeps the filters in place.
        session.Shell.ShowHome(); session.Shell.SetTheme(HubTheme.Light); session.Shell.OpenModule("Archivist"); Application.DoEvents(); session.Shell.SetTheme(HubTheme.Dark);
        Check(Find<Control>(view, "ArchivistFilters").Visible && Find<Control>(view, "ArchivistChips").Visible && Chips(view).Split('|').Length == 5, "filters after hiding");
        if (_screenshots != null) { view.Pick(view.Selection.Results[0].Id); foreach (HubTheme theme in Enum.GetValues<HubTheme>()) { session.Shell.SetTheme(theme); Application.DoEvents(); Capture(session.Shell, $"ar05a-filters-{theme.ToString().ToLowerInvariant()}"); } session.Shell.SetTheme(HubTheme.Dark); var usual = session.Shell.Size; session.Shell.Size = session.Shell.MinimumSize; Application.DoEvents(); Capture(session.Shell, "ar05a-filters-small"); session.Shell.Size = usual; }
        var wide = session.Shell.Size; session.Shell.Size = session.Shell.MinimumSize; Application.DoEvents();
        var toggle = Find<FluentButton>(view, "ArchivistFilterToggle");
        Check(toggle.Text == $"Zobrazit ({view.Selection.Results.Count})" && !view.Gallery.Visible && Find<Control>(view, "ArchivistChips").Bottom <= toggle.FindForm()!.Height, "filters in a narrow window " + toggle.Text);
        toggle.PerformClick(); Check(view.Gallery.Visible && view.Gallery.Height > 150 && !Find<Control>(view, "ArchivistFilters").Visible, $"back from the filters {view.Gallery.Height}");
        session.Shell.Size = wide; Application.DoEvents(); toggle.PerformClick();
        Check(Find<FluentComboBox>(view, "ArchivistFilterCity").Text == "Město: vybráno 2", Find<FluentComboBox>(view, "ArchivistFilterCity").Text);
        // One condition away by its chip; the keyboard stays in the bar and goes to the gallery after the last one.
        var chip = All(view).OfType<FluentButton>().First(b => b.Name == "ArchivistChip" && b.Text.StartsWith("Typ", StringComparison.Ordinal));
        chip.Focus(); chip.PerformClick(); Application.DoEvents(); Answered(session);
        Check(view.Query.Type == null && chip.IsDisposed && Find<Control>(view, "ArchivistChips").ContainsFocus, "removing one condition");
        Find<FluentButton>(view, "ArchivistResetFilters").Focus();
        Find<FluentButton>(view, "ArchivistResetFilters").PerformClick(); Application.DoEvents(); Answered(session);
        Check(view.Query.Active.Count == 0 && view.Selection.Results.Count == 650 && search.Text == "" && view.Gallery.Focused && All(view).OfType<FilterStrip>().Single().Controls.OfType<FluentComboBox>().All(b => b.SelectedIndex == 0), "reset");

        foreach (var (name, text, rule) in new (string, string, Func<int, bool>)[]
        {
            ("Collection", "První", i => i <= 20), ("Collection", "V žádné", i => i > 20), ("Wanted", "Jen", i => i % 50 == 0), ("Heading", "Se směrem", i => i % 6 == 0), ("Images", "Bez obrázku", i => i % 2 == 1), ("Images", "Neověřené", i => i % 2 == 0),
            ("Incomplete", "Bez města", i => i % 10 == 0), ("City", "Bez města", i => i % 10 == 0), ("Category", "Neuvedeno", _ => true), ("Back", "Bez rubu", _ => true)
        })
        {
            Filter(session, name, text);
            Check(view.Selection.Results.Count == Expect(rule) && view.Query.Active.Count == 1, $"{name} {text}: {view.Selection.Results.Count}");
            view.Ask(view.Query.Reset()); Answered(session);
        }
        // Nothing found: said in the gallery and in the detail, and one button leads back.
        Filter(session, "Images", "Nenalezené");
        Check(view.Selection.Results.Count == 0 && view.Detail.Report.ToString().StartsWith("Nic nenalezeno", StringComparison.Ordinal) && view.FoundText == "Odpovídá 0 z 650" && view.Selection.Current == null, "nothing found");
        if (_screenshots != null) Capture(session.Shell, "ar05a-nothing-dark");
        Find<FluentButton>(view, "ArchivistResetFilters").PerformClick(); Application.DoEvents(); Answered(session);
        // The same catalogue read again keeps the question, and typing meanwhile is not lost.
        Filter(session, "Type", "Faktura");
        var reading = view.Reload(); search.Text = "64"; session.Await(reading); Answered(session);
        Check(view.Query is { Type: "invoice", Search: "64" } && view.Selection.Results.All(e => e.Item.DocumentType == "invoice" && e.Id.Contains("64", StringComparison.Ordinal)) && view.Selection.Results.Count > 0, "reload");

        // Uncertain membership is its own answer and never a confirmed one.
        session.Import(env.Copy("edge-cases.json"), "Okrajové");
        Filter(session, "Collection", "Nejisté");
        Check(view.Selection.Results.Count > 0 && view.Selection.Results.All(e => e.UncertainCollections.Count > 0) && Chips(view) == "Nejisté členství v kolekci", "uncertain membership");
    }

    private static void GalleryKeyboard()
    {
        using var env = new Env();
        string file = Many(env, 650);
        using (var session = new Session(env))
        {
            session.Import(file, "Mnoho");
            var view = session.View;
            var gallery = view.Gallery;
            int At() => Current(view);
            gallery.Focus();
            int columns = gallery.Columns;
            Check(columns > 1 && gallery.Focused && gallery.TabStop, $"{columns} columns");
            Key(gallery, Keys.Right); Check(At() == 1, "right");
            Key(gallery, Keys.Down); Check(At() == 1 + columns, "down");
            Key(gallery, Keys.Up); Key(gallery, Keys.Left); Key(gallery, Keys.Left); Key(gallery, Keys.Up); Check(At() == 0, "the first one stays");
            Key(gallery, Keys.End); Check(At() == 299 && gallery.Page == 0 && gallery.ClientRectangle.Contains(gallery.Shown(299)), "end of the page is visible");
            Key(gallery, Keys.Right); Check(At() == 300 && gallery.Page == 1 && gallery.ClientRectangle.Contains(gallery.Shown(0)), "over the edge of the page");
            Key(gallery, Keys.Control | Keys.End); Check(At() == 649 && gallery.Page == 2, "the last record"); Key(gallery, Keys.PageDown); Check(At() == 649, "no further");
            Key(gallery, Keys.Control | Keys.Home); Key(gallery, Keys.Shift | Keys.Right); Key(gallery, Keys.Shift | Keys.Right); Check(At() == 2 && view.Selection.Count == 3, "Shift extends");
            Key(gallery, Keys.Control | Keys.Space); Check(view.Selection.Count == 2 && !view.Selection.Contains("P000003"), "Ctrl+Space");
            Key(gallery, Keys.Control | Keys.A); Check(view.Selection.Count == 650, "Ctrl+A"); Key(gallery, Keys.Escape); Check(view.Selection.Count == 0, "Esc");
            Key(gallery, Keys.Enter); Check(view.Detail.Box.Focused, "Enter goes to the detail"); gallery.Focus();

            // The mouse: one, a range, one more; a double click opens.
            void Click(int index, int wParam = 1) { var place = gallery.Shown(index); SendMessage(gallery.Handle, 0x0201, wParam, (place.Y + place.Height / 2) << 16 | place.X + place.Width / 2); SendMessage(gallery.Handle, 0x0202, 0, (place.Y + place.Height / 2) << 16 | place.X + place.Width / 2); Application.DoEvents(); }
            Click(1); Check(At() == 1 && view.Selection.Count == 1, "click");
            Check(gallery.HitTest(new(gallery.Shown(0).Right + 2, gallery.Shown(0).Y + 5)) == -1, "the gap is nobody's");

            // For a screen reader: a list with the records of the page, their words and states.
            var spoken = gallery.AccessibilityObject;
            Check(spoken.Role == AccessibleRole.List && spoken.GetChildCount() == 300 && spoken.GetChild(1) is { Role: AccessibleRole.ListItem } item && item.Name!.StartsWith("Záznam číslo 2, Město 2 · 1902, Fotografie, obrázek neověřen", StringComparison.Ordinal)
                && (item.State & (AccessibleStates.Selected | AccessibleStates.Focused)) == (AccessibleStates.Selected | AccessibleStates.Focused) && (spoken.GetChild(299)!.State & AccessibleStates.Offscreen) != 0, "accessible " + spoken.GetChild(1)?.Name);
            spoken.GetChild(2)!.Select(AccessibleSelection.TakeSelection); Check(At() == 2, "selected by a screen reader");

            // A narrow window shows one of both, Enter and the button change them.
            session.Shell.Size = session.Shell.MinimumSize; Application.DoEvents();
            Check(gallery.Visible && !view.Detail.Visible && gallery.Columns >= 2, "narrow: gallery");
            Key(gallery, Keys.Enter); Check(!gallery.Visible && view.Detail.Visible && view.Detail.Box.Focused && Find<FluentButton>(view, "ArchivistBack").Visible, "narrow: detail");
            Find<FluentButton>(view, "ArchivistBack").PerformClick(); Check(gallery.Visible && gallery.Focused && At() == 2, "narrow: back");
            session.Shell.Size = new(1180, 780); Application.DoEvents(); Check(gallery.Visible && view.Detail.Visible && !Find<FluentButton>(view, "ArchivistBack").Visible, "wide again");

            // The look survives the restart, also when the window is closed right after the change.
            Find<FluentSlider>(view, "ArchivistCardSize").Value = 125; Check(gallery.Percent == 125, "card size");
            Find<FluentComboBox>(view, "ArchivistSort").SelectedIndex = 2;
            Find<FluentButton>(view, "ArchivistAsList").PerformClick(); Check(gallery is { AsList: true, Columns: 1 } && !Find<FluentSlider>(view, "ArchivistCardSize").Enabled, "list");
            if (_screenshots != null) { Answered(session); Capture(session.Shell, "ar05a-list-dark"); }
        }
        using (var session = new Session(env))
        {
            var view = session.View;
            Check(view.Gallery is { AsList: true, Percent: 125 } && view.Query.Sort == CatalogSort.OldestFirst && Find<FluentSlider>(view, "ArchivistCardSize").Value == 125 && Find<FluentComboBox>(view, "ArchivistSort").SelectedIndex == 2, "the look after the restart");
            Check(!File.ReadAllText(CatalogFile(env, "Mnoho")).Contains("cardPercent", StringComparison.Ordinal), "the look is in the catalogue");
        }
    }

    [DllImport("user32.dll")] private static extern int GetGuiResources(nint process, int flags);
}
