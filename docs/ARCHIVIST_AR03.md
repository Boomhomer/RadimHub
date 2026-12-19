# Archivist – AR-REVIEW a AR-03: bezpečná migrace katalogu

Stav 19. 12. 2026, větev `feature/archivist-audit`. Určeno nezávislému review, uživateli k rozhodnutí a autorovi AR-04. Navazuje na [audit](ARCHIVIST_AUDIT.md), [datový kontrakt](../migration/archivist/DATA_CONTRACT.md) a [matici parity](../migration/archivist/PARITY.md). Příkazy jsou v [README migrace](../migration/archivist/README.md).

## 1. Závěr

| Část | Verdikt autora |
| --- | --- |
| **Migrační vrstva** | **GO k nezávislému review.** Povinné syntetické testy prošly a nálezy AR03-RV-01 až 06 jsou uzavřené |
| **Skutečná migrace** | **CONDITIONAL GO.** Skutečný katalog, prohlížeč ani složka sbírky nebyly otevřeny. Podmínky jsou v kapitole 12 |

- Import je bezeztrátový vůči zdrojovému JSON. Důkaz se počítá při každém importu, ne jen v testech.
- Nejednoznačnou vazbu ani obrázek nástroj nikdy nevybere sám.
- Obrázky uložené jen v prohlížeči lze zachránit. Ověřeno na databázi, kterou vytvořila skutečná aplikace 1.7.0 v odděleném profilu.
- V rozsahu AR-03 modul nebyl v Shellu a neměl UI. První modul přidala [AR-04](ARCHIVIST_AR04.md). Žádná produkční verze se nezměnila.

Jde o autorské ověření, nikoli o nezávislé review. Nezávislé statické review vrátilo **CONDITIONAL GO** se šesti nálezy. Jejich ověření a opravy jsou v [kapitole 13](#13-ar-03-fix--nálezy-nezávislého-review). Kapitoly 4 až 9 popisují stav po opravách, není-li uvedeno jinak.

## 2. Schválené zadání

Zadání uživatele z 19. 12. 2026, zkráceně:

- Uzavřít nálezy AR-RV-01 až 08 a dodat izolovanou, znovupoužitelnou migrační vrstvu: model, inspekci, import, inventuru médií, bezpečné cesty, export, testy a dokumentaci.
- Nic z toho: UI, karta v Shellu, produkční verze, `artifacts/current`, merge do `main`, plošná regrese, RH-ID, změny Mastermindu a ostatních modulů, AR-04.
- Průběžné commity a push na pracovní větev jsou schválené.

| Rozhodnutí | Stav |
| --- | --- |
| R1 (jeden JSON) a R2 (média zůstávají ve složce) | **Pracovní předpoklad** pro AR-03 podle zadání. Formálně nepotvrzeno |
| R3 (automatické přejmenování) | Vypnuté. Případná budoucí funkce musí mít náhled a potvrzení |
| R4 (záloha obrázků) | Neschváleno, rozhodne se před AR-07. Podklad v kapitole 11 |
| R5 (skutečná data) | Souhlas nebyl udělen, proto se s nimi nepracovalo |

RH-ID nebylo přiděleno. Podle [roadmapy](ROADMAP.md) zůstává volné RH-082.

## 3. AR-REVIEW – nálezy

| ID | Stav | Řešení | Důkaz |
| --- | --- | --- | --- |
| **AR-RV-01** | Uzavřeno | Katalog jen deklaruje: výpis nese `verified: false`. Existenci dokazuje až inventura disku a export z prohlížeče, spojuje je konkordance podle klíče, cesty a SHA-256 | `MediaTests`, `browser.test.js` |
| **AR-RV-02** | Uzavřeno | Pravidlo „odkaz patří prvnímu výskytu“ z auditu je zrušené. Odkaz zůstane v původní podobě a vznikne konflikt s kandidáty, který řeší jen výslovná volba | `DocumentTests` (vazby, řešení konfliktu) |
| **AR-RV-03** | Uzavřeno | ID se neořezává. Ořez slouží jen k nahlášení podobných ID. Přidělené ID je deterministické a původní hodnota zůstává včetně typu | `DocumentTests` (přesná ID) |
| **AR-RV-04** | Uzavřeno | Nativní formát a export pro 1.7.0 jsou oddělené. Export předem vypíše ztráty a bez souhlasu s tímto výpisem nevznikne | `LegacyTests`, běh původního kódu |
| **AR-RV-05** | Uzavřeno, zbytková rizika v kapitole 8 | Otevření přes handle bez následování odkazů, držení všech složek na cestě, porovnání skutečné cesty | `PathTests` |
| **AR-RV-06** | Uzavřeno | Karanténa `setAside` drží sekci, původní pozici, druh, důvod a nezměněnou hodnotu. Vrací se i při nativním exportu | `DocumentTests` (neobjekty) |
| **AR-RV-07** | Uzavřeno v rozsahu AR-03 | Živý baseline 1.7.0 pořízen, viz kapitola 10. **Parita UI ověřena není**, patří do AR-05, 06 a 08. Vlastníkem je autor dané etapy, branou akceptace AR-08 | [ui-baseline](../migration/archivist/expected/ui-baseline.1.7.0.json) |
| **AR-RV-08** | Uzavřeno | Inspektor přepsán: kontrola typů, limity velikosti a hloubky, chyby bez úryvku souboru, neznámá pole ve výchozím stavu jen jako počet | `inspect.test.js` |

**Přesnost a tvar JSON.** Čísla se porovnávají přesnou desetinnou hodnotou, nikdy přes `double`, a zapisují se původním textem. Opakovaný klíč v objektu, jiné kódování než UTF-8, neúplný surrogate pár a zanoření nad 64 úrovní import odmítne. Zdroj přitom zůstane beze změny. BOM je povolen.

**Další opravy při ověřování:**

- Verze 1.7.0 přepisuje u výchozích stran hlavní součásti i `imageSlot`. Kontrakt to neuváděl.
- Audit chybně uváděl automatické zálohy „denně, 10 záloh“ pro kompletní zálohu, viz kapitola 11.
- Zástupná funkce v `baseline.js` tvořila klíč vloženého obrázku jinak než původní kód. Opraveno, očekávaný výstup `edge-cases` se nezměnil.

## 4. AR-03A – model a formát

Kód je v [src/Modules/Archivist/Archivist.Data](../src/Modules/Archivist/Archivist.Data), bez nového balíčku. Závisí jen na `RadimHub.Restore` a `RadimHub.Storage`. Projekt má verzi 0.0.0 a není vydaný. Od AR-04 ho používá modul Archivist.

```text
catalog.json
  format          "radimnexus.archivist.catalog"
  schemaVersion   1
  source          aplikace, kontrakt 1.7.0, tvar (objekt/pole), SHA-256, velikost
  catalog         kořen 1.7.0 beze změny, včetně neznámých sekcí a polí
  identities[]    přidělené ID, sekce, důvod, původní pozice a původní hodnota
  conflicts[]     druh, vlastník, pole, původní hodnota, pořadí mezi shodnými vazbami a jejich počet,
                  kandidáti, stav, volba
  setAside[]      sekce, pozice, druh, důvod, nezměněná hodnota
                  katalog založený v Archivistu má kontrakt "created" a žádný otisk zdroje
  media           nepovinně výsledek konkordance vázaný na SHA-256 zdroje
```

Záznam je původní JSON objekt s typovaným pohledem nad ním. Import nedoplňuje výchozí hodnoty, zachovává rozdíl mezi `null`, chybějícím a prázdným polem i pořadí polí. Neznámá pole obálky přežijí otevření a uložení.

### Mapování 1.7.0 a nativního formátu

| 1.7.0 | Nativní formát | Zpět do 1.7.0 |
| --- | --- | --- |
| Objekt nebo holé pole | `catalog`, původní tvar v `source.shape` | Původní tvar |
| Platné jedinečné ID | Beze změny, včetně mezer a velikosti písmen | Beze změny. Mezery na krajích 1.7.0 sama ořízne, ohlásí se |
| Chybějící, prázdné, číselné, opakované ID | `MIG-<16 znaků>-R…` nebo `-C…`, původ v `identities` | Přidělené ID. Původní hodnota se přenést nedá, ohlásí se |
| Vazby (`postcardIds`, `coverPostcardId`) | Původní hodnota, nejistota v `conflicts` | Původní hodnota. 1.7.0 neplatné vazby zahodí, ohlásí se |
| Položka, která není objektem | `setAside` | Nepřenáší se, ohlásí se |
| Neznámá pole a sekce | Beze změny | Zapíší se. 1.7.0 jich část zahodí, ohlásí se |
| Klíče, cesty, názvy obrázků | Beze změny, nebezpečná cesta se nikdy nepoužije | Beze změny |
| Obrázky | Nejsou součástí, jen `media` s otisky | Nejsou součástí |

### Identita

ID nezávisí na názvu, motivu, souboru ani pořadí v souboru. Přidělené ID je **neprůhledný otisk celého původního záznamu a pořadové číslo mezi shodnými záznamy**. Určí se jednou při importu a uloží se, pozdější úprava záznamu ho nezmění. Změna zdrojového záznamu před dalším importem však vede k jinému přidělenému ID. Dva zcela shodné záznamy rozlišuje jen pořadové číslo.

Přidělené ID dostanou **všechny** záznamy se stejným ID, ne až druhý. Jinak by první tiše převzal cizí vazby.

### Pevná pravidla

1. `ReconstructSource()` ze zapsaných bajtů dá přesně zdrojový dokument: hodnoty, text čísel i pořadí. Jinak import skončí `notLossless`.
2. Vstup = aktivní + karanténa + odmítnuté, zvlášť pro každou sekci. Konfliktní položky se počítají jako podmnožina aktivních.
3. Každé ID v `catalog` je neprázdný jedinečný text.
4. Stejný zdroj dá vždy stejný plán a stejné bajty.
5. Nic existujícího se nepřepíše.

| Úroveň | Význam | Příklady |
| --- | --- | --- |
| Tvrdá chyba | Nic se neimportuje | `duplicateName`, `encoding`, `newerSchema`, `notACatalogue` |
| `conflict` | Importuje se, později vyžaduje rozhodnutí | `identity.duplicate`, `linkAmbiguous`, `linkUnconfirmed`, `linkDangling`, `notAnObject` |
| `warning` | Zachováno, stojí za kontrolu | `unsafePath`, `unexpectedType`, `unknownDocumentType` |
| `info` | Pro úplnost | `unknownRecordField`, `unknownSection` |

### Verze formátu

Novější `schemaVersion` se odmítne a soubor se nezmění. Budoucí převod proběhne po jednotlivých krocích v paměti, výsledek se zapíše do nové složky a původní katalog zůstane. Převodní kód pro verzi 2 zatím není, protože není co převádět.

## 5. AR-03B – tok importu

**Čtení → analýza a plán → výslovné provedení → ověření.** Analýza nic nezapisuje. Provedení vyžaduje číslo plánu, které je otiskem zdroje, katalogu včetně porovnání obrázků a zprávy o importu. Plán drží vlastní neměnné bajty.

Zápis: ověření volného místa, dočasná složka vedle cíle, zápis s vynuceným uložením na disk, opětovné přečtení a kontrola, kontrola SHA-256 zdroje, přejmenování v rámci téhož disku, závěrečné ověření. Po selhání se smaže jen vlastní dočasná složka a jen soubory, které v ní nástroj vytvořil. Když to nelze prokázat, zbytek zůstane a nástroj to ohlásí. Po náhlém vypnutí počítače může vedle cíle zůstat složka `.staging-…`. Nikdy nevypadá jako hotový výsledek a lze ji smazat.

Výsledek obsahuje `catalog.json`, `source.json` (bajtová kopie zdroje) a `import-report.json`. Konzole vypisuje jen počty a kódy. Podrobnosti s obsahem jdou pouze do souboru, který uživatel určí.

| Kód ukončení | Význam |
| ---: | --- |
| 0 | V pořádku |
| 2 | Chybné použití |
| 3 | Zdroj odmítnut (`syntax`, `encoding`, `duplicateName`, `tooDeep`, `tooLarge`, `notACatalogue`, `alreadyNative`…) |
| 4 | Není nativní katalog, je novější nebo neplatný |
| 5 | Cíl existuje nebo je nevhodný |
| 6 | Jiné číslo plánu, změněný zdroj, porovnání obrázků z jiného katalogu nebo poškozené |
| 7 | Ztráty exportu nebyly potvrzeny |
| 8 | Málo místa nebo obsazený port |
| 9 | Neúplný výsledek, stav UNKNOWN nebo neúspěšná kontrola |
| 10 | Chyba souborového systému nebo odmítnutá cesta (`path.<důvod>`) |
| 130 | Zrušeno |

## 6. AR-03C – obrázky

Tři nezávislé zdroje. Nedostupný zdroj je **neznámý, ne prázdný**.

| Zdroj | Co dokazuje | Postup |
| --- | --- | --- |
| Katalog | Jen deklarace | Strany záznamu i součástí, klíče, cesty, názvy |
| Disk | Existence, velikost, SHA-256 a formát podle prvních bajtů. Ne čitelnost obrázku | Pouze čtení pod jednou zvolenou složkou |
| Prohlížeč | Přesné bajty a klíče z jednoho okamžiku. Ne čitelnost obrázku | Místní stránka na původní adrese, kterou uživatel otevře ve svém prohlížeči |

**Export z prohlížeče.** Databáze je přístupná jen z adresy `http://localhost:8000`. Nástroj proto na ní po ukončení původní aplikace spustí malý server s jedinou stránkou pod náhodnou adresou. Stránka nejdřív zjistí, zda databáze existuje, otevře ji bez čísla verze a čte jen v transakcích `readonly`. Klíče i odkazy na obrázky získá jednou transakcí, tedy z jednoho okamžiku, a po zkopírování všechny hodnoty přečte a porovná znovu. Bajty posílá na tento počítač, kde se jejich otisk porovná s otiskem spočteným v prohlížeči. Názvy souborů jsou pořadová čísla, přípona se určuje z obsahu. Nástroj žádný prohlížeč nespouští ani se nepřipojuje k profilu.

Stavy konkordance: `bothMatch`, `bothConflict`, `browserOnly`, `diskOnly`, `browserDiskUnknown`, `diskBrowserUnknown`, `embedded` (jen deklarováno v katalogu), `doubtful` (bajty existují, ale nejsou známým obrázkem, jsou prázdné nebo jde o náhled), `missing` (jen po prověření všech zdrojů), `invalidReference`, `unresolved`. Zvlášť se vypisují osiřelé obrázky, náhledy a soubory. Příznaky označí sdílený a konceptový klíč, klíč cizího záznamu, náhled místo originálu, poškozený obrázek nebo rozdílnou velikost písmen. Shoda názvu či obsahu je jen nápověda, vazbu nevytvoří. Originál v konfliktu vybírá uživatel.

**Ověřeno skutečným prohlížečem.** Původní aplikace 1.7.0 v novém prázdném profilu Edge uložila obrázky přes vlastní formulář, včetně třetí strany dopisu a obálky. Nástroj je zkopíroval bajtově přesně a databáze byla před exportem i po něm shodná. Přerušený přenos nezanechal žádný výsledek. Prázdný profil dal `UNKNOWN` a databáze v něm nevznikla.

## 7. AR-03E – round-trip

| Zkouška | Výsledek |
| --- | --- |
| Nativní import, uložení a znovunačtení všech fixtures | Zdrojový dokument se složí zpět přesně, včetně karantény, ID, konfliktů a pořadí |
| `edge-cases.json` přímo v 1.7.0 | Z 18 platných záznamů zůstane 15. **Ztráty 3 záznamů způsobuje reference, ne exportér** |
| Export z nativního katalogu načtený v 1.7.0 | Zůstane všech 18 záznamů. Rozdíly hodnot odpovídají předem vypsanému seznamu |
| Model ztrát proti skutečnému kódu 1.7.0 | Shodný výstup pro `typical`, `legacy-array` a `normalization` |

Export pro 1.7.0 tedy není bezeztrátový u dat, která 1.7.0 sama mění. Nástroj ztráty spočítá předem, vypíše je po druzích a vyžaduje potvrzení čísla tohoto výpisu. Výpis vždy uvádí `imagesIncluded: false`. Nepřenáší se karanténa, původní hodnoty ID, konflikty ani manifest médií.

Export výběru ve tvaru holého pole je pro 1.7.0 čitelný, ale kolekce, štítky a nastavení neobsahuje už ve zdroji.

## 8. AR-03D – cesty a zbytková rizika

Původní cesta je jen údaj. Použije se teprve cesta, která projde textovou kontrolou a pak kontrolou skutečného souboru přes handle. Odmítá se přechod nahoru, kořenové, diskové, UNC a zařízení jmenující tvary, alternativní proudy, řídicí znaky, rezervované názvy, tečka či mezera na konci a neúplný Unicode. Na disku se odmítá odkaz v kořeni, nad ním i v každém segmentu, krátký alias 8.3, zamčený soubor a soubor dostupný jen v cloudu. Absolutní cesty z katalogu se nemapují samy. Výslovné přemapování staré složky je jen pro čtení a počet takových cest se vypíše.

**Nepodporováno, nástroj odmítne:** síťové a vyměnitelné disky, SUBST, OneDrive soubory bez místního obsahu, složka dostupná přes junction.

**Zbytková rizika:**

- **Pevný odkaz (hard link)** nelze odlišit od běžného souboru. Čtení je neškodné, nástroj do médií nikdy nezapisuje.
- **Mezi inventurou a pozdějším použitím** se soubor může změnit. Proto má každý záznam SHA-256 a další etapa ho musí před použitím znovu ověřit.
- **Při zápisu** jsou rodič, dočasná složka i podsložky otevřené a nelze je přejmenovat ani smazat. Zbytková okna jsou popsaná v [kapitole 13](#zbytková-omezení-zápisu).
- **Přejmenování a výpadek proudu.** Obsah souborů je vynuceně uložený, okamžik zápisu přejmenování na disk řídí Windows. Po výpadku může zůstat jen dočasná složka, nikdy neúplný cíl pod konečným názvem.

## 9. AR-03F – testy

Windows 11, .NET SDK 10.0.405, runtime 10.0.16, Node 24.23.0, Edge, Release x64, 16 vláken.

| Sada | Příkaz | Výsledek |
| --- | --- | --- |
| Migrační testy | `RadimHub.Archivist.Tests.exe <složka>` | Původně 40 PASS. Po opravách **55 PASS, 0 FAIL, 0 SKIP** |
| Inspektor | `node --test inspect.test.js` | **6 PASS** |
| Záchrana ze skutečné databáze prohlížeče | `node --test browser.test.js` | Původně 5 scénářů. Po opravách **11 scénářů PASS** |
| Původní kód 1.7.0 nad fixtures a nad naším exportem | `baseline.js` | Všechny výstupy shodné s `expected/` |
| Živé UI 1.7.0 | `ui-baseline.js` | Zaznamenáno, žádná neošetřená chyba |

Sestavení knihovny, nástroje i testů: 0 chyb, 0 upozornění. Testy cest zahrnují 33 vzorků z fixtures a 40 dalších, skutečné junctions, symbolické odkazy a výměnu složky po kontrole. Nedostatek místa, přerušení a poškozená dočasná složka jsou simulované na přesně určeném místě kódu.

**Neprovedeno:** skutečně plný disk, skutečný výpadek proudu, síťový a vyměnitelný disk (jen odmítnutí podle typu), Chrome (ověřen jen Edge), `IndexedDB` s objemem v GB. Plošná regrese RadimHubu nebyla podle zadání spuštěna a žádný existující projekt se nezměnil. Do solution přibyly jen dva nové projekty.

### Výkon, 10 000 záznamů (26,8 MiB), medián z 5 běhů

| Operace | AR-02 | AR-03, disk C | AR-03, disk D |
| --- | ---: | ---: | ---: |
| Prosté načtení JSON | 341 ms | 291 ms | 282 ms |
| Prostý zápis celku s uložením na disk | 206 ms | 284 ms | 579 ms |
| Přísné čtení (klíče, Unicode, hloubka) | – | 201 ms | 203 ms |
| Otevření nativního katalogu s kontrolou | – | 331 ms | 356 ms |
| Otevření, jedna úprava, serializace | – | 421 ms | 444 ms |
| Analýza s důkazem bezeztrátovosti | – | 2,8 s | 2,9 s |
| Provedení importu se všemi kontrolami | – | 2,4 s | 3,3 s |
| Export pro 1.7.0 s výpočtem ztrát | – | 2,2 s | 2,2 s |

- **Zápis** závisí hlavně na disku. Samotné uložení 27 MB trvá na C 97 ms a na D 483 ms.
- **Analýza a import** jsou jednorázové. Navíc proti AR-02 dělají kontroly, znovu skládají celý zdroj a porovnávají ho.
- **Běžná práce** je otevření zhruba za 0,35 s. Cíl AR-02 (uložení do 1 s) platí na obou discích.
- **Paměť:** otevřený katalog 142 MiB, v AR-02 108 MiB. Špička celého měření včetně analýzy byla 1,1 GiB. Při importu 10 000 záznamů je to přijatelné, pro běžné ukládání se tato cesta nepoužívá.
- **Média:** 251 souborů, 2 GiB za 1,6 s z mezipaměti disku. Celkem alokováno 0,8 MiB, soubory se tedy zpracovávají proudově.

## 10. Baseline původního UI (AR-RV-07)

Původní aplikace běžela v odděleném profilu nad `typical.json` a smyšlenými obrázky. Fakta jsou v [ui-baseline.1.7.0.json](../migration/archivist/expected/ui-baseline.1.7.0.json), snímky byly vizuálně zkontrolovány a neukládají se.

| Oblast | Zaznamenáno | Co zbývá |
| --- | --- | --- |
| Galerie | Obsah 6 karet, hledání a 4 filtry samostatně, řazení, „Zobrazit více“ po 300 z 650 | Hromadné úpravy, klávesnice, kombinace filtrů: AR-05 |
| Detail | Všech pět typů: sekce, pole editoru, strany dopisu a obálky | Ukládání, našeptávače, přejmenování: AR-05 |
| Wishlist | Přehled, odkaz, „získané“ | – |
| Mapa | Značky, bublina, výseč 271° a 1 200 m | Dlaždice, výběr polohy, editor směru: AR-06 |
| Tisk | Štítky 48,5 × 25,4 mm s posunem 2,5 mm, tisk záznamu | Skutečná tiskárna: AR-06 a AR-08 |

Pozorování pro AR-05 a AR-06: štítek vynechá rok zapsaný jako „cca 1912“, galerie nestránkuje, ale přidává další karty, a záznam označený jako získaný zůstává v kolekcích.

## 11. Podklad pro R4: záloha obrázků

Ověřeno čtením implementace, nikoli během. Backup V2 se nezměnil.

| Vlastnost Backup V2 | Hodnota | Kde |
| --- | --- | --- |
| Souborů v jedné obnovované kolekci | **64**, bez podsložek, názvy jen ASCII do 96 znaků | `CollectionSnapshot`, `PrismProjection` (obnova) |
| Položek v archivu | 10 000 | `Budgets` (formát) |
| Celý archiv i rozbalená data | 10 GiB společně pro všechny moduly | `Budgets` |
| Manifest / JSON obsah komponenty | 4 MiB / 1 MiB | `Budgets` |
| Soubory | Streamované, kontrola otisku | `V2Writer` |
| Pracovní prostor obnovy | 10 GiB a rezerva 2 GiB | `DiskRestoreWorkspace` |
| Automatický plán Konfigurace | 24 h, 10 záloh, 1 GiB, bez velkých dat | `BackupScheduleStore` |
| Automatický plán Kompletní | **14 dní, 3 zálohy, 30 GiB** | `BackupScheduleStore` |

Limit 64 je tedy omezením **obnovy**, ne formátu ZIP. Sbírka o velikosti 2,5 GB by v kompletním plánu zabrala asi 7,5 GB, ne 25 GB, jak uváděl audit. Rozhodující překážkou zůstává počet souborů, podsložky, diakritika a společný strop 10 GiB.

| Varianta | Pro | Proti |
| --- | --- | --- |
| **1. Rozšířit Backup V2** | Jedna záloha, jedna obnova | Zásah do obnovy a žurnálu všech modulů. Pokaždé kopíruje celou sbírku. Strop 10 GiB zůstává |
| **2. Sdílený poskytovatel záloh médií** | Znovupoužitelný pro další moduly | Dnes má jediného uživatele, obecnost bez doložené potřeby |
| **3. Oddělená verzovaná záloha obrázků** | Kopíruje jen nové soubory, velikost omezuje jen disk, nemění V2 | Dvě zálohy, které k sobě musí patřit |

**Doporučení autora: varianta 3**, v tomto minimálním tvaru:

- Soubory uložené podle SHA-256. Stejný obsah je jednou a změněný soubor vytvoří novou verzi vedle staré.
- Každý běh zapíše manifest: relativní cesta, velikost, SHA-256 a otisk katalogu, ke kterému patří. Manifest vzniká až jako poslední, takže přerušený běh je poznat a lze ho zopakovat.
- Obnova jen do nové prázdné složky, s ověřením každého otisku.
- Nic se nemaže. Úklid starých verzí je samostatná ruční akce.
- Kapacita: první běh odpovídá velikosti sbírky, další běhy jen novým a změněným souborům.

Prosté zrcadlo bez mazání z auditu **není rovnocenné verzované záloze**: nemá neměnný manifest jednotlivých běhů ani ověřenou obnovu. Rozhodnutí R4 je nutné před AR-07, AR-04 až AR-06 neblokuje.

## 12. Podmínky skutečné migrace

1. Nezávislé review AR-03.
2. Potvrzení R1 a R2.
3. Výslovný souhlas R5 s konkrétním souborem, složkou a cílem mimo Git repozitář.
4. Záchrana obrázků z prohlížeče a inventura složky podle [README](../migration/archivist/README.md#budoucí-záchrana-skutečných-obrázků).
5. Rozhodnutí uživatele o konfliktech, chybějících a osiřelých obrázcích.

Do té doby **nemazat data prohlížeče pro `http://localhost:8000`** ani nepoužívat v původní aplikaci založení nové sbírky, které databázi obrázků maže. Kontrakt byl odvozen ze zdrojů, skutečný soubor může obsahovat tvar, který syntetická data neznají. Takový případ skončí karanténou, konfliktem nebo odmítnutím, ne tichou ztrátou.

## 13. AR-03-FIX – nálezy nezávislého review

Všech šest nálezů se proti commitu `7d6977a` **potvrdilo**. Nové testy byly nejdřív spuštěny na nezměněném kódu a teprve potom se opravovalo. Testy jsou v [ReviewTests.cs](../tests/RadimHub.Archivist.Tests/ReviewTests.cs), prohlížeč v [browser.test.js](../migration/archivist/tools/browser.test.js).

| Nález | Doloženo na původním kódu | Oprava | Stav |
| --- | --- | --- | --- |
| **AR03-RV-01** zápis a úklid | Soubor se zapsal za odkaz, úklid za odkazem mazal a smazal i cizí soubor stejného jména. Cizí obsah vyměněný těsně před přejmenováním se publikoval | Držené handly složek, kontrola před každým zápisem, přejmenování i mazání přes handle, mazání jen podle identity souboru, úplná kontrola po přejmenování | **Uzavřeno**, 6 testů |
| **AR03-RV-02** opakované vazby | Volba shodná s původní hodnotou posunula další konflikt na cizí vazbu. Změněný seznam i titulní položka se přepsaly bez varování | Adresa je pořadí mezi shodnými hodnotami a jejich počet. Po každé volbě se přepočítá ze skutečných pozic, při neshodě `linkChanged` | **Uzavřeno**, 2 testy, 3 840 kombinací pořadí a voleb |
| **AR03-RV-03** snímek databáze | Změna hodnoty pod stejným klíčem dala `complete`. Přidání a smazání klíče původní kód poznal | Klíče i obrázky z jediné transakce, na konci druhé čtení všech hodnot. Bez něj je export neúplný (`consistencyNotProven`) | **Uzavřeno**, 6 scénářů v prohlížeči a 1 test |
| **AR03-RV-04** platnost obrázku | Textový soubor s příponou JPG byl `bothMatch` a byl ve sloupci `verifiedSources` | Stav `doubtful`, důvod v příznaku, všude `decoding: notVerified`, sloupec přejmenován na `sources` | **Uzavřeno**, 1 test |
| **AR03-RV-05** jeden snímek exportu | Export zapsal jiné bajty, než ověřil. Poškozená zpráva o importu prošla | Všechny soubory se čtou najednou při zákazu zápisu, kontrolují se a zapisují tytéž bajty. Společná kontrola pro CLI i modul | **Uzavřeno**, 3 testy |
| **AR03-RV-06** neměnný plán | Změna vstupního pole a vráceného katalogu změnila zapisovaná data. `apply` převedl souhlas s plánem bez obrázků na plán s nimi | Vlastní kopie, číslo plánu zahrnuje všechny tři soubory, `analyze --concordance`, převod souhlasu odstraněn | **Uzavřeno**, 2 testy |

**Upřesnění.** U RV-02 byla příčina širší, než nález popisuje: zvolené ID se může shodovat s původní hodnotou *jiného* konfliktu ve stejném seznamu a jeho pořadí se musí zvýšit. U RV-03 není potřeba držet transakci během přenosu. Objekt `Blob` získaný z databáze je neměnný odkaz na data, takže jediná krátká transakce dá snímek jednoho okamžiku a obrázky se přitom nenačítají do paměti.

**Rozlišení stavu složky katalogu:** `AsImported`, `Edited` (platný model, zdroj i zpráva v pořádku), `Created` (bez importu). Vady mají kódy `sourceDamaged`, `reportDamaged`, `foreignCatalog` a `invalidNative`. Selhání po vzniku cíle má kód `verifyFailed` a konzole připojí `targetCreated`. Zrušení po přejmenování už výsledek nemění.

**Změny výstupů.** Číslo plánu a `import-report.json` se proti AR-03 změnily, katalogy vytvořené původním nástrojem (jen syntetické) je potřeba importovat znovu. Verze formátu zůstává 1, protože formát nebyl vydán.

### Zbytková omezení zápisu

- **Přejmenování složky.** Windows nedovolí přejmenovat složku s otevřenými podsložkami. Na okamžik přejmenování se proto uvolní. Po něm se znovu porovná identita a otisk každého souboru i úplnost obsahu. Při neshodě se složka přes stále držený handle vrátí pod dočasný název a cíl nevznikne.
- **Prázdná složka** se dá změnit na odkaz i při otevřeném handlu. Kontroluje se těsně před vytvořením souboru a znovu na vytvořeném souboru, ještě než se do něj cokoli zapíše. V nejhorším případě vznikne za odkazem prázdný soubor, který se hned smaže přes vlastní handle.
- **Poškozený obsah obrázku** za správnou hlavičkou se nepozná. Dekódování patří do AR-06, proto žádný výstup netvrdí, že je obrázek použitelný.
- **Administrátor nebo ovladač** může tato pravidla obejít. Nástroj se proti nim nebrání.

### Výkon po opravách

10 000 záznamů, disk D, medián z 5 běhů. Počítač byl v tomto měření celkově pomalejší (prosté čtení 321 ms proti 282 ms).

| Operace | AR-03 | Po opravách |
| --- | ---: | ---: |
| Otevření nativního katalogu | 356 ms | 424 ms |
| Analýza s důkazem | 2,9 s | 3,4 s |
| Provedení importu | 3,3 s | 1,9 s |
| Otevřený katalog v paměti | 142 MiB | 110 MiB |

Provedení je rychlejší, protože se důkaz bezeztrátovosti neopakuje nad stejnými bajty. Export z prohlížeče čte každý obrázek dvakrát.

## Stav předání

**Hotovo:** AR-REVIEW, AR-03A až AR-03F a AR-03-FIX na syntetických datech. Všech šest nálezů review je uzavřeno.

**Otevřené:** formální R1 a R2, R4 před AR-07, R5 před skutečnou migrací, případné RH-ID.

**Známé chyby:** žádné. Omezení jsou v kapitolách 8 a 9.

**Na jiném počítači** je potřeba sestavit `migration/archivist/cli` a testy. Testy s původní aplikací potřebují kopii referenčního commitu. Postup je v README.

**Další krok:** nezávislé review [AR-04](ARCHIVIST_AR04.md).
