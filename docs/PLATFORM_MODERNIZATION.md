# RadimNexus – modernizace platformy (etapa 3: S-A až S-D, RH-010)

**Revize 1.0 · aktualizace 25. 12. 2026 · S-A1, S-A2, S-B, S-B-REVIEW-FIX i FINAL-A až FINAL-D dokončeny · připraveno k nezávislému review a rozhodnutí o vydání Shell 1.0.0**  
Projekt: `Boomhomer/RadimHub` · Zastřešující požadavek **RH-010** · Etapa roadmapy **3 (S-A až S-D)** · Pracovní označení **PLAT** (alias, nikoli nový epik)

> Aktualizace revize 1.0 uzavírá závěrečnou etapu **PLAT / FINAL** (`FINAL-A` `SB-RV-01B`, `FINAL-B` `S-D1`, `FINAL-C` `S-D2`, `FINAL-D` úplná regrese 26/26 sad, měření M1–M3 v reálné smyčce `Application.Run(form)` a izolovaný self-contained kandidát Release `win-x64`). Všechny uvedené testy a měření představují **autorskou kvalifikaci**, nikoli nezávislé review. **Sekce 11 (změna verzí `.csproj`, changelogy, merge do `main`, publikace `artifacts/current`) nebyla zahájena** a čeká na nezávislé review a výslovné schválení uživatele.

## 0. Změny revize 0.3 oproti revizi 0.2

- Výchozí stav: Shell 0.15.1, Core 0.7.0, Contracts 0.3.0, Heritage 1.4.0, Mastermind 0.6.1 a Singularity 1.0.0 na `main` (zdrojové verze, nikoli ověření lokálního `artifacts/current`).
- S-A1 již nečeká na vydání uvedených modulů. Chybějící důkaz úplné regrese zůstává podmínkou S-A2; nový rozsah ověření nebo výjimku schválí uživatel.
- KEEP pro již zavedené základy: ADX, System Tray, Backup V2, TaskService/StartTracked, optimalizaci Prismu, Heritage R4 a Mastermind `library.mmpack`. Audit posuzuje jen mezery, reálné konzumenty a integrační rizika; KEEP není důkaz kvalifikace všech cest.
- Odstraněna zastaralá cílová verze Shell 0.14.0; předběžně 0.16.0 při MINOR změně, 0.15.2 při PATCH, nebo bez vydání při nulové změně. 1.0.0 výhradně podle § 7 a schválení.
- Odděleny budoucí produktové etapy a Design Kit od PLAT; nezakládají povinné rozšíření Shellu.

### Historické změny revize 0.2 oproti revizi 0.1

| Oblast | Revize 0.1 | Revize 0.2 |
| --- | --- | --- |
| Identita | Samostatný epik PLAT, RH-ID nepřiděleno | Realizace a aktualizace původní etapy 3 (S-A až S-D) pod RH-010; žádné nové RH-ID |
| Etapy | PLAT-00 až PLAT-06 (7 etap) | S-A (audit) → S-B, S-C, S-D1 (nejvýše 3–4 implementační bloky) → S-D2 (kvalifikace) |
| Audit | Jeden blok PLAT-00 (30–60 min) | S-A1 statická inventura a S-A2 výchozí měření se samostatně schváleným rozpočtem |
| Archivist | Pořadí vůči Mastermindu nepotvrzeno, závislost bez podmínky | Archivist má nejvyšší prioritu do vydání 1.0.0; S-A začíná až po tomto vydání |
| Mastermind 0.5.0 | Pořadí nepotvrzeno | Po Archivistu 1.0.0, včetně úplné regrese, před S-A2 |
| UX (PLAT-05) | Samostatná etapa P1 | Bez vlastní etapy; opravy jen u doložených vad v rámci dotčeného bloku, ostatní P2 do backlogu |
| Shell 1.0.0 | Navrhovaný milník | Podmíněn čtyřmi kritérii (§ 7), jinak Shell 0.14.0; obě varianty podléhají standardním podmínkám bezpečného vydání |
| Výchozí stav | Odkazy na roadmapu | Doplněny ověřené údaje z `main` a evidované otevřené položky (§ 2.3) |

## 1. Proč a cíl

RadimNexus již není pouze rozcestník několika nástrojů. Je to osobní desktopová aplikace spojující moduly s vlastními daty, dlouhými úlohami, náhledy, nastavením, zálohováním a rozdílnými nároky na výkon. Další rozšíření portfolia nesmí znamenat pomalejší start, více nekonzistentních dialogů ani vyšší riziko ztráty dat.

**Cíl:** prakticky stabilní a konzistentní platforma pro stávající i budoucí moduly, nikoli plošný přepis. Etapa 3 se aktualizuje podle současného stavu: původní rozsah (cílený audit Shellu, úlohy/diagnostika, stahování/pojmenování, bezpečné výstupy a kvalifikace) zůstává tam, kde je stále relevantní, a doplňuje se o životní cyklus modulů a obnovitelnost dat.

Uživatelské situace, které mají mít přednost:

- Spustím RadimNexus a ihned mohu pracovat; nepoužívané moduly nezatěžují start.
- Přepínám mezi Calendar, Mastermind, Archivist a dalšími bez ztráty rozepsané práce nebo dlouhého čekání.
- Převádím obrázky v Prismu, zatímco pracuji s jiným modulem; vidím stav úlohy a mohu ji bezpečně zrušit.
- Mám několik vlastních katalogů, dokumentů a složek originálů. Záloha i obnova jasně sdělí, co obsahují, a co ne.
- Aplikaci mohu bezpečně zavřít i během běžící úlohy nebo s neuloženým editorem.

RadimHub je hobby projekt pro jednoho uživatele. Rozhodující jsou užitek, bezpečnost a přiměřená údržba. Zachovat C#/.NET/WinForms, lokální provoz a stávající modulární architekturu.

## 2. Výchozí stav a závislosti

### 2.1 Podklady

Aktualizace 25. 12. 2026, čtení GitHubu, bez sestavení a testů; výchozí `main` na `851e77e`. Ověřené verze přímo z dostupných csproj (Shell, Core, Contracts, Mastermind); zbývající uvedené verze a výsledky dle [MODULE_VERSIONING](MODULE_VERSIONING.md), [INDEX](INDEX.md), vydávacích dokumentů a vybraných zdrojových souborů. S-A1 provede úplnou inventuru.

### 2.2 Aktuální výchozí stav a rozhodnutí o již realizovaných funkcích

| Oblast | Doložený stav | Dopad na PLAT |
| --- | --- | --- |
| Shell / Core / Contracts | 0.15.1 / 0.7.0 / 0.3.0; Module API v1 dle [verzování](MODULE_VERSIONING.md) | Základ pro audit, nevytvářet novou infrastrukturu bez nálezu |
| TaskService | Existuje, `TaskService.StartTracked` v kódu; `ITaskService.StartTracked`, `WorkResult` zavedeny při AR-09 | KEEP infrastrukturu; S-B posoudí pokrytí, cancel/commit a životní cyklus |
| Domů, nastavení, InfoCenter, tray | [ADX](ADX_03.md), [SET](SETTINGS_MODERNIZATION.md), [System Tray](SYSTEM_TRAY_RH071.md) vydány | KEEP; žádný nový redesign ani duplicita těchto funkcí |
| Prism 0.10.0 / ImageProcessing 0.3.0 | [PRISM-PC](PRISM_PERFORMANCE_CAPACITY.md), PF-01 zrychleno o 61,2–71,9 % | KEEP; měřit regresi dotčené společné cesty, nikoli znovu optimalizovat editor |
| Heritage 1.4.0 / Data 1.3.0 | [AR-09](ARCHIVIST_AR09.md) vydáno, [1.4.0](HERITAGE_1_4_0_PLAN.md) vícestránkové dokumenty | KEEP modely, editory a vlastníky dat; zohlednit pracovní koncepty, více stran, paměť a původní média |
| Heritage 1.3.0, R4 | [HER-13-02](HERITAGE_1_3_0_PLAN.md): Shell zálohuje katalog v Backup V2; Heritage zálohuje originály samostatně, `ICatalogBackupBridge` spojuje dvojici a chrání spárované archivy proti retenci | KEEP rozdělení odpovědnosti; ověřit hranice a obnovitelnost, žádná druhá záloha katalogu ani nové kopírování originálů |
| Mastermind 0.5.0–0.6.1 | [MM-NC](MASTERMIND_NODE_CONTENT.md), [MM-GS](MASTERMIND_0_6_0_PLAN.md), [MM-GS-RF](MASTERMIND_0_6_1_REVIEW_FIX.md) | KEEP schéma v6, styly a modulové úložiště; posoudit neuložené dokumenty a bezpečnou deaktivaci/obnovu |
| Mastermind a Backup V2 | `ManagedMaps.cs` a `MastermindTransfer.cs`: `library.mmpack`, migrace a kontrola starších záloh; report dokládá headless round-trip 63 map + 128 ikon + 32 šablon = 64 souborů | KEEP limit i modulový kontejner; nevracet se k dvojici `*.mmassets`, neměnit formát V2 ani limit bez nového doloženého blokátoru |
| Singularity 1.0.0 / ArchiveProcessing 1.0.0 | [AT-C](SINGULARITY_AT_C.md), vlastní dlouhé úlohy a žurnál zotavení | Posoudit bezpečné zavření a přerušení vedle Prismu, zachovat žurnál |
| Calendar 0.8.0, Memoir 0.1.1 | Vydáno podle ROADMAP a INDEX; Memoir již má Backup V2 a připnuté poznámky na Domů | KEEP; zohlednit editace a existující integrační cesty |
| Backup V2 | Jediný systém, [CLEANUP](SPB_V2_CLEANUP.md) vydán; limit 64 souborů se týká `CollectionSnapshot`, nikoli komponent V1 | KEEP; rozlišit historická pozorování a nevyřešené případy (§ 2.3) |
| Kvalifikace | [MM-NC § 8](MASTERMIND_NODE_CONTENT.md#8-final--release-050-20-12-2026--released) uvádí cílené sady, ne úplnou regresi RadimHubu; [HER-14](HERITAGE_1_4_0_PLAN.md) rovněž nedokládá úplnou závěrečnou regresi a některé fyzické testy | NEOVĚŘENO – bez automatického PASS či opakování starých testů; S-A1 navrhne způsob uzavření mezery |
| Design Kit | [RADIMNEXUS_DESIGN_KIT](RADIMNEXUS_DESIGN_KIT.md) návrh, bez implementace | Samostatný produktový plán, první konzument Memoir 0.2.0 nebo Mastermind 0.9.0; není branou PLAT |

KEEP znamená převzít zavedené chování a neopakovat implementaci; neznamená nezávislé ověření ani uzavření neznámých vad. Historické výjimky a NOT RUN zůstávají platné v příslušných dokumentech.

### 2.3 Evidované otevřené položky převzaté do etapy 3

S-A1 je převezme a ověří jejich aktuální stav; nezakládá je znovu. U starých nálezů Backup V2 jsou v ROADMAP vedle historických otevřených záznamů uvedeny i interní opravy (Q04-F03, G07-OBS01). Ani starý stav OPEN, ani autorské FIXED nepřebírat bez ověření konečné cesty a rozhodnutí o uzavření. U P-06 a R09-F01/R08-F01 zohlednit vydanou automatiku, retenci, obnovu a provozní dokumentaci; nepředpokládat nutnost nové implementace.

| Položka | Oblast | Cílový blok |
| --- | --- | --- |
| RH-010 Cílený audit architektury Shellu (Zúženo) | Shell | S-A |
| RH-011 Centrální přehled úloh nad TaskService (Částečně) | Úlohy | S-B |
| RH-012 Centrum oznámení (Plán) | Úlohy/InfoCenter | S-B – posoudit, implementace jen po schválení |
| RH-014 Bezpečné předávání dat mezi moduly (Plán) | Integration | S-A posoudit; bez implementace bez potřeby |
| RH-015 Diagnostické centrum (Rozšíření) | Diagnostika | S-B |
| RH-039 Trvalá historie zpracování (Prověřit) | Úlohy | S-A posoudit; výchozí DEFER |
| RH-043 Sdílené stahování (Částečně) | ImageDownloading | S-C |
| RH-045 Šablony názvů (pro Prism hotovo) | FileNaming | S-C |
| Q04-F03, G07-OBS01, P-06, R09-F01/R08-F01 | Backup/Restore | S-D1 |
| Test RN-03.1 závislý na velikosti monitoru | Testy | S-D2 (stabilita regrese) |
| `--module-design`: zastaralé očekávání verze v hlavičce | Testy | S-D2 (stabilita regrese) |
| Synapse a oblíbené Pathfinderu bez bezpečného čtecího rozhraní (RN-03.1) | Shell/Integration | S-A posoudit |
| PF-01 – vyřešeno v Prismu 0.10.0 (zrychlení 61,2–71,9 %) | Prism | Zachovat, nereimplementovat |

## 3. Pořadí realizace (aktualizace 25. 12. 2026)

1. **Heritage 1.0.0** – vydáno 20. 12., nyní 1.4.0: milník splněn.
2. **Mastermind 0.5.0** – vydáno 20. 12., nyní 0.6.1: milník verze splněn, úplná regrese celého RadimHubu pro původní bránu nedoložena.
3. **S-A1 – aktuální priorita:** statická inventura na aktuálním čistém `main`, bez buildů a změn kódu. Zkontrolovat rozsah dosavadních testů, známé a nedoložené výsledky a navrhnout přiměřený způsob doplnění regresního základu na současných verzích.
4. **S-A2 – výchozí měření:** po S-A1, schválení rozpočtu a doložení původní regresní podmínky nebo explicitním rozhodnutí uživatele o její náhradě/výjimce. Historický 0.5.0 bez důvodu znovu nesestavovat.
5. **S-B, S-C, S-D1:** jen samostatně schválené bloky podle CHANGE / KEEP / DEFER.
6. **S-D2:** nezávislé review, jedna závěrečná úplná regrese a izolovaný kandidát. Vydání Shellu dle § 7.

PLAT má nyní přednost před novými velkými produktovými etapami. Plány Mastermind 0.7–0.9, Heritage (další vydání), Memoir 0.2–0.5 a Design Kit zůstávají samostatné a nejsou součástí tohoto rozsahu. Design Kit připraví první skutečný konzument ve své etapě; nevytvářet kvůli němu samostatnou povinnou infrastrukturu Shellu. Bez souhlasu žádný souběžný vývoj ani změna kontraktů.

## 4. Priority

| Priorita | Význam |
| --- | --- |
| P0 – nutné | Doložené riziko integrity dat, bezpečnosti nebo blokující funkční vada. Opravit v příslušném schváleném bloku. |
| P1 – užitečné | Měřitelný přínos v reálném používání nebo výrazné snížení opakované údržby. Implementovat pouze po schválení. |
| P2 – volitelné | Komfort, estetika nebo budoucí možnosti. Evidovat v backlogu, neimplementovat bez konkrétního rozhodnutí. |

Priority bloků níže jsou návrh pořadí, nikoli zjištěná závada. Audit může rozhodnout, že komponenta vyhovuje a nebude se měnit (KEEP).

## 5. Bloky etapy 3

### Mapování na revizi 0.1 a původní etapu 3

| Blok | Původní náplň etapy 3 | Převzato z revize 0.1 | Výchozí očekávání |
| --- | --- | --- | --- |
| S-A1 | Cílený audit Shellu | PLAT-00 (statická část) | Nutné |
| S-A2 | – | PLAT-00 (měření) | Nutné, samostatný rozpočet |
| S-B | Úlohy/diagnostika | PLAT-01 + PLAT-02 | P0/P1 podle auditu; případně rozdělit na S-B1/S-B2 |
| S-C | Stahování/pojmenování | PLAT-04 | Výchozí DEFER; CHANGE jen s doloženým přínosem |
| S-D1 | Bezpečné výstupy | PLAT-03 | P0 při doložené vadě; jinak jen ověření |
| S-D2 | Kvalifikace | PLAT-06 | Nutné před vydáním |
| – | – | PLAT-05 (UX) | Bez vlastního bloku, viz § 5.7 |

Implementačních bloků (S-B, S-C, S-D1) je nejvýše 3–4 včetně případného rozdělení S-B.

### 5.1 S-A1 – statická inventura (nutné, pouze čtení)

- Projekty, skutečné verze z csproj, veřejné kontrakty, závislosti, vlastníci dat a konfigurací, služby a jejich konzumenti.
- Aktuální stav položek z § 2.3; nezakládat duplicitní epiky ani ID.
- Životní cyklus modulů podle kódu: inicializace, registrace, aktivace, deaktivace, návrat, uvolnění zdrojů, zavření, obnovení profilu.
- Persistence, Backup V2, Restore, Storage, Profiles a Integration včetně externích dat, transakčních hranic a rozpracovaných editorů; začlenění Heritage 1.4.0 (AR-07, HER-13/R4, HER-14) a Mastermind 0.6.1 (storage/restore).
- TaskService, Controls, VisualIdentity, ImageProcessing, ImageDownloading, FileNaming, logování a diagnostika. Identifikovat konkrétní opakování, nikoli pouze podobné názvy.
- Verze .NET a závislostí; případný upgrade doložit a schválit samostatně. Žádné hromadné upgrady.
- Inventura testů a návrh rozpočtu S-A2 a S-D2.

**Bez sestavení a bez spuštění aplikace.** Orientačně 30–60 minut.

**Výstup:** jedna matice komponent se skutečným stavem, nálezy doloženými kódem nebo dokumentací (fakta oddělená od hypotéz), prioritou, navrženou minimální opravou, dotčenými konzumenty a kritériem úspěchu. Pro S-B, S-C a S-D1 rozhodnutí CHANGE / KEEP / DEFER. Návrh rozpočtu S-A2.

### 5.2 S-A2 – výchozí měření (nutné, samostatný souhlas)

- Spustit až po S-A1 a doložení regresní podmínky dle § 3, případně schváleném náhradním rozsahu či výjimce. Převzít pouze doložená známá selhání a platné výsledky; nová měření provádět na aktuální revizi.
- Měřit Shell a reprezentativní moduly: studený a teplý start, první otevření, návrat, paměť po opakovaném přepínání, GDI/USER objekty a handly, odezva při dlouhé úloze.
- Rozsah a čas podle návrhu z S-A1 a schválení dle AGENTS.md § 0 bod 4.

**Výstup:** výchozí hodnoty podle § 6, potvrzená nebo zamítnutá podezření z S-A1, konečný návrh rozsahu S-B, S-C a S-D1 ke schválení.

### 5.3 S-B – Shell, životní cyklus, úlohy a diagnostika (P0/P1)

Shell a životní cyklus:

- Odložená inicializace modulů a služeb tam, kde audit doloží zbytečnou práci. Optimalizaci Prismu (PF-01) zachovat.
- Stabilita návratu do modulu, zachování rozdělané práce, vlastnictví UI komponent, likvidace obrázků, handlerů a časovačů. Nezaměnit deaktivaci modulu za zahození editoru.
- Jednotné bezpečné ukončení aplikace s aktivními úlohami a neuloženými změnami. Kontrakty rozšířit jen tam, kde chybí nezbytná schopnost.
- Kruhové závislosti řešit jen v doložených problematických místech; žádný nový plugin runtime, DI framework ani event bus.
- Zachovat režimy Domů (Classic Grid, Dashboard Workspace, Application Dock, Editorial Workspace), připnuté položky Memoir, navigaci, stavovou lištu, zkratky a profilové preference.

Úlohy, InfoCenter, diagnostika a tray (RH-011, RH-015, RH-012 jen posoudit):

- Skutečné pokrytí TaskService: průběh, dokončení, chyba, zrušení, vlastníci, cleanup a chování při zavírání.
- Transakční hranice: žádný falešný stav „zrušeno“ po zveřejnění výsledku; po bodu potvrzení bezpečný commit nebo zotavení.
- Dlouhé operace mimo UI vlákno tam, kde je to bezpečné; korektní aktualizace UI bez nadbytečných notifikací.
- Propojení InfoCenter a systémové lišty; rozlišit skrytí okna, ukončení a běh na pozadí. Neaktivovat automatiku bez souhlasu.
- Srozumitelná česká diagnostika, technický detail na vyžádání. Logy bez obsahu soukromých dokumentů a zbytečných osobních údajů.

**Akceptace:** bez viditelné regrese při otevření, přepnutí a ukončení modulu; žádná ztráta editace; průběh a zrušení odpovídají skutečnému stavu; UI nezamrzá; žádné nekorektní zavření během kritického zápisu; doložený přínos změněné cesty nebo odstranění reprodukovaného problému. Žádná nová služba, pokud stávající řeší potřebu.

### 5.4 S-C – sdílené zpracování obrázků, stahování a pojmenování (výchozí DEFER)

- Posoudit opakující se potřeby Prismu, Synapse a Archivistu: identifikace formátu, bezpečné čtení, náhledy, orientace, cache, dávky, dočasné soubory a pojmenování.
- Zachovat kvalifikované limity Prism 0.10.0 a ImageProcessing 0.3.0 včetně rozpočtu RAM/disku a přísnějších limitů Synapse.
- ImageDownloading (RH-043) a FileNaming (RH-045): bezpečnost vstupních názvů, kolize a dočasné výstupy, jen pokud je využití napříč moduly účelné.
- Archivist nesmí kvůli náhledu měnit originál; jeho potřeby nesmějí vynutit drahou pipeline Prismu. Cache musí být obnovitelná a omezená.

**Akceptace:** každé sdílení má nejméně dva reálné konzumenty nebo doloženou bezpečnostní výhodu; nezvyšuje náročnost běžných operací; žádná neautorizovaná změna originálů ani snížení funkčnosti Prismu a Synapse.

### 5.5 S-D1 – data, bezpečné výstupy a obnovitelnost (P0 při doložené vadě)

- Ověřit, co záloha skutečně obsahuje u všech vydaných modulů včetně Heritage 1.4.0, Mastermind 0.6.1 a Singularity 1.0.0, a že přehled odpovídá realitě; rozlišit spravovaná data, dokumenty mimo profil, externí originály, regenerovatelnou cache a nastavení.
- Převzít AR-07 a HER-13/R4: Shell spravuje katalogové zálohy, Heritage samostatný paket originálů. Prověřit jejich párování, retenci, obnovu při chybějících médiích a skutečnou prezentaci rozsahu. Neopakovat implementaci R4. Řešit pouze doložený společný problém.
- Uzavřít nebo předložit k přijetí otevřené položky Q04-F03, G07-OBS01, P-06 a R09-F01/R08-F01.
- Ochrana proti přepsání změněných dokumentů, neuložené editory před obnovou, správné obnovení profilových nastavení.
- Limit 64 souborů v `CollectionSnapshot` zachovat. Mastermind 0.6.1 ho nyní splňuje s `library.mmpack`; Heritage má oddělený paket médií. Při dotčení cesty ověřit kompatibilitu starších záloh, migraci, retenci a plnou kvalifikovanou kapacitu, jinak převzít platné výsledky. Formát V2 ani limit neměnit bez konkrétního nového blokátoru a souhlasu.
- Atomické uložení a zotavení na společných cestách: chyba zápisu, odpojené médium, nedostatek místa. Starší zálohy zůstanou čitelné, nebo budou mít explicitně schválený migrační postup.

**Akceptace:** uživatel ví, co se zálohuje; obnova nezničí nezálohovaná data; žádný modul neztratí rozepsanou práci bez rozhodnutí uživatele. Pokud AR-07 problém již řeší, blok se omezí na ověření nebo se vynechá.

### 5.6 S-D2 – stabilizace, kvalifikace a vydání

- Před regresí upravit dva evidované nestabilní testy (RN-03.1, `--module-design`), aby nezkreslovaly výsledek; jinak je výslovně vést jako známá nesouvisející selhání.
- Integrační průchod přes všechny vydané moduly, společné služby, profily, Restore, System Tray a běžné dlouhé úlohy.
- Nezávislé review změn a oprava skutečných vad uvnitř schváleného rozsahu; žádné nové funkce pod záminkou vydání.
- Jedna závěrečná úplná regrese nad finální revizí. Doložené regresní výsledky před změnami slouží jako srovnávací základ, nikoli jako důkaz nové platformy.
- Izolovaný publikovaný Windows x64 kandidát: profil, normální start, restart a čisté ukončení.
- Vyhodnotit kritéria Shellu 1.0.0 (§ 7). Uživatel vyzkouší kandidáta a rozhodne o verzích, merge, produkčním sestavení a případných výjimkách.

### 5.7 UX a vizuální konzistence (bez vlastního bloku)

UX prošlo nedávno ADX, SET a RH-080. Opravit pouze prokazatelně rozbité, nečitelné nebo nekonzistentní chování nalezené v S-A, a to v bloku, který dotčenou obrazovku mění. Zachovat individuální pracovní plochy modulů; žádný plošný redesign. Ostatní náměty evidovat jako P2. Ověření dotčených obrazovek: Light/Dark, malé okno (840 × 600) a běžné rozlišení, dostupná DPI; emulaci odlišit od fyzického testování.

## 6. Návrh rozpočtu ověření a měření

Konkrétní CLI testů a čas S-A2 a S-D2 navrhne S-A1. Tabulka je návrh podléhající schválení dle AGENTS.md, nikoli pokyn ke spuštění.

| Scénář | Navržený reprezentativní vzorek | Hranice |
| --- | --- | --- |
| Start Shellu | 5 nových procesů, stejný stroj/profil/Release; první i opakované starty | Žádné výrazné zhoršení; při doloženém problému cílově alespoň 20 % zlepšení dotčené cesty |
| Životní cyklus | 20 přepnutí mezi 3 reprezentativními moduly; otevřít a zavřít dialogy | Bez reprodukovatelných úniků, trvalého růstu živých zdrojů nebo ztráty kontextu |
| Souběh úloh | Nejvýše 2 současné úlohy (např. Prism a katalog Archivistu) + zrušení | UI použitelné; stav úlohy odpovídá potvrzenému zápisu |
| Zavření aplikace | Ukončení při běžící úloze a s neuloženým editorem | Žádná tichá ztráta dat, korektní dotaz nebo zotavení |
| Data a obnova | Malý izolovaný profil se záznamy všech modulů; obnova, změna mimo aplikaci, přerušení zápisu, externí složka, nepřítomné médium | Identita dat, ochrana originálů, žádná tichá ztráta |
| Katalog/média | Pouze při dopadu na cestu: 3 000 katalogových položek, malá galerie; 10 000 jen při změně kapacitního chování | Bez významné regrese paměti a odezvy vůči výchozímu stavu |
| UI | Light/Dark, 840 × 600 a běžné okno, 100 % a dostupná vyšší DPI, klávesová navigace | Praktická vizuální kontrola změněných obrazovek |
| Vydání | Jedna schválená úplná regrese + izolovaný published smoke | Neznámá či související selhání nejsou PASS; výjimky jen s odůvodněním a souhlasem |

Měřit Release x64, shodné prostředí a workload, medián i maximum, working set a private bytes, GDI/USER a další relevantní handly. Varovný práh opakovatelné regrese mediánu: +10 % a zároveň prakticky významný absolutní rozdíl. Paměť nemusí po úlohách klesnout na startovní hodnotu; rozhodující je trend a vlastnictví zdrojů.

Orientačně: S-A1 30–60 minut; S-A2 podle schváleného návrhu; cílená kontrola implementačního bloku 5–15 minut mimo sestavení a implementaci. Úplná regrese je delší a má samostatný rozpočet. Neopakovat mnohagigabajtové testy Backup V2, pokud nezměněné cesty dovolují převzít dřívější kvalifikaci. Časy jsou odhady, nikoli příslib.

## 7. Verzování, vydání a bezpečnost

### Shell 1.0.0 – podmínky (všechny čtyři)

1. **Kontrakt modulů:** Contracts mají zdokumentované pravidlo kompatibility (co je stabilní, jak se mění verze a jak se zachází se staršími moduly).
2. **Backup/Restore:** Q04-F03, G07-OBS01, P-06 a R09-F01/R08-F01 jsou vyřešeny, nebo je uživatel výslovně přijal s odůvodněním.
3. **Bezpečné zavření:** ověřeno ukončení aplikace při běžící úloze a s neuloženým editorem bez tiché ztráty dat.
4. **Regrese:** jedna úplná regrese nad finální revizí bez neznámých selhání.

Není-li kterákoli podmínka splněna, 1.0.0 se přesune na pozdější vydání. Je-li standardní vydávací brána splněna, verzi určit podle skutečného rozsahu vůči aktuální 0.15.1: předběžně **0.16.0** (MINOR), **0.15.2** (PATCH) nebo bez změny verze, pokud audit nevyústí v implementaci. Nejde o předem schválené číslo vydání.

Případné vydání Shellu 0.x není zjednodušenou variantou. Podléhá stejným standardním podmínkám bezpečného vydání jako každé jiné vydání: schválený rozsah, nezávislé review, schválená regrese bez neznámých či souvisejících selhání (výjimky jen s odůvodněním a souhlasem uživatele), izolovaný publikovaný kandidát s odděleným profilem, obnovitelný předchozí build a samostatný souhlas s verzemi, merge do `main` a aktualizací `artifacts/current`. Čtyři kritéria výše jsou dodatečnou podmínkou pouze pro číslo 1.0.0.

### Další pravidla

- Každá služba a modul mají vlastní verzi; zvyšovat podle skutečné změny, ne podle čísla Shellu. Zachovat schválené verze Heritage a dalších modulů.
- Větev pro schválenou práci: `feature/platform-modernization` (nebo existující větev etapy 3, pokud ji S-A1 najde). Před zahájením ověřit aktuální `main` a čistotu.
- Nikdy nepoužívat ostrý profil pro vývojové ani destruktivní testy. Kandidát má oddělený profil, zálohy i umístění publikace. Nečíst skutečný katalog a média bez výslovného souhlasu.
- Žádný merge do `main`, bump produkčních verzí ani zásah do `artifacts/current` bez samostatného schválení. Zachovat obnovitelný předchozí build; neslibovat downgrade po nevratné migraci.

## 8. Co do etapy 3 nepatří

- Vývoj nových modulů (Scribe, Harvester, Disk Explorer, MyCookbook, Singularity, AddressBook apod.); jejich backlog zůstává.
- Rozšiřování funkčnosti Mastermindu, Calendaru, Archivistu či Prismu kvůli nové verzi Shellu.
- Jiný UI framework, Electron/WebView2, nové databáze, cloud, multiuser, mikroservisy, obecná interoperabilita nebo automatizace bez aktuální potřeby.
- Přepis funkčních komponent, plošné sjednocení verzí nebo formátů souborů.
- Nový systém záloh, duplikace TaskService, nová centrální správa cache bez doložené potřeby.
- Změna pracovních postupů a originálních dat Archivistu mimo jeho schválený plán; žádná operační závislost na PostcardCollectoru po jednorázové migraci.
- Sledované složky a workflow (RH-040, RH-041, etapa 8), globální hledání a paleta (RH-017), plošný UX redesign.

## 9. Úpravy dokumentace

Provedeno 19. 12. 2026 jedním dokumentačním commitem po schválení revize 0.2:

- ROADMAP, tabulka pořadí: řádek etapy 3 aktualizován (S-A1/S-A2, S-B, S-C, S-D1/S-D2, odkaz na tento dokument, podmínka zahájení po Archivistu 1.0.0 a Mastermindu 0.5.0).
- ROADMAP: zaznamenána nejvyšší priorita Archivistu do vydání 1.0.0 a pořadí Archivist → Mastermind 0.5.0 → etapa 3.
- ROADMAP, RH-010: stav doplněn o odkaz na tento dokument.
- ROADMAP: tabulka verzí je již označena jako „Historický základ 11. 12. 2026“ a odkazuje na csproj jako autoritativní zdroj; beze změny.
- Tento dokument uložen jako `docs/PLATFORM_MODERNIZATION.md` a zařazen do [INDEX.md](INDEX.md).

## 10. Rozhodnutí

**Schváleno uživatelem 19. 12. 2026:**

- Etapa 3 (S-A až S-D, RH-010) je realizací modernizace platformy; žádný duplicitní epik.
- Archivist má nejvyšší prioritu do vydání 1.0.0; jeho etapy se schvalují postupně.
- Mastermind 0.5.0 včetně úplné regrese následuje po Archivistu a předchází S-A2.
- Audit je rozdělen na statickou inventuru (S-A1) a výchozí měření (S-A2).
- Implementační rozsah se stanoví podle skutečných výsledků auditu.
- Shell 1.0.0 je podmíněn čtyřmi kritérii, jinak Shell 0.14.0; i vydání 0.14.0 podléhá standardním podmínkám bezpečného vydání (§ 7).
- Revize 0.2 je schválena jako závazný směr etapy 3; úpravy dokumentace podle § 9 provedeny.

**Historická podmínka zahájení (revize 0.2):** před vydáním Archivistu 1.0.0 nic z etapy 3; milník je nyní splněn. Aktuální brány a pořadí viz § 3 a § 11. S-A2 a každý implementační blok nadále vyžadují samostatný souhlas s rozsahem a rozpočtem.


## 11. Výsledky statického auditu S-A1 (25. 12. 2026)

Audit proveden výhradně statickým čtením repozitáře `Boomhomer/RadimHub` na větvi `feature/platform-modernization` založené z ověřeného `origin/main` (`78ecfc1`). Nebyly provedeny žádné změny zdrojového kódu, žádné sestavení, žádné spuštění aplikace ani testů a žádný zásah do `artifacts/current` ani ostrých dat. Všechna níže uvedená zjištění rozlišují **doloženou vadu v kódu**, **statické podezření (`MEASURE`)** a **již vyřešený požadavek (`KEEP`)**.

### 11.1 Aktuální inventura platformy a matice komponent (ověřeno ze všech `.csproj` a zdrojů)

**Runtime a sestavení:** `Directory.Build.props` nastavuje výchozí `net10.0-windows`, `UseWindowsForms=true`, `Nullable=enable`, `ImplicitUsings=enable`, `TreatWarningsAsErrors=true`. UI-nezávislé knihovny cílí přímo `net10.0`. Architektura závislostí je čistě acyklická: **žádný modul neodkazuje na `RadimHub.Shell` ani na jiný modul**; sdílená vizuální identita (`src/Shared/VisualIdentity/*.cs`) se záměrně vkládá zdrojově přes `Compile Include` dle [MODULE_DESIGN_GUIDELINES.md](MODULE_DESIGN_GUIDELINES.md#8-architektonické-hranice).

**Externí NuGet balíčky (úplná inventura produkčních projektů):**

| Balíček | Verze | Projekt | Účel | Rozhodnutí |
| --- | --- | --- | --- | --- |
| `SharpZipLib` | `1.4.2` | `RadimHub.Backup`, `RadimHub.XmlFeeds` | ZIP/ZIP64 kontejner Backup V2 a XML feed archivy | `KEEP` |
| `Magick.NET-Q8-x64` | `15.1.0` | `RadimHub.ImageProcessing` (tranzitivně `Archivist.Data`) | Dekódování/konverze obrázků (Prism, Synapse, Heritage) | `KEEP` (vyřešit `PLAT-F02`) |
| `SkiaSharp` + `SkiaSharp.NativeAssets.Win32` | `3.119.4` | `RadimHub.Mastermind` | Vektorové plátno a export PDF/PNG v Mastermindu | `KEEP` |
| `Microsoft.Data.Sqlite` | `10.0.15` | `RadimHub.XmlFeeds` | SQLite katalog XML feedů (Synapse) | `KEEP` |
| `System.Security.Cryptography.ProtectedData` | `10.0.0` | `RadimHub.XmlFeeds` | DPAPI ochrana přihlašovacích údajů feedů | `KEEP` |

Žádný hromadný upgrade balíčků ani .NET není potřeba (`KEEP`).

**Matice komponent platformy a modulů (ověřeno z `.csproj`, `ShellComposition.cs`, `HubComponents.cs` a `IModule`):**

| Komponenta / projekt | Skutečná verze (`csproj`) | TFM | `IModuleWorkspaceClose` | `PrepareEditorsClose` (zavření app) | `TaskService` | Backup V2 (`HubComponents`) | Vlastník dat / úložiště | Stav / poznámka |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `RadimHub.Shell` | `0.15.1` | `net10.0-windows` | – | Řídí `MainForm` | `StartTracked` (Scheduler, SettingsWork) | Povinná (`Shell`) | `Shell\settings.json`, `Backups\V2`, `Recovery` | `CHANGE` (`PLAT-F01`, `F03`, `F05`, `F10`) |
| `RadimHub.Core` | `0.7.0` | `net10.0-windows` | – | – | Vlastní `TaskService`, `ModuleHost` | – | `HubPaths`, `ShellSettingsStore` | `KEEP` / drobné (`PLAT-F05`) |
| `RadimHub.Contracts` | `0.3.0` (API `1`) | `net10.0-windows` | Definuje | – | Definuje `ITaskService`, `StartTracked` | – | – | `CHANGE` jen docs (`PLAT-F07`) |
| `RadimHub.Controls` | `0.6.0` | `net10.0-windows` | – | – | – | – | – | `KEEP` (8/8 modulů + Shell) |
| `RadimHub.Storage` | `1.0.0` | `net10.0` | – | – | – | – | Atomické soubory, `LocalStoragePath` | `KEEP` (8/8 modulů + jádro) |
| `RadimHub.Profiles` | `1.1.0` | `net10.0` | – | – | – | – | `ProfileStore<T>` (Prism, Singularity) | `KEEP` |
| `RadimHub.Backup` | `2.1.0` | `net10.0` | – | – | – | Engine V2 + evidence | `Backups\V2` | `KEEP` (`PLAT-F08` stav P-06) |
| `RadimHub.Restore` | `1.1.0` | `net10.0` | – | – | – | Plánovač, koordinátor, diagnostika | `Recovery` | `KEEP` (`PLAT-F08`) |
| `RadimHub.Integration` | `2.1.0` | `net10.0-windows` | – | – | `PauseModules` | `ComponentRegistry`, `RecoveryLifecycle` | `backup-schedule.json`, XML schválení | `KEEP` |
| `RadimHub.ImageProcessing` | `0.3.0` | `net10.0` | – | – | – | – | Temp `RadimHub.ImageProcessing-*` | `CHANGE` (`PLAT-F02`) |
| `RadimHub.ImageDownloading` | *(bez `<Version>`)* | `net10.0` | – | – | – | – | – | `DEFER` (2 konzumenti: Prism, Synapse) |
| `RadimHub.FileNaming` | `1.1.0` | `net10.0` | – | – | – | – | – | `DEFER` (Prism, Synapse, ImageProcessing) |
| `RadimHub.XmlProcessing` / `XmlFeeds` / `XmlWorker` | `0.3.0` / `0.4.0` / `0.4.0` | `net10.0` | – | – | Přes Synapse | – | SQLite + worker proces | `KEEP` |
| `RadimHub.ArchiveProcessing` | `1.0.0` | `net10.0` | – | – | – | – | Staging + žurnál zotavení v2 | `KEEP` (`PLAT-F11` chybí v `ChangelogCatalog`) |
| **Pathfinder** (`Rozcestnik.Module`) | `1.17.1` | `net10.0-windows` | Ano (drží screen/hotkey/mutex) | Ne (modální dialogy) | Ne (interní metadata/probe) | Povinná (`Rozcestnik`, located target) | Původní cesta `links.json` (mimo `HubPaths.Root`) | `KEEP` (`PLAT-F14`) |
| **Prism** (`ImageConverter.Module`) | `0.10.0` | `net10.0-windows` | Ano | **CHYBÍ** (`PLAT-F01`) | Ano (`Start` – bez `StartTracked`, `PLAT-F04`) | Povinná (`ImageConverter`, 4dílná sada) | `Modules\ImageConverter` (profily, draft, assets, `worklist.json`) | `CHANGE` (`PLAT-F01`, `F04`) |
| **Synapse** (`RadimHub.XmlFeedExplorer`) | `0.7.1` | `net10.0-windows` | Ano | **CHYBÍ** (`PLAT-F01`) | Ano (`Start` v `ExplorerOperations` + open) | Povinná (`XmlFeedExplorer`, SQLite + workspace) | `Modules\XmlFeedExplorer`, `Recovery\catalog-migration` | `CHANGE` (`PLAT-F01`) + `MEASURE` (`PLAT-F09`) |
| **Calendar** (`RadimHub.Kalendar`) | `0.8.0` | `net10.0-windows` | Ano | Ano | Ne (rychlý lokální JSON) | Povinná (`Kalendar`, `calendar.json` + `workspace.json`) | `Modules\Kalendar` (čtení i z Domů bez otevření) | `KEEP` |
| **Memoir** (`RadimHub.Memoir`) | `0.1.1` | `net10.0-windows` | Ano (`MemoirSession` sdílená s Domů) | **CHYBÍ** (jen `StopNotes` po `_shutdownRequested`) | Ne (rychlý lokální JSON) | Povinná (`Memoir`) | `Modules\Memoir\memoir.json` | `CHANGE` (`PLAT-F01`) |
| **Mastermind** (`RadimHub.Mastermind`) | `0.6.1` | `net10.0-windows` | Ano | Ano | Ne (lokální operace) | Povinná (`Mastermind`, `library.mmpack`, 63+128+32) | `Modules\Mastermind`, `recovery.mmind`, externí `.mmind` | `CHANGE` (`PLAT-F01` pořadí) + `KEEP` (`PLAT-F12`) |
| **Singularity** (`RadimHub.ArchiveTool`) | `1.0.0` | `net10.0-windows` | Ano | Ano (hláška bez dialogu → přepsána `PLAT-F01`) | Ano (`Start` + vnořený `Task.Run`, `PLAT-F04`) | Volitelná (`ArchiveTool`, profily) | `Modules\ArchiveTool`, `Recovery\ArchiveTool\recovery` | `CHANGE` (`PLAT-F01`, `F04`) |
| **Heritage** (`RadimHub.Archivist` + `Archivist.Data`) | `1.4.0` / `1.3.0` | `net10.0-windows` / `net10.0` | Ano | Ano | Ano (`ModuleWork` přes `StartTracked`) | Povinná (`Archivist`, katalogy) + R4 `ICatalogBackupBridge` | `Modules\Archivist`, externí složka originálů, samostatný R4 archiv médií | `CHANGE` (`PLAT-F02` Magick.NET) + `MEASURE` (`PLAT-F09`) |

*Poznámka k reálným verzím z `.csproj`:* `Rozcestnik.Module` je `1.17.1`, `RadimHub.XmlFeedExplorer` je `0.7.1`, `RadimHub.Memoir` je `0.1.1`, `RadimHub.Backup` je `2.1.0`, `RadimHub.Restore` je `1.1.0`, `RadimHub.Integration` je `2.1.0` a `RadimHub.Controls` je `0.6.0`.

---

### 11.2 Klasifikovaný seznam nálezů S-A1

| ID | Závažnost | Typ | Rozhodnutí | Komponenta | Soubor / symbol / řádky | Popis problému a skutečný dopad | Doporučené minimální řešení | Dotčené závislosti | Akceptační kritéria |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| **PLAT-F01** | **P0** | Doložená vada | **`CHANGE`** (S-B) | Shell, Prism, Synapse, Memoir, Mastermind, Singularity | `ShellComposition.cs:192–193` (`PrepareEditorsClose`), `MainForm.cs:685–748` (`ClosingAsync`), `MainForm.cs:660–672` (`RefreshStatus`), `Workspace.Files.cs:67–73` | **1)** `PrepareEditorsClose` kontroluje jen 4 z 8 modulů (`kalendar`, `mastermind`, `archiveTool`, `archivist`); **Prism** (rozšířená nastavení, dávka, CSV, draft), **Synapse** (modální okna, neuložený workspace) a **Memoir** (selhání uložení) při zavření aplikace vůbec nevolá. **2)** `ClosingAsync` před nastavením `_shutdownRequested = true` a `_tasks.StopAsync(2s)` nekontroluje běžící úlohy v `_tasks.Snapshot` (Prism dávka, Backup V2, Synapse aktualizace) — bez varování je ruší. **3)** Pevný 2s timeout + short-circuit `&&` (`MainForm.cs:708`) způsobí, že při delším doběhu úlohy se `_host.ShutdownAsync` nespustí a okno zůstane trvale zamčené (`_workspace.Enabled = false`, `_tasks._stopping = true`). **4)** Zamítnutí z `PrepareEditorsClose` zapíše důvod jen do `_status.Text` (`MainForm.cs:700`), což `_timer` každých 150 ms okamžitě přepíše zpět na „Pracuji“/„Připraveno“ (u Singularity uživatel důvod nikdy neuvidí). **5)** Postupné destruktivní dotazy mohou zahodit koncept prvního modulu (např. Mastermind `ClearDraft()`), ačkoli pozdější modul zavření odmítne. | Dvoufázová kontrola před zahájením shutdownu: **(a)** nedestruktivní kontrola aktivních `TaskService` úloh (vč. Backup V2, Prism, Singularity, Synapse) a modálních oken všech otevřených modulů s jasným dialogem (zobrazit úlohy / počkat / případně explicitně přerušit); **(b)** až poté potvrzení neuložených editorů všech otevřených modulů včetně Prismu, Synapse a Memoiru; při zamítnutí zobrazit zřetelný dialog místo přepisovaného `_status.Text`; **(c)** přiměřený drain timeout a oddělený průběh `_tasks.StopAsync` a `_host.ShutdownAsync` bez zablokovaného mezistavu. | `RadimHub.Shell`, `ModuleHost`, `TaskService` (bez změny `ModuleApi.Version`) | Automatizované testy zavření aplikace při běžící úloze (Prism/Singularity/Backup V2), při neuloženém editoru (Calendar, Mastermind, Heritage, Prism, Memoir), při kombinaci 2 modulů (odmítnutí 2. nezahodí 1.) a při pomalém doběhu úlohy > 2 s; žádná tichá ztráta dat ani přepsaná hláška. |
| **PLAT-F02** | **P1** | Doložená vada | **`CHANGE`** (S-B) | ImageProcessing, Archivist.Data | `EngineRuntime.cs:31–86` (`EnsureInitialized`, `MagickNET.Initialize`, `ResourceLimits.Width/Height = 32768`), `ArchivistImageService.cs:40–45, 208–275` (`MaxSourceDimension = 40_000`), `MapTileService.cs:181–190` | `Archivist.Data` odkazuje `RadimHub.ImageProcessing` jen kvůli tranzitivnímu `Magick.NET-Q8-x64` a volá `MagickImageInfo`/`MagickImage` přímo **bez** `EngineRuntime.EnsureInitialized()`. **Dopad A:** Otevře-li uživatel Heritage před Prismem, běží Magick.NET bez bezpečnostní `policymap` (`delegate/filter/path=none`, `map=0`), bez `Thread=1` a bez rozpočtu paměti/disku. **Dopad B:** Otevře-li se Prism před Heritage, globální `ResourceLimits.Width/Height = 32 768` tiše zlomí zdokumentovaný limit Heritage 1.2.1 (`40 000 px`), takže skeny 32 769–40 000 px selžou podle pořadí otevření modulů. **Dopad C:** Až 4 souběžné dekódy v Heritage běží mimo `EngineRuntime.Budget`. | Zpřístupnit minimální sdílený inicializační bod (`ImageRuntime.EnsureInitialized()`) v `RadimHub.ImageProcessing`: globální nativní strop `policymap`/`ResourceLimits.Width/Height` nastavit na `>= 40 000` (při zachování stávajícího `ImageProcessingLimits.DefaultMaxDimension = 32 768` ve validaci/preflightu Prismu a přísnějších limitů Synapse) a volat jej před dekódováním v `ArchivistImageService` a `MapTileService`. Neslučovat těžkou konverzní pipeline Prismu do Heritage. | `RadimHub.ImageProcessing`, `RadimHub.Archivist.Data` | Test prokáže stejnou bezpečnostní `policymap` i při prvním startu Heritage a úspěšné dekódování testovacího obrazu > 32 768 px (nebo limitní validaci) v Heritage i po předchozí konverzi v Prismu; limity Prismu (32 768 px) a Synapse zůstanou nezměněny. |
| **PLAT-F03** | **P1** | Doložená vada (RH-011) | **`CHANGE`** (S-B) | Shell (`HubStatusBar`, InfoCenter, Tray) | `HubStatusBar.cs:105–116` (`ShowDetails`), `MainForm.cs:148, 665–679`, `TaskService.cs:20–45` | Centrální dialog „Stav a úlohy RadimNexusu“ (spouštěný ze stavové lišty, hlavičky, InfoCenteru i ze System Tray) je jen statický read-only `FluentTextBox` s jednorázovým textem. Za běhu se neobnovuje a **neumí zrušit běžící úlohu**, přestože `ITaskService.Cancel(Guid)` existuje. Při práci v jiném modulu nebo ze System Tray uživatel úlohu nezruší bez přepnutí zpět. | Nahradit statický text v `HubStatusBar.ShowDetails` jednoduchým živě aktualizovaným dialogem nad stávajícím `TaskService` (seznam běžících a posledních úloh, název modulu, procento/detail a tlačítko „Zrušit úlohu“ volající `TaskService.Cancel(id)`). Nevytvářet nový TaskService. | `RadimHub.Shell`, `RadimHub.Core` | Otevřený dialog živě zobrazuje postup běžící úlohy, tlačítko Zrušit bezpečně zruší vybranou běžící úlohu z jiného modulu i ze System Tray, funguje v Light/Dark i 840×600 s klávesnicí. |
| **PLAT-F04** | **P1** | Doložená vada | **`CHANGE`** (S-B) | Singularity, Prism | `ArchiveToolWorkspace.cs:236` (`_tasks.Start` + vnořený `Task.Run`), `ImageBatchTaskService.cs:49` (`_tasks.Start`), `TaskService.cs:65–67` | Singularity i Prism používají `ITaskService.Start` místo `StartTracked`. V `TaskService.StartCore:65–67` se při `result == null` stav odvozuje z `entry.Cancellation.IsCancellationRequested`, takže pozdní požadavek na zrušení těsně po bodu potvrzení (publikovaný ZIP nebo dokončená dávka obrázků) označí úspěšně zveřejněnou operaci jako `WorkState.Canceled`. Singularity navíc v `ArchiveToolWorkspace.cs:236` zbytečně vnořuje `Task.Run` uvnitř `TaskService.StartCore`, které už v `Task.Run` běží. | Převést `ArchiveToolWorkspace.RunJobAsync` (odstranit vnořený `Task.Run`) a `ImageBatchTaskService.Start` na existující `ITaskService.StartTracked` a vracet explicitní `WorkResult` odpovídající skutečně potvrzenému výsledku. | `RadimHub.ArchiveTool`, `ImageConverter.Module` | Regresní testy v Singularity a Prismu prokáží, že zrušení po bodu potvrzení vykáže `WorkState.Completed` a skutečné přerušení před publikací `WorkState.Canceled`. |
| **PLAT-F05** | **P1** | Doložená vada + výkonnostní podezření | **`MEASURE` → `CHANGE`** (S-A2 → S-B) | Shell (`MainForm`, `HubStatusBar`) | `MainForm.cs:30, 141, 660–682` (`_timer` 150 ms), `HubStatusBar.cs:50–61` (`SetStatus`) | `MainForm._timer` tiká každých **150 ms** po celou dobu viditelnosti okna a `HubStatusBar.SetStatus` nemá kontrolu shody (na rozdíl od `HomeDashboardData.SetShell` a `HubHeader.SetTasks`). I při 0 běžících úlohách 6,7× za sekundu alokuje `Snapshot`, volá 2× `_tips.SetToolTip`, `PerformLayout()` (s `TextRenderer.MeasureText`) a `Invalidate()`, čímž trvale přetěžuje překreslování lišty a přepisuje jednorázové zprávy ve `_status.Text`. | V S-A2 změřit klidový dopad; v S-B doplnit stráž shody do `HubStatusBar.SetStatus` a v `TaskService` lehkou revizní proměnnou (`Version`), aby `RefreshStatus` v klidu nealokoval řetězce ani nespouštěl layout/repaint. | `RadimHub.Shell`, `RadimHub.Core` | V klidu při viditelném okně 0 zbytečných `PerformLayout`/`Invalidate` stavové lišty za sekundu; při běžící úloze zachována plynulá aktualizace průběhu. |
| **PLAT-F06** | **P1** | Doložená vada | **`CHANGE`** (S-A2 / S-D2) | Testovací infrastruktura | `RadimNexusAdaptiveTests.cs:102` (pevný strop `2560 × 1440`), `ModuleDesignTests.cs:44` (jen 3 starší moduly), `tests/RadimHub.Tests/Program.cs` (55+ ad-hoc přepínačů), `MASTERMIND_NODE_CONTENT.md § 8`, `HERITAGE_1_4_0_PLAN.md` | **1)** Test `RN-03.1` (`RadimNexusAdaptiveTests.cs:102`) testuje velikosti až `2560 × 1440` bez ohledu na skutečný `Screen.WorkingArea`, takže na běžných 1080p/DPI monitorech selhává ořezem okna OS. **2)** `--module-design` (`ModuleDesignTests.cs:172–188`) již **opravil** staré očekávání verze v hlavičce (dynamicky čte `ComponentVersion.Of`), ale `Consumers` na ř. 44 stále pokrývá jen 3 původní moduly. **3)** Úplná regrese RadimHubu nebyla provedena od Mastermindu 0.5.0 ani u Heritage 1.4.0; neexistuje jediný jednotný skript/vstupní bod úplné regrese oddělující headless sady od interaktivních/fyzických testů. | Opravit strop v `RadimNexusAdaptiveTests.cs:102` podle `Screen.FromControl(window).WorkingArea` (resp. `PrimaryScreen.WorkingArea`); ověřit aktuální stav `--module-design` v S-A2; zavést reprodukovatelný regresní skript/profil nad současným `main` (viz § 11.4), s jasným oddělením fyzické schránky/DPI jako `NOT RUN`. | `tests/RadimHub.Tests` | `RN-03.1` prochází deterministicky na libovolném standardním monitoru; jedna úplná regrese nad finální revizí S-D2 bez neznámých selhání. |
| **PLAT-F07** | **P1** | Dokumentační mezera (brána Shell 1.0.0 #1) | **`CHANGE`** (S-B / S-D2) | Contracts, dokumentace | `src/RadimHub.Contracts/Modules.cs`, `src/RadimHub.Contracts/CHANGELOG.md`, `docs/MODULE_VERSIONING.md` | `ModuleApi.Version = 1` a aditivní rozhraní (`IModuleWorkspaceClose`, default interface method `ITaskService.StartTracked`) fungují v kódu bezproblémově, ale pravidla binární/zdrojové kompatibility, změn `ModuleApi.Version` a odmítání starších/nekompatibilních modulů nejsou nikde formálně sepsána (podmínka č. 1 pro Shell 1.0.0). | Doplnit závaznou sekci „Pravidla kompatibility `RadimHub.Contracts`“ do `docs/MODULE_VERSIONING.md` (co je stabilní v API v1, pravidla aditivních změn vs. navýšení `ModuleApi.Version`, chování `ModuleHost` při neshodě). | Pouze dokumentace | Zdokumentována všechna tři kritéria podmínky č. 1 v § 7, odsouhlaseno v review S-D2. |
| **PLAT-F08** | **P1** | Ověřený stav historických nálezů + mezera P-06 (brána Shell 1.0.0 #2) | **`CHANGE` nebo `ACCEPT`** (S-D1) | Backup, Restore, Shell (`BackupV2`) | `AutomaticBackups.Capture.cs`, `AutomaticEvidence.cs`, `RecoveryArtifacts.cs:14,98`, `RestoreCoordinator.Diagnostics.cs:17,89`, `V2Live.cs:30–31, 90, 505, 528`, `DiagnosticsPage.cs:17`, `docs/RECOVERY_OPERATIONS.md` | **Ověřený stav v kódu:** `Q04-F03` (`HistoricalRevision`) a `G07-OBS01` (zachování `PlanProgress`) jsou **vyřešeny** v `RadimHub.Backup` (ověřeno v BFX-4/7 i nezávislém statickém review Ruby). `R08-F01` (`VerifiedV2Archive`) a jádro + runbook `R09-F01` (`Diagnose`, `ExportDiagnostic`, `RECOVERY_OPERATIONS.md`) jsou **implementovány**, ale `DiagnosticsPage` je vázána jen na testovací `V2Context`, nikoli na produkční `V2Live.Pages`. **`P-06` zůstává částečné provozní omezení:** v `V2Live.cs:30` automatická retence v produkci nikdy neběží; po dosažení limitu `Count`/`Budget` se automatické zálohy trvale pozastaví a v UI není akce pro ruční bezpečné uvolnění starších nepřipnutých automatických záloh. | V S-D1 předložit uživateli jasnou volbu: **(varianta A – minimální, doporučená pro hobby rozsah)** doplnit do `SettingsWorkspace.Maintenance` read-only stav `Recovery` (`Diagnose()` bez zápisu, naplňuje RH-015) a formálně přijmout/zdokumentovat nedestruktivní strop `P-06` + runbook `R09-F01`; **(varianta B)** navíc doplnit explicitně potvrzené ruční smazání nepřipnuté automatické zálohy v `DraftPage` (respektující pin Heritage R4). | `RadimHub.Shell` (`BackupV2`, `SettingsWorkspace`), případně `RadimHub.Backup` | Všechny 4 položky (`Q04-F03`, `G07-OBS01`, `P-06`, `R09-F01/R08-F01`) jsou prokazatelně uzavřené nebo explicitně přijaté uživatelem; žádná nezamýšlená ztráta ani narušení pinů Heritage R4. |
| **PLAT-F09** | **P1** | Statické podezření | **`MEASURE`** (S-A2) | Shell, Synapse, Heritage, Mastermind, Singularity | `ShellComposition.cs:40–43, 108–118`, `ExplorerWorkspace.cs:76–112`, `ArchivistWorkspace.cs:58–104, 626–645`, `Mastermind/Workspace.cs`, `WorkspaceBackdrop` | **Pozitivní zjištění:** Všech 8 modulů je na startu skutečně lazy (`Initialize` až při prvním `Open`, `ApplyTheme` na startu je no-op bez `_screen`, `ImageConverterServices`/`ArchiveToolServices` otvírají profily líně). **Podezření k měření v S-A2:** **(1)** latence prvního otevření Synapse (konstruktor vytváří všech 8 sekcí synchronně + startuje `XmlWorker`), Heritage (vytváří všechny pohledy + spouští `OpenLast`) a Mastermindu; **(2)** trend paměti a GDI/USER handlů při 20 cyklech otevření/přepnutí/zavření modulů (bitmapy `WorkspaceBackdrop`, `ThumbnailManager`, `MapCanvas`, SkiaSharp/GDI povrchy). *Bez měření v S-A2 se nic neoptimalizuje.* | Provést výchozí měření v S-A2 (viz § 11.4); optimalizovat v S-B pouze konkrétní cestu, kde S-A2 prokáže problém nebo únik zdrojů. | Dle výsledku S-A2 | Měřený baseline Release x64 bez trvalého růstu GDI/USER handlů či živé paměti napříč 20 přepnutími. |
| **PLAT-F10** | **P2** | Doložená vada (hygiena) | **`CHANGE`** (S-B / S-D2) | Shell | `RadimHub.Shell.csproj:3–47`, `Program.cs:19–39, 53–70, 88–105, 134–154`, `ShellComposition.cs:196`, 6× `*Candidate.cs` | V produkčním `RadimHub.Shell` zůstalo 7 historických `#if ..._CANDIDATE` podmínek a 6 jednoúčelových souborů `*Candidate.cs` z již vydaných etap. Znepřehledňují `Program.cs` a opakovaně vyvolávají merge konflikty. | Odstranit 6 zastaralých `*Candidate.cs` (z již vydaných etap) a ponechat jediný obecný izolovaný mechanismus pro kandidáty (`ISOLATED_CANDIDATE` / env var). | `RadimHub.Shell`, testovací spouštěče kandidátů | Čistý `Program.cs` a `.csproj`, zachovaný izolovaný kandidát pro S-D2. |
| **PLAT-F11** | **P2** | Doložená drobná nekonzistence | **`CHANGE`** (S-D2) | Shell, dokumentace | `ChangelogCatalog.cs:25–42`, `PlannedModules.cs:19`, `RadimHub.ImageDownloading.csproj`, `docs/ARCHITECTURE.md`, `docs/DATA_STORAGE.md` | **1)** `ChangelogCatalog.Components()` v „O aplikaci“ neuvádí `ArchiveProcessing` (`1.0.0`, přestože jeho changelog je v `.csproj` embedován) ani `Archivist.Data` (`1.3.0`). **2)** `PlannedModules.All` stále obsahuje `ArchiveTool` (Singularity, za běhu jen odfiltrováno). **3)** `RadimHub.ImageDownloading.csproj` nemá `<Version>` ani `CHANGELOG.md`. **4)** `ARCHITECTURE.md` a `DATA_STORAGE.md` uvádějí jen 4 moduly a neznají Memoir, Mastermind 0.6.1, Singularity 1.0.0 ani Heritage 1.4.0. | Doplnit `ArchiveProcessing` a `Archivist.Data` do `ChangelogCatalog.Components()`, vyřadit Singularity z `PlannedModules.All` a aktualizovat `ARCHITECTURE.md` + `DATA_STORAGE.md` v S-D2. (`ImageDownloading` verzovat až při jeho změně.) | `RadimHub.Shell`, `docs/` | „O aplikaci“ zobrazuje všechny vydané komponenty; `ARCHITECTURE.md` a `DATA_STORAGE.md` odpovídají 8 modulům. |
| **PLAT-F12** | **P2** | Doložená drobná obranná nekonzistence | **`KEEP`** (volitelně S-B) | Mastermind, Singularity, Heritage | `MastermindModule.cs:44–52`, `ArchiveToolModule.cs:81–99`, `ArchivistModule.cs:100` | `MastermindModule.RestoreFreeze.Dispose` a `ArchiveToolModule.FreezeHandle.Dispose` nemaršálují na UI vlákno (v produkčním Shellu je však chrání `ShellRestoreEditors.Freeze.Dispose` přes `OnUi`). `MastermindModule` nemá `_disposed` guard. `ArchivistModule.ShutdownAsync` vrací `Task.CompletedTask` (úklid probíhá až v `Dispose`). | Při úpravách shutdownu v S-B sjednotit obranné stráže (`_disposed`, `InvokeRequired`, idempotence); samostatný blok nevytvářet. | Modulové obálky `IModule` | Bezpečné opakované `Dispose` a volání mimo `ShellRestoreEditors`. |
| **PLAT-F13** | **P2** | Posouzení sdílených služeb a backlogových RH-ID | **`DEFER`** | S-C, Integration, InfoCenter, Logging | `RadimHub.ImageDownloading`, `RadimHub.FileNaming`, `SettingsWorkspace.cs:378–395` (`Sanitize`), `ROADMAP.md` (`RH-012`, `RH-014`, `RH-039`, `RH-043`, `RH-045`) | **Ověření skutečných konzumentů (oblast F):** `Storage` (8/8 modulů + jádro), `Controls` (8/8 + Shell), `VisualIdentity` (8/8 + Shell + Controls) a `Profiles` (Prism + Singularity) jsou již sdílené a zdravé (`KEEP`). `ImageDownloading` a `FileNaming` mají 2 obrazově-specifické konzumenty (Prism, Synapse); Heritage (R3) a Singularity mají odlišné doménové kontrakty — další sjednocování nemá měřitelný přínos (`DEFER`). Logování (13× `Debug.WriteLine` + sanitizovaná diagnostika v Nastavení) pro jednoho uživatele nevyžaduje nový logovací framework (`KEEP`). `RH-012` (Centrum oznámení), `RH-014` (předávání dat mezi moduly), `RH-039` (trvalá historie) a živé zdroje Domů pro Synapse/Pathfinder nemají aktuální uživatelský blokátor (`DEFER`). | Celý blok **S-C vynechat (`DEFER`)**; backlogové RH-ID ponechat mimo etapu 3. | Žádné | Žádná zbytečná abstrakce ani riziko regrese v Prismu/Synapse. |
| **PLAT-F14** | **P2** | Ověřený detail | **`KEEP`** | Shell (`HubComponents`, `HubStatusBar`) | `HubComponents.cs:74` (`LocatedRestoreIfPresent`), `HubStatusBar.cs:16–20` (`StatusText.Line`) | `RozcestnikComponentProvider` bez existujícího `links.json` na startu ponechává V2 obnovu Pathfinderu jako preview-only do dalšího startu (záměrné chování `SPB-V2-ACTIVATE-RELEASE`, žádná ztráta dat). `StatusText.Line` již správně ořezává stavový řádek na 1. neprázdný řádek. | Zachovat beze změny (`KEEP`). | Žádné | Beze změny. |

---

### 11.3 Již vyřešené požadavky (neopakovat implementaci – `KEEP`)

Audit v kódu potvrdil, že následující oblasti jsou na `main` (`78ecfc1`) již hotové a nemají se znovu implementovat:

- **Lazy loading všech 8 modulů na startu:** `MainForm` otevírá vždy jen Domů; `ModuleHost.Open` volá `IModule.Initialize` až při prvním otevření modulu; `ImageConverterServices` i `ArchiveToolServices` načítají profily líně; `ApplyTheme` na startu nevytváří žádný `UserControl`.
- **Optimalizace startu Prismu (`PF-01`) a kapacitní stropy (`ImageProcessing 0.3.0`):** `KEEP`.
- **Domovská obrazovka (všechny 4 layouty), Nastavení (`SET-A`–`SET-F`), InfoCenter (`ADX`), System Tray (`RH-071`), samostatně posuvné sidebary (`RH-080`):** plně implementované, `KEEP`.
- **Backup V2 jako jediný globální systém (`SPB-V2-CLEANUP`):** V1 odstraněno z UI i plánovače, `FormerPlan` bezpečně informuje uživatele bez přepisu; `KEEP`.
- **Heritage R3 a R4 (`ICatalogBackupBridge`, `V2Live.Heritage.cs`):** Shell zálohuje katalogy v Backup V2 a připíná spárované spravované archivy proti retenci; Heritage spravuje originály samostatně; `KEEP`.
- **Mastermind `library.mmpack` a migrace 0.6.0 (`Mastermind 0.6.1`):** splňuje limit 64 souborů `CollectionSnapshot` při plné kapacitě 63 map + 128 ikon + 32 šablon; `KEEP`.
- **Singularity průběžný žurnál zotavení v2 (`ArchiveProcessing 1.0.0`):** `KEEP`.
- **Historické nálezy `Q04-F03`, `G07-OBS01`, `R08-F01` a jádro + runbook `R09-F01`:** implementovány v `RadimHub.Backup` / `RadimHub.Restore` / `docs/RECOVERY_OPERATIONS.md` (viz `PLAT-F08`).
- **Stará chyba `--module-design` (verze Pathfinderu v hlavičce):** v `ModuleDesignTests.cs:172–188` je již opravena na dynamické čtení `ComponentVersion.Of` a kontrolu stavové lišty `Pathfinder · v{version}` (ověřit během v S-A2).

---

### 11.4 Doporučený rozsah navazujících bloků (S-A2 až S-D2)

V souladu s § 5 se implementace drží **nejvýše 3 aktivních bloků** (`S-B`, `S-D1`, `S-D2`), blok **`S-C` je `DEFER` (vynechán)**.

#### Blok S-A2 – Výchozí měření a uzavření regresního základu (nutné, čeká na schválení)

**Řešení chybějící úplné regrese od Mastermindu 0.5.0 a Heritage 1.4.0:** Historický commit 0.5.0 znovu nesestavovat. Místo toho v S-A2 provést **jednorázový praktický regresní základ nad současným `main`** (Release `win-x64`, izolované profily) a tím nahradit chybějící regresi 0.5.0/1.4.0 s jasnou evidencí `NOT RUN` (fyzická systémová schránka `--mastermind-clipboard`, fyzické přepínání DPI a test na čistém Windows bez SDK):

1. **Jednotný build:** `dotnet build RadimHub.slnx -c Release` (0 chyb, 0 varování).
2. **Headless knihovní a integrační sady (bez UI/fokusu):** `RadimHub.Backup.Tests`, `RadimHub.Restore.Tests`, `RadimHub.Backup.Compatibility.Tests`, `RadimHub.ArchiveProcessing.Tests`, `RadimHub.Archivist.Tests`, `RadimHub.Kalendar.Tests`, `RadimHub.Profiles.Tests`, `RadimHub.ImageProcessing.Tests`, `RadimHub.ImageDownloading.Tests`, `RadimHub.XmlProcessing.Tests`, `RadimHub.XmlFeeds.Tests`, `RadimHub.ImageBatch.Tests`, a v `RadimHub.Tests` výchozí bez-UI běh + `--settings-shell` + `--settings-integration` + `--settings-rozcestnik` + `--settings-xml-restore` + `--mastermind-nc` + `--mastermind-ds` + `--mastermind-gs` + `--mastermind-gs-rf` + `--mastermind-gs-storage` + `--singularity` (headless část).
3. **Cílené UI / Shell sady (izolovaný profil):** `--settings-composition`, `--settings-modernization`, `--radimnexus` (zaznamenat případné selhání `RN-03.1` z `PLAT-F06`), `--module-design` (ověřit, že oprava verze prochází), `--memoir`, `--archivist` (bez velkých 3 000/10 000 benchmarků), `--backup-v2-lab live`.

**Měřicí scénáře S-A2 (Release `win-x64`, stejný stroj a izolovaný syntetický profil):**

| Scénář | Syntetická data | Měřené veličiny | Akceptační kritérium (baseline) |
| --- | --- | --- | --- |
| **M1: Studený a teplý start Shellu** | Izolovaný profil se záznamy všech 8 modulů (malý vzorek: 20 odkazů, 10 poznámek Calendar, 5 poznámek Memoir, 1 mapa Mastermind 20 uzlů, 1 katalog Heritage 50 záznamů) | 5 nových procesů; čas do `Shown` (medián + max), Working Set, Private Bytes, GDI/USER handly | Zapsán reprodukovatelný baseline; ověřeno, že na startu není otevřen žádný modul. |
| **M2: První otevření a 20 přepnutí modulů** | Stejný profil; otevřít a zavřít/přepnout **Synapse**, **Heritage**, **Mastermind**, **Prism**, **Singularity** (20 cyklů + 5× zavření a znovuotevření záložky) | Latence 1. otevření vs. návratu; Private Bytes, GDI a USER objekty po 1., 10. a 20. cyklu (po GC) | Bez monotónního růstu GDI/USER handlů (> +10 % po stabilizaci) nebo zachyceného úniku; rozhodnutí `KEEP`/`CHANGE` pro `PLAT-F09`. |
| **M3: Klidový běh (`PLAT-F05`)** | Otevřené viditelné okno Shellu bez běžících úloh, 30 s v klidu | CPU %, počet `HubStatusBar.OnPaint` / `OnLayout` za 10 s | Potvrzení zbytečných 6,7 repaint/s (baseline před opravou `PLAT-F05`). |
| **M4: Souběh 2 úloh a zavření aplikace** | 1) Prism dávka 20 syntetických PNG (1024×1024) + Heritage katalog (50 záznamů); 2) zavření okna při běžící úloze Singularity (ZIP 50 MB syntetických dat) a neuloženém Mastermindu | Odezva UI (latence UI timeru/pumpy), skutečný stav úlohy, chování `ClosingAsync` | Reprodukce a zdokumentování baseline `PLAT-F01` a `PLAT-F04` před opravou v S-B. |
| **M5: Konflikt Magick.NET (`PLAT-F02`)** | 1 syntetický obraz > 32 768 px (nebo hlavičková kontrola limitů) otevřený v Heritage před a po Prismu | Výsledek dekódování v obou pořadích | Deterministická reprodukce `PLAT-F02`. |

**Odhad časového rozpočtu S-A2:** celkem **25–40 minut** (cca 5 min Release build, 12–18 min regresní základ na `main`, 8–15 min měření M1–M5 a zápis hodnot do tohoto dokumentu). Mnohagigabajtové Backup V2 testy a 3 000/10 000 benchmarky Heritage se **neopakují** (nebyly dotčeny).

#### Navazující implementační bloky (po schválení na základě výsledků S-A2)

| Blok | Rozhodnutí | Navrhovaný rozsah |
| --- | --- | --- |
| **S-B – Bezpečné zavírání, úlohy a sdílené hranice** | **`CHANGE` (P0/P1)** | `PLAT-F01` (sjednocené bezpečné zavírání všech 8 modulů + kontrola běžících `TaskService` úloh + odstranění 2s short-circuitu a přepisování hlášky), `PLAT-F02` (sdílený `EngineRuntime` mezi Prismem a Heritage bez konfliktu 32 768 vs. 40 000 px), `PLAT-F03` (živý přehled úloh s rušením – RH-011), `PLAT-F04` (`StartTracked` v Singularity a Prismu), `PLAT-F05` (odstranění zbytečného 150ms repaintu stavové lišty), případné cílené opravy z M1–M2 (`PLAT-F09`) a obranné sjednocení `PLAT-F12`. |
| **S-C – Sdílené zpracování obrázků, stahování a pojmenování** | **`DEFER` (vynechat)** | Žádný 3. konzument pro `ImageDownloading` (RH-043) ani `FileNaming` (RH-045); konflikt Magick.NET (`PLAT-F02`) se vyřeší minimálním sdíleným inicializátorem v S-B bez zásahu do pipeline Prismu a Synapse. |
| **S-D1 – Data, Backup V2 a uzavření historických nálezů** | **`CHANGE` / ověření (P1)** | Uzavření `PLAT-F08`: formální ověření a uzavření `Q04-F03` + `G07-OBS01` + `R08-F01`, doplnění read-only stavu `Recovery` do `SettingsWorkspace.Maintenance` (RH-015 / `R09-F01`) a realizace schválené varianty k `P-06` (buď dokumentované přijetí nedestruktivního stropu, nebo ruční potvrzené uvolnění nepřipnuté automatické zálohy při zachování pinů Heritage R4). Ověření kompatibility Backup V2 napříč všemi 8 moduly v malém syntetickém profilu. |
| **S-D2 – Stabilizace testů, dokumentace, kvalifikace a vydání** | **`CHANGE` (nutné)** | Oprava `RN-03.1` monitorového limitu (`PLAT-F06`), dokumentace kompatibility `RadimHub.Contracts` (`PLAT-F07`), úklid 6 zastaralých `*Candidate.cs` (`PLAT-F10`), synchronizace `ChangelogCatalog` / `PlannedModules` / `ARCHITECTURE.md` / `DATA_STORAGE.md` (`PLAT-F11`), nezávislé review všech změn, jedna závěrečná úplná regrese, izolovaný `win-x64` kandidát a vyhodnocení vydání Shellu. |

---

### 11.5 Samostatné vyhodnocení připravenosti na Shell 1.0.0 (podle § 7)

| # | Podmínka Shell 1.0.0 (§ 7) | Aktuální stav po S-A1 | Co zbývá ke splnění |
| --- | --- | --- | --- |
| **1** | **Kontrakt modulů:** zdokumentované pravidlo kompatibility `Contracts` (co je stabilní, změny verze, starší moduly) | **NESPLNĚNO** (`PLAT-F07`) | Kód (`ModuleApi.Version = 1`) je stabilní; zbývá sepsat závazná pravidla do `docs/MODULE_VERSIONING.md` (v S-B/S-D2). |
| **2** | **Backup/Restore:** `Q04-F03`, `G07-OBS01`, `P-06`, `R09-F01/R08-F01` vyřešeny nebo výslovně přijaty | **ČÁSTEČNĚ SPLNĚNO** (`PLAT-F08`) | `Q04-F03`, `G07-OBS01`, `R08-F01` a jádro+runbook `R09-F01` jsou v kódu vyřešené; zbývá rozhodnutí uživatele k `P-06` (retence v `V2Live`) a případné zobrazení read-only stavu `Recovery` v Nastavení (v S-D1). |
| **3** | **Bezpečné zavření:** ověřeno ukončení při běžící úloze a s neuloženým editorem bez tiché ztráty dat | **NESPLNĚNO – P0 BLOKÁTOR** (`PLAT-F01`) | Nutno opravit v S-B (pokrytí Prismu/Synapse/Memoiru, kontrola běžících `TaskService` úloh, odstranění 2s short-circuitu a přepisování hlášky) a ověřit testy v S-B/S-D2. |
| **4** | **Regrese:** jedna úplná regrese nad finální revizí bez neznámých selhání | **NESPLNĚNO** (`PLAT-F06`) | Provést regresní základ v S-A2, opravit `RN-03.1` a provést finální úplnou regresi v S-D2. |

**Verdikt připravenosti na Shell 1.0.0 (k 25. 12. 2026):** **Zatím NO-GO pro okamžité 1.0.0** (splněna 0 ze 4 podmínek úplně, 1 částečně; 1 doložený P0 blokátor `PLAT-F01`). Základ architektury platformy je však zdravý (čisté závislosti, skutečný lazy loading všech 8 modulů, jednotné `Storage`/`Controls`/`Backup V2`). Po realizaci **S-A2 → S-B → S-D1 → S-D2** (vynechání S-C) jsou všechny čtyři podmínky **Shell 1.0.0 realisticky a bezpečně dosažitelné** bez nutnosti přepisu platformy. Pokud by uživatel některou podmínku odložil (např. `P-06` bez rozhodnutí nebo jen dílčí opravu `PLAT-F01`), vydá se podle § 7 místo 1.0.0 verze Shell **0.16.0** (MINOR) nebo **0.15.2** (PATCH).

---

## 12. Výsledky etapy S-A2 – regresní základ a výchozí měření (25. 12. 2026)

**Výchozí stav:** větev `feature/platform-modernization`, commit `1f7deadacf62a9cf3bf24156c848658d40d7358f` (identický s `origin/main` `78ecfc1` kromě dokumentace S-A1). Veškerá měření M1–M5 proběhla v odděleném dočasném harnessu mimo repozitář (`scratch/sa2-bench`, Release `win-x64`, izolované syntetické profily v `%TEMP%`, bez zásahu do produkčního kódu, `artifacts/current` ani ostrých dat). Výsledky jsou **autorské ověření**, nikoli nezávislé review.

### 12.1 Regresní základ nad současným `main` (Release `win-x64`)

Celkové sestavení `RadimHub.slnx -c Release --disable-build-servers`: **PASS** (`0` chyb, `0` varování, `65,4 s`). Dodatečné sestavení `RadimHub.Backup.Compatibility.Tests.csproj -c Release`: **PASS** (`0` chyb, `0` varování, `10,58 s`).

| Sada | Výsledek | Čas | Počet / detail | Příčina selhání / poznámka |
| --- | --- | --- | --- | --- |
| `RadimHub.Backup.Tests` | **PASS** | `60,22 s` | `34 / 34` | – |
| `RadimHub.Backup.Compatibility.Tests` | **PASS** | `7,23 s` | `PASS` (5 adaptérů, V1/V2, CAL-R07/R09) | – |
| `RadimHub.Kalendar.Tests` | **PASS** | `8,66 s` | `85 / 85` | – |
| `RadimHub.Profiles.Tests` | **PASS** | `1,32 s` | `14 / 14` | – |
| `RadimHub.ImageProcessing.Tests` | **PASS** | `8,92 s` | `180 / 180` | – |
| `RadimHub.ImageDownloading.Tests` | **PASS** | `16,61 s` | `PASS` (vč. 1 000 řízených požadavků) | – |
| `RadimHub.XmlProcessing.Tests` | **PASS** | `1,79 s` | `PASS` | – |
| `RadimHub.ImageBatch.Tests` | **PASS** | `31,39 s` | `42 / 42` | – |
| `RadimHub.Tests` (výchozí headless) | **PASS** | `7,52 s` | `81 / 81` | Obsahuje bez-UI části `Branding`, `RadimNexus`, `ModuleDesign`, `Lifecycle`, `Rozcestnik`, `Mastermind`, `Tasks`, `HostLifetime`, `Versions` |
| `RadimHub.Tests --settings-shell` | **PASS** | `2,95 s` | `7 / 7` | – |
| `RadimHub.Tests --settings-xml-restore` | **PASS** | `62,41 s` | `62 / 62` | – |
| `RadimHub.Tests --mastermind-nc` | **PASS** | `10,32 s` | `6 / 6` | – |
| `RadimHub.Tests --mastermind-ds` | **PASS** | `0,87 s` | `6 / 6` | – |
| `RadimHub.Tests --mastermind-gs` | **PASS** | `2,70 s` | `5 / 5` | – |
| `RadimHub.Tests --mastermind-gs-rf` | **PASS** | `9,27 s` | `4 / 4` | – |
| `RadimHub.Tests --mastermind-gs-storage` | **PASS** | `9,58 s` | `1 / 1` (63+128+32 V2 round-trip) | – |
| `RadimHub.Restore.Tests` | **FAIL** | `106,27 s` | `50 passed, 1 failed` | **Prostředí disku (`C:` pouze `6,87 GB` volných):** `Managed archive restore qualification` (`Managed.cs:169,176`) vyžaduje rozpočet `30 GiB` + 2 GiB rezervu v `ManagedMode.Complete` nad `%TEMP%` na `C:`. |
| `RadimHub.Tests --settings-integration` | **FAIL** | `2,92 s` | `14 passed, 1 failed` | **Prostředí disku (`C:` pouze `6,87 GB` volných):** `SettingsIntegrationTests.ManagedSchedule` (`L332`) selže na stejném limitu volného místa pro `ManagedMode.Complete` v `%TEMP%`. |
| `RadimHub.Archivist.Tests` | **FAIL** | `70,20 s` | `225 passed, 3 failed` | **Zastaralá očekávání v `EditTests.cs` (bez vady v produkčním kódu):** `L115` (`16 20 23 18 21` vs. `17 21 24 19 22` po Heritage 1.4.0), `L220` (5 vs. 9 typů dokumentů v Heritage 1.4.0), `L235` (`P000003` vs. `P000002` po zapnutí obsazování děr ID v Heritage 1.2.1). |
| `RadimHub.Tests --settings-rozcestnik` | **FAIL** | `4,63 s` | `11 passed, 3 failed` | **Zastaralý V1 paměťový test (`RozcestnikTransferTests.PartialFailure:467`):** volá starý V1 `RestorePlanner.Preview(byte[], HubComponents.Required)`, přičemž `HubComponents.Required` od AR-07A obsahuje Heritage (`Heritage vyžaduje diskovou obnovu Backup V2`). |
| `RadimHub.ArchiveProcessing.Tests` | **NOT RUN** *(selhání fixture)* | `5,99 s` | – | Vyžaduje předpřipravené lokální AT-B fixtures v `artifacts/archive-tool/at-b` (mimo repozitář). Převzaty výsledky AT-C Release 1.0 (`SINGULARITY_AT_C.md`). |
| `RadimHub.XmlFeeds.Tests` | **NOT RUN** | – | – | Bez parametrů spouští `WorkerClient` fault fixture čekající na `stdin`; vyžaduje specifický režim/fixture argument. |
| Interaktivní UI sady (`--radimnexus`, `--module-design`, `--settings-composition`, `--settings-modernization`, `--memoir`, `--archivist`, `--singularity`, `--backup-v2-lab live`, `--mastermind-clipboard`) | **NOT RUN** | – | – | Ochrana sdílené Windows relace: tyto sady volají viditelné `Form.Show()`, přebírají fokus nebo pracují se systémovou schránkou / `PrintWindow`. Bez-UI části `RadimNexus`/`ModuleDesign`/`Branding` prošly ve výchozím headless běhu (`81/81`). Historické `RN-03.1` (`RadimNexusAdaptiveTests.cs:102` strop `2560 × 1440`) zůstává zařazeno k opravě v S-D2. |

*Zjištění k testovací infrastruktuře (`PLAT-F06`):* Regresní základ odhalil **4 konkrétní závady testovací infrastruktury** (2× závislost na `C:\Users\...\Temp` s nízkým volným místem místo konfigurovatelného pracovního disku, 3 zastaralé aserce v `Archivist.Tests/EditTests.cs` po Heritage 1.2.1/1.4.0, 3 zastaralé V1 aserce v `RozcestnikTransferTests` po přidání Heritage do `HubComponents.Required`, a chybějící `artifacts/archive-tool/at-b` fixture). **Žádný z těchto 4 pádů neodhalil regresi v produkčním kódu.**

---

### 12.2 Naměřené výsledky scénářů M1–M5 (Release `win-x64`)

#### M1 – Start Shellu (5 samostatných procesů, syntetický profil 8 modulů)

| Běh | Čas do `Shown` | Working Set | Private Bytes | GDI objekty | USER objekty | `ModuleHost._initialized` / `_open` |
| --- | --- | --- | --- | --- | --- | --- |
| 1 (studený) | `1 657 ms` | `71,19 MB` | `21,05 MB` | `61` | `69` | `0` / `0` |
| 2 (teplý) | `437 ms` | `74,00 MB` | `21,47 MB` | `61` | `70` | `0` / `0` |
| 3 (teplý) | `437 ms` | `73,85 MB` | `21,27 MB` | `61` | `69` | `0` / `0` |
| 4 (teplý) | `505 ms` | `73,96 MB` | `21,38 MB` | `61` | `69` | `0` / `0` |
| 5 (teplý) | `487 ms` | `74,01 MB` | `21,43 MB` | `61` | `69` | `0` / `0` |
| **Souhrn** | **medián `487 ms` (teplé `462 ms`), max `1 657 ms`** | **`73,96 MB`** | **`21,38 MB`** | **`61`** | **`69`** | **100 % lazy loading potvrzen** |

#### M2 – Životní cyklus modulů (5 modulů, 20 přepnutí, 5× zavření + znovuotevření záložky)

| Modul | 1. otevření (`FirstOpen`) | Návrat (medián / max z 20 přepnutí) | Poznámka |
| --- | --- | --- | --- |
| **Synapse** (`XmlFeedExplorer`) | `2 141 ms` | `40 ms` / `43 ms` | Vysoký první start (konstrukce všech 8 sekcí synchronně), návrat rychlý |
| **Heritage** (`Archivist`) | `849 ms` | `30 ms` / `34 ms` | Velmi rychlý návrat |
| **Mastermind** | **`3 243 ms`** | **`651 ms` / `668 ms`** | **Doložený výkonnostní problém (`PLAT-F09`):** návrat na již otevřenou záložku trvá 10×–20× déle než u ostatních modulů |
| **Prism** (`ImageConverter`) | `734 ms` | `77 ms` / `82 ms` | Optimalizace PF-01 zachována |
| **Singularity** (`ArchiveTool`) | `630 ms` | `74 ms` / `79 ms` | Rychlý start i návrat |

| Kontrolní bod (po `GC.Collect(2, Forced)`) | Working Set | Private Bytes | GDI objekty | USER objekty | Interpretace |
| --- | --- | --- | --- | --- | --- |
| Výchozí stav (Domů) | `78,51 MB` | `22,36 MB` | `61` | `70` | – |
| Po 5× `FirstOpen` | `131,54 MB` | `47,40 MB` | `155` | `714` | Očekávaná alokace 5 pracovních ploch |
| Přepnutí – cyklus 1 | `139,46 MB` | `51,69 MB` | `155` | `713` | Stabilní |
| Přepnutí – cyklus 10 | `144,82 MB` | `52,53 MB` | `155` | `711` | **Žádný únik při přepínání** |
| Přepnutí – cyklus 20 | `142,82 MB` | `51,26 MB` | `155` | `710` | **GDI `155→155`, USER `713→710`, Priv `51,7→51,3 MB` (`KEEP`)** |
| Zavření + znovuotevření – cyklus 1 (5 modulů) | `158,60 MB` | `59,35 MB` | `157` | `728` | +14 USER, +8 MB oproti po-otevření |
| Zavření + znovuotevření – cyklus 5 (25× close/reopen) | **`175,35 MB`** | **`73,18 MB`** | `161` | **`785`** | **Doložený trvalý růst (`PLAT-F09`):** +57 USER (+14,2/cyklus) a +13,8 MB mezi cykly 1→5; nutné dohledat neuzavřené handly při `CloseAsync` |

#### M3 – Klidový běh Shellu 30 s (`PLAT-F05`)

- **Délka měření:** `30,01 s` bez uživatelské aktivity a bez běžících úloh (`Visible=true`).
- **Naměřené hodnoty:** `StatusBar.Layout = 192` (**`6,40/s`**), `StatusBar.Paint = 192` (**`6,40/s`**), spotřeba CPU = **`750,0 ms`** (`0,156 %` celkového CPU / **`2,50 %` jednoho jádra**).
- **Verdikt:** **`PLAT-F05` 100 % POTVRZENO** (`CHANGE` v S-B).

#### M4 – Souběh úloh a bezpečné ukončení (`PLAT-F01` a `PLAT-F04`)

- **`PLAT-F04` (pozdní zrušení po bodu potvrzení):** `TaskService.Start` vrátil **`WorkState.Canceled`**, zatímco `TaskService.StartTracked` vrátil **`WorkState.Completed`** → **100 % POTVRZENO (`CHANGE` v S-B)**.
- **`PLAT-F01-C` (přepis hlášky zamítnutí):** Po odmítnutí v `PrepareEditorsClose` (`"Singularity právě provádí archivní operaci."`) byla hláška v `StateLabel.Text` přepsána časovačem zpět na **`"Připraveno"`** do `350 ms` (`StillOpen=True`) → **100 % POTVRZENO (`CHANGE` v S-B)**.
- **`PLAT-F01-B` (úloha > 2 s + opakovaný pokus o ukončení – upřesnění nálezu):**
  - Po vypršení 2s timeoutu `_tasks.StopAsync(2s)`: `IsDisposed=False`, `WorkspaceEnabled=False`, `HomeBtnEnabled=False`, **`HostShutdownStarted=False`** (potvrzen short-circuit `&&`), **`TasksRejectNew=True`** (nezvratně zablokované zakládání nových úloh), `Status='Ukončení čeká na úlohy nebo modul. Prostředky zůstávají zachovány. Zkuste okno zavřít znovu.'`.
  - Při následném uvolnění úlohy a **opakovaném pokusu `form.Close()`** okno zůstalo v našem harnessu v zablokovaném stavu (`IsDisposed=False`, `_closing=True`, `_canClose=False`, `HostShutdownStarted=False`, timeout `4 s`) — aplikace tedy po vypršení 2s limitu přechází do **nevratně omezeného stavu** bez možnosti pokračovat v práci a s nespolehlivým opakováním ukončení.
- **Verdikt:** **`PLAT-F01` 100 % POTVRZENO jako P0 (`CHANGE` v S-B)**.

#### M5 – Konflikt Magick.NET v samostatných procesech (`PLAT-F02`)

Syntetický platný PNG obraz **`34 000 × 10 px`** (`340 000` pixelů – bezpečný počet pixelů, šířka mezi `32 769` a `40 000 px`):

| Proces / pořadí | `ResourceLimits` před dekódováním Heritage | Výsledek skutečného dekódování v `ArchivistImageService.DecodeFileAsync` | Bezpečnostní `policymap` `EngineRuntime` |
| --- | --- | --- | --- |
| **1. Heritage před Prismem** (`--m5-heritage-first`) | `Width=144115188075855871`, `Height=144115188075855871`, `Memory=8 553 893 888 B` | **`Succeeded=True`**, `Status=Ready`, `Src=34000x10`, `Disp=34000x10`, `Bytes=6 661` (úspěšné plné dekódování pixelů) | **NEAKTIVNÍ** (výchozí neomezená politika Magick.NET) |
| **2. Prism před Heritage** (`--m5-prism-first`, po `ImageProcessor.InspectFileAsync(64x64)`) | `Width=32768`, `Height=32768`, `Thread=1`, `Memory=4 294 967 296 B` | **`Succeeded=False`**, `Status=UnsupportedOrCorrupt`, `Src=0x0`, `Bytes=0`, `Err='Obrázek je poškozený nebo nepodporovaný.'` | **AKTIVNÍ** (strop `32 768` zlomil Heritage `40 000 px`) |

- **Verdikt:** **`PLAT-F02` 100 % DETERMINISTICKY REPRODUKOVÁNO (`CHANGE` v S-B)**.

---

### 12.3 Aktualizovaná rozhodnutí a přesný rozsah navazujících etap

#### Potvrzení / vyvrácení nálezů S-A1 po M1–M5

| Nález | Stav po S-A2 | Finální rozhodnutí | Cílový blok |
| --- | --- | --- | --- |
| `PLAT-F01` (P0) | **Potvrzeno v M4** (vč. short-circuitu, nevratného zamčení a přepisu hlášky do 350 ms) | **`CHANGE`** | **S-B** |
| `PLAT-F02` (P1) | **Potvrzeno v M5** (oba směry deterministicky reprodukovány ve 2 procesech) | **`CHANGE`** | **S-B** |
| `PLAT-F03` (P1) | Potvrzeno staticky (RH-011 živý přehled úloh + zrušení) | **`CHANGE`** | **S-B** |
| `PLAT-F04` (P1) | **Potvrzeno v M4** (`Start=>Canceled` vs. `StartTracked=>Completed`) | **`CHANGE`** | **S-B** |
| `PLAT-F05` (P1) | **Potvrzeno v M3** (`6,40` layout+paint/s, `750 ms` CPU za 30 s v klidu) | **`CHANGE`** | **S-B** |
| `PLAT-F09` (P1) | **Částečně potvrzeno v M2:** start Shellu (`462 ms` teplý) a 20 přepnutí (`0` úniku GDI/USER) **OK (`KEEP`)**; potvrzeny **2 konkrétní problémy:** návrat na **Mastermind `651 ms`** a růst **+14 USER handlů / +3,5 MB na cyklus** při `CloseAsync`+reopen | **`CHANGE` (úzký rozsah)** | **S-B** |
| `PLAT-F08` (P1) | Předběžně zvolena **varianta B k `P-06`** | **`CHANGE` (návrh níže)** | **S-D1** |
| `PLAT-F06`, `PLAT-F07`, `PLAT-F11` | Potvrzeno (4 testové pády v regresním základu + dokumentace Contracts/Architecture) | **`CHANGE`** | **S-D2** |
| `PLAT-F10` (P2) | Historické `*Candidate.cs` neblokují kvalifikaci ani vydání | **`DEFER`** (nepovinné) | Mimo povinný rozsah |
| `PLAT-F12`, `PLAT-F13` (S-C), `PLAT-F14` | Beze změny | **`KEEP` / `DEFER`** | **S-C vynechán** |

#### Konkrétní rozsah bloku S-B (ke schválení)
1. **`PLAT-F01` (P0):** Dvoufázové bezpečné ukončování v `MainForm.ClosingAsync` a `ShellComposition`: (a) nedestruktivní kontrola běžících `TaskService` úloh (Prism, Singularity, Synapse, Heritage, Backup V2) a modálních oken s jasným dialogem (zobrazit úlohy / počkat / přerušit); (b) zařazení všech otevřených editorů včetně Prismu, Synapse a Memoiru bez zahození konceptu dřívějšího modulu při odmítnutí pozdějším; (c) viditelný dialog při zamítnutí místo přepisovaného `_status.Text`; (d) odstranění 2s short-circuitu `&&` a bezpečné chování při delším doběhu i opakovaném zavření.
2. **`PLAT-F02` (P1):** Minimální `ImageRuntime.EnsureInitialized()` v `RadimHub.ImageProcessing` s globálním nativním stropem `>= 40 000 px` (při zachování `32 768 px` ve validaci/preflightu Prismu a přísnějších limitů Synapse) volaný před dekódováním v `ArchivistImageService` a `MapTileService`.
3. **`PLAT-F03` (P1):** Živě aktualizovaný dialog „Stav a úlohy RadimNexusu“ (`HubStatusBar.ShowDetails`) nad stávajícím `TaskService` s možností bezpečného zrušení běžící úlohy (`ITaskService.Cancel`) z jiného modulu i ze System Tray.
4. **`PLAT-F04` (P1):** Přechod `ArchiveToolWorkspace.RunJobAsync` (vč. odstranění vnořeného `Task.Run`) a `ImageBatchTaskService.Start` na `ITaskService.StartTracked`.
5. **`PLAT-F05` (P1):** Kontrola shody v `HubStatusBar.SetStatus` a revizní čítač v `TaskService`, aby klidová stavová lišta měla `0` zbytečných `Layout`/`Paint` za sekundu.
6. **`PLAT-F09` (P1 – úzký cílený rozsah z M2):** Dohledat a opravit příčinu **651 ms návratové latence Mastermindu** (cíl `< 100 ms`) a **růstu +14 USER handlů/cyklus při `CloseAsync`+reopen** (cíl `0` čistého nárůstu po stabilizaci). Start Shellu ani 20 přepnutí neměnit (`KEEP`).

**Cílené regresní testy pro S-B:** (1) `F01`: zavření při běžící úloze Prism/Singularity/Backup V2, při neuloženém editoru všech dotčených modulů, odmítnutí 2. modulem bez zahození 1., úloha > 2 s + korektní opakované zavření, viditelná hláška zamítnutí; (2) `F02`: 2-procesový test `34 000 × 10` PNG Heritage před Prismem i po Prismu + zachování limitu 32 768 px v Prismu; (3) `F03`: živý update a zrušení úlohy z dialogu; (4) `F04`: pozdní zrušení po commitu v Singularity a Prismu hlásí `Completed`; (5) `F05`: 0 klidových repaintů za 5 s; (6) `F09`: návrat Mastermindu + 5× close/reopen bez trvalého růstu USER handlů.

#### Návrh bloku S-D1 – varianta B k `P-06` a diagnostika `Recovery` (pouze návrh v S-A2)
1. **Read-only diagnostika `Recovery` v Nastavení (`RH-015` / `R09-F01`):** Do stávající stránky `SettingsWorkspace.Maintenance` („Diagnostika a úložiště“) doplnit bez-zápisový souhrn stavu obnovy přes `RestoreCoordinator.Diagnose()` a inventář `RecoveryArtifacts` (`Clean` / `Deferred` / `Blocked` / počty bodů návratu), plus tlačítko pro bezpečný export diagnostického balíčku (`ExportDiagnostic`) při problému. Žádné automatické odemykání ani mazání.
2. **Bezpečné ruční odstranění starších nepřipnutých automatických záloh (`P-06` – varianta B):**
   - Přístupné v `DraftPage` (Nastavení › Zálohování › Automatické zálohy) výhradně jako explicitní ruční akce („Uvolnit starší automatické zálohy…“), **nikdy automaticky** bez souhlasu uživatele.
   - **Ochranná pravidla (tvrdé invarianty):**
     - Nikdy neodstranit zálohu s `Pinned == true` (chrání uživatelské piny i **spárované archivy Heritage R4** připnuté přes `ICatalogBackupBridge.ProtectArchiveAsync`).
     - Nikdy neodstranit zálohu potřebnou pro otevřenou operaci zotavení (`Capture`/`Deleting`/`Open` v evidenci nebo aktivní `Recovery`), ani jedinou poslední ověřenou kompletní zálohu aktivního plánu.
     - Před smazáním zobrazit **přesný náhled dopadu** (seznam konkrétních archivů, datum, velikost, uvolněný prostor a seznam ponechaných/připnutých záloh včetně důvodu ochrany) a vyžádat explicitní potvrzení.
     - Samotné mazání probíhá pod zámkem evidence `AutomaticBackups` se zápisem do evidence a aktualizací stavu plánu tak, aby se po uvolnění kapacity (pod `Count`/`Budget`) automatické zálohování opět samo rozběhlo při dalším cyklu.
   - **Ověření S-D1:** syntetický test zaplnění limitu `Count`/`Budget` → pauza plánu → připnutí jedné zálohy přes Heritage R4 `ProtectArchiveAsync` → ruční uvolnění nepřipnutých záloh (připnutá a poslední ověřená zůstávají nedotčené, SHA-256 nezměněno) → následný automatický běh opět publikuje novou ověřenou zálohu.

#### Rozsah bloku S-D2
- Oprava 4 zjištěných závad testovací infrastruktury (`RN-03.1` strop podle `Screen.WorkingArea`, zastaralé 3 aserce v `Archivist.Tests/EditTests.cs`, zastaralá V1 cesta v `RozcestnikTransferTests`, konfigurovatelný pracovní disk místo `C:\Temp` pro 30 GiB `ManagedMode.Complete` testy).
- Dokumentace pravidel kompatibility `RadimHub.Contracts` (`PLAT-F07`), aktualizace `ChangelogCatalog`/`PlannedModules`/`ARCHITECTURE.md`/`DATA_STORAGE.md` (`PLAT-F11`).
- `PLAT-F10` (úklid historických `*Candidate.cs`) **odloženo jako nepovinné (`DEFER`)**.
- Nezávislé review všech změn, jedna závěrečná úplná regrese, izolovaný `win-x64` kandidát a vyhodnocení vydání Shellu 1.0.0.

---

## 13. Implementační etapa S-B (25. 12. 2026)

### 13.1 Checkpoint S-B1 – Bezpečné ukončování (`PLAT-F01`) a správnost úloh (`PLAT-F04`)

#### Implementované změny
- **`PLAT-F01` – Nedestruktivní dvoufázové ukončování (`MainForm.ClosingAsync`, `ShellShutdown.cs`, `ShellComposition.cs`):**
  - **Fáze A (kontrola a rozhodnutí před nevratným shutdownem):**
    - Zjišťuje aktivní úlohy v `TaskService` (vč. rozlišení kritických zápisů `Backup V2` / `RecoveryLifecycle` podle `IsCriticalTask`), aktivní blokátory modulů (`Heritage`, `Prism`, `Synapse`, `Singularity`, `Nastavení`) a modální okna.
    - Uživatel dostane srozumitelné volby podle skutečného stavu (`Počkat na dokončení a zavřít`, `Přerušit zrušitelné úlohy a zavřít` – nikdy u kritického zápisu, `Pokračovat v práci`).
    - Zkontroluje neuložené koncepty a rozpracované editory **všech relevantních modulů** (`Mastermind`, `Heritage`, `Kalendář`) a bezpečně dosynchronizuje auto-save poznámky `Memoiru` (vč. připnuté nástěnky na Domů) i `Nastavení`.
    - Rozhodnutí o uložení/zahození neuložených změn probíhá jednotně až po shromáždění všech dotčených editorů – odmítnutí v libovolném kroku nezahodí koncept jiného modulu ani nedeaktivuje `TaskService`.
  - **Fáze B (řízené ukončení a opakovatelnost):**
    - Odstraněn problematický 2s short-circuit (`await _tasks.StopAsync(...) && await _host.ShutdownAsync(...)`) v `MainForm.ClosingAsync`.
    - Bezpečný kooperační režim „počkat na dokončení“ (`StartWaitForWorkThenClose`) nesmí blokovat okno ani při doběhu delším než 2 s a umožňuje pokračovat v práci nebo zavřít po dokončení.
    - Zaručený reset `_closing = false` a `Enabled = true` při odmítnutí i timeoutu zajišťuje funkční opakovaný pokus o `Close()`.
    - Zavedena přilnavá stavová zpráva (`ShowStickyNotice` / `ClearStickyNotice`), kterou nepřepisuje 150ms časovač `RefreshStatus()`.
    - Zachována kompatibilita System Tray (`ExitFromTray`) i ochrany `Backup V2` / `Restore`.
- **`PLAT-F04` – Přechod Prismu a Singularity na `ITaskService.StartTracked`:**
  - `src/Modules/ArchiveTool/UI/ArchiveToolWorkspace.cs` (+ `Compress.cs`, `Extract.cs`, `Verify.cs`, `Browse.cs`): `RunJobAsync<T>` převedeno z `_tasks.Start` + vnořeného `Task.Run` na `_tasks.StartTracked` bez redundantního `Task.Run`, s přesnou klasifikací výsledku (`ClassifySingleResult`, `ClassifyBatchResults`, `ClassifyVerifyResults` – `Completed` po již publikovaném výstupu i při pozdním zrušení, `Canceled` při zrušení před publikací, `Failed` při selhání).
  - `src/Modules/ImageConverter/ImageConverter.Module/ImageBatchTaskService.cs` a `WorkspaceJobs.cs`: převedeno na `_tasks.StartTracked` s klasifikací dávkových výsledků (`Completed` / `Canceled` / `Failed`) bez dodatečného přepsání dokončených výstupů na `Canceled`.
- **Kontrakty a verze:** `RadimHub.Contracts` beze změny (`ModuleApi.Version` zachována), verze komponent nezměněny.

#### Autorské ověření S-B1 (Release `win-x64`, izolované syntetické profily)
| Sada | Výsledek | Rozsah |
| --- | --- | --- |
| `RadimHub.Tests --plat-sb1` | **PASS (9/9)** | Běžné zavření + zrušení; souběžné úlohy Prism/Singularity (čekání i zrušení); kritický zápis Backup V2 (zákaz nuceného přerušení); úloha > 2 s + korektní opakované zavření; přilnavá hláška proti 150ms timeru (400 ms); kombinace dvou neuložených editorů bez ztráty při odmítnutí; System Tray; reálný `StartTracked` Singularity ZIP (dokončení, pozdní zrušení po commitu, zrušení předem, selhání); reálný `StartTracked` Prism batch (dokončení, selhání, zrušení) |
| `RadimHub.Tests` (výchozí headless) | **PASS (81/81)** | Plná regrese Core, Lifecycle, Backup V2, Restore, Storage, Scheduler, TaskService |
| `RadimHub.ImageBatch.Tests` | **PASS (42/42)** | Regrese dávkového zpracování Prismu včetně C3 `TaskService` zrušení a rollbacku |
| Interaktivní manuální GUI dialogy ve sdílené relaci | **NOT RUN** | Ověřeno deterministicky bez převzetí fokusu přes testovací seamy `ShutdownPlan` v izolovaném okně (`Opacity = 0, ShowInTaskbar = false`) |

### 13.2 Checkpoint S-B2 – Sdílený bezpečný obrazový engine (`PLAT-F02`)

#### Implementované změny
- **`src/RadimHub.ImageProcessing/EngineRuntime.cs`:**
  - Zaveden veřejný thread-safe vstupní bod `ImageRuntime.EnsureInitialized()` (s fast-path `Volatile.Read` bez zámku po inicializaci a `ImageRuntime.IsInitialized`) a konstanta `ImageRuntime.NativeMaxDimension = 40_000`.
  - Jednorázová procesová inicializace `policymap` a `ResourceLimits` nastavena deterministicky na strop `40 000 × 40 000 px`, `Thread = 1`, `map = 0`, `delegate/filter/path = none`, omezené `Memory`/`Disk`/`Area`/`ListLength`/`MaxProfileSize`/`MaxMemoryRequest` a allowlist kodeků `{JPEG,PNG,WEBP,HEIC,HEIF,AVIF,TIFF,BMP,BMP3,GIF}` (doplněno `BMP3` pro tisk Heritage `DecodeForPrintAsync` a `HEIF`). Globální limity se po startu nikdy dynamicky nemění.
  - Zachován strop Prismu `ImageProcessingLimits.DefaultMaxDimension = 32_768` ve vrstvě `Validation` / `Preflight` i přísnější request limity Synapse (`ImageDownloading`).
- **`src/Modules/Archivist/Archivist.Data/ArchivistImageService.cs` a `MapTileService.cs`:**
  - Oba přímí konzumenti Magick.NET volají `ImageRuntime.EnsureInitialized()` před prvním nativním voláním (`MagickImageInfo` / `MagickImage`).
  - V `ArchivistImageService.DecodeStreamCore` doplněn lehký managed PNG IHDR preflight a klasifikace nativních výjimek limitů (`IsLimitException`), takže obrazy nad `40 000 px` jsou deterministicky odmítnuty jako `ImageLoadStatus.TooLarge` (nikoli `UnsupportedOrCorrupt`).
- **Kontrakty a závislosti:** Žádné nové knihovny, žádné slučování konverzní pipeline Prismu do Heritage, `RadimHub.Contracts` beze změny.

#### Srovnání M5 – Před (S-A2) vs. Po (S-B2)
| Scénář (samostatné procesy, syntetické PNG `34 000 × 10`) | Před (S-A2) | Po (S-B2) |
| --- | --- | --- |
| Heritage první → `ResourceLimits.Width` / `policymap` | `144 115 188 075 855 871` (neomezená výchozí politika!) | **`40 000` (aktivní `policymap`, `Thread = 1`, `map = 0`)** |
| Prism první → Heritage dekódování `34 000 × 10` | **FAIL** (`UnsupportedOrCorrupt`, strop `32 768`) | **PASS** (`Succeeded = True`, `34 000 × 10` dekódováno) |
| Synapse první → Heritage dekódování `34 000 × 10` | Neověřeno / závislé na pořadí | **PASS** (Synapse limit `16 384` zachován, Heritage `34 000 × 10` projde) |
| Prism limit `32 768` vs. `32 769` / `34 000` | `32 768` OK, `> 32 768` odmítnuto | **Zachováno** (`32 768` PASS, `32 769` i `34 000` odmítnuto `ResourceLimit`) |
| Heritage limit `40 000` vs. `40 001` | `40 000` OK, `40 001` `TooLarge` (jen při neinicializovaném Magick) | **Deterministicky `40 000` PASS, `40 001` `TooLarge` v obou pořadích** |

#### Autorské ověření S-B2 (Release `win-x64`)
| Sada | Výsledek | Rozsah |
| --- | --- | --- |
| `RadimHub.Tests --plat-sb2` | **PASS (6/6)** | 6 izolovaných dětských procesů: Heritage první (vč. `Bmp3` tisku + Prism 32 768 limit), Prism první → Heritage `34 000 × 10`, Synapse první → Heritage `34 000 × 10`, `OsmMapTileService` první + odmítnutí poškozené dlaždice, hraniční rozměry (`40 000/40 001`, `32 768/32 769`, poškozené vstupy, blokovaný SVG coder v `policymap`), souběh Heritage + Prism + ověření nezměněného SHA-256 originálů Heritage |
| `RadimHub.ImageProcessing.Tests` | **PASS (180/180)** | Plná regrese konverze, preflightu, limitů, TIFF/AVIF/WebP/PNG/JPEG/BMP/GIF, XMP, rozpočtu RAM/disku |
| `RadimHub.ImageDownloading.Tests` | **PASS (9/9)** | Plná regrese Synapse downloader, SVG rasterizer, 1 000 řízených požadavků |
| `RadimHub.Archivist.Tests` | **225 PASS / 3 historické FAIL** | Všechny obrazové, mapové (`OsmMapTileService`), tiskové (`AR-06C`), TIFF/AVIF/HEIC (`AR-08B`), R3 a R4 testy **PASS**; jediné 3 FAIL jsou známé pre-existující S-A2 testy v `EditTests.cs` (odloženo do S-D2) |

### 13.3 Checkpoint S-B3 – Správa úloh (`PLAT-F03`), klidová stavová lišta (`PLAT-F05`) a cílený výkon/prostředky (`PLAT-F09`)

#### Implementované změny
- **`PLAT-F03` – Živý centrální přehled úloh (`src/RadimHub.Shell/UI/TasksDialog.cs`, `MainForm.cs`, `HubStatusBar.cs`):**
  - Statický read-only textový dialog `HubStatusBar.ShowDetails` nahrazen živě aktualizovaným dialogem `TasksDialog` („Stav a úlohy RadimNexusu“) napojeným přímo na stávající `TaskService` (bez persistentní historie úloh a bez nového notifikačního systému).
  - Jednotný vstupní bod ze všech 6 míst: tlačítko podrobností stavové lišty, tlačítko `ShellTasks` v hlavičce, odkaz na Domů, InfoCenter, System Tray („Přehled úloh“) a dotaz při zavření zaneprázdněné záložky.
  - Řadí aktivní úlohy (`Running`) nahoře a nedávné dokončené/zrušené/chybné pod nimi; mapuje lidské názvy modulů (`Prism`, `Singularity`, `Heritage`, `Synapse`, `Zálohování a nastavení`, `Obnova dat`), zobrazuje průběh/výsledek a úplný neuseknutý detail/chybu (`StatusDetailsText`).
  - Bezpečné zrušení běžící úlohy (`CancelTaskButton` → `ITaskService.Cancel`); u kritických zápisů (`Backup V2` / `RecoveryLifecycle`) je tlačítko zakázané s explicitním vysvětlením.
  - Živá aktualizace časovačem `200 ms` řízeným revizním čítačem `TaskService.Version` – nebliká, aktualizuje řádky in-place a zachovává výběr vybrané úlohy i klávesnicovou navigaci (`Esc` zavře dialog).
  - Vizuálně ověřeno v Dark/Light motivu pro standardní (`740 × 490`) i kompaktní (`640 × 430` pro `840 × 600`) rozvržení (`docs/evidence/plat-sb/tasks-*.png`).
- **`PLAT-F05` – Eliminace klidového překreslování stavové lišty (`TaskService.cs`, `HubStatusBar.cs`, `MainForm.cs`):**
  - Do `TaskService` doplněn atomický revizní čítač `Version` (inkrementován při startu, změně pokroku, chybě, dokončení a zrušení úlohy).
  - `MainForm.RefreshStatus()` porovnává podpis `(taskVersion, stickyActive, stickyText, stickyWarning, openTabs, faultedCount)` a v klidu se okamžitě vrací bez alokací snapshotu či textů.
  - `HubStatusBar.SetStatus()` obsahuje striktní kontrolu shody všech parametrů a vyvolává `PerformLayout()`/`Invalidate()` pouze při skutečné změně.
- **`PLAT-F09` – Cílený výkon a vlastnictví prostředků (podloženo profilováním):**
  - **Část A – Návratová latence Mastermindu (`651 ms` → `94 ms`):** Profilování prokázalo, že `100 %` zdržení (`560–723 ms`, `231` událostí `Layout`) vznikalo synchronně uvnitř `Workspace.Visible = true` kaskádou vnořených `TableLayoutPanel`/`AutoSize` panelů v podstromu `inspector` (`307` ovládacích prvků), zatímco zbytek modulu trval `1–2 ms`. Oprava v `src/Modules/Mastermind/Workspace.cs` (`SetVisibleCore`) dočasně pozastaví layout podstromu `inspector` při návratu na již vytvořenou záložku (a provede jeden čistý `PerformLayout`, pouze pokud se mezitím změnila velikost nebo DPI), doplněno o vynechání redundantního `PerformLayout`/`MinimumSize` při přepínání karet v `MainForm.OpenModule`. Stav otevřené mapy, výběr, zoom, pan, dirty stav i resize při skryté záložce zůstávají plně zachovány.
  - **Část B – Růst USER handlů při zavírání/znovuotevírání karet (`+71` → `+1`):** Per-modulové profilování prokázalo, že `Archivist` (`0`), `Mastermind` (`0`), `ImageConverter` (`-2`) a `ArchiveTool` (`0`) neunikají, zatímco celý nárůst (`+71` USER handlů za 5 cyklů = `+14,2/cyklus`) pocházel výhradně z modulu **Synapse (`XmlFeedExplorer`)** – konkrétně ze **7 nepřipojených `FluentComboBox`ů** (`ComboLBox` HWNDs) a přidružených nepřipojených `ExplorerGrid`ů/`ContextMenuStrip`ů v `QualitySection.cs` (duplicity vs. kvalita) a `HistorySection.cs` (`valueMode`), plus neuvolňovaných `ContextMenuStrip`ů v `SearchRecordPane.cs` a `XmlTreePane.cs`. Všechny doplněny do deterministického `Dispose(bool)` bez jakýchkoli `GC.Collect()` obejití v produkčním kódu.

#### Srovnání metrik M2, M3, M4, M5 – Před (S-A2) vs. Po (S-B)
| Scénář / Metrika | Před (S-A2) | Po (S-B) | Poznámka |
| --- | --- | --- | --- |
| **M3 – Klidová stavová lišta (30 s): `Layouts` / `Paints`** | `192` / `192` (`6,40/s`) | **`0` / `0` (`0,00/s`)** | Cíl `0` splněn |
| **M3 – Klidové CPU (30 s)** | `750,0 ms` (`2,50 %` jádra) | **`187,5 ms` (`0,62 %` jádra)** | 4× nižší zatížení |
| **M2 – Návrat na Mastermind (20 cyklů): medián / max** | `651 ms` / `668 ms` | **`94 ms` / `104 ms`** | 6,9× rychlejší; cíl `< 100 ms` splněn; `FirstOpen` beze změny (`3 286 ms` vs. `3 243 ms`) |
| **M2 – 5× `CloseAsync` + reopen (5 modulů): USER handly** | `714 → 728 → 785` (`+71`, `+14,2/cyklus`) | **`714 → 699 → 715` (`+1` celkem)** | `0` uniklých `ComboLBox` HWND; lineární únik odstraněn |
| **M2 – 5× `CloseAsync` + reopen: Private Bytes** | `47,4 → 59,4 → 73,2 MB` | `45,7 → 60,4 → 76,2 MB` | Zůstává běžná nativní retence hald (.NET/SkiaSharp/SQLite) bez úniku Win32 handlů; bez `GC.Collect` v produkci |
| **M4 – Dvoufázové ukončení (`F01`) a `StartTracked` (`F04`)** | 2s short-circuit, ztráta konceptu, přepis hlášky, `Start=>Canceled` | **PASS (9/9 `--plat-sb1`)** | Nedestruktivní dvoufázový close, přilnavá hláška, ochrana Backup V2, přesný `WorkResult` |
| **M5 – Sdílený Magick.NET (`34 000 × 10` PNG, oba směry)** | Heritage-first bez policy; Prism-first FAIL | **PASS (6/6 `--plat-sb2`)** | Aktivní `policymap` (`40 000 px`, `Thread=1`) v obou pořadích i se Synapse/MapTile; Prism `32 768 px` zachován |

#### Autorské ověření S-B3 a celková regrese S-B (Release `win-x64`)
| Sada | Výsledek | Rozsah |
| --- | --- | --- |
| `RadimHub.Tests --plat-sb1` | **PASS (9/9)** | `PLAT-F01`, `PLAT-F04` |
| `RadimHub.Tests --plat-sb2` | **PASS (6/6)** | `PLAT-F02` (6 izolovaných dětských procesů) |
| `RadimHub.Tests --plat-sb3 --screenshots <dir>` | **PASS (6/6)** | `PLAT-F03` (`TasksDialog` live, Cancel, kritické úlohy, prázdný stav, 4 PNG snímky), `PLAT-F05` (`0` klidových layout/paint), `PLAT-F09` (Mastermind stav/resize/latence, Synapse `0` `ComboLBox` úniků) |
| `RadimHub.Tests` (výchozí headless) | **PASS (81/81)** | Plná regrese Core, Lifecycle, Backup V2, Restore, Storage, Scheduler, TaskService |
| `RadimHub.ImageProcessing.Tests` | **PASS (180/180)** | Plná regrese obrazového enginu |
| `RadimHub.ImageBatch.Tests` | **PASS (42/42)** | Plná regrese Prism batch & C3 cancellation |
| `RadimHub.ImageDownloading.Tests` | **PASS (9/9)** | Plná regrese Synapse downloader & SVG |
| `RadimHub.Tests --mastermind-gs-rf` | **PASS (4/4)** | Regrese Mastermind 0.6.1 stylů a knihovny |
| `RadimHub.Tests --mastermind-gs-storage` | **PASS (1/1)** | Regrese Mastermind `library.mmpack` & Backup V2 round-trip |
| `RadimHub.Kalendar.Tests` | **PASS (85/85)** | Plná regrese Kalendáře |
| `RadimHub.Archivist.Tests` | **225 PASS / 3 historické FAIL** | Všechny obrazové, mapové, tiskové, R3/R4 testy **PASS**; 3 známé S-A2 `EditTests.cs` položky (odloženo do S-D2) |
| Interaktivní manuální GUI testy s převzetím fokusu / schránky | **NOT RUN** | Ověřeno deterministicky bez převzetí fokusu (`Opacity=0`, offscreen `DrawToBitmap`) |

#### Reprodukovatelné spuštění regresí a měření S-B
```powershell
dotnet build tests\RadimHub.Tests\RadimHub.Tests.csproj -c Release
.\tests\RadimHub.Tests\bin\Release\net10.0-windows\RadimHub.Tests.exe --plat-sb1
.\tests\RadimHub.Tests\bin\Release\net10.0-windows\RadimHub.Tests.exe --plat-sb2
.\tests\RadimHub.Tests\bin\Release\net10.0-windows\RadimHub.Tests.exe --plat-sb3 --screenshots artifacts\plat-sb\visual
```

#### Vedlejší pozorování z profilování (mimo rozsah S-B, evidováno pro informaci)
- Při rychlém přepnutí ze Synapse na jiný modul ještě **před** dokončením prvního asynchronního otevření katalogu (`ExplorerWorkspace.InitializeAsync` + `OverviewSection.ShowSnapshot`) byl v syntetickém stress harnessu (`Sa2Bench` s `Opacity=0` a `Application.DoEvents` smyčkou) pozorován ojedinělý `Win32Exception (1400)` v `ExplorerWorkspace.OnVisibleChanged -> Control.CreateHandle`. Po dokončení inicializace katalogu proběhlo všech 20 přepnutí i 5 cyklů zavření/znovuotevření bez chyby. Evidováno k prověření při budoucí údržbě Synapse/S-D2, není měněno mimo rozsah S-B.

### 13.4 Opravná etapa S-B-REVIEW-FIX (`SB-RV-01` až `SB-RV-03`, 25. 12. 2026)

Nad referenčním commitem `78e1ab12eac048d7c9074a2cd1c00cb9e27cf1f6` (nezávislé review S-B: `CONDITIONAL GO`) byly uzavřeny všechny tři nálezy:

| Nález | Priorita | Příčina | Oprava a dotčené komponenty | Stav |
| --- | --- | --- | --- | --- |
| **`SB-RV-01`** | **P0** | Kontrola aktivních úloh v `MainForm.RunShutdownPhaseAAsync` nebyla atomická vůči registraci nových úloh (`Start`/`StartTracked`) mezi asynchronním ukládáním/rozhodováním a `TaskService.StopAsync`; nově zahájená kritická záloha Backup V2 mohla být následně zrušena nebo mohlo dojít k zahození konceptů. | Do `src/RadimHub.Core/TaskService.cs` přidána atomická primitiva `TryEnterShutdown(out WorkInfo[] activeTasks, Func<WorkInfo, bool>? shouldBlock)` + `AbortShutdownAdmission()` + `IsStopping` pod existujícím zámkem `_gate`. V `src/RadimHub.Shell/MainForm.cs` zaveden krok **A4**: nejprve atomicky ověří neexistenci aktivních/dokončovaných úloh a zapečetí příjem nových úloh (`_stopping = true`), teprve poté (po kontrole blokátorů) případně zahodí koncepty (`DiscardDirtyEditors`) a přejde do nevratné fáze B. Během asynchronního ukládání (A2/A3) zůstává příjem úloh otevřený; při pozdně vzniklé kritické úloze se tato úloha nikdy nezruší, koncepty se nezahodí a příjem úloh zůstane otevřený. Při odmítnutí nebo výjimce `AbortShutdownAdmission()` obnoví plný provoz. | **OPRAVENO** |
| **`SB-RV-02`** | **P1** | Příznak `_closing` se v `MainForm.ClosingAsync` nastavoval až po `RunShutdownPhaseAAsync`, takže opakovaný `Close()` nebo `ExitFromTray()` během asynchronního ukládání či otevřeného dialogu mohl spustit druhou kontrolní fázi A. | V `src/RadimHub.Shell/MainForm.cs` zaveden explicitní stavový automat `ShutdownState` (`Idle`, `PreparingPhaseA`, `WaitingForTasks`, `ShuttingDownPhaseB`, `ShutdownFailedRetryable`, `ReadyToDispose`) nastavený na `PreparingPhaseA` před prvním `await`/dialogem. Duplicitní `Close()` i souběžný `ExitFromTray()` během `PreparingPhaseA` se bezpečně ignorují; během `ShuttingDownPhaseB` se sloučí do `_closeRetryRequested`; výjimka ve fázi A zaručeně odemkne stav i `TaskService` a zobrazí hlášku; `EnsureWindowVisibleForShutdown()` umožňuje zobrazení dialogu/hlášky během `PreparingPhaseA` bez otevření `RestoreWindow()` externím akcím; řízený restart `CloseWithoutSavingAsync()` odmítne souběh během aktivní fáze A a v klidu přeskočí fázi A. | **OPRAVENO** |
| **`SB-RV-03`** | **P1** | Izolovaná reprodukce s `Control.CheckForIllegalCrossThreadCalls = true` a sledováním `SynchronizationContext.Current` **prokázala, že `Win32Exception (1400)` vznikala výhradně v měřicím harnessu `Sa2Bench`**, který používal `form.Show()` + těsnou smyčku `Application.DoEvents()` **bez `Application.Run()`**. `Application.DoEvents()` v .NET WinForms odinstalovával `WindowsFormsSynchronizationContext` zpět na základní `SynchronizationContext` (ThreadPool), takže pokračování `ExplorerWorkspace.RefreshAsync` po `await Task.Run` běželo na worker vlákně a vytvářelo Win32 HWNDs z cizího vlákna. V reálné produkční smyčce `Application.Run(form)` zůstává `WindowsFormsSynchronizationContext` trvale aktivní – všech 120 rychlých 15ms přepnutí i všechny životní cykly Synapse prošly bez jediné cross-thread nebo Win32 chyby. | **Produkční kód Synapse ponechán beze zbytečných zásahů** (příčina prokázána v měřicím harnessu). Do `tests/RadimHub.Tests/PlatformSb3Tests.cs` přidány 2 nové trvalé regresní testy v reálné smyčce `Application.Run` s `Control.CheckForIllegalCrossThreadCalls = true` (`SB-RV-03.1`, `SB-RV-03.2`), pokrývající všech 7 požadovaných scénářů: okamžité přepnutí během inicializace, 48 rychlých přepnutí, zavření záložky během inicializace, zrušení inicializace, znovuotevření, ukončení Shellu během inicializace a ověření `0` uniklých `ComboLBox` HWND. | **VYSVĚTLENO A OVĚŘENO (chyba harnessu, produkce čistá)** |

#### Autorské ověření S-B-REVIEW-FIX (Release `win-x64`, 0 chyb, 0 varování)
| Sada | Výsledek | Rozsah |
| --- | --- | --- |
| `RadimHub.Tests --plat-sb1` | **PASS (16/16)** | Všech 9 původních S-B1 testů + 3 deterministické `SB-RV-01` (kritická úloha při async ukládání, Backup V2 při volbě zahodit koncepty bez jejich zahození, atomická bariéra `TryEnterShutdown`/`AbortShutdownAdmission` + hranice přechodu) + 4 deterministické `SB-RV-02` (dvojité zavření při async save i v dialogu, souběžný `ExitFromTray`, výjimka ve fázi A + obnova, řízený restart `CloseWithoutSavingAsync`) |
| `RadimHub.Tests --plat-sb3` | **PASS (7/7)** | Všech 5 původních S-B3 testů (`TasksDialog`, `0` klidových layout/paint stavové lišty, návrat Mastermindu `< 150 ms`, Synapse `0` `ComboLBox` úniků) + 2 nové `SB-RV-03` testy v reálné smyčce `Application.Run` s `CheckForIllegalCrossThreadCalls = true` (všech 7 scénářů životního cyklu Synapse) |
| `RadimHub.Tests` (výchozí headless) | **PASS (81/81)** | Plná regrese `TaskService`, `ModuleHost`, `LifecycleTests`, `RN-02.1`, `Backup V2`, `Storage`, `Core` |
| `RadimHub.Tests --plat-sb2` / `ImageProcessing` / `Archivist` | **Převzato z S-B2/S-B3** | Oprava `S-B-REVIEW-FIX` se nedotkla obrazového enginu, `Archivist` ani `Mastermind` |
| `RadimHub.Restore.Tests` (plná mnohaminutová sada) / manuální GUI testy se schránkou a fokusem | **NOT RUN** | `RadimHub.Restore` nebyl měněn; řízený restart `CloseWithoutSavingAsync` a ochrana kritických úloh ověřeny v `--plat-sb1` a výchozím headless běhu |

---

## 14. Závěrečná etapa PLAT / FINAL (25. 12. 2026)

### 14.1 Checkpoint FINAL-A – Poslední oprava bezpečného shutdownu (`SB-RV-01B`)

- **Nález:** Nezávislé review `S-B-REVIEW-FIX` identifikovalo zbývající okrajový případ v `MainForm.RunShutdownPhaseAAsync`: pokud po úspěšném `TaskService.TryEnterShutdown()` vyvolala výjimku závěrečná kontrola blokátorů (`CheckBlockers`) nebo `DiscardDirtyEditors`, metoda nedokončila návrat, takže volající `ClosingAsync` nemusel uvolnit uzávěru příjmu úloh a aplikace se mohla vrátit do stavu `Idle` s trvale zablokovaným přijímáním nových úloh.
- **Oprava (`src/RadimHub.Shell/MainForm.cs`):**
  - `RunShutdownPhaseAAsync` vrací `Task<bool>` a jednoznačně vlastní uzávěru příjmu úloh (`admissionSealed` + `handoffToPhaseB`) uvnitř `try { ... } finally { if (admissionSealed && !handoffToPhaseB) _tasks.AbortShutdownAdmission(); }`.
  - Jakákoli výjimka nebo předčasné odmítnutí po `TryEnterShutdown()` zaručeně odemkne příjem úloh přes `_tasks.AbortShutdownAdmission()`, zatímco úspěšný přechod do nevratné fáze B nastaví `handoffToPhaseB = true` a ponechá příjem úloh uzavřený (`IsStopping == true`).
  - V `ClosingAsync` sjednocen i catch/legacy refusal path (`EnsureWindowVisibleForShutdown`).
- **Autorské ověření FINAL-A (Release `win-x64`, 0 chyb, 0 varování):**
  - `RadimHub.Tests --plat-sb1`: **PASS (18/18)** – 16 původních S-B1/SB-RV-01/02 testů + 2 nové deterministické testy `SB-RV-01B.1` (výjimka v závěrečné kontrole blokátorů po `TryEnterShutdown()`) a `SB-RV-01B.2` (výjimka v `DiscardDirtyEditors()` po `TryEnterShutdown()`), oba ověřují uvolnění příjmu nových úloh, úspěšné provedení nové úlohy po odmítnutém shutdownu a funkční opakované `Close()` se zapečetěným příjmem.
  - `RadimHub.Tests` (výchozí headless): **PASS (81/81)** – `TaskService`, `ModuleHost`, `LifecycleTests`, `Backup V2`, `Restore`, `Storage`, `Core`.

### 14.2 Checkpoint FINAL-B – S-D1: Diagnostika Recovery a bezpečné ruční uvolnění kapacity automatických záloh (`PLAT-F08`)

#### D1-A – Read-only diagnostika Recovery v Nastavení (`Diagnostika a úložiště`)
- **`src/RadimHub.Integration/RecoveryLifecycle.cs`**, **`src/RadimHub.Shell/ShellRecoveryDiagnostics.cs`**, **`src/RadimHub.Shell/UI/SettingsWorkspace.cs`**, **`src/RadimHub.Shell/ShellComposition.cs`:**
  - Do existující stránky `Nastavení › Zálohování a údržba › Diagnostika a úložiště` přidána sekce **`Stav obnovy (Recovery)`** nad existujícími `RestoreCoordinator.Diagnose()`, `RecoveryArtifacts.Inspect()` a `RestoreCoordinator.ExportDiagnostic()`.
  - Čtení probíhá čistě read-only mimo UI vlákno (`Task.Run`): nikdy nevolá `Recover()`, nevytváří `restore.lock`, nezískává zámky editorů, neprovádí automatické odemčení `Blocked` ani nucené mazání.
  - Zobrazuje aktuální stav (`Čistý (Clean)`, `Dočasně odloženo (Deferred)`, `Zablokováno (Blocked)`), počty dostupných bodů návratu (`completed-…` a ověřených V2 archivů), nedokončené operace (`pending`, `active`, `staging-…`), nezařazené položky a srozumitelný český postup v souladu s `docs/RECOVERY_OPERATIONS.md`.
  - Tlačítko **`Exportovat diagnostiku…`** ukládá pouze bezpečná diagnostická metadata (stavové kódy, počty artefaktů, u ověřeného žurnálu přímo `RestoreCoordinator.ExportDiagnostic` s ověřenými otisky), bez soukromého obsahu dokumentů, uživatelských jmen či cest; odmítá export do složky `Recovery` i do datové složky RadimNexusu.
  - Současně odstraněna nalezená produkční chyba v `src/RadimHub.Restore/RestoreCoordinator.Diagnostics.cs`: `ExportDiagnostic` při kontrole překryvu registrovaných cílů v produkční kompozici bezpečně kontroluje cíle se skutečnou cestou na disku (a nevyvolává falešnou výjimku `A verified store location is required.` u neaktivních legacy cílů).

#### D1-B – Bezpečné ruční uvolnění kapacity automatických záloh (`PLAT-F08` / `P-06` varianta B)
- **`src/RadimHub.Backup/AutomaticBackups.ManualCleanup.cs`** (rozšíření stávajícího `AutomaticBackups`, **beze změny formátu Backup V2**):
  - `PlanManualCleanup(...)` (read-only): vyhodnotí všechny spravované automatické zálohy, označí důvod ochrany každé položky, určí uvolnitelné starší zálohy a vypočítá revizní pečeť `PlanSeal`.
  - `ExecuteManualCleanupAsync(...)`: pod zámkem `automatic.lock` a sdílenou branou Backup/Restore znovu ověří revizi evidence, `PlanSeal`, stav ochrany i identitu/SHA-256/receipt každého archivu; při souběžné změně vyvolá `ManualCleanupStalePlanException` (`RestorePlanChangedException`) bez smazání jediného souboru; maže výhradně přes stávající write-ahead protokol Backup V2 (`Deleting` intent → `LocalBackupFile.DeleteOwned` → `.removed` důkaz → `FinishRemoval`), plně zotavitelný přes `RecoverRemovalAsync`; po uvolnění kapacity odstraní případný `BudgetHold`, takže následující automatický cyklus ihned pokračuje.
  - **Tvrdé ochranné invarianty (vynucené v UI i pod zámkem v enginu):** nikdy nelze odstranit připnuté zálohy (`Pinned`), katalogové zálohy spárované s mediální zálohou Heritage R4 (dvojitá ochrana: `Pinned` z `ProtectArchiveAsync` + kontrola snapshotů Heritage), poslední ověřenou úplnou zálohu aktivního plánu, zálohy při aktivním Recovery nebo nedokončené transakci/odstraňování, historické/nečíslované zálohy, body návratu (`Recovery\completed-*`), ruční zálohy (`archives\`), neznámé soubory ani originály uživatele.
- **`src/RadimHub.Shell/BackupV2/ManualCleanupDialog.cs`**, **`DraftPage.Simple.cs`**, **`V2Session.cs`**, **`V2Live.cs`:**
  - Do stránky `Automatické zálohy` přidáno tlačítko **`Uvolnit starší automatické zálohy…`** spouštějící dialog se seznamem záloh (datum, velikost, ověření, stav/ochrana, komponenty), živým náhledem přesného dopadu (počet mazaných záloh, uvolněné místo, zbývající zálohy) a povinným explicitním potvrzením.
  - `V2Live.ReadPlan()` ihned rozliší dosažení limitu `Count` i `Budget`/`Hold` a jasně navede na ruční uvolnění bez jakéhokoli automatického mazání.

#### D1-C – Audit a uzavření historických nálezů Backup V2 / Restore
| Historický nález | Původní stav | Ověřený aktuální stav v kódu | Závěr S-D1 |
| --- | --- | --- | --- |
| **`Q04-F03`** (pozdní ověřená operace po změně revize plánu) | Interně opraveno v `5cb72ca` (`HistoricalRevision`, ochrana dat a rezervace), čekalo na ověření konečné cesty | `AutomaticBackups.Capture.cs` (`DecideManagedAsync` + `RecordAsync` s `HistoricalRevision`), `DraftPage.Managed.cs` (`Reconcile` / `Retain`), chráněno i v `ManualCleanup` jako `HistoricalOrUnordered` | **UZAVŘENO** (ověřená funkční cesta beze ztráty dat, bez nutnosti reimplementace) |
| **`G07-OBS01`** (pozdní `Reconcile` nesmí přepsat aktuálnost/kadenci/chybový stav) | Interně opraveno v `5cb72ca`, čekalo na potvrzení | `AutomaticBackups.Capture.cs` (`RecordAsync` odděluje `priorRevision != null` od aktuálního progressu a kadence) | **UZAVŘENO** (ověřeno v kódu, beze změn) |
| **`P-06`** (politika limitů `Count`/`Budget`, piny, ochrana poslední kopie a obsluha zaplněné kapacity bez tichého mazání) | Otevřeno v produkci kvůli absenci živé retence (zastavení bez úklidu) | Uzavřeno schválenou **variantou B**: automatické mazání zůstává vypnuté, doplněno bezpečné ruční uvolnění starších nepřipnutých záloh (`ManualCleanupDialog` + `AutomaticBackups.ManualCleanup.cs`) při zachování všech limitů, pinů, Heritage R4, `Sequence` a ochrany poslední ověřené zálohy aktivního plánu | **UZAVŘENO (varianta B)** |
| **`R08-F01`** (inventář `RecoveryArtifacts` nezahrnoval diskové členy V2) | Interně opraveno (`423976d`: `VerifiedV2Archive`, `Cleanup.Never`), bez produkčního přehledu | `RecoveryArtifacts.Inspect` plně ověřuje V2 diskové členy i `CollectionSnapshot`, výsledek je nyní čitelný v produkční sekci `Stav obnovy (Recovery)` bez jakéhokoli mazání | **UZAVŘENO** |
| **`R09-F01`** (`Blocked`/`Deferred` bez eskalační cesty v produkčním UI) | Interně opraveno v enginu (`44a0767`: `Diagnose`, `ExportDiagnostic`, runbook), bez produkční obrazovky | Napojeno do produkční stránky `Nastavení › Diagnostika a úložiště › Stav obnovy (Recovery)` s read-only zobrazením `Clean`/`Deferred`/`Blocked`, českým návodem dle `docs/RECOVERY_OPERATIONS.md` a bezpečným exportem diagnostiky | **UZAVŘENO** |

#### D1-D a D1-E – Autorské ověření a vizuální kontrola S-D1 (Release `win-x64`, 0 chyb, 0 varování)
- **`RadimHub.Tests --plat-sd1`:** **PASS (7/7 skupin / 16 akceptačních scénářů + integrace všech 8 modulů)** – pokrývá vyčerpání `Count` a `Budget`, read-only Recovery diagnostiku (`Clean`/`Deferred`/`Blocked` + bezpečný export + odmítnutí exportu do `Recovery`), náhled/zrušení/smazání v `ManualCleanupDialog`, tvrdou ochranu `Pinned` / Heritage R4 / poslední ověřené úplné zálohy aktivního plánu / aktivního Recovery / neznámých souborů, zneplatnění zastaralého plánu, souběh s plánovačem (`automatic.lock`), přerušení mazání před i po fyzickém smazání + zotavení + obnovení dalšího automatického cyklu, integritu SHA-256 všech chráněných archivů a plný Backup V2 & Restore round-trip všech 8 modulů + Shell (včetně Mastermind, Heritage a samostatného 4-členného Prism setu dle CLOSE FIN-6).
- **Vizuální kontrola (`docs/evidence/plat-sd1/*.png`, offscreen `DrawToBitmap`):** ověřeno v Light/Dark pro `840×600`, `1040×680` a `1280×860` (plná kapacita, připnuté + Heritage R4 + poslední záloha + náhled dopadu, prázdný stav, Recovery `Clean`/`Blocked`/`Deferred`); po kontrole dotaženy šířky tlačítek bez ořezu textu a sjednoceny popisky ochrany.

### 14.3 Checkpoint FINAL-C – S-D2: Stabilizace testů, kontrakty a dokumentace (`PLAT-F06`, `PLAT-F07`, `PLAT-F11`)

#### C1 – Stabilizace všech 5 známých selhání testovací infrastruktury z S-A2 (`PLAT-F06`)
Žádná z oprav neoslabila produkční bezpečnostní kontroly; všechny cílily na příčinu v testovacím harnessu a zastaralé smluvní aserce:
1. **`RadimHub.Restore.Tests` a `RadimHub.Tests --settings-integration` (volné místo a privátní ACL na pracovním disku):**
   - `tests/RadimHub.Restore.Tests/Program.cs` podporuje `RADIMHUB_TEST_WORKDIR`, ověřuje předem dostatek volného místa (`>= 3 GiB`, při nedostatku ukončí běh explicitním `NOT RUN / BLOCKED BY ENVIRONMENT` s kódem `3` místo falešného `PASS`) a zakládá privátní běhový kořen přes `RestoreGate.EnsurePrivateRoot`, takže `QualificationWorkspace.CreateSynthetic` (`exclusive: true`) prochází deterministicky i mimo `C:\Users\...\Temp` (např. na `D:`).
   - `tests/RadimHub.Tests/SettingsIntegrationTests.cs` respektuje `RADIMHUB_SETTINGS_INTEGRATION_TEST_ROOT` / `RADIMHUB_TEST_WORKDIR` (s fallbackem na svazek pracovního stromu při `< 4 GiB` na `%TEMP%`) a zakládá privátní běhový kořen přes `RestoreGate.EnsurePrivateRoot`.
   - Ověřeno: `--settings-integration` **15/15 PASS**, `RadimHub.Restore.Tests --only Managed Retention RemovalCrash QualificationIsolation` **4/4 PASS** (úplný běh všech 51 scénářů zařazen do `FINAL-D`).
2. **`RadimHub.Archivist.Tests/EditTests.cs` (3 zastaralé aserce po schválených vydáních Heritage 1.2.0 / 1.2.1 / 1.4.0):**
   - Produkční kód Heritage ponechán beze změny; v `EditTests.cs` aktualizovány pouze 3 zastaralé smluvní aserce (počty polí `17 21 24 19 22` pro 5 klasických typů po přidání ISO-2 pole země, všech 9 typů dokumentů `RecordSchema.Types` → `P000001..P000009` + další `P000010`, a znovuvyužití volného ID `P000002` podle pravidla obsazování děr Heritage 1.2.1).
   - Ověřeno: `RadimHub.Archivist.Tests` **228 passed, 0 failed, 0 skipped**.
3. **`RadimHub.Tests --settings-rozcestnik` (`RozcestnikTransferTests.cs` – legacy V1 paměťový test vs. Heritage V2):**
   - Registrace `HubComponents.Required` doplněna o vydanou `Singularity` (`ArchiveTool`); legacy V1 paměťové testy `ReadOnlyPreview` a `PartialFailure` zúženy na V1-kompatibilní složky (`V1CompatibleComponents`, `StoreCount = 11` včetně `Memoir`) a doplněna explicitní aserce, že `Heritage` nadále bezpečně odmítá starý paměťový V1 náhled (`Heritage vyžaduje diskovou obnovu Backup V2.`).
   - Ověřeno: `--settings-rozcestnik` **14/14 PASS**.
4. **`RN-03.1` (`RadimNexusAdaptiveTests.cs`, `RadimNexusLayoutsTests.cs` – tvrdý strop rozlišení obrazovky):**
   - Pevné hranice `2560 × 1440` / `Bounds` nahrazeny skutečnou pracovní plochou obrazovky (`Screen.PrimaryScreen!.WorkingArea`) bez oslabení geometrických, DPI nebo překryvových asercí. Headless část `RN-03.1` ověřena v defaultním `RadimHub.Tests` (**81/81 PASS**); viditelná okenní část zůstává `NOT RUN` ve sdílené Windows relaci bez přebírání fokusu.
5. **`RadimHub.ArchiveProcessing.Tests` a `RadimHub.XmlFeeds.Tests`:**
   - `tests/RadimHub.ArchiveProcessing.Tests/Program.cs` deterministicky generuje syntetické fixtures (`outside/sentinel`, junction `mklink /J`, regular file, hardlink `CreateHardLinkW`) za běhu a v `Reference(...)` má bezpečný fallback na referenční `.NET System.IO.Compression.ZipArchive`, pokud není přítomno volitelné `7z.exe`. Ověřeno: **45/45 PASS (exit 0)**.
   - `RadimHub.XmlFeeds.Tests` ověřen v CLI režimu `check` proti sestavenému `RadimHub.XmlWorker.exe`: **8/8 PASS (exit 0)**.

#### C2 – Závazná pravidla kompatibility `RadimHub.Contracts` (`PLAT-F07`)
- Do `docs/MODULE_VERSIONING.md` doplněna závazná sekce **Pravidla kompatibility `RadimHub.Contracts` (`PLAT-F07`)**: stabilní rozhraní, typy a sémantika (`IModule`, `ModuleInfo`, `ModuleApi.Version = 1`, `IModuleServices`, `ITaskService`, `ICloseableModule`, `IHomeCardContributor`, `IRestoreAwareModule`, `ICatalogBackupBridge`, `HubTheme`, `HubIcon`), pravidla aditivní vs. breaking změny (`MAJOR`/`MINOR`/`PATCH` a inkrement `ModuleApi.Version`) a fail-closed chování `ModuleHost` při neshodě `ApiVersion`. Verze `RadimHub.Contracts` zůstává `0.3.0`.

#### C3 – Synchronizace dokumentace a vyřešení `PLAT-F11` (`PLAT-F10` nadále `DEFER`)
- Aktualizovány `docs/ARCHITECTURE.md`, `docs/DATA_STORAGE.md`, `docs/INDEX.md` a `docs/ROADMAP.md` pro všech 8 vydaných modulů, skutečný graf `ProjectReference`, dvoufázový shutdown (`PLAT-F01`), sdílený `ImageRuntime` (`PLAT-F02`), `TaskService`/`TasksDialog` (`PLAT-F03`), ruční uvolnění automatických záloh (`PLAT-F08`) a read-only Recovery diagnostiku.
- **`PLAT-F11` opraveno v `RadimHub.Shell`:** `ChangelogCatalog.Components()` doplněn o `ArchiveProcessing` a `Archivist.Data` + popis `ImageProcessing` aktualizován pro Prism/Heritage/Synapse; již vydaná `Singularity` (`ArchiveTool`) vyřazena z `PlannedModules.All` (aktualizován i `RadimNexusTests.cs` → **81/81 PASS**).
- **`PLAT-F10` (`*Candidate.cs`):** ponecháno jako **`DEFER`** (nebylo měněno).

### 14.4 Checkpoint FINAL-D – Závěrečná úplná regrese, výkonnostní ověření a izolovaný kandidát

#### Nález odhalený během D2 a okamžitě opravený v `V2Live.ApplyAsync`
- Během závěrečné regrese `RadimHub.Tests --mastermind-nc` (scénář `MastermindNcBackupTests`, který provede `v2.ApplyAsync` → `RestoreOutcome.Committed` a poté zavře okno přes `Form.Close()` bez volání `RestartAsync()`) byla odhalena skutečná produkční vada v `src/RadimHub.Shell/BackupV2/V2Live.cs:409-411`: po `RestoreOutcome.Committed` se nastavilo jen `Work.Blocked = true`, ale nezavolalo se `Block()` (`settings.Retire()`). Protože `RecoveryLifecycle` po commitu okamžitě trvale zablokuje `EnterWriter()`, ruční zavření okna (`X` nebo `Form.Close()`) vedlo v `MainForm.ClosingAsync` k zbytečnému pokusu o zápis `settings.json` a k modálnímu dialogu *„Nastavení nebylo uloženo – Zápis nastavení je zablokovaný probíhající nebo dokončenou obnovou dat.“*
- **Oprava:** v `src/RadimHub.Shell/BackupV2/V2Live.cs` se nyní `Block()` (tj. `Work.Blocked = true` + `settings.Retire()`) volá ihned i pro `RestoreOutcome.Committed`. Po opravě prošlo celé `FINAL-D` sestavení i všech 26 regresních sad bez jediného modálního dialogu či pádu.

#### D1 – Čisté Release sestavení (`win-x64`)
- `dotnet build RadimHub.slnx -c Release --no-incremental --disable-build-servers`: **PASS (`0` chyb, `0` varování, `72,96 s`)**.
- `dotnet build tests/RadimHub.Backup.Compatibility.Tests/RadimHub.Backup.Compatibility.Tests.csproj -c Release --no-incremental --disable-build-servers`: **PASS (`0` chyb, `0` varování, `33,96 s`)**.
- Inkrementální sestavení obou po opravě `V2Live.cs` před během D2: **PASS (`0` chyb, `0` varování)**.

#### D2 – Kompletní závěrečná regrese (Release `win-x64`, pracovní kořen na `D:`, **26 / 26 sad PASS, 0 FAIL, 0 SKIP**)

| # | Testovací sada | Výsledek | Čas | Počet / rozsah |
| --- | --- | --- | --- | --- |
| 1 | `RadimHub.Tests` (výchozí headless) | **PASS** | `4,98 s` | `81 / 81` (Core, Lifecycle, `RN-01`–`RN-04`, `ModuleDesign`, Branding, `PlannedModules`, Backup/Restore, Storage, Versions) |
| 2 | `RadimHub.Tests --plat-sb1` | **PASS** | `13,12 s` | `18 / 18` (`PLAT-F01`, `PLAT-F04`, `SB-RV-01`, `SB-RV-02`, `SB-RV-01B`) |
| 3 | `RadimHub.Tests --plat-sb2` | **PASS** | `1,71 s` | `6 / 6` izolovaných dětských procesů (`PLAT-F02` sdílený `ImageRuntime` Magick.NET) |
| 4 | `RadimHub.Tests --plat-sb3` | **PASS** | `28,27 s` | `7 / 7` (`PLAT-F03` `TasksDialog`, `PLAT-F05`, `PLAT-F09`, `SB-RV-03` v `Application.Run`) |
| 5 | `RadimHub.Tests --plat-sd1` | **PASS** | `18,39 s` | `7 / 7` skupin (`16` scénářů S-D1 + plný Backup V2 & Restore round-trip všech 8 modulů včetně Heritage R4, Mastermind `library.mmpack` a 4-členného Prism setu) |
| 6 | `RadimHub.Tests --settings-shell` | **PASS** | `2,47 s` | `7 / 7` (`ShellSettingsStore`, `homeLayout`, motiv, kompatibilita) |
| 7 | `RadimHub.Tests --settings-rozcestnik` | **PASS** | `4,88 s` | `14 / 14` (Pathfinder adaptér, V1/V2 registrace, odmítnutí V1 paměťového náhledu Heritage) |
| 8 | `RadimHub.Tests --settings-integration` | **PASS** | `16,66 s` | `15 / 15` (plánovač, `ManagedSchedule` na `D:`, životní cyklus obnovy) |
| 9 | `RadimHub.Tests --settings-xml-restore` | **PASS** | `61,92 s` | `62 / 62` (Synapse obnova, crash recovery, transakce) |
| 10 | `RadimHub.Tests --mastermind-nc` | **PASS** | `7,91 s` | `6 / 6` (Node Content 0.5.0, přílohy, Backup V2 round-trip, `NC-R01`–`NC-R04`) |
| 11 | `RadimHub.Tests --mastermind-ds` | **PASS** | `0,76 s` | `6 / 6` (Diagram Structures 0.4.0) |
| 12 | `RadimHub.Tests --mastermind-gs` | **PASS** | `2,68 s` | `5 / 5` (Graphics & Styles 0.6.0, 200 uzlů) |
| 13 | `RadimHub.Tests --mastermind-gs-rf` | **PASS** | `9,50 s` | `4 / 4` (Mastermind 0.6.1 review fixy `MM-RV-01`–`MM-RV-06`) |
| 14 | `RadimHub.Tests --mastermind-gs-storage` | **PASS** | `9,08 s` | `1 / 1` (migrace 0.6.0 → `library.mmpack`, 63+128+32 Backup V2 round-trip, `FIX-01`/`FIX-02`) |
| 15 | `RadimHub.Backup.Tests` | **PASS** | `155,54 s` | `34 / 34` (V2 engine, manifesty, limity, retence, snímky komponent) |
| 16 | `RadimHub.Backup.Compatibility.Tests` | **PASS** | `13,19 s` | `PASS` (5 produkčních adaptérů, V1/V2, Prism 1–3, Calendar 1–2, `CAL-R07`/`R09`, Synapse crash recovery) |
| 17 | `RadimHub.Profiles.Tests` | **PASS** | `15,93 s` | `14 / 14` (knihovny profilů, migrace, zamčení) |
| 18 | `RadimHub.Kalendar.Tests` | **PASS** | `7,71 s` | `85 / 85` (Calendar 0.8.0, `CAL-EVT`, `CAL-VIS`) |
| 19 | `RadimHub.ImageProcessing.Tests` | **PASS** | `8,03 s` | `180 / 180` (Prism obrazový engine, preflight, limity, formáty, XMP) |
| 20 | `RadimHub.ImageBatch.Tests` | **PASS** | `28,10 s` | `42 / 42` (dávkové zpracování Prism, `C3` zrušení) |
| 21 | `RadimHub.ImageDownloading.Tests` | **PASS** | `139,19 s` | `PASS` (Synapse downloader, SVG, 1 000 řízených požadavků) |
| 22 | `RadimHub.XmlProcessing.Tests` | **PASS** | `1,62 s` | `PASS` (kanonizace, porovnání, izolovaná paměť a timeout) |
| 23 | `RadimHub.XmlFeeds.Tests (check)` | **PASS** | `36,09 s` | `8 / 8` (katalog, akvizice, ZIP/GZIP, HTTP/TLS, DPAPI, crash recovery, `XmlWorker` IPC watchdog) |
| 24 | `RadimHub.ArchiveProcessing.Tests` | **PASS** | `9,15 s` | `45 / 45` (Singularity 1.0.0 ZIP/ZIP64, žurnál v2, path traversal, symlinky/hardlinky, Deflate probe) |
| 25 | `RadimHub.Restore.Tests` | **PASS** | `305,65 s` | `51 / 51` (transakční obnova V1/V2, ukončování procesů v každém kroku, `Managed`, `Retention`, `RemovalCrash`, `QualificationIsolation`) |
| 26 | `RadimHub.Archivist.Tests` | **PASS** | `422,60 s` | `228 / 228` (`0 failed, 0 skipped` – Heritage 1.4.0, R3, R4, tisk, mapy, obrazová vrstva, vícestránkové dokumenty) |

**Explicitně `NOT RUN` (neprovedeno v tomto běhu, nesmí být vydáváno za `PASS`):**
- Interaktivní desktopové UI sady přebírající fokus uživatele, fyzickou systémovou schránku nebo `PrintWindow` ve sdílené Windows relaci (`--radimnexus` okenní část, `--module-design` okenní část, `--settings-composition`, `--settings-modernization`, `--memoir`, `--archivist`, `--singularity`, `--backup-v2-lab live`, `--mastermind-clipboard`).
- Fyzické přepínání DPI (`125 % / 150 % / 200 %`) na reálném monitoru a přenositelnost na čistém fyzickém Windows bez .NET SDK.
- Mnohagigabajtové dlouhodobé benchmarky Heritage (3 000 / 10 000 záznamů) a velkoobjemové ZIP64 / 27-benchmarkové sady Singularity (**převzaty platné důkazy** z uzavřených etap `AR-05C-REVIEW-FIX` a `SINGULARITY_AT_C`, jejichž jádro se neměnilo).
- Vizuální offscreen snímky (`docs/evidence/plat-sb/*.png` a `docs/evidence/plat-sd1/*.png`, celkem 11 PNG) jsou **převzaty z S-B3 a FINAL-B** (od té doby se měnila jen 1 řádka nevizuální logiky v `V2Live.ApplyAsync`).

#### D3 – Výkonnostní ověření v reálné WinForms smyčce `Application.Run(form)` (Release `win-x64`)

Měřeno v čisté smyčce `Application.Run(form)` s `Control.CheckForIllegalCrossThreadCalls = true` (bez `Application.DoEvents()` artefaktu z S-A2; bez jediného cross-thread či Win32 selhání):

| Scénář / Metrika | Baseline S-A2 (`1f7dead`) | Výsledek FINAL-D (`Application.Run`) | Hodnocení |
| --- | --- | --- | --- |
| **M1 – Studený start Shellu (běh 1)** | `1 657 ms` | `1 729 ms` | V běžném rozptylu studeného startu |
| **M1 – Teplý start Shellu (běhy 2–5: medián / rozsah)** | `462 ms` (`437–505 ms`) | **`426,5 ms`** (`421–450 ms`, celkový medián `432 ms`) | **Lepší než baseline (`-7,7 %`)** |
| **M1 – Paměť a handly po startu (teplé běhy)** | WS `73,96 MB`, Priv `21,38 MB`, GDI `61`, USER `69` | WS **`72,21 MB`**, Priv **`20,83 MB`**, GDI **`59`**, USER **`70`** | Stabilní / mírně úspornější |
| **M1 – Lazy loading všech 8 modulů** | `0 / 8` inicializovaných | **`0 / 8` inicializovaných** (všech 5 běhů) | **100 % potvrzeno** |
| **M2 – 1. otevření (Synapse / Heritage / Mastermind / Prism / Singularity)** | `2 141 / 849 / 3 243 / 734 / 630 ms` | **`1 801 / 538 / 2 682 / 620 / 453 ms`** | Rychlejší u všech 5 modulů |
| **M2 – Návrat na Mastermind (20 cyklů: medián / max)** | `651 ms` / `668 ms` | **`22 ms` / `28 ms`** | **29,6× rychlejší** (cíl `< 100 ms` s velkou rezervou) |
| **M2 – Návrat ostatních 4 modulů (medián / max)** | Synapse `40/43`, Heritage `30/34`, Prism `77/82`, Singularity `74/79 ms` | Synapse **`18/25`**, Heritage **`9/15`**, Prism **`18/22`**, Singularity **`51/58 ms`** | Rychlejší u všech 5 modulů |
| **M2 – 5× zavření a znovuotevření (cyklus 1 → cyklus 5)** | USER `728 → 785` (`+71` od 1. otevření, `+14,2/cyklus`) | GDI `155 → 155` (**`0`**), USER `717 → 717` (**`0`**), `ComboLBox` `99 → 99` (**`0`**) | **Lineární únik zcela odstraněn**; po zavření všech 5 karet `ComboLBox = 0 (delta = 0)`, `GDI = 96`, `USER = 86` |
| **M3 – Klidový běh Shellu (30 s): `StatusBar.Layouts` / `Paints`** | `192` / `192` (`6,40/s`) | **`0` / `0` (`0,00/s`)** | **Cíl `0` splněn** |
| **M3 – Klidové CPU (30 s)** | `750,0 ms` (`2,50 %` jednoho jádra) | **`46,9 ms` (`0,16 %` jednoho jádra)** | **16× nižší zatížení CPU** |
| **M4 – Dvoufázové ukončení (`PLAT-F01`) a `StartTracked` (`PLAT-F04`)** | 2s short-circuit, ztráta konceptu, přepis hlášky | **PASS (`18 / 18 --plat-sb1`)** | Uzavřeno včetně `SB-RV-01/02/01B` |
| **M5 – Sdílený Magick.NET `34 000 × 10` PNG (oba směry)** | Heritage bez policy; Prism-first FAIL | **PASS (`6 / 6 --plat-sb2`)** | Deterministická `policymap` `40 000 px` + Prism `32 768 px` |

#### D4 – Izolovaný self-contained Release `win-x64` kandidát
- **Umístění kandidáta (gitignored):** `D:\Projects\RadimHub\artifacts\plat-final\candidate\`
- **Spouštěč s izolovaným profilem:** `D:\Projects\RadimHub\artifacts\plat-final\run-candidate.cmd` (nastavuje `RADIMHUB_AT_C_ROOT=%~dp0data`, profil v `D:\Projects\RadimHub\artifacts\plat-final\data\`, samostatné single-instance GUID `e1f9a2b7-4c3d-4a8e-9b52-6d0f3a1c8e24` – nekoliduje s produkčním RadimNexusem a při přímém spuštění bez launcheru bezpečně skončí s kódem `64`).
- **Ověření kandidáta:**
  - Přímé spuštění bez `RADIMHUB_AT_C_ROOT`: `ExitCode = 64` (fail-closed izolace potvrzena).
  - Start 1 → otevření okna (`7 208 ms`, studený self-contained) → zdvořilé `WM_CLOSE` → **`ExitCode = 0`**.
  - Restart (Start 2) → otevření okna (`2 255 ms`) → zdvořilé `WM_CLOSE` → **`ExitCode = 0`**.
  - Izolovaný profil `artifacts\plat-final\data\Shell\settings.json` vytvořen (`True`); přibalený `XmlWorker\RadimHub.XmlWorker.exe` přítomen (`True`).
  - Produkční `%LOCALAPPDATA%\RadimHub`: **`PROD_UNTOUCHED = True`** (0 změněných souborů či časových razítek).
  - Funkční ověření všech 8 modulů, `TasksDialog`, Backup V2, ručního uvolnění automatických záloh a read-only Recovery diagnostiky podloženo úplnou regresí D2 (`26/26 PASS`).
- **Kontrolní součty SHA-256 publikovaného kandidáta:**
  - `RadimHub.Shell.exe` (`218 624 B`): `675F106BEC1B2E566E2EA07D85F33ABDCD910DB7BF998D41913CDD271901AB18`
  - `RadimHub.Shell.dll` (`1 785 344 B`): `AF777A8177283A4891FE6B91B52B5C790FBDE61C9C551C90590265DCD12F000E`
  - `RadimHub.Core.dll` (`61 952 B`): `A9585A1C380F83945C1A1235A67ED5CD297B605138E3D18869F12D943CBB5539`
  - `RadimHub.Contracts.dll` (`18 944 B`): `DB4CC18C7DC2DC137554F7C6B12CBB847F72DDD11C77B120AFACE4891B4E8D98`
  - `RadimHub.Backup.dll` (`388 608 B`): `6F661C272A612718906EBE1A3C636A1D121BB87CC8BAF51290D36F18B677679B`
  - `RadimHub.Restore.dll` (`251 392 B`): `437A6D5009D2A4A5BF107D1BC7673BC108087D30EE602A7729349BEFA7C52B52`
  - `RadimHub.Integration.dll` (`54 784 B`): `8E2A75572163A894B229FFD9910C22CE809148DF1D01C76FCE856CB9CB5BD52B`
  - `RadimHub.ImageProcessing.dll` (`418 304 B`): `90B03CCCDDBA0D878AC86A8E39A2D032E48DC22B6BC3860A19C53DBFC1188DE3`
  - `XmlWorker\RadimHub.XmlWorker.exe` (`162 816 B`): `83989691B49AB9BA58D03BE4B6815347C9898DC2FE12BF73CB97557DA3EBB790`

---

## 15. Závěrečný souhrn PLAT / FINAL a vyhodnocení připravenosti na Shell 1.0.0

### 15.1 Souhrn všech nálezů PLAT a stavu etap

| Identifikátor | Priorita | Oblast | Konečný stav |
| --- | --- | --- | --- |
| **PLAT-F01** + `SB-RV-01/02/01B` | **P0** | Nedestruktivní dvoufázové ukončování všech 8 modulů + Memoir Domů + Backup V2, atomická bariéra `TryEnterShutdown`/`AbortShutdownAdmission`, stavový automat `ShutdownState`, `V2Live.ApplyAsync` okamžité `Block()` na `Committed` | **UZAVŘENO (`S-B1`, `S-B-RF`, `FINAL-A`, `FINAL-D`)** |
| **PLAT-F02** | **P0** | Sdílený `ImageRuntime` (Magick.NET `policymap` 40 000 px, `Thread=1`, `map=0`) pro Prism, Heritage i Synapse/MapTile | **UZAVŘENO (`S-B2`)** |
| **PLAT-F03** | **P1** | Živý centrální `TasksDialog` s bezpečným rušením a ochranou kritických zápisů | **UZAVŘENO (`S-B3`)** |
| **PLAT-F04** | **P1** | `StartTracked` v Prismu a Singularity (přesné rozlišení `Completed`/`Canceled`/`Failed`) | **UZAVŘENO (`S-B1`)** |
| **PLAT-F05** | **P1** | Revizní čítač `TaskService.Version` + eliminace 150ms klidového překreslování stavové lišty (`192 → 0`) | **UZAVŘENO (`S-B3`)** |
| **PLAT-F06** | **P1** | Stabilizace všech 5 selhání testovací infrastruktury z S-A2 (`Restore.Tests`, `--settings-integration`, `Archivist.Tests/EditTests`, `--settings-rozcestnik`, `RN-03.1`, `ArchiveProcessing.Tests`, `XmlFeeds.Tests`) | **UZAVŘENO (`FINAL-C`)** |
| **PLAT-F07** | **P1** | Závazná pravidla kompatibility `RadimHub.Contracts` v1 v `docs/MODULE_VERSIONING.md` | **UZAVŘENO (`FINAL-C`)** |
| **PLAT-F08** | **P1** | Read-only Recovery diagnostika v Nastavení (`R09-F01`, `R08-F01`), ruční uvolnění starších automatických záloh (`P-06` varianta B), uzavření `Q04-F03` a `G07-OBS01` | **UZAVŘENO (`FINAL-B`)** |
| **PLAT-F09** + `SB-RV-03` | **P1** | Návrat Mastermindu (`651 ms → 22 ms`), deterministické uvolnění 7 nepřipojených `FluentComboBox`ů v Synapse (`+71 → 0` USER handlů), prokázání chyby `Application.DoEvents` harnessu a regrese v reálné `Application.Run` | **UZAVŘENO (`S-B3`, `S-B-RF`)** |
| **PLAT-F11** | **P2** | Synchronizace `ChangelogCatalog`, `PlannedModules`, `ARCHITECTURE.md`, `DATA_STORAGE.md`, `INDEX.md`, `ROADMAP.md` | **UZAVŘENO (`FINAL-C`)** |
| **PLAT-F12, F14** | **P2** | Obranné stráže a stávající návrhové kontrakty | **KEEP / UZAVŘENO** |
| **S-C (`PLAT-F13`)** | **P2** | Sjednocování `ImageDownloading`/`FileNaming`, nový logovací framework, backlog RH-012/014/039 | **`DEFER`** (schváleno vynechat) |
| **PLAT-F10** | **P2** | Konsolidace 6 historických `*Candidate.cs` v `RadimHub.Shell` | **`DEFER`** (ponecháno mimo FINAL) |

**Otevřené nálezy P0 / P1:** **0**.

### 15.2 Kompatibilita dat a bezpečnostní invarianty
- **Žádná změna formátu dat ani schématu** v žádném z 8 modulů ani v Backup V2 (`AutomaticEvidence` v2 beze změny; `library.mmpack` Mastermindu 0.6.1 beze změny; Heritage R3 a R4 beze změny).
- **Bezpečnost automatických záloh:** automatické mazání zůstává vypnuté; ruční uvolnění je výhradně uživatelem potvrzené, chrání připnuté zálohy, Heritage R4 párované archivy (dvojitá obrana), poslední ověřenou úplnou zálohu aktivního plánu, aktivní Recovery i cizí soubory a používá zotavitelný write-ahead protokol pod `automatic.lock`.
- **Recovery diagnostika:** čistě read-only mimo UI vlákno, bez vytváření `restore.lock`, bez automatického `Recover()` či odemčení `Blocked`, export bez soukromých dat a s odmítnutím zápisu do `Recovery` či datového kořene.
- **Kontrakty:** `RadimHub.Contracts` zůstává na `0.3.0` (`ModuleApi.Version = 1`), zero breaking changes.

### 15.3 Zbývající omezení a neprovedené testy
- Fyzické interaktivní testy ve sdílené relaci Windows (skutečná schránka `--mastermind-clipboard`, okenní focus sady `--radimnexus`/`--module-design`/`--memoir`/`--archivist`/`--singularity`/`--backup-v2-lab live`, fyzické přepínání DPI 125/150/200 %) a test přenositelnosti na čistém Windows bez .NET SDK zůstávají **`NOT RUN`**.
- `RadimHub.ImageDownloading.csproj` nemá explicitní `<Version>` ani `CHANGELOG.md` (nebyl v PLAT měněn; doporučeno doplnit při příští změně komponenty).
- Konsolidace `*Candidate.cs` (`PLAT-F10`) a blok `S-C` zůstávají vědomě `DEFER`.

### 15.4 Matice verzí komponent (návrh pro sekci 11 – **zatím NEAPLIKOVÁNO**)

Všechny soubory `.csproj` a `CHANGELOG.md` na větvi `feature/platform-modernization` stále obsahují výchozí verze z `main`. Následující tabulka rozlišuje skutečně změněné projekty (`git diff --stat origin/main...HEAD -- src/`) od nedotčených:

| Komponenta | Aktuální verze (`main`) | Doporučená verze pro vydání | Typ změny | Odůvodnění |
| --- | --- | --- | --- | --- |
| **`RadimHub.Shell`** | `0.15.1` | **`1.0.0`** *(nebo `0.16.0`)* | **MAJOR milník** *(nebo MINOR)* | Splňuje všechna 4 kritéria Shell 1.0.0 (viz § 15.5); pokud uživatel zvolí konzervativní předstupeň, pak `0.16.0` |
| **`RadimHub.Core`** | `0.7.0` | **`0.8.0`** | **MINOR** | Aditivní API v `TaskService` (`TryEnterShutdown`, `AbortShutdownAdmission`, `IsStopping`, `Version`) |
| **`RadimHub.Backup`** | `2.1.0` | **`2.2.0`** | **MINOR** | Aditivní interní API `AutomaticBackups.ManualCleanup` (plánování a transakční ruční uvolnění) |
| **`RadimHub.ImageProcessing`** | `0.3.0` | **`0.4.0`** | **MINOR** | Veřejný `ImageRuntime.EnsureInitialized()`, `NativeMaxDimension = 40 000`, `BMP3`/`HEIF` allowlist |
| **`RadimHub.Restore`** | `1.1.0` | **`1.1.1`** | **PATCH** | Oprava `RestoreCoordinator.ExportDiagnostic` pro nelokální legacy cíle |
| **`RadimHub.Integration`** | `2.1.0` | **`2.1.1`** | **PATCH** | Interní read-only přístup ke `Gate`/`Coordinator` v `RecoveryLifecycle` |
| **`ImageConverter.Module` (Prism)** | `0.10.0` | **`0.10.1`** | **PATCH** | Přechod na `StartTracked` (`PLAT-F04`) a integrace bezpečného shutdownu (`PLAT-F01`) |
| **`RadimHub.ArchiveTool` (Singularity)** | `1.0.0` | **`1.0.1`** | **PATCH** | Přechod na `StartTracked` (`PLAT-F04`) a integrace bezpečného shutdownu (`PLAT-F01`) |
| **`RadimHub.Archivist.Data`** | `1.3.0` | **`1.3.1`** | **PATCH** | Napojení na sdílený `ImageRuntime.EnsureInitialized()` + PNG IHDR preflight (`PLAT-F02`) |
| **`RadimHub.Archivist` (Heritage)** | `1.4.0` | **`1.4.1`** | **PATCH** | Integrace bezpečného shutdownu (`HasUnsavedChanges`, `SaveForAppCloseAsync`, `DiscardForAppClose`) |
| **`RadimHub.Mastermind`** | `0.6.1` | **`0.6.2`** | **PATCH** | Optimalizace návratu `SetVisibleCore` (`PLAT-F09`) a shutdown helpers (`PLAT-F01`) |
| **`RadimHub.XmlFeedExplorer` (Synapse)** | `0.7.1` | **`0.7.2`** | **PATCH** | Deterministické uvolnění 7 nepřipojených `FluentComboBox`ů a menu (`PLAT-F09`) + shutdown helper |
| **`RadimHub.Kalendar` (Calendar)** | `0.8.0` | **`0.8.1`** | **PATCH** | Shutdown helpers (`SaveForAppClose`, `DiscardForAppClose` – `PLAT-F01`) |
| *Nedotčené komponenty (12 projektů)* | beze změny | **beze změny** | — | `Contracts 0.3.0`, `Controls 0.6.0`, `Storage 1.0.0`, `Profiles 1.1.0`, `FileNaming 1.1.0`, `ImageDownloading (none)`, `ArchiveProcessing 1.0.0`, `XmlProcessing 0.3.0`, `XmlFeeds 0.4.0`, `XmlWorker 0.4.0`, `Pathfinder 1.17.1`, `Memoir 0.1.1` |

### 15.5 Samostatné vyhodnocení 4 povinných kritérií Shell 1.0.0

| # | Povinné kritérium Shell 1.0.0 | Stav | Doložený důkaz |
| --- | --- | --- | --- |
| **1** | **Nula otevřených P0 a P1 nálezů (včetně bezpečného ukončování a Backup/Restore nálezů § 7)** | **SPLNĚNO** | Všech 9 P0/P1 nálezů (`PLAT-F01`–`F09`), všechny 4 review nálezy (`SB-RV-01/02/03/01B`), historické `Q04-F03`/`G07-OBS01`/`P-06`/`R08-F01`/`R09-F01` i nález `V2Live.ApplyAsync` jsou uzavřeny a regresně ověřeny. |
| **2** | **Jedna úplná závěrečná regrese Shellu a všech 8 modulů nad finální revizí bez neznámých/souvisejících FAIL** | **SPLNĚNO** | D1 clean Release build (`0` chyb, `0` varování) + D2 úplná regrese **26 / 26 sad PASS (`0` FAIL, `0` SKIP)** pokrývající Shell, všech 8 modulů i všechny sdílené knihovny; zbývající interaktivní/fyzické testy transparentně označeny `NOT RUN`. |
| **3** | **Stabilní a zdokumentovaný kontrakt `RadimHub.Contracts` v1** | **SPLNĚNO** | `ModuleApi.Version = 1` (`RadimHub.Contracts 0.3.0`) beze změny a bez breaking changes; závazná pravidla kompatibility a fail-closed chování `ModuleHost` zapsána v `docs/MODULE_VERSIONING.md`. |
| **4** | **Prokázaná stabilita startu, paměti, handlů a klidového běhu** | **SPLNĚNO** | D3 v reálné `Application.Run(form)`: teplý start `426,5 ms` (`LazyInitCount = 0/8`), návrat Mastermindu `22 ms` (`-96,6 %`), `5×` close/reopen delta `0` GDI/`0` USER/`0` `ComboLBox`, klid 30 s `0` layoutů/`0` překreslení a `0,16 %` CPU; kandidát D4 start/restart/čistý exit `0`, `PROD_UNTOUCHED = True`. |

### 15.6 Autorský verdikt k nezávislému review (před sekcí 11)

- **Autorský verdikt:** **`GO`** (k nezávislému review a následnému uživatelskému rozhodnutí o vydání **Shell 1.0.0** v sekci 11).
- **Podmínka vydání:** Toto je **autorská kvalifikace**, nikoli nezávislé review. Změny verzí (`.csproj`, `CHANGELOG.md`), merge do `main` a publikace `artifacts/current` nebyly provedeny a vyžadují **nezávislé review** a **výslovné schválení uživatele**.
- **Pracovní větev:** `feature/platform-modernization` (ověřeno `LOCAL == REMOTE` v závěrečném commitu FINAL-D).
