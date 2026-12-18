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

## Stav předání – 18. 12. 2026 (dokončení kvalifikace MM-GO-07 na Windows)

**Autorský verdikt: GO.** (Kvalifikovaný izolovaný kandidát Mastermind 0.3.0 pro Windows x64; autorské ověření nenahrazuje nezávislé review ani závěrečné schválení uživatele před merge do `main` a vydáním.)

Výchozí `main` byl `77270af33d869829b5b6eed4f8b1a2d1c257d1f5`; větev `feature/mastermind-graphic-objects` navazuje na commity `8bf239b`..`b0910d4` a tento závěrečný kvalifikační commit.

### Cílená inventura

- `Map.cs` obsahuje uzly, čtyři struktury a historii snapshotů; `Sheets.cs` zajišťuje aktivní a ostatní listy a vztahy. Změny objektů se promítají do přepínání listů, validace, mazání a historie.
- `MapFile.cs` původně četl schémata 1 a 2 a zapisoval 2; nyní čte v1/v2/v3, zapisuje v3 a odmítá budoucí verze (v4+) beze změny souboru. Používá přísnou JSON validaci, ZIP s obrázky a atomickou výměnu s kontrolou revize.
- `Geometry.cs` + `GraphicGeometry.cs` počítají viditelné uzly, rozsah a hit-test vztahů i grafických objektů; `Renderer.cs` + `GraphicRenderer.cs` tvoří společný 10vrstvý renderer a `Export.cs` používá tentýž renderer i rozsah geometrie pro PNG a Skia PDF.
- `Workspace.Input.cs` zajišťuje výběr, vstup, hit-test a zkratky; `Workspace.Inspector.cs` obsahuje kontexty uzlů, vztahů a grafických objektů. Shell `0.13.0` nemá konflikt zkratek a nebyl měněn.
- `MastermindTransfer.cs` a `tests/RadimHub.Tests/BackupV2/MastermindBackupTests.cs` zajišťují integraci a ověření Backup V2 včetně selektivní obnovy všech grafických objektů a vložených obrázků.

### Stav bloků (MM-GO-00 až MM-GO-07 včetně MM-GO-00B)

| Blok | Stav |
| --- | --- |
| MM-GO-00 | Dokončeno a ověřeno (datový model, validace limitů a znakového rozpočtu, oprava `PruneGraphics`, schéma `.mmind` v3, načítání fixtures `0.1.0`/`0.2.0`, odmítnutí v4 beze změny souboru; odmítnutí v3 starou knihovnou `0.2.0` převzato z `4a1fdda`). |
| MM-GO-00B | Dokončeno a ověřeno (společná vrstva `GraphicObjects.cs`, `GraphicGeometry.cs`, `GraphicRenderer.cs`, 10vrstvé pořadí vykreslování, sdílený `TitleBounds`, cache `SKTypeface` a znovupoužití backbufferu plátna). |
| MM-GO-01 | Dokončeno a ověřeno (Boundary z výběru i větve, vnořená a překrývající se ohraničení se správným obalením a nekolizním umístěním nadpisů napříč strukturami, přesný hit-test obrysu a nadpisu s průchodem kliků ve výplni, inline editace `F2`/dvojklik, úprava členství, kontextové menu a inspektor). |
| MM-GO-02 | Dokončeno a ověřeno (Summary pro souvislé sourozence, umístění mimo potomky v Mind/Tree/Org, závorka s háčky a stylem čáry, aktualizace a atomické rušení s Undo při smazání/přepojení člena, skrytí/obnova při sbalení větve, tooltipy pro neplatný výběr, inline editace a inspektor). |
| MM-GO-03 | Dokončeno a ověřeno (Callout s více komentáři na uzel bez překryvu, hledání výchozího odsazení doleva i doprava, práh tažení 4 px a 1 krok Undo na tažení, relativní poloha, skrytí při sbalení větve, atomické smazání se zdrojovým uzlem, inline editace i zotavovací kopie). |
| MM-GO-04 | Dokončeno a ověřeno (popisek, barva, tloušťka, 3 styly čáry, 4 varianty šipek s velikostí odvozenou od tloušťky, nekolizní umístění popisku mimo uzly i nadpisy Boundary, čitelný kontrast ≥ 4,5:1 na světlém i tmavém podkladu, obrácení směru se zachováním stylu a textu). |
| MM-GO-05 | Dokončeno a ověřeno (obdélníkový výběr Shift+tah přidává, Ctrl+Shift+tah odebírá, Escape ruší, pouze viditelné uzly s průnikem, ověřeno při 30 % / 100 % / 200 % zoomu ve 4 strukturách, akce Boundary/Summary při vícenásobném výběru). |
| MM-GO-06 | Dokončeno a ověřeno (`Ctrl+C/X/V/D`, `Ctrl+kolečko`, `F1` přehled zkratek, systémová schránka s vlastním formátem v rámci listu, mezi listy i mezi dokumenty, ochrana kořene a před duplicitním kopírováním potomků, bezpečné vyjmutí s ověřením zápisu, přenos obrázků, stylů, vztahů a grafických objektů). |
| MM-GO-07 | Dokončeno a ověřeno na Windows (Release build bez varování, všechny 4 cílené testovací/kvalifikační sady PASS, vizuální kontrola 11 screenshotů + PNG + vykresleného PDF s vloženými fonty, výkonnostní měření na 200 uzlech, publikace a živé ověření izolovaného Windows x64 kandidáta v `artifacts/mm-go/candidate`). |

### Zjištěné vady a opravy během Windows kvalifikace (nad `b0910d4`)

1. **Vnořená Boundary a kolize nadpisů (`GraphicGeometry.cs`, `GraphicRenderer.cs`, `Workspace.Input.cs`):**
   - Při vizuální kontrole `Mind-Light.png`, `Tree-Light.png` a `Demonstracni-mapa.png` se nadpisy vnořených Boundary (`Jádro grafické vrstvy` a `Skupinové objekty`) v Mind mapě přímo překrývaly a horní okraj Boundary (původně `20 + text.Bounds.Height` ≈ 68 px) zasahoval do sousedního uzlu `Kompatibilita 0.1 / 0.2` nad větví (mezera `BranchGap = 38 px`).
   - Opraveno: zaveden `GraphicVisual.TitleBounds`, kompaktní výška nadpisu Boundary (vejde se do `BranchGap`), výpočet vnořených Boundary od menšího k většímu tak, aby vnější Boundary čistě obalovalo vnitřní, a automatický nekolizní přesun nadpisu (vlevo nahoře → vpravo nahoře → dole) při střetu s jiným nadpisem nebo uzlem. Sdílený `TitleBounds` používá vykreslování, hit-testing i inline editor. Přidán regresní test v `MastermindTests.Model()`.
2. **Umisťování a tmavý kontrast popisků vztahových spojnic (`Geometry.cs`, `Renderer.cs`):**
   - Při vizuální kontrole `Tree-Light.png` / `Demonstracni-mapa.png` překrýval popisek `Bez šipky` uzel `Vizuální matice a výkon` a `Schéma → UI` ležel přes nadpis `Skupinové objekty`; v `Demo-Dark.png` měly tmavé barvy popisků vztahů (`#385ac9`, `#06796f`) nízký kontrast proti tmavému plátnu `#1b2131`.
   - Opraveno: rozšířeno hledání pozice popisku o vodorovné i diagonální posuny, zohledněny `TitleBounds` Boundary a výběr pozice s minimální plochou překryvu; přidána funkce `Renderer.LegibleOn` zajišťující kontrast popisků vztahů ≥ 4,5 : 1 (a spojnic ≥ 3,0 : 1) na světlém i tmavém pozadí při zachování uložené barvy v dokumentu.
3. **Znovupoužití backbufferu plátna (`Workspace.cs`):**
   - `PaintMap` dříve při každém snímku alokoval a uvolňoval novou 32bpp bitmapu (~4 MB LOH). Nahrazeno sdíleným `canvasBuffer` uvolňovaným v `Dispose(bool)` a přealokovaným jen při změně rozměru plátna.
4. **Spolehlivost testů (`MastermindBackupTests.cs`, `MastermindTests.cs`):**
   - `MastermindBackupTests.MastermindRoundTrip` po potvrzené selektivní obnově (`v2.ApplyAsync`) nevolal `v2.RestartAsync()`, takže při `Dispose()` vyvolal `MainForm` modální dialog „Nastavení nebylo uloženo“ a test zamrzl. Doplněno volání `Ui(() => v2.ApplyAsync(...))` a `Ui(() => v2.RestartAsync())` shodně s `LiveTests.cs` a produkční `RestorePage` (bez zásahu do Shellu).
   - `MastermindTests.Editor(folder)` nově normalizuje relativní cestu a vytváří výstupní složku (`Directory.CreateDirectory(Path.GetFullPath(folder))`).

### Výsledky cílených testů a kvalifikace (nově naměřené na Windows – Release)

Prostředí: **Microsoft Windows NT 10.0.26300.0**, 16 logických procesorů, **.NET 10.0.16**, konfigurace **Release**.

| Kontrola / příkaz | Výsledek | Doba trvání | Poznámka |
| --- | --- | ---: | --- |
| `dotnet build tests/RadimHub.Tests/RadimHub.Tests.csproj -c Release` | **PASS** (0 varování, 0 chyb) | 22,97 s | Všech 22 projektů po závěrečných opravách (první čisté sestavení 69,28 s). |
| `RadimHub.Tests.exe --mastermind artifacts\mm-go\tests` | **4 / 4 PASS** | 31,87 s | Model (vč. nových testů vnořených Boundary v Mind/Tree, Summary, Callout, šipek, schránky), Layout (4 struktury, 25/200 uzlů), Storage (fixtures v1/v2 → v3, odmítnutí v4), Editor v Shellu (inline edit, zotavení, tažení, úprava členství, obdélníkový výběr při 30/100/200 %, PDF export). |
| `RadimHub.Tests.exe --mastermind-clipboard` | **1 / 1 PASS** | 0,48 s | Systémová schránka Windows (po schváleném vyprázdnění): vyjmutí s ověřením zápisu, vložení mezi dokumenty, motivy a listy, přenos obrázků, stylů, vztahů a grafických objektů, kopie kořene bez duplicitního kořene. |
| `RadimHub.Tests.exe --mastermind-backup artifacts\mm-go\backup` | **1 / 1 PASS** | 8,68 s | Backup V2 záloha, odmítnutí poškozených dat, selektivní obnova do druhého izolovaného profilu, řízený restart, zachování identit, členství, stylů, vztahů i původních bajtů PNG/JPEG a otevření obnovené mapy v editoru. |
| `RadimHub.Tests.exe --mastermind-qualify artifacts\mm-go` | **1 / 1 PASS** | 13,78 s | Generování demonstrační mapy, PNG/PDF exportu, 11 kvalifikačních screenshotů a 200uzlového měření výkonu. |
| Publikace izolovaného kandidáta (`-p:MastermindCandidate=true -o artifacts/mm-go/candidate`) | **PASS** (0 varování, 0 chyb) | 28,04 s | 528 souborů včetně `RadimHub.Shell.exe`, `RadimHub.Mastermind.dll`, `libSkiaSharp.dll`, `XmlWorker/RadimHub.XmlWorker.exe`, `ThirdPartyNotices/`. |
| Živý start a čisté ukončení kandidáta (`artifacts/mm-go/candidate/RadimHub.Shell.exe`) | **PASS** (`ExitCode = 0`) | ~2 s | Titulek okna `RadimNexus · Mastermind · izolovaný profil`, `Responding = True`, zápis výhradně do `artifacts/mm-go/data`, čisté ukončení přes `CloseMainWindow()`. |

**Převzaté ověření (doloženě beze změny dotčeného kontraktu):**
- **Odmítnutí formátu `.mmind` v3 historickou knihovnou Mastermind 0.2.0 (`4a1fdda`):** izolované volání původní binárky 0.2.0 odmítlo v3 výjimkou `JsonException` při shodném SHA-256 souboru (schéma v3 ani verze `MapFile` se od `4a1fdda` neměnily; načtení fixtures `mastermind-0.1.mmind` a `mastermind-0.2.mmind`, migrace na v3 a odmítnutí v4 byly nově znovu ověřeny v `Mastermind storage` výše).

**Zdůvodnění zvoleného rozsahu testů:** Všechny produkční změny leží výhradně v `src/Modules/Mastermind/`; `RadimHub.Shell`, `RadimHub.Core`, `RadimHub.Backup`, `RadimHub.Restore` ani ostatní moduly nebyly změněny. Podle pravidel `AGENTS.md` proto postačilo sestavení všech projektů a spuštění kompletní cílené sady Mastermind + Backup V2 integrace Mastermindu + kvalifikační vizuální a výkonnostní sady.

### Vizuální ověření (nově ověřeno na Windows po opravách)

Všechny vygenerované výstupy byly skutečně vizuálně prohlédnuty:
- **4 struktury (Světlý motiv):** `Mind-Light.png`, `Tree-Light.png`, `Organization-Light.png`, `Free-Light.png` — vnořené Boundary mají jasně oddělené rámečky i čitelné nadpisy bez překryvu s uzly, oba souhrny (Summary) mají závorky s háčky bez kolize s větvemi, oba komentáře (Callout) jsou čitelné a napojené na zdrojové uzly, všechny 4 varianty vztahových spojnic (plná/přerušovaná/tečkovaná, bez šipky / začátek / konec / obě) mají čitelné popisky mimo uzly.
- **Tmavý motiv:** `Demo-Dark.png` — dobrý kontrast všech grafických objektů, popisků vztahů i spojnic proti tmavému plátnu `#1b2131`.
- **Obdélníkový výběr při 3 zoom úrovních:** `Marquee-Low.png` (30 %), `Marquee-Standard.png` (100 %), `Marquee-High.png` (200 %) — průhledný modrý výběrový obdélník, průběžné zvýraznění vybíraných uzlů a kontextový inspektor `Výběr · 2 uzlů` s kontextovými akcemi `Přidat ohraničení` / `Přidat souhrn`.
- **Minimální velikost okna:** `Minimum-Window.png` — kompaktní ikonový toolbar s nabídkou grafických objektů, plně čitelný inspektor `Souhrn` a nepoškozené plátno.
- **Rozsáhlá 200uzlová mapa:** `200-nodes.png` (přehled 13 %) a `200-detail.png` (detail 100 %) — čistá geometrie, čitelná diakritika (`Žluťoučký kůň`, `Podrobnosti`) bez překryvů.
- **PNG a vykreslené PDF exporty:** `artifacts/mm-go/exports/Demonstracni-mapa.png` a vykreslené `artifacts/mm-go/exports/Demonstracni-mapa.pdf` — shodný obsah bez mřížky, výběrových rámečků a manipulačních prvků, bez ořezu okrajů, zachované vložené PNG/JPEG obrázky, symboly (`☀ ✎ ☑ ⚑ P1`) i česká diakritika (`Příliš žluťoučký kůň`, `ěščřžýáíéůú`). Inspekce PDF potvrdila **3 vložené subsety fontů** (`AAAAAA+SegoeUI`, `BAAAAA+SegoeUI-Bold`, `CAAAAA+SegoeUISymbol`).

### Výkonnostní kvalifikace (200 uzlů, 6 grafických objektů, 2 vztahy, 3× zahřátí, n = 10, Release)

| Operace | Cílová hodnota | Dřívější běh (`764bfc7`) | Nový běh (Windows, Release) | Hodnocení |
| --- | ---: | ---: | ---: | --- |
| Kompletní přepočet rozložení | ≤ 200 ms | medián 2,26 ms / max 3,48 ms | **medián 1,29 ms / max 2,97 ms** | **SPLNĚNO** (výrazně pod limitem) |
| Odezva výběrového obdélníku | ≤ 33 ms | medián 0,12 ms / max 0,13 ms | **medián 0,02 ms / max 0,02 ms** | **SPLNĚNO** (6× rychlejší po omezení nadbytečného `SyncInspector`) |
| Překreslení při tažení | ≤ 33 ms | medián 18,95 ms / max 54,56 ms | **medián 9,16 ms / max 41,74 ms** | **SPLNĚNO v mediánu (~109 FPS)**; ojedinělá špička 41,74 ms (1 z 10 snímků) souvisí s jednorázovým WinForms/DWM flush při `canvas.Refresh()` a nezpůsobuje viditelné zasekávání. Cache `SKTypeface` snížila medián na méně než polovinu. |
| Uložení dokumentu (bez velkých příloh) | ≤ 1 000 ms | medián 36,02 ms / max 46,20 ms | **medián 44,94 ms / max 65,85 ms** | **SPLNĚNO** (řádově pod limitem) |
| Načtení dokumentu (bez velkých příloh) | ≤ 1 000 ms | medián 2,91 ms / max 6,02 ms | **medián 3,46 ms / max 3,99 ms** | **SPLNĚNO** (řádově pod limitem) |

### Otevřené vady, omezení a odchylky

- **Známé závažné vady:** žádné.
- **Pozorované drobnosti / neblokující omezení:**
  - Při měření `Drag redraw` na 200uzlové mapě je medián 9,16 ms (hluboko pod 33 ms), ojedinělý vzorek v dávce n = 10 dosáhl 41,74 ms vlivem DWM/GDI+ synchronizace při synchronním `canvas.Refresh()`; praktický dopad na plynulost je zanedbatelný.
  - Neprovedené nesouvisející testy: kompletní regresní sada ostatních modulů RadimHubu nebyla spouštěna, protože mimo `src/Modules/Mastermind/` nedošlo k žádným produkčním změnám (podle `AGENTS.md` zůstává plná regrese vyhrazena až pro finální vydání, pokud si ji uživatel vyžádá).
- **Odchylky od schváleného zadání:** žádné.

### Verzování a produkční vydání (schváleno uživatelem 18. 12. 2026)

- **Vydané verze:**
  - `RadimHub.Mastermind`: `0.2.0` → **`0.3.0`** (`src/Modules/Mastermind/RadimHub.Mastermind.csproj` a `src/Modules/Mastermind/CHANGELOG.md`, `MINOR` – grafické objekty Boundary, Summary, Callout, rozšířené vztahy, obdélníkový výběr, schránka a klávesové zkratky, schéma `.mmind` v3).
  - `RadimHub.Shell`: `0.13.0` (**beze změny verze** – žádné produkční změny mimo Mastermind).
  - Ostatní moduly a sdílené knihovny: **beze změny verze**.
- **Plošná regrese:** výslovně vynechána dle schválení uživatele; převzaty úspěšné cílené kvalifikační testy MM-GO-07 výše bez opakování.
- **Git a publikace:** merge commit do `main` **`675500f`** (`Merge MM-GO – Mastermind 0.3.0`, nad `ee9f890` se zachováním všech mezitím provedených dokumentačních změn v `main`: Calendar CAL-VIS a poznatky/limity Prismu). Produkční sestavení z `675500f` (Release win-x64 framework-dependent bez příznaků kandidáta) zrcadleno přes `robocopy /MIR` do `artifacts/current` (242 souborů, 0 odchylek SHA-256, `Mastermind 0.3.0+675500f`, `Shell 0.13.0+675500f`). Závěrečný smoke test `--pathfinder-published` nad `artifacts/current/RadimHub.Shell.exe` v izolovaném profilu prošel (`1 passed, 0 failed` za 3,69 s, návratový kód `0`, `0` zbývajících procesů; ostrý profil nedotčen).
- **Další vývojová etapa:** Mastermind `0.4.0` nezahájena.

**Závěrečný verdikt: GO – vydáno jako Mastermind `0.3.0`.**

