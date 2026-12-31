using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;
using System.Xml;
using RadimHub.Backup;
using RadimHub.FileNaming;
using RadimHub.ImageDownloading;
using RadimHub.ImageProcessing;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

namespace RadimHub.Modules.XmlFeedExplorer;

internal static partial class XmlBackupContract
{
    private sealed record Fields(string Included, string Excluded = "")
    {
        internal HashSet<string> WireNames { get; } = Names(Included)
            .Select(JsonNamingPolicy.CamelCase.ConvertName).ToHashSet(StringComparer.Ordinal);
    }

    // Domain objects are serialized only through these classified properties. In particular,
    // changing a domain record never automatically adds a new field to the backup contract.
    private static readonly Dictionary<Type, Fields> Types = new()
    {
        [typeof(XmlBackupPayload)] = new("Catalog Workspace"),
        [typeof(XmlBackupPart<>)] = new("State Data"),
        [typeof(XmlBackupCatalog)] = new("Groups Feeds SemanticSchema MappingProfiles UpdatePolicies"),
        [typeof(XmlBackupFeed)] = new("Id Name Description Enabled Fallback UpdateIntervalMinutes Groups Sources"),
        [typeof(XmlBackupSource)] = new("Id Kind Location Archive Entry Pattern OldestFirst Auth PrivateQuery"),
        [typeof(XmlBackupSchema)] = new("Categories Groups Fields"),
        [typeof(XmlBackupProfile)] = new("Id Feed Revisions"),
        [typeof(XmlBackupRevision)] = new("Id Number Created Plan RecordKeys LocalFieldIds"),
        [typeof(FeedGroup)] = new("Id Name"),
        [typeof(SemanticCategory)] = new("Key Name Aliases"),
        [typeof(SemanticGroup)] = new("Id Name Order"),
        [typeof(SemanticField)] = new("Id Group Key Name Description Category Type Unit Required Multiple Aliases Order Archived Previous PhysicalTarget", "EffectiveTarget"),
        [typeof(MappingPlan)] = new("RecordPath Namespaces Fields"),
        [typeof(MappingField)] = new("FieldId Name Selector Category Required Minimum Maximum Text Policy Type Culture Transforms Separator ValueLimit CountLimit Normalization Parameters Overflow"),
        [typeof(Transform)] = new("Kind Argument Replacement Factor"),
        [typeof(ProductParameter)] = new("Binding Unit SkipEmpty ComparisonKey"),
        [typeof(UnitTarget)] = new("Quantity UnitId"),
        [typeof(UnitNormalization)] = new("Target Sources Fixed Default Override Split RoundDigits NonNegative"),
        [typeof(UnitSource)] = new("Kind Selector Ancestors UnitId"),
        [typeof(ManualUnit)] = new("UnitId Verified"),
        [typeof(DimensionSplit)] = new("Separator Order Index Units"),
        [typeof(PolicyEntry)] = new("Feed Policy"),
        [typeof(UpdatePolicy)] = new("Definition Triggers Automatic IntervalMinutes MinimumSeconds Retries PreferFull Budgets Retention WorkspaceBytes"),
        [typeof(IndexDefinition)] = new("Mode RecordPath Paths RevisionId Trigram Fields KeyFields"),
        [typeof(RetentionPolicy)] = new("Generations Days CacheBytes"),
        [typeof(IndexBudgets)] = new("InputBytes OutputBytes Frames Records Values DiskBytes DatabaseBytes BatchRecords FreeReserve WorkerMiB Total Idle ConsumerWait"),
        [typeof(XmlBackupWorkspace)] = new("SchemaVersion Section Group Search Layout EnrichmentPresets ExportProfiles ImageProfiles"),
        [typeof(XmlBackupLayout)] = new("Panels Tables ViewerPageSize LibraryFeed Analysis Analytics UpdateScope XmlTreeModes MappingLayoutRevision MappingHideMapped WorkingFeed"),
        [typeof(XmlBackupAnalytics)] = new("Duplicates Quality Rules Structure Assortment ValuePair Timeline"),
        [typeof(XmlBackupImageProfile)] = new("Version Id Name Settings RequiresPublicHttpApproval"),
        [typeof(SearchPreferences)] = new("Match All Feeds Groups Field Columns HideDetail Split"),
        [typeof(SplitLayout)] = new("FirstPercent HideFirst HideSecond"),
        [typeof(ColumnLayout)] = new("Key Width Visible"),
        [typeof(ComparisonRequest)] = new("Scope Identity Fields Reference IgnoreCase TrimIdentity Raw AsSet AbsoluteTolerance RelativeTolerance AllowAssumedUnits AllowHistoricalUnits Price"),
        [typeof(ComparisonPriceContext)] = new("Currency TaxBasis QuantityBasis AssumeCurrency AssumeTaxBasis AssumeQuantityBasis"),
        [typeof(FeedScope)] = new("Feeds Groups All"),
        [typeof(QualityPreferences)] = new("Scope Identity IgnoreCase TrimIdentity Price"),
        [typeof(QualityConfiguration)] = new("Version Rules"),
        [typeof(QualityRule)] = new("Id Name Kind Fields Severity Enabled Raw ReportUnavailable AllowHistorical AllowAssumed RequireValue NoEdgeSpace Length MaxOccurrences Values Format GtinLengths Sign Min Max Integer DecimalPlaces Operator Price OtherPrice CodeListVersion Preset"),
        [typeof(StructureMonitorQuery)] = new("Scope From To Importance Kind Review Impact CanonicalPath"),
        [typeof(HistoryPreferences)] = new("Feed Identity Candidates Values"),
        [typeof(HistoryTimelinePreferences)] = new("Feeds Identity Values"),
        [typeof(HistoryIdentity)] = new("Fields IgnoreCase Trim AllowConditional"),
        [typeof(HistoryValueOptions)] = new("Fields Raw AsSet AbsoluteTolerance RelativeTolerance AllowHistoricalUnits AllowAssumedUnits Price"),
        [typeof(EnrichmentPreset)] = new("Id Name Scope Keys Fields Priority Strategy Reference IgnoreCase Trim AllowAssumedUnits AllowHistoricalUnits Price PreserveInputs EmptyMarkers"),
        [typeof(EnrichmentKey)] = new("Column Field"),
        [typeof(EnrichmentField)] = new("Field Raw Strategy Priority InputColumn InputMode Union Deduplicate"),
        [typeof(ExportProfile)] = new("Version Id Name Source Format Fields Delimiter Bom Header DecimalComma SafeCsv LongText Provenance Information Freeze AutoFilter Wrap Width"),
        [typeof(ExportField)] = new("Id Header Type Raw Multiple Occurrences Separator"),
        [typeof(ImageDownloadSettings)] = new("SchemaVersion Network Limits Naming Collision GalleryDuplicates Processing"),
        [typeof(DownloadNetworkOptions)] = new("Workers PerHost ConnectSeconds AttemptSeconds Retries RetryDelayMilliseconds Redirects", "AllowPublicHttp UserAgent AcceptLanguage"),
        [typeof(DownloadLimits)] = new("MaxImageBytes MaxRequests MaxDimension MaxPixels"),
        [typeof(DownloadProcessingOptions)] = new("PreserveOriginal Conversion Svg IconSize TiffPage SplitTiffPages"),
        [typeof(SvgRasterOptions)] = new("Width Height KeepAspect"),
        [typeof(ImageNamingOptions)] = new("Template Fallback Numbering Layout ProductDirectoryTemplate"),
        [typeof(GalleryNumbering)] = new("Separator Start Width NumberMain NumberGallery"),
        [typeof(ImageConversionOptions)] = new("Format Quality TiffCompression PngCompression WebPLossless JpegProgressive AvifSpeed GifColors JpegBackground Resize WhiteBorderTrim Metadata PreserveGps"),
        [typeof(ImageResizeOptions)] = new("Mode Width Height Percent AllowUpscale Anchor PaddingColor"),
        [typeof(WhiteBorderTrimOptions)] = new("Enabled Threshold Padding"),
        [typeof(RgbaColor)] = new("R G B A"),

        // Live inputs that are projected into a separate portable type.
        [typeof(Source)] = new("Id Kind Location Archive Entry Pattern OldestFirst Auth PrivateQuery",
            "TrustNetwork PublicHttp RedirectOrigins SecretId ApprovalRequired TrustedAddresses"),
        [typeof(Feed)] = new("Id Name Sources Groups Description Enabled Fallback UpdateIntervalMinutes"),
        [typeof(MappingRevision)] = new("ProfileId RevisionId FeedId Number Created Plan", "Confirmed Evidence ConfirmationStatus"),
        [typeof(SemanticSchema)] = new("Groups Fields", "Version ProductOffered"),
        [typeof(WorkLayout)] = new("Panels Tables ViewerPageSize LibraryFeed Analysis Analytics UpdateScope XmlTreeModes MappingLayoutRevision MappingHideMapped WorkingFeed"),
        [typeof(WorkingFeed)] = new("Id", "Name"),
        [typeof(AnalyticsPreferences)] = new("Duplicates Quality Rules Structure Assortment ValuePair Timeline Enrichment Exports ImageProfiles"),
        [typeof(ProductImageProfile)] = new("Version Id Name Settings")
    };

    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false,
        MaxDepth = BackupLimits.JsonDepth,
        Converters = { new JsonStringEnumConverter<XmlBackupState>(allowIntegerValues: false) },
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { Restrict } }
    };

    internal static void CheckClassification()
    {
        foreach (var (type, fields) in Types)
        {
            string[] declared = Names(fields.Included).Concat(Names(fields.Excluded)).Order(StringComparer.Ordinal).ToArray();
            var actual = type.GetProperties(BindingFlags.Instance | BindingFlags.Public)
                .Select(p => p.Name).Order(StringComparer.Ordinal);
            if (!declared.SequenceEqual(actual))
                throw new InvalidOperationException($"Unclassified backup properties in {type.Name}.");
        }
    }

    private static string[] Names(string value) => value.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private static Fields For(Type type) => Types[type.IsGenericType ? type.GetGenericTypeDefinition() : type];

    private static void Restrict(JsonTypeInfo info)
    {
        if (info.Kind != JsonTypeInfoKind.Object) return;
        var fields = For(info.Type);
        foreach (var property in info.Properties)
            if (!fields.WireNames.Contains(property.Name)) property.ShouldSerialize = static (_, _) => false;
        // Namespace dictionary insertion order has no meaning in the portable plan.
        if (info.Type == typeof(MappingPlan))
            info.Properties.Single(p => p.Name == "namespaces").Get = value =>
                ((MappingPlan)value).Namespaces.OrderBy(x => x.Key, StringComparer.Ordinal).ToDictionary();
    }

    internal static List<XmlBackupReviewText> ReviewText(JsonElement value)
    {
        var text = new List<XmlBackupReviewText>();
        Review(value, typeof(XmlBackupPayload), "xml", text);
        return text;
    }

    internal static XmlBackupPart<T> ReadPart<T>(JsonElement value)
    {
        Review(value, typeof(XmlBackupPart<T>), "xml", []);
        var part = value.Deserialize<XmlBackupPart<T>>(Json);
        Require(part is not null && (part.State == XmlBackupState.present) == (part.Data is not null));
        return part!;
    }

    private static void Review(JsonElement value, Type type, string field, List<XmlBackupReviewText> text,
        bool namespaceUri = false)
    {
        if (value.ValueKind == JsonValueKind.Null) return;
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(string))
        {
            AddText(value.GetString()!, field, text, namespaceUri);
            return;
        }
        if (type.IsEnum && type != typeof(XmlBackupState))
        {
            var number = value.GetInt32();
            if (type == typeof(UpdateTrigger))
                Require((number & ~(int)(UpdateTrigger.Open | UpdateTrigger.Interval | UpdateTrigger.FileChanged | UpdateTrigger.FolderChanged)) == 0);
            else
                Require(Enum.IsDefined(type, Enum.ToObject(type, number)));
            return;
        }
        if (type.IsArray)
        {
            int index = 0;
            foreach (var item in value.EnumerateArray()) Review(item, type.GetElementType()!, $"{field}[{index++}]", text);
            return;
        }
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Dictionary<,>))
        {
            var itemType = type.GetGenericArguments()[1];
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in value.EnumerateObject())
            {
                string item = $"{field}[{keys.Count}]";
                Require(keys.Add(property.Name));
                AddText(property.Name, item + ".key", text);
                Review(property.Value, itemType, item, text, field.EndsWith(".namespaces", StringComparison.Ordinal));
            }
            return;
        }
        if (Json.GetTypeInfo(type).Kind != JsonTypeInfoKind.Object) return;
        var contract = For(type);
        var properties = Json.GetTypeInfo(type).Properties;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in value.EnumerateObject())
        {
            Require(seen.Add(property.Name) && contract.WireNames.Contains(property.Name));
            Review(property.Value, properties.Single(p => p.Name == property.Name).PropertyType, field + "." + property.Name, text);
        }
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(XmlBackupPart<>) &&
            value.TryGetProperty("data", out var data))
            Require(data.ValueKind != JsonValueKind.Null);
    }

    private static void AddText(string value, string field, List<XmlBackupReviewText> text, bool namespaceUri = false)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        string decoded = Uri.UnescapeDataString(value);
        if (SecretText().IsMatch(decoded) || decoded.Contains("://", StringComparison.Ordinal) &&
            !PublicUrl(decoded, namespaceUri) && !CanonicalXmlPath(value))
            throw new InvalidDataException($"XmlBackupPrivateText:{field}");
        text.Add(new(field, value));
    }

    [GeneratedRegex(@"(?i)\b(?:authorization\s*:|bearer\s+\S|(?:access[_-]?token|api[_-]?key|token|password|passwd|client[_-]?secret)\s*[:=]|eyJ[a-z0-9_-]+\.[a-z0-9_-]+\.[a-z0-9_-]+)|-----BEGIN [^-]+PRIVATE KEY-----",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex SecretText();

    internal static bool PublicUrl(string value, bool namespaceUri = false) => !value.Any(char.IsWhiteSpace) &&
        Uri.IsWellFormedUriString(value, UriKind.Absolute) &&
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" &&
        uri.HostNameType == UriHostNameType.Dns && uri.IdnHost.Contains('.') && !uri.IsLoopback &&
        !new[] { ".local", ".localhost", ".internal", ".lan", ".home", ".corp", ".private" }
            .Any(suffix => uri.IdnHost.TrimEnd('.').EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) &&
        uri.UserInfo.Length == 0 && uri.Query.Length == 0 && (namespaceUri || uri.Fragment.Length == 0);

    private static bool CanonicalXmlPath(string value)
    {
        var path = value.AsSpan();
        while (!path.IsEmpty)
        {
            if (path[0] != '/') return false;
            int colon = path.IndexOf(':');
            if (colon < 2 || !Enum.TryParse(path[1..colon], out NodeKind kind) || !Enum.IsDefined(kind)) return false;
            path = path[(colon + 1)..];
            if (!ReadPathPart(ref path, out var ns) || !ReadPathPart(ref path, out var name)) return false;
            string uri = Uri.UnescapeDataString(ns.ToString());
            if (uri.Contains("://", StringComparison.Ordinal) && !PublicUrl(uri, namespaceUri: true)) return false;
            try { XmlConvert.VerifyNCName(name.ToString()); }
            catch (XmlException) { return false; }
        }
        return true;
    }

    // XML index paths use length-prefixed namespace URIs and local names.
    private static bool ReadPathPart(ref ReadOnlySpan<char> path, out ReadOnlySpan<char> part)
    {
        part = default;
        int colon = path.IndexOf(':');
        if (colon < 1 || !int.TryParse(path[..colon], System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out int length) || length > path.Length - colon - 1)
            return false;
        path = path[(colon + 1)..];
        part = path[..length];
        path = path[length..];
        return true;
    }

    internal static void Require(bool condition)
    {
        if (!condition) throw new InvalidDataException("XmlBackupInvalidConfiguration");
    }
}
