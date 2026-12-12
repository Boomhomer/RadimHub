# SPB-V2-FIX po etapě 06

Schváleno na feature/backup-v2 od 63dec8758d5a383bb12faae5fc2a2a5ff5252c27. Statický report SPB-V2_REVIEW_01-05_Claude.md nad c5beb78, 5 P2 a 8 P3. Závazný rozsah A inventura a ochrana 06, B recovery inventář a staging, C publikace, D časové fáze a měření, E diagnostika a retry, F kontrakty, G kvalifikace. Každý blok ověřit, uložit a odeslat. Pouze vlastní syntetická data, lokální privátní NTFS. Bez zásahu do nezávislé kvalifikace, veřejných cest, 07/08, formátu, limitů, balíků, verzí, vydání nebo main.

## Mapa před opravami
ID R jsou SPB-R. Pokud není uvedeno jinak, zdroj je v src/RadimHub.Restore. Písmeno určuje opravný checkpoint, vlastník odpovídá za uvedenou bránu.

| ID | Stav na 63dec87 a důkaz | Blok, vlastník, mez |
|---|---|---|
| R05-F01 | Upravený dopad. BackupEngine.ExportV2InternalAsync propaguje konfiguraci, AutomaticBackups.Mirror už odděluje stav | C Backup před 07 |
| R04-F01 | Potvrzeno, DiskRestoreWorkspace sdílí lhůtu přípravy a rozhodnutí | D Restore před 07 |
| R08-F01 | Upravený dopad, RecoveryArtifacts nezahrnuje diskové členy, ManagedRetention jej nevolá | B Restore před 07 |
| R05-F02 | Potvrzeno, BackupFiles.V2 po Intent a před rename vrací Cancelled, 06 má rezervaci bez uzavření | C Backup před 07 |
| R09-F01 | Potvrzeno, RestoreCoordinator.Recover chrání Blocked bez postupu eskalace | E Restore před 07 |
| R09-F02 | Potvrzeno, LocalBackupFile.LastError vnořuje Win32Exception | E Storage před 07 |
| R01-F01 | Potvrzeno, RestorePlanner.V2 a žurnál mají různě obecnou omisi | F Restore před 07 |
| R06-F01 | Potvrzeno, PreviewV2Async porovnává vlastní revizi cíle se sebou | F Restore před 07 |
| R07-F01 | Potvrzeno, výběr bez ohledu na velikost písmen proti přesnému ID při revalidaci | F Restore před 07 |
| R03-F01 | Potvrzeno, V2Reader a BackupRegistry propouštějí část chyb převodu | C Backup před 07 |
| R06-F02 | Potvrzeno, BinaryBackupSnapshot a kolekce postrádají kontrolu zařízení | F Backup před 07 |
| R09-F03 | Potvrzeno, výměna přenese ACL připravené složky | F Restore před 07 |
| R04-F02 | Potvrzeno, ApplyV2 vytváří staging před trvalým claim bez úklidu | B Restore před 07 |
| GAP-01 | Potvrzeno, review bylo statické | nezávislý kvalifikátor před aktivací |
| GAP-02 | Potvrzeno, 58fece1 byl jeden soubor | D Restore 08A |
| GAP-03 | Potvrzeno, jiné svazky a napájení mimo profil | Storage 08A |
| GAP-04 | Potvrzeno, chybí runbook | E Restore před 07 |
| GAP-05 | Potvrzeno, omezené mutace | G Backup před 07 |
| GAP-06 | Potvrzeno, rozsah čtení adaptérů v review | G vlastníci adaptérů po integraci Prismu |
| GAP-07 | Potvrzeno, nuspec nedoložen v review | G Backup před 07 |
| GAP-08 | Potvrzeno, spolupracující procesy pod stejným účtem | E Storage před aktivací |
| OBS-01 | Upravený dopad, opakované čtení existuje, redundantnost jednotlivých kontrol neprokázána | D Restore 08A |
| OBS-02 | Potvrzeno, ZipPreflight očekává přesný descriptor | G Backup každý upgrade runtime |
| OBS-03 | Potvrzeno, V2ReadSelection přijímá data během iterace | F Restore před 07 |
| OBS-04 | Potvrzeno, DeflateMember.Read synchronně čeká | F Backup před 07 |
| OBS-05 | Potvrzeno, Merge přenáší hlavní stream | F Restore před 07 |
| OBS-06 | Potvrzeno, IDiskTransactionTarget je interní | F Restore až s dalším konzumentem |

## Ochranné hranice A
[Evidence 06](BACKUP_FORMAT_V2_06.md). [ManagedRetention](../src/RadimHub.Backup/ManagedRetention.cs) vybírá jen z automatic-state.json. [Apply](../src/RadimHub.Backup/AutomaticBackups.Retention.cs) znovu ověřuje oba archivy pod handle a gate. RecoveryArtifacts není voláno z evidence, plánování, externího retry ani kvalifikace. Recovery kopie původních dat, journal a claim patří výhradně obnově. Pin a externí závazek chrání zdroj, neúplnost neprokazuje náhradu. Rezervace bez receipt a záměr odstranění blokují další změny. V1 odmítá verzi 2, ochranná kopie zůstává pod původním hashem. Bez důkazu nejnovější úplné náhrady už ani částečná kvalifikace neposune hranici ke starším archivům.

[ManagedCoverage](../src/RadimHub.Restore/ManagedCoverage.cs) zaniká s procesem. Pro budoucí provoz navrhujeme samostatný podepsaný kvalifikační protokol izolovaného Replace s verzí kontraktu, runtime, adaptéry, profilem, výběrem a závislostmi, identitou, délkou a SHA konkrétního archivu. Při změně kteréhokoli pole, odvolání podpisu či ztrátě důkazu blokovat. Bez automatické živé obnovy a bez druhé evidence vlastnictví.

## Stav předání

A od 63dec87. Backup.Tests --managed 4/4 včetně odmítnutí V1 pin i běhu nad V2 a částečného pokrytí. Release v artifacts/spb-v2-fix, pracovní adresář work, lokální A.log. Zbývá B–G, další inventář a staging.

B po c811ab9. [RecoveryArtifacts](../src/RadimHub.Restore/RecoveryArtifacts.cs) pod výhradním gate využívá RestoreJournal.Read, společné VerifyDirectory, VerifiedRecoveryCopy, DiskTransaction.Revision a CollectionSnapshot.Read. Pro Committed ověřuje protected, pro RolledBack candidate a přesnou množinu členů. VerifiedV2Archive označuje jen dochované důkazy bez potvrzení dnešního živého stavu či doménové obnovitelnosti, Cleanup Never. Aktivní marker/pending potlačí klasifikaci archivů. Staging je pouze k prohlídce. [ClaimStaging](../src/RadimHub.Restore/ClaimStaging.cs) eviduje vlastní identity jen do prvního pokusu o rename. Při chybě před ním hlásí PreclaimCleanupComplete, neznámé členy nebo nedoložené rozpracované kopie ponechá. Po pádu nic nesbírá. Restore.Tests --only DiskApply Mixed Collection 3/3, po doplnění sentinelu DiskApply 1/1. Další C–G.

C po 423976d. [Closure](../src/RadimHub.Backup/BackupFiles.Closure.cs) používá výhradní lock operace a nové pomocné doklady verze 1 s identitou kořene a přesným původním intentem. Pozitivní ready se před pokusem o rename spotřebuje přesunem na publishing. Jen explicitní CloseUnusedAsync s ready, bez cíle a dokončení, po ověření identity, délky, SHA a struktury stagingu, smí zapsat closing, odstranit vlastní staging pod handle a potvrdit closed. Restart opět vyžaduje ready a closing. Starší receipty zůstávají čitelné, bez ready nelze operaci uzavřít. Rezervace po Unused vyžaduje rozhodnutí, neposune úspěch. Cizí obsah a nejistota zůstávají chráněné. Externí validace názvu, ID a typu disku před kopírováním, UNC odmítnut lexikálně. Programové chyby V2 adaptéru se neklasifikují plošně jako data. Při neočekávané chybě zůstává lokální receipt k rekonciliaci podle ID.

První Backup 22/23 odhalil zrušení v BeforeIntent. Doplněna kontrola před samotným zápisem, Backup.Tests --publication 1/1 včetně sedmi skutečných ukončení procesu, tří bodů uzavření, doménových chyb a externí izolace. Zbývá D–G.
