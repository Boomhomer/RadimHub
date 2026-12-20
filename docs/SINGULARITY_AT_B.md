# Singularity 1.0 (ArchiveTool) – RH-048 AT-B

Schváleno na feature/archive-tool-lite od 42010f6963735e9a71e0d4c9b62015594f10012b.
Jediný UI nezávislý engine .NET 10 pro standardní ZIP/ZIP64 Store a Deflate.
B1 obsahuje jedinou interpretaci struktury, inspekci, limitované čtení, CRC, plán a
ověřenou tvorbu. Po cílené Release sadě, mutacích, interoperabilitě a ověřeném pushi B1
navazuje automaticky B2 s výběrem, bezpečným stagingem, publikací, dávkami a testy
včetně pádu procesu. Dva projekty do slnx izolovaně. Žádné změny Backup, jiných modulů,
verzí, AT-C, merge ani vydání. Jen syntetická data v artifacts/archive-tool/at-b/.
Bez opakování fyzického ZIP64 a benchmarků. Předání k nezávislému review.

## Stav předání

Rozpracováno B1. Před implementací ověřen čistý samostatný worktree, lokální i vzdálený
HEAD dle zadání a původ Boomhomer/RadimHub.

## B1 – rozhodnutí a důkazy

RadimHub.ArchiveProcessing (net10.0, Windows x64, místní pevné NTFS), žádné balíčky.
ZipSession.Open provádí obsahovou detekci a inspekci bez ohledu na příponu.
Entries jsou neměnné a ID platí pro tuto otevřenou relaci. Drží se tentýž handle se
sdílením jen pro čtení. Verify čte vše, ReadEntry jednu položku. Blok předaný spotřebiteli
platí jen po dobu callbacku a je provizorní do návratu Verified. Operace na jedné relaci
sériově. ArchiveError.Reason rozlišuje odmítnutí, otevření může vyhodit I/O výjimku,
zrušení OperationCanceledException. CRC32 není autentizace. Jediný výskyt ZipArchive
v src/RadimHub.ArchiveProcessing je v Creation.Write s režimem Create.

Adaptace principů interních Backup/V2/ZipPreflight (rozsahy, ZIP64, CheckLocal),
V2Reader.VerifyContentAsync (zbývá + 1, CRC před dokončením), V2Writer (proudy),
Budgets a BackupFiles.V2/LocalBackupFile (CreateNew, flush, ověření, rename přes handle).
Bez reference na manifest, obnovu, retenci či interní SharpZipLib. Vlastní tabulkový
CRC32, referenční vektor 123456789. Místo interních data/NNNNNNNN se jména validují
po segmentech, NFC a OrdinalIgnoreCase včetně implicitních předků. Strict UTF-8 při
bitu 11, jinak ASCII, případně 0x7075 verze 1 s CRC původních bajtů, jinak explicitní
852/437 přes CodePagesEncodingProvider nebo EncodingRequired. Bez náhrad znaků.

Přípustný prázdný ZIP, komentáře, ZIP64 EOCD velikosti 44, deskriptory s podpisem
i bez, 32/64 dle sentinelů. Centrální a lokální hlavička se musejí shodnout, u bitu 3
se připouštějí nulové hodnoty a vyžaduje se následný přesný deskriptor. Bez mezer,
prefixu, překryvů, multipart, šifrování včetně AES, neznámých metod, speciálních typů
a nerozpoznaných extra polí. Záměrně konzervativní, např. Unix link metadata odmítnuta.
DeflateStream nad přesným intervalem vyžaduje finální blok, pokus za hranici je chyba.
DeflateEnd dokládá omezení read-ahead, přidaný bajt uvnitř deklarovaného úseku může
projít, nepřečtený zbytek a zkrácení selžou. Nikdy bez shody CRC i skutečné délky.

V předání za větou o minimálních hranicích nebyly číselné hodnoty. Zvolený Limits
má 250 000 položek, 256 MiB metadat (lokální i centrální včetně komentářů),
2 TiB vstup i komprimovaná položka, 1 TiB rozbalená položka a 2 TiB celkem.
Rezerva nad běžnými i 10 GiB scénáři při pevném bloku 64 KiB. Bez plošného poměru.
Ochrana růstu indexu navíc 500 000 uzlů, 128 úrovní, 4096 znaků jména, 255 na segment.
Počty a rozsahy se kontrolují před alokací, součty přes zbývající rozpočet.

Creation.Plan pro jeden výstup .zip nebo samostatné archivy do adresáře, kořen nebo
obsah, konflikty Reject/Skip/Number. Junction blokuje se seznamem nebo SkippedLinks,
vstupní hardlink jako obsah. Snapshot položek, kontrola ID, velikosti a mtime při čtení.
Run vrací Result s cestou, stavem, počty, bajty a časem. Progress je po fázích.
ZipSession.Levels odpovídají Store, Fastest, Optimal (výchozí), SmallestSize.
U prázdných položek explicitně Store kvůli příznakům Fastest. Encoding.UTF8 nastaví
bit 11 i pro ASCII. Kontrola hlavičky .NET 10.0.16 ukázala pouze DOS čas a nulovou
délku extra, API ZipArchive neposkytuje přidání UTC pole. Mimo DOS rozsah čas
není garantován. Bez úprav již vytvořeného ZIPu.

### Reprodukce a brána B1

V kořeni Windows x64 SDK 10.0.405 spustit
`powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File tests/RadimHub.ArchiveProcessing.Tests/Run.ps1`.
Vyžaduje již ověřené testovací 7z.exe a 7z.dll z [AT-A setup](SINGULARITY_AT_A.md#reprodukce),
piny ověřuje i test. Bez runtime závislosti. Build a testy pouze projektu testů a enginu.
Výstupy se nepřenášejí Gitem.

- Release 0 chyb/varování, 23/23 PASS, žádné SKIP. Levels ověřil všechny čtyři
  výstupy přes 7-Zip 26.06 x64 t, Foreign opačný směr Store/Deflate včetně SHA-256.
  Planning, Changed, CancelIo, Junction, ReadCancellation, Encoding, Structure,
  Unsupported, Budgets, Empty, CrcVector, Descriptors a LargeOffsets PASS.
- Mutační sestavení jen v ignorovaném at-b/mutations-b1 přes dočasné MSBuild
  CustomAfterMicrosoftCommonTargets nahrazující dva zdroje testovacího buildu.
  Po vypnutí shody jmen LocalIdentity FAIL ještě před předáním spotřebiteli,
  bez vyžádání stránky AmbiguousName FAIL, bez metadata budgetu Metadata FAIL,
  bez CRC DataCrc a EmptyCrc FAIL, bez rovnosti délky ActualLength FAIL,
  bez actual budgetu ActualBudget FAIL (jiný důvod), bez hlídání konce DeflateEnd FAIL.
  V původním sestavení všech osm PASS. Brána B1 splněna.
- Převzato z [AT-A3/A5](SINGULARITY_AT_A.md) a [08-FINAL](BACKUP_FORMAT_V2_08_FINAL.md)
  4 GiB + 1 MiB Store a druhý offset 4 296 015 927, 10 GiB na NTFS a 27 kombinací
  jako historie schopností stejných základních kodeků. Žádné nové měření výkonu,
  fyzický ZIP64 NOT RUN. Nový parser ověřen samostatně přes ZIP64 drátové vzorky
  a virtuální mezeru 2^32 bajtů pro položku i offset, bez alokace či čtení GiB.

**Předání B1** Dokončeno, dále izolovaná registrace projektů a B2. Bez AT-C.
