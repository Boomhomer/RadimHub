# Heritage 1.5.0 – Nezávislá záloha galerie (HER-142-01) + Continuous Gallery Viewer

**Datum schválení:** 25. 12. 2026 · **Pracovní větev:** `feature/heritage-1.5` · **Výchozí `main`:** `ec8c2c4` (Shell `1.0.0`, Heritage `1.4.1` / `Archivist.Data` `1.3.1`)

## 1. Schválené zadání a rozhodnutí

Etapa spojuje požadavek **HER-142-01** (původně backlog 1.4.2) a **Continuous Gallery Viewer** (původně backlog 1.5.0) do jednoho vydání **Heritage 1.5.0** (MINOR).

### Schválená architektonická a verzovací rozhodnutí (25. 12. 2026)
1. **Git:** `git pull --ff-only origin main` na `ec8c2c4`, pracovní větev `feature/heritage-1.5`, průběžné commity a push na pracovní větev; merge do `main` a publikace `artifacts/current` až po nezávislém review a výslovném schválení Radimem.
2. **Rozšíření R4 manifestu (požadavek A-9):** `radimnexus.archivist.media-snapshot` rozšířen o **`version: 2`** s volitelným `"catalogBackup": null` pro nové nezávislé zálohy galerie.
   - Plná zpětná čitelnost a obnovitelnost dosavadních **`version: 1`** manifestů (staré manifesty se nikdy nepřepisují, existující vazby a ochrana připnutých katalogových `.rhbackup` archivů zůstávají zachovány).
   - **Formát Backup V2 se nemění.**
3. **Varianta A pro `ICatalogBackupBridge` a Shell:**
   - Doplnění 1 read-only metody `FindLatestArchiveAsync()` do `ICatalogBackupBridge` a `V2Live.Heritage.cs` pro diagnostiku nesouladu stáří záloh (katalog vs. galerie) bez spouštění zálohování.
   - Odpojení callbacku `archivist.ArchiveCatalogs` v `ShellComposition.cs` (Heritage nikdy nespouští Backup V2).
   - **Verze pro vydání:** `RadimHub.Archivist` (Heritage) `1.4.1 → 1.5.0` (MINOR), `RadimHub.Archivist.Data` `1.3.1 → 1.4.0` (MINOR), `RadimHub.Shell` `1.0.0 → 1.0.1` (PATCH). `RadimHub.Contracts` (`0.3.0`) a všechny ostatní moduly i knihovny zůstávají beze změny.

---

## 2. Blok A – HER-142-01: Nezávislá záloha galerie

### Záměr
Oddělit UI i skutečné zálohovací procesy katalogu a médií:
- **Shell (Backup V2)** jako jediný zálohuje a obnovuje katalogy Heritage.
- **Heritage** samostatně zálohuje, ověřuje a obnovuje **pouze originální obrazová média (galerii)** bez generovaných náhledů a mezipaměti. Katalog Heritage nezálohuje.

### Závazné požadavky
1. Odstranit volby „Jen katalog“ / „Katalog a média“, ruční výběr či vytváření katalogové zálohy v Heritage i automatické vyvolání Backup V2 z Heritage.
2. Shell při záloze katalogu nesmí spouštět zálohu médií.
3. Vytvoření ani samostatná obnova zálohy médií nesmí vyžadovat existenci aktuálního nebo spárovaného katalogového archivu.
4. UI Heritage jednoznačně říká, že zálohuje jen galerii (média), ne katalog; katalog řeší Shell/Backup V2.
5. Případný zjistitelný nesoulad stáří záloh (katalog vs. média) pouze diagnostikovat a zobrazit – nejde o záruku konzistence.
6. Připojení obnovených médií ke katalogu nesmí tiše měnit nebo přepisovat vazby, které nesouhlasí; nesoulad ohlásit uživateli.
7. Zachovat integritu SHA-256, původní média, čitelnost a možnost obnovy dosavadních R4 záloh, jejich existující vazby a ochranu připnutých katalogových archivů před úklidem. Nepřepisovat staré manifesty ani automaticky neodpínat archivy.
8. Existující uložené nastavení po odebraných volbách bezpečně ignorovat/migrovat bez pádu a bez ztráty ostatního nastavení.
9. Minimální zpětně čitelné rozšíření R4 (`version: 2`, `catalogBackup: null`) bez změny formátu Backup V2.

**Mimo rozsah:** změny formátu Backup V2, nové typy záloh, plánování, cloud, šifrování úložiště.

---

## 3. Blok B – Continuous Gallery Viewer

### Záměr
V otevřeném prohlížeči záznamu navigovat na předchozí/další záznam v aktuálním filtrovaném a seřazeném výsledku (katalog, kolekce nebo Hledám) bez návratu do seznamu.

### Závazné požadavky
1. Navigace předchozí/další záznam tlačítky i klávesami **Ctrl+šipky** (vlevo/vpravo).
2. Prohlížeč ukazuje název záznamu a pozici v aktuálním výsledku (např. `12 / 148`).
3. Kontext = aktuální filtrovaný a seřazený výsledek, ze kterého byl prohlížeč otevřen; nepřeskakovat mimo kontext, neměnit data ani filtr/seřazení během navigace.
4. Na hranicích seznamu je příslušná navigace neaktivní (žádné zacyklení).
5. Stávající navigace líc/rub a stránky/panely vícestránkových dokumentů zůstává samostatná a funkční; Ctrl+šipky s ní nekolidují.
6. Plynulé přednačítání sousedních náhledů mimo UI vlákno bez blokování UI.
7. Záznam bez médií / s chybějícím souborem: prohlížeč se nezasekne, zobrazí stávající zástupné zobrazení a navigace dál funguje.

**Mimo rozsah:** editace záznamu z prohlížeče, hromadné akce, slideshow, změny zoomu nad rámec stávajícího prohlížeče.

---

## 4. Testovací plán a akceptační kritéria

- Cílené testy bloku A: záloha a obnova médií v izolovaném profilu bez katalogového archivu i se zastaralým archivem (žádný nový `.rhbackup`); nezávislý Backup V2 katalogu bez spuštění zálohy médií; SHA-256 originálů; obnova staršího v1 R4 včetně ochrany vazeb a připnutých archivů; bezpečná migrace/ignorování `mediaBackup.mode`; diagnostika nesouladu stáří záloh; bezpečné připojení obnovených médií s odmítnutím při nesouladu vazeb.
- Cílené testy bloku B: navigace v rámci filtru/kolekce/Hledám, hranice seznamu, název a pozice, `Ctrl+šipky` vs. líc/rub a vícestránkové dokumenty, záznam bez médií / chybějící soubor, asynchronní přednačítání.
- Relevantní regrese dotčených částí (`RadimHub.Archivist.Tests`, Heritage/Backup V2 testy v `RadimHub.Tests`), bez plošné regrese.
- Povinná vizuální kontrola upraveného UI v Light i Dark motivu (Nastavení › Záloha galerie, `MediaBackupDialog`, `MediaRestoreDialog`, `ImageViewerForm`, `MultiPageViewerDialog`).

---

## 5. Implementovaný rozsah (Blok A + Blok B)

### Blok A – `HER-142-01` (Nezávislá záloha galerie)
- **Datová vrstva (`RadimHub.Archivist.Data` 1.4.0):**
  - `MediaSnapshot.cs`: zavedena verze manifestu **`version: 2`** (`IndependentVersion = 2`) s povinným `"catalogBackup": null` pro nezávislé zálohy galerie, při zachování striktní zpětné čitelnosti **`version: 1`** (povinné `"catalogBackup": { ... }`) a odmítnutí jakýchkoliv jiných verzí (`newerFormat`) nebo kombinací (`v1` bez `catalogBackup`, `v2` s `catalogBackup` → `snapshotDamaged`). Round-trip bajtová identita zachována pro v1 i v2.
  - `MediaBackup.cs`: přidána cesta `PrepareIndependent(...)` a samostatné dokončení `Copying.Finish()` bez čtení katalogového `.rhbackup` a bez kontroly otisku katalogu, při zachování SHA-256 integrity všech objektů, zámků úložiště a kontroly neměnnosti originálů (`sources.Signature`).
  - `MediaRestore.cs`: koordinovaná obnova (`RequireCoordinated`) odmítá `v2` (`notPaired`); samostatná obnova funguje bez jakéhokoliv katalogového archivu. Přidány `MediaConnection.CheckStandalone(...)` a `MediaConnection.ConnectStandalone(...)`, které před připojením obnovené složky ověří SHA-256, existenci katalogů i každou deklarovanou obrazovou vazbu – při libovolném nesouladu (`catalogMismatch`, chybějící/poškozený soubor) připojení odmítnou (`connectionDamaged`) beze změny katalogu nebo `mediaFolders`.
  - `CatalogBackupBridge.cs`: přidána výhradně read-only metoda `FindLatestArchiveAsync(CancellationToken)` pro zjištění poslední ověřené katalogové zálohy v Backup V2 (pouze diagnostika).
  - `LocalSettings.cs` / `CatalogStore.cs`: bezpečné čtení `MediaBackupFolder` s tichým ignorováním starého nebo poškozeného `mediaBackup.mode`; `SetMediaBackupFolder` čistí zastaralý klíč `"mode"` a zachovává `folder`, `operations`, `check`, `archives`, `mediaFolders`, `gallery` i všechny neznámé klíče v `workspace.json`.
  - `MediaStatus.cs`: `FindArchive` a `RememberArchive` bezpečně pracují s `CatalogBackup == null`.
- **Shell (`RadimHub.Shell` 1.0.1 – schválená varianta A):**
  - `ShellComposition.cs`: odpojeno `archivist.ArchiveCatalogs = v2.ArchiveCatalogsAsync` – Heritage nikdy nespouští Backup V2. `CatalogBackups = v2` zůstává napojené pro read-only diagnostiku a čtení/ochranu historických R4 `v1` záloh.
  - `V2Live.Heritage.cs`: implementována read-only metoda `FindLatestArchiveAsync(CancellationToken)` přes spravované i ruční `.rhbackup` archivy.
  - `V2Live.CollectHeritageProtectedIds`: pattern match `CatalogBackup.BackupId` přirozeně ignoruje `v2` (`null`) a nadále beze změny chrání všechny existující připnuté R4 `v1` archivy. Formát Backup V2 beze změny.
- **UI Heritage (`RadimHub.Archivist` 1.5.0):**
  - `SettingsView.Media.cs` & `SettingsView.cs`: odstraněn přepínač režimu („Jen katalog“ / „Katalog a média“) i `ModeChosen`; sekce jednoznačně komunikuje samostatnou zálohu galerie (pouze originální obrázky bez náhledů/mezipaměti; katalog řeší Backup V2 RadimNexusu); tlačítko `Zálohovat galerii…` aktivní přímo po výběru úložiště; přidán read-only řádek `Katalog (Backup V2)` s diagnostikou rozdílu stáří (`MediaText.CatalogAgeDiagnostic`).
  - `MediaBackupDialog.cs`: odstraněno ruční vytváření i výběr `.rhbackup` a automatické vyvolání Backup V2; náhled se připraví rovnou přes `MediaBackup.PrepareIndependent` + read-only diagnostiku stáří.
  - `MediaRestoreDialog.cs`: samostatná obnova galerie bez katalogového archivu jako výchozí cesta; sekce koordinované obnovy a výběr `.rhbackup` se zobrazí výhradně u starších spárovaných R4 `v1` záloh.
  - `ArchivistWorkspace.MediaBackup.cs`: odstraněna `ChooseModeAsync`; po dokončení samostatné obnovy nabídnuto `Ověřit a připojit…` (`CheckStandalone` → `ConnectStandalone` s odmítnutím při nesouladu vazeb).

### Blok B – Continuous Gallery Viewer
- `GalleryViewerContext.cs`: neměnný kontext aktuálního filtrovaného a seřazeného seznamu výsledků (`_selection.Results` z katalogu, kolekce nebo Hledám) s pozicí (`12 / 148`), názvem záznamu, necyklickým pohybem `Move(delta)` a náhledem sousedů `Peek(offset)`.
- `ImageViewerForm.cs`: horní lišta záznamů (`« Předchozí záznam`, tučná pozice `1 / 4`, název záznamu se zkrácením, `Další záznam »`) oddělená od lišty stran a zoomu; `ProcessCmdKey` zpracovává `Ctrl+Left` / `Ctrl+Right` (přepínání záznamů) nezávisle na `Left` / `Right` / `PageUp` / `PageDown` (líc/rub a strany záznamu); omezená zrušitelná přednačítací cache sousedů mimo UI vlákno (`MaxPrefetchEntries = 4`, `CancellationTokenSource`, úklid při `Dispose`); bezchybné zobrazení záznamů bez médií a s chybějícím souborem na disku bez blokování navigace.
- `MultiPageViewerDialog.cs`: podpora `GalleryViewerContext` s vlastní lištou záznamů (`« Záznam`, pozice a název, `Záznam »`) a klávesami `Ctrl+Left` / `Ctrl+Right` s přenačtením `DocumentOverview`, vhodného režimu (`Spread` / `AccordionStrip` / `SinglePage`) a filmstripu; běžné šipky `Left` / `Right` zůstávají pro strany/dvoustrany/panely.
- `ArchivistWorkspace.Media.cs` & `ArchivistWorkspace.Detail.cs`: předání `GalleryViewerContext.FromSelection(_selection.Results, entry)` při otevírání `ImageViewerForm` a `MultiPageViewerDialog`.

---

## 6. Výsledky ověření a testů (25. 12. 2026, Release win-x64, izolované profily)

| Sada / kontrola | Stav | Výsledek | Poznámka |
| --- | --- | --- | --- |
| `dotnet build RadimHub.slnx -c Release` (po aktualizaci verzí) | **PASS** | 0 chyb, 0 varování | Kompletní řešení (38 projektů) |
| `RadimHub.Tests --heritage-15` (Blok A + Blok B + Light/Dark snímky) | **PASS** | **7 / 7** (`HER15-A1`–`A5`, `HER15-B1`–`B2`) | Ověřeno před i po změně verzí; izolovaný profil pod `artifacts/_her15_tmp` |
| `RadimHub.Archivist.Tests` (datová vrstva, R3, R4 v1+v2, import/export, vyhledávání, statistiky, multi-page) | **PASS** | **228 / 228** (0 failed, 0 skipped) | Včetně zpřísněného `ManifestStrict` (v1 vs v2 vs v3 + round-trip v2) |
| `RadimHub.Tests --plat-sd1` (Backup V2, Recovery, ochrana R4 v1, ManualCleanup, integrace 8 modulů) | **PASS** | **7 / 7** | Ověřeno před i po změně verzí |
| `RadimHub.Tests` (výchozí headless sada: Shell, Core, Branding, Versions, ChangelogCatalog) | **PASS** | **81 / 81** | Ověřeno před i po změně verzí |
| Vizuální kontrola upraveného UI (Light + Dark, 10 PNG) | **PASS** | 10 / 10 bez vad | Prohlédnuto přes `read_file` ve vysokém rozlišení (viz § 7) |
| Plošná regrese nedotčených modulů a historické zátěžové/ZIP64/3k–10k testy | **Převzato** | z `main` (`ec8c2c4` / Shell 1.0.0) | Mimo rozsah cílené regrese dle zadání |
| Interaktivní fokusované desktopové UI testy (`--archivist` na sdílené ploše) | **NOT RUN** | — | Nevyvolávána viditelná modální okna ani krádež fokusu ve sdílené Windows relaci; UI ověřeno offscreen v `HER15-A5`, `HER15-B1`, `HER15-B2` |
| Nezávislé review (Ruby) | **NOT RUN** (akceptováno uživatelem) | Radim schválil přímý merge do `main` a publikaci do `artifacts/current` 25. 12. 2026 |

---

## 7. Vizuální důkazy (Light & Dark)

Všechny snímky pořízeny z běžících WinForms oken a dialogů v Release sestavení (uloženy v `docs/evidence/heritage-1.5/`):

| Obrazovka / dialog | Dark motiv | Light motiv | Zjištění vizuální kontroly |
| --- | --- | --- | --- |
| Nastavení Heritage – Záloha galerie (média) | [her15-settings-gallery-dark.png](evidence/heritage-1.5/her15-settings-gallery-dark.png) | [her15-settings-gallery-light.png](evidence/heritage-1.5/her15-settings-gallery-light.png) | Bez přepínače režimu, jasné oddělení od Backup V2, viditelná read-only diagnostika stáří, čisté rozložení bez oříznutí. |
| Dialog Záloha galerie (`MediaBackupDialog`) | [her15-backup-dialog-dark.png](evidence/heritage-1.5/her15-backup-dialog-dark.png) | [her15-backup-dialog-light.png](evidence/heritage-1.5/her15-backup-dialog-light.png) | Bez ručního výběru/vytváření `.rhbackup`, jasně uveden rozsah (jen originální obrázky) i read-only diagnostika. |
| Dialog Obnova galerie (`MediaRestoreDialog`) | [her15-restore-dialog-dark.png](evidence/heritage-1.5/her15-restore-dialog-dark.png) | [her15-restore-dialog-light.png](evidence/heritage-1.5/her15-restore-dialog-light.png) | Samostatná obnova `v2` bez pole pro katalogový archiv; čisté zarovnání a kontrast. |
| Continuous Gallery Viewer (`ImageViewerForm`) | [her15-viewer-dark.png](evidence/heritage-1.5/her15-viewer-dark.png) | [her15-viewer-light.png](evidence/heritage-1.5/her15-viewer-light.png) | Horní lišta záznamů (`1 / 4 · Praha – Hradčany`) čistě oddělena od lišty stran a zoomu; správný stav hraničních tlačítek. |
| Continuous Gallery Viewer (`MultiPageViewerDialog`) | [her15-multipage-viewer-dark.png](evidence/heritage-1.5/her15-multipage-viewer-dark.png) | [her15-multipage-viewer-light.png](evidence/heritage-1.5/her15-multipage-viewer-light.png) | Horní lišta záznamů (`2 / 2 · Leporelo Krkonoše`) nad lištou stran/režimů, plně načtené panely i filmstripové náhledy. |

---

## 8. Známá omezení a zbytková rizika

- **Diagnostika nesouladu stáří záloh** je čistě informativní (read-only porovnání času a otisku poslední dostupné zálohy katalogu v Backup V2 vůči aktuálnímu katalogu / záloze galerie). Neposkytuje transakční garanci konzistence mezi oběma nezávislými zálohami.
- **Starší R4 `v1` zálohy:** nadále se čtou, obnovují i chrání připnutím v Backup V2; nové nezávislé zálohy `v2` již katalogové archivy nepřipínají.
- **Offscreen vs. živá interaktivní relace:** vizuální a klávesové scénáře `HER15-A5`, `HER15-B1`, `HER15-B2` byly ověřeny offscreen (`Opacity=0`, `DrawToBitmap`, `ProcessCmdKey`); fyzický multi-DPI/myšový průchod na produkčním profilu zůstává na ověření při uživatelském akceptačním testu.

---

## 9. Stav předání a vydání

- **Aktuální stav (25. 12. 2026 – RELEASED):** **Heritage 1.5.0** (`RadimHub.Archivist` `1.5.0`, `RadimHub.Archivist.Data` `1.4.0`, `RadimHub.Shell` `1.0.1`) byla na výslovné schválení uživatele sloučena do `main` a publikována jako Release win-x64 self-contained do `artifacts/current`.
- **Rozsah vydání:** kompletní Blok A (`HER-142-01` – nezávislá záloha galerie s R4 `version: 2`, zachováním čitelnosti/ochrany R4 `v1` a read-only diagnostikou stáří) a Blok B (`Continuous Gallery Viewer` v `ImageViewerForm` a `MultiPageViewerDialog`).
- **Výjimky akceptované při vydání:** plošná regrese nedotčených modulů převzata z `main` (`ec8c2c4` / Shell 1.0.0), fokusované interaktivní desktopové UI testy a nezávislé review Ruby `NOT RUN` na rozhodnutí uživatele.
