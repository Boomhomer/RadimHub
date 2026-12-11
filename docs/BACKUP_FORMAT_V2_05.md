# Backup Format V2 – 05A a 05B

## Schválené zadání

Na feature/backup-v2 od 0fa326316d82da9684b9c21e1031fb9cb2633d5f (čistý strom, ověřen origin) rozšířit [04](BACKUP_FORMAT_V2_04.md). 05A má integrovat interní potvrzený V2 náhled do jediného RestoreCoordinator, koordinaci před RestoreGate, revalidaci, kapacitu, trvalé předání, ochranu originálů, verzi RestoreJournal a rollback jednoduchého diskového i paměťových cílů. Zachovat čtení historické evidence, V1 a startup RecoveryLifecycle. Před 05B doložit bezpečné převzetí a rollback.

05B má kvalifikovat syntetickou spravovanou kolekci, řízené výměny bez přepsání, návrat po pádu, CAL-R07/R09 se Synapse, kapacitní meze, skutečný průchod nad 4 GiB a širší regrese. Udržovat důkazy a předání včetně podmínek 06. Pouze izolovaná syntetická data na privátním pevném NTFS a vlastní procesy. Nejasný stav blokuje zápisy. Žádné skutečné obnovy, aktivace V2, UI, změny formátu, limitů, balíčků, verzí, merge, vydání nebo práce na 06–08. P-01 odloženo.

## Stav předání

05A.1 – výlučný BeginClaim nad stejným semaforem jako čtení a Dispose, společná kontrola registru a revizí, schéma žurnálu 2 s původní mezí 128 cílů a 1 MiB. V1 nepíše nová pole. V tomto mezikroku coordinator odmítá nový žurnál. Trvalé předání, apply a recovery ještě nejsou povoleny.

Release Shell a Restore.Tests prošly. Po doplnění omezení API na Windows kvůli CA1416 prošlo 4/4 scénářů. Lokální log artifacts/spb-v2-05/contract.log. Další krok je implementace řízeného přenosu do pending a návratu jednoduchého souboru.

```powershell
$base = 'artifacts/spb-v2-05'
New-Item -ItemType Directory -Force "$base/work" | Out-Null
dotnet build src/RadimHub.Shell/RadimHub.Shell.csproj -c Release --artifacts-path "$base/shell"
dotnet build tests/RadimHub.Restore.Tests/RadimHub.Restore.Tests.csproj -c Release --artifacts-path "$base/restore"
$restore = "$base/restore/bin/RadimHub.Restore.Tests/release/RadimHub.Restore.Tests.dll"
dotnet $restore "$base/work" --only ClaimContract DiskPreview SharedPlan JournalFailure
```
