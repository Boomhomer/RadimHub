# Singularity (RH-048) – AT-C: kompletní modul, integrace a izolovaný kandidát

**Datum:** 20. 12. 2026  
**Větev:** `feature/archive-tool-lite` (izolovaný worktree `D:\Projects\RadimHub-Singularity`)  
**Výchozí stav (AT-B1/B2):** `8e2ee6a88d564d1be61ebc16e19df37c5c353da7`  
**Průběžné checkpointy AT-C:**
- `84f03489f2111a6dd6a3f4a530b423146dedd7e1` – AT-C-00 (`AT-B-RV-01` recovery journal + `AT-B-RV-02` Deflate probe + FS politika čtení/NTFS zápis)
- `4abfecee7fd4527f6f19c1608a236c7a4d379b18` – AT-C-01..04 (`RadimHub.ArchiveTool`, 4 pracovní stránky, profily, Backup V2 adaptér, procedurální artwork `SingularityArtwork`)
- `e021d2212c4a8a64fcff3f61c019f3985b364665` – AT-C registrace v `RadimHub.Shell` a `RadimHub.slnx` (oddělený commit pro čistý budoucí merge s Archivistem AR-07)

**Autorský verdikt před nezávislým review:** **CONDITIONAL GO**  
*(Zdůvodnění: funkční a bezpečnostní rozsah AT-C je splněn včetně 44/44 engine testů, 6/6 UI/integračních testů, vizuální kontroly a izolovaného kandidáta; přetrvávají dvě výslovně zdokumentované výhrady: zbytkové omezení `.NET 10 DeflateStream` read-ahead okna z `AT-B-RV-02` a neprovedený test přenositelnosti na čistém fyzickém stroji bez vývojových nástrojů `NOT RUN`.)*

---

## 1. Zbývající nálezy z review AT-B (AT-C-00)

### AT-B-RV-01 – Přerušení po zveřejnění rozbalené složky (`FIXED`)

- **Příčina:** V AT-B byly staging receipts uloženy jen pro nepublikovaný staging. Přerušení mezi atomickým přejmenováním stagingu na cíl a následným odstraněním atributu `ReadOnly` mohlo zanechat publikovanou složku pouze pro čtení bez trvalého záznamu pro zotavení po restartu.
- **Řešení:**
  - `src/RadimHub.ArchiveProcessing/Recovery.cs` zavádí verzovaný, striktně validovaný lokální žurnál (`RecoveryStore`, `RecoveryJournal`, `RecoveryEntry`), uložený v lokálních datech aktivního profilu (`<ProfileRoot>/Recovery/ArchiveTool`), mimo staging, mimo publikovaný strom a mimo zálohy Backup V2.
  - Před přejmenováním (`beforeRename`) i po přejmenování (`afterRename`) se atomicky zapisuje stav a NTFS identita objektu (`VolumeSerial` + `FileIndex`).
  - Při startu modulu `ArchiveToolWorkspace.RefreshRecoveryBanner()` záznamy **pouze detekuje a zobrazí** (žádné automatické zásahy do souborů).
  - Uživatel může otevřít `RecoveryDialog`, zobrazit rozlišení *publikováno s nedokončeným zotavením* vs. *nepublikovaný staging* vs. *konflikt* (přesunutý/nahrazený objekt) a explicitně dokončit obnovu práv pouze na identitně ověřených objektech. Publikovaná data se zotavením nikdy nemažou ani nenahrazují.
- **Ověření:** `Rv01BeforePublishCrash`, `Rv01AfterPublishCrash`, `Rv01ConflictMovedAndReplaced` v `tests/RadimHub.ArchiveProcessing.Tests/RecoveryAndDeflateTests.cs` (**PASS**).

### AT-B-RV-02 – Přesnost ověření konce Deflate streamu (`DOCUMENTED LIMITATION`)

- **Ověření chování `.NET 10.0.405 DeflateStream`:** Sonda `Rv02DeflateTrailingProbe` (`tests/RadimHub.ArchiveProcessing.Tests/RecoveryAndDeflateTests.cs`) ověřila na seekovatelném substreamu, že `DeflateStream` v .NET 10 po dosažení konce Deflate bloku **nevrací** pozici podkladového streamu zpět o nepřečtené bajty ze svého interního 8 KiB read-ahead bufferu (`compLen=53, exactPos=53, extraLen=56, extraPos=56`).
- **Zbytkové omezení:** Malý počet přebytečných bajtů (uvnitř 8 KiB read-ahead okna) za koncovým Deflate blokem při shodném CRC32 a rozbalené délce nelze bez vlastního DEFLATE kodeku přesně detekovat. Zkrácený stream, neplatný Deflate, nesouhlas CRC32, nesouhlas rozbalené délky a přebytek nad 8 KiB jsou nadále striktně odmítány (`Problem.Corrupt`).
- **Hranice:** V souladu se zadáním AT-C-00 nebyl zaváděn vlastní DEFLATE kodek ani třetí strana. Omezení je výslovně komunikováno v UI stránky **Ověřit** i v této dokumentaci a stropuje celkový verdikt na **CONDITIONAL GO**.

---

## 2. Architektura modulu, rozsah a souborové systémy (AT-C-01 až AT-C-04)

- **Identita modulu:** Technické ID `ArchiveTool`, zobrazovaný název `Singularity`, popis `Komprese a správa archivů`, `<Version>0.0.0</Version>` (žádný release bump stávajících modulů ani Shellu).
- **Jediný engine:** `RadimHub.ArchiveProcessing` (UI-nezávislý `net10.0`), výhradně ZIP/ZIP64, metody `Store (0)` a `Deflate (8)`. Bez třetích stran, bez hesel/šifrování, bez multipart, bez SFX, bez přímé editace archivu, bez přepisování výstupů a bez rozbalování do existujícího stromu.
- **Politika souborových systémů (závazná):**
  - **Čtení** (Prohlížet, Ověřit, zdroj Rozbalit, vstupy Komprimovat): libovolný lokální svazek (`Fixed`, `Removable`, `CDRom`, `Ram`, tj. včetně exFAT/FAT32); síťové cesty UNC/SMB jsou odmítnuty.
  - **Zápis** (výstup komprese, cíl extrakce, staging, publikace, žurnál zotavení): výhradně lokální pevný svazek **NTFS**; jiný cíl je odmítnut již ve fázi plánování (`Native.HoldParent(path, requireNtfs: true)`).
- **Čtyři pracovní stránky:**
  1. **Komprimovat:** Přidání souborů/složek i drag & drop (virtuální položky bez skutečné cesty jsou odmítnuty bez vytváření dočasných kopií), 4 úrovně (`Bez komprese`, `Rychlá`, `Normální`, `Vysoká`), společný archiv nebo samostatný archiv pro každý vstup, zachování kořene složky, pravidla pojmenování (`<složka>.zip`, `<soubor bez poslední přípony>.zip`, `Archiv_yyyyMMdd_HHmmss.zip`), kolize (`Nepřepsat`, `Přeskočit`, `Číslovat`), živý náhled výstupního plánu a otevření výstupní složky.
  2. **Rozbalit:** Dávkové rozbalení jednoho i více ZIP archivů do nových cílových složek (vedle archivu nebo jako podsložky ve vlastní NTFS složce), kolize, podpora volby kódové stránky u legacy archivů bez UTF-8 vlajky.
  3. **Prohlížet:** Virtualizovaný `ListView` (`VirtualMode = true`) + strom složek, hledání, řazení, výběrová i plná extrakce, přímé ověření, otevření umístění. Archiv není držen uzamčený po dobu prohlížení; při externí změně délky nebo času zápisu je detekován jako zastaralý (`BrowseStale`). U legacy názvů nabízí `CodePageDialog` volbu `CP852` / `CP437` s živým náhledem položek.
  4. **Ověřit:** Dávkové ověření struktury, rozbalených délek a CRC32 bez zápisu na disk, včetně jasného odlišení kontrolního součtu od kryptografické autenticity a zmínky o read-ahead oknu Deflate.
- **Úlohy, profily a Backup V2:**
  - Všechny dlouhé operace běží mimo UI vlákno přes `ITaskService` (nejvýše jedna aktivní úloha modulu) s průběhem a kooperativním zrušením.
  - Dvě rodiny `RadimHub.Profiles`: `CompressProfile` (výchozí tovární profily `Běžný ZIP` a `Rychlá komprese`) a `ExtractProfile` (`Výchozí rozbalení`).
  - Volitelná komponenta Backup V2 `archive-tool` (`ArchiveToolTransfer`): zálohuje profily a při obnově sanitizuje neplatné strojové cesty (`CustomOutputDirectory` mimo existující lokální NTFS se bezpečně přepne na `NextToInput`). Zálohy pořízené před AT-C (bez komponenty `archive-tool`) se načtou korektně s továrními profily.

---

## 3. Původ vizuální identity (artwork)

Veškeré grafické podklady Singularity jsou **100% původní procedurální vektorová kresba v kódu** (`src/Shared/VisualIdentity/SingularityArtwork.cs`, registrována v `ModuleIdentity.cs`, `ArtworkPalette.cs`, `ModuleArtworkDrawing.cs`), bez stažených, stock či cizích obrázků a bez externích licencovaných písem:
- **Motiv:** Soustředné segmentované prstence (komprese směrem do středu / „singularity“), rubínově-korálový akcent pro Dark i Light motiv.
- **Varianty:** `Hero`, `Compact`, `Small` (20 px), `Background` a `Mono` (ověřeno v náhledovém listu `artifacts/archive-tool/at-c/screenshots/at-c-artwork-variants.png`).

---

## 4. Výsledky kvalifikace (AT-C-05)

Testováno v **Release `win-x64`** na Windows 11 x64, .NET SDK 10.0.405.

| Sada / oblast | Stav | Výsledek / poznámka |
|---|---|---|
| `RadimHub.ArchiveProcessing.Tests` (`Run.ps1`) | **PASS** | **44/44 PASS**, 0 varování, 0 chyb (vč. `Rv01*` a `Rv02DeflateTrailingProbe`) |
| `RadimHub.Tests --singularity` | **PASS** | **6/6 PASS**, 0 varování, 0 chyb (registrace Shellu, Home karta, Compress, Browse/CP852/stale/Verify, Profiles + Backup V2 sanitizace + zpětná kompatibilita, výkon 500 & 10 000 položek, screenshoty) |
| Výkon Browse UI (500 položek) | **PASS** | `open = 43 ms`, `filter = 48 ms` (limit 4 000 / 1 000 ms) |
| Výkon Browse UI (10 000 položek) | **PASS** | `open = 307 ms`, `filter = 59 ms` (limit 4 000 / 1 000 ms) |
| Vizuální kontrola (Light/Dark, 1280×860 & 840×600, artwork) | **PASS** | Všechny 4 stránky a 3 varianty artworku vizuálně zkontrolovány (`read_file`); nalezeny a opraveny: `RecoveryStore` Win32 2 na čistém profilu, `SplitterDistance` init výjimka (nahrazeno `TableLayoutPanel`), zalomení poznámky na stránce Ověřit, kompaktní lišta pro 840×600 a `PrintWindow` zachycení pro `FluentComboBox` |
| Izolovaný kandidát (`artifacts/archive-tool/at-c/`) | **PASS** | `dotnet publish -c Release -r win-x64 --self-contained true -p:SingularityCandidate=true`; start bez `RADIMHUB_AT_C_ROOT` odmítnut (`ExitCode = 64`); start #1 i restart #2 s `RADIMHUB_AT_C_ROOT` okno zobrazeno + čisté ukončení (`ExitCode = 0`), `.candidate.lock` přítomen |
| Velkoobjemové ZIP64 testy (4 GiB / 10 GiB, 27 benchmarků) | **NOT RUN (převzato)** | Převzato z uzavřeného AT-A (`docs/SINGULARITY_AT_A.md`) a Backup V2 – v AT-C nedošlo ke změně streamovacího jádra ani ZIP64 limitů |
| Přenositelnost na čistém fyzickém stroji Windows bez SDK | **NOT RUN** | Neověřeno v tomto prostředí; nutné před produkčním vydáním 1.0 |
| Zápis na SMB/NAS / exFAT / FAT32, šifrování, TAR/7Z/RAR | **UNSUPPORTED** | Záměrně mimo rozsah Singularity 1.0 (odmítnuto v plánu/preflightu) |

**Screenshoty (lokální v `artifacts/archive-tool/at-c/screenshots/`, mimo Git):**
- `at-c-artwork-variants.png`
- `at-c-compress-dark-1280x860.png`, `at-c-compress-light-1280x860.png`, `at-c-compress-dark-840x600.png`, `at-c-compress-light-840x600.png`
- `at-c-extract-dark-1280x860.png`, `at-c-extract-light-1280x860.png`
- `at-c-browse-dark-1280x860.png`, `at-c-browse-light-1280x860.png`
- `at-c-verify-dark-1280x860.png`, `at-c-verify-light-1280x860.png`

---

## 5. Izolovaný kandidát (AT-C-06)

- **Spouštěč:** `artifacts/archive-tool/at-c/run-candidate.cmd`
- **Binárky:** `artifacts/archive-tool/at-c/candidate/RadimHub.Shell.exe` (self-contained Release `win-x64`, `SingularityCandidate=true`)
- **Izolovaná data:** `artifacts/archive-tool/at-c/data/` (`RADIMHUB_AT_C_ROOT`, `.candidate.lock`, vlastní GUID instance `e1f9a2b7-4c3d-4a8e-9b52-6d0f3a1c8e24`)
- **Syntetické vzorky:** `artifacts/archive-tool/at-c/samples/ukazka-utf8.zip`
- **Ochrana izolace:** `SingularityCandidate.Configure` vyžaduje proměnnou `RADIMHUB_AT_C_ROOT` ukazující na očekávaný izolovaný kořen (jinak `ExitCode = 64`), takže kandidát nikdy nesáhne do ostrého `%LOCALAPPDATA%\RadimHub` ani do `artifacts/current`.

---

## 6. Mapa možných konfliktů při budoucím sloučení s Archivistem (AR-07)

Read-only kontrola proti `origin/feature/archivist-audit` identifikovala následující sdílené soubory (registrace Singularity v Shellu je izolována v samostatném commitu `e021d2212c4a8a64fcff3f61c019f3985b364665` pro snadné sloučení):

- `src/RadimHub.Shell/RadimHub.Shell.csproj` (přidán `<ProjectReference>` na `RadimHub.ArchiveTool` + `SingularityCandidate` metadata)
- `src/RadimHub.Shell/Program.cs` (volání `SingularityCandidate.Configure`)
- `src/RadimHub.Shell/HubComponents.cs` (volitelná komponenta `archive-tool` a 2 rodiny profilů)
- `src/RadimHub.Shell/ShellComposition.cs` (registrace `ArchiveToolModule` a `ArchiveToolServices`)
- `src/Shared/VisualIdentity/ModuleIdentity.cs`, `ArtworkPalette.cs`, `ModuleArtworkDrawing.cs` (přidán motiv `Singularity`)
- `RadimHub.slnx` (přidán `RadimHub.ArchiveTool.csproj`)

Do pracovních stromů Archivistu ani Mastermindu nebylo zasaženo.

---

## 7. AT-C-REVIEW-FIX (opravy po nezávislém review)

**Datum:** 20. 12. 2026  
**Výchozí commit:** `e2f6e34f6d0faabb3d2f77e9029ee62892e56f10`  
**Větev:** `feature/archive-tool-lite`  
**Autorský verdikt po opravě:** **CONDITIONAL GO** *(všechny čtyři nálezy AT-C-RV-01 až AT-C-RV-04 uzavřeny a regresně/mutačně ověřeny; přetrvávají pouze výslovně schválené hranice: zbytkové read-ahead okno `.NET 10 DeflateStream` z `AT-B-RV-02` a neprovedený test přenositelnosti na čistém fyzickém stroji bez SDK `NOT RUN`)*.

### 7.1 Přehled nálezů, příčin a oprav

| Nález | Závažnost | Stav | Příčina | Provedená oprava |
|---|---|---|---|---|
| **AT-C-RV-01** – Neúplný žurnál extrakce | Vysoká | **FIXED** | Žurnál v1 zapisoval jen kořen stagingu, stav před přejmenováním a po něm; pád uprostřed rozbalování zanechal neevidované soubory a přepis celého JSON nebyl vhodný pro tisíce položek. | Zaveden verzovaný append-only NDJSON žurnál v2 (`*.recovery.log`, `RecoveryStore.JournalWriter`) v $O(1)$ na uzel (`Header` před založením stagingu, `Intent` před `Native.CreateChild`, `Node` s `Volume+Index` ihned po `Native.Identify`, stavové bariéry `Staging` / `Publishing` / `PublishedAclPending` / `CleaningStaging` s `Flush(true)`). Nevyřešený `Intent` na disku, cizí neevidovaný soubor ve stagingu, starší v1 `*.recovery.json` nebo zkrácený/poškozený žurnál jsou vždy klasifikovány jako `Conflict` bez mazání. Přerušené zotavení je bezpečně opakovatelné (`CleaningStaging` + `Stage.Recover(..., allowMissingLeaves: true)` s kontrolou `Volume+Index` každého zbývajícího uzlu). |
| **AT-C-RV-02** – Skryté chyby zotavení | Střední | **FIXED** | `RefreshRecoveryBanner()` polykal výjimky a skrýval banner; `DismissConflict` mazal konfliktní záznam bez potvrzení a bez zachování obsahu; selhání zotavení mohlo být překryto obnovením seznamu. | Přidáno `RecoveryStore.InspectDetailed()` rozlišující čistý stav, nedokončené zotavení a `StoreError`. Banner chyby nikdy neskrývá. `RecoveryDialog` vyžaduje explicitní potvrzení před akcí **Odložit konflikt…**, která zavolá `RecoveryStore.DeferConflict()` a přesune původní soubor beze změny obsahu do `<RecoveryDir>\Deferred\`. Zrušení potvrzení nic nemění; selhání zotavení zůstává viditelně zvýrazněno v `_outcomeBanner`. |
| **AT-C-RV-03** – Blokování UI | Střední | **FIXED** | `RunExtractAsync` otevíral archivy synchronně na UI vlákně před spuštěním `ITaskService`; `OpenArchiveInBrowser`, `RefreshRecoveryBanner` a `RecoveryDialog` prováděly I/O na UI vlákně. | Otevírání a příprava archivů v `Extract` i `Browse` běží mimo UI vlákno v `RunJobAsync` (`ITaskService`) se zrušením i během přípravy; pouze dialog kódové stránky se marshalluje na UI vlákno (`AskCodePageOnUiThread`). `RefreshRecoveryBannerAsync` i `RecoveryDialog` (`RefreshListAsync`, `RunRecoverAsync`, `RunDeferAsync`) běží mimo UI vlákno. Přidán `_lifetimeCts` pro čisté zrušení při zavření workspace a blokování souběžných konfliktních operací (`_running`). |
| **AT-C-RV-04** – Nepřesné výsledky dávky | Střední | **FIXED** | Chyba při `ZipSession.Open` / `PlanMany` v dávce extrakce přiřazovala jednu chybu prvnímu archivu (`readyArchives[0]`); zrušení uprostřed dávky mohlo zahodit již dokončené archivy; selhání odstranění žurnálu po publikaci mohlo znehodnotit výsledek. | `RunExtractAsync` plánuje a zpracovává každý vstup individuálně nad sdílenou množinou `reserved` a vrací právě 1 konečný výsledek pro každý původní vstup (`Completed`, `Partial`, `Skipped`, `Rejected`, `Failed`, `Cancelled`). Zrušení uprostřed dávky zachová již dokončené výsledky a zbývající označí jako `Cancelled` (neprovedeno). Obdobně upraven `RunCompressAsync`. V `Extraction.Execute` selhání `recovery.Remove` po publikaci vrací `Outcome.Partial` se zachovaným `CreatedPath` (nikdy neoznačuje publikovaný výstup jako neexistující). |

### 7.2 Kvalifikace a mutační ověření (Release `win-x64`)

| Sada / ověření | Stav | Výsledek |
|---|---|---|
| `RadimHub.ArchiveProcessing.Tests` (`Run.ps1`) | **PASS** | **49/49 PASS**, 0 varování, 0 chyb (všech 44 původních + 5 nových regresních/mutačních testů) |
| `AtCRv01CrashDuringStageCreate` (skutečné `Process.Kill`) | **PASS** | Pád mezi `CreateChild` a zápisem kořenového `Node` → `Conflict`, staging i žurnál zachovány |
| `AtCRv01CrashMidExtractionAndRepeatableRecovery` (2× `Process.Kill`) | **PASS** | Pád uprostřed extrakce + druhý pád uprostřed samotného zotavení → opakované zotavení bezpečně dokončilo úklid ověřených uzlů i žurnálu |
| `AtCRv01UnrecordedEntryAndCorruptJournalConflict` (mutace) | **PASS** | Nevyřešený `Intent` na disku, cizí soubor ve stagingu i zkrácený žurnál → vždy `Conflict`, nikdy nemazáno |
| `AtCRv01IncrementalPerformance2000Entries` | **PASS** | 2 000 položek s průběžným žurnálem: `9 603 ms` (lineární append-only) |
| `AtCRv04JournalRemovalFailurePreservesPublished` | **PASS** | Injektovaná `IOException` při mazání žurnálu po publikaci → `Outcome.Partial` s `CreatedPath == Target` a neporušeným SHA-256 |
| `RadimHub.Tests --singularity` | **PASS** | **9/9 PASS**, 0 varování, 0 chyb (všech 6 původních + `AT-C-RV-02`, `AT-C-RV-03`, `AT-C-RV-04`) |
| `AT-C-RV-02` (UI chyby úložiště + potvrzení odložení) | **PASS** | Banner viditelný při chybě/výjimce; zrušené potvrzení nic nemění; potvrzené odložení zachovává SHA-256 původního žurnálu |
| `AT-C-RV-03` (deterministická responzivita + zrušení přípravy) | **PASS** | UI `Timer` (25 ms) odběhl `>= 4` ticků během 350 ms opožděného I/O; dialog kódové stránky na UI vlákně; zrušení během přípravy vrací `Cancelled` |
| `AT-C-RV-04` (smíšená dávka, chyba uprostřed, kolize, zmizelý zdroj, zrušení) | **PASS** | 4/4, 3/3 i 2/2 přesných výsledků přiřazených správným archivům; dokončené položky zachovány při zrušení |
| Výkon Browse UI (500 / 10 000 položek, async) | **PASS** | 500 pol.: `open = 102 ms, filter = 48 ms`; 10 000 pol.: `open = 439 ms, filter = 54 ms` |
| Vizuální kontrola změněných obrazovek (Light/Dark, 1280×860 & 840×600) | **PASS** | Zkontrolováno přes `read_file` bez ořezu, překryvu či ztráty stavového řádku `ITaskService` |
| Izolovaný kandidát (`artifacts/archive-tool/at-c/run-candidate.cmd`) | **PASS** | Přestavěn v Release `win-x64` self-contained; guard bez env var `ExitCode = 64`, start #1 `ExitCode = 0`, restart #2 `ExitCode = 0`, `.candidate.lock` ověřen |
| Fyzické 4/10 GiB ZIP64 testy a 27 benchmarků | **NOT RUN (převzato)** | Převzato z AT-A / Backup V2 (streamovací jádro ZIP64 beze změny) |
| Přenositelnost na čistém fyzickém stroji Windows bez SDK | **NOT RUN** | Mimo dosah tohoto prostředí; vyžaduje ruční ověření před vydáním 1.0 |

---

## 8. RELEASE 1.0 (20. 12. 2026 – RH-048 CLOSED / RELEASED)

- **Schválení:** Nezávislé review `AT-C-REVIEW-FIX` (`6ddcefb39e653f0a1b25851f28108e3cda741138`) uzavřeno s verdiktem **CONDITIONAL GO**; uživatel schválil merge do `main` a produkční vydání Singularity 1.0.0.
- **Vydané verze komponent:**
  - `RadimHub.ArchiveTool` (Singularity): `0.0.0` → **`1.0.0`** (`src/Modules/ArchiveTool/CHANGELOG.md`)
  - `RadimHub.ArchiveProcessing`: **`1.0.0`** (`src/RadimHub.ArchiveProcessing/CHANGELOG.md`)
  - `RadimHub.Shell`: `0.13.0` → **`0.14.0`** (`src/RadimHub.Shell/CHANGELOG.md`)
  - Všechny ostatní moduly a knihovny beze změny verze.
- **Zdokumentovaná omezení a technický dluh (bez zakládání nové etapy):**
  - `AT-B-RV-02`: `.NET 10 DeflateStream` nevrací pozici z 8 KiB read-ahead bufferu (CRC32 a rozbalené délky jsou vždy plně ověřeny).
  - Drobný technický dluh z review AT-C: v `RecoveryStore.Classify()` a `RecoverInternal()` jsou před otevřením handle použita předběžná volání `Directory.Exists()` / `File.Exists()` (TOCTOU je nadále chráněno následným ověřením NTFS handle `Volume+Index` a neexistuje žádné neověřené mazání, v budoucnu lze sjednotit čistě přes `Native.Open`).
  - Test přenositelnosti na čistém fyzickém Windows bez SDK zůstává **NOT RUN**.


