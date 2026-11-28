# XML Feed Explorer – předání fáze D

Výchozí revize je `6c3b53e6cd7b418cb1ef20e13fcbcc8b6d3678c4`. Větev `feature/xml-feed-indexing` přidává knihovní index a vyhledávání pro izolovaně zpracované XML. [API, schéma a provozní pravidla](XML_FEED_INDEXING.md) · [Cílené testy, výkon a reprodukce](evidence/xml-feed-explorer-phase-d/README.md)

## Výsledek pro review

| Oblast | Výsledek |
|---|---|
| Indexace | Structural, Selective, Semantic a Full sdílejí staging, rozpočty a ověřovací hranici. Sémantický výběr používá konkrétní potvrzenou revizi a uchovává obě reprezentace polí. |
| B-02 | Persistentní strukturální detail a lokátor (generace, ordinal) nebo (generace, cesta, occurrence). Čtení vybraného prvního, prostředního, posledního i dalších záznamů měří samostatný proces. |
| C1-03 | Samostatný RHI1 se 64bitovým účtováním, omezenými zprávami, Job Object, backpressure a nezávislým hashem. Měření sleduje skutečné rámcované bajty, oddělený peak hostitele i workeru. |
| Vyhledávání | Přesný text, prefix, tokeny, fráze, tokenové prefixy a volitelný trigram. Parametrizované filtrování XML cest, polí, kategorií a rozsahu feedů. Dávkové výsledky zachovávají pořadí a rozlišují neznámé pokrytí. |
| Životní cyklus | Jediný aktivní stav na feed, krátká transakce se srovnáním očekávané původní generace, připnutí mezi procesy a přímé čtení staršího detailu. Úklid zachová metadata pokusu. |
| Obnova | Skutečně zabitý producent stagingu, pád čtenáře, běžné zrušení, chybný poslední rámec a skutečné SQLITE_FULL mají vlastní kontroly. Předchozí aktivní generace zůstává přístupná. |

## Rozsah a rozhodnutí

XmlProcessing poskytuje obecný extraktor a sdílené typy protokolu. XmlWorker jej spouští až uvnitř procesní hranice. XmlFeeds vlastní katalog, SQLite, IPC klienta, výběr rozsahu, připnutí, publikaci a recovery. Stávající technologická kvalifikace z fáze 0 doložila podporu FTS5 a trigramu v použitém balíčku. Hodnoty výkonu v evidenci D pocházejí z indexační cesty této etapy.

Testovací výběr pokrývá nové rozhraní D a přímé konzumenty změněného rámcování, workeru a migrací katalogu. Regrese mapping a c1 kontrolují starší protokol, životnost procesů, mapování, historii a audit. Rozsáhlejší testy aplikace, vizuální kontrola UI, distribuční kvalifikace a benchmarky starších etap leží mimo dopad této knihovní změny. Scénář 600 MB současně poskytuje velkoobjemový IPC přenos a přibližně milion záznamů.

Verze XmlFeeds, XmlProcessing a XmlWorker zůstávají 0.1.0. Jde o vývojové předání ke schválení. Přidané funkce odůvodňují při samostatně schváleném vydání posouzení MINOR u všech tří komponent. Verze schématu katalogu 5, RHI1 a verze algoritmu 1 jsou samostatné identity formátů.

## Pro následující etapy

Fáze E může po nezávislém review použít BuildAsync, GenerationHistory, ActivateGeneration, RecoverIndex a DeleteGeneration jako stavební bloky. Musí rozhodnout o serializaci požadavků z více feedů, práci s diskovou rezervou, časování checkpointů a retenci obsahu, historických snapshotů i auditních řádků. Vysoce četné dotazy, komprese NTFS, hardware a rozložení skutečných dat mohou měnit latenci i velikost indexu. Fáze F má zobrazit expiraci výsledku, omezený detail a explicitní mapovací kontext strukturální historie.

## Změněné soubory

| Umístění | Soubory |
|---|---|
| src/RadimHub.XmlProcessing | IndexExtraction.cs, MappingWire.cs |
| src/RadimHub.XmlWorker | Program.cs |
| src/RadimHub.XmlFeeds | Catalog.cs, FeedIndex.cs, IndexCatalog.cs, IndexSearch.cs, IndexWorker.cs, MappingWorker.cs, WorkerClient.cs |
| tests/RadimHub.XmlFeeds.Tests | HistoryHardening.cs, IndexBench.cs, IndexChecks.cs, IndexSearchBench.cs, MappingChecks.cs, Program.cs |
| docs | XML_FEED_EXPLORER_PHASE_D.md, XML_FEED_INDEXING.md, XML_FEED_EXPLORER_PLAN.md, XML_FEED_MAPPING.md, XML_FEED_STORAGE.md, XML_PROCESSING_ARCHITECTURE.md |
| docs/evidence/xml-feed-explorer-phase-d | README.md, checks.txt, results.json |
