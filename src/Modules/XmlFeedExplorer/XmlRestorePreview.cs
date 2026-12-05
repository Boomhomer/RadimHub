using System.Collections.Immutable;
using RadimHub.Restore;
using RadimHub.XmlFeeds;

namespace RadimHub.Modules.XmlFeedExplorer;

/// <summary>
/// The sections of the XML preview (SPB-07D.5.4): what the candidate does beyond its item changes, read from the projections
/// the confirmation binds. Catalog: source order, conditions before use, removals, protected history and path changes.
/// Workspace: reset preferences and image profiles that need a new local approval of public HTTP. Lines follow the
/// deterministic order of the projections; empty sections are left out.
/// </summary>
internal static class XmlRestorePreview
{
    internal static ImmutableArray<RestorePreviewSection> Catalog(XmlRestoreAnalysis analysis, XmlCatalogProjection? catalog,
        XmlPathProjection paths, XmlBackupCatalog? local)
    {
        if (catalog is null) return [];
        var names = new Names(analysis, [catalog.Candidate, local, paths.Incoming.Catalog.Data]);
        var sections = ImmutableArray.CreateBuilder<RestorePreviewSection>();
        Add(sections, "Pořadí zdrojů", catalog.SourceOrders.Where(order => !order.Before.SequenceEqual(order.After)).Select(order =>
            $"{names.Item(order.Feed)}: {names.Sources(order.Before)} → {names.Sources(order.After)}" +
            (order.Retained.IsEmpty ? "" : $"; místní zdroje {names.Sources(order.Retained)} zůstávají za příchozími")));
        Add(sections, "Podmínky před použitím", catalog.Requirements.Select(requirement =>
            $"{names.Item(requirement.Item)}: {Requirement(requirement.Kind)}"));
        Add(sections, "Odstranění", catalog.Removals.Select(removal =>
            names.Item(removal.Item) + (removal.Dependencies.IsEmpty ? "" :
                " (místní historie: " + string.Join(", ", removal.Dependencies.Select(d => $"{History(d.Kind)} {d.Count}")) + ")")));
        Add(sections, "Ochrana historie", catalog.Protections.Select(protection =>
            $"{names.Item(protection.Feed)}: {State(protection.State)} generace indexu se zneplatní a zůstane chráněná před " +
            $"retencí ({string.Join(", ", protection.Reasons.Select(Reason))}), uvolní ji jen uživatel"));
        Add(sections, "Změny cest", paths.Changes.Select(change =>
            $"{names.Item(change.Source)}: {change.Before} → {change.After}" + (change.Individual ? " (jednotlivě)" : " (pravidlem)")));
        return sections.ToImmutable();
    }

    internal static ImmutableArray<RestorePreviewSection> Workspace(XmlRestoreAnalysis analysis, XmlWorkspaceProjection? workspace)
    {
        if (workspace is null) return [];
        var names = new Names(analysis, []);
        var sections = ImmutableArray.CreateBuilder<RestorePreviewSection>();
        Add(sections, "Resety předvoleb", workspace.Resets.Select(reset =>
            $"{names.Item(reset.Item)}: {reset.Preference} odkazovala na {names.Item(reset.Target)}, {Neutral(reset.Neutral)}"));
        Add(sections, "Schválení HTTP", workspace.PublicHttpApprovals.Select(profile =>
            $"{names.Item(profile)}: stahování obrázků přes veřejné HTTP je potřeba znovu schválit v tomto počítači"));
        return sections.ToImmutable();
    }

    private static void Add(ImmutableArray<RestorePreviewSection>.Builder sections, string title, IEnumerable<string> lines)
    {
        var list = lines.ToArray();
        if (list.Length > 0) sections.Add(new(title, Array.AsReadOnly(list)));
    }

    private static string Requirement(XmlLocalRequirementKind kind) => kind switch
    {
        XmlLocalRequirementKind.SourceCompletion => "čeká na místní doplnění adresy, přístupových údajů nebo schválení; jiný zdroj ho tiše nenahradí",
        XmlLocalRequirementKind.FeedEvidence => "dřívější úspěšné stažení nedokládá novou konfiguraci zdrojů",
        XmlLocalRequirementKind.RevisionConfirmation => "nová revize mapování čeká na místní potvrzení",
        XmlLocalRequirementKind.EvidenceVerification => "místní potvrzení revize platí až po místní kontrole změněného kontextu",
        XmlLocalRequirementKind.PolicyActivation => "aktualizace, indexace a retence čekají na místní aktivaci politiky",
        _ => kind.ToString()
    };

    private static string History(XmlHistoryKind kind) => kind switch
    {
        XmlHistoryKind.Generation => "generace",
        XmlHistoryKind.Acquisition => "stažení",
        XmlHistoryKind.Snapshot => "snímky",
        _ => kind.ToString()
    };

    private static string State(XmlGenerationState state) => state switch
    {
        XmlGenerationState.Active => "aktivní",
        XmlGenerationState.Ready => "připravená",
        _ => "rozpracovaná"
    };

    private static string Reason(XmlInvalidationReason reason) => reason switch
    {
        XmlInvalidationReason.Source => "zdroje",
        XmlInvalidationReason.Mapping => "mapování",
        XmlInvalidationReason.RecordKeys => "klíče záznamů",
        XmlInvalidationReason.IndexDefinition => "definice indexu",
        _ => reason.ToString()
    };

    private static string Neutral(XmlPreferenceNeutral neutral) => neutral switch
    {
        XmlPreferenceNeutral.Null => "vymaže se",
        XmlPreferenceNeutral.Remove => "odkaz se odebere ze seznamu",
        XmlPreferenceNeutral.Owner => "celá předvolba se vymaže",
        _ => "nemá neutrální hodnotu"
    };

    /// <summary>Readable names from the result, local and incoming graphs; sources by kind and location.</summary>
    private sealed class Names(XmlRestoreAnalysis analysis, IEnumerable<XmlBackupCatalog?> catalogs)
    {
        private readonly Dictionary<Guid, XmlBackupSource> _sources = catalogs.Where(catalog => catalog is not null)
            .SelectMany(catalog => catalog!.Feeds.SelectMany(feed => feed.Sources))
            .GroupBy(source => source.Id).ToDictionary(group => group.Key, group => group.First());

        internal string Item(XmlIdentity identity)
        {
            if (identity.Kind == XmlItemKind.Source) return Source(identity.Id);
            var node = Node(identity);
            // Profiles, policies and revisions are named by the feed they belong to.
            if (identity.Kind is XmlItemKind.Profile or XmlItemKind.Policy && node?.Parent is { Kind: XmlItemKind.Feed } feed)
                return $"{Kind(identity.Kind)} feedu „{Node(feed)?.Name ?? feed.Id.ToString("D")}“";
            if (identity.Kind == XmlItemKind.Revision && node?.Parent is { } profile)
                return $"revize {node.Name} – {Item(profile)}";
            return $"{Kind(identity.Kind)} „{node?.Name ?? identity.Id.ToString("D")}“";
        }

        private XmlRestoreNode? Node(XmlIdentity identity)
        {
            foreach (var graph in new[] { analysis.Result, analysis.Local, analysis.Incoming })
                if (graph.Nodes.TryGetValue(identity, out var node)) return node;
            return null;
        }

        internal string Sources(ImmutableArray<Guid> sources) =>
            sources.IsEmpty ? "žádné" : string.Join(", ", sources.Select((id, index) => $"{index + 1}. {Source(id)}"));

        private string Source(Guid id) => _sources.TryGetValue(id, out var source)
            ? $"{source.Kind switch { SourceKind.File => "soubor", SourceKind.Folder => "složka", _ => "HTTP" }} " +
              (source.Location is { Length: > 0 } location ? location : "bez adresy")
            : "zdroj " + id.ToString("D");

        private static string Kind(XmlItemKind kind) => kind switch
        {
            XmlItemKind.Feed => "feed",
            XmlItemKind.Group => "skupina",
            XmlItemKind.Revision => "revize",
            XmlItemKind.Policy => "politika",
            XmlItemKind.Profile => "mapování",
            XmlItemKind.Field => "pole",
            XmlItemKind.Category => "kategorie",
            XmlItemKind.SchemaGroup => "skupina polí",
            XmlItemKind.LocalBinding => "místní pole",
            XmlItemKind.Workspace => "pracovní plocha",
            XmlItemKind.EnrichmentPreset => "předvolba obohacení",
            XmlItemKind.ExportProfile => "profil exportu",
            XmlItemKind.ImageProfile => "profil obrázků",
            _ => kind.ToString()
        };
    }
}
