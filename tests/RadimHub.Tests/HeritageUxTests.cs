using System.Drawing.Imaging;
using System.Text.Json.Nodes;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.Archivist.UI;

internal static partial class ArchivistTests
{
    private static string HeritageFixture(string root, int count)
    {
        Directory.CreateDirectory(root);
        var data = JsonNode.Parse(File.ReadAllText(Path.Combine(_fixtures, "typical.json")))!;
        var cards = data["postcards"]!.AsArray();
        var original = cards[0]!.DeepClone();
        cards.Clear();
        string[] titles = ["Vzorov – náměstí", "Stará věž", "Most přes údolí", "U jezera", "Nábřeží", "Dopis z Příkladova"];
        for (int i = 0; i < count; i++)
        {
            var item = original.DeepClone();
            item["id"] = $"P{i+1:D6}";
            item["title"] = titles[i % 6] + (i >= 6 ? " " + (i + 1) : "");
            item["year"] = (1912 + i % 23).ToString();
            item["notes"] = "Pohled na náměstí před přestavbou věže. Na rubu je dobře čitelné místní razítko.";
            item["extraField"] = "zachovat";
            item["tags"] = i % 3 == 0 ? new JsonArray("náměstí", "kostel", "Litografie", "Vzorov", "Dlouhý název štítku", "Hory") : new JsonArray("Hory", "kostel");
            if (i is 4 or 6)
            {
                item["wishlist"] = true;
                item["wishlistNote"] = "Hledám vydání s bílým okrajem.";
                item["wishlistSourceUrl"] = "https://example.org/vzorov";
            }
            if (i == 0)
                item["components"]!.AsArray().Add(JsonNode.Parse("""{"id":"extra","componentType":"attachment","label":"Příloha","pages":[{"id":"p3","pageLabel":"List","relativePath":"2.jpg"}]}"""));
            bool none = count == 30 && i == 6;
            foreach (string side in new[] { "Front", "Back" })
            {
                string key = "image" + side;
                foreach (string prop in item.AsObject().Select(p => p.Key).Where(k => k.StartsWith(key)).ToArray()) item.AsObject().Remove(prop);
                if (!none) item[key + "RelativePath"] = side == "Front" ? count == 30 && i == 5 ? "missing.jpg" : i + ".jpg" : "rub.jpg";
            }
            cards.Add(item);
        }
        data["tagStyles"]!["Hory"] = JsonNode.Parse("""{"color":"#ffd590","textColor":"#513614","icon":"★✿"}""");
        data["tagStyles"]!["Vzorov"] = JsonNode.Parse("""{"color":"#fff","textColor":"#fff","icon":"\uE000"}""");
        var groups = data["collections"]!.AsArray();
        groups[0]!["coverPostcardId"] = "P000001";
        groups[0]!["postcardIds"] = new JsonArray(cards.Take(count == 30 ? 12 : count).Reverse().Select(c => c!["id"]!.DeepClone()).ToArray());
        for (int i = 3; i <= 4; i++)
        {
            var group = groups[0]!.DeepClone();
            group["id"] = $"col_00000000-0000-4000-8000-{i:D12}";
            group["code"] = i == 3 ? "S0002" : "S0004";
            group["name"] = i == 3 ? "Krajina a voda" : "Dopisy z cest";
            group["coverPostcardId"] = i == 3 ? "P000004" : "P000006";
            group["postcardIds"] = new JsonArray(i == 3 ? "P000004" : "P000006");
            groups.Add(group);
        }
        string path = Path.Combine(root, "fixture.json");
        File.WriteAllText(path, data.ToJsonString());
        using var font = new Font("Segoe UI", 26, FontStyle.Bold);
        for (int i = -1; i < Math.Min(count, 30); i++)
        {
            (int w, int h) = (i % 6) switch { 1 => (880, 1340), 2 => (2100, 700), 3 => (920, 920), _ => (1600, 960) };
            using var bmp = new Bitmap(w, h);
            using var g = Graphics.FromImage(bmp);
            g.Clear(Color.Cornsilk);
            if (i < 0)
            {
                g.DrawLine(Pens.Brown, 800, 80, 800, 900);
                g.FillRectangle(Brushes.Teal, 1310, 58, 210, 242);
                g.DrawEllipse(Pens.Black, 1140, 125, 270, 270);
                for (int j = 0; j < 4; j++) g.DrawLine(Pens.Brown, 878, 470 + j * 110, 1500, 470 + j * 110);
                g.DrawString("Milý příteli,\n\nsrdečný pozdrav z Vzorova!\n\n4. července 1912", font, Brushes.SaddleBrown, 75, 186);
            }
            else
            {
                g.FillRectangle(i % 2 == 0 ? Brushes.CadetBlue : Brushes.BurlyWood, 30, 30, w-60, h-136);
                g.FillEllipse(Brushes.Wheat, w-358, 64, 230, 230);
                for (int j = 0; j < 6; j++)
                {
                    int x = 30 + j * (w-60)/6, y = h / 2 + (j*173+i*37)%140, span = (w-60)/6;
                    g.FillRectangle(j % 2 == 0 ? Brushes.Bisque : Brushes.Peru, x,y,span,h-106-y);
                    g.FillPolygon(Brushes.Sienna, new Point[]{new(x,y),new(x+span/2,y-160),new(x+span,y)});
                    for(int a=1;a<4;a++) g.FillRectangle(Brushes.DarkSlateGray,x+a*span/5,y+32,span/8,56);
                }
                g.DrawString(titles[i % 6], font, Brushes.SaddleBrown, 55, h-86);
            }
            bmp.Save(Path.Combine(root, i < 0 ? "rub.jpg" : i + ".jpg"), ImageFormat.Jpeg);
        }
        for (int i = 30; i < count; i++) File.Copy(Path.Combine(root, i % 30 + ".jpg"), Path.Combine(root, i + ".jpg"));
        return path;
    }

    private static void HeritageDpi()
    {
        using var dpi = new SystemDpi(1.5f);
        using var env = new Env();
        using var session = new Session(env, size: new(1920, 1290));
        string media = Path.Combine(env.Root, "media");
        session.Import(HeritageFixture(media, 30), "Sbírka");
        var view = session.View;
        view.Store.SetMediaFolder("Sbírka", media);
        view.Thumbnails!.ClearMemory();
        Press(view, "ArchivistDismiss");
        var gallery = view.Gallery;
        view.Pick("P000001");
        foreach (int percent in new[] { 100, 140 })
        {
            Find<FluentSlider>(view, "ArchivistCardSize").Value = percent;
            session.Settle();
            gallery.Refresh();
            Pump(() => !view.Thumbnails.Pending);
            Console.WriteLine($"emulated {gallery.DeviceDpi} dpi {percent}% {gallery.Shown(0).Size}");
            Capture(session.Shell, $"her-dpi-{percent}");
        }
        Key(gallery, Keys.Enter);
        Pump(() => Find<RecordProfile>(view,"RecordProfile").PictureCount == 2);
        Capture(session.Shell, "her-dpi-profile");
    }

    private static void HeritageCollections()
    {
        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        string media = Path.Combine(env.Root, "media");
        session.Import(HeritageFixture(media, 30), "Sbírka");
        var view = session.View;
        view.Store.SetMediaFolder("Sbírka", media);
        view.Thumbnails!.ClearMemory();
        Press(view, "ArchivistDismiss");
        var gallery = view.Gallery;
        void Shot(string name)
        {
            session.Settle();
            Pump(() => !view.Thumbnails.Pending);
            Capture(session.Shell, $"her-{name}-{session.Shell.Width}");
        }
        foreach (var size in new Size[] { new(1280,860), new(840,600) })
        {
            session.Shell.Size = size;
            session.Shell.SetTheme(size.Width == 840 ? HubTheme.Dark : HubTheme.Light);
            view.Navigate(ArchivistWorkspace.Place.Collections);
            Shot("portfolio");
            var portfolio = Find<CollectionPortfolio>(view, "CollectionPortfolio");
            Check(portfolio.Controls.OfType<Button>().Count() == 4, "four covers");
            Find<Button>(portfolio, "Cover.S0003").PerformClick();
            Check(gallery.Visible && gallery.Count == 0, "empty collection");
            Press(view, "PortfolioBack");
            Find<Button>(portfolio, "Cover.S0001").PerformClick();
            Check(gallery.Count == 12 && gallery[0].Id == "P000012" && gallery[11].Id == "P000001", "stored member order");
            view.Pick("P000012");
            Shot("members");
            var anchor = gallery.CaptureAnchor();
            Key(gallery, Keys.Enter);
            Pump(() => Find<RecordProfile>(view,"RecordProfile").PictureCount == 2);
            Check(Command(session, Keys.Alt | Keys.Left) && gallery.CaptureAnchor() == anchor && gallery.Count == 12, "member return");
            Press(view, "PortfolioBack");
            Check(portfolio.Visible, "portfolio return");
            view.ShowWishlist();
            Answered(session);
            Check(gallery.Count == 2, "wanted filter");
            var scale = Find<FluentSlider>(view, "ArchivistCardSize");
            scale.Value = 140;
            Shot("wanted");
            scale.Value = 100;
            Shot("compact");
            view.Navigate(ArchivistWorkspace.Place.Tags);
            Row(view.TagPage, "náměstí");
            Shot("styles");
        }
        view.ShowWishlist();
        Answered(session);
        view.Pick("P000005");
        session.Await(view.MarkAcquired());
        Check(gallery.Count == 1 && view.Catalog!.Catalog.Items.Single(i => i.Id == "P000005").Text("wishlistNote").Length > 0, "acquired");
    }

    private static void HeritagePages()
    {
        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        string media = Path.Combine(env.Root, "media");
        session.Import(HeritageFixture(media, 30), "Sbírka");
        var view = session.View;
        view.Store.SetMediaFolder("Sbírka", media);
        view.Thumbnails!.ClearMemory();
        Find<FluentButton>(view, "ArchivistDismiss").PerformClick();
        var gallery = view.Gallery;
        gallery.Refresh();
        var scale = Find<FluentSlider>(view, "ArchivistCardSize");
        var profile = Find<RecordProfile>(view, "RecordProfile");
        foreach (var size in new Size[] { new(1280,860), new(840,600) })
        {
            session.Shell.Size = size;
            session.Shell.SetTheme(size.Width == 840 ? HubTheme.Dark : HubTheme.Light);
            scale.Value = 100;
            view.Pick("P000002");
            view.Pick("P000001", true);
            gallery.Refresh();
            Pump(() => view.Thumbnails.CachedBitmapCount >= 2);
            Capture(session.Shell, $"her-gallery-{size.Width}");
            var normal = gallery.Shown(0);
            scale.Value = 140;
            Check(gallery.Shown(0).Height > normal.Height, "image size");
            gallery.Refresh();
            Pump(() => !view.Thumbnails.Pending);
            Capture(session.Shell, $"her-large-{size.Width}");
            scale.Value = 100;
            var anchor = gallery.CaptureAnchor();
            Key(gallery, Keys.Enter);
            Pump(() => profile.PictureCount == 2, "front/back decode");
            Capture(session.Shell, $"her-profile-{size.Width}");
            // HER-DETAIL: the parts of the record are tiles under the pictures instead of a list.
            Check(profile.Stage.Views.Count == 2 && profile.Stage.Tiles.Count == 2, "component page");
            profile.Stage.Go(1);
            Pump(() => profile.PictureCount == 1);
            profile.Stage.Go(0);
            Pump(() => profile.PictureCount == 2);
            view.StartEdit();
            Application.DoEvents();
            Capture(session.Shell, $"her-editor-{size.Width}");
            Find<FluentButton>(view, "ArchivistCancelEdit").PerformClick();
            session.Settle();
            Find<FluentButton>(view, "ArchivistBack").PerformClick();
            session.Settle();
            Check(profile.PictureCount == 0 && gallery.Visible && view.Selection.Count == 2 && gallery.CaptureAnchor() == anchor, $"gallery return {profile.PictureCount}, visible {gallery.Visible}, selection {view.Selection.Count}, {gallery.CaptureAnchor()} expected {anchor}");
            gallery.AutoScrollPosition = new(0, gallery.AutoScrollMinSize.Height);
            Check(gallery.Shown(gallery.Count-1).Bottom <= gallery.ClientSize.Height, "last card below footer");
            gallery.AutoScrollPosition = Point.Empty;
        }
    }

    private static void HeritageRv01ProfileEditContext()
    {
        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        string media = Path.Combine(env.Root, "media");
        session.Import(HeritageFixture(media, 12), "Sbírka");
        var view = session.View;
        var gallery = view.Gallery;
        var search = Find<FluentTextBox>(view, "ArchivistSearch");
        var earlier = Find<FluentButton>(view, "ProfilePrevious");
        var later = Find<FluentButton>(view, "ProfileNext");

        // 1. Filter to records matching "Most přes údolí" (P000003 and P000009), open profile on P000003.
        search.Text = "Most přes údolí";
        Key(search, Keys.Enter);
        Answered(session);
        Check(gallery.Count == 2 && gallery[0].Id == "P000003", $"filtered count {gallery.Count}");
        view.Pick("P000003");
        Key(gallery, Keys.Enter);
        session.Settle();
        Check(view.PaneOpen && view.ShownId == "P000003", "profile opened on P000003");

        // 2. Edit title so P000003 no longer matches "Most přes údolí" and save from open profile.
        view.StartEdit();
        Find<FluentTextBox>(view.Editor, "ArchivistEdit.title").Text = "Krajina bez shody";
        var save1 = view.SaveDraft();
        session.Await(save1);
        Check(save1.Result, "save from profile succeeded");
        Check(view.PaneOpen && view.ShownId == "P000003", $"RV-01: profile must stay on edited P000003, got {view.ShownId}");
        Check(view.NoticeText?.Contains("neodpovídá", StringComparison.Ordinal) == true, $"RV-01: hidden-by-filter notice must be visible, got {view.NoticeText}");
        Check(!earlier.Enabled && !later.Enabled, "RV-01: earlier/later disabled when shown record is outside filter");

        // 3. Return to gallery: origin P000003 is no longer in filter, so nearest surviving (P000009) takes over.
        Press(view, "ArchivistBack");
        session.Settle();
        Check(!view.PaneOpen && gallery.Visible && view.Selection.Current == "P000009", $"return to gallery after filter hide: {view.Selection.Current}");

        // 4. Clear filter, sort by title A-Z, open profile on first record, browse to second, verify unsaved guard and order-changing save.
        search.Text = "";
        Key(search, Keys.Enter);
        Answered(session);
        view.Ask(view.Query with { Sort = RadimHub.Archivist.CatalogSort.OldestFirst });
        Answered(session);
        Check(gallery.Count == 12, "all 12 records after clearing filter");
        string originId = gallery[0].Id;
        string secondId = gallery[1].Id;
        view.Pick(originId);
        Key(gallery, Keys.Enter);
        session.Settle();
        view.Browse(1);
        Check(view.ShownId == secondId, $"browsed to {secondId}, got {view.ShownId}");

        // 4a. Unsaved draft guard: Cancel keeps draft open; No discards draft and stays on secondId.
        view.StartEdit();
        Find<FluentTextBox>(view.Editor, "ArchivistEdit.title").Text = "Rozpracovaná změna";
        view.ShowOverride = _ => DialogResult.Cancel;
        var leaveCancel = view.LeaveDraft();
        session.Await(leaveCancel);
        Check(!leaveCancel.Result, "Cancel keeps dirty draft");
        Check(view.Editing, "still editing after Cancel");
        view.ShowOverride = _ => DialogResult.No;
        var leaveNo = view.LeaveDraft();
        session.Await(leaveNo);
        Check(leaveNo.Result, "No discards dirty draft");
        view.ShowOverride = null;
        Check(!view.Editing && view.PaneOpen && view.ShownId == secondId, $"cancel edit keeps profile on {secondId}, got {view.ShownId}");

        // 4b. Cancel a NEW draft started from profile: profile must still stay on secondId.
        session.Await(view.StartNew());
        Check(view.Editing && view.Editor.Draft!.IsNew, "new draft started");
        var leaveNew = view.LeaveDraft();
        session.Await(leaveNew);
        Check(leaveNew.Result, "leave clean new draft");
        Check(!view.Editing && view.PaneOpen && view.ShownId == secondId, $"cancel new draft keeps profile on {secondId}, got {view.ShownId}");

        // 4c. Edit secondId and save: profile stays on secondId, navigation continues from secondId, return restores originId.
        view.StartEdit();
        Find<FluentTextBox>(view.Editor, "ArchivistEdit.title").Text = "Upravený název v profilu";
        var saveOrder = view.SaveDraft();
        session.Await(saveOrder);
        Check(saveOrder.Result, "save profile edit");
        Check(view.PaneOpen && view.ShownId == secondId && view.Catalog!.Catalog.Items.Single(i => i.Id == secondId).Text("title") == "Upravený název v profilu",
            $"profile stays on {secondId} after save, got {view.ShownId}");
        view.Browse(1);
        Check(view.ShownId == gallery[2].Id, $"Browse(+1) after save advances to {gallery[2].Id}, got {view.ShownId}");
        Press(view, "ArchivistBack");
        session.Settle();
        Check(!view.PaneOpen && view.Selection.Current == originId, $"return to gallery restores valid origin {originId}, got {view.Selection.Current}");
    }

    private static void HeritageRv02BrowseGuard()
    {
        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        string media = Path.Combine(env.Root, "media");
        session.Import(HeritageFixture(media, 12), "Sbírka");
        var view = session.View;
        var gallery = view.Gallery;
        var search = Find<FluentTextBox>(view, "ArchivistSearch");
        var earlier = Find<FluentButton>(view, "ProfilePrevious");
        var later = Find<FluentButton>(view, "ProfileNext");

        // 1. Out-of-results record: IndexOf(ShownId) == -1 => Browse(+1) and Browse(-1) must NOT jump to Results[0].
        search.Text = "Most přes údolí";
        Key(search, Keys.Enter);
        Answered(session);
        view.Pick("P000003");
        Key(gallery, Keys.Enter);
        session.Settle();
        view.StartEdit();
        Find<FluentTextBox>(view.Editor, "ArchivistEdit.title").Text = "Mimo filtr";
        var saveHide = view.SaveDraft();
        session.Await(saveHide);
        Check(saveHide.Result, "save hides record from filter");
        Check(view.ShownId == "P000003" && view.Selection.IndexOf("P000003") < 0, "P000003 is shown outside results");
        Check(!earlier.Enabled && !later.Enabled, "buttons disabled outside results");
        view.Browse(1);
        Check(view.ShownId == "P000003", $"RV-02: Browse(+1) outside results must not jump to Results[0], got {view.ShownId}");
        view.Browse(-1);
        Check(view.ShownId == "P000003", $"RV-02: Browse(-1) outside results must stay on P000003, got {view.ShownId}");

        // 2. Single-result filter: both buttons disabled, Browse does nothing.
        Press(view, "ArchivistBack");
        session.Settle();
        Check(gallery.Count == 1 && gallery[0].Id == "P000009", "single remaining result");
        Key(gallery, Keys.Enter);
        session.Settle();
        Check(!earlier.Enabled && !later.Enabled, "single result disables both buttons");
        view.Browse(1);
        view.Browse(-1);
        Check(view.ShownId == "P000009", "single result stays on P000009");
        Press(view, "ArchivistBack");
        session.Settle();

        // 3. Empty results: profile does not open.
        search.Text = "neexistujici-retezec-xyz";
        Key(search, Keys.Enter);
        Answered(session);
        Check(gallery.Count == 0, "empty results");
        Key(gallery, Keys.Enter);
        session.Settle();
        Check(!view.PaneOpen, "empty results cannot open profile");

        // 4. Normal catalog boundaries: first and last record.
        search.Text = "";
        Key(search, Keys.Enter);
        Answered(session);
        view.Pick(gallery[0].Id);
        Key(gallery, Keys.Enter);
        session.Settle();
        Check(!earlier.Enabled && later.Enabled, "first record button states");
        view.Browse(-1);
        Check(view.ShownId == gallery[0].Id, "Browse(-1) at start stays on first");
        view.Browse(1);
        Check(view.ShownId == gallery[1].Id && earlier.Enabled, "Browse(+1) advances to second");
        Press(view, "ArchivistBack");
        session.Settle();
        view.Pick(gallery[gallery.Count - 1].Id);
        Key(gallery, Keys.Enter);
        session.Settle();
        Check(earlier.Enabled && !later.Enabled, "last record button states");
        view.Browse(1);
        Check(view.ShownId == gallery[gallery.Count - 1].Id, "Browse(+1) at end stays on last");
        Press(view, "ArchivistBack");
        session.Settle();

        // 5. Collection navigation preserves stored order.
        view.Navigate(ArchivistWorkspace.Place.Collections);
        session.Settle();
        Find<Button>(Find<CollectionPortfolio>(view, "CollectionPortfolio"), "Cover.S0001").PerformClick();
        session.Settle();
        Check(gallery.Count == 12 && gallery[0].Id == "P000012" && gallery[1].Id == "P000011", "collection order");
        view.Pick("P000012");
        Key(gallery, Keys.Enter);
        session.Settle();
        view.Browse(1);
        Check(view.ShownId == "P000011", $"collection Browse(+1) expected P000011, got {view.ShownId}");
        Press(view, "ArchivistBack");
        session.Settle();

        // 6. Wishlist navigation works and returns cleanly.
        view.ShowWishlist();
        Answered(session);
        Check(gallery.Count == 2, $"wishlist count {gallery.Count}");
        string w0 = gallery[0].Id, w1 = gallery[1].Id;
        view.Pick(w0);
        Key(gallery, Keys.Enter);
        session.Settle();
        view.Browse(1);
        Check(view.ShownId == w1 && earlier.Enabled && !later.Enabled, $"wishlist Browse(+1) expected {w1}, got {view.ShownId}");
        Press(view, "ArchivistBack");
        session.Settle();
        Check(!view.PaneOpen && view.Selection.Current == w0, "wishlist return restores origin");
    }

    private static void HeritageRv03CollectionContext()
    {
        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        string media = Path.Combine(env.Root, "media");
        session.Import(HeritageFixture(media, 12), "Sbírka");
        var view = session.View;
        var gallery = view.Gallery;

        // 1. In Catalog, select P000001, P000002, P000003 with P000002 as current.
        view.Pick("P000001");
        view.Pick("P000003", toggle: true);
        view.Pick("P000002", toggle: true);
        Check(view.Selection.Count == 3 && view.Selection.Current == "P000002", "initial catalog selection");

        // 2. Open Collection S0001 from portfolio.
        view.Navigate(ArchivistWorkspace.Place.Collections);
        session.Settle();
        Find<Button>(Find<CollectionPortfolio>(view, "CollectionPortfolio"), "Cover.S0001").PerformClick();
        session.Settle();
        Check(gallery.Count == 12 && gallery[0].Id == "P000012", "collection S0001 opened");

        // 3. Edit P000012 inside collection.
        view.Pick("P000012");
        view.StartEdit();
        Find<FluentTextBox>(view.Editor, "ArchivistEdit.title").Text = "Upravený člen kolekce";
        var saveMember = view.SaveDraft();
        session.Await(saveMember);
        Check(saveMember.Result, "edit member inside collection");
        Check(gallery.Count == 12 && gallery[0].Id == "P000012", "member order preserved after edit");

        // 4. Change cover to P000010 inside collection.
        view.Pick("P000010");
        view.ShowOverride = form =>
        {
            if (form is PickCollectionDialog) return DialogResult.OK;
            return DialogResult.OK;
        };
        session.Await(view.CoverSelected());
        view.ShowOverride = null;
        Check(view.Catalog!.Catalog.Collections.First(c => c!["code"]?.GetValue<string>() == "S0001")!["coverPostcardId"]?.GetValue<string>() == "P000010", "cover updated to P000010");

        // 5. Remove P000001 from collection membership.
        view.Pick("P000001");
        view.ShowOverride = _ => DialogResult.OK;
        session.Await(view.UncollectSelected());
        view.ShowOverride = null;
        Check(gallery.Count == 11 && view.Selection.IndexOf("P000001") < 0, "P000001 removed from collection");

        // 6. Delete P000002 (which was _catalogCurrent AND in _catalogSelection!).
        view.Pick("P000002");
        view.ShowOverride = _ => DialogResult.OK;
        session.Await(view.DeleteShown());
        view.ShowOverride = null;
        Check(gallery.Count == 10 && view.Selection.IndexOf("P000002") < 0, "P000002 deleted inside collection");

        // 7. Return to portfolio, then to Catalog.
        Press(view, "PortfolioBack");
        session.Settle();
        Check(Find<CollectionPortfolio>(view, "CollectionPortfolio").Visible, "returned to portfolio");
        view.Navigate(ArchivistWorkspace.Place.Catalog);
        session.Settle();

        // 8. Verify restored catalog matches current index & query, with NO stale or deleted IDs.
        Check(gallery.Count == 11, $"RV-03: catalog must have 11 surviving records, got {gallery.Count}");
        Check(view.Selection.IndexOf("P000002") < 0, "RV-03: deleted P000002 must not be in catalog results");
        Check(view.Selection.IndexOf("P000001") >= 0, "RV-03: uncollected P000001 must still be in catalog");
        Check(view.Catalog!.Catalog.Items.Single(i => i.Id == "P000012").Text("title") == "Upravený člen kolekce", "edited title persisted");
        Check(!view.Selection.Contains("P000002"), "RV-03: deleted P000002 must not be in restored selection");
        Check(view.Selection.Contains("P000001") && view.Selection.Contains("P000003") && view.Selection.Count == 2,
            $"RV-03: surviving selection must be P000001+P000003, got {string.Join(",", view.Selection.Ids)}");
        Check(view.Selection.Current != "P000002" && view.ShownId != "P000002",
            $"RV-03: deleted _catalogCurrent must not leak into Current/ShownId, got Current={view.Selection.Current}, Shown={view.ShownId}");

        // 9. Catalog switch isolation: open a second catalog and verify clean state.
        session.Import(HeritageFixture(Path.Combine(env.Root, "media2"), 4), "Druhý");
        Check(view.Catalog!.Name == "Druhý" && !view.PaneOpen && gallery.Count == 4 && view.Selection.Count == 0,
            "catalog switch resets pane, collection and selection cleanly");
    }
}
