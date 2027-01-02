# RadimNexus (RadimHub) – roadmapa 3.0

## Aktuální stav 2. 1. 2027

**V `main` a vydáno:** RadimNexus – Shell 1.6.1 (`Core 0.8.1`), Pathfinder 1.17.1, Prism 0.10.1, Synapse 0.7.2, Calendar 0.8.1, [Memoir 0.5.2](../src/Modules/Memoir/CHANGELOG.md), [Mastermind 0.10.1](../src/Modules/Mastermind/CHANGELOG.md), [Singularity 1.1.0](SINGULARITY_1_1_0_PLAN.md), [Heritage 1.8.0](HERITAGE_1_8_0_PLAN.md), [Scribe 0.4.0](SCRIBE_0_2_0_PLAN.md), [Cookbook 0.2.0](COOKBOOK_0_1_0_PLAN.md), [Harvester 0.4.0](HARVESTER_0_4_0_PLAN.md) a [Arcade 0.6.0](../src/Modules/Arcade/CHANGELOG.md) ([Sudoku 0.4.0](../src/Modules/Arcade/Games/Sudoku/CHANGELOG.md), [Hledání min 0.1.0](../src/Modules/Arcade/Games/Minesweeper/CHANGELOG.md), [2048 0.1.0](../src/Modules/Arcade/Games/Game2048/CHANGELOG.md), [Pexeso 0.1.0](../src/Modules/Arcade/Games/Memory/CHANGELOG.md)). [Modernizace platformy PLAT](PLATFORM_MODERNIZATION.md) je vydaná jako Shell 1.0.0, S-C a `PLAT-F10` zůstávají `DEFER`. Verze knihoven uvádí [MODULE_VERSIONING](MODULE_VERSIONING.md).

| Etapa | Stav | Další krok |
| --- | --- | --- |
| [Katalog ikon](ICON_CATALOG_PLAN.md) | IK-A až IK-D hotové, IK-C vydáno v Mastermindu 0.8.0 | Žádný povinný, další moduly převezmou ikony ve svých etapách |

Ostatní etapy (Memoir 0.4.1 / 0.6.0, Harvester 0.5.0 a další) vyžadují samostatný souhlas.

## Vydané etapy 17. až 19. 12. 2026

Věty o další nezahájené etapě popisují stav v den vydání.

1. [Calendar CAL-EVT](CALENDAR_CAL_EVT.md) vydán ve verzi 0.7.0 se Shellem 0.12.1. CAL-EVT-04 a CAL-EVT-05 zůstávají návrhy k samostatnému rozhodnutí.
2. [Mastermind RH-065](MASTERMIND_RH065.md#stav-předání-mm-release--vydání-17-12-2026) vydán 17. 12. 2026 ve verzi 0.1.0 se Shellem 0.13.0 a sloučen do `main` (uzavřeno se schváleným vynecháním plošné regrese).
3. [Mastermind MM-UX (RH-081)](MASTERMIND_MODERNIZATION.md) – modernizace pracovního prostředí inspirovaná Xmindem **dokončena, uzavřena a vydána 17. 12. 2026** jako Mastermind `0.2.0` (Shell `0.13.0` beze změny) a sloučena do `main`. Funkční backlog RH-065 a volitelné náměty zůstávají zachovány mimo tento rozsah.
4. [Mastermind 0.3.0 – Graphic Objects (MM-GO)](MASTERMIND_GRAPHIC_OBJECTS.md) – Boundary, Summary, Callout, rozšířené vztahové spojnice, obdélníkový výběr, systémová schránka a klávesové zkratky **dokončena, uzavřena a vydána 18. 12. 2026** jako Mastermind `0.3.0` (Shell `0.13.0` beze změny) a sloučena do `main` (se schváleným vynecháním plošné regrese). Následující etapa `0.4.0` nezahájena.
5. [Calendar 0.8.0 – Advanced Event Visualization (CAL-VIS)](CALENDAR_CAL_VIS.md) – plnohodnotný měsíční přehled se souvislými vodorovnými pruhy, svislé vícedenní pruhy v týdenním přehledu, kompaktní celodenní/vícedenní oblast s pořadím dne, překryvy a vizuální sjednocení kategorií **dokončena, uzavřena a vydána 18. 12. 2026** jako Calendar `0.8.0` (Shell `0.13.0` i ostatní moduly beze změny, bez změny formátu dat a Backup V2) a sloučena do `main` (se schváleným vynecháním plošné regrese). Další etapa nezahájena.
6. [Prism 0.10.0 – Performance & Capacity (PRISM-PC)](PRISM_PERFORMANCE_CAPACITY.md) – optimalizace startu Prismu (PF-01, zrychlení otevření o 61,2 % – 71,9 %), sjednocení kapacitních stropů (1 GiB vstup / 2 GiB výstup / 250 Mpx / 32 768 px; WebP 16 383 px), adaptivní rozpočet RAM/disku s 2 GiB rezervou, oddělený náhled a česká diagnostika **dokončena, uzavřena a vydána 18. 12. 2026** jako Prism `0.10.0` + `RadimHub.ImageProcessing` `0.3.0` (Shell `0.13.0` i ostatní moduly a přísnější limity Synapse beze změny) a sloučena do `main` (se schváleným vynecháním plošné regrese). Další etapa nezahájena.
7. [Mastermind 0.4.0 – Diagram Structures (MM-DS)](MASTERMIND_DIAGRAM_STRUCTURES.md) – sbalitelná minimapa plátna, struktury Timeline, Ishikawa a Radiální diagram, kombinované layouty větví (`Mind`/`Tree`/`Organization`), formát v4 a opravy `MM-DS-REVIEW` (`DS-RV-01` až `DS-RV-04`) **dokončena, uzavřena a vydána 19. 12. 2026** jako Mastermind `0.4.0` (Shell `0.13.0` i ostatní moduly beze změny) a sloučena do `main` (plošná regrese dle schválení uživatele naplánována před vydáním `0.5.0`). Následující etapa `0.5.0` nezahájena.

Rozhodnutí níže jsou datovaná historie. Starší pořadí, stav vydání i odhady priorit nahrazuje aktuální stav výše a skutečné verze v projektech na main.

### Historie

Revize 11. 12. 2026 (CAL-RELEASE): RH-077 dokončen a schválen k vydání s výjimkou fyzického DPI 125/150/200 % a hlasového výstupu čtečky; finální sestavení prošlo ověřením. Calendar 0.5.0, Controls 0.4.0, Shell 0.6.1. Harvester RH-078: HV-00 a HV-01 dokončeny, návrhová dokumentace a Migration Kit převzaty, implementace nezahájena. Předchozí revize 9. 12. 2026 (IC-RELEASE): modernizace Prismu IC-A až IC-F dokončena a vydána jako 0.7.0; technický dluh PF-01 a testy RN-03.1 a záhlaví Pathfinderu zůstávají evidované. Dokumentační verze 3.0 nemění verze aplikace.
Tento dokument eviduje produktový backlog a pořadí plánovaných etap. RH-ID jsou stabilní, včetně RH-070 a RH-073 až RH-076 již realizovaných v Prismu. Přidělená ID končí RH-081; další volné ID je RH-082.

## Praktický poznatek – pomalý start Prismu (18. 12. 2026)

**Vyřešeno a vydáno 18. 12. 2026 v etapě [PRISM-PC](PRISM_PERFORMANCE_CAPACITY.md) (Prism `0.10.0`):** líná inicializace `ConverterSettingsPanel` a odložené `WireAdvanced()` zkrátily otevření Prismu v Release o 61,2 % – 71,9 % (medián 2 043–2 190 ms → 595–794 ms; samotný `ConverterSettingsPanel` 1 549,6 ms → 52,6 ms).

## Praktický poznatek – limity konverze Prismu (18. 12. 2026)

**Vyřešeno a vydáno 18. 12. 2026 v etapě [PRISM-PC](PRISM_PERFORMANCE_CAPACITY.md) (Prism `0.10.0`, `RadimHub.ImageProcessing` `0.3.0`):** stropy sjednoceny na 1 GiB vstup / 2 GiB výstup / 250 Mpx / 32 768 px (WebP 16 383 px) s dynamickým rozpočtem RAM (256 MiB–4 GiB), diskovou cache až 8 GiB (s 2 GiB rezervou), adaptivním souběhem a přesnou českou diagnostikou. Zbývající omezení (kodekový limit WebP 16 383 px, dostupná RAM/disk hostitele, zachované `Thread=1`, neověřená konkrétní příčina nedodaného uživatelského souboru) jsou evidována v [dokumentaci etapy](PRISM_PERFORMANCE_CAPACITY.md).

### Prism – Performance & Capacity: statické ověření limitů (18. 12. 2026)

*Historický podklad před etapou PRISM-PC. Uvedené „současné“ stropy už neplatí, navržené stropy jsou vydané v Prismu 0.10.0.*

Ověřeno v main, zdroje [Models.cs](../src/RadimHub.ImageProcessing/Models.cs), [Validation.cs](../src/RadimHub.ImageProcessing/Validation.cs), [EngineRuntime.cs](../src/RadimHub.ImageProcessing/EngineRuntime.cs), [Preflight.cs](../src/RadimHub.ImageProcessing/Preflight.cs), [OwnedStreams.cs](../src/RadimHub.ImageProcessing/OwnedStreams.cs) a ImageProcessor.Conversion.cs. Navazuje na PF-01 (pomalé otevření) a hlášení problému s PNG do 15 MB. Produktový návrh evidován na žádost Radima, implementace nezahájena.

| Parametr | Ověřený současný strop | Navržený cílový strop (nekvalifikovaný) |
| --- | --- | --- |
| Vstup | 64 MiB | 1 GiB |
| Výstup | 128 MiB | 2 GiB |
| Pixely | 32 000 000 | 250 000 000 |
| Rozměr jedné strany | 16 384 px | 32 768 px |
| Nativní paměť / jednotlivá alokace | 192 MiB / 192 MiB | Dynamický bezpečný rozpočet podle dostupné RAM |
| Disková cache | 512 MiB | Až 8 GiB podle volného místa |
| Souběžné nativní operace | 2 (globální Admission) | Adaptivní podle náročnosti |
| Nativní vlákna | 1 | Prověřit, změna zatím neurčena |

Limity jsou v modelu, pevné validaci a nativní konfiguraci; nestačí změnit výchozí hodnoty. PNG preflight kontroluje rozměry již z hlavičky, výstup je také omezen počtem pixelů a velikostí streamu. Např. 8256 × 5504 (45,4 Mpx) neprojde stávající pixelovou kontrolou bez ohledu na komprimovanou velikost. Přesná příčina konkrétního selhání PNG není potvrzena. Nativní mapování cache je nyní zakázáno (map=0); neměnit bezpečnostní politiku bez odůvodnění. Zachovat omezení metadat, profilů, formátů a ostatní bezpečnostní ochrany, pokud se neprokáže potřeba změny.

Při návrhu implementace sjednotit stropy všech vrstev, prověřit celočíselnou aritmetiku, paměťové kopie a sdílené konzumenty enginu. Velké operace přednostně serializovat podle rozpočtu, zajistit bezpečné dočasné soubory, úklid, rezervu RAM a disku, srozumitelné chyby a zachování originálů. Navržená maxima nejsou garancí konverze libovolného obrazu či kombinace úprav. Cílené ověření: PNG kolem 15 MB, 45,4 Mpx, reprezentativní větší obraz, hranice limitů, nedostatek prostředků a souběh; konkrétní velikosti a časový rozpočet schválit před implementací dle AGENTS.md. PF-01 řešit v téže navrhované etapě, ale samostatně měřit start před/po. Žádné konverzní testy, změny kódu ani verzí v tomto zápisu.

## Calendar – Advanced Event Visualization (CAL-VIS)

**18. 12. 2026 – dokončeno, uzavřeno a vydáno jako Calendar `0.8.0` (Shell `0.13.0` beze změny), sloučeno do `main`; viz [kvalifikace a vydání](CALENDAR_CAL_VIS.md).** Navazuje na Calendar 0.7.0 / CAL-EVT. Inspirace Outlookem, vlastní Fluent design a zachování rozdělené týdenní pracovní plochy. Další etapa nezahájena.

| Blok | Rozsah |
| --- | --- |
| CAL-VIS-01 | Měsíční přehled: souvislý vodorovný pruh jedné vícedenní události přes příslušné dny, název jednou za týdenní úsek, indikace pokračování přes hranice týdne/měsíce. |
| CAL-VIS-02 | Týdenní přehled: souvislý svislý pruh vedle seznamu dnů; zachovat pravou hodinovou osu a běžné události. |
| CAL-VIS-03 | Samostatná celodenní oblast nad hodinovou osou vybraného dne, u vícedenní události možnost zobrazit pořadí dne a celkovou délku. |
| CAL-VIS-04 | Souběžné vícedenní události v oddělených drahách, časované překryvy vedle sebe podle skutečných intervalů; při nedostatku místa přístupný odkaz „+N další“. |
| CAL-VIS-05 | Jemné podbarvení a výraznější okraj podle existujících barev kategorií, zaoblení skutečných konců, indikace pokračování včetně přesahu půlnoci, tooltip s názvem, začátkem, koncem, délkou a případnou poznámkou. Oba motivy, čitelnost a stávající navigace. |
| CAL-VIS-06 | Cílené ověření a vizuální kontrola, izolovaný kandidát. |

Jedna událost zůstává jedním datovým objektem; kliknutí na libovolný viditelný úsek vybere tutéž událost a zachová stávající editor. Samostatné události se stejným názvem se automaticky neslučují. Vykreslení respektuje skutečné časové hranice a nezakrývá ostatní události; skryté položky musí zůstat dostupné. Preferovat společnou výpočetní logiku rozložení a hit-testu, bez změny formátu dat, editoru nebo Backup V2. Pokud stávající model neumožňuje požadované zobrazení, před změnou kontraktu předložit minimální návrh ke schválení.

Mimo rozsah: opakování, manipulace tažením (CAL-EVT-04/05 zůstávají samostatné návrhy), synchronizace s Outlookem, plošný redesign a nová infrastruktura kategorií.

Před implementací podle AGENTS.md upřesnit a schválit technický rozsah, akceptaci a rozpočet ověření. Navržené malé scénáře: jednodenní a pětidenní dovolená, přesah týdne/měsíce a půlnoci, několik souběžných událostí, přetečení kapacity, výběr/editace z každého úseku, oba motivy a malé okno. Cílené testy geometrie, identity a dotčených cest Calendaru; vizuální kontrola skutečného UI. Kandidát pouze v izolovaném profilu; bez změny verzí a vydání do samostatného souhlasu. Žádné testy ani implementace v tomto dokumentačním zápisu.

## Historický základ 11. 12. 2026

| Komponenta | Verze |
| --- | --- |
| Shell (RadimNexus) | 0.6.1 |
| Rozcestník (Pathfinder) | 1.15.0 |
| Image Converter (Prism) | 0.7.0 |
| XML Feed Explorer (Synapse) | 0.7.0 |
| XmlWorker | 0.4.0 |
| Kalendář (Calendar) | 0.5.0 |

Verze odpovídají vydání RH-077 z 11. 12. 2026; změnily se pouze Calendar, Controls a Shell ([kvalifikace](CALENDAR_RH077.md)). Dále Core 0.3.0, Contracts 0.2.0, Controls 0.4.0, Integration 1.1.0, Backup 1.2.0, Restore 1.0.1, Storage 1.0.0, Profiles 1.1.0, ImageProcessing 0.2.0 a FileNaming 1.1.0. Předchozí vydání Prismu je v `main` od 9. 12. 2026 ([vydání Prismu](PRISM_IC_RELEASE.md)); RH-050 od 5. 12. 2026 (`7662179`).

Autoritativní verze jsou v příslušných csproj, viz [MODULE_VERSIONING.md](MODULE_VERSIONING.md).
Existují Core, Contracts, Controls, VisualIdentity, TaskService, ImageProcessing, ImageDownloading a FileNaming. Rozšiřovat je podle potřeby; nevytvářet paralelní implementace. ImageDownloading a FileNaming mají zatím obrazově specifický rozsah. Revize vychází z vybraného kódu, changelogů a dokumentace, nikoli z nového běhu testů. Stav „částečně“ nebo „prověřit“ není potvrzením úplného splnění.

## Vývoj do 11. 12. 2026 (historie)

*Záznamy popisují stav v den vzniku. Backup V2 je od té doby vydaný, Archivist vydaný jako Heritage a MyCookbook nahradil schválený plán Cookbook.*

Modernizace Prismu IC-A až IC-F je dokončená, po nezávislém review IC-F (podmíněné GO) kvalifikovaná na druhém počítači a 9. 12. 2026 sloučená do `main` jako Prism 0.7.0 ([vydání a kvalifikace](PRISM_IC_RELEASE.md), [IC-F](PRISM_IC_F.md)). Pracovní větev `feature/prism-modernization` zůstává zachována.

**Calendar RH-077:** implementace CAL-S0 až CAL-S4 dokončena a uživatelem 11. 12. 2026 schválena k vydání s výjimkou fyzického DPI 125/150/200 % a hlasového výstupu čtečky. Finální publikované sestavení prošlo ověřením; GO se schválenou výjimkou. [Zadání, výsledky a kvalifikační dluh](CALENDAR_RH077.md). Bezprostřední další prioritou je Backup V2, blok SPB-V2-02; relativní pořadí ADX → System Tray → Scribe zůstává.

**Rozšíření Domů 11. 12. 2026:** Archivist a MyCookbook přidány jako neaktivní placeholdery v commitu `0c0da6a`. Samotné moduly nejsou implementované. Migrační plány jsou návrhy bez přidělení RH-ID a bez změny priorit. Disk Explorer RH-067 zůstává v portfoliu, ale aktuální katalog `PlannedModules.All` jeho kartu neobsahuje. [Záznam a ověření](RADIMNEXUS.md#rozšíření-sekce-připravujeme--11-12-2026).

## Portfolio modulů

| Modul | Stav | Priorita / orientační náročnost |
| --- | --- | --- |
| Pathfinder | Vydáno 1.17.1 (16. 12. 2026) | [Modernizace PF-A až PF-D](PATHFINDER_MODERNIZATION.md) vydána jako 1.17.0, další etapa nezahájena |
| Prism | Vydáno 0.10.1 + ImageProcessing 0.4.0 (25. 12. 2026, [PLAT](PLATFORM_MODERNIZATION.md), [IC-RELEASE](PRISM_IC_RELEASE.md), [PRISM-PC](PRISM_PERFORMANCE_CAPACITY.md)) | PF-01, kapacitní limity, sdílený `ImageRuntime` a `StartTracked` uzavřeny; další rozšíření dle backlogu (RH-027, kandidáti K), další etapa nezahájena |
| Synapse | Vydáno 0.7.2 (25. 12. 2026, [PLAT](PLATFORM_MODERNIZATION.md)) | Odstraněn únik USER/`ComboLBox` handlů, integrace bezpečného shutdownu; další potřeby podle praxe |
| Calendar | RH-077 (0.5.0), CAL-EVT (0.7.0), CAL-VIS (0.8.0) i PLAT patch **0.8.1** sloučeny do `main` (25. 12. 2026, [CAL-EVT](CALENDAR_CAL_EVT.md), [CAL-VIS 0.8.0](CALENDAR_CAL_VIS.md), [PLAT](PLATFORM_MODERNIZATION.md)) | Vydáno 0.8.1; CAL-EVT-04/05 zůstávají návrhy, další etapa nezahájena |
| Memoir | RH-079 dokončen, vydáno 0.1.0 (14. 12.) + artwork 0.1.1 (16. 12.), [0.2.0](MEMOIR_0_2_0_PLAN.md) a [0.2.1](MEMOIR_0_2_1_PLAN.md) (26. 12.), [0.3.0](MEMOIR_0_3_0_PLAN.md) (27. 12.), [0.4.0](MEMOIR_0_4_0_PLAN.md) (31. 12., Shell 1.4.0, Backup 2.3.0) a **[0.5.0](MEMOIR_0_5_0_PLAN.md)** (1. 1. 2027 – štítky, oblíbené, interní/zpětné odkazy, šablony, historie verzí, archiv/koš, Markdown a vektorový PDF, schéma a payload 4), opravy 0.5.1 (1. 1.) a [0.5.2](../src/Modules/Memoir/CHANGELOG.md) (2. 1. 2027), vše sloučeno do `main` | Návrhové etapy 0.4.1 (skica) a [0.6.0](MEMOIR_0_6_0_PLAN.md) (Calendar Integration), [Design Kit](RADIMNEXUS_DESIGN_KIT.md); nezahájeno |
| Scribe | **Vydáno 0.1.0** (26. 12. 2026), **0.2.0** (30. 12. 2026) a **0.4.0 (včetně 0.3.0 Stránky, 1. 1. 2027, [plán a výhled](SCRIBE_0_2_0_PLAN.md))** s `PdfProcessing 0.4.0` (úprava a rozdělení stránek, zmenšení PDF, PDF na text, odemčení heslem v paměti), sloučeno do `main` | Další rozšíření z backlogu (OCR RH-038, vodoznak, číslování) vyžadují samostatný souhlas |
| Mastermind | RH-065 (0.1.0) až 0.9.2, 0.9.3, 0.10.0 i **0.10.1** sloučeny do `main` (2. 1. 2027, [0.10.1](../src/Modules/Mastermind/CHANGELOG.md), [0.10.0](MASTERMIND_0_10_0_PLAN.md), [0.9.3](MASTERMIND_0_9_3_PLAN.md), [0.9.2](MASTERMIND_0_9_2_PLAN.md), [0.9.1](MASTERMIND_0_9_1_PLAN.md), [0.9.0](MASTERMIND_0_9_0_PLAN.md)) | **Vydáno 0.10.1** (opravy Osnovy, větví a Rodokmenu) po 0.10.0 (včetně 0.9.3 Práce s velkou mapou; Rodokmen, Vennův diagram, Soustředné kruhy, Koláčový graf, `.mmind` v9, JSON v3, 24 šablon); další etapy vyžadují samostatný souhlas |
| AddressBook | Návrh RH-063 | Střední, 6/10 |
| Singularity (Archive Tool Lite) | **Vydáno 1.0.1 (25. 12. 2026, RH-048 + PLAT)** – ZIP/ZIP64 Store & Deflate + `StartTracked` a bezpečný shutdown, [AT-A](SINGULARITY_AT_A.md), [AT-B](SINGULARITY_AT_B.md), [AT-C & Release](SINGULARITY_AT_C.md), [PLAT](PLATFORM_MODERNIZATION.md) | **RELEASED 1.1.0** (27. 12. 2026, [nové rozložení](SINGULARITY_1_1_0_PLAN.md), ArchiveProcessing 1.0.0), sloučeno do `main`; další formáty odloženy |
| Disk Explorer | Připravovaný modul RH-067, bez zahájení implementace | 6/10, priorita neurčena |
| Harvester | **Vydáno 0.4.0 (2. 1. 2027, RH-078)** – výběr fotek před uložením; navazuje na 0.3.0 (malé domácí spotřebiče (18 značek), Elica bez výkresů, ImageProcessing 0.5.1), 0.2.1 (vlastní prohlížeč na pozadí (WebView2) s prázdným dočasným profilem pro weby odmítající běžný dotaz nebo vykreslované skriptem (Elica, Dyson, Shark a Ninja)), 0.2.0 (platformy e-shopů a zbytek velké bílé) a 0.1.0 (ImageProcessing 0.5.0, Shell 1.3.0), sloučeno do `main` ([plán a vydání 0.4.0](HARVESTER_0_4_0_PLAN.md), [0.3.0](HARVESTER_0_3_0_PLAN.md), [0.2.1](HARVESTER_0_2_1_PLAN.md), [0.2.0](HARVESTER_0_2_0_PLAN.md), [0.1.0](HARVESTER_0_1_0_PLAN.md)); [původní plán](HARVESTER_ROADMAP.md) je podklad | Černá technika (0.5.0) vyžaduje samostatný souhlas |
| Heritage (dříve Archivist) | **Vydáno 1.8.0 (30. 12. 2026)** – Karty, Lístky a Seznam jako tabulka s řazením v záhlaví (`Archivist.Data` 1.7.0), sloučeno do `main`. **Vydáno 1.7.0 (30. 12. 2026)** – dotaz po přetažení obrázků, založení vícestránkového dokumentu ze skenů a úprava stran přímo v editoru (`Archivist.Data` 1.6.0), sloučeno do `main`. **Vydáno 1.6.0 (28. 12. 2026)** – editace záznamu s velkým obrázkem, český a německý název a popis místa (`Archivist.Data` 1.5.0), sloučeno do `main`. **Vydáno 1.5.0 (25. 12. 2026)** – nezávislá záloha galerie (`HER-142-01`, R4 `version: 2`, bez vazby na Backup V2) a Continuous Gallery Viewer (`Archivist.Data` 1.4.0, Shell 1.0.1), sloučeno do `main` a publikováno ([plán a vydání 1.8](HERITAGE_1_8_0_PLAN.md), [plán a vydání 1.7](HERITAGE_1_7_0_PLAN.md), [plán a vydání 1.6](HERITAGE_1_6_0_PLAN.md), [plán a vydání 1.5](HERITAGE_1_5_0_PLAN.md), [PLAT](PLATFORM_MODERNIZATION.md), [plán a vydání 1.4](HERITAGE_1_4_0_PLAN.md), [1.3.0 – média R4 a WANTED](HERITAGE_1_3_0_PLAN.md), [vydání 1.2](HERITAGE_1_2_0_PLAN.md), [prezentační detail](HERITAGE_DETAIL_DESIGN.md), [UX modernizace 1.1](HERITAGE_1_1_UX_MODERNIZATION.md), [AR-09 1.0.0](ARCHIVIST_AR09.md), [plán a etapy](ARCHIVIST_ROADMAP.md)) | **Vydáno 1.7.0**, předtím 1.6.0 a 1.5.0 (`HER-142-01` i `Continuous Gallery Viewer` dokončeny a vydány; neprovedené testy 1.4/1.5 a historické otevřené body z 1.2 zůstávají evidované v příslušných plánech; další etapa nezahájena). |
| Cookbook (dříve MyCookbook) | **Vydáno 0.1.0** se Shellem 1.2.0 a **0.2.0** (obě 27. 12. 2026, [plán a výsledky](COOKBOOK_0_1_0_PLAN.md)), sloučeno do `main` | Další nápady jsou v plánu (§ 3), další etapa nezahájena |
| Arcade (Minihry) | **Vydáno 0.6.0 (2. 1. 2027)** – 4 nezávisle verzované minihry: [Sudoku 0.4.0](../src/Modules/Arcade/Games/Sudoku/CHANGELOG.md), [Hledání min 0.1.0](../src/Modules/Arcade/Games/Minesweeper/CHANGELOG.md), [2048 0.1.0](../src/Modules/Arcade/Games/Game2048/CHANGELOG.md) a [Pexeso 0.1.0](../src/Modules/Arcade/Games/Memory/CHANGELOG.md), sdílená knihovna `RadimHub.Arcade.Common 0.1.0`, Backup V2; sloučeno do `main` ([changelog](../src/Modules/Arcade/CHANGELOG.md)) | Nová grafika ([Ovladač, Malina](ARCADE_ARTWORK.md)) a další hry vyžadují samostatný souhlas |

## Pořadí realizace a předávací bloky

| Etapa | Bloky | Náplň |
| --- | --- | --- |
| 0 | Stabilizace | Praktické ověření main, XML RC, Kalendář a známé regrese |
| K | K-A, K-B | Kalendář (malá etapa): jmeniny, mosty, čísla týdnů, kopírování týdne a data slovy (K-A, RH-054 až RH-058); přesun, duplikace a vrácení úpravy poznámky (K-B, RH-059, RH-060) |
| 1 | R-A až R-D | Rozcestník: audit a data; oblíbené/historie/řazení; akce a hromadná správa; artwork, dedikované ikony formátů (RH-053) a kvalifikace (3–4 bloky). Hotovo jako PF-A až PF-D, vydáno 15. 12. 2026 v Pathfinderu 1.17.0 |
| 2 | SPB-A až SPB-D | Settings, Profiles & Backup: audit/úložiště, profily, globální export/obnova, integrace (6–8 předávacích bloků). Hotovo jako RH-050, v `main` od 5. 12. 2026 |
| 2a | RN-01 až RN-06 | RadimNexus (RH-066): rebranding a placeholdery; header a navigace; domovská obrazovka; kvalifikace; kompas Pathfinderu a pozadí pracovních ploch; verze modulu ve stavové liště a závěrečné review. Hotovo, uzavřeno a sloučeno do `main` 7. 12. 2026 |
| 2b | ADX-01 až ADX-03 | RH-072 · Professional Workspace dokončeno a [vydáno 13. 12. 2026](ADX_03.md). Shell 0.8.0, Core 0.4.0, Integration 1.3.0. |
| 2b+ | [Memoir (RH-079)](#rh-079--memoir) | Samostatný poznámkový modul s připínáním poznámek na Domů, po ADX před System Tray. Nahrazuje návrh Workspace Board. MEM-01 až MEM-03 hotovo, **vydáno 14. 12. 2026** (Memoir 0.1.0, Shell 0.9.0, Core 0.5.0, Integration 1.3.1, Backup 1.3.1) a sloučeno do `main` ([etapa](MEMOIR_RH079.md)). |
| 2b++ | [SPB-V2-CLEANUP](#spb-v2-cleanup--úplný-přechod-na-backup-v2) | Úplný přechod na Backup V2 po vydání Memoiru, před System Tray a Scribe. Varianta A **vydána 14. 12. 2026** (Shell 0.10.0, Backup 2.0.0, Integration 2.0.0, Calendar 0.6.1) a sloučena do `main`; Backup V2 je jediný systém záloh ([etapa](SPB_V2_CLEANUP.md)). |
| 2c | ST-00 až ST-C | [System Tray Integration (RH-071)](SYSTEM_TRAY_RH071.md). Vydáno 14. 12. 2026 včetně ST-00. |
| 3 | S-A až S-D | [Modernizace platformy](PLATFORM_MODERNIZATION.md) (RH-010, PLAT). **Dokončeno a vydáno 25. 12. 2026 jako Shell 1.0.0**: životní cyklus Shellu, úlohy, diagnostika, data a obnovitelnost, kvalifikace. S-C (sdílené obrázky, stahování a pojmenování) a `PLAT-F10` zůstávají `DEFER` |
| 4 | IC-A až IC-F | Prism (Image Converter): IC-A audit (hotovo 7. 12. 2026), IC-B stabilizace a pipeline (uzavřeno 8. 12. 2026), IC-C geometrie a nastavení (uzavřeno 8. 12. 2026), IC-D grafické operace a komprese (uzavřeno 8. 12. 2026), IC-E náhledy, názvy a správa souborů (uzavřeno 9. 12. 2026 po review IC-E8), IC-F závěrečná stabilizace a kvalifikace (uzavřeno 9. 12. 2026 po review s podmíněným GO; duplicity RH-027 přesunuty do backlogu). **Dokončeno, vydáno jako Prism 0.7.0 a sloučeno do `main` 9. 12. 2026**, viz sekce Prism |
| 5 | PDF-A až PDF-C | [Scribe 0.1.0](SCRIBE_0_1_0_PLAN.md): prototyp PDF-A, knihovna PDF-B a modul PDF-C. Hotovo, vydáno 26. 12. 2026 se Shellem 1.1.0 |
| 6 | XML-A až XML-C | Ověření zbývajících potřeb XML Feed Exploreru podle praktického používání |
| 7 | AT-A až AT-C | Archive Tool Lite: prototyp/licence, engine, UI a kvalifikace (3–4 bloky). Hotovo, vydáno 20. 12. 2026 jako Singularity 1.0.0 |
| 8 | W-A až W-C | Propojení modulů, historie/workflow, sledované složky včetně automatické konverze Prismu (RH-041) a dry run (4–6 bloků); navazuje na RH-071, RH-011 a RH-012 |
| 9 | Odloženo | RHA, Helios, updater, pokročilé PDF/OCR |

**Historické pořadí vývoje (aktualizováno 8. 12. 2026 při review IC-B, upřesňuje rozhodnutí Q2):** 1. dokončení Prismu (IC-B až IC-F, hotovo a sloučeno do `main` 9. 12. 2026); 2. Adaptive Desktop Experience (ADX, RH-072); 3. System Tray Integration (RH-071); 4. Scribe (PDF Converter, etapa 5); poté další schválené kapitoly podle následného rozhodnutí uživatele. RH-041 zůstává budoucí etapou automatizace (etapa 8). Číslování etap v tabulce je evidenční, nikoli pořadí realizace.

*Záznamy SPB-V2 odsud po Produktový backlog popisují stav v den vzniku. Backup V2 je od 13. 12. 2026 vydaný a od 14. 12. 2026 jediný systém záloh, viz [SPB-V2-CLEANUP](#spb-v2-cleanup--úplný-přechod-na-backup-v2).*

Na pracovní větvi `feature/backup-v2` je SPB-V2-02 kvalifikován pro návrhové review. Na [interní čtení a zápis 03](BACKUP_FORMAT_V2_03.md) navazují [binární capture a interní náhled 04](BACKUP_FORMAT_V2_04.md), [interní transakční obnova a zotavení 05](BACKUP_FORMAT_V2_05.md) a [interní evidence, plánování a retence 06](BACKUP_FORMAT_V2_06.md). Retence je omezena na izolované profily s doloženou obnovou. Veřejné cesty zůstávají V1. Etapy 07–08 a veřejná aktivace V2 mají vlastní brány. Opravy SPB-V2-FIX A–G po dynamickém review 01–06 jsou hotové na pracovní větvi a čekají na nezávislé review ([stav a zbytková rizika](BACKUP_FORMAT_V2_FIX.md)). Nálezy R13 provozu automatiky (F01–F04, F06, F07) jsou opraveny v [SPB-V2-FIX-R13](BACKUP_FORMAT_V2_FIX_R13.md) a čekají na nezávislé review. Nálezy review FIX-R13 SPB-Q04-F02 (P1, retence po vrácení hodin) a SPB-Q04-F01 (P2, opakovaný zápis po dosažení stropu) opravuje [HOTFIX-Q04](BACKUP_FORMAT_V2_HOTFIX_Q04.md), také s čekáním na nezávislé review; ostatní nálezy Q mají brány tamtéž. R13-F05 patří do 08A. Etapa 07 a veřejná aktivace V2 zůstávají NO-GO. Vzájemné pořadí ADX → System Tray → Scribe se zachovává.

### SPB-V2-ACTIVATE-RELEASE • main • 13. 12. 2026

[Zpřístupnění V2 v Nastavení](BACKUP_FORMAT_V2_ACTIVATE_RELEASE.md): ruční záloha, načtení zálohy, obnova s restartem a
automatika po výslovném zapnutí. V1 zůstává beze změny. Výsledky jsou autorské.

| Oblast | Stav |
|---|---|
| Testy | Produkční cesta 6/6, published kandidát 8/8 (V1 + V2), lab 18/18, V1 konzumenti 59/59, audit PASS, vizuální kontrola PASS. |
| Omezení | Bez produkční retence a externí kopie ruční zálohy; úplná regrese a nezávislé review NOT RUN. |
| Verdikt | GO. Uživatel přijal D03/Q08, výjimku z úplné regrese, autorskou kontrolu a verze (Backup 1.3.0, Restore 1.1.0, Integration 1.2.0, Shell 0.7.0, Prism 0.8.0, Rozcestník 1.16.0, Calendar 0.6.0). Sloučeno do `main` (`b9b3198`) a vydáno do `artifacts/current` 13. 12. 2026. |

### SPB-V2-08-FINAL • pracovní větev • 13. 12. 2026

[Praktická kvalifikace a akceptace](BACKUP_FORMAT_V2_08_FINAL.md) spojuje 08A a 08B. Rozsah byl uživatelem zredukován a testování ukončeno. Produkční zdroje jsou shodné s b8036dd. Výsledky jsou autorské.

| Oblast | Stav |
|---|---|
| 08A | PASS: ZIP64 10 GiB, 10 000 položek, transakce 4160 MiB, kolekce 128 MiB s kontrolou obsahu, kopie V2 D→E, odmítnutí UNC a přenosných svazků, Q08. NOT RUN: E mimo kopii, velké kolekce, NAS, média, napájení, fyzické DPI, více monitorů, Light stavy CLOSE. |
| 08B | Kandidát d9bf597 připraven (audit a publikovaná V1 nad ním NOT RUN). Úplná regrese v 08 NOT RUN, převzatá regrese CLOSE nad shodnými zdroji. D03 a Q08 navrženy k přijetí. |
| Verdikt | Podmíněné GO pro vydání s veřejnou V1 a neaktivní V2: přijetí D03/Q08, úplná předvydávací regrese nebo výslovná výjimka, rozhodnutí o verzích a merge. Veřejná V2 NO-GO. |

### SPB-V2-07B-CLOSE • pracovní větev • 13. 12. 2026

[Uzavření 07B](BACKUP_FORMAT_V2_07B_CLOSE.md) dokončuje FIN-6 a FIN-7 nad FINAL. Testovaná revize je b8036dd. Výsledky jsou autorské. Veřejný Shell používá V1.

| Oblast | Stav po CLOSE |
|---|---|
| Prism | Sada čtyř částí je registrována v kompozici před startovním zotavením. Interní Apply je jen pro úplné v3 Replace, se zmrazením knihovny a editorů. Restart a rollback jsou ověřené. Merge a starší vstupy zůstávají jen jako náhled. |
| Správa | Okno je ověřené pro budget hold, neprázdnou migraci V1, zrušení dlouhého I/O, Busy a znovuotevřené rozhodnutí. Bez plánovače a automatické aktivace. |
| Kvalifikace | Backup 32/32, Restore 50/50, domény, V1 a 25 scénářů laboratoře PASS. Hranice 15 dvojic. Kandidát win-x64 a publikovaná V1 7/7. D03 FAIL jako diagnostická odchylka, Q08 provozní riziko dostupnosti; obojí s vlastníkem před 08B. |
| Verdikt | 07B lze uzavřít. 08A doporučeno (GO) po cíleném nezávislém potvrzení diffu 8d8fdee..b8036dd a samostatném souhlasu. Živý profil, síť, veřejná V2, merge a vydání zůstávají NO-GO. |

### SPB-V2-07B-FINAL • pracovní větev • 13. 12. 2026

[Aktuální předání a kvalifikační matice](BACKUP_FORMAT_V2_07B_FINAL.md) navazují na historické výsledky INT, FIX, RO a 07A níže. Změny jsou na feature/backup-v2. Veřejný Shell používá V1.

| Oblast | Stav po FINAL |
|---|---|
| Syntetický profil | Skutečné WinForms pro plán, explicitní cyklus, pin, řešení izolovaných operací, simulaci kopie, kvalifikaci Shellu a potvrzenou retenci. Bez veřejného timeru. |
| Úložiště | Změny Evidence jsou aditivní, starý čteč rozšířený stav odmítne. Sidecary pouze měřit. Žádné automatické čištění. |
| Pathfinder a Prism | Pathfinder interně Merge/Replace s vazbou na plán a zámek. Prism v3 Replace jen v oddělené testovací transakci. V okně pouze náhled do doložení společného zmrazení editorů a restartu. |
| Kvalifikace | Zamčený publish win-x64 a 7/7 izolovaných běhů V1. D03 zůstává FAIL, Q08 pozorování. Otevřené P/GAP a konkrétní vlastníci v předání. |
| Další krok | Cílené nezávislé review nových změn. 08A vyžaduje samostatný souhlas a izolované vybavení. Živý profil, síť, veřejná aktivace, 08B, merge a vydání zůstávají NO-GO. |

### SPB-V2-07B-INT • pouze pracovní větev

[Interní integrace](BACKUP_FORMAT_V2_07B_INT.md) přesouvá kompozici 07A do Shellu jako interní `RadimHub.Shell.BackupV2`. Vytvořit ji lze jen z testů nad ověřeným nově založeným soukromým kořenem. Veřejný Shell zůstává V1, což prokazuje statický audit IL. Výsledky jsou autorské ověření.

| Blok | Stav |
|---|---|
| INT-1 až INT-4: guard a audit hranice, UI v Shellu, čtecí diagnostika, lifecycle | hotovo |
| INT-5 managed tok | částečně: jen řízené testy a návrhy (externí NeedsDecision, trvalá coverage, sidecary) |
| INT-6 Pathfinder a Prism | částečně: Pathfinder je doménový kontrakt v syntetické kompozici, Prism jen návrh |
| INT-7 interní kandidát a regrese | hotovo. Cílená regrese V1/V2 PASS, Q `broken=0`. D03 (OBS-R13-06) není PASS. Fyzické DPI neověřeno |
| INT-8 uzavření | hotovo. Verdikt po oblastech, zbývající rozhodnutí a plán 08A (nespuštěn) jsou v dokumentu etapy |
| Veřejná V2, 08, merge, vydání, verze | NO-GO, beze změny |

| Další brána | Podmínka |
|---|---|
| Aktivace čehokoli z INT | Cílené integrační review nových kompozičních změn (guard, `Resume`, located Pathfinder, IVT) a samostatný souhlas |
| Rozhodovací UI, managed plánovač, retence | Schválení návrhů INT-5 (a)–(c) a jejich implementace |
| 08A | Samostatný souhlas uživatele, rozhodnutí o publikační cestě kandidáta (NU1004) a vyhrazený testovací cíl |

### SPB-V2-07B-FIX • pouze pracovní větev

[Interní opravy BFX-1 až BFX-7](BACKUP_FORMAT_V2_07B_FIX.md) jsou hotové na pracovní větvi.

- **Opraveno interně (vlastní ověření, ne nezávislé review):** G07-F01/F02/F03, Q04-F03, Q05-F01 a G07-OBS01/02/03.
- **Pathfinder:** most k doloženému umístění je ověřen jen v testovacím hostu.
- **Produkční obnova Pathfinderu a Prismu zůstává blokovaná.** Prism nemá transakční kontrakt pro kolekci podkladů.
- **BFX-7:** plné sady i laboratoř prošly. Nález BFX7-F01 (P2, Reconcile neuzavřel prokazatelně neprovedenou izolovanou capture) je opraven se souhlasem uživatele jako autorská změna Claude Code. Plný harness Q je bez selhání.
- **Review BFX-2 až BFX-6:** cílené nezávislé review (Claude Code, opravy neimplementoval) našlo RV-BFX-01 (P2, regrese BFX-4: uzavřená nepoužitá capture po změně revize trvale držela celé místo plánu) a RV-BFX-02 (P3, krok hodin zpět před zápisem manifestu znemožnil záznam publikace). Obě jsou opravena se souhlasem uživatele jako autorská změna Claude Code. BFX-2, BFX-3, BFX-5 a BFX-6 jsou bez blokujících vad. Následné statické review Ruby nad 6fb054a: BFX7-F01 a RV-BFX-01 GO, RV-BFX-02 CONDITIONAL GO a nový nález RUBY-BFX-01 (P2, pozdní Reconcile při stejné revizi mohl překročit Count). Ten je opraven se souhlasem uživatele jako autorská změna Claude Code.
- **Stav bran:** aktuální stav nálezů G07 je v mapě v dokumentu etapy. Tabulka 07A níže zachycuje stav před opravami.

| Další brána | Podmínka |
|---|---|
| Cílené nezávislé review BFX | Provedeno pro BFX-2 až BFX-6. Statické review Ruby po d1f1187: BFX7-F01, RV-BFX-01 a RUBY-BFX-01 GO, podmínka RV-BFX-02 splněna, GO. Nejde o dynamickou kvalifikaci. |
| Připojení 07B (rozhodovací UI, managed automatika, kvalifikace, rozšířená obnova) | NO-GO do review a samostatného souhlasu. Před rozhodováním navíc API pro externí NeedsDecision, trvalý důkaz obnovitelnosti a politika sidecarů. |
| 08, veřejná V2, merge, vydání, verze | NO-GO. Platí beze změny. |
### SPB-V2-07B-RO • pouze pracovní větev

[Čtecí diagnostika](BACKUP_FORMAT_V2_07B_RO.md) je v testovací laboratoři. Samostatná pozorování žurnálu, inventáře, evidence a úloh neudělují oprávnění k zápisům ani úklidu. P-06 a CAL-R07/R09 platí ve stejném rozsahu jako v 07A. Níže uvedené blokace 07A zůstávají při předání RO otevřené.

| Další brána | Podmínka |
|---|---|
| Interní opravy BFX | Teprve po ověřeném checkpointu RO. G07-F01, F02, Q04-F03 a OBS01–03 patří Backup, Q05-F01 a G07-F03 Restore, umístění adaptérů Pathfinderu a Prismu vlastníkům modulů a Restore. |
| Připojení 07B | NO-GO. Cílené nezávislé review oprav a samostatný souhlas. Před rozhodováním navíc API pro externí NeedsDecision, trvalý důkaz obnovitelnosti a politika režie a úklidu sidecarů. |
| 08 a vydání | NO-GO. R13-F05 čeká na zkoušky 08A, V1 rename a D03 na vlastní rozhodnutí před vydáním. Veřejná V2, kvalifikace, merge ani vydání nejsou součástí tohoto kroku. |

### SPB-V2-07A • 12. 12. 2026 • pracovní větev

[Interní nastavení a výsledky](BACKUP_FORMAT_V2_07A.md) jsou přístupné výhradně v testovacím hostu. Export, náhled a potvrzená obnova pracují s oddělenými syntetickými daty. P-06 je vypnutý návrh v paměti. Veřejná cesta zůstává V1. Souhlas s CAL-R07/R09 a P-06 neodstraňuje blokace G07.

07B nebyla zahájena. Doporučené pořadí po novém schválení je diagnostika pouze pro čtení a návrh životního cyklu, cílené opravy a rozhodnutí o sémantice, následně samostatné review a schválení každého připojení. Zapisující cesty, produkční kvalifikace, veřejná V2, externí provoz, 08, vydání a merge zůstávají uzavřené.

| ID | Riziko / rozhodnutí | Nejpozdější brána | Vlastník | Stav |
|---|---|---|---|---|
| G07-F01 P2 | Pozdní Reconcile může snížit rezervaci na 1 B a přijetím překročit plán i 32 GiB; ověřený intent/limit a znovu spočítat součet pod lockem, nic neodstraňovat | Před Retain/Reconcile a managed plánováním 07B | Backup | otevřeno |
| G07-F02 P2 | návrat UTC mezi publikací a RecordAsync blokuje profil; zachovat důkaz, sequence i nejasné časy, izolovat rozhodnutí, ostatní plány pokračují | Před scheduler/recovery rozhodováním 07B | Backup | otevřeno |
| Q04-F03 P3 | pozdní potvrzená operace po změně plánu nemá cestu zpět; chránit data a rezervaci | Před rozhodovacím UI 07B | Backup + Shell | otevřeno |
| G07-OBS01 | pozdní Reconcile staré capture nesmí bez zvláštní politiky přepsat aktuálnost, kadenci a novější chybový stav | Backup/Shell 07B | Backup + Shell | otevřeno |
| G07-OBS02/03 | hranice DateTimeOffset, Limit kategorie nerozlišuje všechny důvody | Před 07B, cílená sémantika | Backup | otevřeno |
| Q05-F01 + G07-F03 P2/P3 | izolace chráněných rootů nesmí záviset na volajícím seznamu/stringu; hardlink může změnit atribut vnějšího souboru při Dispose. Bez úpravy atributů cizího objektu; ověřit jediný link a stabilní identitu, při nejistotě ponechat | Před produkční kvalifikací, společná oprava; nevolat kvalifikaci v 07A | Restore + Storage | otevřeno |
| R13-F05/P-05 | UNC/SMB, dlouhé I/O pod automatic.lock a writerem, timeout a ztráta spojení | 08A před externí aktivací | Storage + Backup | otevřeno |
| P-06 | trvalý důkaz obnovitelnosti, bezpečný přechod V1, chráněné nečíslované záznamy, externí NeedsDecision API, sidecary, budget/Busy prezentace | 07B a před veřejnou retencí/automatikou; žádná destruktivní cesta nyní | Backup + Shell | otevřeno |
| R09-F01/R08-F01 | Blocked/Deferred, inventář a runbook, žádné automatické či nucené odemčení/úklid | 07B, read-only diagnostika možná až po novém schválení | Restore + Shell | otevřeno |
| V1 rename transient | úzký retry vlastního přesunu při doloženém konfliktu, nikoli obecné access denied | Před vydáním, samostatné schválení | Backup | otevřeno |
| OBS-R13-06 / D03 | gap-before-first-member odmítán Structure vs UnknownFormat; žádný fallback | Před sjednocením veřejné diagnostiky; 07A neblokuje | Backup | otevřeno |
| P-01/02/03/04/07 a GAP | parser a runtime, Windows/storage, velké kolekce, skutečné prostředí, transakční race, doménové adaptéry | cílené uzavření před aktivací/08, úplná předvydávací regrese v 08B | Backup + Restore + moduly | otevřeno |
| 07A • cesty adaptérů | Pathfinder a podklady Prism bez ověřitelného umístění pro MemoryPath, jen náhled | před rozšířením zápisu | Restore + Pathfinder + Prism | otevřeno |

Počty a hranice bloků jsou orientační. Podrobné schválené zadání vzniká v dokumentu konkrétní etapy. Rozcestník lze realizovat před společnou správou nastavení pouze při zachování bezpečnosti a kompatibility jeho dat. Modernizace vzhledu Shellu pokračuje výhradně v rámci ADX (RH-072) nad současným WinForms; přechod na jiný UI framework není cílem.

## Produktový backlog (78 stabilních RH-ID)

### Pathfinder (Rozcestník)

[Modernizace Pathfinderu](PATHFINDER_MODERNIZATION.md): PF-A až PF-D jsou dokončeny a 15. 12. 2026 vydány (PF-RELEASE) jako Pathfinder 1.17.0 a Controls 0.5.0, sloučeno do `main`.

| ID | Požadavek a zbývající rozsah | Stav |
| --- | --- | --- |
| RH-001 | Otevřít umístění vedle kopírování cesty; soubor označit v Exploreru, složku otevřít; lokální i síťové cesty | Vydáno v 1.17.0 (PF-A) |
| RH-002 | Nahradit Vše sekcí Oblíbené; hvězdička, trvalé uložení, zachování skupin, export/import | Vydáno v 1.17.0 (PF-A) |
| RH-019 | Ruční Drag & Drop řazení položek a skupin, trvalé pořadí, chování při filtrování | Vydáno v 1.17.0 (PF-B) |
| RH-020 | Naposledy otevřené položky bez duplicit, vymazání historie; limit 20 | Vydáno v 1.17.0 (PF-A) |
| RH-021 | Neblokující kontrola dostupnosti cest, cache, ruční obnova, rozlišení neznámého/nedostupného/neexistujícího | Vydáno v 1.17.0 (PF-C) |
| RH-022 | Multivýběr, přesun, oblíbené, odstranění s potvrzením; případně náhrada části cesty s náhledem | Vydáno v 1.17.0 (PF-B, bez náhrady části cesty, ta zůstává volitelným kandidátem) |
| RH-047 | Nový tyrkysový artwork (kompas), Hero/Background/Compact, oba motivy, DPI | Hotovo v RH-066 RN-05 (7. 12. 2026): kompas s cestami plošného spoje ze sdíleného modelu, ikona okna a tray generovaná z něj; místo dodaného SVG schválený návrh B |
| RH-053 | Dedikované ikony nejpoužívanějších souborových formátů; automatický výběr podle přípony, ruční volba má přednost, sdílená komponenta FileTypeIcons | Vydáno v 1.17.0 a Controls 0.5.0 (PF-C, FileTypeIcons integrován jen v Pathfinderu) |
| RH-068 | Převod datového souboru `links.json` ze schématu 3 na schéma 4 se souhlasem uživatele a přesnou zálohou; ostatní starší schémata zůstávají odmítnutá ([návrh zadání](RH-068_PATHFINDER_SCHEMA_MIGRATION.md)) | Návrh, čeká na schválení |

Zachovat výkon vlastního vykreslování 1.13.0, původní `links.json` schématu 4 a ochranu souběhu. Migraci a dopad na samostatný Rozcestník výslovně posoudit; nepřepisovat neznámá či poškozená data. Opravit známý kontrast karty, pokud souvisí s etapou. Dodržet [designový standard](MODULE_DESIGN_GUIDELINES.md).

#### RH-053 – Dedikované ikony souborových formátů

Realizovat při modernizaci Rozcestníku (etapa 1). Cílem je rychlé vizuální rozlišení souborů bez závislosti na nainstalovaných aplikacích a bez čtení obsahu souboru.

- Jednotný vektorový motiv dokumentu s rozlišitelným symbolem, zkratkou formátu a barvou; čitelnost i bez rozpoznání barvy.
- Výběr podle přípony bez ohledu na velikost písmen. Složené přípony rozpoznávat před jednoduchými (např. TAR.GZ, TAR.BZ2, TAR.XZ, TAR.ZST).
- Přednost: ručně zvolená ikona uživatele → dedikovaná ikona formátu → obecná ikona souboru. Zachovat stávající zvláštní ikony složek a jiných typů položek i uživatelská nastavení.
- Počáteční sada: XLSX, DOCX, PDF, PPTX, CSV, XML, JSON, TXT, ACCDB, SQL, ZIP, 7Z, RAR, EXE, LNK, JPG, PNG, PSD, PY, BAS, HTML, MD, BAT, PS1 a složené archivní přípony. RHA je rezerva pro budoucí RH-049, nikoli požadavek na implementaci tohoto formátu.
- Jeden sdílený katalog a renderer FileTypeIcons využitelný později v Archive Toolu, PDF Converteru, Image Converteru a XML Feed Exploreru. Umístění určit podle existující architektury; nevytvářet duplicity ani zbytečné závislosti mezi moduly.
- Podpora světlého a tmavého motivu, všech režimů zobrazení Rozcestníku a škálování DPI; cache s omezenou velikostí a správným uvolněním prostředků, bez síťových dotazů nebo diskového čtení při vykreslování.
- Akceptace: testy rozpoznání běžných, složených, neznámých a různě zapsaných přípon, přednosti vlastní ikony a fallbacku. Vizuální ověření dotčených režimů, motivů a DPI podle designového standardu; cílené ověření výkonu vykreslování proti stávajícímu Rozcestníku. Zachovat kompatibilitu schématu 4 a existující uživatelské ikony.

**Pathfinder – drobný nález, neschváleno (z kontroly Shellu 1.6.1, 2. 1. 2027):** pravý klik na kartu rovnou otevře odkaz.

### Shell a společné služby
| ID | Požadavek a zbývající rozsah | Stav |
| --- | --- | --- |
| RH-010 | Cílený audit architektury Shellu, bez přepisu pro přepis; zastřešuje etapu 3 – [modernizace platformy](PLATFORM_MODERNIZATION.md) | Hotovo a vydáno 25. 12. 2026 jako Shell 1.0.0; S-C a `PLAT-F10` odloženy |
| RH-011 | Centrální přehled úloh, průběh, rušení a detail; využít TaskService. Zdroj úloh pro InfoCenter (RH-069), tray (RH-071) a sledované složky (RH-041) | Částečně |
| RH-012 | Centrum oznámení; eviduje události a upozornění (InfoCenter ukazuje jen aktuální stav). Cíl oznámení z RH-071 a RH-041 | Plán |
| RH-013 | Centrální zálohování | Hotovo v RH-050 |
| RH-014 | Bezpečné předávání dat mezi moduly bez přímé závislosti modulů | Plán |
| RH-015 | Diagnostické centrum, bezpečná diagnostika bez tajných údajů; zdroj provozních problémů pro InfoCenter (RH-069) | Rozšíření |
| RH-016 | Aktualizace a rollback | Odloženo |
| RH-017 | Globální vyhledávání a příkazová paleta (`Ctrl+P` / `Ctrl+Shift+P`, ikona lupy v hlavičce): spouštění modulů, akce Shellu a read-only hledání bez diakritiky napříč Memoirem (přímý skok na stránku), Calendarem, Mastermindem, Heritage, Pathfinderem a Cookbookem | Hotovo (Shell 1.5.0, 1. 1. 2027) |
| RH-018 | Průběžný technický dohled, audit před rizikovými změnami | Průběžné pravidlo |
| RH-039 | Trvalá historie zpracování; odlišit od omezené historie TaskService. Zapisuje i výsledky sledovaných složek (RH-041) | Prověřit |
| RH-040 | Automatizované pracovní postupy | Plán |
| RH-041 | Sledované složky za běhu aplikace; první využití automatická konverze nových souborů v Prismu podle přiřazeného profilu (viz samostatná sekce) | Plán, rozšířeno 7. 12. 2026 |
| RH-042 | Dry run, náhled plánovaných změn bez zápisu | Pro Prism hotovo v IC-E4 (plán dávky bez zápisu a rezervací: cíle, kolize, rozměry, chyby; spuštění dávky z plánu), v `main` od Prism 0.7.0; obecný dry run pro další moduly a sledované složky (W-A až W-C) zůstává plánem |
| RH-043 | Sdílené stahování; rozšířit existující ImageDownloading podle potřeby | Částečně |
| RH-045 | Šablony názvů s proměnnými podle modulu; využít FileNaming | Pro Prism hotovo v IC-E3 (obecná `FileNameTemplate` ve FileNaming 1.1.0: název, přípona, formát, počítadlo, datum, rozměry; profil, plán dávky, retry), v `main` od Prism 0.7.0; ostatní moduly podle potřeby |
| RH-050 | Settings, Profiles & Backup (viz samostatná sekce) | Hotovo, uzavřeno a sloučeno do `main` (`7662179`, 5. 12. 2026) |
| RH-052 | Střídavý vývoj Codex/Claude | Schváleno, pravidla existují |
| RH-061 | Live Module Cards: stručný živý obsah karet modulů (1–2 řádky ze skutečných dat, volitelné, bez inicializace modulu, pokud existuje bezpečné čtecí rozhraní). Od 7. 12. 2026 součást ADX (RH-072, etapa ADX-02) se společnými datovými poskytovateli s InfoCenter (RH-069); původní rozsah (volitelné rozšíření kontraktu, první konzument Calendar, stávající moduly se nemění) zachován | Uzavřeno v ADX, živá karta Calendaru |
| RH-069 | InfoCenter: dokovatelný informační panel aktuálního stavu aplikace, modulů a automatizovaných procesů (viz sekce RH-072) | Uzavřeno v ADX, pravý panel Domů |
| RH-071 | System Tray Integration – provoz celého RadimNexusu v systémové oblasti Windows | Vydáno 14. 12. 2026 |
| RH-072 | RadimNexus Adaptive Desktop Experience (ADX): zastřešující kapitola modernizace vzhledu a ergonomie, rozšíření původní myšlenky Advanced Appearance (viz samostatná sekce) | Uzavřeno a vydáno 13. 12. 2026 |
| RH-080 | Samostatně svisle posuvné sidebary: levé navigační a pravé informační či nastavovací panely se posouvají nezávisle na hlavní ploše i sobě navzájem. Kolečko nad panelem, posuvník při nedostatku místa, pevná záhlaví a ovládání, zachování pozice při přepínání záložek. Domů, InfoCenter, Nastavení a moduly, přednostně společné řešení ([designový standard](MODULE_DESIGN_GUIDELINES.md#6-umístění-a-rozložení)) | Vydáno se SET (16. 12. 2026, Shell 0.12.0, Controls 0.6.0) |

### Prism (Image Converter)
| ID | Požadavek a zbývající rozsah | Stav |
| --- | --- | --- |
| RH-003 | Audit a reorganizace všech rozšířených nastavení | Hotovo: audit v IC-A, reorganizace v IC-C (nemodální panel, editor vybraného kroku); v `main` od Prism 0.7.0 |
| RH-004 | Volitelná posloupnost obrazových operací; změna pořadí, vypnutí, individuální parametry; validace a finální kódování poslední | Hotovo v IC-B (B3): pevná kostra a řaditelné editační operace (Q3), profily v2 s jednosměrnou migrací (Q4); v `main` od Prism 0.7.0 |
| RH-005 | Nejdelší/nejkratší strana, šířka/výška, pevné rozměry, procenta, poměr stran a volba nezvětšovat | Hotovo v IC-C (Prism), v `main` od Prism 0.7.0; nejdelší strana v XML UI přes Fit |
| RH-006 | Samostatné záložky Rozměry, Ořez, Automatický ořez; využít existující ořez bílých a průhledných okrajů | Hotovo v IC-C jako kroky pipeline s vlastním editorem; grafický editor ručního ořezu nad náhledem v IC-E2; v `main` od Prism 0.7.0 |
| RH-009 | Vlastní konverzní profily | Hotovo v RH-050 (pracovní profily Image Converteru 0.5.0) |
| RH-023 | Interaktivní porovnání před/po | Hotovo v IC-E1 (náhled skutečného výsledku přes engine, originál, výsledek, vedle sebe, dělicí čára, zoom 1:1, posun, velikost souboru); v `main` od Prism 0.7.0 |
| RH-024 | Cílová velikost souboru: volitelný režim, maximální velikost, minimální kvalita jen u kodeků, které ji podporují, volitelné dodatečné zmenšení (výchozí vypnuto), při nedosažení nejlepší výsledek s varováním nebo nepublikovat, omezený počet pokusů, uložení do profilu (Q8) | Hotovo v IC-D (JPEG, ztrátový WebP, AVIF; engine, profil, UI, CSV), v `main` od Prism 0.7.0; známé omezení: u WebP/AVIF nemusí najít nejvyšší vyhovující kvalitu ([PRISM_IC_D.md](PRISM_IC_D.md)) |
| RH-025 | Hromadné přejmenování, využít FileNaming | Pro zdroje Prismu hotovo v IC-E3 (pravidlo `FileRenameRule`, plán, kontrola identity, kolize, výměny a cykly, zrušení; bez návratu Undo); v `main` od Prism 0.7.0 |
| RH-026 | Vodoznaky, loga, grafické štítky (např. Black Friday); interní knihovna grafických podkladů Prismu se spravovanými kopiemi, stabilními ID, náhledy, kategoriemi, sdílením profily, kontrolou referencí, zálohou a exportem profilu s podklady (Q6) | Hotovo v IC-D (knihovna podkladů, krok Vložit grafiku, balíček profilu, záloha v3 a obnova), v `main` od Prism 0.7.0; text, fonty, rotace a režimy prolnutí mimo rozsah ([PRISM_IC_D.md](PRISM_IC_D.md)) |
| RH-027 | Duplicity: fyzická identita, SHA-256, shoda dekódovaných pixelů, experimentální perceptuální podobnost; testovací sada, potvrzení, bez automatického mazání | Částečný základ; backlog (rozhodnutí 9. 12. 2026 při zahájení IC-F – není součástí modernizace Prismu, bez etapy a bez odhadu) |
| RH-028 | Plátno, okraje, výplň, pozadí a kotvy | Hotovo v IC-C (včetně opravy F-10), v `main` od Prism 0.7.0 |
| RH-051 | Lanczos (výchozí), Mitchell, Bicubic, Bilinear, Nearest Neighbor v ImageProcessing; nezávisle na kvalitě komprese; vlastní profily. Podle Q5 ve společném enginu a v Prismu, samostatný algoritmus pro každou operaci změny rozměrů, Synapse funkčně beze změny | Hotovo v IC-C, v `main` od Prism 0.7.0 a ImageProcessing 0.2.0, 2/10 |
| RH-070 | Import obrázků z URL do Prismu přes existující ImageDownloading, bez paralelního stahovacího enginu, se zachováním limitů stahování a dekódování (audit K-03) | Hotovo v IC-E5 a IC-E6 (dialog adres, limity ImageDownloading, spravované úložiště `downloads\`, evidence stažených souborů se SHA-256 a úklid, původ bez citlivé části adresy); v `main` od Prism 0.7.0 |
| RH-073 | Vestavěné konverzní předvolby z ImageConversionPresets (Produktové fotografie, Energetické štítky), jasně odlišené od uživatelských profilů (audit K-04) | Hotovo v IC-E5 (Produktová fotografie, Energetický štítek; neuložené změny profilu, bez automatického vzniku profilu); v `main` od Prism 0.7.0 |
| RH-074 | Zachování seznamu souborů a výsledků po zavření záložky a po restartu; návrh trvalého ukládání a životního cyklu, přesunuté nebo odstraněné zdroje, bez automatického opakování dokončených konverzí; provázání s RH-039 (audit K-05) | Hotovo v IC-E6 až IC-E6.2 (pracovní seznam `worklist.json` s revizemi, poslední výsledky, přerušené dávky, evidence vlastních stažených souborů se SHA-256); v `main` od Prism 0.7.0; trvalá historie RH-039 mimo rozsah a dál otevřená |
| RH-075 | Vyhledávání v seznamu souborů, filtrování podle výsledku, návrat filtru „jen chyby“, použitelnost při velkém počtu položek (audit K-06) | Hotovo v IC-E7 a IC-E7.1 (hledání, filtry stavu a formátu, rozsah dávky, výběr podle identity, 2 000 položek bez blokování; IC-F změřeno 5 000 položek); v `main` od Prism 0.7.0 |
| RH-076 | Otevření originálního souboru a zobrazení v Průzkumníku s označením souboru přes vhodnou společnou infrastrukturu s Pathfinderem (audit K-07, souvisí s RH-001) | Pro Prism hotovo v IC-E7 a IC-E7.1 (sdílená `RadimHub.Controls.ShellLocations` v Controls 0.3.0, ověřeno skutečným shellem); v `main` od Prism 0.7.0; Pathfinder navazuje v PF-A (RH-001) |

Pipeline nesmí obejít bezpečné dekódování, limity, ochranu originálů a publikaci. Zachovat výchozí chování a zpětnou kompatibilitu.

**Implementace IC-B až IC-F jsou od 9. 12. 2026 v `main` (Prism 0.7.0, ImageProcessing 0.2.0, FileNaming 1.1.0, Controls 0.3.0, Backup 1.2.0, Profiles 1.1.0).** Požadavky realizované jen pro Prism (RH-042, RH-045, RH-076) nejsou globálně dokončené.

#### Etapy Prismu — uzavřeno a vydáno 9. 12. 2026

| Etapa | Obsah | Stav |
| --- | --- | --- |
| IC-A – Audit | Audit architektury a funkcí ([PRISM_AUDIT.md](PRISM_AUDIT.md)) | Hotovo 7. 12. 2026 |
| IC-B – Stabilizace a pipeline | B1 stabilizace a výkon (F-01 až F-06); B2 orchestrace nezávislá na UI; B3 konfigurovatelná pipeline (RH-004) a profily v2 ([PRISM_IC_B.md](PRISM_IC_B.md)) | Uzavřeno 8. 12. 2026 po nezávislém review (včetně oprav B5) |
| IC-C – Geometrie a nastavení | RH-003, RH-005, RH-006, RH-028, RH-051 (filtry převzorkování ve společném enginu a v Prismu); oprava F-10; reorganizace rozšířených nastavení ([PRISM_IC_C.md](PRISM_IC_C.md)) | Uzavřeno 8. 12. 2026 po nezávislém review IC-C5 (P3-01 nepotvrzen, P3-02 opraven) |
| IC-D – Grafické operace a komprese | RH-026 s interní knihovnou grafických podkladů; RH-024 s nižší prioritou ([PRISM_IC_D.md](PRISM_IC_D.md)) | Uzavřeno 8. 12. 2026 po nezávislém review a opravách IC-D7 (referenční commit `3315ceb`) |
| IC-E – Náhledy, názvy a správa souborů | RH-023, RH-025, RH-045, relevantní část RH-042, RH-070 a RH-073 až RH-076 (K-03 až K-07), aktualizace uživatelského návodu; grafický editor ořezu nad náhledem ([PRISM_IC_E.md](PRISM_IC_E.md)) | E1–E7 včetně opravných bloků IC-E6.1, IC-E6.2 a IC-E7.1, kvalifikace IC-E8; uzavřeno 9. 12. 2026 po nezávislém review (GO) |
| IC-F – Stabilizace a kvalifikace | Životní cyklus prostředků a paměť souběžných dávek s grafikou, výkon, bezpečnost na junction, hardlink, symlink a síťových cestách, testovací infrastruktura, kompletní regrese, UI, příprava vydání ([PRISM_IC_F.md](PRISM_IC_F.md)). RH-027 (duplicity) přesunuto do backlogu | Uzavřeno 9. 12. 2026 po nezávislém review (podmíněné GO); oprava enginu F-01 (souběžná rezervace názvu), výkonový nález PF-01 v technickém dluhu |
| IC-RELEASE – Vydání a integrace | Ověření zbývajících regresních selhání na `main`, kvalifikace na druhém počítači, verze a CHANGELOG, sloučení s ROADMAP 3.0, finální sestavení ([PRISM_IC_RELEASE.md](PRISM_IC_RELEASE.md)) | Hotovo 9. 12. 2026; sloučeno do `main` |

**Grafický editor ořezu — implementován v IC-E2.** Obdélník výřezu tažený myší nad náhledem
vybraného obrázku, úchyty rohů a hran, volitelné zamknutí poměru stran z předvoleb kroku a ovládání šipkami. Editor
nezavádí nový model: zapisuje hodnoty existujícího kroku `crop` (obdélník v px nebo %), takže profil, validace,
predikce rozměru i dávka zůstávají beze změny. Protože se hodnoty vztahují ke konkrétnímu obrázku, editor
upozorňuje, že u dávky různých rozměrů je vhodnější zadání v procentech nebo poměrem.

Modernizace proběhla v etapách IC-A až IC-F a vydání IC-RELEASE. Kandidáti auditu K-01 (HEIC/HEIF), K-02 (ICO), K-08 (otočení, převrácení, doostření), K-09 (tolerantní čtení JPEG) a K-10 (nastavitelný paralelismus) zůstávají v backlogu bez implementace; K-ID jsou odkazy na audit.

### Scribe (PDF Converter)
| ID | Požadavek | Stav |
| --- | --- | --- |
| RH-007 | Dávkový PDF → obrázky; profil Energetické štítky | Hotovo, vydáno ve Scribe 0.1.0 |
| RH-008 | Samostatné PDF profily | Hotovo, vydáno ve Scribe 0.1.0 nad společným základem z RH-050 |
| RH-035 | Extrakce vložených obrázků (odlišit od renderování stránky) | Hotovo, vydáno ve Scribe 0.2.0 |
| RH-036 | Obrázky → PDF | Hotovo, vydáno ve Scribe 0.2.0 |
| RH-037 | Slučování, rozdělování a organizace stránek | Slučování hotovo, vydáno ve Scribe 0.2.0; rozdělování a organizace stránek výhled 0.3.0 |
| RH-038 | Extrakce textu a OCR | Text výhled Scribe 0.4.0, OCR odloženo |

[Verze 0.2.0](SCRIBE_0_2_0_PLAN.md) (režimy převodu) je vydaná 30. 12. 2026 a sloučená do `main`. Výhled na 0.3.0 (stránky) a 0.4.0 (zmenšení a text) se schválí samostatně. Nápady mimo rozsah jsou v § 8 plánu.

[První verze 0.1.0](SCRIBE_0_1_0_PLAN.md) je vydaná 26. 12. 2026 a sloučená do `main`: PDF-A (ověření PDFium), PDF-B (knihovna `RadimHub.PdfProcessing`) a PDF-C (modul v aplikaci). Kompletní regrese proběhla jednou před vydáním (R6).

První verze: dávka PDF, JPEG RGB 200 DPI, kvalita 90 jako výchozí hodnota profilu, progresivní výstup, každá stránka zvlášť, první base.jpg, další base_2.jpg atd., časová výstupní složka, záznam a otevření výstupu. Původní Python skript není podkladem ani měřítkem (R1). Vykresluje PDFium přímo v aplikaci (R4), bitmapy ukládá ImageProcessing beze změny. Podrobnosti a výsledky jsou v plánu.

### Synapse (XML Feed Explorer)
| ID | Požadavek | Stav |
| --- | --- | --- |
| RH-029 | Porovnávání feedů | Prověřit rozsah |
| RH-030 | Validace produktových dat | Částečně |
| RH-031 | Statistiky | Základ existuje |
| RH-032 | Datové transformace | Základ existuje |
| RH-033 | Kontrola URL | Částečný základ |
| RH-034 | Historie feedů | Základ existuje |
| RH-044 | Galerie přímo v detailu produktu: náhledy, role, kopie/otevření URL, stažení a předání do konvertoru | Významný základ G6.2/H3; ověřit mezery |

Nevytvářet druhého správce obrázků. G6.2 již poskytuje náhledy, omezenou cache, stahování, pojmenování, konverzi a obsahovou deduplikaci. Před další implementací porovnat s aktuálním kódem a uživatelským workflow. 

### Calendar (Kalendář)
| ID | Požadavek a zbývající rozsah | Stav |
| --- | --- | --- |
| RH-054 | Jmeniny podle českého občanského kalendáře jako pevná data v kódu bez internetu; záhlaví dne, tooltip dne v malém měsíci, „Dnes má svátek“ v sidebaru; uvést zdroj seznamu, vyřešit dny bez jména a 29. 2.; hledání podle jména až v rámci RH-017 | Hotovo, K-A (Kalendář 0.2.0) |
| RH-055 | Zvýraznění mostů (jednodenní pracovní den mezi nepracovními dny) v týdnu i malém měsíci, nezávisle na barvě | Hotovo, K-A (Kalendář 0.2.0) |
| RH-056 | ISO čísla týdnů v malém měsíci, otevření týdne; ověřit minimální šířku okna a DPI | Hotovo, K-A (Kalendář 0.2.0) |
| RH-057 | Kopírování týdne jako prostý text do schránky (není export) | Hotovo, K-A (Kalendář 0.2.0) |
| RH-058 | Zadávání dat slovy („zítra“, „pátek“, „+3“) s jednoznačnými pravidly výchozího dne | Hotovo, K-A (Kalendář 0.2.0) |
| RH-059 | Přesun a duplikace poznámky přes místní nabídku | Plán, K-B |
| RH-060 | Vrácení poslední úpravy poznámky; zachovat ochranu pozdějších změn jako u vrácení smazání | Plán, K-B |
| RH-062 | Přetažení poznámky myší a našeptávání textů | Odloženo (riziko pro rychlý zápis a přístupnost) |
| RH-077 | Calendar: Split Week/Day Workspace — týdenní přehled vlevo, detail dne s hodinovou osou vpravo, časované události a délka trvání; viz samostatná sekce | Dokončeno; vydání 0.5.0 schváleno 11. 12. 2026 s odloženou kvalifikací DPI a čtečky ([CALENDAR_RH077.md](CALENDAR_RH077.md)); náročnost 6/10 |

Uvedené požadavky RH-054 až RH-062 nemění schéma `calendar.json`, kontrakt modulů ani Shell kromě běžného sestavení a posouzení verze při vydání. Živý obsah karty Kalendáře na domovské obrazovce je RH-061 v Shellu. Podrobné zadání K-A a jeho stav je v [KALENDAR_KA.md](KALENDAR_KA.md).

### Archive Tool a budoucí integrace
| ID | Požadavek | Stav |
| --- | --- | --- |
| RH-046 | SQLite referenční databáze EAN → interní ID Heliosu; až bude efektivní TXT/CSV export | Odloženo |
| RH-048 | Singularity 1.0 (ArchiveTool) | **RELEASED 1.0.0** (20. 12. 2026, Shell 0.14.0, ArchiveProcessing 1.0.0) – ZIP/ZIP64 Store & Deflate |
| RH-049 | Vlastní formát RHA | Odložený experiment |

RH-048 – **RELEASED (20. 12. 2026):** Singularity 1.0.0 (`RadimHub.ArchiveTool` 1.0.0, `RadimHub.ArchiveProcessing` 1.0.0, Shell 0.14.0) pouze ZIP/ZIP64 Store a Deflate. [AT-A](SINGULARITY_AT_A.md), [AT-B](SINGULARITY_AT_B.md), [AT-C i AT-C-REVIEW-FIX](SINGULARITY_AT_C.md) dokončeny a sloučeny do `main`. Další formáty zůstávají odloženy. Nový artwork „Horizont událostí“, vlastní ikona navigace a návrh sady ikon modulu: [schválený vizuální návrh](SINGULARITY_ARTWORK.md); artwork a ikona navigace realizovány 20. 12. 2026, sada ikon v UI modulu použita od 1.1.0. Zdokumentované omezení `AT-B-RV-02` (8 KiB read-ahead okno `.NET 10 DeflateStream`) a drobný technický dluh `Directory.Exists()` v klasifikaci žurnálu zůstávají evidovány v [SINGULARITY_AT_C.md](SINGULARITY_AT_C.md).
Technologická návaznost Singularity ↔ Backup V2 schválena 9. 12. 2026: společné nízkoúrovňové schopnosti ZIP64, streamování a bezpečná práce s archivy podle skutečného využití. SPB-V2-02 posoudí hranice reuse; AT-A ověří existující kód a vhodnost jedné společné knihovny (pracovní názvy RadimHub.ArchiveProcessing / RadimHub.Archiving). Bez blokující závislosti, nového projektu či změny rozsahu RH-048. Viz [Singularity § 4.1](ARCHIVE_TOOL_LITE.md#41-technologická-návaznost-na-backup-v2-schváleno-9-12-2026) a [Backup V2](BACKUP_FORMAT_V2.md).

RH-049: vlastní verzovaný kontejner s existujícími algoritmy (Zstandard/LZMA2), adaptivní kompresí, prověřeným šifrováním, obnovou poškozených dat a samostatnou čtečkou. Neznámý formát není šifrování. Bez závazku realizace.

## RH-077 – Calendar: Split Week/Day Workspace

**Stav 9. 12. 2026:** zahájení schválené uživatelem. Technický audit CAL-S0 je hotový na větvi `feature/calendar-split-workspace` a čeká na nezávislé review: [audit, časový model, migrace, UI architektura, testy a plán](CALENDAR_RH077.md). Doporučený model: volitelný čas (začátek + délka) v existující poznámce, schéma `calendar.json` 2 jen u dokumentu s časovanými záznamy, payload zálohy 2 s čtením verze 1. Náročnost 6/10 potvrzena, otevřená rozhodnutí O1–O12 v dokumentu etapy. Implementace CAL-S1 až po schválení architektury.

**Stav 9. 12. 2026 (CAL-S1):** audit přijat s připomínkami CAL-R01 až CAL-R06, rozhodnutí O1–O12 schválena (O2 změněno na trvalé schéma 2 po prvním přechodu, O3 na kopii každého převáděného souboru). CAL-S1 hotový k review: `TimeSlot` a `Detail`, striktní schémata 1 a 2, převod přes `WriteMigration`, ochrana stávajícího editoru, `CalendarQueries.Agenda`, `TimeText`, payload zálohy 2 a cíl obnovy `kalendar.workspace`. Testy Calendaru: data 67/67, obnova 24/24, UI 48/48. Verze beze změny, bez merge do `main`.

**Stav 9. 12. 2026 (CAL-S2):** CAL-S1 přijat. Hotové k review: CAL-R08 (round-trip délky), CAL-R09 (nepřístupné preference odmítnou obnovu Calendaru bez zápisu), sdílený `RatioSplitContainer`, rozdělená plocha s autoritativním vybraným dnem, kompaktní týden („+N dalších“), `DayPanel` s hodinovou osou 00:00–24:00 (kreslená osa s přístupnými položkami, překryvy, „+N“, čára času), úzký režim Týden | Den s hysterezí, poměr v `workspace.json` a F6. Testy: data 77/77, obnova 29/29, UI 57/59 (dvě selhání ztráty popředí při opakování prošla), výkon v limitech. CAL-R07 evidován jako technický dluh Backup V2. Verze beze změny, bez merge do `main`; detail v kapitole 13 dokumentu etapy.

**Stav 9. 12. 2026 (CAL-S3):** CAL-S2 přijat s výsledkem GO, D1 (kompaktní týden 5/3 položky) a D2 (bezpečné odmítnutí CAL-R09, volitelné cíle do Backup V2) schválené. Hotové k review: CAL-R10 (plný pruh jen ve skutečném intervalu), jediný editor událostí s časem a podrobnostmi ve dvou hostitelích (rychlý zápis v týdnu, formulář v panelu dne), vytváření z osy, ochrana konceptu ve všech scénářích, čas v hledání, přehledu, kopii týdne a na domovské obrazovce (O10). Testy: data 77/77, obnova 29/29, UI 79/80 (jedno selhání ztráty popředí při opakování prošlo), `--radimnexus` 50/50. Verze beze změny (Shell se změnil bez nového čísla, vydání v CAL-S4), bez merge do `main`; detail v kapitole 14 dokumentu etapy.

**Návrh 8. 12. 2026.** Rozšíření existujícího Calendaru (technické ID Kalendar), nikoli nový modul. Předběžná náročnost 6/10. Priorita a pořadí realizace zatím neurčeny; bez schválení implementace. Motivace: na široké pracovní ploše současného týdenního seznamu zůstává významná část nevyužita. Uživatel chce vedle jednotlivých dní týdne zobrazit hodinový rozpis vybraného dne a zadávat délku události. Zachovat rychlost zápisu běžných poznámek a charakter osobního kalendáře.

### Rozdělená pracovní plocha

- Vlevo týdenní seznam pondělí–neděle, vpravo detail vybraného dne. Výchozí návrh poměru šířek 35:65, nastavitelný oddělovač, přiměřené minimální šířky a zapamatování preference. Na úzkém okně adaptivní přepnutí nebo sbalení panelu; konkrétní chování ověřit v kontextu ADX.
- Levý panel zachová datum, den, jmeniny, svátky, mosty, zvýraznění dneška a přehled poznámek/událostí. Časované položky mohou mít stručný čas a barevnou značku druhu. U mnoha položek kompaktní souhrn, nikoli neomezené roztahování týdne.
- Kliknutí či klávesový výběr dne okamžitě aktualizuje pravý panel bez otevření dialogu. Dnešek a vybraný den vizuálně odlišit. Zachovat navigaci týdnem, Dnes, malý měsíc, hledání, kopírování týdne a existující rychlý zápis. Při navigaci z výsledku hledání otevřít správný den a zaměřit položku.
- Pravý panel: záhlaví vybraného dne, oddělená oblast celodenních/časově neurčených poznámek a svislá časová osa 00:00–24:00. Viditelný rozsah lze posouvat; výchozí pozice kolem běžných denních hodin, u dneška možnost posunu k aktuálnímu času. Neomezovat zadání pouze na pracovní dobu.
- Časové bloky umístit podle začátku a délky, nikoli podle pořadí zápisu. Hodinové značky, jemné dělení (např. 15/30 minut), čitelný název, čas od–do, druh/barva, detail delšího textu. Krátké události zobrazit čitelně i při malé výšce bloku, bez klamného prodloužení skutečného intervalu. Překrývající se události zobrazit vedle sebe nebo jinak jednoznačně; překryv je informativní, nikoli automatická chyba. U dneška čára aktuálního času; aktualizace pouze při viditelném relevantním pohledu.
- Zachovat světlý/tmavý motiv, společné ovládací prvky, ovládání klávesnicí, DPI a střídmou desktopovou estetiku. Artwork nesmí překrývat pracovní obsah.

### Zadávání a úprava událostí

- Zachovat existující rychlou poznámku bez povinného zadávání času. Uživatel zvolí časovanou událost nebo celodenní/časově neurčený zápis; původní poznámky nesmějí získat vymyšlené časy.
- Pro časovanou událost název/text, datum, začátek a konec nebo začátek a délka. Například 09:00 + 90 min = 10:30. Změna konce přepočte délku; změna délky přepočte konec. Jednoznačně řešit změnu začátku (návrh: zachovat délku). Povolit minutovou přesnost, rychlé volby délky např. 15/30/60/90 min jako ergonomický návrh.
- Volitelný detail/poznámka a existující druhy zápisů včetně automatického rozpoznávání, pokud nezasahuje do explicitní volby uživatele. Vytvoření z volného místa časové osy (např. dvojklik) s předvyplněným dnem a časem; také běžné tlačítko/příkaz. Editace a odstranění z obou panelů nad stejným záznamem. Zachovat dosavadní ochranu rozepsaného textu a vrácení smazání.
- Validovat neprázdný text dle existujících pravidel, platný čas, kladnou délku a konec po začátku. Události přes půlnoc a více dní vyžadují výslovný návrh; pro první rozsah je lze odmítnout s jasným vysvětlením, nikoli tiše zkrátit. Stávající vícedenní poznámky musí zůstat plně podporovány. Upřesnit lokální čas, letní/zimní čas, hranici 24:00 a chování při změně časového pásma.

### Data, kompatibilita a společné služby

- Před implementací audit aktuálního CalendarNote, CalendarDocument, CalendarStore, CalendarBook, CalendarQueries, CalendarTransfer a editoru; nevycházet pouze z historického popisu schématu. Jeden autoritativní model, nikoli nezávislé evidence týdne a časové osy. Rozšíření o volitelné časové údaje nebo jiný kompatibilní model navrhnout podle výsledku auditu. Konec a délka nesmějí vytvářet dvě nezávislé rozporné hodnoty.
- Zachovat ID, pořadí, texty, druhy a rozsahy dat existujících poznámek. Pokud bude nutná migrace calendar.json, verzovat schéma, vytvořit ochrannou kopii, validovat před publikací a zdokumentovat návrat ke starší verzi; neumožnit tiché odstranění časových údajů starším sestavením. Zachovat ochranu před externí změnou a atomický zápis.
- RH-050: časové údaje i nastavení rozložení správně zahrnout do příslušných zálohovacích kontraktů, podporovat existující zálohy, Merge/Replace a řešení konfliktů bez ztráty dat. CalendarQueries a CalendarTransfer přizpůsobit tak, aby dosavadní konzumenti (Domů, budoucí živé karty a InfoCenter) fungovali bez inicializace UI a bez duplicit.
- Hledání, přehled nejbližších položek a kopírování týdne zachovají dosavadní funkci; časované záznamy doplní časy, podle potřeby řazení chronologicky. RH-059/060 zohlednit při návrhu přesunu, duplikace a vrácení úpravy, nikoli automaticky označit za dokončené.

### Orientační náročnost

**Celkem 6/10 — středně náročné rozšíření.** Předběžný produktový odhad schválený k evidenci 8. 12. 2026; upřesní jej audit CAL-S0.

| Oblast | Náročnost (z 10) |
| --- | ---: |
| Rozdělení pracovní plochy | 3 |
| Časový datový model | 6 |
| Editor událostí a výpočet délky | 4 |
| Interaktivní hodinová osa | 7 |
| Zobrazení překrývajících se událostí | 7 |
| Navigace a vyhledávání | 4 |
| Případná migrace existujících dat | 6 |
| Integrace záloh RH-050 | 5 |
| Testování a kvalifikace | 6 |

Výhodou je existující ukládání, editor poznámek, kategorizace, navigace, hledání a zálohování. Hlavní rizika představují časová geometrie, překryvy a kompatibilita dat. Případné pozdější rozšíření o opakování, drag/drop, připomínky a externí synchronizaci by mohlo zvýšit celkovou náročnost přibližně na 8/10; tyto funkce nejsou součástí nynějšího povinného rozsahu. Odhady nejsou časovým plánem ani schválením implementace.

### Předběžné bloky a ověření

| Blok (pracovní označení) | Rozsah |
| --- | --- |
| CAL-S0 | Audit modelu, kompatibility, editoru a layoutu; rozhodnutí o migraci a časové sémantice |
| CAL-S1 | Časované události, validace, výpočet délky, bezpečné ukládání a zálohovací kompatibilita |
| CAL-S2 | Rozdělený týden/den, výběr, časová osa, překryvy a aktuální čas |
| CAL-S3 | Integrace rychlého zápisu, editace, hledání, navigace, přehledů a kopírování |
| CAL-S4 | Kvalifikace, výkon, DPI, oba motivy, dokumentace a vydání po schválení |

Ověřit zejména načtení původních dat, vícedenní poznámky, souběžné události, krátké intervaly, přelomy týdne/roku, změnu dne a času, přepočty délky, hranice dne, editaci a zrušení, bezpečné uložení a obnovu, externí změnu, velký počet poznámek a použitelnost v minimálním i širokém okně. Rozsah testů podle AGENTS.md. Změřit dopad proti dosavadním výkonovým scénářům Calendaru; konkrétní limity a zpřesnění předběžného odhadu náročnosti stanoví audit.

**Mimo povinný rozsah první realizace:** opakované události, přetahování a změna délky časových bloků myší (navazuje na odložené RH-062), vícedenní časované události, externí synchronizace, pozvánky, upozornění a plnohodnotný projektový plánovač. Případná rozšíření schválit samostatně. Tento návrh nemění aktuální pořadí Prism → ADX → System Tray → Scribe.

## RH-050 – Settings, Profiles & Backup

Globální infrastruktura, ne funkce jediného modulu. RH-008, RH-009 a RH-013 se implementují v této etapě.
- SPB-A: audit existujících úložišť, společné rozhraní konfigurace, verze schémat, bezpečné migrace, atomický zápis, detekce poškození, obnova výchozích hodnot, ochrana před externí změnou. Zachovat existující bezpečnostní vlastnosti.
- SPB-B: společný technický základ profilů, samostatná data a parametry každého modulu; vytvoření, přejmenování, duplikace, odstranění, výchozí a poslední aktivní profil, rychlé přepnutí, samostatný export/import.
- SPB-C: sekce Zálohování a obnovení v Shellu; jeden verzovaný JSON, úplný/selektivní export a import, náhled změn, nahrazení nebo bezpečné sloučení, validace integrity/kompatibility/referencí, konflikty, automatická bezpečnostní záloha před obnovou a bezpečný rollback i při dílčím selhání. Přemapování cest mezi PC a nepřepisování nepodporovaných schémat. Integraci neznámých modulů, transakční obnovu přes různá úložiště a případný restart navrhnout explicitně.
- SPB-D: integrovat Shell a všechny čtyři aktuální moduly a definovat registrační kontrakt budoucích modulů. Převzít použitelné dosavadní exporty a předvolby; nevytvářet duplicitní ukládání.

Obsah zálohy: Shell (motiv a preference), Rozcestník (odkazy/skupiny/oblíbené/nastavení), Image Converter (konverze/výstupy/profily/preference), XML Feed Explorer (feedy/skupiny/zdroje bez tajných údajů, sémantické schéma, potřebné revize mapování, politiky aktualizace/indexace/retence, jednotky/transformace, UI preference), Kalendář (poznámky včetně stabilních ID a případná nastavení; nenahraditelná uživatelská data). Zahrnout konfigurační data uložená v SQLite logickým exportem, nikoli kopírováním živé DB.
Nezahrnovat indexy SQLite, XML snapshoty, stažené obrázky, dočasná data, cache, historii úloh, logy ani hesla/tokeny v otevřeném textu. Tajné údaje oddělit; při přenosu je znovu zadat nebo řešit zvlášť schváleným bezpečným mechanismem. Úplná záloha provozních dat je samostatný budoucí úkol.

**Stav 5. 12. 2026: dokončeno a uzavřeno.** RH-050 je dokončená v etapách SPB-01 až SPB-09 a sloučená do `main` jako fast-forward na `7662179`. Uživatel přijal výsledky, známá omezení i zbývající technický dluh. Schválené vydání: Shell 0.5.0, Rozcestník 1.14.0, Image Converter 0.5.0, XML Feed Explorer 0.6.0, Kalendář 0.3.0, Core 0.2.0, Controls 0.1.1, XmlFeeds 0.4.0 a nové knihovny Storage, Profiles, Backup, Restore a Integration 1.0.0. Katalog XML se jednosměrně migruje z v14 na v15 s ochrannou kopií v `Recovery\catalog-migration`. Finální kandidát je nasazený v `artifacts/current`. Evidovaná omezení a testový dluh (retence a správa ochranných kopií, nástroj pro stav Blocked, neověřená prostředí, zastaralé průchody XML F2, F3 a F31, harness ImageBatch C3) zůstávají pro budoucí vývoj. [Zadání a stav](SETTINGS_PROFILES_BACKUP.md) · [Kvalifikace](RH-050_QUALIFICATION.md) · [Provozní postupy](RECOVERY_OPERATIONS.md)

### Budoucí modernizace RH-050: Backup Format V2

Schválený architektonický směr 9. 12. 2026 po review RH-065: společný ZIP kontejner s JSON manifestem, streamovanými binárními položkami, kontrolou integrity, selektivní obnovou a čtením původních JSON záloh V1. Důvod: skutečné limity 32 MiB/komponenta a 64 MiB/dokument, budoucí Mastermind, Archivist a Cookbook. Viz [audit a plán Backup Format V2](BACKUP_FORMAT_V2.md). SPB-V2-01: statický audit a [nezávislé review](BACKUP_FORMAT_V2_REVIEW.md) uzavřeny 9. 12. 2026, schválené závěry B1–B8 ve specifikaci. Revidovaný plán má osm bloků SPB-V2-01 až 08, celková orientační náročnost 8/10. Binární položka je celý soubor; vhodné kolekce obnovovat řízenou výměnou složek pod žurnálem. Konfigurační, kompletní a vlastní zálohy; konkrétní SQLite adaptéry a deduplikace odloženy do doložené potřeby. První cíle prototypu 10 GiB, položka nad 4 GiB, 10 000 položek, dodatečná RAM enginu 256 MiB (ne produktové limity). Kritická změna zahrnuje i streamované kandidáty a transakční obnovu. Doporučen standardní ZIP64 bez závislosti na odloženém RH-049, revize RH-064 k rozhodnutí; nejbližší blok SPB-V2-02 (specifikace, prototyp a posouzení reuse nízkoúrovňové archivní infrastruktury pro Singularity RH-048). Doporučené pořadí Prism → Calendar RH-077 → SPB-V2, před produkční integrací nových datově náročných modulů. Neotevírá dokončenou etapu RH-050, nepřiděluje RH-ID ani samo nemění schválené priority ostatních kapitol; zahájení implementace vyžaduje samostatné rozhodnutí. Úplná záloha Mastermindu s binárními prostředky je podmínkou jeho produkční integrace.

**Technický dluh Backup V2 – CAL-R07 (evidováno 9. 12. 2026, CAL-S2):** když export zálohy nemůže přečíst preference Calendaru (`workspace.json`), payload je nese ve stavu `unreadable` a náhled obnovy to vysvětlí; poznámky se zálohují. Backup V2 má umožnit volitelné nebo přeskočitelné položky a cíle obnovy, aby šlo obnovit jen poznámky i při nedostupných preferencích (souvisí s nálezem k CAL-R09, [CALENDAR_RH077.md](CALENDAR_RH077.md) kap. 13.1). Dnešní architektura zálohování se kvůli tomu nemění. Rozhodnutí D2 (9. 12. 2026, review CAL-S2): bezpečné odmítnutí obnovy při nepřístupném `workspace.json` přijato, volitelné cíle obnovy a strukturovaná upozornění jsou požadavky k posouzení v [Backup V2](BACKUP_FORMAT_V2.md#požadavky-z-calendaru-rh-077-cal-r07-a-cal-r09).

## RH-052 – Střídavý vývoj Codex a Claude

Platí [AGENTS.md](../AGENTS.md); tato roadmapa jej nenahrazuje. Paralelní vývoj je povolený jen pro výjimky uvedené v AGENTS.md, sekci Střídání agentů.
- Na PC uživatele pracuje v jednom okamžiku pouze jeden agent; druhý neprovádí změny ani build.
- Stejná pracovní větev a existující pracovní kořen na daném PC; na jiném PC navázat po kontrole vzdáleného stavu a schváleném pullu. Nevytvářet další worktree/klony bez svolení.
- Zadání nezávislá na agentovi, malé uzavřené bloky s jasnými akceptačními kritérii.
- Schválené zadání a Stav předání v docs: hotovo, rozpracováno, zbývá, testy a důkazy, omezení, další krok.
- Commit a push po ověřeném bloku jen s uděleným souhlasem pro danou větev; WIP pouze podle pravidel. Přebírající agent ověří stav proti kódu a neopakuje nezměněné ověřené práce.
- Střídat implementaci podle dostupné kapacity; nezávislé review druhým agentem až po předání, nikoli souběžná práce.
- Cílené testy dle dopadu, vizuální kontrola změn UI, plná regrese dle AGENTS.md. Build pro uživatele do artifacts/current. Merge do main a vydání vyžadují zvláštní schválení.

### Další schválené návrhy

| ID | Požadavek | Priorita, náročnost a závislosti |
| --- | --- | --- |
| RH-063 | AddressBook | Střední priorita, předběžně 6/10, integrace RH-050 |
| RH-064 | Systémové zálohy RHA | Závisí na RH-049 a RH-050 |
| RH-065 | Mastermind | Hotovo, uzavřeno a sloučeno do `main` 17. 12. 2026 (Mastermind 0.1.0, Shell 0.13.0, MM-01 až MM-03); budoucí modernizace a backlog zachovány |
| RH-081 | Mastermind – modernizace pracovního prostředí (MM-UX) | Hotovo, uzavřeno a vydáno 17. 12. 2026 jako Mastermind 0.2.0, sloučeno do `main` ([report](MASTERMIND_MODERNIZATION.md)) |
| RH-066 | RadimNexus | Hotovo, uzavřeno a sloučeno do `main` 7. 12. 2026 (RN-01 až RN-06); navazuje RH-072 ADX |

#### RH-063 – AddressBook

Samostatný modul kontaktů osob a organizací. Zahrnuje fotografie, kontaktní údaje, skupiny, štítky, oblíbené, vlastní pole, poznámky, historii a vztahy. Podporuje vyhledávání, filtrování a slučování duplicit. Narozeniny a výročí se propojí s Calendar.

#### RH-064 – Systémové zálohy RHA

Vlastní archivní kontejner pro celosystémové JSON zálohy s kompresí, kontrolou integrity a případným šifrováním. Zachová stávající JSON kontrakty, samostatný export do JSON, režimy Merge a Replace i transakční obnovu.

#### RH-065 – Mastermind

Samostatný osobní offline editor myšlenkových map inspirovaný Xmind, nikoli jeho úplná náhrada. **Revize rozsahu schválena 13. 12. 2026; RH-065 dokončen, uzavřen a vydán 17. 12. 2026 jako Mastermind 0.1.0 se Shellem 0.13.0 a sloučen do `main`** (uživatel schválil vydání s vynecháním plošné regrese a akceptoval cílené testy MM-01 až MM-03). Autoritativní rozsah: [MASTERMIND_RH065.md § 0](MASTERMIND_RH065.md#0-závazný-rozsah-prvního-vydání--revize-schválená-13-12-2026), [vydání MM-RELEASE](MASTERMIND_RH065.md#stav-předání-mm-release--vydání-17-12-2026).

- **MM-01 dokončeno:** funkční editor v Shellu, myšlenková mapa, logický strom, organizační diagram a volná struktura, základní grafické vlastnosti, Undo/Redo, bezpečný .mmind.
- **MM-02 dokončeno:** tovární a vlastní motivy, obrázky, ikony, priority, zaškrtávátka, poznámky, odkazy, vztahy, více listů, knihovna, šablony, hledání a export PNG/PDF. [Ověření a vývojové sestavení](MASTERMIND_RH065.md#stav-předání-mm-01-fix-a-mm-02).
- **MM-03 dokončeno:** Backup V2 zálohuje uložené spravované mapy, metadata knihovny a uživatelské motivy. Selektivní obnova ověřena na izolovaném profilu. [Předání kandidáta](MASTERMIND_RH065.md#stav-předání-mm-03).
- **Testovací rozpočet:** 20–50 a 200 uzlů, dokument do 10 MB, nejvýše 10 minut cílených testů na blok bez dalšího souhlasu. Úplná regrese jen po schválení rozsahu a rozpočtu podle AGENTS.md.
- **Odloženo, zachováno v plánu:** časová osa, rybí kost, kombinované layouty, další objekty, rozsáhlé knihovny stylů a ikon, vložené přílohy, více otevřených dokumentů, archiv/koš, pokročilé exporty, asociace Windows a spekulativní optimalizace. Úplný backlog viz § 0.3 a historická specifikace.

**Modernizace Mastermindu (RH-081 · MM-UX, vydáno 17. 12. 2026 jako Mastermind 0.2.0)** — hlavní inspirací je Xmind. Kompaktní Fluent nástrojová lišta, kontextový inspektor (Plátno / Téma / Více témat / Vztah) s přímou editací obsahu, nastavitelné a sbalitelné boční panely s pamatovaným rozložením (`workspace.json`), soustředěný režim, vizuální galerie 4 struktur a motivů, volitelná bodová mřížka, spodní lišta listů, inline hledání, klávesová navigace a optimalizace organizačního diagramu včetně kompaktního zavěšení rozsáhlých map. Dokumentace a výsledky viz [MASTERMIND_MODERNIZATION.md](MASTERMIND_MODERNIZATION.md) (bez změny formátu `.mmind`, Backup V2 a funkčního backlogu). Volitelné budoucí nápady mimo RH-081: mini-mapa, zálohování `workspace.json` v Backup V2, obdélníkový výběr `Shift+tah`, plovoucí paleta formátování a popisky/styly vztahových hran.

Původní MM-A až MM-G a požadavek na celé portfolio ve V1.0 nahrazeny; [review Claude](MASTERMIND_RH065_REVIEW.md) zůstává historickým podkladem. RH-ID i priorita zůstávají. Další bloky vyžadují souhlas uživatele.

##### Mastermind – produktový plán po RH-081 (schváleno 17. 12. 2026)

Po dokončení a vydání modernizace MM-UX (cílová verze 0.2.0) následuje tento doporučený sled funkčních etap. Schválen je produktový plán, nikoli zahájení implementace jednotlivých etap. Verze jsou cílové, náročnost orientační (1–10); konkrétní rozsah a RH-ID se stanoví před zahájením každé etapy.

| Cílová verze | Etapa a rozsah | Náročnost |
| --- | --- | ---: |
| 0.3.0 | Grafické objekty: Boundary, Summary, Callout, popisky a styly vztahových hran; obdélníkový výběr více uzlů (Shift+tah), schránka a klávesové zkratky — **hotovo, uzavřeno a vydáno 18. 12. 2026 jako Mastermind 0.3.0, sloučeno do `main`** ([report](MASTERMIND_GRAPHIC_OBJECTS.md)) | 6/10 |
| 0.4.0 | Diagramové struktury: Timeline, Ishikawa, kombinované layouty větví, radiální diagramy; minimapa s navigací a zobrazením výřezu — **vydáno 19. 12. 2026 jako Mastermind 0.4.0, sloučeno do `main`** ([report](MASTERMIND_DIAGRAM_STRUCTURES.md)) | 8/10 |
| 0.5.0 | Obsah uzlů: podtitulek, štítky, stav, průběh, formátované poznámky, interní odkazy, vložené přílohy, vlastní datová pole a režimy zobrazení — **hotovo, uzavřeno a vydáno 20. 12. 2026 jako Mastermind 0.5.0, sloučeno do `main`** ([report](MASTERMIND_NODE_CONTENT.md)). Nový [artwork modulu](MASTERMIND_ARTWORK.md) realizován 20. 12. 2026. | 6/10 |
| 0.6.0 | Grafika: knihovna a import ikon, oblíbené, palety, presety, dědění a výměna stylů, rozšířené šablony; plovoucí kontextová paleta formátování — **hotovo, uzavřeno a vydáno 25. 12. 2026 jako Mastermind 0.6.0 + review fix 0.6.1, sloučeno do `main`** ([plán](MASTERMIND_0_6_0_PLAN.md), [review fix 0.6.1](MASTERMIND_0_6_1_REVIEW_FIX.md)) | 6/10 |
| 0.7.0 | Dokumenty: více otevřených map, podskupiny, štítky, miniatury/dlaždice, archiv, koš, hledání napříč knihovnou, evidence externích map — **hotovo, uzavřeno a vydáno 26. 12. 2026 jako Mastermind 0.7.0 + opravy 0.7.1 a 0.7.2, sloučeno do `main`** ([plán a report](MASTERMIND_0_7_0_PLAN.md)) | 7/10 |
| 0.8.0 | Výměna dat: SVG, JSON, Markdown, OPML, tisk s náhledem — **hotovo, uzavřeno a vydáno 30. 12. 2026 jako Mastermind 0.8.0, sloučeno do `main`** ([plán a report](MASTERMIND_0_8_0_PLAN.md)); XLSX/CSV zůstává Nice to Have | 7/10 |
| 0.9.0 / 0.9.1 / 0.9.2 | Advanced Diagrams & Visual Design (MM-AVD): rozděleno na **0.9.0** (6 nových diagramů, 5 tvarů, spojnice, zarovnání, 8 šablon — **vydáno 31. 12. 2026**, [plán](MASTERMIND_0_9_0_PLAN.md)), **0.9.1** (16 motivů, 14 palet, editor motivů s živým náhledem, 20 šablon — **vydáno 1. 1. 2027**, [plán](MASTERMIND_0_9_1_PLAN.md)) a **0.9.2** (vlastní bezpečné SVG ikony a ilustrace, vektorové značky na tématech, `.mmind` v8 — **vydáno 1. 1. 2027**, [plán](MASTERMIND_0_9_2_PLAN.md)) | 8/10 |
| 0.9.3 | **Práce s velkou mapou** (Radim zařadil 31. 12. 2026, inspirace Xmindem): osnova, tedy tatáž mapa jako odrážkový text k rychlému psaní; zobrazení jen jedné větve; filtr témat podle stavu, štítku a podobně; proklik přímo na boxíku na odkazovanou mapu (odkaz už existuje, dnes ho otevírá jen tlačítko Přejít v panelu); tlačítko Zpět tam, odkud uživatel přišel; nová mapa z větve, na jejím místě zůstane odkaz. Podrobný plán zatím není | neurčena |
| 0.10.0 | **Rodokmen** (nápad Radima, 31. 12. 2026, zařazen do této verze): partneři vedle sebe, děti společně pod oběma rodiči, generace v řadách, u lidí fotka a data narození a úmrtí. **Vennův diagram** (překrývající se kruhy pro společné vlastnosti), **soustředné kruhy** (vrstvy od jádra ven) a **koláčový graf** (podíly v procentech), všechny tři zařadil Radim 31. 12. 2026. Další kandidáti, neschváleno: více bodů na spojnici, dráhy v postupu, vlastní počet sloupců matice, cyklus proti směru hodin, export více listů a vícestránkové PDF, XLSX/CSV. Bez plánu | neurčena |

Etapy 0.3.0 až 0.8.0 jsou vydané, následuje 0.9.0. Kompatibilita .xmind zůstává odložena. Doplňková ergonomie z RH-081 je přiřazena k tematicky souvisejícím verzím: obdélníkový výběr v 0.3.0 pro práci se skupinami uzlů (zachovat stávající výběr a zkratky); minimapa v 0.4.0 pro navigaci v rozsáhlých a kombinovaných strukturách (výřez, přesun pohledu, bez zásahu do exportu); plovoucí paleta v 0.6.0 pro rychlé formátování výběru (bez duplikace inspektoru). Soubor workspace.json zůstává lokální preferencí mimo Backup V2. Rozsah těchto doplňků se upřesní před implementací příslušné verze. Zachovat ostatní odložené položky a podmínky [RH-065 § 0.3](MASTERMIND_RH065.md); kompatibilitu .mmind a Backup V2 posoudit při každém rozšíření. Žádné nové implementace ani preventivní frameworky bez samostatného souhlasu.

**Nápad do budoucna, neschváleno (z kontroly 0.7.0, 26. 12. 2026):** zápis zotavovací kopie mimo hlavní vlákno. Dnes může aplikaci na okamžik zdržet, na Windows naměřeno 0,2 až 0,7 s ([posouzení](MASTERMIND_0_7_0_PLAN.md#stav-předání)).

**Mastermind – drobné nálezy, neschváleno (z kontroly 0.10.1, 2. 1. 2027):**

- Tab v Osnově nepřidá podtéma, jen přesune fokus na tlačítko „+ Podtéma (Tab)“.
- Když je zapnuté „Skrýt ostatní“ a přejmenování v Osnově se potvrdí klikem na jiné téma, někdy se místo něj vybere kořen mapy.
- Při zapnutém „Skrýt ostatní“ není vidět nové téma, které filtru neodpovídá (z kódu).
- `Ctrl+P` na plátně otevře tisk místo příkazové palety, paletu tam otevře jen `Ctrl+Shift+P` (z kontroly Shellu 1.6.1).

**Nálezy z kontroly 0.8.0 (30. 12. 2026)**, neopravené, bez termínu:

- Zápis knihovny map občas skončí odepřeným přístupem (`ManagedMaps.WriteLibraryPackAtomic`, `File.Move`), nejspíš když soubor krátce drží jiný program. V testech dvakrát, po zopakování prošly. Stejný kód má 0.7.2.
- Shell: po otevření modulu z Domů zůstane fokus na skryté dlaždici, zkratky modulu (například `Ctrl+O`) fungují až po kliknutí do modulu.
- Controls: rozbalovací pole (`FluentComboBox`) po výběru klávesnicí ukazuje do dalšího překreslení položku nakreslenou jako v seznamu.

**Nápady do budoucna (mimo 0.7.0, rozhodnutí 25. 12. 2026, bez termínu a priority):**

- Inspirace Xmindem (31. 12. 2026): prezentace mapy po větvích, stromová tabulka, ručně kreslený vzhled, rovnice, hlasové poznámky.
- Otevírání `.mmind` z Průzkumníka Windows (asociace na žádost uživatele). Vyžaduje malou úpravu Shellu: aplikace je jednoinstanční, ale `OnStartupNextInstance` předané argumenty zatím nezpracovává.
- Zálohování `workspace.json` v Backup V2 se zachováním čitelnosti starších záloh a možnosti obnovit mapy bez preferencí.

#### RH-067 – Disk Explorer

Připravovaný samostatný modul analýzy obsazení disků, s hlavní funkční inspirací WizTree; TreeSize jako doplňková reference. Dne 8. 12. 2026 přesunut mezi připravované moduly na základě rozhodnutí uživatele. Priorita neurčena, předběžná náročnost 6/10; konkrétní etapa a zahájení implementace vyžadují samostatné schválení.

- Rychlé skenování lokálních disků a vybraných složek, včetně síťových cest a NAS; prověřit volitelné zrychlení NTFS a fallback bez administrátorských práv.
- Strom složek podle velikosti, interaktivní Treemap, největší soubory a statistiky podle přípon.
- Vyhledávání duplicit s ověřením obsahu, export XLSX/CSV a porovnávání historických snímků obsazení.
- Neblokující skenování s průběhem a možností zrušení; bezpečné zacházení s odkazy, hardlinky, nepřístupnými cestami a částečnými výsledky. Výchozí režim pouze pro čtení, bez automatického mazání.
- Před implementací posoudit výkon, oprávnění, přesnost velikostí a integraci s TaskService a RH-050; rozsah první verze upřesnit samostatně.

**Směr produktového a vizuálního návrhu (schváleno 8. 12. 2026):** funkční a výkonnostní inspirace WizTree, ale moderní rozhraní ve stylu webové aplikace, vizuálně sladěné s RadimNexusem. Jde o inspiraci ergonomií a vzhledem, nikoli požadavek na webový server, prohlížeč, WebView nebo změnu UI frameworku. Zachovat lokální desktopový, offline a portable provoz; konkrétní technologii a optimální způsob vykreslování ověřit při auditu.

Náměty k návrhu rozhraní (konkrétní layout zatím není schválen):
- Kompaktní výběr disku nebo složky, stav skenování a přehled využitého/volného místa; přehledné metriky založené výhradně na skutečných datech.
- Propojené zobrazení stromu složek, seznamu souborů a interaktivní Treemap s navigací do detailu, synchronizovaným výběrem a cestou k aktuální složce. Velikost plochy Treemap odvozená od zvolené metriky velikosti, nikoli dekorativní.
- Přehled přípon, největších souborů a vyhledávání s filtry, řazením a čitelnými sloupci; rozlišit logickou velikost souboru a skutečně alokované místo tam, kde to lze spolehlivě zjistit.
- Moderní analytická pracovní plocha s čistou typografií, kompaktními panely a vizuální hierarchií, nastavitelnými poměry panelů, světlým/tmavým motivem, DPI a návazností na ADX. Vyhnout se mobilnímu launcherovému vzhledu a nadbytečným dekoracím.
- Rychlost a odezva jsou prioritou; WizTree je referencí pro cílovou ergonomii a výkon, nikoli závazkem dosáhnout shodné rychlosti bez měření a bez potřebných oprávnění. Posoudit NTFS/MFT, běžnou enumeraci a síťové cesty odděleně.

Dosavadní funkční rozsah, náročnost 6/10, neurčená priorita a podmínka samostatného schválení implementace zůstávají beze změny.

#### RH-066 – RadimNexus

| Dosavadní označení | Schválený zobrazovaný název |
| --- | --- |
| RadimHub | RadimNexus |
| Rozcestník | Pathfinder |
| Image Converter | Prism |
| XML Feed Explorer | Synapse |
| Kalendář | Calendar |
| PDF Converter | Scribe |
| Archive Tool | Singularity |
| Kontakty | AddressBook |
| Myšlenkové mapy | Mastermind |

Rebranding se týká zobrazovaných názvů. Technický název projektu, repozitář, solution, existující namespaces, interní identifikátory, datové adresáře a zálohovací kontrakty zachovají dosavadní identitu. Zálohování a obnova zůstávají systémovou infrastrukturou.

Etapa je schválená 6. 12. 2026 v blocích RN-01 (rebranding, grafické podklady a placeholdery), RN-02 (header a navigace), RN-03 (domovská obrazovka včetně velkých hodin a data) a RN-04 (kvalifikace, dokumentace a finální sestavení). Každý další blok vyžaduje samostatné schválení.

**Stav 6. 12. 2026:** RN-01 je implementované na `feature/radimnexus`: nové logo pro oba motivy a ikona z dodaných podkladů, zobrazované názvy v Shellu a modulech a neaktivní placeholdery Scribe, Singularity, AddressBook a Mastermind na domovské obrazovce. ID, datové cesty, schémata a kontrakty záloh se nezměnily. Verze se zvýší až při vydání (návrh Shell 0.6.0, moduly PATCH). Centrum oznámení (RH-012), příkazová paleta (RH-017), přehled úloh (RH-011) a živý obsah karet (RH-061) zůstávají samostatnými požadavky. [Zadání a stav](RADIMNEXUS.md)

**Stav RN-02 (6. 12. 2026):** header Shellu má logo, Domů a záložky funkčních modulů s jednoznačně označeným aktivním modulem, volnou plochu pro budoucí paletu RH-017 a jednotnou skupinu akcí Přehled úloh, Nastavení a O aplikaci. Přepínání využívá stávající životní cyklus modulů a ochranu neuložených změn nastavení; při malé šířce se navigace zhušťuje. Domovská obrazovka, hodiny a datum zůstávají pro RN-03.

**Stav RN-02.1 (6. 12. 2026):** statické záložky nahradily dynamické záložky otevřených modulů. Po startu je vidět jen Domů, záložka vzniká s otevřením modulu, má křížek pro zavření, kontextovou nabídku, přesun přetažením, klávesové zkratky (Ctrl+Tab, Ctrl+W, Ctrl+1–9) a při nedostatku místa se zužuje a přetéká do nabídky. Zavření záložky je skutečné zavření pracovního kontextu modulu přes volitelný kontrakt `IModuleWorkspaceClose`; moduly chrání neuloženou práci vlastními mechanismy a běžící úlohy zavření blokují, neruší se. Záložky se neukládají ani neobnovují po restartu.

**Stav RN-03 (6. 12. 2026):** domovská obrazovka Command Center má úvod, velké hodiny s českým datem, ISO týdnem a jmeninami z dat Calendaru, oddělovač, kompaktní karty modulů v až čtyřech sloupcích (stávající artworky, nové krátké popisy, verze z modulů, šipka) a pod nimi kompaktní sekci Připravujeme. Hodiny běží jen na viditelném Domů a reagují na půlnoc, změnu času či pásma a probuzení. Karta otevírá nebo aktivuje záložku stávající navigací RN-02.1. Přizpůsobení rozložení, RH-012, RH-017, RH-011 a živý obsah RH-061 zůstávají mimo.

**Stav RN-03.1 (6. 12. 2026):** domovská obrazovka se přizpůsobuje skutečné ploše okna (okraje, písmo, karty a artworky podle logické šířky i výšky, ultrawide bez roztažení, P3-01 opraveno, plný název 17. 11.). Rozšířené zadání Adaptive Workspace & Dashboard přidalo čtyři režimy Domů volitelné v Nastavení (Classic Grid výchozí, Dashboard Workspace, Application Dock, Editorial Workspace) nad jednou sadou prvků, hodiny 80–110 px se svátkem vpravo dole a přehled se skutečnými daty (stav aplikace a úlohy ze snímku Shellu, nejbližší poznámky Calendaru bez otevření modulu, stav automatických záloh). Synapse a oblíbené odkazy Pathfinderu nemají bezpečné čtecí rozhraní a jsou vynechané. Volba je v nastavení i záloze Shellu (homeLayout). Čeká na vizuální převzetí uživatelem.

**Stav RN-04 (7. 12. 2026):** Release Qualification opravila nálezy review přehledu (čtení po deaktivaci, počet dnešních poznámek, relativní data neaktuálních poznámek), zdokumentovala kompatibilitu `homeLayout` při návratu ke starší verzi a odstranila nestabilitu testu Pathfinderu (R2) v testové infrastruktuře. Verze: Shell 0.6.0, Core 0.3.0, Contracts 0.2.0, Integration 1.1.0, Backup 1.1.0, Restore 1.0.1, Pathfinder 1.15.0, Prism 0.6.0, Synapse 0.7.0, Calendar 0.4.0. Kompletní regrese prošla až na známá nesouvisející selhání, finální sestavení je v `artifacts/current`. RH-066 je implementačně dokončené a připravené k vydání; čeká na nezávislé review a schválení, merge do `main` a vydání neproběhly. Souhrn Synapse a oblíbené odkazy Pathfinderu v přehledu nejsou. [Kvalifikace](RADIMNEXUS.md#rn-04--release-qualification)

**Stav RN-05 (7. 12. 2026):** Pathfinder má nový motiv kompasu s cestami plošného spoje (RH-047) z jednoho modelu pro kartu, sidebar, záložku a pozadí; ikona okna a tray se z něj generuje. Pozadí pracovní plochy (tlumený motiv modulu ve volném rohu, nikdy pod textem) je povinným standardem všech modulů přes sdílenou komponentu `WorkspaceBackdrop` (Controls 0.2.0).

**Stav RN-06 – uzavření (7. 12. 2026):** verze aktivního modulu se přesunula z horní lišty do stavové lišty (název a verze aktivního modulu, na Domů a v Nastavení prázdné; verze RadimNexusu v O aplikaci). Závěrečné review celého rozsahu nenašlo blokující problém, kvalifikace prošla a RH-066 je **dokončené, uzavřené a sloučené do `main`** (fast-forward, 7. 12. 2026). Tag a GitHub Release nevznikly. Další modernizace vzhledu (odstranění úvodního headeru Domů, velikost karet, InfoCenter, Theme Studio) patří do RH-072 ADX. [Zadání, review a stav](RADIMNEXUS.md)

## RH-072 – RadimNexus Adaptive Desktop Experience (ADX)

Vysoká priorita, RH-061 Live Module Cards a RH-069 InfoCenter zůstávají součástí. Redukovaný rozsah a postup schválen uživatelem; závazné zadání viz [ADAPTIVE_DESKTOP_EXPERIENCE.md § 0](ADAPTIVE_DESKTOP_EXPERIENCE.md). Původní úplný plán ADX-00 až ADX-09 je zachován v této specifikaci jako historie a backlog.

**Uzavření 13. 12. 2026** · RH-072 včetně RH-061 a RH-069 vydáno ve schváleném rozsahu. [ADX-01 včetně F01–F03](ADX_01.md), [ADX-02](ADX_02.md) a [ADX-03](ADX_03.md) jsou uzavřené. Shell 0.8.0 otevírá Nastavení na Vzhledu a sdružuje údaje o modulech v O aplikaci. Core 0.4.0 a Integration 1.3.0 ukládají a přenášejí předvolby. Uživatel schválil výjimku z úplné předvydávací regrese.

**Backlog · Profily** – Po exportu a importu může při zmenšení Nastavení na 840 × 600 pravý okraj řádků přesahovat viditelnou oblast. Rozšíření okna zpřístupní celý obsah. Operace s profily v izolovaném testu prošly, vizuální omezení uživatel přijal pro vydání ADX. [Výsledky](ADX_03.md).

Původní plán bloků a schválení

- Vizuální směr Professional Workspace schválen 13. 12. 2026; tematické členění, horizontální karty s artworkem vpravo, stávající horní navigace a hodiny vpravo dole. ADX-01 schválen k předání Codexu, viz § 0.3.1 specifikace.
- ADX-01 – Domovská obrazovka: odstranit prezentační header, zachovat čtyři layouty, velikost karet a tři styly Classic, Watermark, Compact, artwork a konzistentní povrchy nad stávajícím WinForms.
- ADX-02 – Informace a přizpůsobení: jednoduchý pravý InfoCenter na Domů, skutečná dostupná data, živé údaje na kartách, běžné nastavení vzhledu a hodin.
- ADX-03 – Dokončení: praktické ověření, nezbytné opravy a vydání. Po implementačních blocích spustitelné sestavení k osobnímu vyzkoušení.
- Odloženo: další styly, globální hustota, pokročilé dokování a poskytovatelé, animace, Theme Studio, profily vzhledu, Mica/Acrylic a další experimenty.
- Testování: nejvýše 10 minut cíleného ověření na blok bez dalšího souhlasu; předvydávací regrese s předem schváleným rozsahem. Žádné plošné přepisování modulů nebo nový grafický framework.

Orientační náročnost 4/10 namísto původního celku 8/10. Aktualizované pořadí je ADX → Memoir → System Tray → Scribe.

## RH-079 – Memoir

**Schválený produktový návrh, 13. 12. 2026. MEM-01 až MEM-03 schváleny a dokončeny 14. 12. 2026, vydáno jako Memoir 0.1.0 a sloučeno do `main`; zadání, rozhodnutí pro MEM-02 a stav předání v [MEMOIR_RH079](MEMOIR_RH079.md).** Nahrazuje původní Workspace Board: poznámky mají vlastní modul v kategorii Organizace a plánování, Domů je volitelné zobrazení vybraných poznámek. Odlehčená alternativa OneNotu pro jednoho uživatele. Ambiciózní vize, střídmá první implementace.

### První vydání (MVP)

- Poznámkové bloky a stránky; vytváření, úprava a mazání poznámek.
- Volně rozmístitelné textové bloky a barevné lístky s volitelným nadpisem, přesunem a změnou velikosti.
- Přímá editace, základní formátování (tučné, kurzíva, podtržení, odrážky).
- Vyhledávání podle názvu a obsahu poznámek.
- Automatické lokální ukládání obsahu a rozmístění.
- Připnutí vybraných poznámek na Domů a přímá editace. Dashboard Workspace může využít střední plochu; obsah vlastní Memoir, nevytvářet kopie ani dvojí ukládání. Zobrazení nemá být datově závislé na jednom layoutu.
- Integrace s existujícím Backup V2 včetně obnovy poznámek.

Preferovat standardní WinForms, RichTextBox, stávající vizuální komponenty a jednoduché lokální úložiště. Bez vlastního textového či grafického enginu. Konkrétní formát dat a integrační rozhraní zůstávají k rozhodnutí před implementací.

### Mimo první vydání

Obrázky a přílohy, kreslení a ruční poznámky, tabulky, checklisty, odkazy mezi stránkami, šablony, historie změn, import/export bloků a pokročilé nástěnky. Nejsou podmínkou prvního vydání.

### Orientační realizace

1. MEM-01 – základ modulu, bloky, stránky a editor.
2. MEM-02 – připnuté poznámky na Domů a integrace záloh.
3. MEM-03 – praktické dokončení a vydání.

Odhad 5/10. Hranice bloků jsou orientační, nikoli nové kvalifikační brány. Před zahájením uživatel podle AGENTS.md samostatně schválí konkrétní technický rozsah, akceptaci a přiměřený testovací rozpočet. Pořadí ADX (vydáno) → Memoir → SPB-V2-CLEANUP → System Tray → Scribe. Bez zásahu do vydaného ADX a bez automatického zahájení vývoje.

### Memoir – produktový plán 0.2.0–0.6.0 (25. 12. 2026, přečíslováno 26. 12. 2026)

Schváleno rozpracování dokumentace a produktový směr; nikoli zahájení vývoje dalších etap. Aktuální vydání je 0.2.1 (26. 12. 2026). Každá etapa navazuje na skutečně vydaný předchozí stav.

| Cílová verze | Rozsah | Náročnost |
|---|---|---:|
| 0.2.0 | Editor & Workspace (MEM-EW): moderní prostředí, stránkový a nástěnkový režim, formátování, checklist, Undo/Redo, tři úrovně blok, téma, podstránka; **rozsah schválen 25. a 26. 12. 2026**, **vydáno 26. 12. 2026** ([plán a report](MEMOIR_0_2_0_PLAN.md)) | 6/10 |
| 0.2.1 | Opravy po nezávislém review: Zpět v checklistu a na Domů, nadpis bez přepisu textu, nová poznámka v povolené ploše, pojistka vkládání; **vydáno 26. 12. 2026** ([plán a report](MEMOIR_0_2_1_PLAN.md)) | 2/10 |
| 0.3.0 | Levý panel s přidáváním přímo ve stromu a prázdný Memoir (připomínka z 26. 12. 2026), výběr více poznámek, zarovnání a rovnoměrné rozestupy, zoom nástěnky. **Chytřejší checklist** (odsouhlasený směr, 25. 12. 2026): přesun hotových položek dolů jako přepínač u každého checklistu a tlačítko „začít znovu“ pro opakované seznamy. **Vydáno 27. 12. 2026** ([plán a report](MEMOIR_0_3_0_PLAN.md)) | 5/10 |
| 0.4.0 | Obrázky, soubory, odkazy, tabulky a rámečky (MEM-RC); **rozsah a makety schváleny 30. 12. 2026**, programování nezahájeno ([plán](MEMOIR_0_4_0_PLAN.md)) | 7/10 |
| 0.4.1 | Skica a SVG jako obrázek; odděleno z 0.4.0 rozhodnutím z 30. 12. 2026, vlastní rozsah se teprve schválí ([plán](MEMOIR_0_4_0_PLAN.md#co-jde-jinam)) | 4/10 |
| 0.4.2 | Širší nástroje kreslení a více zvýrazňovačů, navazuje na skicu z 0.4.1; nápad Radima z 30. 12. 2026, neschválený, bez termínu | neodhadnuto |
| 0.5.0 | Knowledge Management (MEM-KM): štítky, interní/zpětné odkazy, šablony, historie, archiv/koš a Markdown/PDF ([plán](MEMOIR_0_5_0_PLAN.md)) | 6/10 |
| 0.6.0 | Calendar Integration (MEM-CI): propojení událostí a poznámek, denní/týdenní deník, poznámky ze schůzek, doplnění Domů ([plán](MEMOIR_0_6_0_PLAN.md)) | 5/10 |

Společný [RadimNexus Design Kit](RADIMNEXUS_DESIGN_KIT.md) sjednotí význam a zdroj opakovaně používaných továrních SVG ikon/palet pro Memoir a Mastermind, následně další moduly pouze při jejich schválených etapách. Uživatelská data a knihovny zůstávají modulově oddělené. **Společný katalog ikon** je podle rozhodnutí z 25. 12. 2026 samostatná etapa pro všechny moduly, bez plošného redesignu a bez nové aplikace/modulu ([plán](ICON_CATALOG_PLAN.md) a 151 kreseb schváleno 26. 12. 2026, kód IK-B sloučen týž den jako Controls 0.7.0). Přijde před Memoirem 0.4.0 a Cookbookem; Mastermind 0.7.0 a Scribe na něj nečekají.

### Memoir – nápady (26. 12. 2026)

Neschválené nápady bez termínu a priority, uložené, aby se neztratily:

- Přehled nedokončených úkolů: všechny nezaškrtnuté položky ze všech stránek na jednom místě, kliknutí otevře poznámku.
- Rychlá poznámka a Schránka: klávesová zkratka odkudkoli ve Windows uloží text na stránku Schránka. Pravděpodobně vyžaduje malý zásah do Shellu.
- Lístek na ploše: poznámka jako malé okno nad ostatními.
- Stránka jako myšlenková mapa: převod nadpisů a seznamů do Mastermindu a větve zpět na stránku nebo checklist.
- Zamčená stránka: obsah chráněný heslem a zašifrovaný i v záloze; zapomenuté heslo znamená ztracený obsah.
- K poznámkám s obsahem (z návrhu 0.4.0): součet a řazení tabulky, checklist v buňce, otočení, ořez a kreslení do obrázku, převod textu na rámeček a zpět, galerie z více obrázků, pravý panel s vlastnostmi.

### Memoir – drobné nálezy (26. 12. 2026)

Z nezávislého review 0.2.0 a z oprav 0.2.1, dohledané v kódu. Neschválené, bez termínu:

- Pořadí stránek v souboru neodpovídá stromu (`MemoirWorkspace.Pages.cs`: nová podstránka jde na konec, posun tématu nebere podstránky). Strom je správně, projeví se v pořadí výsledků hledání a připnutých poznámek na Domů.
- Sbalená větev s otevřenou stránkou se po restartu znovu rozbalí (`MemoirTree.cs`, `TrackExpansion`).
- Položka checklistu smazaná do prázdna se zahodí bez kroku historie (`ChecklistView.cs`, `DropEmpty`), takže Znovu vrátí prázdnou položku.
- Po Zpět na položce checklistu rozdělené Enterem skončí psaní a označí se následující řádek místo vrácené položky (`ChecklistView.cs`, `Relayout`). Text je v pořádku, jen kosmetické.
- Historie drží až 200 kroků na stránku včetně RTF a u smazaných stránek se uvolní až při ukončení. Jen evidence.

### Budoucí rozšíření: Memoir – Calendar Integration

Budoucí kapitola, bez implementace a bez termínu. První rozšíření: obousměrný odkaz mezi poznámkou Memoiru a událostí
(poznámkou) Calendaru – z poznámky otevřít událost a z události poznámku. Další scénáře (např. vytvoření poznámky
z události, souhrny dne) jsou jen backlog. Rozsah, datový kontrakt odkazu a testování se schválí samostatně.

## SPB-V2-CLEANUP – úplný přechod na Backup V2

**Varianta A vydána 14. 12. 2026 (Shell 0.10.0, Backup 2.0.0, Integration 2.0.0, Calendar 0.6.1), etapa uzavřena** – rozsah, testy a stav v [dokumentu etapy](SPB_V2_CLEANUP.md). Původní záměr: zařazeno po vydání Memoiru, před System Tray a Scribe. Uživatel nemá
historické zálohy V1. Cíl: Backup V2 je jediná cesta pro nové zálohy i obnovu; nepotřebné cesty V1 (karty Nastavení,
plánovač, čtení a obnova V1) se odstraní až po ověření funkční úplné zálohy V2 a skutečných závislostí (např. export
profilů, sdílené adaptéry a registr komponent). Žádná data ani kód V1 se do schválení detailního rozsahu neodstraňují;
detailní rozsah, migrace preferencí a testování se schválí samostatně.

## RH-071 – System Tray Integration

**Vydáno a uzavřeno 14. 12. 2026** včetně ST-00. Shell 0.11.0, Pathfinder 1.16.1, Core 0.6.0 a Integration 2.1.0. [Závěrečný report a omezení](SYSTEM_TRAY_RH071.md).

- ST-00 sjednotil rozměry aktivních a připravovaných karet na Domů.
- ST-A přidal společnou ikonu RadimNexusu. Dvojklik obnoví okno, nabídka zpřístupňuje také přehled úloh, Nastavení a skutečné ukončení. Pathfinder si zachovává aktivaci a zkratku.
- ST-B přidal do Nastavení → Obecné volitelné skrývání při minimalizaci a zavření, skrytý start a místní spuštění po přihlášení. Skrytí zachovává záložky, úlohy, ukládání a automatické zálohy.
- ST-C pokrývá cílené předvydávací ověření. Nová oznámení (RH-012), rozšíření přehledu úloh (RH-011) a sledované složky (RH-041) zůstávají mimo tento rozsah.

## RH-041 – Sledované složky (rozšíření 7. 12. 2026)

Původní požadavek „Sledované složky za běhu aplikace“ se rozšiřuje o první konkrétní využití v Prismu: automatické zpracování nových souborů bez ručního importu do otevřeného modulu. **Stav: plán, neimplementováno.**

1. Uživatel definuje sledovanou vstupní složku, přiřadí jí existující konverzní profil Prismu a výstupní složku.
2. RadimNexus zjistí nový podporovaný soubor, ověří dokončení zápisu nebo kopírování a zařadí ho ke zpracování.
3. Konverze proběhne podle profilu; výsledek se zapíše do historie (RH-039), chyby do odpovídajícího informačního systému (RH-012, InfoCenter RH-069).

Požadavky: více sledovaných složek, samostatné profily a výstupy, zapnutí a vypnutí pravidel, ochrana proti duplicitnímu zpracování, soubory s probíhajícím zápisem, nedostupné cesty, ochrana proti smyčce vstup–výstup, zpracování přes TaskService (RH-011), přehled výsledků a chyb, bezpečné ukončení, provoz bez otevřené záložky Prismu. Prověřit životní cyklus automatizační služby nezávislý na vizuální instanci modulu. Navazuje na RH-071, RH-011, RH-012, RH-039, RH-040 a InfoCenter; zařazeno do etapy 8 (W). Konverzi bez otevřené záložky připravuje orchestrace Prismu z IC-B (B2); kolizní politika automatizace podle Q1: výchozí přečíslování, volitelně přeskočení, přepis jen po explicitním povolení, žádné dialogy. Poznatky IC-D (8. 12. 2026): profil s grafikou potřebuje před každou konverzí vyřešit podklady z knihovny (`ResolveAssetsAsync`, kontrola integrity kopie a limitu 32 Mpx dekódovaných podkladů na konverzi); automatizace musí omezit souhrnnou paměť souběžně běžících pravidel a dávek a uvolňovat snapshot podkladů po dokončení každé dávky (bez neomezené cache); chybějící nebo poškozený podklad i nesplněná cílová velikost (politika Fail) se musí projevit jako chyba pravidla v přehledu výsledků, ne tiše. **Podmínka z IC-F (9. 12. 2026, měřeno):** souhrnná paměť souběžných programových dávek s grafikou nemá strop – každá dávka drží vlastní snímek podkladů (dva podklady 32 Mpx ≈ 122 MiB spravované paměti), 4 souběžné dávky dosáhly špičky 724 MiB privátní / 494 MiB spravované paměti; nativní paměť omezuje globální admission enginu (2 operace). Před zahájením RH-041 zavést souhrnný paměťový limit snímků nebo řízení souběhu dávek s grafikou (fronta); pracovní plocha Prismu dnes spouští jen jednu dávku ([PRISM_IC_F.md](PRISM_IC_F.md) kap. 3).

## RH-078 – Harvester

**Vydáno 0.4.0 (2. 1. 2027)** – výběr fotek v galerii před uložením ([plán a vydání](HARVESTER_0_4_0_PLAN.md)). Navazuje na **0.3.0 (2. 1. 2027)** – malé domácí spotřebiče ([plán a vydání](HARVESTER_0_3_0_PLAN.md)), s `RadimHub.ImageProcessing` 0.5.1 –, **0.2.1 (31. 12. 2026)** – vlastní prohlížeč na pozadí (WebView2) s dočasným profilem pro weby odmítající běžný dotaz nebo vykreslované skriptem ([plán a vydání](HARVESTER_0_2_1_PLAN.md)) –, [0.2.0](HARVESTER_0_2_0_PLAN.md) (platformy e-shopů a zbytek velké bílé) a [0.1.0](HARVESTER_0_1_0_PLAN.md) vydané téhož dne jako samostatný modul po malých verzích. Další verze: černá technika se posouvá na 0.5.0 a vyžaduje samostatný souhlas.

**Nápad z kontroly 0.4.0 (2. 1. 2027)**, neschválený, bez termínu: nabídka pravého tlačítka u fotky a nabídka Nastavení jsou v tmavém motivu bílé, měly by převzít barvy motivu.

Následující odstavec popisuje původní velký plán, který malé verze nahradily.

Schválený plán 10. 12. 2026 zahrnuje specializovaný sběr produktových podkladů z FileDownloadu, přímé Ctrl+V z Excelu, INPUT.xlsx, produktové galerie, cloud/DAM, EPREL, konverzi a pojmenování SORT. [Implementační plán HV-00 až HV-11](HARVESTER_ROADMAP.md). Implementace nezahájena. Priorita Harvesteru je neurčena. HV-00A–J a HV-00T byly dokončeny na pracovní větvi feature/harvester. [Migration Kit](../migration/harvester/README.md) je založen na FileDownload f23e2f1 a commitu kitu 1866f30. [Nativní architektura HV-01](HARVESTER_ARCHITECTURE.md) a [rozhodnutí HV-D01–24](HARVESTER_DECISIONS.md) jsou schválené a návrhová etapa HV-01 je uzavřená. Zahájení HV-02 vyžaduje samostatný souhlas.

## CAL-EVT – Calendar: modernizace událostí (16. 12. 2026)

**Vydáno 17. 12. 2026** v rozsahu 01–03, R01, R02 a 06. [Výsledky, kompatibilita a omezení](CALENDAR_CAL_EVT.md).

**Požadované chování:** časová událost s konkrétním začátkem a koncem (nebo délkou), celodenní událost, vícedenní celodenní i časová událost přes půlnoc. Jeden editor, výběr počátku a konce, přímá délka a běžné předvolby (15/30/60/90/120 minut); při posunu začátku zachovat délku, validovat rozsah. Celodenní položky bez časových polí v samostatném pásu nad osou. Vícedenní událost je jeden záznam, zobrazovaný ve všech dotčených dnech; datum konce celodenní události je v UI včetně posledního dne. Starší poznámky bez času nezaměňovat automaticky za celodenní události.

**CAL-EVT-R01 a R02** oddělily navigaci a editaci. Levý panel nabízí přehled, výběr dne a kopírování týdne. Jednotlivé položky se vytvářejí, upravují a mažou v pravém panelu dne. Editor přepíná mezi událostí, celodenní událostí a poznámkou.

| Návrh bloku | Obsah |
|---|---|
| CAL-EVT-01 | Audit současných možností a modelu, doplnit jen chybějící typy a kompatibilní migraci, zachovat identitu záznamů a starší data. |
| CAL-EVT-02 | Jednotný editor, začátek/konec/délka, celodenní režim, CAL-EVT-R01. |
| CAL-EVT-03 | Zobrazení celodenních a vícedenních událostí v detailu dne a přehledu týdne, korektní ořez časových bloků na hranici dne a překryvy. |
| CAL-EVT-04 | Návrh rozšíření: výběr rozsahu tažením, přesun a změna délky tažením, zachovat přesné časy a alternativu editoru. |
| CAL-EVT-05 | Volitelné rozšíření: opakování denní/týdenní/měsíční/roční a výjimky, rozsah samostatně schválit. |
| CAL-EVT-06 | Ověřit dopady na hledání, kopii týdne, InfoCenter, Domů, Memoir a Backup V2 včetně kompatibility obnovy; upravovat jen dotčené cesty. |

Místo konání a barva zůstávají návrhy. Editor zachovává podrobnosti. Cloudová synchronizace, pozvánky a nové služby jsou mimo rozsah.

## Kandidáti, Nice to Have a zamítnuté návrhy

Mastermind: XLSX/CSV výměna dat je Nice to Have; rozšířené diagramové rodiny a vlastní datová pole jsou kandidáti, kompatibilita .xmind je odložena. Viz [specifikace](MASTERMIND_RH065.md). Calendar RH-077: opakování a drag/drop jsou kandidáti CAL-EVT; externí synchronizace zůstává mimo jeho navržený rozsah. Kandidáti Prismu K-01, K-02, K-08 až K-10 zůstávají v backlogu bez implementace.

**Nápady k aplikaci (26. 12. 2026)**, neschválené, Radim se k nim zatím nevyjádřil: automatické sestavení a testy na Windows přes GitHub; balíček k produktu (Synapse, Prism, Scribe a Singularity v jednom kroku); občasná zkouška obnovy poslední zálohy nanečisto; oznámení Windows před událostí Calendaru.

**Nápady a nálezy z Heritage 1.8.0 (30. 12. 2026)**, neschválené, bez termínu:

- Společný `FluentSlider` neohlásí změnu hodnoty klávesou, jen myší. Heritage to u velikosti karet obchází sám, ostatní moduly ne.
- Vyhledávací pole Heritage nemá při měřítku Windows 150 % po prvním otevření rámeček, objeví se po přepnutí stránky.
- Při vysokém kontrastu je text vyhledávacího pole slabý a pozadí okna zůstává světlé.
- Stěna obrazů jako další vzhled katalogu Heritage.

**Kandidáti k budoucí diskusi** (rozsah nedohodnut, bez závazných etap a bez odvozené funkcionality): Keyboard Shortcuts Manager; Multi-Monitor Workspace.

**Zamítnuto, mimo aktivní plán:** Quick Actions bez jednoznačného praktického využití; obecný systém uživatelských widgetů; Personal Dashboard s libovolnými widgety (nahrazen InfoCenter RH-069); oblíbené a naposledy používané moduly; ukládání a obnova celých pracovních relací (Workspace Sessions, nahrazeno RH-071); marketingové hero sekce; mobilní launcherový design; fiktivní provozní statistiky; povinné dekorativní animace.

## Technický dluh a kvalifikace

**Automatické zálohy – nové moduly v plánu Kompletní (nápad 31. 12. 2026).** Uložený automatický plán má pevný seznam modulů, takže nový modul se nezálohuje, dokud se plán znovu neuloží, a to ani v rozsahu Kompletní. Návrh pro některou z dalších verzí Shellu: plán Kompletní nové moduly přidá sám, případně na chybějící modul upozorní. Neschváleno.

**Heritage – odpojený kód katalogové zálohy (review 26. 12. 2026).** Od 1.5.0 Heritage katalogovou zálohu nevyvolává, zůstala po ní vlastnost `ArchivistModule.ArchiveCatalogs`, její předání do `ArchivistWorkspace` a `ICatalogBackupBridge.CreateCatalogArchiveAsync` s implementací ve `V2Live.Heritage.cs`. Metodu volají jen testy `Heritage13Tests.cs`. Odstranění znamená upravit i tyto testy a `Heritage15Tests.cs`, který odpojení hlídá; `V2Live.ArchiveCatalogsAsync` používá i test `ArchivistMediaRoundTrip.cs`. Bez dopadu na uživatele, provést jen po schválení.

**Textové pole ve vysokém kontrastu (Controls, nález z kontroly Singularity 1.1.0, 26. 12. 2026).** Ve vysokém kontrastu Windows je text ve sdíleném `FluentTextBox` nalepený k hornímu okraji. Jen vzhled, bez termínu; oprava patří do Controls a týká se všech modulů, které pole používají.

**Katalog ikon – drobnosti v Controls 0.7.0 (review 26. 12. 2026).** V dnešních 151 ikonách žádná nenastává, jde o pojistky pro další kresby a konzumenty:

- vyplněný neuzavřený tvar menší než 0,05 jednotky se považuje za tečku a nevykreslí se (`CatalogIconRenderer.cs`),
- `Draw` nekontroluje zápornou nebo nečíselnou tloušťku tahu ani nekonečný obdélník,
- převod path data neumí exponent v čísle (`1e-3`) ani příkaz `T`; skončí chybou `FormatException`,
- `Layers` je uvnitř obyčejné pole, takže ho lze přetypovat a přepsat,
- test bere neznámý název tónu jako `paper` a srovnání GDI+ se Skia běží jen ve světlém stylu.

**Pomocné projekty – otevřené položky z [ST-C](SYSTEM_TRAY_RH071.md), 14. 12. 2026.** Oba problémy existovaly již na `main` před RH-071. Neovlivňují publikaci Shellu.

- **NU1004** – `tests/RadimHub.ImageBatch.Tests` má neaktuální `packages.lock.json` pro závislosti Backup. Obnova v uzamčeném režimu selhává. S dočasným lock souborem se projekt sestavil. Při samostatné opravě zkontrolovat změny závislostí a ověřit uzamčenou obnovu.
- **CS1061** – historický `prototypes/BackupV2.Compatibility` mimo řešení nemá přístup k interním metodám V1 `BackupEngine.ExportManualAsync`, `Validate` a `ValidateFile`. Sestavení končí šesti chybami. Před případnou úpravou rozhodnout o dalším využití prototypu.

**Pravděpodobně vyřešeno, neověřeno spuštěním** (26. 12. 2026: test v `ModuleDesignTests.cs` už hledá verzi ve stavové liště a v `AccessibleName` záhlaví, ne ve viditelném štítku). Původní záznam z review IC-C5, 8. 12. 2026: UI test `RadimHub.Tests --module-design` hlásí „UI: sidebar … Workspace header version is stale“. Test kontroluje hlavičku pracovní plochy Rozcestníku (Pathfinder) a Shellu; selhání se objevilo při kvalifikaci IC-C C3, jejíž diff mění jen modul Prism a jeho testy. Příčina (zastaralé očekávání testu, nebo skutečná chyba zobrazení verze) není prověřena. Pathfinder ani Shell se v Prismu neměnily; prověřit v ADX-01 při auditu Shellu a hlaviček. **Ověřeno 9. 12. 2026 (IC-RELEASE):** selhává stejně na čistém `main` `d39577b` (stejný řádek a text), tedy existující nedostatek nesouvisející s Prismem. Pravděpodobně zastaralé očekávání testu: test hledá viditelný štítek `v{verze}` v záhlaví, které verzi od RN-06 nezobrazuje (verze aktivního modulu je ve stavové liště; test RN-06 to ověřuje a prochází); `AccessibleName` záhlaví verzi dál obsahuje. Neopraveno, zůstává k prověření v ADX-01.

**Opraveno 25. 12. 2026 v [PLAT FINAL-C](PLATFORM_MODERNIZATION.md) (`PLAT-F06`), viditelná okenní část testu po opravě NOT RUN.** Test RN-03.1 závislý na velikosti monitoru, původní záznam z 9. 12. 2026 (IC-RELEASE): „RN-03.1 home grows with the area at 100–200 %“ selhal v IC-F na počítači se dvěma monitory 1920 × 1080 („Grid leaves the area unused at Dark 4 100 % 2544×1271“). Na druhém počítači (jeden monitor 2560 × 1440, 96 DPI) prochází na čistém `main` i na pracovní větvi; kód Shellu i testu je v obou větvích shodný. Test vynechává jen velikosti nad pevnou mez 2560 × 1440 místo skutečné pracovní plochy, takže na menším monitoru Windows okno zmenší a kontrola selže. Nejde o regresi Prismu; upravit test (mez podle skutečné pracovní plochy) při ADX-01.

**Vyřešeno 18. 12. 2026 v [PRISM-PC](PRISM_PERFORMANCE_CAPACITY.md) (Prism 0.10.0).** PF-01 – synchronní otevření záložky Prismu, původní záznam z IC-F, 9. 12. 2026: otevření záložky blokuje vlákno UI 1,3–2,7 s (Release, záložka s 200 položkami: medián 1,75 s, max. 2,8 s, z toho synchronní `OpenModule` 1,6 s). Příčina: konstrukce `ConverterSettingsPanel` (~1,3–2 s; 326 ovládacích prvků všech editorů kroků, ~30 `FluentComboBox` si vytváří okenní handle již v konstruktoru); zbytek pracovní plochy ~150 ms, obnova seznamu 5 000 položek do 0,1 s. Funkčně bez vady, nejde o regresi z dřív měřeného stavu. Řešení: líná inicializace editorů kroků a odložené vytváření ovládacích prvků a handle. Technický dluh Prismu, kandidát pro ADX nebo samostatný blok; bez RH-ID (nepřekrývá se s RH-072, který řeší vzhled Shellu).

- XML H3: RC kvalifikace, čisté Windows, licence/distribuce. Katalog má dnes schéma v15, převod ze starších je jednosměrný s ochrannou kopií.
- ImageProcessing a Prism: produkční SMB/NAS není kvalifikováno (C4d); engine síťové dávkové čtení odmítá (IC-F S6 ověřilo odmítnutí na loopback UNC). Skutečný vzdálený server SMB/NAS neověřen; neobcházet ochrany, kvalifikovat na reálném cílovém prostředí. Distribuční/licenční podmínky nativních knihoven zůstávají relevantní.
- Prism – zdokumentovaná funkční omezení IC-E a IC-F ([PRISM_IC_E.md](PRISM_IC_E.md) kap. 5.4, [PRISM_IC_F.md](PRISM_IC_F.md) kap. 12): mimo jiné náhled nad 4 Mpx zmenšený (1:1 není pixelově přesné), přejmenování bez návratu Undo a bez symbolických odkazů, import nejvýše 200 adres najednou, stažené soubory bez evidence SHA-256 zůstávají v `downloads\`, cílová velikost u WebP/AVIF nemusí najít nejvyšší kvalitu, grafika bez textu, fontů a rotace (IC-D), ~2 handle na zdroj během dávky; fyzický přechod DPI mezi monitory neověřen.
- Známé regrese: pixelový baseline artworku Image Converteru a kontrast karty Rozcestníku ve světlém hover stavu; stav ověřit při relevantní etapě.
- Calendar: reálné vyšší DPI 125–200 % (ověří uživatel). UI testy závislé na fokusu okna jsou nestabilní při současné práci na počítači.
- ImageDownloading: explicitní verze a changelog při prvním schváleném vydání (FileNaming má explicitní verzi 1.1.0 od vydání Prismu 9. 12. 2026).
- Portable Windows x64, bez administrátorských práv; framework-dependent distribuce vyžaduje příslušný runtime. Zachovat licenční doprovod a izolovaný worker.
- Volitelná self-contained distribuce (porovnání v IC-F kap. 10: 501 souborů, 166 MiB proti 235 souborům, 76 MiB): zvážit jako druhý balíček pro počítače bez runtime; vyžaduje runtime packy v lock souborech a ověření spuštění v izolované datové složce. Strategie se bez schválení nemění.

## Orientační zbývající náročnost

*Odhady z první poloviny prosince 2026. Pathfinder, Shell, Settings/Profiles/Backup, Prism, Archive Lite, Mastermind, ADX a System Tray jsou od té doby vydané.*

Orientační náročnost v bodech z deseti. Rozcestník 4, cílený Shell 2,5, společné služby 3,5, Settings/Profiles/Backup 6–7, Image Converter 6,5 (modernizace IC-A až IC-F dokončena 9. 12. 2026; zbývající backlog RH-027, PF-01 a kandidáti K bez nového odhadu), první verze PDF 4–5, Archive Lite 4, formát RHA 8–9, AddressBook 6, Mastermind první vydání 6 (revidovaný rozsah 13. 12. 2026) a rebranding RadimNexus 2–3 (hotovo). ADX (RH-072) po redukci orientačně 4/10; System Tray Integration (RH-071) odhadne první blok RH-071.

## Praktické testování – Nastavení a Domů (14. 12. 2026)

Po dokončení modernizace Pathfinderu následuje několik dní praktického používání a kontroly modulů, domovských rozložení a Nastavení. Synapse má vlastní průchod od napojení feedu přes mapování a indexaci až po vyhledávání, produktovou kartu, aktualizace a export; vycházet z již vydaných úprav workflow. Níže jsou poznatky, nikoli schválení zahájení implementace. Identifikátory SET slouží k evidenci praktických nálezů.

*Sloupec Stav zachycuje 14. 12. 2026. SET-01 až SET-12 a RH-080 jsou vydané 16. 12. 2026, viz záznam pod tabulkou.*

| ID | Poznatek a návrh | Stav |
| --- | --- | --- |
| SET-01 | Ergonomie nastavovacích formulářů: tematicky seskupit související volby (např. karty modulů, pracovní přehled, hodiny a datum), popisky vlevo a jednotně zarovnané ovládací prvky vpravo. Šířka odpovídá účelu a obsahu, běžné seznamy orientačně 250–350 logických px; rozumná maximální šířka formuláře, responzivní rozložení a při dostatku místa možnost dvou sloupců tematických sekcí. Binární volby Ano/Ne řešit přepínači, průhlednost artworku posuvníkem s procentuální hodnotou. Platí pro celé Nastavení i nastavovací panely modulů ([designový standard](MODULE_DESIGN_GUIDELINES.md#6-umístění-a-rozložení)). Obecné: zachovat všechny čtyři stávající volby a jejich chování; modernizovat pouze vzhled pomocí jemných rámečků tematických sekcí, ikon u nadpisů, jednotných přepínačů a tlumenějších, dobře čitelných vysvětlujících textů. Zachovat informaci o skutečném ukončení přes tray a místní povaze autostartu. Stejný vizuální jazyk použít napříč Nastavením. Pro celé Nastavení platí méně textu na ploše: krátké kontextové tooltipy, viditelné infoboxy pro důležitá upozornění a rozbalovací podrobnosti pro technické informace. | Schválený designový požadavek (14. 12. 2026), bez implementace |
| SET-02 | Dashboard Workspace a Editorial Workspace jsou kompozičně příliš podobné; Editorial se liší hlavně pozadím sidebaru a okraji. Radim zvolil variantu A: přepracovat Editorial jako skutečně minimalistickou typografickou kompozici s textovou navigací místo klasického sidebaru s kartami, jemným členěním kategorií a odlišným pracovním přehledem. Dashboard ponechat. Zachovat hodiny, InfoCenter a poznámky Memoiru. | Směr redesignu schválen, konkrétní návrh a implementace čekají |
| SET-03 | Redesign Application Dock: skutečný kompaktní horizontální launcher vycentrovaný při spodním okraji, malé ikony/artworky přibližně 32–48 logických px s názvy pod nimi, jemné zvýraznění při najetí, případné oddělovače kategorií a vizuálně utlumené neaktivní připravované moduly. Samostatný horizontální posuv při nedostatku místa; hodiny oddělené od docku. Hlavní plochu využít pro informační centrum a připnuté poznámky Memoir, zachovat stávající funkce Domů a oba motivy. Nevytvářet další mřížku velkých karet; Classic Grid a Dashboard Workspace tím neměnit. | Schválený vizuální návrh (14. 12. 2026), bez implementace |
| SET-04 | Odstranit centrální záložku Profily z Nastavení. Správa pracovních profilů patří přímo do příslušných modulů, kde uživatel vidí a nastavuje skutečný pracovní postup (např. v Prismu formát, kvalitu, rozměry, grafické úpravy, pojmenování a výstup konverze). Zachovat vytváření, úpravu, duplikaci, odstranění, import/export a relevantní výchozí či poslední aktivní volby. Před odstraněním centrálního UI ověřit, že žádná potřebná funkce nezůstane dostupná jen tam, a případné chybějící funkce zpřístupnit přímo v modulu. Zachovat sdílenou profilovou knihovnu, existující data a integraci Backup V2; žádná duplicita úložišť ani změna formátu bez samostatného schválení. | Schválený směr (14. 12. 2026), bez implementace |
| SET-05 / SET-06 | Sjednotit Zálohování, Úložiště a Diagnostiku do jedné sekce **Zálohování a údržba** se čtyřmi kartami: Ruční záloha, Automatické zálohy, Obnova, Diagnostika a úložiště. Zachovat stávající funkce Backup V2. Diagnostika a úložiště zpřístupní stav aplikace, dobu běhu, paměť, běžící úlohy a načtené moduly, velikosti dat a záloh V2, ochranné body návratu a migrační kopie, umístění interních dat a bezpečné pokyny k ručnímu úklidu. Zobrazit dostupné chyby a upozornění ze stávající infrastruktury; nabídnout aktualizaci údajů, otevření datové složky a kopírování diagnostiky bez citlivých údajů. Nevytvářet složitý monitorovací systém ani automatické mazání, zachovat ochrany a data. Po SET-04 a SET-05/06 zůstanou hlavní sekce Vzhled, Obecné, Zálohování a údržba, O aplikaci. | Schválený sjednocený směr (14. 12. 2026), bez implementace |
| SET-07 | Ruční záloha: zachovat výchozí složku AppData a nabídnout alternativní vlastní místní složku (jiný disk či USB), výběr složky a zapamatování poslední vlastní cesty. Nejde o povinnou druhou kopii; síťové cíle zatím mimo rozsah. Zachovat automatické názvy bez přepsání existujících záloh, jedno tlačítko Vytvořit zálohu, automatické ověření integrity a stávající ochrany; po úspěchu nabídnout otevření cílové složky. Přepracovat vzhled dle SET-01: kompaktní tematické sekce Co zálohovat, Kam uložit a Výsledek, přiměřeně široké prvky a jasná hlavní akce. Omezit dlouhé texty: krátké dovysvětlení do tooltipů, důležité informace k rozhodnutí do viditelných infoboxů, technické detaily do rozbalovacích Podrobností. Viditelně zachovat upozornění na omezenou ochranu při uložení na stejném disku, nešifrovaný archiv při výběru Synapse a další nezbytné informace; neukrývat bezpečnostní upozornění pouze do tooltipů. | Schválený směr (14. 12. 2026), bez implementace |
| SET-08 | Zjednodušit Automatické zálohy podle SET-01 a SET-07. Uživatelský formulář má přepínač zapnutí/vypnutí, výběr podporovaných komponent, běžné intervaly (hodina, 12 hodin, den, 3 dny, týden) a vlastní interval, počet záloh a prostorový limit ve srozumitelných jednotkách s přesným převodem na stávající limity. Jedna hlavní akce Uložit nastavení; načtení evidence, validace, revize a bezpečná aktivace plánu automaticky v pozadí. Skutečně nezbytné konflikty či rozhodnutí zobrazit kontextově, nikoli trvale jako technický výběr akcí. Zobrazit skutečný stav, poslední a příští zálohu, důvod pozastavení a dostupnou nápravu. Technické detaily, opakování a výjimky (včetně Calendaru) do pokročilých možností, krátké vysvětlivky do tooltipů, důležitá upozornění do viditelných infoboxů. Zachovat výchozí vypnutý plán, stávající ochrany, přesné limity, integritu a zastavení při dosažení stropu; žádné automatické mazání starších záloh ani obcházení ochranných rozhodnutí. Zahrnutí Synapse a vlastní cílová složka jsou žádoucí rozšíření k prověření stávajícího enginu, nikoli povolení obejít jeho omezení; konkrétní bezpečný rozsah schválit před implementací. | Schválený směr (14. 12. 2026), bez implementace |
| SET-09 | Zjednodušit Obnovu V2 podle SET-01 a SET-07. Nabídnout výchozí složku AppData nebo vlastní místní složku se zálohami, výběr složky a zapamatování poslední použité složky; zachovat možnost otevřít jednotlivý archiv. Automaticky vyhledat soubory .rhbackup a naplnit kompaktní rozbalovací seznam seřazený od nejnovějšího podle createdUtc z manifestu (zobrazit místní čas a typ zálohy). Při sestavení seznamu číst pouze omezená metadata existujícím bezpečným mechanismem nebo jeho úzkým rozšířením, mimo UI vlákno; neověřené údaje nepovažovat za důkaz integrity a neplatné či nepodporované archivy srozumitelně označit nebo odmítnout. Po výběru automaticky načíst a plně ověřit vybraný archiv včetně stávající ochranné kopie externího souboru; bez samostatných tlačítek Načíst zálohu a Ověřit archiv. Zobrazit datum a čas vytvoření, typ, rozsah, velikost souboru, verzi formátu a skutečně zahrnuté komponenty; k obnově nabídnout jen ověřené dostupné komponenty. Sloučení a nahrazení jako dvě srozumitelné volby, výchozí sloučení; zachovat náhled dopadu, řešení konfliktů, výslovné závěrečné potvrzení, ochranné body návratu a řízený restart. Technické detaily do tooltipů a Podrobností, důležitá upozornění na nahrazení dat a omezení integrity viditelně. Bez změny formátu V2, bez automatického mazání nebo oslabení ochrany; síťové cíle zatím mimo rozsah. | Schválený směr (14. 12. 2026), bez implementace |
| SET-10 | Modernizovat sekci O aplikaci dle SET-01: skutečné logo RadimNexusu, výrazná verze aplikace a reprezentativní záhlaví. Nainstalované moduly zobrazit jako větší vizuální karty s vlastním artworkem, názvem, stručným popisem a verzí. Systémové komponenty (např. Shell, Core, Contracts, Controls, Backup, Integration, XmlWorker a údaj Module API) rovněž jako samostatné kompaktní vizuální karty s ikonou, názvem, skutečnou verzí či číslem API a stručnou rolí; adaptivní mřížka 2–3 sloupců, nikoli prostý textový výpis. Seznam a verze odvozovat ze skutečně dostupných komponent a existujících metadat, ne z pevně zapsaných čísel. Nabídnout historii změn z existujících changelogů, zachovat oba motivy, čitelnost, responzivitu a samostatný svislý posuv obsahu. Bez nového aktualizačního systému či složité infrastruktury. | Schválený vizuální návrh (14. 12. 2026), bez implementace |
| SET-11 | Historie vydání (changelog) jako samostatná karta uvnitř sekce O aplikaci vedle přehledu aplikace. Chronologický přehled od nejnovějšího vydání, filtr podle modulu nebo systémové komponenty, datum vydání a číslo verze, rozlišení nových funkcí, vylepšení a oprav; srozumitelné české uživatelské popisy. Využít existující changelogy přibalené k aplikaci při sestavení jako jediný zdroj, bez duplicitní ručně udržované historie, nové databáze, připojování ke GitHubu nebo aktualizační služby. Nevymýšlet chybějící data ani vydání, nezaměňovat připravované změny za vydané. Vizuálně navázat na SET-10 a SET-01, oba motivy, kompaktní filtr a samostatný svislý posuv obsahu. | Schválený návrh (14. 12. 2026), bez implementace |
| SET-12 | Modernizovat levou navigaci Nastavení: čtyři sekce Vzhled, Obecné, Zálohování a údržba, O aplikaci dle SET-04–06. Nahradit klasická vystouplá tlačítka plochým postranním menu s tematickými ikonami a názvy zarovnanými doleva, jemným podbarvením aktivní položky a barevnou svislou linkou, nenápadným hover efektem. Orientační šířka 220–250 logických px, přizpůsobení dostupnému prostoru, oba motivy, zachovat klávesnicovou navigaci a čitelný stav výběru. Samostatný svislý posuv při nedostatku prostoru dle RH-080. Styl využít jako vzor pro další navigační panely, nikoli plošný redesign všech modulů v této etapě. | Schválený vizuální návrh (14. 12. 2026), bez implementace |

**Realizace 15. 12. 2026:** SET-01 až SET-12 a RH-080 schváleny k realizaci v blocích SET-A až SET-F ([zadání a stav](SETTINGS_MODERNIZATION.md)). Všechny bloky jsou implementované na `feature/settings-modernization`; kandidát čeká na schválení, bez vydání a změny verzí. Rozšíření automatických záloh (SET-08: Synapse, vlastní cílová složka) jsou jen navržena.

**Vydání 16. 12. 2026:** SET-A až SET-F a SET-R01 až SET-R17 schválil Radim po praktickém ověření a jsou sloučené do `main`. SET-RELEASE navíc povolil místní výměnné médium NTFS jako cíl ruční zálohy a zdroj obnovy (bez fyzického ověření USB) a zúžil test severní jehly na gradient motivu. Verze: Shell 0.12.0, Controls 0.6.0, Backup 2.1.0, Prism 0.9.0 a kosmetické PATCH Pathfinder 1.17.1, Synapse 0.7.1, Calendar 0.6.2, Memoir 0.1.1. Synapse v automatických zálohách a vlastní cíl automatických záloh zůstávají neimplementované návrhy. [Zadání, výsledky a omezení](SETTINGS_MODERNIZATION.md)

Související RH-080 (nezávisle posuvné sidebary) již má vlastní záznam a designový standard. Classic Grid a Dashboard Workspace zůstaly beze změny.

## Historie dokončených etap a původní vývojový plán

Následující původní záznam je zachován pro kontext; jeho starší verze a pořadí nenahrazují aktuální backlog výše.


0. Základ Shellu, explicitní moduly, domovská navigace, motivy, oddělené nastavení,
   evidencia úloh, dva placeholdery a automatické testy.
1. Samostatně navrhnout integraci Rozcestníku: vlastnictví dat, import se souhlasem,
   zachování stávajícího UI a bezpečnostních ochran. Zdroj 1.8.0 zůstává samostatný.
2. Navrhnout Image Converter: vstupní/výstupní formáty, validační pravidla, frontu
   a teprve potom vybrat knihovny. Etapa 0 obrázky nezpracovává.
3. Doplnit přehled úloh s ovládáním jednotlivých operací, oznámení, dostupnost,
   finální ikonu, více DPI a ruční ověření více monitorů.
4. Připravit Windows distribuci (dotnet publish / případně MSIX), podpis a instalátor.
   Monorepo se zpočátku vydává jako celek s manifestem verzí komponent.
5. Samostatné aktualizace DLL nebo dynamické pluginy až po návrhu kompatibility,
   podpisů, obnovy po chybě a bezpečného rollbacku. Zatím se nepoužívají.

Bez automatického zakládání vzdáleného repozitáře, bez push a bez zásahu do původního projektu.

Etapa 1 nyní integruje Rozcestník se schématem 4, beze změn původního repozitáře.
Migrace starších schémat a protokol sdílení napříč Windows relacemi zůstávají
samostatně schvalovanou prací; viz ROZCESTNIK_INTEGRATION.md.

Image Converter 0.2.0 se realizuje podle [fázového plánu](IMAGE_CONVERTER_PLAN.md).
A–D dodaly engine, dávky přes TaskService a pracovní rozhraní D3b. E1a
uzavřela výchozí CSV guard a E1b ověřila relink libheif. E2 předává lokální
win-x64 kandidát pro [nezávislé review](IMAGE_CONVERTER_PHASE_E2.md).
Před verzí 0.2.0 zbývá schválení konkrétní distribuce a předání source kitu.

XML Feed Explorer prošel etapami 0–E (engine, zdroje, mapování, index,
aktualizace), F1–F6 (uživatelské rozhraní), G (analytika, export, správce
obrázků) a H1–H3. Verze 0.4.0 s katalogem v12 je začleněná do `main`
(merge `7dc726c`, 2. 12. 2026). Zbývá plná kvalifikace Release Candidate
podle etapy H plánu: audit distribuce a licencí, kvalifikace na čistých
Windows a schválené vydání.
[Fázový plán](XML_FEED_EXPLORER_PLAN.md) · [Předání H3](XML_FEED_EXPLORER_PHASE_H3.md)

Verze 0.5.0 zjednodušuje pracovní postupy a přidává měření délek hodnot a
politiku při překročení limitu. Společné ověřovací sestavení má schválené verze
XML Feed Explorer 0.5.0, XmlWorker 0.4.0 a Shell 0.4.0. Katalog se při prvním
otevření migruje z v12 na v14. Etapa je sloučená do `main` (merge `f9c242e`,
3. 12. 2026). Uživatel sestavení vyzkoušel a potvrdil, že vše funguje. Zbývá
ověření při vyšším DPI a evidovaná selhání širší regrese. [Stav předání](XML_FEED_EXPLORER_WORKFLOW_REFINEMENT.md)

Modul Kalendář 0.1.0 (týdenní poznámky místo papírového kalendáře) je hotový
a se Shellem 0.4.0 začleněný do `main` (merge `ea5a121`, 2. 12. 2026).
Vydání 0.1.0 bylo schváleno 3. 12. 2026. Zbývá ověření při škálování
125–200 % ve skutečném okně. Vylepšení 0.2.0 (etapa K-A, RH-054 až RH-058) jsou hotová
a sloučená do `main` (3. 12. 2026). Jsou ve společném sestavení s XML Feed
Explorerem 0.5.0 v `artifacts/current`.
[Zadání a stav](KALENDAR.md) · [Etapa K-A](KALENDAR_KA.md)
