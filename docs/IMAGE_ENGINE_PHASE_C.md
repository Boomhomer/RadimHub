# Image Converter — fáze C

Pracovní větev `feature/image-converter-0.2.0`, základ schválený commit
`477750abb57b058b8c6bac7172cffd362158db0f`. Rozsah C1–C3 je nevizuální;
fáze D vyžaduje další schválení. Image Converter i knihovna zůstávají 0.1.0.

## C1 — plán, identity, neměnná dávka

`ImageBatchRequest` zachytí vlastní ImmutableArray vstupů, absolutní cesty
a kopii nastavení včetně vnořených obrazových options. Soubory se nepřidávají
za běhu. Explicitní soubor se předá bezpečnému preflightu; složka vybírá přípony
JPG/JPEG/PNG/WebP/AVIF, volitelně rekurzivně. Přípona neurčuje skutečný kodek.
Chyba nebo zrušení plánování nepustí ani jeden výstup.

Plán nejprve otevře **všechny** zdroje pro čtení bez sdílení zápisu/smazání.
Windows FILE_ID_INFO (volume + 128bit ID) deduplikuje hardlinky i resolved
symlinky; cesty se navíc porovnávají OrdinalIgnoreCase. Uchováváme také původní
aliasy a handles jejich uzlů, včetně deduplikovaných vstupů. Fyzické identity
adresářů zabrání nekonečné rekurzi přes junction. Rekurze nevytváří nové dávky
a neotevírá pixely. Manifest a handles jsou O(N), dekódované obrazy O(pracovníci).
Default je nejvýše 20 000 zdrojů, konfigurovatelně 1–100 000; pro procházené
položky a aliasy platí další limit 8×. Nedostupný vstup bezpečně odmítne celý plán.

Výstup má tři režimy: společná složka, `Converted` vedle zdroje, nebo zachování
stromu pod vlastní jmenovkou kořene. Stejně pojmenované fyzicky různé kořeny
dostanou různé jmenovky (`photos`, `photos (2)`). Pořadí deduplikace je první
výskyt. Pořadí konverzí a čísel při souběhu není garantováno.

Bezpečnostní file API dávky podporuje **místní NTFS s case-insensitive
adresáři na Windows x64**. UNC, jiné FS, nečitelná identita a case-sensitive
adresáře se odmítnou. Toto omezení se netýká přenosného tvaru streamového API;
samotný kodek má nadále platformní omezení z B.

## C2 — fronta, publikace a TaskService

Bounded Channel má default kapacitu 8 a dva pracovníky (povoleno 1–8 a kapacita
1–256). Nativní admission z B zůstává procesově nejvýše dva. Jeden otevřený
zdroj zpracovává jeden pracovník. Producent i všichni pracovníci jsou součástí
jednoho awaitovaného Task.WhenAll. Zrušení zastaví přísun, nedokončené položky
označí Canceled, dokončené výstupy zachová. Výsledek obsahuje konkrétní stavy,
chyby, skutečné cíle, duplicity a dosažené maximum fronty/pracovníků.

Temp vzniká CREATE_NEW ve skutečném cílovém adresáři. Handle si knihovna
ponechá přes konverzi, flush i rename; cleanup vybírá **handle**, nikdy znovu
nevyhledává náhodně pojmenovaný soubor pro File.Delete. Při neúspěšném vytvoření
si nepřivlastní cizí temp. Streamové API B nadále vlastní pouze svůj spool.

Adresáře jsou připnuté proti rename/delete; reparse uzly i proti zápisu.
Používá se resolved cesta a kontrola identity skutečného parentu temp. Finální
atomický rename pracuje s vlastním handle. Výchozí Skip a Number vždy používají
rename bez nahrazení, také když cíl vznikne po kontrole. Number zkouší další
jméno a každé znovu kontroluje proti **celé** množině zdrojů. Vnitroprocesový
zámek sdílí všechny instance publisheru. File API B zůstává no-overwrite.

### Explicitní overwrite a omezení TxF

Samotný otevřený zdroj nestačí: experiment NTFS ukázal, že nahrazení jiného
hardlinku může uspět i s otevřeným originálem. Původní bajty zůstaly stejné,
ale tento postup nesplňoval požadovanou ochranu aliasu a nebyl ponechán.
Ověření identity následované obyčejným replace má rovněž časové okno.

Proto explicitní overwrite používá samostatnou transakci **Transactional NTFS
(TxF)** pro vlastní temp a namespace publikace. Před přepisem se cíl otevře
v téže transakci pro čtení + WRITE_ATTRIBUTES, čímž vznikne transakční writer
bez změny obsahu. Pod touto izolací se znovu ověří file ID a absence
reparse/directory. Vazba drží do commit/rollback i po uzavření guard handle.
Před commit se zavřou transacted handles a znovu ověří token. Závod o nový cíl
stále použije no-replace, nikoli slepý overwrite nově vzniklého odkazu.
Žádné in-place přepisování, mezera s odloženým starým cílem ani POSIX bypass.

**TxF je další platformní omezení, nikoli obecně doporučovaná nová závislost.**
Microsoft jej pro nové aplikace nedoporučuje a připouští jeho budoucí odstranění.
Při nedostupnosti/konfliktu se operace odmítne, bez nebezpečného fallbacku.
Default Skip a Number na TxF nezávisí. Pro jiné platformy nebo změnu této
podmínky je třeba samostatný návrh se stejnými garancemi; nelze pouze nahradit
TxF obyčejným File.Move(overwrite:true).

Podklady: [FILE_RENAME_INFO](https://learn.microsoft.com/en-us/windows/win32/api/winbase/ns-winbase-file_rename_info),
[transacted změny přes handle](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-setfileinformationbyhandle),
[izolace TxF](https://learn.microsoft.com/en-us/windows/win32/fileio/txf-basic-concepts),
[programování TxF](https://learn.microsoft.com/en-us/windows/win32/fileio/programming-considerations-for-transacted-fileio-),
[stav a doporučení Microsoftu](https://learn.microsoft.com/en-us/windows/win32/fileio/transactional-ntfs-portal).

Po úspěšném atomickém rename (nebo commitu u overwrite) nastal commit point;
pozdější cancel nesmí označit publikovanou položku za nedokončenou. Neslibujeme
odolnost vůči ztrátě napájení, vadnému disku, kernel ovladači ani privilegovanému
obcházení OS zámků. Testovaný nedostatek místa je izolovaná injekce Win32 112,
nikoli zaplnění systémového disku.

`ImageBatchTaskService` žije v modulu, nikoli v knihovně. Volá TaskService.Start
**před plánováním**; jeho delegát awaituje celý engine. Module lifetime žádá
o cancel přes tentýž TaskService. Výsledek dávky je dostupný i pro Failed/Canceled;
selhání položek se projeví také jako Failed v TaskService. Shutdown uzavře příjem,
žádá Cancel a čeká na skutečné dokončení. Timeout ruší pouze čekání, nedisponuje
streamy ani CTS. Dispose odmítne živou dávku. Navigace modulů práci neruší.
Shell, Core a Contracts nebylo třeba měnit. Žádné UI fáze D nepřibylo.

## C3 — ověření a vlastní review

Průběžné kontrolní body: C1 knihovna Release bez warnings; C1/C2 společně
24 skutečných scénářů včetně tří kolizních politik, symlinků, junction a rollbacku;
celá solution v Release bez warnings. Následné C3 doplňuje zátěž, rušení a regrese.
Finální ověření:

| Kontrola | Výsledek |
| --- | --- |
| Locked restore + Release solution | 0 warnings, 0 errors |
| C1/C2/C3, framework-dependent | 37/37 |
| C1/C2/C3, win-x64 self-contained, PATH pouze System32 | 37/37 |
| Regrese obrazové knihovny B | 119/119 |
| Původní service/regresní runner | 61/61 |
| Původní skutečné UI regrese | 47/47 |

Příkazy: `tests\RadimHub.ImageBatch.Tests\run-phase-c.cmd`; samostatný publish
testovacího projektu `dotnet publish tests/RadimHub.ImageBatch.Tests -c Release
-r win-x64 --self-contained true -o TestResults/image-batch/publish-c` a spuštění
jeho EXE s `PATH=%SystemRoot%\System32`. Následný locked restore/build a poslední
framework-dependent C běh zahrnují i finální kontrolu case-sensitive předků.
Výsledky a přesné logy: [evidence](evidence/image-engine-phase-c/README.md).
Regrese B a původní service/UI běh ověřovaly stejnou funkční implementaci;
poslední zpřísnění kontroly předků a odmítnutí Start po Dispose ověřily oba
finální C běhy. Žádný test nepracoval s osobními fotografiemi.

### Konkrétní bezpečnostní důkazy

- Stejné source/case aliasy, hardlinky, reálný symlink, output junction
  a rekurzivní junction cyklus: původní bajty zůstaly stejné, fyzický zdroj
  se zpracoval jednou. V dávce `input/x.png` + `out/x.png` nelze přepsat
  druhý vstup prvním výsledkem. Skip/Overwrite vrátí SourceDestinationConflict;
  Number najde jiné bezpečné jméno. Uložené SHA-256 před/po jsou v JSON.
- 12 současných dávek na jedno jméno: Skip přesně **1 complete + 11 skipped**;
  Number **12 complete / 12 různých souborů**; Overwrite **12 complete / 1
  finální soubor**. Každý finální soubor se znovu skutečně dekódoval.
- Řízený pokus o výměnu cíle za hardlink **po** ověření identity: transakční
  vazba odmítla externí unlink. Zdrojový SHA-256 zůstal stejný. Nový cíl
  vzniklý souběžně v no-overwrite režimu zůstal bajtově zachovaný.
- Reálný output junction nepřipustil otevření pro reparse mutation ani rename
  během publikace. Zdroje a jejich rodiče nepřipustily zápis/rename při práci.
- Simulovaný částečný write, Win32 disk-full 112, flush failure, corrupt input,
  skutečná ACL a read-only cíl: původní source i starý target zůstaly zachované,
  owned temp se uklidil. Také po izolovaném rename **před commitem** vyvolané
  I/O selhání nebo cancel provedly rollback na přesný původní target hash.
- Gated native decode a skutečný AVIF encode progress callback: TaskService
  Stop s timeoutem 40 ms vrátil false, úloha zůstala **Running**, Completion
  a IsQuiescent zůstaly nehotové. Po uvolnění native brány teprve skončil
  cleanup, úloha přešla na **Canceled** a source šel otevřít exkluzivně.
  Stejné čekání bylo ověřeno pro skutečný částečný výstupní zápis.
  Encode callback je podporovaná progress hranice; nejde o prokázání konstantní
  latence uvnitř opaque libheif/aom volání.
- 100 položek s pracovníkem 1/frontou 1 a cancel při třetí publikaci:
  přesně **2 complete + 98 canceled**, dva hotové soubory zůstaly.
- Zátěž **2 000 samostatných zdrojů / 2 000 znovu dekódovaných výsledků**:
  poslední běh 23,269 s, peak active **2**, peak queued **3** při limitu 3,
  všechny source hashe stejné. Working set před/po 78 082 048 / 88 879 104 B,
  celoživotní peak procesu 101 416 960 B. Handles 388 → 392; tento orientační
  údaj zahrnuje runtime, není samostatným důkazem nulového native leaku.
  Přímé důkazy uvolnění: source directory šel přejmenovat, admission opět 2,
  owned spools/cache prázdné a žádné `.radimhub-*.tmp` ve fixture. Publish běh
  zopakoval stejnou zátěž se stejnými mezemi. Nejde o benchmark velkých fotek
  ani tvrdou paměťovou garanci procesu.

### Vlastní code review

Prošel jsem plánování/částečné selhání, source/alias lifetime, cestu přes
reparse předky, přechody temp → commit/rollback, producer/worker fault,
pozdní cancel a všechny větve shutdown/dispose. Opravy z průběžného review:

1. Zámek konkrétního target namespace nahradil nedostatečný check-then-replace;
   žádný fallback na obyčejné přepsání. Transacted target se znovu kontroluje
   podle ID i reparse atributů, po close zůstává izolace do commitu.
2. Připnutí a kontrola všech case-sensitive předků, kontrola skutečného parent
   ID dočasného souboru, uzavření handle i při neúspěchu kontroly pin uzlu.
3. Zákaz dalšího Start i přes uchovaný adaptér po Dispose; timeout neoznačuje
   práci za skončenou. Všechny worker/producer chyby nejprve awaitují ostatní.
4. Native encode test odhalil chybějící obnovení progress monitoru po předchozích
   operacích; monitor se před encode znovu připojí. Regrese B zůstala 119/119.
5. Testovací cleanup nikdy nesleduje junction do cíle. Testy rozlišují reálné
   OS aliasy/ACL/TxF od injekce disk-full a nevyvozují hard latency limit.

Shell, Core, Contracts, Rozcestník, artwork a Directory.Build.props mají proti
schválené B nulový diff. `main` zůstává
`97db00735d51c5389ed00b70dabe4941acd17333`. Žádná verze se nezměnila.
Gate C: implementace, testy a vlastní review dokončeny pro samostatný commit a push;
**po C zastavit, D nezačínat bez dalšího schválení**.

### Trvalá distribuční podmínka

LGPL závazky a odpovídající zdrojový companion z B zůstávají otevřenou podmínkou
distribuce: [distribuční dokument](IMAGE_PROCESSING_DISTRIBUTION.md).
Změněný hash původního DLL ověřil pouze možnost náhrady souboru. **Nejde
o nezávislý native rebuild ani ověření relinku upravené LGPL komponenty.**
Fáze C nepřidává kodek, nemění balíček ani nepovažuje tuto podmínku za uzavřenou.
