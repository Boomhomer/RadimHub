# XML Feed Explorer – předání fáze E

Výchozí commit D1 je `fcbcaecf75f081d6c56b5d49ef268f5294bb7c7b`. Fáze E doplňuje knihovní aktualizace, životnost generací a migraci katalogu 5 → 6 na větvi `feature/xml-feed-updates`.

| Oblast | Výsledek |
|---|---|
| Aktualizace | `UpdateScheduler.OpenAsync`, `Enqueue`, `Queue`, `Cancel`, `Progress`, `Completion` a `StopAsync` podporují ruční i automatické pokusy s omezenou frontou a jedním zapisovačem. `FeedCatalog` poskytuje politiky, stav, historii a schválení kontrolovaného kandidáta. |
| Inkrementální data | Každá nová generace nese vlastní akvizici, hash, pořadí a lokátory. Členství odkazují přímo na neměnná těla. Reuse ponechá existující hodnoty a Unicode FTS a trigramové položky. |
| Identita | Obsahový SHA-256 zahrnuje úplné události a mapované hodnoty. Explicitní jednoduchý nebo složený KeyFields slouží k párování změněných záznamů pro audit. Duplicitní či neúplné klíče neovlivní shodu obsahu ani násobnost. |
| Strategie | Skip použije ověřený index při HTTP 304 nebo stejném hashi a kompatibilní konfiguraci. Incremental využije kompatibilní algoritmus 2 a měřené náklady. Full lze vynutit a zůstává cestou při změně revize, indexační definice nebo chybějícím použitelném základu. |
| Konzistence | Kandidát je privátní až do ověření a transakčního přepnutí společně s auditem. C1 zaznamenává ověřené profily a chronologické přechody. Aktivní a připnuté generace chrání piny, kontrola revize, zámek zapisovače a přímé reference na těla. |
| Údržba | Cílový počet, stáří a kapacita cache řídí úklid. SnapshotFiles odděluje dostupnost bajtů od registru hashů. Záměr Deleting umožňuje obnovu po pádu. SQLite používá freelist a PASSIVE checkpoint. |

[Veřejné API, stav a životní cyklus](XML_FEED_UPDATES.md) · [Inkrementální data a migrace](XML_FEED_INCREMENTAL_INDEXING.md)

## Vypořádání D1

- Počty výskytů a záznamů se vztahují k členství v konkrétní generaci. Doplňující stav SearchEnd odlišuje dostupnost dalších shod za Maximum. U sémantické podmnožiny polí bez filtru je pokrytí částečné.
- Aktualizační služba používá ObserveGeneration a historii C1 i při opakovaném shodném obsahu. Při Review zůstane aktivní předchozí index do výslovného rozhodnutí. Při předčasném selhání extrakce zůstává dostupná jen ověřená diagnostika, kterou worker skutečně vytvořil.
- Diskový odhad využívá přírůstky použitých stránek kompatibilních generací. Pevné limity se kontrolují samostatně. Původní příčinu selhání doplňuje samostatná informace o úklidu.
- Asynchronní inicializace ověřuje DB jednou při otevření koordinátoru. Kontrola identity, integritní kontroly a ověření při podezření na poškození zůstávají součástí životního cyklu.

## Testy a výkon

Sady `updates`, `update-recovery`, `index-search`, `d1`, `c1`, `mapping`, `b1` a `check` prošly v Release pro Windows x64. Pokrývají nový engine, migraci, vynucený pád a opakovatelnou obnovu, retenci, slučování fronty, retry, sledování souborů, ekvivalenci indexů, regresi hledání, rozpočtů a historie C1. Zkoušky Shellu, jiných modulů a vizuální ověření leží mimo dopad knihovní změny.

Na menším katalogu klesl počet nově zapisovaných hodnot při 1 % změn z 19 000 na 190. Indexační část se v zaznamenaném běhu zkrátila z 6,78 s na 1,77 s. Shodný obsah vykázal nula nových hodnot, FTS položek a indexačních IPC bajtů. Na 600,4 MB s 100 000 produkty klesla při 1 % změn indexační část z 24 min 23 s na 5 min 49 s, počet nových hodnot z 1 900 000 na 19 000 a přírůstek použitých stránek z 1 541 MB na 48 MB. Během zápisu uspělo všech 235 kontrolních dotazů nad připnutou generací. [Doby jednotlivých etap, RAM, WAL a reprodukce](evidence/xml-feed-explorer-phase-e/README.md)

## Předání do review a následná integrace

Při změně XML jsou všechny bajty nadále čteny a indexační IPC přenáší i nezměněné hodnoty. Dluh výkonu spočívá zejména v kontrolách integrity, plném průchodu a úklidu postingů. Přesun může vyžadovat lokální kopii omezeného detailu, přestože hodnoty zůstanou sdílené. Historické snapshoty bez doloženého vlastnictví a data s aktivní referencí mohou ponechat cache nad cílem retence. Plné zablokování zápisu na svazku může posunout zápis auditu do obnovy. Odhad strategie je heuristika z posledních srovnatelných běhů a jednotlivá měření neurčují garantovaný čas.

API je připravené k posouzení pro F. Budoucí host musí svázat inicializaci a StopAsync s Lifetime, přesměrovat progres na UI vlákno a zpřístupnit rozhodnutí nad Review. Přechod do F podléhá nezávislému review E. XmlFeeds, XmlProcessing a párovaný worker tvoří vývojové předání bez schváleného samostatného vydání a bez změny verzí komponent.

## Změněné soubory

- `src/RadimHub.XmlFeeds` · Catalog.cs, FeedAcquirer.cs, FeedIndex.cs, FeedUpdates.cs, IndexCatalog.cs, IndexMaintenance.cs, IndexSearch.cs, IndexWorker.cs, Models.cs, UpdateCatalog.cs, UpdatePolicy.cs, UpdateScheduler.cs, WorkJournal.cs.
- `src/RadimHub.XmlProcessing` · IndexExtraction.cs.
- `tests/RadimHub.XmlFeeds.Tests` · HistoryHardening.cs, IndexChecks.cs, MappingChecks.cs, Program.cs, UpdateBench.cs, UpdateChecks.cs, UpdateRecovery.cs.
- `docs` · XML_FEED_EXPLORER_PHASE_E.md, XML_FEED_EXPLORER_PLAN.md, XML_FEED_INCREMENTAL_INDEXING.md, XML_FEED_INDEXING.md, XML_FEED_STORAGE.md, XML_FEED_UPDATES.md, XML_PROCESSING_ARCHITECTURE.md, evidence/xml-feed-explorer-phase-e/README.md.
