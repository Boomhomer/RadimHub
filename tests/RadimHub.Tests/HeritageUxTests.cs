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
            var pages = Find<FluentComboBox>(profile, "ProfilePages");
            Check(pages.Items.Count == 2, "component page");
            pages.SelectedIndex = 1;
            Pump(() => profile.PictureCount == 1);
            pages.SelectedIndex = 0;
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
}
