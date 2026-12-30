# Heritage 1.7.0: import a úprava vícestránkových dokumentů

**Stav: vydáno 30. 12. 2026 jako Heritage 1.7.0**, viz [Vydání 1.7.0](#vydání-170-30-12-2026). Do `main` sloučeno 30. 12. 2026 (ede8bfa, PR 14). Sloučení i vydání schválil Radim 30. 12. 2026. Rozsah, testy a akceptaci schválil Radim 29. 12. 2026. Schválení zahrnuje výjimku, že Heritage 1.7.0 programuje cloudové vlákno na této větvi a agent na PC Heritage mezitím nemění. Původní zadání: Radim, 29. 12. 2026, vychází z `main` 661fbd2 (Heritage 1.6.0). Skutečný stav je v části [Stav předání](#stav-předání).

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

- [x] Leporelo z 12 skenů vznikne jedním přetažením jako jeden záznam se 6 panely ve správném pořadí.
- [x] Leporelo jen s líci nemá v pásu, prohlížeči ani počtech žádné prázdné ruby.
- [x] Deset pohlednic jde založit přetažením a jedním potvrzením.
- [ ] V nové knize je bez nápovědy jasné, kam strany přetáhnout.
- [x] Strany jdou přidat, přesunout, nahradit a odebrat bez dalšího okna, Zrušit vše vrátí.
- [x] Nikde u vícestránkového dokumentu není „Hlavní dokument: Pohlednice“.
- [x] Dosavadní záznamy a zálohy zůstaly beze změny.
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

**Kontrola na Windows, 30. 12. 2026.** Windows 11, sestavení Release bez varování. Kandidát v `artifacts/candidates/heritage` běžel nad kopií katalogu a snímků, ostrý profil ani ostré snímky se nezměnily.

- Datové testy Heritage: 235 prošlo, žádný neselhal. Oprava se pak datové části netýkala.
- UI testy na konečném kódu: HER-170 (7), HER-14 (1), HER-160 včetně verze 1.5.0 (5), HER-12-REVIEW-FIX editor (1), HER-12-C (3), HER-13-01 (1), HER-DETAIL (3), AR-06B GPS (1) prošly celé. AR-05A-03 má 4 z 5 a AR-05B 8 z 9.
- Šest případů selhává se stejnou chybou i na `main`, větev je nezpůsobila: AR-04B (oříznutí při 956 × 721), AR-05A-03 neuložené změny (Shell čeká na potvrzení ukončení), AR-05A-06 celá cesta, AR-05B hromadné změny (pořadí po restartu), AR-06A galerie a AR-06A pruh snímků v detailu. AR-04B, AR-05A-06 a AR-06A se po opravách znovu nespouštěly.
- Skutečnou myší v kandidátovi: přetažení 1, 10 a 12 obrázků z Průzkumníka, různé druhy, zrušení beze stopy, leporelo líc a rub střídavě i jen s líci, spojení části obrázků do brožury s obálkou, kniha bez skenů a pozdější doplnění stran, přesun myší a Ctrl + šipkami, Nahradit, Odpojit, Odebrat, Vrátit strany, Zrušit, Uložit, změna pohlednice na leporelo a zpět. U staršího dopisu a starší (zkušební) knihy se po uložení změnil jen název a čas úpravy.
- Vzhled: editor a okna při 2322 × 1276 a 1280 × 800, světlý i tmavý; tmavý i při skutečných 150 % DPI a ve vysokém kontrastu.

**Opraveno při kontrole:**

- Okno po přetažení blokovalo Průzkumníka a nedostalo klávesnici. Otevírá se až po dokončení přetažení, stejně i dotazy v editoru.
- Ve vysokém kontrastu nebylo vidět hlavní tlačítko oken Heritage. Chyba byla i ve verzi 1.6.0.
- Při spojování obrázků tlačítko slibovalo založení záznamu, teď je na něm „Spojit do dokumentu“.
- Při volbě jednoho dokumentu byly popisky nečitelné a výběr „Všem nastavit druh“ měl uříznutý okraj.
- Detail leporela jen s líci vyzýval k doplnění rubu.
- Text u nového záznamu mluvil o líci a rubu i u vícestránkových dokumentů.

**Dodatečně opraveno v cloudu, 30. 12. 2026:** detail leporela počítá panely („6 panelů“) a nese jejich názvy místo „Líc · 5 stran“; patička editoru už nepočítá obrázky, které editor ukazuje; obrázek vynechaný ze spojení nebo z rozděleného dokumentu si nechá dřívější druh. Pod Wine prošly HER-170-A, HER-170-B, HER-170 vzhled, HER-14, HER-DETAIL (3) a AR-05A-03 typy. Na Windows se ověřily při vydání.

**Neověřené:** odečítač obrazovky, plynulost s velkými skeny nových dokumentů (zkušební byly malé), světlý vzhled při 150 % DPI a vysoký kontrast se světlým schématem. Řazení „nejdřív líce, pak ruby“, prohlížeč dokumentu a záloha s obnovou jsou ověřené jen testy, ne myší.

**Další krok:** žádný povinný, viz Vydání 1.7.0.

## Vydání 1.7.0 (30. 12. 2026)

- Vydání schválil Radim 30. 12. 2026. Proti sloučenému kódu mění jen verze, CHANGELOG a dokumenty. Heritage 1.6.0 → 1.7.0, `Archivist.Data` 1.5.0 → 1.6.0.
- Před změnou verzí prošly na Windows HER-170 (7 z 7), HER-14 (1 z 1) a HER-DETAIL (3 ze 3). AR-05A-03 má 4 z 5, neuložené změny selhávají stejně jako v 1.6.0.
- Tři dodatečné opravy jsou ověřené na kopii katalogu: detail leporela píše „6 panelů“, obrázek vynechaný ze spojení si nechal druh Dopis a patička editoru nepočítá zobrazené obrázky.
- S verzí 1.7.0 znovu prošly HER-170 (7 z 7) a `--settings-modernization` s kontrolou changelogů a stránky O aplikaci (9 z 9). Kompletní regrese neběžela, mění se jen Heritage.
- **Sestavení k vydání:** `artifacts/current` nahrazeno 30. 12. 2026 sestavením z `main` (1ac375e), všech 566 souborů je podle SHA-256 shodných s publikovaným výstupem. Izolované sestavení stejného kódu se spustilo nad prázdnými daty a Heritage hlásí verzi 1.7.0. Samotné `artifacts/current` agent nespouštěl, protože používá ostrý profil.
- **Úklid:** kandidát i kopie katalogu a médií jsou smazané. Zůstává `artifacts/her160/heritage-1.5.0`, kterou potřebuje HER-160-B. Na jiném počítači je potřeba nové sestavení.
- **Drobnost do backlogu:** v užším okně (asi 1500 bodů) se u leporela s 12 snímky text za náhledy v detailu zkrátí na „6 pa…“. Zkracování textu je stejné už v 1.6.0.
- **Nepotvrzené body akceptace:** srozumitelnost nové knihy a vzhled na skutečných snímcích Radim výslovně nepotvrdil, zůstávají proto neodškrtnuté.
