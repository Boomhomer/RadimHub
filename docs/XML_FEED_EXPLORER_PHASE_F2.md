# XML Feed Explorer – F2 Feed Library & Update Management

F2 přidává správu registrovaných feedů, zdrojů, skupin, aktualizací, review a uchovávaných dat. Aplikace používá katalog a plánovač vytvořené při inicializaci modulu podle F1. Knihovna a Úlohy zobrazují data katalogu a skutečnou frontu plánovače.

## Ovládání

- Knihovna má virtuální tabulku, řazení, vícenásobný výběr, vyhledávání podle názvu či cesty nebo URL a filtry podle skupiny a stavu. Skupiny ukazují počty feedů včetně voleb Všechny a Bez skupiny. Při odstranění skupiny se odebere členství.
- Feed lze pouze uložit, uložit s kontrolou nebo uložit s aktualizací při změně. Editor umožňuje více skupin a zdrojů, změnu pořadí a volbu fallbacku. Úprava zdroje zachovává identitu feedu a upravovaného zdroje.
- Editor zdrojů podporuje lokální a UNC soubory, složky a vzory názvů, HTTP(S), ZIP s volitelným výběrem položky a GZIP. Pro HTTP(S) nabízí konfiguraci důvěry, přesměrování, IP adres, Basic, Bearer a neveřejných částí adresy.
- Nabídka aktualizací podporuje jednotlivé feedy, výběr, skupinu, neskupinové feedy a celý katalog. Zpřístupňuje `Check`, `IfChanged`, `Fetch`, `Reindex` a `Full`. Pokud má rozsah různě připravené feedy, operace použije způsobilé feedy a nahlásí počet přijatých požadavků z celého rozsahu. Kapacita, deduplikace a priority jsou odpovědností plánovače.
- Detail obsahuje obecné údaje, zdroje, aktualizace, indexaci, historii a úložiště. Aktualizace rozlišují platnou a kandidátní generaci. Historie načítá nejvýše 80 položek pro každý typ a umožňuje otevřít detail s kopírovatelnou diagnostikou.
- Úlohy zobrazují skutečné čekající a probíhající operace, aktuální etapu, počet získaných bajtů, pokud je k dispozici, a nejvýše 60 nedávných dokončených pokusů. Pokud není známý celkový rozsah práce, je indikátor neurčitý. Zrušení používá identifikátor fronty plánovače.
- Přehled nabízí odkazy do Knihovny, na feedy vyžadující pozornost a do Úloh. Nastavení modulu ukládá poslední otevřenou sekci a vybranou skupinu. Soubory s novějším schématem se zachovají. Vyhledávání, filtr stavu a úpravy tabulky platí pro dobu otevření modulu.

## Aktualizace, indexace a bezpečnost

Plánovač běží po inicializaci XML Feed Exploreru po dobu spuštění RadimHubu. Během přepnutí modulu pokračuje stejná instance. Interval, minimální prodleva, opakování, otevření modulu, změny lokálního souboru či složky a retence používají hodnoty `UpdatePolicy`. Podrobnosti o skutečně podporovaných zdrojích sledování obsahuje [E](XML_FEED_EXPLORER_PHASE_E.md).

`Structural` ukládá strukturu a lokátory. `Selective` vyžaduje kanonické cesty, `Semantic` potvrzenou revizi mapování stejného feedu a `Full` zpracovává všechny hodnoty za cenu delšího běhu a větší spotřeby místa. Historie dostupnosti snapshotu, výsledky pokusu a aktivní generace se zobrazují samostatně. Nula je zobrazena pro známou nulovou hodnotu.

Zdroje čekající na schválení nelze použít bez explicitního potvrzení konfigurace v detailu. `FeedCatalog.ApproveSource` ověřuje revizi. Citlivé údaje zůstávají v existujícím úložišti chráněném DPAPI aktuálního uživatele Windows. Běžné řetězce URL neobsahují pověření ani neveřejné parametry. Diagnostika převádí známé kódy na uživatelské popisy a vynechává surová chybová hlášení. Získávání a indexace nadále používají bezpečnostní vyhodnocení B1, stávající rozpočty a izolovaný worker s přiloženým runtime.

Review a úklid procházejí existujícími kontrolami katalogu. Schválení opět ověřuje kandidáta, snapshot a revizi dle backendu. Odmítnutí označí pokus a přenechá kandidáta retenci. Odstranění registrace využívá kontrolu revize a je dostupné u feedu bez uchovávané generace a bez práce v plánovači. Historickou generaci lze odstranit, pokud ji katalog dovolí odebrat. Ruční úklid může odebrat opuštěný snapshot s doloženým původem pouze při splnění ochranných podmínek backendu. Údaje o velikosti v detailu popisují dostupná XML a mohou zahrnovat sdílený snapshot.

## API a vizuální integrace

| Oblast | Integrace |
| --- | --- |
| Katalog a zdroje | `Load`, `LoadGroups`, `SaveGroup`, `RemoveGroup`, `ApproveSource`, existující validace katalogu, `FeedAcquirer` a `SecretVault` |
| Metadata knihovny | Nové `ReadLibrary`, `ReadFeedNames` a `ReadGeneration` poskytují katalogová metadata bez skenování záznamů indexu nebo XML |
| Historie a úložiště | `UpdateStatus`, `UpdateHistory`, `GenerationHistory`, `Revisions` a nové `AcquisitionHistory`, `RecentUpdates` a `ReadStorage` |
| Ukládání | Nové `ConfigureFeed` ukládá revizní změnu konfigurace, skupiny a politiku v jedné transakci nad stávajícími zápisy. Přidává B1 schválení pro změněnou citlivou konfiguraci |
| Aktualizace | `UpdateScheduler.Enqueue`, `Queue`, `Progress` a `Cancel`. Nové nepovinné `UpdateQueueItem.Attempt` propojuje skutečný pokus a hlášenou etapu. Ruční požadavky a delší ruční operace jsou evidovány ve správě úloh Shellu |
| Review a ochrana dat | `AcceptReviewAsync`, nové `RejectReview` se záznamem rozhodnutí a kontrolou při aktivaci, nová tenká rozhraní plánovače pro review, `MaintainFeedAsync` a `RemoveRegistration`. `DeleteGeneration` chrání používaná data |

Pracovní plocha používá `ModuleSidebar`, `ModuleBrandHeader`, `ModuleLayoutTokens`, `ModuleIdentity` a sdílené Fluent ovládací prvky. Tabulky využívají nativní WinForms DataGridView ve virtuálním režimu s barvami `ControlTokens`. Hlavní tabulka má plnou šířku pracovního panelu. Detail je dialog s nezávislou šířkou. Načtení katalogu běží mimo vlákno UI a výsledek detailu se vztahuje k aktuálnímu výběru.

## Ověření a hranice etapy

Změny se týkají XML Feed Exploreru a uvedených integračních bodů katalogu a plánovače. Cílený scénář vychází z malých izolovaných XML souborů a spouští publikovaný Shell včetně workeru. Postup a nová evidence jsou v [evidenci F2](evidence/xml-feed-explorer-phase-f2/README.md).

F2 přebírá kvalifikaci akvizice a bezpečnosti z [B](evidence/xml-feed-explorer-phase-b/README.md) a [B1](evidence/xml-feed-explorer-phase-b1/README.md), mapování a struktury z [C](evidence/xml-feed-explorer-phase-c/README.md) a [C1](evidence/xml-feed-explorer-phase-c1/README.md), indexace a distribuce z [D](evidence/xml-feed-explorer-phase-d/README.md) a [D1](evidence/xml-feed-explorer-phase-d1/README.md), plánovače z [E](evidence/xml-feed-explorer-phase-e/README.md) a [E1](evidence/xml-feed-explorer-phase-e1/README.md) a životního cyklu a layoutu z [F1](evidence/xml-feed-explorer-phase-f1/README.md) a [F1.1](evidence/xml-feed-explorer-phase-f1-1/README.md).

Rozsah F2 vynechává kompletní regresi RadimHubu, ostatních modulů, F1 a XML backendu, opakovanou kvalifikaci izolovaného workeru i velké benchmarky. Síťová část nové evidence se omezuje na správu konfigurace a lokální schválení fiktivního HTTPS zdroje. Skutečné externí připojení, UNC a archivní formáty vycházejí z dřívější kvalifikace. Historie pracuje s omezeným počtem nejnovějších položek. Vizuální mapování, prohlížeč XML, vyhledávání v indexovaných záznamech a analytika zůstávají v navazujících etapách.

Lokální kandidát je ve `artifacts/current/RadimHub.Shell.exe` s izolovaným workerem v podsložce `XmlWorker`. Změny představují podklad pro technické review a schválení vzhledu. Čísla verzí Shellu a modulu zůstávají v této etapě stejná, vydání nebylo součástí zadání.
