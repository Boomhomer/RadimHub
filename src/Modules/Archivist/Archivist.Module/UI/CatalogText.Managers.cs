using System.Globalization;
using System.Text.Json.Nodes;
using RadimHub.Archivist;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>Collections, tags, places and bulk changes in words.</summary>
internal static partial class CatalogText
{
    internal static IReadOnlyList<string> PeriodCodes => [.. Categories.Keys];

    public static string CollectionTitle(CollectionInfo c) => OneLine(c.Name, 120) is { Length: > 0 } name ? name : NoTitle;

    public static string CollectionLine(CollectionInfo c) => string.Join(" · ", new[] { OneLine(c.Code, 30), Records(c.Members.Count), c.Undecided > 0 ? $"nerozhodnuto: {c.Undecided}" : "" }.Where(p => p.Length > 0));

    private static string Time(JsonNode? milliseconds)
    {
        if (StrictJson.Kind(milliseconds) == System.Text.Json.JsonValueKind.Number && long.TryParse(milliseconds!.ToJsonString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long value) && value is > 0 and < 253_402_300_800_000)
            return DateTimeOffset.FromUnixTimeMilliseconds(value).ToLocalTime().ToString("d. M. yyyy H:mm", CultureInfo.GetCultureInfo("cs-CZ"));
        return OneLine(Value(milliseconds, 60));
    }

    private static void List(ReportText report, string heading, IReadOnlyList<CatalogEntry> entries)
    {
        if (entries.Count == 0) return;
        report.Section(heading);
        foreach (var entry in entries.Take(Listed)) report.Pair(OneLine(entry.Id, 40), Title(entry.Item) + (PlaceAndTime(entry.Item) is { Length: > 0 } more ? " · " + more : ""));
        More(report, entries.Count);
    }

    public static ReportText Collection(object? item, CatalogIndex index)
    {
        var report = new ReportText();
        if (item is not CollectionInfo c)
        {
            report.Title("Zatím žádné kolekce");
            report.Text("Kolekci založí tlačítko Nová kolekce. Záznamy do ní přidáte v Katalogu: vyberte je a zvolte Hromadně.");
            return report;
        }
        var members = c.Members.Select(index.Search.Find).OfType<CatalogEntry>().ToArray();
        report.Title(CollectionTitle(c));
        if (OneLine(c.Code) is { Length: > 0 } code) report.Pair("Kód", code);
        if (c.Description.Trim().Length > 0) report.Pair("Popis", Value(JsonValue.Create(c.Description)));
        report.Pair("Záznamy", members.Length == 0 ? "Zatím žádné" : Records(members.Length) + " · " + string.Join(", ", members.GroupBy(m => CatalogSearch.TypeOf(m.Item)).OrderByDescending(g => g.Count()).Select(g => $"{TypeName(g.Key)}: {g.Count():N0}")));
        report.Pair("Titulní záznam", c.CoverUndecided ? "Nerozhodnutý z importu, původní hodnota zůstává" : c.Cover is { } cover ? $"{OneLine(cover, 40)} {Title(index.Search.Find(cover)!.Item)}" : "Není určený");
        if (c.Undecided > 0) report.Warning($"{Count(c.Undecided, "vazba z importu není rozhodnutá", "vazby z importu nejsou rozhodnuté", "vazeb z importu není rozhodnutých")}. Do kolekce se nepočítá a žádná úprava ji nepřepíše. Podrobnosti jsou v Diagnostice.");
        if (c.Fixed) report.Warning("Seznam záznamů má neobvyklou podobu. Zůstane, jak je, a členství tu nejde měnit.");
        if (index.CollectionSource(c.Id) is { } raw) { report.Pair("Vytvořeno", Time(raw["createdAt"])); report.Pair("Změněno", Time(raw["updatedAt"])); }
        List(report, "Členové v pořadí kolekce", members);
        return report;
    }

    public static ReportText Tag(object? item, CatalogIndex index)
    {
        var report = new ReportText();
        if (item is not TagInfo tag) { report.Title("Zatím žádné štítky"); report.Text("Štítky se přidávají v úpravě záznamu nebo hromadně. Tady pak půjdou přejmenovat a dostat barvu."); return report; }
        report.Title(OneLine(tag.Name, 120) is { Length: > 0 } name ? name : "(prázdný text)");
        report.Pair("Použití", tag.Records == 0 ? "V žádném záznamu, je uložený jen vzhled" : Records(tag.Records));
        string look = string.Join(", ", new[] { ("barva", tag.Style.Color), ("text", tag.Style.Text), ("okraj", tag.Style.Border), ("stín", tag.Style.Shadow), ("znak", tag.Style.Icon.Length > 0 ? tag.Style.Icon : null) }.Where(p => p.Item2 != null).Select(p => $"{p.Item1} {p.Item2}"));
        report.Pair("Vzhled", tag.Unusual ? "Uložený v neobvyklé podobě, zůstává beze změny" : look.Length > 0 ? look : tag.HasStyle ? "Uložený, bez použitelných barev" : "Výchozí");
        string key = CatalogSearch.Fold(tag.Name).Trim();
        var similar = index.Tags.Where(t => t.Name != tag.Name && CatalogSearch.Fold(t.Name).Trim() == key).ToArray();
        if (similar.Length > 0)
        {
            report.Pair("Podobné štítky", string.Join(", ", similar.Take(5).Select(t => $"„{OneLine(t.Name, 60)}“ ({t.Records:N0})")));
            report.Muted("Heritage je sám neslučuje. Sloučíte je přejmenováním na stejný název.");
        }
        List(report, "Záznamy", [.. index.Search.Entries.Where(e => e.Item.Tags.Contains(tag.Name, StringComparer.Ordinal))]);
        return report;
    }

    public static string WarningTitle(PlaceWarning w) => w.Kind switch
    {
        PlaceWarningKind.MoreGerman => $"{OneLine(w.Shared, 60)}: více německých názvů", PlaceWarningKind.MoreCzech => $"{OneLine(w.Shared, 60)}: více českých názvů", _ => $"{OneLine(w.Shared, 60)}: možný překlep"
    };
    public static string WarningLine(PlaceWarning w) => string.Join(" / ", w.Others.Prepend(w.Kept).Select(w.ValueOf).Distinct().Select(v => OneLine(v, 60)));

    public static ReportText PlaceEntry(object? item, CatalogIndex index)
    {
        var report = new ReportText();
        int unusual = index.UnusualPlaces;
        switch (item)
        {
            case PlaceEntry place:
                report.Title(OneLine(place.Czech, 120));
                report.Pair("Německy", OneLine(place.German));
                report.Pair("Současná země", CountryCatalog.Find(place.CountryCode) is { } country
                    ? $"{country.Code} – {country.CzechName} ({country.EnglishName})"
                    : "Neurčeno");
                report.Pair("Další názvy", place.Aliases.Count == 0 ? "Žádné" : OneLine(string.Join(", ", place.Aliases), LongValue));
                int usedCount = index.Search.Entries.Count(e => CatalogSearch.Fold(e.CityLabel) == CatalogSearch.Fold(place.Czech));
                report.Pair("Související záznamy", usedCount == 0 ? "Žádný záznam nemá toto město" : Records(usedCount));
                report.Muted("Slovník napovídá při psaní města a doplňuje prázdnou zemi a německý název. Jeho úprava ani smazání uložené záznamy nemění.");
                break;
            case PlaceWarning warning:
                report.Title(WarningTitle(warning));
                foreach (var entry in warning.Others.Prepend(warning.Kept)) report.Pair(entry == warning.Kept ? "Zůstane" : "Liší se", $"{OneLine(entry.Czech, 80)} – {OneLine(entry.German, 80)}" + (entry.Aliases.Count > 0 ? $" ({OneLine(string.Join(", ", entry.Aliases))})" : ""));
                string kept = OneLine(warning.ValueOf(warning.Kept), 80);
                report.Section("Co s tím");
                report.Pair("Sjednotit", $"Ostatní položky dostanou název „{kept}“. Shodné položky se spojí do jedné.");
                report.Pair("Na aliasy", $"Odlišné názvy se uloží jako další názvy položky „{kept}“ a ostatní položky zmizí.");
                report.Pair("Ignorovat", "Nic se nezmění a upozornění se už neukáže.");
                break;
            default:
                report.Title("Slovník míst je prázdný");
                report.Text("Dvojice českého a německého názvu napovídají při psaní města v záznamu. Přidá je Nové místo nebo import souboru z PostcardCollectoru.");
                break;
        }
        if (unusual > 0) report.Muted($"{Count(unusual, "položka bez českého nebo německého názvu zůstává", "položky bez českého nebo německého názvu zůstávají", "položek bez českého nebo německého názvu zůstává")} v katalogu beze změny.");
        return report;
    }

    /// <summary>The preview of a bulk change, with the numbers of the plan that will be written.</summary>
    public static ReportText Bulk(BulkPlan plan, BulkEdit edit)
    {
        var report = new ReportText();
        report.Title(plan.Problems.Count > 0 ? "Změnu nejde provést" : plan.Changed == 0 ? "Nic se nezmění" : $"Změní se {Records(plan.Changed)} z {plan.Selected:N0}");
        foreach (var problem in plan.Problems) report.Warning($"{BulkName(problem.Path)}: {problem.Message}");
        if (plan.Changed == 0) report.Text("Vybrané záznamy už zadané hodnoty mají" + (edit.OnlyEmpty ? " nebo nemají prázdná pole." : "."));
        foreach (var field in plan.Fields) report.Pair(BulkName(field.Path), Records(field.Records) + (field.Overwritten > 0 ? $", přepíše {Count(field.Overwritten, "dosavadní hodnotu", "dosavadní hodnoty", "dosavadních hodnot")}" : ""));
        if (plan.Kept > 0) report.Warning($"{Records(plan.Kept)} má některé pole uložené v neobvyklé podobě. Taková hodnota se nezmění, ostatní změny se v záznamu provedou.");
        if (plan.Samples.Count > 0) report.Section("Ukázka změn");
        foreach (var (id, path, before, after) in plan.Samples)
            report.Pair(OneLine(id, 40), $"{BulkName(path)}: {Shown(path, before)} → {Shown(path, after)}");
        if (plan.Changed > 0 && plan.Problems.Count == 0) report.Muted("Zapíše se vše najednou, nebo nic. Hromadnou změnu nejde vzít jedním krokem zpět.");
        return report;

        static string BulkName(string path) => path switch { "category" => "Období", "documentType" => "Typ dokumentu", "wishlist" => "Wishlist", _ => FieldName(path) };
        static string Shown(string path, string value) => value.Trim().Length == 0 ? "(prázdné)" : $"„{OneLine(path switch { "category" => Category(value), "documentType" => TypeName(value), _ => value }, 80)}“";
    }
}
