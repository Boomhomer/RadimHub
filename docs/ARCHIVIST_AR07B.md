# AR-07B – Verzovaná záloha a bezpečná obnova originálů

Schválené zadání: „AR-07B, Revize 2“ z 20. 12. 2026. Navazuje na [AR-07A](ARCHIVIST_AR07A.md), která má po cíleném nezávislém review GO (nálezy RV-01 až RV-04 uzavřené). Vydání ani AR-08 součástí nejsou.

**Stav: rozpracováno.** Průběh je v kapitole [Stav předání](#stav-předání).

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
3. Záloha získá zámek úložiště a kopíruje. Katalogy ani okno nic nedrží.
4. Archiv se ověří znovu. Pod bránou a `Hold` se porovná otisk, kořeny, deník a úplný nový seznam zdrojů s náhledem. Teprve potom se pod týmž držením přejmenuje manifest na konečný název.

Pořadí zámků: zámek úložiště → brána hostitele → tah katalogů → soubory. Zámek úložiště je otevřený popisovač bez sdílení zápisu, ne existence souboru. Po pádu ho uvolní systém nebo server; podle stáří se nikdy nepřebírá. Soubor nese operaci, počítač a čas.

### 3.5 Hashování

Místní index (`media-index.json` v datech modulu, mimo Backup V2) ušetří čtení jen tehdy, když platí vše:

- souhlasí kořen, cesta, délka, čas změny, čas změny záznamu (NTFS ChangeTime) i identita souboru,
- disk je NTFS nebo ReFS, jinak se hashuje vždy,
- oba časy jsou aspoň 2 s před okamžikem indexace a nic z toho neleží v budoucnosti.

Objekt z rychlého běhu se kontroluje jako běžný soubor na správné cestě se správnou délkou. To není ověření obsahu. To dělá „Ověřit úložiště“ a každá obnova.

### 3.6 Obnova

1. Náhled ověří manifest, dostupnost objektů, prázdné a oddělené cíle, místo podle svazků a u koordinované obnovy archiv, úplnost a deník R3.
2. Soubory se zapíší do `.radimnexus-obnova-<operace>` uvnitř cíle (vedle nich kopie manifestu, aby úklid poznal vlastní soubory i bez úložiště), ověří se SHA-256 čteného objektu i zapsaného souboru a nastaví se čas.
3. Až jsou hotové všechny cíle, přesunou se položky na konečné místo bez přepisování. Pracovní složka zmizí jako poslední, takže její přítomnost znamená nedokončenou obnovu.
4. Rozdělaná obnova je zapsaná v místním nastavení, jde dokončit nebo uklidit.
5. Koordinovaná obnova pak čeká na obnovu katalogu stávající cestou Backup V2. Po restartu se ověří otisk a soubory a uživatel potvrdí nové složky.

### 3.7 Limity

Nejvýš 200 000 souborů a 20 000 výjimek v jednom snapshotu, manifest do 256 MB, relativní cesta do 1 024 znaků. Cíl obnovy musí být na místním pevném disku, protože jinam Archivist složku médií nepřipojí. Archiv Backup V2 musí ležet na místním NTFS, to je stávající omezení Backup V2.

## Stav předání

**Rozpracováno, není to dokončená etapa.** Projekt jde sestavit. Zálohu ani obnovu médií zatím nejde spustit z aplikace, chybí rozhraní.

| Blok | Stav |
| --- | --- |
| B-01 | hotovo |
| B-02 až B-05, datová vrstva | hotovo: režim, rozsah, úplná a neúplná záloha, úložiště, párování, index, úplná kontrola |
| B-06 obnova, datová vrstva | hotovo: obnova do nových složek, dokončení a úklid přerušené obnovy, připojení po obnově katalogů |
| B-07 rozhraní | zbývá, včetně vytvoření čerstvého archivu v průvodci |
| B-08 | zbývá výkon, mutační ověření, regrese modulu a Backup/Restore |
| B-09 | zbývá |

Testy (Release, `RadimHub.Archivist.Tests`): celá datová sada po B-05 197 PASS, 0 FAIL, 0 SKIP. Po B-06 všech 28 testů AR-07B PASS; celá sada se s nimi ještě neopakovala. Úložiště na síťové cestě je ověřené jen přes místní sdílení téhož počítače; fyzický NAS **NOT RUN**.

Na jiném počítači je potřeba nové sestavení. Další krok: B-07.
