# HV-01B – Cílová architektura Harvesteru

Harvester je transakčně evidovaná dávka s odděleným nalezením zdrojů, plánem výstupů a závaznou publikací jednotlivých souborů. Formát SORT, EPREL, rozhodnutí uživatele a evidence výsledků jsou doménové politiky. Referenční Python běží samostatně jako zdroj testovací evidence. V distribuci je C#/.NET 10 a povinný Microsoft.Playwright, kompatibilní driver a Chromium. Browser procesy vznikají jen podle potřeby. Schválená rozhodnutí vede [registr HV-01L](HARVESTER_DECISIONS.md).

## Projekty a závazný směr referencí

| Projekt | Cíl a obsah |
| --- | --- |
| `src/Modules/Harvester/RadimHub.Harvester.csproj` | `net10.0-windows`, WinForms, x64 v distribuci Shellu. `HarvesterModule`, prezentační model, schránka, dialogy, adaptér ITaskService, motiv a layout. |
| `src/RadimHub.Harvester.Engine/RadimHub.Harvester.Engine.csproj` | `net10.0`, provozní kvalifikace Windows x64. Doména, orchestrace, import, provider registry, retry, persistence, browser port a jeho implementace. Interní třídy po složkách `Input`, `Planning`, `Sources`, `Execution`, `Persistence`. Testuje se bez Shellu. Runtime adaptéry se injektují a lze je nahradit testovacími implementacemi. |
| `src/RadimHub.FileTransfers/RadimHub.FileTransfers.csproj` | Doporučený sdílený `net10.0` projekt HV-02. Síťový transport založený na vyčlenění interního `DownloadNetwork`, bez typů obrazů, doménového routingu, SQL nebo UI. Druhý doložený konzument je ImageDownloading. |
| Testy | Testy Engine (syntetické response/stream, dočasná úložiště, Windows IO), cílené regresní testy změněných sdílených cest a samostatný WinForms harness. Vytvářet podle implementačních bloků. |

```mermaid
flowchart TD
    Shell["Shell / hostitelská kompozice (HV-10)"] --> Module["Harvester (WinForms)"]
    Shell --> Integration["Integration / registrace a recovery"]
    Module --> Contracts
    Module --> Controls
    Module --> Engine["Harvester.Engine"]
    Engine --> Transfers["FileTransfers"]
    ImageDownloading --> Transfers
    ImageDownloading --> ImageProcessing
    ImageDownloading --> FileNaming
    Engine --> ImageProcessing
    ImageProcessing --> FileNaming
    Engine --> FileNaming
    Engine --> Storage
    Engine --> Profiles
    Profiles --> Storage
    Integration --> Backup
    Integration --> Restore
    Engine -. "budoucí port hostem dodaných primitiv ZIP" .-> Archive["Kandidát z SPB-V2-02"]
```

Šipky jsou zamýšlené přímé reference nebo explicitně označený volitelný port. Síťová knihovna nemá závislost na ImageDownloading. Adaptér zálohy/obnovy je sestaven v Shellu/hostitelské integraci z doménových exportních a validačních rozhraní Engine a připojen do existujícího registru. Engine neodkazuje na Integration, Backup, Restore ani Contracts. Autentizační stav žije pouze v aktuální aplikační relaci. Host poskytne oprávnění k zápisu a přístup ke koordinaci obnovy přes injekci. Browser, úložiště, Open XML a parser jsou implementace portů uvnitř Engine, bez projektu pro každý port.

## Odpovědnosti, data a ověření

| Komponenta | Vstup → výstup, vlastník a životnost | Chyba a izolovaný test |
| --- | --- | --- |
| WinForms modul / presenter | Na UI vlákně mapuje příkazy a stránky pracovního seznamu na Engine, převádí události na viditelné výsledky, vlastní pouze ViewState. Obnovitelné otevření modulu s `ModuleContext`. | Očekávaná validace je vidět u buňky, busy stav nabídne zrušení. Harness se stub Engine, verifikace DPI, obou motivů, klávesnice a zavření. |
| Import, pracovní seznam a validace | Schránka nebo XLSX → nezměněný importní návrh/cell provenance → revizovaný pracovní seznam, jehož autoritu drží `IWorkspaceStore`. Validátor vytváří neměnné chyby a upozornění pro konkrétní revizi. | Konflikt revize znamená nový náhled. Fixtures kombinací hyperlinků, nul, formátů a vad. |
| Plánovač dávky | Z ověřené revize a profilu vytvoří `BatchPlan`, identifikátory zdrojových a sdílených požadavků, klíče pro konflikty, EPREL plán. `OutputPlan` zamrazí až discovery. Obě fáze jsou verze immutable dat pro jeden běh. | Konflikt je explicitní součást plánu. Test čistými hodnotami a permutacemi dokončení. |
| Router a adaptéry | Zamražený katalog a URL → RouteMatch → uspořádaný manifest assetů s odkazy na transport. Router je čistý a dlouho žijící, adaptéry jsou bezstavové či per session. Platformové parsery přijímají dokument a kontext bez I/O, poskytovatel vlastní rozhodnutí o fallbacku. | Rozlišení Nepodporováno, Vyžaduje relaci, Empty/NoMatch, Selhání a Neúplné discovery. Offline pozitivní/negativní případy pro každý profil. |
| Přenos, session a browser | Transport vlastní pooly spojení, dočasný download a metriky. Session broker vlastní izolované credential leases a cookie jary. Browser je líný, po provider/tenant/account/trust scope, kontext pro úlohu nebo interaktivní relaci. Uzavírá se před koncem scope. | Síťová/politická chyba, nedostupný runtime či expirovaná relace s akcí pro uživatele. Test časem, DNS/socket a HTTP stuby. Browser runtime později zvlášť. |
| Shared transfer a staging | Přenos otevře datový stream v omezeném budgetu. Stage drží zapečetěný soubor, hash, typ a délku pod interním ID. Jeden lease s referenčním počtem do ukončení fan-outu. Archiv rozšiřuje manifest před plánováním názvu a vlastní podstrom stagingu. | Neúplný přenos nebo chybný manifest se neoznačí jako zapečetěný. Simulace výpadků, disk full, symlinků, limitů a cleanup. |
| Obrazový adaptér | Ověřený staged asset + snapshot politiky → staged JPEG nebo typovaná chyba. Kodek a jeho native admission vlastní ImageProcessing. Raw data zůstávají po validaci odděleně. | Test geometrie/pixelů, velikostí, metadat, CMYK a chyby bez finálního zápisu. |
| EPREL adaptér | Validní registrace + dva typy → dokumentové výsledky, deduplikace a konflikty v plánovači. Samostatný kontrakt zpracování i pokusů. | Fiktivní server, selhání jednoho dokumentu, konflikt čísel, žádná změna URL větve. |
| Plán jmen a publisher | Seřazené logické použití assetů a schválený kořen → immutable plán → rezervace → publikační výsledky. Publisher drží připnutí kořene a kontrolu cílového svazku. | Kolize, fail-before-commit, nejistý commit a cancel. Záměna cílové cesty a concurrent-writer harness v temp adresáři. |
| Orchestrace | Jeden aktivní běh na pracovní prostor. Načítá snapshot, řídí fronty a budget, checkpointy a průběh. Po zrušení zastaví nový příjem, doběhne nevratný krok, sesbírá a uzavře leases, uloží konečný stav. | Deterministický virtuální čas, zrušení ve všech fázích, bounded queues, zotavení po pádu. |
| Historie, retry a nastavení | Úložiště vlastní evidenci pokusů, protokol publikace a vazbu parent/child. Retry planner vytvoří nový běh ze snapshotu pod novým kořenem a načte minimální chráněný kontext. Profily mají vlastní schéma a revizi. | Nedostupný klíč či expirovaný odkaz → nové přihlášení/obnovení odkazu. Restore test bez UI, retence a ochrana minulých dat. |

## Životní cyklus

1. UI validuje a uzamkne očekávanou revizi. Engine perzistuje snapshot a identitu běhu. Přidělí výstupní kořen a stav `Discovering`.
2. Před prací vyžadující browser se vyhodnotí preflight HV-R12. Bezpečné úlohy bez browseru mohou pokračovat samostatně. Discovery všech zdrojů produkuje manifesty v libovolném časovém pořadí. Staging během discovery je možný k rozpoznání souboru, cloud stromu či obsahu archivu. Bariéra pro jména má význam podle cílového jmenného prostoru. Před publikací se zjišťují EPREL konflikty.
3. Stabilní pořadí přiřadí sloty rolím. Přenosy a konverze běží omezeně a paralelně. Publikace z dokončeného stagingu respektuje rezervovaný cíl a žurnál. Výsledky se zobrazují průběžně i během čekání na bariéru.
4. Výsledek agreguje výsledky assetů, zdrojů a dokumentů. Core dostane sanitizovaný skalární průběh. Při zrušení přes `ITaskService.Cancel` se do Engine předá hostitelský token propojený s lifetime modulu. `PrepareCloseAsync` ukládá draft, shutdown očekává skutečný drain. `Dispose` uvolňuje již ukončený kontext.
5. Úložiště drží immutable původní plán a svázanou historii. Podezřelou nedokončenou publikaci klasifikuje recovery podle důkazů. Retry je nový plánový běh.

Python worker by vyžadoval protokol pro relace, kompatibilní serializaci plánů, oddělené balení a další kvalifikaci zrušení a zabezpečení. Doporučený první nativní řez je syntetická galerie/přímý soubor → manifest → staging → zkušební publikace. Poté postupné rozšíření katalogu a služeb po kvalifikovaných mechanismových skupinách. [Datový model](HARVESTER_DATA_MODEL.md) · [Roadmapa](HARVESTER_ROADMAP.md)

Prezentační standard pro HV-07 a HV-10 používá technické ID `Harvester`, sekce Pracovní seznam, Výsledky, Historie, Podporované zdroje a Nastavení. `ModuleSidebar`, `ModuleBrandHeader`, `ModuleNavigationItem` a Fluent controls přebírají rozměry z `ModuleLayoutTokens`. Jedna identita v `src/Shared/VisualIdentity` pokrývá Hero, Background a Compact. `WorkspaceBackdrop` používá skutečně volný prostor a při plném seznamu ustoupí obsahu. Motiv ani změna DPI nesmí ztratit editaci nebo pozici mřížky. Před dokončením změn UI doložit obrazovky v obou motivech při 100/125/150/200 % DPI, minimální rozměr, plný pracovní obsah, kontrast, klávesnici a bezpečné zavření. [Designový standard](MODULE_DESIGN_GUIDELINES.md)
