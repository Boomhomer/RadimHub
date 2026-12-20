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

## Stav předání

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
- [7-Zip 26.06](https://github.com/ip7z/7zip/releases/tag/26.06), pouze oficiální 7zr.exe
  x86 public domain, SHA z API release assets, ověřeno i výpisem i (7z/XZ, bez RAR/ZST).
  Plná sada a extra/7za netestovány. [Licence](https://www.7-zip.org/license.txt)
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
