# RH-050 – závěrečná kvalifikace (SPB-08, SPB-09)

> **RH-050 je uzavřená (5. 12. 2026).** Vydání je v `main` od fast-forward na `7662179` a finální kandidát je nasazený v `artifacts/current`, viz kap. 14.5.
>
> **Aktualizace SPB-09.** Závěrečné review na `ca21875` skončilo verdiktem GO s podmínkami bez P0 a P1. Vypořádání nálezů, doplňující review a nové důkazy jsou v kap. 13. Kapitoly 7, 8, 9 a 11 odpovídají stavu po SPB-09. Ostatní kapitoly popisují měření SPB-08 a platí dál.

Podklad pro nezávislé review větve `feature/settings-profiles-backup` proti `main` (`origin/main` = `63c2e67`). Shrnuje akceptační kritéria RH-050, důkazy, úplnou regresi, provozní kvalifikaci, nálezy, omezení, distribučního kandidáta, návrh verzí a doporučení.

Zadání a podrobná historie etap jsou v [SETTINGS_PROFILES_BACKUP.md](SETTINGS_PROFILES_BACKUP.md). Pravidla práce jsou v [AGENTS.md](../AGENTS.md).

## 1. Rozsah a metoda

- **Měřený stav.** Kód je na `17cfc94` (E7). SPB-08 mění jen testy, testovací infrastrukturu a dokumentaci. Produkční kód se v SPB-08 nemění.
- **Prostředí.** Windows 11 Home x64 (10.0.26300), jeden monitor 2560 × 1440 se 100 % (96 DPI). Uživatel bez zvýšených práv. SDK s runtime .NET 10.0.15. Disky NTFS: C: (systém, asi 32 GiB volných), D: (repozitář, HDD, asi 1130 GiB volných), E:, F:.
- **Data.** Všechny testy používají syntetická data v izolovaných kořenech pod `artifacts/`. Skutečný `%LOCALAPPDATA%\RadimHub` ani uživatelské soubory se nepoužily.
- **Rozlišení výsledků.** *Nově naměřeno* znamená běh v SPB-08 na stavu výše. *Převzato* znamená dřívější důkaz s uvedeným důvodem, proč na něj změny nemají vliv.
- **Baseline.** Pro rozlišení dřívějších selhání od regresí větve je `origin/main` exportovaný přes `git archive` do `artifacts/spb-08/main-src` a sestavený zvlášť (`artifacts/spb-08/main-build`). Nejde o klon ani worktree. Po měření se oba adresáře smazaly, stejným postupem je lze vytvořit znovu. Logy baseline zůstávají v `artifacts/spb-08/rerun/main/`.

## 2. Akceptační kritéria RH-050

Stav platí pro `17cfc94` a testové změny SPB-08. Odkazy na důkazy vedou do [SETTINGS_PROFILES_BACKUP.md](SETTINGS_PROFILES_BACKUP.md), kde jsou podrobné části jednotlivých etap. Sloupec „SPB-08“ uvádí sady, které v této etapě prošly nově.

| Požadavek (zadání, část 3) | Implementace | Důkaz | SPB-08 nově | Stav |
|---|---|---|---|---|
| Centrální nastavení přes ozubené kolečko. Sekce Obecné, Vzhled, Moduly, Profily, Zálohování, Obnova, Úložiště, Diagnostika a O aplikaci | [Shell UI](../src/RadimHub.Shell/UI), [MainForm](../src/RadimHub.Shell/MainForm.cs), SPB-06, E6 | „Implementace SPB-06“, „Ověření a podklady pro review E6“ (60 kombinací motivu, měřítka a velikosti) | `--settings-ui` 5/5, `--settings-backup-ui` 1/1, `--review-ui` 6/6, `--shell-ui` 13/13, `--ui` 55/55 | Splněno. Nativní DPI nad 96 neověřeno (kap. 5) |
| Společný technický základ, atomický zápis, detekce poškozených a externě změněných dat, ochrana souběhu a bezpečné výchozí hodnoty | [Storage](../src/RadimHub.Storage), [ShellSettingsStore](../src/RadimHub.Core/ShellSettingsStore.cs), [CalendarStore](../src/Modules/Kalendar), SPB-02, D4.1 | „Implementace SPB-02“, „Ověření D4.1“ | `--settings-shell` 6/6, Kalendář data 44/44, `Restore.Tests` 33/33 | Splněno pro kooperující zapisovače na místním svazku. Nekooperující okno je v kap. 6 |
| Verzování schémat a bezpečné migrace | Image Converter C1, Rozcestník schéma 4, XML katalog v14→v15 (D4.2, D5.3) | „Implementace SPB-07C“, „Ověření D4.2“, „Ověření D5.3“ | `RadimHub.XmlFeeds.Tests d42` 16/16, `--settings-imageconverter` 34/34, `--settings-rozcestnik` 14/14 | Splněno. Migrace 2,4 GB převzata z D4.7 a D5.3 |
| Pracovní profily: CRUD, výchozí a poslední aktivní, rychlé přepínání, centrální správa, export a import, indikace a explicitní uložení konceptu | [Profiles](../src/RadimHub.Profiles), [SettingsProfiles](../src/RadimHub.Shell/UI/SettingsProfiles.cs), Image Converter C2–C3.3 | „Implementace SPB-03“, „Implementace SPB-07C“ | `Profiles.Tests` 13/13, `--settings-imageconverter` 34/34, `--image-workspace` 28/28, `--image-redesign` 18/18 | Splněno. Profily má produkčně Image Converter. Ostatní moduly rodiny nemají (rozhodnutí SPB-07B/C) |
| Globální záloha: jeden verzovaný JSON, výchozích pět komponent, vynechání, bez cache, indexů, snapshotů a přihlašovacích údajů | [Backup](../src/RadimHub.Backup), [HubComponents](../src/RadimHub.Shell/HubComponents.cs), adaptéry modulů | „Implementace SPB-04“, „Implementace SPB-07D.2“, „Ověření E5“ | `Backup.Tests` 12/12, `--settings-xml-export` 12/12, `--settings-integration` 13/13, `--settings-published` 5/5 | Splněno |
| Automatické zálohy: před obnovou, před migrací, pravidelné, cílová složka, retence 10, ruční a cizí soubory nedotčeny, lokální kopie nezávisí na vzdáleném cíli | [AutomaticBackups](../src/RadimHub.Backup/AutomaticBackups.cs), [ShellBackupScheduler](../src/RadimHub.Shell/ShellBackupScheduler.cs), ochranné kopie XML (D4.3) | „Implementace SPB-04“, „Implementace E5“, „Ověření D4.3“ | `Backup.Tests` 12/12 a nové reálné externí cíle (kap. 5) | Splněno. Záloha před aktualizací aplikace je budoucí požadavek. NAS a synchronizační klient neověřeny |
| Obnova: selektivní výběr v obou režimech, náhled, konflikty, integrita, bod návratu, rollback, ochrana neznámých dat, přemapování cest, zotavení po pádu | [Restore](../src/RadimHub.Restore), [RecoveryLifecycle](../src/RadimHub.Integration/RecoveryLifecycle.cs), [ShellRestore](../src/RadimHub.Shell/ShellRestore.cs) | „Obnovovací protokol“, „Implementace SPB-05“, D3–D4, „Akceptační přehled SPB-07E“ | `Restore.Tests` 33/33, `--settings-xml-restore` 62/62, `catalog-apply` 9/9, `catalog-rollback` 8/8, `file-rollback` 12/12, `catalog-publish` 6/6, `workspace-apply` 7/7, `--settings-composition` 17/17, `--settings-published` 5/5 | Splněno. Obnova přes více úložišť je zotavitelná, ne atomická (dle zadání) |
| Rozcestník: kompatibilita se samostatným Rozcestníkem, schématem a ochranou souběhu | Rozcestník B1–B3.1 | „Implementace SPB-07B“ | `--settings-rozcestnik` 14/14, `-b31` 5/5, `--ui` 55/55 | Splněno ve stejné relaci Windows. Více relací viz kap. 9 |
| XML Feed Explorer: logický export, bez kopie živé DB, zachované vazby a ID, místní důkazy a oprávnění se nepřenášejí | [XmlFeedExplorerBackup](../src/Modules/XmlFeedExplorer/XmlFeedExplorerBackup.cs), [XmlRestoreWorkspace](../src/Modules/XmlFeedExplorer/XmlRestoreWorkspace.cs), D1–D5 | „SPB-07D.1 Audit“, „Akceptační kritéria D4.1–D4.7“ | XML sady obnovy a exportu (výše), `--settings-xml-lifecycle` 12/12, `--settings-xml-live-validation` 7/7 | Splněno |
| Kalendář: obsah, ID a pořadí poznámek zachovány | Kalendář B1, B3 | „Implementace SPB-07B“ | Kalendář data 44/44, `--restore` 11/11, UI 40/40 | Splněno |
| Budoucí moduly přes registrační kontrakt | [ComponentRegistry](../src/RadimHub.Integration/ComponentRegistry.cs) | integrační příklad SPB-07 | `--settings-integration` 13/13 | Splněno |

Kritéria SPB-08 z rozdělení etapy (část „Rozdělení a výsledky SPB-07“, řádek SPB-08):

| Kritérium | Stav |
|---|---|
| Matice rozlišuje čerstvé výsledky a převzaté důkazy | Kap. 3 a 5. Převzaté položky mají uvedený důvod |
| Obnova z pádu i po novém spuštění, chování při souběhu | Nově: `--settings-published` 5/5 (skutečné EXE, startovní zotavení, restart), `*-rollback` sady s pády procesu. Souběh viz kap. 5 |
| Reálné externí cíle s konkrétními konfiguracemi a neověřenými případy | Kap. 5 |
| Známé příčiny selhání evidovány, nevysvětlené související selhání blokuje | Kap. 4. Žádné nevysvětlené související selhání |
| Kompletní regrese před finálním vydáním | Kap. 3 |

## 3. Úplná regrese

Všechny sady běžely na uzamčeném Release buildu větve (`dotnet build RadimHub.slnx -c Release -p:RestoreLockedMode=true`, 0 chyb a 0 varování). První běh provedl Codex, který některé skupiny pouštěl souběžně. Selhání z tohoto běhu se zopakovala samostatně a postupně, výsledky jsou ve sloupci „Opakování“. Logy jsou v `artifacts/spb-08/logs/` a `artifacts/spb-08/rerun/`.

### 3.1 Knihovny, úložiště, profily, zálohy, obnova a integrace (vše nově)

| Sada | Výsledek |
|---|---|
| `RadimHub.Backup.Tests` | 12/12. Po přidání režimu externích cílů znovu 12/12 |
| `RadimHub.Profiles.Tests` | 13/13 |
| `RadimHub.Restore.Tests` | 33/33 |
| `--settings-shell`, `--settings-integration`, `--settings-composition` | 6/6, 13/13, 17/17 |
| `RadimHub.Kalendar.Tests` data, `--restore`, UI | 44/44, 11/11, 40/40 |
| `RadimHub.ImageProcessing.Tests`, `RadimHub.ImageDownloading.Tests` | 175/175, 8/8 |
| `RadimHub.ImageBatch.Tests` výchozí | 38/39. C3 je známá vada harnessu (kap. 4) |
| ImageBatch `csv-safety`, `d2`, `d2d`, `e1`, `c4` | 12/12, 18/18, 8/8, 1/1, 21/21 v opakování |
| `RadimHub.XmlProcessing.Tests` | 11/11, včetně izolovaného workeru |

### 3.2 Shell, Rozcestník, Image Converter, UI a životní cyklus modulů

| Sada | Codex (souběžně) | Opakování (samostatně) | `main` (baseline) |
|---|---|---|---|
| `RadimHub.Tests` výchozí | 61/62 | 62/62 | 60/61 |
| `--ui` | 52/55 | 55/55 | 52/55 |
| `--branding` | 4/6 | 6/6 | 4/6 |
| `--module-design` | 8/9 | 9/9 | 8/9 |
| `--image-redesign` | 17/18 | 18/18 | 18/18 |
| `--rozcestnik-theme` | 9/10 | 10/10 | — |
| `--fluent-controls` | 2/3 | 3/3 | 3/3 |
| `--converter-workspace-release` | 0/1 | 1/1 | 0/1 |
| `--file-list` | 1/1 | 1/1 | — |
| `--xml-feed-explorer-f1` | 0/5 | 5/5 | 2/5 |
| `--shell-ui`, `--review-ui`, `--settings-ui`, `--settings-backup-ui` | 13/13, 6/6, 5/5, 1/1 | — | — |
| `--settings-rozcestnik`, `-b31`, `--rozcestnik-group-spacing` | 14/14, 5/5, 1/1 | — | — |
| `--module-layout-f11`, `--fluent-combo`, `--fluent-tabs`, `--preview-panel` | 4/4, 2/2, 1/1, 1/1 | — | — |
| `--image-batch-layout`, `--image-batch-ui`, `--image-batch-retry`, `--image-workspace` | 1/1, 23/23, 5/5, 28/28 | — | — |
| `--settings-imageconverter`, `--settings-xml-lifecycle` | 34/34, 12/12 | — | — |
| `--settings-published` (publikované EXE) | 5/5 | — | — |

Sloupec opakování platí po opravách zastaralých testů z kap. 4. Baseline `main` ukazuje, která selhání existovala už na `63c2e67`.

### 3.3 XML Feed Explorer a jeho knihovny

| Sada | Výsledek |
|---|---|
| `RadimHub.XmlFeeds.Tests`: `b1`, `c1`, `d42`, `d441`, `index`, `index-search`, `updates`, `update-recovery`, `e1`, `mapping`, `f4`, `f41`, `f5`, `f61`, `f62`, `g1`, `g11`, `g2`, `g21`, `g3-hardening`, `g31`, `g31h`, `g32`, `g33`, `g4`, `g41`, `g5`, `g51`, `g5-faults`, `h1-sources`, `h1-dimensions`, `h2`, `h3-index`, `h3-mapping`, `search-omissions`, `v6a`, `v6b-policy`, `v6b-worker`, `v6b-index`, `v6c`, `workflow-mapping` | Vše prošlo (Codex) |
| `RadimHub.XmlFeeds.Tests check` | Codex: pád procesu po 4 krocích při souběžné zátěži. Samostatně 8/8 dvakrát |
| `RadimHub.XmlFeeds.Tests d1` | Po opravě testu prošlo, varianta rezervy 1 TiB vypsala `SKIP` (kap. 4) |
| `--settings-xml-export`, `-restore`, `-catalog-apply`, `-catalog-rollback`, `-file-rollback`, `-catalog-publish`, `-workspace-apply`, `-live-validation` | 12/12, 62/62, 9/9, 8/8, 12/12, 6/6, 7/7, 7/7 |
| UI průchody `RadimHub.XmlFeedExplorer.F2` v publikovaném kandidátovi | Kap. 3.4 |

### 3.4 Uživatelské průchody XML Feed Exploreru v publikovaném kandidátovi

Průchody z `tests/RadimHub.XmlFeedExplorer.F2` běží uvnitř publikovaného `RadimHub.Shell.exe` přes startup hook. SPB-08 je poprvé spouští s izolovaným datovým kořenem. Hook bez `RADIMHUB_ISOLATED_ROOT` odmítne start, takže se skutečný `%LOCALAPPDATA%\RadimHub` nepoužije. Spouštěč je `artifacts/spb-08/journeys.py`, důkazy a snímky jsou v `artifacts/spb-08/journeys/<průchod>/`.

Sada běžela postupně, bez jiné zátěže. Po skončení skutečný `%LOCALAPPDATA%\RadimHub` stále neexistoval.

| Průchod | Výsledek | Poznámka |
|---|---|---|
| F21, F4 + H2 (s restartem), F41, H3 (s restartem), F5, F51, F61, F62, G3, G31, G4151, G62, H1, UX005 (s restartem), UX5B, V6A, V6B, V6C, V6C_FINAL | Prošlo | 19 průchodů napoprvé |
| H21 rozložení a H21 `legacy` → `reopen` | Prošlo | Spouštěč původně spojil `reopen` s běžným rozložením. `reopen` ale ověřuje hodnoty, které zapisuje fixture `legacy` (šířka sloupce 310, `ViewerPageSize` 15). Po správném spárování prošlo obojí |
| G1, G2 | Prošlo po opravě testu | Nález J2 |
| F6 (s restartem), G45 | Prošlo po opravě testu | Nález J1. F6 se při prvním běhu po opravě jednou zastavil na časování (J3) |
| F2 | Selhává, zastaralý | Nález J4 |
| F3, F31 | Selhává, zastaralý | Nález J4 |

Výsledek: 24 z 27 průchodů prochází. Zbylé tři ověřují podobu UI, kterou `main` změnil už před větví.

### 3.5 Neprovedené sady a důvod

- **Dětské režimy a přepínače.** Režimy `*-kill`, `hold-rozcestnik-lease`, `sleep`, `branding-packaged`, `cleanup-failure` a `rozcestnik-dialogs` spouštějí rodičovské sady. Přepínače `only`, `screenshots` a `open-only` jen zužují běh.
- **Benchmarky.** `rozcestnik-perf`, `--settings-xml-qualification`, XmlFeeds `*-perf` a `bench` se neopakovaly. Algoritmy migrace, kopie a kontrol se od D5 (`aad8f69`) nezměnily. E2 přidala jen vstup do brány na zápisovou transakci, takže výsledky D4.7 a D5.3 platí.
- **`csv-excel-probe`** vyžaduje Microsoft Excel. **`image-final-captures`** jen pořizuje snímky.

## 4. Nálezy a jejich vypořádání

Žádný nález nevyžadoval změnu produkčního kódu. Testy se upravily jen tam, kde rozbor doložil zastaralé očekávání. Každá úprava zachovává původní záměr kroku.

| # | Selhání | Příčina | Dopad | Rozhodnutí |
|---|---|---|---|---|
| 1 | `--ui`/`--branding`: „Missing About information: RadimHub Shell 0.3.0“, `--converter-workspace-release` a `--file-list` totéž | Pevně zapsaná verze. `main` vydal Shell 0.4.0 (`dd5dc62`). Selhává i na `main` | Žádný | Očekávání čte verzi přes `ComponentVersion.Of(typeof(MainForm))`, jak předepisuje AGENTS.md |
| 2 | Výchozí sada: „Unrelated artwork changed: ImageConverter“ | Test kreslí motiv na `ShellPalette.Surface`. Commit `a1a6020` v `main` záměrně změnil povrch (tmavý 0x203549 → 0x17243D, světlý bílá → 0xECF0FA). Selhává i na `main` | Žádný, samotná kresba je beze změny | Test kreslí na povrch základního commitu. Otisky se pak shodují s baseline `3a10099`, což dokládá nezměněnou kresbu |
| 3 | `--ui`: kontrast karty Rozcestníku 4,50 | Selhává jen na `main`. Na větvi je opraveno v E6 | Žádný na větvi | Bez akce |
| 4 | `--image-redesign` D3: počet základních ovládacích prvků | Selektor profilu ze SPB-07C.2 přibyl nad tři ovládací prvky hodnot | Žádný | Kontrola pořadí `ProfileChoice`, `OutputFormat`, `Quality`, `OutputLocation` |
| 5 | `--module-design`: „Focused selector did not open“ | Test vybral první `FluentComboBox`, což je nyní selektor profilu, bez knihovny profilů záměrně vypnutý | Žádný | Test cílí na `OutputFormat` |
| 6 | `--xml-feed-explorer-f1` (známé od D5 a E7) | Navigace: Mapování, Vyhledávání a Analýza už nejsou zástupné sekce. Spuštění: od D5.3 hlášení pojmenuje fázi otevírání a nabízí zrušení. Budoucí nastavení: `schemaVersion` 2 je od F6 aktuální schéma. Rozložení: navigace se od F11 posouvá (`AutoScroll`) | Žádný, chování odpovídá schváleným etapám | Mapování, Vyhledávání a Analýza ověřují své skutečné podtitulky. Spuštění přijme text kterékoli fáze otevírání a vyžaduje viditelné `CancelCatalogOpen`. Budoucí schéma je 3. U rozložení se položka posune do zobrazení a musí ležet celá ve viditelné oblasti postranního panelu i modulu. Výsledek 5/5 |
| 7 | XmlFeeds `d1`: neplatná rezerva | `IndexBudgets.Validate` omezuje `FreeReserve` na 1 TiB. Svazek repozitáře má asi 1 130 GiB volných, takže největší platná rezerva nemůže chybět | Žádný, závisí na prostředí | Varianta se spouští jen pod limitem, jinak `SKIP` s důvodem. Ostatní dvě varianty rozpočtu zůstávají |
| 8 | XmlFeeds `check` pád, ImageBatch `c4` „Case flag: 5“, `--rozcestnik-theme`, `--fluent-controls`, F1 Retention | Souběžná zátěž a sdílený pracovní adresář v běhu Codexu | Žádný | Samostatné opakování prošlo, viz kap. 3 |
| 9 | ImageBatch C3: „Registrace DragDrop se nezdařila“ | Asynchronní `Main` harnessu nemá `[STAThread]` a po prvním `await` pokračuje na vlákně MTA. Selhává i na `main` | Jen harness, produkční Shell je STA | Technický dluh testu |
| 10 | Codex `xmlprocessing-worker` exit 78 | Nejde o test, ale o vnitřní režim dětského procesu. Izolovaný worker ověřuje `xmlprocessing` 11/11 | Žádný | Chyba spouštěče, bez akce |
| J1 | F6, G45: `MissingMethodException` konstruktoru `ExplorerSettings` | E2 přidala do interního konstruktoru volitelný parametr brány. `Activator.CreateInstance(type, path)` volitelné parametry nedoplní | Žádný, týká se jen reflexe v testu | Volání předá `[path, null]`. Krok dál ověřuje starší, neznámé a poškozené nastavení |
| J2 | G1, G2: `CatalogRetired` | Průchod četl piny přes instanci katalogu ukončeného modulu. D5.2 ji záměrně vyřazuje, aby pozdní volání nedosáhlo na obnovený katalog | Žádný, chování je záměrné | Piny se po ukončení čtou novou instancí nad stejnou databází. Záměr kroku, tedy uvolnění všech pinů při ukončení, zůstává |
| J3 | F6: „search scope prefilled with working feed“ jednou z dvou běhů | Krok čte text rozsahu ihned po zobrazení lišty pracovního feedu. Kód pracovního feedu ani Vyhledávání větev nemění | Přechodné zpoždění textu v UI, data se nemění | Hlášení nově vypisuje skutečný text. Evidováno jako přerušované selhání testu |
| J4 | F2 („confirmation Politika feedu“), F3 („manual singleton selection“), F31 („XML follows selected row“) | Dialog „Politika feedu“ odstranil commit `bf9b8f0` v `main`. Strom struktury a stránkování XML přepracoval `e0fd6dc` v `main`. Průchody jsou starší (29.–30. 11.). Větev nemění `FeedEditor`, `Viewer*` ani XmlProcessing | Žádný na větvi | Technický dluh XML Feed Exploreru. Baseline na `main` se nespustila, protože hook v `main` nemá izolovaný datový kořen a zapsal by do skutečného `%LOCALAPPDATA%\RadimHub`. Zařazení je doložené historií a diffem |

## 5. Provozní kvalifikace

| Podmínka | Stav | Konfigurace a výsledek |
|---|---|---|
| Nativní DPI 125–200 % a přesun mezi monitory | **Neověřeno** | K dispozici je jen jeden monitor 2560 × 1440 se 100 %. Logické měřítko 100–200 % pokrývají E6 (60 kombinací), `--module-layout-f11` a F1 rozložení. Dopad: chování `PerMonitorV2` při změně DPI za běhu není doložené |
| Čisté Windows x64 | **Neověřeno** | Měřilo se na vývojovém počítači s .NET SDK. Kandidát je framework-dependent a potřebuje .NET 10 Desktop Runtime x64 (kap. 7) |
| Skutečné síťové cesty | **Nově, částečně** | `Backup.Tests --external`: UNC `\\localhost\D$\…` na místní SMB server (loopback). Ověřená kopie je bajtově shodná, kolize se odmítne, soubor `.tmp` nezůstane a cizí soubor ve složce zůstane. Nedostupné sdílení `\\localhost\radimhub-spb08-missing` vyvolá `IOException` a místní automatická záloha vznikne. Skutečný vzdálený server ani NAS se neověřily |
| Mapovaná síťová jednotka | **Nově** | `net use R:` na totéž sdílení, stejné kontroly prošly. Nepřipojená jednotka `Q:\` vyvolá `DirectoryNotFoundException` a místní záloha vznikne. Mapování se poté odebralo. Uživatelova volba trvalých připojení se vrátila na „zapamatovat“ |
| Synchronizované složky | **Neověřeno** | Synchronizační klient na počítači neběží. Dopad: přejmenování a zámky klienta během publikace nejsou kvalifikované. Externí cíl publikuje přes vlastní podsložku s ověřenou kopií, takže konflikt by měl vést k chybě externí publikace, ne ke ztrátě místní zálohy |
| Nedostupné úložiště a oprávnění | **Nově** | Explicitní ACL deny zápisu na cílovou složku vyvolá `UnauthorizedAccessException` a místní záloha zůstane. Odepření se poté odebralo. Starší důkazy (převzato): odepřený zámek, nedostupná cesta a ztráta jednotky v D4.4.2, D4.6 a E4 |
| Nedostatek místa | **Převzato, částečně** | Skutečné `SQLITE_FULL` přes `max_page_count` (D4.6.2), kapacitní preflight s hranicí `Required − 1` (D4.3), injektované `ERROR_DISK_FULL` (D4.6.3). Skutečně plný svazek se neověřil, VHD vyžaduje práva správce |
| Souběh procesů | **Nově a převzato** | Nově: jediná instance a čekání nástupce (`--settings-published`), zámky Rozcestníku (`--settings-rozcestnik`), souběžné běhy záloh (`Backup.Tests`), pády procesu v `*-rollback` a `catalog-apply`. Převzato: souběh selektivní obnovy s pronájmy brány (review E5) |
| Dlouhá migrace a obnova velkého katalogu | **Převzato** | D4.7: katalog 2,4 GB, obnova 201 s, vrácená obnova 245,5 s. D5.3: migrace 107–243 s na HDD. Od D5 se algoritmy nezměnily (kap. 3.5) |
| Dočasné soubory SQLite na systémovém svazku | **Převzato** | Špička 23,8–23,9 MiB na katalogu 2,4 GB (D4.7). C: má asi 32 GiB volných |
| Okno nekooperujícího zápisu workspace | **Zdokumentované omezení** | Kap. 6 |

Externí testy zapisovaly jen do vlastní podsložky `radimhub-spb08-<guid>` v `artifacts/spb-08/ext` a po sobě uklidily. Skutečné uživatelské soubory se nepoužily.

## 6. Bezpečnost a integrita

| Oblast | Mechanismus | Důkaz | Zbytkové riziko |
|---|---|---|---|
| Úplnost a integrita zálohy | Obálka s `integrity.bodySha256`, validace obálky i payloadů, odmítnutí neznámého a změněného obsahu, ověřená kopie externí publikace | `Backup.Tests` 12/12, `--settings-xml-export` 12/12, externí cíle (kap. 5) | Hash chrání proti poškození, ne proti úmyslné záměně. Záloha není podepsaná |
| Citlivá data | Povolovací seznamy payloadů. Bez trezoru, `SecretId`, přihlašovacích údajů a místních oprávnění. Zakrytí cílů Rozcestníku (B3.1). Tajné údaje XML zdrojů v DPAPI | „Soukromí, přemapování a místní potvrzení“, B3.1, `--settings-rozcestnik-b31` 5/5 | Tajný údaj v úseku URL bez rozpoznatelných znaků může projít. Obsah poznámek a názvů je přenášen záměrně |
| Místní schválení obsahu XML | Volný text XML v ruční a plánované záloze vyžaduje místní schválení, změna ho zneplatní | „Ověření E5“, `--settings-backup-ui` 1/1 | — |
| Žádné zápisy při nedořešené obnově | Startovní zotavení před otevřením editorů, `Blocked`/`Deferred` blokují zapisovatele | E4, E7, `--settings-composition` 17/17, `--settings-published` 5/5 | — |
| Ochrana proti zastaralému zápisu | Očekávaná revize, zmrazení a vyřazení editorů, identita předchůdce (PID a čas vytvoření) | E4, N1, N3, `--settings-xml-lifecycle` 12/12 | — |
| Retence a ochrana bodů návratu | Retence 10 jen nad vlastními evidovanými automatickými kopiemi. Ruční, připnuté a cizí soubory zůstávají. Ověřené ochranné kopie XML | „Implementace SPB-04“, D4.3, D4.6.1, `Backup.Tests` | Retence interních kopií XML je jen návrh (D4.3) |
| Migrace existujících dat | Image Converter C1, Rozcestník schéma 4, XML v14→v15 s ochrannou kopií. Starší vydání v15 odmítne bez zápisu | D4.2, D4.7, D5.3, `d42` 16/16 | Migrace drží bránu zapisovatelů až minuty (D5.3) |
| Zachování rozepsaných konceptů | Nevyřešený koncept obnovu odmítne. Koncepty mimo výběr zůstanou | E4, N1, E7 `merge` | — |
| Bezpečný restart a startovní zotavení | Nástupce čeká na předchůdce. Selhání spuštění nechá obnovený stav a ukáže návod | E7, `--settings-published` 5/5 | — |
| Nekooperující zápis | Revize a identita se kontrolují těsně před atomickou publikací | „Omezení po D4.7“ | Proces mimo RadimHub může změnit existující soubor mezi poslední kontrolou a přejmenováním. Záruka platí pro kooperující zapisovače na ověřeném místním svazku. Podporovaný provoz: data RadimHubu nemění souběžně jiné nástroje |

## 7. Distribuční kandidát

- **Sestavení.** `dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false -p:RestoreLockedMode=true -o artifacts/spb-08/candidate` z kódu `17cfc94`. SPB-08 produkční kód nemění, kandidát proto odpovídá konečnému stavu větve.
- **Obsah.** 229 souborů, 116 MiB, z toho izolovaný `XmlWorker` self-contained 78 MiB s vlastním `LICENSE.TXT` a `THIRD-PARTY-NOTICES.TXT` .NET. SHA-256: `RadimHub.Shell.exe` `924e234f…cab3f7`, `RadimHub.Shell.dll` `781f77bd…4bee62`, `XmlWorker/RadimHub.XmlWorker.exe` `87fff5a1…ce73`.
- **Požadavek na runtime.** `Microsoft.NETCore.App` a `Microsoft.WindowsDesktop.App` 10.0.0 nebo vyšší, x64. Stejný model jako dosavadní distribuce ([IMAGE_PROCESSING_DISTRIBUTION.md](IMAGE_PROCESSING_DISTRIBUTION.md)).
- **Přenositelnost.** Kandidát běží ze složky bez instalace. Data leží v `%LOCALAPPDATA%\RadimHub` a v testech byla přesměrovaná na izolovaný kořen. Skutečné publikované EXE ověřil `--settings-published` 5/5 a průchody z kap. 3.4.
- **Závislosti třetích stran.** Magick.NET 15.1.0 (úplné podklady v `ThirdPartyNotices/`), Microsoft.Data.Sqlite 10.0.15 (MIT), SQLitePCLRaw 2.1.13 (Apache-2.0) s nativním `e_sqlite3` (public domain), SharpZipLib 1.4.2 (MIT). Větev nepřidává žádný nový balíček.
- **Nález L1 (P2-4) je vyřešený v SPB-09.** `ThirdPartyNotices` kromě Magick.NET obsahuje skutečné texty pro Microsoft.Data.Sqlite, SQLitePCLRaw, SQLite a SharpZipLib (kap. 13.4).
- **Kandidát SPB-09.** Stejný příkaz bez symbolů (`-p:DebugSymbols=false -p:DebugType=None`) z kódu `cb5d9d0` do `artifacts/spb-09/candidate`. 235 souborů, 116 MiB. Proti kandidátu SPB-08 přibylo jen 6 licenčních souborů, zámkové soubory se nezměnily. SHA-256: `RadimHub.Shell.exe` `5df59a8c…72149`, `RadimHub.Shell.dll` `0646fc96…b33f`, `XmlWorker/RadimHub.XmlWorker.exe` `6c12332f…38f1`.
- **Lokální testovací sestavení.** V SPB-08 a SPB-09 zůstalo `artifacts/current/` beze změny. Finální kandidát vydání se do něj nasadil po merge (kap. 14.5).

## 8. Návrh verzí a changelogů (schváleno 5. 12. 2026)

Uživatel návrh schválil 5. 12. 2026. Storage, Profiles, Backup, Restore a Integration dostaly explicitní 1.0.0, XmlFeeds 0.4.0. Verze a záznamy `CHANGELOG.md` jsou zapsané ve vydání RH-050, nové knihovny, Core a Controls mají vlastní `CHANGELOG.md`. Původní návrh podle pravidel AGENTS.md a skutečného diffu proti `origin/main` (129 souborů v `src`):

| Komponenta | Nyní | Návrh | Odůvodnění |
|---|---|---|---|
| Shell | 0.4.0 | **0.5.0** | Centrální Nastavení, zálohy, obnova, startovní zotavení a řízený restart. SPB-09: upozornění na nečitelnou evidenci automatických záloh, rozlišené hlášení oprávnění složky Recovery a přehled velikostí na stránce Úložiště |
| RadimHub.Core | 0.1.0 | **0.2.0** | `ShellSettingsStore` nad Storage s bránou zapisovatelů, rozšíření `TaskService`. Nový volitelný parametr konstruktoru mění binární signaturu |
| RadimHub.Controls | 0.1.0 | **0.1.1** | Oprava značky výběru `FluentComboBox` |
| Rozcestník | 1.13.0 | **1.14.0** | Záloha, obnova, zakrytí citlivých cílů, neúplné odkazy, brána |
| Image Converter | 0.4.1 | **0.5.0** | Pracovní profily, migrace nastavení, záloha a obnova |
| Kalendář | 0.2.0 | **0.3.0** | Záloha, obnova a bezpečné úložiště |
| XML Feed Explorer | 0.5.0 | **0.6.0** | Záloha a obnova konfigurace, místní schválení, fáze otevírání, zrušení |
| RadimHub.XmlFeeds | 0.3.0 | **0.4.0**, ke zvážení 1.0.0 | Katalog v15 s jednosměrnou migrací. Starší vydání ho odmítne bez zápisu. Nekompatibilita dat by podle AGENTS.md mohla odůvodnit `MAJOR`. SPB-09 přidává licenční podklady SQLite a SharpZipLib |
| Storage, Profiles, Backup, Restore, Integration | bez `<Version>` (1.0.0) | doplnit `<Version>` | Nové knihovny. Návrh je 1.0.0 beze změny zámkových souborů. Varianta 0.1.0 by sjednotila řadu s Core a vyžádala obnovu `packages.lock.json` |
| Contracts, XmlProcessing, XmlWorker, ImageProcessing, FileNaming, ImageDownloading | — | beze změny | Bez změn proti `main` |

**Návrhy záznamů changelogů** (doplní se až po schválení vydání):

- **Shell 0.5.0.** Centrální Nastavení se sekcemi Obecné, Vzhled, Moduly, Profily, Zálohování, Obnova, Úložiště, Diagnostika a O aplikaci. Ruční a plánované globální zálohy s retencí. Selektivní obnova Sloučit/Nahradit s náhledem, konflikty a bodem návratu. Startovní zotavení a řízený restart.
- **Rozcestník 1.14.0.** Záloha a obnova odkazů, skupin a nastavení. Zakrytí citlivých cílů a označení neúplných odkazů. Kompatibilita se samostatným Rozcestníkem (schéma 4).
- **Image Converter 0.5.0.** Pojmenované pracovní profily s výchozím a posledním profilem, centrální správou a explicitním uložením. Migrace dosavadního nastavení. Záloha a obnova.
- **Kalendář 0.3.0.** Záloha a obnova poznámek se zachováním ID a pořadí. Ochrana před zastaralým zápisem.
- **XML Feed Explorer 0.6.0.** Logická záloha a obnova konfigurace bez přenosu místních důkazů a oprávnění. Místní schválení volného textu. Fáze otevírání katalogu a bezpečné zrušení.
- **RadimHub.XmlFeeds 0.4.0.** Katalog v15 se značkou revize, migrace s ověřenou ochrannou kopií, transakční obnova a rollback. Licenční upozornění SQLite, SQLitePCLRaw, Microsoft.Data.Sqlite a SharpZipLib.
- **Poznámka k vydání o jednosměrné migraci v14 → v15.** Text je připravený v [RECOVERY_OPERATIONS.md](RECOVERY_OPERATIONS.md#jednosměrná-migrace-katalogu-xml-v14--v15). Uvádí jednosměrnost, odmítnutí katalogu staršími verzemi a umístění ochranné kopie v `Recovery\catalog-migration`.
- **Core 0.2.0, Controls 0.1.1 a nové knihovny.** Nemají `CHANGELOG.md`. Návrh je založit ho při prvním schváleném vydání.

## 9. Zbývající omezení a technický dluh

- **Neověřená prostředí.** Nativní DPI nad 96 a přesun mezi monitory, čisté Windows, NAS a vzdálené SMB, synchronizační klient, skutečně plný svazek, SSD.
- **Nekooperující zápis.** Viz kap. 6.
- **Více relací Windows.** Rozcestník a jediná instance chrání provoz ve stejné relaci. Souběh dvou relací nad týmiž daty zůstává mimo podporovaný provoz.
- **Délka migrace velkého katalogu.** Na HDD až minuty pod globální bránou zapisovatelů. Zápis kopie nejde přerušit.
- **Licenční upozornění L1.** Vyřešeno v SPB-09 (kap. 13.4).
- **Ochranné kopie bez retence.** Body návratu a migrační kopie RadimHub sám nemaže. Stránka Úložiště ukazuje jejich velikost a [RECOVERY_OPERATIONS.md](RECOVERY_OPERATIONS.md) popisuje ruční úklid. Správa a retence jsou budoucí rozšíření.
- **Ruční řešení stavu Blocked.** RadimHub nemá nástroj pro odblokování. Postup se správcem je v [RECOVERY_OPERATIONS.md](RECOVERY_OPERATIONS.md).
- **Testový dluh.**
  - ImageBatch C3 potřebuje vlákno STA v harnessu.
  - Průchody F2, F3 a F31 odpovídají UI před přepracováním v `main` (J4). F6 má přerušovaně časování kroku rozsahu (J3).
  - Upravený krok rozložení F1 (č. 6) přijímá posun navigace do zobrazení. Kritérium je slabší než původní požadavek, aby se celá navigace vešla bez posunu. Že navigace XML při minimální velikosti okna vyžaduje posun, je UX rozhodnutí k vědomému přijetí při akceptaci.
  - Podle zadání SPB-09 se tyto průchody ani harness nepřepracovávají.
  - Codexův souběžný spouštěč vytváří časové chyby. Regresní sady UI je třeba pouštět postupně.
- **Převzatá omezení.** „Známá omezení“ C1–C3, D3.4–D3.6 a „Omezení po D4.7“ zůstávají v platnosti, pokud je pozdější etapy výslovně neuzavřely.

## 10. Podporovaná prostředí

- Windows 11 x64 s .NET 10 Desktop Runtime x64 (měřeno na 10.0.26300). Windows 10 x64 se v RH-050 neměřil.
- Data RadimHubu na místním pevném svazku NTFS (`%LOCALAPPDATA%`). Jedna instance v jedné relaci Windows.
- Cíl externích záloh: místní složka, mapovaná jednotka nebo UNC cesta. Ověřeno na místním SMB. Ostatní síťová a synchronizovaná úložiště jsou podporovaná jen tak, že jejich výpadek nebo konflikt nezabrání vzniku místní zálohy.
- Měřítko 100–200 % ověřené logicky na monitoru 96 DPI.

## 11. Doporučení

**GO pro uživatelskou akceptaci** po společném review bloku SPB-09.

Odůvodnění:

- Všechna akceptační kritéria RH-050 mají implementaci a čerstvý nebo doložitelně převzatý důkaz.
- Úplná regrese SPB-08 neobsahuje žádné nevysvětlené selhání ani regresi větve (kap. 4).
- Závěrečné review nenašlo P0 ani P1. Všechny čtyři nálezy P2 jsou vypořádané opravou nebo dokumentací s cíleným testem. Doplňující review rizikových částí obnovy XML nenašlo nic nad P3 (kap. 13).
- Skutečné publikované EXE prošlo produkčním startem, obnovou, restartem, nečitelnou evidencí a zkopírovanou složkou Recovery (`--settings-published` 7/7) a 24 průchody XML.

Podmínky a rozhodnutí pro akceptaci:

1. Schválit návrh verzí a changelogů (kap. 8) včetně poznámky o jednosměrné migraci v15. Teprve potom zvýšit `<Version>` a doplnit `CHANGELOG.md`.
2. Přijmout neověřená prostředí a omezení podporovaného provozu z kap. 5, 9 a 10. Hlavně nativní DPI a více monitorů, NAS, synchronizační klient, plný svazek a nekooperující zápis. Vyšší DPI je vhodné ověřit ručně na fyzickém monitoru před vydáním.
3. Přijmout jako vědomá rozhodnutí: uzavřený start při nesprávných oprávněních složky Recovery s ručním postupem, ochranné kopie bez automatické retence a ruční řešení stavu Blocked.
4. Zastaralé průchody F2, F3 a F31, harness ImageBatch C3 a slabší krok rozložení F1 vést jako samostatný testový dluh.

Na jiném počítači je potřeba nové sestavení, protože `artifacts/` se nepřenáší. Postup je v kap. 12.

## 12. Opakování

- **Build:** `dotnet build RadimHub.slnx -c Release -p:RestoreLockedMode=true --artifacts-path artifacts/spb-08/build`.
- **Kandidát:** příkaz z kap. 7.
- **Sady:** `python artifacts/spb-08/rerun.py <štítek> artifacts/spb-08/build/bin core:- core:--ui …`. Formát sad je v hlavičce skriptu, skripty jsou jen v `artifacts/` na tomto počítači. Bez skriptu stačí spustit testovací EXE z `build/bin/<projekt>/release/` s přepínačem sady z kořene repozitáře.
- **Externí cíle:** `RadimHub.Backup.Tests.exe <pracovní složka> --external <cílová složka> --unavailable <neexistující cesta>`. Cíl může být UNC nebo mapovaná jednotka. Test zapisuje jen do vlastní podsložky a po sobě uklidí.
- **Průchody XML:** hook se sestaví příkazem `dotnet build tests/RadimHub.XmlFeedExplorer.F2 -c Release -p:PublishedShell=<absolutní cesta ke kandidátovi>\ --artifacts-path artifacts/spb-08/hook-build`. Kandidát se pak spustí s `DOTNET_STARTUP_HOOKS` na sestavený hook, `RADIMHUB_ISOLATED_ROOT` na izolovanou složku a proměnnou průchodu (například `RADIMHUB_G1_EVIDENCE`). Hook bez izolovaného kořene odmítne start (exit 3).

## 13. Vypořádání závěrečného review (SPB-09)

Závěrečné review proti `main` na `ca21875` skončilo verdiktem GO s podmínkami. Nenašlo P0 ani P1, našlo čtyři nálezy P2 a pět drobností P3. SPB-09 je vypořádává minimálními opravami bez rozšíření RH-050 (commit `cb5d9d0`) a dokumentací. Zadání je v [SETTINGS_PROFILES_BACKUP.md](SETTINGS_PROFILES_BACKUP.md).

### 13.1 Přehled vypořádání

| Nález | Vypořádání | Důkaz |
|---|---|---|
| **P2-1** Poškozená, prázdná nebo novější evidence `automatic-state.json` vyvolá neošetřenou `JsonException`. Výjimka mimo vyjmenované typy nechá plánovač trvale ve stavu „kontrola probíhá“ | **Opraveno.** `AutomaticBackups` převádí chybu deserializace i validace na chybu evidence (`IsUnreadableRecord`). Plánovač dokončí každou kontrolu v `finally` a zachytí i neočekávané výjimky. Evidence se nepřepisuje ani nemaže, zálohy zůstávají. Stavový řádek a Nastavení › Zálohování ukážou konkrétní upozornění s postupem. Po přesunutí evidence další kontrola vytvoří zálohu | `Backup.Tests` 13/13 (prázdná, uříznutá, neznámé pole, schéma 2, ne-UTF-8, přesunutá evidence). `--settings-composition`: nečitelná evidence, neočekávané selhání úlohy. `--settings-published` „backup-record“ nad kandidátem |
| **P2-2** Zkopírovaná datová složka zablokuje start bez rozlišení a návodu | **Opraveno hlášením a postupem.** Uzavřený start zůstává, oprávnění se automaticky nepřepisují a provoz s vypnutou obnovou nevzniká. `RestoreGate` hlásí `RecoveryRootPermissionsException`. Start jen čte obsah složky a rozliší tři případy: bez evidence obnovy s postupem přejmenování, s evidencí nedokončené obnovy se zákazem změn a nečitelný obsah | `--settings-composition` „copied recovery root“: zkopírovaná složka bez evidence, s evidencí a start po přejmenování. `--settings-published` „startup-acl“. Postup v [RECOVERY_OPERATIONS.md](RECOVERY_OPERATIONS.md) |
| **P2-3** Body návratu a migrační kopie rostou bez retence a bez viditelnosti | **Opraveno přehledem a dokumentací.** Stránka Úložiště ukazuje počet a velikost dokončených bodů návratu, migračních kopií katalogu a automatických záloh. Ostatní obsah složky Recovery označuje jako obsah, který nemazat. Výpočet běží mimo vlákno UI, čte jen názvy a délky bez brány, zámku a otevírání souborů a přesměrované položky přeskakuje. `RecoveryArtifacts.Inspect` se nepoužil, protože bere výhradní bránu a hashuje kopie. Automatická retence se nezavádí | `--settings-composition` „Storage page“: velikosti, junction se nesleduje, beze změny souborů, měření během držené výhradní brány. Snímky v tmavém, světlém a minimálním okně. Ruční úklid v [RECOVERY_OPERATIONS.md](RECOVERY_OPERATIONS.md) |
| **P2-4 (L1)** Chybějící licenční upozornění třetích stran | **Opraveno.** Skutečné texty v `src/RadimHub.XmlFeeds/ThirdPartyNotices` se kopírují do výstupu (kap. 13.4) | Přítomnost ověřená v publish výstupu kandidáta |
| **P3-1** Blokovaný start bez návodu | **Zdokumentováno.** Postupy pro Blocked a Deferred v [RECOVERY_OPERATIONS.md](RECOVERY_OPERATIONS.md). Nástroj pro odblokování se nepřidává | — |
| **P3-2** Zastaralý `ARCHITECTURE.md` | **Opraveno.** Tabulka projektových závislostí podle skutečných `ProjectReference` a pravidla hranic | Kontrola proti souborům `.csproj` |
| **P3-3** Poznámka k vydání o migraci v15 | **Připraveno.** Text a umístění ochranné kopie v [RECOVERY_OPERATIONS.md](RECOVERY_OPERATIONS.md), odkaz v kap. 8 | — |
| **P3-4** Chybějící `<Version>` a `CHANGELOG.md` | **Ponecháno na schválení vydání** podle AGENTS.md (kap. 8) | — |
| **P3-5** Testový dluh | **Evidováno** v kap. 9 včetně slabšího kroku rozložení F1. Průchody a harness se podle zadání nepřepracovávají | — |

### 13.2 Doplňující review obnovy XML

Závěrečné review hodnotilo plánování a aplikaci obnovy XML (D3, D4) jen přes dřívější review. SPB-09 tyto části prošlo nově řádkovým čtením kódu: `XmlRestorePlanner` a `XmlRestoreTarget` (`XmlRestorePlan.cs`), `CatalogRestoreWrite` a `CatalogRestoreRollback` v `RadimHub.XmlFeeds`, workspace přes `DocumentFile`, `RestoreCoordinator` a zotavení. Testy se kvůli review neopakovaly, protože SPB-09 tento kód nemění.

Potvrzené záruky:

- Plán obnovy se sestavuje bez zápisu. Revize katalogu se kontroluje uvnitř zápisové transakce (`BeginTransaction(deferred: false)`, tedy `BEGIN IMMEDIATE`) a před commitem se ověří proti očekávané revizi. Zkušební běh končí rollbackem.
- Návrat katalogu probíhá v jedné transakci nad ochrannou kopií připojenou jako `immutable=1`, s ochranou proti kaskádám `ChangeRows` a s obnovou posloupnosti značky revize. Nově publikovaný katalog se při návratu odpojí do `staging/catalog-detached`, nemaže se.
- Workspace se zapisuje přes `DocumentFile` s kontrolou revize a identity souboru.
- Koordinátor připraví kopii, ověří ji a očekávanou revizi a teprve potom zapíše stav Prepared. Značka se zapíše před první aplikací, takže přerušení procesu v kterémkoli kroku vede při startu na návrat, nebo na Blocked.
- Pořadí zámků je jednotné: koordinační zámky XML (`updates.lock`, `acquisition.lock`, `index-writer.lock`) před výhradní branou, vše s omezeným čekáním.

Nálezy P0–P2: žádné. Pozorování P3, bez opravy v RH-050:

1. **ACL katalogu vytvořeného obnovou.** Do instalace bez katalogu se katalog publikuje přes soukromý soubor a má oprávnění jen pro vlastníka a SYSTEM. Je to záměrné a zdokumentované v [RECOVERY_OPERATIONS.md](RECOVERY_OPERATIONS.md) pro kopírování se zachováním oprávnění.
2. **Přesunutý zdroj feedu.** Upsert `FeedSources` s podmínkou `WHERE FeedSources.feed = excluded.feed` u zdroje přiřazeného jinému feedu nic nezmění. Následné ověření rozdíl zachytí a obnovu bezpečně odmítne. Uživatel ale nedostane konkrétní důvod.
3. **Čekání na zámek stahování.** `FeedAcquirer.Lock` se dotazuje na zámek a může přitom držet pronájem zapisovatele. Obnova se pak po omezeném čekání 30 s odmítne. K uváznutí nedojde.

### 13.3 Testy SPB-09

Rozsah odpovídá změnám: Backup, Restore (nová výjimka), Shell (plánovač, hlášení startu, stránka Úložiště) a licenční soubory XmlFeeds. Plánování a aplikace obnovy XML, moduly ani algoritmy kopií a migrace se nezměnily, proto se výsledky SPB-08 převzaly.

| Běh | Výsledek | Obsah |
|---|---|---|
| Release build `RadimHub.slnx`, `-p:RestoreLockedMode=true` | Nově, 0 chyb | Všechny projekty a testy, zámkové soubory beze změny |
| `RadimHub.Backup.Tests` | Nově, 13/13 | Nový test nečitelné evidence a dosavadní testy záloh |
| `--settings-composition`, výběr E3, E5 a SPB-09 | Nově, 13/13 | 4 nové testy SPB-09 a regrese startovního zotavení (E3) a plánovače záloh (E5), které změna přímo zasahuje. Test velikostí poprvé selhal na úklidu vlastní junction v testu. Po opravě testu prošel samostatně i ve výběru SPB-09 |
| `--settings-published` nad `artifacts/spb-09/candidate` | Nově, 7/7 | 5 scénářů E7 a nové „backup-record“ a „startup-acl“ nad skutečným EXE s izolovaným kořenem |
| Vizuální kontrola | Nově | Upozornění na nečitelnou evidenci a přehled Úložiště v tmavém a světlém motivu a v minimální velikosti okna. Snímky jsou v `artifacts/spb-09/shots` |
| Úplná regrese, průchody XML, F1, benchmarky, externí cíle | Převzato ze SPB-08 | Kód těchto cest se nezměnil. Změna Shellu se týká jen plánovače, hlášení startu a stránky Úložiště |

Neprovedeno: úplná regresní sada RadimHubu. Před finálním vydáním ji AGENTS.md vyžaduje, pokud se po akceptaci změní kód nebo závislosti.

### 13.4 Licenční podklady

Verze odpovídají `packages.lock.json` a publikovaným DLL. Verzi SQLite vrátil `select sqlite_version()` nad `e_sqlite3.dll` z kandidáta.

| Součást | Verze | Licence | Podklad v `ThirdPartyNotices` |
|---|---|---|---|
| Microsoft.Data.Sqlite (+ Core) | 10.0.15 | MIT | `Microsoft.Data.Sqlite-10.0.15-LICENSE.txt` (dotnet/efcore, tag v10.0.15) |
| SQLitePCLRaw core, provider, bundle, lib.e_sqlite3 | 2.1.13 | Apache-2.0 | `SQLitePCLRaw-2.1.13-LICENSE.txt` a `-NOTICE.txt` (větev maint_21, shodné s tagem v2.1.12) |
| SQLite (`e_sqlite3.dll`) | 3.53.3 | Public domain | `SQLite-3.53.3-PUBLIC-DOMAIN.txt` |
| SharpZipLib | 1.4.2 | MIT | `SharpZipLib-1.4.2-LICENSE.txt` (tag v1.4.2) |

Přehled a vazba na soubory ve výstupu jsou v `XmlFeeds-README.md`. Všech šest souborů je v `artifacts/spb-09/candidate/ThirdPartyNotices` vedle podkladů Magick.NET.

### 13.5 Opakování SPB-09

- **Build:** `dotnet build RadimHub.slnx -c Release -p:RestoreLockedMode=true -p:UseArtifactsOutput=true -p:ArtifactsPath=<repo>/artifacts/spb-09/build`.
- **Kandidát:** `dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false --artifacts-path artifacts/spb-09/publish-build -p:RestoreLockedMode=true -p:DebugSymbols=false -p:DebugType=None -p:CopyOutputSymbolsToPublishDirectory=false -o artifacts/spb-09/candidate`.
- **Testy:** `RadimHub.Backup.Tests.exe <pracovní složka>`, `RadimHub.Tests.exe --settings-composition --only "SPB-09"` a `RadimHub.Tests.exe --settings-published <kandidát>\RadimHub.Shell.exe <složka důkazů>`.

## 14. Finální vydání RH-050 (5. 12. 2026)

Uživatel schválil SPB-09, přijal výsledky RH-050, známá omezení i technický dluh a schválil verze z kap. 8.

### 14.1 Verze a changelogy

- Shell 0.5.0, Rozcestník 1.14.0, Image Converter 0.5.0, XML Feed Explorer 0.6.0, Kalendář 0.3.0, Core 0.2.0, Controls 0.1.1, XmlFeeds 0.4.0. Storage, Profiles, Backup, Restore a Integration mají explicitní 1.0.0.
- Contracts, XmlProcessing, XmlWorker, ImageProcessing, FileNaming a ImageDownloading se nemění.
- Každá změněná komponenta má záznam se stejným číslem v `CHANGELOG.md`. Core, Controls a nové knihovny dostaly první `CHANGELOG.md`.
- Shell a XML Feed Explorer výrazně uvádějí jednosměrnou migraci katalogu v14 → v15 a ochrannou kopii v `%LOCALAPPDATA%\RadimHub\Recovery\catalog-migration`.
- Kontrola: hlavička posledního záznamu každého `CHANGELOG.md` odpovídá `<Version>` v `.csproj`.
- Zámkové soubory se přidáním `<Version>` nezměnily.

### 14.2 Finální kandidát

- **Sestavení:** příkaz z kap. 13.5 s výstupem do `artifacts/rh-050/candidate`, z commitu `4f15eac`. Pozdější commity vydání mění jen testy a dokumentaci, produkční kód kandidáta je proto shodný s koncem větve.
- **Obsah:** 235 souborů, 116 MiB. Seznam souborů je shodný s ověřeným kandidátem SPB-09. `RadimHub.Shell.runtimeconfig.json` vyžaduje `Microsoft.NETCore.App` a `Microsoft.WindowsDesktop.App` 10.0.0 nebo vyšší.
- **SHA-256:**

  | Soubor | Otisk |
  |---|---|
  | `RadimHub.Shell.exe` | `1c06ea0f…3f02` |
  | `RadimHub.Shell.dll` | `78e3e0cd…d5df` |
  | `XmlWorker/RadimHub.XmlWorker.exe` | `93673898…72ae` |

- **Verze sestavení:** `ProductVersion` všech sestavení RadimHubu v kandidátovi odpovídá `<Version>` v `.csproj`. Jde o Shell (EXE i DLL), čtyři moduly, Core, Controls, Contracts, XmlFeeds, XmlProcessing, ImageProcessing, pět nových knihoven a XmlWorker. FileNaming a ImageDownloading bez vlastnosti `<Version>` mají 1.0.0.
- **Licence:**
  - Šest souborů `ThirdPartyNotices` k SQLite, SQLitePCLRaw, Microsoft.Data.Sqlite a SharpZipLib je bajtově shodných se zdrojem v `src/RadimHub.XmlFeeds/ThirdPartyNotices`.
  - Podklady Magick.NET zůstávají.
  - Verze balíčků v kandidátovi: Microsoft.Data.Sqlite 10.0.15, SQLitePCLRaw 2.1.13 (core, provider, batteries), SharpZipLib 1.4.2.
  - `e_sqlite3.dll` je shodná s kandidátem SPB-09, ve kterém bylo SQLite 3.53.3 ověřené dotazem.
- **`artifacts/current`** se během ověření nezměnil. Nasazení po merge popisuje kap. 14.5.

### 14.3 Závěrečná regrese

Rozsah schválil uživatel. Od kvalifikace SPB-08 (`ca21875`) se změnil kód jen v těchto místech:

- Shell: plánovač záloh, hlášení startu a stránka Úložiště;
- Backup: čtení evidence automatických záloh;
- Restore: `RecoveryRootPermissionsException` jako podtřída `IOException`, kterou volající zpracují beze změny.

Ostatní projekty mají oproti SPB-08 jen nové číslo verze, licenční soubory a changelog. Proto se znovu spustily knihovny a sady Shellu, kterých se změny týkají, a publikované EXE. Ostatní výsledky jsou převzaté z kap. 3 s doloženou nezměněností kódu (`git diff ca21875..HEAD`). UI sady běžely postupně, bez souběžné zátěže.

| Sada | Výsledek (nově) |
|---|---|
| `Backup.Tests`, `Profiles.Tests`, `Restore.Tests` | 13/13, 13/13, 33/33 |
| `--settings-shell`, `--settings-integration` | 6/6, 13/13 |
| Kalendář data, `ImageProcessing.Tests`, `ImageDownloading.Tests` | 44/44, 175/175, 8/8 |
| `ImageBatch.Tests` výchozí | 38/39, známá vada harnessu C3 (kap. 4, č. 9) |
| ImageBatch `csv-safety`, `d2` | 12/12, 18/18. Zbývající sady ImageBatch se převzaly ze SPB-08, běh se zastavil po zúžení rozsahu |
| `RadimHub.Tests` výchozí | 61/62, po opravě testu 62/62 |
| `--ui` | 52/55, po opravě testu 55/55 |
| `--branding` | 4/6, po opravě testu 6/6 |
| `--shell-ui`, `--settings-ui`, `--settings-backup-ui` | 13/13, 5/5, 1/1 |
| `--settings-composition` | 21/21 |
| `--settings-published` nad finálním kandidátem | 7/7 |
| Úložiště se snímky (vizuální kontrola nového textu) | 1/1. Tmavý a světlý motiv i minimální okno jsou čitelné, stránka se posouvá |

Nálezy:

| # | Selhání | Příčina | Rozhodnutí |
|---|---|---|---|
| R1 | Výchozí sada „Independent module versions“, `--ui` a `--branding` „Missing About information: Core 0.1.0“ | Test verzí záměrně připíná Shell 0.4.0 a Core 0.1.0. Test O aplikaci měl pevně zapsané Core a Contracts 0.1.0. Obojí je zastaralé schváleným vydáním | Test verzí připíná schválené 0.5.0 a 0.2.0. Test O aplikaci čte Core i Contracts přes `ComponentVersion` jako ostatní komponenty |
| R2 | `--ui`: „Tile: body click must open once“ (Rozcestník) | Kód Rozcestníku ani jeho testu se od SPB-08 nezměnil. Samostatné opakování `--ui` prošlo 55/55 | Přerušované selhání testu, evidované jako testový dluh |

Skutečný `%LOCALAPPDATA%\RadimHub` před regresí ani po ní neexistoval.

### 14.4 Připravenost na merge

- Před merge byl `origin/main` na `63c2e67`. Tento commit byl merge-base a předkem pracovní větve, takže merge šel provést jako fast-forward bez konfliktů.
- Pracovní strom je po commitu vydání čistý. `artifacts/` není verzovaný a `docs/roadmap-v3` se nezměnil.
- Na jiném počítači je potřeba nové sestavení podle kap. 13.5.

### 14.5 Uzavření RH-050

- **Merge.** Uživatel potvrdil závěrečný report. `origin/main` se 5. 12. 2026 posunul fast-forwardem z `63c2e67` na `7662179`, bez merge commitu a bez force push. `main` i `feature/settings-profiles-backup` pak ukazovaly na stejný commit.
- **Lokální testovací sestavení.** Finální kandidát `artifacts/rh-050/candidate` (z `4f15eac`, produkční kód shodný s `7662179`) se zkopíroval do `artifacts/current/`. Kopie je úplná: 235 souborů, shoda ověřená porovnáním obsahu. `RadimHub.Shell.exe` má SHA-256 `1c06ea0f…3f02`. Na jiném počítači je potřeba nové sestavení podle kap. 13.5.
- **Upozornění pro první spuštění nad skutečnými daty.** Při prvním otevření XML Feed Exploreru se katalog jednosměrně převede na v15. Ochranná kopie stavu v14 zůstane v `Recovery\catalog-migration`. Před prvním spuštěním je vhodné vytvořit zálohu dosavadní verzí.
- **Dokumentační commit.** Záznam uzavření je jediný dokumentační commit přímo v `main`, se souhlasem uživatele. Produkční kód, verze a sestavení se nezměnily a další build ani testy neproběhly.
- **Navazující práce.** Známá omezení a testový dluh (kap. 9, 13 a 14.3) zůstávají evidované pro budoucí vývoj. Následuje konsolidace Roadmapy 3.0, potom rebranding RadimNexus a modernizace Shellu. `docs/roadmap-v3` se v RH-050 neměnil.
