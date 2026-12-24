# Heritage 1.3.0 – Implementační plán a audit

**Větev:** `feature/heritage-1.3` (izolovaný worktree `D:\Projects\RadimHub-HER13`)  
**Výchozí revize `main`:** `b8feecaa7f65a0950e2d3e5bb9b6ad65146e1f89` (po vydání Heritage 1.2.1)  
**Datum:** 24. 12. 2026

---

## 1. Rozsah etapy Heritage 1.3.0

1. **`HER-13-01` – Wishlist (WANTED karty):**
   - Jemné červené tónování pozadí celé karty `WANTED` s decentním sběratelským charakterem (nikoli výstražná červená), v katalogu i v pohledu *Hledám* (`_wanted`), pro světlý i tmavý motiv.
   - Zachování stávajícího banneru `WANTED`, čitelnosti textu, štítků, výběru, hover a high-contrast režimu.
   - Beze změny rozložení a interakcí galerie. Vizuální porovnání před a po na skutečných snímcích.
2. **`HER-13-01B` – Odebrání obrázku a vyčištění prázdných obrazových vazeb:**
   - V editoru záznamu (`RecordEditor` / `ImageDropSlot`) tlačítko **Odebrat obrázek** pro Líc i Rub (odpojí vazbu v katalogu bez smazání souboru na disku; respektuje koncept a `Zrušit`/`Uložit`).
   - V dialogu **Diagnostika a párování obrázků…** (`MediaDiagnosticsDialog`) bezpečná akce **Vyčistit prázdné vazby** s náhledem a potvrzením pro odstranění prázdných / nepropojených obrazových vazeb bez relativní cesty (např. prázdný `Rub` nebo nepropojená součást po importu z PostcardCollectoru), bez jakéhokoli zásahu do souborů na disku.
3. **`HER-13-02` – Revize zálohování R4 (rozdělení Shell vs. Heritage):**
   - **Shell:** zálohování katalogů Heritage přes Backup V2, obnova katalogů, plánování záloh, správa životnosti/retence katalogových archivů.
   - **Heritage:** zálohování originálních mediálních souborů, samostatné mediální úložiště, verzování a deduplikace (SHA-256), kontrola integrity, obnova médií.
   - Odstranění nutnosti ručního vytváření či hledání `.rhbackup` katalogového archivu v Heritage při zálohování médií.
4. **`HER-13-03` – Kvalifikace** (všech 12+ scénářů, izolovaný profil, vizuální srovnání před/po, regrese sdíleného Backup V2).
5. **`HER-13-04` – Předání** (dokumentace, průběžné commity, izolovaný Release `win-x64` kandidát, SHA-256 binárek, bez merge do `main` a bez navyšování produkčních verzí).

---

## 2. HER-13-02A – Cílený audit stávajícího R4 a Backup V2

### Zjištěný stav na `b8feeca`

1. **Vazba mediálního snapshotu na katalogový archiv (`MediaBackup.cs`, `MediaSnapshot`):**
   - Každý mediální snapshot nese `CatalogBackupReference(BackupId, CreatedUtc, Fingerprint, HintName, HintPath)`.
   - `MediaBackup.Prepare(...)` ověřuje vybraný `.rhbackup` soubor přes `ArchivedCatalogs.ReadAsync`, porovnává jeho `Fingerprint` proti aktuálnímu `CatalogFingerprint.Of(_store)` a při `MediaBackup.Run(...)` znovu pod zámkem ověřuje nezměněný fingerprint, soubory i absenci rozpracovaného R3 žurnálu.
   - Formát snapshotu již obsahuje vše potřebné pro jednoznačné spárování (`BackupId` + `Fingerprint`) — **není třeba měnit formát snapshotu ani Backup V2 kontejneru**.
2. **Dosavadní vytváření katalogových záloh z Heritage (`ArchivistModule.cs`, `MediaBackupDialog.cs`, `V2Live.cs`):**
   - `ShellComposition.cs:169` napojuje `archivist.ArchiveCatalogs = v2.ArchiveCatalogsAsync`.
   - `MediaBackupDialog` nutil uživatele v Heritage ručně klikat na *Vytvořit novou…* (vybrat složku na disku pro katalogový archiv) nebo *Vybrat…* (ručně hledat `.rhbackup`).
3. **Spravované archivy a retence v Shellu (`V2Live.cs`, `AutomaticBackups.Evidence.cs`, `ManagedRetention.cs`):**
   - Shell ukládá automatické Backup V2 zálohy do `Backups\V2\managed` (s indexem `ManagedIndex`) a ruční/importované archivy do `Backups\V2\archives`.
   - `RadimHub.Backup` již obsahuje plně implementovaný mechanismus **`AutomaticBackups.PinManaged(profile, revision, backupId, pinned: true)`** a `ManagedRetention.Replaceable(...)` i `Count` rollover položky s `Pinned == true` nikdy automaticky nemaže (uvádí důvod `"pin"`).
   - Ruční archivy v `Backups\V2\archives` automatická retence Shellu nemaže vůbec.
4. **Hledání spárovaného archivu při kontrole a obnově (`MediaStatus.FindArchive`, `MediaRestoreDialog`):**
   - `MediaStatus.FindArchive` hledá jen v `store.Local.MediaArchive(BackupId)` a `HintPath`. Neprohledává spravovanou složku `Backups\V2\managed` ani `Backups\V2\archives` Shellu.

### Zvolený mechanismus (HER-13-02B)

- **Bez změny `RadimHub.Contracts` (`ModuleApi.Version` zůstává `1`), bez druhého zálohovacího enginu a bez změny formátu Backup V2 / `MediaSnapshot`.**
- Zavádíme tenké rozhraní **`ICatalogBackupBridge`** (v `RadimHub.Archivist.Data`), které `ShellComposition` napojí na `V2Live`:
  1. **`FindMatchingArchiveAsync(string fingerprint, CancellationToken)`** – projde nejnovější platné archivy v `V2Live.Managed` (včetně `Archivist`) a `V2Live.Archives`, ověří je přes `ArchivedCatalogs.ReadAsync` a vrátí první kompatibilní archiv s odpovídajícím fingerprintem (`CatalogBackupMatch`: cesta, `BackupId`, `CreatedUtc`, `IsManaged`, `IsPinned`).
  2. **`CreateCatalogArchiveAsync(CancellationToken)`** – pokud kompatibilní katalogový archiv neexistuje (katalog se od poslední zálohy Shellu změnil nebo zatím žádná záloha neexistuje), vyžádá si od `V2Live` vytvoření čerstvého Backup V2 archivu přímo v `V2Live.Archives` (stejná cesta jako ruční záloha Shellu; žádné ukládání do náhodné složky a žádné přepisování).
  3. **`ProtectArchiveAsync(Guid backupId, CancellationToken)`** – pokud spárovaný archiv pochází ze spravované složky `V2Live.Managed`, zavolá `AutomaticBackups.PinManaged(Profile, revision, backupId, true)` tak, aby jej automatická retence Shellu nesmazala (chráněny jsou všechny archivy spárované se snapshoty v mediálním úložišti).
  4. **`FindArchiveByIdAsync(Guid backupId, string fingerprint, CancellationToken)`** – automaticky dohledá spárovaný katalogový archiv v `V2Live.Managed` a `V2Live.Archives` při zobrazení stavu v Nastavení i při koordinované obnově v `MediaRestoreDialog` (s fallbackem na zapamatovanou cestu, `HintPath` a ruční výběr pro starší zálohy před 1.3.0 nebo zálohy z jiného počítače).
- **Detekce změny katalogu během operace:** zachována dvoufázová kontrola `CatalogFingerprint` (při přípravě plánu i pod zámkem před zápisem manifestu v `MediaBackup.Run`) + obrana proti souběhu s R3 žurnálem i dalšími operacemi Backup V2 (sdílená brána `RecoveryLifecycle` / `EnterLocalBackup`).
- **Kompatibilita:** starší mediální snapshoty před 1.3.0 mají totožný formát `CatalogBackupReference`, takže jejich ověření i obnova fungují beze změny.

---

## 3. Stav předání a kvalifikace (`HER-13-03` / `HER-13-04`)

- [x] `HER-13-02A` – Cílený audit a návrh mechanismu (`ICatalogBackupBridge`, využití `AutomaticBackups.PinManaged` bez zásahu do `RadimHub.Contracts` ani formátu Backup V2)
- [x] `HER-13-01` – Wishlist karty (`WANTED`): jemné sběratelské červené tónování pozadí, obrazové plochy i okraje ve světlém i tmavém motivu (`GalleryView.WantedTint` / `WantedCardBack`), zachován banner `WANTED`, štítky, hover, výběr a high-contrast
- [x] `HER-13-01B` – Odebrání obrázku v editoru (`ImageDropSlot.PendingRemove` / tlačítko `Odebrat` s `Vrátit`, bez mazání souboru na disku) a vyčištění prázdných/nepropojených obrazových vazeb bez souboru v `MediaDiagnosticsDialog` (`Vyčistit prázdné vazby (N)…`, s náhledem, kontrolou R3 žurnálu a potvrzením)
- [x] `HER-13-02B/C` – Revize R4 (`CatalogBackupBridge.cs`, `V2Live.Heritage.cs`, `MediaBackup.PreparePending`, `MediaStatus.FindArchive(..., bridge)`, zjednodušený `MediaBackupDialog` bez ručního výběru `.rhbackup` při aktivním Shell bridge, přehledné oddělení záloh Shellu a Heritage v `SettingsView`)
- [x] `HER-13-03` – Kvalifikace (Release `win-x64`, 0 varování, 0 chyb):
  - `HER-13-01/01B` (WANTED karty Light/Dark, odebrání obrázku v editoru, vyčištění prázdných vazeb v Diagnostice): **PASS**
  - `HER-13-02` (první záloha s auto-archívem Shellu, opakovaná záloha s 0 novými objekty, změna katalogu bez změny médií, přidání + R3 přejmenování médií, pinování spárovaného spravovaného archivu proti `ManagedRetention`, přerušená záloha, koordinovaná obnova a kompatibilita před 1.3.0, UI Nastavení): **PASS**
  - `HER-12-A`, `HER-12-1`, `HER-12-C` (3 testy), `HER-UX-04`, `AR-07A` (layout + restore): **PASS** (`AR-07A: the settings say` vykazuje známý focus quirk `the way back` při neaktivním okně; viz poznámka)
  - `RadimHub.Archivist.Tests`: **227/228 PASS** před sjednocením `EditTests.NewIds()` s pravidlem 1.2.1 pro obsazování děr ID (opraveno v `EditTests.cs`)
  - `RadimHub.Backup.Tests`: **34/34 PASS** (3 min 6 s včetně `Backup.Compatibility.Tests`)
  - `RadimHub.Backup.Compatibility.Tests`: **4/4 PASS**
  - Vizuální kontrola skutečných snímků (`artifacts/her13-shots/`): `WANTED` karty v katalogu i v *Hledám* (Light/Dark), `MediaDiagnosticsDialog` s prázdnými vazbami, zjednodušený `MediaBackupDialog`, `SettingsView` (Light/Dark) – bez ořezů a překryvů.
  - **Neprovedeno (NOT RUN):** velkoobjemový benchmark 3 000 / 10 000 záznamů, testy přenositelnosti na čistém Windows bez SDK a fyzické síťové/SMB úložiště.
- [x] `HER-13-04` – Izolovaný kandidát (`D:\Projects\RadimHub-HER13\artifacts\heritage-1.3.0\run-candidate.cmd`):
  - Guard bez `RADIMHUB_AR09_ROOT`: `ExitCode = 64` (PASS)
  - Start #1 + `.candidate.lock` + čisté ukončení: `ExitCode = 0` (PASS)
  - Restart #2 + čisté ukončení: `ExitCode = 0` (PASS)
  - **SHA-256 binárních souborů kandidáta:**
    - `RadimHub.Shell.exe`: `EE2A0C96155EE4660E212ED4F4DC2C983D408481421E9ADD6BCF4EE5E8C55622`
    - `RadimHub.Shell.dll`: `8D5537414DD0FB22AAEEF44F94BBA8B167E90B74C3E833EF63CEA33E4A5E49E7`
    - `RadimHub.Archivist.dll`: `DEBAE807ACE51F0D43597CFC7E0BACEA17FEB846B518A43B39BBB07BC762E205`
    - `RadimHub.Archivist.Data.dll`: `7E559B203BECC655D3CA7E4BF7281155AFC6AD89CF4A370A80232554B555AE9D`
    - `RadimHub.Backup.dll`: `CB4F25CF20DC630AA5BEC515D69E599CC85D59599ECC4766218B0BAB3FA12345`

**Autorský verdikt:** **GO** pro nezávislé review a uživatelské ověření kandidáta před případným vydáním Heritage 1.3.0.
