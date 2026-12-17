# Mastermind — produktová specifikace RH-065

Pracovní dokument · 4. 12. 2026 · RadimNexus / technický projekt RadimHub

Střední priorita, redukovaný rozsah orientačně 6/10; závazná revize prvního vydání viz § 0. Etapa 09. Záznam produktových rozhodnutí, nikoli souhlas s implementací. Xmind je inspirace pro pracovní postup a vizuální možnosti, nikoli požadavek na kompatibilitu. Podpora .xmind je výslovně odložena. Grafická flexibilita, hierarchie, napojování a typografie jsou schválené hlavní pilíře. Níže uvedené konkrétní ovládání a technická řešení jsou návrhy k upřesnění před implementací; nesmějí být považována za hotové schopnosti.

## 0. Závazný rozsah prvního vydání – revize schválená 13. 12. 2026

Po zkušenostech se Synapse a Backup V2 uživatel schválil redukci RH-065. Mastermind je osobní offline editor pro plánování a vizualizaci, nikoli náhrada celého Xmindu. Grafická flexibilita zůstává hlavním pilířem. Tato sekce nahrazuje starší požadavek na celý schválený rozsah v prvním vydání; podrobné historické části § 2–10 zůstávají zásobníkem produktových návrhů. V případě rozporu má § 0 přednost. Odložené funkce nejsou zrušené, ale nejsou podmínkou akceptace ani předmětem preventivní implementace. Samostatný souhlas ze 17. 12. 2026 se týká MM-01. Viz [stav předání](#stav-předání-mm-01).

### 0.1 Rozsah první použitelné verze

- Samostatný modul v existujícím Shellu, české UI, světlý a tmavý motiv, portable Windows x64; dominantní plátno, knihovna vlevo a sbalitelný inspektor vpravo.
- Myšlenková mapa, logický strom, organizační diagram a volné rozmístění. Volba struktury celého listu, automatické rozložení stromů, volné uzly, ruční přesun, hierarchie, vztahové hrany mezi uzly, více listů. Bez kombinování různých layoutů uvnitř větví.
- Přidávání, editace, mazání, přesuny a sbalení uzlů; zoom/pan, výběr, běžné klávesové zkratky, Undo/Redo. Obsah a hierarchie musí přežít podporované změny rozložení.
- Bohaté barvy, tvary, fonty a spojnice, hromadná změna vlastností, několik odlišných továrních motivů, jednoduché uložení vlastního motivu. Nepřidávat samostatný správce palet, presetů a víceúrovňový systém pravidel dědění nad rámec skutečně potřebného stylování.
- Text, poznámky, vložené obrázky, vestavěné ikony, priority, checkboxy, běžné odkazy; přílohy zprvu pouze jako explicitní odkazy na soubory. Bez automatického spouštění či načítání externích zdrojů.
- Jednoduchá knihovna map se skupinami, oblíbenými a naposledy otevřenými mapami; základní šablony, hledání v otevřeném dokumentu a názvech map. Bez vlastního koše, retence a rozsáhlého dokumentového managementu. Pro první verzi postačí jedna otevřená mapa s více listy; více současných dokumentových relací zůstává v plánu.
- Nativní přenositelný editovatelný .mmind (ZIP, UTF-8 JSON, vložené obrazové prostředky), PNG a PDF export; vlastní mapy a nastavení zahrnout prostřednictvím existující Backup V2. Externě odkazované soubory se nezálohují automaticky; rozsah musí být uživateli jasný. Záloha/obnova využívá schválené podporované cesty V2, nepřestavuje společný engine.

### 0.2 Přiměřená technická realizace

Jeden modul s logicky odděleným modelem, layoutem, rendererem, příkazy a úložištěm; žádné nové obecné frameworky ani povinné samostatné projekty pro každou odpovědnost. Plochý seznam uzlů se stabilními ID a parentId, validace hierarchie; neměnné snímky/strukturální sdílení pouze pokud zjednodušují Undo/Redo. Společná geometrie editoru a exportu. SkiaSharp je preferovaný kandidát: krátké praktické ověření českého textu, zoomu, exportu a portable sestavení; alternativy zkoumat jen při konkrétním problému.

Jednoduchý verzovaný JSON dokument v ZIP s obrazovými prostředky, nikoli povinný členitý manifestový systém, deduplikace či samostatné kontejnery stylů. Bezpečné atomické uložení na místním disku, zachování originálu při chybě, validace formátu, referencí, velikostí a cest, žádné automatické spouštění příloh. Autosave jednoduchou zotavovací kopií s detekcí konfliktu původní revize, nikoli složitým žurnálem binárních změn. Běžný přepočet layoutu; prostorové indexy, dílčí přepočty a jiné optimalizace pouze při doložené potřebě. NAS, SMB, přenosná média a cloud nejsou kvalifikačním cílem prvního vydání.

### 0.3 Odložený produktový plán (backlog)

Zachovat podrobné návrhy v následujících sekcích, bez závazku termínu a bez podmínky vydání:
- Timeline, Ishikawa, kombinované layouty větví, radiální a další diagramové rodiny.
- Boundary, Summary, Callout; rozšířené obsahové karty, podtitulek, stav, průběh, vlastní štítky uzlů, více režimů zobrazení, bohatý editor poznámek, interní odkazy mezi uzly/listy/dokumenty, vlastní datová pole.
- Vkládané dokumentové přílohy a deduplikace, import vlastních ikon, rozsáhlá správa ikon a oblíbených, pokročilé dědění, knihovny palet a presetů, import/export stylů, výběrové vlastní šablony a rozsáhlá galerie.
- Rozšířená knihovna (podskupiny, štítky, miniatury a dlaždice, archiv, koš, evidence externích souborů, více otevřených dokumentů, hledání napříč obsahem knihovny).
- SVG, JSON, Markdown, OPML, XLSX/CSV a .xmind výměna, pokročilý tisk, Windows asociace, specializované formáty stylů a šablon.
- Pokročilé zotavovací žurnály, kvalifikace dalších úložišť a výkonnostní optimalizace pouze na základě skutečné potřeby.

Každé rozšíření vyžaduje samostatné rozhodnutí uživatele podle AGENTS.md. Žádné předčasné placeholdery, datové kontrakty ani frameworky pro backlog.

### 0.4 Realizace a akceptace

| Blok | Výsledek |
|---|---|
| MM-01 – Funkční editor | Krátké ověření rendereru uvnitř bloku, plátno, editace, hierarchie, čtyři základní layouty, přesuny, výběr, zoom, Undo/Redo, grafické vlastnosti, bezpečné otevření/uložení .mmind. Použitelný editor v Shellu. |
| MM-02 – Grafika a dokumenty | Motivy, obrázky, ikony, vztahy, více listů, knihovna, jednoduché šablony, hledání, PNG/PDF, zbývající schválené funkce § 0.1. |
| MM-03 – Integrace a vydání | Backup V2 pro skutečně podporované prostředky, praktické ověření, nezbytné opravy a vydání. |

Ověření: běžná mapa 20–50 uzlů, rozsáhlejší 200 uzlů, několik běžných obrázků, testovací dokument nejvýše 10 MB; nejvýše 10 minut cíleného ověření na blok bez dalšího výslovného souhlasu. Testovat editaci a integritu hierarchie, Undo/Redo, podporované layouty, bezpečné uložení a zotavení, odmítnutí poškozeného vstupu, PNG/PDF, oba motivy, praktickou odezvu a dotčenou integraci Backup V2. Při překročení rozpočtu neplánovat další sady bez souhlasu, uvést skutečný blokátor či neověřenou oblast. Úplná regrese dle AGENTS.md musí mít samostatně schválený rozsah a časový rozpočet; žádné automatické velkoobjemové benchmarky. Neprovedené testy nevydávat za PASS.

Orientační náročnost redukovaného rozsahu 6/10, původního celku 9/10; nejde o odhad hodin ani měření. Priorita a RH-065 zůstávají. Tato revize nahrazuje MM-A až MM-G a podmínku úplného původního portfolia ve V1.0; historické rozhodnutí R1 je tím upraveno a R9/R10 zjednodušeny v rozsahu § 0.2/0.1. Další rozpory vyřešit podle § 0, ne novou kvalifikační etapou. Nezahajovat implementaci bez výslovného souhlasu uživatele.

## 1. Účel a rozsah

Vizuální organizace myšlenek, plánování projektů, zachycení souvislostí a tvorba profesionálně vypadajících map bez ručního rozmísťování každého uzlu. Samostatný offline modul pro Windows x64, portable, s českým UI, světlým/tmavým motivem a společnými službami RadimHubu. Nejde o univerzální CAD/Visio, CRM, cloudovou spolupráci ani AI generátor map. Prezentační režim zatím neplánovat.

## 2. Dokument, uzly a hierarchie

- Dokument obsahuje jeden nebo více pojmenovaných listů; každý má vlastní plátno, kořenové či volné uzly, rozložení a grafické vlastnosti. Knihovna map není podmínkou otevření samostatného souboru.
- Uzly: centrální, hlavní téma, podtéma libovolné rozumně omezené hloubky, volný uzel mimo hlavní strom. Stabilní identita dokumentu, listu, uzlu a spojení; pořadí sourozenců explicitní.
- Hierarchické spojení rodič–potomek oddělit od volných vztahů mezi uzly. Strom nesmí obsahovat cyklus; vztahové hrany mohou překračovat větve a vytvářet cykly. Přesun větve zachová podstrom, obsah, styly a platné vztahy.
- Text, poznámky, ikony, značky priorit, štítky, zaškrtávací úkoly, obrázky, odkazy a přílohy. Zaškrtávací úkol není samostatný plánovač úkolů. Přílohy nikdy automaticky nespouštět.
- Ohraničení (Boundary) vizuálně seskupuje související uzly; souhrn (Summary) shrnuje více větví. Při přesunu a změně velikosti se geometrie přepočítá. Při smazání odkazovaného uzlu bezpečně aktualizovat reference, nikoli ponechat neplatné vazby.

### 2.1 Obsahové možnosti uzlu (schváleno 8. 12. 2026)

Uzel je volitelně informační karta, ale jednoduché téma musí zůstat vizuálně jednoduché. Jednotlivé doplňkové prvky nejsou povinné.

| Prvek | Požadované možnosti |
|---|---|
| Hlavní text | Víceřádkový text a formátování podle § 4 |
| Podtitulek | Samostatná doplňující informace |
| Poznámky | Delší formátovaný text, dostupný v kontextovém panelu |
| Ikony | Jedna nebo více grafických značek |
| Obrázky | Vložené přímo do uzlu, s přenositelnými obrazovými daty |
| Přílohy | Dokumenty, PDF a jiné soubory; nikdy automaticky nespouštět |
| Odkazy | Weby, soubory, uzly, listy a další mapy |
| Štítky | Vlastní názvy a barvy |
| Priorita | Vizuální označení důležitosti |
| Checkbox | Splněno / nesplněno |
| Stav | Vlastní stavové označení |
| Průběh | Hodnota 0–100 %, volitelné grafické vyjádření |

Checkbox, stav a průběh jsou informační vlastnosti, nikoli samostatný plánovač úkolů; automatický výpočet průběhu, termínové hlídání či synchronizace nejsou schváleny. Hlavní text se formátuje na úrovni celého uzlu; formátování jednotlivých slov není součástí základního řezu. Bohatý text patří do samostatného editoru poznámek v inspektoru; konkrétní reprezentaci upřesnit v MM-A. Vložený obsah respektuje bezpečnostní a velikostní limity podle § 7.

### 2.2 Knihovna ikon a grafických značek

Rozsáhlá vestavěná knihovna vizuálně konzistentních vektorových ikon, nezávislá na systémových emoji. Tematické kategorie zahrnují priority, průběh a stav, plánování, myšlenky, technologie a organizaci. Nabídnout přehledné procházení, vyhledávání, oblíbené a import vlastních grafických značek.

Konkrétní sadu, počet ikon, licence a podporované importní formáty ověřit při návrhu. Ikony musí být čitelné v editoru i při exportu; vložené vlastní značky musí být přenosné bez původní knihovny. Bezpečně validovat vlastní zdroje, nepovolit spustitelný obsah nebo automatické načítání vzdálených prostředků. Vlastní knihovna a oblíbené patří do odpovídajícího rozsahu RH-050; regenerovatelné náhledy nikoli.

### 2.3 Vztahy a doplňkové objekty

| Objekt | Význam |
|---|---|
| Vztah (Relationship) | Samostatné propojení uzlů mimo hierarchii, s volitelným popiskem a grafickým stylem |
| Ohraničení (Boundary) | Vizuální seskupení souvisejících uzlů |
| Souhrn (Summary) | Shrnutí skupiny témat nebo větví |
| Callout | Grafická textová poznámka ukotvená ke konkrétnímu tématu |

Všechny objekty podporují vlastní grafické formátování v rozsahu § 4 a reagují na přesun nebo změnu rozměrů souvisejících uzlů. Callout je tímto výslovně schválen jako samostatný vizuální objekt; nejde o další hierarchické podtéma. Reference musí být stabilní a validní; při odstranění cíle či změně členství bezpečně aktualizovat související objekty. Změny mají být vratné v rámci Undo/Redo. Přesná pravidla členství, ukotvení, vrstvení a geometrie při sbalení větví upřesnit v MM-A/MM-E.

### 2.4 Propojování uzlů, listů a dokumentů

Uzel může odkazovat na jiný uzel stejného listu, jiný list nebo jiný dokument Mastermindu, případně přímo na jeho téma. Aktivace odkazu naviguje k dostupnému cíli, při nutnosti otevře příslušný dokument nebo aktivuje existující relaci. Interní odkazy používají stabilní identifikátory dokumentu, listu a uzlu, aby přejmenování nezpůsobilo jejich ztrátu.

Odkaz mezi dokumenty odlišit od geometrické vztahové hrany na plátně. Samostatná přenositelná mapa nesmí vyžadovat dostupnost externího cíle pro vlastní otevření a editaci. Nedostupný nebo odstraněný cíl označit srozumitelně a umožnit opravu; neodkazovat tiše na nesouvisející objekt. Pravidla vyhledání přesunutých dokumentů, přemapování ID při kopírování/importu a řešení externích odkazů zůstávají k technickému návrhu. Neprovádět automatické síťové vyhledávání ani otevírání externích souborů bez uživatelské akce.

### 2.5 Režimy zobrazení obsahu

| Režim | Zobrazení |
|---|---|
| Kompaktní | Hlavní text a malé indikátory dalšího obsahu |
| Standardní | Text, ikony, štítky a vybrané vlastnosti |
| Rozšířený | Informační karta včetně obrázků a dalších vybraných údajů |

Podrobné poznámky a přílohy jsou dostupné v pravém kontextovém panelu. Změna režimu neztrácí data; ovlivňuje pouze vizuální reprezentaci a odpovídající geometrii. Zajistit soulad hit-testu, layoutu a grafického exportu s aktuálně použitou reprezentací. Přesný rozsah nastavení režimu (mapa, větev, uzel) a viditelnost jednotlivých vlastností upřesnit při návrhu.

### 2.6 Vlastní datová pole — backlog

Budoucí kandidát, nikoli schválený rozsah první verze: uživatelsky definované vlastnosti uzlů, například cena, termín, odpovědná osoba, obtížnost, odhad pracnosti a identifikátor požadavku. Případné typy hodnot, schémata, validace, vyhledávání a využití v různých diagramech vyžadují samostatný návrh a schválení. Nezavádět předčasně databázový systém, výpočetní pole ani projektový manažer.

## 3. Rozložení a směry větvení

| Struktura | Chování |
|---|---|
| Myšlenková mapa | Centrální téma, větve na obě strany nebo radiálně |
| Logický strom | Hierarchie zleva doprava nebo zprava doleva |
| Organizační diagram | Hierarchie shora dolů nebo zdola nahoru |
| Časová osa | Uspořádaná posloupnost s vedlejšími tématy; nikoli povinný kalendářní model |
| Rybí kost | Hlavní osa s příčinami a podvětvemi |
| Volná struktura | Ruční rozmístění témat a vztahových spojení |

Kombinovat struktury v rámci jedné mapy, ideálně na úrovni větve/podstromu. Nastavení směru, horizontálních a vertikálních rozestupů, zarovnání a pořadí větví. Automatické rozložení zohledňuje skutečné rozměry textu, obrázků a sbalených uzlů; předchází překryvům v rámci podporované struktury. Ruční pozice či připnutí nesmí být bez upozornění přepsány automatickým layoutem. Explicitní akce pro opětovné automatické rozložení. Přepnutí struktury zachová obsah a vztahy; změna geometrie je vratná. Detaily algoritmů a rozsah kombinování ověřit prototypem, ne slibovat univerzální bezkolizní graf.

V automatických strukturách ukládat ruční posun relativně k vypočtené pozici. Zachovat explicitní absolutní připnutí tam, kde je podporované, a absolutní souřadnice volných uzlů a volné struktury. Při změně layoutu respektovat připnutí nebo transparentně řešit konflikt; reset pozice je vratný příkaz. Pro stromové rodiny preferovat společný tidy-tree algoritmus pro různě velké uzly a orientace; radiální variantu ověřit zvlášť. Časová osa a rybí kost mají vlastní layout, volná struktura nemá povinný automatický layout. Přesná matice kombinací a algoritmus zůstávají předmětem prototypu, nikoli omezením finálního produktového rozsahu.

### 3.1 Diagramové rodiny a rozsah (schváleno 8. 12. 2026)

Mastermind není omezen na klasickou myšlenkovou mapu. Zachovat šest základních struktur z tabulky výše jako jádro: myšlenková mapa (Mind Map), logický strom (Logic Tree), organizační diagram (Org Chart), časová osa (Timeline), rybí kost (Ishikawa) a volná struktura (Freeform / Concept Flow). Volná struktura umožní vizuálně vyjádřit tok a vztahy; neznamená již plnohodnotný procesní editor se specializovanou sémantikou.

Další diagramové rodiny jsou schválené směry budoucího rozšíření, nikoli povinný rozsah první verze:

| Rodina | Zamýšlený účel |
|---|---|
| Tree Table / Outline Hybrid | Hierarchický přehled ve stromové a tabulkové podobě |
| Brace Map / Hierarchy Blocks | Rozklad celku na části, závorky a hierarchické bloky |
| Process Diagram | Kroky, rozhodnutí a návaznosti procesu |
| Network Diagram | Síť vztahů bez povinného stromu |
| Cause-Effect Map | Obecnější mapa příčin a následků; odlišit od základní rybí kosti |
| Dependency Map | Závislosti mezi prvky |
| Journey Map | Posloupnost etap, aktivit a zkušeností |
| Simple Kanban-like Board | Vizuální členění do sloupců; nikoli samostatný plánovač úkolů |
| Radial Diagram | Radiální uspořádání; odlišit od radiální varianty základní mind mapy |
| Comparison Diagram | Vizuální porovnání témat a jejich vlastností |

Před implementací posoudit překryvy a možnost realizovat některé varianty jako šablony nebo presety stávajících struktur místo nového typu dat. Rozšíření schvalovat jednotlivě podle přínosu, náročnosti a výsledků prototypu. Model a layout navrhnout rozšiřitelně, nikoli budovat spekulativní framework pro všechny uvedené rodiny. Nepřidávat bez samostatného schválení BPMN/UML validaci, simulaci procesů, CRM, plánovač ani univerzální CAD.

### 3.2 Změna a kombinování struktur

Uživatel může změnit strukturu celé mapy nebo vybrané větve, pokud danou kombinaci podporuje model a layout. Příkaz má být dostupný z kontextového inspektoru a rychlých nástrojů. Struktura je oddělená od vizuálního motivu: změna struktury nemá sama resetovat grafické vlastnosti.

Zachovat identitu uzlů, obsah, poznámky, přílohy, hierarchii, platné vztahy a explicitní formátování. Před změnou zobrazit srozumitelný náhled nového rozložení, je-li prakticky proveditelný. Při nepodporované kombinaci vysvětlit důvod; žádné tiché odstranění vazeb nebo transformace s významovou ztrátou. Ruční pozice a připnutí nesmějí být bez upozornění přepsány. Změnu struktury provést jako jednu vratnou operaci. Přesná matice kompatibility, převodů, pravidel napojení a algoritmů zůstává k ověření v MM-A/MM-C.

## 4. Grafické vlastnosti — podrobný rozsah

| Oblast | Požadované možnosti |
|---|---|
| Tvar uzlu | Obdélník, zaoblený obdélník, elipsa, podtržený/textový uzel; další tvary dle ověření |
| Výplň | Barva, bez výplně, průhlednost |
| Ohraničení | Barva, tloušťka, styl čáry, zaoblení |
| Efekty | Stín, průhlednost; konzistentní render při exportu |
| Typografie | Rodina písma, velikost, řez (tučné, kurzíva), barva, zarovnání, zalamování; čitelné české znaky |
| Vnitřní prostor | Odsazení textu, velikost uzlu podle obsahu, případná ruční šířka |
| Spojnice | Přímé, zakřivené, pravoúhlé, zaoblené pravoúhlé; barva, tloušťka, plná/přerušovaná čára |
| Napojení | Automatické podle orientace uzlu, explicitní strana či kotva v ručním režimu (návrh); žádné odtržení hrany při přesunu |
| Konce spojnic | Bez šipky, šipka na jednom či obou koncích, popisek vztahu |
| Plátno | Barva pozadí, volitelná mřížka, pozadí; oddělit motiv aplikace od motivu mapy |
| Dekorace | Ikony, obrázky, značky, štítky; měřítko a umístění |
| Ohraničení a souhrny | Vlastní barvy, styl a popisky podle schopností rendereru |

### 4.1 Dědění a hromadná editace

Vzhled lze měnit pro celou mapu, konkrétní hierarchickou úroveň, větev, jednotlivý uzel a více vybraných uzlů. Návrh precedence: výchozí motiv → pravidlo úrovně → zděděné pravidlo větve → explicitní vlastnost uzlu. Dědit jednotlivé vlastnosti, nikoli kopírovat celý styl; lokální override zachovat při změně motivu. Umožnit obnovit zděděný styl, použít styl na podstrom a kopírovat pouze formátování, nikoli obsah či ID. Při vícečetném výběru zobrazit smíšené hodnoty; změnit jen zvolenou vlastnost. Přesnou precedence a pravidla přesunu mezi větvemi potvrdit při návrhu.

### 4.2 Motivy, palety a šablony

Tovární motivy, automatické obarvování hlavních větví a odvozené styly podtémat; vlastní palety, knihovna stylů, ukládání a opětovné použití motivů. Tovární motivy neměnit přímo, vlastní odvodit kopií. Motiv nese vzhled; šablona nese i výchozí strukturu a obsah. Nová mapa ze šablony získá vlastní identitu. Téma musí být přenosné i mimo původní knihovnu. Při chybějícím fontu čitelný fallback a upozornění; nešířit fontové soubory bez licence. Vzhled v editoru a exportu musí vycházet ze stejné geometrie a stylového modelu.

### 4.3 Bohatá knihovna motivů a stylů (schváleno 8. 12. 2026)

Mastermind má poskytovat rozsáhlou výběrovou knihovnu hotových grafických stylů; profesionálně vypadající mapa nesmí vyžadovat ruční nastavení každého uzlu. Vizuální stylování je hlavní produktový pilíř, nikoli kosmetická funkce na konci vývoje.

Rozlišit čtyři typy znovupoužitelných prostředků:

| Typ | Obsah |
|---|---|
| Motiv mapy | Ucelený vzhled: paleta, typografie, tvary, větve, spojnice, vztahy, ohraničení, souhrny a pozadí. |
| Paleta | Znovupoužitelná barevná sada včetně pravidel automatického obarvování větví a podtémat. |
| Stylový preset | Vybrané grafické vlastnosti konkrétního typu prvku nebo skupiny prvků, nezávislé na jejich obsahu. |
| Šablona mapy | Výchozí struktura a obsah, případně motiv a použité styly; vytvoří nový samostatný dokument. |

Výchozí knihovna má nabídnout pestré, skutečně odlišné vizuální rodiny. Referenční návrhy (pracovní názvy a počet konkrétních motivů upřesnit při vizuálním návrhu):

| Rodina | Vizuální charakter |
|---|---|
| Clean Business | Střídmé profesionální barvy, čitelná hierarchie |
| Modern Minimal | Jednoduché tvary, jemné spojnice a dostatek prostoru |
| Soft Pastel | Jemné barevné větve a měkké tvary |
| Dark Professional | Tmavá mapa, kontrastní typografie a akcenty |
| Technical Blueprint | Technický vzhled, přesné čáry a strukturovaná geometrie |
| Creative Sketch | Kreativní kreslený charakter podle schopností rendereru |
| Academic / Study | Přehledná tematická hierarchie pro studium |
| Presentation Bold | Výrazný kontrast a velké vizuální akcenty; nikoli prezentační režim |
| Elegant Editorial | Důraz na typografii, klidné barvy a kompozici |
| Colorful Brainstorm | Výrazné barevné rozlišení hlavních větví |

Každý motiv může definovat tvary uzlů, výplně, barvy větví, typografii, průběh a tloušťku spojnic, zaoblení, obrysy, stíny, styl vztahů, souhrnů a pozadí v rozsahu podporovaném grafickým modelem. Motiv mapy je nezávislý na světlém/tmavém motivu samotné aplikace. Vzhled musí zůstat čitelný a konzistentní při exportu. Nepřidávat dekorativní efekty bez funkční podpory rendereru.

### 4.4 Styly prvků, palety a rozsah aplikace

Knihovna nabízí styly uzlů, větví, spojnic a vztahů, ohraničení, souhrnů a stylové kombinace vhodné pro diagramové rodiny. Zahrnout také stylování poznámek či calloutů v rozsahu jejich skutečně podporované vizuální reprezentace; samostatný typ calloutu byl následně schválen v § 2.3.

Příklady presetů: Executive Heading, Risk Node, Decision Node, Warning Node, Milestone, Idea Bubble. Jde o grafické presety, nikoli automaticky o speciální datové typy, výpočty nebo procesní sémantiku.

Uživatel může aplikovat motiv na mapu, styl úrovně, větve, jednotlivého uzlu či více vybraných prvků a samostatně stylovat vztahy a další podporované prvky. Aplikace presetu nesmí nechtěně měnit text, obsah, identitu, vazby ani nepříslušné vlastnosti. Dodržovat dědění podle § 4.1 a umožnit návrat k děděným hodnotám. Případné přepsání explicitních lokálních vlastností musí být zřejmé. Aplikaci stylu na skupinu provést jako jednu operaci Undo/Redo.

### 4.5 Vlastní motivy a správa knihovny

Podporovat tvorbu a ukládání vlastních motivů, palet a stylových presetů z existujícího vzhledu či prostřednictvím editoru vlastností. Tovární prostředky jsou neměnné; uživatel vytváří vlastní odvozenou kopii. Umožnit pojmenování, opětovné použití, přehledné procházení a označení oblíbených. Knihovna má obsahovat vizuální náhledy stylů; konkrétní galerie, kategorie a hledání upřesnit při návrhu UI.

Podporovat import a export vlastních stylů a motivů ve verzovaném bezpečně čitelném formátu. Přenositelná mapa musí obsahovat své potřebné stylové definice a nesmí být závislá na existenci původní knihovny. Při importu ošetřit konflikty identit a názvů, chybějící prostředky, kompatibilitu a licence fontů. Změna či odstranění knihovního stylu nesmí bez upozornění poškodit existující mapu; konkrétní pravidla živých referencí versus vložených definic stanovit při návrhu. Vlastní styly, motivy a palety zahrnout do společného zálohování RH-050. Cloudové sdílení a tržiště stylů nejsou součástí tohoto rozhodnutí.

### 4.6 Integrace do editoru

Kontextový inspektor a rychlé příkazy z § 5.1–5.2 zpřístupní podle výběru motiv, typ struktury, styl větve, uzlu, spojnice a textu, pozadí a knihovnu uložených stylů. Změna motivu, rychlá aplikace presetu a změna struktury mapy či větve mají být přirozené součásti pracovního postupu. Nezahlcovat hlavní lištu všemi parametry; detailní úpravy patří do inspektoru. České uživatelské názvy a vizuální ukázky upřesnit při návrhu.

## 5. Editor a pracovní postup

Nekonečné plátno (logický souřadnicový prostor), plynulý posun, zoom k bodu kurzoru, přizpůsobení celé mapy nebo výběru, minimapa. Sbalitelné panely knihovny a vlastností; maximum prostoru pro mapu. Kontextové akce a stručný toolbar podle stávajících design guidelines. Text editovat přímo na uzlu. Klávesové zkratky pro vytvoření podtématu/sourozence, navigaci, editaci, výběr, odstranění a Undo/Redo (konkrétní mapování navrhnout). Drag/drop uzlu nebo celé větve, jasný náhled cíle, zákaz přesunu do vlastního podstromu; multi-select, sbalení/rozbalení větví. Undo/Redo pro změny obsahu, struktury, stylu a geometrie; hromadná akce jako jedna historie. Textová osnova je alternativní pohled na stejný model, nikoli druhý dokument. Vyhledávání textu a poznámek, navigace k výsledku. Autosave s bezpečným publikováním a viditelným stavem; ztrátě rozpracovaných změn zabránit při zavření, obnově či chybě ukládání.

### 5.1 Rozložení editoru (schváleno 8. 12. 2026)

Ergonomie Xmind je hlavní inspirací také pro layout editoru, nikoli pouze pro struktury map. Mastermind má působit jako profesionální desktopový grafický editor s vlastní vizuální identitou RadimNexusu, ne jako formulář s náhledem. Dominantní pracovní plochou je nekonečné plátno.

| Oblast | Schválený účel |
|---|---|
| Horní lišta | Nová mapa, otevření, uložení, Undo/Redo, tvorba témat a podtémat, vztahy, souhrny a formátování; kompaktní příkazy a seskupení podle workflow. |
| Střed | Nekonečné plátno s přímou editací uzlů, výběrem a manipulací. |
| Levý panel | Volitelná knihovna map a textová osnova; osnova pracuje nad týmž modelem jako plátno. |
| Pravý panel | Kontextový inspektor vlastností vybraného prvku; podrobnosti níže. |
| Dolní záložky | Jednotlivé pojmenované listy aktuálního dokumentu, nikoli další záložky modulů Shellu. |
| Dolní ovládání plátna | Zoom, minimapa, přizpůsobení celé mapy nebo výběru. |
| Plovoucí kontextová lišta | Rychlé akce přímo u vybraného uzlu. |

Oba boční panely jsou sbalitelné a šířkově nastavitelné. Soustředěný režim skryje nepotřebné ovládací prvky a maximalizuje plátno; nejde o prezentační režim ani nový Shell. Zachovat společné ovládací prvky, motivy a design guidelines RadimNexusu. Konkrétní ikony, rozměry, zkratky a chování v úzkém okně budou upřesněny při návrhu a vizuální kvalifikaci.

### 5.2 Kontextový inspektor vlastností

Obsah pravého panelu se přizpůsobuje výběru, bez nutnosti přecházet do samostatného dialogu pro každou vlastnost.

| Výběr | Vlastnosti |
|---|---|
| Plátno / mapa | Motiv, struktura mapy, pozadí, rozestupy. |
| Uzel | Tvar, typografie, výplň, ohraničení a rozměry. |
| Větev / podstrom | Struktura, směr větvení, dědění stylu. |
| Spojnice / vztah | Průběh, barva, tloušťka, kotvy, šipky. |
| Více uzlů | Hromadné formátování, smíšené hodnoty a změna pouze vybrané vlastnosti podle § 4.1. |

Přesné uspořádání skupin a dostupnost jednotlivých akcí se odvodí od schváleného modelu a grafických vlastností v § 2–4. Schválení layoutu není schválením konkrétního rendereru ani zahájením implementace.

### 5.3 Klávesové ovládání (schváleno 8. 12. 2026)

Cílem je umožnit tvorbu celé hierarchie mapy převážně klávesnicí. Myš slouží zejména k vizuálním úpravám, přesouvání a formátování. Následující mapování je schválený výchozí návrh; před implementací ověřit konflikty s globálními příkazy Shellu a přístupností.

| Zkratka | Akce na plátně |
|---|---|
| Enter | Vytvořit sourozenecký uzel |
| Tab | Vytvořit podtéma |
| Shift+Tab | Přesunout uzel o úroveň výše |
| F2 | Upravit text uzlu |
| Delete | Odstranit vybrané prvky |
| Ctrl+D | Duplikovat uzel nebo větev |
| Ctrl+C / Ctrl+X / Ctrl+V | Kopírovat / vyjmout / vložit |
| Ctrl+Z / Ctrl+Y | Zpět / znovu |
| Ctrl+A | Vybrat všechny uzly aktuálního listu |
| Ctrl+F | Vyhledávání |
| Ctrl+S | Uložit dokument |
| Ctrl+N | Nový dokument |
| Ctrl+O | Otevřít dokument |
| Esc | Zrušit aktuální akci |
| Šipky | Navigace mezi uzly |

Při inline editaci textu a ve vstupních polích má přednost běžné textové ovládání; příkazy plátna nesmějí nechtěně měnit strukturu mapy. Tab a Shift+Tab mimo plátno zachovají standardní navigaci mezi ovládacími prvky. Přesné chování příkazů u kořene, vícečetného výběru a nepřípustných přesunů upřesnit při návrhu; nesmí vzniknout neplatná hierarchie.

### 5.4 Ovládání myší

| Akce | Chování na plátně |
|---|---|
| Kliknutí | Výběr uzlu |
| Dvojklik | Inline editace textu |
| Pravé tlačítko | Kontextová nabídka |
| Ctrl+kliknutí | Vícenásobný výběr |
| Tažení po prázdném plátně | Obdélníkový výběr |
| Střední tlačítko + tažení | Posun plátna |
| Mezerník + tažení | Posun plátna |
| Ctrl+kolečko | Zoom k pozici kurzoru |
| Kolečko | Posun plátna |
| Drag/drop uzlu | Přesun uzlu nebo větve |

### 5.5 Inteligentní přesouvání větví

Při tažení rozlišit přesun pod jiného rodiče, změnu pořadí sourozenců, přesun celého podstromu, oddělení jako volný uzel a připojení volného uzlu k hierarchii. Záměr musí být čitelný z náhledu cílové pozice a budoucího napojení. Změnu modelu provést až při potvrzeném dropu; zrušení nebo neplatný cíl nezmění dokument.

Zachovat podstrom, obsah, styly a platné vztahy; zakázat přesun do vlastního podstromu a respektovat připnuté či ručně umístěné uzly. Celý přesun je jedna vratná operace. Přesnou detekci cílových oblastí a případných nejednoznačných gest ověřit prototypem.

### 5.6 Kontextové příkazy

Kontextová nabídka uzlu zpřístupní podle platnosti výběru zejména: přidat podtéma, přidat sourozence, upravit text, duplikovat větev, vytvořit vztah, vytvořit ohraničení, změnit strukturu, formátovat, přidat přílohu, sbalit či rozbalit větev a odstranit. Zobrazit odpovídající klávesové zkratky. Kontextové nabídky a plovoucí lišta využívají stejné příkazy jako hlavní lišta, nikoli odlišnou implementaci akcí.

### 5.7 Kopírování a přenos

Podporovat kopírování, vyjmutí, vložení a duplikování jednotlivých uzlů i kompletních podstromů, včetně formátování, poznámek, obrázků a příloh, také mezi listy a dokumenty. Kopie získávají vlastní stabilní identity; pravidla přemapování vztahů a referencí, zejména hran mimo kopírovaný podstrom, upřesnit před implementací. Přenos nesmí vytvořit neplatné reference ani závislost na původní knihovně.

Samostatná funkce kopírování pouze formátování (princip štětce formátu z Office) přenáší styl bez obsahu, identity a vztahů. Respektovat dědění podle § 4.1.

### 5.8 Undo/Redo a automatické ukládání

Každá smysluplná uživatelská operace tvoří jeden krok historie, včetně přesunu podstromu, vložení více uzlů a hromadné změny vlastnosti. Například změnu barvy padesáti vybraných uzlů lze vrátit jediným Ctrl+Z. Historie pokrývá obsah, strukturu, styl a geometrii. Automatické ukládání nesmí mazat historii otevřené relace dokumentu. Trvalá historie napříč restartem není tímto rozhodnutím schválena; paměťové limity a životní cyklus historie upřesnit při návrhu.

## 6. Knihovna, přenos a export

Knihovna lokálních map, skupiny, oblíbené, vyhledávání, šablony. Samostatný editovatelný soubor je schválený požadavek: musí zachovat úplný obsah, hierarchie, pozice, styly, motivy, poznámky, listy, obrázky i přílohy. Nesmí vyžadovat původní knihovnu nebo absolutní cestu k vloženému obrázku. Schválena přípona .mmind a verzovaný ZIP kontejner s JSON a binárními prostředky; podrobnosti v § 6.6–6.9. RHA není předpokladem.

| Formát | Směr | Rozsah |
|---|---|---|
| Mastermind (.mmind) | import/export, otevřít/uložit | Plná věrnost a další editace |
| JSON | import/export | Strukturovaná reprezentace; vymezit vztah k vlastnímu formátu a přenos příloh, neduplikovat mechanismus |
| Markdown | export, import navržen | Textová osnova; ztrátový přenos vzhledu a vztahů |
| OPML | import/export navržen | Hierarchický přenos; nepředstírat plnou věrnost |
| PNG | export | Rozlišení, průhlednost, okraje |
| SVG | export | Vektorové uzly a spojnice, fontové fallbacky a bezpečné vložené zdroje |
| PDF | export | Tisk a sdílení; velikost stránky, okraje, měřítko, případné stránkování |
| .xmind | odloženo | Neimplementovat ani kvůli němu deformovat model |

Grafický export celé mapy, aktuálního listu nebo vybrané větve; rozsah přes více listů upřesnit podle formátu. Náhled výsledku, ochrana před přepsáním, žádné oříznutí popisků/šipek/stínů, limity rozlišení a paměti. U ztrátového formátu upozornit na nepřenosné vlastnosti. Import a export souboru nejsou náhradou globální zálohy. RH-050 zahrne knihovnu, mapy, přenosné přílohy, vlastní styly, šablony a nastavení; ne cache renderu, dočasná data či logy. Merge/Replace a kolize ID řešit společnou infrastrukturou; nepřepsat neuložený koncept. Předem ověřit velikostní limity existujícího JSON zálohování pro přílohy a velké knihovny; případné rozšíření zvlášť schválit, nic tiše nevynechat.

### 6.1 Knihovna map (schváleno 8. 12. 2026)

Knihovna je centrum dokumentů Mastermindu, nikoli pouze seznam naposledy otevřených souborů. Nabídne přehled, všechny mapy, naposledy otevřené, oblíbené, archiv a přístup ke galerii šablon. Uživatel může organizovat mapy do vlastních skupin a podskupin, přidávat štítky, vyhledávat a řadit dokumenty. Podporovat seznamové a dlaždicové zobrazení s grafickými miniaturami skutečných map. Miniatury jsou regenerovatelná cache, nikoli zdroj dokumentu; jejich tvorba nesmí blokovat procházení velké knihovny.

Knihovna musí umožnit založení nové mapy, otevření existující mapy a práci se samostatnými soubory mimo spravované úložiště, například na NASu nebo přenosném disku. Rozlišit interně spravovaný dokument a odkaz na externí dokument. Nedostupný externí soubor zobrazit s odpovídajícím stavem, ne automaticky odstranit. Konkrétní model skupin, štítků, vyhledávaných metadat a indexace upřesnit v MM-F.

Knihovna map, galerie šablon a knihovna grafických stylů jsou tři propojené, ale samostatné části modulu. Nepřidávat cloudové úložiště ani synchronizaci bez samostatného schválení.

### 6.2 Galerie továrních šablon

Vedle prázdné mapy nabídnout bohatou galerii předpřipravených map, uspořádanou podle účelu. Šablona může obsahovat výchozí strukturu, témata, listy, motiv a grafické presety. Kategorie a referenční příklady:

| Kategorie | Příklady |
|---|---|
| Brainstorming | Sběr nápadů, kreativní mapa, šest klobouků |
| Projektové řízení | Roadmapa, milníky, rozklad projektu, rizika |
| Analýza | SWOT, PESTLE, Ishikawa, analýza příčin, 5 Why |
| Rozhodování | Pro a proti, rozhodovací strom, porovnání variant |
| Studium | Osnova učiva, poznámky, příprava na zkoušku |
| Organizace | Organizační schéma, hierarchie, odpovědnosti |
| Vývoj softwaru | Architektura aplikace, moduly, backlog, datové toky |
| Osobní plánování | Cíle, cestování, návyky, životní plány |
| Podnikání | Business Model Canvas, marketing, strategie |
| Výzkum | Hypotézy, rešerše, souvislosti, klasifikace |

Konkrétní katalog a počet šablon upřesnit při návrhu. Šablony využívají skutečně podporované struktury z § 3; varianty závislé na rozšířených diagramech přidat až po jejich schválení a implementaci. Šablony nejsou samostatné procesní, projektové či analytické aplikace. Galerie má poskytovat náhled a přehledné členění; tovární šablony neměnit přímo.

### 6.3 Vlastní šablony

Umožnit uložit existující mapu jako vlastní šablonu s výběrem zachovávaných součástí:

- struktura a hierarchie,
- textový obsah,
- motiv a grafické styly,
- poznámky,
- obrázky a přílohy,
- jednotlivé listy dokumentu.

Při vynechání obsahu zachovat editovatelnou strukturu s vhodnými výchozími popisky. Při výběrovém uložení zajistit platné reference; neodkazovat na vynechaný list, přílohu či uzel bez odpovídajícího řešení. Nová mapa ze šablony získá vlastní identitu a nezávislá data, včetně potřebných prostředků. Úprava nové mapy nesmí změnit zdrojovou šablonu. Vlastní šablony patří do RH-050; pravidla přenositelnosti odpovídají § 6.

### 6.4 Více otevřených dokumentů

Mastermind podporuje více současně otevřených map uvnitř jedné záložky modulu. Zachovat tři odlišné úrovně navigace:

| Úroveň | Obsah |
|---|---|
| Shell RadimNexusu | Záložky modulů, jeden Mastermind |
| Mastermind | Přístup ke knihovně a záložky otevřených dokumentů |
| Dokument | Dolní záložky jednotlivých listů podle § 5.1 |

Přepínání dokumentů zachovává jejich rozpracované změny a oddělené relace Undo/Redo. Při opětovném otevření již otevřeného dokumentu preferovat aktivaci existující relace před nezávislým druhým zapisovatelem. Zohlednit totožnost souboru, externí změny a bezpečné ukládání. Zavření dokumentu, modulu či aplikace nesmí tiše zahodit neuložené změny; při chybě autosave nabídnout bezpečný postup. Konkrétní klávesové zkratky, limity otevřených dokumentů a uvolňování renderovacích prostředků upřesnit při návrhu. Toto rozhodnutí nezavádí globální obnovu relace Shellu ani automatické znovuotevření všech dokumentů po restartu.

### 6.5 Správa dokumentů

| Funkce | Požadované chování |
|---|---|
| Autosave | Bezpečné průběžné ukládání a viditelný stav podle § 5 |
| Duplikování | Nezávislá kopie dokumentu s vlastní identitou a platnými referencemi |
| Přejmenování | Zachování identity mapy a aktualizace příslušných metadat |
| Přesouvání | Organizace dokumentů mezi skupinami knihovny |
| Archivace | Skrytí neaktivních map z běžného pohledu bez smazání; možnost návratu |
| Koš | Obnovitelné odstranění interně spravovaných map |
| Import | Přidání existujícího dokumentu; rozlišit spravovanou kopii a externí odkaz |
| Export | Samostatný přenositelný soubor podle § 6 |
| Zálohování | Integrace RH-050 včetně knihovny, map, šablon a potřebných prostředků |

Odebrání odkazu na externí dokument z knihovny nesmí smazat skutečný soubor. Interní koš musí zachovat data potřebná k obnově; nevratné odstranění musí být výslovná a informovaná akce. Archivace není záloha. Pravidla retence koše, obnovy při kolizi, zahrnutí archivovaných a odstraněných map do záloh a úklidu nepoužívaných prostředků rozhodnout při návrhu MM-F/MM-G. Nepřidávat automatické nevratné mazání bez schválené politiky. Při správě dokumentu respektovat otevřenou relaci, neuložené změny, externí změny a integritu příloh.

### 6.6 Vlastní souborový formát .mmind (schváleno 8. 12. 2026)

Nativní dokument Mastermindu používá příponu `.mmind`. Je to jediný samostatný, editovatelný a přenositelný soubor založený na standardním ZIP kontejneru, s dokumentovanými JSON daty v UTF-8 a samostatnými binárními prostředky. Nevyžaduje původní knihovnu, proprietární databázi ani externí službu. Zachovává všechny listy, hierarchii, vztahy, obsah, ruční pozice, styly, motivy, obrázky, vlastní ikony a vložené přílohy. Záměrné externí odkazy zůstávají odkazy; jejich dostupnost není podmínkou otevření dokumentu.

Schválená koncepce logického členění (konkrétní názvy, schéma a kontrakty upřesnit v MM-A):

```text
Roadmapa.mmind
  manifest.json
  document.json
  sheets/
    sheet-001.json
    sheet-002.json
  styles/
    theme.json
    palette.json
    custom-styles.json
  assets/
    images/
    icons/
    attachments/
  preview/
    thumbnail.png
```

| Oblast | Požadavek |
|---|---|
| Manifest | Identita dokumentu, verze formátu a metadata potřebná pro bezpečné rozpoznání a validaci |
| Dokument | Vlastnosti dokumentu a seznam listů |
| Listy | Samostatná strukturovaná data jednotlivých map |
| Styly | Přenositelné definice motivů, palet a použitých vlastních stylů |
| Prostředky | Binární obrazová data, vlastní ikony a přílohy; interní reference, nikoli povinné absolutní cesty |
| Náhled | Volitelná regenerovatelná miniatura; nesmí být zdrojem editovatelných dat |
| Identita | Stabilní UUID dokumentu, listů, uzlů a dalších identifikovaných objektů |
| Verzování | Verze souborového formátu nezávislá na verzi aplikace |
| Integrita | Validace dat, prostředků a referencí |
| Deduplikace | Identický obsah příloh uložit v rámci kontejneru pouze jednou; zachovat logická metadata jednotlivých referencí |
| Dokumentace | Otevřeně dokumentovaný formát a pravidla kompatibility |

Nepředepisovat nyní konkrétní JSON schéma, algoritmus identifikace obsahu, kompresní nastavení či číselné limity. Rozhodnout je na základě prototypu a bezpečnostní kvalifikace v MM-A. Formát .mmind není kompatibilní s .xmind; dřívější odklad zůstává v platnosti.

### 6.7 Bezpečné ukládání a zotavení

Použít zápis do dočasného souboru, validaci výsledku a bezpečnou atomickou publikaci tam, kde ji cílový souborový systém podporuje. Při neúspěšném zápisu zachovat původní dokument. Autosave a zotavení po pádu nesmějí tiše přepsat novější či externě změněnou verzi. Ošetřit souběžné zapisovatele a detekovat změnu dokumentu mimo aktuální relaci; konflikt řešit informovaným uživatelským rozhodnutím. Zohlednit síťová a přenosná úložiště, kde nelze automaticky předpokládat stejné záruky jako na lokálním disku.

Validovat ZIP kontejner, verzi formátu, strukturu JSON, identitu, reference, velikost a obsah prostředků. Chránit čtení před průchodem mimo povolené cesty, duplicitními či konfliktními položkami, nepřiměřenou dekompresí a vyčerpáním prostředků. Přílohy nikdy automaticky nespouštět. Nepodporovanou nebo poškozenou verzi odmítnout s diagnostikou bez změny originálu. Bezpečné migrace starších verzí provádět s ochranou původních dat. Přesný protokol ukládání, zotavení, detekce konfliktu a kvalifikace úložišť stanovit v MM-A/MM-B/MM-G.

Doplnění po review (R9): průběžné autosave používá verzovaný zotavovací žurnál a bezpečně uložené nové nebo změněné binární prostředky, nikoli povinný kompletní přepis ZIP při každé změně. Žurnál je svázán s identitou dokumentu a revizí výchozího souboru; zotavení nesmí přepsat cizí či novější revizi. Plné uložení přes Ctrl+S, bezpečné zavření a případné delší intervaly publikuje konzistentní snímek .mmind; žurnál lze uklidit až po ověřeném úspěchu. Při chybě zůstanou dostupné poslední platný dokument i zotavitelná data. Umístění, retence, protokol, komprese a limity příloh kvalifikovat v MM-A/MM-B, včetně NAS a přenosných disků; velké přílohy lze po informovaném rozhodnutí uživatele připojit odkazem.

### 6.8 Integrace s Windows

- Vlastní ikona dokumentu .mmind.
- Otevření souboru dvojklikem v Průzkumníku po volitelném nastavení asociace.
- Předání požadavku na otevření dokumentu již spuštěnému RadimNexusu a aktivace Mastermindu, případně existující relace dokumentu.
- Volitelná registrace asociace v uživatelském kontextu bez administrátorských práv, pokud to Windows umožní; respektovat volbu výchozí aplikace uživatele.
- Portable režim musí plně fungovat bez registrace asociace; zachovat běžné otevření souboru z aplikace.

Před skutečnou registrací prověřit možné kolize přípony .mmind, současnou architekturu Shellu a bezpečné předávání argumentů mezi procesy. Neprovádět nevyžádané změny systémových asociací. Přesný mechanismus předání dokumentu a chování při souběhu instancí upřesnit před implementací; nejde o schválení globálního redesignu Shellu.

### 6.9 Další přenosné kontejnery

Obdobný kontejnerový princip lze později využít pro samostatné šablony a balíčky motivů, palet a stylů. Konkrétní přípony, schémata a případné sdílení infrastruktury zůstávají k rozhodnutí. Nevytvářet nové obecné vrstvy bez skutečného konzumenta.

### 6.10 Tabulkový import a export — Nice to Have (8. 12. 2026)

Import a export XLSX a CSV jsou výslovně zařazeny mezi volitelná budoucí rozšíření (Nice to Have), nikoli povinný rozsah první verze nebo podmínky dokončení RH-065.

Možným využitím je převod tabulkových hierarchických dat na mapu podle zvolených sloupců a opačný export hierarchie pro další analýzu. Přesné mapování sloupců, reprezentace vztahů, práce s identitami a rozsah přenosu vlastností zůstávají k samostatnému návrhu. Nepředpokládat plnou věrnost tabulkového formátu; tu zajišťuje nativní .mmind. Nezavádět kvůli této volitelné funkci předčasně nové závislosti ani neblokovat implementaci základních struktur a exportů.

Ostatní dříve zaznamenané požadavky a kandidáti importu/exportu zůstávají beze změny.

## 7. Technický návrh a podmínky kvalifikace

Datový model oddělený od UI, layout a rendering nad stejným modelem; společná geometrie pro hit-test, výběr a export. SkiaSharp je pouze kandidát. Před volbou ověřit existující sdílené knihovny, českou typografii, měření textu, DPI, podporu SVG/PDF, licence, portable Windows x64 a výkon velkých map. Žádné nové obecné vrstvy bez skutečného konzumenta. Přirozená rozšiřitelnost pro další tvary a struktury, ne prázdné placeholdery. Oddělit uložená data od odvozené geometrie/cache. Bezpečné parsování verzovaných souborů, limity počtu uzlů, hloubky, rozměrů obrázků a příloh, validace referencí, ochrana cest při práci s kontejnerem, žádné automatické načítání vzdálených odkazů. Stabilní ID a migrace, zachování originálu při neúspěšné migraci. Použít společné TaskService pro skutečně dlouhé operace, RH-050 pro ukládání a obnovu. Žádné přímé závislosti na UI ostatních modulů. Integrace s Pathfinderem/Calendarem pouze při konkrétní později schválené potřebě.

### 7.1 Logické členění architektury (schváleno 8. 12. 2026)

| Oblast | Odpovědnost |
|---|---|
| Mastermind UI | Editor, interakce, plátno, inspektor a knihovna |
| Mastermind Core | Dokumentový model, validace, příkazy a historie změn |
| Layout Engine | Automatické a kombinované rozložení diagramů |
| Rendering Engine | Vykreslování, měření textu, geometrie a hit-test |
| Document Storage | .mmind, bezpečné ukládání a zotavení |
| Style Engine | Motivy, palety, presety a vyhodnocení dědění |
| Asset Management | Obrázky, ikony, přílohy a jejich reference |
| Import & Export | Převody podporovaných formátů podle § 6 |

Jde o logické hranice odpovědností, nikoli povinnost vytvořit samostatný C# projekt pro každou oblast. Jádro nezávisí na grafickém UI; použít existující společnou infrastrukturu Storage, Settings, Backup/Restore, TaskService a integrační kontrakty Shellu. Konkrétní závislosti a členění sestavení rozhodnout v MM-A podle auditu repozitáře. Nevytvářet cyklické závislosti ani přímou závislost na UI jiného modulu.

### 7.2 Dokumentový model a jednotná geometrie

Oddělit sémantický obsah dokumentu od jeho vizuální reprezentace. Dokument nese identitu, metadata, listy a prostředky; list nese uzly, hierarchii, vztahy, strukturu a plátno; uzel nese stabilní ID, obsahové vlastnosti a explicitní grafické nastavení. Vztahy, souhrny, ohraničení a callouty mají vlastní identitu a validované reference. Motivy, pravidla layoutu a ruční pozice jsou součástí uloženého modelu, zatímco vypočtená geometrie a cache jsou odvozené.

Editor, výběr, hit-test a grafický export používají společný geometrický a stylový model. Přepnutí podporované struktury neztrácí sémantická data. Přesné datové kontrakty, životní cyklus objektů, reprezentaci hierarchie a pravidla identit upřesnit v MM-A; respektovat § 2–6.

Doplnění po review (R3/R4): uzly listu reprezentovat plochou kolekcí se stabilním ID, parentId a explicitním pořadím sourozenců; validovat kořeny, chybějící rodiče, duplicity, cykly a hloubku. Dokumentový model je neměnný, se strukturálním sdílením (např. ImmutableDictionary); validovaný příkaz vrací novou revizi. Undo/Redo pracuje nad konzistentními verzemi, autosave, layout a export nad neměnnými snímky; zastaralé výsledky se zahazují. Paměťový rozpočet historie, sdílení binárních prostředků a konkrétní reprezentaci ověřit prototypem. Formát od počátku počítá s více listy, i když první funkční řez zpřístupní pouze jeden.

### 7.3 Výběr rendereru — otevřené technické rozhodnutí

SkiaSharp je hlavní preferovaný kandidát k praktickému ověření, nikoli schválená technologická závislost. Ověřit společný kreslicí kód pro WinForms (SKControl), PDF (SKDocument) a SVG (SKSvgCanvas), českou typografii, fontové fallbacky a licencované vkládání fontů, nativní distribuci a shodu geometrie; výsledky musí potvrdit prototyp. Porovnat podle relevance GDI+, SkiaSharp, Direct2D a možnost integrace WPF do stávajícího WinForms Shellu. V MM-A předložit audit a praktický prototyp, zejména kvalitu české typografie, měření a vykreslování textu, zoom/pan, DPI, geometrii exportu, výkon, paměť, licence, nativní závislosti a portable Windows x64. Výběr zdůvodnit výsledky, nikoli předpokládanou převahou technologie. Změnu UI frameworku celého Shellu toto rozhodnutí neschvaluje.

### 7.4 Výkon a velké mapy

Požadovaným výsledkem je plynulá práce i s rozsáhlými mapami. Posoudit a podle měření použít vykreslování viditelné oblasti, prostorový index pro hit-test, lokální invalidaci a dílčí přepočty layoutu, omezenou cache měření textu a geometrie a asynchronní náročné výpočty. Zastaralý výsledek výpočtu nesmí přepsat novější stav dokumentu. Respektovat omezenou paměť a uvolňovat nepoužívané renderovací prostředky. Číselné cíle a konkrétní optimalizace stanovit na základě reprezentativního prototypu; nevyžadovat spekulativní implementaci každé techniky.

### 7.5 Jednotný příkazový systém

Změny dokumentu procházejí jednotným validovaným příkazovým mechanismem nezávislým na konkrétním UI gestu. Příklady odpovědností příkazů: AddNode, MoveBranch, DeleteNode, ChangeNodeText, ApplyStyle, ChangeLayout, AddRelationship, AttachFile. Názvy jsou ilustrační, nikoli závazné API. Stejnou akci vyvolá toolbar, kontextová nabídka i klávesová zkratka. Podporovat skupinové vratné operace, integritu referencí a Undo/Redo dle § 5.8. Způsob reprezentace historie, transakcí změn a paměťové limity rozhodnout v MM-A/MM-B.

### 7.6 Rozšiřitelnost a testovatelnost

Základních šest diagramových struktur využívá společný kontrakt rozložení, s explicitními schopnostmi a omezeními jednotlivých algoritmů. Nové struktury, tvary, spojnice a exportní formáty mají být doplnitelné bez přepisování celého editoru. Nejde o požadavek na pluginový systém třetích stran ani o předčasnou implementaci budoucích diagramových rodin.

Zachovat offline provoz, portable distribuci bez administrátorských práv, bezpečné ukládání a obnovu, nezávislé verzování .mmind, sdílenou infrastrukturu a možnost testovat model, příkazy, layout a souborové kontrakty bez grafického UI.

### 7.7 Stav technického návrhu

Architektonické principy jsou schváleny; konkrétní technologie, schémata, algoritmy a členění projektů zůstávají otevřené. Nezávislé review Claude z 9. 12. 2026 bylo společně vyhodnoceno a závěry schváleny uživatelem; viz § 9.1 a [původní review](MASTERMIND_RH065_REVIEW.md). Případné změny principů nebo rozsahu zaznamenat po samostatném odsouhlasení. Nezahajovat MM-A ani produkční implementaci pouze na základě tohoto dokumentačního rozhodnutí.

## 8. Funkční řezy a akceptace (revize 9. 12. 2026)

**Historický plán z 9. 12. 2026, nahrazený schválenou revizí § 0 ze 13. 12. 2026.** Následující milníky a akceptace jsou uchovány jako původní plán/backlog, nikoli platné podmínky prvního vydání. Implementace se řídí § 0.4. Označení V0.x/V1.0 jsou pracovní milníky, nikoli schválené verze komponent; vydání a čísla verzí podle AGENTS.md. Zachovat RH-065, bez automatického zahájení.

| Milník | Rozsah |
|---|---|
| MM-A | Audit a prototyp rendereru, datového modelu, layoutu, příkazů a bezpečného .mmind/žurnálu; ověření limitů, rozhodnutí kontraktů a závislostí |
| MM-B / V0.1 | Funkční jádro: jeden list v UI, Mind Map a Logic Tree, editace, výběr, přesuny, sbalení, Undo/Redo, základní styly a 2–3 motivy, otevření/uložení .mmind, zotavení, PNG |
| MM-C / V0.2 | Více listů, zbývající základní struktury, podporované kombinace, ruční pozice a napojení, vztahy, souhrny, ohraničení |
| MM-D / V0.3 | Bohatá grafika a typografie, palety, dědění, presety, vlastní motivy, ikony, callouty, poznámky, obsahové vlastnosti, obrázky, přílohy, odkazy a režimy zobrazení |
| MM-E / V0.4 | Skutečná knihovna dokumentů, skupiny, štítky, oblíbené, archiv, koš, šablony, osnova, vyhledávání, více otevřených dokumentů, odkazy mezi dokumenty |
| MM-F / V0.5 | Zbývající schválené exporty a importy, tisk, úplný round-trip, RH-050 Backup Format V2, integrace Shellu a volitelná integrace Windows |
| MM-G / V1.0 | Úplný schválený produktový rozsah, stabilizace, bezpečnostní, výkonnostní a release kvalifikace |

Základní integraci Shellu a udržitelné datové kontrakty zavést již v prvním funkčním řezu; neodkládat identitu, více listů v modelu a bezpečnost ukládání. Před prvním uživatelským dokumentem schéma kvalifikovat a stabilizovat. Celkový odhad po MM-A, 8/10 platí orientačně pro jádro, nikoli celé portfolio funkcí. Nice to Have a dosud neschválené kandidáty nezahrnovat do akceptace V1.0. Přesné hranice, závislosti a odhady bloků zpřesnit po auditu.

Před každým blokem kontrola nezbytnosti a existujících implementací. Cílené testy: strom bez cyklu, přesun větve a vztahy, stabilní identita, sbalení, přepnutí layoutu bez ztráty dat, dědění a reset override, hromadná změna a undo, české fonty a chybějící font, soulad geometrie editor/export, bezpečné autosave a zotavení, úplný round-trip včetně příloh mimo původní knihovnu, neplatná a neznámá verze souboru, ztrátový export, RH-050 selektivní obnova a kolize. Vizuální ověření obou motivů, 100–200 % DPI, malé okno, klávesnice, reprezentativní velké mapy; benchmarky pouze relevantní, cíle podle prototypu. Finální release kvalifikace dle AGENTS.md. Žádný automatický start implementace, push, merge ani bump verzí.

## 9. Stav rozhodnutí

Schváleno: inspirace Xmind, bohaté grafické úpravy včetně fontů, různé hierarchie a způsoby napojování, vlastní samostatné editovatelné soubory/export, odložení kompatibility .xmind. Předchozí produktový návrh obsahuje více listů, motivy, šablony, vztahy, souhrny, ohraničení, knihovnu, grafické exporty a další prvky popsané výše; konkrétní parametry, OPML, import Markdownu, renderer a rozdělení bloků jsou k potvrzení při návrhu; souborová přípona a kontejner jsou schváleny v § 6.6. Bez nového RH-ID. Detailní specifikace je uložena v Gitu jako docs/MASTERMIND_RH065.md.

Doplněno 8. 12. 2026: schváleno rozložení editoru inspirované Xmind, dominantní plátno, nastavitelné sbalitelné boční panely, kontextový inspektor, dolní záložky listů a ovládání plátna, plovoucí kontextové akce a soustředěný režim (§ 5.1–5.2). Bez změny priority, RH-ID a bez souhlasu se zahájením implementace.

Doplněno 8. 12. 2026: schváleny principy klávesového a myšího ovládání, inteligentního přesunu větví, kontextových příkazů, přenosu uzlů a podstromů mezi listy a dokumenty, štětce formátu a skupinového Undo/Redo (§ 5.3–5.8). Konkrétní zkratky jsou výchozí mapování k ověření proti Shellu. Bez souhlasu se zahájením implementace.

Doplněno 8. 12. 2026: schválena bohatá knihovna továrních i vlastních motivů, palet a grafických presetů, oblíbené, přenos stylů a integrace s kontextovým inspektorem (§ 4.3–4.6). Potvrzeno šest základních struktur, rozšířené diagramové rodiny vedeny jako budoucí návrhy a pravidla bezpečné změny struktury (§ 3.1–3.2). Konkrétní katalog motivů, rozšířené diagramy, technické parametry a formáty vyžadují další návrh; bez nového RH-ID a bez souhlasu se zahájením implementace.

Doplněno 8. 12. 2026: schválena knihovna map se skupinami a podskupinami, štítky, miniaturami a seznamovým/dlaždicovým pohledem; tematická galerie továrních šablon a výběrové vlastní šablony; více otevřených dokumentů uvnitř Mastermindu; archivace, obnovitelný koš a bezpečné zacházení s externími soubory (§ 6.1–6.5). Katalog šablon, retence a podrobnosti ukládání zůstávají k návrhu. Bez nového RH-ID a bez souhlasu se zahájením implementace.

Doplněno 8. 12. 2026: schváleny rozšířené obsahové vlastnosti uzlů, vektorová knihovna ikon s vlastními značkami, callouty, odkazy mezi uzly/listy/dokumenty a tři režimy zobrazení (§ 2.1–2.5). Vlastní datová pole pouze jako backlog (§ 2.6). Upřesněn předběžný rozsah MM-E; přesné rozdělení mezi bloky a odhady zůstávají k revizi. Bez nového RH-ID a bez souhlasu se zahájením implementace.

Doplněno 8. 12. 2026: výslovně schválena přípona .mmind, standardní ZIP kontejner s UTF-8 JSON a binárními prostředky, stabilní UUID, nezávislé verzování, integrita a deduplikace příloh, bezpečné ukládání a zotavení, volitelná integrace s Windows a zachování portable provozu (§ 6.6–6.9). Přesné schéma, bezpečnostní limity, kolize přípony a mechanismus asociace zůstávají k ověření; bez souhlasu se zahájením implementace.

Doplněno 8. 12. 2026: XLSX a CSV import/export jsou Nice to Have, nikoli imperativ či podmínka vydání (§ 6.10).

Doplněno 8. 12. 2026: schváleny architektonické principy, logické vrstvy, oddělení obsahu a geometrie, jednotný příkazový systém, zásady výkonu, rozšiřitelnosti a testovatelnosti (§ 7.1–7.7). Renderer a další konkrétní technologie nejsou vybrány; plánována nezávislá konzultace s Claude. Bez souhlasu se zahájením implementace.

### 9.1 Schválené vyhodnocení nezávislého review (9. 12. 2026)

| ID | Rozhodnutí |
|---|---|
| R1 | Přijato upraveně: funkční řezy § 8, plný schválený rozsah zůstává cílem V1.0. |
| R2 | Přijato: společná modernizace [Backup Format V2](BACKUP_FORMAT_V2.md), nikoli výjimka Mastermindu; zachovat čtení V1. |
| R3 | Přijato: ploché uzly s parentId a pořadím, § 7.2. |
| R4 | Přijato: neměnný dokumentový model se strukturálním sdílením, § 7.2. |
| R5 | Přijato: SkiaSharp hlavní kandidát, podmíněno praktickou kvalifikací, § 7.3. |
| R6 | Přijato: formátování celého uzlu v základním řezu, bohaté poznámky samostatně; inline editace překryvným textovým polem jako preferovaný návrh. |
| R7 | Přijato: společný stromový algoritmus jako výchozí směr, zvláštní layouty podle potřeby; kombinace kvalifikovat, § 3. |
| R8 | Přijato upraveně: relativní posuny i absolutní připnutí podle režimu, § 3. |
| R9 | Přijato s podmínkami: zotavovací žurnál včetně binárních změn, bezpečná plná publikace, § 6.7. |
| R10 | Přijato upraveně: fyzické .mmind soubory, ale skutečná knihovna s virtuálními skupinami, štítky, oblíbenými, archivem, vlastním bezpečným košem interních map a externími odkazy, § 6.1–6.5. Windows koš není univerzální mechanismus. |

Původní [review Claude](MASTERMIND_RH065_REVIEW.md) je historický podklad, tento dokument je autoritativní pro schválené závěry. Doplňkové body k ověření v MM-A: licence vektorových ikon (Lucide, Tabler, Material Symbols jako kandidáti), klávesnicové konflikty WinForms včetně Tab/Enter, české fonty a PDF/SVG fallbacky. Bez zahájení implementace, změny priority nebo schválení vydání.

## 10. Otevřené body před uzavřením produktové specifikace 1.0

Zaznamenáno 8. 12. 2026 se souhlasem uživatele. Jde o zpřesnění již navrženého rozsahu a evidenci rozhodnutí, nikoli o schválení nových funkcí nebo zahájení implementace.

| Oblast | Důležitost | Další krok |
|---|---|---|
| Vyhledávání napříč mapami a navigace | Střední | Dopracovat rozsah hledání v dokumentu, listech a knihovně, přechod k výsledku a chování nedostupných externích map. |
| Tisk a grafický export | Střední | Zpřesnit rozsah, náhled, okraje, měřítko, rozlišení a stránkování podle podporovaných formátů. |
| RH-050 zálohování a obnova | Vysoká | Schválen směr [Backup Format V2](BACKUP_FORMAT_V2.md); vymezit zahrnutá data, externí odkazy, archiv, koš, přílohy a kolize, kvalifikovat limity. |
| Bezpečnost a zotavení | Vysoká | Zpřesnit validaci .mmind, konflikt zápisu, obnovu po pádu a ochranu původních dat. |
| Výkon a akceptace | Vysoká | Stanovit reprezentativní scénáře a měřitelné cíle podle prototypu; bez nepodložených číselných závazků. |
| Nezávislé review Claude | Uzavřeno 9. 12. | Schválené závěry R1–R10 v § 9.1. |
| Revize MM-A až MM-G | Částečně uzavřeno | Funkční řezy schváleny v § 8; konkrétní závislosti, akceptaci a odhady upřesnit v MM-A. |

Nejbližší produktové téma je vyhledávání a navigace. Review již vyhodnoceno; zbývá uzavřít produktové otevřené body a upřesnit finální implementační plán. Konkrétní technické detaily mohou zůstat rozhodovacími body MM-A, pokud jsou jejich cíle a způsob ověření dostatečně jasné.

### 10.1 Rozhodnutí ponechaná technickému auditu a prototypu MM-A

- Kvalifikace rendereru; SkiaSharp je hlavní kandidát.
- Výběr knihovny ikon, její licence a podporované formáty.
- Algoritmy automatického a kombinovaného rozložení.
- Přesné JSON schéma a bezpečnostní kontrakty .mmind.
- Konkrétní katalog továrních motivů a šablon, s návazností na pozdější bloky.
- Technické, paměťové a výkonnostní limity.

### 10.2 Hranice uzavření

Nerozšiřovat bez dalšího schválení funkční rozsah. Zachovat Nice to Have pro XLSX/CSV, kandidátní status rozšířených diagramů a vlastních datových polí, odklad .xmind a dosavadní produktová rozhodnutí. Specifikaci označit jako produktovou verzi 1.0 až po společném vyhodnocení zbývajících bodů a nezávislého review. Produktová verze dokumentu není verzí aplikace ani souhlasem se zahájením implementace.


## Stav předání MM-01

17. 12. 2026 schváleno MM-01A–H na feature/mastermind z main bda4b8d po vydání Calendaru. Cílem je funkční editor v Shellu pro jeden list, čtyři struktury, přímou a hromadnou editaci včetně grafiky, historii a bezpečný místní .mmind se zotavením podle § 0. Jen cílené ověření do 10 minut celkem, 20–50 a 200 uzlů, do 10 MB, oba motivy, snímky čtyř struktur a inspektoru. Průběžné commity a push schváleny. Vývojový Release win-x64 mimo current, bez vydání, merge, MM-02 a MM-03.

A hotovo. SkiaSharp 3.119.4 v self-contained win-x64, Segoe UI „Příliš žluťoučký kůň úpěl“, kontrola glyfů a PNG, zaoblený tvar a spojnice, inverze transformace při 140 % a zásah uvnitř, společná kresba do PDF. Export v aplikaci zůstává MM-02. Následuje model a geometrie.
B hotovo. Cílený test 25 uzlů prošel pro hierarchii, změnu rodiče, odmítnutí cyklu a chybějícího rodiče, mazání a Undo/Redo. Test běží zatím přes izolovaný spouštěč, zapojení do RadimHub.Tests spolu se Shellem. Následuje layout.
C hotovo. 25 a 200 uzlů ve čtyřech strukturách bez překryvu, zásahy středů, český zalomený text, styly, sbalení, ruční pozice, Undo/Redo struktury a ukotvení zoomu prošly. Další je plátno a Shell.
G – úložiště před integrací UI. 200 uzlů, zápis a načtení, zamčený cíl bez ztráty originálu, výměna, konflikt SHA-256, zotavovací kopie, neplatná cesta a porušený ZIP prošly. Zbývají dialogy, autosave a D–F/H.
D–F a UI G integrované. Aktivní karta, kreslení a interakce, výběr a inspektor, soubory, potvrzení při zavření, zotavovací kopie po 5 s. Cílené testy MM-01 model/layout/storage, Shell s editací a inspektorem, katalog a UI plánovaných karet a SET-R11–R16 prošly. Upravena šířka názvu struktury po vizuální kontrole, snímky PrintWindow v artifacts/mm01. Test zohledňuje samostatné Undo textu a vytvoření. Zbývá kontrola značky při více měřítkách, vývojový publish a předání.

### Závěrečný report MM-01H · 17. 12. 2026

**Autorský verdikt** — MM-01 je použitelný v Shellu a připravený k uživatelskému vyzkoušení. Vývojová verze modulu 0.1.0 z projektu. Shell ani Controls se nevydávají, změny slouží integraci na feature větvi. Bez merge, bez zásahu do current. MM-02 a MM-03 nezačaly.

**Spuštění** — z kořene otevřít `artifacts/mm01/app/RadimHub.Shell.exe`, na Domů vybrat Mastermind. Samostatné ID instance, profil v `artifacts/mm01/data`. Soubor → Otevřít umožní vyzkoušet `artifacts/mm01/Víkend v horách.mmind`. Mapa je samostatný místní soubor mimo zálohy aplikace. Na jiném PC je nutný nový publish a pro ukázku a snímky test s přepínačem --mastermind. Git tyto výstupy nepřenáší.

```powershell
dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained true -p:MastermindCandidate=true -o artifacts/mm01/app
dotnet run --project tests/RadimHub.Tests -c Release -- --mastermind "$PWD\artifacts\mm01"
```

**Ovládání** — Tab přidá potomka, Enter sourozence, dvojklik do plochy volný uzel, F2 či dvojklik otevře text, Enter potvrdí a Esc zruší. Ctrl+klik rozšíří výběr, Ctrl+A vybere viditelné uzly. Tažení na jiný uzel změní rodiče, tažení mimo uzel posune větev. Mezerník sbalí nebo rozbalí, Del odstraní větev. Kolečko zvětšuje kolem kurzoru, tažení pozadí posune mapu, Ctrl+0 ji přizpůsobí. Ctrl+Z a Ctrl+Y vracejí a opakují změny. Ctrl+N/O/S a Ctrl+Shift+S obsluhují soubory. Vlastnosti skryjí nebo vrátí inspektor. Při vícenásobném výběru ukazuje hodnoty jednoho vybraného tématu a upravuje vždy jen zvolenou vlastnost u všech.

**Rozhodnutí a hranice** — SkiaSharp na CPU, jedna geometrie měřená skutečným fontem. Historie drží 100 snímků se sdílenými nezměněnými uzly. Automatika ukládá posuny větví, volná struktura vlastní pozice. Ruční přesuny mohou vést k překryvu. ZIP obsahuje pouze map.json v UTF-8, verze 1. Limity čtení a zápisu 16 MiB pro ZIP i JSON, 10 000 uzlů, 256 úrovní pod kořenem, 4096 znaků na téma a dva miliony celkem jsou ochranné meze, nikoli kvalifikovaná kapacita. Cesty omezeny na místní pevné disky přes LocalStoragePath. Uložení používá dočasný soubor vedle cíle, flush a atomickou výměnu po kontrole SHA-256. Jedna kopie recovery.mmind ukládá zdroj a revizi. Při konfliktu se nabídne obnovení bez přidruženého cíle. Výpadek před zápisem kopie může ztratit poslední úpravy.

**Nově ověřeno** — celkem sedm úspěšných cílených scénářů ve spouštěči RadimHub.Tests (MM-01 model, layout, storage, Shell, RN-01 katalog a UI zbývajících karet, SET-R11–R16). Rozsah odpovídá editoru a změně karty Domů. Použity mapy 21, 25 a 200 uzlů, dokumenty pod 10 MB, čas běhu ověřování pod 10 minut. Žádné převzaté výsledky ani plošná regrese. Shell v izolovaném testovacím hostu otevřel modul, změnil motivy, prošel minimální velikostí a zavřel se. Příkazy Tab, text, Enter, Ctrl+A, hromadná velikost písma, Undo/Redo, zápis a odstranění kopie po Undo prošly. Vizuálně zkontrolovány snímky okna s inspektorem v artifacts/mm01 (Mind.png, Tree.png, Organization.png, Free.png) a značka Identity.png ve 100/125/150/200 % v obou motivech. Release win-x64 sestaven, ověřen start a ukončení izolovaného EXE. Automatická kontrola prostředí zablokovala rekurzivní úklid pomocných adresářů testů a sondy v artifacts/mm01.

**Neověřeno** — fyzický přechod mezi monitory, všechny kombinace stylů a gest myší, ruční průchod systémovými dialogy a obnova po skutečném pádu. Test konfliktu běžel nad soubory. Publikované EXE ověřeno do okna Shellu, interakce editoru přes testovací host. Bez kvalifikace síťových, cloudových a výměnných médií. Doporučuji po vyzkoušení editoru samostatně schválit MM-02 podle § 0.4 a zachovat čtení map verze 1 při doplnění listů a obrazových prostředků.

## Stav předání MM-01-FIX a MM-02

Schváleno 17. 12. 2026 z c47ece5 na feature/mastermind. Nejprve ověřit MM-RV-01 až 04 a opravit potvrzené vady. Pak dokončit v Shellu MM-02 podle § 0 včetně témat, obrázků, ikon, priorit, checkboxů, poznámek, odkazů, vztahů, více listů, knihovny, šablon, hledání a PNG/PDF. Zachovat čtení MM-01. Pouze nezbytné UI, bez modernizace a MM-03. Cílené ověření do 10 minut na blok podle § 0.4, bez plošné regrese. Logické commity a push schváleny. Vývojový publish mimo current, bez merge.

### Vypořádání MM-01-FIX

- MM-RV-01 se nepotvrdil. Přesun ve volné struktuře přežil strom, organizaci, mapu a návrat včetně potomků. Automatické posuny a absolutní volné pozice jsou oddělené.
- MM-RV-02 potvrzen na Windows dvěma výměnami při otevřeném původním souboru s FileShare.Delete. Exchange nyní kontroluje skutečně nahrazený soubor. Při pozdním konfliktu vrátí cizí revizi a hlásí chybu. Při další změně ponechává konfliktní soubor vedle cíle. Není to distribuovaný zámek, souběžná verze může být krátce viditelná.
- MM-RV-03 se nepotvrdil na 25 a 200 uzlech s různou velikostí písma, více řádky, odsazením a elipsami. Kontrola všech párů bez překryvu. Ruční překryvy zůstávají povolené.
- MM-RV-04 potvrzen v kódu. Po neúspěšném zápisu se časovač opět spustí. Test zablokoval cestu adresářem a po jeho odstranění ověřil vznik kopie bez další editace.
- Nově prošly MM-01 layout, storage včetně pozdní změny a Shell v obou motivech. Bez změny verzí. Následuje MM-02.

### Dokument a kreslení MM-02

Formát 2 ukládá aktivní list i ostatní listy, vztahy a obsah témat, PNG/JPEG do images podle ID uzlu. Jedna historie pro všechny listy, navigace sama neoznačí změnu. Renderer zahrnuje štítky a obrázky do měření. PNG a jednostránkové PDF používají geometrii aktuálního listu bez výběru. Nově prošel test s reálnou mapou v1 (21 uzlů), třemi obrázky, dvěma listy, vztahy, odstraněním hrany, hledáním a Undo/Redo. Ověřen zápis/čtení v2, vizuálně PNG a hlavička PDF. Následuje ovládání, motivy, šablony a knihovna.

### Závěrečný report MM-02 · 17. 12. 2026

V Shellu jsou dostupné všechny funkce MM-02. Nabídka **List** přidává, přejmenovává a odstraňuje listy. **Motiv** nabízí tři tovární motivy a uložení vlastního z plátna a stylů kořene, hlavního tématu a ostatních témat. Motiv působí na aktuální list včetně výchozího stylu témat přidaných po jeho použití. V **Obsahu tématu** se upravuje poznámka, odkaz, obrázek, ikona, priorita a stav zaškrtnutí. Výběrem dvou témat lze přidat nebo odstranit vztah. Hledání prochází texty, poznámky a odkazy ve všech listech.

**Soubor** nabízí šablony Plán projektu a Porada, knihovnu a export aktivního listu. Knihovna eviduje cesty, oblíbené, skupiny a čas posledního otevření. Odebrání z knihovny ponechá soubor na disku. Odkazy HTTP(S) se otevřou na výslovný pokyn, místní odkaz zobrazí soubor v Průzkumníku. Otevření mapy nevyžaduje dostupné odkazované soubory.

**Vývojové sestavení** je v `artifacts/mm02/app/RadimHub.Shell.exe`. Na Domů vyberte Mastermind. Izolovaný profil je v `artifacts/mm02/data`. Pro ukázku lze otevřít `artifacts/mm02/evidence/Víkend v horách.mmind` (21 uzlů, formát 1) nebo `Projekt.mmind` (formát 2 a motiv). Na jiném počítači je nutné sestavení a ukázky znovu vytvořit.

```powershell
dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained true -p:MastermindCandidate=true -p:RestoreLockedMode=true -o artifacts/mm02/app
New-Item -ItemType Directory -Force artifacts/mm02/evidence
dotnet run --project tests/RadimHub.Tests -c Release -- --mastermind "$PWD\artifacts\mm02\evidence"
```

**Nově ověřeno** — čtyři cílené scénáře prošly (model, geometrie, uložení a Shell). Reprezentativní mapy měly 21, 25 a 200 uzlů, exportní mapa měla tři vložené obrázky a testované mapové soubory byly pod 10 MB. Ověřeno otevření formátu 1, zápis a opakované otevření formátu 2, souběžná změna, opakování zotavovacího zápisu, obsah uzlu, přechod mezi listy a hledání, vlastní motiv po novém spuštění editoru a otevření mapy z filtrované knihovny. Vizuálně zkontrolovány oba motivy Shellu, minimální velikost, dialog obsahu, knihovna, PNG a jedna stránka PDF vykreslená systémovým prohlížečem PDF. Pomocný proces pro vykreslení PDF po zápisu snímku skončil chybou při ukončení. Snímek byl čitelný a vizuálně zkontrolovaný. Publikovaný Release win-x64 otevřel kartu Mastermind přes UI Automation a skončil s kódem 0. Cílené ověření pokrylo změny editace, formátu a vstupu do modulu do schváleného limitu. Výsledky MM-01H o značce při 100/125/150/200 % se přebírají pro nezměněný artwork.

**Omezení a neověřené oblasti** — jedna otevřená mapa, export jednoho listu, obrázky PNG/JPEG do 16 Mpx v rámci limitu dokumentu 16 MiB. Odkazy na externí soubory zůstávají závislé na jejich cestě. Bez ověření na více fyzických DPI, ručního průchodu všemi systémovými dialogy a otevírání externích cílů. Integrace s Backup V2 a vydání patří do MM-03 po samostatném schválení. Plošná regrese nebyla součástí ověření.

Čtyři regenerovatelné profily z ověření zůstaly v ignorovaném `artifacts/mm02/evidence/`. Prostředí zablokovalo příkaz k jejich rekurzivnímu odstranění.

**Autorský verdikt** — MM-01-FIX a MM-02 splňují schválený rozsah pro osobní offline použití a jsou připravené k převzetí ve vývojovém sestavení. Mastermind zůstává ve verzi 0.1.0 a Shell ve verzi 0.12.1, protože šlo o vývojový kandidát. Další schvalovací branou je rozhodnutí o MM-03.

## Stav předání MM-03

Schváleno z commitu `026bb55` na `feature/mastermind`. MM-03 zahrnuje cílené autorské review kompatibility a dosavadního editoru, integraci spravovaných map a skutečně ukládaných nastavení do Backup V2, ověření selektivní obnovy na izolovaných datech a izolovaný kandidát Windows x64 v `artifacts/mm03/candidate`. Mapy 20–50 a přibližně 200 uzlů, testovací dokument nejvýše 10 MB a nejvýše 10 minut cíleného ověřování na blok. Odeslání logických commitů na pracovní větev je schváleno. Finální vydání, začlenění do main a výměna produkčního sestavení vyžadují závěrečný souhlas.

### MM-03A · připravenost

Autorské review potvrdilo opravy MM-RV-02 a MM-RV-04, čtení formátu 1 a zápis formátu 2 se změnami MM-02. Nový cílený běh `--mastermind` prošel 4/4 za 1 minutu 34,5 sekundy včetně sestavení. Obsahoval mapy 21, 25 a 200 uzlů, souběžnou výměnu souboru, zotavení, listy, motivy, hledání, knihovnu a export. Prokázaný otevřený požadavek je záloha map a nastavení. Editor dosud ukládal mapy do libovolné uživatelské složky a metadata s vlastními motivy do `library.json`. MM-03B zavede výchozí spravovanou složku a oddělí přenosné reference na spravované mapy od odkazů na samostatné soubory.

### MM-03B · Backup V2

Uložení nové mapy nabízí složku `Modules/Mastermind/managed/maps` v datovém profilu. Ruční záloha a automatický plán s binárními daty zahrnou uložené `.mmind` v této složce včetně obrázků a soubor `library.json` s oblíbenými, skupinami, nedávnými odkazy a vlastními motivy. Další samostatné nastavení modulu se neukládá. Dřívější knihovna se při založení spravovaného úložiště převezme a původní soubor zůstane na disku. Dřívější mapu lze do spravované složky zkopírovat pomocí **Uložit jako**. Spravované odkazy se ukládají relativně k cílovému profilu.

Samostatné mapy uložené mimo tuto složku, cíle odkazů, PNG/PDF výstupy, rozpracované změny, místní `recovery.mmind` a dočasné soubory zůstávají mimo zálohu. Metadata samostatných map zůstávají v knihovně a obsahují jejich původní absolutní cestu. Čistě konfigurační automatický plán vynechává binární komponenty podle stávajících pravidel Backup V2.

Obnova používá **Nahradit místní data** a zavedenou transakční výměnu složky s ověřením kandidáta a bodem návratu. Pro tuto výměnu platí limit 63 map a katalog, s názvy map z ASCII písmen, číslic a pomlček o délce 1–60 znaků před příponou. Na místním NTFS zůstává možné používat samostatné soubory včetně dlouhých a českých názvů. Při chybějící spravované mapě evidované v knihovně nebo při poškozeném dokumentu se nepublikuje neúplný archiv. Před obnovou Shell chrání rozepsanou mapu i při výběru jiného modulu.

### MM-03C · cílené ověření

Nový průchod produkčními službami Shellu `--mastermind-backup` prošel za 14,7 sekundy. Obsahoval prázdný profil, ruční zálohu, import a selektivní obnovu do odděleného profilu. Obnovená mapa o 25 uzlech na dvou listech se otevřela přímo z knihovny s třemi obrázky PNG/JPEG, vztahem a motivem. Druhá mapa měla 200 uzlů. Oba soubory byly menší než 10 MB. Zachovaly se skupina, oblíbené, vlastní motiv a soubory Shellu a Calendaru na cíli. Ověřeno odmítnutí chybějící a poškozené spravované mapy i neplatného archivu. Obsah archivu potvrdil vyloučení samostatné mapy, cíle odkazu a technického souboru.

Opakovaný editorový běh `--mastermind` prošel 4/4 na dotčených cestách včetně odmítnutí zmrazení s neuloženou mapou. Poslední běh obou sad včetně sestavení trval 47,2 sekundy. Vizuálně zkontrolovány nové popisy v knihovně a editor v obou motivech v rozsahu dotčených ovládacích prvků. Publikovaný EXE a karta záloh se ověřují v MM-03D. Plošná regrese, automatický běh podle plánu, havarijní ukončení během obnovy, fyzické DPI, čtečka obrazovky a další typy úložišť se v MM-03C nespouštěly.

### MM-03D · kandidát vydání

Spustit `artifacts/mm03/candidate/RadimHub.Shell.exe` a otevřít Mastermind na Domů. Kandidát používá samostatný profil `artifacts/mm03/data`. Pro zálohu otevřít **Nastavení → Zálohování a údržba → Ruční záloha**. V části **Obnova** vybrat Mastermind a **Nahradit místní data**.

Připravené verze jsou **Mastermind 0.1.0** pro první vydání a **Shell 0.13.0** pro přidání modulu a jeho napojení na Backup V2. Changelogy obou verzí jsou součástí Shellu. Backup 2.1.0 a Restore 1.1.0 poskytují Mastermindu přístup ke stávajícím interním kontraktům. Jejich engine, formát a veřejné rozhraní se nemění, proto se samostatně nevydávají.

Publikovaný self-contained Release Windows x64 prošel ověřením startu, aktivní karty a plátna, verze v přehledu **O aplikaci**, volby Mastermindu v ruční záloze a běžného ukončení s kódem 0. Cílené ověření finálního rozhraní trvalo 12,7 sekundy. Snímky jsou v `artifacts/mm03/evidence`. Restart po obnově se ověřil otevřením nástupnického Shellu nad cílovým profilem v testu. Automatické spuštění nového procesu po obnově se v kandidátovi neopakovalo.

Na jiném počítači se lokální sestavení a testovací data znovu vytvoří. SDK 10.0.400 zde při obnově a publikaci jedním příkazem vrátilo NETSDK1047. Samostatná obnova balíčků výslovně pro win-x64 a následná publikace proběhly za 51,8 sekundy. Inkrementální publikace po poslední změně textu trvala 10,8 sekundy.

```powershell
dotnet restore src/RadimHub.Shell -r win-x64 -p:SelfContained=true -p:MastermindCandidate=true -p:RestoreLockedMode=true
dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained true --no-restore -p:MastermindCandidate=true -o artifacts/mm03/candidate
New-Item -ItemType Directory -Force artifacts/mm03/evidence
dotnet run --project tests/RadimHub.Tests -c Release -- --mastermind-backup "$PWD\artifacts\mm03\evidence"
dotnet run --project tests/RadimHub.Tests -c Release -- --mastermind "$PWD\artifacts\mm03\evidence"
```

**Autorský verdikt GO k závěrečnému schválení vydání.** Izolovaný kandidát splňuje schválenou akceptaci MM-03. Před finálním vydáním zbývá závěrečný souhlas a samostatně schválená regresní brána podle AGENTS.md.

## Stav předání MM-RELEASE · vydání 17. 12. 2026

**Schválení uživatele (17. 12. 2026):** uživatel schválil produkční vydání Mastermindu z větve `feature/mastermind` (výchozí commit `23d1f87`), výslovně souhlasil s vynecháním plošné regrese a akceptoval výsledky cílených testů MM-01 až MM-03.

- **Vydané verze:** **Mastermind 0.1.0** (`src/Modules/Mastermind/RadimHub.Mastermind.csproj`) a **Shell 0.13.0** (`src/RadimHub.Shell/RadimHub.Shell.csproj`), včetně changelogů přibalených do Shellu (`RadimHub.Changelog.Mastermind`, `RadimHub.Changelog.Shell`). Ostatní komponenty zůstávají beze změny verze podle AGENTS.md (Backup 2.1.0 a Restore 1.1.0 mění pouze `InternalsVisibleTo` pro `RadimHub.Mastermind`).
- **Rozsah testů a výjimka:** převzaty výsledky cílených testů MM-01 až MM-03 (`--mastermind`, `--mastermind-backup`, ověření kandidáta MM-03D). Plošná regrese nebyla spuštěna na základě výslovného schválení uživatele.
- **Uzavření RH-065:** etapa prvního vydání Mastermindu (MM-01 až MM-03) je uzavřena v dokumentaci a roadmapě. Budoucí modernizace inspirovaná Xmindem a odložený funkční backlog zůstávají v [ROADMAP.md](ROADMAP.md#rh-065--mastermind) k samostatnému rozhodnutí. Další modul se nezahajuje.
- **Git:** dokumentační commit schválení a uzavření `688a8bc` na `feature/mastermind` (nad `23d1f87`), merge commit do `main` **`bc273a3`** (`Merge RH-065 / MM-RELEASE – Mastermind 0.1.0 a Shell 0.13.0`), `origin/main` i `origin/feature/mastermind` odeslány bez force push (ověřeno `git ls-remote`). Původní nesouvisející změna `tests/RadimHub.ImageBatch.Tests/packages.lock.json` zůstala necommitovaná a nedotčená.
- **Produkční sestavení z `main` `bc273a3`:** `dotnet restore src/RadimHub.Shell -r win-x64 -p:SelfContained=false -p:RestoreLockedMode=true` a `dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false --no-restore -p:DebugType=None -p:DebugSymbols=false -o artifacts/mm-release/release` bez příznaků kandidáta (`MastermindCandidate` ani `CalendarCandidate`), bez chyb a varování (1 m 6 s). Výstup v `artifacts/mm-release/release` má 242 souborů včetně `RadimHub.Shell.exe` (`0.13.0+bc273a3`), `RadimHub.Mastermind.dll` (`0.1.0+bc273a3`), `SkiaSharp.dll` (`3.119.4`), `libSkiaSharp.dll`, `ThirdPartyNotices/SkiaSharp.txt`, `ThirdPartyNotices/Skia-Win32.txt`, `XmlWorker/RadimHub.XmlWorker.exe` a 20 přibalených changelogů (`RadimHub.Changelog.Mastermind` přítomen). Ostatní komponenty beze změny verze (Calendar `0.7.0`, Backup `2.1.0`, Restore `1.1.0`, Integration `2.1.0`, Controls `0.6.0`, Core `0.6.0`, Pathfinder `1.17.1`, Prism `0.9.0`, Synapse `0.7.1`, Memoir `0.1.1`). Na jiném počítači je nutné nové sestavení (`artifacts/` se nepřenáší).
- **Nedokončeno – aktualizace `artifacts/current` a test startu produkčního EXE (blokátor):** z `D:\Projects\RadimHUB\artifacts\current\RadimHub.Shell.exe` po celou dobu běží uživatelská instance RadimNexusu (PID `380`, Shell `0.12.0+be55214`). V souladu s omezením nebyla bez souhlasu ukončena. Proto nebylo možné bezpečně zrcadlit `artifacts/mm-release/release` do `artifacts/current` ani spustit produkční `RadimHub.Shell.exe` v izolovaném profilu (produkční EXE drží zámek jediné instance `IsSingleInstance = true` a `--pathfinder-published` běh při existujícím procesu `RadimHub.Shell` odmítá). Po ukončení běžící instance uživatelem zbývá:
  1. `robocopy D:\Projects\RadimHUB\artifacts\mm-release\release D:\Projects\RadimHUB\artifacts\current /MIR` (ověřit, že neběží žádný proces `RadimHub*`),
  2. ověřit základní start a korektní ukončení produkčního `artifacts/current/RadimHub.Shell.exe` v izolovaném profilu (`dotnet run --project tests/RadimHub.Tests -c Release -- --pathfinder-published D:\Projects\RadimHUB\artifacts\current\RadimHub.Shell.exe D:\Projects\RadimHUB\artifacts\mm-release\evidence`).
- **Známá omezení:** kromě výše uvedeného blokátoru výměny `artifacts/current` a testu startu produkčního EXE zůstávají neověřené oblasti z MM-01 až MM-03 (plošná regrese vynechána se souhlasem uživatele, fyzické vyšší DPI, čtečka obrazovky, automatický běh zálohy podle plánu, havarijní ukončení během obnovy, automatické spuštění nástupnického procesu po obnově v produkčním EXE, limit 63 spravovaných map s ASCII názvy 1–60 znaků pro transakční obnovu). Ostrá uživatelská data nebyla dotčena.
