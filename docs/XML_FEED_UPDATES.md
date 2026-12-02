# Aktualizace dodavatelských feedů

`UpdateScheduler.OpenAsync(root, worker, ct)` otevírá jeden koordinátor na místním pevném svazku. Drží zámek kořene a handle databáze, který v systému Windows brání výměně souboru do ukončení služby. Inicializace provede migrace, kontrolu application_id, quick_check a foreign_key_check, obnoví akvizice, index i audit a zpracuje retenci. Krátká spojení používají již ověřený katalog. Po chybě integrity nebo hlášení SQLite o poškození proběhne nové ověření před další aktualizací.

```csharp
await using var updates = await UpdateScheduler.OpenAsync(root, worker, lifetime);
updates.Catalog.SaveUpdatePolicy(feedId, new(
    new(IndexMode.Semantic, RevisionId: revisionId, KeyFields: [skuField]),
    UpdateTrigger.Interval | UpdateTrigger.FileChanged, Automatic: true));
var tickets = updates.Enqueue(new(Feeds: [feedId], Groups: [groupId]), UpdateOperation.IfChanged);
var reports = await Task.WhenAll(tickets.Select(t => t.Completion));
```

| Operace | Chování |
|---|---|
| Check | Ověří zdroj a zaznamená akvizici. Pokud použitelný index chybí nebo se liší, vrátí PendingIndex. |
| IfChanged / Automatic | Použije podmíněný přenos a poté zvolí Skip, Incremental nebo Full. Automatic respektuje politiku feedu. |
| Fetch | Vyžádá tělo i přes platný HTTP validátor. Identický ověřený obsah dovoluje Skip. |
| Reindex | Přeindexuje poslední dostupný snapshot. Při chybějící první akvizici vrátí PendingIndex/NoSnapshot. Může využít těla kompatibilního předchůdce. |
| Full | Použije existující snapshot a vytvoří novou plnou generaci. |

Rozsah FeedScope je sjednocení explicitních feedů, skupin a All. Fronta pojme 256 čekajících požadavků. Výběr přesahující volnou kapacitu vrátí QueueFull. Jeden spotřebitel omezí souběh získávání i zápisu na jednu aktualizaci. Stejná dvojice feed/operace sdílí ticket. Odlišná ruční operace se řadí samostatně před automatické čekající úlohy. `Queue()`, `Cancel(ticket.Id)`, událost `Progress` a `ticket.Completion` tvoří rozhraní pro ModuleContext.Tasks. Obsluha průběhu běží na pracovním vlákně a má se rychle vrátit. `StopAsync` ukončuje příjem, ruší frontu i rozpracovanou operaci a čeká na spotřebitele i časovač. Vlastník služby ji má ukončit až při konci Lifetime.

Politika může vyžádat kontrolu při otevření, po intervalu nebo po změně souboru či složky. Lokální watcher slučuje oznámení a čeká alespoň MinimumSeconds od poslední události. Naplánování ani sloučení ticketu událost nepotvrzuje. Automatický pokus při zahájení kontroly potvrdí pouze signál převzatý při svém spuštění. Událost, která jej mezitím nahradí nebo vznikne při akvizici, indexaci či aktivaci, zůstává čekat na další kontrolu. Čekající ruční operace má přednost a novější signál zachová. Kopii a stabilitu zdroje ověřuje FeedAcquirer. Síťová oprávnění kontroluje stejná akviziční cesta jako u ruční akvizice. Pokusy téhož požadavku spojuje RequestId. Zrušení během backoffu ponechá předchozí diagnózu v auditu. Opakování přechodného selhání či obsazeného zámku je omezené počtem Retries a odstupem s exponenciálním backoffem. Při změně revize se vytvoří watcher pro aktuální konfiguraci. Čekající změna může vyvolat jednu kontrolu aktuální konfigurace. Po vypnutí automatiky se čekající události odstraní. Signály žijí v paměti po dobu instance plánovače. Nekompatibilní mapování čeká na změnu zdroje, konfigurace nebo ruční rozhodnutí.

**Publikace.** Běh uchová výchozí revizi konfigurace a aktivní generaci. Před publikací ověří skutečný snapshot, integritu těla a počtů a předá strukturu do C1. Závažnost Review uchová privátní Ready pro `AcceptReviewAsync`. Incompatible a neúplný výsledek nelze schválit. Podrobnější kontrolu jednotlivých polí nad celým dokumentem poskytne samostatný izolovaný `FeedMapping.CompatibilityAsync`. Transakce přepnutí současně uzavírá UpdateAttempts a kontroluje konfiguraci, akvizici a očekávaného předchůdce. Opakování shodného obsahu má nové UUID akvizice a používá původní generaci. C1 při tom zaznamená pozorování bez duplicitního přechodu.

**Stav a obnova.** `UpdateHistory` stránkovaně omezuje počet posledních pokusů. `UpdateStatus` vrací poslední pokus, úspěšnou akvizici, čas potvrzené kontroly, poslední aktivaci a stav. Při chybě zápisu se primární příčina a chyba úklidu hlásí samostatně. Při zcela zaplněném médiu může poslední diagnóza existovat jen v návratové hodnotě. Obnova označí soukromý staging a přerušený pokus, odstraní nevyužitá data po dávkách a ponechá poslední aktivní generaci.

**Retence.** RetentionPolicy určuje počet a stáří generací a cílovou velikost cache. Aktivní generace, existující piny, používané Ready a poslední snapshot feedu mají přednost. Úklid chrání shodné hashe napříč feedy, validátory a žurnál publikace. Zapisuje záměr Deleting, ověřuje vlastnictví souboru podle původního handle i hash a uvolňuje soubor prostřednictvím ověřeného handle. Pád po unlink a před změnou stavu řeší totéž opakovatelné dokončení na Missing. Historické hashe, revize a audit zůstávají v katalogu. Staré soubory bez doloženého vlastnictví zůstávají na disku. Údržba běží při inicializaci, po aktivaci a po aktualizaci se strategií Skip. Rušení se uplatní mezi potvrzenými dávkami. `MaintenanceBatch` značí první potvrzenou dávku členství odstraňované generace a další dávka po zrušení už nezačne. Stav Deleting lze obnovit přes RecoverIndex. Dokončená aktivace ponechá Current a zrušení údržby zapíše do Cleanup. Kontrolované připojení provádí PASSIVE checkpoint. Uvolněné stránky slouží dalším zápisům. Automatický VACUUM se nespouští.

## Diskové rozpočty

| Etapa | Podmínky |
|---|---|
| Kontrola a audit | Ověření validátoru a snapshotu, HTTP hlavičky a zápisy katalogu využívají minimální rezervu svazku 64 KiB. Pokud rezerva chybí nebo SQLite odmítne zápis auditu pro nedostatek prostoru, výsledek uvádí AuditStorageFull a případně AuditPending. |
| Přenos a staging | WorkspaceBytes a volná rezerva se vyhodnotí až před založením pracovního souboru. U známé délky se tělo nad rozpočtem odmítne před stažením. U přenosu bez známé délky kontrola hlídá každý blok. Archiv má konzervativní rozdělení dostupného místa pro staženou a rozbalenou podobu. |
| Indexace | Pouze při sestavení se účtuje prostor DB, WAL, volná rezerva, IPC, paměť workeru a čas. Reindex ze snapshotu staging pro stažení nepotřebuje. |
| Údržba | Použije zbývající čas operace, základní rezervu svazku pro transakční dávky a vlastní retenční pravidla. Chyby se hlásí prostřednictvím Cleanup. |

Ověřené HTTP 304 neotvírá soubor pro staging a při kompatibilním indexu vede ke Skip. Čerstvá odpověď, která se do prostoru pro přenos nevejde, vrátí TransferDiskBudget. Check může zaznamenat ověřenou akvizici s PendingIndex. Čas kontroly a stav publikovaného indexu se evidují samostatně.

JSON konfigurace s politikami má verzi 4, export bez politik používá verzi 3. Import podporuje i starší verze a obnovuje místní schválení důvěryhodných výjimek podle pravidel B1.
