using System.Text.Json.Serialization;
using RadimHub.ImageDownloading;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

namespace RadimHub.Modules.XmlFeedExplorer;

internal enum XmlBackupState { absent, present }
internal sealed record XmlBackupPart<T>(XmlBackupState State, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] T? Data = default);
internal sealed record XmlBackupPayload(XmlBackupPart<XmlBackupCatalog> Catalog, XmlBackupPart<XmlBackupWorkspace> Workspace);
internal sealed record XmlBackupCatalog(FeedGroup[] Groups, XmlBackupFeed[] Feeds, XmlBackupSchema SemanticSchema,
    XmlBackupProfile[] MappingProfiles, PolicyEntry[] UpdatePolicies);
internal sealed record XmlBackupFeed(Guid Id, string Name, string? Description, bool Enabled, bool Fallback,
    int? UpdateIntervalMinutes, Guid[] Groups, XmlBackupSource[] Sources);
internal sealed record XmlBackupSource(Guid Id, SourceKind Kind, string? Location, ArchiveKind Archive, string? Entry,
    string Pattern, bool OldestFirst, Authentication Auth, bool PrivateQuery);
internal sealed record XmlBackupSchema(SemanticCategory[] Categories, SemanticGroup[] Groups, SemanticField[] Fields);
internal sealed record XmlBackupProfile(Guid Id, Guid Feed, XmlBackupRevision[] Revisions);
internal sealed record XmlBackupRevision(Guid Id, int Number, DateTimeOffset Created, MappingPlan Plan,
    Guid[]? RecordKeys, Guid[] LocalFieldIds);

internal sealed record XmlBackupWorkspace(int SchemaVersion, ExplorerSection Section, string? Group,
    SearchPreferences? Search, XmlBackupLayout? Layout, EnrichmentPreset[]? EnrichmentPresets,
    ExportProfile[]? ExportProfiles, XmlBackupImageProfile[]? ImageProfiles);
internal sealed record XmlBackupLayout(Dictionary<string, SplitLayout>? Panels, Dictionary<string, ColumnLayout[]>? Tables,
    int ViewerPageSize, Guid? LibraryFeed, ComparisonRequest? Analysis, XmlBackupAnalytics? Analytics,
    LibraryUpdateScope? UpdateScope, Dictionary<string, bool>? XmlTreeModes, int MappingLayoutRevision,
    bool MappingHideMapped, Guid? WorkingFeed);
internal sealed record XmlBackupAnalytics(QualityPreferences? Duplicates, QualityPreferences? Quality,
    QualityConfiguration? Rules, StructureMonitorQuery? Structure, HistoryPreferences? Assortment,
    HistoryPreferences? ValuePair, HistoryTimelinePreferences? Timeline);
internal sealed record XmlBackupImageProfile(int Version, Guid Id, string Name, ImageDownloadSettings Settings,
    bool RequiresPublicHttpApproval);
