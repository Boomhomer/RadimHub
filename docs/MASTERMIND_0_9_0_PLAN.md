# Mastermind 0.9.0: nové druhy diagramů

**Stav: dokončeno a sloučeno do `main` 31. 12. 2026 jako Mastermind `0.9.0`.** Schválení platí pro rozsah 0.9.0, náhledy, testy bez plné regrese, akceptaci a rozdělení na tři vydání. Upřesňuje a zmenšuje [původní plán z 25. 12. 2026](#původní-plán-25-12-2026), který zůstává níže jako podklad pro 0.9.1 a 0.9.2. Kde se liší, platí tato část.

**Základ:** vydaný Mastermind 0.8.0. Návrh vychází ze čtení kódu v `main` afc1b6b, nic nebylo spuštěno. Značka **[O]** je ověřeno v kódu, **[P]** je předpoklad k ověření v bloku A.

## P1. Záměr

- Nakreslím postup s rozhodnutím, větvemi Ano a Ne a návratem o krok zpět.
- Rozdělím úkoly podle důležitosti nebo firmu podle SWOT a položky mezi poli jen přetáhnu.
- Zakreslím, co na čem závisí, bez povinného středu mapy.
- Hotovou mapu do nového diagramu přepnu a zase zpět, bez přepisování.

Jeden uživatel, Windows 11, mapy nejčastěji do 50 témat, výjimečně kolem 200.

## P2. Rozdělení na tři vydání

Původní rozsah byl jedna velká etapa s náročností 8/10. Navrhuji tři menší vydání, která na sebe navazují. Nic z původního plánu se neruší.

| Verze | Obsah | Náročnost |
|---|---|---|
| **0.9.0** | Šest diagramů, pět tvarů, vedení spojnic, zarovnání, osm šablon | 7/10 |
| **0.9.1** | Osm motivů, osm palet, editor motivu s živým náhledem, čtyři šablony | 5/10 |
| **0.9.2** | Vlastní SVG ikony a ilustrace, rozhodnutí o nových značkách na tématech | 6/10 |

Důvod: 0.9.0 mění formát map a kreslení, 0.9.1 jen vzhled a 0.9.2 čte cizí soubory a možná přidá knihovnu. Každá část jde vyzkoušet a případně opravit samostatně. Schválené je jen 0.9.0 a toto rozdělení. 0.9.1 a 0.9.2 dostanou vlastní stručný plán.

## P3. Náhledy

Určují rozložení, texty a směr vzhledu, obsah je vymyšlený. Vedle PNG leží stejnojmenné SVG s přesnými rozměry a barvami. Místo celé SVG sady z původního plánu stačí tyto podklady, miniatury šablon a struktur kreslí aplikace sama.

| Obrazovka | Náhled |
|---|---|
| 1. Vývojový diagram a vlastnosti spojnice | [png](design/mastermind-090/1-proces.png) |
| 2. SWOT, tmavě, přesun položky | [png](design/mastermind-090/2-swot.png) |
| 3. Matice priorit | [png](design/mastermind-090/3-priority.png) |
| 4. Síť, tvary, zarovnání, tažení nové spojnice | [png](design/mastermind-090/4-sit.png) |
| 5. Cyklus a nová galerie struktur | [png](design/mastermind-090/5-cyklus.png) |
| 6. Osm motivů, až pro 0.9.1 | [png](design/mastermind-090/6-motivy-0.9.1.png) |

## P4. Rozsah 0.9.0

### 1. Šest diagramů

| Diagram | Jak se chová |
|---|---|
| **Vývojový** | Kroky shora dolů, rozhodnutí, popsané větve, návratové šipky. Rozloží se sám. |
| **Procesní řada** | Totéž zleva doprava. Oba směry jdou kdykoli přepnout. |
| **Síť** | Volně rozmístěné uzly bez povinného středu, pojmenované spojnice, i několik oddělených skupin. |
| **SWOT** | Čtyři pole s položkami. Pole jsou běžná hlavní témata, jdou přejmenovat a obarvit. |
| **Priority** | Stejná matice s popisky os. Připravené názvy: Udělat hned, Naplánovat, Předat dál, Vypustit. |
| **Cyklus** | Hlavní témata v kruhu po směru hodin, mezi nimi šipky, od posledního k prvnímu. Podtémata vně kruhu. |

- **Galerie struktur** se rozdělí na Mapy, Postup a čas, Souvislosti a Rozbor. Celkem 13 voleb.
- **Přepnutí** hotové mapy je jeden krok Zpět. Zachová texty, poznámky, přílohy, odkazy, vztahy, vlastní vzhled i uložené ruční pozice.
- **Matice s jiným počtem hlavních témat než čtyři** nic neskryje. Další pole pokračují v další řadě po dvou. Názvy polí se doplní jen do nové prázdné mapy.
- Nové diagramy platí pro celý list, ne pro jednu větev. Stejně to dnes má Časová osa, Ishikawa a Radiální **[O]**.

### 2. Práce s kroky a spojnicemi

- **Tažením z okraje** vybraného uzlu vznikne spojnice. Puštění do prázdna založí nový uzel. Funguje ve vývojovém diagramu, řadě, síti a volném rozložení. Tab a Enter fungují dál.
- **Vedení:** přímé, lomené, nebo oblouk. Strana začátku a konce je automatická, nebo zvolená. Jedním úchytem jde čára odsunout, popisek jde posunout zvlášť. Posuny drží při přesunu uzlů a tlačítko je vrátí na automatické.
- **Popisek** má rychlé volby Ano a Ne.
- **Smazání kroku** uprostřed postupu smaže jen ten krok a napojí sousedy. V mapách se dál maže celá větev.
- **Pořadí:** Alt+šipky posunou téma mezi sourozenci dřív nebo později. Dnes to nejde vůbec **[O]** a v cyklu, matici i postupu je to nutné. Bude to fungovat i ve starých strukturách.

### 3. Tvary

Přibude Rozhodnutí, Data, Příprava, Databáze a Dokument ke čtyřem dnešním. Vybírají se z obrázků místo rozbalovacího seznamu a platí ve všech strukturách. Uzel se zvětší tak, aby se text do tvaru vešel.

### 4. Zarovnání

Při výběru dvou a více uzlů v síti a volném rozložení se ukáže lišta: zarovnat na hrany nebo středy a rozložit rovnoměrně. Přichytávání k mřížce jde zapnout, Alt ho při tažení potlačí. Výchozí stav je vypnuto. Každá akce je jeden krok Zpět.

### 5. Osm šablon

Procesní diagram, Rozhodovací strom, Zákaznická cesta, SWOT, Eisenhowerova matice, PDCA, Síť závislostí a Architektura aplikace. Všechny jsou běžné upravitelné mapy.

### 6. Oprava zápisu knihovny

Uložení knihovny map občas skončí odepřeným přístupem, když soubor krátce drží jiný program (nález z 0.8.0). Zápis se před hlášením chyby několikrát krátce zopakuje. Je to malá oprava uvnitř Mastermindu a chrání data, proto ji navrhuji přibrat.

### Nutné, užitečné a volitelné

| Zařazení | Položky |
|---|---|
| Nutné | Diagramy, tažení spojnic, lomené vedení a popisky, pořadí sourozenců, tvary Rozhodnutí a Data, formát a export |
| Užitečné, v rozsahu | Zbylé tři tvary, zarovnání a mřížka, šablony, oprava zápisu knihovny |
| Mimo rozsah | viz následující část |

### Co jde jinam

| Položka | Kam |
|---|---|
| Osm motivů a palet, editor motivu, šablony PESTLE, Projektový plán, Produktová roadmapa, Porovnání variant | **0.9.1** |
| Vlastní SVG ikony a ilustrace, výměna znaků na tématech za značky z katalogu | **0.9.2** |
| Rodokmen (rozhodnutí Radima 31. 12. 2026) | **0.10.0** |
| Víc ručních bodů na jedné spojnici, cyklus proti směru hodin, vlastní počet sloupců matice, dráhy (kdo krok dělá) | **0.10.0**, návrh |
| Export více listů najednou, vícestránkové PDF, Excel a CSV | **0.10.0**, návrh |
| Otevírání `.mmind` z Průzkumníka, záloha rozložení oken, zápis zotavovací kopie mimo hlavní vlákno | **0.10.0**, návrh; první položka mění Shell |
| Zkratky po otevření z Domů až po kliknutí (Shell), překreslení rozbalovacího pole (Controls) | samostatná malá oprava společných částí, neschválená |
| Kompatibilita .xmind | odložená jako dosud |
| BPMN a UML, simulace, obecný editor SVG | nedělá se, tak už původní plán |

Memoir počítá s SVG obrázky „nejdřív po Mastermindu 0.9.0“. Po rozdělení to znamená po **0.9.2**.

## P5. Data a zálohy

- **Formát `.mmind` se zvýší z verze 6 na 7.** Čtečka 0.8.0 neznámé položky i verze odmítá **[O]**, takže bez zvýšení to nejde. Staré mapy 1 až 6 se otevřou beze změny vzhledu.
- **Mapu uloženou v 0.9.0 už 0.8.0 neotevře**, ani když nové diagramy nepoužívá. Odmítne ji bez přepsání. Stejné to bylo u předchozích verzí. Před aktualizací proto udělat zálohu.
- **Limity zůstávají:** 16 MiB na mapu, 10 000 témat.
- **Zálohy** se nemění, mapy se zálohují jako celé soubory. Shell, Backup ani Restore se neupravují **[P]**, potvrdí test zálohy a obnovy.
- **Výměnný JSON** dostane verzi 2 s novými strukturami, popiskem vstupní šipky a vedením vztahů. Verze 1 se čte dál. Markdown a OPML přenesou osnovu jako dnes a na vynechané spojnice upozorní.

## P6. Technický návrh

- **Struktury:** `Structure` rozšířit o `Process`, `Matrix`, `Cycle` a `Network`. Vývojový diagram a řada jsou `Process` s volbou směru, SWOT a Priority jsou `Matrix`. Směr a čtyři popisky os patří k listu.
- **Postup** používá dál rodiče a pořadí: hlavní vstupní šipka kroku je vazba na rodiče, ostatní šipky včetně návratů jsou vztahy. Osnova, dědění vzhledu, schránka, sbalování a převod do mapy proto fungují bez druhého modelu. Uživatel rozdíl nevidí, obě čáry se vybírají a upravují stejně. Uzel k tomu potřebuje popisek vstupní šipky.
- **Tažení spojnice:** cíl bez rodiče se připojí jako další krok, pokud nevznikne kruh. Jinak vznikne vztah. Mezi dvěma uzly smí být jen jeden vztah **[O]**, to zůstává; opačný směr se řeší šipkou na obou koncích.
- **Rozložení postupu:** vrstva kroku je nejdelší cesta od začátku, hrany uzavírající smyčku se vynechají. Pořadí ve vrstvě podle rodiče a pořadí sourozenců. Návratové šipky vedou po straně. Vlastní krátký algoritmus, bez nové knihovny. Na složitém grafu se šipky mohou křížit, proto existuje ruční úchyt.
- **Síť** ukládá ruční pozice jako `Free`. Podmínky na `Structure.Free` sjednotit do jedné funkce. Kořen se kreslí jako běžný uzel; po jeho smazání převezme jeho roli jiný uzel.
- **Matice:** `Geometry` přidá obdélníky polí. Klepnutí a puštění do pole míří na jeho hlavní téma, přesun položky je dnešní `Attach`.
- **Vztah** dostane způsob vedení, strany obou konců a posun čáry a popisku. Výchozí hodnoty odpovídají dnešnímu oblouku, takže staré mapy nezmění vzhled.
- **Tvary** mají jednu společnou cestu pro kreslení, obrys, zásah myší i stín výběru. Dnes je tvar rozepsaný zvlášť v `Box` a `Renderer` **[O]**.
- **Jediná geometrie** pro plátno, minimapu, tisk, PNG, PDF a SVG zůstává. `DefaultCalloutOffset` dnes zkouší všechny struktury **[O]**; omezit na dosavadních sedm a právě používanou, ať vložení komentáře nezpomalí.
- **Ohraničení, souhrny a komentáře** fungují ve vývojovém diagramu, řadě, síti a cyklu. V matici zůstanou uložené, ale kreslí se jen komentáře, aby nepřekryly pole.

## P7. Bloky

| Blok | Obsah | Náročnost |
|---|---|---|
| A | Formát 7, tvary, vedení a popisky spojnic, pořadí sourozenců, oprava zápisu knihovny | 6/10 |
| B | Vývojový diagram, řada, síť, tažení spojnic, zarovnání | 7/10 |
| C | Matice, cyklus, galerie struktur, šablony, JSON 2 | 5/10 |
| D | Exporty a tisk, vizuální kontrola, kandidát pro Windows, report | 3/10 |

Po bloku B dostane Radim snímky skutečné aplikace. Práce na C na odpověď nečeká.

## P8. Testy

- **V cloudu, cíleně:** nová sada pro šest diagramů, spojnice, tvary, převody tam a zpět, Zpět a Znovu, uložení a načtení, JSON 2 a odmítnutí vadné mapy verze 7. Data: šest map po 10 až 30 tématech a jedna s 200.
- **Staré mapy:** PNG z dosavadních sedmi struktur musí být bajtově shodné s 0.8.0, jako při kontrole 0.8.0.
- **Dosavadní sady Mastermindu** jednou na konci.
- **Na Windows (agent na PC):** ovládání skutečnou myší a klávesnicí ve všech šesti diagramech, světle a tmavě, 100 a 150 %, malé okno, export PNG, PDF a SVG, tisk do PDF, záloha a obnova mapy verze 7, otevření kopie starší mapy.
- **Plná regrese celé aplikace se nespouští**, společné části se nemění. AGENTS.md ji před vydáním jinak vyžaduje, schválením rozsahu tedy Radim schvaluje i tuto výjimku. Kdyby se společná část změnit musela, práce se zastaví a zeptá se.
- Odhad cílených testů: do 10 minut na blok, do 15 minut na konci, bez sestavení.

## P9. Hotovo, když

- všech šest diagramů jde vytvořit, upravit, uložit, znovu otevřít, vytisknout a exportovat,
- reklamační postup z náhledu 1 jde nakreslit celý myší i klávesnicí, včetně návratové šipky s popiskem,
- položka matice změní pole přetažením a cyklus pořadí klávesami,
- přepnutí mapy na každý nový diagram a zpět nic neztratí a je to jeden krok Zpět,
- staré mapy vypadají stejně a kopie před aktualizací jde obnovit,
- skutečné okno odpovídá náhledům, odchylky jsou v reportu zdůvodněné.

Schválením plánu Radim schvaluje rozsah, náhledy, testy a tyto podmínky. Začátek programování, sloučení a vydání schválí zvlášť.

## Stav předání 0.9.0

- 31. 12. 2026: plán a náhledy schválené.
- 31. 12. 2026: implementace bloků A–D dokončena na větvi `feature/mastermind-0.9.0`, verze Mastermindu zvýšena na `0.9.0` a sloučeno do `main` (se souhlasem Radima; společné části, Shell `1.4.0` ani ostrý profil beze změny):
  - **Blok A:** formát `.mmind` verze 7 (s odmítnutím prvků v7 v souborech v1–v6 a zpětným načtením v1–v6), 5 nových tvarů (`Rozhodnutí`, `Data`, `Příprava`, `Databáze`, `Dokument`) + vizuální 3×3 výběr tvarů (`ShapePicker`), vedení spojnic (`Přímá`, `Lomená`, `Oblouk`), strany kotev, ruční úchyt ohybu, posun popisku, rychlé volby `Ano`/`Ne`, tlačítko `Vrátit automatické vedení`, řazení sourozenců (`Alt+šipky`) napříč všemi strukturami a opakování zápisu knihovny při přechodné chybě přístupu.
  - **Blok B:** `Vývojový diagram` (`Process/TopDown`) a `Procesní řada` (`Process/LeftRight`) s vrstveným DAG rozložením, zpětnými šipkami po straně, jednotným výběrem a inspektorem `Spojnice` pro vstupní šipky kroků i vztahy, mazáním kroku uprostřed se spojením sousedů, `Síť` (volné uzly, kořen jako běžný uzel, převzetí kořene při smazání), tažení nové spojnice z okrajových bodů vybraného uzlu (puštění do prázdna založí nový uzel) a plovoucí lišta zarovnání/rozložení + přichytávání k mřížce (`Alt` potlačí, výchozí vypnuto).
  - **Blok C:** `Matice 2×2` (`SWOT` a `Matice priorit` se 4 editovatelnými popisky os v inspektoru, přesun položek tažením do obdélníku pole, další pole v řadách po dvou, ohraničení/souhrny uložené ale nevykreslované, komentáře zachované), `Cyklus` (hlavní témata v kruhu po směru hodin se směrovými šipkami, podtémata vně kruhu), galerie struktur ve 4 skupinách (13 voleb), 8 nových šablon (celkem 16 továrních šablon), výměnný JSON v2 (v1 se čte dál, Markdown/OPML hlásí vynechané vztahy a popisky vstupních šipek).
  - **Blok D a ověření (Release, 0 varování, 0 chyb):**
    - `--mastermind-090`: **4/4 PASS** (Bloky A–D, PNG/PDF/SVG exporty a `PrintLayout` všech 6 nových diagramů, 200uzlové mapy, **bajtová shoda PNG 7/7 starých struktur proti vydanému 0.8.0 v `artifacts/current`**).
    - Všech 9 dosavadních sad Mastermindu (`--mastermind-ds` 6/6, `--mastermind-nc` 6/6, `--mastermind-gs` 5/5, `--mastermind-gs-rf` 4/4, `--mastermind-dm` 9/9, `--mastermind-dx` 8/8, `--mastermind-gs-storage` 1/1, `--mastermind` 4/4, `--mastermind-backup` 1/1): **44/44 PASS** (celkem **48/48 PASS**).
    - Izolovaný kandidát připraven v `artifacts/candidates/mastermind/app` (s izolovanými daty v `artifacts/candidates/mastermind/data`, ostrý profil nedotčen).
    - Vizuální kontrola skutečného okna (světlo/tma, malé okno 840×600) odpovídá návrhům `1-proces.png` až `5-cyklus.png`.
    - **Ruční kontrola na Windows (P8):** 150 % DPI a fyzický tisk do `Microsoft Print to PDF` necháno k ověření v izolovaném kandidátu.

---

# Původní plán (25. 12. 2026)

*Podklad pro 0.9.1 a 0.9.2. Pro 0.9.0 platí část výše.*

**Projekt:** Boomhomer/RadimHub · RadimHub.Mastermind  
**Stav:** produktový směr a dokumentace schváleny 25. 12. 2026; implementace nezahájena.  
**Základ:** vydaný Mastermind 0.8.0 (ověřit skutečné verze, SHA a kontrakty při zahájení).  
**Navržená větev:** `feature/mastermind-advanced-diagrams` (až po souhlasu).  
**Orientační náročnost:** 8/10.  
**Zdroje:** [ROADMAP.md](ROADMAP.md), [RH-065, §3 a §4](MASTERMIND_RH065.md), [MM-DS 0.4.0](MASTERMIND_DIAGRAM_STRUCTURES.md), [MM-GS 0.6.0](MASTERMIND_0_6_0_PLAN.md), [review fix 0.6.1](MASTERMIND_0_6_1_REVIEW_FIX.md), [MM-DM 0.7.0](MASTERMIND_0_7_0_PLAN.md), [MM-DX 0.8.0](MASTERMIND_0_8_0_PLAN.md), [design standard](MODULE_DESIGN_GUIDELINES.md), [AGENTS.md](../AGENTS.md).

Cílem je více než klasická myšlenková mapa: profesionální desktopový editor diagramů se společným jádrem, nativně editovatelným obsahem, bohatšími vizuálními možnostmi a vlastní identitou RadimNexusu. Schválený směr a níže popsané cílové počty nejsou schválením zahájení vývoje; konkrétní technický kontrakt, rozpočet, prototypové volby a zahájení potvrdit podle AGENTS.md.

## 1. Rozsah a cíle

| Oblast | Výchozí stav 0.6.1 | Cíl 0.9.0 |
|---|---:|---:|
| Uživatelsky dostupné diagramové varianty | 7 | 13 |
| Tovární motivy | 8 | 16 |
| Tovární palety větví | 6 | 14 |
| Tovární šablony | 8 | nejméně 20 |
| Grafické prostředky | SKPath ikony + vlastní PNG | také vlastní statické SVG |
| Vizuální podklady | stávající galerie | vlastní SVG Vector Design Kit pro vývoj |

Sedm stávajících struktur: Mind, Tree, Organization, Free, Timeline, Ishikawa, Radial. Cílových 13 variant znamená šest nových uživatelsky rozlišitelných režimů, ne nutně šest nových hodnot enumu nebo šest samostatných datových modelů. Před zahájením porovnat s výsledkem 0.8.0 a znovu potvrdit výchozí počty.

Nutné: šest nových diagramových variant, Vector Design Kit, bezpečný SVG import, nové motivy/palety, správa a živý náhled vlastních motivů, nové tvary a spojnice, 12 šablon, integrace a kvalifikace. Mimo rozsah: BPMN/UML sémantika a validace, procesní simulace, automatické převádění libovolného SVG obrázku na editovatelnou mapu, CAD, cloud, spolupráce, samostatný plánovač, .xmind, XLSX/CSV, redesign Shellu. Ostatní rodiny RH-065 zůstávají backlogem.

## 2. MM-AVD-01 — Diagramy a uspořádání

| Varianta | Reálný pracovní tok | Návrh sdílení |
|---|---|---|
| Flowchart | začátek/konec, proces, rozhodnutí, větvení, popisky Ano/Ne, návratové hrany | společný procesní graf a směrové vztahy |
| Process Map | horizontální/vertikální řada kroků, návaznosti a větvení | tentýž graf s procesním výchozím presetem |
| Concept / Network Map | volné uzly, propojení, více nezávislých skupin, pojmenované vztahy | volný layout a stávající vztahy s cíleným rozšířením |
| SWOT | čtyři editovatelné kvadranty: silné/slabé stránky, příležitosti/hrozby | parametrizovaný maticový layout |
| Priority Matrix | dvě osy, čtyři editovatelné kvadranty, přesun položek | stejný maticový layout s jinými popisky |
| Cycle Diagram | kruhová sekvence kroků, návrat na začátek | reuse radiální geometrie a směrových vztahů, pokud vyhovuje |

- Rozlišit hierarchii vlastnictví uzlů od grafických hran. Smyčky a vícenásobné vstupní hrany povolit v grafických vztazích, nikoli vytvořením cyklické rodičovské hierarchie. Nevytvářet druhý editor ani paralelní ukládání.
- Procesní diagram umožní vytvoření a explicitní propojení dvou uzlů, odpojení/připojení hrany, volbu směru, popisek a změnu geometrie. Automatické rozložení se přizpůsobí velikostem uzlů; cyklické procesy zůstanou platné. Přesná volba algoritmu až po prototypu.
- Network nemusí v UI vnucovat viditelný kořen. Pokud jej stávající model potřebuje, zachovat jeho interní význam; neskrývat ani neztrácet existující uživatelský kořen při převodu. Připojení a výběr fungují bez nutnosti opravovat rodiče.
- Matice: srozumitelné popisky os a kvadrantů, editace textu, změna pořadí a drag/drop položky mezi kvadranty. Není to tabulkový kalkulátor. Cycle: směr a pořadí kroků, přizpůsobení čitelné geometrii; žádné výpočetní/simulační chování.
- Galerie struktur seskupená podle rodiny, společný kontextový inspektor a náhled změny. Každá varianta je skutečně použitelná (ne pouze obrázek / prázdný placeholder). Podporované kombinace struktur na úrovni větví explicitně dokumentovat; nevnucovat grafové nebo maticové režimy do hierarchické větve, pokud to nedává smysl.
- Převody mezi strukturami jsou vratné jedním Undo; zachovat ID, obsah, přílohy, poznámky, interní odkazy, explicitní formátování a vztahy. Při nepodporované kombinaci nabídnout jasné vysvětlení a ponechat původní dokument. Ruční pozice/připnutí nepřepisovat tiše.

**Akceptace:** šest editovatelných variant v galerii, každou lze vytvořit, upravit, uložit, načíst a exportovat. Rozhodovací tok s návratovou hranou, nezávislá síť se smyčkou, přemístění položky v matici, editovatelný cyklus a Undo/Redo fungují. Všechny původní struktury zůstávají použitelné.

## 3. MM-AVD-02 — SVG Vector Design Kit a import SVG

### A. SVG podklady pro implementaci (hlavní vizuální zadání uživatele)

**Společný zdroj:** [RadimNexus Design Kit](RADIMNEXUS_DESIGN_KIT.md) je autoritativní pro znovupoužitelné tovární ikony a vizuální tokeny. V Mastermind 0.6.1 je 48 existujících SKPath ikon; jejich převzetí řeší samostatná etapa [společný katalog ikon](ICON_CATALOG_PLAN.md), která proběhne dřív; 0.9.0 z ní čerpá, rozšíří o nové ikony galerii a rozhodne o výměně znaků na uzlech za nové značky. Staré mapy musí zachovat vzhled a ID. Specifické diagramové tvary, motivy a makety 0.9.0 zůstávají v modulovém Kitu; běžné ikony se nevytvářejí dvakrát. Uživatelské ikony, šablony a přílohy nadále náleží jednotlivým modulovým úložištím. Sdílená změna vyžaduje ověření skutečných konzumentů.

Před implementací UI a nových vizuálních prvků připravit původní vektorové referenční podklady do `docs/design/mastermind-090/`. SVG není jen exportní formát; zde jde především o návrhové podklady pro implementujícího agenta. Nejde o hotové assety v okamžiku schválení plánu.

| Sada | Obsah |
|---|---|
| `diagrams/` | šest nových diagramových variant, názorná reálná data, sjednocené náhledy; kontrola souznění se sedmi stávajícími |
| `themes/` | osm nových motivů nad stejnou reprezentativní mapou, osm palet; srovnat typografii, hrany, pozadí a kontrasty |
| `symbols/` | referenční tvary uzlů, rozhodnutí, proces, terminátor, data, databáze, dokument, další schválené symboly; běžné uzly zachovat |
| `connectors/` | přímé, ortogonální, zakřivené spojnice, šipky, popisky, kotevní a editační body |
| `templates/` | miniatury 12 nových šablon s odpovídajícím skutečným obsahem |
| `ui/` | nové galerie, editor motivů, výběr tvarů a spojnic, kontextový inspektor, potřebné ikony; běžné a minimum okna, světlo/tma |

- Připojit index/README se seznamem souborů, účelem, základními tokeny (barvy, velikosti, odstupy, typografie, tloušťky tahů, poloměry), mapováním na skutečné funkce a jasným rozlišením světlého/tmavého UI od motivu samotné mapy.
- Samostatné SVG soubory s viewBox, škálovatelnými path a texty, bez vzdálených prostředků, skriptů, cizích log nebo kopírování proprietárních ikon. U autorských podkladů zaznamenat původ; případné třetí strany pouze s kompatibilní licencí a atribucí.
- Návrhy mají být kompaktní profesionální desktopové rozhraní s dominantním plátnem, ne screenshot obřího formuláře. Světlo/tma konzistentní, přístupný kontrast, dlouhé názvy a malé okno.
- V A předložit vizuální návrhy uživateli jako závaznou referenci. Po schválení se skutečný editor drží tohoto vizuálního směru; nutné odchylky zdůvodnit. Porovnat skutečné vykreslené snímky s návrhy v závěrečné kvalifikaci, nikoli zaměnit mockup za hotovou funkci.
- Statický SVG náhled není živá mapa: skutečnou geometrii, výběr, editaci a export nadále zajišťuje existující Geometry/Renderer (SkiaSharp). Galerie hotových šablon a motivů má používat skutečný renderer, pokud má zobrazovat uživatelská data.

### B. Vlastní vektorové prostředky v editoru

- Import vlastních SVG ikon do existující knihovny, výběr stejně jako PNG, deduplikace a oblíbené. Vložení statické SVG ilustrace do plátna využít existující obrazový/grafický objekt, pokud jeho kontrakt stačí; umístění a změna rozměru, odstranění a Undo/Redo. SVG lze použít i jako grafický symbol uzlu.
- V A ověřit bezpečnou statickou podmnožinu SVG a reálně dostupnou vektorovou vykreslovací cestu v aktuálním SkiaSharp. Preferovat jednotný renderer a otestovanou závislost s kompatibilní licencí. Nenahrazovat vektor rastrovou bitmapou a netvrdit, že je stále vektorová.
- Povolit pouze ověřené běžné tvary, path, skupiny, transformace, výplně a tahy v dokumentovaném rozsahu. Text a gradienty jen pokud je backend věrně a bezpečně zvládá; nepodporované SVG explicitně odmítnout nebo oznámit omezení před vložením. Žádné vykonávání skriptů, DTD, externích entit, aktivního HTML, foreignObject, událostí, síťových či diskových referencí, vzdálených fontů nebo rekurzivních externích prostředků. Stanovit limity vstupu, rozměrů, složitosti, XML hloubky a geometrie před nákladným zpracováním.
- Validovaný SVG prostředek přenositelně uložit do .mmind a vlastních knihovních prostředků v aktuálním `library.mmpack` (ověřit skutečný stav po 0.8). Stejné záruky při kopírování, šablonách, zotavení, záloze i obnově jako u PNG. Neoslabovat bezpečnostní kontroly a nesnižovat stávající kvóty.
- SVG export z MM-DX 0.8.0 rozšířit na nové objekty a struktury. Zachovat vektorovou ostrost při zoomu, SVG exportu i vektorovém PDF v rámci podporovaného backendu; PNG je úmyslně rastrový. Neimplementovat obecný SVG editor ani rekonstrukci mapy z cizího SVG.

**Akceptace:** vlastní bezpečné SVG lze vložit, uložit, znovu načíst, zkopírovat do jiné mapy a zahrnout do šablony; ve zvětšení je ostré a SVG výstup obsahuje skutečnou vektorovou geometrii. Vadný/aktivní SVG je odmítnut bez změny mapy nebo knihovny. Podklady ze sady A jsou schválené, reálné UI porovnané s návrhy.

## 4. MM-AVD-03 — Motivy, palety a editor motivů

Osm nových navržených rodin (přesné barvy a typografie z Vector Design Kitu):

| Motiv | Vizuální směr |
|---|---|
| Executive | profesionální modrošedý, čitelné hierarchie |
| Vintage | odstíny papíru, teplé hnědé, archivní charakter |
| Midnight | tmavé plátno, indigo a tyrkysové akcenty |
| Pastel | tlumené světlé vícebarevné větve s čitelným textem |
| Monochrome | černobílá a šedá, důraz na tvar a typografii |
| Bauhaus | geometrie, primární barvy, čisté plochy |
| Botanical | olivové a přírodní zelené odstíny |
| Nordic Pro | chladná šedozelená s teplým akcentem, odlišit od původního Nordic |

Nových osm palet: Corporate, Warm Earth, Deep Ocean, Pastel Spectrum, Grayscale, Primary, Botanical, Arctic (pracovní názvy). Paleta řídí barvy větví; motiv určuje celkový vzhled mapy, nikoli motiv Shellu. Tovární definice neměnné a bez kolizí identit s vlastními.

- Pokročilý editor motivu s živým náhledem na referenční i současné mapě, pokud je to efektivní. Upravit pozadí mapy, kořen, hlavní větve a podtémata odděleně: barvy, tvar, písmo/velikost, obrys, spojnice, rozestupy pouze tam, kde to podporuje existující model. Nepřidávat efekt bez implementace v rendereru.
- Založení vlastního motivu z kopie, pojmenování, uložení, přejmenování, odstranění, náhled a možnost zrušit změnu bez účinku; reuse správy palet/presetů 0.6.1. Zachovat `.mmstyle.json` a kompatibilní import/export. Pokud je nutná nová verze formátu, schválit a zdokumentovat ji.
- Výběr motivu z galerie je jedna logická operace Undo. Zachovat per-property dědění, původní vzhled v1–v6 při načtení, individuální výjimky a oddělení mapy od knihovních změn. Nevracet chyby řešené v MM-GS-RF.

**Akceptace:** 16 továrních motivů a 14 palet (nebo prokazatelně vyšší počet při změně výchozího stavu) skutečně použitelných; osm nových motivů vzájemně vizuálně odlišných, ne pouhé přebarvené miniatury. Uložení vlastního motivu a přenos na druhý profil bez samovolné změny dřívějších map.

## 5. MM-AVD-04 — Tvary, vztahy a geometrie

- Doplnit procesní tvary (kosočtverec/rozhodnutí, rovnoběžník/data, šestiúhelník, databázový válec, dokument) a využít existující obdélník/proces, kapsli/terminátor, elipsu. Základní shape ID stabilní, nové hodnoty pouze aditivně nebo verzovaně. Náhledy podle Kitu; jednotná logika rozměrů a hit-testu.
- Směrové/obousměrné šipky, plné/přerušované tahy, přímé, ortogonální a zakřivené spojnice; reuse stávajících vlastností. Editovatelné kotevní body a body vedení tam, kde mají smysl pro procesní a volné vztahy; zachovat automatické napojení při přesunu uzlu a nepřepisovat ruční nastavení při každém layoutu. Popisky nepřekrývat nečitelným způsobem bez možnosti posunu.
- Zarovnání na hrany/středy, rovnoměrné rozestupy a volitelné přichytávání k mřížce pro ruční práci; nezapínat snap bez možnosti vypnutí. Respektovat zoom, více výběrů a připnutí. Jedna hromadná akce = jeden Undo, zachovat výchozí zkratky.
- Používat stejnou geometrii pro kreslení, výběr, hit-test, minimapu, tisk a SVG/PNG/PDF. Nový tvar nebo hrana musí být skutečně editovatelná, nikoli statická grafika bez vazby na model.

**Akceptace:** složitější rozhodovací tok a volná síť se šipkami, popisky a ručními body se zachovají po save/load, přesunu a Undo; export odpovídá plátnu. Původní mapy a kombinované větve nezmění vzhled samovolně.

## 6. MM-AVD-05 — Galerie šablon

Doplnit nejméně 12 továrních šablon: Procesní diagram, Rozhodovací strom, SWOT, Eisenhowerova matice, PESTLE, Síť závislostí, Architektura aplikace, Zákaznická cesta, PDCA cyklus, Projektový plán, Produktová roadmapa, Porovnání variant.

- Kategorie podle účelu (Procesy, Analýza, Architektura, Plánování). Každá šablona obsahuje skutečně editovatelný typ diagramu nebo kombinaci existujících struktur, odpovídající motiv/paletu a užitečný startovní obsah. Náhled odpovídá skutečnému modelu a návrhovému SVG. Nezaměňovat statické pozadí nebo obrázek za editovatelnou šablonu.
- Tovární šablony neměnné; nový dokument ze šablony má vlastní identity, vnitřní reference přemapované a samostatná data. Zachovat správu vlastních šablon, volby vynechání poznámek/příloh, přenos SVG a bezpečné uložení. Žádné navýšení kvót bez schválení.

**Akceptace:** všech 12 nových šablon je v galerii, lze z nich vytvořit dokument, upravit jej a uložit bez změny zdrojové šablony.

## 7. MM-AVD-06 — Integrace, kompatibilita a kvalifikace

- V A zkontrolovat reálný výsledek 0.8.0, doménové typy, lifecycle více relací, nativní a výměnná schémata, renderer, export, šablony a `library.mmpack`. Současné v6 a 16 MiB jsou známý stav 0.6.1, nikoli předpokládaný kontrakt 0.8.0.
- Nové trvalé grafové/vektorové vlastnosti mohou vyžadovat aditivní verzi .mmind. Rozhodnout na základě prototypu, ne předem vyhlásit v7. Staré mapy otevřít beze změny vzhledu a dat; stará aplikace musí nový nepodporovaný formát bezpečně odmítnout, ne tiše přepsat. U výměnných formátů aktualizovat matici věrnosti; nepřenosné prvky pravdivě oznámit.
- Zachovat existující kapacitu společného úložiště (63 map + 128 ikon + 32 šablon při limitech aktuálního kontraktu), validaci, bezeztrátovost a kompatibilitu záloh. Nové zdroje testovat ve skutečném Backup V2 publish/restore, nikoli pouze ReadRevision; bez změn sdílených modulů, pokud nejsou doloženě nezbytné. Nedovolit destruktivní migraci, tiché ignorování konfliktu nebo přepis originálu při selhání.
- Cílené modelové/integrační testy nových variant, import, Undo/Redo a převody; tři až šest map po 20–50 uzlech, jeden společný reprezentativní scénář 200 uzlů (srovnání otevření, layoutu a změny motivu stejnou fixture), několik bezpečných a vadných SVG, šablony a test čtení staré mapy, obnovení do druhého čistého profilu. Nepřidávat masové stresové testy; limity a rozsah přesně potvrdit.
- UI snímky skutečné aplikace pro všech šest nových variant, výběr galerií/inspektoru a editoru motivu; běžné a minimální okno, světlo/tma, logické 100/150 % DPI. Fyzický DPI test pouze při dostupnosti, jinak NOT RUN. Porovnat s odsouhlasenými SVG referencemi, vizuálně zkontrolovat dlouhé texty, editaci, čitelnost, překryvy a prostor plátna. Neoznačovat mockup či test modelu za skutečné UI ověření.
- Výstupy PNG/PDF/SVG a tisk z 0.8.0 ověřit na společné fixture, včetně skutečně vektorové geometrie, rozměrů a shody s náhledem. Zahrnout cílenou relevantní regresi nových a ovlivněných funkcí; kompletní relevantní předvydávací regrese dle AGENTS.md s předem odsouhlaseným rozpočtem.

## 8. Checkpointy

| Checkpoint | Rozsah | Výstup / brána |
|---|---|---|
| A — audit a vizuální návrh | aktuální 0.8.0, SVG Design Kit, technické prototypy grafu, matice a SVG | potvrzený vzhled, kompatibilita, přesná matice variant a rozpočet |
| B — struktury a editace | MM-AVD-01 + potřebná část MM-AVD-04 | šest skutečně editovatelných variant, save/load, Undo |
| C — prostředky a vzhled | MM-AVD-02 B, MM-AVD-03, dokončení MM-AVD-04 | SVG import, motivy/palety, tvary/spojnice |
| D — šablony a integrace | MM-AVD-05, MM-AVD-06 | 12 šablon, exporty, Backup V2, UI a kandidát |

Navržený rozpočet: do 10 minut cílených testů na implementační checkpoint bez buildu, závěrečné relevantní ověření do 15 minut bez buildu (odhad, potvrdit v A, případnou nutnou kompletní regresi zahrnout do schváleného rozpočtu). Vizuální návrhy v A nejsou samostatnou administrativní etapou; jsou podkladem pro implementaci a mají být skutečně připravené. Při konkrétním blokátoru oznámit příčinu, nezmenšovat svévolně rozsah ani opakovat nedotčené testy.

## 9. Definition of Done

- [ ] Schválený originální SVG Vector Design Kit uložen v dokumentaci, odpovídající skutečné UI ověřeno.
- [ ] Šest nových editovatelných variant vedle sedmi původních; konverze, editace, Undo a uložený obsah fungují.
- [ ] SVG prostředky bezpečně importovatelné a přenositelné, zachovány jako skutečné vektory při podporovaném výstupu.
- [ ] Osm nových motivů, osm palet, editor motivů, nové tvary/spojnice a 12 šablon použitelné v reálném editoru.
- [ ] Staré mapy, styly, přílohy a zálohy jsou bezpečně čitelné, nové varianty se nepoškodí downgrade zápisem.
- [ ] Skutečný Backup V2 round-trip, relevantní regrese, exporty, přiměřený výkon, vizuální kontrola a ověřený kandidát.
- [ ] Vydání schválené podle AGENTS.md, verze a dokumentace odpovídají skutečnému výsledku.

## 10. Práce, předání a vydání

- Před zahájením přečíst aktuální AGENTS.md, 0.7/0.8 reporty a ověřit Git status, vzdálenou větev a že další agent nemění stejný kořen. Bez schválení žádný nový klon/worktree ani pull.
- Po schválení implementace pracovat plynule po blocích, každý sestavit, cíleně ověřit a dokumentovat, commit/push pouze s příslušným souhlasem; neprovádět neodsouhlasené rozšíření.
- Testovat s izolovanými syntetickými profily, chránit ostré dokumenty a zdroje; nepouštět poruchové testy na nich. Při závažné vadě zastavit dotčenou práci; běžné vady uvnitř rozsahu opravit cíleně.
- Na konci doložit Release win-x64 a skutečné spuštění izolovaného kandidáta, například v `artifacts/mm-avd/candidate` podle aktuálních pravidel. Doložit snímky, PASS/FAIL/NOT RUN, identitu sestavení a omezení. Autorské ověření nezaměňovat za nezávislé review.
- Při schváleném vydání upravit verzi Mastermindu, CHANGELOG, MODULE_VERSIONING, ROADMAP a INDEX, merge/push do main a publikovat celé produkční sestavení do artifacts/current. Není-li bezpečné nasazení možné kvůli otevřené aplikaci, nepřerušovat ji násilím; staging jasně označit. Po vydání uklidit pouze vlastní dočasné artefakty a větve dle AGENTS.md. Verze ostatních modulů měnit jen při skutečném dopadu.

## Stav předání

| Oblast | Stav |
|---|---|
| Produktový směr a dokumentace 0.9.0 | Připraveny 25. 12. 2026 |
| SVG Vector Design Kit — skutečné SVG soubory | NOT STARTED; součást checkpointu A, běžné ikony a tokeny podle [sdíleného Design Kitu](RADIMNEXUS_DESIGN_KIT.md) |
| Technický kontrakt a implementace | NOT STARTED; závisí na dokončeném 0.8.0 a schválení |
| Testy, kandidát, vydání | NOT RUN |

**Další krok:** po vydání 0.8.0 potvrdit technický rozsah a testovací rozpočet, připravit SVG návrhové podklady a následně implementovat schválenou etapu. Tento dokument sám nespouští implementaci 0.9.0.
