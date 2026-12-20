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

**Dokončeno AT-B (B1 + B2)** na větvi `feature/archive-tool-lite` (výchozí stav před AT-B: `42010f6963735e9a71e0d4c9b62015594f10012b`; B1 commitnuto v `9d8b651` + `d9a22a6`). Předáno k nezávislému review; AT-C, merge do `main` ani produkční vydání nebyly zahájeny.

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

**Předání B1** Dokončeno (`9d8b651`, `d9a22a6`).

## B2 – bezpečná extrakce, výběr a dávky

### Architektura a cílová politika (B2-01 až B2-03)

- **Plán a výběr (`Extraction.cs`):** `Extraction.Plan(ZipSession, target?, ids?, conflict)` a `Extraction.PlanMany(sessions, parent?, conflict)`. Výběr pracuje výhradně přes stabilní `Member.Id` z preflight seznamu; výběr složky automaticky zahrnuje potomky včetně prázdných složek, duplicitní/neznámá/prázdná ID jsou odmítnuta (`Problem.Conflict`). Plán ověřuje, že cíl není uvnitř ani totožný se vstupním archivem, drží identitu rodičovského adresáře (`Native.HoldParent`) a ověřuje case-insensitive NTFS (`Native.RequireInsensitive`).
- **Výhradně nová prázdná cílová složka (vědomé bezpečnostní omezení B2-01):** Extrakce vždy cílí na novou neexistující složku (`Conflict.Reject` výchozí, `Conflict.Skip` s reportem, nebo `Conflict.Number` jako `název (2)`). Přímé přidávání jednotlivých souborů do existujícího uživatelského stromu je záměrně odmítnuto před zápisem (splňuje B2-01: bez prokázané odolnosti proti souběžným úpravám existujícího stromu se bezpečně nabídne nová složka).
- **Izolovaný staging a atomická publikace (`Stage.cs`, `StageIo.cs`, `Native.cs`):**
  - Staging vzniká na stejném svazku vedle cíle (`.singularity-{op:N}.stage`) s privátní DACL aktuálního uživatele (`PrivateAcl`, bez dědění cizích ACL/ADS/reparse).
  - Každý potomek je zakládán přes `NtCreateFile` s `FILE_CREATE` a `OBJ_DONT_REPARSE` relativně k drženému directory handle (bez druhého překladu nadřazené cesty).
  - Každá vybraná položka prochází během zápisu ověřením CRC32, skutečné délky a limitů (`session.Read`); před publikací se uzamknou ACL všech uzlů stagingu (`Native.Protect(..., true)`), ověří se identita (`Volume` + `Index`) a absence cizích položek v adresářích, obnoví se původní `mtime` (DOS / Unix `0x5455` / NTFS `0x000A`), uzavřou se potomci a provede se jediný nepřepisující přesun přes handle (`NtSetInformationFile` s `RootDirectory = parent` a `ReplaceIfExists = 0`).
  - Po úspěšném přesunu se obnoví privátní zápisová ACL; pokud by obnovení ACL selhalo po přesunu, vrací se `Outcome.Partial` s explicitní diagnostikou.
- **Zotavení po pádu (`StageReceipt`, `Extraction.CleanupAbandoned`):** Volající může ukládat účtenky mimo staging (`RunWithReceipts`). Zotavení ověřuje `Operation`, `Root`, relativní segmenty i `Volume` + `Index` každého uzlu před smazáním; nikdy neprovádí rekurzivní mazání neznámých složek a nikdy nesmaže cizí `.singularity-*.stage`.
- **Dávky (`Batch.Run`, `IArchiveJob`):** Sériová fronta pro libovolnou kombinaci `Creation` a `Extraction` s předem viditelnými plány, kooperativním zrušením (`CancellationToken`) a individuálními výsledky (`Completed`, `Skipped`, `Partial`, `Cancelled`, `Failed` + `Reason`). Žádný pozadní scheduler ani závislost na Shellu.

### Kontrakty enginu pro AT-C

- `ZipSession.Open(path, limits?, codePage?)` → neměnný `Entries` (`Member.Id`, `Name`, `Directory`, `Size`, `Packed`, `Method`, `ModifiedUtc`), `Verify(...)`, `ReadEntry(...)`.
- `Creation.Plan(...)` a `Extraction.Plan(...)` / `Extraction.PlanMany(...)` implementují `IArchiveJob` (`Target`, `Run(progress, token)`) a vrací `Result` (`Status`, `Target`, `InputBytes`, `OutputBytes`, `Entries`, `Elapsed`, `Reason`, `Detail`, `CreatedPath`).
- `Batch.Run(jobs, (index, update) => ..., token)` pro napojení na existující `ITaskService` v AT-C.
- `Extraction.RunWithReceipts(...)` a `Extraction.CleanupAbandoned(receipts)` pro bezpečný úklid po pádu procesu.

### Reprodukce a výsledky AT-B2 (Release win-x64)

Spuštěno `powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File tests/RadimHub.ArchiveProcessing.Tests/Run.ps1` (SDK 10.0, Release, 0 chyb, 0 varování):
- **40/40 PASS, 0 FAIL, 0 SKIP**:
  - Regrese B1 (23/23 PASS): `LargeOffsets`, `CrcVector`, `Empty`, `Descriptors`, `Encoding`, `AmbiguousName`, `LocalIdentity`, `DataCrc`, `EmptyCrc`, `ActualLength`, `ActualBudget`, `Metadata`, `Budgets`, `Structure`, `Unsupported`, `DeflateEnd`, `ReadCancellation`, `Levels`, `Foreign`, `Planning`, `Changed`, `CancelIo`, `Junction`.
  - Nové testy B2 (17/17 PASS): `Full`, `Selection`, `LegacyExtraction`, `WindowsNames`, `Aliases`, `Times`, `ExtractLimits`, `SpaceIoCancel`, `Batch`, `TargetSwap`, `PublishRace`, `Reparse`, `HardlinkStage`, `Sealed`, `ForeignStage`, `CrashRecovery` (skutečný pád podprocesu `Kill()` + cizí staging vedle), `Sentinel` (SHA-256 souboru mimo cílový strom beze změny).
- **Mutační ověření klíčových ochran B2** (v ignorovaném `artifacts/archive-tool/at-b/mutations-b2` přes MSBuild `CustomAfterMicrosoftCommonTargets`, bez úpravy verzovaných zdrojů; po běhu uklizeno):
  - `M1_TargetSwap` (vypnuta kontrola `hold.Id == parent` v `Extraction.cs`) → `TargetSwap` **FAIL**; s ochranou **PASS**.
  - `M2_SpaceCheck` (vypnuta kontrola `free >= RequiredBytes` v `Extraction.cs`) → `SpaceIoCancel` **FAIL**; s ochranou **PASS**.
  - `M3_SealedAcl` (vypnuto `Native.Protect(node.Handle, true)` v `Stage.cs`) → `Sealed` **FAIL**; s ochranou **PASS**.
  - `M4_ForeignStage` (vypnuta kontrola `nodes.ContainsKey(...)` v `Stage.cs`) → `ForeignStage` **FAIL**; s ochranou **PASS**.
  - `M5_ReceiptIdentity` (vypnuta kontrola `Volume`/`Index` v `Stage.Match`) → `CrashRecovery` **FAIL**; s ochranou **PASS**.
  - `M6_RenameNoOverwrite` (vypnuto `Targets.CheckNew` v `Stage.cs` + `ReplaceIfExists = 1` v `Native.Rename`) → `PublishRace` **FAIL**; s ochranou **PASS**.
- **Převzaté důkazy (NOT RUN v AT-B):** fyzické 4 GiB / 10 GiB ZIP64 testy a 27 výkonnostních benchmarků převzaty z [AT-A](SINGULARITY_AT_A.md) a [Backup V2 08-FINAL](BACKUP_FORMAT_V2_08_FINAL.md); celý Shell a obecné UI RadimNexusu nesestavovány ani nespouštěny dle zadání.

### Známá omezení a odmítnuté varianty

- Pouze standardní ZIP/ZIP64 Store (0) a Deflate (8); TAR/GZIP/7Z/RAR/BZIP2/XZ/ZSTD/RHA odloženy.
- Šifrované archivy (včetně AES), multipart, neznámé metody, symlinky/junctions/reparse, case-sensitive NTFS cíle a přímá extrakce do existující složky jsou explicitně odmítnuty.
- CRC32 chrání integritu proti poškození, nikoli autenticitu proti útočníkovi.

## Verdikt předání AT-B

**GO** k nezávislému review celé etapy **AT-B (B1 + B2)**. Práce zastavena před AT-C.
