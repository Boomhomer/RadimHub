# RadimNexus – modernizace platformy (etapa 3: S-A až S-D, RH-010)

**Schválený směr, revize 0.2 · schváleno uživatelem 19. 12. 2026 · etapa nezahájena**  
Projekt: `Boomhomer/RadimHub` · Zastřešující požadavek **RH-010** · Etapa roadmapy **3 (S-A až S-D)** · Pracovní označení **PLAT** (alias, nikoli nový epik)

> Schválen je směr, pořadí a struktura etapy 3. Není to doklad zjištěných vad, kvalifikace ani schválených verzí. Audit kódu ani testy dosud neproběhly. Etapa se nezahajuje před vydáním Archivistu 1.0.0; S-A2 a každý implementační blok vyžadují samostatný souhlas s rozsahem a rozpočtem.

## 0. Změny oproti revizi 0.1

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

Čteno 19. 12. 2026, pouze čtením, bez sestavení:

- `main` na `cb4ef95` (záznam vydání Mastermindu 0.4.0): [ROADMAP.md](https://github.com/Boomhomer/RadimHub/blob/main/docs/ROADMAP.md), [AGENTS.md](https://github.com/Boomhomer/RadimHub/blob/main/AGENTS.md).
- `feature/archivist-audit` na `517ac49`: [ARCHIVIST_ROADMAP.md](https://github.com/Boomhomer/RadimHub/blob/feature/archivist-audit/docs/ARCHIVIST_ROADMAP.md).

### 2.2 Ověřená fakta

| Tvrzení | Stav | Zdroj |
| --- | --- | --- |
| Shell 0.13.0, Core 0.6.0, Contracts 0.2.0 | Ověřeno v csproj | `src/RadimHub.Shell`, `src/RadimHub.Core`, `src/RadimHub.Contracts` |
| Tabulka verzí v ROADMAP (Shell 0.6.1) je historický základ 11. 12. 2026, nikoli aktuální stav | Ověřeno | ROADMAP, „Historický základ 11. 12. 2026“; autoritativní jsou csproj |
| Calendar 0.8.0, Mastermind 0.4.0, Prism 0.10.0, ImageProcessing 0.3.0 vydány | Podle ROADMAP; csproj ověří S-A1 | ROADMAP, aktuální stav |
| Mastermind: plošná regrese naplánována před 0.5.0 | Ověřeno | ROADMAP, MM-DS |
| TaskService existuje | Ověřeno | `src/RadimHub.Core/TaskService.cs` |
| Backup V2 je jediný systém záloh; ADX a System Tray vydány | Ověřeno | ROADMAP, SPB-V2-CLEANUP, RH-071 |
| Limit 64 souborů | Upřesněno: jde o plochý adresář `CollectionSnapshot` v Restore (např. Prism `assets/blobs`). Nezaměňovat s V1 `BackupFormat.ComponentCount = 64` (komponent) | BACKUP_FORMAT_V2_05, BACKUP_FORMAT_V2_07B_FINAL, `BackupFormat.cs` |
| Archivist: AR-00 až AR-05a hotovy na syntetických datech, AR-05a čeká na review, AR-05b až AR-09 neschváleny, R1/R2 pracovní předpoklad | Ověřeno na `517ac49` | ARCHIVIST_ROADMAP.md |
| Další volné RH-ID | RH-082 (pro tuto etapu se nepoužije) | ROADMAP |

### 2.3 Evidované otevřené položky převzaté do etapy 3

S-A1 je převezme a ověří jejich aktuální stav; nezakládá je znovu.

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

## 3. Pořadí realizace (schváleno 19. 12. 2026)

1. **Archivist až do vydání 1.0.0 – nejvyšší priorita.** Etapy AR-05b až AR-09 se schvalují postupně podle vlastního plánu Archivistu. Nutné integrační opravy společné infrastruktury řešit v příslušné etapě Archivistu, ne v etapě 3.
2. **Mastermind 0.5.0 včetně úplné regrese.** Výsledek regrese slouží jako kvalifikovaný výchozí stav a seznam známých selhání pro S-A2.
3. **S-A – audit** nad čistým `main` po vydání Archivistu 1.0.0 a Mastermindu 0.5.0: S-A1 statická inventura, S-A2 výchozí měření.
4. **Schválené implementační bloky S-B, S-C, S-D1** podle skutečných výsledků auditu; bez nálezu se blok vynechá.
5. **S-D2 – závěrečná kvalifikace a vydání.**
6. **Vydání Shellu: 1.0.0 při splnění podmínek § 7, jinak 0.14.0.**

Etapa 3 nemění kontrakty, na kterých souběžně pracuje Archivist nebo Mastermind. Do vydání Archivistu 1.0.0 se nic z tohoto dokumentu nezahajuje.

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
- Persistence, Backup V2, Restore, Storage, Profiles a Integration včetně externích dat, transakčních hranic a rozpracovaných editorů; začlenění Archivistu 1.0.0 a jeho AR-07.
- TaskService, Controls, VisualIdentity, ImageProcessing, ImageDownloading, FileNaming, logování a diagnostika. Identifikovat konkrétní opakování, nikoli pouze podobné názvy.
- Verze .NET a závislostí; případný upgrade doložit a schválit samostatně. Žádné hromadné upgrady.
- Inventura testů a návrh rozpočtu S-A2 a S-D2.

**Bez sestavení a bez spuštění aplikace.** Orientačně 30–60 minut.

**Výstup:** jedna matice komponent se skutečným stavem, nálezy doloženými kódem nebo dokumentací (fakta oddělená od hypotéz), prioritou, navrženou minimální opravou, dotčenými konzumenty a kritériem úspěchu. Pro S-B, S-C a S-D1 rozhodnutí CHANGE / KEEP / DEFER. Návrh rozpočtu S-A2.

### 5.2 S-A2 – výchozí měření (nutné, samostatný souhlas)

- Spustit až po S-A1 a po úplné regresi Mastermindu 0.5.0. Známá selhání z regrese převzít jako výchozí seznam.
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

- Ověřit, co záloha skutečně obsahuje u všech vydaných modulů včetně Archivistu 1.0.0, a že přehled odpovídá realitě; rozlišit spravovaná data, dokumenty mimo profil, externí originály, regenerovatelnou cache a nastavení.
- Převzít výsledek AR-07, neopakovat jeho implementaci. Řešit pouze doložený společný problém.
- Uzavřít nebo předložit k přijetí otevřené položky Q04-F03, G07-OBS01, P-06 a R09-F01/R08-F01.
- Ochrana proti přepsání změněných dokumentů, neuložené editory před obnovou, správné obnovení profilových nastavení.
- Limit 64 souborů v `CollectionSnapshot` porovnat s reálnými daty a kvalifikovanými scénáři; nezvyšovat, pokud postačuje oddělená verzovaná záloha médií Archivistu. Formát V2 nepřepisovat bez nutnosti.
- Atomické uložení a zotavení na společných cestách: chyba zápisu, odpojené médium, nedostatek místa. Starší zálohy zůstanou čitelné, nebo budou mít explicitně schválený migrační postup.

**Akceptace:** uživatel ví, co se zálohuje; obnova nezničí nezálohovaná data; žádný modul neztratí rozepsanou práci bez rozhodnutí uživatele. Pokud AR-07 problém již řeší, blok se omezí na ověření nebo se vynechá.

### 5.6 S-D2 – stabilizace, kvalifikace a vydání

- Před regresí upravit dva evidované nestabilní testy (RN-03.1, `--module-design`), aby nezkreslovaly výsledek; jinak je výslovně vést jako známá nesouvisející selhání.
- Integrační průchod přes všechny vydané moduly, společné služby, profily, Restore, System Tray a běžné dlouhé úlohy.
- Nezávislé review změn a oprava skutečných vad uvnitř schváleného rozsahu; žádné nové funkce pod záminkou vydání.
- Jedna závěrečná úplná regrese nad finální revizí. Regrese Mastermindu 0.5.0 slouží jako srovnávací základ, nikoli jako důkaz nové platformy.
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

Není-li kterákoli podmínka splněna, vydá se **Shell 0.14.0** podle dosavadního verzovacího postupu; 1.0.0 se přesune na pozdější vydání.

Případné vydání Shellu 0.14.0 není zjednodušenou variantou. Podléhá stejným standardním podmínkám bezpečného vydání jako každé jiné vydání: schválený rozsah, nezávislé review, schválená regrese bez neznámých či souvisejících selhání (výjimky jen s odůvodněním a souhlasem uživatele), izolovaný publikovaný kandidát s odděleným profilem, obnovitelný předchozí build a samostatný souhlas s verzemi, merge do `main` a aktualizací `artifacts/current`. Čtyři kritéria výše jsou dodatečnou podmínkou pouze pro číslo 1.0.0.

### Další pravidla

- Každá služba a modul mají vlastní verzi; zvyšovat podle skutečné změny, ne podle čísla Shellu. Zachovat schválené verze Archivistu.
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

**Nezahajuje se:** nic z etapy 3 před vydáním Archivistu 1.0.0. S-A2 a každý implementační blok vyžadují samostatný souhlas s rozsahem a rozpočtem.
