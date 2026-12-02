# XML Feed Explorer – předání fáze C

Větev `feature/xml-feed-mapping` vychází ze schválené revize B1 `7dcc299e6fbd32bbeade1f77bc43782ac8fe273a`. Výstupem je mapování nad izolovaným snapshotem, katalog revizí a strukturální historie pro budoucí Update Engine. [Mapovací API a příklady](XML_FEED_MAPPING.md) · [Výsledky testů](evidence/xml-feed-explorer-phase-c/README.md)

| Součást | Výstup pro konzumenta |
|---|---|
| XmlProcessing | Návrhy kandidátních záznamů, allowlist relativních selektorů, eventový MappingSink, izolovaný XPath fallback po kontrole rozpočtu, originály a oddělené transformované hodnoty. |
| XmlFeeds | Katalog kategorií, návrhy relativních polí, koncepty, potvrzení, přenos profilu mezi feedy, samostatná identita strukturálního profilu, pozorované změny a report kompatibility. |
| XmlWorker | Operace Structure, Preview a Extract. Profil a každý záznam opouštějí worker v omezených fragmentech verzovaného RHM2. |
| Hostitel | Omezená fronta, kontrola rámců, pořadí, kvót, výzvy, výsledných počtů, SHA-256 a skutečného ukončení procesu. V předběžné fázi může výsledek spotřebovat například rozpracovaná transakce. |

## Rozhodnutí důležitá pro review

- Přímý text elementu a XPath string-value mají samostatnou volbu. Hodnoty zůstávají v původní XML normalizované textové podobě i při neúspěšné interpretaci. Potvrzení mapování vyžaduje uživatelův výběr skutečné elementové cesty v profilu daného feedu.
- B1-05 má produkční cestu přes stejný job, watchdog a spojené IPC úlohy jako akvizice. Pomalý spotřebitel zpomalí worker. Úspěch operace vznikne až po EOF, shodě hashe, exitu a ukončení pump. Ochranu práv souborového systému zajišťuje stávající hranice uživatelského účtu.
- Schema Diff popisuje pozorované změny s mírou závažnosti, důvodem, nejistotou a vazbou na pole. Pro rozhodnutí o budoucí aktivaci se použije také kompatibilita vůči konkrétním bajtům a konkrétní potvrzené revizi. Dostupnost volitelných elementů může přirozeně kolísat.
- Nové katalogové tabulky vznikají transakční migrací 2 → 3. Četnost opakovaných akvizic se eviduje odděleně od unikátního obsahu. Konfigurační export odděluje volitelnou historii a odstraňuje vzorky hodnot. [Model úložiště](XML_FEED_STORAGE.md)

## Připravenost na D

Pro návrh indexu jsou k dispozici stabilní klíče pole, revize, snapshotu a záznamu, stream předběžných výsledků, závěrečná verifikace i report kompatibility. Po nezávislém schválení může D použít tento kontrakt pro zápis do neveřejné rozpracované generace. D bude muset vyřešit rollback spotřebitele při chybě, rozpočet velmi hustých výsledků a životnost připnutých čtenářů během výměny generace.

Rozpočet 128 MiB na odpověď ve výchozím nastavení omezuje také celkový počet prakticky přenositelných hodnot. Pro hustší feed vrátí zpracování diagnostiku. Náhled velkého kořene s XPath fallbackem může přesáhnout rozpočet jednoho záznamu. Události dosud nepokrývají všechny konstrukce XPath 1.0. Benchmark používá syntetické, dobře komprimovatelné záznamy a lokální soubor. Kvalifikace nestandardních produkčních feedů zůstává součástí integrace.

Etapa přidává funkce knihoven XmlProcessing, XmlFeeds a workeru. Samostatné vydání komponent nebylo schváleno, proto jejich projektové verze zůstávají 0.1.0. Při příštím vydání odpovídá nové funkcionalitě zvýšení MINOR. Verze katalogu a IPC se změnily nezávisle. Předání končí nezávislým review fáze C.
