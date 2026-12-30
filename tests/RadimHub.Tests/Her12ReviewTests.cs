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
                            gallery.Look = CardLook.Slips;
                            checkedCards += GalleryCards(view, gallery, state + " lístky", scale);
                            gallery.Look = CardLook.Cards;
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
            // HER-18: the picture with its marks is on the mat, everything written is inside the body.
            var written = Written(parts);
            foreach (var (name, box) in written)
            {
                Check(parts.Body.Contains(box), $"{name} {box} is outside the text {parts.Body} of {at}");
                foreach (var (other, second) in written) Check(name == other || !box.IntersectsWith(second), $"{name} {box} overlaps {other} {second} of {at}");
            }
            foreach (var box in new[] { parts.Band, parts.Tick, parts.Stamp, parts.Side }.Where(b => !b.IsEmpty)) Check(parts.Mat.Contains(box), $"{box} is outside the mat {parts.Mat} of {at}");
            Check(!parts.Stamp.IntersectsWith(parts.Tick) && !parts.Stamp.IntersectsWith(parts.Side) && !parts.Mat.IntersectsWith(parts.Body) && parts.Card.Contains(parts.Mat), $"marks over each other in {at}");
            Check(parts.Card.Right - parts.Body.Right >= 10 * scale && parts.Card.Bottom - parts.Body.Bottom >= 10 * scale && parts.Body.Left - (gallery.Look == CardLook.Slips ? parts.Mat.Right : parts.Card.Left) >= 10 * scale, $"too little padding of {at}: {parts.Body} in {parts.Card}");
            using (var bold = new Font(gallery.Font.FontFamily, gallery.Font.SizeInPoints * 1.12f, FontStyle.Bold)) Check(Fits(CardText.Title(item), bold, parts.Title, false), $"the name does not fit {parts.Title} of {at}");
            count++;
            if (!whole) continue;
            // The surface of the card, read in the left padding of the text.
            Color surface = bitmap.GetPixel(parts.Body.Left - (int)(7 * scale), parts.Body.Top + 1);
            Empty(bitmap, Rectangle.FromLTRB(parts.Body.Left, parts.Body.Bottom + 1, parts.Body.Right, parts.Card.Bottom - (int)(8 * scale)), surface, "below the content of " + at);
            foreach (var (name, box) in written.Where(w => w.Name != "line" || CardText.Towns(item).Length > 0)) Check(Inked(bitmap, box, surface), $"{name} is not drawn in {at}");
            drawn++;
        }
        Check(count > 0, "no card is seen at " + state);
        _drawnCards += drawn;
        return count;
    }

    private static (string Name, Rectangle Box)[] Written(GalleryView.CardParts parts) =>
    [
        .. new (string Name, Rectangle Box)[]
        {
            ("title", parts.Title), ("corner", parts.Corner), ("line", parts.Line), ("tags", parts.Tags), ("kind", parts.Kind), ("flip", parts.Flip), ("sent", parts.Sent),
            ("pin", parts.Pin), ("id", parts.Id), ("source", parts.Source), ("note", parts.Note), ("acquire", parts.Acquire)
        }.Concat(parts.Rows.Select((r, i) => ($"field {i}", r))).Where(p => !p.Item2.IsEmpty)
    ];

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

    /// <summary>Each side in turn large in its card, with both small ones below it and nothing over another.</summary>
    private static void CheckSides(ArchivistWorkspace view, string state)
    {
        var editor = view.Editor;
        var media = Find<Control>(editor, "ArchivistEditorCard.media");
        var fields = Find<Panel>(editor, "ArchivistEditorFields");
        bool wide = media.Parent == editor;
        Check(wide ? editor.ClientRectangle.Contains(media.Bounds) && !media.Bounds.IntersectsWith(fields.Bounds) && media.Height >= fields.Height * 9 / 10 : media.Parent == fields.Controls[0], $"the images {media.Bounds} beside the form {fields.Bounds} at {state}");
        foreach (var shown in new[] { editor.BackSide, editor.FrontSide })
        {
            editor.ShowSide(shown.Slot);
            foreach (var slot in new[] { editor.FrontSlot, editor.BackSlot }) Check(slot.Visible == (slot == shown.Slot), $"{slot.Name} shown at {state}");
            Check(media.ClientRectangle.Contains(shown.Slot.Bounds) && (!wide ? shown.Slot.Height >= shown.Slot.PreferredHeight : shown.Slot.Height * 2 >= media.Height), $"{shown.Slot.Name} {shown.Slot.Bounds} in {media.Size} at {state}");
            foreach (var side in new[] { editor.FrontSide, editor.BackSide })
            {
                Check(side.Visible && media.ClientRectangle.Contains(side.Bounds) && !side.Bounds.IntersectsWith(shown.Slot.Bounds), $"{side.Name} {side.Bounds} in {media.Size} at {state}");
                foreach (var button in side.Controls.OfType<FluentButton>().Concat(shown.Slot.Controls.OfType<FluentButton>()).Where(b => b.Visible))
                    Check(button.Parent!.ClientRectangle.Contains(button.Bounds) && TextRenderer.MeasureText(button.Text, button.Font).Width <= button.Width, $"{button.Name} {button.Bounds} in {button.Parent.Size} at {state}");
            }
            Check(!editor.FrontSide.Bounds.IntersectsWith(editor.BackSide.Bounds), "the small sides overlap at " + state);
        }
    }

    /// <summary>The cards of the editor: inside the form, none over another, the images in their card, the end reachable.</summary>
    private static void CheckCards(ArchivistWorkspace view, string state, float scale)
    {
        var fields = Find<Panel>(view.Editor, "ArchivistEditorFields");
        var content = fields.Controls[0];
        var cards = content.Controls.Cast<Control>().Where(c => c.Visible && c.Name.StartsWith("ArchivistEditorCard.", StringComparison.Ordinal)).ToArray();
        Check(cards.Length >= 4, $"{cards.Length} cards at {state}");
        // HER 1.6.0: one side is large, both are small below it; in a wide editor their card stays beside the scrolled form.
        CheckSides(view, state);
        using var bitmap = Rendered(content);
        foreach (var card in cards)
        {
            Color surface = bitmap.GetPixel(card.Left + (int)(6 * scale), card.Top + card.Height / 2);
            Check(Near(surface, card.BackColor), $"{card.Name} is drawn {surface}, not {card.BackColor} at {state}");
            int last = card.Controls.Cast<Control>().Where(c => c.Visible).Max(c => c.Bottom);
            Check(card.Height - last >= 8 * scale, $"{card.Name}: no padding below its content at {state}: {last} of {card.Height}");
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
