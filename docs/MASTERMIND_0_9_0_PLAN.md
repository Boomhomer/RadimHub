# Mastermind 0.9.0 — Advanced Diagrams & Visual Design (MM-AVD)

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

**Společný zdroj:** [RadimNexus Design Kit](RADIMNEXUS_DESIGN_KIT.md) je autoritativní pro znovupoužitelné tovární ikony a vizuální tokeny. V Mastermind 0.6.1 je 48 existujících SKPath ikon; v A zmapovat původ, stabilní ID a význam, převést vhodné vlastní geometrie na společný kanonický SVG zdroj nebo z něj generovat ekvivalentní geometrii. Staré mapy musí zachovat vzhled a ID. Specifické diagramové tvary, motivy a makety 0.9.0 zůstávají v modulovém Kitu; běžné ikony se nevytvářejí dvakrát. Memoir 0.2/0.3 může využít stejné podklady. První skutečný konzument připraví jen potřebnou společnou sadu podle schváleného pořadí; nevytvářet runtime framework bez doložené potřeby ani neblokovat jedno vydání na druhém. Uživatelské ikony, šablony a přílohy nadále náleží jednotlivým modulovým úložištím. Sdílená změna vyžaduje ověření skutečných konzumentů.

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
