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

Testy F (Release, artifacts/spb-v2-fix-cc): Backup 23/23, Restore 49/49, Compat 4/4, Calendar Transfer 15/15. F uložen v 6776b2a.

G po 6776b2a (Claude Code).

- GAP-05: [V2ZipFixtures](../tests/RadimHub.Backup.Tests/V2ZipFixtures.cs) tvoří ZIP ručně. Pozitivní kontroly pokrývají 48 přijatých forem: ZIP64 velikosti v lokální i centrální hlavičce, ZIP64 offset a nepodepsaný ZIP64 descriptor u každého člena včetně manifestu. 16 mutací, každá s přesnou kategorií i důvodem: hlavička, délka a záporná hodnota extra pole, posun offsetu, nesoulad lokálních a centrálních ZIP64 velikostí, CRC a obě délky descriptoru, descriptor bez ZIP64 nebo s hodnotami v hlavičce, konzistentně deklarovaná delší či kratší délka Deflate, konzistentně chybné CRC a druhý Deflate proud v deklarovaném rozsahu. Skutečný writer nad 4 GiB dokládá jen kvalifikace 10 GiB, ta se neopakovala, protože se writer nezměnil.
- GAP-07: SharpZipLib 1.4.2, nuspec MIT (licenses.nuget.org/MIT), repozitář icsharpcode/SharpZipLib commit 33f64eb0f28cdd2b084cb822fcc224c7c5aba553, pro net6.0 bez závislostí. contentHash v lock souborech Backup a XmlFeeds se shoduje s .nupkg.metadata a s `dotnet nuget verify --all`. Podpis repozitáře nuget.org ověřen, exit 0. Backup používá jen Inflater a Crc32.
- GAP-06: Compat ověřuje pět produkčních adaptérů, Prism 1–3, Calendar 1–2, CAL-R07/R09 a Synapse. Synapse plánování a transakční validace podle dokumentu 05.
- RecoveryArtifacts: v produkčním kódu jej nevolá nic, jen dva komentáře. Retence 06 maže výhradně přes ManagedRetention a LocalBackupFile.DeleteOwned pod handle, recovery evidence tedy není autoritou mazání.
- Harness R13 z dynamického review (mimo repozitář, artifacts/spb-v2-fix-cc/harness) sestaven proti aktuálnímu kódu. D03: 21 adversariálních ZIP případů odmítnuto, shodně s 63dec87. Jediná odchylka gap-before-first-member se směruje jako UnknownFormat místo Structure, stejně jako na 63dec87. D05: simulované hodiny po FIX-D posouvají i monotónní čas. Výsledky: 30 min 01 s odmítnuto, 29 min přípravy + 2 min rozhodnutí potvrzeno, R04-F02 nechá cizí změnu, R07-F01 kanonizuje „NOTES“ a odmítne Notes+notes, 0 neočekávaných. R13-F01 až F04 a F07 se stále reprodukují, viz tabulka R13.

Konečné sady G nad 2f5e0d0 (čistý strom, Release, nový izolovaný adresář artifacts/spb-v2-fix-g, vlastní TEMP pro každou sadu): Backup 24/24, Restore 49/49, Compat 4/4, Calendar Transfer 14/15 a po opakování 3× 15/15, Settings Integration 15/15, Settings Shell 7/7, Synapse plánování 10/10, Synapse transakční validace 5/5, build Shell Release 0 varování a 0 chyb. Havarijní scénáře A–F jsou na finálním kódu součástí těchto sad: v publikaci 7 ukončení procesu a 11 bodů selhání. V Restore ukončení V2 procesu ve stagingu a po vazbě, 12 a 9 ukončení v jednotlivých fázích swapu (rollback i commit) a odložení při zámku i rename-lock. V Compat killed child. Dokumentace se poté měnila jen v docs.

Známé nesouvisející selhání: Transfer „stale store cannot overwrite a restored calendar“ jednou selhal na IOException access denied při přesunu staging → pending ve V1 RestoreCoordinator.Prepare, ř. 267. Tento řádek ani TransientFileSystem se od 63dec87 nezměnily. TransientFileSystem.IsTransient opakuje jen UnauthorizedAccessException, ne IOException s 0x80070005, kterou vrací Directory.Move. Pravděpodobně krátké držení čerstvé složky skenerem. Tři opakování prošla. Doporučení pro vlastníka Storage: zvážit zahrnutí IOException s 0x80070005 do omezeného opakování. Mimo rozsah FIX, neopraveno.

Verdikt G: FIX A–G **GO** k nezávislému review oprav. 07 **CONDITIONAL**: zahájit až po konečném nezávislém review oprav, po rozhodnutí vlastníka o R13-F01 a R13-F03 (P2) a po schválení uživatelem. Veřejná aktivace, merge, vydání a změny verzí zůstávají NO-GO. Konečné review nesmí provést autor oprav. Ověřit má sady výše, harness R13 (F01–F07), D03, D05 a tabulku níže. Na jiném počítači je nutné nové sestavení, artifacts se nepřenáší.

## Výsledek FIX
Zdroje: statický report SPB-V2_REVIEW_01-05_Claude.md nad c5beb7891de0acea1f306a7ff0ed6539ee986b6f (5 P2, 8 P3, příloha zadání, není v repozitáři). Rozdělení priorit podle ID je v tomto reportu a zde se neodhaduje. Samostatný zdroj je [dynamické review 01–06](SPB-V2_REVIEW_DYNAMIC_01-06_ClaudeCode.md) nad 63dec8758d5a383bb12faae5fc2a2a5ff5252c27, SHA-256 souboru D94B097F14DE4DDEF795734FE19EDADE618FC1EFEE3C5B953C184C1415918BB9.

| ID | Před (63dec87) | Po | Commit | Test | Zbytkové riziko | Vlastník, brána |
|---|---|---|---|---|---|---|
| R05-F01 | Publikace bez odlišení nejistoty a chyby zrcadla | Trvalá nejistota, ověřené opuštění a chyba zrcadla oddělené | a925438 | Backup --publication, ManagedPublication | Nejistota vyžaduje rozhodnutí, viz R13-F01 | Backup, před 07 |
| R04-F01 | Sdílená 30min lhůta přípravy a rozhodnutí | Monotónní příprava 2 h, rozhodnutí 30 min, claim 2 h | 848f78c | DiskPreview, ClaimContract, D05 | Blokující systémové volání se nepřeruší | Restore, před 07 |
| R08-F01 | Inventář bez diskových členů | Ověřené V2 důkazy, VerifiedV2Archive, Cleanup Never | 423976d | DiskApply, Mixed, Collection, D05 | Inventář nesmaže, úklid ručně dle runbooku | Restore, před 07 |
| R05-F02 | Cancelled po intentu a před rename | Uzavření jen přes CloseUnusedAsync s ready a closing | a925438 | Backup --publication (7 ukončení procesu) | Rezervace bez receipt stále blokuje profil (R13-F01) | Backup, před 07 |
| R09-F01 | Blocked bez eskalace | Diagnose, ExportDiagnostic, runbook, odložení prokázaného sdílení | 44a0767 | RecoveryLockOrder, DeferredRecovery, CollectionEvidence | Blocked zůstává ruční | Restore, před 07 |
| R09-F02 | LastError vnořuje Win32Exception | Klasifikace prochází vnitřní výjimky na kód 5, 32 a 33 | 44a0767 | CollectionEvidence | Samotný kód 5 dál blokuje | Storage, před 07 |
| R01-F01 | Omise planneru obecnější než žurnál | Jediná kalendar.workspace v preview i pod gate | 6776b2a | Omissions, Compat, Calendar Transfer | Další omise vyžaduje změnu kontraktu | Restore a Calendar, před 07 |
| R06-F01 | Revize cíle porovnaná sama se sebou | Doménová revize = autorita jádra před stagingem a pod gate | 6776b2a | DiskContracts | Jedno čtení navíc (Passes) | Restore, před 07 |
| R07-F01 | Výběr bez ohledu na velikost písmen vs. přesné ID | Kanonizace na registrované ID, kolize odmítnuty, ZIP přesně | 6776b2a | DiskContracts, V2 Structure, D05 | Žádné známé | Restore, před 07 |
| R03-F01 | Část chyb převodu projde | Format/Overflow/Argument chyby jako BackupReadException | a925438 | Backup Structure, Routing | Programové chyby adaptéru se neklasifikují jako data | Backup, před 07 |
| R06-F02 | Rezervovaná jména zařízení | Odmítnuta v názvech snapshotu i členech kolekce | 6776b2a | Collection (syntetické řetězce), D03 | Zařízení se neotevírají, jen lexikální kontrola | Backup, před 07 |
| R09-F03 | Výměna přenese ACL připravené složky | Privátní ACL rodiče ověřen, metadata se nepřenáší | 6776b2a | Collection | Původní ACL a ADS se neobnovují | Restore, před 07 |
| R04-F02 | Staging před claim bez úklidu | ClaimStaging eviduje vlastní identity do rename | 423976d | DiskApply, Unselected, D05 | Po pádu se nic nesbírá, staging k prohlídce | Restore, před 07 |
| GAP-01 | Review bylo statické | Dynamické review 63dec87 a FIX G na aktuálním kódu | — | Viz výše | Konečné nezávislé review oprav chybí | Nezávislý kvalifikátor, před 07 |
| GAP-02 | Benchmark jen jeden soubor | Passes kolekce 2 a 32 MiB | 848f78c | Passes | Velká kolekce | Restore, 08A |
| GAP-03 | Jiné svazky a napájení mimo profil | Beze změny | — | — | NAS, SMB a výpadek napájení neověřeny | Storage, 08A |
| GAP-04 | Chybí runbook | Postup pro 07 níže | 44a0767 | — | Ruční zásah odborníka | Restore, před 07 |
| GAP-05 | Omezené mutace | 48 pozitivních forem, 16 přesných mutací ZIP64 a Deflate | 2f5e0d0 | V2ZipFixtures | Skutečný ZIP64 writer jen kvalifikací 10 GiB | Backup, každý upgrade runtime |
| GAP-06 | Rozsah čtení adaptérů | Compat a Synapse prošly | — | Compat, Synapse | Nové verze payloadu | Vlastníci adaptérů, po integraci Prismu |
| GAP-07 | Nuspec nedoložen | MIT, commit, contentHash, podpis | — | dotnet nuget verify | Žádné | Backup, před 07 |
| GAP-08 | Spolupracující procesy pod stejným účtem | Beze změny, garance omezena | — | — | Nekontrolovaný zápis stejným účtem | Storage, před aktivací |
| OBS-01 | Opakované čtení | Změřeno, F přidal autoritativní průchod | 848f78c, 6776b2a | Passes | Výkon velkých kolekcí | Restore, 08A |
| OBS-02 | Přesný descriptor | Regresní brána rozšířena o descriptor fixtures | 2f5e0d0 | V2ZipFixtures | Změna writeru v runtime | Backup, každý upgrade runtime |
| OBS-03 | Data přijímána během iterace | Bez candidate před úplným ověřením | 6776b2a | DiskPreview | Žádné známé | Restore, před 07 |
| OBS-04 | Synchronní čekání Deflate | Bez synchronní cesty, obě async přetížení | 6776b2a | V2 Structure | Žádné známé | Backup, před 07 |
| OBS-05 | Merge přenáší hlavní stream | ADS v kolekci fail-closed | 6776b2a | Collection | Zone.Identifier zablokuje budoucí kolekci | Restore, s prvním konzumentem |
| OBS-06 | IDiskTransactionTarget interní | Beze změny, žádný produkční konzument | — | — | Kontrakt neověřen cizím konzumentem | Restore, s dalším konzumentem |

### Nové nálezy dynamického review (R13)
Původní stav po FIX G (harness R13). Opravy provedla etapa [SPB-V2-FIX-R13](BACKUP_FORMAT_V2_FIX_R13.md) (11c1691 až 5052d03). Stav „opraveno“ je vlastní ověření, ne nezávislé review.

| ID | Priorita | Stav po FIX-R13 | Vlastník, brána |
|---|---|---|---|
| R13-F01 | P2 | Opraveno (R13-B): obnova z vlastních důkazů, izolace nejistého, rozhodovací API | Backup, nezávislé review před 07 |
| R13-F02 | P3 | Opraveno (R13-C): izolované rozhodnutí místo blokace profilu | Backup, nezávislé review před aktivací |
| R13-F03 | P2 | Opraveno (R13-D1): sdílený limit capture, Count rollover jen s důkazem | Backup, nezávislé review před 07 |
| R13-F04 | P3 | Opraveno (R13-D2): zrušení se nepočítá | Backup a Shell, nezávislé review |
| R13-F05 | P3 | Beze změny kódu, dokumentováno | Storage, 08A |
| R13-F06 | P3 | Opraveno (R13-E): `QualificationWorkspace` | Restore, nezávislé review před aktivací |
| R13-F07 | P3 | Opraveno (R13-D3): anomálie hodin jako NeedsDecision | Backup, nezávislé review před aktivací |
| SPB-V1-RENAME-TRANSIENT | P3 | Reprodukováno izolovaně, V1 neopraveno | Vlastník V1 obnovy, samostatné rozhodnutí |
### Brány P-01 až P-07
Samostatné rozhodovací brány z dokumentu 02, FIX je nemění, jen doplňuje důkazy.

| ID | Stav po FIX | Vlastník, brána |
|---|---|---|
| P-01 | Rozšířené mutace ZIP64 a Deflate, nezávislé review parseru stále chybí | Vlastník formátu, před stabilizací a aktivací |
| P-02 | Privátní ACL po výměně ověřen, ADS fail-closed. NAS a napájení neověřeny | Storage, 08 |
| P-03 | Autorita revize a lhůty opraveny, diagnostika a runbook. Nezávislé review oprav chybí | Restore, před 07 |
| P-04 | Omise zúžena na jediný kvalifikovaný cíl. Politika a UI zůstávají | Calendar a Shell, 07A |
| P-05 | Beze změny | Vlastník publikace, 08A |
| P-06 | R13-F01 a F03 opraveny ve FIX-R13, čekají na nezávislé review | Backup a uživatel, před veřejnými předvolbami v 07 |
| P-07 | Compat a Calendar Transfer prošly | Vlastníci adaptérů, při změně payloadu |

### Postup pro 07 při zablokované obnově

1. Nechat běžné zápisy a plánování zastavené. Nevytvářet nový profil přes poškozený. Neodstraňovat marker, pending, žurnál ani jednotlivé členy. Živé cíle mohou být v různých fázích.
2. Vlastník profilu přes Diagnose zkontroluje ID, fáze, nejisté kroky a ochranné kopie. Není-li žurnál nebo marker ověřitelný, nepřebírat jeho údaje. Volitelně ExportDiagnostic do oddělené privátní složky. Pro odborníka zajistit lokální ochranu celého původního stavu včetně metadat.
3. U Deferred uvolnit doložený zámek nebo odstranit vnější příčinu, poté znovu pouze standardní RecoveryLifecycle a Recover s plným ověřením. Opakování bez důkazu nepovoluje zápis. Při shodě může dokončit návrat i z mezistavu bez živého adresáře.
4. U Blocked nebo rozporu identity, ACL, verze či obsahu zachovat všechny důkazy a předat odborníkovi. Bez ruční editace, obcházení gate, nuceného pokračování či selektivního rollbacku. Nekontrolovaný zápis pod stejným účtem je mimo garanci obnovitelnosti.
