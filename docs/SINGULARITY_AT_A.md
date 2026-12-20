# Singularity (ArchiveTool) – RH-048 AT-A

Schválená revize 2 doplňuje [specifikaci](ARCHIVE_TOOL_LITE.md) §§ 2–4.1, 7, 9, 10 a 12.
Pouze audit, nejvýše dvě experimentální cesty, licence, offline interoperabilita a bezpečnost,
jeden fyzický ZIP64 Store s položkou a offsetem nad 4 GiB (strop 16 GiB, rezerva 5 GiB),
tři syntetické sady 200–500 MiB, warmup + dvě měření, rozhodnutí pro nezávislé review.
Bez AT-B1/B2/C, RH-049, UI, změn produkce, verzí, merge či vydání.
Výjimka pro jediný sourozenecký worktree D:\Projects\RadimHub-Singularity,
feature/archive-tool-lite z origin/main af928d0a90701098e02b80276653fe081204b097 po fetchi bez prune/údržby.
Povoleny commity a push pouze sem. Původní Archivist s lokálními změnami a samostatný
Mastermind zůstaly ve svých worktrees. Veškeré výstupy pod ignorovaným artifacts/archive-tool/at-a/.

## AT-A1 – hranice reuse

Podle INDEX a SPB_V2_CLEANUP je V2 již vydaný. Následující důkazy jsou historické
([08-FINAL](BACKUP_FORMAT_V2_08_FINAL.md), zdroje testů v tests/RadimHub.Backup.Tests),
bez opakování kvalifikace a bez přenosu PASS na cizí archivy.

|Schopnost|src/RadimHub.Backup|Důkaz|Přenos|Mezera|
|---|---|---|---|---|
|ZIP64, Store/Deflate|V2/V2Writer, ZipPreflight.DirectoryLocation a Sizes|08-FINAL D 10 GiB 182 s, V2Qualification|stejný základ ZipArchive a streamový zdroj|samostatně doložit fyzický offset a cizí writer|
|Struktura a náklady|ZipPreflight.Read, CheckLocal, Budgets|V2ReaderTests, V2ZipFixtures, 10 000 položek v 08|kontrola CD před alokací, rozsahy a lokální hlavičky|ReadName/IsDataName předpokládají interní názvy, jiné extra fields, kódování a atributy vyžadují vlastní politiku|
|Obsah a staging|V2Reader.VerifyContentAsync|V2ReaderTests, mutace 08|číst nejvýš zbývající + 1, kontrola před zápisem, token, CRC32 a SHA-256|cizí ZIP nemá důvěryhodný manifest, CRC neověřuje původ, nutné vlastní limity a kolize|
|Publikace|BackupFiles.PublishV2Async|V2PublicationTests, Q08 pro obsazený staging obnovy|vlastní temp, ověření před publikací, úklid|obnova komponent a její žurnál neřeší obecný strom, reparse ani záměnu cíle|

Read-only diff origin/main...origin/feature/archivist-audit (520e9ca616413ff02962755f51e4d8ab4675df8e)
pro *Backup* a *IO/* obsahuje změnu projektu Backup, Shell/BackupV2 a testů, bez změny
uvedených V2 parserů. Vyčlenění by mohlo kolidovat s referencemi a integrací katalogů.
Ponechat Backup vlastníkem manifestu, transakcí a adaptérů. Jen po review při dvojím využití
zvážit společné interní CopyCheckedAsync(source, sink, budget, token) s výsledkem délka a checksum
a čtení rozsahů ZIP. Vyžádalo by změnu referencí a cílené testy obou konzumentů.
Nyní bez reference na interní Backup a bez kopie jeho parseru.

### Průběžné předání A1

AT-A1 dokončen statickou kontrolou zdrojů a diffu. Zbývá A2–A6, bez volby enginu.

## AT-A2 – setup a výběr

Jedna kombinovaná cesta. Microsoft .NET 10.0.16 x64 ZIP/TAR/GZipStream a doplněk
[SharpCompress 0.50.12](https://github.com/adamhathcock/sharpcompress/tree/6dc071ecdd5ad2ae9a5c562e64260a3d590ce66f)
pro zbývající kodeky. Poslední stabilní GitHub release při setupu 20. 12. 2026,
nikoli slepě nejvyšší číslo (index NuGet obsahuje i 1.0.0 z jiného commitu b6cc95a).
Adam Hathcock, NuGet MIT, net10.0 bez transitivních balíčků, jediná další DLL SharpCompress.
Spravované BZip2, LZMA/2, XZ, RAR a ZStandard bez externích procesů.
MIT vyžaduje zachovat copyright a povolení. Před distribucí zbývá doložit soulad
vložených portů včetně Zstd (upstream BSD/GPL), BZip2 a původu RAR proti omezení
[unRAR](https://github.com/adamhathcock/sharpcompress/blob/0.50.12/reference/unrar/license.txt)
(zákaz vývoje kompatibilního kompresoru). Bez tohoto review blokovat distribuci doplňku.
.NET MIT se zachováním licence a THIRD-PARTY-NOTICES, včetně nativního
[Zlib-ng 2.2.5](https://github.com/dotnet/runtime/blob/v10.0.16/src/native/external/zlib-ng/zlib-ng.h.in)
(zlib, zachovat oznámení, označit úpravy). Harness vyžaduje existující WindowsDesktop runtime
kvůli JPEG, neověřuje samostatnou distribuci runtime.

- [libarchive 3.8.11](https://github.com/libarchive/libarchive/releases/tag/v3.8.11) BSD,
  široký C streamový backend s hlavičkami a návratovými kódy, včetně 7Z, ale bez
  kvalifikovaného portable buildu a closure pro x64. CMake není na PATH.
  Nekompilováno, žádná DLL do prototypu. Pouze nezávislá reference Microsoft Windows
  bsdtar 3.8.9 s archiveint.dll, distribuční build 10.0.26100.9711, parametry kompilace
  Microsoftu neověřeny. tar --version uvádí zlib/1.2.13.1-motley (zlib),
  liblzma/5.8.3 (ověřit konkrétní části XZ), bz2lib/1.0.8 (bzip2),
  libzstd/1.5.7 (BSD/GPL), CNG/2.0 (Windows), libb2/bundled (ověřit notice).
  Bez redistribuce. Pouze naše malé vstupy a jeden Store ZIP64.
- [7-Zip 26.06](https://github.com/ip7z/7zip/releases/tag/26.06), v prvním kroku oficiální 7zr.exe
  x86 public domain, SHA z API release assets, ověřeno i výpisem i (7z/XZ, bez RAR/ZST).
  Extra/7za netestována, plná sada doplněna v A3. [Licence](https://www.7-zip.org/license.txt)
  podle souboru LGPL, BSD a omezení unRAR, vyřešit notice, odpovídající zdroje a možnost
  výměny/relinku dle způsobu propojení. CLI bez spolehlivé kontroly položek a práce uvnitř
  bloku pro runtime nevolit. Obě testovací reference mimo runtime.
- Audit NuGet včetně transitivních PASS bez hlášeného balíčku, dřívější
  [#1270](https://github.com/adamhathcock/sharpcompress/issues/1270) opraveno v 0.47.4.
  Výběrová kontrola GitHub security-advisories (3 poslední na repo) pro dotnet/runtime
  GHSA-mr7c-36pq-2g89, g8h8-gjm6-rcx9, xgmw-vgg5-rr4v opraveny v 10.0.16,
  libarchive GHSA-xgqq-r5j8-3mch a 6vpf-5947-22g5 mimo 3.8.9.
  [XZ](https://github.com/tukaani-project/xz/security/advisories) GHSA-vhhh-g38j-pr8q,
  jvh7-x64f-69mg, 6237-3fq8-r2hg zasahují verze až po 5.8.4, proto pro tvorbu
  XZ reference použít 7zr. facebook/zstd, zlib-ng/zlib-ng a ip7z/7zip bez výsledku
  z tohoto endpointu. Neúplné pro porty, bzip2, forky Windows a vestavěné kodeky.
  Před výběrem a při aktualizaci znovu prověřit advisories, podpisy, licence, lock
  a dotčené fixture/mutace. Blokovat neprověřenou distribuci.

### Reprodukce

Z kořene Windows x64, SDK 10.0.405. Spustit
`powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File tools/Singularity.AtA/Run.ps1 setup`,
poté stejný příkaz s argumentem audit. Jen tyto režimy používají síť.
Run.ps1 je setup manifest s SHA-256, URL, Microsoft Authenticode a otiskem NuGet.org,
packages.lock.json pin obsahu. Obnova z privátního adresáře locked, zdroj CLI přebíjí
uživatelský a VS NuGet config, izolované caches a --artifacts-path. Kořenové
Directory.Build.props dědí nullable, implicit usings, warnings as errors a WinForms,
bez centrálních Packages.props či Build.targets. Žádné vypnutí analyzátorů.
Offline build argument build. Mimo .sln. Na jiném PC nutný setup, při jiné verzi
systémových souborů znovu ověřit původ a upravit piny až po kontrole.

**Předání A2** Setup, Release build a audit prošly. Další krok je měření A3–A5 a verdikt.

## AT-A3 – výsledky operací, nikoli povolení k nasazení

Příkazy jako výše s argumenty matrix a zip64. P = PASS na konkrétní sadě, U = UNSUPPORTED
v testované cestě, N = NOT RUN. Seznam znamená postupnou enumeraci, rozbalení proud bajtů
do hashe, bez souborového cíle. M = Microsoft .NET, S = SharpCompress dle A2.
Nezávislé vstupy bez odpovídající přípony a reference pro výstup v Matrix.cs.

|Formát|Provider|Tvorba|Seznam|Rozbalení|Reference vstup / výstup, hranice|
|---|---|---|---|---|---|
|ZIP UTF-8|M|P|P|P|7z -mcu=on / bsdtar. Výchozí legacy jméno 7z FAIL, ztráta znaků|
|ZIP64 Store|M|P|P vlastní, N cizí|P vlastní, N cizí|jeden fyzický test / bsdtar|
|7Z nesolidní|S|P|P|P|7z / 7z t a bsdtar|
|7Z solid|S|U|P|P|7z -ms=on, ověřen příznak Solid|
|TAR|M|P|P|P|bsdtar PAX / bsdtar|
|TAR.GZ|M|P|P|P|bsdtar -z / bsdtar|
|TAR.BZ2|M+S|P|P|P|bsdtar -j / bsdtar|
|TAR.XZ|M+S|U|P|P|7z -txz nad bsdtar, XzCompressionProvider pouze čte|
|TAR.ZST|M+S|P|P|P|bsdtar --zstd / bsdtar, nativní libzstd proti C# portu|
|GZIP single|M|P|P|P|7z gzip obousměrně, jeden proud bez zaručeného jména|
|RAR4|S|U|P|P bajty|libarchive, 5 záznamů, 48 B včetně dat odkazu, typ viz níže|
|RAR4 solid|S|U|N|N|pouze šifrovaný negativní případ|
|RAR5|S|U|P|P|libarchive stored 1 × 29 B|
|RAR5 solid|S|U|P|P|libarchive multiple_files_solid 4 položky 16 384 B|

Doplnění A2 po ověření instalátoru. Plná reference Igor Pavlov 26.06 x64 z oficiálního
release digestu, rozbalena 7zr do full bez spuštění instalátoru, piny a příkazy v Run.ps1.
7z i potvrzuje Rar/Rar5 a pouze dekódování zstd. License.txt potvrzuje pro DLL též BSD 2/3.
Pouze testovací CLI na vlastních datech, bez publikace, pevné argumenty přes ArgumentList,
omezený log, timeout a Kill(true). Žádný provozní předpoklad stability vstupu podle cesty.

Sample = empty/, zero, nested/žluť.txt a text 64 KiB. SHA-256 jednotlivých streamů,
u RAR souhrn v pořadí proti 7z x -so. RAR z [libarchive test](https://github.com/libarchive/libarchive/tree/03036ffa409a2aa1c5bbad35be2202641a040fda/libarchive/test)
pod [COPYING](https://github.com/libarchive/libarchive/blob/v3.8.11/COPYING) distribuce BSD,
piny .uu v setupu ověřeny proti Git blobům. Bez redistribuce. Rar.solid.rar SharpCompress
s vloženým test.exe nepoužit pro kvalifikaci, nedoložena práva k obsahu.
RAR4 testlink má Attrib A1FF, LinkTarget prázdný, kontrola samotného LinkTarget FAIL.
TAR USTAR zápis nezachoval dohledání českého jména přes bsdtar, PAX s explicitním path PASS.
Detekce signatura + parser, USTAR magic po dekompresi je jen heuristika, nepokrývá všechny TAR.
Výběr u wrapperů vyžaduje průchod od začátku po cílovou položku, pro kontrolu celku až do EOF.
Bez velikosti komprese jednotlivých záznamů.

ZIP64 nově na NTFS, volno 1 194 974 863 360 B, plán do 5 GiB plus rezerva 5 GiB.
4097 × 1 MiB Random(48) s indexem, Store 4 296 015 872 B, další lokální hlavička PK
na 4 296 015 927, fyzická délka 4 296 016 215 B.
SHA-256 E175E98029C0AB774EAD38A43C5EEE761739674306A91270FFBAA1A98A9C3095
i tail „end“ shodné přes .NET a bsdtar -xOf. finally odstranil jediný soubor.
Změny po běhu se týkají ostatních režimů, bez opakování velkého testu.

**Předání A3** Release a matrix prošly po opravě PAX a rozlišení nesolidního RAR.
Negativní šifrovaný a multipart vzorek PASS znamená odmítnutí. Zbývá A4–A6.

## AT-A4 – bezpečnost a portable

Argumenty build -Separate, security -Separate, portable -Separate. První rebuild do out
narazil na zámek Probe.dll běžícího benchmarku. Oddělený security-out prošel bez varování.
Harness vypisuje pozorování (ACCEPTED znamená přijetí změny, PASS u „ran mutations“
jen dokončení experimentu). Návratový kód procesu není bezpečnostní verdikt.

|Pokus|Výsledek a hranice|
|---|---|
|ZIP Preflight|PASS pro 12 neplatných názvů včetně traversal, absolutních, UNC, ADS, zařízení, tečky a mezery, 4 kolize case, NFC, soubor/adresář a předek, Unix link a Windows reparse bit, šifrovaný ZIP. Žádné otevření jména z archivu. Nepokrývá všechny aliasy ani typy ostatních formátů.|
|Limity|PASS počet 2 a součet UTF-8 názvů 8 B odmítnuty, až po načtení indexu. Skutečný limit 5000 B zastavil 2 MiB po 4096 B před dalším zápisem, nezávisle na deklaraci. FAIL tvrdý limit paměti před parsováním, celá metadata a poměr neprokázány.|
|ZIP mutace|PASS zkrácení, nepodporovaná metoda, multipart a neznámý formát odmítnuty. FAIL změna dat Store, lokálního jména, CRC centrálního adresáře i deklarované délky o bajt bez chyby při čtení 2 MiB. Nutný preflight a vlastní kontrola délky a CRC.|
|TAR|PASS odmítnutí symlink, hardlink a FIFO. FAIL změna hlavičky PAX prošla. Změna dat čitelná, TAR nemá datový checksum. Nehlásit integritu.|
|GZIP a TGZ|PASS odmítnutí změněného CRC GZIP a dat TGZ, obecná chyba bez spolehlivého rozlišení metody. FAIL odstranění 6 koncových bajtů obou přijato. Dva členy daly 4 MiB bez hranic, multi zakázat, dokud nelze prokázat jediný úplný člen.|
|TBZ, TXZ, TZST|První dvě PASS pro změnu uprostřed i zkrácení o 6 B, TZST PASS zkrácení, FAIL změna uprostřed bez chyby. Ani dobrý wrapper negarantuje bezpečnou strukturu TAR.|
|RAR|FAIL odebrání posledních 6 B ze všech tří pozitivních vzorků přijato. To nedokládá poškození obsahu, ale chybí důkaz úplnosti. RAR4 link rozpoznat z módu, ne pouze z LinkTarget.|
|7Z|PASS zkrácení nesolidního, FAIL změna uprostřed přijata. U solid změna náhodných dat rovněž prošla, u opakovaného vzoru došlo při Dispose → SkipEntry k IndexOutOfRangeException v LZMA OutWindow.GetByte. První běh skončil výjimkou, opakování se zachycením v harnessu potvrdilo FAIL.|
|Solid limity|17 435 B 7z -ms=on -md=1m, dva soubory po 2 MiB. PASS sink zastavil už první mezikrok při 8192 B. FAIL nelze omezit interní SkipEntry při Dispose. Požadovaný slovník 1 MiB prošel navzdory testovací hranici 64 KiB, ReaderOptions nemá takový strop. 164 744 B alokací vlákna při plném čtení není měření slovníku ani špička.|
|Zrušení|Po 65 536 B za běhu včetně uzavření a kontroly odstranění vlastního stagingu ZIP 1,129 ms, solid 7Z 4,390 ms. PASS kooperativně mezi bloky, NOT RUN přerušení uvnitř zablokovaného Read. Bez garance latence u cizích dat.|
|Portable|PASS lokální x64 bez zvýšení oprávnění s prázdným PATH uvnitř procesu a bez volání CLI pro ZIP, TAR, 7Z, TGZ, TBZ, TZST. Framework-dependent, bez síťových operací prototypu. Čistý stroj bez SDK/runtime a nezávislé odpojení sítě NOT RUN.|

Žádná extrakce do cíle, testované položky pouze do hashe nebo jediného vlastního CreateNew
souboru s úklidem ve finally. Matrix a bench používají známá data bez ochrany pro cizí vstupy.
Cílové reparse body, atomická publikace, TOCTOU a výpadek procesu patří až do AT-B2.

**Předání A4** Experiment dokončen s uvedenými FAIL, žádný bezpečný obecný extraktor.
Benchmark A5 spuštěn v odděleném procesu na stejném PC, výsledky zatím neuzavřeny.

### Upřesnění rozsahu během A5

Uživatel požaduje zachovat provedené testy, dále neopakovat doloženou kvalifikaci stejného
ZIP/ZIP64 a pokračovat bez restartu pouze v odlišných scénářích a backendech.
Proti 08-FINAL 24884b1103fb5c58bc742e63b3657394d4f2f194 je git diff do výchozího
af928d0 prázdný pro src/RadimHub.Backup/V2, src/RadimHub.Backup/packages.lock.json,
Directory.Build.props a tests/RadimHub.Backup.Tests/V2Qualification.cs.
V csproj Backup se změnila verze a InternalsVisibleTo, nikoli framework či SharpZipLib 1.4.2.
Stejný runtime 10.0.16, win-x64 a pevné NTFS D. Přebírám PASS 08-FINAL pro společný
ZipArchive writer Store (10 GiB, dvě položky nad 4 GiB, kontrola nesparse/nekomprimovaného
souboru a délek, tedy i fyzický přesah offsetu) a 10 000 záznamů. Časy pouze historické.
V2 preflight, vlastní kontrola CRC a manifestu nejsou součástí čtení přes běžný ZipArchive.
AT-A3 již před upřesněním fyzicky běželo včetně ověření bsdtar. Znovu nepouštět.
Benchmark už běžel nad odlišnými daty a úrovněmi pro srovnání providerů.

## AT-A5 – benchmark, nově naměřeno

Příkaz Run.ps1 bench po build, 27 kombinací, každá warmup + dva průchody PASS včetně
SHA-256 po zpětném čtení, proces exit 0. Win11 Home 10.0.26300, Ryzen 7 2700X 8C/16T,
15,93 GiB dostupné fyzické paměti systému. Benchmark.cs, Random(48) pro každou skupinu,
stejné pole vstupů pro všechny enginy. Dolní hranice 200 MiB kvůli paměti a času LZMA.
SHA-256 zřetězených obsahů v pořadí generátoru, bez názvů.

- text 100 střídavých XML/CSV s ID, produktem, množstvím a cenou, 209717342 B,
  919C675F5A0C3EA681D5F610D1E0D090ADDBB70A2027B4784EB89FB0CC689C2A
- small 4096 logů po 1024 kusech 20/40/60/80 KiB, 209715200 B, velmi repetitivní,
  F405ABF1A0ECB34819A35B4B333893516E358A0E1F2D10DB992F0712F45D9555
- media 112 JPEG GDI+ 1024² ze syntetických RGB pixelů a 111 samostatných PDF 1.4
  s DCTDecode obrázkem a xref, 209804747 B, bez nezávislé validace PDF,
  C513E573144384846B5FD5790074988F7DAD1FAD3FC0AA00F4EB196E8E97E303

Měření v RAM bez diskového I/O archivu. C zahrnuje zabalení a finalizaci, D čtení
a kontrolu SHA-256 obou stran. Poměr výstup/vstup, rychlost dle vstupních MiB.
PWS = maximum PrivateWorkingSetSize procesu (GetProcessMemoryInfo EX2), včetně datasetu,
výstupu a předchozích alokací, vlákna = maximum celého procesu, vzorkování cca 20 ms.
Nejde o izolovanou špičku kodeku. Jeden proces, sekvenčně, bez vynucení GC.
Během části textové sady souběh s malými A4 testy a buildem. PAX časy mohou měnit velikost.
Verze dle A2. Pořadí 1/2/3 jsou experimentální rychlá/normální/vysoká:
zip .NET Fastest/Optimal/SmallestSize, tzst SharpCompress 1/3/7 pod .NET PAX,
7z SharpCompress LZMA2 nesolidní slovník 256/512/1024 KiB a fast bytes 32/64/128.
Nepoužívat ignorované CompressionLevel u 7Z.

Hodnoty v pořadí běh 1 a 2. ↑ znamená min↑max, ↓ max↓min, jediná hodnota je shodná
v obou bězích (min = max při uvedeném zaokrouhlení). Dvě měření nestačí k odhadu rozptylu.

|Sada|Profil|C s|D s|B|%|C MiB/s|D MiB/s|PWS MiB|Vláken|
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|
|text|zip1|0.439↑0.442|0.510|49487008|23.597|456.10↓452.18|391.85↑392.26|357.5↑357.6|12|
|text|zip2|2.979↑3.441|0.477↑0.598|30238691|14.419|67.13↓58.13|419.67↓334.20|382.7↓382.6|12|
|text|zip3|6.391↓5.917|0.494↓0.486|29120405|13.886|31.29↑33.80|404.76↑411.67|409.0|12|
|text|tzst1|0.621↓0.592|0.437↓0.429|31230520↑31230590|14.892|322.03↑337.72|457.27↑465.68|447.0↓446.9|10|
|text|tzst2|0.734↓0.679|0.416↑0.417|33599572↓33599467|16.021|272.61↑294.41|481.17↓479.54|618.0|10|
|text|tzst3|5.183↑5.369|0.417↑0.442|31198090↓31198016|14.876|38.59↓37.25|480.05↓452.93|806.6↓793.8|10|
|text|7z1|93.254↓87.843|0.269↑0.276|209728688|100.005|2.14↑2.28|743.21↓724.65|734.5↑768.1|8↑9|
|text|7z2|162.968↑163.965|0.262↑0.271|209728690|100.005|1.23↓1.22|763.29↓736.92|852.5↑892.7|9↑10|
|text|7z3|191.059↓178.427|0.297↑0.381|209728690|100.005|1.05↑1.12|672.89↓525.43|1047.8↑1078.8|8↑9|
|small|zip1|0.089↑0.125|0.296↑0.384|2857469|1.363|2243.70↓1601.75|674.67↓520.61|599.4↑609.3|9|
|small|zip2|0.150↑0.168|0.445↓0.328|1859763|0.887|1337.02↓1187.98|448.93↑609.17|617.9↑620.7|9|
|small|zip3|1.267↓0.839|0.425↓0.330|1234878|0.589|157.91↑238.29|470.95↑605.65|623.2|9|
|small|tzst1|0.092↑0.104|0.298↑0.321|394712↓385746|0.188↓0.184|2165.73↓1928.47|671.17↓623.70|454.6↑455.1|9|
|small|tzst2|0.141↓0.099|0.293↑0.322|248720↓247643|0.119↓0.118|1415.64↑2021.81|681.52↓620.85|670.1|9|
|small|tzst3|0.202↑0.213|0.316↑0.318|178073↑179660|0.085↑0.086|989.75↓940.16|633.22↓628.18|855.2↓842.0|9|
|small|7z1|9.978↑13.400|1.273↑1.391|536200|0.256|20.04↓14.93|157.17↓143.74|565.4↑567.0|9|
|small|7z2|17.670↓17.241|1.306↓1.229|535960|0.256|11.32↑11.60|153.10↑162.71|391.3↓360.9|9|
|small|7z3|27.261↑29.414|1.138↑1.384|536316|0.256|7.34↓6.80|175.76↓144.48|437.2↓409.0|9|
|media|zip1|2.819↓2.670|0.870↓0.814|221755608|105.696|70.98↑74.95|230.05↑245.75|775.3↓766.7|11|
|media|zip2|5.940↑6.881|0.905↑0.914|209346777|99.782|33.69↓29.08|221.07↓218.87|959.2↑959.7|11↓10|
|media|zip3|6.575↓6.507|0.958↑0.968|209441736|99.827|30.43↑30.75|208.79↓206.61|976.6↓964.8|10|
|media|tzst1|0.183↓0.181|0.246↑0.247|210185233↑210185245|100.181|1090.89↑1106.93|813.21↓809.59|1166.6↑1166.8|9|
|media|tzst2|0.348↑0.366|0.274↑0.275|209700809↑209702458|99.950↑99.951|575.33↓546.29|729.09↓726.60|1369.3|9|
|media|tzst3|0.571↓0.504|0.278↓0.264|209647326↑209647384|99.925|350.26↑397.26|719.99↑757.27|1573.6|9|
|media|7z1|53.439↑59.841|0.248↑0.263|209818095|100.006|3.74↓3.34|805.80↓759.98|1864.6↓836.4|9|
|media|7z2|63.198↓54.102|0.270↓0.260|209818093|100.006|3.17↑3.70|739.86↑768.54|946.0↑1149.7|11↓10|
|media|7z3|66.625↓63.820|0.308↓0.303|209818063|100.006|3.00↑3.14|650.50↑659.99|1183.7↑1232.0|10|

Na textu byl tzst1 rychlejší než zip2 při podobné velikosti. U small vychází nejmenší
tzst3, u media nevzniká přesvědčivá úspora. 7z na textu přes 100 % na všech třech
volbách odpovídá [implementaci LZMA2](https://github.com/adamhathcock/sharpcompress/blob/0.50.12/src/SharpCompress/Compressors/LZMA/Lzma2EncoderStream.cs),
která při výsledku bloku nad 64 KiB přejde na nezkomprimované podbloky.
Závěr nelze zobecnit na jiné writery nebo vstupy.

**Předání A5** Hotovo, bez opakování. Zbývá A6 rozhodnutí a předání.

## AT-A6 – autorský verdikt NO-GO

AT-A ukončeno s negativním výsledkem brány. Zkoušená kombinace nemá prokázané
bezpečné jádro všech potřebných kontrol ani u ZIP. K samotné tvorbě existují použitelné
writery, ale prototyp neprokazuje omezení a přerušení zápisu ani bezpečnou validaci
před publikací. Nepřiznávat dostupnost podle úspěchu interoperabilního round-tripu.

|Cesta a formát|Tvorba|Seznam|Rozbalení|Rozhodující překážka|
|---|---|---|---|---|
|.NET ZIP/ZIP64|NO-GO|NO-GO|NO-GO|vlastní kontrola CRC, délek, názvů a limitů před indexací chybí|
|.NET TAR|NO-GO|NO-GO|NO-GO|hlavička, metadata, zvláštní typy, bez datového checksumu|
|.NET TAR.GZ a GZIP|NO-GO|NO-GO|NO-GO|úplnost, hranice členů|
|SharpCompress 7Z oba režimy|NO-GO|NO-GO|NO-GO|solid zápis chybí, SkipEntry, paměť a integrita|
|SharpCompress + .NET TAR.BZ2|NO-GO|NO-GO|NO-GO|TAR, neomezené zdroje, licence portu|
|SharpCompress + .NET TAR.XZ|NO-GO|NO-GO|NO-GO|chybí writer, čtení bez limitu slovníku|
|SharpCompress + .NET TAR.ZST|NO-GO|NO-GO|NO-GO|tichá změna obsahu, strop paměti|
|SharpCompress RAR4/5 včetně solid|mimo rozsah|NO-GO|NO-GO|typy, úplnost, licence, chybí pozitivní RAR4 solid|
|libarchive a 7-Zip jako runtime|NO-GO|NO-GO|NO-GO|pouze reference, bez portable a bezpečnostní kvalifikace|

### Návrh pro nezávislé review

1. Nejmenší kandidát k dalšímu ověření je .NET ZIP Store/Deflate s oddělenou kontrolou
   struktury a CRC podle principů V2. Zachovat stávající důkazy. Testovat jen odlišné
   vstupy a nově doplněné kontroly. Zúžení na ZIP i odklad dalších formátů vyžaduje souhlas.
   Bez komprese Store, rychlá Fastest, výchozí normální Optimal, vysoká SmallestSize.
   Pro JPEG/PDF nabídnout Store, nedělat automatický výběr bez zadání. Samostatnou
   maximální úroveň neslibovat. TAR bez úrovně, GZIP/TGZ pouze ověřená Optimal,
   TBZ argument 5 bez prokázané stupnice, TZST k posouzení 1, 7Z bez doporučeného
   presetu kvůli výsledkům. Žádné volby zatím nezapínat.
2. Pokud je nutný celý rozsah, alternativou k této kombinaci je samostatně posoudit
   libarchive s doloženým portable buildem, kodeky, licencemi a možností ukončení
   v omezeném procesu. Nejde o schválení nákupu, implementace ani třetí cesty.
   SharpCompress nyní nedoporučuji distribuovat. Před rozhodnutím prověřit hlavně
   chyby při ukončení streamu a tiché přijetí změn dat.
3. Návrh kontraktu pro AT-B1 po schválení počítá s tím, že Probe(handle, budget, token) vrátí formát,
   metodu, capabilities a důvod odmítnutí. Enumerate vrací stabilní ID, původní jméno,
   typ, atributy, volitelné délky, solid skupinu a možnosti integrity. Create a
   ReadEntry přijímají jen řízené proudy. Verify rozlišuje ověřeno, čitelné bez
   checksumu, poškozené, nepodporované, limit, I/O a zrušení. Žádné domýšlení metadat.
4. ArchiveTool vlastní politiku cest, kolizí, limitů vstupu, počtu, metadat, rozbalených
   bajtů včetně přeskočených dat a času. Pro neomezitelný parser navrhuji worker
   pod Windows Job Object s limitem paměti, času a kill-on-close. Rodič předá stabilní
   otevřený handle, ID a rozpočty přes omezený protokol, přijímá bloky do vlastního
   sinku a chyby. Po cancel krátká lhůta, ukončit celý job, vyčkat konce a úklidu.
   Worker není OS sandbox a neřeší chybějící integritu. Nevynutitelné operace vypnout.
   AT-B2 vlastní privátní staging, kontrolu identity a reparse při publikaci, bez
   přepsání originálů. AT-C smí zobrazit jen schválené schopnosti. Bez vazby na obnovu V2.

## Stav předání

Dokončeno A1–A6 v rozsahu auditu. Zůstávají výše uvedené FAIL a NOT RUN, bez povolení
AT-B1. Další krok je nezávislé review rozhodnutí, licencí a případného zúžení rozsahu
uživatelem. Bez nové verze, protože se nemění žádná vydávaná komponenta.
Finální cílený Release build prototypu prošel s 0 varováními a 0 chybami.
Bez řešení, UI, regresí RadimNexusu, nové kvalifikace Backup, publikace a merge.

Ověřené průběžné pushe cf3381c, ccad993, 98233f8, f1a0ae4, fa3ef01.
Před uzavřením lokální i vzdálený HEAD fa3ef017eaa784e5d453f901e53c4ac1e82ad9b4,
čistý strom, main vzdáleně stále af928d0. Závěrečný commit mění jen tento dokument.
Jeho vlastní SHA se ověřuje po pushi porovnáním git rev-parse HEAD a
git ls-remote origin refs/heads/feature/archive-tool-lite, čistota git status -sb.
Diff vůči af928d0 obsahuje pouze docs/SINGULARITY_AT_A.md a tools/Singularity.AtA/
(Probe.csproj, packages.lock.json, Run.ps1, Program.cs, Formats.cs, Matrix.cs,
Security.cs, Benchmark.cs). Žádná změna src, verzí, sdílených souborů či schválených
specifikací. V tomto worktree artifacts/current neexistuje, původní kořen po oddělení
nepoužit. Git ignoruje /artifacts/ dle .gitignore ř. 6. Na jiném PC se výstupy
nepřenášejí, k práci s prototypem je třeba setup. Zachovat výsledky, plošně neopakovat.
