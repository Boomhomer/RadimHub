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

D po a925438. [Workspace](../src/RadimHub.Restore/DiskRestoreWorkspace.cs) měří monotónně přípravu s kooperativním rušením do 2 h, rozhodnutí 30 min od ověřené vazby a jednorázový claim do 2 h s kontrolou před rename. Nejde o přerušení blokujícího systémového volání. Časovač rozhodnutí se pod zámkem odpojí při převzetí. Po rename rozhoduje žurnál. DiskPreview ClaimContract DiskApply 3/3 včetně posunů UTC, 45 minut přípravy, rozhodnutí po 29 minutách, claim 60 a 121 minut a souběžného Dispose. Opraveno CA1416 měřicího bodu.

Passes 1/1. U kolekce s původním členem stejně velkým jako vstup, 2 a 32 MiB, Replace a Merge. Počítají se plné průchody hashovanými soubory v Restore, včetně kopírovacích čtení, nikoli systémová volání. Navíc proběhne kontrola ZIP a položek readerem. Preview pro obě varianty zdroj 1, živé členy 4, staging 3. Apply zdroj 1, živé členy 23/28, staging 3, kandidátní členy 21/27, chráněné členy 3. Na 32 MiB průchody celkem 1107718452/1476817204 B. Wall a CPU v ms, vzorkované RSS a logická špička souborů fixture v B na kontrolních bodech.

| MiB a režim | Wall | CPU | RSS | Disk |
|---|---:|---:|---:|---:|
| 2 Replace | 1208 | 531 | 51302400 | 10587792 |
| 2 Merge | 1039 | 672 | 57827328 | 12684943 |
| 32 Replace | 2883 | 3281 | 66674688 | 167874195 |
| 32 Merge | 4237 | 3453 | 67096576 | 201428631 |

Bez přenosu hashů přes ztrátu handle, změnu fáze nebo revize. U kolekce pin adresáře nezaručuje neměnnost členů, žádné slučování bez důkazu. Velká kolekce s velkým originálem zůstává pro 08A, souběžný host bez dohody o velkém měření. 10 GiB není SLA. Zbývá E–G.

E po 848f78c. [Diagnostika](../src/RadimHub.Restore/RestoreCoordinator.Diagnostics.cs) pod gate odděluje deklarovanou fázi, zjištěný stav a důkaz ochrany. Export do nového lokálního souboru je omezen na ověřené otisky a stavové kódy. Neobsahuje cestu ani obsah kopií, neslouží jako vstup obnovy. Rename a undo opakují jen prokázaný konflikt sdílení se čtyřmi prodlevami 10–80 ms a kontrolou žurnálu i fyzického stavu. Na NTFS zamčený člen způsobil Win32 5 na složce. Po ověření identity nyní nedestruktivní otevření jeho handle prokáže konkrétní konflikt 32/33. Samotná 5 zůstává blokující. V testu přesunutý kandidát při přerušeném návratu ověřujeme na skutečném místě. RecoveryLockOrder a DeferredRecovery 2/2, CollectionEvidence po opravách 1/1 včetně dvou cílů, cizího člena, exportu, dvojího pokusu a obnovení po odemčení. Další F a G.

F po 44a0767. Převzato od Codexu nedokončené necommitované WIP (registrované ID, autorita revize, zařízení, ADS, OBS-03/04), ověřeno a doplněno Claude Code.

- R06-F01: [RestorePlanner.V2](../src/RadimHub.Restore/RestorePlanner.V2.cs) v Prepare před stagingem porovná doménovou ReadRevision s DiskTransaction.Authoritative (identita, délka a SHA souboru, u kolekce CollectionSnapshot). RevalidateTargets totéž opakuje pod gate. Nesoulad je RestorePlanChangedException před claim, bez kandidátů a pending. DiskContracts pokrývá pozitivní kontrolu, revizi jen z obsahu, výměnu identity se stejnými bajty mezi preview a apply a kolekci s revizí jen z obsahu.
- R01-F01: RequireOmissions před stagingem přijímá jen jedinou omisi kalendar.workspace komponenty Kalendar s vybraným kalendar.calendar. Pod gate platí shodné pravidlo žurnálu. Omissions odmítá omisi jiné komponenty, dvě omise, povinný cíl, závislý cíl bez kalendáře a MayOmit false, bez kandidátů, pending a změn. Pozitivní kontrola potvrdí Incomplete a commit. Reálné CAL-R07/R09 Merge/Replace: Compat 4/4 a Calendar Transfer 15/15.
- R07-F01: Logická ID se dál porovnávají bez ohledu na velikost písmen. V2Reader, seal a ManagedCoverage kanonizují na registrované ID. Manifest odmítá dvojice lišící se jen velikostí písmen u komponent i souborů. Názvy ZIP zůstávají přesné. Pokryto DiskContracts (archiv „fixture“, výběr „FIXTURE“, seal „Fixture“) a V2 Structure. V1 Routing beze změny.
- R06-F02: BinaryBackupSnapshot.Reserved odmítá CON, PRN, AUX, NUL, CONIN$, CONOUT$, CLOCK$, COM/LPT0–9 a ¹²³ i s příponou a mezerami. Členy kolekce omezuje ValidMember na ASCII, nejvýše 96 znaků a bez koncové tečky. Testy jen syntetické řetězce, zařízení se neotvírají.
- R09-F03/OBS-05: Po výměně platí privátní ACL rodiče, ověřené přes EnsurePrivateRoot. Původní ACL ani ADS se nepřenáší a neslibuje se. Kolekce s jakýmkoli alternativním proudem na adresáři či členu se odmítne. Například i Zone.Identifier stažených souborů tak obnovu zablokuje, fail-closed. Dnes se to netýká žádného produkčního konzumenta, rozhraní je interní (OBS-06). U souborového cíle se ADS nekontroluje. Nový živý soubor je bez proudů a původní metadata zůstávají jen v ochranné kopii do úklidu.
- OBS-03: Poškozený nevybraný payload zastaví preview bez candidate-* a beze změny cílů (DiskPreview).
- OBS-04: DeflateMember.Read synchronně odmítá. ReadAsync(byte[]) se směruje na asynchronní dekódování, test ověří obě cesty.
- OBS-02/OBS-06: Beze změny kódu, zbytkové riziko v G.
- Passes po F: preview živé průchody 4 → 6, Apply 23/28 → 26/31, kvůli autoritativnímu čtení v preview a pod gate. Ostatní počty beze změny.

Testy F (Release, artifacts/spb-v2-fix-cc): Backup 23/23, Restore 49/49, Compat 4/4, Calendar Transfer 15/15. Zbývá G.

### Postup pro 07 při zablokované obnově

1. Nechat běžné zápisy a plánování zastavené. Nevytvářet nový profil přes poškozený. Neodstraňovat marker, pending, žurnál ani jednotlivé členy. Živé cíle mohou být v různých fázích.
2. Vlastník profilu přes Diagnose zkontroluje ID, fáze, nejisté kroky a ochranné kopie. Není-li žurnál nebo marker ověřitelný, nepřebírat jeho údaje. Volitelně ExportDiagnostic do oddělené privátní složky. Pro odborníka zajistit lokální ochranu celého původního stavu včetně metadat.
3. U Deferred uvolnit doložený zámek nebo odstranit vnější příčinu, poté znovu pouze standardní RecoveryLifecycle a Recover s plným ověřením. Opakování bez důkazu nepovoluje zápis. Při shodě může dokončit návrat i z mezistavu bez živého adresáře.
4. U Blocked nebo rozporu identity, ACL, verze či obsahu zachovat všechny důkazy a předat odborníkovi. Bez ruční editace, obcházení gate, nuceného pokračování či selektivního rollbacku. Nekontrolovaný zápis pod stejným účtem je mimo garanci obnovitelnosti.
