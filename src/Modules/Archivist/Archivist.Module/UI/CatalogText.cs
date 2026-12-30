using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using RadimHub.Archivist;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// The catalogue in words. Only existing values are shown: an empty field is left out, an unknown type, field or shape is
/// named as it is and nothing is guessed or corrected.
/// </summary>
internal static partial class CatalogText
{
    internal const string NoTitle = "(bez názvu)";
    internal const int Listed = 100, OtherFields = 40, LongValue = 4000, ShortValue = 200;

    private static readonly Dictionary<string, string> Types = Names("postcard=Pohlednice|correspondenceCard=Korespondenční lístek|photograph=Fotografie|invoice=Faktura|letter=Dopis|booklet=Brožura|accordionFold=Leporelo|book=Kniha|multipageDocument=Vícestránkový dokument");
    private static readonly Dictionary<string, string> Categories = Names("pre1945=Do roku 1945|communist=1945–1989|post1989=Po roce 1989|other=Ostatní");
    private static readonly Dictionary<string, string> Parts = Names("mainDocument=Hlavní dokument|envelope=Obálka|postalReceipt=Podací lístek|attachment=Příloha|insert=Vložený dokument|detailScan=Doplňkový scan|cover=Obálka / přebal|overviewScan=Celkový scan|endpapers=Předsádky");
    private static readonly Dictionary<string, string> Basic = Names("title=Název|city=Město|germanName=Město německy|country=Země|year=Rok / období|category=Kategorie|tags=Štítky|notes=Poznámky|wishlist=Hledám|wishlistNote=Poznámka k hledání|wishlistSourceUrl=Zdroj (webová adresa)");
    private static readonly Dictionary<string, string> Post = Names("isPosted=Odesláno|sentDate=Datum odeslání|hasStamp=Známka|isPostmarked=Razítko|isFilled=Popsáno");
    private static readonly Dictionary<string, string> Place = Names("label=Název|germanLabel=Název německy|description=Popis|city=Město|region=Oblast|countryCode=Země|latitude=Zeměpisná šířka|longitude=Zeměpisná délka|accuracy=Přesnost");
    private static readonly Dictionary<string, string> Details = Names("sender=Odesílatel|recipient=Příjemce|sentFrom=Odesláno z|sentDate=Datum odeslání|messageText=Text|pageCount=Počet stran|envelopeIncluded=Obálka přiložena|backNote=Poznámka k rubu|" +
        "photographerOrStudio=Fotograf / ateliér|photoPlace=Místo fotografie|technique=Technika|originality=Původnost|sceneDescription=Popis scény|depictedPeople=Zobrazené osoby|" +
        "issuerCompany=Vystavující společnost|invoiceNumber=Číslo faktury|issueDate=Datum vystavení|dueDate=Datum splatnosti|currency=Měna|amountText=Částka|subject=Předmět|paymentStatus=Stav platby|companyStamp=Firemní razítko|companySignature=Podpis|" +
        "author=Autor|publisher=Vydavatel|publicationPlace=Místo vydání|language=Jazyk|edition=Edice|printRun=Náklad|closedDimensions=Rozměry (zavřeno)|unfoldedDimensions=Rozměry (rozloženo)|" +
        "expectedPageCount=Očekávaný počet stran|expectedPanelCount=Očekávaný počet panelů|bindingOrFormat=Provedení / vazba|foldingStyle=Způsob skládání|accordionBackOrder=Pořadí rubu|specimenCondition=Stav exempláře");
    private static readonly Dictionary<string, string> Sections = Names("(root)=Oddíly souboru|postcards=Záznamy|collections=Kolekce|placeDictionary=Slovník míst");
    private static readonly Dictionary<string, string> Reasons = Names("missing=ID chybělo|notText=ID nebylo text|blank=ID bylo prázdné|duplicate=ID se opakovalo");
    private static readonly Dictionary<string, string> Codes = Names("identityDuplicate=Stejné ID u více záznamů|identitySimilar=Snadno zaměnitelná ID|linkInvalid=Neplatná vazba kolekce|linkDangling=Vazba na záznam, který neexistuje|linkUnconfirmed=Vazba s jinak zapsaným ID|linkAmbiguous=Vazba odpovídá více záznamům|" +
        "identity.missing=Chybějící ID|identity.notText=ID není text|identity.blank=Prázdné ID|identity.duplicate=Opakované ID|wrongSectionType=Oddíl má jiný typ, než čte 1.7.0|notAnObject=Položka není záznam|unknownSection=Neznámý oddíl|" +
        "linkRepeated=Opakovaná vazba v kolekci|coverNotMember=Titulní záznam není v kolekci|unexpectedType=Hodnota má nečekaný typ|unknownRecordField=Neznámé pole záznamu|unknownCollectionField=Neznámé pole kolekce|unknownPlaceField=Neznámé pole místa|" +
        "unknownLocationField=Neznámé pole lokality|unknownComponentField=Neznámé pole části|unknownPageField=Neznámé pole strany|unknownDocumentType=Neznámý typ dokumentu|missingDocumentType=Chybějící typ dokumentu|unknownComponentType=Neznámý typ části|" +
        "positionOutOfRange=Souřadnice mimo rozsah|unsafePath=Nepoužitelná cesta k obrázku|unsafeLink=Odkaz, který není web|componentNotAnObject=Část dokumentu nemá platný tvar|pageNotAnObject=Strana nemá platný tvar|componentIdNotUnique=Část bez jedinečného ID|pageIdNotUnique=Strana bez jedinečného ID");
    // Shown elsewhere in the detail: identity, pictures, parts and times.
    private static readonly HashSet<string> Elsewhere = new([.. Basic.Keys, .. Post.Keys, "id", "documentType", "documentDetails", "components", "location", "viewHeading", "viewFov", "viewRange", "createdAt", "updatedAt",
        .. new[] { "Front", "Back" }.SelectMany(s => new[] { "", "Key", "FileName", "OriginalName", "RelativePath", "ThumbKey" }.Select(p => "image" + s + p))], StringComparer.Ordinal);

    private static readonly Dictionary<string, string> Choices = Names("paymentStatus.paid=Zaplaceno|paymentStatus.unpaid=Nezaplaceno|paymentStatus.unknown=Neznámé|originality.original=Originál|originality.reproduction=Reprodukce|originality.unknown=Neznámé|" +
        "foldingStyle.unknown=Neurčeno|foldingStyle.accordion=Harmonika|foldingStyle.other=Jiné|" +
        "accordionBackOrder.reverse=Obrácené (B za koncem A)|accordionBackOrder.forward=Stejné pořadí (1 → N)|accordionBackOrder.custom=Vlastní|" +
        "specimenCondition.unknown=Neurčeno|specimenCondition.intact=Bez zaznamenané vady|specimenCondition.damaged=Poškozený");
    private static readonly JsonSerializerOptions Compact = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static Dictionary<string, string> Names(string text) => text.Split('|').Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => p[1], StringComparer.Ordinal);
    private static string Name(Dictionary<string, string> names, string code) => names.GetValueOrDefault(code) ?? code;

    public static string Count(long count, string one, string few, string many) => $"{count.ToString("N0", CultureInfo.GetCultureInfo("cs-CZ"))} {(count == 1 ? one : count is >= 2 and <= 4 ? few : many)}";
    public static string Records(long count) => Count(count, "záznam", "záznamy", "záznamů");

    /// <summary>One line for a list: no control characters and a sane length, whatever the value contains.</summary>
    public static string OneLine(string text, int limit = ShortValue)
    {
        if (text.Length > limit) text = Cut(text, limit);
        return text.AsSpan().ContainsAnyInRange('\0', '\x1F') || text.Contains('\x7F') ? string.Concat(text.Select(c => char.IsControl(c) ? ' ' : c)).Trim() : text.Trim();
    }

    private static string Cut(string text, int limit) => text[..(char.IsHighSurrogate(text[limit - 1]) ? limit - 1 : limit)] + "…";

    public static string Type(CatalogItem item) => item.Raw.ContainsKey("documentType")
        ? Types.GetValueOrDefault(item.DocumentType) ?? $"Neznámý typ „{OneLine(Value(item.Raw["documentType"]), 60)}“" : "Typ neuveden";

    public static string Title(CatalogItem item) => OneLine(item.Title) is { Length: > 0 } title ? title : NoTitle;

    /// <summary>The line under the title of a card: the place and the year, or the period when there is no year.</summary>
    public static string PlaceAndTime(CatalogItem item)
    {
        string year = OneLine(item.Text("year"), 40);
        return string.Join(" · ", new[] { OneLine(item.Text("city"), 60), year.Length > 0 ? year : item.Text("category").Length > 0 ? Category(item.Text("category")) : "" }.Where(p => p.Length > 0));
    }

    public static string Category(string code) => code.Length == 0 ? "Neuvedeno" : OneLine(Name(Categories, code), 60);
    public static string TypeName(string code) => code == CatalogSearch.OtherType ? "Jiný nebo neuvedený" : Name(Types, code);

    /// <summary>The label of a field in the form; the same date exists twice, so the one of the document says so.</summary>
    public static string FieldName(string path) => path == "documentDetails.sentDate" ? "Datum odeslání podle dokumentu"
        : path.Split('.') is [var parent, var field] ? Name(parent == "location" ? new(StringComparer.Ordinal) { ["label"] = "Název místa", ["germanLabel"] = "Název místa německy", ["description"] = "Popis místa" } : Details, field) : Name(Basic, path) is var name && name != path ? name : Name(Post, path);

    public static string Choice(string path, string code) => path == "category" ? Category(code) : Choices.GetValueOrDefault($"{path.Split('.')[^1]}.{code}") ?? code;

    /// <summary>What the form leaves alone, so that nobody looks for it or fears for it.</summary>
    public static string Kept(CatalogItem item)
    {
        var parts = new List<string>();
        if (item.Position is { } at) parts.Add(string.Create(CultureInfo.InvariantCulture, $"poloha {at.Latitude}, {at.Longitude}"));
        if (item.ViewHeading is { } heading) parts.Add($"směr pohledu {GalleryView.Wind(heading)}");
        // The form shows the front and the back, or all pages in the strip.
        if (!PageDraft.Needed(item.DocumentType, item.Raw) && MediaSlot.Declared(item).Count(s => s.Role is not ("front" or "back")) is > 0 and var images) parts.Add("obrázky: " + images);
        return "Beze změny zůstává i vše, co formulář neukazuje" + (parts.Count > 0 ? ": " + string.Join(", ", parts) : "") + ". Údaje jiných typů dokumentu se při změně typu neztratí.";
    }

    /// <summary>What is known about the images. Pictures themselves come in AR-06a.</summary>
    public static string Images(ImageEvidence images) => images switch { ImageEvidence.Undeclared => "bez obrázku", ImageEvidence.MissingAtImport => "při importu nenalezen", _ => "obrázek neověřen" };

    /// <summary>The stored value. Numbers as written, anything unexpected as JSON, an empty value as an empty text.</summary>
    internal static string Value(JsonNode? value, int limit = LongValue)
    {
        string text = StrictJson.Kind(value) switch
        {
            JsonValueKind.Null => "",
            JsonValueKind.String => StrictJson.Text(value)!.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n'),
            JsonValueKind.True => "ano",
            JsonValueKind.False => "ne",
            JsonValueKind.Number => value!.ToJsonString(),
            _ => value is JsonObject { Count: 0 } or JsonArray { Count: 0 } ? "" : value!.ToJsonString(Compact)
        };
        return text.Length > limit ? Cut(text, limit) + " (zkráceno)" : text;
    }

    private static void Pair(ReportText report, string label, JsonNode? value, Dictionary<string, string>? codes = null, int limit = LongValue)
    {
        string text = Value(value, limit);
        if (text.Trim().Length > 0) report.Pair(label, codes?.GetValueOrDefault(text) ?? text);
    }

    /// <summary>A section with its heading, or nothing when no line was added.</summary>
    private static void Section(ReportText report, string heading, Action fill)
    {
        int at = report.Lines.Count;
        report.Section(heading);
        fill();
        if (report.Lines.Count == at + 1) report.Lines.RemoveAt(at);
    }

    public static (string Type, string Text) Part(JsonObject part)
    {
        string type = OneLine(Name(Parts, Value(part["componentType"], 60)), 60), label = OneLine(Value(part["label"], 120));
        return (type.Length > 0 ? type : "Neznámá součást", (label.Length > 0 && label != type ? label + " · " : "") + Count(CatalogItem.Pages(part).Count(), "strana", "strany", "stran"));
    }

    public static ReportText Item(CatalogItem item, CatalogIndex index)
    {
        var report = new ReportText();
        report.Title(Title(item));
        report.Pair("Typ dokumentu", Type(item));
        report.Pair("ID", OneLine(item.Id));
        if (index.Assigned.TryGetValue(item.Id, out var assigned))
            report.Pair("Původ ID", $"Přiděleno při importu: {Name(Reasons, StrictJson.Text(assigned["reason"]) ?? "")}" + (Value(assigned["originalId"], 60) is { Length: > 0 } original ? $", původně „{OneLine(original)}“." : "."));
        if (index.Conflicts.TryGetValue(item.Id, out int conflicts))
            report.Warning($"Záznam se týká {Count(conflicts, "nerozhodnutého konfliktu", "nerozhodnutých konfliktů", "nerozhodnutých konfliktů")}. Podrobnosti jsou v Diagnostice.");
        Section(report, "Základní údaje", () =>
        {
            foreach (var (field, label) in Basic)
                if (field == "title" && Title(item) == item.Title) continue; // already the heading
                else if (field == "tags" && item.Raw["tags"] is JsonArray) { if (string.Join(", ", item.Tags) is { Length: > 0 } tags) report.Pair(label, OneLine(tags, LongValue)); }
                else if (field == "wishlist" && StrictJson.Kind(item.Raw[field]) == JsonValueKind.False) continue;
                else Pair(report, label, item.Raw[field], field == "category" ? Categories : null);
        });
        Section(report, "Kolekce", () =>
        {
            if (index.Search.Find(item.Id) is not { } entry) return;
            foreach (var collection in index.Collections.Where(c => entry.Collections.Contains(c.Id)).Take(OtherFields)) report.Pair(OneLine(collection.Code, 30) is { Length: > 0 } code ? code : "Kolekce", CollectionTitle(collection) + (collection.Cover == item.Id ? " · titulní záznam" : ""));
            foreach (var collection in index.Collections.Where(c => entry.UncertainCollections.Contains(c.Id)).Take(OtherFields)) report.Pair("Nerozhodnuto", $"{CollectionTitle(collection)} – vazba z importu čeká na rozhodnutí");
        });
        Section(report, "Údaje dokumentu", () =>
        {
            if (item.Details is { } details)
                foreach (var (field, value) in details.Take(OtherFields))
                    if (Choices.TryGetValue($"{field}.{StrictJson.Text(value)}", out string? choice)) report.Pair(Name(Details, field), choice); else Pair(report, OneLine(Name(Details, field), 60), value);
            else Pair(report, "Obsah", item.Raw["documentDetails"]);
        });
        Section(report, "Pošta", () => { foreach (var (field, label) in Post) Pair(report, label, item.Raw[field]); });
        Section(report, "Lokalita", () =>
        {
            if (item.Raw["location"] is JsonObject place) foreach (var (field, label) in Place) Pair(report, label, place[field]);
            else Pair(report, "Obsah", item.Raw["location"]);
            Pair(report, "Směr pohledu", item.Raw["viewHeading"]); Pair(report, "Úhel záběru", item.Raw["viewFov"]); Pair(report, "Dosah záběru", item.Raw["viewRange"]);
        });
        Section(report, "Součásti dokumentu", () =>
        {
            foreach (var part in item.Components.Take(OtherFields))
            {
                var (type, text) = Part(part);
                report.Pair(type, text);
            }
        });
        Section(report, "Obrázky", () =>
        {
            int count = 0;
            foreach (var slot in MediaSlot.Declared(item).Take(OtherFields))
            {
                count++;
                string role = slot.Role switch { "front" => "Přední strana", "back" => "Zadní strana", _ => "Další strana" };
                report.Pair(role, slot.Path.Length > 0 ? OneLine(slot.Path) : slot.Embedded ? "vložený přímo v katalogu" : slot.Key.Length + slot.ThumbKey.Length > 0 ? "jen klíč z prohlížeče"
                    : "jen název souboru " + OneLine(slot.FileName.Length > 0 ? slot.FileName : slot.OriginalName));
            }
            if (index.Search.Find(item.Id)?.Images == ImageEvidence.MissingAtImport) report.Text("Kontrola při importu originály nenašla. Je to stav z té doby, ne dnešní.");
            if (count > 0) report.Muted("Dnešní stav souborů ukazují náhledy a Katalog → Diagnostika a párování obrázků.");
        });
        Section(report, "Záznam", () => { Pair(report, "Vytvořeno", item.Raw["createdAt"]); Pair(report, "Změněno", item.Raw["updatedAt"]); });
        Section(report, "Další zachovaná pole", () =>
        {
            var others = item.Raw.Where(p => !Elsewhere.Contains(p.Key) && Value(p.Value, 1).Length > 0).ToArray();
            foreach (var (field, value) in others.Take(OtherFields)) Pair(report, OneLine(field, 60), value, limit: 500);
            if (others.Length > OtherFields) report.Muted($"… a dalších {others.Length - OtherFields}.");
        });
        return report;
    }

    // ---- Import -------------------------------------------------------------------------------------------------------

    /// <summary>The same description before the import (from the plan) and afterwards (from the stored report).</summary>
    public static void Import(ReportText report, JsonObject facts)
    {
        report.Section("Import z PostcardCollectoru 1.7.0");
        report.Pair("Zdroj", $"{Number(facts["sourceBytes"]) / 1024.0:N0} kB, otisk {(StrictJson.Text(facts["sourceSha256"]) ?? "")[..12]}");
        report.Pair("Ztráty", "Žádné. Z katalogu jde zpětně sestavit celý zdroj; porovnáno hodnotu po hodnotě.");
        foreach (var section in Objects(facts["sections"]))
            report.Pair(Name(Sections, StrictJson.Text(section["section"]) ?? ""), $"{Number(section["input"]):N0} ve zdroji, {Number(section["active"]):N0} převedeno"
                + (Number(section["conflicted"]) is > 0 and var conflicted ? $" (z toho {conflicted:N0} s konfliktem)" : "") + (Number(section["quarantined"]) is > 0 and var aside ? $", {aside:N0} v karanténě" : ""));
        report.Section("Typy dokumentů");
        foreach (var (type, count) in Counts(facts["types"])) report.Pair(type == "(other)" ? "Jiný nebo neuvedený" : Name(Types, type), count);

        var media = facts["declaredMedia"]!;
        report.Section("Obrázky");
        report.Warning("JSON neobsahuje binární originály obrázků. Katalog přebírá jen jejich názvy a cesty; samotné soubory uchovejte zvlášť.");
        report.Pair("Uvedeno v katalogu", $"{Number(media["slots"]):N0}: {Number(media["withRelativePath"]):N0} s cestou, {Number(media["withBrowserKeyOnly"]):N0} jen s klíčem prohlížeče, {Number(media["nameOnly"]):N0} jen s názvem, {Number(media["embedded"]):N0} vložených v JSONu");
        report.Pair("Stav médií", media["evidenceAttached"]!.GetValue<bool>() ? "Výsledek porovnání při importu je součástí katalogu. Dnešní stav souborů ověří Katalog → Diagnostika a párování obrázků." : "Neověřeno: import soubory nehledá ani nečte. Ověří je Katalog → Diagnostika a párování obrázků.");

        var conflicts = Counts(facts["openConflicts"]);
        report.Section("Konflikty k rozhodnutí");
        foreach (var (kind, count) in conflicts) report.Pair(Name(Codes, kind), count);
        if (conflicts.Count == 0) report.Text("Žádné.");
        else report.Muted("Nic se nerozhoduje automaticky. Konflikty zůstanou v katalogu otevřené.");
        Section(report, "Přidělená ID", () =>
        {
            foreach (var (reason, count) in Counts(facts["identitiesAssigned"])) report.Pair(Name(Reasons, reason), count);
        });
        Section(report, "Karanténa", () =>
        {
            var aside = Objects(facts["setAside"]).ToArray();
            foreach (var entry in aside.Take(Listed)) report.Pair(OneLine(StrictJson.Text(entry["source"]) ?? "", 60), Name(Codes, StrictJson.Text(entry["reason"]) ?? ""));
            More(report, aside.Length);
            if (aside.Length > 0) report.Muted("Položky nejdou zobrazit jako záznamy. Jejich obsah je v katalogu uložený beze změny.");
        });
        Section(report, "Upozornění", () =>
        {
            foreach (string severity in (string[])["warning", "info"])
                foreach (var (code, count) in Counts(facts["findings"]?[severity])) report.Pair(Name(Codes, code), count);
        });
    }

    public static ReportText Preview(string file, JsonObject details)
    {
        var report = new ReportText();
        report.Title("Souhrn importu");
        report.Muted($"{OneLine(file)} · zatím nebylo nic zapsáno");
        Import(report, details);
        ConflictList(report, details["conflicts"]);
        return report;
    }

    public static string Origin(CatalogOrigin origin) => origin switch
    {
        CatalogOrigin.Created => "založený v Heritage", CatalogOrigin.AsImported => "importovaný, beze změn", _ => "importovaný, od importu změněný"
    };

    public static ReportText Diagnostics(OpenCatalog open, CatalogIndex index, int unfinished, string media)
    {
        var catalog = open.Catalog;
        var report = new ReportText();
        report.Title("Stav katalogu");
        report.Pair("Původ", char.ToUpper(Origin(open.Origin)[0], CultureInfo.CurrentCulture) + Origin(open.Origin)[1..]);
        report.Pair("Kontrola", open.Origin == CatalogOrigin.Created ? "Soubor katalogu je úplný a platný." : "Katalog, uložený zdroj i zpráva o importu jsou úplné a patří k sobě.");
        report.Pair("Obsah", $"{Records(catalog.Records.Count)}, {Count(catalog.Collections?.Count ?? 0, "kolekce", "kolekce", "kolekcí")}");
        report.Pair("K rozhodnutí", index.OpenConflicts == 0 ? "Nic" : Count(index.OpenConflicts, "konflikt", "konflikty", "konfliktů"));
        if (catalog.Root["removed"] is JsonArray { Count: > 0 } removed) report.Pair("Smazáno zde", Records(removed.Count));
        report.Pair("Složka", open.Folder);
        report.Pair("Složka médií", media);
        report.Warning("Katalog se zálohuje spolu s RadimNexusem, pokud je v záloze vybraný modul Heritage. Původní obrázky v záloze nejsou, zálohujte je v Nastavení → Záloha médií nebo sami.");
        if (unfinished > 0) report.Muted($"Ve složce katalogů {(unfinished == 1 ? "zůstal 1 nedokončený soubor" : $"zůstalo nedokončených souborů: {unfinished}")} po přerušené operaci. Heritage je nepoužívá.");
        if (open.Report is { } facts) Import(report, facts);
        ConflictList(report, catalog.Conflicts);
        return report;
    }

    private static void ConflictList(ReportText report, JsonNode? conflicts)
    {
        var open = Objects(conflicts).Where(c => StrictJson.Text(c["state"]) == "open").ToArray();
        if (open.Length == 0) return;
        report.Section("Seznam konfliktů");
        foreach (var conflict in open.Take(Listed))
        {
            string value = OneLine(Value(conflict["value"], 60)), owner = OneLine(Value(conflict["owner"], 60));
            var gone = (conflict["removedCandidates"] as JsonArray ?? []).Select(StrictJson.Text).ToHashSet();
            string candidates = string.Join(", ", (conflict["candidates"] as JsonArray ?? []).Take(5).Select(c => OneLine(Value(c, 60)) + (gone.Contains(StrictJson.Text(c)) ? " (smazaný)" : ""))) + (conflict["candidates"] is JsonArray { Count: > 5 } ? " …" : "");
            report.Pair(StrictJson.Text(conflict["id"]) ?? "", Name(Codes, StrictJson.Text(conflict["kind"]) ?? "") + (owner.Length > 0 ? $" · kolekce {owner}" : "") + (value.Length > 0 ? $" · hodnota „{value}“" : "")
                + (candidates.Length > 0 ? $" · možné záznamy: {candidates}" : ""));
        }
        More(report, open.Length);
    }

    private static void More(ReportText report, int count) { if (count > Listed) report.Muted($"… a dalších {count - Listed:N0}."); }
    private static IEnumerable<JsonObject> Objects(JsonNode? list) => (list as JsonArray ?? []).OfType<JsonObject>();
    private static long Number(JsonNode? node) => StrictJson.Kind(node) == JsonValueKind.Number && long.TryParse(node!.ToJsonString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long value) ? value : 0;
    private static List<(string Name, string Count)> Counts(JsonNode? counts) => [.. (counts as JsonObject ?? []).Select(p => (p.Key, Number(p.Value).ToString("N0", CultureInfo.CurrentCulture)))];
}

/// <summary>What the gallery and the detail need to know about the whole catalogue, computed once when it opens.</summary>
internal sealed class CatalogIndex
{
    public CatalogIndex(NativeCatalog catalog, CancellationToken token = default)
    {
        foreach (var conflict in catalog.Conflicts.OfType<JsonObject>().Where(c => StrictJson.Text(c["state"]) == "open"))
        {
            OpenConflicts++;
            foreach (string id in (conflict["candidates"] as JsonArray ?? []).Select(StrictJson.Text).OfType<string>().Distinct(StringComparer.Ordinal))
                if (StrictJson.Text(conflict["section"]) == "postcards" || conflict.ContainsKey("field")) Conflicts[id] = Conflicts.GetValueOrDefault(id) + 1;
        }
        foreach (var entry in catalog.Identities.OfType<JsonObject>())
            if (StrictJson.Text(entry["section"]) == "postcards" && StrictJson.Text(entry["id"]) is { } id) Assigned[id] = entry;
        Search = new(catalog, token);
        Collections = catalog.DescribeCollections(); // every detail asks for them
        _tags = new(catalog.DescribeTags);
        _places = new(() => catalog.Places);
        _warnings = new(catalog.PlaceWarnings);
        _stats = new(() => new CatalogStats(catalog, Search, _tags.IsValueCreated ? _tags.Value : null));
        _catalog = catalog;
    }

    // Asked for only by their pages, so opening a catalogue does not wait for them.
    private readonly Lazy<IReadOnlyList<TagInfo>> _tags;
    private readonly Lazy<IReadOnlyList<PlaceEntry>> _places;
    private readonly Lazy<IReadOnlyList<PlaceWarning>> _warnings;
    private readonly Lazy<CatalogStats> _stats;
    private readonly NativeCatalog _catalog;
    public IReadOnlyList<CollectionInfo> Collections { get; }
    public IReadOnlyList<TagInfo> Tags => _tags.Value;
    private Dictionary<string, TagStyle>? _styles;
    public TagStyle StyleOf(string name) =>
        (_styles ??= Tags.Where(t => t.HasStyle && !t.Unusual).ToDictionary(t => t.Name, t => t.Style, StringComparer.Ordinal))
            .GetValueOrDefault(name, TagStyle.None);
    public IReadOnlyList<PlaceEntry> Places => _places.Value;
    public IReadOnlyList<PlaceWarning> PlaceWarnings => _warnings.Value;
    public CatalogStats Stats => _stats.Value;
    public int UnusualPlaces => _catalog.UnusualPlaces;
    /// <summary>The stored collection, only to be read.</summary>
    public JsonObject? CollectionSource(string id) => _catalog.Collections.OfType<JsonObject>().FirstOrDefault(c => StrictJson.Text(c["id"]) == id);

    public int OpenConflicts { get; }
    public Dictionary<string, int> Conflicts { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, JsonObject> Assigned { get; } = new(StringComparer.Ordinal);
    public CatalogSearch Search { get; }
    public int Records => Search.Entries.Count;
}
