using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace RadimHub.Harvester;

public enum CheckState { Ready, Warning, NeedsChoice, Unsupported, Skipped }
public enum LinkKind { Site, Picture, Unknown, Invalid }

public sealed record EprelChoice(string Number, int Row);

/// <summary>One product of the list, merged from all rows with the same code.</summary>
public sealed record HarvestProduct(string Code, IReadOnlyList<string> Links, IReadOnlyList<EprelChoice> Eprels, IReadOnlyList<int> Rows, string? WrongEprel)
{
    /// <summary>Chosen number when the rows disagree. An empty text means without documents.</summary>
    public string? Choice { get; init; }
    public string? Eprel => Eprels.Count == 1 ? Eprels[0].Number : Eprels.Any(item => item.Number == Choice) ? Choice : null;
    public bool NeedsChoice => Eprels.Count > 1 && Choice == null;
}

public sealed record ProductCheck(CheckState State, string Text)
{
    /// <summary>Products with a missing choice are downloaded without documents.</summary>
    public bool Downloads => State is CheckState.Ready or CheckState.Warning or CheckState.NeedsChoice;
}

public static class ProductList
{
    /// <summary>Adds rows to the list. Rows with the same code are joined in the order of the table.</summary>
    public static IReadOnlyList<HarvestProduct> Add(IReadOnlyList<HarvestProduct> products, IReadOnlyList<SourceRow> rows)
    {
        var list = products.ToList();
        foreach (var row in rows.Where(row => row.Code.Length > 0))
        {
            string? number = Eprel.Number(row.Eprel);
            int at = list.FindIndex(product => product.Code.Equals(row.Code, StringComparison.OrdinalIgnoreCase));
            var old = at < 0 ? new(row.Code, [], [], [], null) : list[at];
            var merged = old with
            {
                Links = old.Links.Concat(row.Links).Distinct().ToArray(), Rows = old.Rows.Append(row.Row).ToArray(),
                Eprels = number is { Length: > 0 } && old.Eprels.All(item => item.Number != number) ? old.Eprels.Append(new(number, row.Row)).ToArray() : old.Eprels,
                WrongEprel = number == null ? row.Eprel : old.WrongEprel
            };
            // A new different number has to be decided again.
            if (merged.Eprels.Count != old.Eprels.Count) merged = merged with { Choice = null };
            if (at < 0) list.Add(merged); else list[at] = merged;
        }
        return list;
    }

    public static LinkKind Kind(string link) => !Uri.TryCreate(link, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || uri.UserInfo.Length > 0 ? LinkKind.Invalid :
        Sites.Find(uri) != null ? LinkKind.Site : Regex.IsMatch(uri.AbsolutePath, @"\.(?:jpe?g|png|webp|avif|tiff?|bmp|gif)$", RegexOptions.IgnoreCase) ? LinkKind.Picture : LinkKind.Unknown;

    /// <summary>Result of the check before the download. With detection an unknown web is tried and only marked.</summary>
    public static ProductCheck Check(HarvestProduct product, bool detection)
    {
        var kinds = product.Links.Select(Kind).ToArray();
        int wrong = kinds.Count(kind => kind == LinkKind.Invalid), unknown = kinds.Count(kind => kind == LinkKind.Unknown);
        if (wrong == kinds.Length && product.Eprels.Count == 0)
            return new(CheckState.Skipped, wrong > 0 ? "Neplatný odkaz, přeskočí se" : product.WrongEprel != null ? "EPREL není číslo, přeskočí se" : "Bez odkazu, přeskočí se");
        if (unknown > 0 && !detection) return new(CheckState.Unsupported, "Web zatím není podporovaný");
        if (product.NeedsChoice) return new(CheckState.NeedsChoice, "Různá čísla EPREL, vyber jedno");
        var notes = new List<string>();
        if (wrong > 0) notes.Add(wrong == 1 ? "Jeden odkaz je neplatný" : $"Neplatné odkazy: {wrong}");
        if (product.WrongEprel != null) notes.Add(product.Eprels.Count > 0 ? "V jednom řádku není EPREL číslo" : "EPREL není číslo, stáhnou se jen obrázky");
        if (product.Rows.Count > 1) notes.Add($"Spojeno z více řádků ({product.Rows.Count})");
        if (unknown > 0) notes.Add("Neznámý web, galerie se zkusí najít");
        return notes.Count > 0 ? new(CheckState.Warning, string.Join(" · ", notes)) : new(CheckState.Ready, "V pořádku");
    }

    /// <summary>Products as a table for INPUT.xlsx: code, EPREL and links.</summary>
    public static string Copy(IEnumerable<HarvestProduct> products) => string.Concat(products.Select(product =>
        string.Join('\t', new[] { product.Code, product.Eprel ?? "" }.Concat(product.Links).Select(value => value.IndexOfAny(['\t', '\n', '"']) < 0 ? value : "\"" + value.Replace("\"", "\"\"") + "\"")) + "\r\n"));

    /// <summary>The same table in the clipboard format of HTML. Excel would read a code in the plain text as a number and drop its leading zeros.</summary>
    public static string CopyHtml(IEnumerable<HarvestProduct> products)
    {
        const string before = "<html><head><meta charset=\"utf-8\"></head><body>\r\n<!--StartFragment-->", after = "<!--EndFragment-->\r\n</body></html>";
        string table = "<table>" + string.Concat(products.Select(product => "<tr><td style='mso-number-format:\"\\@\"'>" + WebUtility.HtmlEncode(product.Code) + "</td>" +
            string.Concat(product.Links.Prepend(product.Eprel ?? "").Select(value => "<td>" + WebUtility.HtmlEncode(value) + "</td>")) + "</tr>")) + "</table>";
        // The header carries positions in bytes and its own length does not change with them.
        int start = Header(0, 0, 0, 0).Length, from = start + before.Length, to = from + Encoding.UTF8.GetByteCount(table);
        return Header(start, to + after.Length, from, to) + before + table + after;

        static string Header(int start, int end, int from, int to) => $"Version:0.9\r\nStartHTML:{start:D10}\r\nEndHTML:{end:D10}\r\nStartFragment:{from:D10}\r\nEndFragment:{to:D10}\r\n";
    }
}
