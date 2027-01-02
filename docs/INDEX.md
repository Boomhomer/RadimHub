# RadimNexus – centrální index dokumentace

Aktualizace Arcade 0.6.0 · 2. 1. 2027. Aktuální vydání: **Shell 1.6.1** (`Core 0.8.1`) s **Arcade 0.6.0** (`Sudoku 0.4.0`, `Hledání min 0.1.0`, `2048 0.1.0`, `Pexeso 0.1.0`), **Scribe 0.4.0** (`PdfProcessing 0.4.0`), **Memoirem 0.5.2**, **Mastermindem 0.10.1**, **Harvesterem 0.4.0** (`ImageProcessing 0.5.1`), **Cookbookem 0.2.0**, **Heritage 1.8.0** (Data 1.7.0), Singularity **1.1.0**, Calendarem 0.8.1, Prismem 0.10.1, Synapse 0.7.2 a Pathfinderem 1.17.1.

## Začni zde

- [Projektová roadmapa](ROADMAP.md) – stabilní RH-ID, schválený rozsah a priority.
- [Pravidla práce agentů](../AGENTS.md) – závazná pravidla checkoutu, testů, předání, verzí a Git operací.
- [Architektura aplikace](ARCHITECTURE.md), [verzování](MODULE_VERSIONING.md), [design modulů](MODULE_DESIGN_GUIDELINES.md).
- [Backup V2](BACKUP_FORMAT_V2.md) a [schválené review B1–B8](BACKUP_FORMAT_V2_REVIEW.md).
- [Harvester: plán a vydání 0.4.0 (výběr fotek)](HARVESTER_0_4_0_PLAN.md), [plán a vydání 0.3.0 (malé spotřebiče)](HARVESTER_0_3_0_PLAN.md), [plán a vydání 0.2.1 (vlastní prohlížeč)](HARVESTER_0_2_1_PLAN.md), [plán a vydání 0.2.0 (s původním číslováním dalších verzí)](HARVESTER_0_2_0_PLAN.md), [plán a vydání 0.1.0](HARVESTER_0_1_0_PLAN.md), [původní roadmapa](HARVESTER_ROADMAP.md), [artwork](HARVESTER_ARTWORK.md), [architektura](HARVESTER_ARCHITECTURE.md), [rozhodnutí](HARVESTER_DECISIONS.md), [předání HV-01L](HARVESTER_HV01.md), [Migration Kit](../migration/harvester/README.md).

## Aktuální vývoj a autoritativní zdroje

| Projekt | Aktuální stav | Zdroj |
| --- | --- | --- |
| Nastavení a Domů SET-A až SET-F | **Vydáno 16. 12. 2026** (SET-01 až SET-12, RH-080) se Shellem 0.12.0, Controls 0.6.0 a Backup 2.1.0, sloučeno do `main`. | [Zadání a stav předání](SETTINGS_MODERNIZATION.md) |
| Pathfinder | Vydáno 1.17.0 (15. 12. 2026, PF-A až PF-D) s Controls 0.5.0 a patch **1.17.1** (16. 12. 2026), sloučeno do `main`. | [Rozsah a předání](PATHFINDER_MODERNIZATION.md) |
| System Tray RH-071 | Vydáno 14. 12. 2026 včetně ST-00. Shell 0.11.0, Pathfinder 1.16.1, Core 0.6.0 a Integration 2.1.0. | [Rozsah, ověření a předání](SYSTEM_TRAY_RH071.md) |
| ADX RH-072 | Vydáno 13. 12. 2026 včetně RH-061 a RH-069. Shell 0.8.0, Core 0.4.0, Integration 1.3.0. | [Rozsah](ADAPTIVE_DESKTOP_EXPERIENCE.md), [Domů](ADX_01.md), [InfoCenter](ADX_02.md), [vydání a ověření](ADX_03.md) |
| Memoir RH-079 | MEM-01 až MEM-03 vydány jako 0.1.0/0.1.1, **0.2.0/0.2.1** (26. 12. 2026), **0.3.0** (27. 12. 2026), **0.4.0** (31. 12. 2026 – obrázky, soubory v SQLite `media.db`, odkazy, tabulky, rámečky; Shell 1.4.0, Backup 2.3.0) a **vydáno 0.5.0 (1. 1. 2027, MEM-KM)** – štítky, oblíbené, historie navigace, stabilní interní/zpětné odkazy, 8 továrních a vlastní šablony, lokální historie verzí, vratný Archiv a Koš, bezpečný Markdown import/export, vektorový PDF export, schéma a Backup V2 payload 4, opravná vydání **0.5.1** (1. 1. 2027) a **0.5.2** (2. 1. 2027 – opravy chyb, po kterých nešlo ukládat), sloučeno do `main`; další etapy 0.4.1 a 0.6.0 nezahájeny. | [0.5.0 Knowledge](MEMOIR_0_5_0_PLAN.md), [0.4.0 Rich Content](MEMOIR_0_4_0_PLAN.md), [0.3.0](MEMOIR_0_3_0_PLAN.md), [0.2.0 Editor](MEMOIR_0_2_0_PLAN.md), [0.2.1 opravy](MEMOIR_0_2_1_PLAN.md), [0.6.0 Calendar](MEMOIR_0_6_0_PLAN.md), [etapa RH-079](MEMOIR_RH079.md) |
| Calendar CAL-EVT | Vydáno 17. 12. 2026 včetně R02. Přímá manipulace a opakování zůstávají v roadmapě. | [Etapa](CALENDAR_CAL_EVT.md), [návod a migrace](KALENDAR.md#návod) |
| Calendar RH-077 | Dokončen; vydání 0.5.0 schváleno s odloženou kvalifikací fyzického DPI a čtečky. | [Etapa a kvalifikace](CALENDAR_RH077.md), [uživatelský návod](KALENDAR.md) |
| Harvester RH-078 | **Vydáno 0.4.0 (2. 1. 2027)** – výběr fotek v galerii před uložením, změna hlavní fotky, velký náhled a rozdělaný výběr, který přečká zavření aplikace; sloučeno do `main`. Navazuje na **0.3.0 (2. 1. 2027)** – 18 značek malých domácích spotřebičů, fotky místo výkresů u Elicy a druhý pokus v prohlížeči při jediném nalezeném obrázku, s `RadimHub.ImageProcessing` 0.5.1 –, **0.2.1 (31. 12. 2026)** – vlastní prohlížeč na pozadí (WebView2, součást Windows) s izolovaným dočasným profilem, poznámka „přes prohlížeč“, ochrana místních adres a přibalené licence WebView2 –, **0.2.0 (31. 12. 2026)** – platformy e-shopů a zbytek velké bílé – a **0.1.0 (31. 12. 2026)** – EPREL, galerie značek velké bílé, automatické hledání galerie a kontrola webů, se Shellem 1.3.0 a `RadimHub.ImageProcessing` 0.5.0. Samostatný modul po malých verzích, FileDownload zůstává oddělený. HV-02 a další etapy se v původní podobě nezahajují. | [Plán a vydání 0.4.0](HARVESTER_0_4_0_PLAN.md), [plán a vydání 0.3.0](HARVESTER_0_3_0_PLAN.md), [plán a vydání 0.2.1](HARVESTER_0_2_1_PLAN.md), [plán a vydání 0.2.0](HARVESTER_0_2_0_PLAN.md), [plán a vydání 0.1.0](HARVESTER_0_1_0_PLAN.md), [původní rozhodnutí](HARVESTER_DECISIONS.md), [původní snapshot](https://github.com/Boomhomer/RadimHub/blob/c18ec1a7548e2eb5f8ab2f41f73cd73c58bb2a8e/docs/HARVESTER_DECISIONS.md) |
| Backup V2 | Vydán v Nastavení (ACTIVATE-RELEASE). SPB-V2-CLEANUP (V2 jako jediný systém záloh, varianta A) **vydán 14. 12. 2026** se Shell 0.10.0, Backup 2.0.0, Integration 2.0.0 a Calendar 0.6.1, sloučen do `main`. | [Specifikace](BACKUP_FORMAT_V2.md), [review](BACKUP_FORMAT_V2_REVIEW.md), [CLEANUP](SPB_V2_CLEANUP.md), [provozní postupy](RECOVERY_OPERATIONS.md) |
| Mastermind | RH-065 (0.1.0), RH-081 (0.2.0), MM-GO (0.3.0), MM-DS (0.4.0), MM-NC (0.5.0), MM-GS (0.6.0/0.6.1) i PLAT patch **0.6.2** dokončeny a sloučeny do `main` (25. 12. 2026). **Vydáno 0.7.0–0.7.2 (26. 12. 2026, MM-DM)** – více otevřených map a knihovna. **Vydáno 0.8.0 (30. 12. 2026, MM-DX a IK-C)** – SVG, výměna JSON/Markdown/OPML, tisk a katalog ikon. **Vydáno 0.9.0 (31. 12. 2026)** – 6 nových diagramů, 5 tvarů, vedení spojnic, zarovnání, `Alt+šipky`, 8 šablon, `.mmind` v7 a JSON v2. **Vydáno 0.9.1 (1. 1. 2027)** – 16 motivů, 14 palet, editor motivů s živým náhledem a 20 šablon. **Vydáno 0.9.2 (1. 1. 2027)** – bezpečný statický SVG import ikon i ilustrací, vektorové značky a `.mmind` v8. **Vydáno 0.10.0 (1. 1. 2027, včetně 0.9.3)** – práce s velkou mapou (živá osnova, focus větve, filtr, přímý proklik odkazů a `← Zpět`, vyčlenění větve do nové mapy), 4 nové struktury (Rodokmen, Vennův diagram, Soustředné kruhy, Koláčový graf), 17-položková galerie struktur, 24 šablon, `.mmind` v9 a JSON v3. **Vydáno 0.10.1 (2. 1. 2027)** – opravy Osnovy, nové mapy z větve, kopírování partnerů v Rodokmenu a práce se zobrazenou větví, formát map se nemění; sloučeno do `main`. | [Changelog 0.10.1](../src/Modules/Mastermind/CHANGELOG.md), [Rodokmen, Venn, Soustředné, Koláč 0.10.0](MASTERMIND_0_10_0_PLAN.md), [Práce s velkou mapou 0.9.3](MASTERMIND_0_9_3_PLAN.md), [Vlastní SVG a značky 0.9.2](MASTERMIND_0_9_2_PLAN.md), [Motivy a editor 0.9.1](MASTERMIND_0_9_1_PLAN.md), [Nové druhy diagramů 0.9.0](MASTERMIND_0_9_0_PLAN.md), [Data Exchange & Print 0.8.0](MASTERMIND_0_8_0_PLAN.md) a [formát JSON](MASTERMIND_JSON.md), [Document Management 0.7.0](MASTERMIND_0_7_0_PLAN.md), [Review Fix 0.6.1](MASTERMIND_0_6_1_REVIEW_FIX.md), [Graphics & Styles 0.6.0](MASTERMIND_0_6_0_PLAN.md), [Node Content 0.5.0](MASTERMIND_NODE_CONTENT.md), [Diagram Structures 0.4.0](MASTERMIND_DIAGRAM_STRUCTURES.md), [Graphic Objects 0.3.0](MASTERMIND_GRAPHIC_OBJECTS.md), [Modernizace RH-081](MASTERMIND_MODERNIZATION.md), [specifikace RH-065](MASTERMIND_RH065.md) |
| Singularity | **Vydáno 1.0.1 (25. 12. 2026, RH-048 + PLAT)** – ZIP/ZIP64 (Store & Deflate), `StartTracked` a bezpečný shutdown se Shellem 1.0.0 a `RadimHub.ArchiveProcessing` 1.0.0, sloučeno do `main`. **Vydáno 1.1.0 (27. 12. 2026)** – nové rozložení modulu, sloučeno do `main`. | [1.1.0](SINGULARITY_1_1_0_PLAN.md), [Specifikace](ARCHIVE_TOOL_LITE.md), [AT-A](SINGULARITY_AT_A.md), [AT-B](SINGULARITY_AT_B.md), [AT-C & Release 1.0](SINGULARITY_AT_C.md), [Artwork](SINGULARITY_ARTWORK.md) |
| Heritage (dříve Archivist) | **Vydáno 1.8.0 (30. 12. 2026)** – Karty, Lístky a Seznam jako tabulka s řazením v záhlaví (`Archivist.Data` 1.7.0), sloučeno do `main`. **Vydáno 1.7.0 (30. 12. 2026)** – dotaz po přetažení obrázků, založení vícestránkového dokumentu ze skenů a úprava stran přímo v editoru (`Archivist.Data` 1.6.0), sloučeno do `main`. **Vydáno 1.6.0 (28. 12. 2026)** – editace záznamu s velkým obrázkem, český a německý název a popis místa (`Archivist.Data` 1.5.0), sloučeno do `main`. **Vydáno 1.5.0 (25. 12. 2026)** – nezávislá záloha galerie (`HER-142-01`, R4 `version: 2`, bez vazby na Backup V2) a Continuous Gallery Viewer (`Archivist.Data` 1.4.0, Shell 1.0.1), sloučeno do `main` a publikováno do `artifacts/current`. Identifikátor, složka dat a formáty zůstávají `Archivist`. | [Plán a vydání 1.8](HERITAGE_1_8_0_PLAN.md), [Plán a vydání 1.7](HERITAGE_1_7_0_PLAN.md), [Plán a vydání 1.6](HERITAGE_1_6_0_PLAN.md), [Plán a vydání 1.5](HERITAGE_1_5_0_PLAN.md), [Plán a vydání 1.4](HERITAGE_1_4_0_PLAN.md), [Plán 1.3](HERITAGE_1_3_0_PLAN.md), [Plán a vydání 1.2](HERITAGE_1_2_0_PLAN.md), [Prezentační detail](HERITAGE_DETAIL_DESIGN.md), [Modernizace Heritage 1.1](HERITAGE_1_1_UX_MODERNIZATION.md), [Vydání a mapování názvu](ARCHIVIST_AR09.md), [provoz a obnova](RECOVERY_OPERATIONS.md#katalogy-heritage), [parita](../migration/archivist/PARITY.md), [plán](ARCHIVIST_ROADMAP.md), [audit](ARCHIVIST_AUDIT.md), [AR-03](ARCHIVIST_AR03.md), [AR-04](ARCHIVIST_AR04.md), [AR-05a](ARCHIVIST_AR05A.md), [AR-05b](ARCHIVIST_AR05B.md), [AR-05c](ARCHIVIST_AR05C.md), [AR-06a](ARCHIVIST_AR06A.md), [AR-06b](ARCHIVIST_AR06B.md), [AR-06c](ARCHIVIST_AR06C.md), [AR-07a](ARCHIVIST_AR07A.md), [AR-07b](ARCHIVIST_AR07B.md), [AR-08](ARCHIVIST_AR08.md) |
| Scribe | **Vydáno 0.4.0 (1. 1. 2027, včetně 0.3.0 Stránky)** – interaktivní úprava a rozdělení stránek PDF, zmenšení PDF (e-mail/čtení/tisk), PDF na text UTF-8 s českou diakritikou a odemčení heslem v paměti, s `RadimHub.PdfProcessing` 0.4.0, sloučeno do `main`. Navazuje na **0.2.0 (30. 12. 2026)** a **0.1.0 (26. 12. 2026)**. | [Plán a výhled 0.2–0.4](SCRIBE_0_2_0_PLAN.md), [plán a vydání 0.1.0](SCRIBE_0_1_0_PLAN.md) |
| Cookbook (dříve MyCookbook) | **Vydáno 0.1.0 (27. 12. 2026)** – recepty s fotografiemi, kolekce, přepočet porcí, nutriční hodnoty, režim vaření a záloha v Backup V2, se Shellem 1.2.0. **Vydáno 0.2.0 (27. 12. 2026)** – 543 základních surovin, americké hrnky, lžíce a kusy, import receptů z CSV, sloučeno do `main`. | [Plán a vydání 0.1.0 a 0.2.0](COOKBOOK_0_1_0_PLAN.md), [artwork](COOKBOOK_ARTWORK.md) |
| Arcade (Minihry) | **Vydáno 0.6.0 (2. 1. 2027)** – tři nové nezávisle verzované minihry **Hledání min** (`0.1.0`), **2048** (`0.1.0`) a **Pexeso** (`0.1.0`) vedle **Sudoku** (`0.4.0`), sdílená knihovna `RadimHub.Arcade.Common` (`0.1.0`), 2×2 galerie her, 4 přepínatelná témata stolu, 60 FPS animace, ovládání myší i klávesnicí, potvrzení přepsání rozehrané partie, férové rekordy bez nápovědy a plná podpora `arcade.json` (schéma 1) i Backup V2; sloučeno do `main`. Navazuje na **0.1.0–0.5.0**; nová grafika (Ovladač, Malina) naváže samostatně. | [Changelog Arcade](../src/Modules/Arcade/CHANGELOG.md), [Sudoku](../src/Modules/Arcade/Games/Sudoku/CHANGELOG.md), [Hledání min](../src/Modules/Arcade/Games/Minesweeper/CHANGELOG.md), [2048](../src/Modules/Arcade/Games/Game2048/CHANGELOG.md), [Pexeso](../src/Modules/Arcade/Games/Memory/CHANGELOG.md) |
| Společný katalog ikon | IK-A, IK-B a IK-D hotové, 151 ikon v Controls 0.7.0, sloučeno do `main` 26. 12. 2026. IK-C hotové a vydané v Mastermindu 0.8.0 (30. 12. 2026). Používá ho Cookbook a Mastermind. | [Plán a stav](ICON_CATALOG_PLAN.md), [data](ICON_CATALOG_DATA.md) |

**Žádná etapa není rozpracovaná.** Další verze Harvesteru a ostatní projekty vyžadují vlastní souhlas se zahájením. Historické etapové záznamy popisují stav v době svého vzniku.

## Správa dokumentace

- Schválená projektová a návrhová dokumentace má autoritativní kopii v `main:docs/`. Rozpracovaná implementační dokumentace a stav předání patří na pracovní větev.
- Index je rozcestník, nikoli paralelní specifikace. Nové rozhodnutí se zapisuje do příslušného autoritativního dokumentu, nikoli do několika nezávislých kopií.
- Při práci na jiné větvi lze po schváleném fetchi číst centrální dokument bez checkoutu: `git show origin/main:docs/INDEX.md`. Převzetí změn do pracovní větve, merge a release se nadále řídí AGENTS.md a samostatnými souhlasy.
- Při integraci aktivních etap slučovat i změny ROADMAP.md, zachovat RH-ID, požadavky jiných modulů a novější schválené informace. Nepřebírat starší celou roadmapu přes novější.
- Zachovat existující cesty a relativní odkazy; fyzické přeuspořádání do podsložek není součástí tohoto vydání.
- `artifacts/` zůstává lokální a ignorovaný; předávací dokumentace uvádí důkazy a omezení podle AGENTS.md.
- Integrace zachovává 13 dokumentů Harvesteru a 27 souborů referenčního Migration Kitu. Na RH-077 navazuje CAL-EVT.

## Katalog dokumentů

Logické členění stávajících souborů; historické etapové dokumenty nejsou novými požadavky.


### Projekt, Shell a společné standardy

- [ARCHITECTURE](ARCHITECTURE.md)
- [DATA_STORAGE](DATA_STORAGE.md)
- [MODULE_DESIGN_GUIDELINES](MODULE_DESIGN_GUIDELINES.md)
- [RADIMNEXUS_DESIGN_KIT](RADIMNEXUS_DESIGN_KIT.md) — sdílené tovární SVG podklady, návrh a integrační pravidla
- [ICON_CATALOG_PLAN](ICON_CATALOG_PLAN.md) — společný katalog ikon pro všechny moduly, samostatná etapa, 151 ikon v Controls 0.7.0 od 26. 12. 2026, moduly ho převezmou ve svých etapách; [data kreseb](ICON_CATALOG_DATA.md)
- [MODULE_VERSIONING](MODULE_VERSIONING.md)
- [MODULE_VISUAL_IDENTITY](MODULE_VISUAL_IDENTITY.md)
- [PLATFORM_MODERNIZATION](PLATFORM_MODERNIZATION.md) – etapa 3 (S-A až S-D, RH-010), **DOKONČENO A VYDÁNO 25. 12. 2026 jako RadimNexus – Shell 1.0.0** (sloučeno do `main`, publikováno do `artifacts/current`; S-C a `PLAT-F10` odloženo `DEFER`)
- [RADIMHUB_BRANDING](RADIMHUB_BRANDING.md)
- [RADIMNEXUS](RADIMNEXUS.md)
- [RH-050_QUALIFICATION](RH-050_QUALIFICATION.md)
- [ROADMAP](ROADMAP.md)
- [SHELL_UI_UX](SHELL_UI_UX.md)

### Nastavení, profily, zálohování a obnova

- [BACKUP_FORMAT_V2](BACKUP_FORMAT_V2.md)
- [BACKUP_FORMAT_V2_REVIEW](BACKUP_FORMAT_V2_REVIEW.md)
- [Backup V2 – specifikace a prototyp 02](BACKUP_FORMAT_V2_02.md) a [podklady pro review](BACKUP_FORMAT_V2_02_REVIEW_KIT.md)
- [Backup V2 – interní čtení a zápis 03](BACKUP_FORMAT_V2_03.md)
- [Backup V2 – binární capture a náhled 04](BACKUP_FORMAT_V2_04.md)
- [Backup V2 – transakční obnova 05](BACKUP_FORMAT_V2_05.md)
- [Backup V2 – evidence, plánování a retence 06](BACKUP_FORMAT_V2_06.md)
- [Backup V2 – dynamické review 01–06](SPB-V2_REVIEW_DYNAMIC_01-06_ClaudeCode.md)
- [Backup V2 – opravy FIX A–G](BACKUP_FORMAT_V2_FIX.md), [FIX-R13](BACKUP_FORMAT_V2_FIX_R13.md) a [HOTFIX-Q04](BACKUP_FORMAT_V2_HOTFIX_Q04.md)
- [Backup V2 – izolované nastavení a ruční obnova 07A](BACKUP_FORMAT_V2_07A.md)
- [Backup V2 – čtecí diagnostika 07B-RO](BACKUP_FORMAT_V2_07B_RO.md), [opravy 07B-FIX](BACKUP_FORMAT_V2_07B_FIX.md) a [integrace 07B-INT](BACKUP_FORMAT_V2_07B_INT.md)
- [Backup V2 – zpřístupnění v Nastavení ACTIVATE-RELEASE](BACKUP_FORMAT_V2_ACTIVATE_RELEASE.md)
- [Backup V2 – kvalifikace a akceptace 08-FINAL](BACKUP_FORMAT_V2_08_FINAL.md)
- [Backup V2 – uzavření 07B-CLOSE](BACKUP_FORMAT_V2_07B_CLOSE.md)
- [Backup V2 – pracovní předání 07B-FINAL](BACKUP_FORMAT_V2_07B_FINAL.md)
- [Backup V2 – úplný přechod SPB-V2-CLEANUP](SPB_V2_CLEANUP.md)
- [RECOVERY_OPERATIONS](RECOVERY_OPERATIONS.md)
- [SETTINGS_PROFILES_BACKUP](SETTINGS_PROFILES_BACKUP.md)

### Calendar

- [CALENDAR_CAL_EVT](CALENDAR_CAL_EVT.md)
- [CALENDAR_CAL_VIS](CALENDAR_CAL_VIS.md) – vydáno v Calendar 0.8.0
- [CALENDAR_RH077](CALENDAR_RH077.md)
- [KALENDAR](KALENDAR.md)
- [KALENDAR_KA](KALENDAR_KA.md)

### Memoir

- [MEMOIR_RH079](MEMOIR_RH079.md)
- [MEMOIR_0_2_0_PLAN](MEMOIR_0_2_0_PLAN.md)
- [MEMOIR_0_2_1_PLAN](MEMOIR_0_2_1_PLAN.md)
- [MEMOIR_0_3_0_PLAN](MEMOIR_0_3_0_PLAN.md)
- [MEMOIR_0_4_0_PLAN](MEMOIR_0_4_0_PLAN.md)
- [MEMOIR_0_5_0_PLAN](MEMOIR_0_5_0_PLAN.md)
- [MEMOIR_0_6_0_PLAN](MEMOIR_0_6_0_PLAN.md)

### Pathfinder a dřívější Rozcestník

- [RH-068_PATHFINDER_SCHEMA_MIGRATION](RH-068_PATHFINDER_SCHEMA_MIGRATION.md)
- [ROZCESTNIK_INTEGRATION](ROZCESTNIK_INTEGRATION.md)
- [ROZCESTNIK_REVIEW_TESTS](ROZCESTNIK_REVIEW_TESTS.md)
- [ROZCESTNIK_UI_ALIGNMENT](ROZCESTNIK_UI_ALIGNMENT.md)
- [ROZCESTNIK_VYKON](ROZCESTNIK_VYKON.md)

### Prism – obrazový konvertor

- [IMAGE_CONVERTER_C4_PROPOSAL](IMAGE_CONVERTER_C4_PROPOSAL.md)
- [IMAGE_CONVERTER_CSV_EXCEL_PROPOSAL](IMAGE_CONVERTER_CSV_EXCEL_PROPOSAL.md)
- [IMAGE_CONVERTER_E1_DECISIONS](IMAGE_CONVERTER_E1_DECISIONS.md)
- [IMAGE_CONVERTER_NATIVE_DISTRIBUTION_DECISION](IMAGE_CONVERTER_NATIVE_DISTRIBUTION_DECISION.md)
- [IMAGE_CONVERTER_PHASE_D1](IMAGE_CONVERTER_PHASE_D1.md)
- [IMAGE_CONVERTER_PHASE_D2](IMAGE_CONVERTER_PHASE_D2.md)
- [IMAGE_CONVERTER_PHASE_D2D](IMAGE_CONVERTER_PHASE_D2D.md)
- [IMAGE_CONVERTER_PHASE_D3](IMAGE_CONVERTER_PHASE_D3.md)
- [IMAGE_CONVERTER_PHASE_D3B](IMAGE_CONVERTER_PHASE_D3B.md)
- [IMAGE_CONVERTER_PHASE_E1](IMAGE_CONVERTER_PHASE_E1.md)
- [IMAGE_CONVERTER_PHASE_E1A](IMAGE_CONVERTER_PHASE_E1A.md)
- [IMAGE_CONVERTER_PHASE_E1B](IMAGE_CONVERTER_PHASE_E1B.md)
- [IMAGE_CONVERTER_PHASE_E2](IMAGE_CONVERTER_PHASE_E2.md)
- [IMAGE_CONVERTER_PLAN](IMAGE_CONVERTER_PLAN.md)
- [IMAGE_CONVERTER_RC_DISTRIBUTION](IMAGE_CONVERTER_RC_DISTRIBUTION.md)
- [IMAGE_CONVERTER_USER_GUIDE](IMAGE_CONVERTER_USER_GUIDE.md)
- [PRISM_AUDIT](PRISM_AUDIT.md)
- [PRISM_IC_B](PRISM_IC_B.md)
- [PRISM_IC_C](PRISM_IC_C.md)
- [PRISM_IC_D](PRISM_IC_D.md)
- [PRISM_IC_E](PRISM_IC_E.md)
- [PRISM_IC_F](PRISM_IC_F.md)
- [PRISM_IC_RELEASE](PRISM_IC_RELEASE.md)
- [PRISM_PERFORMANCE_CAPACITY](PRISM_PERFORMANCE_CAPACITY.md) – výkon a kapacitní stropy, vydáno v Prismu 0.10.0

### Synapse – XML Feed Explorer

- [XML_FEED_EXPLORER_PHASE_0](XML_FEED_EXPLORER_PHASE_0.md)
- [XML_FEED_EXPLORER_PHASE_A](XML_FEED_EXPLORER_PHASE_A.md)
- [XML_FEED_EXPLORER_PHASE_B](XML_FEED_EXPLORER_PHASE_B.md)
- [XML_FEED_EXPLORER_PHASE_B1](XML_FEED_EXPLORER_PHASE_B1.md)
- [XML_FEED_EXPLORER_PHASE_C](XML_FEED_EXPLORER_PHASE_C.md)
- [XML_FEED_EXPLORER_PHASE_C1](XML_FEED_EXPLORER_PHASE_C1.md)
- [XML_FEED_EXPLORER_PHASE_D](XML_FEED_EXPLORER_PHASE_D.md)
- [XML_FEED_EXPLORER_PHASE_D1](XML_FEED_EXPLORER_PHASE_D1.md)
- [XML_FEED_EXPLORER_PHASE_E](XML_FEED_EXPLORER_PHASE_E.md)
- [XML_FEED_EXPLORER_PHASE_E1](XML_FEED_EXPLORER_PHASE_E1.md)
- [XML_FEED_EXPLORER_PHASE_F1](XML_FEED_EXPLORER_PHASE_F1.md)
- [XML_FEED_EXPLORER_PHASE_F1_1](XML_FEED_EXPLORER_PHASE_F1_1.md)
- [XML_FEED_EXPLORER_PHASE_F2](XML_FEED_EXPLORER_PHASE_F2.md)
- [XML_FEED_EXPLORER_PHASE_F2_1](XML_FEED_EXPLORER_PHASE_F2_1.md)
- [XML_FEED_EXPLORER_PHASE_F3](XML_FEED_EXPLORER_PHASE_F3.md)
- [XML_FEED_EXPLORER_PHASE_F3_1](XML_FEED_EXPLORER_PHASE_F3_1.md)
- [XML_FEED_EXPLORER_PHASE_F4](XML_FEED_EXPLORER_PHASE_F4.md)
- [XML_FEED_EXPLORER_PHASE_F4_1](XML_FEED_EXPLORER_PHASE_F4_1.md)
- [XML_FEED_EXPLORER_PHASE_F5](XML_FEED_EXPLORER_PHASE_F5.md)
- [XML_FEED_EXPLORER_PHASE_F5_1](XML_FEED_EXPLORER_PHASE_F5_1.md)
- [XML_FEED_EXPLORER_PHASE_F6](XML_FEED_EXPLORER_PHASE_F6.md)
- [XML_FEED_EXPLORER_PHASE_F6_1](XML_FEED_EXPLORER_PHASE_F6_1.md)
- [XML_FEED_EXPLORER_PHASE_F6_2](XML_FEED_EXPLORER_PHASE_F6_2.md)
- [XML_FEED_EXPLORER_PHASE_G1](XML_FEED_EXPLORER_PHASE_G1.md)
- [XML_FEED_EXPLORER_PHASE_G1_1](XML_FEED_EXPLORER_PHASE_G1_1.md)
- [XML_FEED_EXPLORER_PHASE_G2](XML_FEED_EXPLORER_PHASE_G2.md)
- [XML_FEED_EXPLORER_PHASE_G2_1](XML_FEED_EXPLORER_PHASE_G2_1.md)
- [XML_FEED_EXPLORER_PHASE_G3_1](XML_FEED_EXPLORER_PHASE_G3_1.md)
- [XML_FEED_EXPLORER_PHASE_G3_1_HARDENING](XML_FEED_EXPLORER_PHASE_G3_1_HARDENING.md)
- [XML_FEED_EXPLORER_PHASE_G3_2](XML_FEED_EXPLORER_PHASE_G3_2.md)
- [XML_FEED_EXPLORER_PHASE_G3_3](XML_FEED_EXPLORER_PHASE_G3_3.md)
- [XML_FEED_EXPLORER_PHASE_G3_HARDENING](XML_FEED_EXPLORER_PHASE_G3_HARDENING.md)
- [XML_FEED_EXPLORER_PHASE_G4](XML_FEED_EXPLORER_PHASE_G4.md)
- [XML_FEED_EXPLORER_PHASE_G4_1](XML_FEED_EXPLORER_PHASE_G4_1.md)
- [XML_FEED_EXPLORER_PHASE_G5](XML_FEED_EXPLORER_PHASE_G5.md)
- [XML_FEED_EXPLORER_PHASE_G5_1](XML_FEED_EXPLORER_PHASE_G5_1.md)
- [XML_FEED_EXPLORER_PHASE_G6_1](XML_FEED_EXPLORER_PHASE_G6_1.md)
- [XML_FEED_EXPLORER_PHASE_G6_1_HARDENING](XML_FEED_EXPLORER_PHASE_G6_1_HARDENING.md)
- [XML_FEED_EXPLORER_PHASE_G6_2](XML_FEED_EXPLORER_PHASE_G6_2.md)
- [XML_FEED_EXPLORER_PHASE_H1](XML_FEED_EXPLORER_PHASE_H1.md)
- [XML_FEED_EXPLORER_PHASE_H2](XML_FEED_EXPLORER_PHASE_H2.md)
- [XML_FEED_EXPLORER_PHASE_H2_1](XML_FEED_EXPLORER_PHASE_H2_1.md)
- [XML_FEED_EXPLORER_PHASE_H3](XML_FEED_EXPLORER_PHASE_H3.md)
- [XML_FEED_EXPLORER_PLAN](XML_FEED_EXPLORER_PLAN.md)
- [XML_FEED_EXPLORER_WORKFLOW_REFINEMENT](XML_FEED_EXPLORER_WORKFLOW_REFINEMENT.md)
- [XML_FEED_INCREMENTAL_INDEXING](XML_FEED_INCREMENTAL_INDEXING.md)
- [XML_FEED_INDEXING](XML_FEED_INDEXING.md)
- [XML_FEED_MAPPING](XML_FEED_MAPPING.md)
- [XML_FEED_STORAGE](XML_FEED_STORAGE.md)
- [XML_FEED_UPDATES](XML_FEED_UPDATES.md)

### Sdílené knihovny obrazového a XML zpracování

- [IMAGE_ENGINE_PHASE_A](IMAGE_ENGINE_PHASE_A.md)
- [IMAGE_ENGINE_PHASE_B](IMAGE_ENGINE_PHASE_B.md)
- [IMAGE_ENGINE_PHASE_C](IMAGE_ENGINE_PHASE_C.md)
- [IMAGE_ENGINE_PHASE_C4](IMAGE_ENGINE_PHASE_C4.md)
- [IMAGE_PROCESSING_ARCHITECTURE](IMAGE_PROCESSING_ARCHITECTURE.md)
- [IMAGE_PROCESSING_DISTRIBUTION](IMAGE_PROCESSING_DISTRIBUTION.md)
- [XML_PROCESSING_ARCHITECTURE](XML_PROCESSING_ARCHITECTURE.md)

### Harvester – schválená architektura HV-00 a HV-01

- [HARVESTER_ARCHITECTURE](HARVESTER_ARCHITECTURE.md)
- [HARVESTER_DATA_MODEL](HARVESTER_DATA_MODEL.md)
- [HARVESTER_DECISIONS](HARVESTER_DECISIONS.md)
- [HARVESTER_HV01](HARVESTER_HV01.md)
- [HARVESTER_IMAGE_AND_PERFORMANCE](HARVESTER_IMAGE_AND_PERFORMANCE.md)
- [HARVESTER_INPUT_AND_EPREL](HARVESTER_INPUT_AND_EPREL.md)
- [HARVESTER_NAMING_AND_PUBLICATION](HARVESTER_NAMING_AND_PUBLICATION.md)
- [HARVESTER_PARITY](HARVESTER_PARITY.md)
- [HARVESTER_PERSISTENCE](HARVESTER_PERSISTENCE.md)
- [HARVESTER_REUSE_AUDIT](HARVESTER_REUSE_AUDIT.md)
- [HARVESTER_ROADMAP](HARVESTER_ROADMAP.md)
- [HARVESTER_SOURCE_ARCHITECTURE](HARVESTER_SOURCE_ARCHITECTURE.md)
- [HARVESTER_TRANSPORT_AND_SECURITY](HARVESTER_TRANSPORT_AND_SECURITY.md)

### Heritage (dříve Archivist)

- [ARCHIVIST_AR03](ARCHIVIST_AR03.md)
- [ARCHIVIST_AR04](ARCHIVIST_AR04.md)
- [ARCHIVIST_AR05A](ARCHIVIST_AR05A.md)
- [ARCHIVIST_AR05B](ARCHIVIST_AR05B.md)
- [ARCHIVIST_AR05C](ARCHIVIST_AR05C.md)
- [ARCHIVIST_AR06A](ARCHIVIST_AR06A.md)
- [ARCHIVIST_AR06B](ARCHIVIST_AR06B.md)
- [ARCHIVIST_AR06C](ARCHIVIST_AR06C.md)
- [ARCHIVIST_AR07A](ARCHIVIST_AR07A.md)
- [ARCHIVIST_AR07B](ARCHIVIST_AR07B.md)
- [ARCHIVIST_AR08](ARCHIVIST_AR08.md)
- [ARCHIVIST_AR09](ARCHIVIST_AR09.md)
- [ARCHIVIST_AUDIT](ARCHIVIST_AUDIT.md)
- [ARCHIVIST_ROADMAP](ARCHIVIST_ROADMAP.md)
- [HERITAGE_DETAIL_DESIGN](HERITAGE_DETAIL_DESIGN.md) – prezentační detail pohlednice, schválený vizuální návrh a jeho realizace, vydáno v Heritage 1.2.0
- [HERITAGE_1_2_0_PLAN](HERITAGE_1_2_0_PLAN.md) – vydání a historické otevřené body
- [HERITAGE_1_3_0_PLAN](HERITAGE_1_3_0_PLAN.md) – zálohy médií R4, WANTED a prázdné vazby; vydáno 24. 12. 2026
- [HERITAGE_1_4_0_PLAN](HERITAGE_1_4_0_PLAN.md) – vícestránkové dokumenty; vydáno 25. 12. 2026
- [HERITAGE_1_5_0_PLAN](HERITAGE_1_5_0_PLAN.md) – nezávislá záloha galerie a souvislý prohlížeč; vydáno 25. 12. 2026
- [HERITAGE_1_8_0_PLAN](HERITAGE_1_8_0_PLAN.md) – Karty, Lístky a Seznam jako tabulka; vydáno 30. 12. 2026
- [HERITAGE_1_7_0_PLAN](HERITAGE_1_7_0_PLAN.md) – import a úprava vícestránkových dokumentů; vydáno 30. 12. 2026
- [HERITAGE_1_6_0_PLAN](HERITAGE_1_6_0_PLAN.md) – nové rozložení editace záznamu a údaje o místě; vydáno 28. 12. 2026

### Připravované projekty

- [SCRIBE_0_2_0_PLAN](SCRIBE_0_2_0_PLAN.md) – režimy převodu, zadání a výsledky, vydáno 30. 12. 2026
- [SCRIBE_0_1_0_PLAN](SCRIBE_0_1_0_PLAN.md) – první verze PDF modulu, zadání a výsledky PDF-A až PDF-C, vydáno 26. 12. 2026
- [COOKBOOK_0_1_0_PLAN](COOKBOOK_0_1_0_PLAN.md) – kuchařka 0.1.0 a 0.2.0, zadání a výsledky, vydáno 27. 12. 2026
- [ARCADE_ARTWORK](ARCADE_ARTWORK.md) – artwork Arcade „Ovladač“, barva Malina, ikony her a ikona navigace, vybráno 2. 1. 2027, v aplikaci zatím není
- [COOKBOOK_ARTWORK](COOKBOOK_ARTWORK.md) – artwork „Hrnec“ a ikona navigace, realizováno 27. 12. 2026
- [ADAPTIVE_DESKTOP_EXPERIENCE](ADAPTIVE_DESKTOP_EXPERIENCE.md)
- [ARCHIVE_TOOL_LITE](ARCHIVE_TOOL_LITE.md)
- [MASTERMIND_ARTWORK](MASTERMIND_ARTWORK.md) – artwork modulu „mozek s obvody“, schválený vizuální návrh, realizováno 20. 12. 2026
- [SINGULARITY_1_1_0_PLAN](SINGULARITY_1_1_0_PLAN.md) – nové rozložení modulu, vydáno 27. 12. 2026
- [SINGULARITY_ARTWORK](SINGULARITY_ARTWORK.md) – artwork Singularity „Horizont událostí“, ikona navigace a návrh sady ikon modulu; artwork a ikona navigace realizovány 20. 12. 2026, sada ikon v UI modulu použita od 1.1.0
- [MASTERMIND_RH065](MASTERMIND_RH065.md)
- [MASTERMIND_RH065_REVIEW](MASTERMIND_RH065_REVIEW.md)

## Referenční materiály

- [Harvester Migration Kit](../migration/harvester/README.md) – neměnný referenční snapshot, manifest, katalog, fixtures a validační nástroje.
- [Vizuální podklady](screenshots/) a [evidence](evidence/) – existující verzované snímky. Nezaměňovat s lokálními výstupy `artifacts/`.
