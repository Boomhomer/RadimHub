using System.Drawing.Drawing2D;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>HER-18: how a card, an index card and a row of the list look.</summary>
internal sealed partial class GalleryView
{
    private const string Dash = "—";
    private const TextFormatFlags Middle = Line | TextFormatFlags.VerticalCenter;

    private readonly record struct Inks(Color Back, Color Text, Color Muted, Color Accent, Color Period, bool Contrast);

    private void Draw(Graphics g, Rectangle place, int index)
    {
        var entry = this[index];
        var tokens = _look.Tokens;
        bool wanted = _wanted || entry.Item.IsWishlist, contrast = SystemInformation.HighContrast;
        bool selected = _selection.Contains(entry.Id), current = entry.Id == _selection.Current, hot = index == _hot;
        Color back = contrast
            ? selected ? SystemColors.Highlight : SystemColors.Window
            : wanted && !_list ? WantedCardBack(_look, selected, hot)
            : selected ? Mix(tokens.Panel, _look.Accent, _list ? 16 : 22) : hot ? tokens.Raised : tokens.Panel;
        if (!contrast && wanted && _list) back = Mix(back, WantedTint(_look.Dark), _look.Dark ? 12 : 8);
        Color text = contrast ? selected ? SystemColors.HighlightText : SystemColors.WindowText : tokens.Text;
        var ink = new Inks(back, text, contrast ? text : tokens.Muted, contrast ? text : _look.Accent, contrast ? text : _look.Ink, contrast);
        // The way to select several records: it comes with the mouse or the keyboard, and stays while more are selected.
        bool tick = selected || hot || current && Focused || _selection.Count > 1;
        if (_list) DrawRow(g, place, entry, ink, selected, current, tick);
        else DrawCard(g, place, entry, ink, selected, current, hot, wanted, tick);
    }

    private void DrawCard(Graphics g, Rectangle place, CatalogEntry entry, Inks ink, bool selected, bool current, bool hot, bool wanted, bool tick)
    {
        var item = entry.Item;
        var tokens = _look.Tokens;
        var parts = Parts(place, entry);
        var frame = new Rectangle(place.X + 1, place.Y + 1, place.Width - 3, place.Height - 3);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var shape = Round(frame, Px(9)))
        {
            using (var fill = new SolidBrush(ink.Back)) g.FillPath(fill, shape);
            using (var mat = new SolidBrush(MatColor(ink, wanted)))
            {
                var state = g.Save();
                g.SetClip(shape, CombineMode.Intersect);
                g.FillRectangle(mat, parts.Mat);
                g.Restore(state);
            }
            Color edge = current || selected ? ink.Accent
                : !ink.Contrast && wanted ? Mix(tokens.Border, WantedTint(_look.Dark), _look.Dark ? 35 : 30)
                : hot && !ink.Contrast ? tokens.Muted : tokens.Border;
            using var pen = new Pen(edge, current || selected ? Px(2) : 1);
            g.DrawPath(pen, shape);
        }
        if (current && Focused)
            using (var inner = Round(Rectangle.Inflate(frame, -Px(4), -Px(4)), Px(6)))
            using (var dots = new Pen(ink.Text) { DashStyle = DashStyle.Dot }) g.DrawPath(dots, inner);
        g.SmoothingMode = SmoothingMode.Default;

        DrawPicture(g, parts.Band, entry, ink, caption: true);
        if (!parts.Stamp.IsEmpty) DrawStamp(g, parts.Stamp, ink);
        if (!parts.Side.IsEmpty)
        {
            DetailLook.Pill(g, parts.Side, ink.Contrast ? ink.Back : Color.FromArgb(215, 11, 18, 32), null, Px(4));
            TextRenderer.DrawText(g, "Rub", Small, parts.Side, ink.Contrast ? ink.Text : Color.FromArgb(255, 194, 174), Middle | TextFormatFlags.HorizontalCenter);
        }
        if (tick) DrawTick(g, parts.Tick, ink, selected, onPicture: true);

        TextRenderer.DrawText(g, CardText.Title(item), Head, parts.Title, ink.Text, Middle);
        if (Slips)
        {
            if (!parts.Corner.IsEmpty) TextRenderer.DrawText(g, CardText.Kind(item), Small, parts.Corner, ink.Muted, Middle | TextFormatFlags.Right);
            var names = _wanted ? WantedFields : SlipFields;
            int label = names.Max(n => TextWidth(Font, n)) + Px(12);
            for (int i = 0; i < names.Length; i++)
            {
                var row = parts.Rows[i];
                string value = CardText.Field(entry, names[i]);
                TextRenderer.DrawText(g, names[i], Font, new Rectangle(row.X, row.Y, Math.Min(label, row.Width), row.Height), ink.Muted, Middle);
                if (row.Width > label) TextRenderer.DrawText(g, value.Length > 0 ? value : Dash, Font, new Rectangle(row.X + label, row.Y, row.Width - label, row.Height), value.Length > 0 ? ink.Text : ink.Muted, Middle);
            }
        }
        else
        {
            if (!parts.Corner.IsEmpty) TextRenderer.DrawText(g, CardText.Period(item), Bold, parts.Corner, ink.Period, Middle | TextFormatFlags.Right);
            TextRenderer.DrawText(g, CardText.Towns(item), Font, parts.Line, ink.Muted, Middle);
        }

        if (!parts.Tags.IsEmpty && _index != null) TagPaint.DrawTags(g, parts.Tags, item.Tags.ToArray(), _index.StyleOf, _look, Small, false);
        if (!parts.Kind.IsEmpty)
        {
            var box = parts.Kind;
            if (entry.DocumentSummaryBadge.Length > 0) { DrawMark(g, Mark.Pages, Square(new(box.X, box.Y, Px(16), box.Height)), ink.Muted); box = Rectangle.FromLTRB(box.X + Px(20), box.Y, box.Right, box.Bottom); }
            TextRenderer.DrawText(g, Slips ? entry.DocumentSummaryBadge : CardText.KindAndParts(entry), Small, box, ink.Muted, Middle);
        }
        if (!parts.Flip.IsEmpty)
        {
            bool back = _flipped.Contains(entry.Id);
            var pill = Rectangle.Inflate(parts.Flip, 0, -Px(1));
            DetailLook.Pill(g, pill, ink.Back, back ? ink.Accent : ink.Contrast ? ink.Text : tokens.Border, Px(5));
            DrawMark(g, Mark.Turn, Square(new(pill.X + Px(6), pill.Y, Px(15), pill.Height)), back ? ink.Period : ink.Muted);
            TextRenderer.DrawText(g, "Rub", Small, Rectangle.FromLTRB(pill.X + Px(24), pill.Y, pill.Right, pill.Bottom), back ? ink.Period : ink.Muted, Middle);
        }
        if (!parts.Sent.IsEmpty)
        {
            DetailLook.Draw(g, DetailLook.Glyph.Envelope, Square(new(parts.Sent.X, parts.Sent.Y, Px(17), parts.Sent.Height)), ink.Muted, StrokeWidth);
            TextRenderer.DrawText(g, CardText.SentYear(item), Small, Rectangle.FromLTRB(parts.Sent.X + Px(21), parts.Sent.Y, parts.Sent.Right, parts.Sent.Bottom), ink.Muted, Middle);
        }
        if (!parts.Pin.IsEmpty) DetailLook.Draw(g, DetailLook.Glyph.Pin, Square(parts.Pin), ink.Muted, StrokeWidth);
        if (!parts.Id.IsEmpty) TextRenderer.DrawText(g, CatalogText.OneLine(item.Id, 60), Small, parts.Id, ink.Muted, Middle | (Slips ? 0 : TextFormatFlags.Right));

        if (!parts.Acquire.IsEmpty)
        {
            if (!Slips)
            {
                using (var rule = new Pen(ink.Contrast ? ink.Text : tokens.Border)) g.DrawLine(rule, parts.Body.X, parts.Source.Y - Px(9), parts.Body.Right - 1, parts.Source.Y - Px(9));
                TextRenderer.DrawText(g, "Zdroj:  " + (CardText.Source(item) is { Length: > 0 } source ? source : Dash), Font, parts.Source, ink.Muted, Middle);
                TextRenderer.DrawText(g, "Poznámka:  " + (CardText.Note(item) is { Length: > 0 } note ? note : Dash), Font, parts.Note, ink.Text, Middle);
            }
            DetailLook.Pill(g, parts.Acquire, ink.Back, ink.Accent, Px(6));
            TextRenderer.DrawText(g, "Označit jako získané…", Font, parts.Acquire, ink.Text, Middle | TextFormatFlags.HorizontalCenter);
        }
    }

    private Color MatColor(Inks ink, bool wanted) => ink.Contrast ? ink.Back : wanted ? Mix(DetailLook.Stage(_look), WantedTint(_look.Dark), _look.Dark ? 14 : 9) : DetailLook.Stage(_look);
    private float StrokeWidth => Math.Max(1f, Px(14) / 10f);
    private Rectangle Square(Rectangle box) { int side = Math.Min(Px(16), Math.Min(box.Width, box.Height)); return new(box.X, box.Y + (box.Height - side) / 2, side, side); }

    /// <summary>The picture, whole and never cropped, or the sign of the document with the reason why there is none.</summary>
    private void DrawPicture(Graphics g, Rectangle band, CatalogEntry entry, Inks ink, bool caption)
    {
        var item = entry.Item;
        string role = entry.HasBack && _flipped.Contains(entry.Id) ? "back" : "front";
        var slot = MediaSlot.Declared(item).FirstOrDefault(s => s.Role == role);
        Bitmap? picture = null;
        string state = CatalogText.Images(entry.Images);
        // A picture of a postcard is as high as the band, so it stays within the smaller thumbnail a little longer than the band.
        bool small = band.Width <= ThumbnailCache.GalleryEdge * 11 / 10;
        if (_thumbs != null && slot != null && _catalogName != null)
        {
            string? embedded = slot.Embedded ? StrictJson.Text(item.Raw[role == "back" ? "imageBack" : "imageFront"]) : null;
            var (bitmap, status, loading) = _thumbs.GetOrRequest(_catalogName(), _mediaFolder?.Invoke(), slot.Path, embedded, small ? ThumbnailCache.GalleryEdge : 768);
            picture = bitmap;
            if (bitmap == null) state = loading ? "Načítám…" : RecordImageStrip.StatusText(status);
        }
        if (picture != null)
        {
            if (small) { RecordImageStrip.DrawAspectFit(g, picture, band); return; }
            // Large thumbnails are already sampled at 768 px. Avoid a bicubic pass over each full image on every scroll.
            double ratio = Math.Min((double)band.Width / picture.Width, (double)band.Height / picture.Height);
            int w = Math.Max(1, (int)Math.Round(picture.Width * ratio)), h = Math.Max(1, (int)Math.Round(picture.Height * ratio));
            var mode = g.InterpolationMode;
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.DrawImage(picture, band.X + (band.Width - w) / 2, band.Y + (band.Height - h) / 2, w, h);
            g.InterpolationMode = mode;
            return;
        }
        var smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int words = caption ? SmallLine + Px(6) : 0, high = Math.Min(band.Height - words - Px(6), caption ? Px(90) : band.Height);
        int top = band.Y + (band.Height - high - words) / 2;
        DocumentMark.Draw(g, new(band.X, top, band.Width, Math.Max(1, high)), CatalogSearch.TypeOf(item), ink.Muted);
        g.SmoothingMode = smoothing;
        if (caption) TextRenderer.DrawText(g, state, Small, new Rectangle(band.X + Px(4), top + high + Px(6), Math.Max(1, band.Width - Px(8)), SmallLine), ink.Muted, Line | TextFormatFlags.HorizontalCenter);
    }

    private void DrawStamp(Graphics g, Rectangle box, Inks ink)
    {
        DetailLook.Pill(g, box, ink.Accent, null, Px(4));
        TextRenderer.DrawText(g, "WANTED", Bold, box, ink.Contrast ? ink.Back : _look.OnAccent, Middle | TextFormatFlags.HorizontalCenter);
    }

    private void DrawTick(Graphics g, Rectangle box, Inks ink, bool selected, bool onPicture)
    {
        var mode = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var disc = Rectangle.Inflate(box, -1, -1);
        if (selected)
        {
            using (var fill = new SolidBrush(ink.Accent)) g.FillEllipse(fill, disc);
            int size = box.Width;
            using var pen = new Pen(ink.Contrast ? ink.Back : _look.OnAccent, Px(2));
            g.DrawLines(pen, [new PointF(box.X + size * .28f, box.Y + size * .52f), new(box.X + size * .44f, box.Y + size * .68f), new(box.X + size * .73f, box.Y + size * .34f)]);
        }
        else
        {
            // On a picture of any colour: a dark disc with a light ring.
            if (onPicture && !ink.Contrast) using (var fill = new SolidBrush(Color.FromArgb(150, 11, 18, 32))) g.FillEllipse(fill, disc);
            using var ring = new Pen(ink.Contrast ? ink.Text : onPicture ? Color.White : ink.Muted, Px(2));
            g.DrawEllipse(ring, Rectangle.Inflate(disc, -1, -1));
        }
        g.SmoothingMode = mode;
    }

    internal enum Mark { Turn, Pages, Tiles, List }

    internal static void DrawMark(Graphics g, Mark mark, Rectangle box, Color color)
    {
        var mode = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = Math.Min(box.Width, box.Height), x = box.X, y = box.Y;
        using var pen = new Pen(color, Math.Max(1f, s / 11f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        PointF P(float a, float b) => new(x + a * s, y + b * s);
        switch (mark)
        {
            case Mark.Turn:
                g.DrawLines(pen, [P(.36f, .1f), P(.12f, .32f), P(.86f, .32f)]);
                g.DrawLines(pen, [P(.64f, .9f), P(.88f, .68f), P(.14f, .68f)]);
                break;
            case Mark.Pages:
                g.DrawRectangle(pen, x + .32f * s, y + .08f * s, .56f * s, .64f * s);
                g.DrawLines(pen, [P(.12f, .28f), P(.12f, .92f), P(.68f, .92f)]);
                break;
            case Mark.Tiles:
                foreach (float a in (float[])[.08f, .56f]) foreach (float b in (float[])[.08f, .56f]) g.DrawRectangle(pen, x + a * s, y + b * s, .36f * s, .36f * s);
                break;
            case Mark.List:
                foreach (float b in (float[])[.16f, .5f, .84f]) { g.DrawLine(pen, P(.06f, b), P(.14f, b)); g.DrawLine(pen, P(.34f, b), P(.94f, b)); }
                break;
        }
        g.SmoothingMode = mode;
    }

    // ---- The list -----------------------------------------------------------------------------------------------------

    private void DrawRow(Graphics g, Rectangle place, CatalogEntry entry, Inks ink, bool selected, bool current, bool tick)
    {
        var item = entry.Item;
        using (var fill = new SolidBrush(ink.Back)) g.FillRectangle(fill, place);
        using (var rule = new Pen(ink.Contrast ? ink.Text : _look.Tokens.Border)) g.DrawLine(rule, place.X, place.Bottom - 1, place.Right, place.Bottom - 1);
        if (current) using (var mark = new SolidBrush(ink.Accent)) g.FillRectangle(mark, place.X, place.Y, Px(4), place.Height - 1);
        var row = RowLayout(place, entry);
        if (tick) DrawTick(g, row.Tick, ink, selected, onPicture: false);
        using (var mat = new SolidBrush(MatColor(ink, false))) g.FillRectangle(mat, row.Thumb);
        DrawPicture(g, row.Thumb, entry, ink, caption: false);

        var columns = ListColumns();
        bool withId = columns[^1].Name == "Číslo";
        foreach (var column in columns)
        {
            var box = new Rectangle(column.X, place.Y, column.Width, place.Height - 1);
            switch (column.Name)
            {
                case "Název":
                    string under = string.Join(" · ", new[] { CardText.KindAndParts(entry), withId || !CardText.HasTitle(item) ? "" : CatalogText.OneLine(item.Id, 60) }.Where(t => t.Length > 0));
                    var name = Two(box, Bold, BoldLine, CardText.Title(item), under, ink.Text, item.IsWishlist);
                    if (item.IsWishlist) DrawStamp(g, name, ink);
                    break;
                case "Město":
                    string city = CardText.City(item), german = CardText.German(item);
                    if (city.Length == 0 && german.Length == 0) One(box, Dash, Font, ink.Muted);
                    else if (city.Length == 0) One(box, german, Font, ink.Text);
                    else Two(box, Font, LineHeight, city, german, ink.Text, false);
                    break;
                case "Místo": Value(box, entry.LocationLabel, Font, ink.Text); break;
                case "Období": Value(box, CardText.Period(item), Bold, ink.Period); break;
                case "Odesláno": Value(box, CardText.SentShort(item), Font, ink.Text); break;
                case "Štítky":
                    if (_index != null && item.Tags.Any()) TagPaint.DrawTags(g, new(box.X, box.Y + (box.Height - TagHeight) / 2, box.Width, TagHeight), item.Tags.ToArray(), _index.StyleOf, _look, Small, false);
                    break;
                case "Číslo": One(box, CatalogText.OneLine(item.Id, 60), Small, ink.Muted); break;
                default:
                    if (entry.HasBack) DrawMark(g, Mark.Turn, Square(new(box.X, box.Y, Px(16), box.Height)), _flipped.Contains(entry.Id) ? ink.Accent : ink.Muted);
                    if (entry.HasGps) DetailLook.Draw(g, DetailLook.Glyph.Pin, Square(new(box.X + Px(26), box.Y, Px(18), box.Height)), ink.Muted, StrokeWidth);
                    break;
            }
        }
        if (current && Focused) ControlPaint.DrawFocusRectangle(g, new(place.X + Px(5), place.Y + 1, place.Width - Px(6), place.Height - 3), ink.Text, ink.Back);

        void One(Rectangle box, string text, Font font, Color color) => TextRenderer.DrawText(g, text, font, box, color, Middle);
        void Value(Rectangle box, string text, Font font, Color color) => One(box, text.Length > 0 ? text : Dash, text.Length > 0 ? font : Font, text.Length > 0 ? color : ink.Muted);

        // Two lines in the middle of the row, or one when there is nothing to say below. Returns the place of the stamp before the first.
        Rectangle Two(Rectangle box, Font font, int line, string first, string second, Color color, bool stamped)
        {
            int high = second.Length > 0 ? line + SmallLine : line, top = box.Y + (box.Height - high) / 2;
            var stamp = stamped ? new Rectangle(box.X, top, Math.Min(box.Width, TextWidth(Bold, "WANTED") + Px(12)), line) : Rectangle.Empty;
            int x = stamped ? stamp.Right + Px(8) : box.X;
            if (x < box.Right) TextRenderer.DrawText(g, first, font, new Rectangle(x, top, box.Right - x, line), color, Line);
            if (second.Length > 0) TextRenderer.DrawText(g, second, Small, new Rectangle(box.X, top + line, box.Width, SmallLine), ink.Muted, Line);
            return stamp;
        }
    }

    /// <summary>The names of the columns stay on the top while the rows move under them.</summary>
    private void DrawHead(Graphics g)
    {
        var tokens = _look.Tokens;
        bool contrast = SystemInformation.HighContrast;
        var head = new Rectangle(0, 0, ClientSize.Width, ListHead);
        Color ground = contrast ? SystemColors.Control : tokens.Raised, text = contrast ? SystemColors.ControlText : tokens.Muted, chosen = contrast ? text : _look.Ink;
        using (var fill = new SolidBrush(ground)) g.FillRectangle(fill, head);
        using (var rule = new Pen(contrast ? text : tokens.Border)) g.DrawLine(rule, 0, head.Bottom - 1, head.Right, head.Bottom - 1);
        foreach (var column in ListColumns())
        {
            if (column.Name.Length == 0) continue;
            bool up = Order != null && Order == column.Up, down = Order != null && Order == column.Down;
            string name = column.Name + (up ? " ▲" : down ? " ▼" : "");
            TextRenderer.DrawText(g, name, Small, new Rectangle(column.X, 0, column.Width, head.Height - 1), up || down ? chosen : text, Middle);
        }
    }

    // ---- What the short signs mean ------------------------------------------------------------------------------------

    /// <summary>The whole name where it is cut or shortened, and the words for the small signs.</summary>
    private void Explain(int index, Point point)
    {
        string text = index >= 0 && index < Count ? TipOf(index, point) : _list && Order != null && point.Y < ListHead && OrderAt(point) != null ? "Seřadit podle tohoto sloupce, dalším klepnutím obráceně" : "";
        if (text == _tipText) return;
        _tipText = text;
        _tip.SetToolTip(this, text);
    }

    internal string TipOf(int index, Point point)
    {
        var entry = this[index];
        var item = entry.Item;
        string full = OwnTitle(item);
        if (_list)
        {
            var columns = ListColumns();
            var column = columns.FirstOrDefault(c => point.X >= c.X && point.X < c.X + c.Width);
            return column.Name switch
            {
                "Název" => full,
                "Místo" => entry.LocationLabel,
                "Odesláno" => CardText.Sent(item),
                "Štítky" => string.Join(", ", item.Tags),
                "" when column.Width > 0 => string.Join("\n", new[] { entry.HasBack ? "Má obrázek rubu, F ho ukáže" : "", entry.HasGps ? "Má polohu na mapě" : "" }.Where(t => t.Length > 0)),
                _ => ""
            };
        }
        var parts = Parts(Shown(index), entry);
        if (parts.Title.Contains(point)) return full != CardText.Title(item) || TextWidth(Head, full) > parts.Title.Width ? full : "";
        if (parts.Flip.Contains(point)) return _flipped.Contains(entry.Id) ? "Ukázat líc (F)" : "Ukázat rub (F)";
        if (parts.Sent.Contains(point)) return "Odesláno " + CardText.Sent(item);
        if (parts.Pin.Contains(point)) return "Má polohu na mapě";
        if (parts.Tick.Contains(point)) return _selection.Contains(entry.Id) ? "Zrušit výběr" : "Vybrat";
        if (parts.Tags.Contains(point)) return string.Join(", ", item.Tags);
        return "";
    }
}

/// <summary>„Dlaždice / Seznam“ in the bar of the catalogue, two icons as in the Explorer of Windows.</summary>
internal sealed class ViewSwitch() : SideSwitch(["Dlaždice", "Seznam"])
{
    protected override int Segment(int i) => Px(36);
    protected override void DrawItem(Graphics g, int index, Rectangle box, bool on, Color ink)
    {
        int side = Px(16);
        GalleryView.DrawMark(g, index == 0 ? GalleryView.Mark.Tiles : GalleryView.Mark.List, new(box.X + (box.Width - side) / 2, box.Y + (box.Height - side) / 2, side, side),
            on && !DetailLook.Contrast ? Theme.Ink : ink);
    }
}
