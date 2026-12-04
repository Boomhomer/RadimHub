using System.Collections.Immutable;
using RadimHub.Restore;
using RadimHub.XmlFeeds;

namespace RadimHub.Modules.XmlFeedExplorer;

/// <summary>What an optional workspace reference becomes when its target is not in the result.</summary>
internal enum XmlPreferenceNeutral
{
    /// <summary>A required reference has no neutral value: a missing target is a conflict.</summary>
    None,
    /// <summary>The optional value is cleared (no selected group, feed or field).</summary>
    Null,
    /// <summary>The element leaves its list. The other elements keep their order and a manual scope never becomes All.</summary>
    Remove,
    /// <summary>The preference has no meaning without the reference (the feed of a history comparison) and is cleared whole.</summary>
    Owner
}

/// <summary>
/// One reference held inside workspace content: its JSON path, the kind and GUID of the target, whether the loss of
/// the target changes the meaning of the item and the neutral value of an optional reference.
/// </summary>
internal readonly record struct XmlPreferenceSlot(string Path, XmlItemKind Kind, Guid Id, bool Required, XmlPreferenceNeutral Neutral);

/// <summary>
/// One optional reference the projection reset: the item, the preference (JSON path in the item), the target the
/// reference had in the result and the neutral value it got. Each reset is listed on its own in the preview and
/// bound by the confirmation.
/// </summary>
internal sealed record XmlPreferenceReset(XmlIdentity Item, string Preference, XmlIdentity Target, XmlPreferenceNeutral Neutral);

/// <summary>
/// The references held inside the workspace, in content order. The restore graph and the workspace projection use
/// the same walk: the graph records each reference as a slot and keeps a neutral value in the content, so equal
/// content and equal remapped slots mean equal items; the projection writes the remapped target back or resets it.
/// <list type="bullet">
/// <item>Settings: the selected group, the search scope, field and columns, the library and working feed, the
/// comparison, quality and duplicate preferences, the quality rules, the structure monitor scope, history comparisons
/// and the timeline. All of them are optional preferences except the fields of a quality rule, whose kind fixes their
/// number.</item>
/// <item>Enrichment presets and export profiles are authored items: each of their references is required.</item>
/// <item>Image profiles hold no reference. Their naming templates are relative names without separators.</item>
/// </list>
/// Every reference is visited exactly once and in a fixed order, whatever the rewrite returns, so the n-th visit is
/// always the n-th slot.
/// </summary>
internal static class XmlWorkspaceSlots
{
    internal const string SearchField = "search.field";

    /// <summary>The new GUID of one reference, or null to reset an optional reference to its neutral value.</summary>
    internal delegate Guid? Rewrite(XmlPreferenceSlot slot);

    /// <summary>The settings of the workspace (everything except the libraries), with every reference rewritten.</summary>
    internal static XmlBackupWorkspace Settings(XmlBackupWorkspace value, Rewrite rewrite)
    {
        var walk = new Walk(rewrite);
        string? group = value.Group;
        if (group is not null && Guid.TryParseExact(group, "D", out Guid groupId))
            group = walk.Value("group", XmlItemKind.Group, groupId, required: false)?.ToString("D");
        var search = walk.Search(value.Search);
        var layout = walk.Layout(value.Layout);
        return value with { Group = group, Search = search, Layout = layout };
    }

    internal static EnrichmentPreset Enrichment(EnrichmentPreset preset, Rewrite rewrite) => new Walk(rewrite).Enrichment(preset);

    internal static ExportProfile Export(ExportProfile profile, Rewrite rewrite) => new Walk(rewrite).Export(profile);

    /// <summary>
    /// The item a search field refers to. Search stores no profile: a field outside the semantic schema is the local
    /// binding of the one profile that owns it in the saved scope (SPB-07D.2.1); with no or several owners it stays
    /// a field reference, which the domain validation rejects.
    /// </summary>
    internal static XmlIdentity SearchTarget(SearchPreferences search, Guid field, XmlBackupCatalog? catalog)
    {
        if (catalog is null || catalog.SemanticSchema.Fields.Any(item => item.Id == field)) return new(XmlItemKind.Field, field);
        var owners = Owners(search, field, catalog);
        return owners.Length == 1 ? XmlIdentity.LocalBinding(owners[0], field) : new(XmlItemKind.Field, field);
    }

    /// <summary>Profiles that bind the local field in a revision and whose feed is in the saved scope.</summary>
    internal static Guid[] Owners(SearchPreferences search, Guid field, XmlBackupCatalog catalog)
    {
        var feeds = search.All ? catalog.Feeds.Select(feed => feed.Id).ToHashSet() : search.Feeds.ToHashSet();
        var groups = search.Groups.ToHashSet();
        feeds.UnionWith(catalog.Feeds.Where(feed => feed.Groups.Any(groups.Contains)).Select(feed => feed.Id));
        return [.. catalog.MappingProfiles
            .Where(profile => feeds.Contains(profile.Feed) && profile.Revisions.Any(revision => revision.LocalFieldIds.Contains(field)))
            .Select(profile => profile.Id).Distinct()];
    }

    private sealed class Walk(Rewrite rewrite)
    {
        private Guid? Slot(string path, XmlItemKind kind, Guid id, bool required, XmlPreferenceNeutral neutral)
        {
            var result = rewrite(new(path, kind, id, required, required ? XmlPreferenceNeutral.None : neutral));
            if (result is null && required) throw new InvalidOperationException("XmlRestoreWorkspaceRequiredReset");
            return result;
        }

        internal Guid? Value(string path, XmlItemKind kind, Guid? id, bool required) =>
            id is Guid value ? Slot(path, kind, value, required, XmlPreferenceNeutral.Null) : null;

        private Guid Required(string path, XmlItemKind kind, Guid id) => Slot(path, kind, id, true, XmlPreferenceNeutral.None)!.Value;

        private Guid[] List(string path, XmlItemKind kind, Guid[] ids, bool required)
        {
            var result = new List<Guid>(ids.Length);
            for (int index = 0; index < ids.Length; index++)
                if (Slot($"{path}[{index}]", kind, ids[index], required, XmlPreferenceNeutral.Remove) is Guid id) result.Add(id);
            return [.. result];
        }

        private Guid[]? Optional(string path, XmlItemKind kind, Guid[]? ids, bool required) =>
            ids is null ? null : List(path, kind, ids, required);

        private FeedScope? Scope(string path, FeedScope? scope, bool required)
        {
            if (scope is null) return null;
            var feeds = Optional(path + ".feeds", XmlItemKind.Feed, scope.Feeds, required);
            var groups = Optional(path + ".groups", XmlItemKind.Group, scope.Groups, required);
            // All stays as saved: an emptied manual scope is still manual.
            return scope with { Feeds = feeds, Groups = groups };
        }

        private ComparisonPriceContext? Price(string path, ComparisonPriceContext? price, bool required)
        {
            if (price is null) return null;
            var currency = Value(path + ".currency", XmlItemKind.Field, price.Currency, required);
            var tax = Value(path + ".taxBasis", XmlItemKind.Field, price.TaxBasis, required);
            var quantity = Value(path + ".quantityBasis", XmlItemKind.Field, price.QuantityBasis, required);
            return price with { Currency = currency, TaxBasis = tax, QuantityBasis = quantity };
        }

        internal SearchPreferences? Search(SearchPreferences? search)
        {
            if (search is null) return null;
            var feeds = List("search.feeds", XmlItemKind.Feed, search.Feeds, false);
            var groups = List("search.groups", XmlItemKind.Group, search.Groups, false);
            var field = Value(SearchField, XmlItemKind.Field, search.Field, false);
            var columns = new List<string>(search.Columns.Length);
            for (int index = 0; index < search.Columns.Length; index++)
            {
                string column = search.Columns[index];
                if (!Guid.TryParseExact(column, "D", out Guid id)) columns.Add(column);
                else if (Slot($"search.columns[{index}]", XmlItemKind.Field, id, false, XmlPreferenceNeutral.Remove) is Guid mapped)
                    columns.Add(mapped.ToString("D"));
            }
            return search with { Feeds = feeds, Groups = groups, Field = field, Columns = [.. columns] };
        }

        internal XmlBackupLayout? Layout(XmlBackupLayout? layout)
        {
            if (layout is null) return null;
            var library = Value("layout.libraryFeed", XmlItemKind.Feed, layout.LibraryFeed, false);
            var working = Value("layout.workingFeed", XmlItemKind.Feed, layout.WorkingFeed, false);
            var analysis = Comparison("layout.analysis", layout.Analysis);
            var analytics = Analytics("layout.analytics", layout.Analytics);
            return layout with { LibraryFeed = library, WorkingFeed = working, Analysis = analysis, Analytics = analytics };
        }

        private ComparisonRequest? Comparison(string path, ComparisonRequest? comparison)
        {
            if (comparison is null) return null;
            var scope = Scope(path + ".scope", comparison.Scope, false);
            var reference = Value(path + ".reference", XmlItemKind.Feed, comparison.Reference, false);
            var identity = List(path + ".identity", XmlItemKind.Field, comparison.Identity, false);
            var fields = List(path + ".fields", XmlItemKind.Field, comparison.Fields, false);
            var price = Price(path + ".price", comparison.Price, false);
            return comparison with { Scope = scope!, Reference = reference, Identity = identity, Fields = fields, Price = price };
        }

        private XmlBackupAnalytics? Analytics(string path, XmlBackupAnalytics? analytics)
        {
            if (analytics is null) return null;
            var duplicates = Quality(path + ".duplicates", analytics.Duplicates);
            var quality = Quality(path + ".quality", analytics.Quality);
            var rules = Rules(path + ".rules", analytics.Rules);
            var structure = analytics.Structure is { } query ? query with { Scope = Scope(path + ".structure.scope", query.Scope, false) } : null;
            var assortment = History(path + ".assortment", analytics.Assortment);
            var pair = History(path + ".valuePair", analytics.ValuePair);
            var timeline = Timeline(path + ".timeline", analytics.Timeline);
            return analytics with
            {
                Duplicates = duplicates, Quality = quality, Rules = rules, Structure = structure,
                Assortment = assortment, ValuePair = pair, Timeline = timeline
            };
        }

        private QualityPreferences? Quality(string path, QualityPreferences? preferences)
        {
            if (preferences is null) return null;
            var scope = Scope(path + ".scope", preferences.Scope, false);
            var identity = List(path + ".identity", XmlItemKind.Field, preferences.Identity, false);
            var price = Price(path + ".price", preferences.Price, false);
            return preferences with { Scope = scope!, Identity = identity, Price = price };
        }

        // The kind of a rule fixes the number of its fields, so they are required; the price context is optional.
        private QualityConfiguration? Rules(string path, QualityConfiguration? configuration)
        {
            if (configuration is null) return null;
            var rules = new QualityRule[configuration.Rules.Length];
            for (int index = 0; index < rules.Length; index++)
            {
                var rule = configuration.Rules[index];
                string item = $"{path}.rules[{index}]";
                var fields = List(item + ".fields", XmlItemKind.Field, rule.Fields, true);
                var price = Price(item + ".price", rule.Price, false);
                var other = Price(item + ".otherPrice", rule.OtherPrice, false);
                rules[index] = rule with { Fields = fields, Price = price, OtherPrice = other };
            }
            return configuration with { Rules = rules };
        }

        private HistoryValueOptions? Values(string path, HistoryValueOptions? values)
        {
            if (values is null) return null;
            var fields = List(path + ".fields", XmlItemKind.Field, values.Fields, false);
            var price = Price(path + ".price", values.Price, false);
            return values with { Fields = fields, Price = price };
        }

        private HistoryIdentity Identity(string path, HistoryIdentity identity) =>
            identity with { Fields = List(path + ".fields", XmlItemKind.Field, identity.Fields, false) };

        private HistoryPreferences? History(string path, HistoryPreferences? history)
        {
            if (history is null) return null;
            var feed = Slot(path + ".feed", XmlItemKind.Feed, history.Feed, false, XmlPreferenceNeutral.Owner);
            var identity = Identity(path + ".identity", history.Identity);
            var values = Values(path + ".values", history.Values);
            return feed is Guid id ? history with { Feed = id, Identity = identity, Values = values } : null;
        }

        private HistoryTimelinePreferences? Timeline(string path, HistoryTimelinePreferences? timeline)
        {
            if (timeline is null) return null;
            var feeds = List(path + ".feeds", XmlItemKind.Feed, timeline.Feeds, false);
            var identity = Identity(path + ".identity", timeline.Identity);
            var values = Values(path + ".values", timeline.Values);
            return timeline with { Feeds = feeds, Identity = identity, Values = values! };
        }

        internal EnrichmentPreset Enrichment(EnrichmentPreset preset)
        {
            var scope = Scope("scope", preset.Scope, true);
            var reference = Value("reference", XmlItemKind.Feed, preset.Reference, true);
            var price = Price("price", preset.Price, true);
            var priority = List("priority", XmlItemKind.Feed, preset.Priority, true);
            var fields = new EnrichmentField[preset.Fields.Length];
            for (int index = 0; index < fields.Length; index++)
            {
                var field = preset.Fields[index];
                var target = Required($"fields[{index}].field", XmlItemKind.Field, field.Field);
                var order = Optional($"fields[{index}].priority", XmlItemKind.Feed, field.Priority, true);
                fields[index] = field with { Field = target, Priority = order };
            }
            var keys = new EnrichmentKey[preset.Keys.Length];
            for (int index = 0; index < keys.Length; index++)
                keys[index] = preset.Keys[index] with { Field = Required($"keys[{index}].field", XmlItemKind.Field, preset.Keys[index].Field) };
            return preset with { Scope = scope!, Reference = reference, Price = price, Priority = priority, Fields = fields, Keys = keys };
        }

        internal ExportProfile Export(ExportProfile profile)
        {
            var fields = new ExportField[profile.Fields.Length];
            for (int index = 0; index < fields.Length; index++)
            {
                var field = profile.Fields[index];
                fields[index] = Guid.TryParseExact(field.Id, "D", out Guid id)
                    ? field with { Id = Required($"fields[{index}].id", XmlItemKind.Field, id).ToString("D") }
                    : field;
            }
            return profile with { Fields = fields };
        }
    }
}

/// <summary>
/// Projection of the workspace (D3.5) against the result catalog of the merge (D3.3) or the replace (D3.4). It only
/// reads and follows the shared identity map:
/// <list type="bullet">
/// <item>Imported items (new, copied, taken over) get the identity and name of the map, and each of their references
/// the result of the map, including confirmed retargets. Local items in the result (equal, earlier copies, kept) are
/// the local objects with their own references; the incoming map never remaps them.</item>
/// <item>Optional references without a target in the result (<see cref="XmlRestoreAnalysis.OptionalReferences"/>)
/// get their neutral value and an <see cref="XmlPreferenceReset"/> each. A required reference without a target is a
/// conflict of the analysis, which blocks the projection.</item>
/// <item>A merge keeps the local libraries in their order and adds or takes over incoming items; a replace follows the
/// incoming order and the local items the user kept. An absent incoming workspace returns the local workspace with only
/// the resets, and a missing one stays missing. A library that both sides leave null stays null, a present empty one
/// stays empty.</item>
/// <item>Imported image profiles never carry a local approval of public HTTP: the candidate keeps
/// <c>RequiresPublicHttpApproval</c> and lists the profile in <see cref="XmlWorkspaceProjection.PublicHttpApprovals"/>.</item>
/// </list>
/// The workspace holds no typed file path: export profiles store no output and image naming templates are relative.
/// Typed paths of the XML component are the file and folder sources of the catalog (<see cref="XmlRestorePaths"/>).
/// </summary>
internal sealed class XmlRestoreWorkspace : IXmlWorkspaceProjection
{
    private const string Code = "XmlRestoreWorkspace";
    private const string Target = XmlIdentity.WorkspaceTarget;
    internal const int EnrichmentLimit = 64;
    internal const int ExportLimit = 64;
    internal const int ImageLimit = 32;

    public XmlWorkspaceProjection Project(XmlRestoreAnalysis analysis, XmlBackupWorkspace? local, XmlBackupWorkspace? incoming,
        XmlBackupCatalog? resultCatalog)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        // Workspace references depend on the decisions of both targets.
        if (analysis.Blocked) throw new InvalidOperationException(Code + "Blocked");
        if ((incoming is null) != analysis.IsAbsent(Target) || !Matches(analysis.Local, local) || !Matches(analysis.Incoming, incoming))
            throw new InvalidOperationException(Code + "Mismatch");
        return new Run(analysis, local, incoming, resultCatalog).Project();
    }

    /// <summary>
    /// The working feed of the local layout after the restore: the ID the result keeps with the feed's name in the
    /// result catalog. The stored name is never trusted; a feed outside the result is no working feed.
    /// </summary>
    internal static WorkingFeed? WorkingFeed(XmlBackupWorkspace? workspace, XmlBackupCatalog? catalog) =>
        workspace?.Layout?.WorkingFeed is Guid id && catalog?.Feeds.FirstOrDefault(feed => feed.Id == id) is { } feed
            ? new(id, feed.Name) : null;

    private static IEnumerable<XmlIdentity> Items(XmlRestoreGraph graph) =>
        graph.Nodes.Keys.Where(identity => identity.TargetId == Target);

    private static XmlRestoreGraph Graph(XmlBackupCatalog? catalog, XmlBackupWorkspace? workspace) => XmlRestoreGraph.Build(new(
        catalog is null ? new(XmlBackupState.absent) : new(XmlBackupState.present, catalog),
        workspace is null ? new(XmlBackupState.absent) : new(XmlBackupState.present, workspace)));

    // The analysed workspace items are those of the given part. Without its catalog a local binding of the search
    // field reads as a field, so slots are compared by GUID.
    private static bool Matches(XmlRestoreGraph graph, XmlBackupWorkspace? workspace)
    {
        var built = Graph(null, workspace);
        var expected = Items(graph).ToArray();
        return expected.SequenceEqual(Items(built)) && expected.All(identity =>
        {
            var a = graph.Nodes[identity];
            var b = built.Nodes[identity];
            return a.Name == b.Name && a.Content == b.Content && a.Slots.Select(slot => slot.Id).SequenceEqual(b.Slots.Select(slot => slot.Id));
        });
    }

    private sealed class Run(XmlRestoreAnalysis analysis, XmlBackupWorkspace? local, XmlBackupWorkspace? incoming, XmlBackupCatalog? catalog)
    {
        private readonly HashSet<XmlRestoreEdge> _resets = [.. analysis.OptionalReferences];
        private readonly List<XmlPreferenceReset> _applied = [];
        private readonly Dictionary<ConflictKey, RestoreConflict> _conflicts = [];
        private readonly List<XmlIdentity> _approvals = [];
        private XmlIdentity? _searchField;

        private static InvalidOperationException Inconsistent() => new(Code + "Inconsistent");

        internal XmlWorkspaceProjection Project()
        {
            var candidate = incoming is null ? local is null ? null : Keep(local) : Combine(incoming);
            if (candidate is not null)
            {
                candidate = Disambiguate(candidate);
                Limit(XmlItemKind.EnrichmentPreset, candidate.EnrichmentPresets?.Length, EnrichmentLimit, "obohacovacích předvoleb");
                Limit(XmlItemKind.ExportProfile, candidate.ExportProfiles?.Length, ExportLimit, "exportních profilů");
                Limit(XmlItemKind.ImageProfile, candidate.ImageProfiles?.Length, ImageLimit, "obrazových profilů");
            }
            var conflicts = _conflicts.Values.OrderBy(c => c.Key.Kind).ThenBy(c => c.Key.ItemId)
                .ThenBy(c => c.Key.RelatedId ?? Guid.Empty).ToImmutableArray();
            var after = Graph(catalog, candidate);
            if (conflicts.IsEmpty) Verify(candidate, after);
            return new(candidate, Changes(analysis.Local, after), conflicts, [.. _applied],
                [.. _approvals.Order(XmlRestoreGraph.Order)]);
        }

        // An absent incoming workspace: the local workspace with only the resets the catalog result requires.
        private XmlBackupWorkspace Keep(XmlBackupWorkspace workspace)
        {
            var settings = LocalSettings(workspace);
            return settings with
            {
                EnrichmentPresets = workspace.EnrichmentPresets?.Select(KeepEnrichment).ToArray(),
                ExportProfiles = workspace.ExportProfiles?.Select(KeepExport).ToArray(),
                ImageProfiles = workspace.ImageProfiles
            };
        }

        private XmlBackupWorkspace Combine(XmlBackupWorkspace incoming)
        {
            var entry = Find(XmlIdentity.Workspace);
            var settings = entry.Disposition switch
            {
                XmlDisposition.New or XmlDisposition.UseIncoming => ImportedSettings(incoming),
                XmlDisposition.Same or XmlDisposition.SameProjection or XmlDisposition.KeepLocal when local is not null => LocalSettings(local),
                // The workspace is one item: it is never copied, and nothing else can take its place.
                _ => throw Inconsistent()
            };
            var enrichment = Library(XmlItemKind.EnrichmentPreset, local?.EnrichmentPresets, incoming.EnrichmentPresets, preset => preset.Id,
                (preset, item) => XmlWorkspaceSlots.Enrichment(preset, Imported(new(XmlItemKind.EnrichmentPreset, preset.Id), item.Result))
                    with { Id = item.Result.Id, Name = item.Name ?? preset.Name },
                KeepEnrichment);
            var exports = Library(XmlItemKind.ExportProfile, local?.ExportProfiles, incoming.ExportProfiles, profile => profile.Id,
                (profile, item) => XmlWorkspaceSlots.Export(profile, Imported(new(XmlItemKind.ExportProfile, profile.Id), item.Result))
                    with { Id = item.Result.Id, Name = item.Name ?? profile.Name },
                KeepExport);
            var images = Library(XmlItemKind.ImageProfile, local?.ImageProfiles, incoming.ImageProfiles, profile => profile.Id,
                ImportImage, profile => profile);
            return settings with { EnrichmentPresets = enrichment, ExportProfiles = exports, ImageProfiles = images };
        }

        private XmlIdentityMapEntry Find(XmlIdentity identity)
        {
            var entry = analysis.Map.Find(identity) ?? throw Inconsistent();
            return entry.Disposition == XmlDisposition.Unresolved ? throw new InvalidOperationException(Code + "Blocked") : entry;
        }

        // Settings in the format the result needs: the second schema as soon as the result holds a layout or a library.
        private static XmlBackupWorkspace Format(XmlBackupWorkspace settings) => settings with
        {
            SchemaVersion = settings.Layout is not null || settings.EnrichmentPresets is not null || settings.ExportProfiles is not null ||
                settings.ImageProfiles is not null ? 2 : settings.SchemaVersion
        };

        private XmlBackupWorkspace LocalSettings(XmlBackupWorkspace workspace) =>
            XmlWorkspaceSlots.Settings(workspace, Local(XmlIdentity.Workspace));

        private XmlBackupWorkspace ImportedSettings(XmlBackupWorkspace workspace) =>
            XmlWorkspaceSlots.Settings(workspace, Imported(XmlIdentity.Workspace, XmlIdentity.Workspace));

        private EnrichmentPreset KeepEnrichment(EnrichmentPreset preset) =>
            XmlWorkspaceSlots.Enrichment(preset, Local(new(XmlItemKind.EnrichmentPreset, preset.Id)));

        private ExportProfile KeepExport(ExportProfile profile) =>
            XmlWorkspaceSlots.Export(profile, Local(new(XmlItemKind.ExportProfile, profile.Id)));

        // An imported image profile never carries the local approval of public HTTP; the approval is asked locally again.
        private XmlBackupImageProfile ImportImage(XmlBackupImageProfile profile, XmlIdentityMapEntry entry)
        {
            if (profile.RequiresPublicHttpApproval) _approvals.Add(entry.Result);
            var network = profile.Settings.Network;
            return profile with
            {
                Id = entry.Result.Id,
                Name = entry.Name ?? profile.Name,
                Settings = network is { AllowPublicHttp: true } ? profile.Settings with { Network = network with { AllowPublicHttp = false } } : profile.Settings
            };
        }

        // References of a local item: its own targets. Only resets apply.
        private XmlWorkspaceSlots.Rewrite Local(XmlIdentity item) =>
            Rewriter(item, analysis.Local.Nodes.GetValueOrDefault(item) ?? throw Inconsistent(), (slot, _) => slot);

        // References of an imported item: remapped by the map. A confirmed retarget redirects the required reference it
        // resolves; an optional reference to the same missing target resets, as the map lists it.
        private XmlWorkspaceSlots.Rewrite Imported(XmlIdentity from, XmlIdentity item) =>
            Rewriter(item, analysis.Incoming.Nodes.GetValueOrDefault(from) ?? throw Inconsistent(),
                (slot, required) => required ? analysis.Map.Resolve(from, slot) : analysis.Map.Resolve(slot));

        // The n-th visit is the n-th slot of the analysed node, which also names the target kind (a local binding of
        // the search field). A reference resets only where the analysis listed it; any other target must be in the result.
        private XmlWorkspaceSlots.Rewrite Rewriter(XmlIdentity item, XmlRestoreNode node, Func<XmlIdentity, bool, XmlIdentity> resolve)
        {
            int index = 0;
            return slot =>
            {
                if (index >= node.Slots.Length || node.Slots[index].Id != slot.Id) throw Inconsistent();
                var target = resolve(node.Slots[index++], slot.Required);
                if (item == XmlIdentity.Workspace && slot.Path == XmlWorkspaceSlots.SearchField) _searchField = target;
                if (!slot.Required && _resets.Contains(new(item, target, XmlReferenceKind.Preference, false)))
                {
                    _applied.Add(new(item, slot.Path, target, slot.Neutral));
                    return null;
                }
                return analysis.Result.Nodes.ContainsKey(target) ? target.Id : throw Inconsistent();
            };
        }

        // One library of the result. A merge keeps the local items in their order and adds new and copied items behind
        // them; a taken-over item keeps the local position. A replace follows the incoming order, with the local object
        // where the result keeps it (equal, earlier copy or kept by the user).
        private T[]? Library<T>(XmlItemKind kind, T[]? localItems, T[]? incomingItems, Func<T, Guid> id,
            Func<T, XmlIdentityMapEntry, T> import, Func<T, T> keep) where T : class
        {
            var order = new List<Guid>();
            var items = new Dictionary<Guid, T>();
            void Set(Guid key, T value)
            {
                if (items.TryAdd(key, value)) order.Add(key);
                else items[key] = value;
            }
            var locals = (localItems ?? []).ToDictionary(id);
            bool merge = analysis.Mode == RestoreMode.Merge;
            if (merge)
                foreach (var item in localItems ?? []) Set(id(item), keep(item));
            foreach (var item in incomingItems ?? [])
            {
                var entry = Find(new(kind, id(item)));
                switch (entry.Disposition)
                {
                    case XmlDisposition.New or XmlDisposition.Copy or XmlDisposition.UseIncoming:
                        Set(entry.Result.Id, import(item, entry));
                        break;
                    case XmlDisposition.Same or XmlDisposition.SameProjection or XmlDisposition.KeepLocal:
                        if (!locals.TryGetValue(entry.Result.Id, out var kept)) throw Inconsistent();
                        if (!merge) Set(entry.Result.Id, keep(kept));
                        break;
                }
            }
            bool none = merge ? localItems is null && incomingItems is null : incomingItems is null;
            return none && order.Count == 0 ? null : [.. order.Select(key => items[key])];
        }

        // Search stores no profile. After the restore its local field must still have one owner in the saved scope;
        // where copies make it ambiguous, the optional field resets like a reference without a target.
        private XmlBackupWorkspace Disambiguate(XmlBackupWorkspace candidate)
        {
            candidate = Format(candidate);
            if (candidate.Search is not { Field: Guid field } search ||
                (catalog?.SemanticSchema.Fields.Any(item => item.Id == field) ?? false) ||
                (catalog is not null && XmlWorkspaceSlots.Owners(search, field, catalog).Length == 1))
                return candidate;
            _applied.Add(new(XmlIdentity.Workspace, XmlWorkspaceSlots.SearchField, _searchField ?? new(XmlItemKind.Field, field),
                XmlPreferenceNeutral.Null));
            return candidate with { Search = search with { Field = null } };
        }

        private void Limit(XmlItemKind kind, int? count, int limit, string label)
        {
            if (count is not int value || value <= limit) return;
            var key = new ConflictKey(Target, XmlIdentityIds.Derive(kind, null, "library"), RestoreConflictKind.Reference);
            _conflicts.TryAdd(key, new(key, $"Výsledná knihovna {label} by překročila limit {limit} položek."));
        }

        // A candidate without conflicts passes the domain validation against the result catalog and holds exactly the
        // workspace items of the analysed result. Failing either is a defect, never a silent fix.
        private void Verify(XmlBackupWorkspace? candidate, XmlRestoreGraph after)
        {
            if (candidate is not null)
            {
                try
                {
                    XmlBackupValidation.Check(new(catalog is null ? new(XmlBackupState.absent) : new(XmlBackupState.present, catalog),
                        new(XmlBackupState.present, candidate)));
                }
                catch (Exception error) when (error is InvalidDataException or ArgumentException or InvalidOperationException or
                    KeyNotFoundException or FormatException or OverflowException or NullReferenceException)
                {
                    throw new InvalidDataException(Code + "InvalidCandidate");
                }
            }
            if (!Items(analysis.Result).SequenceEqual(Items(after))) throw Inconsistent();
        }

        // Changes against the local workspace, one per item in planning order.
        private static ImmutableArray<RestoreChange> Changes(XmlRestoreGraph before, XmlRestoreGraph after)
        {
            var changes = ImmutableArray.CreateBuilder<RestoreChange>();
            foreach (var identity in Items(before).Union(Items(after)).Order(XmlRestoreGraph.Order))
            {
                before.Nodes.TryGetValue(identity, out var original);
                after.Nodes.TryGetValue(identity, out var result);
                var kind = original is null ? RestoreChangeKind.Added
                    : result is null ? RestoreChangeKind.Removed
                    : XmlRestoreNode.Same(before, after, identity) ? RestoreChangeKind.Preserved : RestoreChangeKind.Changed;
                changes.Add(new(identity.ConflictId, kind, original?.Name, result?.Name));
            }
            return changes.ToImmutable();
        }
    }
}
