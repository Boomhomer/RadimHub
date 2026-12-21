using RadimHub.Archivist;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.Archivist.UI;

internal static partial class ArchivistTests
{
    // ---- HER-12-REVIEW-FIX (FIX-05): what is really drawn, at 100–200 %, light and dark, smallest, usual and maximized window ----

    private static readonly float[] ReviewScales = [1f, 1.25f, 1.5f, 2f];

    /// <summary>Each of the three windows of the matrix, applied to the shell.</summary>
    private static IEnumerable<(string Name, Action Apply)> ReviewWindows(Session session, float scale)
    {
        var area = Screen.FromControl(session.Shell).WorkingArea;
        yield return ("min", () => { session.Shell.WindowState = FormWindowState.Normal; session.Shell.Size = session.Shell.MinimumSize; });
        yield return ("1280", () => { session.Shell.WindowState = FormWindowState.Normal; session.Shell.Size = new(Math.Min(area.Width, (int)(1280 * scale)), Math.Min(area.Height, (int)(860 * scale))); });
        yield return ("max", () => session.Shell.WindowState = FormWindowState.Maximized);
    }

    private static Session ReviewSession(Env env, float scale)
    {
        var session = new Session(env, size: new((int)(1180 * scale), (int)(780 * scale)));
        string media = Path.Combine(env.Root, "media");
        session.Import(Her12Fixture(media), "Sbírka");
        session.View.Store.SetMediaFolder("Sbírka", media);
        if (session.View.NoticeText != null) Press(session.View, "ArchivistDismiss");
        return session;
    }

    private static Bitmap Rendered(Control control)
    {
        var bitmap = new Bitmap(Math.Max(1, control.Width), Math.Max(1, control.Height));
        control.DrawToBitmap(bitmap, new(Point.Empty, control.Size));
        return bitmap;
    }

    private static bool Near(Color a, Color b) => Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) <= 24;

    /// <summary>Nothing is drawn in the band: every pixel has the colour of the surface.</summary>
    private static void Empty(Bitmap bitmap, Rectangle band, Color surface, string what)
    {
        band.Intersect(new(Point.Empty, bitmap.Size));
        for (int y = band.Top; y < band.Bottom; y++)
            for (int x = band.Left; x < band.Right; x++)
                if (!Near(bitmap.GetPixel(x, y), surface)) throw new InvalidOperationException($"{what}: something is drawn at {x},{y} in {band} ({bitmap.GetPixel(x, y)} on {surface})");
    }

    /// <summary>Something is drawn in the box: not every pixel has the colour of the surface.</summary>
    private static bool Inked(Bitmap bitmap, Rectangle box, Color surface)
    {
        box.Intersect(new(Point.Empty, bitmap.Size));
        for (int y = box.Top; y < box.Bottom; y++)
            for (int x = box.Left; x < box.Right; x++)
                if (!Near(bitmap.GetPixel(x, y), surface)) return true;
        return false;
    }

    private static bool Fits(string text, Font font, Rectangle box, bool wrap) =>
        TextRenderer.MeasureText(text.Length == 0 ? " " : text, font, new(Math.Max(1, box.Width), int.MaxValue),
            (wrap ? TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl : TextFormatFlags.SingleLine) | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Height <= box.Height + 1;

    // ---- FIX-01 and FIX-02 ------------------------------------------------------------------------------------------------

    private static void Her12ReviewGallery()
    {
        foreach (float scale in ReviewScales)
        {
            using var env = new Env();
            using var dpi = new SystemDpi(scale);
            using var session = ReviewSession(env, scale);
            var view = session.View;
            var gallery = view.Gallery;
            var size = Find<FluentSlider>(view, "ArchivistCardSize");
            int checkedCards = 0;
            foreach (var (window, apply) in ReviewWindows(session, scale))
                foreach (HubTheme theme in Enum.GetValues<HubTheme>())
                {
                    apply();
                    session.Shell.SetTheme(theme);
                    foreach (string place in (string[])["katalog", "kolekce", "hledam"])
                    {
                        view.Navigate(false);
                        view.Ask(new());
                        session.Settle();
                        if (place == "kolekce") { view.Navigate(ArchivistWorkspace.Place.Collections); Find<Button>(view, "Cover.S0001").PerformClick(); }
                        if (place == "hledam") view.ShowWishlist();
                        session.Settle();
                        foreach (int percent in new[] { GalleryPreferences.SmallestCard, 100, GalleryPreferences.LargestCard })
                        {
                            size.Value = percent;
                            Application.DoEvents();
                            string state = $"{place} {percent} % {window} ×{scale} {theme}";
                            checkedCards += GalleryCards(view, gallery, state, scale);
                            if (place != "kolekce") SelectionBar(view, state);
                            if (_screenshots != null && percent == 100 && window == "1280" && scale is 1f or 2f) Capture(session.Shell, $"her12-review-{place}-{scale * 100:0}-{theme.ToString().ToLowerInvariant()}");
                        }
                        if (place == "kolekce") Press(view, "PortfolioBack");
                    }
                }
            Console.WriteLine($"  ×{scale}: {checkedCards} cards checked, {_drawnCards} of them in their pixels");
            _drawnCards = 0;
            size.Value = 100;
        }
    }

    /// <summary>Every visible card: its parts inside the padding, none over another, the text where it should be and nothing below it.</summary>
    private static int GalleryCards(ArchivistWorkspace view, GalleryView gallery, string state, float scale)
    {
        gallery.AutoScrollPosition = Point.Empty;
        Application.DoEvents();
        using var bitmap = Rendered(gallery);
        int count = 0, drawn = 0;
        for (int i = 0; i < gallery.Count; i++)
        {
            var parts = gallery.CardLayout(i);
            if (parts.Card.Top >= gallery.ClientSize.Height) break;
            // A card higher than the gallery (the smallest window, the largest cards) is checked in its geometry only.
            bool whole = parts.Card.Bottom <= gallery.ClientSize.Height;
            var item = gallery[i].Item;
            string at = $"{item.Id} at {state}";
            var named = new (string Name, Rectangle Box)[]
            {
                ("header", parts.WantedHeader), ("band", parts.Band), ("id", parts.Id), ("flip", parts.Flip), ("tick", parts.Tick), ("title", parts.Title),
                ("info", parts.Info), ("stamp", parts.Stamp), ("tags", parts.Tags), ("source", parts.Source), ("note", parts.Note), ("acquire", parts.Acquire)
            }.Where(p => !p.Box.IsEmpty).ToArray();
            foreach (var (name, box) in named)
            {
                Check(parts.Inner.Contains(box), $"{name} {box} is outside the padding {parts.Inner} of {at}");
                foreach (var (other, second) in named) Check(name == other || !box.IntersectsWith(second), $"{name} {box} overlaps {other} {second} of {at}");
            }
            Check(parts.Inner.Left - parts.Card.Left >= 10 * scale && parts.Card.Bottom - parts.Inner.Bottom >= 10 * scale, $"too little padding of {at}: {parts.Inner} in {parts.Card}");
            using (var bold = new Font(gallery.Font, FontStyle.Bold)) Check(Fits(CatalogText.OneLine(item.Id, 60), bold, parts.Id, false), $"the ID does not fit {parts.Id} of {at}");
            Check(GalleryView.OwnTitle(item).Length == 0 == parts.Title.IsEmpty, $"a line for an empty title, or none for a title, of {at}");
            if (parts.Title.IsEmpty) Check(parts.Info.Top <= parts.Id.Bottom + (int)(10 * scale), $"an empty title keeps its line in {at}");
            count++;
            if (!whole) continue;
            // The surface of the card, read in its left padding next to the tags.
            Color surface = bitmap.GetPixel(parts.Card.Left + (int)(7 * scale), parts.Tags.Top + 1);
            int last = named.Max(p => p.Box.Bottom);
            Empty(bitmap, Rectangle.FromLTRB(parts.Inner.Left, last + 1, parts.Inner.Right, parts.Card.Bottom - (int)(8 * scale)), surface, "below the content of " + at);
            Empty(bitmap, Rectangle.FromLTRB(parts.Inner.Left, parts.Info.Bottom + 1, parts.Inner.Right, parts.Tags.Top - 1), surface, "between the text and the tags of " + at);
            Check(Inked(bitmap, parts.Id, surface), "the ID is not drawn in " + at);
            if (GalleryView.Info(item).Length > 0) Check(Inked(bitmap, parts.Info, surface), "the description is not drawn in " + at);
            if (!parts.Title.IsEmpty) Check(Inked(bitmap, parts.Title, surface), "the title is not drawn in " + at);
            if (item.Tags.Any()) Check(Inked(bitmap, parts.Tags, surface), "the tags are not drawn in " + at);
            drawn++;
        }
        Check(count > 0, "no card is seen at " + state);
        _drawnCards += drawn;
        return count;
    }

    private static int _drawnCards;

    /// <summary>FIX-02: the counter and the button are always in the top bar, the button is only disabled without a selection.</summary>
    private static void SelectionBar(ArchivistWorkspace view, string state)
    {
        var tools = Find<Control>(view, "ArchivistTools");
        var chosen = Find<Label>(view, "ArchivistSelected");
        var clear = Find<FluentButton>(view, "ArchivistClearSelection");
        foreach (Control control in new Control[] { chosen, clear })
        {
            Check(control.Visible && tools.Contains(control), $"{control.Name} is not in the top bar at {state}");
            var bounds = tools.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
            Check(tools.ClientRectangle.Contains(bounds), $"{control.Name} is clipped at {state}: {bounds} in {tools.ClientSize}");
        }
        Check(TextRenderer.MeasureText(clear.Text, clear.Font).Width <= clear.Width && clear.Enabled == view.Selection.Count > 0, $"the clear button at {state}: {clear.Enabled}, {view.Selection.Count}");
        Check(!Find<Control>(view, "ArchivistGalleryFoot").Contains(clear), "the clear button stayed in the foot");
        foreach (var control in tools.Controls.Cast<Control>().Where(c => c.Visible))
            foreach (var other in tools.Controls.Cast<Control>().Where(c => c.Visible && c != control))
                Check(!control.Bounds.IntersectsWith(other.Bounds), $"{control.Name} {control.Bounds} overlaps {other.Name} {other.Bounds} at {state}");
    }

    // ---- FIX-03 -----------------------------------------------------------------------------------------------------------

    private static readonly string[] ReviewRecords = ["P000002", "P000003", "P000008", "P000009", "P000010"];

    private static void Her12ReviewProfile()
    {
        foreach (float scale in ReviewScales)
        {
            using var env = new Env();
            using var dpi = new SystemDpi(scale);
            using var session = ReviewSession(env, scale);
            var view = session.View;
            var profile = view.Profile;
            foreach (var (window, apply) in ReviewWindows(session, scale))
                foreach (HubTheme theme in Enum.GetValues<HubTheme>())
                {
                    apply();
                    session.Shell.SetTheme(theme);
                    foreach (string id in ReviewRecords)
                    {
                        view.Pick(id);
                        Key(view.Gallery, Keys.Enter);
                        Application.DoEvents();
                        string state = $"{id} {window} ×{scale} {theme}";
                        Check(profile.Visible && profile.Item?.Id == id, "the profile is not open for " + state);
                        CheckProfile(view, profile, state, scale, theme == HubTheme.Dark);
                        if (_screenshots != null && window == "1280" && scale is 1f or 2f && id is "P000009" or "P000010")
                            Capture(session.Shell, $"her12-review-detail-{id}-{scale * 100:0}-{theme.ToString().ToLowerInvariant()}");
                        Press(view, "ArchivistBack");
                    }
                }
        }
    }

    private static void CheckProfile(ArchivistWorkspace view, RecordProfile profile, string state, float scale, bool dark)
    {
        var item = profile.Item!;
        var report = view.DetailReport;
        var sheet = profile.Sheet;
        // Everything once: the header has the title, the ID, the type and the tags, the sections all the rest.
        var heading = Find<Label>(profile, "ProfileHeading");
        var eyebrow = Find<Label>(profile, "ProfileEyebrow");
        Check(heading.Text == CatalogText.Title(item) && eyebrow.Text.Contains(item.Id, StringComparison.Ordinal) && eyebrow.Text.Contains(CatalogText.Type(item), StringComparison.Ordinal), $"the header of {state}: {eyebrow.Text} / {heading.Text}");
        var expected = report.Lines.Where(l => l.Kind is not (ReportText.Kind.Title or ReportText.Kind.Section) && !(l.Kind == ReportText.Kind.Pair && RecordProfile.ShownAbove.Contains(l.Text))).ToList();
        var shown = sheet.Cards.SelectMany(c => c.Rows).ToList();
        Check(shown.Count == expected.Count && expected.All(e => shown.Contains(new(e.Kind, e.Text, e.Value))), $"the sections of {state} do not show the data: {shown.Count} of {expected.Count}");
        Check(!shown.Any(r => r.Kind == ReportText.Kind.Pair && (r.Value == item.Id || RecordProfile.ShownAbove.Contains(r.Label))), "the header data are repeated in " + state);
        Check(sheet.Cards.Select(c => c.Heading).Distinct().Count() == sheet.Cards.Count, "a section twice in " + state);
        Check(!All(profile).OfType<TextBoxBase>().Any() && !All(profile).OfType<ScrollableControl>().Any(c => c.VerticalScroll.Visible), "a second scroll bar in " + state);
        // The header: nothing cut off, the tags whole.
        var hero = Find<Panel>(profile, "ProfileHero");
        foreach (var label in new[] { eyebrow, heading })
        {
            Check(hero.ClientRectangle.Contains(label.Bounds), $"{label.Name} {label.Bounds} is out of the header {hero.Size} in {state}");
            Check(Fits(label.Text, label.Font, label.ClientRectangle, true), $"{label.Name} is cut in {state}: {label.Size}");
        }
        var tags = Find<Panel>(profile, "ProfileTags");
        if (item.Tags.Any()) Check(tags.Visible && hero.ClientRectangle.Contains(tags.Bounds) && tags.Height >= profile.TagsNeeded, $"tags cut in {state}: {tags.Height} < {profile.TagsNeeded}");
        int sides = Enumerable.Range(0, 2).Count(i => Find<PictureBox>(profile, "ProfileSide" + i).Visible);
        Check(sides == (item.Id == "P000008" ? 1 : 2), $"{sides} image places in {state}");
        // The sections: inside their cards, none over another, every text whole and really drawn.
        using var bitmap = Rendered(sheet);
        var tokens = new DialogTheme(dark).Tokens;
        var cards = sheet.Cards;
        foreach (var card in cards)
        {
            string at = $"{card.Heading} in {state}";
            Check(card.Bounds.Right <= sheet.Width && card.Bounds.Bottom <= sheet.Height, $"{at}: {card.Bounds} out of {sheet.Size}");
            foreach (var other in cards) Check(card == other || !card.Bounds.IntersectsWith(other.Bounds), $"{at} overlaps {other.Heading}");
            Color surface = bitmap.GetPixel(card.Bounds.Left + (int)(6 * scale), card.Bounds.Top + card.Bounds.Height / 2);
            Check(Near(surface, tokens.Panel), $"{at}: the card is {surface}, not {tokens.Panel}");
            var boxes = card.Places.SelectMany(p => new[] { p.Label, p.Value }).Where(b => !b.IsEmpty).ToList();
            foreach (var box in boxes)
            {
                Check(Rectangle.Inflate(card.Bounds, -(int)(10 * scale), -(int)(10 * scale)).Contains(box), $"{at}: {box} touches the edge of {card.Bounds}");
                foreach (var second in boxes) Check(box == second || !box.IntersectsWith(second), $"{at}: {box} overlaps {second}");
            }
            for (int i = 0; i < card.Rows.Count; i++)
            {
                var (row, (label, value)) = (card.Rows[i], card.Places[i]);
                string text = row.Kind == ReportText.Kind.Pair ? row.Value : row.Label;
                Check(Fits(text, sheet.Font, value, true) && (label.IsEmpty || Fits(row.Label, sheet.Font, label, true)), $"{at}: „{CatalogText.OneLine(text, 40)}“ is cut in {value}");
                if (text.Trim().Length > 0) Check(Inked(bitmap, value, surface), $"{at}: „{CatalogText.OneLine(text, 40)}“ is not drawn");
            }
            Empty(bitmap, Rectangle.FromLTRB(card.Bounds.Left + (int)(12 * scale), boxes.Max(b => b.Bottom) + 1, card.Bounds.Right - (int)(12 * scale), card.Bounds.Bottom - (int)(4 * scale)), surface, "below the last line of " + at);
        }
        // The end of the data can be scrolled to.
        profile.AutoScrollPosition = new(0, profile.DisplayRectangle.Height);
        Application.DoEvents();
        var end = profile.RectangleToClient(sheet.RectangleToScreen(new(0, 0, sheet.Width, sheet.Height)));
        Check(end.Bottom <= profile.ClientSize.Height && end.Bottom > 0, $"the end of the data is not reachable in {state}: {end} in {profile.ClientSize}");
        profile.AutoScrollPosition = Point.Empty;
    }

    // ---- FIX-04 -----------------------------------------------------------------------------------------------------------

    private static void Her12ReviewEditor()
    {
        foreach (float scale in ReviewScales)
        {
            using var env = new Env();
            using var dpi = new SystemDpi(scale);
            using var session = ReviewSession(env, scale);
            var view = session.View;
            foreach (var (window, apply) in ReviewWindows(session, scale))
                foreach (HubTheme theme in Enum.GetValues<HubTheme>())
                {
                    apply();
                    session.Shell.SetTheme(theme);
                    foreach (string id in (string[])["P000009", "P000008", ""])
                    {
                        if (id.Length > 0) { view.Pick(id); view.StartEdit(); }
                        else Press(view, "ArchivistCreate");
                        Application.DoEvents();
                        string state = $"{(id.Length > 0 ? id : "nový")} {window} ×{scale} {theme}";
                        Check(view.Editing, "not editing " + state);
                        CheckForm(view, state, scale);
                        CheckCards(view, state, scale);
                        if (_screenshots != null && window == "1280" && scale is 1f or 2f && id == "P000009")
                            Capture(session.Shell, $"her12-review-editor-{scale * 100:0}-{theme.ToString().ToLowerInvariant()}");
                        session.Await(view.LeaveDraft());
                    }
                }
        }
    }

    /// <summary>The cards of the editor: inside the form, none over another, the images in their card, the end reachable.</summary>
    private static void CheckCards(ArchivistWorkspace view, string state, float scale)
    {
        var fields = Find<Panel>(view.Editor, "ArchivistEditorFields");
        var content = fields.Controls[0];
        var cards = content.Controls.Cast<Control>().Where(c => c.Visible && c.Name.StartsWith("ArchivistEditorCard.", StringComparison.Ordinal)).ToArray();
        Check(cards.Length >= 4, $"{cards.Length} cards at {state}");
        var media = cards.Single(c => c.Name == "ArchivistEditorCard.media");
        foreach (var slot in new[] { view.Editor.FrontSlot, view.Editor.BackSlot })
            Check(slot.Parent == media && slot.Visible && media.ClientRectangle.Contains(slot.Bounds) && slot.Height >= slot.HeightFor(slot.Width), $"{slot.Name} {slot.Bounds} in the images {media.Size} at {state}");
        using var bitmap = Rendered(content);
        foreach (var card in cards)
        {
            Color surface = bitmap.GetPixel(card.Left + (int)(6 * scale), card.Top + card.Height / 2);
            Check(Near(surface, card.BackColor), $"{card.Name} is drawn {surface}, not {card.BackColor} at {state}");
            int last = card.Controls.Cast<Control>().Where(c => c.Visible).Max(c => c.Bottom);
            Check(card.Height - last >= 10 * scale, $"{card.Name}: no padding below its content at {state}: {last} of {card.Height}");
            Empty(bitmap, Rectangle.FromLTRB(card.Left + (int)(12 * scale), card.Top + last + 1, card.Right - (int)(12 * scale), card.Bottom - (int)(4 * scale)), surface, $"below the content of {card.Name} at {state}");
        }
        var kept = Find<Label>(view.Editor, "ArchivistEditorKept");
        fields.AutoScrollPosition = new(0, fields.DisplayRectangle.Height);
        Application.DoEvents();
        var end = fields.RectangleToClient(kept.RectangleToScreen(kept.ClientRectangle));
        Check(end.Bottom <= fields.ClientSize.Height && end.Top >= 0, $"the end of the form is not reachable at {state}: {end} in {fields.ClientSize}");
        fields.AutoScrollPosition = Point.Empty;
    }
}
