namespace RadimHub.Modules.XmlFeedExplorer;

/// <summary>A legacy catalog must finish its normal migration before a restore can prepare recovery copies.</summary>
public sealed class XmlRestoreCatalogMigrationRequiredException()
    : InvalidOperationException("XmlRestoreCatalogMarkerRequired");
