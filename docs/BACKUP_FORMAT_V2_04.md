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

## Stav předání

04A ověřena, commit tohoto checkpointu na `feature/backup-v2`. Pokračuje 04B, interní čtečka vybraných prostředků, diskový staging a náhled bez apply.
