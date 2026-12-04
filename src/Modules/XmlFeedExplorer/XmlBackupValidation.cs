using System.Text.Json;
using RadimHub.Restore;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static RadimHub.Modules.XmlFeedExplorer.XmlBackupContract;

namespace RadimHub.Modules.XmlFeedExplorer;

internal static class XmlBackupValidation
{
    internal static void Read(JsonElement json) => Parse(json);

    /// <summary>The validated portable payload of one backup component, as the restore plan reads it.</summary>
    internal static XmlBackupPayload Parse(JsonElement json)
    {
        try
        {
            // Validate property names and excluded fields before deserialization can ignore them.
            ReviewText(json);
            var payload = json.Deserialize<XmlBackupPayload>(Json) ?? throw new InvalidDataException("XmlBackupInvalidConfiguration");
            Check(payload);
            return payload;
        }
        catch (InvalidDataException error) when (!error.Message.StartsWith("XmlBackup", StringComparison.Ordinal))
        {
            throw new InvalidDataException("XmlBackupInvalidConfiguration");
        }
        catch (Exception error) when (error is JsonException or FormatException or ArgumentException or
            InvalidOperationException or NullReferenceException or KeyNotFoundException or XmlProcessingException or OverflowException)
        {
            throw new InvalidDataException("XmlBackupInvalidConfiguration");
        }
    }

    internal static void Check(XmlBackupPayload payload)
    {
        CheckPart(payload.Catalog);
        CheckPart(payload.Workspace);
        var catalog = payload.Catalog.Data;
        var feeds = Unique(catalog?.Feeds ?? [], f => f.Id);
        var groups = Unique(catalog?.Groups ?? [], g => g.Id);
        var fields = CheckCatalog(catalog, feeds, groups);
        if (payload.Workspace.Data is { } workspace)
            CheckWorkspace(workspace, feeds, groups, fields, catalog?.Feeds ?? []);
    }

    private static void CheckPart<T>(XmlBackupPart<T> part) => Require(part.State switch
    {
        XmlBackupState.absent => part.Data is null,
        XmlBackupState.present => part.Data is not null,
        _ => false
    });

    private static HashSet<Guid> Unique<T>(T[] items, Func<T, Guid> id)
    {
        var result = new HashSet<Guid>();
        foreach (var item in items)
        {
            Guid value = id(item);
            Require(value != Guid.Empty && result.Add(value));
        }
        return result;
    }

    private static bool Named(string? value, int limit) => !string.IsNullOrWhiteSpace(value) && value.Length <= limit;

    private static bool MachineKey(string value) => value.Length is > 0 and <= 64 &&
        value.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '_' or '-');

    private sealed record CatalogFields(HashSet<Guid> Semantic,
        Dictionary<Guid, HashSet<(Guid Feed, Guid Profile)>> Local);

    private static CatalogFields CheckCatalog(XmlBackupCatalog? catalog, HashSet<Guid> feeds, HashSet<Guid> groups)
    {
        if (catalog is null) return new([], []);
        // A present section must contain its collections, even when they are empty.
        Require(catalog.Feeds is not null && catalog.Groups is not null);
        var sourceIds = new HashSet<Guid>();
        foreach (var group in catalog.Groups!)
            Require(Named(group.Name, 256));
        foreach (var feed in catalog.Feeds!)
        {
            Require(Named(feed.Name, 256) && feed.Description?.Length is not > 4096 &&
                feed.UpdateIntervalMinutes is not <= 0 && feed.Groups.Length <= 1024 &&
                feed.Groups.Distinct().Count() == feed.Groups.Length && groups.IsSupersetOf(feed.Groups) &&
                feed.Sources is { Length: > 0 and <= 64 });
            foreach (var source in feed.Sources!)
            {
                Require(source.Id != Guid.Empty && sourceIds.Add(source.Id) &&
                    source.Pattern is { Length: > 0 and <= 255 } && source.Pattern.IndexOfAny(['/', '\\', ':']) < 0 &&
                    source.Pattern != ".." && source.Entry?.Length is not > 1024);
                if (source.Entry is { } entry)
                    Require(!entry.StartsWith('/') && !entry.StartsWith('\\') && !entry.Contains(':') &&
                        !entry.Split('/', '\\').Contains("..", StringComparer.Ordinal));
                if (source.Kind == SourceKind.Http)
                    Require(source.Location is null || (source.Location.Length <= 8192 &&
                        source.Auth == Authentication.None && !source.PrivateQuery && PublicUrl(source.Location)));
                else
                {
                    Require(source.Auth == Authentication.None && !source.PrivateQuery && source.Location?.Length is not > 8192);
                    if (source.Location is { } location) _ = new WindowsAbsolutePath(location);
                }
            }
        }

        var schema = catalog.SemanticSchema;
        var categories = FeedCatalog.BuiltInCategoryKeys.ToHashSet(StringComparer.Ordinal);
        foreach (var category in schema.Categories)
            Require(MachineKey(category.Key) && categories.Add(category.Key) && Named(category.Name, 256) &&
                category.Aliases.Length <= 32 && category.Aliases.All(a => Named(a, 128)));
        var schemaGroups = Unique(schema.Groups, g => g.Id);
        var fields = Unique(schema.Fields, f => f.Id);
        Require(schemaGroups.Count <= 256 && fields.Count <= 2048 &&
            schema.Groups.All(g => Named(g.Name, 128) && g.Order >= 0));
        var schemaFields = schema.Fields.ToDictionary(f => f.Id);
        var activeKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var checkedAncestors = new HashSet<Guid>();
        foreach (var field in schema.Fields)
        {
            Require(schemaGroups.Contains(field.Group) && categories.Contains(field.Category) && MachineKey(field.Key) &&
                (field.Archived || activeKeys.Add(field.Key)) && Named(field.Name, 256) && field.Description.Length <= 2048 &&
                field.Unit.Length <= 32 && field.Order >= 0 && field.Aliases.Length <= 32 &&
                field.Aliases.All(a => Named(a, 128)));
            if (field.Category is "gtin" or "mpn" or "sku" or "taric") Require(field.Type == Interpretation.Text);
            if (field.PhysicalTarget is { } target)
                Require(field.Type == Interpretation.Number && PhysicalUnits.IsValid(target) &&
                    field.Unit == PhysicalUnits.Find(target.UnitId)!.Symbol);
            var chain = new HashSet<Guid>();
            var prior = field;
            while (!checkedAncestors.Contains(prior.Id))
            {
                Require(chain.Add(prior.Id));
                if (prior.Previous is not Guid previous) break;
                prior = schemaFields[previous];
                Require(prior.Archived);
            }
            checkedAncestors.UnionWith(chain);
        }

        _ = Unique(catalog.MappingProfiles, p => p.Id);
        var revisions = new Dictionary<Guid, (Guid Feed, XmlBackupRevision Revision)>();
        var localFields = new Dictionary<Guid, HashSet<(Guid Feed, Guid Profile)>>();
        foreach (var profile in catalog.MappingProfiles)
        {
            Require(feeds.Contains(profile.Feed));
            int previous = 0;
            foreach (var revision in profile.Revisions)
            {
                Require(revision.Id != Guid.Empty && revisions.TryAdd(revision.Id, (profile.Feed, revision)) &&
                    revision.Number > previous);
                previous = revision.Number;
                var local = Unique(revision.LocalFieldIds, id => id);
                CheckMapping(revision, schemaFields, categories, local);
                foreach (var id in local)
                {
                    if (!localFields.TryGetValue(id, out var owners))
                        localFields.Add(id, owners = []);
                    owners.Add((profile.Feed, profile.Id));
                }
            }
        }
        _ = Unique(catalog.UpdatePolicies, p => p.Feed);
        foreach (var entry in catalog.UpdatePolicies)
        {
            Require(feeds.Contains(entry.Feed));
            CheckPolicy(entry, revisions);
        }
        return new(fields, localFields);
    }

    private static void CheckMapping(XmlBackupRevision revision, Dictionary<Guid, SemanticField> schema,
        HashSet<string> categories, HashSet<Guid> local)
    {
        var plan = revision.Plan;
        _ = MappingRules.FieldPaths(plan);
        Require(MappingWire.Encode(plan).Length < MappingWire.RequestLimit - 512);
        FeedCatalog.ValidatePortableProfile(plan);
        CheckKeys(plan, revision.RecordKeys);
        int localBindings = 0;
        foreach (var binding in plan.Fields)
        {
            Require(binding.Category is null || categories.Contains(binding.Category));
            if (local.Contains(binding.FieldId))
            {
                Require(!schema.ContainsKey(binding.FieldId) && binding.Parameters is null);
                localBindings++;
            }
            else
                Require(schema.TryGetValue(binding.FieldId, out var field) && field.Accepts(binding) &&
                    (binding.Parameters is null || field.Key == "parameters"));
        }
        Require(localBindings == local.Count);
    }

    private static void CheckKeys(MappingPlan plan, Guid[]? keys)
    {
        if (keys is null) return;
        Require(keys.Length <= 8 && keys.Distinct().Count() == keys.Length &&
            keys.All(key => plan.Fields.Any(field => field.FieldId == key && field.Parameters is null &&
                (field.Policy != Multiplicity.All || field.Maximum == 1))));
        MappingRules.ValidateOverflowKeys(plan, keys);
    }

    internal static void CheckPolicy(PolicyEntry entry, Dictionary<Guid, (Guid Feed, XmlBackupRevision Revision)> revisions)
    {
        var policy = entry.Policy;
        var index = policy.Definition;
        var budget = policy.Budgets ?? new();
        var retention = policy.Retention ?? new();
        budget.Validate();
        Require(policy.IntervalMinutes is >= 1 and <= 525600 && policy.MinimumSeconds is >= 1 and <= 86400 &&
            policy.Retries is >= 0 and <= 8 && policy.WorkspaceBytes is >= 65536 and <= (1L << 40) &&
            retention.Generations is >= 1 and <= 1024 && retention.Days is >= 1 and <= 3650 &&
            retention.CacheBytes is >= 65536 and <= (1L << 40));
        MappingPlan? plan = null;
        if (index.RevisionId is Guid id)
        {
            var target = revisions[id];
            Require(target.Feed == entry.Feed);
            plan = target.Revision.Plan;
            CheckKeys(plan, index.KeyFields);
            Require(index.KeyFields is null || (index.KeyFields.Length > 0 &&
                index.KeyFields.All(key => index.Fields is null || index.Fields.Contains(key))));
        }
        new IndexRequest(new string('A', 64), index.Mode, index.RecordPath, index.Paths ?? [], plan,
            budget.OutputBytes, budget.Frames, budget.Records, budget.Values, index.Fields)
            { KeyFields = index.KeyFields }.Validate();
    }

    private static void CheckWorkspace(XmlBackupWorkspace value, HashSet<Guid> feeds, HashSet<Guid> groups,
        CatalogFields fields, XmlBackupFeed[] catalogFeeds)
    {
        Require(value.SchemaVersion == 2 || value.SchemaVersion == 1 && value.Layout is null &&
            value.EnrichmentPresets is null && value.ExportProfiles is null && value.ImageProfiles is null);
        Require(value.Group is null or "ungrouped" || Guid.TryParseExact(value.Group, "D", out Guid group) && groups.Contains(group));
        void CheckScope(FeedScope? scope)
        {
            if (scope is not null) Require(feeds.IsSupersetOf(scope.Feeds ?? []) && groups.IsSupersetOf(scope.Groups ?? []));
        }
        void CheckSemanticFields(params Guid[] ids) => Require(fields.Semantic.IsSupersetOf(ids));
        void CheckFeed(Guid? id) => Require(id is null || feeds.Contains(id.Value));
        void CheckPrice(ComparisonPriceContext? price)
        {
            if (price is null) return;
            foreach (var id in new[] { price.Currency, price.TaxBasis, price.QuantityBasis })
                if (id is Guid field) CheckSemanticFields(field);
        }
        void CheckHistoryValues(HistoryValueOptions? options)
        {
            if (options is null) return;
            CheckSemanticFields(options.Fields);
            CheckPrice(options.Price);
        }
        void CheckQuality(QualityPreferences? preferences)
        {
            if (preferences is null) return;
            CheckScope(preferences.Scope);
            CheckSemanticFields(preferences.Identity);
            CheckPrice(preferences.Price);
        }
        if (value.Search is { } search)
        {
            CheckScope(new(search.Feeds, search.Groups, search.All));
            if (search.Field is Guid field && !fields.Semantic.Contains(field))
                CheckLocalSearchField(search, field, fields, catalogFeeds);
            foreach (string column in search.Columns)
                if (Guid.TryParseExact(column, "D", out Guid columnField)) CheckSemanticFields(columnField);
        }
        if (value.Layout is { } layout)
        {
            CheckFeed(layout.LibraryFeed);
            CheckFeed(layout.WorkingFeed);
            Require(layout.Panels?.Count is not > 24 && layout.Tables?.Count is not > 24 && layout.XmlTreeModes?.Count is not > 8 &&
                (layout.Panels?.Values.All(panel => panel is not null && panel.FirstPercent is >= 0 and <= 100) ?? true) &&
                (layout.Tables?.Values.All(columns => columns is { Length: <= 32 } && columns.All(c => Named(c.Key, 128))) ?? true) &&
                layout.ViewerPageSize is 5 or 10 or 15 or 20 or 25 && layout.MappingLayoutRevision is 0 or 1);
            if (layout.Analysis is { } comparison)
            {
                CheckScope(comparison.Scope);
                CheckFeed(comparison.Reference);
                CheckSemanticFields(comparison.Identity);
                CheckSemanticFields(comparison.Fields);
                CheckPrice(comparison.Price);
            }
            if (layout.Analytics is { } analytics)
            {
                CheckScope(analytics.Structure?.Scope);
                CheckQuality(analytics.Quality);
                CheckQuality(analytics.Duplicates);
                foreach (var history in new[] { analytics.Assortment, analytics.ValuePair })
                {
                    if (history is null) continue;
                    CheckFeed(history.Feed);
                    CheckSemanticFields(history.Identity.Fields);
                    CheckHistoryValues(history.Values);
                }
                if (analytics.Timeline is { } timeline)
                {
                    Require(feeds.IsSupersetOf(timeline.Feeds));
                    CheckSemanticFields(timeline.Identity.Fields);
                    CheckHistoryValues(timeline.Values);
                }
                if (analytics.Rules is { } rules)
                {
                    rules.Validate();
                    Require(JsonSerializer.SerializeToUtf8Bytes(rules, Json).Length <= QualityConfiguration.DocumentLimit);
                    foreach (var rule in rules.Rules)
                    {
                        CheckSemanticFields(rule.Fields);
                        CheckPrice(rule.Price);
                        CheckPrice(rule.OtherPrice);
                    }
                }
            }
        }
        var presets = value.EnrichmentPresets ?? [];
        var exports = value.ExportProfiles ?? [];
        var images = value.ImageProfiles ?? [];
        CheckLibrary(presets, p => p.Id, p => p.Name, 64);
        CheckLibrary(exports, p => p.Id, p => p.Name, 64);
        CheckLibrary(images, p => p.Id, p => p.Name, 32);
        foreach (var preset in presets)
        {
            CheckScope(preset.Scope);
            CheckFeed(preset.Reference);
            CheckPrice(preset.Price);
            Require(feeds.IsSupersetOf(preset.Priority));
            foreach (var field in preset.Fields)
            {
                CheckSemanticFields(field.Field);
                Require(feeds.IsSupersetOf(field.Priority ?? []));
            }
            foreach (var key in preset.Keys) CheckSemanticFields(key.Field);
        }
        foreach (var profile in exports)
        {
            ExportProfiles.Validate(profile, null);
            foreach (var column in profile.Fields)
                if (Guid.TryParseExact(column.Id, "D", out Guid field))
                    Require(profile.Source == "enrichment" && fields.Semantic.Contains(field));
        }
        foreach (var image in images)
            Require(ProductImageProfile.Valid(new(image.Version, image.Id, image.Name, image.Settings)));
    }

    private static void CheckLocalSearchField(SearchPreferences search, Guid field, CatalogFields fields,
        XmlBackupFeed[] catalogFeeds)
    {
        if (!fields.Local.TryGetValue(field, out var owners))
            throw new InvalidDataException("XmlBackupInvalidConfiguration");
        // Search stores no profile or revision ID. Resolve a local ID only when there
        // is exactly one owning profile in the saved scope across all portable revisions.
        if (search.All)
        {
            Require(owners.Count == 1);
            return;
        }
        var selectedGroups = search.Groups.ToHashSet();
        var selectedFeeds = search.Feeds.ToHashSet();
        if (selectedGroups.Count > 0)
            selectedFeeds.UnionWith(catalogFeeds.Where(feed => feed.Groups.Any(selectedGroups.Contains)).Select(feed => feed.Id));
        Require(owners.Count(owner => selectedFeeds.Contains(owner.Feed)) == 1);
    }

    private static void CheckLibrary<T>(T[] items, Func<T, Guid> id, Func<T, string> name, int maximum)
    {
        Require(items.Length <= maximum && Unique(items, id).Count == items.Length && items.All(item => Named(name(item), 100)));
        // Export names are scoped by source and format. The other profile kinds have one library.
        if (typeof(T) != typeof(ExportProfile))
            Require(items.Select(name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == items.Length);
    }
}
