using RadimHub.ImageDownloading;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;
using static XmlRestoreFixture;
using ArchiveKind = RadimHub.XmlFeeds.ArchiveKind;
using Authentication = RadimHub.XmlFeeds.Authentication;
using ComparisonPriceContext = RadimHub.XmlFeeds.ComparisonPriceContext;
using ComparisonRequest = RadimHub.XmlFeeds.ComparisonRequest;
using EnrichmentField = RadimHub.XmlFeeds.EnrichmentField;
using EnrichmentKey = RadimHub.XmlFeeds.EnrichmentKey;
using EnrichmentPreset = RadimHub.XmlFeeds.EnrichmentPreset;
using ExportField = RadimHub.XmlFeeds.ExportField;
using ExportFormat = RadimHub.XmlFeeds.ExportFormat;
using ExportProfile = RadimHub.XmlFeeds.ExportProfile;
using FeedScope = RadimHub.XmlFeeds.FeedScope;
using HistoryIdentity = RadimHub.XmlFeeds.HistoryIdentity;
using HistoryValueOptions = RadimHub.XmlFeeds.HistoryValueOptions;
using MatchMode = RadimHub.XmlFeeds.MatchMode;
using QualityConfiguration = RadimHub.XmlFeeds.QualityConfiguration;
using QualityKind = RadimHub.XmlFeeds.QualityKind;
using QualityRule = RadimHub.XmlFeeds.QualityRule;
using SourceKind = RadimHub.XmlFeeds.SourceKind;
using StructureMonitorQuery = RadimHub.XmlFeeds.StructureMonitorQuery;

/// <summary>
/// SPB-07D.3.5: workspace projection and path remapping. The block implements <c>IXmlWorkspaceProjection</c> in <c>src/Modules/XmlFeedExplorer/XmlRestoreWorkspace.cs</c> and
/// registers its tests here, on the shared fixtures in <see cref="XmlRestoreFixture"/>.
/// </summary>
internal static class XmlRestoreWorkspaceTests
{
    private static readonly Guid GroupA = Id(70), GroupB = Id(71), PriceField = Id(11), OtherField = Id(13);
    private static readonly IXmlHistoryDependencies None = XmlHistoryDependencies.None;
    private static readonly XmlIdentity Workspace = XmlIdentity.Workspace;

    internal static void Register(Action<string, Action> run)
    {
        run("SPB-07D.3.5 workspace merge and replace follow the confirmed decisions", MergeAndReplace);
        run("SPB-07D.3.5 absent, null and present empty workspace parts stay distinct", AbsentAndEmpty);
        run("SPB-07D.3.5 references of every preset kind follow copied feeds, groups, fields and bindings", Remapping);
        run("SPB-07D.3.5 ID and name collisions of profiles follow the decisions", Collisions);
        run("SPB-07D.3.5 a repeated import of remapped presets changes nothing", RepeatedImport);
        run("SPB-07D.3.5 kept local presets keep their own references", LocalReferences);
        run("SPB-07D.3.5 required references are conflicts and every reset is listed", RequiredAndResets);
        run("SPB-07D.3.5 an emptied manual scope stays manual", ManualScope);
        run("SPB-07D.3.5 typed source paths are remapped and forbidden targets rejected", Paths);
        run("SPB-07D.3.5 the candidate passes domain validation against the result catalog", Validation);
    }

    private static void Assert(bool condition, string message = "XML restore workspace assertion failed")
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static string Failure(Action action)
    {
        try { action(); }
        catch (Exception error) when (error is InvalidOperationException or InvalidDataException or ArgumentException) { return error.Message; }
        throw new InvalidOperationException("The operation was expected to fail.");
    }

    private static RestoreResolution Choose(ConflictKey key, RestoreChoice choice, string? name = null, Guid? id = null) =>
        new(key, choice, name, id);

    private static string Describe(IEnumerable<RestoreConflict> conflicts) =>
        string.Join("; ", conflicts.Select(c => $"{c.Key} {c.Description}"));

    private static string Canonical(object? value) => XmlRestoreGraph.Canonical(value);

    private sealed record Restored(XmlRestoreAnalysis Analysis, XmlBackupCatalog? Catalog, XmlWorkspaceProjection Projection)
    {
        internal XmlBackupWorkspace Candidate => Projection.Candidate!;
    }

    // Analyses, projects the catalog by the mode and then the workspace against the result catalog. A candidate without
    // conflicts must pass the domain validation of the whole portable result.
    private static Restored Restore(XmlRestoreFixture local, XmlRestoreFixture incoming, RestoreMode mode, params RestoreResolution[] decisions)
    {
        var analysis = Analyze(local, incoming, mode, decisions);
        Assert(!analysis.Blocked, "Analysis conflicts: " + Describe(analysis.Conflicts));
        var localCatalog = local.Payload().Catalog.Data;
        var incomingCatalog = incoming.Payload().Catalog.Data;
        var catalog = mode == RestoreMode.Merge
            ? new XmlRestoreMerge().Merge(analysis, localCatalog, incomingCatalog, None)
            : new XmlRestoreReplace().Replace(analysis, localCatalog, incomingCatalog, None);
        Assert(catalog.Conflicts.IsEmpty, "Catalog conflicts: " + Describe(catalog.Conflicts));
        var projection = new XmlRestoreWorkspace().Project(analysis, local.Workspace, incoming.Workspace, catalog.Candidate);
        if (projection.Conflicts.IsEmpty && projection.Candidate is { } candidate)
            XmlBackupValidation.Check(new(catalog.Candidate is null ? new(XmlBackupState.absent) : new(XmlBackupState.present, catalog.Candidate),
                new(XmlBackupState.present, candidate)));
        return new(analysis, catalog.Candidate, projection);
    }

    private static RestoreChangeKind Change(XmlWorkspaceProjection projection, XmlIdentity identity) =>
        projection.Changes.Single(change => change.ItemId == identity.ConflictId).Kind;

    private static bool Unchanged(XmlWorkspaceProjection projection) =>
        projection.Changes.All(change => change.Kind == RestoreChangeKind.Preserved);

    private static string Resets(XmlWorkspaceProjection projection) =>
        string.Join("; ", projection.Resets.Select(reset => $"{reset.Item.Kind}:{reset.Preference}={reset.Target}:{reset.Neutral}"));

    private static string Text(XmlWorkspaceProjection projection) => string.Join("\n",
        Canonical(projection.Candidate), string.Join(";", projection.Changes), Describe(projection.Conflicts), Resets(projection),
        string.Join(";", projection.PublicHttpApprovals));

    /// <summary>The base catalog with a feed group and a second semantic field.</summary>
    private static XmlRestoreFixture Catalog()
    {
        var fixture = Base();
        fixture.Groups.Add(new(GroupA, "Skupina"));
        fixture.Fields.Add(Field(PriceField, "cena", "CZK"));
        return fixture;
    }

    private static XmlBackupLayout Layout(Guid? library = null, Guid? working = null, ComparisonRequest? analysis = null,
        XmlBackupAnalytics? analytics = null) => new(null, null, 25, library, analysis, analytics, LibraryUpdateScope.Selected, null, 0, false, working);

    // Settings that reference the feed, the group and the field from every kind of preference.
    private static XmlBackupWorkspace Settings(ExplorerSection section, Guid feed, Guid group, Guid field, Guid? searchField = null) =>
        new(2, section, group.ToString("D"),
            new SearchPreferences(MatchMode.Exact, false, [feed], [group], searchField, ["name", field.ToString("D")], false, 40),
            Layout(feed, feed,
                new ComparisonRequest(new FeedScope([feed], [group]), [field], [field], feed, Price: new ComparisonPriceContext(field)),
                new XmlBackupAnalytics(new QualityPreferences(new FeedScope([feed]), [field]), null,
                    new QualityConfiguration(1, [new QualityRule(Id(990), "Délka", QualityKind.MaxLength, [field], Length: 100)]),
                    new StructureMonitorQuery(new FeedScope([feed])),
                    new HistoryPreferences(feed, new HistoryIdentity([field])), null,
                    new HistoryTimelinePreferences([feed], new HistoryIdentity([field]), new HistoryValueOptions([field])))),
            null, null, null);

    private static EnrichmentPreset Enrichment(Guid id, string name, Guid feed, Guid field, Guid? group = null) =>
        new(id, name, new FeedScope([feed], group is Guid value ? [value] : null), [new EnrichmentKey(0, field)],
            [new EnrichmentField(field, Priority: [feed])], [feed], Reference: feed);

    private static ExportProfile Export(Guid id, string name, Guid field, ExportFormat format = ExportFormat.Xlsx) =>
        new(1, id, name, "enrichment", format, [new ExportField("identity", "Identita"), new ExportField(field.ToString("D"), "Pole")],
            Information: format == ExportFormat.Xlsx);

    private static XmlBackupImageProfile Image(Guid id, string name, bool publicHttp = false) =>
        new(1, id, name, new ImageDownloadSettings(Network: new DownloadNetworkOptions(AllowPublicHttp: publicHttp)), publicHttp);

    private static void MergeAndReplace()
    {
        var local = Catalog();
        local.Workspace = Settings(ExplorerSection.Overview, Feed, GroupA, PriceField, LocalField) with
        {
            EnrichmentPresets = [Enrichment(Id(800), "Obohacení", Feed, PriceField)],
            ExportProfiles = [Export(Id(850), "Export", PriceField)],
            ImageProfiles = [Image(Id(900), "Obrázky")]
        };
        var incoming = local.Copy();
        incoming.Workspace = local.Workspace with
        {
            Section = ExplorerSection.Search,
            EnrichmentPresets = [local.Workspace.EnrichmentPresets![0] with { IgnoreCase = true }, Enrichment(Id(801), "Druhé", Feed, PriceField)],
            ExportProfiles = []
        };
        XmlIdentity preset = Identity(XmlItemKind.EnrichmentPreset, Id(800)), second = Identity(XmlItemKind.EnrichmentPreset, Id(801)),
            export = Identity(XmlItemKind.ExportProfile, Id(850)), image = Identity(XmlItemKind.ImageProfile, Id(900));

        // A merge asks for the changed settings and the changed preset; the rest is equal or new.
        var conflicts = Analyze(local, incoming, RestoreMode.Merge).Conflicts.Select(conflict => conflict.Key).ToHashSet();
        Assert(conflicts.SetEquals([Key(Workspace, RestoreConflictKind.Identity), Key(preset, RestoreConflictKind.Identity)]), string.Join(";", conflicts));
        var merged = Restore(local, incoming, RestoreMode.Merge,
            Choose(Key(Workspace, RestoreConflictKind.Identity), RestoreChoice.UseIncoming),
            Choose(Key(preset, RestoreConflictKind.Identity), RestoreChoice.KeepLocal));
        var candidate = merged.Candidate;
        Assert(candidate.Section == ExplorerSection.Search && candidate.SchemaVersion == 2);
        Assert(Canonical(candidate.EnrichmentPresets) == Canonical(new[] { local.Workspace.EnrichmentPresets[0], incoming.Workspace.EnrichmentPresets[1] }));
        // A merge never removes: the local export stays although the incoming library is empty.
        Assert(Canonical(candidate.ExportProfiles) == Canonical(local.Workspace.ExportProfiles) && Canonical(candidate.ImageProfiles) == Canonical(local.Workspace.ImageProfiles));
        Assert(Change(merged.Projection, Workspace) == RestoreChangeKind.Changed && Change(merged.Projection, preset) == RestoreChangeKind.Preserved &&
            Change(merged.Projection, second) == RestoreChangeKind.Added && Change(merged.Projection, export) == RestoreChangeKind.Preserved &&
            Change(merged.Projection, image) == RestoreChangeKind.Preserved && merged.Projection.Resets.IsEmpty);

        // A replace takes over what differs, follows the incoming libraries and removes the local export.
        var replaced = Restore(local, incoming, RestoreMode.Replace);
        candidate = replaced.Candidate;
        Assert(candidate.Section == ExplorerSection.Search && Canonical(candidate.EnrichmentPresets) == Canonical(incoming.Workspace.EnrichmentPresets));
        Assert(candidate.ExportProfiles is { Length: 0 } && Canonical(candidate.ImageProfiles) == Canonical(local.Workspace.ImageProfiles));
        Assert(Change(replaced.Projection, Workspace) == RestoreChangeKind.Changed && Change(replaced.Projection, preset) == RestoreChangeKind.Changed &&
            Change(replaced.Projection, second) == RestoreChangeKind.Added && Change(replaced.Projection, export) == RestoreChangeKind.Removed);

        // A replace keeps the settings and the preset the user keeps, in the incoming order.
        var kept = Restore(local, incoming, RestoreMode.Replace,
            Choose(Key(Workspace, RestoreConflictKind.Identity), RestoreChoice.KeepLocal),
            Choose(Key(preset, RestoreConflictKind.Identity), RestoreChoice.KeepLocal));
        candidate = kept.Candidate;
        Assert(candidate.Section == ExplorerSection.Overview && Canonical(candidate with { EnrichmentPresets = null, ExportProfiles = null, ImageProfiles = null }) ==
            Canonical(local.Workspace with { EnrichmentPresets = null, ExportProfiles = null, ImageProfiles = null }));
        Assert(Canonical(candidate.EnrichmentPresets) == Canonical(new[] { local.Workspace.EnrichmentPresets[0], incoming.Workspace.EnrichmentPresets[1] }));
        Assert(Change(kept.Projection, Workspace) == RestoreChangeKind.Preserved && Change(kept.Projection, preset) == RestoreChangeKind.Preserved);
    }

    private static void AbsentAndEmpty()
    {
        var local = Catalog();
        local.Workspace = Settings(ExplorerSection.Overview, Feed, GroupA, PriceField) with
        {
            EnrichmentPresets = [Enrichment(Id(800), "Obohacení", Feed, PriceField)],
            ImageProfiles = [Image(Id(900), "Obrázky", publicHttp: true)]
        };
        var incoming = Catalog();

        // An absent incoming workspace keeps the local one unchanged in both modes, including the local approval.
        foreach (var mode in new[] { RestoreMode.Merge, RestoreMode.Replace })
        {
            var restored = Restore(local, incoming, mode);
            Assert(Canonical(restored.Candidate) == Canonical(local.Workspace) && Unchanged(restored.Projection) && restored.Projection.Resets.IsEmpty);
            Assert(restored.Candidate.ImageProfiles![0].Settings.Network!.AllowPublicHttp && restored.Projection.PublicHttpApprovals.IsEmpty);
        }

        // Absent on both sides: no workspace exists and none is created.
        var bare = Catalog();
        foreach (var mode in new[] { RestoreMode.Merge, RestoreMode.Replace })
        {
            var restored = Restore(bare, incoming, mode);
            Assert(restored.Projection.Candidate is null && restored.Projection.Changes.IsEmpty);
        }

        // A present workspace without a local one is added whole.
        var added = Restore(bare, local, RestoreMode.Merge);
        Assert(Canonical(added.Candidate) == Canonical(local.Workspace) && added.Projection.Changes.All(change => change.Kind == RestoreChangeKind.Added));

        // Replace: a null library leaves no library, a present empty one an empty library; both remove the local items.
        incoming.Workspace = NewWorkspace();
        var replaced = Restore(local, incoming, RestoreMode.Replace);
        Assert(replaced.Candidate.EnrichmentPresets is null && replaced.Candidate.ImageProfiles is { Length: 0 } && replaced.Candidate.Layout is null);
        Assert(Change(replaced.Projection, Identity(XmlItemKind.EnrichmentPreset, Id(800))) == RestoreChangeKind.Removed);
        incoming.Workspace = NewWorkspace() with { EnrichmentPresets = [] };
        Assert(Restore(local, incoming, RestoreMode.Replace).Candidate.EnrichmentPresets is { Length: 0 });

        // Merge: null stays null only where both sides are null; an empty library stays.
        var emptyLocal = Catalog();
        emptyLocal.Workspace = NewWorkspace() with { ExportProfiles = [] };
        incoming.Workspace = NewWorkspace() with { EnrichmentPresets = [] };
        var merged = Restore(emptyLocal, incoming, RestoreMode.Merge);
        Assert(merged.Candidate.ExportProfiles is { Length: 0 } && merged.Candidate.EnrichmentPresets is { Length: 0 } && merged.Candidate.ImageProfiles is { Length: 0 });
        incoming.Workspace = NewWorkspace() with { ImageProfiles = null };
        emptyLocal.Workspace = NewWorkspace() with { ImageProfiles = null };
        Assert(Restore(emptyLocal, incoming, RestoreMode.Merge).Candidate.ImageProfiles is null);

        // The schema version is the storage format: kept first-version settings move to the second with a library.
        var first = Catalog();
        first.Workspace = new(1, ExplorerSection.Overview, null, null, null, null, null, null);
        incoming.Workspace = NewWorkspace(null, "Modré");
        var upgraded = Restore(first, incoming, RestoreMode.Merge);
        Assert(upgraded.Candidate.SchemaVersion == 2 && upgraded.Candidate.ImageProfiles!.Single().Name == "Modré" &&
            Change(upgraded.Projection, Workspace) == RestoreChangeKind.Preserved);

        // An absent workspace whose references a replace of the catalog removes keeps everything else and lists each reset.
        var wide = Catalog();
        wide.Feeds.Add(NewFeed(OtherFeed, OtherSource, "Druhý feed"));
        wide.Workspace = NewWorkspace() with
        {
            Search = new(MatchMode.Exact, false, [OtherFeed, Feed], [], null, [], false, 40),
            Layout = Layout(library: OtherFeed, working: Feed)
        };
        var reset = Restore(wide, Catalog(), RestoreMode.Replace);
        Assert(reset.Candidate.Search!.Feeds.SequenceEqual([Feed]) && !reset.Candidate.Search.All && reset.Candidate.Layout!.LibraryFeed is null &&
            reset.Candidate.Layout.WorkingFeed == Feed && reset.Candidate.Section == ExplorerSection.Overview);
        Assert(Resets(reset.Projection) == $"Workspace:search.feeds[0]=Feed:{OtherFeed:D}:Remove; Workspace:layout.libraryFeed=Feed:{OtherFeed:D}:Null",
            Resets(reset.Projection));
        Assert(Change(reset.Projection, Workspace) == RestoreChangeKind.Changed &&
            reset.Analysis.OptionalReferences.Single() == new XmlRestoreEdge(Workspace, Identity(XmlItemKind.Feed, OtherFeed), XmlReferenceKind.Preference, false));
    }

    // Copies of a feed with its profile, of a feed group and of a semantic field, as confirmed by the user.
    private static (XmlRestoreFixture Incoming, RestoreResolution[] Decisions) Copies()
    {
        var incoming = Catalog();
        incoming.Feeds[0] = incoming.Feeds[0] with { Name = "Nový název" };
        incoming.Groups[0] = incoming.Groups[0] with { Name = "Jiná skupina" };
        incoming.Fields[1] = Field(PriceField, "cena", "EUR");
        incoming.Workspace = Settings(ExplorerSection.Search, Feed, GroupA, PriceField, LocalField) with
        {
            EnrichmentPresets = [Enrichment(Id(800), "Obohacení", Feed, PriceField, GroupA)],
            ExportProfiles = [Export(Id(850), "Export", PriceField)],
            ImageProfiles = [Image(Id(900), "Obrázky")]
        };
        XmlIdentity feed = Identity(XmlItemKind.Feed, Feed), source = Identity(XmlItemKind.Source, Source),
            profile = Identity(XmlItemKind.Profile, Profile), revision = Identity(XmlItemKind.Revision, Revision);
        return (incoming,
        [
            Choose(Key(feed, RestoreConflictKind.Identity), RestoreChoice.CopyIncoming, id: Id(60)),
            Choose(Key(source, RestoreConflictKind.Identity, feed), RestoreChoice.CopyIncoming, id: Id(61)),
            Choose(Key(profile, RestoreConflictKind.Identity, feed), RestoreChoice.CopyIncoming, id: Id(62)),
            Choose(Key(revision, RestoreConflictKind.Identity, profile), RestoreChoice.CopyIncoming, id: Id(63)),
            Choose(Key(Identity(XmlItemKind.Group, GroupA), RestoreConflictKind.Identity), RestoreChoice.CopyIncoming, id: Id(72)),
            Choose(Key(Identity(XmlItemKind.Field, PriceField), RestoreConflictKind.Identity), RestoreChoice.CopyIncoming, id: Id(12)),
            Choose(Key(Identity(XmlItemKind.Field, Id(12)), RestoreConflictKind.Name, Identity(XmlItemKind.Field, PriceField)),
                RestoreChoice.RenameIncoming, name: "cena_eur")
        ]);
    }

    private static void Remapping()
    {
        var (incoming, decisions) = Copies();
        Guid feed = Id(60), group = Id(72), field = Id(12);
        foreach (var mode in new[] { RestoreMode.Merge, RestoreMode.Replace })
        {
            var restored = Restore(Catalog(), incoming, mode, decisions);
            var candidate = restored.Candidate;
            Assert(restored.Projection.Resets.IsEmpty && restored.Projection.Conflicts.IsEmpty && restored.Projection.PublicHttpApprovals.IsEmpty);
            // Group, search scope, semantic field and the local binding, whose owner is now the copied profile.
            Assert(candidate.Group == group.ToString("D") && candidate.Search!.Feeds.SequenceEqual([feed]) && candidate.Search.Groups.SequenceEqual([group]));
            Assert(candidate.Search!.Field == LocalField && candidate.Search.Columns.SequenceEqual(["name", field.ToString("D")]));
            Assert(restored.Analysis.Result.From(Workspace).Any(edge => edge.To == XmlIdentity.LocalBinding(Id(62), LocalField)));
            var layout = candidate.Layout!;
            Assert(layout.LibraryFeed == feed && layout.WorkingFeed == feed);
            var comparison = layout.Analysis!;
            Assert(comparison.Scope.Feeds!.SequenceEqual([feed]) && comparison.Scope.Groups!.SequenceEqual([group]) && comparison.Reference == feed &&
                comparison.Identity.SequenceEqual([field]) && comparison.Fields.SequenceEqual([field]) && comparison.Price!.Currency == field);
            var analytics = layout.Analytics!;
            Assert(analytics.Duplicates!.Scope.Feeds!.SequenceEqual([feed]) && analytics.Duplicates.Identity.SequenceEqual([field]));
            Assert(analytics.Rules!.Rules.Single().Fields.SequenceEqual([field]) && analytics.Structure!.Scope!.Feeds!.SequenceEqual([feed]));
            Assert(analytics.Assortment!.Feed == feed && analytics.Assortment.Identity.Fields.SequenceEqual([field]));
            Assert(analytics.Timeline!.Feeds.SequenceEqual([feed]) && analytics.Timeline.Identity.Fields.SequenceEqual([field]) &&
                analytics.Timeline.Values.Fields.SequenceEqual([field]));
            // Every preset kind: enrichment scope, reference, priorities, fields and keys; export columns; image unchanged.
            var preset = candidate.EnrichmentPresets!.Single();
            Assert(preset.Scope.Feeds!.SequenceEqual([feed]) && preset.Scope.Groups!.SequenceEqual([group]) && preset.Reference == feed &&
                preset.Priority.SequenceEqual([feed]) && preset.Fields.Single().Field == field && preset.Fields[0].Priority!.SequenceEqual([feed]) &&
                preset.Keys.Single().Field == field);
            Assert(candidate.ExportProfiles!.Single().Fields.Select(column => column.Id).SequenceEqual(["identity", field.ToString("D")]));
            Assert(Canonical(candidate.ImageProfiles) == Canonical(incoming.Workspace!.ImageProfiles));
            // The working feed takes its name from the result catalog.
            Assert(XmlRestoreWorkspace.WorkingFeed(candidate, restored.Catalog) == new WorkingFeed(feed, "Nový název"));
            Assert(XmlRestoreWorkspace.WorkingFeed(candidate with { Layout = layout with { WorkingFeed = Id(99) } }, restored.Catalog) is null);
        }
    }

    // Presets and profiles that collide with local ones by ID or by name.
    private static (XmlRestoreFixture Local, XmlRestoreFixture Incoming, RestoreResolution[] Decisions) Profiles()
    {
        var local = Catalog();
        local.Workspace = NewWorkspace() with
        {
            EnrichmentPresets = [Enrichment(Id(800), "Obohacení", Feed, PriceField)],
            ExportProfiles = [Export(Id(850), "Export", PriceField)],
            ImageProfiles = [Image(Id(900), "Žluté")]
        };
        var incoming = local.Copy();
        incoming.Workspace = local.Workspace with
        {
            EnrichmentPresets = [Enrichment(Id(800), "Obohacení", Feed, PriceField) with { IgnoreCase = true }],
            // Export names are unique per source and format: the CSV profile does not collide.
            ExportProfiles = [Export(Id(851), "EXPORT", NameField), Export(Id(852), "Export", PriceField, ExportFormat.Csv)],
            ImageProfiles = [Image(Id(901), "žluté")]
        };
        XmlIdentity preset = Identity(XmlItemKind.EnrichmentPreset, Id(800)), copy = Identity(XmlItemKind.EnrichmentPreset, Id(810));
        return (local, incoming,
        [
            Choose(Key(preset, RestoreConflictKind.Identity), RestoreChoice.CopyIncoming, id: Id(810)),
            Choose(Key(copy, RestoreConflictKind.Name, preset), RestoreChoice.RenameIncoming, name: "Obohacení 2"),
            Choose(Key(Identity(XmlItemKind.ExportProfile, Id(851)), RestoreConflictKind.Name, Identity(XmlItemKind.ExportProfile, Id(850))),
                RestoreChoice.RenameIncoming, name: "Export 2"),
            Choose(Key(Identity(XmlItemKind.ImageProfile, Id(901)), RestoreConflictKind.Name, Identity(XmlItemKind.ImageProfile, Id(900))),
                RestoreChoice.KeepLocal)
        ]);
    }

    private static void Collisions()
    {
        var (local, incoming, decisions) = Profiles();
        var keys = Analyze(local, incoming, RestoreMode.Merge).Conflicts.Select(conflict => conflict.Key).ToHashSet();
        Assert(keys.SetEquals(
        [
            Key(Identity(XmlItemKind.EnrichmentPreset, Id(800)), RestoreConflictKind.Identity),
            Key(Identity(XmlItemKind.ExportProfile, Id(851)), RestoreConflictKind.Name, Identity(XmlItemKind.ExportProfile, Id(850))),
            Key(Identity(XmlItemKind.ImageProfile, Id(901)), RestoreConflictKind.Name, Identity(XmlItemKind.ImageProfile, Id(900)))
        ]), string.Join(";", keys));
        // A copy under a new ID still collides by name until the user renames it.
        Assert(Analyze(local, incoming, RestoreMode.Merge, decisions[0]).Conflicts.Any(conflict =>
            conflict.Key == Key(Identity(XmlItemKind.EnrichmentPreset, Id(810)), RestoreConflictKind.Name, Identity(XmlItemKind.EnrichmentPreset, Id(800)))));

        var merged = Restore(local, incoming, RestoreMode.Merge, decisions);
        var candidate = merged.Candidate;
        Assert(candidate.EnrichmentPresets!.Select(preset => (preset.Id, preset.Name, preset.IgnoreCase))
            .SequenceEqual([(Id(800), "Obohacení", false), (Id(810), "Obohacení 2", true)]));
        Assert(candidate.ExportProfiles!.Select(profile => (profile.Id, profile.Name)).SequenceEqual([(Id(850), "Export"), (Id(851), "Export 2"), (Id(852), "Export")]));
        Assert(candidate.ImageProfiles!.Select(profile => profile.Id).SequenceEqual([Id(900)]));

        // The workspace settings are one item: they can be kept or taken over, never copied.
        var other = local.Copy();
        other.Workspace = local.Workspace! with { Section = ExplorerSection.Search };
        var copied = Analyze(local, other, RestoreMode.Merge, Choose(Key(Workspace, RestoreConflictKind.Identity), RestoreChoice.CopyIncoming, id: Id(999)));
        Assert(copied.Conflicts.Single().Key == Key(Workspace, RestoreConflictKind.Identity) &&
            copied.Map.Find(Workspace)!.Disposition == XmlDisposition.Unresolved);
    }

    private static void RepeatedImport()
    {
        // Remapped references: the merged settings and presets hold the copies, which the next import finds again.
        var (incoming, decisions) = Copies();
        foreach (var mode in new[] { RestoreMode.Merge, RestoreMode.Replace })
        {
            var first = Restore(Catalog(), incoming, mode, decisions);
            var applied = From(first.Catalog!);
            applied.Workspace = first.Candidate;
            var again = Restore(applied, incoming, mode, decisions);
            Assert(Unchanged(again.Projection) && again.Projection.Resets.IsEmpty && Canonical(again.Candidate) == Canonical(first.Candidate), mode.ToString());
            Assert(!again.Analysis.Map.Entries.Any(entry => entry.Incoming.TargetId == XmlIdentity.WorkspaceTarget &&
                entry.Disposition is XmlDisposition.New or XmlDisposition.Copy or XmlDisposition.UseIncoming));
        }

        // Copied and renamed profiles: the earlier copy and the earlier rename are the result; nothing is added again.
        var (local, collided, renames) = Profiles();
        foreach (var mode in new[] { RestoreMode.Merge, RestoreMode.Replace })
        {
            var first = Restore(local, collided, mode, renames);
            var applied = From(first.Catalog!);
            applied.Workspace = first.Candidate;
            var again = Restore(applied, collided, mode, renames);
            Assert(Unchanged(again.Projection) && Canonical(again.Candidate) == Canonical(first.Candidate), mode.ToString());
            Assert(again.Analysis.Map.Find(Identity(XmlItemKind.EnrichmentPreset, Id(800)))!.Result == Identity(XmlItemKind.EnrichmentPreset, Id(810)));
            Assert(again.Analysis.Map.Find(Identity(XmlItemKind.ExportProfile, Id(851)))!.Disposition == XmlDisposition.Same);
            // Without the rename decision the profile renamed by the merge is a changed item again.
            if (mode == RestoreMode.Merge)
                Assert(Analyze(applied, collided, RestoreMode.Merge, [.. renames.Where(decision => decision.Choice != RestoreChoice.RenameIncoming)]).Conflicts
                    .Any(conflict => conflict.Key == Key(Identity(XmlItemKind.ExportProfile, Id(851)), RestoreConflictKind.Identity)));
        }
    }

    private static void LocalReferences()
    {
        var (incoming, decisions) = Copies();
        var local = Catalog();
        local.Workspace = Settings(ExplorerSection.Overview, Feed, GroupA, PriceField) with
        {
            EnrichmentPresets = [Enrichment(Id(800), "Obohacení", Feed, PriceField, GroupA) with { IgnoreCase = true }]
        };
        incoming.Workspace = incoming.Workspace! with { EnrichmentPresets = [.. incoming.Workspace.EnrichmentPresets!, Enrichment(Id(801), "Druhé", Feed, PriceField)] };
        RestoreResolution[] keep =
        [
            .. decisions,
            Choose(Key(Workspace, RestoreConflictKind.Identity), RestoreChoice.KeepLocal),
            Choose(Key(Identity(XmlItemKind.EnrichmentPreset, Id(800)), RestoreConflictKind.Identity), RestoreChoice.KeepLocal)
        ];

        // A merge keeps the local settings and preset with their own targets; only the imported preset follows the copies.
        var merged = Restore(local, incoming, RestoreMode.Merge, keep);
        var candidate = merged.Candidate;
        Assert(Canonical(candidate with { EnrichmentPresets = null, ExportProfiles = null, ImageProfiles = null }) ==
            Canonical(local.Workspace with { EnrichmentPresets = null }));
        Assert(Canonical(candidate.EnrichmentPresets![0]) == Canonical(local.Workspace.EnrichmentPresets![0]) && merged.Projection.Resets.IsEmpty);
        var imported = candidate.EnrichmentPresets[1];
        Assert(imported.Id == Id(801) && imported.Reference == Id(60) && imported.Keys.Single().Field == Id(12));

        // A replace removes the originals: kept settings reset their optional references, and a kept preset that requires
        // a removed original is a conflict, never remapped to the copy.
        var analysis = Analyze(local, incoming, RestoreMode.Replace, keep);
        var preset = Identity(XmlItemKind.EnrichmentPreset, Id(800));
        Assert(analysis.Conflicts.Any(conflict => conflict.Key == Key(preset, RestoreConflictKind.Reference, Identity(XmlItemKind.Feed, Feed))) &&
            analysis.ConflictsOf(XmlIdentity.CatalogTarget).IsEmpty, Describe(analysis.Conflicts));
        Assert(Failure(() => new XmlRestoreWorkspace().Project(analysis, local.Workspace, incoming.Workspace, null)) == "XmlRestoreWorkspaceBlocked");
        // Kept settings on the shared field: only the feed and group references lose their targets.
        local.Workspace = Settings(ExplorerSection.Overview, Feed, GroupA, NameField);
        var replaced = Restore(local, incoming, RestoreMode.Replace, [.. keep.Where(decision => decision.Key.ItemId != Id(800))]);
        candidate = replaced.Candidate;
        Assert(candidate.Group is null && candidate.Search!.Feeds.Length == 0 && candidate.Search.Groups.Length == 0 && candidate.Search.Field is null);
        Assert(candidate.Search!.Columns.SequenceEqual(["name", NameField.ToString("D")]) && candidate.Layout!.LibraryFeed is null &&
            candidate.Layout.WorkingFeed is null && candidate.Layout.Analytics!.Assortment is null && candidate.Section == ExplorerSection.Overview);
        Assert(candidate.Layout!.Analytics!.Rules!.Rules.Single().Fields.SequenceEqual([NameField]) &&
            candidate.Layout.Analysis!.Identity.SequenceEqual([NameField]) && candidate.Layout.Analysis.Reference is null);
        Assert(replaced.Projection.Resets.All(reset => reset.Item == Workspace && reset.Target.Id is var id && (id == Feed || id == GroupA)) &&
            replaced.Projection.Resets.Any(reset => reset.Preference == "layout.analytics.assortment.feed" && reset.Neutral == XmlPreferenceNeutral.Owner));
        Assert(candidate.EnrichmentPresets!.Select(preset => preset.Id).SequenceEqual([Id(800), Id(801)]) &&
            candidate.EnrichmentPresets![0].Reference == Id(60));
    }

    private static void RequiredAndResets()
    {
        // A new incoming field takes the key of a local field; keeping the local field leaves it out of the result.
        var local = Catalog();
        var incoming = Catalog();
        incoming.Fields.Add(Field(OtherField, "nazev") with { Order = 1 });
        incoming.Fields[0] = incoming.Fields[0] with { Key = "nazev_puvodni" };
        incoming.Workspace = NewWorkspace() with
        {
            Search = new(MatchMode.Exact, false, [Feed], [], OtherField, ["name", OtherField.ToString("D")], false, 40),
            Layout = Layout(analysis: new ComparisonRequest(new FeedScope([Feed]), [OtherField, NameField], [NameField], Price: new(OtherField)),
                analytics: new XmlBackupAnalytics(null, null,
                    new QualityConfiguration(1, [new QualityRule(Id(990), "Délka", QualityKind.MaxLength, [OtherField], Length: 100)]),
                    null, null, null, null)),
            EnrichmentPresets = [Enrichment(Id(800), "Obohacení", Feed, OtherField)]
        };
        var field = Identity(XmlItemKind.Field, OtherField);
        var nameField = Identity(XmlItemKind.Field, NameField);
        var preset = Identity(XmlItemKind.EnrichmentPreset, Id(800));
        RestoreResolution[] exclude =
        [
            Choose(Key(nameField, RestoreConflictKind.Identity), RestoreChoice.KeepLocal),
            Choose(Key(field, RestoreConflictKind.Name, nameField), RestoreChoice.KeepLocal)
        ];
        // The rule field and the preset require the excluded field; the optional references reset.
        var analysis = Analyze(local, incoming, RestoreMode.Merge, exclude);
        Assert(analysis.Conflicts.Select(conflict => conflict.Key).ToHashSet().SetEquals(
            [Key(Workspace, RestoreConflictKind.Reference, field), Key(preset, RestoreConflictKind.Reference, field)]), Describe(analysis.Conflicts));

        // Confirmed retargets of the required references resolve them; each optional reference resets on its own.
        RestoreResolution[] retarget =
        [
            .. exclude,
            Choose(Key(Workspace, RestoreConflictKind.Reference, field), RestoreChoice.RetargetReference, id: NameField),
            Choose(Key(preset, RestoreConflictKind.Reference, field), RestoreChoice.RetargetReference, id: NameField)
        ];
        var restored = Restore(local, incoming, RestoreMode.Merge, retarget);
        var candidate = restored.Candidate;
        Assert(candidate.Layout!.Analytics!.Rules!.Rules.Single().Fields.SequenceEqual([NameField]));
        Assert(candidate.EnrichmentPresets!.Single() is { } kept && kept.Keys.Single().Field == NameField && kept.Fields.Single().Field == NameField);
        Assert(candidate.Search!.Field is null && candidate.Search.Columns.SequenceEqual(["name"]) &&
            candidate.Layout.Analysis!.Identity.SequenceEqual([NameField]) && candidate.Layout.Analysis.Price!.Currency is null);
        string target = $"Field:{OtherField:D}";
        Assert(Resets(restored.Projection) == $"Workspace:search.field={target}:Null; Workspace:search.columns[1]={target}:Remove; " +
            $"Workspace:layout.analysis.identity[0]={target}:Remove; Workspace:layout.analysis.price.currency={target}:Null", Resets(restored.Projection));
        // The map binds the reset edge and the retargets, so the confirmation covers them.
        Assert(restored.Analysis.OptionalReferences.Single() == new XmlRestoreEdge(Workspace, field, XmlReferenceKind.Preference, false));
        Assert(restored.Analysis.Map.Retargets.Count(item => item.Target == nameField) == 2);
        string encoded = System.Text.Encoding.UTF8.GetString([.. restored.Analysis.Map.Encode()]);
        Assert(encoded.Contains("\"resets\":[{", StringComparison.Ordinal) && encoded.Contains(OtherField.ToString("D"), StringComparison.Ordinal));
        Assert(Change(restored.Projection, Workspace) == RestoreChangeKind.Added && Change(restored.Projection, preset) == RestoreChangeKind.Added);
    }

    private static void ManualScope()
    {
        var local = Catalog();
        local.Feeds.Add(NewFeed(OtherFeed, OtherSource, "Druhý feed"));
        local.Groups.Add(new(GroupB, "Skupina B"));
        local.Workspace = NewWorkspace() with
        {
            Search = new(MatchMode.Words, false, [OtherFeed], [GroupB], null, [], false, 40),
            Layout = Layout(analysis: new ComparisonRequest(new FeedScope([OtherFeed], null), [NameField], [NameField]),
                analytics: new XmlBackupAnalytics(null, null, null, new StructureMonitorQuery(new FeedScope([], [GroupB], All: false)), null, null, null))
        };
        var incoming = Catalog();
        incoming.Workspace = NewWorkspace() with { Section = ExplorerSection.Search };
        var restored = Restore(local, incoming, RestoreMode.Replace, Choose(Key(Workspace, RestoreConflictKind.Identity), RestoreChoice.KeepLocal));
        var candidate = restored.Candidate;
        // The emptied manual scopes stay manual and empty; a missing list stays missing.
        Assert(candidate.Search is { All: false, Feeds.Length: 0, Groups.Length: 0, Match: MatchMode.Words });
        Assert(candidate.Layout!.Analysis!.Scope is { All: false, Feeds.Length: 0, Groups: null });
        Assert(candidate.Layout.Analytics!.Structure!.Scope is { All: false, Feeds.Length: 0, Groups.Length: 0 });
        Assert(restored.Projection.Resets.Length == 4 && restored.Projection.Resets.All(reset => reset.Neutral == XmlPreferenceNeutral.Remove));

        // A scope of all feeds stays all feeds.
        local.Workspace = local.Workspace with { Search = local.Workspace.Search! with { All = true, Feeds = [], Groups = [] }, Layout = null };
        var all = Restore(local, incoming, RestoreMode.Replace, Choose(Key(Workspace, RestoreConflictKind.Identity), RestoreChoice.KeepLocal));
        Assert(all.Candidate.Search is { All: true, Feeds.Length: 0 } && all.Projection.Resets.IsEmpty);
    }

    private static XmlBackupSource FileSource(Guid id, string location, SourceKind kind = SourceKind.File, string pattern = "feed.xml") =>
        new(id, kind, location, ArchiveKind.None, null, pattern, false, Authentication.None, false);

    private static void Paths()
    {
        var hub = new WindowsAbsolutePath(@"E:\Hub");
        var rules = new PathRemapper([new PathRule(new(@"C:\Synthetic"), new(@"E:\Data")), new PathRule(new(@"C:\A"), new(@"E:\Same")),
            new PathRule(new(@"C:\B"), new(@"E:\Same")), new PathRule(new(@"C:\Private"), new(@"E:\Hub\Modules"))]);
        var incoming = Catalog();
        incoming.Feeds.Add(new(OtherFeed, "Druhý feed", null, true, false, null, [],
        [
            FileSource(OtherSource, @"C:\A\feed.xml"), FileSource(Id(24), @"C:\B\feed.xml"),
            new(Id(25), SourceKind.Http, "https://example.invalid/Synthetic/feed.zip", ArchiveKind.Zip, "Synthetic/entry.xml", "feed.xml", false, Authentication.None, false),
            FileSource(Id(26), @"C:\Private\feed.xml"), FileSource(Id(27), @"\\offline-host\share\feed.xml", SourceKind.Folder, "*.xml")
        ]));

        var remapped = XmlRestorePaths.Remap(incoming.Payload(), null, rules, [hub], []);
        var feeds = remapped.Incoming.Catalog.Data!.Feeds;
        Assert(feeds[0].Sources.Single().Location == @"E:\Data\feed.xml");
        var other = feeds[1].Sources;
        // URLs, archive entries and masks stay; an unmapped UNC folder keeps its exact text and nothing is contacted.
        Assert(other[2].Location == "https://example.invalid/Synthetic/feed.zip" && other[2].Entry == "Synthetic/entry.xml" &&
            other[4].Location == @"\\offline-host\share\feed.xml" && other[4].Pattern == "*.xml");
        Assert(remapped.Changes.Select(change => (change.Source.Id, change.After, change.Individual)).SequenceEqual(
            [(Source, @"E:\Data\feed.xml", false), (OtherSource, @"E:\Same\feed.xml", false), (Id(24), @"E:\Same\feed.xml", false),
             (Id(26), @"E:\Hub\Modules\feed.xml", false)]));
        // Two sources of one feed reading one file and a target inside the local store of RadimHub are path conflicts.
        Assert(remapped.Conflicts.Select(conflict => conflict.Key).SequenceEqual(
            [new ConflictKey(XmlIdentity.CatalogTarget, Id(24), RestoreConflictKind.Path), new ConflictKey(XmlIdentity.CatalogTarget, Id(26), RestoreConflictKind.Path)]),
            Describe(remapped.Conflicts));

        // A confirmed path for one source takes precedence over the rules and is checked again.
        RestoreResolution[] chosen =
        [
            new(new(XmlIdentity.CatalogTarget, Id(24), RestoreConflictKind.Path), RestoreChoice.RemapItemPath, Path: new(@"E:\Other\feed.xml")),
            new(new(XmlIdentity.CatalogTarget, Id(26), RestoreConflictKind.Path), RestoreChoice.RemapItemPath, Path: new(@"e:\hub\feed.xml"))
        ];
        var individual = XmlRestorePaths.Remap(incoming.Payload(), null, rules, [hub], chosen);
        Assert(individual.Changes.Single(change => change.Source.Id == Id(24)) is { After: @"E:\Other\feed.xml", Individual: true });
        Assert(individual.Conflicts.Single().Key.ItemId == Id(26), Describe(individual.Conflicts));
        chosen[1] = chosen[1] with { Path = new(@"E:\Feeds\private.xml") };
        Assert(XmlRestorePaths.Remap(incoming.Payload(), null, rules, [hub], chosen).Conflicts.IsEmpty);

        // A remapping onto a local source the merge keeps under the same feed collides too.
        var local = Catalog();
        local.Feeds[0] = local.Feeds[0] with { Sources = [FileSource(Id(28), @"E:\Data\feed.xml")] };
        Assert(XmlRestorePaths.Remap(Catalog().Payload(), local.Payload().Catalog.Data, rules, [hub], []).Conflicts.Single().Key.ItemId == Source);

        // Items are compared after remapping: the remapped source equals the local one and keeps its local state.
        local = Catalog();
        local.Feeds[0] = local.Feeds[0] with { Sources = [FileSource(Source, @"E:\Data\feed.xml")] };
        var plain = Catalog();
        Assert(Analyze(local, plain).Conflicts.Any(conflict => conflict.Key.ItemId == Source));
        var mapped = XmlRestorePaths.Remap(plain.Payload(), local.Payload().Catalog.Data, rules, [hub], []);
        var analysis = XmlRestoreAnalyzer.Analyze(new(local.Payload(), mapped.Incoming, RestoreMode.Merge, []));
        Assert(!analysis.Blocked && analysis.Map.Find(Identity(XmlItemKind.Source, Source))!.Disposition == XmlDisposition.Same);
        // Without rules the payload stays the same object.
        var payload = plain.Payload();
        var unchanged = XmlRestorePaths.Remap(payload, null, new PathRemapper([]), [hub], []);
        Assert(ReferenceEquals(unchanged.Incoming, payload) && unchanged.Changes.IsEmpty && unchanged.Conflicts.IsEmpty);

        // Typed paths reject traversal, devices, alternate streams and relative paths before any rule applies.
        foreach (string invalid in new[] { @"E:\Data\..\Hub", @"\\.\COM1", @"\\?\E:\Data", @"E:\Data\CON", @"E:\Data\feed.xml:stream", @"Data\feed.xml" })
            Assert(Failure(() => _ = new WindowsAbsolutePath(invalid)).Length > 0, invalid);
        var traversal = Catalog();
        traversal.Feeds[0] = traversal.Feeds[0] with { Sources = [FileSource(Source, @"C:\Synthetic\..\Windows\feed.xml")] };
        Assert(Failure(() => XmlBackupValidation.Check(traversal.Payload())).Length > 0);
    }

    private static void Validation()
    {
        // Copies make a local search field ambiguous in a scope of all feeds: the optional field resets.
        var (incoming, decisions) = Copies();
        var local = Catalog();
        local.Workspace = NewWorkspace() with { Search = new(MatchMode.Exact, true, [], [], LocalField, [], false, 40) };
        incoming.Workspace = null;
        var restored = Restore(local, incoming, RestoreMode.Merge, decisions);
        Assert(restored.Candidate.Search!.Field is null && restored.Candidate.Search.All);
        Assert(Resets(restored.Projection) == $"Workspace:search.field={XmlIdentity.LocalBinding(Profile, LocalField)}:Null", Resets(restored.Projection));
        // Without the copy the field keeps its one owner.
        Assert(Restore(local, Catalog(), RestoreMode.Merge).Candidate.Search!.Field == LocalField);

        // The projection runs only for the analysis it was given and without conflicts.
        var analysis = Analyze(local, Catalog(), RestoreMode.Merge);
        var projection = new XmlRestoreWorkspace();
        Assert(Failure(() => projection.Project(analysis, NewWorkspace(), null, CatalogOf(local))) == "XmlRestoreWorkspaceMismatch");
        Assert(Failure(() => projection.Project(analysis, local.Workspace, NewWorkspace(), CatalogOf(local))) == "XmlRestoreWorkspaceMismatch");
        var other = Catalog();
        other.Workspace = NewWorkspace() with { Section = ExplorerSection.Search };
        Assert(Failure(() => projection.Project(Analyze(local, other, RestoreMode.Merge), local.Workspace, other.Workspace, CatalogOf(local))) ==
            "XmlRestoreWorkspaceBlocked");
        // A result catalog that lacks the referenced items fails the domain validation, which is a defect.
        var referenced = Catalog();
        referenced.Workspace = NewWorkspace() with { Layout = Layout(library: Feed) };
        Assert(Failure(() => projection.Project(Analyze(referenced, Catalog(), RestoreMode.Merge), referenced.Workspace, null, null)) ==
            "XmlRestoreWorkspaceInvalidCandidate");

        // Library limits of the result.
        var many = Catalog();
        many.Workspace = NewWorkspace() with { ImageProfiles = [.. Enumerable.Range(0, 20).Select(index => Image(Id(1000 + index), $"Místní {index}"))] };
        var more = Catalog();
        more.Workspace = many.Workspace with { ImageProfiles = [.. Enumerable.Range(0, 13).Select(index => Image(Id(1100 + index), $"Příchozí {index}"))] };
        var limited = Restore(many, more, RestoreMode.Merge);
        Assert(limited.Projection.Conflicts.Single().Key ==
            new ConflictKey(XmlIdentity.WorkspaceTarget, XmlIdentityIds.Derive(XmlItemKind.ImageProfile, null, "library"), RestoreConflictKind.Reference));
        Assert(Restore(many, more, RestoreMode.Replace).Projection.Conflicts.IsEmpty);

        // Public HTTP is never approved by the backup: an imported profile asks again, a local equal one keeps its approval.
        var approvals = Catalog();
        approvals.Workspace = NewWorkspace() with { ImageProfiles = [Image(Id(900), "Veřejné", publicHttp: true)] };
        var asking = Catalog();
        asking.Workspace = NewWorkspace() with { ImageProfiles = [Image(Id(900), "Veřejné", publicHttp: true), Image(Id(901), "Nové", publicHttp: true)] };
        var approved = Restore(approvals, asking, RestoreMode.Merge);
        var images = approved.Candidate.ImageProfiles!;
        Assert(images[0].Settings.Network!.AllowPublicHttp && images[1] is { RequiresPublicHttpApproval: true, Settings.Network.AllowPublicHttp: false });
        Assert(approved.Projection.PublicHttpApprovals.SequenceEqual([Identity(XmlItemKind.ImageProfile, Id(901))]));
        var fresh = Restore(Catalog(), asking, RestoreMode.Replace);
        Assert(fresh.Candidate.ImageProfiles!.All(profile => profile.RequiresPublicHttpApproval && !profile.Settings.Network!.AllowPublicHttp) &&
            fresh.Projection.PublicHttpApprovals.Length == 2);

        // The same input and decisions give the same projection in any decision order.
        var (collidedLocal, collided, renames) = Profiles();
        Assert(Text(Restore(collidedLocal, collided, RestoreMode.Merge, renames).Projection) ==
            Text(Restore(collidedLocal, collided, RestoreMode.Merge, [.. renames.Reverse()]).Projection));
    }

    private static XmlBackupCatalog CatalogOf(XmlRestoreFixture fixture) => fixture.Payload().Catalog.Data!;
}
