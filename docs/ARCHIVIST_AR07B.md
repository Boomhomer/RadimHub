# AR-07B – Verzovaná záloha a bezpečná obnova originálů

Schválené zadání: „AR-07B, Revize 2“ z 20. 12. 2026. Navazuje na [AR-07A](ARCHIVIST_AR07A.md), která má po cíleném nezávislém review GO (nálezy RV-01 až RV-04 uzavřené). Vydání ani AR-08 součástí nejsou.

**Stav: dokončeno na syntetických datech včetně oprav po prvním ([kapitola 10](#10-ar-07b-review-fix)) a závěrečném nezávislém review ([kapitola 11](#11-ar-09-review-fix)), čeká na ověření posledních oprav nezávislým review.** Autorský verdikt: **CONDITIONAL GO**. Zkouška na skutečném síťovém úložišti neproběhla a ostré použití s NAS je jí podmíněné.

Dokument je pro uživatele ([návod](#4-jak-se-to-používá)) a pro nezávislé review.

## 1. Schválený rozsah

| Režim | Katalogy | Originály |
| --- | --- | --- |
| **C – jen katalog** (výchozí) | Backup V2 | Archivist je nezálohuje |
| **B – katalog a média** | Backup V2 | vlastní verzované úložiště, spouští se ručně |

- Úplná záloha pokrývá všechny katalogy spárovaného archivu. Neúplná vznikne jen po potvrzení vyjmenovaných překážek a nikdy neslouží ke koordinované obnově.
- Obnova médií vždy do nových prázdných složek, nikdy na místo původních.
- Nemění se: formát, manifest, limity a kontrakty Backup V2, starší archivy, rozhodnutí R3, automatické plány. Otevřené zůstává R1, R2 a R5.
- Nevzniká: druhá kopie katalogu, komprese, šifrování, synchronizace ani mazání historických záloh.

## 2. Audit B-01

| Stávající prvek | Použití v AR-07B |
| --- | --- |
| `CatalogSnapshot.Hold` | otisk a ID katalogů na začátku a znovu před publikací, odmítne deník R3 |
| `ArchivedCatalogs.ReadAsync` | `BackupId` a otisk vybraného archivu, jediný zdroj párování |
| záchyt Backup V2 | čerstvý archiv v průvodci přes delegáta Shellu nad `ExportV2InternalAsync`, veřejné kontrakty se nemění |
| `RestoreGate` hostitele a `StoreTurn` | závěrečná kontrola a publikace v pořadí brána → tah |
| `MediaRoot`, `RelativePath`, `FileHandle` | čtení zdrojů bez odkazů; `FileHandle` nově rozumí i cestě UNC |
| `LocalSettings` | režim, úložiště, rozdělaná obnova; mimo Backup V2 |

Zdrojem je vždy místní pevný disk, protože jinou složku médií Archivist od AR-07A nepřijme. Síť se týká jen úložiště.

Stop podmínky zadání nenastaly.

## 3. Návrh

### 3.1 Úložiště

```text
<zvolená složka>/
  repository.json                  formát, verze, identita, kontrolní součet
  repository.lock                  výhradní zámek zápisu a údaj, kdo ho drží
  objects/sha256/<2 znaky>/<sha256>  neměnný obsah
  snapshots/<id>.json              manifesty, zapisují se jako poslední
  staging/<operace>/               nedokončené soubory jedné operace
```

Složka `staging` je mezi operacemi prázdná a kopie úložiště o ni snadno přijde. Úložiště bez ní proto zůstává platné a první zápis ji doplní.

Prázdná složka se po potvrzení založí (`repository.json` vznikne až nakonec). Platné úložiště se jen připojí, identita a historie zůstávají. Cokoli jiného se odmítne. Přijímá se místní disk, výměnný disk a cesta UNC; písmeno namapované jednotky se převede na UNC. Odkazy se nenásledují.

### 3.2 Manifest, verze 1

| Pole | Obsah |
| --- | --- |
| `format`, `version` | `radimnexus.archivist.media-snapshot`, 1 |
| `repositoryId`, `snapshotId`, `createdUtc` | identita a čas |
| `catalogBackup` | `backupId`, čas, kontrakt otisku `radimnexus.archivist.snapshot/1`, otisk; `hint` s názvem a poslední cestou archivu jen k dohledání |
| `complete` | pravda právě tehdy, když je `exceptions` prázdné |
| `catalogs` | ID, název, kořen nebo `null`, počet vazeb a počet obrázků bez cesty |
| `roots` | místní označení, název složky, u vnořeného kořene rodič a podcesta |
| `files` | kořen, relativní cesta, délka, SHA-256, `modifiedUtc` s přesností 100 ns |
| `exceptions` | důvod, katalog nebo kořen, cesta nebo vazba, počet dotčených vazeb |
| `totals`, `checksum` | součty ověřené proti položkám a SHA-256 zbytku dokumentu |

Čtení je striktní: odmítne jinou verzi, neznámé nebo chybějící pole, neplatné ID, hash či cestu, kolizi velikosti písmen a Unicode NFC/NFD, soubor ve špatném kořeni, nesouhlas součtů, příznaku úplnosti i kontrolního součtu. Součet chrání proti poškození, není to podpis.

### 3.3 Rozsah

- Kořeny jsou složky médií katalogů z archivu. Stejná složka se čte jednou. Vnořený kořen vlastní své soubory a vnější na něj odkazuje podcestou; obnova z nich složí jeden strom.
- Bere se každý soubor včetně podsložek a nespárovaných. Vynechá se jen `Thumbs.db`, `ehthumbs.db`, vlastní dočasné kopie `.archivist-copy-*.tmp` a v kořeni disku systémové složky. Náhled je vypíše. Na co odkazuje katalog, to se nevynechá nikdy.
- Výjimka neúplné zálohy: chybějící vázaný soubor, vazba mimo složku, katalog s vazbami bez složky, nedostupný kořen, podsložka nebo soubor, odkaz, soubor jen v cloudu, nepoužitelný název.
- Vždy blokuje: neshoda archivu, deník R3, pozůstatek `.ar06a-case-*.tmp`, kolize názvů, kořen za odkazem, překryv zdroje, úložiště, profilu nebo archivu (podle cesty i identity složek, takže i přes UNC na tentýž disk), jiné úložiště uvnitř zdroje.

### 3.4 Párování a zámky

1. Archiv se přečte a ověří. Pod bránou a krátkým `Hold` se porovná otisk živých katalogů a přečtou se vazby a kořeny.
2. Bez zámku katalogů se projdou složky a ukáže náhled s vlastním otiskem.
3. Záloha získá zámek úložiště, zapíše na tento počítač záznam o zahájení a teprve potom kopíruje. Bez potvrzeného zápisu nezačne. Katalogy ani okno nic nedrží.
4. Archiv se ověří znovu. Pod bránou a `Hold` se porovná otisk, kořeny, deník a úplný nový seznam zdrojů s náhledem. Teprve potom se pod týmž držením přejmenuje manifest na konečný název.

Pořadí zámků: zámek úložiště → brána hostitele → tah katalogů → soubory. Zámek úložiště je otevřený popisovač bez sdílení zápisu, ne existence souboru. Po pádu ho uvolní systém nebo server; podle stáří se nikdy nepřebírá. Soubor nese operaci, počítač a čas.

### 3.5 Hashování

Místní index (`media-index.json` v datech modulu, mimo Backup V2) ušetří čtení jen tehdy, když platí vše:

- souhlasí kořen, cesta, délka, čas změny, čas změny záznamu (NTFS ChangeTime) i identita souboru,
- disk je NTFS nebo ReFS, jinak se hashuje vždy,
- oba časy jsou aspoň 2 s před okamžikem indexace a nic z toho neleží v budoucnosti.

Objekt z rychlé zálohy se kontroluje jako běžný soubor na správné cestě se správnou délkou. To není ověření obsahu. Obsah ověří:

- záloha s volbou **Ověřit celý obsah**: přečte všechny originály i všechny objekty, které použije, každý objekt jednou. Na místním disku zůstává objekt od ověření až do vzniku zálohy otevřený a nikdo jiný ho nemůže změnit, smazat ani vyměnit. V síti nebo nad 60 000 objektů to zaručit nejde. Tam se před dokončením porovná identita, délka a časy, změněný objekt se přečte znovu a výsledek se za úplně ověřený neoznačí,
- **Ověřit úložiště** a každá obnova.

Poškozený objekt zálohu ukončí a zůstane, jak je. Nikdy se sám nepřepíše.

### 3.6 Obnova

1. Náhled ověří manifest, dostupnost objektů, prázdné a oddělené cíle, místo podle svazků a u koordinované obnovy archiv, úplnost a deník R3.
2. Soubory se zapíší do `.radimnexus-obnova-<operace>` uvnitř cíle (vedle nich kopie manifestu, aby úklid poznal vlastní soubory i bez úložiště), ověří se SHA-256 čteného objektu i zapsaného souboru a nastaví se čas. Teprve potom soubor dostane svůj název.
3. Ověřený soubor zůstává otevřený a nikdo jiný ho nemůže změnit, přejmenovat ani smazat. Na konečné místo se přesune právě tímto otevřeným popisovačem, po jednom a bez přepisování. Cílová složka i podsložky se po tu dobu nedají vyměnit. Co do pracovní složky přidá někdo jiný, tam zůstane. Pracovní složka zmizí jako poslední, takže její přítomnost znamená nedokončenou obnovu.
4. Rozdělaná obnova je zapsaná v místním nastavení i s identitou cílových složek a jde dokončit nebo uklidit. Pokračování připravené soubory znovu ověří a opraví jim čas. Změněný soubor odloží jako `odlozeno-<číslo>-<název>` a obnoví nový. Soubory na konečném místě jen čte, a když nesouhlasí, zastaví se.
5. Koordinovaná obnova pak čeká na obnovu katalogu stávající cestou Backup V2. Po restartu se ověří otisk a soubory a uživatel potvrdí nové složky. Složky i konec obnovy se zapíší jedním zápisem.
6. Když se po obnovení souborů nepodaří uložit stav, výsledek to řekne a obnova zůstane neuzavřená. **Dokončit** soubory jen zkontroluje a stav doplní.

### 3.7 Limity

Nejvýš 200 000 souborů a 20 000 výjimek v jednom snapshotu, manifest do 256 MB, relativní cesta do 1 024 znaků. Cíl obnovy musí být na místním pevném disku, protože jinam Archivist složku médií nepřipojí. Archiv Backup V2 musí ležet na místním NTFS, to je stávající omezení Backup V2.

## 4. Jak se to používá

Všechno je v Archivist → Nastavení → **Záloha médií**.

**První záloha**

1. Režim **Katalog a média** a prázdná složka pro úložiště, nejlépe na jiném disku než originály.
2. **Zálohovat média…** → **Vytvořit novou…** a složka pro katalogovou zálohu. Vznikne v podsložce `RadimNexus zálohy` pod názvem `RadimNexus-Archivist-<datum>-<číslo>.rhbackup`.
3. Náhled ukáže rozsah, nespárované soubory, překážky, odhad zápisu a volné místo. **Zálohovat** ji spustí. S katalogy jde mezitím pracovat, ale uložená změna katalogu zálohu na konci odmítne.

**Další záloha** je stejná, vždy s novou katalogovou zálohou, pokud se katalog změnil. Nezměněné obrázky se nečtou ani nekopírují, starší verze zůstávají.

**Ověření:** **Ověřit úložiště…** přečte celý obsah. Výsledek zůstane v Nastavení. Volba **Ověřit celý obsah** v dialogu zálohy ověří originály a objekty právě vznikající zálohy. Rychlá záloha kontroluje jen délku a výsledek to říká. „Úplná“ u zálohy znamená, že v ní nechybí žádný soubor, ne že byl ověřený obsah.

**Obnova jen obrázků:** **Obnovit média…**, záloha z historie, nová prázdná složka, **Zkontrolovat**, **Obnovit**.

**Obnova katalogů i obrázků** a řešení potíží jsou krok za krokem v [postupech obnovy](RECOVERY_OPERATIONS.md#obrázky-heritage).

**Který archiv k záloze patří,** ukazuje Nastavení u poslední úplné zálohy a dialog obnovy u každé starší (název, čas, ID a otisk). Archivist hledá na posledním známém místě a pozná ho podle ID a otisku, nikdy podle názvu. Přesunutý archiv stačí jednou vybrat.

## 5. Rozhraní

- Dlouhá operace s médii má vlastní frontu. Zavření Archivistu a obnova RadimNexusu na ni počkají, práce s katalogem ne.
- Čerstvou katalogovou zálohu vytváří hostitel stávajícím exportem Backup V2 jen s komponentou Archivist. Není to automatická záloha, takže ji promazávání nesmaže.
- Nastavení čte stav úložiště pokaždé znovu. Nedostupné úložiště, chybějící archiv ani známé poškození nevypadají jako úspěch.
- Neúplná záloha nikdy nenahradí údaj o poslední úplné.

## 6. Testy

> Výsledky původního předání, commit `44f83d8`. Testy po opravách jsou v [kapitole 10.3](#103-testy).

Autorské testy v Release win-x64 nad syntetickými daty, **nenahrazují nezávislé review**. Vše je nově naměřené, pokud není uvedeno jinak.

| Sada | Výsledek |
| --- | --- |
| Datová sada Archivistu (`RadimHub.Archivist.Tests`), z toho 29 testů AR-07B a regrese AR-06A/R3 a AR-07A/RV-01 až RV-04 | **210 PASS, 0 FAIL, 0 SKIP** |
| UI sada (`--archivist`) | **72 PASS, 0 FAIL**; předchozí běh se snímky 73 PASS, snímky vizuálně zkontrolované |
| Cesta přes Backup V2 (`--archivist-backup <složka>`): AR-07A, AR-07B, starší archiv bez Archivistu | **2 PASS, 0 FAIL** |
| `RadimHub.Backup.Tests` | **34 PASS, 0 FAIL** |
| `RadimHub.Restore.Tests` | **51 PASS, 0 FAIL** |
| `RadimHub.Backup.Compatibility.Tests` (V1, V2, starší verze modulů) | **PASS** |
| Obecná sada Shellu (`RadimHub.Tests` bez přepínače) | **81 PASS, 0 FAIL** |
| Publikovaný kandidát, 4 starty EXE | **PASS**, všechny návratové kódy 0 |
| `--backup-v2-lab boundary` | **NOT RUN**, známé starší selhání, viz stav předání |
| Fyzický NAS | **NOT RUN** |
| Fyzický tisk | **NOT RUN**, kód tisku se nezměnil |

**Rozsah.** Mění se Archivist a ve sdíleném kódu jen nová metoda `V2Live.ArchiveCatalogsAsync`, vyčleněné číslování názvu archivu a její zapojení v `ShellComposition`. Ostatní moduly nemají změněný kód, proto se jejich vlastní sady nespouštěly.

### 6.1 Pokrytí zadání

| Oblast | Testy |
| --- | --- |
| R4 | `ModeKeepsEverything`, `RepositoryChoice`, `MediaBackupWork`, `ArchivistMediaRoundTrip` |
| Obsah, úplnost, více katalogů | `ContentVersions`, `Completeness`, `Unreadable`, `NestedRoots`, `RestoreTrees`, `RestoreIncomplete` |
| Párování | `Pairing`, `StatusTruth`, `RestoreCoordinated`, `ArchivistMediaRoundTrip` |
| Souběh | `ChangesMeanwhile`, `OneWriter` (i z jiného procesu), `MediaBackupRuns` |
| Odolnost | `FailuresAtEveryStep` (chyba i zrušení v každém kroku, plný disk, ztráta úložiště), `KilledProcess`, `IndexRules`, `ManifestStrict` |
| Integrita a cesty | `RepositoryVerified`, `RestoreDamagedObject`, `DangerousPlaces`, `NetworkRepository` |
| Obnova | `RestoreOldVersion`, `RestoreRefusedTargets`, `RestoreChangedTarget`, `RestoreSpaceRules`, `RestoreForeignFiles`, `RestoreInterrupted`, `RestoreHalfPublished`, `RestoreNotConnected` |

Poruchy vyvolávají pojmenované testovací body nebo skutečné překážky (držený soubor, odebraná práva, ukončený proces), nikdy načasování.

**Důkaz integrity.** Testy porovnávají SHA-256 všech originálů i úložiště před operací a po ní. Obnovené soubory se shodují názvem, obsahem a časem na 100 ns.

### 6.2 Mutačně ověřené ochrany

Každá ochrana se dočasně vypnula a příslušný test musel selhat. Po vrácení kódu prošla celá skupina `AR-07B` znovu. Žádná mutace není v commitu.

| Vypnutá ochrana | Test | Pozorováno |
| --- | --- | --- |
| čerstvý otisk katalogů v náhledu | `Pairing` | neshodný archiv prošel |
| potvrzení neúplné zálohy | `Completeness` | záloha proběhla bez potvrzení |
| otisk katalogů před publikací | `ChangesMeanwhile` | úprava katalogu během zálohy prošla |
| seznam zdrojů před publikací | `ChangesMeanwhile` | změněný zdroj prošel |
| výhradní zámek úložiště | `OneWriter` | dva zapisující najednou |
| okno 2 s v indexu | `IndexRules` | změněný soubor se nepřečetl |
| hrubé rozlišení času disku | `IndexRules` | hash z indexu i bez přesných časů |
| SHA-256 při ověření úložiště | `RepositoryVerified` | poškozený obsah chyběl ve výsledku |
| SHA-256 čteného objektu při obnově | `RestoreDamagedObject` | chybu zachytila až druhá kontrola zapsaného souboru (`targetDamaged` místo `objectDamaged`) |
| prázdný cíl obnovy | `RestoreRefusedTargets` | neprázdná složka prošla |
| záměna cílové složky po náhledu | `RestoreChangedTarget` | hlídají dvě nezávislé kontroly (náhled a identita otevřené složky); bez jedné test prošel, bez obou selhal |
| zákaz společné obnovy z neúplné zálohy | `RestoreIncomplete` | obnova nebyla odmítnuta |
| archiv ke společné obnově | `RestoreCoordinated` | cizí archiv prošel |
| otisk katalogů při připojení | `RestoreNotConnected` | jiné katalogy prošly |
| obsah obnovených souborů při připojení | `RestoreNotConnected` | poškozený soubor chyběl ve výsledku |
| identita archivu při hledání | `StatusTruth` | přijal se jiný archiv téhož názvu |

## 7. Výkon

Měřeno na commitu `44f83d8`. Časy dotčené opravami jsou přeměřené v [kapitole 10.4](#104-výkon-po-opravách).

Místní disky, zdroj i úložiště na stejném disku, úložiště i originály kolem 2,5 GiB. **O rychlosti skutečného NAS to nic neříká.**

| Měření | HDD, 3 000 záznamů | SSD, 3 000 záznamů | SSD, 10 000 záznamů |
| --- | --- | --- | --- |
| originály | 6 300 souborů, 2 562 MiB | 6 300 souborů, 2 562 MiB | 21 000 souborů, 2 557 MiB |
| první záloha | 778 s | 133 s | 415 s |
| – přečteno z originálů / uloženo | 2 626 / 2 562 MiB | stejné | 3 170 / 2 557 MiB |
| opakovaná záloha beze změny | 3,5 s | 3,3 s | 10,5 s |
| – přečteno z originálů / uloženo | 0 / 0 MiB | 0 / 0 MiB | 0 / 0 MiB |
| 10 změněných, 10 nových, 10 smazaných | 6,0 s, 20 nových objektů | 3,5 s | 9,9 s, 20 nových objektů, 2,3 MiB |
| 100 přejmenovaných | 3,8 s, 0 nových objektů | 3,2 s | 9,9 s, 0 nových objektů |
| znovu přečtené všechny originály (před REVIEW-FIX, bez ověření objektů) | 39 s | 9 s | 24 s |
| úplné ověření úložiště | 143 s | 11 s | 92 s * |
| obnova první zálohy | 1 423 s | 114 s | 264 s * |
| nejvyšší paměť procesu | 128 MiB | 127 MiB | 279 MiB |

\* Na konci měření 10 000 záznamů už na počítači běžela sestavení mutačních testů. Tyto dva časy jsou proto horší než na nezatíženém počítači.

První záloha přečte z originálů víc, než kolik uloží, protože soubor se stejnou délkou jako už uložený objekt se nejdřív jen přečte a kopíruje se, až když je jeho obsah opravdu nový. Díky tomu se přejmenované soubory nezapisují znovu.

- Záloha beze změny nepřečetla ani jeden originál a nezapsala žádný objekt. Windows při ní načetly jen katalog, archiv a manifesty.
- Na rotačním disku brzdí první zálohu a obnovu hlavně to, že se každý soubor zapíše natrvalo a zpětně ověří dřív, než dostane konečný název. Jistota tu má přednost před rychlostí.
- Sada 10 000 záznamů se na rotačním disku neměřila (**NOT RUN**), trvala by hodiny.

## 8. Kandidát

> Platí pro commit `44f83d8`. Aktuální kandidát s opravami je v [AR-08](ARCHIVIST_AR08.md#9-izolovaný-kandidát).

`artifacts/ar07b/candidate/` je izolovaný Release win-x64. Spouští se `run-candidate.cmd` (profil `data`) a `run-candidate-obnova.cmd` (profil `data-obnova`). Bez `RADIMHUB_AR07B_ROOT` s přesnou cestou jednoho z profilů skončí kódem 64 a nic nezapíše, druhou instanci téhož profilu zastaví zámek.

Na skutečném EXE s ovládáním skutečných oken prošlo:

1. režim C: běžná katalogová záloha, v úložišti nic nevzniklo,
2. přepnutí na B, založení úložiště, čerstvý ověřený archiv a první záloha,
3. změněný a přidaný originál, druhá záloha, první verze zůstala,
4. ověření zdravého úložiště a nalezené poškození v jeho samostatné kopii,
5. obnova první verze se shodným obsahem i časy; neúplná záloha po potvrzení s vyjmenovanou překážkou, bez možnosti společné obnovy,
6. druhý profil připojil úložiště, obnovil obrázky, katalogy přes Backup V2 a po restartu potvrdil složky,
7. shodný otisk katalogů, všech 7 vazeb na existující soubory, shodné SHA-256 a návratový kód 0 u všech startů i po restartu.

`RadimHub.Shell.exe` závěrečného kandidáta má SHA-256 `712e950d9f4d39b8bb7ee052a39251f672ade03d3c1950feaa45ff6e0a92d7b9`. Git kandidáta, data ani snímky nepřenáší, na jiném počítači je potřeba nové sestavení:

```powershell
dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained true -p:ArchivistCandidate=true -o artifacts/ar07b/candidate
```

Vada nalezená kandidátem a opravená: úložiště zkopírované bez prázdné složky `staging` se odmítlo jako poškozené.

## 9. Omezení

- **Fyzický NAS: NOT RUN.** Síťová cesta je ověřená jen přes místní sdílení téhož počítače.
- Záloha není okamžitý snímek disku. Změnu zdroje během ní pozná a odmítne se.
- Změna katalogu během zálohy ji na konci odmítne. Zkopírovaný obsah zůstane a příště se použije.
- Záloha s poškozeným objektem se k obnově odmítne celá. Nejdřív je potřeba objekt nahradit.
- Když se po společné obnově katalogy upraví dřív než se potvrdí složky, připojení se odmítne a složky se nastaví ručně.
- Záloha s ověřením obsahu ručí za objekty jen do okamžiku svého vzniku. Pozdější poškození najde **Ověřit úložiště** nebo obnova.
- V síťovém úložišti se žádná záloha neoznačí za úplně ověřenou, protože Archivist nepozná změnu provedenou přímo na serveru.
- Rychlá záloha věří časům a identitě souborů na NTFS. Program, který změní obsah a vrátí i čas změny záznamu, odhalí jen volba **Ověřit celý obsah**.
- Historie se sama nepromazává a úložiště roste. Objekty, které žádná záloha nepotřebuje, ověření jen vypíše.
- Úložiště není šifrované. Kontrolní součty chrání proti poškození, ne proti úmyslné změně.
- Čerstvá katalogová záloha vyžaduje pevný místní disk NTFS a aspoň 2 GB volných, to je stávající omezení Backup V2.

## 10. AR-07B-REVIEW-FIX

První nezávislé review commitu `44f83d8` našlo čtyři nálezy. Všechny jsou opravené, formát úložiště, manifestu ani Backup V2 se nezměnil. Uzavřít je může až závěrečné nezávislé review.

### 10.1 Nálezy a opravy

| Nález | Vada | Oprava |
| --- | --- | --- |
| **RV-01** Integrita opakované zálohy | U dříve uložených objektů se kontrolovala jen délka a výsledek zněl jako ověřený | Záloha s volbou **Ověřit celý obsah** přečte a ověří SHA-256 všech originálů i všech použitých objektů, každý objekt jednou. Objekt, který se po ověření změnil, se před dokončením přečte znovu. Poškozený objekt zálohu ukončí a zůstane beze změny. Rychlá záloha zůstala a výsledek říká, že kontrolovala jen délku. „Úplná“ a „ověřená“ jsou dva různé údaje |
| **RV-02** Mezera mezi ověřením a publikací | Ověřený soubor v pracovní složce mohl někdo před přesunem vyměnit | Ověřený soubor zůstává otevřený a přesune se tímtéž popisovačem. Drží se i složky na cestě a ověřuje se identita cíle. Cizí soubor se nepublikuje ani nesmaže, změněný se odloží |
| **RV-03** Zapomenutá operace | Odpojené úložiště nebo disk vypadaly, jako by po přerušené operaci nic nezbylo, a záznam o ní zmizel | Záznam se smaže až po úklidu nebo po prokázané neexistenci souborů na témže úložišti a disku. Odpojený disk, odepřený přístup ani jiný disk pod stejným písmenem důkazem nejsou |
| **RV-04** Časy po přerušení | Přerušení mezi zápisem a nastavením času nechalo soubor s nesprávným časem | Čas se nastaví dřív, než soubor dostane svůj název, a pokračování ho znovu ověří a opraví. Když ho disk neumí uložit přesně, výsledek uvede počet takových souborů |

### 10.2 Mutační ověření

Vypnulo se 20 ochran po jedné: 19 mutací testy zachytily. Dvacátá (ověření objektu v úplném režimu) přežila, protože chybu zachytila druhá, nezávislá kontrola před dokončením. Po vypnutí obou test selhal. Po vrácení kódu prošla skupina `AR-07B` celá, 36 testů.

| Nález | Vypnuté ochrany |
| --- | --- |
| RV-01 | ověření objektu, každý objekt jednou, pravdivý výsledek rychlé zálohy, nové čtení po změně, identita ověřeného objektu |
| RV-02 | výlučné držení nového souboru i při pokračování, identita cílové složky, cizí složka v cestě, odložení změněného souboru, úklid změněného souboru, úklid v jiné složce |
| RV-03 | nejistý výsledek, identita úložiště, záznam až po úklidu, odpojený disk, jiný disk pod stejným písmenem |
| RV-04 | oprava času při pokračování, čas nového souboru, pravdivý údaj o nepřesném čase |

### 10.3 Testy

| Nález | Testy |
| --- | --- |
| RV-01 | `ObjectsVerified`, `ObjectsVerifiedAgain`, v UI `MediaBackupVerified` |
| RV-02 | `PreparedFilesHeld`, `PreparedStructure` |
| RV-03 | `OperationRemembered`, `RestoreRemembered` |
| RV-04 | `RestoreTimes` (i ukončený proces) |

Skupina `AR-07B` má 36 testů (dříve 29) a všechny prošly. Souhrn celých sad je v [AR-08](ARCHIVIST_AR08.md#8-testy).

### 10.4 Výkon po opravách

SSD, 3 000 záznamů, 6 300 souborů, 2 562 MiB, jeden běh. HDD a 10 000 záznamů se znovu neměřily.

| Měření | AR-07B | po opravách |
| --- | --- | --- |
| první záloha | 133 s | 108 s |
| opakovaná záloha beze změny, rychlá | 3,3 s | 3,2 s |
| opakovaná záloha s ověřením celého obsahu | 9 s, jen originály | 26 s, originály i objekty |
| úplné ověření úložiště | 11 s | 10 s |
| obnova první zálohy | 114 s | 155 s |
| nejvyšší paměť procesu | 127 MiB | 124 MiB |

Delší ověření je cena za RV-01: čte se dvakrát tolik dat. Obnova vyšla o třetinu delší. Část může být kolísání disku (první záloha vyšla naopak kratší), část držení a přesun po jednom souboru. Rozklad se neměřil.

## 11. AR-09-REVIEW-FIX

**Schválené zadání, 20. 12. 2026:** opravit jen tři nálezy závěrečného nezávislého review commitu `fd11bc7`. Formát katalogu, manifestu, deduplikace ani Backup V2 se nemění. Zůstává rychlá záloha, párování, pořadí zámků a ochrana originálů. Součástí není sloučení do `main`, vydání, ostrá migrace ani P-47 a P-48.

### 11.1 Nálezy a opravy

Všechny tři se na původním kódu reprodukovaly testem. Uzavřít je může až nezávislé review.

| Nález | Co se stalo na původním kódu | Oprava |
| --- | --- | --- |
| **AR08-RV-01** Záznam o zahájení | Zápis selhal, záloha přesto kopírovala do úložiště a po pádu by nikdo nevěděl, čí data to jsou | Bez potvrzeného zápisu záloha nezačne a řekne proč. Vlastní záznam se zapíše dřív, než se uklidí starší přerušené operace. Soubor nastavení, který zrovna nejde přečíst, se nikdy nepřepíše výchozím obsahem. Záznam, který nešlo smazat, neškodí a smaže ho příští záloha |
| **AR08-RV-02** Mezera před publikací | Objekt změněný po poslední kontrole se dostal do zálohy označené jako ověřená | Ověřené objekty, dřívější i nové, zůstávají otevřené až do zápisu manifestu. Systém ostatním odmítne zápis, smazání, přejmenování i výměnu. Kde to zaručit nejde, výsledek zní „přečtený obsah souhlasil, záloha ale není úplně ověřená“ |
| **AR08-RV-03** Neuložený stav obnovy | Dokončení, úklid i odmítnutí hlásily úspěch, i když se stav neuložil. Připojení dělalo dva zápisy a druhý mohl chybět. Úklid úplné obnovy k ní přidal poznámku, že úplná není | Výsledek obnovy i úklidu nese údaj, zda se stav uložil, a rozhraní ho ukáže jako problém s dalším krokem. Připojení je jediný zápis, takže platí celé, nebo vůbec. Odmítnutí se bez zápisu neprovede. Úplná obnova poznámku nedostane a poznámka po nepodařeném úklidu zmizí, když se obnova dokončí |

Ve stejné cestě se opravilo i hlášení po zrušené obnově: úklid potvrdí, jen když opravdu skončil. Když se nepodaří uložit nález poškozeného objektu, chybové hlášení to uvede.

**Změněné soubory:** `LocalSettings.cs`, `MediaBackup.cs`, `MediaRepository.cs`, `MediaPlace.cs`, `MediaRestore.cs`, v rozhraní `ArchivistWorkspace.MediaBackup.cs`, `MediaText.cs`, `SettingsView.Media.cs`.

### 11.2 Testy a mutace

| Nález | Testy |
| --- | --- |
| AR08-RV-01 | `OperationNotNoted` (zápis blokovaný, soubor nečitelný, soubor jen pro čtení), `OperationNotedFirst` (i ukončený proces) |
| AR08-RV-02 | `ObjectsHeld` (změna, smazání, přejmenování a výměna ve třech krocích před publikací a těsně po ní), `ObjectsNotHeld`, `NetworkRepository` |
| AR08-RV-03 | `RestoreEndNotNoted`, `CleanupNotNoted`, `ConnectionNotNoted`, `RestoreFailureNotNoted` |
| Rozhraní | `MediaNotNoted` |

Po jedné se vypnulo 18 ochran a testy zachytily všech 18: tři u RV-01, šest u RV-02 a devět u RV-03. Přísné čtení nastavení mutačně ověřené není, protože chvilkovou nečitelnost mezi dvěma čteními nejde vyvolat bez načasování.

### 11.3 Výkon

SSD, 3 000 záznamů, 6 300 souborů, 2 562 MiB, vždy jeden běh. Poslední sloupec je stejný kód s vypnutým držením objektů.

| Měření | před opravou | po opravě | po opravě, bez držení |
| --- | --- | --- | --- |
| první záloha | 108 s | 158 s | 120 s |
| opakovaná záloha beze změny, rychlá | 3,2 s | 3,3 s | 3,0 s |
| opakovaná záloha s ověřením celého obsahu | 26 s | 39 s | 56 s |
| nejvyšší paměť procesu | 124 MiB | 127 MiB | neměřeno |

Rychlá záloha se nezpomalila. U zálohy s ověřením obsahu je kolísání disku větší než případný vliv držení: bez něj vyšla pomaleji. Množství přečtených dat je ve všech případech stejné.

Zvlášť se zkusilo držet otevřených 60 000 souborů najednou, tedy celý limit. Systém to zvládl, otevření trvalo 11 s.

## Stav předání

- **Hotovo:** B-01 až B-09, opravy RV-01 až RV-04 ([kapitola 10](#10-ar-07b-review-fix)) a AR08-RV-01 až RV-03 ([kapitola 11](#11-ar-09-review-fix)).
- **Rozpracováno:** nic.
- **Neověřeno:** skutečný NAS, výkon 10 000 záznamů na rotačním disku, fyzický tisk z AR-06C.
- **Známé selhání:** `--backup-v2-lab boundary`, starší a nesouvisející, viz [AR-07A](ARCHIVIST_AR07A.md), kapitola 13.5. Znovu nespuštěno.
- **Rozhodnutí:** R3 a R4 platí beze změny, R1, R2 a R5 zůstávají otevřené. Verze modulu zůstává 0.0.0, vydání nebylo schváleno.
- **`main`:** větev s ním sloučená není. Rozbor konfliktů a doporučené řešení je v [AR-08, kapitola 9](ARCHIVIST_AR08.md#10-integrace-s-main).
- **Další krok:** nezávislé review oprav z kapitoly 11, potom zkouška se skutečným izolovaným NAS.
- **Navázalo:** review skončilo GO a modul vyšel jako [Heritage 1.0.0](ARCHIVIST_AR09.md). Zkouška na skutečném NAS zbývá.
