using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

namespace RadimHub.Modules.XmlFeedExplorer;

/// <summary>Kam vede doporučený další krok u feedu, který vyžaduje pozornost.</summary>
internal enum AttentionStep
{
    /// <summary>Detail feedu, záložka Zdroje.</summary>
    Sources,
    /// <summary>Sekce Mapování s vybraným feedem.</summary>
    Mapping,
    /// <summary>Detail feedu, záložka Indexace.</summary>
    Indexing,
    /// <summary>Detail feedu, záložka Aktualizace s diagnostikou poslední chyby.</summary>
    Failure,
    /// <summary>Detail feedu, záložka Aktualizace (kontrola výsledku).</summary>
    Review,
    /// <summary>Strukturální změny v Analýze se zúženým rozsahem.</summary>
    Structure,
    /// <summary>Zařadit „Aktualizovat při změně“.</summary>
    Update,
    /// <summary>Zařadit „Přeindexovat snapshot“.</summary>
    Reindex
}

/// <summary>Nejdůležitější problém feedu, jeho čitelný důvod a jediný doporučený krok.</summary>
internal sealed record FeedAttentionItem(Guid Feed, string Name, int Priority, bool Severe, string Reason,
    string Action, AttentionStep Step)
{
    /// <summary>Záložka detailu feedu, kterou krok otevírá, nebo null, pokud vede jinam.</summary>
    public string? DetailTab => Step switch
    {
        AttentionStep.Sources => "Zdroje",
        AttentionStep.Indexing => "Indexace",
        AttentionStep.Failure or AttentionStep.Review => "Aktualizace",
        _ => null
    };

    /// <summary>Krok zařadí úlohu do stávající fronty aktualizací.</summary>
    public bool Queues => Step is AttentionStep.Update or AttentionStep.Reindex;
}

/// <summary>
/// Vyhodnocení, které feedy potřebují pozornost. Pracuje jen se stavem z Knihovny (<see cref="LibraryFeed"/>),
/// takže nevzniká další úložiště ani plánovač. Pořadí pravidel odpovídá tomu, co blokuje další práci:
/// bez použitelného zdroje nelze stahovat, bez mapování indexovat a bez indexu vyhledávat a analyzovat.
/// </summary>
internal static class FeedAttention
{
    public static FeedAttentionItem? Of(LibraryFeed feed)
    {
        FeedAttentionItem Item(int priority, bool severe, string reason, string action, AttentionStep step) =>
            new(feed.Id, feed.Name, priority, severe, reason, action, step);

        if (feed.Sources.Any(source => source.ApprovalRequired))
            return Item(1, true, "Zdroj čeká na schválení. Bez něj nelze data stáhnout.", "Schválit zdroj", AttentionStep.Sources);
        if (!FeedText.HasUsableSource(feed.Sources, feed.Fallback))
            return Item(2, true, feed.Sources.Length == 0 ? "Feed nemá žádný zdroj dat."
                : "Zdroj nelze použít, chybí mu přístupové údaje.", "Upravit zdroje", AttentionStep.Sources);
        if (!feed.IndexReady)
            return feed.Policy.Definition.Mode == IndexMode.Semantic
                ? Item(3, true, "Index podle mapování čeká na potvrzené mapování.", "Otevřít mapování", AttentionStep.Mapping)
                : Item(3, true, "Indexace nemá vybrané cesty.", "Nastavit indexaci", AttentionStep.Indexing);
        if (feed.State == UpdateState.Failed)
            return Item(4, true, feed.LatestOverflow is {Policy:OverflowPolicy.Stop} failure
                ? FeedText.Overflow(failure) : "Poslední aktualizace selhala.", "Zobrazit chybu", AttentionStep.Failure);
        if (feed.State == UpdateState.Unavailable)
            return Item(5, true, "Zdroj byl při poslední aktualizaci nedostupný.", "Zobrazit chybu", AttentionStep.Failure);
        if (feed.State == UpdateState.Review)
            return Item(6, false, "Výsledek aktualizace čeká na kontrolu před aktivací.", "Zkontrolovat", AttentionStep.Review);
        if (feed.ActiveGeneration is null)
            return feed.Snapshot is null
                ? Item(7, false, "Bez indexu. Data zatím nebyla stažena.", "Stáhnout a indexovat", AttentionStep.Update)
                : SnapshotAvailable(feed)
                    ? Item(7, false, "Bez indexu. Stažený snapshot čeká na indexaci.", "Indexovat", AttentionStep.Reindex)
                    : Item(7, false, "Bez indexu. Uložený snapshot už není k dispozici.", "Stáhnout a indexovat", AttentionStep.Update);
        if (feed.StructureAlert is { Critical: > 0 } critical)
            return Item(8, true, $"Kritické změny struktury ke kontrole: {critical.Critical:N0}.", "Zkontrolovat strukturu", AttentionStep.Structure);
        if (feed.State == UpdateState.PendingIndex)
            return SnapshotAvailable(feed)
                ? Item(9, false, "Nový snapshot čeká na indexaci. Vyhledávání používá předchozí index.", "Indexovat", AttentionStep.Reindex)
                : Item(9, false, "Nový snapshot čeká na indexaci, ale už není k dispozici.", "Aktualizovat", AttentionStep.Update);
        if (feed.StructureAlert is { Unreviewed: > 0 } structure)
            return Item(10, false, $"Změny struktury ke kontrole: {structure.Unreviewed:N0}.", "Zkontrolovat strukturu", AttentionStep.Structure);
        if (feed.State == UpdateState.Stale)
            return Item(11, false, "Zastaralá data. Index neodpovídá poslednímu snapshotu nebo nastavení.", "Aktualizovat", AttentionStep.Update);
        if (feed.ActiveOverflow is { } warning)
            return Item(12, false, FeedText.Overflow(warning), "Zobrazit upozornění", AttentionStep.Failure);
        return null;
    }

    /// <summary>Feedy vyžadující pozornost seřazené od toho, co nejvíc blokuje práci.</summary>
    public static FeedAttentionItem[] Queue(IEnumerable<LibraryFeed> feeds) => feeds.Select(Of).OfType<FeedAttentionItem>()
        .OrderBy(item => item.Priority).ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(item => item.Feed).ToArray();

    private static bool SnapshotAvailable(LibraryFeed feed) => feed.Snapshot is not null && feed.SnapshotState != "Missing";
}
