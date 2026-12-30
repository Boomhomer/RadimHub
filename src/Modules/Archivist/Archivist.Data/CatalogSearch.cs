using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

public enum CatalogSort { Id, NewestFirst, OldestFirst, IdDown, Title, TitleDown, City, CityDown, Period, PeriodDown }

/// <summary>
/// What the catalogue knows about the images of a record. None of it speaks about the files as they are today: nobody looks
/// for them yet, and neither does a change of the media folder say anything about them.
/// </summary>
public enum ImageEvidence
{
    /// <summary>The catalogue names no image at all.</summary>
    Undeclared,
    /// <summary>History: the reconciliation attached to the import examined every place of that time and found none of the declared images.</summary>
    MissingAtImport,
    /// <summary>Something is declared and nobody looked, or at least one image was found then.</summary>
    Unknown
}

public enum CollectionMode { All, Any, None, Uncertain }

/// <summary>
/// One question for the catalogue. Groups are combined by AND, the values inside cities and collections by OR. The default
/// asks for everything.
/// </summary>
public sealed record CatalogQuery
{
    public string Search { get; init; } = "";
    /// <summary>A known type, <see cref="CatalogSearch.OtherType"/> for every unknown or missing one, or null.</summary>
    public string? Type { get; init; }
    /// <summary>The stored period, an empty text for a record without one, or null.</summary>
    public string? Category { get; init; }
    public CollectionMode Collections { get; init; }
    /// <summary>IDs of collections; only confirmed members match.</summary>
    public IReadOnlyList<string> InCollections { get; init; } = [];
    /// <summary>Keys from <see cref="CatalogSearch.Cities"/>; an empty key means a record without a city.</summary>
    public IReadOnlyList<string> Cities { get; init; } = [];
    public bool? Gps { get; init; }
    public bool? Heading { get; init; }
    public bool? Back { get; init; }
    public bool? Wanted { get; init; }
    public ImageEvidence? Images { get; init; }
    /// <summary>The city or the country is missing. Unlike in 1.7.0 this is one more condition, not a mode that skips the others.</summary>
    public bool Incomplete { get; init; }
    public bool? GermanName { get; init; }
    public bool? LocationLabel { get; init; }
    public bool? HasTags { get; init; }
    /// <summary>Lowercased tag keys; a record matches when it contains all of them.</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];
    /// <summary>Inclusive 4-digit year bounds; a record matches only when its year is a 4-digit number inside the range.</summary>
    public int? YearMin { get; init; }
    public int? YearMax { get; init; }
    /// <summary>Only records whose city appears exactly once in the catalogue.</summary>
    public bool SingleCityOnly { get; init; }
    public CatalogSort Sort { get; init; }

    /// <summary>Every active condition as a pair of its group and value, in a fixed order.</summary>
    public IReadOnlyList<(string Group, string Value)> Active
    {
        get
        {
            var active = new List<(string, string)>();
            if (CatalogSearch.Fold(Search).Trim().Length > 0) active.Add(("search", Search.Trim()));
            if (Type != null) active.Add(("type", Type));
            if (Category != null) active.Add(("category", Category));
            if (Collections != CollectionMode.All) active.Add(("collections", Collections.ToString()));
            active.AddRange(InCollections.Select(c => ("collection", c)));
            active.AddRange(Cities.Select(c => ("city", c)));
            if (SingleCityOnly) active.Add(("singleCity", "yes"));
            foreach (var (group, value) in new[] { ("gps", Gps), ("heading", Heading), ("back", Back), ("wanted", Wanted), ("germanName", GermanName), ("locationLabel", LocationLabel), ("hasTags", HasTags) })
                if (value is { } yes) active.Add((group, yes ? "yes" : "no"));
            active.AddRange(Tags.Select(t => ("tag", t)));
            if (YearMin != null || YearMax != null) active.Add(("year", $"{YearMin?.ToString(CultureInfo.InvariantCulture) ?? ""}..{YearMax?.ToString(CultureInfo.InvariantCulture) ?? ""}"));
            if (Images is { } images) active.Add(("images", images.ToString()));
            if (Incomplete) active.Add(("incomplete", "yes"));
            return active;
        }
    }

    /// <summary>The same question without one of its <see cref="Active"/> conditions.</summary>
    public CatalogQuery Without(string group, string value) => group switch
    {
        "search" => this with { Search = "" },
        "type" => this with { Type = null },
        "category" => this with { Category = null },
        "collections" => this with { Collections = CollectionMode.All },
        "collection" => this with { InCollections = [.. InCollections.Where(c => c != value)] },
        "city" => this with { Cities = [.. Cities.Where(c => c != value)] },
        "singleCity" => this with { SingleCityOnly = false },
        "gps" => this with { Gps = null },
        "heading" => this with { Heading = null },
        "back" => this with { Back = null },
        "wanted" => this with { Wanted = null },
        "germanName" => this with { GermanName = null },
        "locationLabel" => this with { LocationLabel = null },
        "hasTags" => this with { HasTags = null },
        "tag" => this with { Tags = [.. Tags.Where(t => !string.Equals(t, value, StringComparison.Ordinal))] },
        "year" => this with { YearMin = null, YearMax = null },
        "images" => this with { Images = null },
        "incomplete" => this with { Incomplete = false },
        _ => this
    };

    /// <summary>Everything off, the order stays.</summary>
    public CatalogQuery Reset() => new() { Sort = Sort };
}

/// <summary>One value that can be chosen in a filter, with the number of records in the whole catalogue.</summary>
public sealed record Facet(string Key, string Label, int Count);

/// <summary>What the gallery and the filters need to know about one record, computed once.</summary>
public sealed class CatalogEntry
{
    internal CatalogEntry(CatalogItem item, int order, ImageEvidence images)
    {
        (Item, Order, Images) = (item, order, images);
        string city = LegacyContract.Trim(item.Text("city")), country = LegacyContract.Trim(item.Text("country"));
        CityLabel = string.Join(' ', city.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        CityKey = CityLabel.ToLowerInvariant();
        CountryLabel = string.Join(' ', country.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        CountryKey = CountryLabel.ToLowerInvariant();
        HasGermanName = LegacyContract.Trim(item.Text("germanName")).Length > 0;
        // The name of the place; with the German one only, that is the name.
        LocationLabel = item.Raw["location"] is JsonObject loc ? new[] { "label", "germanLabel" }
            .Select(f => string.Join(' ', LegacyContract.Trim(StrictJson.Text(loc[f]) ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))).FirstOrDefault(t => t.Length > 0) ?? "" : "";
        LocationLabelKey = LocationLabel.ToLowerInvariant();
        YearNumber = CatalogSearch.YearOf(item.Text("year"));
        TagKeys = [.. item.Tags.Select(LegacyContract.Trim).Where(t => t.Length > 0).Select(t => t.ToLowerInvariant()).Distinct(StringComparer.Ordinal)];
        Incomplete = city.Length == 0 || country.Length == 0;
        HasGps = item.Position is { } at && Math.Abs(at.Latitude) <= 90 && Math.Abs(at.Longitude) <= 180;
        HasInvalidGps = !HasGps && item.Raw["location"] is JsonObject place && (StrictJson.Kind(place["latitude"]) != JsonValueKind.Null || StrictJson.Kind(place["longitude"]) != JsonValueKind.Null);
        HasHeading = item.ViewHeading != null;
        foreach (var slot in MediaSlot.Declared(item)) { HasFront |= slot.Role == "front"; HasBack |= slot.Role == "back"; }
        HasBack |= StrictJson.Kind(item.Raw["hasBackImage"]) == JsonValueKind.True;
        HasFront |= StrictJson.Kind(item.Raw["hasFrontImage"]) == JsonValueKind.True;
        Number = CatalogSearch.NumberOf(item.Id);
        // As Date.parse in 1.7.0: what is no date counts as zero, so it comes last among the newest and first among the oldest.
        Created = DateTimeOffset.TryParse(StrictJson.Text(item.Raw["createdAt"]), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var created) ? created.ToUnixTimeMilliseconds() : 0;
        var text = new StringBuilder(item.Id);
        foreach (string part in (string[])[item.Title is { } title && LegacyContract.Trim(title).Length > 0 ? title : "Bez názvu", city.Length > 0 ? city : "Bez města",
            item.Text("country"), item.Text("year"), item.Text("germanName"), string.Join(' ', item.Tags), item.Text("notes"), item.Text("wishlistNote"), item.Text("wishlistSourceUrl")]) text.Append(' ').Append(part);
        if (item.Raw["location"] is JsonObject location)
            foreach (string field in (string[])["label", "germanLabel", "description", "city", "region", "countryCode"]) if (StrictJson.Text(location[field]) is { } value) text.Append(' ').Append(value.Trim());
        if (item.Raw["documentDetails"] is JsonObject details)
            foreach (string field in (string[])["author", "publisher", "publicationPlace", "edition", "bindingOrFormat"]) if (StrictJson.Text(details[field]) is { } value) text.Append(' ').Append(value.Trim());
        DocumentSummaryBadge = RecordSchema.IsMultiPageType(item.DocumentType) ? DocumentStructure.Read(item).SummaryBadge : "";
        Haystack = CatalogSearch.Fold(text.ToString());
    }

    public CatalogItem Item { get; }
    public string Id => Item.Id;
    /// <summary>HER-14-05: concise structural badge for multi-page types (e.g. "6 panelů", "12 stran"); empty for postcards.</summary>
    public string DocumentSummaryBadge { get; }
    /// <summary>The position in the file.</summary>
    public int Order { get; }
    public ImageEvidence Images { get; }
    public string CityKey { get; }
    public string CityLabel { get; }
    public string CountryKey { get; }
    public string CountryLabel { get; }
    public bool HasGermanName { get; }
    public string LocationLabel { get; }
    public string LocationLabelKey { get; }
    public bool HasLocationLabel => LocationLabel.Length > 0;
    public int? YearNumber { get; }
    /// <summary>Distinct lowercased non-empty tags on this record.</summary>
    public IReadOnlyList<string> TagKeys { get; }
    public bool HasTags => TagKeys.Count > 0;
    public bool Incomplete { get; }
    public bool HasGps { get; }
    /// <summary>Something is stored as a position, but it is no point on the Earth.</summary>
    public bool HasInvalidGps { get; }
    public bool HasHeading { get; }
    public bool HasFront { get; }
    public bool HasBack { get; }
    /// <summary>IDs of collections that surely contain the record.</summary>
    public IReadOnlyList<string> Collections { get; internal set; } = [];
    /// <summary>IDs of collections with an undecided link that may mean this record.</summary>
    public IReadOnlyList<string> UncertainCollections { get; internal set; } = [];
    internal double Number { get; }
    internal long Created { get; }
    internal string Haystack { get; }
}

/// <summary>
/// The answers of one version of a catalogue. Built from the records as they are; nothing here is ever written back. After a
/// save a new one belongs to the returned catalogue.
/// </summary>
public sealed class CatalogSearch
{
    public const string OtherType = "?";
    private readonly Dictionary<string, CatalogEntry> _byId = new(StringComparer.Ordinal);

    public CatalogSearch(NativeCatalog catalog, CancellationToken token = default)
    {
        var missing = MissingImages(catalog);
        var entries = new List<CatalogEntry>();
        foreach (var item in catalog.Items)
        {
            token.ThrowIfCancellationRequested();
            bool declared = MediaSlot.Declared(item).Any() || StrictJson.Kind(item.Raw["hasFrontImage"]) == JsonValueKind.True || StrictJson.Kind(item.Raw["hasBackImage"]) == JsonValueKind.True;
            entries.Add(new(item, entries.Count, !declared ? ImageEvidence.Undeclared : missing.Contains(item.Id) ? ImageEvidence.MissingAtImport : ImageEvidence.Unknown));
        }
        Entries = entries;
        foreach (var entry in entries) _byId.Add(entry.Id, entry);
        Memberships(catalog);

        Cities = [.. entries.GroupBy(e => e.CityKey, StringComparer.Ordinal).Select(g => new Facet(g.Key,
                g.GroupBy(e => e.CityLabel, StringComparer.Ordinal).OrderByDescending(l => l.Count()).ThenBy(l => l.Key, StringComparer.Ordinal).First().Key, g.Count()))
            .OrderByDescending(f => f.Count).ThenBy(f => f.Label, StringComparer.Create(CultureInfo.GetCultureInfo("cs-CZ"), ignoreCase: true)).ThenBy(f => f.Key, StringComparer.Ordinal)];
        Types = [.. RecordSchema.Types.Append(OtherType).Select(t => new Facet(t, t, entries.Count(e => TypeOf(e.Item) == t))).Where(f => f.Key != OtherType || f.Count > 0)];
        var periods = entries.GroupBy(e => e.Item.Text("category"), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        Categories = [.. Periods.Concat(periods.Keys.Where(k => !Periods.Contains(k) && k.Length > 0).Order(StringComparer.Ordinal)).Append("").Select(k => new Facet(k, k, periods.GetValueOrDefault(k))).Where(f => f.Key.Length > 0 || f.Count > 0)];
        Collections = [.. catalog.Collections.OfType<JsonObject>().Select(c => StrictJson.Text(c["id"])!).Zip(catalog.Collections.OfType<JsonObject>(), (id, c) =>
            new Facet(id, LegacyContract.Trim(StrictJson.Text(c["name"]) ?? "") is { Length: > 0 } name ? name : StrictJson.Text(c["code"]) is { Length: > 0 } code ? code : id, entries.Count(e => e.Collections.Contains(id))))];
        Uncertain = entries.Count(e => e.UncertainCollections.Count > 0);
        Incomplete = entries.Count(e => e.Incomplete);
        _singleCities = [.. Cities.Where(c => c.Key.Length > 0 && c.Count == 1).Select(c => c.Key)];
        var tagLabels = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var g in entries.SelectMany(e => e.Item.Tags).Select(LegacyContract.Trim).Where(t => t.Length > 0).GroupBy(t => t.ToLowerInvariant(), StringComparer.Ordinal))
            tagLabels[g.Key] = g.GroupBy(t => t, StringComparer.Ordinal).OrderByDescending(s => s.Count()).ThenBy(s => s.Key, StringComparer.Ordinal).First().Key;
        TagLabels = tagLabels;
        AllTags = [.. entries.SelectMany(e => e.Item.Tags).Select(LegacyContract.Trim).Where(t => t.Length > 0).GroupBy(t => t, StringComparer.Create(CultureInfo.GetCultureInfo("cs-CZ"), ignoreCase: true))
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase).Select(g => g.GroupBy(t => t, StringComparer.Ordinal).OrderByDescending(s => s.Count()).ThenBy(s => s.Key, StringComparer.Ordinal).First().Key)];
    }

    private readonly HashSet<string> _singleCities;
    internal static readonly string[] Periods = ["pre1945", "communist", "post1989", "other"];

    /// <summary>In the order of the file.</summary>
    public IReadOnlyList<CatalogEntry> Entries { get; }
    public IReadOnlyList<Facet> Types { get; }
    public IReadOnlyList<Facet> Categories { get; }
    public IReadOnlyList<Facet> Cities { get; }
    public IReadOnlyList<Facet> Collections { get; }
    /// <summary>Most frequent spelling for each lowercased tag key.</summary>
    public IReadOnlyDictionary<string, string> TagLabels { get; }
    /// <summary>Every tag in its most frequent spelling, the most used first.</summary>
    public IReadOnlyList<string> AllTags { get; }
    /// <summary>Records with an undecided link of a collection.</summary>
    public int Uncertain { get; }
    public int Incomplete { get; }

    public CatalogEntry? Find(string? id) => id != null && _byId.TryGetValue(id, out var entry) ? entry : null;

    public static string TypeOf(CatalogItem item) => item.IsKnownNativeType ? item.DocumentType : OtherType;

    /// <summary>An exact 4-digit year as in 1.7.0 getPostcardYearNumber, or null.</summary>
    public static int? YearOf(string? text)
    {
        string raw = LegacyContract.Trim(text ?? "");
        return raw.Length == 4 && raw.All(char.IsAsciiDigit) && int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out int year) ? year : null;
    }

    private static readonly StringComparer CzechOrder = StringComparer.Create(CultureInfo.GetCultureInfo("cs-CZ"), ignoreCase: true);

    /// <summary>The first year written in the text, also in „kolem 1925“ or „1900–1918“.</summary>
    public static int? FirstYear(string text)
    {
        for (int i = 0, run = 0; i <= text.Length; i++)
        {
            if (i < text.Length && char.IsAsciiDigit(text[i])) { run++; continue; }
            if (run == 4 && int.Parse(text.AsSpan(i - 4, 4), NumberStyles.None, CultureInfo.InvariantCulture) is var year and >= 1000) return year;
            run = 0;
        }
        return null;
    }

    private static int PeriodRank(CatalogItem item) => item.Text("category") switch { "pre1945" => 0, "communist" => 1, "post1989" => 2, _ => int.MaxValue };

    /// <summary>Case and diacritics do not matter in a search: lower case without combining marks, as in 1.7.0.</summary>
    public static string Fold(string text)
    {
        string lower = text.ToLowerInvariant();
        if (System.Text.Ascii.IsValid(lower)) return lower;
        try { lower = lower.Normalize(NormalizationForm.FormD); } catch (ArgumentException) { return lower; } // half a character typed into the search box
        return string.Concat(lower.Where(c => c is < '\u0300' or > '\u036F'));
    }

    /// <summary>The first run of digits, zero when there is none: PC-12 is before P000013.</summary>
    internal static double NumberOf(string id)
    {
        int start = id.AsSpan().IndexOfAnyInRange('0', '9');
        if (start < 0) return 0;
        int length = id.AsSpan(start).IndexOfAnyExceptInRange('0', '9');
        return double.Parse(length < 0 ? id.AsSpan(start) : id.AsSpan(start, length), NumberStyles.None, CultureInfo.InvariantCulture);
    }

    /// <summary>The matching records in the asked order. Equal keys keep the order of the file, so the result is always the same.</summary>
    public IReadOnlyList<CatalogEntry> Run(CatalogQuery query, CancellationToken token = default)
    {
        string search = Fold(query.Search).Trim();
        var cities = query.Cities.ToHashSet(StringComparer.Ordinal);
        var collections = query.InCollections.ToHashSet(StringComparer.Ordinal);
        string[] tags = [.. query.Tags.Select(t => LegacyContract.Trim(t).ToLowerInvariant()).Where(t => t.Length > 0).Distinct(StringComparer.Ordinal)];
        var found = new List<CatalogEntry>();
        foreach (var entry in Entries)
        {
            token.ThrowIfCancellationRequested();
            if (Matches(entry)) found.Add(entry);
        }
        return query.Sort switch
        {
            CatalogSort.NewestFirst => [.. found.OrderByDescending(e => e.Created).ThenBy(e => e.Number).ThenBy(e => e.Order)],
            CatalogSort.OldestFirst => [.. found.OrderBy(e => e.Created).ThenBy(e => e.Number).ThenBy(e => e.Order)],
            CatalogSort.IdDown => [.. found.OrderByDescending(e => e.Number).ThenBy(e => e.Order)],
            CatalogSort.Title or CatalogSort.TitleDown => ByText(TitleOf, query.Sort == CatalogSort.TitleDown),
            CatalogSort.City or CatalogSort.CityDown => ByText(e => e.CityLabel, query.Sort == CatalogSort.CityDown),
            CatalogSort.Period or CatalogSort.PeriodDown => ByPeriod(query.Sort == CatalogSort.PeriodDown),
            _ => [.. found.OrderBy(e => e.Number).ThenBy(e => e.Order)]
        };

        // A title that only repeats the ID is no title, as on the cards.
        static string TitleOf(CatalogEntry e) => LegacyContract.Trim(e.Item.Title) is var title && title.Equals(e.Id, StringComparison.OrdinalIgnoreCase) ? "" : title;

        // HER-18: a missing value is last in both directions, so turning the order never starts with empty rows.
        CatalogEntry[] ByText(Func<CatalogEntry, string> of, bool down)
        {
            var filled = found.OrderBy(e => of(e).Length == 0);
            return [.. (down ? filled.ThenByDescending(of, CzechOrder) : filled.ThenBy(of, CzechOrder)).ThenBy(e => e.Number).ThenBy(e => e.Order)];
        }

        // Years first; a record with a period only cannot be put between them and follows, in the order of the periods.
        CatalogEntry[] ByPeriod(bool down)
        {
            var known = found.OrderBy(e => FirstYear(e.Item.Text("year")) != null ? 0 : PeriodRank(e.Item) != int.MaxValue ? 1 : 2);
            Func<CatalogEntry, int> of = e => FirstYear(e.Item.Text("year")) ?? PeriodRank(e.Item);
            return [.. (down ? known.ThenByDescending(of) : known.ThenBy(of)).ThenBy(e => e.Number).ThenBy(e => e.Order)];
        }

        bool Matches(CatalogEntry e) =>
            (query.Type == null || TypeOf(e.Item) == query.Type)
            && (query.Category == null || e.Item.Text("category") == query.Category)
            && query.Collections switch
            {
                CollectionMode.Any => e.Collections.Count > 0,
                // An undecided link may be a membership, so such a record is not said to be in no collection.
                CollectionMode.None => e.Collections.Count == 0 && e.UncertainCollections.Count == 0,
                CollectionMode.Uncertain => e.UncertainCollections.Count > 0,
                _ => true
            }
            && (collections.Count == 0 || e.Collections.Any(collections.Contains))
            && (cities.Count == 0 || cities.Contains(e.CityKey))
            && (!query.SingleCityOnly || _singleCities.Contains(e.CityKey))
            && (query.Gps == null || e.HasGps == query.Gps) && (query.Heading == null || e.HasHeading == query.Heading)
            && (query.Back == null || e.HasBack == query.Back) && (query.Wanted == null || e.Item.IsWishlist == query.Wanted)
            && (query.GermanName == null || e.HasGermanName == query.GermanName)
            && (query.LocationLabel == null || e.HasLocationLabel == query.LocationLabel)
            && (query.HasTags == null || e.HasTags == query.HasTags)
            && (tags.Length == 0 || tags.All(t => e.TagKeys.Contains(t, StringComparer.Ordinal)))
            && (query.YearMin == null && query.YearMax == null || e.YearNumber is { } y && (query.YearMin == null || y >= query.YearMin) && (query.YearMax == null || y <= query.YearMax))
            && (query.Images == null || e.Images == query.Images)
            && (!query.Incomplete || e.Incomplete)
            && (search.Length == 0 || e.Haystack.Contains(search, StringComparison.Ordinal));
    }

    /// <summary>Confirmed and undecided members. A link under an open conflict confirms nobody, even when its text equals an ID.</summary>
    private void Memberships(NativeCatalog catalog)
    {
        var confirmed = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var uncertain = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var collection in catalog.Collections.OfType<JsonObject>())
        {
            string id = StrictJson.Text(collection["id"])!;
            foreach (string record in catalog.ConfirmedMembers(collection)) Add(confirmed, record, id);
            foreach (string record in catalog.UncertainMembers(id)) Add(uncertain, record, id);
        }
        foreach (var (record, list) in confirmed) if (_byId.TryGetValue(record, out var entry)) entry.Collections = list;
        foreach (var (record, list) in uncertain)
            if (_byId.TryGetValue(record, out var entry) && list.Where(c => !entry.Collections.Contains(c)).ToArray() is { Length: > 0 } open) entry.UncertainCollections = open;

        static void Add(Dictionary<string, List<string>> to, string record, string collection)
        {
            if (!to.TryGetValue(record, out var list)) to[record] = list = [];
            if (!list.Contains(collection)) list.Add(collection);
        }
    }

    // Only a complete examination proves an absence, and only for a record with no image found or left open.
    private static HashSet<string> MissingImages(NativeCatalog catalog)
    {
        var all = (catalog.Media?["media"] as JsonArray ?? []).OfType<JsonObject>().Where(m => StrictJson.Text(m["record"]) != null).GroupBy(m => StrictJson.Text(m["record"])!, StringComparer.Ordinal);
        return [.. all.Where(g => g.All(m => StrictJson.Text(m["status"]) == "missing")).Select(g => g.Key)];
    }
}
