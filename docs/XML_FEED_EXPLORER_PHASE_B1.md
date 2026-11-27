# XML Feed Explorer – B1, opravy knihovny feedů

Výchozí revize je `37e340f72193ba3e730473418e529c63babc1bbc` na větvi `feature/xml-feed-library`. Předmětem předání je hostitelská knihovna XmlFeeds, její cílené regrese a smlouva pro následující etapu. [Reprodukce a výsledky](evidence/xml-feed-explorer-phase-b1/README.md)

| Nález | Vypořádání | Důkaz a hranice |
|---|---|---|
| B1-01 | Timeout nebo požadavek na zrušení uzavře Windows job. Úloha čeká na exit dítěte, obě IPC operace i návrat uživatelského callbacku. Živý průběh poskytuje samostatný WorkerProgress. | Test získá PID z živého procesu, ověří jeho exit při zrušení u plné pipe i po deadlinu. Blokovaný callback drží úlohu otevřenou již po zániku dítěte. Délka hostitelského cleanupu závisí i na OS. |
| B1-02 | Import ověří definice lexikálně a uloží požadované bezpečnostní výjimky jako čekající. Adaptér vyžaduje místní schválení. Při každém spojení ověřuje konkrétní IP a origin. | HTTP server před schválením obdržel nula požadavků. Test zahrnuje opakovaný import, editaci čekajícího feedu, neplatnou revizi, změnu cíle, UNC, nezávislá oprávnění a změnu DNS adresy. Fyzické SMB zůstává integračním testem. |
| B1-03 | SaveFeed drží stabilní SourceId a mění priority v rámci transakce. Validátory zůstávají u totožné definice zdroje. Změna URL, tajné vazby, způsobu získání obsahu, důvěry nebo identity je zneplatní. | Server pozoroval jedno HTTP 200 a dvě odpovědi 304 po editacích. Test kontroluje také odmítnutí commitu se starou revizí. Konzervativní porovnání může vyvolat obnovu i po ekvivalentním přeuspořádání seznamu povolených originů. |
| B1-04 | Žurnál dokládá vlastnictví Windows identitou otevřeného souboru. Recovery porovná katalog, identitu i hash. Poškozená vlastní publikace končí v dohledatelné karanténě. | Test zahrnuje pád akvizičního procesu, přerušení po přesunu do karantény, cizí soubor pod původním jménem, starou značku, opravu sdíleného objektu a chybějící objekt. Neurčený původ vyžaduje ruční rozhodnutí. |
| B1-05 | Architektura C vyžaduje verzované rámce pro strukturální profil a fragmenty hodnot, omezené alokace a ověření před publikací. Zpracování nedůvěryhodného XML patří do workeru. | Výstupem je specifikace požadavků. Implementace a zkoušky budoucího protokolu patří do fáze C. [Architektura](XML_PROCESSING_ARCHITECTURE.md) |

## Kontrakt workeru

Volající předává stabilní bajty od aktuální pozice konkrétního čitelného a seekovatelného MemoryStream nebo FileStream nad pojmenovaným souborem na pevném lokálním svazku. Po dobu vrácené úlohy stream ani podkladové bajty nemění, nepřepozicuje a nezavírá. Po dokončení, včetně výjimky, může stream znovu použít nebo zavřít. Vlastní implementace Stream jsou odmítnuty před spuštěním dítěte.

Pro živý náhled vytvoří volající jeden WorkerProgress na operaci a čte z něj ProvisionalRoot a Bytes. Při dalším pokusu o validaci se stav vynuluje. Název kořene platí předběžně, potvrzení přináší až ověřený závěr. Kompatibilní callback pro fázi Validating dostane stav po ukončení workeru a spojení jeho úloh. Callback může operaci prodloužit také v ostatních fázích akvizice. Má se rychle vrátit a při zpracování pod lease nesmí synchronně čekat na další operaci vyžadující stejný lease.

WorkerTime určuje okamžik požadavku na ukončení jobu. Uživatel dostane OperationCanceledException při vlastním zrušení nebo TimeoutException při vypršení času workeru z přímého AnalyzeAsync. Klasifikaci chyb a fallback na úrovni AcquireAsync nadále řídí akviziční politika. Hostitel před dokončením pozoruje i chyby obou pipe. Pomalý systémový I/O, plánování a callback mohou oddálit návrat. Job běží pod stejným uživatelským účtem.

## Obnovení důvěry v budoucím UI

1. Importuj veřejný JSON. Import kontroluje data bez DNS, dotazování mapovaných disků, rozbalování krátkých názvů Windows nebo otevírání zdrojů. Pro přenos citlivých údajů slouží místní DPAPI obálky.
2. U čekajícího zdroje zobraz konkrétní adresu nebo UNC, výjimku pro HTTP, povolené originy, schválené IP, režim autentizace a revizi definice. Samotné uložení formuláře čekající oprávnění neaktivuje. Úprava definice vyžaduje nové načtení revize před potvrzením.
3. Po vědomém místním potvrzení zavolej `ApproveSource(feedId, sourceId, reviewedRevision)`. U privátního DNS jména je nutné schválit konkrétní adresy v TrustedAddresses. Přímá privátní IP v URL je sama připnutým cílem. Privátní redirect musí být povolený origin s explicitní IP. Každý navazovaný socket ověřuje cílovou adresu. Změna DNS mimo schválené piny připojení zastaví.
4. Teprve potom spusť akvizici. Při povoleném fallbacku lze čekající zdroj přeskočit. Totožný již schválený zdroj stejného feedu a SourceId může obnovit lokální vazbu i při importu exportu bez SecretId. Změněný zdroj z importu tuto vazbu nepřevezme. Pro autentizovaný zdroj po čisté obnově je třeba připojit místní secret.

Schéma katalogu přechází transakčně z 1 na 2. U citlivých definic z verze 1 nelze rozlišit původ souhlasu. Migrace u nich vyžádá nové potvrzení a zachová poslední úspěšný snapshot. Obsluha starých značek a pravidla karantény jsou v dokumentaci úložiště. [Úložiště a migrace](XML_FEED_STORAGE.md)

## Verze a předání

XmlFeeds obsahuje opravu před prvním vydáním. B1 je předání k review bez schváleného vydání komponenty, proto zůstává projektová verze 0.1.0. Schéma katalogu má vlastní verzi. Kód parseru, samostatného workeru ani distribuovaných modulů se nezměnil. O zahájení C rozhodne nezávislé review.
