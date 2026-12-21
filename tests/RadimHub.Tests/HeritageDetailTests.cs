using System.Diagnostics;
using ImageFormat = System.Drawing.Imaging.ImageFormat;
using RadimHub.Contracts;
using System.Text.Json.Nodes;
using RadimHub.Archivist;
using RadimHub.Controls;
using RadimHub.Modules.Archivist.UI;

internal static partial class ArchivistTests
{
    /// <summary>
    /// HER-DETAIL: opening the detail of a record and going to the next one, 3 000 records, a fresh module start in each of
    /// three runs, median. Ready means the images of the record are on the screen. Works on the detail before and after
    /// the presentation layout, so that both are measured the same way.
    /// </summary>
    private static void HeritageDetailPerformance()
    {
        string evidence = _screenshots ?? Path.Combine(Path.GetTempPath(), "radimhub-her-detail-perf");
        Directory.CreateDirectory(evidence);
        string media = Path.Combine(evidence, "media-3000");
        string fixture = Path.Combine(media, "fixture.json");
        if (!File.Exists(fixture)) fixture = HeritageFixture(media, 3000);

        var opens = new List<double>();
        var switches = new List<double>();
        using var env = new Env();
        using (var prep = new Session(env, size: new(1280, 860)))
        {
            prep.Import(fixture, "Sbírka");
            prep.View.Store.SetMediaFolder("Sbírka", media);
        }

        static int Sides(ArchivistWorkspace view, string id) =>
            Math.Min(2, RecordImageStrip.ExtractSlots(view.Selection.Results.First(e => e.Id == id).Item).Count(s => s.Role is "front" or "back"));

        for (int run = 1; run <= 3; run++)
        {
            using var session = new Session(env, size: new(1280, 860));
            var view = session.View;
            Pump(() => view.Catalog != null && !view.Busy && view.Selection.Results.Count == 3000, "catalogue loaded");
            view.Pick("P000002");
            session.Settle();
            string next = view.Selection.Results[view.Selection.IndexOf("P000002") + 1].Id;
            int first = Sides(view, "P000002"), second = Sides(view, next);
            Check(first > 0 && second > 0, "records with images");

            var watch = Stopwatch.StartNew();
            Key(view.Gallery, Keys.Enter);
            Pump(() => view.Profile.Item?.Id == "P000002" && view.Profile.PictureCount == first, "detail images");
            view.Profile.Refresh();
            watch.Stop();
            double open = Math.Round(watch.Elapsed.TotalMilliseconds, 2);

            watch.Restart();
            view.Browse(1);
            Pump(() => view.Profile.Item?.Id == next && view.Profile.PictureCount == second, "next record images");
            view.Profile.Refresh();
            watch.Stop();
            double change = Math.Round(watch.Elapsed.TotalMilliseconds, 2);
            opens.Add(open);
            switches.Add(change);
            Console.WriteLine($"run={run} openMs={open:F2} switchMs={change:F2} ({first}+{second} images)");
        }
        opens.Sort();
        switches.Sort();
        string line = $"MEDIAN openMs={opens[1]:F2} switchMs={switches[1]:F2} (open=[{string.Join(", ", opens)}] switch=[{string.Join(", ", switches)}])";
        Console.WriteLine(line);
        File.AppendAllText(Path.Combine(evidence, "detail-perf.txt"), line + Environment.NewLine);
    }

    /// <summary>
    /// HER-DETAIL: 15 synthetic records with every state of the design. P000001 a full landscape postcard in two collections
    /// with correspondence; P000002 portrait; P000003 only the front; P000004 a letter without a picture; P000005 wanted with a
    /// sample; P000006 a letter of 4 pages with an envelope; P000007 a missing file; P000008 a long title with many tags;
    /// P000009 without a place and without post.
    /// </summary>
    internal static string HerDetailFixture(string root)
    {
        string path = HeritageFixture(root, 15);
        var data = JsonNode.Parse(File.ReadAllText(path))!;
        var cards = data["postcards"]!.AsArray();
        JsonObject Card(string id) => cards.Single(c => (string?)c!["id"] == id)!.AsObject();
        void NoImage(JsonObject card, string side) { foreach (string key in card.Select(p => p.Key).Where(k => k.StartsWith("image" + side, StringComparison.Ordinal)).ToArray()) card.Remove(key); }

        var full = Card("P000001");
        full["title"] = "Vzorov – náměstí a kostel";
        full["country"] = "Česko";
        full["location"]!["countryCode"] = "CZ";
        full["location"]!["label"] = "Náměstí u kostela";
        full["location"]!["accuracy"] = "ulice";
        full["documentDetails"] = JsonNode.Parse("""{"sender":"Marie","recipient":"Josef Kolář, Brno","messageText":"Milý Josefe, posílám srdečný pozdrav ze Vzorova. Náměstí je krásné i v dešti. V neděli jsme byli na věži a viděli jsme až k horám, cestou zpět jsme se zastavili u kašny a v cukrárně. Tvoje Marie"}""");
        Card("P000002").Remove("hasStamp");
        NoImage(Card("P000003"), "Back");
        var bare = Card("P000004");
        NoImage(bare, "Front"); NoImage(bare, "Back");
        bare["documentType"] = "letter";
        bare["title"] = "Dopis bratrovi do Příkladova";
        bare["components"] = new JsonArray();
        NoImage(Card("P000005"), "Back");
        var letter = Card("P000006");
        NoImage(letter, "Front"); NoImage(letter, "Back");
        letter["documentType"] = "letter";
        letter["title"] = "Dopis z cest";
        letter["components"] = JsonNode.Parse("""[{"id":"main","componentType":"mainDocument","label":"Dopis","pages":[{"id":"s1","pageLabel":"Strana 1","relativePath":"page1.jpg"},{"id":"s2","pageLabel":"Strana 2","relativePath":"page2.jpg"},{"id":"s3","pageLabel":"Strana 3","relativePath":"page3.jpg"},{"id":"s4","pageLabel":"Strana 4","relativePath":"page4.jpg"}]},{"id":"env","componentType":"envelope","label":"Obálka","pages":[{"id":"o1","pageLabel":"Obálka","relativePath":"envelope.jpg"}]}]""");
        var missing = Card("P000007");
        missing["wishlist"] = false; missing["wishlistNote"] = ""; missing["wishlistSourceUrl"] = "";
        missing["imageFrontRelativePath"] = "chybi.jpg";
        var tagged = Card("P000008");
        tagged["title"] = "Velmi dlouhý název pohlednice s pohledem na hlavní náměstí, radnici, kašnu a kostel svatého Jakuba v letním odpoledni";
        tagged["tags"] = new JsonArray("náměstí", "kostel", "Litografie", "Vzorov", "Dlouhý název štítku", "Hory", "radnice", "kašna", "léto", "procesí");
        var plain = Card("P000009");
        foreach (string key in new[] { "location", "viewHeading", "viewFov", "viewRange", "isPosted", "sentDate", "hasStamp", "isPostmarked", "isFilled" }) plain.Remove(key);
        data["collections"]![1]!["postcardIds"]!.AsArray().Add("P000001");
        File.WriteAllText(path, data.ToJsonString());

        using var font = new Font("Segoe UI", 30, FontStyle.Italic);
        for (int i = 1; i <= 4; i++)
        {
            using var page = new Bitmap(900, 1280);
            using var g = Graphics.FromImage(page);
            g.Clear(Color.FromArgb(250, 245, 232));
            for (int line = 0; line < 14; line++) g.DrawLine(Pens.LightSteelBlue, 70, 200 + line * 70, 830, 200 + line * 70);
            g.DrawString($"Strana {i}\nMilý bratře, píšu z cest…", font, Brushes.MidnightBlue, 80, 80);
            page.Save(Path.Combine(root, $"page{i}.jpg"), ImageFormat.Jpeg);
        }
        using (var envelope = new Bitmap(1500, 900))
        using (var g = Graphics.FromImage(envelope))
        {
            g.Clear(Color.FromArgb(236, 226, 200));
            g.FillRectangle(Brushes.Firebrick, 1220, 70, 170, 200);
            g.DrawString("Pan Karel K.\nPříkladov", font, Brushes.MidnightBlue, 620, 480);
            envelope.Save(Path.Combine(root, "envelope.jpg"), ImageFormat.Jpeg);
        }
        return path;
    }

    /// <summary>Tiles only from a cache: the small map must never ask for a tile.</summary>
    internal sealed class CachedTiles : IMapTileProvider, IMapTileCache
    {
        private readonly byte[] _tile;
        public int Requests, Reads;

        public CachedTiles()
        {
            using var bitmap = new Bitmap(256, 256);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.FromArgb(236, 240, 232));
                using var road = new Pen(Color.FromArgb(255, 255, 255), 6f);
                g.DrawLine(road, 0, 100, 256, 140);
                g.DrawLine(road, 90, 0, 120, 256);
                using var water = new SolidBrush(Color.FromArgb(180, 210, 236));
                g.FillRectangle(water, 180, 0, 40, 256);
            }
            using var stream = new MemoryStream();
            bitmap.Save(stream, ImageFormat.Png);
            _tile = stream.ToArray();
        }

        public Task<byte[]?> GetTileAsync(int z, int x, int y, CancellationToken token = default) { Interlocked.Increment(ref Requests); return Task.FromResult<byte[]?>(null); }
        public byte[]? CachedTile(int z, int x, int y) { Interlocked.Increment(ref Reads); return _tile; }
        public void Dispose() { }
    }

    private static void OpenDetail(ArchivistWorkspace view, string id)
    {
        if (view.PaneOpen) Press(view, "ArchivistBack");
        view.Pick(id);
        Key(view.Gallery, Keys.Enter);
        Pump(() => view.Profile.Item?.Id == id && !view.Profile.Stage.Loading, "detail " + id);
        Application.DoEvents();
    }

    /// <summary>Screenshots in the test host, for working on the layout. The evidence of the candidate comes from turn 13.</summary>
    private static void HeritageDetailHostShots()
    {
        string evidence = _screenshots ?? throw new InvalidOperationException("Specify an evidence directory.");
        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        string media = Path.Combine(env.Root, "media");
        session.Import(HerDetailFixture(media), "Sbírka");
        var view = session.View;
        view.Store.SetMediaFolder("Sbírka", media);
        view.SetTileProvider(new CachedTiles());
        if (view.NoticeText != null) Press(view, "ArchivistDismiss");
        foreach (var theme in new[] { HubTheme.Light, HubTheme.Dark })
        {
            session.Shell.SetTheme(theme);
            string t = theme.ToString().ToLowerInvariant();
            session.Shell.Size = new(1280, 860);
            foreach (var (id, name) in new[] { ("P000001", "detail"), ("P000002", "na-vysku"), ("P000003", "jen-lic"), ("P000004", "bez-snimku"), ("P000005", "hledam"), ("P000006", "vicedilny"), ("P000007", "chybi-soubor"), ("P000008", "dlouhy-nazev"), ("P000009", "bez-mista") })
            {
                OpenDetail(view, id);
                Capture(session.Shell, $"host-{name}-1280-{t}");
            }
            OpenDetail(view, "P000006");
            view.Profile.Stage.Step(1);
            Pump(() => !view.Profile.Stage.Loading, "page 2");
            Capture(session.Shell, $"host-vicedilny-2-1280-{t}");
            OpenDetail(view, "P000001");
            view.Profile.Info.AllFields.Links[0].Start = 0;
            typeof(LinkLabel).GetMethod("OnLinkClicked", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(view.Profile.Info.AllFields, [new LinkLabelLinkClickedEventArgs(view.Profile.Info.AllFields.Links[0])]);
            Application.DoEvents();
            view.Profile.Scroller.AutoScrollPosition = new(0, 100000);
            Application.DoEvents();
            Capture(session.Shell, $"host-vsechna-pole-1280-{t}");
            session.Shell.Size = new(840, 600);
            Application.DoEvents();
            OpenDetail(view, "P000001");
            Capture(session.Shell, $"host-detail-840-{t}");
            view.Profile.Scroller.AutoScrollPosition = new(0, 100000);
            Application.DoEvents();
            Capture(session.Shell, $"host-detail-840-konec-{t}");
            Press(view, "ArchivistBack");
        }
    }

    // ---- HER-DETAIL tests ------------------------------------------------------------------------------------------------

    private static readonly string[] DetailStates = ["P000001", "P000002", "P000003", "P000004", "P000005", "P000006", "P000007", "P000008", "P000009"];

    /// <summary>Whether ••• of the shown record offers the command.</summary>
    private static bool Offers(ArchivistWorkspace view, string name)
    {
        using var menu = view.BuildRecordMenu();
        return menu?.Items.OfType<ToolStripMenuItem>().Any(i => i.Name == name && i.Enabled) == true;
    }

    /// <summary>The print of the shown record: the button of the bar in a wide module, ••• in a narrow one.</summary>
    private static void PrintShown(ArchivistWorkspace view)
    {
        if (Find<FluentButton>(view, "ArchivistPrintRecord").Visible) Press(view, "ArchivistPrintRecord");
        else Menu(view.BuildRecordMenu() ?? throw new InvalidOperationException("no record is shown"), "ProfilePrint");
    }

    private static Session DetailSession(Env env, Size size, CachedTiles? tiles = null)
    {
        var session = new Session(env, size: size);
        string media = Path.Combine(env.Root, "media");
        session.Import(HerDetailFixture(media), "Sbírka");
        session.View.Store.SetMediaFolder("Sbírka", media);
        session.View.SetTileProvider(tiles ?? new CachedTiles());
        if (session.View.NoticeText != null) Press(session.View, "ArchivistDismiss");
        return session;
    }

    private static void Link(LinkLabel link)
    {
        Check(link.Visible && link.Links.Count > 0, link.Name + " is not offered");
        typeof(LinkLabel).GetMethod("OnLinkClicked", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(link, [new LinkLabelLinkClickedEventArgs(link.Links[0])]);
        Application.DoEvents();
    }

    /// <summary>
    /// HER-DETAIL: every state of the design at 1280 × 860 and 840 × 600, 100–200 % (emulated DPI), light and dark, and an
    /// emulated high contrast of the detail at 1280: nothing outside its place, nothing over another, texts whole, one
    /// vertical scroll bar and no horizontal one.
    /// </summary>
    private static void HeritageDetailLayout()
    {
        int states = 0;
        foreach (float scale in ReviewScales)
        {
            using var env = new Env();
            using var dpi = new SystemDpi(scale);
            using var session = DetailSession(env, new((int)(1280 * scale), (int)(860 * scale)));
            var view = session.View;
            var area = Screen.FromControl(session.Shell).WorkingArea;
            foreach (var window in new[] { new Size(1280, 860), new Size(840, 600) })
                foreach (string look in (string[])["light", "dark", "contrast"])
                {
                    if (look == "contrast" && window.Width != 1280) continue;
                    session.Shell.WindowState = FormWindowState.Normal;
                    session.Shell.Size = new(Math.Min(area.Width, (int)(window.Width * scale)), Math.Min(area.Height, (int)(window.Height * scale)));
                    session.Shell.SetTheme(look == "dark" ? HubTheme.Dark : HubTheme.Light);
                    DetailLook.ContrastForTests = look == "contrast";
                    try
                    {
                        foreach (string id in DetailStates)
                        {
                            OpenDetail(view, id);
                            DetailFits(view, $"{id} {window.Width} ×{scale} {look}");
                            states++;
                            if (_screenshots != null && id is "P000001" or "P000005" && (scale is 1f or 2f || look == "contrast"))
                                Capture(session.Shell, $"her-detail-{id}-{window.Width}-{scale * 100:0}-{look}");
                        }
                        // The end of the panel in the small window.
                        OpenDetail(view, "P000001");
                        view.Profile.Scroller.AutoScrollPosition = new(0, int.MaxValue / 4);
                        Application.DoEvents();
                        DetailFits(view, $"the end {window.Width} ×{scale} {look}");
                    }
                    finally { DetailLook.ContrastForTests = false; }
                }
            Press(view, "ArchivistBack");
        }
        Console.WriteLine($"  {states} states checked");
    }

    private static void DetailFits(ArchivistWorkspace view, string state)
    {
        static int Px(Control c, int n) => c.LogicalToDeviceUnits(n);
        void Apart(IReadOnlyList<Control> parts, string where)
        {
            for (int i = 0; i < parts.Count; i++)
                for (int j = i + 1; j < parts.Count; j++)
                    Check(!parts[i].Bounds.IntersectsWith(parts[j].Bounds), $"{parts[i].Name} {parts[i].Bounds} and {parts[j].Name} {parts[j].Bounds} overlap in {where} at {state}");
        }
        void Whole(Control parent, string where)
        {
            foreach (var c in parent.Controls.Cast<Control>().Where(c => c.Visible))
            {
                Check(c.Left >= 0 && c.Right <= parent.ClientSize.Width, $"{c.Name} {c.Bounds} is outside {where} {parent.ClientSize} at {state}");
                if (c is FluentButton button) Check(TextRenderer.MeasureText(button.Text, button.Font).Width <= button.Width, $"{button.Name} does not fit its text at {state}");
            }
        }

        // The bar: 60 px, nothing outside, nothing over another, the texts whole.
        var bar = view.RecordTools;
        Check(bar.Height == Px(bar, 60), $"the bar is {bar.Height} high at {state}");
        var tools = bar.Controls.Cast<Control>().Where(c => c.Visible).ToArray();
        foreach (var c in tools) Check(bar.ClientRectangle.Contains(c.Bounds), $"{c.Name} {c.Bounds} is outside the bar {bar.ClientSize} at {state}");
        Whole(bar, "the bar");
        Apart(tools, "the bar");
        var position = Find<Label>(view, "ProfilePosition");
        if (position.Visible) Check(TextRenderer.MeasureText(position.Text, position.Font).Width <= position.Width, $"„{position.Text}“ does not fit at {state}");
        bool wanted = view.Profile.Item!.IsWishlist;
        Check(Find<Control>(view, "ArchivistEditRecord").Visible != wanted && Find<Control>(view, "ArchivistAcquired").Visible == wanted && Find<Control>(view, "ProfileMore").Visible, $"the actions of the bar at {state}");

        // One vertical scroll bar, no horizontal one, the two columns or one under the other.
        var profile = view.Profile;
        var stage = profile.Stage;
        var info = profile.Info;
        var scroller = profile.Scroller;
        Check(!scroller.HorizontalScroll.Visible, $"a horizontal scroll bar at {state}");
        Check(All(profile).OfType<ScrollableControl>().All(s => s == scroller || !s.Visible || !s.VerticalScroll.Visible), $"a second vertical scroll bar at {state}");
        Check(info.Right <= scroller.ClientSize.Width, $"the panel {info.Bounds} is wider than its place {scroller.ClientSize} at {state}");
        if (profile.Wide)
            Check(stage.Parent == profile && !stage.Bounds.IntersectsWith(scroller.Bounds) && profile.ClientRectangle.Contains(stage.Bounds) && profile.ClientRectangle.Contains(scroller.Bounds), $"the two columns at {state}");
        else
            Check(stage.Parent == scroller && stage.Right <= scroller.ClientSize.Width && info.Top >= stage.Bottom, $"one column at {state}: {stage.Bounds} {info.Bounds}");

        // The pictures: everything in the area, nothing over another, the way to the diagnostics on its card.
        var pieces = stage.Controls.Cast<Control>().Where(c => c.Visible && c != stage.Diagnose).ToArray();
        foreach (var c in pieces) Check(stage.ClientRectangle.Contains(c.Bounds), $"{c.Name} {c.Bounds} is outside the pictures {stage.ClientSize} at {state}");
        Whole(stage, "the pictures");
        Apart(pieces, "the pictures");
        if (stage.Diagnose.Visible) Check(stage.Cards.Any(card => card.Visible && card.Bounds.Contains(stage.Diagnose.Bounds)), $"the diagnostics are not on the card at {state}");
        foreach (var card in stage.Cards.Where(c => c.Visible))
            Check(card.ClientRectangle.Contains(card.ChipBox) && card.ChipBox.Right <= card.Width - Px(card, 44), $"the label of {card.Name} {card.ChipBox} does not fit {card.Size} at {state}");
        if (stage.Switch.Visible) Check(stage.Switch.PreferredWidth <= stage.Switch.Width, $"the sides do not fit at {state}");

        // The panel: the parts one under another, each in its width; lines with whole labels and values.
        var blocks = info.Controls.Cast<Control>().Where(c => c.Visible).OrderBy(c => c.Top).ToArray();
        for (int i = 0; i < blocks.Length; i++)
        {
            Check(blocks[i].Left >= 0 && blocks[i].Right <= info.ClientSize.Width, $"{blocks[i].Name} {blocks[i].Bounds} is outside the panel {info.ClientSize} at {state}");
            if (i > 0) Check(blocks[i].Top >= blocks[i - 1].Bottom, $"{blocks[i - 1].Name} and {blocks[i].Name} overlap at {state}");
        }
        var head = info.Head;
        Check(TextRenderer.MeasureText(head.Heading, head.TitleFont, new(head.TitleBox.Width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl).Height <= head.TitleBox.Height + 1
            && head.TitleBox.Bottom <= head.PlaceBox.Top && head.TagsBox.Bottom <= head.Height, $"the header at {state}");
        foreach (var block in info.Blocks.Where(b => b.Visible))
        {
            foreach (var c in block.Controls.Cast<Control>().Where(c => c.Visible))
                Check(c.Left >= 0 && c.Right <= block.ClientSize.Width && c.Top >= 0 && c.Bottom <= block.ClientSize.Height, $"{c.Name} {c.Bounds} is outside {block.Name} {block.ClientSize} at {state}");
            foreach (var (label, value, line) in block.Places)
            {
                Check(label.Right <= value.Left && value.Right <= block.ClientSize.Width && value.Bottom <= block.ClientSize.Height, $"{block.Name} „{line.Label}“ is outside at {state}");
                if (line.Label.Length > 0) Check(TextRenderer.MeasureText(line.Label, block.Font).Width <= label.Width + 1, $"{block.Name}: the label „{line.Label}“ is cut at {state}");
                if (line.MaxLines == 0) Check(TextRenderer.MeasureText(line.Value.Length == 0 ? " " : line.Value, block.Font, new(value.Width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding).Height <= value.Height + 2, $"{block.Name}: „{line.Value}“ is cut at {state}");
            }
        }
    }

    /// <summary>
    /// HER-DETAIL: no value of a record gets lost. Every line of the record is in a section of the panel or under „Všechna
    /// pole záznamu“; the screen reader and Ctrl+C get the whole text. Sections without data are hidden, a missing value is
    /// „neuvedeno“. The states: only the front, no picture, wanted, pages of a letter, a missing file, the small map.
    /// </summary>
    private static void HeritageDetailContent()
    {
        using var env = new Env();
        var tiles = new CachedTiles();
        using var session = DetailSession(env, new(1280, 860), tiles);
        var view = session.View;
        var profile = view.Profile;
        var stage = profile.Stage;
        var info = profile.Info;
        int lines = 0;
        foreach (var entry in view.Selection.Results.ToArray())
        {
            OpenDetail(view, entry.Id);
            string section = "";
            foreach (var line in profile.Report.Lines)
            {
                if (line.Kind == ReportText.Kind.Section) { section = line.Text; continue; }
                if (line.Kind == ReportText.Kind.Title) continue;
                string key = line.Kind == ReportText.Kind.Pair ? line.Text : "!" + line.Text;
                bool above = info.ShownKeys.Contains(RecordSheet.Key(section, key));
                bool rest = info.Rest.Cards.Any(card => card.Rows.Any(r => r.Kind == line.Kind && r.Label == line.Text && r.Value == line.Value));
                Check(above != rest, $"{entry.Id}: „{section} / {line.Text}: {line.Value}“ is {(above ? "shown twice" : "nowhere")}");
                lines++;
            }
            Check(info.Text == profile.Report.ToString() && info.AccessibleRole == AccessibleRole.Document, entry.Id + ": the screen reader gets the whole text");
            foreach (var tile in info.Tiles) Check(tile.Known || tile.Value == "neuvedeno", $"{entry.Id}: {tile.Label} is „{tile.Value}“ without a value");
        }
        Console.WriteLine($"  {lines} lines of 15 records found in the detail");

        // Ctrl+C copies the whole text.
        OpenDetail(view, "P000001");
        Key(info, Keys.Control | Keys.C);
        string copied = "";
        for (int i = 0; i < 10 && copied.Length == 0; i++) try { copied = Clipboard.GetText(); } catch (System.Runtime.InteropServices.ExternalException) { Thread.Sleep(50); }
        Check(copied == profile.Report.ToString(), "Ctrl+C copies the whole text");

        // The full record: collections, post, place with the small map only from the cache, correspondence, notes.
        Check(info.Chips.Count == 2 && info.Chips.Any(c => c.Count.EndsWith("titulní", StringComparison.Ordinal)) && info.Blocks.All(b => b.Name == "SheetWanted" || b.Visible), "the sections of a full record");
        Pump(() => info.MapFromCache, "the small map");
        Check(tiles.Requests == 0 && tiles.Reads > 0, $"the small map asked the network {tiles.Requests}×");
        Check(info.Tiles.Select(t => t.Value).SequenceEqual(["4. 7. 1912", "Ano", "Ano", "Ano"]), "post " + string.Join(", ", info.Tiles.Select(t => t.Value)));
        Check(info.Head.AccessibleDescription!.Contains("Česko (CZ)", StringComparison.Ordinal), "the country with its code: " + info.Head.AccessibleDescription);

        // A missing value: „neuvedeno“.
        OpenDetail(view, "P000002");
        Check(info.Tiles.Single(t => t.Label == "Známka") is { Known: false, Value: "neuvedeno" }, "a missing stamp");

        // Only the front: the narrow invitation, not half of the area.
        OpenDetail(view, "P000003");
        Check(stage.Cards.Count(c => c.Visible) == 1 && stage.Prompt.Visible && stage.Prompt.Width < stage.Cards[0].Width / 2, "only the front");

        // No picture: the quiet state with the way to the editor.
        OpenDetail(view, "P000004");
        Check(profile.PictureCount == 0 && stage.Cards.All(c => !c.Visible) && stage.AddImage.Visible && !stage.Switch.Visible, "no picture");
        stage.AddImage.PerformClick();
        session.Settle();
        Check(view.Editing, "the way to the editor");
        Find<FluentButton>(view, "ArchivistCancelEdit").PerformClick();
        session.Settle();

        // Wanted: HLEDÁM, the source and the note, Získáno instead of Upravit, Upravit in •••.
        OpenDetail(view, "P000005");
        var wanted = info.Blocks.Single(b => b.Name == "SheetWanted");
        Check(wanted.Visible && wanted.Places.Any(p => p.Line.Label == "Zdroj") && info.Head.AccessibleDescription!.Contains("hledám", StringComparison.Ordinal), "the wanted sections");
        Check(Find<Control>(view, "ArchivistAcquired").Visible && !Find<Control>(view, "ArchivistEditRecord").Visible && Offers(view, "ProfileEdit"), "Získáno instead of Upravit");
        Check(stage.Cards.Single(c => c.Visible).Chip == "Ukázka", "the sample of a wanted record");

        // Pages of a letter: one page at a time, the arrows, the keys, the tiles.
        OpenDetail(view, "P000006");
        Check(stage.Views.Count == 5 && stage.Tiles.Count == 5 && stage.Cards.Count(c => c.Visible) == 1 && stage.Cards[0].Chip == "Strana 1 z 4", $"the pages: {stage.Views.Count} views, chip {stage.Cards[0].Chip}");
        Check(!Find<FluentButton>(stage, "StagePrevious").Enabled && Find<FluentButton>(stage, "StageNext").Enabled, "the arrows on the first page");
        Find<FluentButton>(stage, "StageNext").PerformClick();
        Pump(() => !stage.Loading);
        Check(stage.ViewIndex == 1 && stage.Cards[0].Chip == "Strana 2 z 4", "the next page");
        Key(stage.Cards[0], Keys.Right);
        Pump(() => !stage.Loading);
        Key(stage.Cards[0], Keys.Left);
        Pump(() => !stage.Loading);
        Check(stage.ViewIndex == 1, "← and → over the pages");
        Key(stage.Tiles[4], Keys.Enter);
        Pump(() => !stage.Loading);
        Check(stage.ViewIndex == 4 && profile.PictureCount == 1 && !Find<FluentButton>(stage, "StageNext").Enabled, "the envelope");

        // A missing file: said on its card, the way to the diagnostics.
        OpenDetail(view, "P000007");
        var broken = stage.Cards.Single(c => c.Visible && c.Failed);
        Check(broken.Image == null && stage.Diagnose.Visible && broken.Status.Length > 0, "a missing file");

        // Without a place: no Lokalita, Na mapě off.
        OpenDetail(view, "P000009");
        Check(!info.Blocks.Single(b => b.Name == "SheetPlace").Visible && !info.Blocks.Single(b => b.Name == "SheetPost").Visible && !Find<FluentButton>(view, "ProfileOnMap").Enabled, "without a place and post");
        Press(view, "ArchivistBack");
    }

    /// <summary>
    /// HER-DETAIL: back to the gallery with its filter, order, selection, page and place; „N z M“ and the ends; the sides;
    /// the zoom; „Všechna pole záznamu“; Na mapě; the bar narrower than 1000 and 700 px; Tab and the names of all stops.
    /// </summary>
    private static void HeritageDetailNavigation()
    {
        using (var env = new Env())
        using (var session = new Session(env, size: new(1280, 860)))
        {
            session.Import(Many(env, 650), "Mnoho");
            var view = session.View;
            var gallery = view.Gallery;
            view.Ask(view.Query with { Gps = false, Sort = CatalogSort.NewestFirst });
            Answered(session);
            Check(gallery.Pages == 2, $"two pages of {view.Selection.Results.Count}");
            gallery.GoToPage(1);
            Application.DoEvents();
            string pick = view.Selection.Results[340].Id;
            view.Pick(pick);
            gallery.AutoScrollPosition = new(0, gallery.Shown(40).Top - gallery.AutoScrollPosition.Y - 100);
            Application.DoEvents();
            var query = view.Query;
            var anchor = gallery.CaptureAnchor();
            Key(gallery, Keys.Enter);
            Pump(() => view.PaneOpen && view.Profile.Item?.Id == pick, "the detail");
            var crumb = Find<RecordCrumb>(view, "ProfileCrumb");
            Check(crumb.Root == "Katalog" && crumb.Filter.StartsWith("Filtr: ", StringComparison.Ordinal) && crumb.Id == pick, $"where: {crumb.Root} / {crumb.Filter} / {crumb.Id}");
            Check(Find<Label>(view, "ProfilePosition").Text == $"341 z {view.Selection.Results.Count}", Find<Label>(view, "ProfilePosition").Text);
            Press(view, "ArchivistBack");
            session.Settle();
            Check(!view.PaneOpen && gallery.Visible && Equals(view.Query, query) && gallery.Page == 1 && view.Selection.Current == pick && view.Selection.Count == 1 && gallery.CaptureAnchor() == anchor,
                $"back: page {gallery.Page}, current {view.Selection.Current}, {gallery.CaptureAnchor()} expected {anchor}");
            // Browsed in the detail: back where the detail was opened, as before HER-DETAIL (the selection and the place stay).
            Key(gallery, Keys.Enter);
            Pump(() => view.PaneOpen, "the detail again");
            Press(view, "ProfileNext");
            Press(view, "ProfileNext");
            string ended = view.Selection.Results[342].Id;
            Check(view.Profile.Item?.Id == ended && Find<Label>(view, "ProfilePosition").Text == $"343 z {view.Selection.Results.Count}", "browsed twice");
            Press(view, "ArchivistBack");
            session.Settle();
            Check(view.Selection.Current == pick && gallery.Page == 1 && gallery.CaptureAnchor() == anchor && Equals(view.Query, query),
                $"back after browsing: current {view.Selection.Current} expected {pick}, page {gallery.Page}, {gallery.CaptureAnchor()} expected {anchor}");
            // The ends of the result.
            view.Pick(view.Selection.Results[^1].Id);
            Key(gallery, Keys.Enter);
            Pump(() => view.PaneOpen, "the last one");
            Check(!Find<FluentButton>(view, "ProfileNext").Enabled && Find<FluentButton>(view, "ProfilePrevious").Enabled, "the end of the result");
            Press(view, "ArchivistBack");
        }

        using (var env = new Env())
        using (var session = DetailSession(env, new(1280, 860)))
        {
            var view = session.View;
            var profile = view.Profile;
            var stage = profile.Stage;
            var info = profile.Info;
            OpenDetail(view, "P000001");

            // The sides: both, only the front, only the back; the arrows of the keyboard too.
            Check(stage.Switch.Visible && stage.Cards.Count(c => c.Visible) == 2, "both sides");
            stage.Switch.Select(1, true);
            Pump(() => !stage.Loading);
            Check(stage.Shown == RecordStage.Sides.Front && stage.Cards.Single(c => c.Visible).Slot!.Role == "front", "only the front");
            Key(stage.Switch, Keys.Right);
            Pump(() => !stage.Loading);
            Check(stage.Shown == RecordStage.Sides.Back && stage.Cards.Single(c => c.Visible).Slot!.Role == "back", "only the back");
            stage.Switch.Select(0, true);
            Pump(() => !stage.Loading && profile.PictureCount == 2);

            // The zoom: the viewer of the module on the side that was clicked.
            int? shown = null;
            var asked = Answers(session, On<ImageViewerForm>(v => { Pump(() => v.HasImage); shown = v.CurrentIndex; Press(v, "ViewerClose"); }));
            Key(stage.Cards[1], Keys.Enter);
            asked();
            Check(shown == 1, $"the back enlarged, {shown}");

            // „Všechna pole záznamu“ opens the rest and closes it again.
            Check(!info.Expanded && !info.Rest.Visible, "the rest is closed");
            Link(info.AllFields);
            Check(info.Expanded && info.Rest.Visible && info.Rest.Cards.Count > 0 && info.AllFields.Text == "Skrýt další pole", "the rest is open");
            Link(info.AllFields);
            Check(!info.Expanded && !info.Rest.Visible, "the rest closed again");

            // Tab: the bar, the pictures, the panel; every stop has a name.
            var stops = new List<Control>();
            bool Inside(Control c, Control root) { for (var p = c; p != null; p = p.Parent) if (p == root) return true; return false; }
            int Group(Control c) => Inside(c, view.RecordTools) ? 0 : Inside(c, stage) ? 1 : Inside(c, profile.Scroller) ? 2 : -1;
            for (Control? c = session.Shell.GetNextControl(view.RecordTools, true); c != null; c = session.Shell.GetNextControl(c, true))
            {
                int group = Group(c);
                if (group < 0) { if (stops.Count > 0 && Group(stops[^1]) == 2) break; continue; }
                if (c.CanSelect && c.TabStop) stops.Add(c);
            }
            string order = string.Join(", ", stops.Select(c => c.Name));
            Check(stops.Select(Group).Zip(stops.Select(Group).Skip(1)).All(p => p.First <= p.Second), "the order of Tab: " + order);
            foreach (string name in (string[])["ArchivistBack", "ProfileNext", "ProfileOnMap", "ArchivistPrintRecord", "ArchivistEditRecord", "ProfileMore", "StageSides", "StageCard0", "StageCard1", "StagePart0", "RecordSheet", "SheetOnMap", "SheetAllFields"])
                Check(stops.Any(c => c.Name == name), $"{name} is not reached by Tab: {order}");
            Check(stops.Count(c => c.Name.StartsWith("SheetCollection.", StringComparison.Ordinal)) == 2, "the collections are not reached by Tab: " + order);
            Check(!stops.Any(c => c is HeadBlock or FactBlock or RecordStage or RecordCrumb), "Tab stops on a group without a command: " + order);
            foreach (var stop in stops) Check(!string.IsNullOrWhiteSpace(stop.AccessibleName ?? stop.Text), $"{stop.Name} has no name");

            // Na mapě: the map with the record.
            Press(view, "ProfileOnMap");
            Pump(() => view.Shown == ArchivistWorkspace.Place.Map, "the map");
            view.Navigate(ArchivistWorkspace.Place.Catalog);
            session.Settle();

            // Narrower than 1000 px: Na mapě and Tisk in •••; narrower than 700 px: only ‹ and the ID.
            OpenDetail(view, "P000001");
            Check(!Offers(view, "ProfileOnMapMenu") && Offers(view, "ProfileDelete") && Offers(view, "ProfileLocation"), "••• of the full bar");
            session.Shell.Size = new(1180, 780);
            Application.DoEvents();
            Check(view.RecordTools.Width < 1000 && !Find<Control>(view, "ProfileOnMap").Visible && !Find<Control>(view, "ArchivistPrintRecord").Visible && Offers(view, "ProfileOnMapMenu") && Offers(view, "ProfilePrint"), "••• of the narrow bar");
            session.Shell.Size = new(840, 600);
            Application.DoEvents();
            var crumb = Find<RecordCrumb>(view, "ProfileCrumb");
            Check(Find<FluentButton>(view, "ArchivistBack").Text == "‹" && crumb.Root == "" && crumb.Id == "P000001" && Find<FluentButton>(view, "ArchivistBack").AccessibleName == "Zpět: Katalog", "the smallest bar");
            Press(view, "ArchivistBack");
        }
    }
}
