using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace RadimHub.Mastermind;

/// <summary>
/// Osnova v Markdownu: nejvyšší téma je nadpis, podtémata jsou odrážky odsazené o dvě mezery a poznámka je citace
/// pod svým tématem. Nový řádek v názvu se píše jako &lt;br&gt;.
/// </summary>
internal static partial class ExchangeMarkdown
{
    private const string Punctuation = "!\"#$%&'()*+,-./:;<=>?@[\\]^_`{|}~";
    // Znak za zpětným lomítkem se po dobu zpracování nahradí vyhrazeným kódem, který v textu být nemá.
    private const char Guarded = '\uFDD0';

    public static string Write(Sheet sheet)
    {
        var children = sheet.Nodes.OrderBy(n => n.Order).ToLookup(n => n.ParentId);
        var text = new StringBuilder();
        void Note(Node n, string indent)
        {
            if (n.Note.Length == 0) return;
            foreach (string line in Exchange.Lines(n.Note).Split('\n'))
                text.Append(indent).Append(line.Length == 0 ? ">" : "> ").Append(Escape(line)).Append('\n');
        }
        void Topic(Node n, int depth)
        {
            string indent = new(' ', depth * 2);
            text.Append(indent).Append("- ").Append(Title(n.Text)).Append('\n');
            Note(n, indent + "  ");
            foreach (var child in children[n.Id]) Topic(child, depth + 1);
        }
        foreach (var top in children[null].OrderBy(n => n.Id == sheet.RootId ? 0 : 1))
        {
            if (text.Length > 0) text.Append('\n');
            text.Append("# ").Append(Title(top.Text)).Append('\n');
            if (top.Note.Length > 0) text.Append('\n');
            Note(top, "");
            if (children[top.Id].Any()) text.Append('\n');
            foreach (var child in children[top.Id]) Topic(child, 0);
        }
        return text.ToString();
    }

    private static string Escape(string text)
    {
        var result = new StringBuilder(text.Length + 8);
        foreach (char c in text)
        {
            if (c is '\\' or '`' or '*' or '_' or '[' or ']' or '<' or '&' or '~') result.Append('\\');
            result.Append(c);
        }
        return result.ToString();
    }

    private static string Title(string text)
    {
        text = Exchange.Lines(text);
        // Mezery na krajích by jinak zanikly.
        int from = 0, to = text.Length;
        while (from < to && text[from] is ' ' or '\t') from++;
        while (to > from && text[to - 1] is ' ' or '\t') to--;
        static string Space(string part) => string.Concat(part.Select(c => $"&#{(int)c};"));
        string core = Escape(text[from..to]);
        if (LineStart().Match(core) is { Success: true } start)
            core = core.Insert(start.Groups[1].Success ? 0 : start.Groups[2].Index, "\\");
        if (core.EndsWith('#') && !core.EndsWith("\\#", StringComparison.Ordinal)) core = core.Insert(core.Length - 1, "\\");
        return Space(text[..from]) + core.Replace("\n", "<br>", StringComparison.Ordinal) + Space(text[to..]);
    }

    [GeneratedRegex(@"^(?:([#>+\-])|\d{1,9}([.)]))", RegexOptions.CultureInvariant)] private static partial Regex LineStart();
    [GeneratedRegex(@"^(#{1,6})(?:[ \t]+(.*?))?$", RegexOptions.CultureInvariant)] private static partial Regex Heading();
    [GeneratedRegex(@"^(?:[-*+]|\d{1,9}[.)])(?:[ \t]+(.*))?$", RegexOptions.CultureInvariant)] private static partial Regex Bullet();
    [GeneratedRegex(@"^(?:(?:-[ \t]*){3,}|(?:\*[ \t]*){3,}|(?:_[ \t]*){3,})$", RegexOptions.CultureInvariant)] private static partial Regex Rule();
    [GeneratedRegex(@"[ \t]+#+[ \t]*$", RegexOptions.CultureInvariant)] private static partial Regex HeadingEnd();
    [GeneratedRegex(@"!?\[([^\[\]]*)\]\([^()]*\)", RegexOptions.CultureInvariant)] private static partial Regex Links();
    [GeneratedRegex(@"\*\*(\S(?:.*?\S)?)\*\*|(?<!\w)__(\S(?:.*?\S)?)__(?!\w)|~~(\S(?:.*?\S)?)~~|`([^`]+)`", RegexOptions.CultureInvariant)] private static partial Regex Strong();
    [GeneratedRegex(@"\*(\S(?:[^*]*?\S)?)\*|(?<!\w)_(\S(?:[^_]*?\S)?)_(?!\w)", RegexOptions.CultureInvariant)] private static partial Regex Emphasis();
    [GeneratedRegex(@"<br[ \t]*/?>", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)] private static partial Regex Break();
    [GeneratedRegex(@"</?[A-Za-z][^<>]*>|<!--", RegexOptions.CultureInvariant)] private static partial Regex Html();
    [GeneratedRegex(@"&(?:#\d{1,7}|#[xX][0-9a-fA-F]{1,6}|[A-Za-z]\w{1,31});", RegexOptions.CultureInvariant)] private static partial Regex Entity();

    /// <summary>Řádkový zápis na prostý text. Značky formátování a adresy odkazů se vynechají a ohlásí.</summary>
    private static string Plain(string text, int line, ImportNotes notes)
    {
        if (text.Length > 64000) throw new InvalidDataException($"Řádek {line} je příliš dlouhý.");
        var guarded = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            int mark = text[i] == '\\' && i + 1 < text.Length ? Punctuation.IndexOf(text[i + 1]) : -1;
            if (mark < 0) guarded.Append(text[i]);
            else { guarded.Append((char)(Guarded + mark)); i++; }
        }
        string s = guarded.ToString();
        string Strip(Regex what, string note)
        {
            string next = what.Replace(s, m => m.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value);
            if (next != s) notes.Add(note, line);
            return next;
        }
        s = Strip(Links(), "Adresa odkazu nebo obrázku se nepřevzala, zůstal její text");
        s = Strip(Strong(), "Formátování textu se převedlo na prostý text");
        s = Strip(Emphasis(), "Formátování textu se převedlo na prostý text");
        s = Break().Replace(s, "\n");
        if (Html().IsMatch(s)) notes.Add("HTML zůstalo jako obyčejný text", line);
        s = Entity().Replace(s, m => WebUtility.HtmlDecode(m.Value));
        return string.Create(s.Length, s, static (span, source) =>
        {
            for (int i = 0; i < span.Length; i++)
                span[i] = source[i] >= Guarded && source[i] < Guarded + Punctuation.Length ? Punctuation[source[i] - Guarded] : source[i];
        });
    }

    private static int Indent(string line, out string body)
    {
        int width = 0, at = 0;
        for (; at < line.Length && line[at] is ' ' or '\t'; at++) width += line[at] == '\t' ? 4 - width % 4 : 1;
        body = line[at..];
        return width;
    }

    public static ImportedMap Read(string source, string name)
    {
        var lines = source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var notes = new ImportNotes();
        var tops = new List<OutlineItem>();
        var intro = new OutlineItem("");
        var headings = new List<(int Level, OutlineItem Item)>();
        var bullets = new List<(int Indent, OutlineItem Item)>();
        var noted = new HashSet<OutlineItem>(); // Poznámka může začínat prázdným řádkem, délka textu proto nestačí.
        OutlineItem? title = null;      // Odrážka, jejíž název ještě pokračuje na dalším řádku.
        OutlineItem? paragraph = null;  // Téma, k jehož poznámce patří rozepsaný odstavec.
        bool single = false;            // Odstavec má zatím jediný řádek, takže ho může podtržení změnit na nadpis.
        bool blank = true;
        string? fence = null;
        OutlineItem fenced = intro;
        int start = 0;

        if (lines[0].TrimEnd() == "---")
        {
            int end = Array.FindIndex(lines, 1, Math.Min(lines.Length - 1, 200), l => l.TrimEnd() is "---" or "...");
            if (end > 0) { notes.Add("Hlavička souboru se nepřevzala", 1); start = end + 1; }
        }

        void Append(OutlineItem to, string text, bool joined)
        {
            if (!noted.Add(to)) to.Note += joined ? "\n" : "\n\n";
            to.Note += text;
            if (to.Note.Length > 32000) throw new InvalidDataException($"Poznámka je delší než 32 000 znaků u tématu: {SheetBuilder.Short(to.Text)}");
        }
        // Text patří nejhlubší odrážce, pod kterou je odsazený, jinak nadpisu.
        OutlineItem Owner(int indent)
        {
            while (bullets.Count > 0 && bullets[^1].Indent >= indent) bullets.RemoveAt(bullets.Count - 1);
            return bullets.Count > 0 ? bullets[^1].Item : headings.Count > 0 ? headings[^1].Item : intro;
        }
        void AddHeading(int level, string text)
        {
            bullets.Clear();
            while (headings.Count > 0 && headings[^1].Level >= level) headings.RemoveAt(headings.Count - 1);
            var item = new OutlineItem(text);
            (headings.Count > 0 ? headings[^1].Item.Children : tops).Add(item);
            headings.Add((level, item));
        }

        for (int i = start; i < lines.Length; i++)
        {
            int number = i + 1, indent = Indent(lines[i], out string body);
            if (fence != null)
            {
                if (body.TrimEnd() is var close && close.Length >= fence.Length && close.All(c => c == fence[0])) { fence = null; blank = true; }
                else Append(fenced, lines[i], joined: !blank);
                if (fence != null) blank = false;
                continue;
            }
            body = body.TrimEnd();
            if (body.Length == 0) { blank = true; title = paragraph = null; continue; }
            bool follows = !blank;
            blank = false;

            if (body[0] == '>')
            {
                // Mezery na konci řádku citace patří do poznámky.
                Indent(lines[i], out string raw);
                string quote = raw.Length > 1 && raw[1] == ' ' ? raw[2..] : raw[1..];
                var owner = follows && paragraph != null ? paragraph : Owner(indent);
                Append(owner, Plain(quote, number, notes), joined: follows && paragraph == owner);
                paragraph = owner;
                title = null; single = false;
                continue;
            }
            if (body.StartsWith("```", StringComparison.Ordinal) || body.StartsWith("~~~", StringComparison.Ordinal))
            {
                fence = new(body[0], body.TakeWhile(c => c == body[0]).Count());
                fenced = Owner(indent);
                notes.Add("Blok kódu zůstal jako poznámka", number);
                blank = true; title = paragraph = null;
                continue;
            }
            if (single && follows && paragraph != null && bullets.Count == 0 && indent < 4
                && (body.All(c => c == '=') || body.Length > 1 && body.All(c => c == '-')))
            {
                int cut = paragraph.Note.LastIndexOf("\n\n", StringComparison.Ordinal);
                string text = cut < 0 ? paragraph.Note : paragraph.Note[(cut + 2)..];
                paragraph.Note = cut < 0 ? "" : paragraph.Note[..cut];
                if (cut < 0) noted.Remove(paragraph);
                AddHeading(body[0] == '=' ? 1 : 2, text);
                paragraph = null; single = false;
                continue;
            }
            if (indent < 4 && Heading().Match(body) is { Success: true } heading)
            {
                AddHeading(heading.Groups[1].Length, Plain(HeadingEnd().Replace(" " + heading.Groups[2].Value, "").Trim(), number, notes));
                title = paragraph = null; single = false;
                continue;
            }
            if (Rule().IsMatch(body)) { title = paragraph = null; single = false; continue; }
            if (Bullet().Match(body) is { Success: true } bullet)
            {
                bool dropped = false;
                while (bullets.Count > 0 && bullets[^1].Indent > indent) { bullets.RemoveAt(bullets.Count - 1); dropped = true; }
                if (bullets.Count > 0 && bullets[^1].Indent == indent) bullets.RemoveAt(bullets.Count - 1);
                else if (dropped)
                    throw new InvalidDataException($"Odsazení odrážky na řádku {number} neodpovídá žádné předchozí úrovni.");
                var item = new OutlineItem(Plain(bullet.Groups[1].Value, number, notes));
                (bullets.Count > 0 ? bullets[^1].Item.Children : headings.Count > 0 ? headings[^1].Item.Children : tops).Add(item);
                bullets.Add((indent, item));
                title = item; paragraph = null; single = false;
                continue;
            }
            if (body[0] == '|') notes.Add("Tabulka zůstala jako text v poznámce", number);
            string plain = Plain(body, number, notes);
            if (follows && title != null) { title.Text += " " + plain; continue; }
            if (follows && paragraph != null) { Append(paragraph, plain, joined: true); single = false; continue; }
            paragraph = Owner(indent);
            Append(paragraph, plain, joined: false);
            single = true;
            title = null;
        }
        if (fence != null) notes.Add("Blok kódu nemá konec");
        return new(SheetBuilder.FromOutline(SheetBuilder.Root(tops, intro.Note, name)), ExchangeFormat.Markdown, notes.ToArray());
    }
}
