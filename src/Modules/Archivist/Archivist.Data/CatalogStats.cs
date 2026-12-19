using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <summary>One ranked item in a statistical breakdown.</summary>
public sealed record StatBucket(string Key, string Label, int Count, string? Color = null);

/// <summary>A co-occurring pair of tags on the same records.</summary>
public sealed record TagPairStat(string FirstKey, string SecondKey, string FirstLabel, string SecondLabel, int Count);

/// <summary>An oldest or newest dated record summary.</summary>
public sealed record DatedExtreme(string Id, int Year, string City, string Title, string Notes);

/// <summary>An unused tag style definition in the catalogue.</summary>
public sealed record UnusedTagDefinition(string Name, TagStyle Style, bool Unusual);

/// <summary>
/// Read-only statistical summary of one catalogue version, matching the PostcardCollector 1.7.0 statistics scope.
/// Every clickable count uses the exact same normalisation and predicates as <see cref="CatalogSearch"/>, so drilling
/// down into the gallery always shows the exact same number of records.
/// </summary>
public sealed class CatalogStats
{
    private static readonly StringComparer Czech = StringComparer.Create(CultureInfo.GetCultureInfo("cs-CZ"), ignoreCase: true);

    public int TotalRecords { get; }
    public int TotalCountries { get; }
    public int TotalCities { get; }
    public int TotalTags { get; }
    public int TotalCategories { get; }
    public int TotalDocumentTypes { get; }
    public int TotalCollections { get; }

    public int WishlistCount { get; }
    public int IncompleteCount { get; }
    public int PostedCount { get; }
    public int NotPostedCount { get; }
    public int UnknownPostedCount { get; }

    // Quality & tasks
    public int WithGps { get; }
    public int WithoutGps => TotalRecords - WithGps;
    public int WithGermanName { get; }
    public int WithoutGermanName => TotalRecords - WithGermanName;
    public int WithoutTags { get; }
    public int WithoutCity { get; }
    public int WithoutLocationLabel { get; }
    public int WithoutCategory { get; }

    // Geography
    public int UniqueLocations { get; }
    public int SingleRecordCitiesCount { get; }
    public int SingleRecordLocationsCount { get; }
    public IReadOnlyList<StatBucket> TopCities { get; }
    public IReadOnlyList<StatBucket> TopCountries { get; }

    // History
    public IReadOnlyList<StatBucket> ByCategory { get; }
    public IReadOnlyList<StatBucket> ByDocumentType { get; }
    public int DatedTotal { get; }
    public IReadOnlyList<StatBucket> TopYears { get; }
    public int OtherYearsCount { get; }
    public int PeriodBefore1918 { get; }
    public int Period1918To1945 { get; }
    public int PeriodAfter1945 { get; }
    public DatedExtreme? OldestRecord { get; }
    public DatedExtreme? NewestRecord { get; }
    public IReadOnlyList<StatBucket> SentYears { get; }

    // Tags hub
    public int StyledUsedTagsCount { get; }
    public int DefinitionsWithIconCount { get; }
    public int TotalUnusedDefinitionsCount { get; }
    public IReadOnlyList<StatBucket> LonelyTags { get; }
    public IReadOnlyList<StatBucket> TopTags { get; }
    public IReadOnlyList<TagPairStat> TopTagPairs { get; }
    public IReadOnlyList<UnusedTagDefinition> UnusedDefinitions { get; }

    public CatalogStats(NativeCatalog catalog, CatalogSearch search, IReadOnlyList<TagInfo>? tags = null, CancellationToken token = default)
    {
        var entries = search.Entries;
        TotalRecords = entries.Count;
        TotalCollections = catalog.Collections.OfType<JsonObject>().Count();

        var countries = new Dictionary<string, (int Count, Dictionary<string, int> Labels)>(StringComparer.Ordinal);
        var locations = new Dictionary<string, int>(StringComparer.Ordinal);
        var categories = new Dictionary<string, int>(StringComparer.Ordinal);
        var docTypes = new Dictionary<string, int>(StringComparer.Ordinal);
        var years = new Dictionary<int, int>();
        var sentYears = new Dictionary<int, int>();
        var tagCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        var pairCounts = new Dictionary<(string A, string B), int>();

        int wishlist = 0, incomplete = 0, posted = 0, notPosted = 0, unknownPosted = 0;
        int withGps = 0, withDe = 0, withoutTags = 0, withoutCity = 0, withoutLocLabel = 0, withoutCat = 0;
        int dated = 0, before1918 = 0, between1918And1945 = 0, after1945 = 0;
        DatedExtreme? oldest = null, newest = null;

        foreach (var entry in entries)
        {
            token.ThrowIfCancellationRequested();
            var item = entry.Item;

            if (item.IsWishlist) wishlist++;
            if (entry.Incomplete) incomplete++;

            switch (StrictJson.Kind(item.Raw["isPosted"]))
            {
                case JsonValueKind.True: posted++; break;
                case JsonValueKind.False: notPosted++; break;
                default: unknownPosted++; break;
            }

            if (entry.HasGps) withGps++;
            if (entry.HasGermanName) withDe++;
            if (!entry.HasTags) withoutTags++;
            if (entry.CityKey.Length == 0) withoutCity++;
            if (!entry.HasLocationLabel) withoutLocLabel++;
            else locations[entry.LocationLabelKey] = locations.GetValueOrDefault(entry.LocationLabelKey) + 1;

            string cat = item.Text("category");
            if (cat.Length == 0) withoutCat++;
            else categories[cat] = categories.GetValueOrDefault(cat) + 1;

            if (entry.CountryKey.Length > 0)
            {
                if (!countries.TryGetValue(entry.CountryKey, out var cData))
                    countries[entry.CountryKey] = cData = (0, new Dictionary<string, int>(StringComparer.Ordinal));
                cData.Labels[entry.CountryLabel] = cData.Labels.GetValueOrDefault(entry.CountryLabel) + 1;
                countries[entry.CountryKey] = (cData.Count + 1, cData.Labels);
            }

            string docType = CatalogSearch.TypeOf(item);
            docTypes[docType] = docTypes.GetValueOrDefault(docType) + 1;

            if (entry.YearNumber is { } y)
            {
                dated++;
                years[y] = years.GetValueOrDefault(y) + 1;
                if (y <= 1917) before1918++;
                else if (y <= 1945) between1918And1945++;
                else after1945++;

                if (oldest == null || y < oldest.Year)
                    oldest = new(entry.Id, y, entry.CityLabel, item.Title, item.Text("notes"));
                if (newest == null || y > newest.Year)
                    newest = new(entry.Id, y, entry.CityLabel, item.Title, item.Text("notes"));
            }

            if (SentYearOf(item.Text("sentDate")) is { } sy)
                sentYears[sy] = sentYears.GetValueOrDefault(sy) + 1;

            var recordTags = entry.TagKeys;
            for (int i = 0; i < recordTags.Count; i++)
                tagCounts[recordTags[i]] = tagCounts.GetValueOrDefault(recordTags[i]) + 1;

            if (recordTags.Count >= 2)
            {
                int limit = Math.Min(recordTags.Count, 64);
                var sorted = recordTags.Count <= 64 ? recordTags.OrderBy(t => t, StringComparer.Ordinal).ToArray()
                    : recordTags.Take(limit).OrderBy(t => t, StringComparer.Ordinal).ToArray();
                for (int i = 0; i < sorted.Length; i++)
                    for (int j = i + 1; j < sorted.Length; j++)
                    {
                        var pair = (sorted[i], sorted[j]);
                        pairCounts[pair] = pairCounts.GetValueOrDefault(pair) + 1;
                    }
            }
        }

        WishlistCount = wishlist;
        IncompleteCount = incomplete;
        PostedCount = posted;
        NotPostedCount = notPosted;
        UnknownPostedCount = unknownPosted;

        WithGps = withGps;
        WithGermanName = withDe;
        WithoutTags = withoutTags;
        WithoutCity = withoutCity;
        WithoutLocationLabel = withoutLocLabel;
        WithoutCategory = withoutCat;

        // Cities from CatalogSearch.Cities (excluding empty CityKey)
        var nonEmptyCities = search.Cities.Where(c => c.Key.Length > 0).ToArray();
        TotalCities = nonEmptyCities.Length;
        SingleRecordCitiesCount = nonEmptyCities.Count(c => c.Count == 1);
        TopCities = [.. nonEmptyCities.Take(5).Select(c => new StatBucket(c.Key, c.Label, c.Count))];

        TotalCountries = countries.Count;
        TopCountries = [.. countries
            .Select(kv => new StatBucket(kv.Key, kv.Value.Labels.OrderByDescending(l => l.Value).ThenBy(l => l.Key, StringComparer.Ordinal).First().Key, kv.Value.Count))
            .OrderByDescending(b => b.Count).ThenBy(b => b.Label, Czech).ThenBy(b => b.Key, StringComparer.Ordinal)
            .Take(5)];

        UniqueLocations = locations.Count;
        SingleRecordLocationsCount = locations.Values.Count(c => c == 1);

        TotalCategories = categories.Count;
        ByCategory = [.. categories
            .Select(kv => new StatBucket(kv.Key, kv.Key, kv.Value))
            .OrderByDescending(b => b.Count).ThenBy(b => b.Key, Czech).ThenBy(b => b.Key, StringComparer.Ordinal)];

        TotalDocumentTypes = docTypes.Count;
        ByDocumentType = [.. docTypes
            .Select(kv => new StatBucket(kv.Key, kv.Key, kv.Value))
            .OrderByDescending(b => b.Count).ThenBy(b => b.Key, Czech).ThenBy(b => b.Key, StringComparer.Ordinal)];

        DatedTotal = dated;
        var sortedYears = years.OrderByDescending(kv => kv.Value).ThenByDescending(kv => kv.Key).ToArray();
        TopYears = [.. sortedYears.Take(12).Select(kv => new StatBucket(kv.Key.ToString(CultureInfo.InvariantCulture), kv.Key.ToString(CultureInfo.InvariantCulture), kv.Value))];
        OtherYearsCount = sortedYears.Skip(12).Sum(kv => kv.Value);
        PeriodBefore1918 = before1918;
        Period1918To1945 = between1918And1945;
        PeriodAfter1945 = after1945;
        OldestRecord = oldest;
        NewestRecord = newest;

        SentYears = [.. sentYears.OrderBy(kv => kv.Key).Select(kv => new StatBucket(kv.Key.ToString(CultureInfo.InvariantCulture), kv.Key.ToString(CultureInfo.InvariantCulture), kv.Value))];

        // Tag styles and definitions
        var tagInfos = tags ?? catalog.DescribeTags();
        var styleByKey = new Dictionary<string, TagInfo>(StringComparer.Ordinal);
        int defsWithIcon = 0;
        var unused = new List<UnusedTagDefinition>();

        foreach (var info in tagInfos)
        {
            if (!info.HasStyle) continue;
            if (!info.Unusual && info.Style.Icon.Length > 0) defsWithIcon++;
            string key = LegacyContract.Trim(info.Name).ToLowerInvariant();
            if (key.Length > 0) styleByKey.TryAdd(key, info);
            if (!tagCounts.ContainsKey(key))
                unused.Add(new(info.Name, info.Style, info.Unusual));
        }

        TotalTags = tagCounts.Count;
        StyledUsedTagsCount = tagCounts.Keys.Count(styleByKey.ContainsKey);
        DefinitionsWithIconCount = defsWithIcon;
        TotalUnusedDefinitionsCount = unused.Count;
        UnusedDefinitions = [.. unused.OrderBy(u => u.Name, Czech).ThenBy(u => u.Name, StringComparer.Ordinal).Take(30)];

        string TagLabel(string key) => search.TagLabels.TryGetValue(key, out var label) ? label : key;
        string? TagColor(string key) => styleByKey.TryGetValue(key, out var info) && !info.Unusual ? info.Style.Color : null;

        LonelyTags = [.. tagCounts
            .Where(kv => kv.Value == 1)
            .Select(kv => new StatBucket(kv.Key, TagLabel(kv.Key), 1, TagColor(kv.Key)))
            .OrderBy(b => b.Label, Czech).ThenBy(b => b.Key, StringComparer.Ordinal)
            .Take(10)];

        TopTags = [.. tagCounts
            .Select(kv => new StatBucket(kv.Key, TagLabel(kv.Key), kv.Value, TagColor(kv.Key)))
            .OrderByDescending(b => b.Count).ThenBy(b => b.Label, Czech).ThenBy(b => b.Key, StringComparer.Ordinal)
            .Take(10)];

        TopTagPairs = [.. pairCounts
            .Where(kv => kv.Value >= 2)
            .Select(kv =>
            {
                string l1 = TagLabel(kv.Key.A), l2 = TagLabel(kv.Key.B);
                bool swap = Czech.Compare(l1, l2) > 0;
                return swap
                    ? new TagPairStat(kv.Key.B, kv.Key.A, l2, l1, kv.Value)
                    : new TagPairStat(kv.Key.A, kv.Key.B, l1, l2, kv.Value);
            })
            .OrderByDescending(p => p.Count).ThenBy(p => p.FirstLabel, Czech).ThenBy(p => p.SecondLabel, Czech)
            .Take(5)];
    }

    public static int Percent(int count, int total) => total > 0 ? (int)Math.Round(count * 100.0 / total, MidpointRounding.AwayFromZero) : 0;

    /// <summary>Extracts a leading 4-digit year from sentDate, matching 1.7.0 compute.js.</summary>
    public static int? SentYearOf(string? sentDate)
    {
        string raw = LegacyContract.Trim(sentDate ?? "");
        if (raw.Length < 4) return null;
        for (int i = 0; i < 4; i++) if (!char.IsAsciiDigit(raw[i])) return null;
        return int.TryParse(raw.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out int y) ? y : null;
    }
}
