# Vlastnictví dat RadimNexus (RadimHub)

Výchozí kořen uživatelských dat je `%LOCALAPPDATA%\RadimHub`. Všechny produkční zápisy chráněných úložišť procházejí sdílenou branou obnovy (`RecoveryLifecycle.EnterWriter`) a bezpečným atomickým zápisem (`DocumentFile` – dočasný soubor ve stejné složce, `WriteThrough`, `Flush(true)`, ověření revize/SHA-256 před nahrazením, `File.Move`). Poškozený, neznámý nebo externě změněný soubor se nikdy automaticky nepřepisuje.

## Přehled vlastníků dat (Shell a 8 vydaných modulů)

| Komponenta | Umístění dat | Hlavní soubory a formát | Backup V2 | Poznámka k externím datům |
| --- | --- | --- | --- | --- |
| **Shell** | `Shell/` | `settings.json` (schéma 1), stav a předvolby plánu | Ano (`Shell`) | Motiv, okno, tray, rozložení Domů, připnuté poznámky (`appearance.notes`) |
| **Pathfinder** (`Rozcestnik`) | `%LOCALAPPDATA%\Rozcestnik\` *(historická výjimka)* | `links.json` (schéma 4 pod sdíleným singleton mutexem) | Ano (`Rozcestnik`, lokální V2 cíl) | Cílové soubory a složky odkazů zůstávají mimo zálohu |
| **Prism** (`ImageConverter`) | `Modules/ImageConverter/` | `profiles/`, `workspace.json` (v2), `assets/` (`library.json`, `blobs/`, `library.lock`), `worklist.json` (v3, provozní) | Ano (`ImageConverter`, payload v3; 4-členná V2 disková sada pro Replace) | Zdrojové a převedené obrázky uživatele ani `worklist.json` se nezálohují |
| **Synapse** (`XmlFeedExplorer`) | `Modules/XmlFeedExplorer/` | `library/feed.db` (SQLite v15, jednosměrná migrace z v14), `snapshots/`, `indexes/`, `workspace.json` | Ano (`XmlFeedExplorer`, jen ruční záloha se souhlasem nad volným textem) | Ochranné kopie před migrací v14→v15 v `Recovery/catalog-migration` |
| **Calendar** (`Kalendar`) | `Modules/Kalendar/` | `calendar.json` (schéma 1–3, monotónní převod), `workspace.json` (v1), `migration/` (ochranné kopie) | Ano (`Kalendar`, payload v2, oba cíle) | Rozepsaný koncept není součástí zálohy |
| **Memoir** (`Memoir`) | `Modules/Memoir/` | `memoir.json` (schéma 2, schéma 1 se dál čte) a `memoir-layout.json` (jen způsob zobrazení: mřížka, sbalené větve, Hotové dolů, zoom; není v záloze) | Ano (`Memoir`) | Autosave 800 ms; ruční záloha a obnova nejprve uloží rozpracovaný text |
| **Mastermind** (`Mastermind`) | `Modules/Mastermind/` | `managed/maps/` (`*.mmind` v1–v6, `library.json` se schématem 2 od 0.7.0, transakční kontejner `library.mmpack` pro vlastní ikony a šablony), `library-before-0.7.0/` (kopie katalogu před převodem, mimo zálohu), `workspace.json` | Ano (`Mastermind`, disková kolekce V2; zpětně čte i starší zálohy 0.6.0) | Samostatné externí `.mmind` soubory a cíle externích odkazů zůstávají mimo zálohu |
| **Cookbook** (`Cookbook`) | `Modules/Cookbook/` | `managed/library/cookbook.db` (SQLite, schéma 2 od 0.2.0, schéma 1 se při prvním otevření převede; včetně zmenšených fotografií) | Ano (`Cookbook`, celá databáze jako konzistentní snímek) | Obnova jen v režimu Nahradit; složka `managed` je soukromá |
| **Singularity** (`ArchiveTool`) | `Modules/ArchiveTool/` | `profiles/` (`compress` a `extract` profily v1), `Recovery/ArchiveTool/` (průběžný žurnál extrakce v2) | Ano (`ArchiveTool`, pouze profily) | Vstupní data, výsledné ZIP archivy, rozbalené složky ani žurnály se nezálohují |
| **Heritage** (`Archivist`) | `Modules/Archivist/` | `managed/catalogs/` (`catalog.json`, `source.json`, `import-report.json`, `preferences.json`, `places.json`, žurnál přejmenování R3), lokální `workspace.json` (cesty složek médií na tomto PC), cache náhledů a mapových dlaždic | Ano (`Archivist`, katalogy bez originálních obrázků; pouze režim Nahradit) | Originální obrázky spravuje oddělené mediální úložiště R4; spárované katalogové archivy jsou chráněny pinem (`ProtectArchiveAsync`) |

## Globální zálohy a obnova (Backup V2 a Recovery)

| Složka | Obsah a správa |
| --- | --- |
| `Backups/V2/archives/` | Ruční a importované ověřené archivy `.rhbackup` (vlastní soukromá NTFS ACL). |
| `Backups/V2/managed/` | Evidence automatických záloh V2 (`automatic-state.json`, `.managed-*`, `automatic.lock`, archivy `radimhub-auto-*.rhbackup`). Starší zálohy se nikdy nemažou automaticky; uvolňují se výhradně ručně přes `Uvolnit starší automatické zálohy…` s tvrdou ochranou připnutých archivů, Heritage R4 a poslední ověřené úplné zálohy aktivního plánu. |
| `Backups/V2/stage/` | Dočasné přípravy náhledů obnovy V2. |
| `Backups/Automatic/` | Historické V1 soubory (od SPB-V2-CLEANUP se nevytvářejí, nečtou ani nemažou). |
| `Recovery/` | Soukromá NTFS složka obnovy (`restore.lock`, `pending/`, `active/`, `staging-*`, dokončené body návratu `completed-*`, `catalog-migration/`, `ArchiveTool/`). Read-only stav a bezpečný export diagnostiky zobrazuje `Nastavení › Zálohování a údržba › Diagnostika a úložiště`. Provozní postupy viz [RECOVERY_OPERATIONS.md](RECOVERY_OPERATIONS.md). |

## Politika ochrany dat
- Záloha V2 ani ruční uvolnění automatických záloh nikdy nemodifikují ani nemažou originální soubory uživatele mimo vymezená úložiště.
- Obnova dat (Restore) zmrazí dotčené editory, odvodní úlohy a při commitu vynutí řízený restart aplikace, aby zastaralá instance nemohla přepsat obnovená data.
- Složka `Recovery` vyžaduje soukromá oprávnění NTFS (aktuální uživatel + SYSTEM) na místním pevném disku bez symbolických odkazů a junction; RadimNexus oprávnění nikdy tiše nepřepisuje.
