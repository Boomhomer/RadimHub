using RadimHub.Archivist;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// HER-18: where everything of a card, of an index card and of a row is. One model for drawing, hit testing and tests; the
/// height is the sum of the same parts, so nothing touches the frame at any scale or size.
/// </summary>
internal sealed partial class GalleryView
{
    private const int MatInset = 8, BodyPadding = 14;
    private static readonly string[] SlipFields = ["Město", "Německy", "Místo", "Období", "Odesláno"];
    private static readonly string[] WantedFields = ["Město", "Německy", "Místo", "Období", "Zdroj", "Poznámka"];

    private bool Slips => _cards == CardLook.Slips;
    private int Usable => Math.Max(1, ClientSize.Width - 2 * Px(Edge));
    internal int Columns => _list ? 1 : Math.Max(1, (Usable + Px(Gap)) / (Px(Slips ? SlipWidth : CardWidth) * _percent / 100 + Px(Gap)));
    private int CardSpan => (Usable - (Columns - 1) * Px(Gap)) / Columns;
    private int PictureWidth => Math.Max(1, Slips ? CardSpan * 53 / 100 - 2 * Px(MatInset)
        : Math.Min(Px(ClientSize.Width < Px(760) && _percent <= 100 ? 360 : 512), CardSpan - 2 * Px(MatInset)));
    private int PictureHeight => (int)Math.Round(PictureWidth * .64);
    private int TagHeight => Math.Max(Px(24), SmallLine + Px(6));
    private int AcquireHeight => Math.Max(Px(36), LineHeight + Px(14));
    private int FieldHeight => LineHeight + Px(2);
    private int BodyHeight => Slips
        ? HeadLine + Px(5) + (_wanted ? WantedFields : SlipFields).Length * FieldHeight + (_wanted ? Px(10) + AcquireHeight : Px(6) + TagHeight + Px(6) + TagHeight)
        : HeadLine + Px(1) + LineHeight + Px(8) + TagHeight + (_wanted ? Px(17) + LineHeight + Px(2) + LineHeight + Px(10) + AcquireHeight : 0);
    private int ItemHeight => _list ? Math.Max(Px(RowHeight), BoldLine + SmallLine + Px(14))
        : Slips ? Math.Max(PictureHeight + 2 * Px(MatInset), BodyHeight + 2 * Px(12))
        : PictureHeight + 2 * Px(MatInset) + Px(10) + BodyHeight + Px(12);

    /// <summary>Where each part of a card is. Empty rectangles are parts the card does not have.</summary>
    /// <param name="Mat">The quiet ground of the picture, up to the edges of the card.</param>
    /// <param name="Body">Everything written is inside.</param>
    /// <param name="Corner">The period on a card, the kind of the document on an index card.</param>
    /// <param name="Rows">The named fields of an index card.</param>
    internal readonly record struct CardParts(Rectangle Card, Rectangle Mat, Rectangle Body, Rectangle Band, Rectangle Tick, Rectangle Stamp, Rectangle Side,
        Rectangle Title, Rectangle Corner, Rectangle Line, Rectangle[] Rows, Rectangle Tags, Rectangle Kind, Rectangle Flip, Rectangle Sent, Rectangle Pin, Rectangle Id,
        Rectangle Source, Rectangle Note, Rectangle Acquire);

    internal CardParts CardLayout(int index) => Parts(Shown(index), this[index]);

    private CardParts Parts(Rectangle place, CatalogEntry entry)
    {
        var item = entry.Item;
        int inset = Px(MatInset), pad = Px(BodyPadding), gap = Px(8);
        var mat = Slips ? new Rectangle(place.X, place.Y, PictureWidth + 2 * inset, place.Height) : new Rectangle(place.X, place.Y, place.Width, PictureHeight + 2 * inset);
        var band = Slips ? Rectangle.Inflate(mat, -inset, -inset) : new Rectangle(place.X + (place.Width - PictureWidth) / 2, place.Y + inset, PictureWidth, PictureHeight);
        var body = Slips ? Rectangle.FromLTRB(mat.Right + pad, place.Y + Px(12), place.Right - pad, place.Bottom - Px(12))
            : Rectangle.FromLTRB(place.X + pad, mat.Bottom + Px(10), place.Right - pad, place.Bottom - Px(12));
        int x = body.X, y = body.Y, width = Math.Max(1, body.Width), disc = Px(24);
        var tick = new Rectangle(mat.Right - Px(10) - disc, mat.Y + Px(10), disc, disc);
        var stamp = item.IsWishlist || _wanted ? new Rectangle(mat.X + Px(10), mat.Y + Px(10), TextWidth(Bold, "WANTED") + Px(16), SmallLine + Px(6)) : Rectangle.Empty;
        var side = entry.HasBack && _flipped.Contains(entry.Id) ? new Rectangle(mat.X + Px(10), mat.Bottom - Px(8) - SmallLine - Px(4), TextWidth(Small, "Rub") + Px(16), SmallLine + Px(4)) : Rectangle.Empty;

        // The first line: the name and, at its end, the period or the kind.
        string cornerText = Slips ? CardText.Kind(item) : CardText.Period(item);
        int cornerWidth = cornerText.Length == 0 ? 0 : Math.Min(width / 2, TextWidth(Slips ? Small : Bold, cornerText) + Px(2));
        var corner = cornerWidth == 0 ? Rectangle.Empty : new Rectangle(body.Right - cornerWidth, y, cornerWidth, HeadLine);
        var title = new Rectangle(x, y, Math.Max(1, width - (cornerWidth == 0 ? 0 : cornerWidth + gap)), HeadLine);
        y += HeadLine;

        var line = Rectangle.Empty;
        Rectangle[] rows = [];
        Rectangle source = Rectangle.Empty, note = Rectangle.Empty, acquire = Rectangle.Empty;
        if (Slips)
        {
            y += Px(5);
            rows = [.. Enumerable.Range(0, (_wanted ? WantedFields : SlipFields).Length).Select(i => new Rectangle(x, y + i * FieldHeight, width, FieldHeight))];
            if (_wanted)
            {
                acquire = new(x, body.Bottom - AcquireHeight, width, AcquireHeight);
                return new(place, mat, body, band, tick, stamp, side, title, corner, line, rows, default, default, default, default, default, default, source, note, acquire);
            }
            var tags = item.Tags.Any() ? new Rectangle(x, rows[^1].Bottom + Px(6), width, TagHeight) : Rectangle.Empty;
            int foot = body.Bottom - TagHeight;
            var id = CardText.HasTitle(item) ? new Rectangle(x, foot, Math.Min(width, TextWidth(Small, CatalogText.OneLine(item.Id, 60)) + Px(2)), TagHeight) : Rectangle.Empty;
            int right = body.Right, left = id.IsEmpty ? x : id.Right + gap;
            var pin = Take(entry.HasGps, Px(18));
            var flip = Take(entry.HasBack, FlipWidth);
            var kind = Take(entry.DocumentSummaryBadge.Length > 0, Px(20) + TextWidth(Small, entry.DocumentSummaryBadge));
            return new(place, mat, body, band, tick, stamp, side, title, corner, line, rows, tags, kind, flip, Rectangle.Empty, pin, id, source, note, acquire);

            Rectangle Take(bool has, int need)
            {
                if (!has || right - need < left) return Rectangle.Empty;
                var box = new Rectangle(right - need, foot, need, TagHeight);
                right = box.X - gap;
                return box;
            }
        }

        y += Px(1);
        line = new(x, y, width, LineHeight);
        y = line.Bottom + Px(8);
        int end = y + TagHeight;
        if (_wanted)
        {
            source = new(x, end + Px(17), width, LineHeight);
            note = new(x, source.Bottom + Px(2), width, LineHeight);
            acquire = new(x, note.Bottom + Px(10), width, AcquireHeight);
        }
        // The last line: tags take what the rest leaves. What does not fit is left out, the least important first.
        string kindText = CardText.KindAndParts(entry), sent = CardText.SentYear(item);
        int idNeed = CardText.HasTitle(item) ? TextWidth(Small, CatalogText.OneLine(item.Id, 60)) + Px(2) : 0;
        int pinNeed = entry.HasGps ? Px(18) : 0, sentNeed = sent.Length > 0 ? Px(21) + TextWidth(Small, sent) : 0;
        int flipNeed = entry.HasBack ? FlipWidth : 0, kindNeed = kindText.Length > 0 ? (entry.DocumentSummaryBadge.Length > 0 ? Px(20) : 0) + TextWidth(Small, kindText) : 0;
        var names = item.Tags.ToArray();
        int natural = names.Length == 0 ? 0 : TagsWidth(names), least = names.Length == 0 ? 0 : Math.Min(natural, FirstTagWidth(names));
        int Fixed() => new[] { idNeed, pinNeed, sentNeed, flipNeed, kindNeed }.Where(n => n > 0).Sum(n => n + gap);
        if (Fixed() + least > width) sentNeed = 0;
        if (Fixed() + least > width) pinNeed = 0;
        if (Fixed() + least > width) kindNeed = 0;
        if (Fixed() + least > width) idNeed = 0;
        int room = names.Length == 0 ? 0 : Math.Min(natural, width - Fixed());
        var tagBox = room >= 2 * TagHeight || room == natural && room > 0 ? new Rectangle(x, y, room, TagHeight) : Rectangle.Empty;
        int at = tagBox.IsEmpty ? x : tagBox.Right + gap;
        var kindBox = Next(kindNeed);
        var flipBox = Next(flipNeed);
        var sentBox = Next(sentNeed);
        var pinBox = Next(pinNeed);
        var idBox = idNeed == 0 ? Rectangle.Empty : new Rectangle(body.Right - idNeed, y, idNeed, TagHeight);
        return new(place, mat, body, band, tick, stamp, side, title, corner, line, rows, tagBox, kindBox, flipBox, sentBox, pinBox, idBox, source, note, acquire);

        Rectangle Next(int need)
        {
            if (need == 0) return Rectangle.Empty;
            var box = new Rectangle(at, y, need, TagHeight);
            at = box.Right + gap;
            return box;
        }
    }

    private int FlipWidth => Px(30) + TextWidth(Small, "Rub");
    private int TagsWidth(string[] names) => _index is not { } index ? 0 : TagPaint.WidthOf(names, index.StyleOf, Small, TagHeight);
    /// <summary>The first tag and, when there are more, the box with their number.</summary>
    private int FirstTagWidth(string[] names) => TagsWidth(names[..1]) + (names.Length > 1 ? 2 * TagHeight + Px(6) : 0);

    // ---- The list -----------------------------------------------------------------------------------------------------

    private int ListHead => _list && Count > 0 ? Math.Max(Px(34), SmallLine + Px(14)) : 0;

    /// <summary>One column of the list. The narrower the window, the fewer columns; the ID then stands under the name.</summary>
    internal readonly record struct ListColumn(string Name, int X, int Width, CatalogSort? Up = null, CatalogSort? Down = null);

    internal ListColumn[] ListColumns()
    {
        int width = ClientSize.Width, gap = Px(14), x = Px(12) + Px(24) + Px(10) + Px(64) + gap, end = width - Px(14);
        bool wide = width >= Px(1120), tags = width >= Px(700), marks = width >= Px(560);
        var plan = new List<(string Name, int Fixed, double Share, CatalogSort? Up, CatalogSort? Down)>
        {
            ("Název", 0, 1.5, CatalogSort.Title, CatalogSort.TitleDown), ("Město", 0, 1.1, CatalogSort.City, CatalogSort.CityDown)
        };
        if (wide) plan.Add(("Místo", 0, .9, null, null));
        plan.Add(("Období", Math.Max(Px(96), TextWidth(Bold, "Do roku 1945") + Px(4)), 0, CatalogSort.Period, CatalogSort.PeriodDown));
        if (wide) plan.Add(("Odesláno", Math.Max(Px(64), TextWidth(Small, "Odesláno") + Px(4)), 0, null, null));
        if (tags) plan.Add(("Štítky", 0, 1, null, null));
        if (marks) plan.Add(("", Px(46), 0, null, null));
        if (wide) plan.Add(("Číslo", Math.Max(Px(72), TextWidth(Small, "P0000000") + Px(4)), 0, CatalogSort.Id, CatalogSort.IdDown));
        int free = Math.Max(1, end - x - (plan.Count - 1) * gap - plan.Sum(c => c.Fixed));
        double shares = plan.Sum(c => c.Share);
        var columns = new ListColumn[plan.Count];
        for (int i = 0; i < columns.Length; i++)
        {
            int own = plan[i].Fixed > 0 ? plan[i].Fixed : (int)(free * plan[i].Share / shares);
            columns[i] = new(plan[i].Name, x, own, plan[i].Up, plan[i].Down);
            x += own + gap;
        }
        return columns;
    }

    internal readonly record struct RowParts(Rectangle Row, Rectangle Tick, Rectangle Thumb);

    private RowParts RowLayout(Rectangle place, CatalogEntry entry)
    {
        int disc = Px(20), high = Math.Min(Px(44), place.Height - Px(8));
        var tick = new Rectangle(place.X + Px(13), place.Y + (place.Height - disc) / 2, disc, disc);
        return new(place, tick, new(place.X + Px(12) + Px(24) + Px(10), place.Y + (place.Height - high) / 2, Px(64), high));
    }
    internal RowParts RowAt(int index) => RowLayout(Shown(index), this[index]);

    /// <summary>What a click on the header asks for: this column, or the other direction when the list is already sorted by it.</summary>
    private CatalogSort? OrderAt(Point point)
    {
        if (Order is not { } now) return null;
        foreach (var column in ListColumns())
            if (column.Up is { } up && point.X >= column.X - Px(6) && point.X < column.X + column.Width) return now == up ? column.Down : up;
        return null;
    }
}

/// <summary>The words of a card. Only what is shown is shortened, the stored record stays as it is.</summary>
internal static class CardText
{
    private static readonly string[] Before = ["před 1945", "do roku 1945"], After = ["po 1945"];

    internal static bool HasTitle(CatalogItem item) => GalleryView.OwnTitle(item).Length > 0;

    /// <summary>The name without a year or period in brackets that the card shows beside it. Without a name it is the ID.</summary>
    internal static string Title(CatalogItem item)
    {
        string title = GalleryView.OwnTitle(item);
        if (title.Length == 0) return CatalogText.OneLine(item.Id, 60);
        int open = title.LastIndexOf('(');
        if (open <= 0 || !title.EndsWith(')')) return title;
        string inside = title[(open + 1)..^1].Trim(), head = title[..open].Trim();
        return head.Length > 0 && Repeats(item, inside) ? head : title;
    }

    private static bool Repeats(CatalogItem item, string inside)
    {
        if (inside.Length == 0) return false;
        string year = CatalogText.OneLine(item.Text("year"), 40), category = item.Text("category");
        if (year.Length > 0) return Same(inside, year);
        return category.Length > 0 && (Same(inside, category) || Same(inside, CatalogText.Category(category))
            || category == "pre1945" && Before.Any(w => Same(inside, w)) || category == "post1945" && After.Any(w => Same(inside, w)));
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.CurrentCultureIgnoreCase);

    internal static string Period(CatalogItem item)
    {
        string year = CatalogText.OneLine(item.Text("year"), 40);
        return year.Length > 0 ? year : item.Text("category") is { Length: > 0 } category ? CatalogText.Category(category) : "";
    }

    internal static string City(CatalogItem item) => CatalogText.OneLine(item.Text("city"), 60);
    internal static string German(CatalogItem item) => CatalogText.OneLine(item.Text("germanName"), 60);

    /// <summary>The town in both languages; the Czech one is left out when it is already the name of the card.</summary>
    internal static string Towns(CatalogItem item) =>
        string.Join(" / ", new[] { Same(City(item), Title(item)) ? "" : City(item), German(item) }.Where(t => t.Length > 0));

    /// <summary>A postcard is the usual thing here and is not said.</summary>
    internal static string Kind(CatalogItem item) => item.DocumentType == "postcard" ? "" : CatalogText.Type(item);
    internal static string KindAndParts(CatalogEntry entry) => string.Join(" · ", new[] { Kind(entry.Item), entry.DocumentSummaryBadge }.Where(t => t.Length > 0));

    private static string SentDate(CatalogItem item) => CatalogText.OneLine(item.Text("sentDate"), 60);
    private static bool? Posted(CatalogItem item) => item.Raw["isPosted"]?.GetValueKind() switch { System.Text.Json.JsonValueKind.True => true, System.Text.Json.JsonValueKind.False => false, _ => null };

    internal static string Sent(CatalogItem item) => SentDate(item) is { Length: > 0 } date ? RecordSheet.Day(date) : Posted(item) switch { true => "ano", false => "ne", _ => "" };
    internal static string SentYear(CatalogItem item) => CatalogSearch.FirstYear(SentDate(item))?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "";
    /// <summary>For the narrow column: the year, otherwise whether it was sent.</summary>
    internal static string SentShort(CatalogItem item) => SentYear(item) is { Length: > 0 } year ? year : Sent(item);

    internal static string Source(CatalogItem item)
    {
        string source = CatalogText.OneLine(item.Text("wishlistSourceUrl"));
        return Uri.TryCreate(source, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? (uri.Host + uri.PathAndQuery).TrimEnd('/') : source;
    }

    internal static string Note(CatalogItem item) => CatalogText.OneLine(item.Text("wishlistNote"));

    internal static string Field(CatalogEntry entry, string name) => name switch
    {
        "Město" => City(entry.Item), "Německy" => German(entry.Item), "Místo" => entry.LocationLabel, "Období" => Period(entry.Item),
        "Odesláno" => Sent(entry.Item), "Zdroj" => Source(entry.Item), "Poznámka" => Note(entry.Item), _ => ""
    };
}
