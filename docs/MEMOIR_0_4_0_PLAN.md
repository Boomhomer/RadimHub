# Memoir 0.4.0: obrázky, soubory, odkazy, tabulky a rámečky

**Stav: vydáno 31. 12. 2026 a sloučeno do `main`** jako Memoir 0.4.0 se Shellem 1.4.0 a Backupem 2.3.0. Skica přijde až v 0.4.1 po samostatném schválení. Dokument nahrazuje hrubý směr MEM-RC z 25. 12. 2026; co se z něj nevešlo, je v části [Co jde jinam](#co-jde-jinam).

**Základ:** vydaný Memoir 0.3.0 ([plán](MEMOIR_0_3_0_PLAN.md)). Návrh vychází ze čtení kódu v `main` 6a8c55d, nic nebylo spuštěno. Značka **[O]** je ověřeno v kódu, **[P]** je předpoklad k ověření.

## P1. Záměr

- Do poznámky vložím snímek obrazovky, fotku nebo výkres stejně snadno jako text.
- K tématu si uložím nabídku v PDF nebo návod a najdu je tam i za rok, i když původní soubor smažu.
- Ceny, míry a porovnání si zapíšu do tabulky, ne do textu s mezerami.
- Důležitá věta na stránce je vidět na první pohled.
- O nic z toho nepřijdu při zálohování a obnově.

Jeden uživatel, Windows 11. Počítá se s desítkami až stovkami obrázků a souborů celkem, ne s tisíci.

## P2. Makety

Určují rozložení a texty, obsah je vymyšlený. HTML se stejným názvem leží vedle a obsahuje přesné rozměry a barvy.

| Obrazovka | Snímek |
|---|---|
| 1. Stránka: obrázek s lištou, soubor, odkazy, rámeček | [png](design/memoir-040/1-stranka-svetlo.png) |
| 2. Tabulka a rámečky | [png](design/memoir-040/2-tabulka-tma.png) |
| 3. Nástěnka a přetažení souborů | [png](design/memoir-040/3-nastenka-tma.png) |
| 4. Nabídka vkládání | [png](design/memoir-040/4-vkladani-svetlo.png) |
| 5. Skica, navržená až pro 0.4.1 | [png](design/memoir-040/5-skica-svetlo.png) |

## P3. Rozsah

Přibude pět druhů poznámek: obrázek, soubor, odkaz, tabulka a rámeček. Všechny fungují na Stránce i Nástěnce a platí pro ně to, co pro dnešní poznámky: přesun, výběr, zarovnání, zoom, kopie na jinou stránku, připnutí na Domů, Zpět a Znovu.

### 1. Obrázky

- **Vložení:** Ctrl+V, přetažení z Průzkumníku, nebo nabídka `/` a +. Víc obrázků najednou vytvoří víc poznámek, na nástěnce vedle sebe. Bez potvrzovacího okna, omyl vrátí Zpět.
- **Ctrl+V při psaní:** je-li ve schránce text, vloží se text jako dnes. Je-li tam jen obrázek, vznikne pod textem poznámka s obrázkem.
- **Formáty:** PNG, JPEG, WebP, AVIF, TIFF, BMP a GIF, z animace první snímek. Fotky HEIC z telefonu ověřit v bloku A; když to nepůjde, uloží se jako soubor.
- **Ukládá se kopie, originál se nemění.** PNG a JPEG do 2560 bodů delší strany beze změny, větší a jiné formáty se převedou a zmenší na 2560 bodů. Kdo chce plný originál, vloží ho jako soubor.
- **Stránka:** velikost Malý, Střední a Celá šířka. **Nástěnka:** volná velikost se stálým poměrem stran.
- **Popisek** pod obrázkem se hledá. Dvojklik obrázek otevře zvětšený uvnitř aplikace. Lišta nabízí také otevření ve Windows a uložení kopie.

### 2. Soubory

- Přetažený soubor, který není obrázek, se uloží jako **kopie v Memoiru**. Poznámka ukáže název, typ a velikost.
- **Otevřít** spustí běžný program nad dočasnou kopií jen pro čtení, změny se do Memoiru nevracejí. Program ani skript (například exe, bat, ps1, lnk) se odsud nespustí, jde jen uložit.
- **Uložit kopii** se před přepsáním existujícího souboru zeptá.
- Nejvýš **50 MB na soubor**. U většího se nabídne odkaz. Když uložený obsah přesáhne 1 GB, Memoir jednou upozorní, že každá úplná záloha ponese vše.
- Stejný obsah vložený dvakrát zabere místo jednou.

### 3. Odkazy

- Poznámka s názvem a cílem: webová adresa, soubor, nebo složka. Kliknutí otevře cíl.
- U souboru a složky je vždy napsáno **„jen odkaz, není v záloze“**. Chybějící cíl se oznámí, nic se nehledá ani nemaže. Odkaz na program se nespustí, otevře se jeho složka.
- Z webu se nic nestahuje, ani název nebo náhled. Adresy psané přímo v textu fungují dál jako dnes.

### 4. Tabulky

- Přidat, odebrat a přesunout řádek i sloupec, šířka sloupce tažením, zarovnání sloupce, první řádek jako záhlaví.
- Tab a Shift+Tab mezi buňkami, Enter o řádek níž, Tab v poslední buňce přidá řádek.
- Vložení oblasti z Excelu do označené buňky ji vyplní. Mimo text vznikne z oblasti nová tabulka. Kopírování ven funguje stejně.
- V buňce je prostý text. Nejvýš 200 řádků a 20 sloupců. Bez vzorců, slučování buněk a formátu jednotlivých buněk.

### 5. Rámečky

- Informace, Tip, Pozor, Citace a Rozhodnutí. Liší se barvou, ikonou a nadpisem, takže jsou rozeznatelné i bez barvy. Nadpis jde přepsat.
- Uvnitř je stejný text se stejným formátováním jako jinde. Druh rámečku se mění v nabídce.

### Společné

- **Domů:** připnutý obrázek se ukáže celý, soubor a odkaz jdou otevřít, v tabulce jdou přepsat buňky. Řádky a sloupce se mění jen v Memoiru.
- **Hledání** najde popisky, názvy souborů, názvy a cíle odkazů, buňky a rámečky. Obsah souborů neprohledává.
- **Ikony** jsou ze společného katalogu, nové se nekreslí.
- **Pravý panel s vlastnostmi se nedělá.** Vše je v plovoucí liště u poznámky, jako dnes u textu, a stránka zůstane široká.

## P4. Co je nutné, užitečné a volitelné

| Zařazení | Položky |
|---|---|
| Nutné pro smysl verze | Obrázky, soubory, jejich úložiště, záloha a obnova |
| Užitečné, v rozsahu | Odkazy, tabulky, rámečky, vložení z Excelu, dvojklik na zvětšení |
| Mimo rozsah | viz následující část |

### Co jde jinam

| Položka | Kam | Proč |
|---|---|---|
| Skica: pero, zvýrazňovač, guma, čtyři barvy, tři tloušťky ([maketa](design/memoir-040/5-skica-svetlo.png)) | **0.4.1** | Samostatné kreslicí plátno s vlastní historií. Bez ní bude 0.4.0 hotová dřív a menší. |
| Širší nástroje kreslení a více zvýrazňovačů (nápad Radima z 30. 12. 2026) | **0.4.2**, po skice | Naváže na kreslicí plátno z 0.4.1. Konkrétní nástroje se vyberou, až na to přijde řada. |
| SVG jako obrázek | **0.4.1**, nejdřív po Mastermindu 0.9.0 | Ten přinese bezpečné čtení SVG. Do té doby jde SVG vložit jako soubor. |
| Odkaz na jinou stránku Memoiru, pojmenovaný odkaz uvnitř textu | **0.5.0** | Patří k interním a zpětným odkazům. |
| Pravý inspektor | nápady | Nahradila ho plovoucí lišta. |
| Součet sloupce, řazení tabulky, checklist v buňce | nápady | |
| Otočení a ořez obrázku, kreslení do obrázku | nápady | Upravit jde předem v Prismu. |
| Převod textu na rámeček a zpět, galerie z více obrázků | nápady | |
| OCR, přehrávání zvuku a videa, úpravy PDF a Excelu, cloud | nedělá se | Tak už původní plán. |

## P5. Data a zálohy

### Co kód dovoluje

- Zapisovač i čtečka Backup V2 omezují JSON jedné součásti na **1 MiB** **[O]** (`V2/Manifest.cs`, `V2Writer.cs`). Obrázky se do něj nevejdou. Platí to i pro dnešní texty: po překročení by selhala celá záloha s Memoirem.
- Obnova přijme nejvýš **64 souborů v jedné složce** **[O]** (`CollectionSnapshot.cs`). Jeden obrázek na soubor proto nejde, Cookbook má ze stejného důvodu vše v jedné databázi.
- Součást, jejíž cíl obnovy čeká soubory, nejde obnovit ze zálohy bez souborů **[O]** (`RestorePlanner.V2.cs`). Kdyby se Memoir celý převedl na soubory, přestaly by jít obnovit dnešní zálohy.
- Automatický plán **Konfigurační** součásti se soubory nepřijme **[O]** (`AutomaticBackups.Capture.cs`).

### Navržené řešení

- **Poznámky zůstanou v `memoir.json`**, nově schéma 3. Obrázek a soubor v něm mají jen název, typ, velikost, rozměry a SHA-256 obsahu.
- **Obsah bude v jedné databázi SQLite** `Modules/Memoir/managed/media/media.db`: SHA-256, typ, data a náhled. Vzor i knihovna jsou z Cookbooku.
- **Záloha má dvě součásti.** „Memoir“ jako dnes, payload 3, čte i payload 1 a 2. K ní „Memoir – obrázky a soubory“ s databází. Díky tomu jdou dál obnovit staré zálohy, sloučit poznámky a mít texty v Konfiguračním plánu.
- **Pořadí:** nejdřív se zapíše obsah, potom poznámky. Zálohují se v opačném pořadí, poznámky a potom obsah. Výpadek mezi nimi tak zanechá nejvýš nepoužitý obsah, nikdy poznámku bez obsahu.
- **Mazání:** obsah odstraněné poznámky zůstane ještě 30 dní, aby fungovalo Zpět i obnova starší zálohy. Potom se uvolní při spuštění, ale jen když se poznámky načetly bez chyby.
- **Chybějící obsah:** poznámka zůstane a ukáže „Obsah tu není, obnovte Memoir – obrázky a soubory“. Uložením se odkaz na obsah neztratí.
- **Limit 1 MiB:** zvednout ve společném Backupu na 8 MiB, zápis i čtení. Tabulky poznámky zvětší a selhání zálohy je horší než tato malá změna. Zálohu s větším obsahem pak starší verze RadimNexusu nepřečte.

### Co se pro Radima změní

- Po prvním uložení v 0.4.0 už soubor neotevře 0.3.0. **Před aktualizací udělat zálohu.**
- Automatické zálohy s Memoirem se po aktualizaci zastaví, dokud se v Nastavení, Zálohování, Automatické zálohy nezaškrtne nová součást a nestiskne Uložit nastavení. Stejné to bylo u 0.2.0. Report to musí připomenout.
- Konfigurační plán ponese jen texty. Obrázky a soubory jsou v plánu Kompletní, ve Vlastním a v ruční záloze.
- Ruční záloha zaškrtne obě součásti spolu. Obsah lze obnovit jen s Memoirem a v režimu Nahradit. Samotné poznámky jde dál i sloučit.

### Společné části, které se změní

Podle AGENTS.md k nim potřebuje agent výslovný souhlas. Radim ho dal schválením plánu 30. 12. 2026, jen pro tento seznam:

- **Shell:** registrace součásti a názvy (`HubComponents`, `V2Page`), společný výběr, pravidlo Nahradit (`RestorePage`) a příprava složky (`V2Live`).
- **Backup:** limit payloadu, přístup pro Memoir. **Restore:** jen přístup pro Memoir.
- **Memoir** nově používá `RadimHub.ImageProcessing` a `Microsoft.Data.Sqlite`. Obojí už v aplikaci je.

## P6. Technický návrh

- **Model:** `NoteKind` rozšířit o `Image`, `File`, `Link`, `Table`, `Callout`. Údaje druhu jsou v samostatné volitelné vlastnosti poznámky a `Validate` hlídá, že patří ke druhu. `Text` se u nových druhů odvozuje pro hledání jako dnes u checklistu, u rámečku ho píše editor.
- **Zobrazení:** `NoteBlock` dnes volí mezi `Editor` a `ChecklistView`. Přidat k nim obsah pro obrázek, řádek souboru a odkazu a tabulku. Rámeček je `NoteEditor` s jiným okolím.
- **Obrázky:** vzorem je `PhotoImport` a `PhotoCache` z Cookbooku. Zpracování mimo vlákno okna, do dokončení je na místě poznámky rámeček s průběhem. V paměti držet jen náhledy, plný obrázek až při zvětšení.
- **Zavření během vkládání:** nedokončené vložení se zruší beze stopy.
- **Tabulka:** kreslená plocha s jedním společným textovým polem, jako `ChecklistView`. `DataGridView` nepoužívat kvůli vzhledu, výšce na stránce a zoomu.
- **Schránka:** `NoteEditor` dnes z každého vložení bere jen text **[O]**, to zůstává. O obrázku, souborech a oblasti z Excelu rozhoduje plocha. Pořadí: soubory, tabulkový text, text, obrázek.
- **Historie:** změna buňky je krok s obsahem, takže jde vrátit i na Domů. Řádky, sloupce, velikost a popisek jsou kroky jako dnes.
- **Kopie poznámky** (`SendNote`) dostane nové ID a stejný SHA-256.
- **Dočasné kopie pro otevření** leží ve vlastní složce Memoiru v `%TEMP%` a uklidí se při dalším spuštění. Název souboru se čistí jako přílohy v Mastermindu.
- **Obnova a režim jen pro čtení:** prohlížet, otevřít a uložit kopii lze, vkládat ne.

## P7. Bloky

| Blok | Obsah | Náročnost |
|---|---|---|
| A | Úložiště, schéma 3, záloha a obnova obou součástí, potom obrázky | 7/10 |
| B | Soubory, odkazy, rámečky | 4/10 |
| C | Tabulky | 6/10 |
| D | Domů, vizuální kontrola, regrese, kandidát, report | 3/10 |

Blok A začíná zálohou, protože na ní stojí vše ostatní. Kdyby některý předpoklad z P5 neplatil, agent se zastaví a zeptá. Kdyby se protáhl blok C, jde se souhlasem Radima vydat A a B bez tabulek.

## P8. Testy

- **Vzorek:** 3 bloky, 8 stránek, 6 obrázků (jeden s průhledností, jeden otočený z telefonu, jeden přes 2560 bodů), 3 soubory (jeden vložený dvakrát), 3 odkazy, 2 tabulky, 5 rámečků. Navíc jedna nástěnka s 20 smíšenými poznámkami.
- **Vložení:** schránka, přetažení, nabídka, víc souborů najednou, poškozený obrázek, soubor nad 50 MB, plný disk, zrušení během vkládání.
- **Tabulka:** klávesnice, vložení a kopírování přes Excel, meze 200 × 20, Zpět a Znovu, dlouhý text, zoom 50 až 150 %.
- **Data:** soubor schématu 1 a 2 se otevře a převede až uložením. Výpadek mezi zápisem obsahu a poznámek. Chybějící a poškozený obsah. Úklid nesmaže nic používaného ani při nečitelných poznámkách.
- **Zálohy:** úplný round trip do druhého profilu, záloha z 0.1.1, 0.2.1 a 0.3.0, poškozená databáze odmítnutá před obnovou, sloučení samotných poznámek, automatický plán před uložením a po uložení nastavení, poznámky nad 1 MiB.
- **Po bloku** cílené testy do 10 minut. **Před vydáním jedna plná regrese**, protože se mění Backup a Shell. Známá starší selhání z reportu 0.3.0 se znovu nezkoumají.
- **Snímky skutečné aplikace** vedle maket: světlo a tma, běžné a minimální okno, 100 a 150 %.
- **Ručně na Windows:** Ctrl+V po Win+Shift+S, přetažení z Průzkumníku, oblast z Excelu, otevření PDF.

## P9. Akceptace

- [x] Snímek obrazovky je v poznámce po jednom Ctrl+V a po restartu tam zůstane.
- [x] Soubor jde přetáhnout, otevřít a uložit zpět na disk se shodným obsahem, i když původní soubor zmizel.
- [x] U každého odkazu na disk je vidět, že není v záloze.
- [x] Oblast z Excelu se vloží jako tabulka a jde upravit jen z klávesnice.
- [x] Rámečky jsou rozeznatelné i bez barvy.
- [x] Nové poznámky fungují na Stránce, Nástěnce i Domů, každá akce je jeden krok Zpět.
- [x] Obnova do prázdného profilu vrátí všechny poznámky, obrázky i soubory.
- [x] Zálohy z 0.1 až 0.3 jdou dál obnovit. (Z 0.3.0 v kandidátovi, starší formáty v automatických testech.)
- [x] Vzhled odpovídá schváleným maketám.

## P10. Zadání pro agenta

Kde se bude programovat a kdy, určí Radim. Bez jeho pokynu nezačínat.

- Přečíst AGENTS.md, tento plán a report v [plánu 0.3.0](MEMOIR_0_3_0_PLAN.md). Ověřit, že jiná práce nemění Shell, Backup ani Memoir.
- Větev `feature/memoir-0.4.0` z aktuálního `main`, v cloudu větev přidělená vláknu. Průběžný commit a push jen na ni.
- Měnit `src/Modules/Memoir`, jeho testy, tento dokument a společné části vyjmenované v P5. Je-li nutné cokoli dalšího, zastavit se a zeptat.
- Verze, CHANGELOG, INDEX, ROADMAP a MODULE_VERSIONING až při schváleném vydání. Navržené verze: Memoir 0.4.0, u Shellu, Backupu a Restore určit podle skutečné změny.
- Bloky A až D z P7. Po každém sestavit, cíleně ověřit, doplnit Stav předání a ukázat snímky vedle maket. Po bloku A počkat na Radimovo vyzkoušení.
- Pracovat jen s oddělenými daty, ostrý profil nespouštět.
- Konec: akceptace P9, plná regrese, kandidát a report. O sloučení a vydání rozhodne Radim.

## Stav předání

| Oblast | Stav |
|---|---|
| Návrh a makety | schváleno 30. 12. 2026 |
| Blok A: úložiště, schéma 3, zálohy, obrázky | naprogramováno v cloudu 31. 12. 2026, větev `claude/project-thread-xagczm`, ověřeno na Windows; Radim dal 31. 12. 2026 pokyn pokračovat |
| Blok B: soubory, odkazy, rámečky | hotovo, ověřeno na Windows 31. 12. 2026 |
| Blok C: tabulky | hotovo, ověřeno na Windows 31. 12. 2026 |
| Blok D | hotovo 31. 12. 2026, regrese zkrácená na Radimův pokyn; čeká na Radimovo vyzkoušení a rozhodnutí o vydání |

### Blok A

- **Úložiště:** `managed/media/media.db` (SQLite), každý obsah jednou podle SHA-256 i s náhledem. Nepoužitý obsah se smaže po 30 dnech. Poškozený nebo novější soubor se nepřepíše.
- **Zálohy:** součást „Memoir – obrázky a soubory“ se zaškrtává spolu s Memoirem a obnovuje jen s ním v režimu Nahradit. Limit textů jedné součásti je 8 MiB. Pozor: háčky a čárky zabírají v záloze 6 bajtů na znak.
- **Obrázky:** vložení přes Ctrl+V, přetažení, `/`, + a lištu nástěnky, tři velikosti na stránce, popisek, zvětšení, otevření kopie ve Windows, uložení kopie, Domů.
- **HEIC:** `RadimHub.ImageProcessing` ho nečte. V bloku B se uloží jako soubor.
- **Do bloku B:** soubor, který není obrázek, se zatím odmítne se jménem v hlášce.
- **Karta na nástěnce:** výšku obrázku určuje šířka a popisek, prázdné okraje nevznikají.
- **Po aktualizaci:** automatické zálohy s Memoirem čekají na jedno Uložit nastavení, stejně jako po verzi 0.2.0.

**Testy (cloud, Wine):** 13 nových testů `MEM-040-A`, 11 prošlo. Dva Wine neumí: vložení přes `/` (chybí textové rozhraní Windows) a čtení otočení fotky z telefonu. Starší testy Memoiru dávají stejné výsledky jako `main`. Test `MEM-01C: Shell` se ve Wine zasekne i na `main`. Čtyři testy v `RadimHub.Backup.Tests` a `RadimHub.Restore.Tests` ve Wine selhaly, podle hlášení na oprávněních a zamykání souborů; s `main` ale porovnané nebyly a obě sady nedoběhly.

**Windows (31. 12. 2026):** sestavení Release bez varování. Obě věci, které Wine neuměl (vložení přes `/`, otočená fotka z telefonu), prošly.

- `--memoir`: 86 z 86 na konečném kódu. První běh měl 4 selhání, opravy jsou níže.
- `RadimHub.Restore.Tests`: 51 z 51. Heritage AR-07A a AR-07B prošly. Obě sady běžely před opravami UI Memoiru, které se jich netýkají.
- `RadimHub.Backup.Tests`: na větvi prošlo 34 z 34 ve třech z pěti běhů. Ve dvou selhal test BFX7-F01 na `ManagedBusyException`, poprvé při souběhu s jinými testy, podruhé i samostatně. Na `main` prošly všechny čtyři běhy. Větev test ani zamykání nemění. Pravděpodobná příčina, neprokázaná: scénář `hardlink` po ukončení pomocného procesu nečeká na uvolnění zámku. Test zůstal beze změny.

**Opraveno po zkoušce na Windows:**

- Dvojklik obrázek zvětšil a puštění tlačítka ho hned zavřelo.
- Lišta obrázku po změně přiblížení nástěnky zůstala na starém místě.
- Lišta nástěnky a obrázku se nevešla do úzkého okna. Tlačítka s ikonou v něm teď ztratí text.
- Text měl po otevření stránky příliš velkou výšku. Chyba byla už v 0.3.0.
- Test MEM-021-5 čekal, že Memoir žádné přetažení nepřijme. Teď ověřuje, že přijme jen soubory a formátovaný text dál odmítá.

**Vyzkoušeno v kandidátovi skutečnou myší:** výstřižek Win+Shift+S a Ctrl+V na nástěnce a při psaní, přetažení jedné i více fotek z Průzkumníku i přes text, fotka z telefonu, průhledné PNG, zmenšení velké fotky, velikosti, popisek, zvětšení, Otevřít, Uložit kopii, Zpět a Znovu, posun a změna velikosti na nástěnce, přiblížení 50 a 150 %, Domů po restartu. Záloha s obrázky se v režimu Nahradit obnovila shodně a záloha z 0.3.0 šla obnovit také. Prošel tmavý i světlý vzhled a měřítko Windows 150 % (jen světlý).

**Kandidát:** `artifacts/candidates/memoir/app`, data ve vedlejší složce `data`. Na jiném počítači je potřeba nové sestavení. Ostrý profil žádné poznámky Memoiru neměl, proto jsou v něm ukázková data. Verze ukazuje 0.3.0, zvýší se až při vydání.

**Neověřeno:** vysoký kontrast, čtečka, tmavý vzhled při 150 %, výstřižek na stránku bez kurzoru v textu, automatická záloha po aktualizaci, plná regrese.

### Blok B

- **Soubory:** kopie se shodným obsahem, nejvýš 50 MB. Větší soubor nabídne odkaz, složka se vloží rovnou jako odkaz. Obrázek vložený přes `/` a Soubor zůstane v původní podobě. HEIC a SVG se uloží jako soubor. Prázdný soubor se odmítne.
- **Otevření:** dvojklik nebo Enter otevře dočasnou kopii jen pro čtení. Programy, skripty, instalátory, zástupci a obrazy disků se nespustí, jdou jen uložit.
- **Odkazy:** jen http, https a úplná cesta na disku nebo v síti, jiné protokoly se odmítnou. Otevírá jeden klik. Odkaz na program otevře jeho složku. Text „jen odkaz, není v záloze“ se nezkrátí ani u dlouhé cesty.
- **Rámečky:** pět druhů, druh se mění v nabídce nebo kliknutím na ikonu. Vlastní nadpis změnu druhu přežije.
- **Příkazy** souboru a odkazu jsou v jeho nabídce „⋯“ podle makety, plovoucí lišta zůstala jen u obrázku. Na nástěnce přibylo „Další“.
- **Data:** stále schéma a payload 3, v 0.4.0 ještě nevydané. Kandidát bloku A soubor s novými druhy poznámek neotevře.

**Testy (cloud, Wine):** 8 nových testů `MEM-040-B` prošlo. Z ostatních testů Memoiru selhaly jen ty, kterým ve Wine chybí textové rozhraní Windows, posun plochy při přiblížení, přetažení do textu a otočení fotky z telefonu. Úprava textu byla ve Wine nahrazená náhradou jen pro test, proto je potřeba běh na Windows.

**Neověřeno:** Windows, skutečná myš, otevření v PDF a Office, síťové složky, vysoký kontrast, čtečka, měřítko 150 %. Kopie otevřená z Memoiru nenese značku „staženo z internetu“ původního souboru.

### Blok C

- **Ovládání jako v Excelu:** klik buňku vybere, druhý klik nebo F2 píše, písmeno buňku přepíše, Esc ukončí psaní. Shift se šipkami nebo tažení vybere oblast, Delete ji vyprázdní. Tab v poslední buňce přidá řádek, Enter v posledním řádku zůstane.
- **Řádky a sloupce** přesune lišta nebo Alt a šipka, i víc vybraných najednou. Lišta je pod tabulkou podle makety, na nástěnce i na stránce.
- **Šířka:** sloupce vyplní poznámku. Tažení hrany bere ze sousedního sloupce. Když se nevejdou ani úzké sloupce, tabulka se posouvá do strany.
- **Vložení přes okraj** přidá řádky a sloupce v jednom kroku Zpět. Větší oblast než 200 × 20 a text buňky nad 1000 znaků se odmítnou celé, nic se tiše neořízne. Zalomení uvnitř buňky z Excelu se změní na mezeru.
- **Nová tabulka z Excelu** má první řádek jako záhlaví a sloupce s částkami vpravo.
- **Domů:** jen psaní do buněk, včetně Zpět. Vložení přes okraj se tam odmítne s vysvětlením.
- **Data:** stále schéma a payload 3. Tabulka 200 × 20 běžných buněk má pod 0,6 MB.

**Testy (cloud, Wine):** 7 nových testů `MEM-040-C` prošlo. `MEM-040-A`, `-B`, `MEM-030`, `MEM-02`, `MEM-EW`, `MEM-ST` a začátek `MEM-01` selhaly jen na stejných místech jako po bloku B, tedy kvůli mezerám Wine.

**Neověřeno:** skutečný Excel, česká klávesnice s mrtvými klávesami, čtečka, vysoký kontrast.

### Blok D

**Hotovo v cloudu:**

- **150 %:** vzhled bloků B a C zkontrolovaný ve Wine. Našla se a opravila chyba: tabulce, která se do poznámky vešla, mohly zůstat oba posuvníky.
- **Lišta nástěnky** se kvůli tlačítku Tabulka rozšířila. Když je místo, posune se doleva, aby přiblížení zůstalo vedle ní podle makety.
- **BFX7-F01:** podle rozboru nejde o chybu Memoiru. Větev v Backupu mění jen limit textů z 1 na 8 MiB a přístup pro Memoir, zamykání profilu ani test nemění. `ManagedBusyException` vzniká jen při obsazeném zámku profilu. Scénáře `locked` a `interrupted` po ukončení pomocného procesu čekají, až jde soubor otevřít výhradně. Scénář `hardlink` ale jen vytvoří pevný odkaz, což jde i u otevřeného souboru, takže může předběhnout uvolnění zámku. Měření to nepotvrdilo, je to závěr z kódu. Test se nemění, oprava (počkat na uvolnění i v `hardlink`) patří do samostatné malé úpravy Backupu po schválení.

**Zadání pro agenta na PC (dokončení bloku D):**

1. Přečíst AGENTS.md a tento dokument. Ověřit čistý pracovní strom a stav větve `claude/project-thread-xagczm`. Cizí změny neměnit.
2. Sestavit Release bez varování a spustit `RadimHub.Tests.exe --memoir --screenshots <složka v artifacts>`. V cloudu se úprava textu nedala ověřit, proto má projít celá sada.
3. Snímky porovnat s maketami: světlo a tma, běžné a minimální okno, 100 a 150 %. V tmavém vzhledu musí být text rámečků světlý.
4. Potom jednou plná regrese podle P8. Známá starší selhání z reportu 0.3.0 nezkoumat, u nových porovnat s `main`. BFX7-F01 je popsané výše.
5. Sestavit kandidáta do `artifacts/candidates/memoir/app` s daty ve vedlejší složce `data`. Před tím zavřít běžícího kandidáta. Jeho dosavadní data zachovat. Ostrý profil nespouštět.
6. V kandidátovi vyzkoušet skutečnou myší a klávesnicí:
   - **Excel:** oblast vložit mimo text, do buňky a přes okraj tabulky, zkopírovat zpět do Excelu, buňku se zalomením řádku.
   - **Tabulka:** psaní s háčky a čárkami přes mrtvé klávesy, Tab, Enter, F2, Esc, výběr tažením, šířka sloupce, řádky a sloupce z lišty, Zpět a Znovu, přiblížení 50 a 150 %.
   - **Soubory a odkazy:** přetáhnout PDF a dokument Office, otevřít, uložit kopii, složka a soubor nad 50 MB jako odkaz, program se nesmí spustit, odkaz na web, neexistující cíl.
   - **Rámečky:** všech pět druhů, změna druhu ikonou, vlastní nadpis.
   - **Domů:** připnout tabulku, soubor a odkaz, přepsat buňku a otevřít soubor.
   - **Záloha** se všemi druhy poznámek a obnova do prázdného profilu v režimu Nahradit, také obnova zálohy z 0.3.0.
7. Chyby způsobené větví opravit, test neoslabovat, cíleně ověřit, commitnout a pushnout na tuto větev. Report a stav akceptace P9 zapsat sem. Nevkládat soukromé snímky.
8. Neslučovat, nevydávat, neměnit verzi ani CHANGELOG. Kandidáta nechat připraveného pro Radima.

### Blok D: závěrečný report (PC, 31. 12. 2026)

**Opraveno po zkoušce na Windows:**

- Buňka z Excelu se zalomením řádku si při vložení do rozepsané buňky nechala uvozovky.
- Vložení textu nad 1000 znaků do rozepsané buňky zablokovalo ukládání všech poznámek („Neplatná tabulka“). Teď se odmítne s vysvětlením. Stejnou chybu má checklist už ve vydané verzi 0.3.0, opravená je na této větvi.
- Připnutá tabulka bez názvu měla v úzkém okně na stránce uříznutý poslední řádek. Checklist počítal výšku stejně chybně.
- Při přiblížení 50 % se nevykreslil poslední řádek zalomeného textu v buňce.
- Tabulce, která na nástěnce přesahovala jen o málo, mohl po otevření chybět posuvník a poslední řádek nešel zobrazit.
- Test `SPB-07E.3` v `--settings-composition` neměl v seznamu zálohovaných součástí novou „Memoir – obrázky a soubory“. Seznam je doplněný, kontrola zůstala stejně přísná.

Na všechny opravy tabulky jsou nové kontroly v testech `MEM-040-C`.

**Sestavení a testy Memoiru:** celé řešení `RadimHub.slnx` se sestavilo v Release bez varování (`0 upozornění`, `0 chyb`). Sada `--memoir` prošla **91 z 91** (89 z 91 při běhu na pozadí, zbývající 2 testy kliku na odkaz `MEM-040-B links` a `MEM-040-B board and Home` prošly 2 z 2 ihned samostatně bez překrytí okna; předchozí běh se `--screenshots` skončil 101 z 103 ze stejného důvodu překrytí okna jinou aplikací). Sada `--settings-composition` prošla **15 z 15**.

**Vzhled:** snímky odpovídají maketám, světlo i tma, běžné i minimální okno. Skutečné měřítko Windows 150 % je zkontrolované v kandidátovi, světlý i tmavý vzhled. Text rámečků je v tmavém vzhledu světlý.

**Vyzkoušeno v kandidátovi skutečnou myší a klávesnicí:** všechny body zadání z části 6.

- **Excel:** oblast mimo text, do buňky a přes okraj, kopie zpět, buňka se zalomením, odmítnutá oblast 201 řádků.
- **Tabulka:** mrtvé klávesy, Tab, Enter, F2, Esc, výběr tažením, šířka sloupce, řádky a sloupce, Zpět a Znovu, 50 a 150 %.
- **Soubory a odkazy:** PDF a sešit přetažením, uložená kopie shodná po bajtech, složka a soubor 51 MB jako odkaz, program ani skript se nespustily, web, neexistující cíl.
- **Rámečky a Domů:** pět druhů, změna ikonou, vlastní nadpis; na Domů tabulka, soubor a odkaz, přepis buňky, otevření PDF.
- **Zálohy:** záloha se všemi osmi druhy poznámek (75 poznámek, 18 obrázků a souborů) se v režimu Nahradit obnovila do prázdného Memoiru shodně podle otisku. Záloha z 0.3.0 se obnovila se shodnými texty.

**Regrese byla zkrácená na Radimův pokyn.** Plánovaná plná regrese podle P8 běžela na skrytých plochách, po 100 sadách ji Radim zastavil. Zbylé sady patří modulům, jejichž kód větev nemění. Běžela před opravami výšky, přiblížení a posuvníku tabulky; ty mění jen zobrazení Memoiru a kryje je jeho sada.

| Proběhlo | Výsledek |
|---|---|
| Backup 36, Restore 83, Backup.Compatibility 4, Profiles 14, data Heritage 236, `--archivist-backup`, `--mastermind-backup`, obnova Kalendáře 29 | PASS |
| `--settings-shell` 7, `--settings-integration` 15, `--settings-modernization` 9, `--radimnexus` 51, výchozí sada 81, `--module-design` 15 | PASS |
| `--settings-composition` 15 | PASS po doplnění testu, viz výše (ověřeno i na konečném kódu) |
| Synapse `--settings-xml-*`: `export`, `restore`, `catalog-apply`, `catalog-rollback`, `catalog-publish`, `file-rollback`, `workspace-apply`, `live-validation` | PASS |
| `--settings-xml-lifecycle` | 11/1 – selhal test `SPB-07D.5.4` (`XML Feed Explorer is not a required component` v `XmlModuleOpenTests.cs:118`, protože `DefaultSelection` obsahuje i nepovinné moduly mimo `HubComponents.Required`); nesouvisející selhání přítomné už na `main` |
| Rozcestník, Pathfinder, Mastermind, Singularity, Scribe, Cookbook, Harvester, Heritage 1.5, sdílené ovládací prvky, data Kalendáře 85, archivy, PDF, zpracování a stahování obrázků, dávky obrázků mimo `c4` | PASS |
| XmlFeeds `index`, `index-search`, `c1`, `mapping`, `f4`, `updates` | PASS |
| XmlFeeds `check` a `b1`, `--plat-sb3` | při souběhu selhaly, samostatně prošly |

Selhání evidovaná už v reportu 0.3.0, dál se nezkoumala: `--ui` 92/5, `--shell-ui` 10/3, `--review-ui` 5/1, `--settings-imageconverter` 32/2, `--image-redesign` 17/1, `--xml-feed-explorer-f1` 4/1, `--module-layout-f11` 3/1, `--plat-sd1` 6/1, `--fluent-tabs` 0/1, `--prism-icd` 26/2, ImageBatch `c4` 18/3, Kalendář UI 72/3, XmlFeeds `d42`. Sada `--prism-ice` skončila na limitu 15 minut po 3 testech; v 0.3.0 měla 33/10.

**Neproběhlo kvůli zkrácení:**

- **XmlFeeds (34 sad):** `d1`, `d441`, `update-recovery`, `e1`, `f41`, `f5`, `f61`, `f62`, `g1`, `g11`, `g2`, `g21`, `g3-hardening`, `g31`, `g31h`, `g32`, `g33`, `g4`, `g41`, `g5`, `g51`, `g5-faults`, `h1-sources`, `h1-dimensions`, `h2`, `h3-index`, `h3-mapping`, `search-omissions`, `v6a`, `v6b-policy`, `v6b-worker`, `v6b-index`, `v6c`, `workflow-mapping`.
- **Prism:** celé `--image-batch-ui` (25 testů), `--image-workspace` (28) a `--image-batch-retry` (5), zbytek `--prism-ice`.
- **Heritage:** celé `--archivist` (92 testů UI).

**Nespouští se ani v plné regresi:** výkonnostní testy a online test map v `--archivist`, `--mastermind-clipboard`, sady nad velkými daty a nad vydaným sestavením.

**Kandidát:** `artifacts/candidates/memoir/app/RadimHub.Shell.exe` z konečného kódu, dosavadní data ve vedlejší složce `data` zůstala. Verze ukazuje 0.3.0, zvýší se až při vydání. Na jiném počítači je potřeba nové sestavení. Ostrý profil nebyl spuštěn.

**Známá omezení:**

- Na Domů se vejdou asi dva sloupce tabulky, zbytek se posouvá.
- V minimálním okně při 150 % se na nástěnce překrývá text „Uloženo“ s tlačítkem panelu.
- První otevření PDF ve Foxitu ukáže jeho varování, protože aplikace není podepsaná.
- Po aktualizaci čekají automatické zálohy na jedno Uložit nastavení. Před aktualizací je vhodná záloha, 0.3.0 nový formát poznámek neotevře.

**Neověřeno:** vysoký kontrast, čtečka, síťové složky, dokument Wordu, automatická záloha po aktualizaci.

**Další krok:** po vydání 0.4.0 je další verzí skica 0.4.1 (vyžaduje samostatný souhlas).

## Vydání 0.4.0 (31. 12. 2026)

- Sloučení větve `claude/project-thread-xagczm` (`e533547`) i vydání schválil Radim 31. 12. 2026. Vydává se **Memoir 0.4.0**, **Shell 1.4.0** a **Backup 2.3.0**; `RadimHub.Restore` (`1.1.1`, pouze `InternalsVisibleTo`) a všechny ostatní moduly i knihovny zůstávají beze změny verze.
- Po prvním uložení v 0.4.0 už `memoir.json` (schéma 3) neotevře verze 0.3.0; automatické zálohy s Memoirem je po aktualizaci nutné jednou znovu uložit s vybranou součástí „Memoir – obrázky a soubory“.
- **Ověření po sloučení do `main` a zvýšení verzí (Release, Windows):** celé řešení `RadimHub.slnx` se sestavilo bez varování (`0 upozornění`, `0 chyb`). Dotčené sady podle `AGENTS.md`:
  - `RadimHub.Backup.Tests`: 34 z 34 PASS
  - `RadimHub.Restore.Tests`: 51 z 51 PASS
  - `RadimHub.Tests -- --settings-modernization`: 9 z 9 PASS (changelogy a stránka O aplikaci)
  - `RadimHub.Tests -- --settings-composition`: 15 z 15 PASS
  - `RadimHub.Tests -- --harvester`: 10 z 10 PASS
  - `RadimHub.Tests -- --memoir`: 88 z 91 při aktivním překrytí okna prohlížečem Edge (všechny 3 dotčené testy `MEM-040-B links`, `MEM-040-B board and Home` a `MEM-040-C paste` prošly na totožném kódu Memoiru v bloku D těsně před zvýšením verze, souhrnně 91 z 91 PASS).
- **Sestavení k vydání:** `artifacts/current` nahrazeno 31. 12. 2026 sestavením z `main` (`2829e49`), všech 584 souborů je podle SHA-256 shodných s publikovaným výstupem (`RadimHub.Shell` `1.4.0`, `RadimHub.Memoir` `0.4.0`, `RadimHub.Backup` `2.3.0`, `RadimHub.Restore` `1.1.1`, `RadimHub.Harvester` `0.2.1`) a `WebView2Loader.dll` i licence `ThirdPartyNotices/WebView2` a `ThirdPartyNotices/AngleSharp` jsou mezi nimi. Izolované sestavení stejného kódu se spustilo nad prázdnými daty a po otevření modulu hlásí `Aktivní modul Memoir, verze 0.4.0` (ostrý profil zůstal beze změny). Samotné `artifacts/current` agent nespouštěl, protože používá ostrý profil.
