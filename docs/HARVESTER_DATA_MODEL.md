# HV-01C – Datový model a kontrakty

Plán má dvě immutable části. `BatchPlan` zamrazí vstupy, politiku a úlohy před sítí. `OutputPlan` zamrazí seznam výstupů se sloty po discovery. U jednoho běhu lze zapisovat oddělené `OutputPlanSegment` pro nezávislé jmenné prostory, každý nejvýše jednou. Uzavřený segment garantuje stále stejný výběr assetů pro stejnou sadu vstupů a manifestů.

## Zápis a identity

| Typ a pole | Vlastník, invariant a životnost | Serializace |
| --- | --- | --- |
| `WorkspaceRow(RowId, OrderKey, Revision, SortCodeText, EprelText, ImmutableArray<SourceCell>, FieldOrigins, EditStamps)` | Pracovní seznam. UUID přežívá editaci/přesun, pořadí při uzamčení materializováno jako contiguous `RowOrdinal`. Trim pro interpretaci, původní text a úvodní nuly zachovat. | Workspace DB. Odkazy a citlivý volný text v chráněných polích, normalizovaná validace má revizi vstupu. |
| `SourceCell(CellId, ColumnOrdinal, RawValueRef, HyperlinkRef, DisplayTextRef, Tokens)`, `SourceToken(TokenId, TokenOrdinal, Offset, Length, UrlRef, IssueIds)` | Import/editace. Provenance nese typ vstupu, import ID, list/řádek/sloupec a formát buňky. Editace nese čas, revizi a změněné pole. Nový token dostane vlastní ID. Odstranění neovlivní ID ostatních. | Opaque reference do lokálního šifrovaného úložiště, nikoli do reportu. Mřížka čte potřebná pole za běhu. |
| `RowValidation(RowId, Revision, Issues, ValidSources, ValidEprel?)`, `Issue(Code, Severity, Scope, Location, SafeArguments)` | Validator. Scope dávka/řádek/zdroj/dokument; případná akce v UI. `EprelNumber` je kanonický řetězec ASCII číslic bez počátečních nul, hodnota > 0. | Verzí pravidel vázat na snapshot; výpis obsahuje bezpečné údaje. |
| `BatchPlan(RunId, ParentRunId?, CreatedUtc, Rows, Policy, SourceJobs, RequestIntents, EprelJobs, Conflicts)` | Planner. `PolicySnapshot` obsahuje hodnoty a ID/revizi pracovního a výstupního profilu, katalog digest, verzi pravidel, nastavení limitů a schéma cíle. Identity kryptograficky náhodné v rozsahu běhu. Preflight řadí `SourceJob` podle řádku, sloupce a tokenu. | Verzovaný immutable DB snapshot a interní DTO, bez návaznosti na pozdější editace. Relace a provozní odkazy jsou reference, skutečný cestovní kořen je lokální. |
| `SourceJob(JobId, RowId, LogicalOrder, InputUrlRef, DiscoveryRequestId, ScopeId)`, `RequestIntent(RequestId, Stage, EffectiveRequestKey, ConsumerIds)` | Orchestrace. Identity požadavků zvlášť pro discovery a přenos. Přímý asset může mít transfer intent už v dávce, odvozené assety jej dostanou v uzavřeném segmentu. Provedení sdílí jeden lease a eviduje pokusy jen jednou. | Neměnný snapshot nebo pracovní evidence. Request key pouze lokální a s opaque identitou relace, podepsané URL mimo plaintext. |
| `EprelJob(JobId, ProductKey, Registration, DocumentKind, RowIds, RequestId)`, `PlanConflict(Code, Scope, AffectedIds, Evidence)` | EPREL planner. Jeden dokumentový job určitého typu pro produkt/registraci, síťový transfer případně sdílený napříč produkty. Konflikt platných čísel předejde vytvoření jobu pro daný produkt. | DB, sanitizovaná projekce konfliktů; retry vybírá přesný typ. |
| `SourceId`, `RouteMatch(SourceId, ProviderId, ExtractorId, SourceKind, ScopeRequirement, ReasonCode)`, `SourceContext(JobId, UrlRef, Match, Policy, SessionLease?)` | Router a plánovač. `SourceId` je stabilní klíč katalogu. `SourceKind` zahrnuje Gallery/Direct/Listing/CloudFolder/Archive/Api/Authenticated/Generic. Kontext je omezený scope a může držet živý lease. | Match a bezpečný reason v historii, session lease jen RAM. |
| `ExtractedAsset(AssetId, SourceId, ProviderKey?, OriginalUrlRef, NormalizedRequestRef, LogicalOrdinal, RoleHint, ParentPath, Metadata, AuthRequirement)` | Extraktor. `AssetId` odvozen od katalogového profilu, identity zdroje, stabilního provider object ID nebo konzervativního lokálního HMAC identity URL a logického člena. Cestovní jméno/čas dokončení/hash obsahu samy identitu neurčují. `AssetUseId` přiřadí asset ke konkrétnímu produktu a slotu. RoleHint je deklarovaný typ, finální role v plánu. | Manifest po discovery, chráněné URL refs, veřejná metadata jen na allowlistu. `MediaMetadata` drží typ, původ odhadu typu, příponu, délku, rozměry a případný digest. |
| `DiscoveryResult` | `Complete(Manifest)` nebo `Incomplete(KnownAssets, Issues, RemainingScope)` nebo `Unavailable(Reason)`. Úplný manifest může být prázdný pouze s potvrzeným významem od poskytovatele. Známá selhání přenosu nemění úplnost manifestu. | Perzistentní manifest, zbytek je důkaz pro blokování plánování, nikoli kandidát pro publikaci. |
| `StageFile(StageId, Size, Sha256, Format?, OwnerLease)`, `TransferResult`, `ProcessingResult` | Staging store a procesory. Úspěch obsahuje zapečetěný soubor, chyby kód a evidence. Ověřená velikost přes `long`, hash skutečných bajtů. Lease uvolní soubor po fan-outu. | Runtime handles se nepřenášejí, do DB jde status, typ, velikost/hash a identita stagingu pro recovery. |
| `PlannedOutput(OutputId, UseId, ProductKey, Slot, Role, RelativePath, FormatRule)`, `PathReservation(OutputId, RootId, PathKey, RelativePath)`, `PublicationResult` | Jmenný alokátor vlastní logický plán, publisher rezervaci a závazný stav. Při kolizi zůstává cíl i slot v plánu. Výsledek `Published`, `ExistingVerified`, `Conflict`, `Skipped`, `Failed`, `Canceled` nebo `Uncertain`; cestu k otevření poskytují jen ověřené úspěchy. | Plán a protokol commit evidence, relativní cesta. Nejistá publikace vyžaduje recovery a nevstupuje do automatického retry. |
| `Attempt(AttemptId, RunId, JobOrRequestId, Number, StartedUtc, EndedUtc?, Outcome, Bytes, ErrorCode)`, `RunResult`, `RetryContext` | Run store. Pokusy jsou monotónní v úloze, sdílený pokus se linkuje do všech consumers. Retry dítě nese parent RunId, parent slot a zvolený scope. Chráněný kontext nese refs na URL, vstupní/discovery klíče, expiraci a vazbu na relaci. | Verzovaný kryptovaný lokální kontext. Bez cookies a tokenů v DB historii. `UserDiagnostic`: kód, lokalizační klíč, safe args a další krok. `TechnicalDiagnostic`: navíc timestamp, stage, attempt, typ výjimky a metriky bez raw URL nebo raw výjimky. |

Identita dedup přenosu obsahuje typ operace, skutečnou HTTP metodu a konzervativní URL, session a trust scope, relevantní hlavičky, body digest, typ reprezentace i limity, pokud mění akvizici. Fragment zachovat pro browser/discovery, pro HTTP jej nepřenášet. Query a signatury se nepřepisují. Sdílený přenos nevytváří společný výsledek publikace. [Názvy](HARVESTER_NAMING_AND_PUBLICATION.md) · [Transport](HARVESTER_TRANSPORT_AND_SECURITY.md)

## Jednoznačný výsledek a obnova

Jednotlivý očekávaný výstup má právě jeden konečný stav. Skupina zdroje, řádku či běhu má jednu doménovou klasifikaci a nezávislé čítače `Expected/Published/ExistingVerified/Failed/Conflict/Skipped/Canceled/Uncertain`. Pro neúplné discovery se eviduje výsledek zdrojové úlohy a očekávaný počet je neznámý. Známé assety se v čítačích nepočítají podruhé přes rodiče. Priorita projekce je následující.

1. `Interrupted` či `NeedsRecovery` při nepotvrzeném zakončení nebo nejistém commitu. Claim běhu uzamkne recovery do vyřešení.
2. `Canceled` pro účinně zrušený běh s nedokončenou prací, již potvrzené položky zůstávají úspěšné. Pozdní cancel po dokončení celé práce ponechá klasifikaci podle skutečných výsledků.
3. `Succeeded` pokud všechny očekávané výstupy mají `Published` nebo `ExistingVerified` a discovery je úplné, včetně povinných rolí. Vyžaduje alespoň jeden úspěch.
4. `Partial` pokud existuje alespoň jeden úspěch a současně nesplněná očekávaná položka, povinná role nebo nedokončený zdroj. Nulový počet úspěchů dává `Conflict`, pokud jedinou zbývající blokací je konflikt, jinak `Failed` při věcné chybě; samé vynechané nebo prokazatelně prázdné zdroje dávají `Skipped`.
5. Upozornění jsou ortogonální. Retry má nový RunId, scope a výstupní kořen. Výchozí výběr galerie jsou neúspěšné assety s doloženou identitou. Celou galerii lze zvolit ručně a použije se při nedoložené identitě. Změněný manifest může vyžadovat nový discovery běh. Původní běh i jeho publikované soubory zůstávají oddělené. Částečný retry manifest výslovně označuje ještě chybějící role, vlastní klasifikace se vztahuje jen na vybrané úlohy.

Pracovní fáze `Accepted → Discovering → Executing → Finalizing → Terminal` určuje koordinátor, některé nezávislé segmenty mohou běžet během discovery ostatních. `CancelRequested` je příznak požadavku. Přechody zajišťuje journal/RDB transakce. Živé doménové objekty se přímo neserializují. DTO mají schema version, UTC timestamp, UUID v kanonickém tvaru a explicitní string enum s validací. Neznámé schéma se odmítne před zápisem, migrace prochází verzemi a zachovává historii. HMAC klíče se uchovávají v lokálně chráněném úložišti, historie po přenosu může zobrazit identitu i bez jejich přepočtu.

## Orientační C# povrchy

```csharp
interface IWorkspaceStore {
    ValueTask<WorkspacePage> ReadAsync(WorkspaceQuery query, CancellationToken ct);
    ValueTask<WorkspaceRevision> ApplyAsync(WorkspaceRevision expected,
        ImmutableArray<RowEdit> edits, CancellationToken ct);
    ValueTask<WorkspaceSnapshot> FreezeAsync(WorkspaceRevision expected, CancellationToken ct);
}
interface IBatchPlanner {
    BatchPlan Create(WorkspaceSnapshot rows, PolicySnapshot policy, RunOrigin origin);
    OutputPlanSegment Seal(BatchPlan batch, NamespaceKey key,
        ImmutableArray<DiscoveryRecord> discovery, OutputRoot root);
}
interface ISourceRouter {
    RouteOutcome Match(SourceLocator source, CatalogSnapshot catalog);
}
interface ISourceAdapter {
    ValueTask<DiscoveryResult> DiscoverAsync(SourceContext context, CancellationToken ct);
}
interface ITransferClient {
    ValueTask<TransferResult> FetchAsync(TransferRequest request, IStageSink stage,
        IProgress<TransferProgress>? progress, CancellationToken ct);
}
interface IAssetProcessor {
    ValueTask<ProcessingResult> ProcessAsync(StageFile input, OutputPolicy policy, CancellationToken ct);
}
interface IOutputPublisher {
    ValueTask<ReservationResult> ReserveAsync(OutputPlanSegment plan, CancellationToken ct);
    ValueTask<PublicationResult> PublishAsync(PathReservation target, StageFile file, CancellationToken ct);
}
interface IRunStore {
    ValueTask CreateAsync(BatchPlan plan, CancellationToken ct);
    ValueTask AppendAsync(RunId run, RunEvent update, CancellationToken ct);
    ValueTask<RetryPlanResult> PlanRetryAsync(RunId parent, RetryScope scope, CancellationToken ct);
}
interface IRunEngine {
    Task<RunResult> ExecuteAsync(BatchPlan plan, IProgress<RunProgress> progress, CancellationToken ct);
}
```

`ReserveAsync` vrací procesní leases se zápisem rezervací v historii, `PublishAsync` používá protokol intent → commit → potvrzení. Aktuální oprávnění sítě a cíle se kontrolují znovu při retry, oprávnění uložené v minulém snapshotu je historická evidence. [Perzistence](HARVESTER_PERSISTENCE.md)
