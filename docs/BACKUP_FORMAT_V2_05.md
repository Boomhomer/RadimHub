# Backup Format V2 – 05A a 05B

## Schválené zadání

Na feature/backup-v2 od 0fa326316d82da9684b9c21e1031fb9cb2633d5f (čistý strom, ověřen origin) rozšířit [04](BACKUP_FORMAT_V2_04.md). 05A má integrovat interní potvrzený V2 náhled do jediného RestoreCoordinator, koordinaci před RestoreGate, revalidaci, kapacitu, trvalé předání, ochranu originálů, verzi RestoreJournal a rollback jednoduchého diskového i paměťových cílů. Zachovat čtení historické evidence, V1 a startup RecoveryLifecycle. Před 05B doložit bezpečné převzetí a rollback.

05B má kvalifikovat syntetickou spravovanou kolekci, řízené výměny bez přepsání, návrat po pádu, CAL-R07/R09 se Synapse, kapacitní meze, skutečný průchod nad 4 GiB a širší regrese. Udržovat důkazy a předání včetně podmínek 06. Pouze izolovaná syntetická data na privátním pevném NTFS a vlastní procesy. Nejasný stav blokuje zápisy. Žádné skutečné obnovy, aktivace V2, UI, změny formátu, limitů, balíčků, verzí, merge, vydání nebo práce na 06–08. P-01 odloženo.

## 05A – společná transakce

První checkpoint b25ff79. [Interní vstup](../src/RadimHub.Restore/RestoreCoordinator.V2.cs) drží koordinaci cílů v pořadí TargetId před výlučným RestoreGate stejně jako [V1](../src/RadimHub.Restore/RestoreCoordinator.cs). Synchronní streaming nepřenáší zámky přes await. Kontrola registru, identity a SHA zdroje, revizí, komponentových validátorů, rozhodnutí a kapacity se provádí pod gate. Nepodporovaný diskový cíl nebo disková závislost se odmítá. Očekávaná revize jednoduchého souboru váže fyzickou identitu, délku a SHA. Pro ochranu původního souboru se zachovává jeho přesná identita řízeným přesunem pod pending. Dokumenty používají původní VerifiedRecoveryCopy včetně nově kontrolované identity. Společný Execute, Save, RecoverLocked a Archive obsluhují obě verze. V1 Apply a Validate ponechávají odmítnutí preview-only.

| Stav | Vlastník a chování při pádu |
|---|---|
| Bound → PreparingClaim | Náhled vlastní vstupy. Výlučný semafor blokuje další čtení, Dispose čeká, expirace nebo zavření před předáním ruší přípravu. |
| staging-ID | Nová fyzická kopie ve vlastním adresáři pro recovery, ověření zápisu a opakovaná kontrola revizí. Před zveřejněním bez živých změn. Nejasný staging zůstává pro kontrolu. |
| Prepared v pending | Flush a kontrolní čtení žurnálu před rename přes handle. Tento rename přenáší vlastnictví materializovaných kandidátů na recovery, i před paměťovým Claimed. Vstupy náhledu lze po uvolnění lease uklidit nezávisle. Chybějící marker přípustný jen v nezahájeném Prepared se všemi Waiting. |
| ApplyIntent → Applied | ProtectIntent → Protected → PublishIntent → Published. Před a po přesunech bez přepsání se ověřují identity a obsah. Ověřená ochrana předchází publikaci. |
| RollingBack | Ověřit důkazy všech cílů, vracet v opačném pořadí. WithdrawIntent → Withdrawn → ReturnIntent → Returned. Bez cancel. Při chybě zůstanou důkazy blokující zápis. |
| Committed nebo RolledBack | Trvalý výsledek před archivací do completed-ID, až potom odstranění markeru. Žádné automatické přijetí starých vstupů 04. Downgrade s rozpracovaným V2 žurnálem není podporován. Hash obálky není autentizace. |

Release Windows 10.0.26300, SDK 10.0.405, .NET 10.0.16. Shell a spotřebitelé bez chyb. Celý Restore.Tests 39/39 včetně historických scénářů V1, Backup.Tests 19/19 včetně 768 mutací a 4 pádů při publikaci. DiskApply ověřil 12 řízených poruch, cancel, expiraci v ClaimContract, zamčený vstup i cíl, změnu obsahu a identity, nedostatek místa, Dispose a zákaz opakování. Mixed vrátil dokumenty i soubor po chybách 1., 2. a 3. kroku, ověřil commit a Merge dokumentů. DiskCrash ukončil 9 vlastních procesů. ClaimFlushed → Clean, ClaimPublished, AfterClaim a všechny čtyři fyzické přesuny před potvrzením → RolledBack, AfterTerminal a AfterArchive → Committed. Každý výsledek následován Clean v dalším procesu. Kontroly původního souboru a sentinelu přes identitu i obsah. Lokální logy restore-A, backup, mixed, disk a small v artifacts/spb-v2-05.

```powershell
dotnet $restore "$base/work"
dotnet build tests/RadimHub.Backup.Tests/RadimHub.Backup.Tests.csproj -c Release --artifacts-path "$base/backup"
dotnet "$base/backup/bin/RadimHub.Backup.Tests/release/RadimHub.Backup.Tests.dll" "$base/work"
dotnet $restore "$base/work" --tx-small
```

## Stav předání

05A má interní GO pro jednoduchý Replace a kombinaci s dokumenty. Běží fyzický test 05B. Následují kolekce a Calendar se Synapse.

### Historie 05A.1

Výlučný BeginClaim nad stejným semaforem jako čtení a Dispose, společná kontrola registru a revizí, schéma žurnálu 2 s původní mezí 128 cílů a 1 MiB. V1 nepíše nová pole. V tomto mezikroku coordinator odmítal nový žurnál.

Release Shell a Restore.Tests prošly. Po doplnění omezení API na Windows kvůli CA1416 prošlo 4/4 scénářů. Lokální log artifacts/spb-v2-05/contract.log. Další krok je implementace řízeného přenosu do pending a návratu jednoduchého souboru.

```powershell
$base = 'artifacts/spb-v2-05'
New-Item -ItemType Directory -Force "$base/work" | Out-Null
dotnet build src/RadimHub.Shell/RadimHub.Shell.csproj -c Release --artifacts-path "$base/shell"
dotnet build tests/RadimHub.Restore.Tests/RadimHub.Restore.Tests.csproj -c Release --artifacts-path "$base/restore"
$restore = "$base/restore/bin/RadimHub.Restore.Tests/release/RadimHub.Restore.Tests.dll"
dotnet $restore "$base/work" --only ClaimContract DiskPreview SharedPlan JournalFailure
```
