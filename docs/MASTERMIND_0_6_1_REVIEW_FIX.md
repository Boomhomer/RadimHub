# Mastermind 0.6.1 – Graphics & Styles Review Fix (`MM-GS-RF`)

**Datum:** 25. 12. 2026  
**Výchozí stav:** Mastermind `0.6.0` na `main` (`5a44dbd`), Shell `0.15.1`, Heritage `1.4.0`  
**Cílová verze:** Mastermind `0.6.1` (Shell, Heritage i ostatní moduly beze změny)

---

## 1. Přehled nálezů a provedených oprav

| Nález | Priorita | Stav | Příčina a provedená oprava | Ověření |
|---|---|---|---|---|
| **MM-RV-01** | Vysoká | **FIXED** | `MapTheme.Apply()` měl výchozí `preserveLocalOverrides = false` a UI jej nevolalo s `true`. Výchozí parametr změněn na `preserveLocalOverrides = true`, sjednocena aplikační cesta `Workspace.ApplyThemeToDocument()` ze všech vstupních bodů (toolbar popup, fallback menu, inspektor) se zachováním `LocalStyle`, pravidel úrovní, větví i palet. Přidána explicitní potvrzená akce `Obnovit styly listu…`. | `MM-RV-01` PASS (reálný `Workspace` → `ApplyThemeToDocument(MapTheme.Night)` + save/reload + PNG export) |
| **MM-RV-02** | Vysoká | **FIXED** | Vlastní PNG ikona se zapisovala na disk před kontrolou kapacity `IconLimit = 128` a mimo writer zámek; navíc ukládání 128 samostatných souborů `i-*.png` do `managed/maps` by překročilo 64-souborový limit `RadimHub.Restore.CollectionSnapshot` v Backup V2. Zavedena kontrola velikosti před čtením (`ReadValidatedIconFileBytes`), kompaktní kontejnery `icons.mmassets` a `templates.mmassets` (max 2 soubory v `managed/maps`, plně v souladu s limitem 64 souborů `CollectionSnapshot` bez oslabení Backup V2), atomické transakční metody `ImportCustomIconTransactional` / `SaveCustomTemplateTransactional` / `Delete*Transactional` za společným writer zámkem s rollbackem při selhání zápisu katalogu a nedestruktivní diagnostika `DiagnoseAssets()`. | `MM-RV-02` PASS (128 unikátních ikon, odmítnutí 129. bez osiřelých souborů, duplicita při 128/128, simulované selhání `IOException` u ikon i šablon s rollbackem, kontrola velikosti před čtením, Backup V2 `MastermindTransfer.ReadRevision()`, zachování ikon v existujících mapách) |
| **MM-RV-03** | Vysoká | **FIXED** | Přepnutí starších v1–v5 uzlů (`InheritStyle = false`) na dědění při změně palety, větve, úrovně nebo motivu mohlo zahodit jejich původní explicitní odchylky. Zaveden `StyleResolver.ResolveInheritedBaseMap()` a `StyleResolver.MigrateLegacyNodes()`, které před přepnutím na `InheritStyle = true` převedou rozdíly oproti tehdejšímu základu do `LocalStyle` bez změny schématu (zůstává v6). | `MM-RV-03` PASS (autentická v5 mapa s individuálním formátováním + aplikace palety + změna motivu) |
| **MM-RV-04** | Střední | **FIXED** | Doplněna plná správa vlastních stylů: `PaletteManagerDialog` (vytvoření, odvození kopie, úprava barev a pořadí, uložení, odstranění, ochrana továrních palet) a `PresetManagerDialog` (přejmenování, odstranění, ochrana továrních presetů) + ukládání vlastních presetů vztahů (`SaveRelationAsPreset`) přímo z inspektoru. Kompatibilita `.mmstyle.json` a Backup V2 zachována. | `MM-RV-04` PASS (uložení, načtení, `.mmstyle.json` round-trip, ochrana továrních názvů) |
| **MM-RV-05** | Střední | **FIXED** | `Workspace.Inspector.cs` odvozoval `StyleOverride` přes `Diff(primaryBox.ResolvedStyle, ...)`, takže nastavení hodnoty shodné s primárním uzlem nezměnilo ostatní vybrané uzly. Všechny ovládací prvky inspektoru nyní předávají přímo cílený `StyleOverride` pro právě měněnou vlastnost; doplněna explicitní indikace konkrétních smíšených vlastností a 4. rozsah `Celá mapa`. | `MM-RV-05` PASS (výběr 3 uzlů s různými barvami a tvary, aplikace barvy primárního uzlu aktualizuje všechny 3 bez změny tvarů, 1 Undo krok vrací všechny 3) |
| **MM-RV-06** | Střední | **FIXED** | Doplněna regresní sada `MM-GS-RF` nad reálnými aplikačními cestami, vygenerovány reálné snímky editoru (Light/Dark, 1280×860 a 840×600) v `docs/evidence/mastermind-061/` a aktualizována dokumentace vydání. | `MM-RV-06` PASS (4 snímky vygenerovány a vizuálně zkontrolovány) |

---

## 2. Výsledky testů a kvalifikace (Release `win-x64`)

- **Build:** `RadimHub.Mastermind`, `RadimHub.Shell`, `RadimHub.Tests` — **0 chyb, 0 varování**.
- **`--mastermind-gs-rf`:** **5/5 PASS** (`MM-RV-01`, `MM-RV-02`, `MM-RV-03`, `MM-RV-04 & MM-RV-05`, `MM-RV-06` snímky).
- **`--mastermind-gs` (MM-GS-01 až MM-GS-04):** **4/4 PASS**.
- **`--mastermind-nc` (MM-NC-01, 02, 03, 05, REVIEW):** **5/5 PASS**.
- **`--mastermind-ds`:** **6/6 PASS**.
- **`--mastermind-model`:** **1/1 PASS**.
- **Výkon 200 uzlů (0.6.0 baseline potvrzena):** `theme+palette+geometry = 3 ms`.
- **Vizuální důkazy:** [docs/evidence/mastermind-061/](evidence/mastermind-061/) (`editor-light-1280x860.png`, `editor-dark-1280x860.png`, `editor-light-840x600.png`, `editor-dark-840x600.png`).

### Neprovedené testy a známá omezení (`NOT RUN`)
- **Skutečný 150 % DPI monitor:** `NOT RUN` (ověřeno logické škálování WinForms na lokálním monitoru 100 % DPI; test na fyzickém 150 % monitoru nebyl proveden).
- **Plošná regrese nesouvisejících modulů a interaktivní `LiveShell` UI Backup V2 běh v 0.6.1:** `NOT RUN` v tomto běhu (v 0.6.0 `MM-GS-05` prošel, ale `LiveShell.Dispose()` po zamrazené obnově otevírá modální `MessageBox` ve sdílené uživatelské relaci; integrita Backup V2 0.6.1 s kontejnery `icons.mmassets` / `templates.mmassets` byla ověřena přímo nad `MastermindTransfer` a `CollectionSnapshot` včetně 128 ikon).
- **Nezávislé review:** Autorská kvalifikace nenahrazuje nezávislé review.

---

## 3. Oprava úložiště a Backup V2 (`MM-GS-RF-STORAGE`, 25. 12. 2026)

Po nezávislém review `0.6.1` (původní návrh dvou souborů `icons.mmassets` + `templates.mmassets`) byly odstraněny všechny vady `STORAGE-01` až `STORAGE-05` bez zásahu do sdíleného `RadimHub.Backup` / `RadimHub.Restore` a beze změny verze (`0.6.1`):

- **Jediný atomický kontejner `library.mmpack` (`STORAGE-04`):** Pokud knihovna obsahuje vlastní ikony nebo šablony, jsou `library.json`, `icons/{sha256}.png` i `templates/t-{id}.mmtemplate` uloženy v jediném atomicky vyměňovaném ZIP kontejneru `library.mmpack` (`LogicalId = "library-pack"`). Tím se v `managed/maps` zachovává **plná kapacita 63 spravovaných map + 128 vlastních ikon + 32 vlastních šablon současně** (celkem přesně `64` souborů v `managed/maps` = 63× `*.mmind` + 1× `library.mmpack`, plně v limitu `CollectionSnapshot`). Bez vlastních binárních aktiv zůstává prostý `library.json`.
- **Migrace 0.6.0 → 0.6.1 a zotavení po přerušení (`STORAGE-01`):** `ManagedMaps.MigrateLegacyStorageIfNeeded()` pod společným writer zámkem rozpozná úložiště 0.6.0 (`library.json` + `i-*.png` / `t-*.mmtemplate`) i smíšené stavy, ověří obsah a SHA-256 každé položky, zapíše a přečtením ověří nový `library.mmpack` a teprve poté odstraní ověřené zdrojové soubory (neznámé/osiřelé soubory nikdy nemaže). Opakované spuštění je idempotentní; přerušení před úklidem i poškozený neúplný `library.mmpack` se bezpečně zotaví.
- **Zpětná kompatibilita Backup V2 (`STORAGE-02`):** `MastermindTransfer.MapsTarget` nadále přijímá a validuje starší logické ID záloh 0.5.0 i 0.6.0 (`library`, `m-*`, `i-*`, `t-*`) i nové `library-pack`. Po obnově zálohy 0.6.0 do čistého profilu se data bez ztráty zmigrují do `library.mmpack`.
- **Úplná 1:1 validace kontejneru (`STORAGE-03`):** `ManagedMaps.ValidateLibraryPackStream()` ověřuje bezpečnost cest, absenci duplicit, omezenou rozbalenou velikost, 1:1 úplnost všech ikon a šablon vůči `library.json`, platnost PNG + přesnou shodu SHA-256 a `MapFile.Read` pro každou šablonu — při čtení, migraci, Backup V2 `Capture` i při obnově (`PlanDiskAsync`).
- **Skutečný headless Backup V2 round-trip (`STORAGE-05`):** Nová sada `--mastermind-gs-storage` (`MastermindStorageTests.cs`) bez otevírání modálních UI oken ověřila:
  - Upgrade 0.6.0 → 0.6.1 + idempotenci: **PASS**
  - Přerušení migrace (validní pack + zbytky i poškozený pack + neporušené zdroje): **PASS**
  - Skutečnou obnovu zálohy 0.6.0 do čistého profilu + upgrade: **PASS**
  - Plnou kapacitu **63 map + 128 ikon + 32 šablon současně** + skutečný Backup V2 publish & restore + shodu SHA-256: **PASS**
  - Odmítnutí 129. ikony beze změny SHA-256 `library.mmpack`: **PASS**
  - Odmítnutí chybějící položky uvnitř `library.mmpack` při čtení i zálohování: **PASS**
  - **`FIX-01` (nedestruktivní úklid podle úplného SHA-256):** `CleanupVerifiedLegacySources()` a `AllArchiveEntriesContentMatch()` před odstraněním každého původního souboru, archivu i `library.json` porovnávají úplný 64-znakový SHA-256 proti ověřenému obsahu `library.mmpack`; konfliktní soubory se stejným názvem, konfliktní katalog i konfliktní archiv zůstávají zachovány a diagnostikovány v `DiagnoseAssets()` — **PASS**
  - **`FIX-02` (úplná křížová validace starších záloh 0.6.0 v `PlanDiskAsync`):** `ValidateLegacyBackupConsistency()` před jakoukoli změnou cílového profilu porovnává skutečné úplné SHA-256, rozměry `Width×Height`, platnost PNG i 1:1 jednoznačnost vazeb mezi `library.json` a soubory `i-*.png` / `t-*.mmtemplate`; zálohy s neshodným SHA-256, neshodnými rozměry nebo chybějícím prostředkem jsou odmítnuty už v `Preview` bez zásahu do cílového profilu — **PASS**
  - Kompletní `--mastermind-gs` (5/5), `--mastermind-gs-rf` (4/4), `--mastermind-ds` (6/6), `--mastermind-model` (1/1): **PASS** (200 uzlů: **2 ms**).

---

## 4. Autorský verdikt

**GO** pro produkční nasazení Mastermind `0.6.1` a připravenost základu pro zahájení Mastermind `0.7.0`.
