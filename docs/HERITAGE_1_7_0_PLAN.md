# Heritage 1.7.0: import a úprava vícestránkových dokumentů

**Stav: naprogramováno na větvi `claude/project-thread-tvjtkf`, čeká na kontrolu na Windows.** Rozsah, testy a akceptaci schválil Radim 29. 12. 2026. Schválení zahrnuje výjimku, že Heritage 1.7.0 programuje cloudové vlákno na této větvi a agent na PC Heritage mezitím nemění. Sloučení a vydání schváleno není. Původní zadání: Radim, 29. 12. 2026, vychází z `main` 661fbd2 (Heritage 1.6.0). Skutečný stav je v části [Stav předání](#stav-předání).

## Záměr

Radim přetáhne do Heritage skeny a hned řekne, co jsou zač. Knihu, brožuru nebo leporelo založí celé najednou, zkontroluje pořadí stran a potom vyplní údaje v editoru, kde strany vidí a upravuje bez dalšího okna. Obvyklý objem jsou jednotky až desítky skenů na dokument.

## Co je dnes špatně

- Přetažení do katalogu založí z každého obrázku pohlednici. Na nic se nezeptá.
- Změna typu na leporelo nebo knihu změní jen typ. Uvnitř zůstane pohlednice se dvěma stranami, u leporela se počítají jako dva panely. Proto editor píše „Hlavní dokument: Pohlednice · 2 strany“.
- Obrázek, ze kterého záznam vznikl, nepatří k žádné ze stran, proto okno Strany a panely píše „Bez skenu“. Když se potom u vícestránkového typu přidá první sken strany, přepíše odkaz na původní líc. Soubor na disku zůstane, záznam na něj ale přestane odkazovat. Zjištěno čtením kódu, nespuštěno; oprava patří do bloku 1.
- Hromadně přidané snímky se připojí až za prázdné výchozí strany.
- Okno Strany a panely ukládá každou akci hned, editor až tlačítkem Uložit. Okno má devět rovnocenných tlačítek a žádný začátek.
- Obálka a příloha se přidávají v Součástech, strany v jiném okně.

## Makety

| Obrazovka | Snímek |
|---|---|
| 1. Po přetažení obrázků | [png](design/heritage-170/1-co-pridavate.png) |
| 2. Nový vícestránkový dokument | [png](design/heritage-170/2-novy-vicestrankovy.png) |
| 3. Editor leporela | [png](design/heritage-170/3-editor-leporelo.png) |
| 4. Kniha bez skenů, výběr druhu | [png](design/heritage-170/4-prazdna-kniha.png) |

Makety určují rozložení a texty. Obrázky a údaje jsou vymyšlené. Štítky, stav exempláře, země a Hledám v maketách chybí, v editoru ale zůstávají.

## Nutný rozsah

### A. Dotaz po přetažení

1. Přetažení do katalogu i nabídka pro založení z obrázků otevřou okno **Co přidáváte?** s náhledy.
2. **Samostatné dokumenty:** u každého obrázku se vybere druh, jedním krokem jde nastavit všem. Výchozí je pohlednice, takže Enter udělá totéž co dnes.
3. **Jeden vícestránkový dokument:** všechny obrázky jsou jeho strany.
4. **Smíšené přetažení:** vybrané obrázky jdou spojit do vícestránkového dokumentu, ostatní zůstanou samostatné.
5. Dokud uživatel nepotvrdí založení, nic se nekopíruje ani neukládá.

### B. Založení vícestránkového dokumentu

1. Druh: Leporelo, Brožura, Kniha, Jiný.
2. Obrázky se seřadí podle názvu souboru, 2 před 10. Pořadí jde změnit myší i klávesnicí a obrázek vynechat.
3. Leporelo: líc a rub střídavě, nejdřív všechny líce a pak ruby, nebo jen líce. Pořadí rubů jde otočit. Náhled hned ukazuje výsledné panely.
   Volba **Jen líce** je pro leporelo s nepotištěnými ruby (Radim takové má): panel má jen líc, prázdný rub se nikde neukazuje ani nepočítá jako chybějící sken. Rub jde k panelu přidat později.
4. Brožura a kniha: první a poslední obrázek se nabídne jako obálka nebo desky, jde to vypnout.
5. Vznikne jeden záznam přesně s přidanými stranami, bez prázdných. Potom se otevře editor.

### C. Editor

1. **Typ dokumentu** má Pohlednici, Korespondenční lístek, Fotografii, Dopis, Fakturu a Vícestránkový dokument. Po jeho volbě se vedle ukáže **Druh**.
2. **Strany jsou v editoru.** Pod velkým obrázkem je pás všech stran, u leporela po panelech. Na konci pásu je Přidat strany. Okno Strany a panely zanikne a položka v detailu otevře editor.
3. **Bez stran** ukáže editor jedno velké místo pro přetažení všech stran najednou.
4. Akce vybrané strany jsou v jedné nabídce, její popisek, druh strany, stav a poznámka v oddílu Vybraná strana.
5. **Součásti dokumentu** u vícestránkových dokumentů nahradí **Přílohy**: obálka, vložený list, celkový sken a podobně. Jejich snímky jsou na konci pásu. U ostatních typů se Součásti nemění.
6. Všechny změny stran se uloží až tlačítkem Uložit. Zrušit je vezme zpět.
7. **Změna pohlednice na vícestránkový dokument** převede líc a rub na první strany, prázdné vynechá. Zpět na jednoduchý typ to jde, jen když má dokument nejvýš dvě strany. Jinak se změna zastaví s vysvětlením.
8. Dopis a faktura zůstávají jednoduché typy. Když mají víc než dvě strany, ukáže se u nich stejný pás.

## Data

- Kódy typů, stran a panelů ani formát katalogu a zálohy se nemění. „Druh“ je jen jiné zobrazení dnešního typu.
- Už uložené vícestránkové záznamy se otevřením nezmění. Záznam, kterému uvnitř zůstala struktura pohlednice, se srovná až s uložením změny.
- Odebrání strany ani obrázku nemaže soubor na disku.
- Shell a sdílené Controls se nemění. Kdyby to bylo nutné, práce se zastaví a vyžádá si souhlas.

## Užitečné rozšíření, zatím mimo rozsah

- Spojit dva obrázky do jedné pohlednice jako líc a rub už v okně Co přidáváte?

## Mimo rozsah

Rozřezání jednoho skenu na panely nebo strany, otáčení a ořez, rozpoznání textu, import PDF, automatické rozpoznání druhu, změna prohlížeče dokumentu a ostatních stránek Heritage. Nápady zůstávají pro backlog.

## Testy

- Nové: původní líc zůstane po přidání dalších stran první stranou, přetažení 1, 10 a 12 obrázků, smíšené přetažení, tři řazení leporela, zrušení bez nových souborů, chyba uprostřed ukládání, přesun, odebrání a vrácení stran, změna typu tam i zpět, starší záznam beze změny po otevření, záloha a obnova.
- Dosavadní testy editoru, stran, katalogu a zálohy Heritage. Testy zrušeného okna se převedou na editor, neoslabí se.
- Snímky ve světlém i tmavém režimu, 2322 × 1276 a 1280 × 800, 100 a 150 % DPI; jedna kniha se 100 stranami kvůli plynulosti pásu.
- Ručně na Windows na kopii katalogu: přetažení myší z Průzkumníka, řazení v pásu, klávesnice.
- Plná regrese se vynechává, mění se jen jeden modul.

## Akceptace

- [ ] Leporelo z 12 skenů vznikne jedním přetažením jako jeden záznam se 6 panely ve správném pořadí.
- [ ] Leporelo jen s líci nemá v pásu, prohlížeči ani počtech žádné prázdné ruby.
- [ ] Deset pohlednic jde založit přetažením a jedním potvrzením.
- [ ] V nové knize je bez nápovědy jasné, kam strany přetáhnout.
- [ ] Strany jdou přidat, přesunout, nahradit a odebrat bez dalšího okna, Zrušit vše vrátí.
- [ ] Nikde u vícestránkového dokumentu není „Hlavní dokument: Pohlednice“.
- [ ] Dosavadní záznamy a zálohy zůstaly beze změny.
- [ ] Radim potvrdí vzhled na skutečných snímcích nebo v kandidátovi.

## Pořadí

1. Blok 1: editor se stranami a výběr druhu (C).
2. Blok 2: přetažení a založení (A, B).
3. Kontrola na Windows. Sloučení a vydání schvaluje Radim zvlášť.

## Stav předání

**Hotové (bloky 1 a 2, celý nutný rozsah A až C):**

- Po přetažení nebo výběru obrázků se otevře okno „Co přidáváte?“: samostatné dokumenty s druhem u každého obrázku, jeden vícestránkový dokument, nebo spojení označených obrázků. Před potvrzením se nic nekopíruje ani neukládá, všechny záznamy vzniknou jedním uložením.
- Nový vícestránkový dokument: Leporelo, Brožura, Kniha, Jiný; líc a rub střídavě, nejdřív líce a pak ruby, jen líce; obálka a desky; pořadí myší i klávesami.
- Editor: Typ dokumentu a Druh, pruh stran pod velkým obrázkem, karta Vybraná strana, Přílohy, velká plocha u dokumentu bez stran. Vše zapisuje až Uložit. Okno Strany a panely je zrušené.
- První obrázek zůstává první stranou i po změně typu.
- Dopis a faktura s více než dvěma stranami ukazují stejný pruh. Uložený líc a rub jim zůstává. Nedotčené strany se při uložení nemění.
- Prohlížeč leporela bez rubů nenabízí stranu B.

**Skutečné snímky (vymyšlená data):** [okno po přetažení](design/heritage-170/skutecne-1-co-pridavate.png), [nové leporelo](design/heritage-170/skutecne-2-novy-leporelo.png), [editor](design/heritage-170/skutecne-3-editor-leporela.png), [kniha bez stran](design/heritage-170/skutecne-4-prazdna-kniha.png). Čtverečky místo ikon a bílé posuvníky jsou vlastnost zkušebního prostředí.

**Testy v cloudu, 29. 12. 2026.** Data na Linuxu, UI pod Wine v pomocné kopii s upravenými přístupovými kontrolami a přejmenováním souborů, které Wine neumí. Úpravy nejsou v repozitáři.

- Prošlo: 7 datových testů HER-170, všechny testy HER-170 v UI (dotaz, založení, editor, změna typu, dopis, kniha se 100 stranami, vzhled, záloha a obnova). Dotaz, založení, strany v editoru a vzhled prošly i při 150 % DPI. Posun v pruhu 100 stran trvá asi 40 ms, uložení 100 nových stran asi 0,7 s.
- Prošly dotčené starší testy: HER-14, HER-13-01, HER-12-1, HER-12-C (líc a rub v editoru, editor při 100–200 %), HER-160-A, HER-160-B (místa, záloha), HER-DETAIL (hodnoty, návrat), HER-UX-03, HER-UX-RV-01, AR-05A-03 (typy, nový záznam, chyby zápisu), AR-05A-FIX RV-01, RV-02 a RV-04, AR-05B části a strany, AR-06B GPS.
- Selhává stejně i na `main`: HER-12-REVIEW-FIX editor (barva pod Wine), AR-05A-06 cesta od čistého profilu, AR-06A galerie (na konci zůstane otázka na neuložené změny).
- Nelze ověřit zde: HER-160-B se starší verzí 1.5.0 (chybí její knihovna).
- Převedené testy: HER-14 §7, AR-05B části a strany, HER-160-A okna, AR-06A a počet typů v AR-05A. Kontrolují totéž v novém ovládání. U AR-05B a HER-160-A se u dokumentu s pruhem stran kontroluje pruh místo dvojice líc a rub.

**Neověřené:** skutečné přetažení z Průzkumníka, vysoký kontrast, skutečné ikony, starší testy ve Windows, plynulost s velkými skeny a kopie skutečného katalogu.

**Další krok:** kontrola na Windows, pak Radimův souhlas se sloučením a vydáním. Verze, CHANGELOG, INDEX a ROADMAP se zatím nemění.
