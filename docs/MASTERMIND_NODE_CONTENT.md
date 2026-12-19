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

## 3. Přehled bloků a stav předání

### Dokončené bloky
- **MM-NC-00** (`c4439ed`): audit 0.4.0, baseline sestava, architektura v5 — **HOTOVO**.
- **MM-NC-01** (`e54fda7`): podtitulek, štítky, stav, průběh `0–100 %` (odlišen od `null`), vlastní datová pole (`Text`/`Number`/`Date`/`Boolean`), hromadná editace, rozšíření hledání, schéma v5 + ověření odmítnutí v5 autentickým 0.4.0 (SHA-256 před/po shodný). Testy v Release: `--mastermind-nc` PASS (1/1), `--only "MM-01"` PASS (3/3), `--mastermind-ds` PASS (6/6) — **HOTOVO**.
- **MM-NC-02** (`c015ef7`): strukturované `RichNote` (odstavce, tučné, kurzíva, podtržení, odrážky) + bezpečný `RichNoteEditor` bez WebView/HTML/RTF-OLE, zachování starších prostých poznámek doslovně, plain-text projekce pro hledání, ochrana zkratek editoru. Testy v Release: `--mastermind-nc` PASS (2/2) — **HOTOVO**.
- **MM-NC-03** (`dfb62c6`): interní odkazy (`Node`/`Sheet`/`Document`) se stabilními GUID, rozlišení bez tiché záměny podle názvu, rozbalení sbalené větve při navigaci, zachování cílových ID při smazání cíle, přemapování při kopii/duplikaci/paste, dialog s hledáním v inspektoru. Testy v Release: `--mastermind-nc` PASS (3/3) — **HOTOVO**.
- **MM-NC-04** (tento commit): vložené přenosné přílohy `attachments/{sha256}` s deduplikací bez sdílení metadat, limity (4 MiB / příloha, 8 MiB unikátních příloh, 16 MiB celý `.mmind`), bezpečnostní validace (zip-slip, ADS, SHA-256, sanitizace názvu, kolize exportu), UI v inspektoru, plný Backup V2 capture + restore v čistém profilu s ověřením SHA-256 (vč. 1 MiB binární přílohy). Testy v Release: `--mastermind-nc` PASS (4/4) — **HOTOVO**.

### Rozpracované a zbývající bloky
- **MM-NC-05:** Režimy zobrazení a společná geometrie.
- **MM-NC-06:** Cílené Release ověření, výkon 200 uzlů, vizuální kontrola, izolovaný kandidát.

### Evidované budoucí integrační body (mimo `src/Modules/Mastermind/`)
- `tests/RadimHub.Tests/Program.cs`: aditivní přidání přepínače `--mastermind-nc` (nový samostatný testovací soubor v `tests/RadimHub.Tests/`).
- `src/RadimHub.Shell/RadimHub.Shell.csproj`, `src/RadimHub.Shell/Program.cs` a nový `src/RadimHub.Shell/MastermindNcCandidate.cs`: minimální aditivní registrace izolovaného kandidáta `MM_NC_CANDIDATE` (bez změny produkčních cest).
