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
