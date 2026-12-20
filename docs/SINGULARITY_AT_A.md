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
