# Backup Format V2 – binární capture a interní náhled 04A/04B

Schváleno pro `feature/backup-v2` od `dd2d7c80cbcf1a52d17fd26fbe3f632389b0e3d7`. Lokální i vzdálený SHA souhlasily a pracovní strom byl čistý. Podklady jsou [B1–B8](BACKUP_FORMAT_V2.md), [kvalifikace 02](BACKUP_FORMAT_V2_02.md) a [produkční čtení, zápis a receipty 03](BACKUP_FORMAT_V2_03.md).

## Schválený rozsah

- 04A doplní volitelný souborový capture do existujícího registru a V2 writeru. Ověří celý soubor, soudržnost zdroje, chyby a rušení.
- 04B doplní interní diskové kandidáty a selektivní návrh obnovy s kapacitním preflightem, integritou, revizemi, potvrzením, CAL-R07 a výslovným náhledem CAL-R09.
- Veřejný export, automatika a obnova používají V1. Implementace živého apply, žurnálu, recovery, retence, práce na skutečných datech, NAS, veřejné schéma, změny verzí a merge zůstávají mimo rozsah. P-01 zůstává k nezávislému review před veřejnou aktivací.

## Volba reprezentativního konzumenta

Produkční registrace Shell, Pathfinder, Prism, Synapse a Calendar zůstávají JSON. Prismovy grafické prvky jsou součástí konkrétního existujícího JSON kontraktu; plošná změna na jiný typ snapshotu by změnila jeho doménovou sémantiku. Synapse má vlastní konzistentní katalogový snapshot s pravidly schvalování, nikoli kopii databáze. Pro 04 proto používáme izolovaný testovací adaptér jednoho publikovaného dokumentu a jeho deklarovaných prostředků. Prochází skutečným produkčním `BackupAdapter`, `BackupRegistry`, `BackupEngine` a writerem. Jde o kvalifikaci sdíleného kontraktu, ne o integraci Mastermindu či nového modulu.

## 04A – Produkční binární snapshot

[BackupAdapter](../src/RadimHub.Backup/BackupRegistry.cs) má interní opt-in `WithFiles`; registrace komponent, stávající veřejné overloady i jejich V1 capture a validátory zůstávají. [BinaryBackupSnapshot](../src/RadimHub.Backup/BinaryBackupSnapshot.cs) převezme od domény právo čtení jedné publikované revize a váže JSON a upozornění na deklarované logické položky. Identitu, délku a SHA-256 souboru dodává záznam publikované revize. Produkční implementace neodvozuje revizi z časové značky. Pod vlastněným ACL a drženými adresářovými handle ověřuje každou identitu a délku. Obsah se znovu hashuje v téže smyčce, která zapisuje ZIP. Místní název je řízený deklarací providera a nepřenáší se do manifestu.

Rozpočet a jedinečnost deklarací se kontrolují před otevřením souborů. Writer si půjčuje jeden souborový handle, drží jej bez sdílení zápisu a odstranění a uvolní jej po dokončení položky nebo chybě; vlastnictví doménového lease končí po revizní kontrole celé komponenty. Každý snapshot je pro jeden capture. Žádné tiché vynechání či retry. Obsah a celý archiv mají původní limity 03; souběh nekooperujících zapisovatelů se zjišťuje hashem, identitou a sdílecími právy na kvalifikovaném NTFS. Snapshot je lokální pro jednu komponentu, bez globálního časového řezu.

**Ověření.** Na Windows x64, místním NTFS, SDK 10.0.404 / .NET 10.0.15, Release build a 19/19 scénářů Backup. Nový test ověřil 8MiB Store dokument, Deflate prostředek, prázdnou položku, druhou JSON komponentu, přesné hashe, čtení nezávislým BCL, V1 bez souborového providera, duplicitu, traversal, zámek, chybějící nebo zkrácený soubor, stejnou délku s jiným obsahem, jinou identitu stejného obsahu, reparse, změnu revize, pokus o souběžný zápis a cancel. Všech 12 převzatých lease uvolněno, dřívější záloha a sentinel ověřeny. Výpis `artifacts/spb-v2-04/04A.log`.

```powershell
dotnet build tests/RadimHub.Backup.Tests/RadimHub.Backup.Tests.csproj -c Release --artifacts-path artifacts/spb-v2-04/backup-tests -v quiet
New-Item -ItemType Directory -Force artifacts/spb-v2-04/test-work | Out-Null
dotnet artifacts/spb-v2-04/backup-tests/bin/RadimHub.Backup.Tests/release/RadimHub.Backup.Tests.dll artifacts/spb-v2-04/test-work
```

Writer používá stejný 64bitový zápis a ZIP64 backend jako v `89ce4c7`. Měření 03 pro zápis z čistého generátoru nepřisuzuje žádný výkon ani konzistenci novému provideru. Větší běh se změří jednou jako společný capture → archiv → náhled v 04B.

## 04B – Interní náhled bez zápisu do cílů

[RestorePlanner.PreviewV2Async](../src/RadimHub.Restore/RestorePlanner.V2.cs) zpracuje pouze stabilní soukromý lokální zdroj. `BackupContentReader` drží ověřený handle a `BackupEngine` půjčí proud čtečce 03A. Odpadá import a jeho druhá fyzická kopie. Nevyhovující umístění i poškozené V2 končí chybou bez fallbacku. Veřejný Shell tento vstup nevolá.

| Fáze | Kontrola a následek |
|---|---|
| Výběr | Nejprve režim, jedinečnost výběru a dobrovolné vynechání podle domény. Manifest musí pokrýt výběr. Binární komponenta potřebuje jeden úplný diskový cíl včetně závislostí. |
| Čtení | Stejný parser, rozpočty, CRC a SHA platí pro celý archiv. Poškození nezvolené položky blokuje výsledek. Pouze vybrané soubory jdou pod generovaná jména. Stav neznámých komponent zůstane ve výstupu, nepodporovaný výběr selže. |
| Ověření | Po přečtení se stejný stabilní soubor znovu hashuje. Teprve poté jsou kandidáty dostupné plánovači. Každé otevření kontroluje svazek, identitu, délku a hash pod čtecím zámkem. |
| Projekce | Sdílený BuildPlan zachovává TargetPreview, remapping, konflikty i společnou projekci Synapse. V2 omezuje součet kopií paměťových kandidátů před kopírováním na 64 MiB. Vlastní alokace domén a metadata mají samostatné limity. |
| Potvrzení | SHA nad strukturovaným JSON váže ID operace, plánu, zálohy, identitu a hash zdroje, výběr, režim, uspořádané volby, vynechání, neúplnost, varování a původní paměťovou vazbu včetně map cest a identit. Disková část zahrnuje cíle, revize, závislosti, změny, konflikty a deskriptory včetně expirace. |
| Revalidace | Opětovné čtení zdroje, revizí, identit úložišť, politik vynechání, závislostí a kandidátů. Po změně je nutný nový náhled. Paměťová projekce má PreviewOnly a CanApply je false. Koordinátor ji odmítne ještě před vstupem do gate a vytvořením žurnálu. |

Budoucí modul musí publikovat JSON odkazy a souborové deklarace ze stejné revize. Adaptér převede logická ID na manifestové vazby, doména ověří úplnost kolekce přes `IDiskPreviewTarget`. Zkušební doména porovná odkazy s celou sadou, nabízí pouze Replace a odmítá Merge. Diskový soubor je součástí jednoho cíle. Produkční modul s binárním Merge dosud kvalifikován není.

### Životnost a kapacita

[DiskRestoreWorkspace](../src/RadimHub.Restore/DiskRestoreWorkspace.cs) drží soukromý adresář NTFS a výlučný zámek pro jeden stagingový kořen. Preparing → Verified → Bound → Released, chyba či cancel vede k uvolnění. Expirace je 30 minut od vytvoření, po navázání běží časovač. Dispose uzavře vstup, počká na právě zapůjčený proud a zkusí smazat jen vlastní ověřené identity přes handle. Náhrada zůstane a CleanupComplete hlásí neúspěch, při chybě plánování také příznak v Exception.Data. Po pádu zanikne potvrzení. HasUnclaimedEntries hlásí pozůstatky, žádné se neotvírají ani nepřebírají. Bez důkazu vlastnictví a vyloučení recovery claim zůstanou na disku. Zámek je trvalý soubor.

[PreviewCapacity](../src/RadimHub.Restore/RestoreCapacity.cs) seskupuje podle fyzického svazku a kontroluje 64bitové součty. Před zápisem počítá celý rozbalený staging do 10 GiB a před každou položkou její velikost. Po dokončení jsou zdroj a kandidáty již alokované. Budoucí ochrana a publikace se přičtou k potřebě vedle původních dat, s rezervou 2 GiB na svazek. Dokumenty používají čtecí odhad bez zápisové sondy. UnknownCapacity znamená podmíněný výsledek. Volné místo nelze zaručit mezi kontrolami. Ověřeno přesnou hranicí, nedostatkem před a mezi zápisy, přetečením, zápornými hodnotami a simulací dvou svazků. Fyzicky se testoval jeden svazek.

### Calendar a Synapse

Skutečný Calendar odděluje poznámky od prezentačního rozložení. Pouze pro přesně vymezený zbývající kalendářový cíl dovolí politika vynechat workspace před jeho čtením. CAL-R09 prošlo pro Merge i Replace se zamčeným poškozeným workspace, včetně společné projekce Synapse. V1 a výchozí V2 bezpečně odmítly obnovu. Vynechání je výslovné a mění potvrzení. Povinný cíl nelze vynechat. Samostatně vyzkoušena chybějící disková závislost. CAL-R07 zachovává neúplnost a známý kód rozložení, cizí kód má obecné označení. Kompatibilita zahrnuje historické payloady Calendar 1–2, Prism 1–3 a pět skutečných adaptérů. Transakční validátor Synapse pod gate zůstává pro 05, veřejná volba vynechání pro 07.

## Kvalifikace 04B

Windows 10.0.26300.0 x64, místní NTFS, SDK a runtime jako u 04A. Release sestavení projektů níže zahrnula Backup, Restore, Integration a konzumenty včetně Shellu. Pro nový průchod čtečkou se znovu spustila celá sada Backup 19/19 včetně 768 mutací (15 přijatých, 753 odmítnutých), publikace a restartů. Restore 13/13 zahrnuje selekci, konflikty, zastaralé revize, společné projekce a V1 rollback. Kompatibilitní harness prošel v obou skupinách.

DiskPreview zkouší poruchy zdroje, náhradu kandidáta totožnými bajty, zámky, reparse, mutaci, expiraci, cancel, souběh otevření a uvolnění, cizí soubor, nevybraný cíl bez čtení a odmítnutí apply. Otisky a identity testovacích živých souborů zůstaly stejné. DiskPreviewRestart ukončil vlastní proces uprostřed stagingu i po navázání plánu. První běh skončil 12/13 kvůli Win32 32 po ukončení procesu. Harness nyní čeká pouze na uvolnění jeho zámku nejvýše 5 s, produkční odmítnutí zůstalo. Oba další běhy prošly. Staré soubory zachovaly identitu a hash, nové potvrzení nepřijalo předchozí hodnotu. Nejde o zkoušku výpadku napájení. Neprováděla se úplná kombinatorika změn každého pole potvrzení, UI ani celá sada RadimHubu. Změna se týká interních datových cest.

### Fyzický průchod nad 4 GiB

Jeden běh, počáteční volno 1 211 797 258 240 B, kontrola čtyř kopií a 3 GiB navíc, kooperativní timeout 20 minut. Generovaný dokument Store 4 362 076 160 B, dále Deflate, prázdná položka a nezvolený soubor. Velké soubory byly skutečně zapsané, bez sparse a NTFS komprese. Porovnána délka a SHA, ověřen úklid vlastních dat.

| Fáze | Sekundy | Bajty souborů |
|---|---:|---:|
| Vytvoření zdrojů | 113,43 | 4 362 108 416 |
| Capture přes WriteV2CandidateAsync včetně flush | 229,37 | 4 362 079 191 |
| Náhled celkem | 489,67 | 4 362 108 160 ve stagingu |
| Z toho průchod čtečkou, materializace, hash zdroje a režie (rozdíl) | 319,99 | bez dalšího importu |
| Z toho doménové plánování včetně kontrolního čtení | 169,68 | bez další kopie |

Špička souběžných délek činila 13 086 295 767 B, přírůstek nad zdroje 8 724 187 351 B. Nezahrnuje zaokrouhlení alokace ani metadata NTFS. Oproti procesu po přípravě zdrojů vzrostlo maximum RSS o 26 750 976 B (25,51 MiB, cíl 256 MiB), vzorkované private bytes o 13 991 936 B. Čtečka ověřuje a materializuje současně. Časy těchto dvou činností zvlášť, receipt publikace ani další moduly z tohoto měření nelze odvodit. Po měření přibyla diagnostika pozůstatků, kontrola identity při revalidaci a dřívější omezení paměťových kopií. Streaming velké položky se nezměnil. Historická 10GiB kvalifikace 03 se na celý nový tok nepřenáší.

### Reprodukce

Po přípravě test-work podle 04A spustit příkazy z kořene. Pro fyzický scénář zkontrolovat volné místo. Logy v ignorovaném adresáři se nepřenášejí.

```powershell
$base = 'artifacts/spb-v2-04'
dotnet build tests/RadimHub.Restore.Tests/RadimHub.Restore.Tests.csproj -c Release --artifacts-path "$base/restore-tests"
dotnet "$base/restore-tests/bin/RadimHub.Restore.Tests/release/RadimHub.Restore.Tests.dll" "$base/test-work" --only DiskPreview DiskPreviewRestart Selective Preview Stale Unselected SharedPlan StaleComponent InvalidComponent ComponentRollback PreviewSections Conflicts Paths
dotnet build tests/RadimHub.Backup.Compatibility.Tests/RadimHub.Backup.Compatibility.Tests.csproj -c Release --artifacts-path "$base/compat-tests"
dotnet "$base/compat-tests/bin/RadimHub.Backup.Compatibility.Tests/release/RadimHub.Backup.Compatibility.Tests.dll" "$base/test-work"
dotnet build src/RadimHub.Shell/RadimHub.Shell.csproj -c Release --artifacts-path "$base/consumers"
dotnet build tests/RadimHub.Restore.Tests/RadimHub.Restore.Tests.csproj -c Release --artifacts-path "$base/physical-build"
dotnet "$base/physical-build/bin/RadimHub.Restore.Tests/release/RadimHub.Restore.Tests.dll" "$base/test-work" --v2-04-qualify
dotnet build tests/RadimHub.Kalendar.Tests/RadimHub.Kalendar.Tests.csproj -c Release --artifacts-path "$base/calendar"
$env:TEMP = $env:TMP = (Resolve-Path "$base/test-work").Path
dotnet "$base/calendar/bin/RadimHub.Kalendar.Tests/release/RadimHub.Kalendar.Tests.dll" --restore --only 'Transfer:'
```

## Stav předání

04A `7bbea8b` má GO pro interní kontrakt s testovacím konzumentem. 04B má GO pro interní náhled na uvedeném lokálním profilu. Commit 04B lze dohledat přes `git log -1 --format=%H -- tests/RadimHub.Restore.Tests/V2DiskQualification.cs`. Calendar Transfer prošel 15/15. Release buildy bez chyb a upozornění. Vlastní velké soubory odstraněny, test-work prázdný, buildy vyčištěny přes dotnet clean. Na jiném stroji znovu sestavit. Nic rozpracovaného v 04. Bez vydání a změny verzí, veřejné funkce se nezměnily.

| Otevřeno | Dopad a odpovědná brána |
|---|---|
| P-01 | Chybí nezávislé review. Vlastník formátu před stabilizací a aktivací zajistí externí posouzení. |
| P-02 | Ověřen úzký soukromý lokální profil. Vlastník úložišť musí před rozšířením doložit další prostředí a souběh. |
| P-03 | Chybí trvalé předání kandidáta a recovery. Restore 05A/05B musí prokázat bezpečné převzetí i zotavení. |
| P-04 | Vynechání je ověřeno v náhledu. Calendar a Restore musí v 05 prokázat izolaci ve všech stavech transakce a v 07 kvalifikovat uživatelskou volbu. |
| P-05 a P-06 | Provozní a veřejné cesty zůstávají blokované do samostatné kvalifikace vlastníky etap 06–08 podle dokumentace 03. |
| P-07 | Kompatibilita ověřena pro uvedené verze. Vlastník každého adaptéru opakuje příslušnou matici při změně kontraktu. |

05A/05B jsou podmíněně připravené k samostatnému zadání. Jediný RestoreCoordinator musí pod RestoreGate opakovat ověření zdroje, kandidátů, domény a revizí, zopakovat RestoreCapacity a před zápisem připnout VerifiedRecoveryCopy. Do stávajícího RestoreJournal bude třeba zpětně kompatibilně uložit důkaz převzetí včetně identit, zachovat čtení starých žurnálů a odmítat nejasné stavy. Až po trvalém převzetí smí odpovědnost za úklid přejít z náhledu na RecoveryLifecycle. Kvalifikovat pády kolem převzetí, publikace a rollbacku. V 04 tento přechod neexistuje. Bez dalšího schválení zastavit před 05. Veřejná aktivace, merge a vydání mají NO-GO.
