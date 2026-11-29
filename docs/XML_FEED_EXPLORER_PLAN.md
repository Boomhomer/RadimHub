# XML Feed Explorer – plán implementace

## Nálezy pro navazující etapy po B

- **B-01** má produkční implementaci v XmlFeeds a samostatném Windows workeru. [Evidence fáze B](XML_FEED_EXPLORER_PHASE_B.md)
- **B-02 a C1-03, D** mají implementaci persistentního detailu a samostatného protokolu RHI1. [Předání D](XML_FEED_EXPLORER_PHASE_D.md)
- **B-03, C/D** měřit kumulativní alokace CDATA na reálných feedech před rozhodnutím o optimalizaci.
- **B-04, F** připojit události AcquisitionProgress k UI vláknu. Název kořene je předběžný, úspěch přijmout až po návratu AcquireAsync.
- **B-05 a B1-05, C** přímý text i XPath string-value mají explicitní režim a test smíšeného obsahu. Izolovaný worker podporuje omezený přenos struktur a mapovaných výsledků přes RHM2. D má spotřebovat předběžné záznamy ve staging transakci a potvrdit je po ověření Completion. [Předání C](XML_FEED_EXPLORER_PHASE_C.md)

| Etapa | Závislost | Rozsah a výstup | Kritérium přijetí |
|---|---|---|---|
| 0 Foundation & Technology Validation | kompatibilní main | izolovaná konzolová sonda, měření, model úložiště a rozhodnutí | reprodukovatelné 600 MB a 1 GB, funkční FTS5 ve win-x64 balíčku, nezávislé review |
| A Universal XML Engine | schválená 0 | net10.0 knihovna XmlProcessing a její testy, omezený proud událostí, profil, stránkovaný náhled, hash a lokátor | dokument bez známého schématu včetně dokumentu bez opakování, UTF-8/16, dlouhé hodnoty, kvóty a zrušení v regresních testech |
| B Feed Sources & Library | A | XmlFeeds a testy, registrace, skupiny, pořadí zdrojů, snapshot, lokální/UNC/HTTPS/HTTP/ZIP/GZIP adaptéry | změna souboru během kopie, odpojení, poškozený archiv, přesměrování a limit dekomprese nezveřejní neúplný snapshot |
| C Mapping & Schema Diff | A, B, B1 | knihovní API mapování, koncepty, potvrzené revize, katalog kategorií, historie, kompatibilita a izolované IPC | ověřit namespace, volitelnou absenci, hranice XPath a IPC, průchody 50/600 MB a nezávislé review |
| D Index & Search Engine | A–C | čtyři režimy indexace, přesné/prefixové/fulltext a dávkové dotazy, lokátor výsledku | globální dotaz nad aktivními generacemi, stránkování stabilní při přepnutí, otestované duplicity a více hodnot, kvóty při plném indexu |
| D1 Index & Search Hardening | D | počty záznamů a výskytů, pokrytí dotazů, předání profilu C1, diskové a stránkové rozpočty, měření otevření | cílené regrese, plány SQLite, menší výkonové měření a nezávislé review |
| E Update Engine | B–D1 | ruční a plánované úlohy, rozsah jeden/výběr/skupina/vše, staging a úklid | paralelní požadavky na feed se sloučí, pád v každém bodě obnoví konzistentní stav, stará generace dostupná při chybě |
| E1 Update Engine Hardening | E | rozpočty kontroly, potvrzování souborových signálů a zrušitelná retence | cílené regrese a nezávislé review |
| F1 Module Foundation & UI Shell | E1 | registrace, modulová identita, navigace, přehled a životnost plánovače | bezpečné zavření, UI bez blokování, oba motivy, DPI a snímky Hero/Background/Compact |
| F1.1 Unified Module Layout & Sidebar | F1 | společná šířka, branding, motiv a navigační stavy v Controls pro všechny tři moduly | nezávislé review a uživatelské schválení šesti snímků a sestavení win-x64 |
| F2 Feed Library & Update Management | schválená F1.1 | registrace zdrojů, skupiny, pravidla aktualizací, fronta a historie | práce nad skutečným katalogem a správa pokusů přes E1 |
| F3 Universal XML Viewer | F2 | virtuální strom, tabulka a XML zdroj | velké dokumenty lze stránkovat a přejít na zdrojový záznam |
| F4 Visual Mapping Editor | F3 | editor revizí a kontrola kompatibility | lze ověřit změnu struktury a zvolit kontext mapování |
| F5 Search & Record Detail | F3–F4 | hledání, stránkování a detail záznamu | úplnost pokrytí je viditelná a výsledek lze dohledat ve zdroji |
| F6 UI Hardening & Polish | F1–F5 | dostupnost, malé rozměry, výkon, obnovitelnost a sjednocení rozhraní | cílené ověření běžných pracovních postupů i hraničních stavů |
| G Analytics & Export | C–F6 | statistiky, duplicity podle zvolených polí, porovnání generací/feedů, export XLSX/CSV/XML a JSON záloha/obnova | počty a vícenásobné hodnoty souhlasí, textové kódy drží nuly, CSV/XLSX neaktivují vzorce ze vstupu, import ověří verzi a reference |
| H Release Candidate | A–G | audit distribuce, licence, migrace, regresní a výkonová kvalifikace, uživatelský návod | spuštění na čistých Windows x64 pod standardním účtem, obnova zálohy, konečná vizuální kontrola, schválené vydání a changelog |

Implementace a stav kvalifikace E jsou v [předání aktualizačního enginu](XML_FEED_EXPLORER_PHASE_E.md). Následující požadavky byly vstupem do této etapy.

E použije idempotentní ObserveGeneration a bude koordinovat jeho opakování po pádu s aktivací. Retenci fyzických snapshotů předchází evidence dostupnosti a zkoušky zámků, společných hashů a obnovy. Pro přesnější odhad místa má E zaznamenat samostatné statistiky odpovídající generace téhož feedu a porovnat predikci se skutečným přídělem stránek. E/F budou sdílet prvotní ověření katalogu v rámci života modulu. F musí umět zobrazit neúplné pokrytí a vynechané hodnoty a pokračovat i po krátké stránce. [Předání D1](XML_FEED_EXPLORER_PHASE_D1.md)

E1 ověřuje kontrolu HTTP bez stagingu, zachování souborových změn při běžící aktualizaci a zrušení údržby po potvrzené aktivaci. Návrh budoucího úsporného IPC zůstává samostatným tématem. [Předání E1](XML_FEED_EXPLORER_PHASE_E1.md)

UI strukturální historie ve fázi F má výslovně vybírat mapovací kontext přechodu a používat ChangesForRevision. Souhrnný výběr podle pořadí UUID zůstává pouze historickou projekcí katalogu.

Produkční projekty jsou `src/RadimHub.XmlProcessing`, `src/RadimHub.XmlFeeds`,
`src/RadimHub.XmlWorker` a `src/Modules/XmlFeedExplorer`. Shell registruje
WinForms modul s ID `XmlFeedExplorer`, API 1 a verzí z jeho sestavení.
ModuleContext poskytuje kořen dat, TaskService a token životnosti.
[Předání F1](XML_FEED_EXPLORER_PHASE_F1.md)

[Architektura](XML_PROCESSING_ARCHITECTURE.md) · [Úložiště](XML_FEED_STORAGE.md) · [Rozhodnutí fáze 0](XML_FEED_EXPLORER_PHASE_0.md)
