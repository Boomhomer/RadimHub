# Memoir 0.3.0: levý panel, chytřejší checklist, výběr více poznámek a zoom nástěnky

**Rozsah, makety, testy s jednou plnou regresí a akceptaci schválil Radim 26. 12. 2026** včetně levého panelu z připomínky k 0.2.0. „Hotové dolů“ a zoom se ukládají jako způsob zobrazení, formát dat se nemění. **Vydáno 27. 12. 2026 jako Memoir 0.3.0** a sloučeno do `main`, viz [Stav předání](#stav-předání).

**Základ:** vydaný Memoir 0.2.1 ([plán](MEMOIR_0_2_1_PLAN.md)). Bez něj nezačínat: opravy sahají na stejná místa checklistu, historie a Domů. Návrh vznikl čtením kódu 0.2.0 a 26. 12. 2026 byl ověřen proti vydané 0.2.1 (`main` d01cc91).

**Makety:** [design/memoir-030](design/memoir-030). Navazují na vzhled 0.2.0, přesouvají se jen tlačítka v levém panelu.

## P1. Záměr

- Nový blok, stránku a podstránku chci přidat tam, kde se objeví. Prázdný Memoir mi má říct, čím začít.
- Nákupní nebo balicí seznam používám opakovaně. Hotové položky mi nemají překážet a příště chci začít od čistého seznamu.
- Na nástěnce mám kolem dvaceti poznámek. Chci je urovnat najednou, ne po jedné.
- Větší nástěnka se nevejde na obrazovku. Chci ji vidět celou a přiblížit si část.

Jeden uživatel, Windows 11, desítky poznámek na stránku a checklisty do několika desítek položek.

## P2. Rozsah

### 1. Chytřejší checklist (Memoir i Domů)

- **Hotové dolů** je zaškrtávací položka v nabídce každého checklistu, ve výchozím stavu vypnutá. Nehotové položky jsou nahoře, pod nimi „Přidat položku“, pak oddělovač „Hotovo 2“ a hotové.
- Mění se jen zobrazení. Uložené pořadí zůstává, takže odškrtnutá položka se vrátí na své místo a po vypnutí je seznam jako dřív. Hledání a text poznámky se nemění.
- Položka zaškrtnutá myší se přesune po krátké prodlevě (asi 0,6 s od posledního kliknutí), aby další kliknutí nezasáhlo jinou. Z klávesnice se přesune hned a výběr zůstane na dalším nehotovém řádku.
- Nová položka je vždy nehotová. Přetažením a Alt+šipkami se řadí jen uvnitř své skupiny.
- **Začít znovu** odškrtne všechny položky jedním krokem Zpět, bez dotazu. Je v nabídce checklistu, a když je hotové vše, také jako tlačítko v seznamu.

### 2. Výběr více poznámek (jen Nástěnka)

- Výběr tažením po prázdné ploše. Ctrl+kliknutí na horní pruh poznámky ji přidá nebo odebere. Ctrl+A na ploše vybere vše, Esc výběr zruší. Kliknutí do textu výběr zruší a píše se jako dnes.
- Tažením jedné vybrané poznámky se posunou všechny a rozestupy zůstanou. Šipky posunou výběr o krok mřížky, bez mřížky o 4 body.
- U výběru se ukáže plovoucí lišta: zarovnat vlevo, na střed, vpravo, nahoru, na střed výšky, dolů, a rozmístit rovnoměrně vodorovně nebo svisle (od tří poznámek). Zarovnává se k okraji celého výběru, velikosti se nemění.
- Pod třemi tečkami: přesunout na stránku a odstranit. Odstraní i Delete.
- Každá hromadná akce je jeden krok Zpět.

### 3. Zoom nástěnky

- 50, 75, 100, 125 a 150 %, vpravo dole. Kliknutí na číslo vrátí 100 %. Ctrl+kolečko přibližuje k ukazateli, Ctrl+plus a Ctrl+minus ke středu.
- **Zobrazit vše** zvolí měřítko 50 až 100 %, při kterém je vidět co nejvíc, a posune plochu na začátek poznámek.
- Psaní, posun, velikost, mřížka i zarovnání fungují při každém měřítku. Stránka a Domů zůstávají na 100 %.
- Zoom se pamatuje pro každou stránku. Uložené polohy a velikosti se zoomem nemění.

### 4. Levý panel a prázdný Memoir

Dnes jsou „Nová stránka“ a „Blok“ dole pod stromem, blok až druhý, ačkoli je v hierarchii výš, a v prázdném Memoiru je jako jediný aktivní.

- Obě tlačítka dole zmizí. Každé **+** je u toho, do čeho přidává:
  - nadpis **Bloky** pod hledáním má + pro nový blok,
  - řádek bloku má + pro novou stránku v tomto bloku, vždy viditelné,
  - řádek tématu má + pro novou podstránku, viditelné pod myší a u řádku vybraného z klávesnice.
- Podstránka + nemá, úrovně jsou jen tři. Počet skrytých stránek u sbaleného řádku zůstává, stojí před +.
- Po přidání se sbalený blok nebo téma rozbalí a nová stránka se otevře. Dotaz na název zůstává jako dnes.
- **Prázdný Memoir:** uprostřed plochy je krátké vysvětlení a tlačítko **Vytvořit první blok**. Blok dostane první stránku jako dnes a kurzor je rovnou v ní. V panelu je jen „Bloky“ s + a text „Zatím žádný blok.“ Přepínač Stránka a Nástěnka a nabídka stránky se v prázdném Memoiru neukazují.
- **Blok bez stránek:** stejné místo nabídne tlačítko **Nová stránka**.
- Příkazy zůstávají i v nabídce pravého tlačítka. Do nabídky bloku přibude „Nový blok…“, aby šlo všechno z klávesnice.
- V režimu jen pro čtení se + ani tlačítka neukazují.

### Kam se to ukládá

**Schváleno:** „Hotové dolů“ a zoom patří do `memoir-layout.json`, kde už je mřížka, navigace a sbalené větve. Je to způsob zobrazení. Formát `memoir.json` (schéma 2) i záloh (payload 2) zůstává, automatické zálohy se nezastaví a soubor otevře i 0.2.1. Cena: po obnově na jiném počítači jsou přepínače vypnuté a zoom 100 %. Žádné poznámky ani odškrtnutí se neztratí.

## P3. Co je nutné, užitečné a volitelné

| Zařazení | Položky |
|---|---|
| Nutné pro smysl verze | Levý panel a prázdný Memoir, Hotové dolů, Začít znovu, výběr, společný posun, zarovnání, rozmístění, zoom |
| Užitečné, v rozsahu | Hromadné odstranění a přesun na stránku, šipky, Zobrazit vše, zoom pro každou stránku |
| Mimo rozsah, zůstává v nápadech | Změna barvy více lístků, stejná velikost výběru, kopírování výběru, vodicí čáry při tažení, sbalení hotových položek, minimapa |

Mimo rozsah jsou také obrázky a přílohy (0.4.0), štítky (0.5.0), Calendar (0.6.0) a zásahy mimo modul Memoir.

## P4. Technický návrh

- **Levý panel:** nadpis Bloky je nový řádek mezi hledáním a `MemoirTree`. Tlačítka + ve stromu kreslí `OnDrawNode` a kliknutí rozliší `WndProc` ještě před sbalením řádku. Potřebují vlastní zvýraznění a popisek, protože strom dnes ukazuje popisky jen u dlouhých názvů. Prázdný stav nahradí text `_hint`. `TargetNotebook` přestane být potřeba, cíl určuje řádek.
- **Checklist:** `ChecklistView` dnes všude používá číslo řádku jako index v `Items`. Zavést jedno mapování řádek na položku (nehotové, přidání, oddělovač, hotové) a používat ho v kreslení, klávesnici, myši, tažení i popisech pro čtečku. Řádek přidání už nemusí být poslední. Platí to i pro `Split` z 0.2.1: rozdělení musí zůstat jedním krokem a nová část je vždy nehotová, i když se dělí hotová položka. Prodleva má mít testovací bod, aby testy nečekaly.
- **Stav zobrazení:** `MemoirLayout` rozšířit o checklisty s „Hotové dolů“ a o zoom podle ID stránky. Držet ho v `MemoirSession`, protože ho mění i Domů, a obě zobrazení po změně obnovit. Při ukládání vynechat neexistující ID a nezapisovat při zmrazení. Přesunutá poznámka si přepínač nechá, kopie ho převezme.
- **Skupinový krok:** `MemoirHistory` má krok pro jednu poznámku. Skupinová akce bude jeden `Change` nad seznamem poznámek, který uloží stav před a po a poznámky, které na stránce už nejsou, přeskočí. Přesun na jinou stránku znovu použije pravidla `SendNote` a před přesunem zapíše rozepsaný text.
- **Domů:** historie na Domů vrací jen obsah poznámky, tedy text, nadpis a položky. Skupinový posun nebo odstranění se odtud vrátit nesmí. Zajišťuje to `MemoirHistory.RunContent` z 0.2.1, který kroky `Change` na Domů odmítne. **Začít znovu** proto zapsat jako krok položek (`ItemsChanged`), ne jako `Change`, jinak by ho na Domů nešlo vrátit.
- **Zoom:** měřítko zobrazení je DPI krát zoom. Projít převody v `MemoirWorkspace.Canvas`, `NoteBlock` a `ChecklistView`. Text používá `RichTextBox.ZoomFactor`, nadpis a checklist zvětšené písmo. `ZoomFactor` ověřit po načtení RTF, po změně motivu a po Zpět. Uložené RTF ani velikosti písma se zoomem nesmí změnit.
- **Zaokrouhlení:** `BlockPlaced` dnes přepočítává z obrazovky všechny čtyři rozměry. Při 50 nebo 75 % by pouhý posun změnil i velikost. Zapisovat jen to, co uživatel změnil: posun mění X a Y, změna velikosti šířku a výšku.
- **Ctrl+kolečko:** `NoteEditor` předává kolečko ploše jen někdy, takže u dlouhé poznámky a na Domů nejspíš zvětší samotný text (nespuštěno, ověřit). Na nástěnce má měnit zoom plochy, jinde nic.
- **Ctrl+0** zůstává formátu Text, proto se 100 % vrací kliknutím na číslo.
- **Úzké okno:** když se lišty dole nevejdou vedle sebe, zoom je nad lištou vkládání. Lišta výběru zůstává celá v ploše.
- Režim jen pro čtení a obnova: vybírat a měnit zoom lze, měnit poznámky ne.

## P5. Bloky

| Blok | Obsah |
|---|---|
| A | Levý panel a prázdný Memoir, potom chytřejší checklist a stav zobrazení, Memoir i Domů |
| B | Výběr, společný posun, zarovnání, hromadné akce, historie |
| C | Zoom a jeho souhra s výběrem, mřížkou a DPI |
| D | Vizuální kontrola, plná regrese, kandidát, report |

Orientační náročnost 5/10. Nejrizikovější je blok C, proto je poslední: kdyby se protáhl, A a B lze po souhlasu Radima vydat bez něj.

## P6. Testy

- **Levý panel:** první blok z prázdného Memoiru, + u nadpisu, bloku a tématu přidá na správné místo, kliknutí na + řádek nesbalí, blok bez stránek, dlouhé názvy, klávesnice, jen pro čtení, smazání posledního bloku vrátí prázdný stav.
- **Checklist:** zapnout a vypnout beze změny pořadí, odškrtnutí vrátí místo, nová položka, řazení ve skupině, prodleva, Začít znovu a jedno Zpět, obojí na Domů, restart, 0 položek, vše hotovo a 500 položek.
- **Výběr:** tažení, Ctrl+kliknutí, Ctrl+A, Esc, posun u okraje a s mřížkou, všech osm příkazů lišty, odstranění a přesun na stránku, vždy jedno Zpět a Znovu, rozepsaný text zůstane.
- **Zoom:** při každém měřítku posun nemění velikost, psaní nemění RTF, přepnutí motivu a režimu, Zobrazit vše, restart.
- **Data:** soubor i záloha z 0.2.1 beze změny formátu, poškozený soubor zobrazení neohrozí poznámky.
- Vzorek: jedna nástěnka s 20 poznámkami a jedna se 100, bez benchmarků.
- Po každém bloku cílené testy Memoiru, nejvýš 10 minut. **Plná regrese jednou** před vydáním podle AGENTS.md.
- Snímky skutečné aplikace podle maket: světlo a tma, běžné a minimální okno, 100 a 150 % DPI, zoom 50, 100 a 150 %.
- Ručně na Windows: opakovaný nákupní seznam, urovnání dvaceti poznámek, psaní při 75 a 150 %.

## P7. Akceptace

- [x] V prázdném Memoiru je hned vidět, čím začít, a jedno tlačítko k tomu vede.
- [x] Nový blok, stránka i podstránka se přidávají u svého místa ve stromu, blok je v pořadí první.
- [x] „Hotové dolů“ nemění uložené pořadí a funguje stejně v Memoiru i na Domů.
- [x] Začít znovu odškrtne vše a jedno Zpět to vrátí.
- [x] Více poznámek jde vybrat, posunout, zarovnat, rozmístit, přesunout a odstranit, vždy jedním krokem Zpět.
- [x] Při každém zoomu jde psát, posouvat a měnit velikost a uložené rozměry i text se samy nezmění.
- [x] Zobrazení přežije restart.
- [x] Soubor poznámek a zálohy mají stejný formát jako 0.2.1.
- [x] Vzhled odpovídá schváleným maketám.

Ověřeno testy a snímky aplikace. Ruční zkouška skutečnou myší a na monitoru se 125 nebo 150 % zbývá, viz [Blok D](#blok-d-závěrečný-report).

## P8. Zadání pro agenta ve VS Code

**Před začátkem**

- Přečíst AGENTS.md, tento plán a závěrečný report v [plánu 0.2.1](MEMOIR_0_2_1_PLAN.md). Ověřit, že v `main` je Memoir 0.2.1 a na PC neběží jiná práce, například Singularity 1.1.0.
- Pracovat na větvi `feature/memoir-0.3.0` z aktuálního `main`. Commit a push jen na ni a v rozsahu, který Radim povolí.
- Měnit jen `src/Modules/Memoir`, jeho testy a tento dokument, případně registraci testů v `tests/RadimHub.Tests/Program.cs`. Je-li nutná jiná část, zastavit se a zeptat.
- Verzi, CHANGELOG, INDEX, ROADMAP a MODULE_VERSIONING neměnit před schváleným vydáním.
- Formát `memoir.json` ani záloh neměnit. Když se ukáže, že to bez změny nejde, zastavit se a zeptat.

**Postup:** bloky A až D z části P5 podle technického návrhu P4. Po každém bloku sestavit, cíleně ověřit podle P6, doplnit „Stav předání“ a ukázat snímky skutečné aplikace vedle maket. HTML makety obsahují přesné rozměry a barvy. Rozdíl mezi maketou a možnostmi WinForms zapsat, neobcházet ho novou knihovnou.

**Konec:** splněná akceptace P7, plná regrese, kandidát a závěrečný report. Potom se zastavit, o sloučení a vydání rozhodne Radim.

## Stav předání

**27. 12. 2026: bloky A až D jsou hotové na větvi `feature/memoir-0.3.0`** (z `main` 2ac663d). Kód je v `3317698`, blok D mění jen tento dokument. **Sloučení a vydání Memoiru 0.3.0 schválil Radim 27. 12. 2026.** Kód se od plné regrese nezměnil, vydání mění jen verzi, CHANGELOG a dokumenty.

### Blok A: co je hotové

- **Levý panel:** nadpis Bloky s +, + u bloku vždy, u tématu pod myší a na řádku vybraném z klávesnice. Dolní tlačítka zmizela. Do nabídky bloku přibylo „Nový blok…“.
- **Prázdný Memoir a blok bez stránek:** vysvětlení uprostřed a jedno tlačítko. Poškozený soubor se za prázdný Memoir nevydává, zůstává jen upozornění.
- **Checklist:** Hotové dolů a Začít znovu v Memoiru i na Domů, prodleva 0,6 s po posledním kliknutí myší.
- **Stav zobrazení:** „Hotové dolů“ je v `memoir-layout.json`, drží ho `MemoirSession`. Formát poznámek ani záloh se nezměnil.

### Rozhodnutí v mezích zadání

- „Vytvořit první blok“ založí na stránce první textovou poznámku, aby měl kurzor kde být. + u nadpisu Bloky vytvoří blok se stránkou bez poznámky, jako dřív.
- Přepínač Stránka a Nástěnka a nabídka stránky se neukazují ani v bloku bez stránek, neměly by co přepínat.
- Bez „Hotové dolů“ je řádek Začít znovu pod položkami, aby po posledním zaškrtnutí nic neposunul.
- Po zaškrtnutí poslední položky z klávesnice výběr přejde na „Přidat položku“, aby další mezerník seznam hned neodškrtl.
- Když se poznámky nedají přečíst, soubor zobrazení se nepřepisuje. Jinak by se z něj ztratilo sbalení i přepínače.

### Rozdíly proti maketám

- Zatržení „Hotové dolů“ v nabídce je znak na konci řádku, nabídky zůstávají v dosavadním vzhledu WinForms.
- V prázdném Memoiru zůstává vpravo dole tlumená kresba modulu podle designového standardu.

### Testy bloku A

| Co | Výsledek |
|---|---|
| Sada `--memoir` před změnou | 45 z 45 |
| Sada `--memoir` po bloku A, včetně 8 nových testů `MEM-030-A` | 53 z 53. Potom se změnila jen barva neaktivního hledání, znovu prošly testy panelu, měřítka a snímky, 6 z 6 |
| Snímky: světlo a tma, běžné a minimální okno, 100 a 150 %, Domů | zkontrolováno |
| Kandidát Release v `artifacts/candidates/memoir/app` | spustí se s oddělenými daty, `memoir.json` ani ostrý profil se nezměnily. Memoir v něm zatím nikdo neotevřel |
| Skutečný monitor se 125 nebo 150 % | NOT RUN, 150 % je jen simulace: nativní texty v ní zůstávají malé |
| Ruční ovládání skutečnou myší | NOT RUN, čeká na Radimovu zkoušku. Testy posílají zprávy myši a klávesnice přímo prvkům. |
| Plná regrese | proběhla v bloku D |

Upravené dřívější testy: místo zrušeného tlačítka „Nová stránka“ klikají na + u bloku a prázdný stav hledají v novém prvku.

Snímky vedle maket jsou v `artifacts/screenshots/memoir-030`, soubory `srovnani-*.png`. Git je nepřenáší. Na jiném počítači je potřeba nové sestavení.

### Blok B: co je hotové

- **Výběr na nástěnce:** tažení po prázdné ploše, Ctrl+kliknutí na horní pruh, Ctrl+A a Esc. Ctrl při tažení k výběru přidává. Klik do textu, jiná poznámka, přepnutí na Stránku i jiná stránka výběr zruší.
- **Společný posun:** tažením jedné z vybraných nebo šipkami. U okraje se zastaví celá skupina a rozestupy zůstanou.
- **Lišta výběru:** šest zarovnání, dvě rozmístění a pod třemi tečkami přesun na stránku a odstranění. Stejnou nabídku otevře pravé tlačítko na vybrané poznámce a klávesa nabídky.
- **Historie:** každá akce je jeden krok Zpět i Znovu, po něm zůstanou dotčené poznámky vybrané. Poznámky, které na stránce už nejsou, se přeskočí. Domů skupinový krok nevrátí.
- **Zaokrouhlení z P4:** posun už zapisuje jen polohu a změna velikosti jen velikost.

### Rozhodnutí v bloku B

- Podržená šipka je jeden krok Zpět, samostatná stisknutí jsou samostatné kroky.
- S mřížkou se k ní při tažení přichytí držená poznámka, ostatní si drží odstup.
- Když mezi krajními poznámkami není na rozmístění dost místa, dostanou stejnou vzdálenost jejich středy. Jinak by se část poznámek posunula mimo.
- Když na cílové stránce něco překáží, přesune se celá skupina pod její obsah ve stejném uspořádání.
- Zarovnání potřebuje dvě poznámky, rozmístění tři, jinak jsou tlačítka neaktivní. V režimu jen pro čtení jde vybírat, příkazy jsou neaktivní.
- V úzkém okně lišta ukáže jen počet, případně jen tlačítka. Nad poznámky se vejít nemusí, potom je pod nimi nebo u horního okraje.
- Obdélník výběru se kreslí pod poznámkami, WinForms ho přes ně nenakreslí. Zasažené poznámky se zvýrazní hned při tažení.

### Testy bloku B

| Co | Výsledek |
|---|---|
| Sada `--memoir` po bloku B, včetně 5 nových testů `MEM-030-B` | 57 z 58. `MEM-021-5` (vkládání) skončil chybou 0x800401D0 při vracení původního obsahu schránky, kterou držel jiný program. Samostatně prošel třikrát ze tří. Potom se opravila jen poloha lišty v úzkém okně a znovu prošly testy bloku B, měřítka a snímky, 8 z 8 |
| Nástěnka s 20 a se 100 poznámkami | prošlo v testu lišty |
| Snímky výběru a tažení: světlo a tma, běžné a minimální okno, 100 a 150 % | zkontrolováno, `srovnani-vyber-*.png` |
| Ruční ovládání skutečnou myší a klávesou Ctrl | NOT RUN, testy posílají zprávy přímo prvkům |
| Plná regrese | proběhla v bloku D |

### Blok C: co je hotové

- **Zoom nástěnky:** 50, 75, 100, 125 a 150 % v liště vpravo dole, Ctrl+plus a Ctrl+minus ke středu, Ctrl+kolečko k ukazateli. Kliknutí na číslo vrátí 100 %. Zkratky fungují i při psaní, Ctrl+0 zůstává formátu Text.
- **Zobrazit vše:** největší měřítko do 100 %, při kterém jsou vidět všechny poznámky, jinak 50 % od začátku poznámek. Počítá s posuvníky i lištami dole.
- **Co se nemění:** uložené polohy, velikosti ani RTF. Osa nebo rozměr, kterých se uživatel nedotkl, zůstanou přesné i tam, kde na jeden pixel připadá víc bodů. S mřížkou leží okraje přesně na ní při každém měřítku.
- **Text po načtení:** načtení RTF vrací editor na 100 % (potvrzená obava z P4), proto se zoom po každém načtení nastaví znovu. Ověřeno po motivu, přepnutí režimu a Zpět.
- **Ctrl+kolečko** na Stránce a na kartách Domů nedělá nic, dřív zvětšovalo samotný text.
- **Uložení:** `zoom` podle ID stránky v `memoir-layout.json`, jen hodnoty jiné než 100 %. Neznámé měřítko se ignoruje, chybějící stránky se vynechají. `memoir.json` se změnou zoomu nezapisuje.

### Rozhodnutí v bloku C

- „Zobrazit vše“ je navíc v nabídce stránky, protože tlačítka lišty neberou fokus a z klávesnice by nebylo dostupné. Díky tomu kliknutí na zoom nezruší výběr ani psaní.
- Během tažení poznámky nebo výběru se zoom nemění.
- Soustředěný režim lištu zoomu skryje stejně jako lištu vkládání, zkratky a kolečko fungují dál.
- Ohraničení výběru a roh pro změnu velikosti se při malém zoomu nezmenšují pod použitelnou velikost.

### Testy bloku C

| Co | Výsledek |
|---|---|
| Sada `--memoir` po bloku C, včetně 4 nových testů `MEM-030-C` | 62 z 62. Při předchozím běhu selhaly 2 testy zoomu, protože lištu zakrývalo okno VS Code a Windows pak tlačítku kliknutí nepředají. Test teď zakrytí cizím oknem pozná, vypíše ho a jen tehdy klikne náhradně; v tomto běhu to u lišty několikrát nastalo |
| Posun, velikost, mřížka, výběr a zarovnání při všech pěti měřítkách, při 96 DPI a simulovaných 120 DPI | prošlo |
| Snímky zoomu 50, 100 a 150 %: světlo a tma, běžné a minimální okno, 100 a 150 % DPI | zkontrolováno, `srovnani-zoom-*.png` a `kontrola-zoom*.png` |
| Skutečná myš, touchpad a monitor se 125 nebo 150 % | NOT RUN |
| Ruční psaní při 75 a 150 % podle P6 | NOT RUN, čeká na Radima. Test porovnává uložené RTF při všech měřítkách |
| Plná regrese | proběhla v bloku D |

### Blok D: závěrečný report

**Vizuální kontrola:** snímky všech bloků jsou znovu pořízené z konečného kódu a porovnané s maketami, světlo i tma, běžné i minimální okno, 100 a 150 % DPI. Vzhled odpovídá, rozdíly jsou popsané u bloku A. Při simulovaných 150 % je seříznutý text „Hledat“. Stejný je i na snímku z 0.2.0, změna 0.3.0 ho nezpůsobila; na skutečném monitoru to ověřené není.

**Plná regrese** proběhla jednou na `3317698`, Release, Windows při 100 %. Větev mění jen `src/Modules/Memoir` a testy Memoiru. **Žádné zjištěné selhání nesouvisí s Memoirem.**

| Oblast | Výsledek |
|---|---|
| `--memoir` | 62 z 62 |
| Výchozí sada 81, `--radimnexus` 51, `--settings-integration` 15, `--settings-composition` 15, `--module-design` 15, Backup 36, Profiles 14, Backup.Compatibility 4, Kalendář data 85 a obnova 29 | PASS |
| Singularity, Scribe, Cookbook, Pathfinder, Mastermind (9 přepínačů), Heritage 1.5, motiv a karty Rozcestníku, branding, ovládací prvky, zálohy a obnova XML, archivy, PDF, zpracování a stahování obrázků, XmlProcessing a 42 ze 43 sad XmlFeeds | PASS |
| Restore, `AR07A-RV-02` z dat Heritage a ukončení Shellu v `--xml-feed-explorer-f1` | napoprvé selhaly (3, 1 a 1 test), samostatně prošly, Restore 83 kontrol. Pravděpodobně souběh nebo dlouhá cesta k testovacím datům |
| `CAL-S3` rychlost editoru Kalendáře | napoprvé nad limitem při souběhu, samostatně prošel |

Selhání, která se opakují nebo jsou dřív evidovaná. Leží v kódu a testech, které větev nemění:

| Sada (PASS/FAIL) | Důvod |
|---|---|
| `--shell-ui` 10/3, `--review-ui` 5/1, `--ui` 92/5, `--settings-imageconverter` 32/2, `--image-redesign` 17/1, `--image-batch-retry` 0/5, `--image-workspace` 22/6, `--image-batch-ui` 19/6 | stejné počty eviduje regrese Mastermindu 0.7.0 z 26. 12. jako známé z `main`, u poslední sady tehdy 19/7 |
| `--archivist` 78/14 | podobný stav evidovaný (86/15). Tři ze 14 testů skončily limitem 150 s |
| `--prism-ice` 33/10, `--prism-icd` 26/2 | testy nenajdou prvky nastavení Prismu |
| `--xml-feed-explorer-f1`, `--module-layout-f11` (po 1) | testy čekají pevný starší seznam karet na Domů |
| `--settings-xml-lifecycle` 11/1 | test čeká, že výchozí výběr zálohy jsou jen povinné součásti, dnes jsou v něm i další moduly |
| `--plat-sd1` 6/1 (`S-D1.16`) | test nepřipraví složku pro Cookbook, přidaný 27. 12. Aplikace ji připravuje |
| Kalendář UI 71/4 | text hledání se změnil („Nalezen 1 záznam“), dva testy se opakovaně rozcházejí s chováním editoru; čtvrtý je `CAL-S3` výše |
| `--fluent-tabs` 0/1, ImageBatch `--c4` 18/3, XmlFeeds `d42` | dialog nastavení Prismu; místní Windows odmítne rozlišování velikosti písmen, evidováno; kontrola starší verze programu |

Selhání mimo dřívější evidenci jsou doložená diffem a hláškou testu. Podle AGENTS.md se dál nezkoumala a na čistém `main` se neporovnávala.

**Nespuštěno:** `--settings-ui` (sada je dnes prázdná), výkonnostní testy a online test map v `--archivist`, `--mastermind-clipboard`, sady nad velkými daty, měření výkonu a sady nad vydaným sestavením.

**Kandidát:** `artifacts/candidates/memoir/app/RadimHub.Shell.exe`, sestavený z `3317698`, data ve vedlejší složce `data`. Spustil se a zavřel bez chyby, ostrý profil i `memoir.json` kandidáta zůstaly beze změny. Git ho nepřenáší, na jiném počítači je potřeba nové sestavení.

**Neověřeno:** skutečná myš a touchpad, skutečný monitor se 125 nebo 150 %, a ruční body z P6: opakovaný nákupní seznam, urovnání dvaceti poznámek, psaní při 75 a 150 %.

**Verze:** 0.3.0, jde o nové funkce bez změny formátu dat.

**Před vydáním** znovu prošla sada `--memoir` s verzí 0.3.0, 62 z 62, a test přibalených changelogů.

**Sestavení k vydání:** `artifacts/current` nahrazeno 27. 12. 2026 sestavením z `main` (36b9558), soubory jsou podle SHA-256 shodné s publikovaným výstupem. Izolované sestavení stejného kódu se spustilo nad prázdnými daty, Memoir se otevřel a stavový řádek ukazuje `Memoir · v0.3.0`; ostrý profil zůstal beze změny. Samotné `artifacts/current` agent nespouštěl, protože používá ostrý profil.

**Další krok:** žádný povinný. Na jiném počítači je potřeba nové sestavení.
