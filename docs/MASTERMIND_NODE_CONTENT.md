# Mastermind 0.5.0 – Node Content (MM-NC)

**Projekt:** `Boomhomer/RadimHub` · **Cílový modul:** `RadimHub.Mastermind`  
**Větev:** `feature/mastermind-node-content` (izolovaný Git worktree z `origin/main` @ `56dbe82`)  
**Datum zahájení:** 19. 12. 2026 · **Základ:** vydaný Mastermind `0.4.0` (Shell `0.13.0`, schéma `.mmind` v4)

---

## 1. Schválený rozsah a akceptace

Schváleno uživatelem (Radim) 19. 12. 2026 včetně úzké výjimky souběhu s větví `feature/archivist-audit` v odděleném Git worktree a schváleného testovacího rozpočtu (max 10 min cílených testů na blok, baseline a závěrečné Release ověření orientačně do 10 + 15 min samotných testů).

### Tematický rozsah 0.5.0
- **MM-NC-00:** Audit 0.4.0, archivace nedotčené Release sestavy 0.4.0, baseline testy, návrh a dokumentace schématu `.mmind` v5, limitů příloh, reprezentace formátovaných poznámek a matice režimů zobrazení.
- **MM-NC-01:** Podtitulek, štítky uzlu (vč. volitelné barvy), textový stav (předvolby + vlastní hodnota, odděleno od checkboxu), celočíselný průběh `0–100 %` (odlišení `0 %` od nevyplněno), vlastní datová pole (`Text`, `Number`, `Date` bez času/pásma, `Boolean`), hromadná editace jednoznačných vlastností, rozšíření hledání v dokumentu.
- **MM-NC-02:** Formátované poznámky v kontextovém inspektoru (odstavce, tučné, kurzíva, podtržení, jednoduchý odrážkový seznam), bezpečná reprezentace bez WebView/HTML/RTF-OLE/aktivního obsahu, bezeztrátová kompatibilita starších prostých poznámek, plain-text projekce pro hledání.
- **MM-NC-03:** Interní odkazy na uzel téhož listu, list/uzel jiného listu i jiný `.mmind` dokument (stabilní GUID identita + lokátor), navigace s rozbalením skryté větve, bezpečné chování chybějícího cíle, přemapování při kopii/duplikaci/paste.
- **MM-NC-04:** Vložené přenosné binární přílohy v `.mmind` (stabilní hash-adresovaný blob, deduplikace bajtů bez sdílení metadat, bezpečný export s ochranou proti path-traversal/ADS/kolizi, sjednocené limity, ověření Backup V2 capture/restore v čistém profilu s SHA-256).
- **MM-NC-05:** Režimy zobrazení na úrovni listu (`Kompaktní`, `Standardní`, `Rozšířený`) nad jediným zdrojem geometrie a kreslení pro všechny podporované struktury (`Mind`, `Tree`, `Organization`, `Free`, `Timeline`, `Ishikawa`, `Radial`, kombinované větve) a PNG/PDF export.
- **MM-NC-06:** Cílené Release ověření (`--mastermind-nc`), ověření odmítnutí v5 autentickou sestavou 0.4.0 (SHA-256 před/po), výkonnostní srovnání 200 uzlů proti 0.4.0, vizuální kontrola screenshotů (Light/Dark, malé okno, všechny režimy, exporty), izolovaný Windows x64 Release kandidát v `artifacts/mm-nc/candidate`.

### Mimo rozsah
Knihovna ikon a presetů (0.6.0), plovoucí paleta formátování, více otevřených dokumentů / archiv / koš / Windows asociace (0.7.0), další importy/exporty či `.xmind` (0.8.0), plánování termínů/úloh, zásahy do jiných modulů či sdílených enginů (`Core`, `Contracts`, `Backup`, `Restore`, `ImageProcessing`, `Controls`, produkční `Shell` cesty), změny na `main` nebo produkční vydání.

---

## 2. MM-NC-00 – Audit výchozího stavu 0.4.0 a architektura v5

### 2.1 Ověřené verze a baseline 0.4.0
- **Git základ:** `56dbe82` (`origin/main`, obsahuje Mastermind 0.4.0 z merge `90a4524` a release report `cb4ef95`).
- **Verze v `.csproj`:** `RadimHub.Mastermind` = `0.4.0`, `RadimHub.Shell` = `0.13.0`.
- **Nedotčená sestava 0.4.0:** archivována do ignorované složky `artifacts/mm-nc/baseline-0.4.0/` (Release win-x64 build, 0 chyb, 0 upozornění).
- **Baseline 0.4.0 testy (Release):**
  - `--mastermind-ds`: **PASS** (6/6, 3,13 s)
  - `--only "MM-01"`: **PASS** (3/3, 1,72 s)
  - Systémový clipboard a interaktivní UI testy: v MM-NC-00 **NOT RUN** (ochrana sdílené Windows relace dle § 0).

### 2.2 Audit stávajícího úložiště, limitů a Backup V2
- `MapFile.Limit = 16 MiB` (`16 * 1024 * 1024` B) — platí pro celý `.mmind` ZIP soubor i součet nekomprimovaných položek (`map.json`, `images/*`, nově `attachments/*`), a stejně tak pro `ClipboardBytes` a zotavovací kopii `recovery.mmind`.
- `ManagedMaps.MapLimit = 63` map ve spravované složce `managed/maps/` + `library.json`.
- `MastermindTransfer` (Backup V2): zálohuje spravované `.mmind` soubory jako celé binární objekty (`BinaryBackupFile`, `Deflate: false`) a při capture i restore validuje každý soubor voláním `MapFile.Read(input)`.
- **Závěr pro Backup V2:** Vložené přílohy uvnitř `.mmind` ZIP kontejneru nevyžadují žádný zásah do `RadimHub.Backup` ani `RadimHub.Restore`. Každý platný `.mmind` v5 soubor v `managed/maps/` bude automaticky a atomicky zazálohován i obnoven včetně přesných bajtů příloh.

### 2.3 Schéma `.mmind` v5 a kompatibilita
- Zapisované schéma se zvyšuje z `4` na **`5`** (`MapFile.CurrentVersion = 5`).
- Čtení podporuje verze **`1`, `2`, `3`, `4`, `5`**. Neznámá nebo vyšší verze je odmítnuta s `InvalidDataException` bez jakéhokoli zásahu do souboru.
- Reálná sestava `0.4.0` povoluje pouze verze `1..4`, takže každý nově uložený dokument v5 spolehlivě odmítne bez modifikace originálu.
- Při otevření dokumentu v1–v4 se chybějící vlastnosti inicializují na výchozí hodnoty bez změny vzhledu (`ViewMode = Standard`, prázdný podtitulek/štítky/stav/pole/přílohy, `Progress = null`, `RichNote = null`, `InternalLink = null`). Samotné otevření soubor nepřepisuje.
- Dokumenty v1–v4 nesmí v ZIP archivu obsahovat položky `attachments/*`.

### 2.4 Datový model a validační limity
| Vlastnost | Typ | Výchozí hodnota | Limity a validace |
| --- | --- | --- | --- |
| `Node.Subtitle` | `string` | `""` | Max 512 znaků, bez řídicích znaků. |
| `Node.Tags` | `NodeTag[]` | `[]` | Max 16 štítků na uzel; `Name` neprázdný, max 48 znaků, bez řídicích znaků, bez duplicit (`OrdinalIgnoreCase`); `Color` `null` nebo `0..0xffffff`. |
| `Node.Status` | `string` | `""` | Max 64 znaků, bez řídicích znaků. Odděleno od `Done`. |
| `Node.Progress` | `int?` | `null` | `null` (nevyplněno) nebo `0..100`. |
| `Node.Fields` | `CustomField[]` | `[]` | Max 24 polí na uzel; `Name` neprázdný, max 64 znaků, bez duplicit (`OrdinalIgnoreCase`); typy `Text`, `Number` (invariantní decimal), `Date` (`yyyy-MM-dd` bez času/pásma), `Boolean` (`"true"`/`"false"`/`""`); hodnota max 512 znaků; neplatné hodnoty se při načtení odmítají, nikdy se tiše nenormalizují. |
| `Node.RichNote` | `RichNote?` | `null` | Bezpečný strukturovaný strom `Paragraphs` → `Runs` (`Text`, `Bold`, `Italic`, `Underline`, `Bullet`). Max 500 odstavců, max 4000 runů, celkový text max 32 000 znaků. `Node.Note` drží shodnou plain-text projekci. |
| `Node.InternalLink` | `InternalLink?` | `null` | `Kind` (`Node`, `Sheet`, `Document`), stabilní `TargetDocumentId` / `TargetSheetId` / `TargetNodeId`, volitelný lokální `DocumentLocator` (max 4096 znaků, `*.mmind`), informační `Label` (max 256 znaků). |
| `Node.Attachments` | `AttachmentRef[]` | `[]` | Max 16 na uzel, max 128 referencí v dokumentu. Každá příloha max **4 MiB**, součet unikátních příloh v dokumentu max **8 MiB**, celý `.mmind` max **16 MiB**. |
| `Sheet.ViewMode` / `Map.ViewMode` | `ViewMode` | `ViewMode.Standard` | `Compact`, `Standard`, `Expanded`. Vlastnost listu, vratná v Undo/Redo. |

### 2.5 Bezpečnostní kontrakt formátovaných poznámek (MM-NC-02)
- Formátovaná poznámka se **nikdy** neukládá ani nenačítá jako surový RTF nebo HTML. Používá se výhradně strukturovaný JSON (`RichNote` → `NoteParagraph[]` → `NoteRun[]`).
- Editor v inspektoru používá nativní WinForms `RichTextBox` bez WebView (`DetectUrls = false`, `EnableAutoDragDrop = false`). Vkládání ze schránky přebírá výhradně čistý text (`UnicodeText`), aby nebylo možné vložit OLE objekty, skripty ani externí zdroje.
- Starší poznámky (`RichNote == null`, neprázdný `Note`) se zobrazují doslovně jako prostý text bez interpretace řídicích sekvencí.

### 2.6 Bezpečnostní kontrakt vložených příloh (MM-NC-04)
- Binární obsah příloh se ukládá do `.mmind` ZIP pod pevnou cestou `attachments/{sha256}` (64 znaků malý hex). Uživatelský název souboru se **nikdy** nepoužívá jako ZIP cesta.
- Stejné bajty jsou v archivu deduplikovány podle `sha256`; každá logická vazba `AttachmentRef` má vlastní `Id`, `Name` a `MediaType`, takže metadata se nesdílí.
- Při čtení se kontroluje velikost před alokací (`<= 4 MiB` na přílohu, `<= 8 MiB` celkem za unikátní přílohy, `<= 16 MiB` celý archiv), přesná délka proudu, shoda SHA-256 i absence přebytečných/duplicitních položek v ZIPu.
- Při exportu přílohy se sanitizuje název souboru (zákaz separátorů cest, `..`, ADS `:`, řídicích znaků a rezervovaných Windows jmen) a vynucuje se `LocalStoragePath.Require`. Přílohy se nikdy nespouštějí ani automaticky neotevírají.

### 2.7 Matice režimů zobrazení a společná geometrie (MM-NC-05)
Všechny struktury (`Mind`, `Tree`, `Organization`, `Free`, `Timeline`, `Ishikawa`, `Radial`, kombinované větve) i PNG/PDF export využívají jediný výpočet `Box.Measure(Node, bool, ViewMode)` a `Renderer.Draw`.

| Režim | Obsah na plátně | Poznámky a přílohy |
| --- | --- | --- |
| **Kompaktní** (`Compact`) | Hlavní text + jeden kompaktní řádek drobných indikátorů (ikony, stav/průběh/štítky/pole indikátor, poznámka `✎`, odkaz `↗`/`↳`, přílohy `📎N`). | Plný detail v inspektoru. |
| **Standardní** (`Standard`, výchozí) | Dosavadní vzhled v4 (pro starší uzel 1:1 beze změny) + podtitulek, až 3 barevné štítky (`+N`), odznak stavu a kompaktní pruh průběhu s procenty, indikátory poznámky/odkazů/příloh/polí. | Plný detail v inspektoru. |
| **Rozšířený** (`Expanded`) | Informační karta: vše ze Standardního (až 6 štítků `+N`) + přehledná tabulka až 6 vlastních polí (`+N dalších`) + řádek souhrnu příloh a interního odkazu. | Plný detail v inspektoru. |

---

## 3. Přehled bloků, SHA a stav předání

### Dokončené bloky
| Blok | Commit SHA | Obsah | Stav |
| --- | --- | --- | --- |
| **MM-NC-00** | `c4439ed` | Audit 0.4.0, archivace baseline sestavy, návrh schématu v5 a dokumentace | **HOTOVO** |
| **MM-NC-01** | `e54fda7` | Podtitulek, štítky, stav, průběh `0–100 %` (odlišen od `null`), vlastní pole (`Text`/`Number`/`Date`/`Boolean`), hromadná editace, hledání, schéma v5, odmítnutí v5 autentickým 0.4.0 | **HOTOVO** |
| **MM-NC-02** | `c015ef7` | Strukturované formátované poznámky (`RichNote`) + bezpečný `RichNoteEditor` bez WebView/HTML/RTF-OLE, zachování starších prostých poznámek doslovně, plain-text projekce a ochrana zkratek | **HOTOVO** |
| **MM-NC-03** | `dfb62c6` | Interní odkazy (`Node`/`Sheet`/`Document`) se stabilními GUID, rozbalení skryté větve při navigaci, zachování cílových ID při smazání cíle, přemapování při kopii/duplikaci/paste | **HOTOVO** |
| **MM-NC-04** | `15cc7f0` | Vložené přenosné přílohy `attachments/{sha256}` s deduplikací bez sdílení metadat, limity (4 MiB / 8 MiB / 16 MiB), bezpečnostní validace, sanitizace exportu, plný Backup V2 capture/restore v čistém profilu s ověřením SHA-256 | **HOTOVO** |
| **MM-NC-05** | `91c982c` | Režimy zobrazení listu (`Kompaktní`, `Standardní`, `Rozšířený`), jednotný výpočet `NodeCardLayout` + `Box.Measure` a `Renderer.Draw` pro všechny struktury i PNG/PDF export, ovládání v inspektoru plátna i v toolbaru | **HOTOVO** |
| **MM-NC-06** | `6ac1283` | Cílené Release ověření, výkonnostní srovnání 200 uzlů vs autentická 0.4.0, vizuální kontrola screenshotů (+ oprava 2 drobných vizuálních nálezů), izolovaný Windows x64 Release kandidát | **HOTOVO** |
| **MM-NC-REVIEW-FIX** | tento commit | Opravy nálezů nezávislého review (`NC-R01` až `NC-R04`), regresní testy, cílená kontrola MM-NC-00..06 a aktualizace izolovaného kandidáta | **HOTOVO** |

---

## 4. Výsledky testů, výkonu a vizuální kontroly (Release win-x64)

### 4.1 Přehled testů (PASS / FAIL / NOT RUN)
| Sada / test | Stav | Doba | Poznámka |
| --- | --- | ---: | --- |
| Baseline 0.4.0 `--mastermind-ds` | **PASS** (6/6) | 3,13 s | Archivovaná 0.4.0 (`56dbe82`) |
| Baseline 0.4.0 `--only "MM-01"` | **PASS** (3/3) | 1,72 s | Archivovaná 0.4.0 (`56dbe82`) |
| `--only "MM-NC-01\|02\|03\|05" --mastermind-nc` (finální stav) | **PASS** (4/4) | 3,47 s | Vč. odmítnutí v5 autentickým 0.4.0 (SHA-256 před/po shodný), v99 odmítnutí, všech 6 auto struktur + Mixed v 3 režimech bez překryvů |
| `--mastermind-nc` blok **MM-NC-04** (vložené přílohy + Backup V2 capture/restore) | **PASS** (4/4) | 8 min 43 s | Ověřeno na `15cc7f0` (kód příloh a Backup V2 se od té doby nezměnil); extrahované přílohy vč. 1 MiB binárky 100 % shoda SHA-256 v čistém profilu |
| `--only "MM-01"` (finální stav) | **PASS** (3/3) | 1,23 s | Model, layout, storage v1/v2 migrace |
| `--mastermind-ds` (finální stav) | **PASS** (6/6) | 0,76 s | Minimapa, Timeline, Ishikawa, Radial, kombinované větve, MM-DS-REVIEW regrese |
| `--mastermind-nc-qualify artifacts/mm-nc` | **PASS** (1/1) | ~9 s | Demo `.mmind` v5, PNG/PDF exporty ve všech 3 režimech, benchmark 200 uzlů, 4 UI snímky |
| Izolovaný kandidát `MM_NC_CANDIDATE` (guard + live start + čisté zavření) | **PASS** | ~4 s | Bez `RADIMHUB_MM_NC_ROOT`: `ExitCode = 64`; s izolací: okno `RadimNexus · MM-NC · izolovaný profil`, `.candidate.lock` vytvořen, čistý exit `0` |
| `--mastermind-clipboard` (systémová schránka) | **NOT RUN** | — | Odloženo dle § 0 (ochrana sdílené Windows relace / uživatelské schránky) |
| Interaktivní fyzické UIA/myš/klávesnice a úplná regrese RadimHubu | **NOT RUN** | — | Dle zadání proběhne až nad finálním integrovaným stavem po sloučení Archivistu 1.0.0 |

### 4.2 Výkonnostní srovnání 200 uzlů (3 zahřátí + 10 běhů, Release win-x64)
| Konfigurace (200 uzlů, Mind) | Layout medián | Layout max | Pan+draw medián | Pan+draw max | Cíl (medián) |
| --- | ---: | ---: | ---: | ---: | --- |
| Autentická **0.4.0** baseline | 1,27 ms | 3,80 ms | 2,22 ms | 3,94 ms | — |
| **0.5.0** bohatý obsah · **Standardní** | 3,40 ms | 4,67 ms | 3,49 ms | 4,61 ms | ≤ 200 ms / ≤ 33 ms (**PASS**) |
| **0.5.0** bohatý obsah · **Rozšířený** | 3,60 ms | 4,55 ms | 3,82 ms | 5,52 ms | ≤ 200 ms / ≤ 33 ms (**PASS**) |

### 4.3 Vizuální kontrola skutečných snímků
Prohlédnuty všechny vygenerované snímky (`light-standard.png`, `dark-expanded.png`, `light-compact.png`, `small-window.png` a export `NodeContent-Expanded.png`):
- **Nalezené a opravené drobné vady v MM-NC-06:**
  1. Chybějící emoji glyphy `📎`/`↳` v písmu `Segoe UI` v patičce rozšířené karty → nahrazeno čitelným českým textem (`Přílohy (3): …`, `Odkaz: …`).
  2. Těsný přesah levé a pravé části toolbaru v malém okně `960 × 680` po přidání přepínače režimu → posunuty prahy `UpdateToolbarDensity()` (`1200` / `1040`), opětovným snímkem potvrzen čistý rozestup bez překryvu.
- **Ověřeno:** Light/Dark kontrast, ostrá česká diakritika, čitelné barevné pilulky štítků vč. přetečení `+N`, odlišení `0 %` od nevyplněno, přehled vlastních polí s českým formátováním, 1:1 shoda plátna a PNG/PDF exportu bez prvků editoru.

---

## 5. Izolovaný kandidát, artefakty a regenerace na jiném počítači

- **Kandidát (Windows x64 Release):** `artifacts/mm-nc/candidate/RadimHub.Shell.exe` (identifikován větví `feature/mastermind-node-content` a cílovou etapou `0.5.0`; produkční verze v `.csproj` zůstává `0.4.0` do samostatného schválení vydání; `artifacts/current` nebyl dotčen).
- **Spouštěč s izolovaným profilem:** `artifacts/mm-nc/run-candidate.cmd` (data v `artifacts/mm-nc/data`, nikdy nesahá do `%LOCALAPPDATA%\RadimHub`).
- **Zkušební `.mmind` a výstupy (ignorované v `artifacts/`):**
  - `artifacts/mm-nc/samples/NodeContent-Demo.mmind` (v5 s podtitulky, štítky, stavy, průběhy, vlastními poli, formátovanou poznámkou, interním odkazem a 3 přílohami vč. 1 MiB)
  - `artifacts/mm-nc/exports/NodeContent-{Compact,Standard,Expanded}.{png,pdf}`
  - `artifacts/mm-nc/screenshots/{light-standard,light-compact,dark-expanded,small-window}.png`
- **Regenerace na jiném počítači (Windows PowerShell v kořeni worktree):**
  ```powershell
  dotnet build tests/RadimHub.Tests/RadimHub.Tests.csproj -c Release
  .\tests\RadimHub.Tests\bin\Release\net10.0-windows\RadimHub.Tests.exe --mastermind-nc
  .\tests\RadimHub.Tests\bin\Release\net10.0-windows\RadimHub.Tests.exe --mastermind-nc-qualify artifacts\mm-nc
  dotnet publish src/RadimHub.Shell/RadimHub.Shell.csproj -c Release -r win-x64 --self-contained false -p:MastermindNcCandidate=true -o artifacts\mm-nc\candidate
  ```

---

## 6. Omezení, zbytková rizika a budoucí integrační body

### Známá omezení a neověřené oblasti
- **Systémová schránka (`--mastermind-clipboard`)** a interaktivní UIA/myš/klávesnice nebyly v tomto souběžném okně spouštěny (ochrana sdílené Windows relace dle § 0).
- **Úplná regrese RadimHubu** není součástí tohoto cíleného ověření a proběhne dle schváleného pořadí až po dokončení Archivistu `1.0.0` nad integrovaným stavem.
- **Verzování a vydání:** `<Version>` v `RadimHub.Mastermind.csproj` zůstává `0.4.0`, `CHANGELOG.md` a `ROADMAP.md` nebyly měněny.

### Evidované budoucí integrační body (mimo `src/Modules/Mastermind/`)
Žádná sdílená služba (`Core`, `Contracts`, `Backup`, `Restore`, `ImageProcessing`, `Controls`) ani produkční cesta Shellu nebyla změněna. Při budoucí integraci na `main` po Archivistu `1.0.0` vyžadují kontrolu/merge pouze tyto minimální aditivní body:
1. `tests/RadimHub.Tests/Program.cs`: přepínače `--mastermind-nc` a `--mastermind-nc-qualify`.
2. `src/RadimHub.Shell/RadimHub.Shell.csproj`, `src/RadimHub.Shell/Program.cs` a `src/RadimHub.Shell/MastermindNcCandidate.cs`: izolovaný build flag `MM_NC_CANDIDATE`.
3. `tests/RadimHub.Tests/MastermindTests.cs`, `MastermindDiagramTests.cs`, `MastermindDiagramQualify.cs`: 5 řádků očekávajících `MapFile.CurrentVersion` místo hardcoded `4`.

### Verdikt
**GO pro opakované nezávislé review izolovaného kandidáta MM-NC (cílová verze 0.5.0).** (Nikoli produkční vydání; před merge/vydáním čeká integrace po Archivistu `1.0.0`, systémová schránka/UIA v exkluzivním okně, úplná regrese a samostatné schválení bumpu verze na `0.5.0`.)

---

## 7. MM-NC-REVIEW-FIX – opravy po nezávislém review (19. 12. 2026)

Navazuje na commit `6ac1283` na větvi `feature/mastermind-node-content` v izolovaném worktree `D:\Projects\RadimHub-MM05`.

### 7.1 Přehled nálezů NC-R01 až NC-R04

| Nález | Stav | Příčina | Oprava | Důkaz ověření |
| --- | --- | --- | --- | --- |
| **NC-R01** Odolnost validace dokumentů | **POTVRZENO A OPRAVENO** | `MapFile.Read` volal `doc.Map.Sheets` a `NodeContentRules.HasV5NodeContent` před `doc.Map.Validate(loading: true)`. Explicitní `null` v `others`, `nodes`, `subtitle`, `tags`, `status`, `fields` či `attachments` v poškozeném JSON vyvolal neošetřenou `NullReferenceException`/`ArgumentNullException` místo `InvalidDataException`. | V `MapFile.Read` přesunuto `doc.Map.Validate(loading: true)` před kontrolu `doc.Version < 5`. `NodeContentRules.HasV5NodeContent`, `Node.Equals`, `NoteParagraph.Equals` a `RichNote.Equals` zajištěny jako null-safe bez tiché normalizace. | `Mastermind MM-NC-REVIEW regrese`: 13 testů poškozených v4/v5 dokumentů s explicitními `null` (vč. ověření nezměněného SHA-256 originálu) + `MM-01` v1/v2 migrace **PASS**. |
| **NC-R02** Validace číselných vlastních polí | **POTVRZENO A OPRAVENO** | `CustomField.TryParseUserValue` bezpodmínečně odstraňoval všechny mezery (`Replace(" ", "")`), takže neplatný vstup `1 2` nebo `12 34` byl tiše přijat jako `12` / `1234`. | Přidána striktní metoda `TryNormalizeNumberInput`: povoluje nejvýše jeden desetinný oddělovač (`,` nebo `.`) a volitelné oddělovače tisíců (mezera/NBSP) výhradně při korektním trojicovém seskupení (`^\d{1,3}([ \u00A0]\d{3})+$`); invariantní uložení zachováno. | `Mastermind MM-NC-REVIEW regrese`: 7 pozitivních (`42`, `-12,5`, `12.50`, `1 000`, `12\u00A0500,75`, `-1 234 567.89`, `""`) a 12 negativních (`1 2`, `12 34`, `1  000`, `1 234 5`, `1234 567`, `12, 5`, `1,234.56`, `12.`, `.5`, `+ 5`, …) případů **PASS**. |
| **NC-R03** Bezpečnost názvů příloh | **POTVRZENO A OPRAVENO** | `Path.GetFileNameWithoutExtension("CON.test.txt")` vrací `"CON.test"`, takže kontrola rezervovaných jmen Windows propustila vícenásobné přípony (`CON.test.txt`, `nul.a.b`, `LPT1.tar.gz`) a mezery před tečkou (`PRN .txt`). | Přidána `AttachmentRules.IsReservedWindowsName` kontrolující první segment před první tečkou (po `TrimEnd(' ')`) proti `CON`, `PRN`, `AUX`, `NUL`, `CLOCK$`, `COM0`–`COM9`, `LPT0`–`LPT9` a `COM¹⁻³`/`LPT¹⁻³`. Sjednoceno v `IsSafeDisplayName` i `SanitizeExportFileName` (vč. kontroly po zkrácení délky, ADS a traversal). | `Mastermind MM-NC-REVIEW regrese`: 18 nebezpečných názvů odmítnuto v `IsSafeDisplayName` a bezpečně sanitizováno v `SanitizeExportFileName`; platné názvy (`console.test.txt`, `dokument-2026.final.pdf`) povoleny **PASS**. |
| **NC-R04** Rozpracované změny inspektoru | **POTVRZENO A OPRAVENO** | Sdílený příznak `metaTextDirty` způsoboval ztrátu rozpracovaného podtitulku při vymazání stavu (`×`) nebo výběru předvolby stavu (a obráceně), přepis rozpracovaného textu při přepnutí průběhu (`SyncInspector` přepsal nový stav přepínače před jeho přečtením), a předčasný `Apply` při autosave časovači. | Sdílený `metaTextDirty` rozdělen na nezávislé `metaSubtitleDirty` a `metaStatusDirty`; `CommitMetaContent(commitSubtitle, commitStatus)` aplikuje výhradně skutečně změněné (ne-mixed) pole. Obsluhy vymazání, předvoleb a průběhu čtou cílovou hodnotu před commitem druhého pole. Přidán `PendingMetaInspector` pro bezpečný autosave `recovery.mmind` bez mutace `History` a bez ztráty kurzoru. | `Mastermind MM-NC-REVIEW regrese`: 6 živých scénářů na `Workspace` (Case A–F: clear druhého pole, přepnutí průběhu, hromadná editace se smíšenými podtitulky, autosave `PendingMetaInspector`, `Escape`/`SyncInspector`, přepnutí výběru a `Undo`) **PASS**. |

### 7.2 Cílená kontrola zbývajících změn MM-NC-00 až MM-NC-06
Zkontrolováno `ClipboardContent.cs` (kopie/duplikace/paste, přemapování `InternalLink`, čerstvá `AttachmentRef.Id`), `MapFile.cs` (deduplikace `attachments/{sha256}`, konsistence velikostí sdílených blobů, atomicita zápisu a `recovery.mmind`), `NodeCardLayout.cs` / `Geometry*.cs` / `Renderer.cs` / `Export.cs` (jediný zdroj `Box.Card` pro všechny struktury a export). Další blokující vady nenalezeny; doplněna null-safe ochrana `NoteParagraph.Equals` a `RichNote.Equals`.

### 7.3 Nově provedené cílené testy (Release win-x64)
| Sada / ověření | Stav | Doba | Poznámka |
| --- | --- | ---: | --- |
| `--only "MM-NC-01\|02\|03\|05\|MM-NC-REVIEW" --mastermind-nc` | **PASS** (5/5) | 7,28 s | Nově spuštěno po opravách NC-R01 až NC-R04 |
| `--only "MM-01"` | **PASS** (3/3) | 1,56 s | Nově spuštěno (model, layout, storage v1/v2/v5) |
| `--mastermind-ds` | **PASS** (6/6) | 0,90 s | Nově spuštěno (všechny struktury, kombinované větve, DS-REVIEW) |
| Aktualizovaný izolovaný kandidát `MM_NC_CANDIDATE` | **PASS** | ~4 s | Guard bez `RADIMHUB_MM_NC_ROOT`: `ExitCode = 64`; živý start v `artifacts/mm-nc/data`: okno `RadimNexus · MM-NC · izolovaný profil`, `.candidate.lock`, čistý exit `0` |
| `MM-NC-04` Backup V2 capture/restore (`15cc7f0`) a 200-uzlový benchmark (`6ac1283`) | **PŘEVZATO** | — | Kód Backup V2, binární formát příloh a výpočet geometrie nebyly touto opravou dotčeny |
| `--mastermind-clipboard`, fyzické UIA/myš/klávesnice a úplná regrese RadimHubu | **NOT RUN** | — | Ochrana sdílené Windows relace dle § 0; úplná regrese po sloučení Archivistu `1.0.0` |

---

## 8. FINAL + RELEASE 0.5.0 (20. 12. 2026 – RELEASED)

- **Integrace s `main` (vč. Singularity 1.0.0):** Větev `feature/mastermind-node-content` (`9bd7565`) byla aktualizována vůči `origin/main` (`576211a`); vyřešeny pouze 2 aditivní konflikty (`src/RadimHub.Shell/Program.cs` a `src/RadimHub.Shell/RadimHub.Shell.csproj` – souběh `#if MM_NC_CANDIDATE` a `#if SINGULARITY_CANDIDATE`), `tests/RadimHub.Tests/Program.cs` se sloučil automaticky.
- **Předprodukční regresní brána nad integrovaným stavem (Release `win-x64`):**
  - Celé řešení `RadimHub.slnx` Release build: **PASS** (0 varování, 0 chyb).
  - `--only "MM-NC-01|02|03|05|MM-NC-REVIEW" --mastermind-nc`: **5/5 PASS**.
  - `--only "MM-01"`: **3/3 PASS**.
  - `--mastermind-ds`: **6/6 PASS**.
  - `--mastermind-nc-qualify artifacts\mm-nc`: **1/1 PASS** (200 uzlů Standard `3,71 ms` / `3,89 ms`, Expanded `3,83 ms` / `6,10 ms`; čerstvé Light/Dark snímky vizuálně zkontrolovány).
  - `--only "AT-C: Shell registration" --singularity`: **1/1 PASS** (potvrzení zachování Singularity 1.0.0).
  - `MM-NC-04` Backup V2 capture/restore s 1 MiB přílohou: **PŘEVZATO** (`15cc7f0`, 4/4 PASS, nezměněná cesta).
  - `--mastermind-clipboard` (fyzická systémová schránka Windows) a interaktivní fyzické UIA: **NOT RUN** (ochrana sdílené schránky/relace; in-process `ClipboardContent` round-trip a přemapování ověřeny v `MM-NC-03`/`MM-DS`).
- **Vydané verze:** `RadimHub.Mastermind` `0.4.0` → **`0.5.0`** (`src/Modules/Mastermind/CHANGELOG.md`); `RadimHub.Shell` zůstává **`0.14.0`** (bez změny produkční cesty Shellu); všechny ostatní moduly a knihovny beze změny.
- **Izolovaný kandidát a produkční `artifacts/current`:** Ověřen izolovaný kandidát (`ExitCode = 64` bez env var, `ExitCode = 0` start i restart) i finální produkční `D:\Projects\RadimHub\artifacts\current\RadimHub.Shell.exe` (Release `win-x64`, `ExitCode = 0`).

