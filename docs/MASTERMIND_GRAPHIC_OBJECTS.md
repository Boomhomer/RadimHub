# Mastermind 0.3.0 – Graphic Objects (MM-GO)

## 1. Zadání a výchozí stav

Pokračuj ve vývoji modulu Mastermind v repozitáři `Boomhomer/RadimHub`.

Výchozí produkční stav:
- Mastermind 0.2.0.
- Shell 0.13.0.
- Dokončené RH-065 a RH-081 (Mastermind Workspace Modernization).

Uživatel schválil implementaci Mastermind 0.3.0 – Graphic Objects včetně rozšíření klávesových zkratek a práce se schránkou.

Toto zadání je finální revidovanou specifikací etapy a nahrazuje předchozí verzi promptu.

Řiď se aktuálním `AGENTS.md`, `docs/ROADMAP.md`, dokumentací Mastermindu a pravidly verzování, integrace a Backup V2.

Ověř aktuální stav repozitáře a založ pracovní větev `feature/mastermind-graphic-objects` z aktuálního `main`. Zachovej nesouvisející lokální změny.

Cílem je vytvořit plně funkční, vizuálně kvalitní a kvalifikovaný kandidát Mastermind 0.3.0.

## 2. Organizace implementace

Implementaci proveď jako jeden souvislý pracovní celek v následujícím pořadí:

| Blok | Obsah |
|---|---|
| MM-GO-00 | Cílená inventura, datový model a formát dokumentu |
| MM-GO-00B | Společná vrstva grafických objektů |
| MM-GO-01 | Boundary |
| MM-GO-02 | Summary |
| MM-GO-03 | Callout |
| MM-GO-04 | Rozšířené vztahové spojnice |
| MM-GO-05 | Obdélníkový výběr |
| MM-GO-06 | Schránka a klávesové zkratky |
| MM-GO-07 | Kvalifikace a izolovaný kandidát |

Všechny bloky jsou schválené k implementaci. Nevyžaduj další samostatná schválení mezi bloky.

Po každém dokončeném bloku:
- Proveď odpovídající cílené ověření.
- Aktualizuj stav v implementačním dokumentu.
- Vytvoř samostatný smysluplný commit.
- Pushni pracovní větev.
- Pokračuj automaticky následujícím blokem.

Použij jeden implementační dokument, například `docs/MASTERMIND_GRAPHIC_OBJECTS.md`, jako jediný zdroj podrobného stavu této etapy.

Dokument musí umožnit převzetí práce jiným agentem bez opakování již dokončené inventury, implementace a testování.

### Řízené přerušení

Pokud nelze dokončit celou etapu z důvodu technického blokátoru, omezení prostředí nebo dostupných prostředků:
- Dostaň rozpracovaný blok do bezpečného a konzistentního stavu, pokud je to možné.
- Nenechávej nefunkční datový model ani rozbitý formát dokumentu.
- Zaznamenej přesný stav implementace.
- Uveď poslední ověřený commit.
- Zapiš zbývající požadavky a doporučený bod pokračování.
- Pushni bezpečný stav pracovní větve.

Nedokončená etapa znamená NO-GO k vydání. Může být připravena k pokračování vývoje, nikoliv k produkčnímu nasazení.

CONDITIONAL GO k vydání používej pouze u funkčně dokončeného kandidáta s konkrétně vymezeným zbývajícím ověřením, které nepředstavuje známou závažnou vadu.

## 3. MM-GO-00 – Cílená inventura a datový model

### Cílená inventura

Proveď pouze krátkou inventuru částí relevantních pro tuto etapu:
- Datový model Mastermindu.
- Serializace, verze formátu a migrace.
- Renderer a geometrie.
- Výběr objektů a hit-testing.
- Kontextový inspektor.
- Undo/Redo.
- Existující vztahové spojnice.
- Klávesové zkratky a schránka.
- Export PNG/PDF.
- Integrace Backup V2.

Ověř případné konflikty klávesových zkratek v Mastermindu i Shellu.

Výsledky zapiš do jedné stručné sekce implementačního dokumentu. Nevytvářej nový rozsáhlý audit celého modulu.

### Datový model

Rozšiř existující model dokumentu o:
- Boundary.
- Summary.
- Callout.
- Nové atributy vztahových spojnic.

Každý grafický objekt musí mít stabilní unikátní identitu, příslušnost k listu, validované reference a serializovatelný stav.

Nevytvářej samostatné pomocné soubory pro data, která patří do dokumentu.

### Formát dokumentu

Zvyš verzi schématu nativního formátu `.mmind`, aby starší editory nemohly nové objekty tiše zahodit při opětovném uložení.

Požadavky:
- Zachovat načítání dokumentů vytvořených Mastermindem 0.1.0 a 0.2.0.
- Použít existující migrační mechanismus.
- Starší dokumenty načítat bez ztráty dat.
- Chybějící atributy doplnit bezpečnými výchozími hodnotami.
- Zachovat atomické ukládání a obnovu.
- Validovat identity, reference, rozsahy hodnot a integritu dokumentu.
- Nepodporovanou novější verzi bezpečně odmítnout bez přepsání.
- Zajistit oddělení grafických objektů jednotlivých listů.

Ověř, že Mastermind 0.2.0 odmítne dokument s novou verzí schématu a nepřepíše jej.

Pokud starší vydání tuto ochranu nemá, zaznamenej problém jako blokátor kompatibility a navrhni bezpečné řešení. Nevydávej kandidáta s rizikem tiché ztráty dat.

## 4. MM-GO-00B – Společná vrstva grafických objektů

Vytvoř přiměřenou společnou vrstvu pro Boundary, Summary a Callout.

Sdílej tam, kde je to vhodné:
- Identitu a životní cyklus objektu.
- Reference na zdrojové uzly.
- Validaci členství.
- Serializaci.
- Geometrii a výpočet rozsahu.
- Hit-testing.
- Výběr.
- Kontextový inspektor.
- Undo/Redo.
- Vykreslování a export.

Nevytvářej tři nezávislé kopie stejné infrastruktury.

Společná vrstva je součástí schváleného rozsahu. Nevytvářej však obecný grafický framework pro hypotetické budoucí funkce.

### Pořadí vykreslování

Dodrž následující pořadí od nejnižší vrstvy:

1. Pozadí pracovní plochy.
2. Výplně Boundary.
3. Hierarchické spojnice.
4. Vztahové spojnice.
5. Obrysy a nadpisy Boundary.
6. Uzly.
7. Summary.
8. Callout.
9. Popisky vztahových spojnic.
10. Výběrové a manipulační prvky editoru.

Mřížku a další pomocné prvky editoru zachovej podle stávající architektury. Nesmí se objevit v exportech.

Hit-testing musí respektovat viditelnost a prioritu objektů. Boundary nesmí znemožňovat výběr uzlů uvnitř ohraničení.

### Podporované struktury

Všechny nové funkce posuzuj v kontextu čtyř existujících struktur:
- Myšlenková mapa (Mind Map).
- Stromová struktura (Tree).
- Organizační struktura (Org Chart).
- Volná struktura (Free).

Nevytvářej nové typy rozložení plánované pro Mastermind 0.4.0.

## 5. MM-GO-01 – Boundary

Implementuj grafické ohraničení skupiny uzlů.

### Funkční požadavky

- Vytvoření ohraničení z vybraných uzlů nebo vybrané větve.
- Podpora více ohraničení v jednom listu.
- Volitelný textový nadpis.
- Nastavitelná barva výplně a průhlednost.
- Nastavitelná barva a tloušťka obrysu.
- Plný, přerušovaný a tečkovaný obrys.
- Zaoblený a pravoúhlý tvar.
- Automatický přepočet geometrie při změně polohy, velikosti nebo rozložení uzlů.
- Úprava členství existujícího ohraničení.
- Odstranění ohraničení bez odstranění uzlů.
- Vlastní kontextový inspektor.

### Členství a životní cyklus

- Boundary může obsahovat libovolnou neprázdnou skupinu uzlů v rámci jednoho listu.
- Členové nemusí mít společného rodiče.
- Vnořená i překrývající se ohraničení jsou povolena.
- Vytvoření z větve zahrnuje vybraný uzel a jeho potomky existující v okamžiku vytvoření.
- Členství je explicitní. Později přidané uzly se automaticky nestávají členy.
- Přesun uzlu nebo větve zachovává členství, pokud uzly zůstávají ve stejném listu.
- Při odstranění uzlu se jeho reference odstraní.
- Boundary bez platných členů se automaticky odstraní.
- Všechny související změny při odstranění uzlu musí být součástí jednoho kroku Undo.

### Viditelnost a výběr

Při sbalení větve:
- Přepočítej ohraničení podle viditelných členů.
- Pokud není viditelný žádný člen, ohraničení skryj.
- Členství skrytých uzlů zachovej.
- Po rozbalení obnov odpovídající geometrii.

Boundary lze vybrat kliknutím na obrys nebo nadpis. Kliknutí do výplně nesmí zachytávat výběr uzlů ani ovládání pracovní plochy.

## 6. MM-GO-02 – Summary

Implementuj grafické souhrny skupin témat.

### Funkční požadavky

- Vytvoření souhrnu nad vybranými uzly.
- Grafické propojení souhrnu s příslušnými uzly pomocí závorky nebo vhodného spojovacího prvku.
- Editovatelný text.
- Nastavitelný vzhled textu, výplně a spojovacího prvku.
- Automatické umístění respektující orientaci mapy.
- Aktualizace geometrie při změně rozložení.
- Úprava členství.
- Odstranění souhrnu bez odstranění zdrojových uzlů.
- Vlastní kontextový inspektor.

Summary není běžný hierarchický uzel a nesmí narušovat stromovou strukturu dokumentu.

### Pravidla členství

Summary musí obsahovat nejméně dva souvislé sourozenecké uzly se stejným rodičem.

Souvislost určuj podle existujícího pořadí sourozenců v datovém modelu.

U oboustranné myšlenkové mapy musí členové náležet do stejné orientované skupiny větví, pokud ji dané rozložení rozlišuje.

Nepovoluj Summary nad libovolnými uzly z různých větví. Pro takové seskupování je určeno Boundary.

Ve volné struktuře je Summary dostupné pouze tehdy, pokud vybrané uzly splňují stejná hierarchická pravidla.

Při neplatném výběru:
- Akci deaktivuj nebo zobraz stručné vysvětlení.
- Nevytvářej neplatný objekt.
- Neopravuj výběr automatickým přidáváním dalších uzlů.

### Změny členství a struktury

- Při odstranění člena aktualizuj členství.
- Pokud zbývají méně než dva členové, Summary odstraň.
- Pokud přesun nebo změna pořadí způsobí neplatné členství, odstraň neplatný Summary jako součást stejné operace.
- Při ruční editaci členství validuj novou skupinu před potvrzením.
- Automaticky nepřidávej další sourozence do existujícího Summary.
- Undo musí obnovit původní uzly, členství i grafický objekt.

Při sbalení větve zobrazuj Summary pouze tehdy, pokud jsou viditelní alespoň dva jeho členové. Skrytí nesmí měnit uložené členství.

### Geometrie

Přizpůsob umístění souhrnu orientaci jednotlivých struktur.

U organizační struktury respektuj vertikální hierarchii a kompaktní rozložení z Mastermind 0.2.0.

U volné struktury vycházej ze skutečné geometrie členů.

Minimalizuj kolize s uzly a dalšími grafickými objekty. Neimplementuj obecný optimalizační algoritmus pro řešení všech možných kolizí.

## 7. MM-GO-03 – Callout

Implementuj grafické komentáře připojené k uzlům.

### Funkční požadavky

- Přidání komentáře k jednomu vybranému uzlu.
- Podpora více komentářů k jednomu uzlu.
- Přímá editace textu.
- Nastavení vzhledu, barvy, obrysu a textu.
- Vizuální propojení se zdrojovým uzlem.
- Přemístění komentáře tažením.
- Zachování relativní pozice vůči zdrojovému uzlu při změně rozložení.
- Rozumné výchozí umístění bez zbytečných kolizí.
- Odstranění komentáře bez odstranění uzlu.
- Vlastní kontextový inspektor.

Callout je samostatný grafický objekt, nikoliv další hierarchická větev.

Rozlišuj Callout od existujících poznámek k uzlu. Poznámky zůstávají doplňkovým obsahem. Callout je přímo viditelný na pracovní ploše a v exportu.

### Životní cyklus

- Každý Callout odkazuje právě na jeden zdrojový uzel.
- Přesun zdrojového uzlu zachovává relativní polohu komentáře.
- Skrytí zdrojového uzlu při sbalení větve skryje také Callout.
- Rozbalení obnoví jeho viditelnost a pozici.
- Odstranění zdrojového uzlu odstraní všechny jeho Callouty.
- Odstranění uzlu a souvisejících komentářů tvoří jeden krok Undo.
- Tažení komentáře tvoří jeden logický krok Undo, nikoliv samostatný krok pro každý pohyb myši.

## 8. MM-GO-04 – Rozšířené vztahové spojnice

Rozšiř existující implementaci vztahových spojnic. Nevytvářej paralelní mechanismus.

Doplň:
- Editovatelný textový popisek.
- Nastavitelnou barvu.
- Nastavitelnou tloušťku.
- Plný, přerušovaný a tečkovaný styl.
- Nastavení zakončení šipek.
- Přehledné umístění popisku vzhledem ke geometrii spojnice.
- Kontextovou editaci prostřednictvím existujícího inspektoru.

Podporované varianty šipek:
- Bez šipky.
- Šipka na začátku.
- Šipka na konci.
- Šipky na obou koncích.

Zachovej existující výběr, odstranění a obrácení směru vztahu.

Při obrácení směru prohoď zdrojový a cílový uzel. Jednostranná šipka musí změnit fyzický směr spolu s obrácením vztahu. Oboustranné a nezakončené spojnice zůstanou vizuálně symetrické.

Zachovej text a styl spojnice.

Zajisti kompatibilitu se stávajícími dokumenty. Chybějící atributy musí získat výchozí hodnoty odpovídající dosavadnímu vzhledu a chování.

Popisky spojnic musí být součástí výpočtu rozsahu mapy i exportu.

## 9. MM-GO-05 – Obdélníkový výběr

Implementuj výběr více uzlů pomocí obdélníku na pracovní ploše.

### Ovládání

- Shift + tažení z volné plochy přidává uzly ke stávajícímu výběru.
- Ctrl + Shift + tažení odebírá uzly ze stávajícího výběru.
- Ctrl + kliknutí zachovává existující chování.
- Escape zruší probíhající výběr a obnoví stav před zahájením tažení.

Výběr zahrnuje pouze viditelné uzly, nikoliv Boundary, Summary, Callout ani vztahové spojnice.

K výběru stačí průnik geometrie uzlu s výběrovým obdélníkem.

### Vizuální a technické požadavky

- Viditelný výběrový obdélník s jemnou průhlednou výplní.
- Průběžná vizuální indikace vybíraných uzlů.
- Správná funkce při libovolném podporovaném zoomu a posunu pracovní plochy.
- Správné přepnutí kontextového inspektoru.
- Konzistentní funkce ve všech čtyřech strukturách.
- Zachování Space + tažení pro posun pracovní plochy.
- Zachování běžného výběru objektů a manipulace s uzly.

Při vícenásobném výběru zachovej existující hromadnou editaci společných vlastností uzlů. Doplň kontextové akce pro vytvoření Boundary a Summary, pokud výběr splňuje jejich pravidla.

Samotná změna výběru nesmí vytvářet položku v historii Undo/Redo.

## 10. MM-GO-06 – Klávesové zkratky a schránka

Nejprve ověř existující podporu. Funkční mechanismy neduplikuj.

### Klávesové zkratky

Doplň chybějící funkce:
- Ctrl+C – kopírování uzlu nebo větve.
- Ctrl+X – vyjmutí uzlu nebo větve.
- Ctrl+V – vložení.
- Ctrl+D – duplikování uzlu nebo větve.
- Ctrl+kolečko myši – přiblížení a oddálení.
- F1 – přehled dostupných klávesových zkratek Mastermindu.

Před implementací ověř konflikty v Mastermindu i Shellu.

Shell měň pouze tehdy, pokud je to nezbytné. Případnou změnu jeho verze proveď podle pravidel verzování projektu.

Zkratky Mastermindu nesmí zasahovat do jiných modulů.

### Priorita klávesových zkratek

Respektuj kontext aktivního ovládacího prvku.

Při editaci textu musí Ctrl+C, Ctrl+X, Ctrl+V a další standardní textové zkratky fungovat jako textové operace.

Escape musí nejprve zrušit nejbližší aktivní interakci, například:
- Probíhající výběrové tažení.
- Probíhající manipulaci s objektem.
- Aktivní editaci textu.

Teprve pokud žádná taková interakce neprobíhá, použij stávající chování Escape pro vyhledávání, režim soustředění nebo další kontext.

F1 musí zobrazovat skutečně implementované zkratky, přehledně rozdělené podle účelu.

### Schránka

Použij systémovou schránku s vlastním datovým formátem pro obsah Mastermindu.

Podporuj kopírování a vkládání:
- V rámci jednoho listu.
- Mezi listy.
- Mezi dokumenty.

Pokud schránka obsahuje nepodporovaný nebo neplatný formát, bezpečně jej odmítni. Nevytvářej částečně vložený obsah.

Při kopírování uzlu zahrň jeho podstrom. Při vícenásobném výběru zamez duplicitnímu kopírování potomků již zahrnutých ve vybrané větvi.

Zachovej:
- Hierarchii.
- Texty.
- Styly.
- Poznámky.
- Odkazy.
- Ikony a další existující atributy.
- Vložené obrázky.
- Interní vztahy mezi kopírovanými uzly.
- Grafické objekty, pokud jsou všechny jejich potřebné zdrojové uzly součástí kopírovaného obsahu.

Nevytvářej neplatné reference na nekopírované uzly.

Při vložení vytvoř nové unikátní identity a přemapuj všechny interní reference.

Při přenosu do dokumentu s jiným motivem zachovej výsledný vzhled kopírovaných uzlů. Neprováděj automatický import celého motivu, pokud to není nezbytné.

Zachovej integritu vložených obrázků a souvisejících dat. Využij existující mechanismy správy vložených dat.

### Pravidla vložení

- Jeden vybraný uzel: vlož obsah jako jeho potomky.
- Žádný vybraný uzel: vlož obsah pod kořenový uzel aktivního listu.
- Více vybraných uzlů: vložení zakaž kvůli nejednoznačnému cíli.
- Vybraný grafický objekt bez vybraného uzlu: vložení zakaž.
- Vložení celého kopírovaného obsahu tvoří jeden krok Undo.

Pokud je kopírován kořenový uzel, jeho kopii lze vložit jako běžný uzel s potomky. Nevytvářej druhý kořen dokumentu.

### Vyjmutí

Dodrž přesné pořadí:
1. Připrav a validuj kopírovaný obsah.
2. Zapiš jej do systémové schránky.
3. Ověř úspěšnost zápisu.
4. Teprve poté odstraň původní obsah.
5. Zaznamenej odstranění jako jeden logický krok Undo.

Při neúspěšném zápisu do schránky nesmí dojít k odstranění dat.

Vyjmutí kořenového uzlu zakaž.

### Duplikování

Ctrl+D duplikuje vybraný uzel nebo větev pod stejným rodičem vedle původní větve.

U vícenásobného výběru duplikuj každou nejvýše vybranou větev pouze jednou.

Duplikování nesmí přepisovat systémovou schránku.

Duplikování kořenového uzlu zakaž.

## 11. Společné požadavky na uživatelské rozhraní

Navazuj na modernizované prostředí Mastermind 0.2.0.

- Využij existující Fluent toolbar, kontextový inspektor a kontextové nabídky.
- Přidej přehlednou skupinu nástrojů pro grafické objekty.
- Rozšiř kontextový inspektor o Boundary, Summary a Callout.
- Rozlišuj dostupné a nedostupné akce podle aktuálního výběru.
- Zachovej adaptivní rozložení.
- Zachovej funkčnost při minimální podporované velikosti okna.
- Podporuj světlý i tmavý motiv.
- Zachovej režim soustředění.
- Zachovej nastavení pracovního prostoru.
- Nepřeplňuj hlavní toolbar dalšími trvale viditelnými ovládacími prvky.
- Využívej existující vizuální komponenty a ikony, kde je to vhodné.
- Zachovej českou lokalizaci a konzistentní terminologii.

Výsledkem má být profesionální editor myšlenkových map, nikoliv kolekce izolovaných dialogů a tlačítek.

Při vizuálním ověřování samostatně oprav zjištěné nedostatky v rámci schváleného rozsahu.

## 12. Geometrie, vykreslování a Undo/Redo

Využij existující vykreslovací a geometrickou architekturu.

Zajisti:
- Konzistentní pořadí vykreslování.
- Přesnou detekci kliknutí a výběru.
- Správnou transformaci souřadnic.
- Konzistentní chování při změně zoomu.
- Respektování sbalených větví.
- Správný přepočet rozsahu mapy.
- Zahrnutí grafických objektů do funkce přizpůsobení zobrazení.
- Zachování použitelnosti rozsáhlých map.
- Zachování kompaktního rozložení organizační struktury z Mastermind 0.2.0.

Všechny operace měnící dokument musí být součástí existující historie Undo/Redo.

Jedna uživatelská operace odpovídá jednomu logickému kroku historie.

Průběžné tažení nebo změna hodnoty nesmí vytvářet desítky položek.

Undo/Redo musí zachovat integritu objektů, jejich vazeb, stylů, uzlů a vložených dat.

Automatické odstranění neplatných grafických objektů při změně hierarchie musí být součástí stejného kroku jako operace, která tuto změnu způsobila.

## 13. Export PNG a PDF

Rozšiř stávající export o všechny nové grafické objekty a popisky vztahových spojnic.

Nevytvářej paralelní exportní renderer, pokud lze využít existující vykreslovací architekturu.

Export musí:
- Zahrnout celý skutečný rozsah obsahu.
- Zachovat texty, barvy, průhlednost a styly.
- Zachovat správné pořadí vykreslování.
- Respektovat viditelnost objektů a sbalené větve.
- Neobsahovat výběrové rámečky, manipulační prvky, mřížku ani další pomocné prvky editoru.
- Zachovat českou diakritiku.
- Správně pracovat s rozsáhlými mapami.
- Neobsahovat oříznuté nadpisy, komentáře ani popisky spojnic.

U PDF ověř zachování čitelnosti textu a správné vykreslení fontů.

Pokud existující PDF mechanismus používá textové fonty, zajisti jejich odpovídající vložení nebo jinou spolehlivou reprezentaci nezávislou na instalaci fontu u příjemce.

Neměň funkční PDF architekturu pouze kvůli preferenci jiné knihovny.

## 14. Backup V2

Zachovej stávající integraci Mastermindu s Backup V2.

Nové objekty musí být plnohodnotnou součástí uložených dokumentů a musí přežít zálohu i selektivní obnovu.

Ověř:
- Zálohu dokumentu obsahujícího všechny nové typy objektů.
- Selektivní obnovu do druhého izolovaného profilu.
- Načtení obnoveného dokumentu.
- Zachování identit, členství, stylů, vztahů a vložených obrázků.
- Kompatibilitu se stávajícími podporovanými zálohami.

Neměň obecnou architekturu Backup V2 ani Restore, pokud to není pro schválenou funkcionalitu nezbytné.

Zachovej stávající pravidla pro rozsah spravovaných dokumentů, externí mapy, exporty, dočasná data a neuložené změny.

## 15. MM-GO-07 – Kvalifikace

Proveď cílené ověření odpovídající rozsahu změn a pravidlům AGENTS.md.

### Funkční ověření

Ověř zejména:
- Vytvoření, editaci a odstranění všech nových objektů.
- Povolené a nepovolené členství.
- Vnořená a překrývající se Boundary.
- Výběr uzlů uvnitř Boundary.
- Přesun uzlů a změnu rozložení.
- Sbalení a rozbalení větví.
- Odstranění zdrojových uzlů.
- Změnu pořadí a rodiče členů Summary.
- Undo/Redo včetně automatického odstranění závislých objektů.
- Uložení a opětovné načtení.
- Kopírování a vkládání mezi listy a dokumenty.
- Přenos obrázků, interních vztahů a grafických objektů.
- Ochranu před duplicitním kopírováním potomků.
- Bezpečné chování při neúspěšném zápisu do schránky.
- Ochranu kořenového uzlu.
- Obdélníkový výběr při různém zoomu a posunu plochy.
- Zrušení probíhajícího výběru.
- Konflikty klávesových zkratek.
- Export PNG a PDF.
- Zálohu a selektivní obnovu.

### Kompatibilita dokumentů

Použij skutečné vzorové dokumenty z Mastermind 0.1.0 a 0.2.0, pokud jsou dostupné v repozitáři nebo existujících testovacích artefaktech.

Pokud nejsou dostupné, vytvoř malé reprezentativní dokumenty pomocí odpovídajících historických verzí aplikace nebo jejich původní serializační implementace.

Nevydávej dokument vytvořený novým serializerem za nezávislý důkaz kompatibility se starší verzí.

Ověř:
- Načtení starého dokumentu novou verzí.
- Zachování původního obsahu.
- Uložení do nové verze formátu.
- Opětovné načtení.
- Bezpečné odmítnutí nového formátu Mastermindem 0.2.0.
- Odmítnutí nepodporované budoucí verze.

### Minimální vizuální testovací matice

| Scénář | Minimální rozsah |
|---|---|
| Myšlenková mapa | Světlý motiv, nové objekty |
| Stromová struktura | Světlý motiv, nové objekty |
| Organizační struktura | Světlý motiv, nové objekty |
| Volná struktura | Světlý motiv, nové objekty |
| Tmavý motiv | Alespoň jedna reprezentativní mapa se všemi objekty |
| Obdélníkový výběr | Nízký, standardní a vysoký zoom |
| Minimální velikost okna | Toolbar, inspektor a přístup k novým akcím |
| PNG | Kompletní demonstrační mapa |
| PDF | Kompletní demonstrační mapa, vizuální kontrola |
| Rozsáhlá mapa | Přibližně 200 uzlů, nové grafické objekty |

Není požadováno testovat úplný kartézský součin všech struktur, motivů, zoomů a exportních formátů.

Rozšiř testovací matici pouze tam, kde zjištěné riziko nebo vada vyžaduje další ověření.

### Výkonnostní kvalifikace

Použij reprezentativní mapu s přibližně 200 uzly, několika Boundary, Summary, Callouty a vztahovými spojnicemi.

Cílové hodnoty:

| Operace | Cílová hodnota |
|---|---:|
| Kompletní přepočet rozložení | Do 200 ms |
| Odezva výběrového obdélníku | Do 33 ms |
| Překreslení při tažení | Do 33 ms |
| Uložení dokumentu bez velkých příloh | Do 1 s |
| Načtení dokumentu bez velkých příloh | Do 1 s |

Měř v Release konfiguraci na dostupném testovacím prostředí.

Použij krátké opakovatelné měření po zahřátí aplikace. Zaznamenej počet měření, reprezentativní naměřenou hodnotu, nejhorší pozorovanou hodnotu a konfiguraci prostředí.

Pokud je to praktické, porovnej relevantní výsledky s Mastermind 0.2.0.

Cílové hodnoty nejsou absolutní hardwarově nezávislé limity. Jejich překročení vyžaduje vysvětlení, posouzení dopadu a případnou cílenou opravu.

Viditelné zasekávání, zásadní regresi nebo nefunkční interakce nelze omluvit pouze úspěšným automatickým testem.

Nezahajuj rozsáhlou optimalizaci nesouvisejících částí aplikace.

### Vizuální artefakty

Vytvoř reprezentativní demonstrační mapu obsahující:
- Boundary.
- Summary.
- Callout.
- Popisky a různé styly vztahových spojnic.
- Vložené obrázky.
- Českou diakritiku.

Použij ji pro praktické ověření kandidáta a exportů.

Artefakty ukládej do:
- `artifacts/mm-go/demo`
- `artifacts/mm-go/screenshots`
- `artifacts/mm-go/exports`
- `artifacts/mm-go/candidate`

Velké screenshoty, exporty a sestavené binární soubory necommituj do Gitu.

Malé deterministické testovací dokumenty lze zařadit mezi testovací fixtures, pokud jsou nezbytné pro opakovatelnou kvalifikaci.

Pořiď reprezentativní screenshoty výsledného prostředí, nikoliv pouze prázdného editoru.

PDF skutečně vykresli a vizuálně zkontroluj. Samotná existence souboru nebo úspěšný návrat exportní funkce není dostatečné ověření.

## 16. Kritéria dokončení

Etapa je funkčně dokončena pouze tehdy, pokud:
- Všechny schválené bloky jsou implementovány.
- Neexistují známé závažné vady v nových funkcích.
- Datový model a formát jsou konzistentní.
- Starší dokumenty lze bezpečně načíst.
- Starší editor nemůže nový formát tiše poškodit.
- Undo/Redo zachovává integritu dokumentu.
- Schránka nezpůsobuje ztrátu dat ani neplatné reference.
- Všechny čtyři struktury zůstávají funkční.
- Nové grafické objekty jsou součástí PNG a PDF exportu.
- Backup V2 a selektivní obnova fungují.
- Cílené testy a vizuální ověření jsou úspěšné.
- Výkonnostní výsledky jsou zaznamenány a případné odchylky vyhodnoceny.
- Kandidát lze spustit v izolovaném profilu.
- Dokumentace a evidence změn odpovídají skutečné implementaci.

Známé kosmetické nebo jiné nezávažné odchylky musí být konkrétně popsány. Nedokončené schválené funkce nesmí být vydávány za kosmetická omezení.

### Verdikt

GO:
- Funkčně dokončený a kvalifikovaný kandidát.
- Bez známých blokátorů vydání.

CONDITIONAL GO:
- Funkčně dokončený kandidát.
- Zbývá konkrétní, přesně vymezené ověření.
- Neexistuje známá závažná vada ani riziko ztráty dat.

NO-GO:
- Nedokončená schválená funkcionalita.
- Závažná vada.
- Nevyřešené riziko integrity dat.
- Nekompatibilita formátu.
- Neúspěšná povinná kvalifikace.
- Neřešená zásadní výkonnostní nebo uživatelská regrese.

## 17. Pravidla realizace a rozsah testování

- Pracuj souvisle až do vytvoření kvalifikovaného kandidáta.
- Nevyžaduj další schválení mezi jednotlivými bloky.
- Zjištěné vady, nedokončené požadavky a nedostatky kvality v rámci schváleného rozsahu samostatně opravuj.
- Neodkládej opravy vlastních nedostatků do dalších verzí.
- Nepřidávej neschválené funkce.
- Nové produktové nápady pouze zaznamenej do roadmapy jako návrhy.
- Neprováděj preventivní refaktoring nesouvisejících částí aplikace.
- Nevytvářej zbytečné abstrakce, paralelní mechanismy ani duplicitní dokumentaci.
- Společná infrastruktura nových grafických objektů je žádoucí a schválená.
- Zachovej ostrá uživatelská data.
- Kandidáta spouštěj výhradně s izolovaným profilem.
- Nepoužívej ostrý profil ani osobní dokumenty uživatele jako testovací data.

Nevykonávej bezdůvodně plnou regresi celé aplikace ani časově náročné testy nesouvisejících modulů.

Již úspěšně provedené testy neopakuj, pokud se nezměnila jejich relevantní implementace nebo jejich předpoklady.

Při převzetí práce po jiném agentovi vycházej z existujícího implementačního dokumentu, commitů a doložených výsledků.

Rozsah testování stanov podle skutečného dopadu změn a AGENTS.md. Povinné regresní brány stanovené pravidly projektu neobcházej.

## 18. Dokumentace, verzování a předání

Aktualizuj příslušnou existující dokumentaci, roadmapu a evidenci změn.

Implementační dokument etapy musí obsahovat:
- Schválený rozsah.
- Výsledky krátké inventury.
- Stav jednotlivých bloků.
- Podstatná implementační rozhodnutí.
- Odkazy na commity.
- Výsledky testů.
- Výkonnostní měření.
- Zbývající práci nebo blokátory.
- Závěrečný verdikt.

Nevytvářej duplicitní dokumenty se stejným obsahem.

Připrav kandidáta Mastermind 0.3.0 pro Windows x64 do:

`artifacts/mm-go/candidate`

Zajisti jednoznačný způsob spuštění kandidáta s izolovaným profilem. Kandidát nesmí při běžném testovacím spuštění neúmyslně použít ostrá data.

Verzování proveď podle platných pravidel projektu. Verze nesouvisejících modulů neměň.

Shell měň a verzuj pouze tehdy, pokud to skutečný rozsah změn vyžaduje.

### Závěrečný report

Do chatu předlož stručný report obsahující:
- Stav MM-GO-00 až MM-GO-07 včetně MM-GO-00B.
- Skutečně implementované funkce.
- Výsledky cílených testů a jejich dobu trvání.
- Výsledky vizuálního ověření.
- Naměřené výkonnostní hodnoty.
- Výsledky kontroly kompatibility a Backup V2.
- Otevřené vady, omezení a neověřené scénáře.
- Odchylky od schváleného zadání.
- Verze dotčených komponent.
- Poslední commit a stav pushnutí.
- Přímou cestu ke spuštění izolovaného kandidáta.
- Odkazy na dokumentaci, demonstrační mapu, screenshoty a exporty.
- Autorský verdikt GO / CONDITIONAL GO / NO-GO.

Podrobné výsledky zapisuj do repozitáře, nikoliv opakovaně do chatu.

Autorské ověření nevydávej za nezávislé review.

## 19. Závěrečná schvalovací brána

Bez závěrečného souhlasu uživatele:
- Neslučuj pracovní větev do `main`.
- Nepřepisuj `artifacts/current`.
- Nezasahuj do ostrého profilu.
- Neprováděj produkční vydání.
- Nezahajuj implementaci Mastermind 0.4.0.

**Zahaj implementaci a pokračuj samostatně až do dokončení kvalifikovaného kandidáta Mastermind 0.3.0.**


---

## Stav předání – 18. 12. 2026

**Verdikt: NO-GO.** Implementace a kvalifikace nejsou dokončeny. Výchozí `main` byl `77270af33d869829b5b6eed4f8b1a2d1c257d1f5`; větev byla založena z tohoto commitu a schválené zadání je uvedeno výše. Nesouvisející neversionovaný `migration/harvester/tools/__pycache__/` byl ponechán beze změny.

### Cílená inventura

- `Map.cs` obsahuje uzly, čtyři struktury a historii snapshotů; `Sheets.cs` zajišťuje aktivní a ostatní listy a vztahy. Změny objektů se musí promítnout do přepínání listů, validace, mazání a historie.
- `MapFile.cs` původně četl schémata 1 a 2 a zapisoval 2. Používá přísnou JSON validaci, ZIP s obrázky a atomickou výměnu s kontrolou revize. Zdrojový kód verze 0.2.0 přijímá pouze verze 1 a 2; praktický test odmítnutí nového dokumentu starým editorem dosud neproběhl.
- `Geometry.cs` počítá viditelné uzly, rozsah a hit-test vztahů; `Renderer.cs` je společný renderer a `Export.cs` používá tentýž renderer i rozsah geometrie pro PNG a Skia PDF.
- `Workspace.Input.cs` zajišťuje výběr, vstup, hit-test a zkratky; `Workspace.Inspector.cs` obsahuje kontexty uzlů a vztahů. Kolečko nad plátnem již mění zoom i bez Ctrl. Ctrl+C/X/V/D a F1 nejsou ve zpracování zkratek implementovány. Shell má vlastní Ctrl+Tab, Ctrl+W a Ctrl+1 až 9; interakci je třeba prakticky ověřit.
- `MastermindTransfer.cs` a `tests/RadimHub.Tests/BackupV2/MastermindBackupTests.cs` představují existující integraci a testy Backup V2; záloha nových objektů a selektivní obnova dosud ověřeny nebyly.

### Stav bloků (aktuální po navázání nad `8a207d3`)

| Blok | Stav |
| --- | --- |
| MM-GO-00 | Implementováno (model, validace limitů a znakového rozpočtu, oprava `PruneGraphics`, schéma `.mmind` v3, kompatibilita fixtures `0.1.0`/`0.2.0` a odmítnutí v3 starou knihovnou `0.2.0` ověřeny na `4a1fdda`). Nové změny čekají na runtime spuštění na Windows. |
| MM-GO-00B | Implementováno (společná vrstva `GraphicObjects.cs`, `GraphicGeometry.cs`, `GraphicRenderer.cs`, 10vrstvé pořadí vykreslování, cache `SKTypeface` pro výkon a export). |
| MM-GO-01 | Implementováno (Boundary z výběru i větve, vnořená/překrývající se ohraničení, oprava výšky a přesného hit-testu nadpisu bez zachytávání kliků ve výplni, barevné výchozí hodnoty pro tmavé pozadí, inline editace `F2`/dvojklik, úprava členství bez prázdného Undo kroku, kontextové menu a inspektor). |
| MM-GO-02 | Implementováno (Summary pro souvislé sourozence, oprava rozložení nad nevlistovými větvemi tak, aby se souhrn a závorka nepřekrývaly s potomky v Mind/Tree/Org, vykreslení závorky se zakončením a stylem čáry, oprava `PruneGraphics` při mazání člena 3členného kořenového souhrnu v Mind mapě, tooltipy pro neplatný výběr, inline editace a inspektor). |
| MM-GO-03 | Implementováno (Callout s více komentáři na uzel, rozšířené hledání výchozího odsazení i doleva, práh 4 px při tažení proti nechtěným mikrokrokům Undo, zachování relativní pozice, kurzor `SizeAll`, inline editace i zotavovací kopie). |
| MM-GO-04 | Implementováno (popisek, barva, tloušťka, 3 styly čáry, 4 varianty šipek s velikostí odvozenou od tloušťky, ohraničení pilulky popisku a zohlednění Summary/Callout při umisťování popisku, obrácení směru se zachováním stylu a textu). |
| MM-GO-05 | Implementováno (Shift+tah přidává, Ctrl+Shift+tah odebírá, Escape ruší, pouze viditelné uzly s průnikem, přeskočení nadbytečných přepočtů inspektoru během tažení bez změny výběru, akce Boundary/Summary při vícenásobném výběru). |
| MM-GO-06 | Implementováno (`Ctrl+C/X/V/D`, `Ctrl+kolečko`, `F1` aktualizovaný přehled, kontextové menu schránky, seskupení vybraných uzlů podle rodiče při kopírování a `PruneGraphics` při kopírování/vložení pro ochranu Summary z kombinovaného výběru; ověřeno, že Shell `0.13.0` nemá konflikt zkratek a nevyžaduje změnu). |
| MM-GO-07 | Částečně: doplněny modelové testy a připraven generátor kvalifikačních artefaktů `--mastermind-qualify` (`demo`, `screenshots`, `exports`, `200 uzlů`) i izolovaný Windows x64 kandidát v `artifacts/mm-go/candidate` (528 souborů, 0 varování, 0 chyb). **Runtime spuštění na Windows je blokováno Linuxovým prostředím tohoto běhu.** |

### Dřívější Windows ověření (`8bf239b`..`8a207d3`, převzatá evidence před úpravami níže)

- **Kompatibilita formátu (`4a1fdda`):** fixtures `mastermind-0.1.mmind` (v1) a `mastermind-0.2.mmind` (v2) vytvořené historickými knihovnami 0.1.0/0.2.0 uloženy v `tests/RadimHub.Tests/Fixtures/Mastermind/`; načtení a přepsání na v3 prošlo; izolované volání knihovny 0.2.0 odmítlo v3 výjimkou `JsonException` se shodným SHA-256 souboru; v4 odmítnuta beze změny souboru.
- **Backup V2 (`cbf5edd`):** `--mastermind-backup` **1/1** za 7,26 s (záloha a selektivní obnova dokumentu se všemi 3 grafickými objekty, popsaným vztahem a PNG/JPEG obrázky do druhého izolovaného profilu; ověřeny identity, členství, styly i původní bajty obrázků).
- **Systémová schránka (`764bfc7`):** `--mastermind-clipboard` **1/1** (přenos obrázku, stylu, poznámky, odkazu, interního vztahu a komentáře mezi dokumenty a listy, kopie kořene, bezpečné vyjmutí).
- **Editor a výběr (`8a207d3`):** `--mastermind` **4/4** za 63,49 s (rozepsaný komentář a popisek vztahu v zotavovací kopii, potvrzení a Undo, simulované tažení komentáře, úprava členství, výběr ve 4 strukturách při 30 % / 100 % / 200 %, PDF export vykreslen v PyMuPDF s vloženým fontem Segoe UI).
- **Dílčí měření výkonu (`764bfc7`, Windows 10.0.26200, .NET 10.0.14, 8 vláken, Release, 200 uzlů + 6 objektů + 2 vztahy, 3× zahřátí, n=10):** rozložení medián 2,26 ms / max 3,48 ms; uložení 36,02 / 46,20 ms; načtení 2,91 / 6,02 ms; aktualizace výběru 0,12 / 0,13 ms; překreslení při tažení 18,95 / 54,56 ms (špička nad 33 ms adresována níže přes `SKTypeface` cache).

**Navázání nad `8a207d3` (18. 12. 2026 – Linux devbox):**
- **Opravené vady a doplnění v rámci schváleného rozsahu:**
  - `Map.cs`: oprava `PruneGraphics()` (`Active with { Graphics = updated }`, aby smazání jednoho člena z 3+členného kořenového Summary v Mind mapě nezničilo zbývající platný 2členný souhrn); doplnění limitu počtu grafických objektů (`<= 10 000`) a započtení textů vztahů a grafických objektů do znakového rozpočtu validace.
  - `ClipboardContent.cs`: seskupení nejvyšších vybraných uzlů podle rodiče v `Copy` a bezpečné `PruneGraphics()` v `Copy` i `Paste`, aby kopírování výběru napříč větvemi se Summary neselhalo ve validaci.
  - `GraphicGeometry.cs`: umístění `Summary` v Mind/Tree/Organization podle rozsahu celých viditelných podstromů členů (`map.Branches`) + odsazení při kolizi, takže souhrn a závorka nepřekrývají potomky shrnovaných větví (ve Free zůstává geometrie přímých členů); přesnější ohraničení Boundary (rozšíření o výšku nadpisu jen nahoře) a hit-test nadpisu jen nad skutečným obdélníkem nadpisu místo celého horního pruhu; rozšíření hledání `DefaultCalloutOffset` o záporné X pro levé větve myšlenkové mapy.
  - `GraphicRenderer.cs`: vykreslení spojnice Summary jako plnohodnotné závorky se zakončovacími háčky a respektování `Style.Stroke` (`Solid`/`Dashed`/`Dotted`).
  - `Geometry.cs` a `Renderer.cs`: statická cache `SKTypeface` (`Box.TypefaceFor`, včetně `Segoe UI Symbol` pro odznaky) odstraňující stovky opakovaných nativních dotazů na fonty za snímek při rozložení a tažení 200uzlové mapy; velikost a tloušťka šipek vztahů podle `edge.Thickness`; jemné orámování a zvýraznění pilulky popisku vztahu; ochrana před překryvem popisků vztahů se Summary a Callouty.
  - `Workspace.Graphics.cs`, `Workspace.Input.cs`, `Workspace.Inspector.cs`, `Workspace.Toolbar.cs`, `Workspace.Documents.cs`, `Workspace.Clipboard.cs`: čitelné výchozí barvy nových grafických objektů na tmavém pozadí plátna; přímá editace textu `F2` i dvojklikem pro všechny grafické objekty s umístěním inline editoru Boundary přímo na lištu nadpisu; práh tažení 4 px pro Callout; kurzory `SizeAll`/`Hand` nad grafickými objekty; vynechání nadbytečných volání `SyncInspector` v `UpdateMarquee` při nezměněném výběru; vynechání prázdného kroku Undo při potvrzení nezměněného členství; deaktivace nepoužitých polí spojnice pro Boundary; tooltipy pro neplatný výběr Summary; akce schránky a grafických objektů v kontextovém menu; vyčištění `selectedGraphic` při přepnutí listu; potvrzení rozpracovaných změn inspektoru před exportem PNG/PDF i před kopírováním/duplikací; aktualizovaný přehled zkratek `F1`.
  - `docs/ROADMAP.md` a `docs/INDEX.md`: doplněn odkaz na aktivní etapu 0.3.0 (`MASTERMIND_GRAPHIC_OBJECTS.md`).
  - `tests/RadimHub.Tests/`: rozšířené testy v `MastermindTests.Model()` (vnořené Boundary a průchod kliku výplní, Summary bez kolize s potomky ve 3 strukturách, 3členný kořenový Summary po smazání i přepojení člena s Undo, skrytí/obnova při sbalení větve, více Calloutů bez překryvu a atomické smazání, všechny 4 varianty šipek a `ReverseRelation`, kombinovaný výběr ve schránce) a nový kvalifikační režim `--mastermind-qualify <složka>` (`MastermindQualification.cs`) generující demonstrační mapu, PNG/PDF exporty, kompletní vizuální matici a 200uzlové výkonnostní měření.
- **Ověření provedené v tomto běhu (Linux Ubuntu 24.04 x64, `.NET 10.0.115`):**
  - `dotnet build tests/RadimHub.Tests/RadimHub.Tests.csproj -c Release -p:EnableWindowsTargeting=true`: **PASS** (všech 22 projektů včetně `RadimHub.Mastermind`, `RadimHub.Shell` a `RadimHub.Tests`, **0 varování, 0 chyb**, 26,6 s).
  - Publikace izolovaného Windows x64 kandidáta (`dotnet restore src/RadimHub.Shell -r win-x64 -p:SelfContained=true -p:MastermindCandidate=true -p:RestoreLockedMode=true -p:EnableWindowsTargeting=true` + `dotnet publish ... -o artifacts/mm-go/candidate`): **PASS** (528 souborů včetně `RadimHub.Shell.exe`, `RadimHub.Mastermind.dll`, `libSkiaSharp.dll`, `ThirdPartyNotices/`, `XmlWorker/RadimHub.XmlWorker.exe`; **0 varování, 0 chyb**).
- **Skutečný technický blokátor dokončení kvalifikace MM-GO-07 v tomto běhu:**
  - Toto běhové prostředí je **Linux x64** (`Microsoft.NETCore.App` bez `Microsoft.WindowsDesktop.App`, WinForms, GDI+, DirectWrite a `user32.dll`). Binárky `net10.0-windows` (`RadimHub.Tests.exe` a `artifacts/mm-go/candidate/RadimHub.Shell.exe`) proto na tomto stroji nelze spustit.
  - Dřívější Windows běhy (do `8a207d3`) jsou zapsány výše; pro novou revizi po `8a207d3` zatím nebylo provedeno runtime spuštění testů, vizuální kontrola nových screenshotů a vykresleného PDF ani opakované měření výkonu po zavedení cache `SKTypeface`.
- **Návrh verzování pro vydání (až po dokončení Windows kvalifikace a schválení uživatelem):**
  - `RadimHub.Mastermind`: `0.2.0` → **`0.3.0`** (`MINOR` – grafické objekty Boundary, Summary, Callout, rozšířené vztahy, obdélníkový výběr, schránka a zkratky). Do finálního schválení ponecháno `<Version>0.2.0</Version>` dle pravidel verzování v `AGENTS.md`.
  - `RadimHub.Shell` (`0.13.0`) a všechny ostatní komponenty: **beze změny verze** (žádné produkční změny mimo `src/Modules/Mastermind/`).
  - `artifacts/current`, `main` ani ostrý profil nebyly dotčeny.

### Doporučený krok pro dokončení kvalifikace na Windows

Na Windows stroji po `git pull` na větvi `feature/mastermind-graphic-objects` spusťte:

```powershell
dotnet build tests/RadimHub.Tests/RadimHub.Tests.csproj -c Release
.\tests\RadimHub.Tests\bin\Release\net10.0-windows\RadimHub.Tests.exe --mastermind artifacts\mm-go\tests
.\tests\RadimHub.Tests\bin\Release\net10.0-windows\RadimHub.Tests.exe --mastermind-clipboard
.\tests\RadimHub.Tests\bin\Release\net10.0-windows\RadimHub.Tests.exe --mastermind-backup artifacts\mm-go\backup
.\tests\RadimHub.Tests\bin\Release\net10.0-windows\RadimHub.Tests.exe --mastermind-qualify artifacts\mm-go
dotnet restore src/RadimHub.Shell -r win-x64 -p:SelfContained=true -p:MastermindCandidate=true -p:RestoreLockedMode=true
dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained true --no-restore -p:MastermindCandidate=true -o artifacts/mm-go/candidate
```

Následně vizuálně zkontrolujte snímky v `artifacts/mm-go/screenshots/`, exporty `artifacts/mm-go/exports/Demonstracni-mapa.png` a vykreslené `Demonstracni-mapa.pdf`, vyhodnoťte nově naměřený výkon tažení (cíl ≤ 33 ms) a ověřte živý start `artifacts/mm-go/candidate/RadimHub.Shell.exe` (izolovaný profil `artifacts/mm-go/data`).

**Aktuální verdikt: NO-GO** (kódová implementace MM-GO-00 až MM-GO-06, rozšířená testovací sada a sestavení izolovaného Windows x64 kandidáta jsou kompletní bez chyb a varování; zbývá pouze spuštění připravené kvalifikace MM-GO-07 a vizuální kontrola výstupů na Windows).

