using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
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
    private const long DirectPairThreshold = 2_000_000;
    private const long MaxExactPairWork = 50_000_000;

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
    /// <summary>HER-14-05: separate totals for multi-page physical units and attached scans (never conflated with TotalRecords).</summary>
    public int TotalDocumentPages { get; }
    public int TotalAccordionPanels { get; }
    public int TotalAttachedScans { get; }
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
    /// <summary>True only when an adversarial tag distribution exceeded the exact-work budget; in that case <see cref="TopTagPairs"/> is empty rather than incomplete.</summary>
    public bool TagPairsUnavailable { get; }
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

        int wishlist = 0, incomplete = 0, posted = 0, notPosted = 0, unknownPosted = 0;
        int withGps = 0, withDe = 0, withoutTags = 0, withoutCity = 0, withoutLocLabel = 0, withoutCat = 0;
        int dated = 0, before1918 = 0, between1918And1945 = 0, after1945 = 0;
        int totalDocPages = 0, totalPanels = 0, totalScans = 0;
        DatedExtreme? oldest = null, newest = null;

        foreach (var entry in entries)
        {
            token.ThrowIfCancellationRequested();
            var item = entry.Item;
            if (RecordSchema.IsMultiPageType(item.DocumentType))
            {
                var ov = DocumentStructure.Read(item);
                if (ov.IsAccordion) totalPanels += ov.Panels.Count;
                else totalDocPages += ov.MainPages.Count;
                totalScans += ov.ScannedCount;
            }
            else
            {
                totalScans += MediaSlot.Declared(item).Count(s => !s.IsMainDocumentMirror && (s.Path.Length > 0 || s.Embedded));
            }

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
        TotalDocumentPages = totalDocPages;
        TotalAccordionPanels = totalPanels;
        TotalAttachedScans = totalScans;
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

        (TopTagPairs, TagPairsUnavailable) = ComputeTopTagPairs(entries, tagCounts, TagLabel, token);
    }

    /// <summary>
    /// Computes the exact TOP 5 co-occurring tag pairs (count &gt;= 2) without truncating tags per record.
    /// Tags appearing on only 1 record are pruned first (they can never form a pair with count &gt;= 2).
    /// Sparse workloads use integer-packed direct accumulation; dense high-tag workloads use ulong[] bitsets
    /// with frequency-sorted branch-and-bound (PopCount), preserving exact counts and Czech tie-breaking.
    /// </summary>
    private static (IReadOnlyList<TagPairStat> Pairs, bool Unavailable) ComputeTopTagPairs(
        IReadOnlyList<CatalogEntry> entries,
        Dictionary<string, int> tagCounts,
        Func<string, string> tagLabel,
        CancellationToken token)
    {
        // Only tags appearing on >= 2 records can ever belong to a pair with count >= 2.
        var frequent = tagCounts.Where(kv => kv.Value >= 2)
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => kv.Key)
            .ToArray();
        if (frequent.Length < 2) return ([], false);

        var idByKey = new Dictionary<string, int>(frequent.Length, StringComparer.Ordinal);
        for (int i = 0; i < frequent.Length; i++) idByKey[frequent[i]] = i;

        var activeRecords = new List<int[]>();
        long directOps = 0;
        var scratch = new List<int>();
        foreach (var entry in entries)
        {
            token.ThrowIfCancellationRequested();
            var tags = entry.TagKeys;
            if (tags.Count < 2) continue;
            scratch.Clear();
            for (int i = 0; i < tags.Count; i++)
                if (idByKey.TryGetValue(tags[i], out int id)) scratch.Add(id);
            if (scratch.Count < 2) continue;
            scratch.Sort();
            int[] arr = scratch.ToArray();
            activeRecords.Add(arr);
            directOps += (long)arr.Length * (arr.Length - 1) / 2;
        }

        if (activeRecords.Count < 2) return ([], false);

        TagPairStat MakeStat(int idA, int idB, int count)
        {
            string k1 = frequent[idA], k2 = frequent[idB];
            string l1 = tagLabel(k1), l2 = tagLabel(k2);
            int cmp = Czech.Compare(l1, l2);
            if (cmp > 0 || (cmp == 0 && StringComparer.Ordinal.Compare(k1, k2) > 0))
                return new TagPairStat(k2, k1, l2, l1, count);
            return new TagPairStat(k1, k2, l1, l2, count);
        }

        static IReadOnlyList<TagPairStat> Top5(IEnumerable<TagPairStat> items) =>
            [.. items
                .OrderByDescending(p => p.Count)
                .ThenBy(p => p.FirstLabel, Czech)
                .ThenBy(p => p.SecondLabel, Czech)
                .ThenBy(p => p.FirstKey, StringComparer.Ordinal)
                .ThenBy(p => p.SecondKey, StringComparer.Ordinal)
                .Take(5)];

        // Strategy A: Direct integer-packed accumulation for typical/sparse catalogues.
        if (directOps <= DirectPairThreshold)
        {
            var counts = new Dictionary<long, int>();
            foreach (var ids in activeRecords)
            {
                token.ThrowIfCancellationRequested();
                for (int i = 0; i < ids.Length; i++)
                {
                    long hi = (long)ids[i] << 32;
                    for (int j = i + 1; j < ids.Length; j++)
                        CollectionsMarshal.GetValueRefOrAddDefault(counts, hi | (uint)ids[j], out _)++;
                }
            }
            var pairs = new List<TagPairStat>();
            foreach (var kv in counts)
                if (kv.Value >= 2)
                    pairs.Add(MakeStat((int)(kv.Key >> 32), (int)(uint)kv.Key, kv.Value));
            return (Top5(pairs), false);
        }

        // Strategy B: Bitset intersection (PopCount) with exact frequency-sorted branch-and-bound for dense high-tag workloads.
        int fCount = frequent.Length;
        int words = (activeRecords.Count + 63) >> 6;
        var activeFreqs = new int[fCount];
        var bitsets = new ulong[fCount][];
        for (int i = 0; i < fCount; i++) bitsets[i] = new ulong[words];

        for (int r = 0; r < activeRecords.Count; r++)
        {
            token.ThrowIfCancellationRequested();
            int w = r >> 6;
            ulong mask = 1UL << (r & 63);
            var ids = activeRecords[r];
            for (int k = 0; k < ids.Length; k++)
            {
                int id = ids[k];
                bitsets[id][w] |= mask;
                activeFreqs[id]++;
            }
        }

        // Order tags by activeFreqs descending so branch-and-bound upper bounds are tightest.
        var order = Enumerable.Range(0, fCount)
            .Where(i => activeFreqs[i] >= 2)
            .OrderByDescending(i => activeFreqs[i])
            .ThenBy(i => i)
            .ToArray();

        int minTop5 = 2;
        var top5Counts = new int[5];
        var candidates = new List<TagPairStat>();
        long workDone = 0;

        for (int oi = 0; oi < order.Length; oi++)
        {
            token.ThrowIfCancellationRequested();
            int idI = order[oi];
            if (activeFreqs[idI] < minTop5) break; // Exact upper bound: no remaining pair can reach minTop5.
            var bi = bitsets[idI];

            for (int oj = oi + 1; oj < order.Length; oj++)
            {
                int idJ = order[oj];
                if (activeFreqs[idJ] < minTop5) break; // Exact upper bound for all subsequent j.
                workDone += words;
                if (workDone > MaxExactPairWork) return ([], true); // Never present incomplete counts as exact.

                var bj = bitsets[idJ];
                int c = 0;
                for (int w = 0; w < words; w++)
                    c += BitOperations.PopCount(bi[w] & bj[w]);

                if (c >= minTop5)
                {
                    candidates.Add(MakeStat(idI, idJ, c));
                    if (c > top5Counts[4])
                    {
                        int pos = 4;
                        while (pos > 0 && c > top5Counts[pos - 1]) { top5Counts[pos] = top5Counts[pos - 1]; pos--; }
                        top5Counts[pos] = c;
                        if (top5Counts[4] > minTop5) minTop5 = top5Counts[4];
                    }
                }
            }
        }

        return (Top5(candidates), false);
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
