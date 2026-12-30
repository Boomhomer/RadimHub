using System.Text.Json.Nodes;
using RadimHub.Archivist;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.Archivist.UI;

/// <summary>HER-18: the look of the catalogue, cards, index cards and the list as a table.</summary>
internal static partial class ArchivistTests
{
    private static void Heritage180Register(Action<string, Action> ui)
    {
        ui("HER-18-A: the words of a card: the period in brackets, towns, sending, kinds", CardWords180);
        ui("HER-18-B: every state on cards and index cards at 80, 100 and 140 %, wide and narrow, both themes", CardStates180);
        ui("HER-18-C: the list: columns by width, the header, sorting by a click, selection and preview", ListTable180);
        ui("HER-18-D: the look is chosen in the settings, the switch of tiles and list is in the bar, both are remembered", LookChoice180);
    }

    /// <summary>Sixteen made-up records with every state a card can have.</summary>
    private static string Fixture180(string root)
    {
        string path = HeritageFixture(root, 30);
        var data = JsonNode.Parse(File.ReadAllText(path))!;
        var cards = data["postcards"]!.AsArray();
        while (cards.Count > 16) cards.RemoveAt(cards.Count - 1);
        void Set(int number, string? title, string city, string german, string place, string year, string category, bool? posted, string sent, bool gps, bool back, params string[] tags)
        {
            var card = cards[number - 1]!.AsObject();
            foreach (string name in new[] { "wishlist", "wishlistNote", "wishlistSourceUrl", "viewHeading" }) card.Remove(name);
            if (title == null) card.Remove("title"); else card["title"] = title;
            card["city"] = city; card["germanName"] = german; card["year"] = year; card["category"] = category; card["sentDate"] = sent;
            if (posted is { } yes) card["isPosted"] = yes; else card.Remove("isPosted");
            card["location"] = gps ? new JsonObject { ["label"] = place, ["latitude"] = 50.1, ["longitude"] = 14.4 } : new JsonObject { ["label"] = place };
            card["tags"] = new JsonArray([.. tags.Select(t => (JsonNode)t)]);
            card["components"] = new JsonArray();
            card["documentType"] = "postcard";
            if (!back) foreach (string name in card.Select(p => p.Key).Where(k => k.StartsWith("imageBack", StringComparison.Ordinal)).ToArray()) card.Remove(name);
        }
        Set(1, "Horní Vzorov (před 1945)", "Horní Vzorov", "Ober Musterau", "", "", "pre1945", null, "", false, true, "Hory", "příroda");
        Set(2, "Stará věž (1913)", "Vzorov", "Musterau", "Radnice", "1913", "pre1945", true, "1913-07-12", true, true, "kostel");
        Set(3, "Most přes údolí (Litografie)", "Vzorov", "", "Kamenný most", "kolem 1925", "pre1945", false, "", true, false, "Litografie", "řeka", "most", "Hory", "náměstí");
        Set(4, "", "Příkladov", "Beispielau", "", "1931", "pre1945", null, "", false, true);
        Set(5, "Velmi dlouhý název pohlednice s pohledem na hlavní náměstí, radnici, kašnu a kostel svatého Jakuba", "Velmi Dlouhý Vzorov nad Příkladovou řekou", "Sehr Langes Musterau an der Beispielau", "Kostel svatého Jakuba Většího s farou", "1900–1918", "pre1945", true, "1905-07-12", true, true, "Dlouhý název štítku", "náměstí", "kostel", "Hory", "Vzorov");
        Set(6, "Dopis z Příkladova", "Příkladov", "", "", "1948", "communist", true, "1948-03-02", false, true, "rodina");
        Set(7, "Panorama hor", "Vzorov", "Musterau", "", "1911", "pre1945", null, "", true, false, "Hory", "Vzorov");
        Set(8, "Sídliště (1945–1989)", "Vzorov", "", "Sídliště Sever", "", "communist", false, "", false, true);
        Set(9, "Lázeňská kolonáda", "Lázně Vzorov", "Bad Musterau", "Kolonáda", "", "post1989", true, "", true, true, "lázně");
        Set(10, null, "", "", "", "", "", null, "", false, false);
        Set(11, "Nádraží", "Čáslavky", "", "Nádraží", "1908", "pre1945", null, "", false, true, "železnice", "vlaky");
        Set(12, "Zimní krajina", "Žďárek", "Brandau", "", "1938", "pre1945", null, "", false, true, "zima");
        Set(13, "Vyhlídka", "Vzorov", "Musterau", "", "", "pre1945", null, "", false, true, "Hory");
        Set(14, "Rozhledna na kopci", "Příkladov", "Beispielau", "", "1910", "pre1945", null, "", false, false);
        Set(15, "Kniha hostů", "Vzorov", "", "", "1925", "pre1945", null, "", false, false, "hostinec");
        Set(16, "Hostinec U Lípy", "Vzorov", "Musterau", "Hostinec U Lípy", "1915", "pre1945", true, "1915-08-01", true, true, "hostinec", "náměstí");
        cards[5]!["documentType"] = "letter";
        cards[6]!["documentType"] = "accordionFold"; cards[14]!["documentType"] = "book";
        foreach (int i in new[] { 6, 14 })
            cards[i]!["components"] = JsonNode.Parse($$"""[{"id":"main","componentType":"mainDocument","label":"","pages":[{{string.Join(',', Enumerable.Range(1, 6).Select(n => $$"""{"id":"s{{n}}","pageLabel":"{{(i == 6 ? "Panel" : "Strana")}} {{n}}","relativePath":"{{n}}.jpg"}"""))}}]}]""");
        foreach (int i in new[] { 12, 13 })
        {
            cards[i]!["wishlist"] = true;
            cards[i]!["wishlistNote"] = i == 12 ? "Hledám vydání s bílým okrajem, ideálně prošlé poštou." : "";
            cards[i]!["wishlistSourceUrl"] = i == 12 ? "https://example.org/pohlednice/vyhlidka" : "burza Vzorov";
        }
        cards[10]!["imageFrontRelativePath"] = "missing.jpg";
        data["collections"]![0]!["postcardIds"] = new JsonArray([.. cards.Take(9).Reverse().Select(c => c!["id"]!.DeepClone())]);
        for (int i = data["collections"]!.AsArray().Count - 1; i > 0; i--) data["collections"]!.AsArray().RemoveAt(i);
        File.WriteAllText(path, data.ToJsonString());
        return path;
    }

    private static Session Session180(Env env, int width = 1480, int height = 940)
    {
        var session = new Session(env, size: new(width, height));
        string media = Path.Combine(env.Root, "media");
        session.Import(Fixture180(media), "Sbírka");
        session.View.Store.SetMediaFolder("Sbírka", media);
        session.View.Thumbnails!.ClearMemory();
        if (session.View.NoticeText != null) Press(session.View, "ArchivistDismiss");
        session.Settle();
        return session;
    }

    private static void Click180(GalleryView gallery, Rectangle box, int clicks = 1) => gallery.SimulateMouseDown(new(MouseButtons.Left, clicks, box.X + box.Width / 2, box.Y + box.Height / 2, 0));

    private static void CardWords180()
    {
        using var env = new Env();
        var items = NativeCatalog.Load(ImportPlan.Create(File.ReadAllBytes(Fixture180(Path.Combine(env.Root, "media")))).CatalogBytes).Items.ToDictionary(i => i.Id);
        CatalogItem Item(int n) => items[$"P{n:D6}"];
        void Is(string expected, string actual, string what) => Check(expected == actual, $"{what}: „{actual}“ instead of „{expected}“");
        Is("Horní Vzorov", CardText.Title(Item(1)), "the period in brackets"); Is("Do roku 1945", CardText.Period(Item(1)), "period");
        Is("Horní Vzorov (před 1945)", Item(1).Title, "the stored title");
        Is("Ober Musterau", CardText.Towns(Item(1)), "a town that is the name");
        Is("Stará věž", CardText.Title(Item(2)), "the year in brackets"); Is("Vzorov / Musterau", CardText.Towns(Item(2)), "both towns");
        Is("Most přes údolí (Litografie)", CardText.Title(Item(3)), "other brackets stay"); Is("kolem 1925", CardText.Period(Item(3)), "year as text");
        Is("P000004", CardText.Title(Item(4)), "without a title"); Check(!CardText.HasTitle(Item(4)) && !CardText.HasTitle(Item(10)), "no title");
        Is("Sídliště", CardText.Title(Item(8)), "the name of the period"); Is("", CardText.Period(Item(10)), "no period");
        Is("12. 7. 1913", CardText.Sent(Item(2)), "day"); Is("1913", CardText.SentYear(Item(2)), "year"); Is("ne", CardText.Sent(Item(3)), "not sent"); Is("", CardText.SentYear(Item(3)), "no year"); Is("", CardText.Sent(Item(1)), "unknown"); Is("ano", CardText.SentShort(Item(9)), "sent without a day");
        Is("", CardText.Kind(Item(1)), "a postcard is not said"); Is("Leporelo", CardText.Kind(Item(7)), "kind");
        Is("example.org/pohlednice/vyhlidka", CardText.Source(Item(13)), "source"); Is("burza Vzorov", CardText.Source(Item(14)), "source in words");
    }

    private static void CardStates180()
    {
        using var env = new Env();
        using var session = Session180(env);
        var view = session.View;
        var gallery = view.Gallery;
        var slider = Find<FluentSlider>(view, "ArchivistCardSize");
        foreach (var size in new[] { new Size(1480, 940), session.Shell.MinimumSize })
            foreach (HubTheme theme in Enum.GetValues<HubTheme>())
                foreach (CardLook look in Enum.GetValues<CardLook>())
                    foreach (bool wanted in new[] { false, true })
                    {
                        session.Shell.Size = size; session.Shell.SetTheme(theme);
                        view.Navigate(false); view.Ask(new()); session.Settle();
                        if (wanted) { view.ShowWishlist(); session.Settle(); }
                        gallery.Look = look;
                        foreach (int percent in new[] { 80, 100, 140 })
                        {
                            slider.Value = percent; Application.DoEvents();
                            Cards180(gallery, $"{look} {percent} % {size} {theme} {(wanted ? "hledám" : "katalog")}");
                        }
                        slider.Value = 100;
                        gallery.AutoScrollPosition = Point.Empty;
                        if (_screenshots != null) { Pictures180(session); Capture(session.Shell, $"her18-{(wanted ? "hledam" : "katalog")}-{look}-{size.Width}-{theme}".ToLowerInvariant()); }
                    }

        // The arrows change the size as the mouse does.
        int before = gallery.Percent;
        slider.Focus();
        foreach (var (key, percent) in new[] { (Keys.Right, before + slider.SmallChange), (Keys.Left, before) })
        {
            SendMessage(slider.Handle, 0x100, (nint)key, 0); SendMessage(slider.Handle, 0x101, (nint)key, 0); Application.DoEvents();
            Check(slider.Value == percent && gallery.Percent == percent, $"{key}: the slider {slider.Value}, the cards {gallery.Percent}");
        }

        // Turned to the back: the pill and the label say so.
        session.Shell.Size = new(1480, 940); view.Navigate(false); view.Ask(new()); session.Settle(); gallery.Look = CardLook.Cards;
        gallery.AutoScrollPosition = Point.Empty; Application.DoEvents();
        Check(gallery.CardLayout(0).Side.IsEmpty, "no label on a front");
        Click180(gallery, gallery.CardFlipRect(0));
        Check(gallery.IsFlipped("P000001") && !gallery.CardLayout(0).Side.IsEmpty && !view.PaneOpen, "turned");
        // The circle in the picture selects, it does not open the picture.
        int previews = 0; gallery.PreviewAsked += (_, _) => previews++;
        view.ShowOverride = _ => DialogResult.Cancel;
        foreach (CardLook look in Enum.GetValues<CardLook>())
        {
            gallery.Look = look;
            gallery.AutoScrollPosition = Point.Empty; Application.DoEvents();
            view.Selection.Clear(); Click180(gallery, gallery.CardTickRect(1)); Click180(gallery, gallery.CardTickRect(3));
            Check(view.Selection.Contains("P000002") && view.Selection.Contains("P000004") && previews == 0, $"circles of {look}: {view.Selection.Count}, {previews}");
            if (_screenshots != null) { Pictures180(session); Capture(session.Shell, $"her18-vyber-{look}".ToLowerInvariant()); }
        }
        Click180(gallery, gallery.CardBandRect(1)); Check(previews == 1, "the picture opens the preview");
        view.ShowOverride = null;
    }

    private static void Pictures180(Session session)
    {
        for (int i = 0; i < 40; i++) { Application.DoEvents(); Thread.Sleep(20); }
        session.Settle();
    }

    private static void Cards180(GalleryView gallery, string state)
    {
        for (int i = 0; i < gallery.Count; i++)
        {
            var entry = gallery[i];
            var parts = gallery.CardLayout(i);
            string at = $"{entry.Id} at {state}";
            // A crowded card leaves the pin out; the record 2 has room for it in every size.
            Check((entry.Id == "P000002" ? !parts.Pin.IsEmpty : entry.HasGps || parts.Pin.IsEmpty) && (parts.Pin.IsEmpty || gallery.TipOf(i, new(parts.Pin.X + parts.Pin.Width / 2, parts.Pin.Y + parts.Pin.Height / 2)) == "Má polohu na mapě"), $"the pin or its tip of {at}");
            var written = Written(parts);
            foreach (var (name, box) in written)
            {
                Check(parts.Body.Contains(box) && box.Width > 0, $"{name} {box} is outside {parts.Body} of {at}");
                foreach (var (other, second) in written) Check(name == other || !box.IntersectsWith(second), $"{name} {box} overlaps {other} {second} of {at}");
            }
            Check(parts.Mat.Contains(parts.Band) && parts.Mat.Contains(parts.Tick) && !parts.Stamp.IntersectsWith(parts.Tick) && !parts.Mat.IntersectsWith(parts.Body), "marks of " + at);
            Check(parts.Title.Width >= parts.Body.Width / 3 && parts.Title.Width > 60, $"too little room for the name {parts.Title} of {at}");
            Check(entry.Item.IsWishlist == !parts.Stamp.IsEmpty, "WANTED of " + at);
            if (gallery.Look == CardLook.Cards && entry.HasBack) Check(!parts.Flip.IsEmpty, "no pill of " + at);
            if (!CardText.HasTitle(entry.Item)) Check(parts.Id.IsEmpty, "the ID is there twice in " + at);
        }
    }

    private static void ListTable180()
    {
        using var env = new Env();
        using var session = Session180(env);
        var view = session.View;
        var gallery = view.Gallery;
        Find<SideSwitch>(view, "ArchivistViewSwitch").Select(1, true);
        string Columns() => string.Join('|', gallery.ListColumns().Select(c => c.Name));
        string Order() => string.Join(' ', Enumerable.Range(0, 3).Select(i => gallery[i].Id[^2..]));
        void Head(string name) { var c = gallery.ListColumns().Single(c => c.Name == name); gallery.SimulateMouseDown(new(MouseButtons.Left, 1, c.X + 5, 8, 0)); Answered(session); }

        Check(gallery.AsList && Columns() == "Název|Město|Místo|Období|Odesláno|Štítky||Číslo", $"wide: {Columns()} in {gallery.ClientSize}");
        for (int width = 420; width <= 2200; width += 60)
        {
            using var other = new GalleryView(view.Selection) { Size = new(width, 500), Font = gallery.Font };
            other.Arrange(100, true); other.CreateControl();
            var columns = other.ListColumns();
            for (int i = 0; i < columns.Length; i++)
                Check(columns[i].Width >= 40 && columns[i].X + columns[i].Width <= (i + 1 < columns.Length ? columns[i + 1].X : other.ClientSize.Width), $"column {columns[i]} at {width}");
        }

        Head("Název"); Check(view.Query.Sort == CatalogSort.Title && gallery.Order == CatalogSort.Title, "by name");
        string up = string.Join(' ', Enumerable.Range(0, gallery.Count).Select(i => gallery[i].Id[^2..]));
        Check(up.EndsWith("04 10", StringComparison.Ordinal), "without a name last: " + up);
        Check(Find<FluentComboBox>(view, "ArchivistSort").SelectedItem!.ToString() == "Název A–Z", "the box says the same");
        Head("Název"); Check(view.Query.Sort == CatalogSort.TitleDown && gallery[gallery.Count - 1].Id == "P000010", "the other way");
        Head("Období"); Check(view.Query.Sort == CatalogSort.Period && gallery[0].Id == "P000005", "by period: " + gallery[0].Id);
        Head("Místo"); Check(view.Query.Sort == CatalogSort.Period, "a column without an order");
        if (_screenshots != null) foreach (HubTheme theme in Enum.GetValues<HubTheme>()) { session.Shell.SetTheme(theme); Pictures180(session); Capture(session.Shell, $"her18-seznam-{theme}".ToLowerInvariant()); }
        Head("Číslo"); Check(view.Query.Sort == CatalogSort.Id && gallery[0].Id == "P000001", "by ID");

        // The header is over the rows, never a row itself, and the current row is never under it.
        int head = gallery.Shown(0).Top;
        Check(head > 20 && gallery.HitTest(new(200, 5)) == -1 && gallery.HitTest(new(200, head + 5)) == 0, "the header");
        gallery.Focus(); Key(gallery, Keys.End); Key(gallery, Keys.Home); Check(gallery.Shown(0).Top == head, "the first row after coming back");
        Key(gallery, Keys.End); for (int i = 0; i < 15; i++) { Key(gallery, Keys.Up); int at = Enumerable.Range(0, gallery.Count).First(n => gallery[n].Id == view.Selection.Current); Check(gallery.Shown(at).Top >= head && gallery.Shown(at).Bottom <= gallery.ClientSize.Height, $"row {at} is hidden: {gallery.Shown(at)}"); }

        int previews = 0; gallery.PreviewAsked += (_, _) => previews++;
        view.ShowOverride = _ => DialogResult.Cancel;
        view.Selection.Clear(); Click180(gallery, gallery.RowAt(1).Tick); Click180(gallery, gallery.RowAt(2).Tick); Check(view.Selection.Count == 2 && previews == 0, "circles of rows");
        Click180(gallery, gallery.RowAt(1).Thumb); Check(previews == 1, "the picture of a row");
        view.ShowOverride = null;

        // A narrow window: fewer columns, the ID goes under the name.
        session.Shell.Size = session.Shell.MinimumSize; Application.DoEvents();
        Check(!Columns().Contains("Číslo", StringComparison.Ordinal) && !Columns().Contains("Místo", StringComparison.Ordinal) && Columns().StartsWith("Název|Město|Období", StringComparison.Ordinal), "narrow: " + Columns());
        if (_screenshots != null) { Pictures180(session); Capture(session.Shell, "her18-seznam-uzky"); }

        // The order of a collection is fixed, its header only names the columns.
        session.Shell.Size = new(1480, 940);
        view.Navigate(ArchivistWorkspace.Place.Collections); Find<Button>(view, "Cover.S0001").PerformClick(); session.Settle();
        string before = Order(); Check(gallery.Order == null, "a collection has an order of the header");
        Head("Název"); Check(Order() == before && gallery.AsList, "the order of a collection");
        if (_screenshots != null) { Pictures180(session); Capture(session.Shell, "her18-seznam-kolekce"); }
    }

    private static void LookChoice180()
    {
        using var env = new Env();
        using (var session = Session180(env))
        {
            var view = session.View;
            var tiles = Find<SideSwitch>(view, "ArchivistViewSwitch");
            Check(view.Gallery is { AsList: false, Look: CardLook.Cards } && tiles.Selected == 0 && tiles.Visible, "the look at the start");
            var page = OpenSettings(session);
            Check(page.Look.Visible && page.Look.Selected == 0, "the choice in the settings");
            if (_screenshots != null) { page.ScrollControlIntoView(page.Look); Capture(session.Shell, "her18-nastaveni"); }
            page.Look.Select(1, true); Check(view.Gallery.Look == CardLook.Slips, "at once");
            view.Navigate(false); session.Settle();
            tiles.Select(1, true); Check(view.Gallery is { AsList: true, Look: CardLook.Slips }, "list");
            tiles.Select(0, true); Check(view.Gallery is { AsList: false, Look: CardLook.Slips }, "back to the chosen tiles");
            Find<FluentComboBox>(view, "ArchivistSort").SelectedIndex = 6; Answered(session);
        }
        using (var session = new Session(env))
        {
            session.Settle();
            Check(session.View.Gallery is { AsList: false, Look: CardLook.Slips } && session.View.Query.Sort == CatalogSort.City, "after the restart");
            Check(OpenSettings(session).Look.Selected == 1, "the settings after the restart");
        }
    }
}
