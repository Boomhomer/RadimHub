# RadimHub – Archive Tool Lite (RH-048) a budoucí formát RHA (RH-049)

**Schválené rozhodnutí pro Singularity 1.0 (RH-048)**

Pouze ZIP/ZIP64, Store a Deflate v .NET 10. Úrovně Bez komprese, Rychlá,
Normální (výchozí) a Vysoká. Bez přepisu, šifrování, multipart, SFX a editace.
[AT-A](SINGULARITY_AT_A.md) odhalilo mezery v integritě, vynucení limitů a licencích.
Schválené [AT-B](SINGULARITY_AT_B.md) (B1 + B2) zavádí jediný vlastní preflight, ověřené
čtení/tvorbu ZIP a bezpečnou extrakci se stagingem a dávkami.
Schválené [AT-C](SINGULARITY_AT_C.md) včetně AT-C-REVIEW-FIX dokončilo nativní modul `RadimHub.ArchiveTool`
(4 stránky, profily, Backup V2, procedurální artwork, průběžný žurnál zotavení v2, zdokumentované `AT-B-RV-02`).
**RH-048 je vydáno 20. 12. 2026 jako Singularity 1.0.0** (`RadimHub.ArchiveTool` 1.0.0, `RadimHub.ArchiveProcessing` 1.0.0, Shell 0.14.0) a sloučeno do `main`.
Původní širší matice, další providery, jejich ovládání a testy v následujícím návrhu
jsou odloženy. Toto rozhodnutí má přednost před historickými body včetně § 9 a § 12.
Případné další formáty či rozšíření vyžadují samostatný požadavek a schválení.
**Pracovní větev (návrh):** `feature/archive-tool-lite`  
**Cílový dokument repozitáře:** `docs/ARCHIVE_TOOL_LITE.md`  
**Platforma:** Windows x64, .NET 10, WinForms, portable distribuce RadimHubu.  
**Vazby:** RH-048, RH-050 (Storage/Profiles/Backup), RH-045 (pojmenování), RH-011 (úlohy). RH-049 (RHA) je zdokumentovaný odložený experiment; viz sekce 11. Není součástí implementace Lite.

## 1. Účel, kontext a hranice

Přidat komprimační modul pro běžné pracovní dávky, prohlížení a bezpečné rozbalování archivů. Nemá nahrazovat všechny specializované funkce WinRARu nebo 7-Zipu. Prioritou je spolehlivost, přehledné ovládání, automatizace opakovaných postupů a přenositelnost bez instalace, administrátorských práv, systémového PATH nebo povinného síťového připojení.

Podkladem je `docs/ROADMAP.md` na main, zejména RH-048/049, `docs/ARCHITECTURE.md`, `docs/MODULE_DESIGN_GUIDELINES.md`, `AGENTS.md` a stávající modulový kontrakt. V prosinci 2026 jsou Storage, Profiles a Backup v pracovní větvi RH-050, nikoli automaticky dostupné v main. Integrace s nimi se provede až po schváleném sloučení jejich etapy a kontrole aktuálního API. Nezavádět paralelní infrastrukturu.

### Rozsah Lite

- Vytvořit archiv ze souborů a adresářů, zachovat relativní strukturu a prázdné adresáře v podporovaných formátech.
- Rozbalit celý archiv, několik archivů nebo vybrané položky.
- Prohlížet obsah a základní metadata bez zápisu do aktivního cíle.
- Ověřit integritu, rozlišit skutečně ověřená data od formátů bez datového kontrolního součtu.
- Přetahování souborů a složek, pracovní seznam, výstupní adresář, dávky, úroveň komprese, volba konfliktů a samostatné pracovní profily.
- Průběh, zrušení, výsledek jednotlivých úloh, otevření výsledného umístění.

**Mimo první verzi:** RAR zápis; RHA (samostatný budoucí projekt podle sekce 11); šifrování a zadávání hesel (rozpoznat chráněný archiv a srozumitelně odmítnout); vícedílné archivy; editace existujícího archivu; SFX; integrace do kontextového menu Průzkumníku; automatické mazání originálů; automatická rekurzivní extrakce archivů v archivech; záchrana poškozených archivů; zachování ACL, NTFS ADS, hardlink/symlink/reparse topologie; cloudové zdroje, sledované složky a workflow orchestrace. Případné rozšíření samostatným požadavkem.

## 2. Původní matice formátů a schopností (pro 1.0 platí jen ZIP)

Cílová matice, ne výsledek hotových testů. AT-A ověří každý řádek a příslušnou variantu enginu; UI ukazuje pouze potvrzené schopnosti.

| Formát | Přípona | Vytvořit | Číst seznam | Rozbalit | Poznámka |
|---|---|---|---|---|---|
| ZIP | .zip | Ano | Ano | Ano | Standardní DEFLATE/Store, ZIP64; další metody pouze po kvalifikaci |
| 7Z | .7z | Ano | Ano | Ano | LZMA2 preferováno; čtení solidních archivů, zápis solid pouze pokud ověřen |
| TAR | .tar | Ano | Ano | Ano | Nekompresní kontejner, PAX/UTF-8; bez speciálních typů souborů |
| TAR.GZ | .tar.gz, .tgz | Ano | Ano | Ano | TAR + GZIP/DEFLATE |
| TAR.BZ2 | .tar.bz2, .tbz2 | Ano | Ano | Ano | TAR + BZIP2 |
| TAR.XZ | .tar.xz, .txz | Ano | Ano | Ano | TAR + XZ/LZMA2 |
| TAR.ZST | .tar.zst, .tzst | Ano | Ano | Ano | TAR + Zstandard |
| GZIP | .gz | Ano | Jeden soubor | Ano | Jeden soubor na výstup, ne více souborů v jedné dávkové položce |
| RAR | .rar | Ne | Ano | Ano | RAR4/RAR5, včetně ověřených solidních archivů |

Detekce podle obsahu/signatur a parseru, přípona je nápověda. U GZIP nejprve rozlišit případný TAR uvnitř; pojmenování nesmí samo rozhodnout. Neznámé metody, multipart, šifrování, nestandardní/sparse záznamy, nejednoznačné či nebezpečné cesty hlásit samostatně. U TAR.GZ/BZ2/XZ/ZST je prohlídka a výběrová extrakce potenciálně sekvenční a drahá. Neuvádět vymyšlenou velikost komprese jednotlivých položek ani procento, které engine nemůže zjistit. GZIP s více členy: podporu rozhodne prototyp, jinak explicitní odmítnutí; nikdy potichu nevynechat zbývající data.

## 3. Technologická rešerše a rozhodnutí AT-A

Stav dokumentace zkontrolován 2. 12. 2026; žádný engine zatím nebyl sestaven ani benchmarkován v RadimHubu.

| Kandidát | Pokrytí a výhody | Rizika / ověřit |
|---|---|---|
| .NET `System.IO.Compression`, `System.Formats.Tar` | ZIP, GZIP, TAR; standardní runtime API, minimum nových závislostí | Chybí plné pokrytí RH-048, CRC chování a velké archivy ověřit; vlastní bezpečné streamování |
| SharpCompress 0.50.12 (kandidát k připnutí) | Spravované .NET 10; ZIP/TAR/GZIP/BZIP2; RAR čtení; nově 7Z zápis LZMA/LZMA2 v nesolidním režimu; Zstandard stream | TAR.ZST přímý writer v dokumentaci chybí, lze prověřit TarWriter nad Zstandard streamem; XZ zápis chybí. Ověřit solidní RAR/7Z, ZIP64, paměťové limity a CRC. Dokumentace master není zárukou přesného NuGet buildu. |
| Oficiální 7-Zip, lokální CLI nebo DLL | Široká interoperabilita, kvalitní LZMA2/solidní komprese; RAR čtení | Rozdíl mezi plnou konzolovou variantou a omezenou 7za/7zr; neodvozovat TAR.ZST zápis bez zkoušky; LGPL a unRAR omezení, zdrojové a redistribuční povinnosti; nativní balení, procesový dohled |
| libarchive (nativní) | Dokumentace uvádí 7Z čtení/zápis, RAR čtení, XZ/Zstd filtry oběma směry | Windows x64 build a všechny přibalené kodeky, licence celé dependency closure, spolehlivá správa P/Invoke a nativních chyb |

Doporučení: nejdříve prověřit jednotný libarchive provider a spravovanou alternativu (.NET/SharpCompress) s úzkým doplněním nepokrytého XZ; 7-Zip jako referenční interoperabilní nástroj a případný provider. Výběr podle měřitelných výsledků, nikoli podle počtu formátů v README. Neintegrovat tři celé enginy zbytečně. Přednost má minimum produkčních závislostí, úplná kvalifikace formátů, streamové API s bezpečnou kontrolou jednotlivých výstupů, robustní zrušení a licenční přijatelnost. Pokud jediný kandidát nepokryje bezpečně všechny řádky, navrhnout minimální kombinaci nebo požádat o změnu rozsahu. Zvolit konkrétní release a hash/lockfile až po ověření.

**Zdroje:**

- SharpCompress – https://www.nuget.org/packages/SharpCompress/0.50.12 ; https://github.com/adamhathcock/sharpcompress/blob/master/docs/FORMATS.md
- Microsoft – https://learn.microsoft.com/en-us/dotnet/standard/io/zip-tar-best-practices ; https://learn.microsoft.com/en-us/dotnet/api/system.formats.tar.tarfile?view=net-10.0
- 7-Zip – https://www.7-zip.org/ ; https://www.7-zip.org/download.html ; https://www.7-zip.org/faq.html ; https://github.com/ip7z/7zip
- libarchive – https://github.com/libarchive/libarchive ; https://github.com/libarchive/libarchive/wiki/LibarchiveFormats
- Zstandard C# alternativa – https://github.com/oleg-st/ZstdSharp (pouze pokud se prokáže potřeba).

AT-A musí pořídit evidenci přesných verzí, zdrojů, hashů a licencí všech přímých i tranzitivních nativních/spravovaných součástí; zahrnout notice, zdrojové a případné relinkovací povinnosti, distribuční scénář, známé bezpečnostní problémy a plán aktualizací. Žádné automatické stahování binárek při spuštění modulu. Nepoužívat instalovaný systémový 7z.exe/tar.exe jako skrytou závislost. Licenční závěr předložit ke schválení; tento dokument není právní posudek.

## 4. Architektura a integrace

Navrhované projekty (názvy upřesnit po auditu):

```
RadimHub.Shell
  -> src/Modules/ArchiveTool/RadimHub.ArchiveTool.csproj
       -> RadimHub.Contracts, RadimHub.Controls
       -> RadimHub.ArchiveProcessing
       -> schválené Profiles / Storage / Backup adaptéry
RadimHub.ArchiveProcessing (net10.0, bez WinForms)
  -> vybraný provider / případný izolovaný worker
  -> vlastní bezpečnostní a I/O politika
 tests/RadimHub.ArchiveProcessing.Tests
 tests/RadimHub.ArchiveTool.Tests (pouze potřebné UI/integrace)
```

- Stabilní ID `ArchiveTool`, schválený zobrazovaný název: „Singularity“ (české funkční popisky). Modulový popis „Komprese a správa archivů“. Verze z assembly, API 1 zachovat, explicitní registrace v Shellu. Nevytvářet závislost enginu na Shellu ani jiném modulu.
- Engine vlastní typované modely `ArchiveFormat`, `ArchiveCapabilities`, `ArchiveCreateRequest`, `ArchiveExtractRequest`, `ArchiveInspection`, `ArchiveEntryInfo`, `ArchiveJobResult`, `ArchiveProgress` (názvy návrhové). 64bitové velikosti, neměnné snapshoty nastavení. Každý provider deklaruje schopnosti a omezení; registry nesmí tvrdit, že každý provider umí všechno.
- Úzké rozhraní provideru pro detekci, enumeraci, čtení/dekódování položek, zápis, integritu a případné limity. Sdílená vrstva vlastní mapování cest, konflikty, limity, plán, publikaci a výsledky. Preferovat zápis dekódovaných dat do námi kontrolovaných streamů; nepoužívat nekontrolované `ExtractAll` na uživatelský cíl.
- Operace plně evidovat přes `ModuleContext.Tasks` / `ITaskService`; Task musí reprezentovat celou životnost práce včetně cleanupu, ne pouze spuštění procesu. UI aktualizace na UI vlákně; přepnutí modulu nezruší úlohu, shutdown respektuje životnost a dokončení. Reuse existujících Controls, FileNaming (jen pro skutečně sdílenou schopnost, ověřit rozsah a kontrakt), Storage a Profiles. Žádný nový globální scheduler.
- Preferovat jeden aktivní archivní job současně (vnitřní paralelismus kodeku dle schopností), dávkovou frontu sériově; neblokovat UI. Pokud decoder neposkytuje spolehlivé limity/cancellation nebo je nativní práce nebezpečná v procesu Shellu, prověřit izolovaný worker v duchu existujícího XML workeru. Worker není OS sandbox; nepoužívat neověřený backend pro extrakci nedůvěryhodných dat. Případný CLI bez shellu (`UseShellExecute=false`, `ArgumentList`, ověřená absolutní cesta binárky, žádná uživatelská raw flags; odmítnout nebezpečné response-file/switch interpretace), dohled nad celým procesovým stromem, bounded log, čekání na exit a cleanup. Nečíst lokalizovaný text CLI jako jediný zdroj bezpečnostních rozhodnutí.
- Dlouhá operace je zrušitelná v deklarovaných mezích. Pokud solidní decoder uvnitř pracuje bez možnosti bezpečně přerušit, musí prototyp doložit skutečné chování a UI nesmí falešně tvrdit „zrušeno“ před skončením.

### 4.1 Technologická návaznost na Backup V2 (schváleno 9. 12. 2026)

Singularity je schválený zobrazovaný název Archive Toolu podle RH-066; technické ID ArchiveTool a dosavadní produktový rozsah RH-048 zůstávají. [Backup Format V2](BACKUP_FORMAT_V2.md) bude samostatná systémová služba pro ZIP/ZIP64 zálohy s vlastním manifestem, integritou a transakční obnovou. Není předpokladem zahájení Singularity a nesmí záviset na jeho UI ani modulech.

Při AT-A načíst aktuální stav SPB-V2, posoudit společné nízkoúrovňové mechanismy ZIP/ZIP64, streamování, limity, bezpečné čtení a validaci položek, integritu a kompresní volby. Převzít pouze skutečně vhodný kód a doložené důkazy; kvalifikovat obecné cizí archivy nezávisle na formátu záloh. Pokud Backup V2 vznikne dříve, může jeho vhodná infrastruktura tvořit základ ZIP provideru Singularity. Pokud ne, nevytvářet umělou blokující závislost.

Předběžná architektura § 4 počítá s RadimHub.ArchiveProcessing; RadimHub.Archiving je alternativní pracovní název potenciální společné UI-nezávislé knihovny, nikoli další schválený projekt. O vlastnictví, rozhraní a případném vyčlenění rozhodnout až při doloženém druhém konzumentovi. Zabránit paralelním implementacím stejné schopnosti, ale nepřesouvat do obecného enginu doménové kontrakty Backup/Restore, plánování záloh, retenci nebo logiku obnovy. Nevytvářet spekulativní vrstvy, nezavádět další formáty do SPB-V2 a neměnit bezpečnostní požadavky RH-048. Otevření ZIP zálohy jako běžného archivu není aplikace ani validace její obnovy.

AT-A zachovává vlastní capability matrix a bezpečnostní kvalifikaci; podle AGENTS.md převzít pouze doloženě stále platné testy a měření. Případná změna sdíleného kódu vyžaduje relevantní regresi Backup V2. RHA zůstává oddělený odložený experiment. Beze změny priorit, RH-ID, rozsahu Lite a bez zahájení implementace.

## 5. Produktový workflow

### Komprimovat

1. Přidat soubory/složky (dialog nebo drag & drop), zobrazit vstupy, počet, známou velikost, kořenovou strukturu a případné konflikty. Enumerace mimo UI; ignorování chyb nesmí být tiché. Nezahrnovat výstup do vlastního archivu, neduplikovat překryté kořeny. Reparse pointy standardně nepřecházet.
2. Zvolit profil, formát, úroveň, režim dávky a výstupní složku/název. Výchozí ZIP + normální komprese. Zachovat názvy a relativní cesty; výběr složky zachová její název jako kořen, případná volba „Pouze obsah složky“ musí být explicitní. U více vstupů z různých kořenů nikdy neukládat absolutní cesty.
3. Režimy: jeden společný archiv ze všech vstupů, samostatný archiv pro každou přidanou složku/soubor. U GZIP pouze druhý režim a pouze soubory. Náhled plánovaných výstupů a konfliktů; formát určuje příponu.
4. Zapsat do vlastního unikátního temp, uzavřít codec, ověřit dle zvoleného režimu a publikovat bez kolize. Po úspěchu ukázat počet položek, vstupní/výstupní bajty, ušetřené místo (může být záporné), čas a otevření výsledku.

### Rozbalit

1. Přidat jeden nebo více archivů; zjistit skutečný formát a schopnosti. Výběr cíle: vedle archivu do složky stejného názvu (výchozí), nebo vlastní složka. Pro více archivů samostatné podsložky (výchozí). Nezapínat extrakci přímo do existujícího adresáře bez explicitní volby.
2. Zkontrolovat položky, cílové cesty, známé velikosti, limity a konflikty před zahájením. Při sekvenčním formátu ověřit celý stream v izolovaném stagingu před publikací.
3. Rozbalit do privátního stagingu na cílovém ověřeném lokálním svazku. Každý zápis přes námi schválený relativní název a bezpečně otevřený nový soubor. Kontrola skutečně vyprodukovaných bajtů, nejen deklarovaných velikostí.
4. Preferovat publikaci celé nové složky jedním přesunem bez přepsání; existující složku lze řešit bezpečným přidáním po položkách pouze pokud je kvalifikován postup, s přesným reportem dílčích výsledků. Základní režimy konfliktů: nepřepisovat (výchozí), přejmenovat/číslovat, přeskočit s reportem. Explicitní přepsání pouze pokud je v AT-B bezpečně kvalifikováno: ověřený nový obsah, kontrola identity/revize cíle a možnost zachování původního; jinak nepřidávat do UI. Nikdy automatické mazání jiných souborů. Výsledek nemusí být atomický pro více archivů/položek, nesmí se tak prezentovat.

### Prohlížet

- Jeden aktivní archiv; navigace ve virtuálním stromu složek, breadcrumb, tabulka s filtrem a multi-select. Sloupce Název, Typ, Velikost, Komprimovaná velikost (pokud dostupná), Datum změny, Cesta, Stav. Souhrn počtu souborů/složek, velikosti a formátu. Nepřístupná metadata označit „—“. Strom/table virtualization nebo stránkování pro velký počet položek.
- Akce „Rozbalit vše“, „Rozbalit vybrané“, „Ověřit archiv“, „Otevřít umístění archivu“. Žádné automatické otevření souboru z archivu (aktivní obsah), dvojklik složky naviguje. Čtení i filtr nezapisují do cílových dat. U solidních archivů výběr může vyžadovat dekódování předchozích položek, započítat i tuto práci do limitů.

### Ověřit integritu

- Přidat jeden nebo více archivů. Přečíst a dekódovat celé podporované datové streamy do omezeného nulového sinku; kontrolovat CRC/checksum/format validitu skutečně zvoleným backendem. Výsledky: ověřeno (pokud má formát datovou integritu a ověřena), čitelné bez datového checksumu (např. prostý TAR), poškozeno, nepodporováno, šifrováno, překročen limit, zrušeno. Hash celého archivu volitelně jako identifikátor; samotný SHA-256 bez referenčního hashe není ověřením původnosti ani obsahu. Nevytvářet výstupy.

## 6. Nastavení, kompresní úrovně a profily

Společná UX stupnice: Bez komprese, Rychlá, Normální (výchozí), Vysoká, Maximální; dostupné hodnoty závisí na formátu. TAR nemá úroveň. Mapování jednotlivých providerů se doloží v AT-A; nevydávat 0–9 nebo 0–100 za univerzální parametr. Příklady možných mapování (ne garantované): DEFLATE 0/1/6/8/9, LZMA2 dostupné presety provideru, Zstd ověřené rychlé/střední/vyšší hodnoty, BZIP2 ověřené blokové parametry. Nevystavovat „bez komprese“, pokud daný kompresní wrapper takový režim reálně nemá. LZMA2 dictionary/threads jsou pokročilé nastavení až pokud kvalifikováno a respektuje RAM budget. Komprese již komprimovaných JPEG/MP4 často přinese malou úsporu; nevyžadovat heuristiku v Lite.

Profily RH-050, rodina např. `ArchiveTool/compression`, případně `ArchiveTool/extraction` pro opakované volby. Žádné ukládání vstupního seznamu do profilu. Payload verze 1: formát, úroveň, režim dávky, zachování kořenů, výstupní režim a volitelná cesta, šablona názvu a konflikt policy, validované parametry provideru, volba ověřit po vytvoření. Extrakční profil: cílový režim, podsložka, konflikt policy; bezpečnostní minima nelze profilem vypnout. Výchozí a poslední aktivní profil, CRUD, explicitní uložení, označení změn, individuální import/export z RH-050. Tovární příklady (neuživatelské): „Běžný ZIP“, „Rychlá komprese“, „7Z – maximální úspora“ (jen je-li kvalifikováno), „TAR.ZST – rychlý archiv“.

Výchozí jméno pro jeden vstup jeho basename; pro více vstupů `Archiv_yyyyMMdd_HHmmss` (místní čas). Příponu přidat přes formát bez zdvojení. Rozšíření přes schválenou sdílenou pojmenovací službu, pokud podporuje archivní scénář. Výstupní cesta nesmí být zdrojový soubor, vlastní datové soubory aplikace ani staging jiného jobu.

Přenosná globální záloha zahrne pouze uživatelská nastavení, uložené profily a případně bezpečné preference UI (s přemapováním typovaných cest), nikoli archivy, originály, dočasné soubory, historii úloh ani secrets. Modul musí být součástí default registry RH-050 bez změny formátu Shellu. Údaje z neznámých verzí nesmí být potichu přepsány. Pokud RH-050 nebude v main připravené, integraci odložit; neimplementovat jeho kopii.

## 7. Bezpečnostní model (nepodléhá uživatelskému vypnutí)

| Riziko | Povinné chování |
|---|---|
| Zip/Tar Slip, absolutní cesty, UNC, `..` | Validovat každou položku i po normalizaci, odmítnout únik z kořene, nepoužívat prefix porovnání bez hranice segmentu. |
| Windows názvy a aliasy | Odmítnout device/drive cesty, ADS `:`, rezervované CON/PRN/AUX/NUL/COM/LPT (i s příponou), koncové tečky/mezery, NUL a zakázané znaky; kontrolovat case-insensitive kolize, soubor vs složka, normalizační aliasy. Nepoužívat tichou sanitizaci, která změní identitu. |
| Symlink/hardlink/junction/reparse, speciální typy TAR | Nevytvářet ani nenásledovat. Odmítnout nebezpečný archiv před publikací. Zkontrolovat komponenty cílové cesty a identitu kořene, chránit privátní staging; pouhá kontrola předem není ochrana proti aktivnímu přesměrování. Kde nelze prokázat bezpečné otevření/publikaci, selhat. |
| Dekompresní bomby | Limity položek, délky cesty, velikosti metadat, skutečných dekódovaných bajtů, poměru a zdrojů; kontrolovat i nevybrané mezikroky solidních archivů. Žádná automatická rekurze. U neznámých velikostí uplatnit runtime budget. |
| CRC a poškození/truncation | Plně dokončit čtení a validaci codec streamu; nepřijmout dílčí výsledek jako úspěch. |
| Nedostatek prostoru / změna vstupu | Preflight dostupných bajtů a průběžná kontrola I/O, zachovat originály, hlásit změnu zdroje z otevřeného handle/metadat; tam, kde snapshot není zaručen, výslovně zdokumentovat omezení. |
| Kolize a cizí soubory | Výchozí no-overwrite; při publikaci znovu kontrolovat, nepřepisovat soubor vzniklý mezitím. Žádné rekurzivní mazání nedůvěryhodného cíle. |
| Dočasná data a pád procesu | Vlastní unikátní staging s evidencí vlastnictví. Cleanup pouze vlastních artefaktů s ověřeným kořenem a identitou. Při nejistotě ponechat data a ohlásit. Po pádu nikdy nehromadně nečistit cizí temp. |
| Nativní decoder / chybná CLI data | Bezpečnostní release, kontrola vstupů, omezený worker/proces tam, kde potřeba, žádné implicitní stahování ani spuštění rozbaleného obsahu. |

Navržené počáteční limity pro prototyp: 100 000 položek/archiv, hloubka cesty 64 segmentů, metadatový budget 64 MiB, rozbalený součet 100 GiB, jednotlivý soubor 32 GiB, poměr 1000:1 jako varovný/průběžný stop podle doložené politiky a minimálního absolutního prahu. Hodnoty nejsou výsledkem měření ani definitivní produktový limit. AT-A musí ověřit, že knihovna umožňuje brzdit práci **před** neomezenou alokací/dekódováním; header metadata a dictionary velikosti jsou také nedůvěryhodné. Navrhnout pevná bezpečnostní maxima, případné schválené zvýšení operačního rozpočtu pro legitimní velký archiv a jasný report. RAM budget a CPU paralelismus odvodit z prototypu; neplést velikost archivu s paměťovou spotřebou. Kde nelze limity vynutit, daný formát/provoz nepovolit. Lokální NTFS je první kvalifikovaný cíl; UNC/SMB/OneDrive jsou samostatná kvalifikace, bezpečný lokální staging/publikace nebo explicitní odmítnutí, pokud záruka není dostupná. Nepředpokládat stejné chování atomických přesunů na všech svazcích.

## 8. Uživatelské rozhraní

Použít sdílený design. Navržený akcent **modrá** (Dark #60A5FA, Light #1D4ED8, doplňková kresba Dark #BFDBFE/Light #1E40AF), před implementací ověřit kontrast skutečné palety. Motiv: několik vrstev dokumentů vstupujících do archivačního boxu se zipem. Jedna geometrie pro Hero/Background/Compact, `ModuleIdentity` + `ModuleArtworkDrawing` v `src/Shared/VisualIdentity/`; žádné externí artwork balíčky. Sidebar 232 logických px, artwork 112 px, položky 42 px, ostatní tokeny podle standardu. Akcent pouze na funkční prvky, light/dark, focus a klávesnice.

Navržená navigace: Komprimovat / Rozbalit / Prohlížeč / Ověřit. Lokální nastavení a správa profilu v příslušném pracovním toku; žádné duplicitní centrální nastavení. Průběh úloh napojit na stávající stavový panel, lokálně zobrazit detail aktivní dávky a poslední výsledky; persistentní historie až se společným RH-039.

```
┌───────────────┬──────────────────────────────────────────────────────────┐
│   artwork     │ Komprimovat                  Profil [Běžný ZIP  ▾] [⋯]  │
│ Archive Tool  │ [Přidat soubory] [Přidat složku] [Odebrat] [Vyčistit]      │
│               │ ┌──────────────────────────────────────────────────────┐ │
│ Komprimovat   │ │ Název         Typ      Velikost      Cesta     Stav  │ │
│ Rozbalit      │ │ ...                                                  │ │
│ Prohlížeč     │ └──────────────────────────────────────────────────────┘ │
│ Ověřit        │ Formát [ZIP ▾]  Úroveň [Normální ▾]  Režim [Společný ▾] │
│               │ Výstup [vedle vstupu / vlastní cesta ...] [Procházet]    │
│               │ Název [Archiv_...]    Konflikt [Nepřepisovat ▾]          │
│               │ [✓] Ověřit po vytvoření        [Spustit kompresi]        │
│               │ Průběh, počet položek, bajty, zrušení, výsledek           │
└───────────────┴──────────────────────────────────────────────────────────┘
```

UX: přetažení souborů archivů rozpozná typ a nabídne vhodnou akci, nepřepne automaticky destruktivní workflow; volby jsou uzamčeny pro běžící snapshot, další koncept lze upravit bez vlivu na job. Chyby vedle konkrétní položky a krátký souhrn, nezobrazovat tajné hodnoty v logu. Progress procenta jen když má známý jmenovatel, jinak neurčitý; fáze Skenování / Komprese / Ověření / Publikace. Zrušení dostupné jen dokud úloha skutečně běží. Minimum dialogů; rozšířená nastavení pouze pro kvalifikované parametry. Prohlížeč: strom vlevo v pracovní ploše, tabulka vpravo, breadcrumb a filtr nahoře, akce pod/nad gridem podle stávajících UI vzorů. Při změně motivu zachovat stav.

## 9. Implementační plán a akceptace

Roadmapa obsahuje AT-A až AT-C, navrhuji čtyři samostatně předatelné bloky: AT-A, AT-B1, AT-B2, AT-C. Každý blok končí review, nikoli automatickým startem dalšího. Pokud je bezpečnostní rozsah větší, rozdělit AT-B2 nebo AT-C jen po schválení. Větev z aktuálního schváleného main, po RH-050 podle koordinace. Druhý agent mezitím neupravuje ani nesestavuje stejný repozitář. Dodržet `AGENTS.md`. Souhlas s automatickým commitem/pushem pro RH-050 se **nepřenáší** na RH-048; udělit samostatný souhlas pro novou etapu. Žádný merge, bump release verzí nebo publikace bez výslovného schválení.

| Blok | Obsah | Akceptace | Odhad náročnosti |
|---|---|---|---|
| AT-A | Audit, prototyp backendů, licence, portable kvalifikace | Tabulka skutečných schopností, interoperabilita pro všechny formáty, důkaz limitů/cancel, volba minimálního backendu, schválené licence a distribuce | 4–5/10 |
| AT-B1 | Engine, detekce, čtení, tvorba, integrita, plán vstupů, zrušení | Round-trip, checksumy souborů, velké soubory, ochrana vstupů a publikační politika, chyba bez přepsání | 5–6/10 |
| AT-B2 | Bezpečná extrakce, výběr a dávky, limity a staging | Žádný zápis mimo kořen, žádné neočekávané přepsání, testy škodlivých fixtures, cancel a cleanup, jasné záruky | 7/10 |
| AT-C | UI, artwork, profily, registrace, integrace a kvalifikace | Praktické workflow, portable build, integrace společných služeb, screenshoty a cílené UI testy, regresní brána před vydáním | 5–6/10 |

### AT-A – přesné ověření

- Nejprve ověřit aktuální stav SPB-V2 a možnosti reuse podle § 4.1; pokud existuje kvalifikovaný ZIP backend, nevytvářet bez zdůvodnění další paralelní prototyp stejné schopnosti. Zachovat vlastní ověření rozdílných požadavků RH-048.

- Prototypy nejvýše dvou nejlepších cest; další pouze při doložené překážce. Zapisovat do `artifacts/archive-tool/at-a/`. Žádný produkční modul ani změna Shellu. Pin verzí a závislostí, doložit instalaci na čistém Windows x64 bez admina a bez PATH. Před přidáním balíčku prověřit redistribuční povinnosti.
- Matice: pro každý cílový zápis vytvořit malý archiv a ověřit nezávislou referenční implementací; pro každé čtení použít nezávisle připravený fixture, RAR4/5 a solidní varianty; u 7Z nesolidní i solidní čtení. Unicode, prázdné složky, nulový soubor, více souborů, poškozená data, šifrovaný a multipart odmítnout. ZIP64 a >4 GiB stream (omezený generátor, bez držení v RAM); při nedostatku disku uvést neověřeno. Nepoužívat reálné osobní soubory.
- Doložit možnost přístupu ke každému entry a omezení streamu/metadata/dictionary, detekci checksum chyb, cancel včetně solid, výstupní identitu a portabilitu. Nepředstírat bezpečnost knihovny na základě prostého round-tripu.
- Benchmark pouze tři reprezentativní sady: text/XML/CSV, již komprimované JPEG/PDF, mnoho malých souborů; případně velký generovaný stream. Porovnat ZIP/7Z/TAR.ZST na dostupných úrovních Rychlá/Normální/Vysoká; měřit čas, výstupní bajty, throughput, špičku private working set a prostředí/počet vláken, verzi a dataset hash. Jeden warmup a dvě měření, uvést rozptyl; bez opakovaných plošných benchmarků. Nepředepisovat fiktivní SLA. Výstup doporučení a explicitní GO/NO-GO pro každý formát.
- Build pouze prototypů/jejich testů. Žádná regrese RadimHubu, UI testy, artifacts/current ani distribuce celé aplikace. Doložit malý portable test prototypu, ne zaměňovat s kvalifikací finálního Shellu.

### AT-B1 – přesné testy

Nová engine sada: formát detekce (včetně špatné přípony a wrapperu), capability registry, validace nastavení, vstupní překryvy a relativní cesty, prázdná složka, Unicode, round-trip každého schváleného zápisového formátu s porovnáním SHA-256 souborů nezávislou čtečkou, RAR fixture čtení, ZIP64 pokud změněna relevantní cesta, integrita a poškození, limit metadat, chyba I/O, nedostatek místa simulací, změna vstupu, kolize cíle, cancel před publikací a v práci, cleanup pouze vlastního temp. Žádný produkční UI ani testovací build Shellu. Cílený Release build enginu a jeho testů.

### AT-B2 – přesné testy

Nová sada extrakce: selektivní i úplná extrakce, dávky, prázdné složky, Unicode a nested paths; traversal varianty s `../`, `..\\`, absolutními/UNC/device cestami, ADS a rezervovanými jmény; aliasy/kolize velikosti písmen, soubor vs složka, reparse/junction/hardlink, změna cíle mezi plánem a publikací, archive self-overwrite; symlinky/hardlinky/speciální TAR typy; deklarovaná i reálná dekompresní bomba s malými bezpečnými testovacími limity, metadata/dictionary budget, neznámé velikosti; poškozený stream a CRC; solidní archiv s limitem pro mezikroky; odmítnutí multipart/šifrování; selhání I/O/disku, cancel, skutečný pád podřízeného testovacího procesu při stagingu a bezpečný pozdější cleanup bez zásahu do cizích dat. Testovat sentinel mimo cíl, změny originálů, očekávaný stav stagingu a výsledné soubory; bez skutečně škodlivých velkých alokací. Souběžné konflikty pouze v izolovaných testovacích kořenech. Z AT-B1 opakovat pouze testy ovlivněných společných cest; neopakovat benchmarky ani ostatní moduly. Cílený Release build.

### AT-C – přesné testy a kvalifikace

- Integrace IModule / ModuleHost, registrace, přepnutí modulu během úlohy, cancel, bezpečný shutdown a selhání. Profily CRUD/dirty/round-trip s reálným typem a záloha konfigurace s novým adaptérem včetně bezpečných cest; relevantní testy Storage/Profiles/Backup pouze pokud dotčeny. Nepoužívat skutečná uživatelská data. Testovat workflow komprese, extrakce, browse, test integrity, drop, výběr profilu, kolize a progress.
- Vizuální důkazy světlý/tmavý motiv, Hero/Background/Compact, 100/125/150/200 % a malé okno, klávesové ovládání, dlouhé názvy. Zaznamenat zvlášť skutečný přesun mezi monitory, pokud dostupný. Použít standard `MODULE_DESIGN_GUIDELINES.md`. Cílené UI testy nového modulu a skutečně změněných cest Shellu, ne celé nesouvisející screenshot baseline.
- Portable Windows x64: vyžádat schválení výsledného testovacího Release do `artifacts/current/`, ověřit přibalené nativní komponenty, offline provoz bez admina, přenos do nové složky, čisté spuštění, odmítnutí chybějící/neplatné binárky, locky, verze a licence. Bez plošného opakování starých benchmarků. Lokální NTFS a případný reálný SMB/UNC pouze pokud dostupný a schválený; kvalifikovat přesnou konfiguraci, jinak označit nepodporováno/neověřeno. Žádné tvrzení o cloudové synchronizaci pouze z lokálního zápisu. Před finálním vydáním kompletní regrese podle AGENTS.md; pokud se pouze uzavírá pracovní blok bez vydání, určit rozsah podle diffu a skutečného integračního dopadu.

## 10. Podmínky přijetí a otevřená rozhodnutí

- Produktově potvrdit jméno/akcent, výchozí režimy, samostatnou extrakční rodinu, úrovně a případný overwrite. V návrhu je preferována ochrana originálů a žádné automatické přepsání.
- AT-A musí rozhodnout provider, licence, přesnou capability matrix, limity, izolaci, solidní zápis, checksum a cancel záruky. Nedoložené funkce zakázat nebo odložit po schválení, ne měnit rozsah RH-048 tiše.
- Zálohování globální konfigurace a profily závisí na výsledku RH-050. Před AT-C prověřit reálné API, současný main a případné konflikty s paralelní etapou XML.
- Zatím žádné benchmarky, buildy, testy, zásahy do Git repozitáře ani licence schválené k distribuci. Náročnosti jsou návrhové odhady, nikoli přísliby nebo časový plán.

## 11. Budoucí vlastní archivační formát RHA (RH-049)

**Stav:** odložený experiment, zachovaný jako samostatný dlouhodobý záměr. Dokumentace RHA je součástí návrhu Archive Toolu na výslovné přání uživatele. Realizace nyní není schválena ani podmínkou dokončení RH-048. Níže uvedené technické detaily jsou návrhy pro budoucí výzkum, nikoli schválená binární specifikace.

### 11.1 Vize

RHA (pracovní název RadimHub Archive, přípona `.rha`) je vlastní verzovaný archivační kontejner s vlastní strategií adaptivní komprese. Cílem je možnost optimalizovat poměr velikosti, rychlosti a spotřeby prostředků pro různé typy dat, zachovat ověřitelnost obsahu a umožnit čtení i nezávisle na RadimHubu. Vlastní kontejner a vlastní rozhodovací algoritmus nejsou totéž jako vývoj zcela nového kompresního kodeku. Nejprve využít prověřené existující kodeky (Zstandard, LZMA2, Store); experiment s vlastním kodekem je případný samostatný výzkum, bez závazku realizace.

### 11.2 Návrh schopností a kontejneru

| Oblast | Budoucí záměr |
|---|---|
| Identifikace formátu | Jednoznačná signatura, verze formátu, deklarované schopnosti a kontrola kompatibility před čtením. |
| Struktura | Hlavička, manifest/index položek, nezávisle adresovatelné datové bloky, metadata kodeků a kontrolní součty. Přesné binární rozložení se stanoví až po prototypu. |
| Kodeky | Zstandard pro rychlé zpracování, LZMA2 pro vysokou kompresi, Store pro nekomprimovatelná data. Každý blok nebo položka nese identifikátor metody a potřebné parametry. |
| Adaptivní strategie | Výběr kodeku a úrovně podle vzorku dat, typu obsahu, naměřené komprimovatelnosti a rozpočtu času/paměti. Přípona sama nestačí. |
| Integrita | Ověřitelnost metadat a jednotlivých bloků, kontrola velikostí a hashů; rozlišit detekci poškození od kryptografické autenticity. |
| Selektivní extrakce | Čtení manifestu a přístup k vybrané položce bez nutnosti dekomprese celého archivu, pokud to zvolený režim umožňuje. |
| Obnova poškození | Nezávislé bloky omezí rozsah ztráty; prověřit redundantní index a volitelná opravná data. Nelze slíbit opravu libovolného poškození bez odpovídající redundance. |
| Šifrování | Volitelná ochrana obsahu a případně názvů souborů pomocí prověřeného autentizovaného šifrování a standardního odvození klíče z hesla; nikdy vlastní kryptografický algoritmus. Neznámý formát sám o sobě není zabezpečení. |
| Přenositelnost | Samostatná portable čtečka / extraktor, ideálně také dokumentovaná CLI. Čtení nesmí vyžadovat Shell, profily ani databáze RadimHubu. |

Návrhové požadavky: bezpečné 64bitové velikosti a offsety; kontrola hranic a přetečení; limity metadat, počtu položek, paměti a skutečně dekódovaných dat; odmítnutí neznámých povinných vlastností; dokumentované chování při nekompatibilitě. Metadata ani data z archivu nesmějí určovat zápisy mimo schválený kořen. Stejná bezpečnostní politika jako u Lite, včetně ochrany cest, kolizí, dočasných souborů a originálů. U šifrovaných dat požadovat úspěšnou autentizaci před zveřejněním výstupu. Hesla a klíče nepatří do profilů, globální konfigurační zálohy ani logu.

### 11.3 Adaptivní komprese – výzkumný návrh

1. Rozpoznat charakter vstupu (obsah, velikost, vzorky, nikoli pouze příponu).
2. S omezeným rozpočtem odhadnout přínos jednotlivých metod a náklady na kompresi i dekompresi.
3. Podle uživatelského cíle (rychlost, vyvážený režim, velikost) zvolit metodu, úroveň a velikost nezávislých bloků. Pokud komprese nepřináší úsporu, použít Store.
4. Zapsat nezbytné parametry do kontejneru; čtečka nemusí opakovat výběrovou heuristiku, pouze podporovat deklarovanou metodu.
5. Ověřit vytvořený archiv a měřit skutečné výsledky; neprohlašovat adaptivní strategii za lepší bez srovnání.

Příklady hypotéz: XML/CSV a jiné opakující se texty mohou těžit z vysoké komprese; JPEG, PNG, již komprimovaná PDF a videa mohou mít malý přínos další komprese. Skutečná volba se musí řídit měřením. Velikost bloků ovlivňuje kompresní poměr, náhodný přístup, spotřebu paměti a rozsah poškození; rozhodnout podle experimentů.

### 11.4 Samostatná čtečka a dlouhodobá kompatibilita

- Sdílet implementaci formátu mezi Archive Toolem a nezávislou čtečkou; nevytvářet dva různé dekodéry.
- Čtečka minimálně identifikuje formát, zobrazí obsah, ověří integritu a bezpečně rozbalí vybraná data. U šifrovaného formátu podporuje odpovídající ověření a odmítnutí nesprávného hesla.
- Zdokumentovat stabilní formát před prvním veřejným vydáním, pravidla verzování, povinné a volitelné vlastnosti a referenční testovací archivy. Nepovažovat experimentální prototyp za dlouhodobě kompatibilní formát.
- Nevytvářet uživatelskou závislost na RHA dříve, než bude dostupná a ověřená samostatná čtečka. Běžné otevřené formáty zůstanou v Archive Toolu dostupné.

### 11.5 Předběžná mapa budoucích etap (bez povolení k implementaci)

| Blok (návrh) | Rozsah | Podmínka pokračování |
|---|---|---|
| RHA-01 | Výzkum adaptivní strategie, požadavky, porovnání s ZIP/7Z/TAR.ZST | Reprodukovatelný přínos nebo jasný jiný důvod pro vlastní formát. |
| RHA-02 | Návrh verzované specifikace, experimentální kontejner a testovací vektory | Jednoznačná čitelnost, validace, limity a bezpečné odmítnutí poškozených dat. |
| RHA-03 | Adaptivní engine, blokový index, integrita a výběrová extrakce | Round-trip, měření rychlosti/velikosti/paměti a bezpečnostní testy. |
| RHA-04 | Výzkum obnovy poškození a volitelného šifrování | Doložené hranice obnovy, standardní kryptografie a samostatné bezpečnostní review. |
| RHA-05 | Portable samostatná čtečka, dokumentace a případná integrace provideru do Archive Toolu | Kompatibilita na čistém Windows x64, bezpečná extrakce, schválená licence a formát. |

Porovnávat se stávajícími formáty na shodných reprezentativních datech: XML/CSV, fotografie a PDF, mnoho malých souborů a velké soubory. Měřit velikost výsledku, rychlost komprese i dekomprese, špičku paměti, selektivní přístup a chování při poškození. Budoucí bezpečnostní testy mají zahrnovat neplatné offsety a délky, překročení limitů, zkrácené bloky, neznámé verze, poškozený index, traversal a případně chybné heslo či autentizační tag. Přínos musí převážit náklady na údržbu vlastního formátu. Pokud se neprokáže, RHA může zůstat experimentem.

### 11.6 Hranice mezi RH-048 a RH-049

AT-A až AT-C nesmějí implementovat RHA, nový kodek, kryptografii, opravu archivů ani samostatnou čtečku. Pouze zachovat přirozeně rozšiřitelný provider kontrakt, pokud odpovídá potřebám Lite. Nevytvářet pro RHA prázdné projekty, placeholdery, UI volby ani testy. Nezvyšovat rozsah či testovací náklady RH-048 kvůli odloženému experimentu. RHA dostane vlastní zadání, pracovní větev, schválení, formátovou specifikaci a kvalifikační plán teprve při zahájení RH-049.

## 12. Prompt pro první blok AT-A (po schválení a koordinaci)

> Pracuj výhradně na schválené pracovní větvi feature/archive-tool-lite z aktuálního main. Prostuduj AGENTS.md, ROADMAP.md, ARCHITECTURE.md, MODULE_DESIGN_GUIDELINES.md, schválené docs/ARCHIVE_TOOL_LITE.md a docs/BACKUP_FORMAT_V2.md; posuď reuse dle § 4.1 bez zásahu do RH-050. Realizuj pouze AT-A: audit, prototyp, výběr kompresního backendu, licence, Windows x64 portable ověření, capability matrix, bezpečnostní a výkonová kvalifikace v rozsahu sekce AT-A. Sekce 11 dokumentuje odložený RH-049; RHA neimplementuj, neprototypuj ani netestuj. Neimplementuj produkční UI ani nezasahuj do Shellu, XML nebo RH-050. Ověř přesné verze a distribuční závislosti; neměň produktová schémata. Výstupy do artifacts/archive-tool/at-a/. Spusť pouze cílené testy prototypu a uvedený malý benchmark, žádný build solution, UI, regresi existujících modulů ani artifacts/current. Zaznamenej výsledky a reprodukovatelné příkazy, GO/NO-GO pro každý formát, otevřené licence a rizika, doporučenou architekturu a stav předání do dokumentace. Po úspěšném ověření commit/push pouze pokud uživatel udělil souhlas pro RH-048, ověř SHA a čistý strom. Zastav se před AT-B1 a předlož diff a výsledky k nezávislému review. Bez merge do main a bez vydávání verzí.

## Historické předání před AT-A

- Produktový a technický návrh RH-048 připraven ke schválení. Vychází z roadmapy a ověřené veřejné dokumentace kandidátů, nikoli z praktického prototypu.
- RH-049: na žádost uživatele doplněna samostatná koncepční sekce RHA (vize, adaptivní komprese, kontejner, integrita, šifrování, zotavení, čtečka, budoucí etapy). Realizace zůstává odložená; technická specifikace není schválená ani zmrazená.
- Realizace: nezahájena. AT-A, AT-B1, AT-B2 a AT-C čekají. Aktuální RH-050 má vlastní větev a pravidla. Nový modul nezačínat paralelně s prací druhého agenta.
- Doplněno 9. 12. 2026: schválena technologická návaznost na Backup V2 (§ 4.1), bez vzájemné funkční závislosti a bez schválení nového projektu nebo zahájení AT-A. Tento dokument je uložen v docs/ARCHIVE_TOOL_LITE.md. Základní produktový a technický návrh nadále podléhá svým dosavadním schválením.
