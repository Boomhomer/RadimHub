# Architektura RadimNexus (RadimHub)

Dokument popisuje aktuální architekturu platformy RadimNexus (stav po modernizaci platformy PLAT / RH-010, prosinec 2026).

## Zobrazovaná identita a registrované moduly

Uživatel vidí aplikaci jako **RadimNexus** a jejích **9 vydaných modulů** pod zobrazovanými názvy (`ModuleInfo.Name`), zatímco technické názvy projektů, assembly, namespace, ID modulů, komponent záloh a datových složek zůstávají stabilní (`RadimHub.*`):

| Zobrazovaný název | Technické ID modulu | Projekt | Hlavní role |
| --- | --- | --- | --- |
| **Pathfinder** | `Rozcestnik` | `Rozcestnik.Module` | Rychlé odkazy, skupiny a složky |
| **Prism** | `ImageConverter` | `ImageConverter.Module` | Dávková konverze a úpravy obrázků |
| **Synapse** | `XmlFeedExplorer` | `RadimHub.XmlFeedExplorer` | Velké XML feedy, indexace, porovnání, kvalita, export |
| **Calendar** | `Kalendar` | `RadimHub.Kalendar` | Poznámky, časované a vícedenní události |
| **Memoir** | `Memoir` | `RadimHub.Memoir` | Poznámkové bloky, stránky a připnutá nástěnka na Domů |
| **Mastermind** | `Mastermind` | `RadimHub.Mastermind` | Myšlenkové mapy, diagramy, obsah uzlů, styly a šablony |
| **Singularity** | `ArchiveTool` | `RadimHub.ArchiveTool` | Nativní ZIP/ZIP64 komprese, extrakce, prohlížení a ověření |
| **Heritage** | `Archivist` | `RadimHub.Archivist` | Katalog pohlednic a dokumentů, vícestránkové dokumenty, mapy, tisk, záloha médií R4 |
| **Scribe** | `PdfConverter` | `RadimHub.PdfConverter` | Dávky ve třech režimech (PDF na obrázky JPEG nebo PNG, skládání do PDF, vytažení obrázků z PDF), profily, záznam dávky |
| **Cookbook** | `Cookbook` | `RadimHub.Cookbook` | Recepty s fotografiemi, kolekce, databáze surovin, režim vaření |

Budoucí moduly `AddressBook` a `Harvester` jsou pouze neaktivní prezentační placeholdery `PlannedModules` v Shellu, mimo `ModuleHost` a registr komponent. Podrobnosti viz [RADIMNEXUS.md](RADIMNEXUS.md).

## Projektové závislosti (skutečný stav `ProjectReference` v `src/`)

| Projekt | Odkazuje na |
| --- | --- |
| **RadimHub.Shell** | `Contracts`, `Controls`, `Core`, `Profiles`, `Backup`, `Restore`, `Integration`, `ImageProcessing`, `ImageDownloading`, `ArchiveProcessing`, `Archivist.Data`, všech 10 modulů (`Rozcestnik.Module`, `ImageConverter.Module`, `XmlFeedExplorer`, `Kalendar`, `Memoir`, `Mastermind`, `ArchiveTool`, `Archivist.Module`, `PdfConverter`, `Cookbook`). `XmlWorker` jako sestavovací reference (samostatný `win-x64` EXE bez assembly reference). |
| **RadimHub.Integration** | `Core`, `Profiles`, `Restore` |
| **RadimHub.Core** | `Contracts`, `Storage` |
| **RadimHub.Restore** | `Storage`, `Backup` |
| **RadimHub.Backup** | `Storage` |
| **RadimHub.Profiles** | `Storage` |
| **Storage, Contracts, Controls, FileNaming, ImageProcessing, XmlProcessing, ArchiveProcessing** | žádné jiné projekty RadimHubu |
| **RadimHub.ImageDownloading** | `ImageProcessing`, `FileNaming` |
| **RadimHub.PdfProcessing** | `ImageProcessing` |
| **RadimHub.XmlFeeds** | `XmlProcessing` |
| **RadimHub.XmlWorker** | `XmlProcessing` |
| **Rozcestnik.Module** | `Contracts`, `Controls`, `Storage`, `Backup`, `Restore` |
| **ImageConverter.Module** | `Contracts`, `Controls`, `ImageProcessing`, `Storage`, `Profiles`, `Restore` |
| **RadimHub.XmlFeedExplorer** | `Contracts`, `Controls`, `XmlFeeds`, `ImageDownloading`, `Backup`, `Restore` |
| **RadimHub.Kalendar** | `Contracts`, `Controls`, `Storage`, `Backup`, `Restore` |
| **RadimHub.Memoir** | `Contracts`, `Controls`, `Storage`, `Backup`, `Restore` |
| **RadimHub.Mastermind** | `Contracts`, `Controls`, `Storage`, `Backup`, `Restore` |
| **RadimHub.ArchiveTool** | `Contracts`, `Controls`, `ArchiveProcessing`, `Storage`, `Profiles`, `Backup`, `Restore` |
| **RadimHub.PdfConverter** | `Contracts`, `Controls`, `PdfProcessing`, `Storage`, `Profiles`, `Backup`, `Restore` |
| **RadimHub.Cookbook** | `Contracts`, `Controls`, `ImageProcessing`, `Storage`, `Backup`, `Restore` |
| **RadimHub.Archivist.Data** | `ImageProcessing`, `Storage`, `Backup`, `Restore` |
| **RadimHub.Archivist (Module)** | `Contracts`, `Controls`, `Archivist.Data`, `Storage`, `Backup`, `Restore` |

### Architektonické hranice
- Moduly neodkazují na `Shell`, `Core`, `Integration` ani na jiné moduly.
- Sdílené knihovny bez WinForms (`Storage`, `Profiles`, `Backup`, `Restore`, `ImageProcessing`, `ArchiveProcessing`, `PdfProcessing`, `FileNaming`, `XmlProcessing`, `XmlFeeds`, `ImageDownloading`) nesmějí zavádět závislost na UI ani na Shellu.
- `Integration` skládá `RecoveryLifecycle` a používá ji výhradně `Shell`.
- `Restore` odkazuje na `Backup` kvůli formátu zálohy; `Backup` nezná `Restore`.
- `RadimHub.ImageProcessing` poskytuje společný procesový inicializátor `ImageRuntime.EnsureInitialized()` pro `Magick.NET-Q8-x64` (`policymap`, `ResourceLimits` na strop `40 000 × 40 000 px`, `Thread = 1`, `map = 0`, allowlist kodeků `{JPEG,PNG,WEBP,HEIC,HEIF,AVIF,TIFF,BMP,BMP3,GIF}`), který sdílejí **Prism**, **Heritage** (`ArchivistImageService`, `OsmMapTileService`) i **Synapse** (`ImageDownloading`). Každý modul si nad ním drží vlastní aplikační limity (Prism `32 768 px`, Heritage `40 000 px`, Synapse `16 384 px`).
- `RadimHub.PdfProcessing` vykresluje PDF knihovnou PDFium (`pdfium.dll`, Windows x64) přímo v procesu aplikace a stránky ukládá přes `ImageProcessing`. V paměti drží nejvýše dvě stránky, limit jedné bitmapy je 512 MiB. Licence jsou v `ThirdPartyNotices/PDFium`.

## Moduly, líná inicializace a životní cyklus

- `IModule` definuje `ModuleInfo` (ID, zobrazovaný název, popis, ikona, verze z assembly metadat a `ApiVersion = ModuleApi.Version`), `UserControl Screen`, `Initialize(ModuleContext)`, `ApplyTheme(HubTheme)`, `ShutdownAsync(CancellationToken)` a `Dispose()`.
- Pravidla stability a kompatibility `RadimHub.Contracts` (Module API v1) stanovuje [MODULE_VERSIONING.md](MODULE_VERSIONING.md#pravidla-kompatibility-radimhubcontracts-plat-f07). `ModuleHost` při neshodě `ApiVersion` odmítne registraci (`InvalidOperationException`).
- **Skutečné líné načítání (lazy loading):** `ModuleHost` neinicializuje žádný modul při startu aplikace; teprve první otevření zavolá `Initialize(ModuleContext)` a vytvoří pracovní plochu. Domů modul pouze skryje, přepínání karet neruší úlohy.
- **Zavírání záložek (`IModuleWorkspaceClose`, RN-02.1):** zavření záložky volá `ModuleHost.CloseAsync`, který odmítne zavření při běžící úloze modulu v `TaskService`, vyžádá si souhlas přes `PrepareCloseAsync` a následně uvolní pracovní plochu v `CloseAsync` (včetně deterministického `Dispose` všech Win32/USER ovládacích prvků). Při selhání `CloseAsync` je modul do restartu označen jako `Faulted`.
- **Výkon přepínání a paměti:** přepínání na již otevřený modul neprovádí redundantní layout (Mastermind v `SetVisibleCore` pozastavuje zbytečnou kaskádu layoutu inspektoru při návratu bez změny velikosti/DPI).

## Úlohy na pozadí (`TaskService`) a centrální přehled

- `TaskService` (`RadimHub.Core`) eviduje běžící i nedávné dokončené/zrušené/chybné úlohy pod zámkem s atomickým revizním čítačem `Version`.
- Moduly s bodem potvrzení (Prism `ImageBatchTaskService`, Singularity `ArchiveToolWorkspace`, Scribe `ScribeWorkspace`, Backup V2 / Restore, Settings) používají `ITaskService.StartTracked` vracející přesný `WorkResult` (`Completed` / `Canceled` / `Failed`), takže pozdní zrušení po již publikovaném výstupu nikdy neoznačí úspěšný zápis jako zrušený.
- `MainForm.RefreshStatus()` a `HubStatusBar.SetStatus()` porovnávají revizní podpis (`TaskService.Version`, přilnavou zprávu, záložky) – v klidu způsobují **0 překreslení a 0 přepočtů layoutu** stavové lišty.
- **Živý přehled úloh (`TasksDialog`):** jednotný dialog dostupný ze stavové lišty, hlavičky, Domů, InfoCenter, System Tray i dialogu zavření záložky. Zobrazuje aktivní i nedávné úlohy, plný neuseknutý text chyb a umožňuje bezpečné zrušení zrušitelných úloh; kritické zápisy (`Backup V2` / `RecoveryLifecycle`) nelze nuceně přerušit.

## Nedestruktivní dvoufázové ukončování (`PLAT-F01`)

`MainForm.ClosingAsync` řídí ukončování explicitním stavovým automatem `ShutdownState` (`Idle`, `PreparingPhaseA`, `WaitingForTasks`, `ShuttingDownPhaseB`, `ShutdownFailedRetryable`, `ReadyToDispose`), čímž vylučuje reentrantní/duplicitní `Close()` i souběžný `ExitFromTray()`:

1. **Fáze A – kontrola a rozhodnutí před nevratným ukončením (`RunShutdownPhaseAAsync`):**
   - Kontroluje aktivní úlohy v `TaskService` (včetně rozlišení kritických zápisů Backup V2 / Restore), blokátory modulů a modální okna; nabízí srozumitelné volby (`Počkat na dokončení a zavřít`, `Přerušit zrušitelné úlohy a zavřít` – nikdy u kritického zápisu, `Pokračovat v práci`).
   - Dosynchronizuje auto-save stavy (`Memoir` včetně připnutých poznámek na Domů, `Prism`, `Synapse`) a souhrnně zkontroluje všechny neuložené editory (`Calendar`, `Mastermind`, `Heritage`) před jediným rozhodnutím uživatele.
   - Krok **A4 (atomická uzávěra příjmu úloh):** volá `TaskService.TryEnterShutdown(...)`, čímž atomicky pod zámkem ověří, že během asynchronního ukládání nevznikla nová kritická úloha (např. plánovaná záloha Backup V2), a teprve potom zapečetí příjem nových úloh a provede případné zahození konceptů. Vlastnictví uzávěry hlídá blok `try/finally` (`AbortShutdownAdmission()` při jakémkoli odmítnutí či výjimce).
2. **Fáze B – řízené ukončení a opakovatelnost:**
   - Spustí `TaskService.StopAsync` a následně `ModuleHost.ShutdownAsync` (bez destruktivního 2s short-circuitu; `ShutdownAsync` modulů dostává vždy `CancellationToken.None`).
   - Při odmítnutí nebo doběhu nad limit zůstává okno živé a použitelné, zobrazí přilnavou zprávu (`ShowStickyNotice`, kterou nepřepisuje stavový timer) a opakovaný pokus o zavření korektně naváže.
   - Řízený restart po commitu obnovy (`CloseWithoutSavingAsync`) odmítne souběh během probíhající fáze A a v klidu přejde přímo k bezpečnému ukončení bez ukládání starého stavu.

## Backup V2, ruční uvolnění automatických záloh a diagnostika Recovery

- Jediným globálním zálohovacím formátem je **Backup V2** (`RadimHub.Backup`, `RadimHub.Restore`, `RadimHub.Shell/BackupV2`). Všechny zápisy zúčastněných modulů procházejí sdílenou branou `RecoveryLifecycle.EnterWriter()`.
- **Automatické zálohy V2 (`P-06` varianta B):** nikdy nemažou starší zálohy samy. Po dosažení limitu `Count` nebo `Budget` se plán bezpečně pozastaví a uživatel může v `Nastavení › Zálohování a údržba › Automatické zálohy › Uvolnit starší automatické zálohy…` (`ManualCleanupDialog`) po kontrole dopadu a explicitním potvrzení uvolnit vybrané starší nepřipnuté zálohy. Připnuté zálohy, katalogové zálohy spárované s mediální zálohou Heritage R4, poslední ověřená úplná záloha aktivního plánu, nedokončené operace, body návratu a originály jsou tvrdě chráněny v UI i pod zámkem v `AutomaticBackups.ExecuteManualCleanupAsync`.
- **Read-only diagnostika Recovery:** stránka `Nastavení › Zálohování a údržba › Diagnostika a úložiště` obsahuje sekci `Stav obnovy (Recovery)` nad `RestoreCoordinator.Diagnose()` a `RecoveryArtifacts.Inspect()` s bezpečným exportem diagnostiky bez soukromých dat a s českým návodem dle [RECOVERY_OPERATIONS.md](RECOVERY_OPERATIONS.md).

## Domovská obrazovka, hlavička a sdílený vzhled

- `HubHeader` obsahuje logo, Domů, záložky otevřených modulů a systémové akce (Přehled úloh, Nastavení, O aplikaci).
- `HubHome` poskytuje čtyři adaptivní rozložení (`ClassicGrid`, `DashboardWorkspace`, `ApplicationDock`, `EditorialWorkspace`), hodiny `HubClock`, `InfoCenter` a volitelné připnuté poznámky Memoiru.
- Vizuální identita a vektorové artworky modulů jsou sdílené v `src/Shared/VisualIdentity/`; sdílené Fluent prvky žijí v `src/Shared/Controls/`. Shell přebarvuje pouze vlastní chrome; vzhled jednotlivých modulů řídí jejich `ApplyTheme`.
