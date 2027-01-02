# Changelog – Memoir

## 0.5.2 – 2027-01-02

Opravy chyb, po kterých Memoir přestal ukládat další změny. Formát poznámek (`memoir.json` schéma 4) ani záloh Backup V2 se nemění.

- **Téma s podstránkou v archivu nebo koši:** po odstranění tématu tyto podstránky zůstanou v archivu nebo koši a jdou obnovit jako samostatná témata. Při přesunu do jiného bloku jdou s tématem. Pod jiné téma takové téma vložit nejde a nabídka řekne proč.
- **Dlouhý Markdown:** import souboru se stovkami odstavců pokračuje na Nástěnce dalším sloupcem místo pozice, kterou nešlo uložit, a delší seznamy a odstavce se na ní nepřekrývají. Obsah, který by nešel uložit, se odmítne ještě před vložením.
- **Dlouhé názvy:** kopie a obnovená stránka s názvem u hranice 200 znaků dostane zkrácený název i s dovětkem.

## 0.5.1 – 2027-01-01

Formát poznámek (`memoir.json` schéma 4) ani záloh Backup V2 se nemění.

- **Rychlé poznámky z Domů:** tlačítka `+ Poznámka` a `+ Checklist` přímo v záhlaví připnutých poznámek na obrazovce Domů (při prázdném Memoiru založí blok *Rychlé poznámky* a stránku *Domů* a ihned přenesou kurzor do nové karty).
- **Propojení s Příkazovou paletou Shellu:** přidána metoda `OpenPageById` pro přímé otevření nalezené stránky a opravena barva textu nově založené prázdné poznámky v tmavém motivu.

## 0.5.0 – 2027-01-01

**Před aktualizací udělejte zálohu.** Po první uložené změně už soubor poznámek neotevře Memoir 0.4.0; starší verze ho odmítne a nepřepíše. **Automatické zálohy, které zahrnují Memoir, se po aktualizaci zastaví**, dokud jednou nestisknete Uložit nastavení v Nastavení › Zálohování › Automatické zálohy.

- **Organizace a hledání:** barevné dokumentové štítky, oblíbené stránky (`★`), nedávno otevřené stránky, rychlá lišta v levém panelu (`★`, `#`, `◷`, `Archiv/Koš`) a historie navigace (`←`/`→`, `Alt+←`/`Alt+→`). Hledání (`Ctrl+K`) prohledává názvy, texty, checklisty, tabulky, popisky médií, rámečky i štítky, s volbou zahrnout archiv a koš.
- **Interní a zpětné odkazy:** stabilní odkazy na stránky i jednotlivé bloky podle ID (odolné vůči přejmenování a přesunu), červené označení rozbitého cíle s bezpečnou nabídkou náhrady a odvozené zpětné odkazy (`↩ N`) s proklikem do kontextu.
- **Šablony a duplikace:** 8 továrních šablon (Projektové poznámky, Schůzka, Návod, Studijní poznámka, Výzkum, Checklist, Brainstorm, Denní zápis), vlastní šablony ze stránky a duplikace stránky s novými ID a přemapováním vnitřních odkazů.
- **Historie verzí, archiv a koš:** lokální verze stránky (až 10 na stránku, ruční i automatické) s náhledem a nedestruktivní obnovou; vratný Archiv a Koš s řešením kolizí při obnově, trvalým smazáním jen z koše po potvrzení a ochranou sdílených médií i připnutých poznámek na Domů.
- **Markdown a PDF:** bezpečný import a export Markdownu s náhledem a varováními (odmítá surové HTML/skripty, místní obrázky a `javascript:` odkazy) a vektorový export do PDF (vícestránková A4 v režimu Stránka, fit-to-page na Nástěnce včetně obrázků, tabulek, checklistů a rámečků).
- **Zálohy:** schéma `memoir.json` 4 a payload Backup V2 4 včetně štítků, šablon, verzí a archivu/koše; zálohy z verzí 0.1 až 0.4 jdou dál obnovit.

## 0.4.0 – 2026-12-31

**Před aktualizací udělejte zálohu.** Po první uložené změně už soubor poznámek neotevře Memoir 0.3.0; starší verze ho odmítne a nepřepíše. **Automatické zálohy, které zahrnují Memoir, se po aktualizaci zastaví**, dokud v Nastavení › Zálohování › Automatické zálohy nezaškrtnete novou součást „Memoir – obrázky a soubory“ a jednou nestisknete Uložit nastavení.

- **Obrázky:** vložení přes Ctrl+V, přetažení z Průzkumníku, `/` i +, tři velikosti na stránce, popisek, zvětšení dvojklikem, otevření ve Windows a uložení kopie. Obrázky nad 2560 bodů a ostatní formáty se automaticky převedou.
- **Soubory:** přetažené soubory do 50 MB se ukládají jako kopie v databázi SQLite (`Modules/Memoir/managed/media/media.db`, každý obsah podle SHA-256 jen jednou). Otevření probíhá nad dočasnou kopií jen pro čtení; programy a skripty se nespouští, jdou jen uložit.
- **Odkazy:** webové adresy i místní a síťové cesty s jasným označením „jen odkaz, není v záloze“; odkaz na program otevře jeho složku.
- **Tabulky:** ovládání klávesnicí jako v Excelu (Tab, Enter, F2, Esc, výběr oblasti), vkládání i kopírování do Excelu, řádky a sloupce v liště, šířka tažením, záhlaví a zarovnání sloupců (až 200 × 20 buněk).
- **Rámečky:** pět druhů (Informace, Tip, Pozor, Citace, Rozhodnutí) rozlišitelných i bez barvy, s vlastním nadpisem a formátováním textu.
- **Domů, hledání a zálohy:** všechny nové druhy fungují na Stránce, Nástěnce i Domů; zálohy mají novou součást „Memoir – obrázky a soubory“ (schéma a payload 3, zálohy z 0.1 až 0.3 jdou dál obnovit). Opravuje také blokování ukládání při vložení textu nad limit v checklistu.

## 0.3.0 – 2026-12-27

Formát poznámek ani záloh se nemění, automatické zálohy běží dál.

- **Levý panel:** nový blok, stránka i podstránka se přidávají tlačítkem + přímo u svého místa ve stromu. Prázdný Memoir a blok bez stránek nabídnou, čím začít.
- **Checklist:** Hotové dolů v nabídce checklistu přesune hotové položky pod nehotové a jejich pořadí si pamatuje. Začít znovu odškrtne všechny položky a jde vrátit jedním Zpět. Obojí funguje v Memoiru i na Domů.
- **Výběr více poznámek na nástěnce:** tažením po ploše, Ctrl+kliknutím na horní pruh poznámky nebo Ctrl+A. Vybrané poznámky jde společně posunout, zarovnat, rovnoměrně rozmístit, přesunout na jinou stránku nebo odstranit, vždy jedním krokem Zpět.
- **Zoom nástěnky:** 50 až 150 % v liště vpravo dole, přes Ctrl+plus, Ctrl+minus a Ctrl+kolečko, a tlačítko Zobrazit vše. Každá stránka si zoom pamatuje.
- Posun poznámky už nemění její velikost.
- Hotové dolů a zoom jsou jen způsob zobrazení a nejsou součástí zálohy.

## 0.2.1 – 2026-12-26

Opravy, formát poznámek ani záloh se nemění.

- **Checklist:** Enter uprostřed položky vrátí jedno Zpět celé a další psaní už text neztratí. Při 500 položkách Enter nic nesmaže. Enter na začátku položky už nezruší její odškrtnutí.
- **Připnuté poznámky na Domů:** Ctrl+Z, Ctrl+Y a Ctrl+Shift+Z fungují stejně jako v Memoiru a navazují na sebe, u textu, nadpisu i checklistu. Zpět na Domů nikdy nezmění jinou poznámku.
- **Vkládání:** do textu poznámky se vždy vloží jen prostý text, i přes Ctrl+Shift+V a Ctrl+Shift+Insert.
- **Nadpis:** změna samotného nadpisu nepřepíše text ani formátování poznámky.
- **Nástěnka:** nová poznámka na samém okraji nástěnky už nezablokuje ukládání.
- Poznámka s poškozeným formátováním už nebrání otevření Memoiru a Domů, ukáže se jako prostý text.

## 0.2.0 – 2026-12-26

**Před aktualizací udělejte zálohu.** Po první uložené změně už soubor poznámek neotevře Memoir 0.1.1; starší verze ho odmítne a nepřepíše. **Automatické zálohy, které zahrnují Memoir, se po aktualizaci zastaví**, dokud jednou nestisknete Uložit nastavení v Nastavení › Zálohování › Automatické zálohy.

- Nové pracovní prostředí: strom s bloky, tématy a podstránkami, hledání přes Ctrl+K a soustředěný režim (F11).
- Každá stránka se zobrazí jako Stránka ke čtení a psaní, nebo jako Nástěnka s volným rozmístěním a volitelnou mřížkou. Přepnutí nic neposune.
- Checklisty se zaškrtáváním, řazením a počítadlem, stejné v Memoiru i na Domů.
- Formátování u označeného textu: nadpisy, velikost, barva, zvýraznění, seznamy a zarovnání. Barvy se přizpůsobí světlému i tmavému motivu.
- Vkládání znakem `/` na prázdném řádku, přesun a kopie poznámek mezi stránkami.
- Zpět a Znovu pro všechny změny na stránce; historie vydrží do ukončení aplikace.
- Zálohy vytvořené ve 0.1.1 jdou obnovit nahrazením i sloučením.

## 0.1.1 – 2026-12-16

- Nový vektorový artwork Memoiru (SET-R17); funkce beze změny.

## 0.1.0 – 2026-12-14

První vydání (RH-079, MEM-01 až MEM-03).

- Nový modul Memoir v kategorii Organizace a plánování: poznámkové bloky, stránky, textové bloky a barevné lístky.
- Lokální úložiště `Modules/Memoir/memoir.json` (schéma 1) s bezpečným zápisem; poškozený nebo novější soubor se nepřepíše.
- Formátování (tučné, kurzíva, podtržení, odrážky), hledání v názvech a textu, automatické ukládání.
- Připnutí poznámek a lístků na Domů (`pinned`) a volitelná nástěnka „Připnuté poznámky“ s přímou editací; jeden sdílený stav a ukládání pro Memoir i Domů.
- Zálohování a obnova v Backup V2 (výběr, zachycení, náhled, nahrazení nebo sloučení po blocích, spravované zálohy).
