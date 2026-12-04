using RadimHub.ImageDownloading;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

/// <summary>
/// Synthetic portable XML configurations shared by the restore blocks D3.2 to D3.5. Every ID is fixed,
/// so analyses and identity maps can be compared byte for byte.
/// </summary>
internal sealed class XmlRestoreFixture
{
    internal static Guid Id(int value) => Guid.Parse($"00000000-0000-4000-8000-{value:x12}");

    internal static readonly Guid SchemaGroup = Id(1);
    internal static readonly Guid NameField = Id(10);
    internal static readonly Guid Feed = Id(20);
    internal static readonly Guid Source = Id(21);
    internal static readonly Guid OtherFeed = Id(22);
    internal static readonly Guid OtherSource = Id(23);
    internal static readonly Guid Profile = Id(30);
    internal static readonly Guid Revision = Id(31);
    internal static readonly Guid LocalField = Id(40);
    private const string RecordPath = "/Element:0:4:root/Element:0:4:item";
    private static readonly DateTimeOffset Created = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    internal List<FeedGroup> Groups { get; } = [];
    internal List<XmlBackupFeed> Feeds { get; } = [];
    internal List<SemanticCategory> Categories { get; } = [];
    internal List<SemanticGroup> SchemaGroups { get; } = [new(SchemaGroup, "Základ", 0)];
    internal List<SemanticField> Fields { get; } = [];
    internal List<XmlBackupProfile> Profiles { get; } = [];
    internal List<PolicyEntry> Policies { get; } = [];
    internal XmlBackupWorkspace? Workspace { get; set; }
    internal bool CatalogAbsent { get; set; }

    /// <summary>One feed with a file source, one semantic field and one profile whose revision binds it and a local field.</summary>
    internal static XmlRestoreFixture Base()
    {
        var fixture = new XmlRestoreFixture();
        fixture.Fields.Add(Field(NameField, "nazev"));
        fixture.Feeds.Add(NewFeed(Feed, Source));
        fixture.Profiles.Add(new(Profile, Feed, [NewRevision(Revision, 1, Semantic(NameField), Local(LocalField))]));
        fixture.Policies.Add(new(Feed, new UpdatePolicy(new IndexDefinition(IndexMode.Semantic, RecordPath, RevisionId: Revision))));
        return fixture;
    }

    internal XmlRestoreFixture Copy()
    {
        var copy = new XmlRestoreFixture { Workspace = Workspace, CatalogAbsent = CatalogAbsent };
        copy.Groups.AddRange(Groups);
        copy.Feeds.AddRange(Feeds);
        copy.Categories.AddRange(Categories);
        copy.SchemaGroups.Clear();
        copy.SchemaGroups.AddRange(SchemaGroups);
        copy.Fields.AddRange(Fields);
        copy.Profiles.AddRange(Profiles);
        copy.Policies.AddRange(Policies);
        return copy;
    }

    /// <summary>A catalog, such as a merge candidate, as the local side of the next import.</summary>
    internal static XmlRestoreFixture From(XmlBackupCatalog catalog)
    {
        var fixture = new XmlRestoreFixture();
        fixture.Groups.AddRange(catalog.Groups);
        fixture.Feeds.AddRange(catalog.Feeds);
        fixture.Categories.AddRange(catalog.SemanticSchema.Categories);
        fixture.SchemaGroups.Clear();
        fixture.SchemaGroups.AddRange(catalog.SemanticSchema.Groups);
        fixture.Fields.AddRange(catalog.SemanticSchema.Fields);
        fixture.Profiles.AddRange(catalog.MappingProfiles);
        fixture.Policies.AddRange(catalog.UpdatePolicies);
        return fixture;
    }

    internal XmlBackupPayload Payload() => new(
        CatalogAbsent ? new(XmlBackupState.absent) : new(XmlBackupState.present, new XmlBackupCatalog([.. Groups], [.. Feeds],
            new([.. Categories], [.. SchemaGroups], [.. Fields]), [.. Profiles], [.. Policies])),
        Workspace is null ? new(XmlBackupState.absent) : new(XmlBackupState.present, Workspace));

    internal static SemanticField Field(Guid id, string key, string unit = "") =>
        new(id, SchemaGroup, key, "Pole " + key, "", "name", Interpretation.Text, unit, false, false, [], 0);

    internal static XmlBackupFeed NewFeed(Guid id, Guid source, string name = "Syntetický feed") =>
        new(id, name, null, true, false, null, [],
            [new(source, SourceKind.File, @"C:\Synthetic\feed.xml", ArchiveKind.None, null, "feed.xml", false, Authentication.None, false)]);

    internal static MappingField Semantic(Guid field, string name = "Název") =>
        new(field, name, "name", "name", Policy: Multiplicity.First);

    internal static MappingField Local(Guid field, string name = "Lokální") => new(field, name, "value");

    internal static XmlBackupRevision NewRevision(Guid id, int number, params MappingField[] fields) =>
        new(id, number, Created, new(RecordPath, new(), fields), null,
            [.. fields.Where(field => field.Category is null).Select(field => field.FieldId)]);

    internal static XmlBackupWorkspace NewWorkspace(string? group = null, params string[] images) =>
        new(2, ExplorerSection.Overview, group, null, null, null, null,
            [.. images.Select((name, index) => new XmlBackupImageProfile(1, Id(900 + index), name, new ImageDownloadSettings(), false))]);

    internal static XmlRestoreAnalysis Analyze(XmlRestoreFixture local, XmlRestoreFixture incoming,
        RestoreMode mode = RestoreMode.Merge, params RestoreResolution[] resolutions) =>
        XmlRestoreAnalyzer.Analyze(new(local.Payload(), incoming.Payload(), mode, [.. resolutions]));

    internal static ConflictKey Key(XmlIdentity item, RestoreConflictKind kind, XmlIdentity? related = null) =>
        new(item.TargetId, item.ConflictId, kind, related?.ConflictId);

    internal static XmlIdentity Identity(XmlItemKind kind, Guid id) => new(kind, id);
}
