# SPB-V2-FIX-R13: provozní nedostatky automatiky po FIX A–G

Zadání `SPB-V2-FIX-R13_ClaudeCode.md` schválil uživatel 12. 12. 2026. Rozsah: R13-F01, F02, F03, F04, F06, F07, přímo související bezpečnostní kontrakty, klasifikace Busy, diagnostika a testy. R13-F05 zůstává v 08A. Nové V2 funkce zůstávají interní. Beze změn veřejného V1 timeru, nastavení, startupu, UI, formátu V2, limitů parseru, závislostí, verzí, main a artifacts/current. Implementuje Claude Code, autor FIX-F/G. Vlastní testy nejsou nezávislým review.

Pracovní produktová rozhodnutí pro interní profil: nejasná operace nesmí tiše ukončit zálohování ani se sama vyresetovat. Odlišujeme neprovedenou, bezpečně odloženou, prokázaně trvalou a rozhodnutí vyžadující operaci. Politika 06 zůstává: konfigurace 24 h, 10 nepřipnutých, 1 GiB, archiv 64 MiB; Complete 14 dní, 3, 30 GiB; Custom explicitně; společně 32 GiB včetně pinů a 2 GiB fyzické rezervy. Retence jen podle aktuálního důkazu obnovitelnosti, ManagedCoverage zůstává dočasná.

## R13-A Inventura na 2ff18ea

Výchozí stav: HEAD i origin `2ff18ea347f40ecd7da97a51b543a5c6c2993481`, čistý strom, bez stash, bez cizího WIP.

### Volající a aktivace

Interní automatiku V2 (CheckManagedAsync, RunManagedAsync, CaptureManagedAsync, RecoverCaptureAsync, RetainManagedAsync, RecoverRemovalAsync, TransferManagedAsync, ConfigureManaged, PinManaged, MigrateManaged) volají jen testy a statická metoda `ShellBackupScheduler.CheckManagedAsync`, kterou nevolá Start ani V1 timer. `ManagedCoverage.Qualify` volají jen testy. Veřejná aktivace neexistuje. Veřejný Shell používá V1 `RunIfDueAsync`.

### Stavový model a zámky

Jediná autorita je `automatic-state.json` (envelope 2, ManagedIndex 2, revize, Self identita, migrační intent a commit). Pořadí zámků: privátní adresář (PrivateBackupDirectory), `automatic.lock` (LockIndex, výhradní, neblokující), sdílený writer RestoreGate (EnterLocalBackup), operační `.radimhub-v2-{op}.lock` (výhradní lease publikace), zápis dokumentu `.write.lock`. Restore coordinator drží gate výhradně, writer čeká nejvýše 5 s. Proces, který drží `automatic.lock`, je jediný živý vlastník profilu, protože zámek zaniká s procesem.

Capture, trvalé body:

| Bod | Trvalý stav | Okno do dalšího bodu |
| --- | --- | --- |
| C0 | `Capture` rezervace v evidenci, `Attempt` | žádný artefakt operace |
| P1 | `.lock` (runtime lease, prázdný) | žádná data |
| P2 | `.archive` staging (CreateNew), identita jen v paměti | staging bez trvalé identity |
| P4 | `.intent` receipt s identitou, délkou a SHA | intent bez ready |
| P5 | `.ready` | uzavřitelné přes CloseUnusedAsync |
| P6 | `.ready` → `.publishing` | rename mohl, nemusel proběhnout |
| P7 | staging → finální název | publikováno bez complete |
| P8 | `.complete` | publikováno, nezaevidováno |
| C1 | položka v `Backups`, `Capture` = null | hotovo |

Na 2ff18ea každá kombinace s `Capture` mimo Verified skončí Uncertain. RunManagedAsync pak skončí a CheckManagedAsync vrátí Retention Blocked. Configure, Pin, Retain i Transfer vyžadují `Capture == null`. Profil je tak trvale zablokovaný bez API (F01). Unused po uzavření vede k trvalému NeedsDecision plánu.

Retence: `Deleting` intent (revize r+1) → DeleteOwned pod handle → `.removed` důkaz vázaný na hash pending stavu → FinishRemoval. Mezi DeleteOwned a důkazem je okno, kdy soubor chybí a důkaz nevznikne, protože zapisovatel zanikl spolu se zámkem. FinishRemoval pak trvale selhává, CheckManagedAsync vrací jen Uncertain a capture neproběhne (F02).

Externí kopie: `Copying` → CopyV2Async/Reconcile → Verified/Failed/Uncertain/NeedsDecision, nejvýše 4 pokusy. NeedsDecision je viditelné v BlockedTransfers, zdroj zůstává chráněný.

Migrace: intent, ochranná kopie, kandidát, replace, commit. Pády ověřuje ManagedTests.Migration.

### Reprodukce na 2ff18ea

Nová kopie harnessu z review v `artifacts/spb-v2-fix-r13/harness-A`, výstupy v `artifacts/spb-v2-fix-r13/A/logs`. Původní logy v `D:\ReviewClaude` zůstávají nedotčené. Úpravy kopie oproti review: D05 posouvá i monotónní čas a očekává oddělené lhůty FIX-D.

| Nález | Stav na 2ff18ea |
|---|---|
| F01 | Reprodukováno. Pád při Reserved: zůstane jen zámek a evidence. Pád při zápisu: navíc `.archive` (0 B) a `.lock`. Tři restarty Uncertain, ConfigureManaged odmítne |
| F02 | Reprodukováno. Výjimka po DeleteOwned před důkazem, tři restarty Uncertain bez capture |
| F03 | Reprodukováno. Bez coverage 7 archivů při Count=2, predikát Shellu zelený. Dva plány po 30 GiB přijaty |
| F04 | Reprodukováno. Čtyři zrušení vedou k NeedsDecision |
| F05 | Staticky. DriveInfo pro UNC vyhodí ArgumentException, SupportedDestination UNC odmítá lexikálně |
| F06 | Staticky. Qualify přijme libovolný koordinátor a náhled |
| F07 | Reprodukováno. Po korekci hodin 90 dní bez capture včetně run-now, zeleně |
| OBS-R13-02 | Souběžný CheckManagedAsync vyhodí IOException „busy“ z RecoverCaptureAsync, nikoli Busy |
| Kontroly | F01, F02, F03, F07 a OBS-02 PASS. D05 0 neočekávaných, D03 shodně s 63dec87 |

### Rozpočtová invarianta

- Počet nepřipnutých archivů plánu (Count) a bajty (plán Bytes, profil 32 GiB) jsou různé veličiny. Piny se do Count nepočítají, do bajtů ano. Legacy V1, neúplné, nekvalifikované, externě nevyřízené a nejasné položky se do bajtů počítají vždy.
- Plan.Bytes je strop, ne rezervace. Součet stropů smí přesáhnout 32 GiB jen jako sdílený rozpočet. Skutečný součet evidovaných bajtů a rezervací nikdy nepřesáhne 32 GiB.
- Writer dnes omezuje archiv jen `plan.Maximum` (64 MiB konfigurace, jinak 10 GiB) a volným místem nad 2 GiB. Plánové ani profilové bajty capture nevynucuje, retence bez coverage nic neodstraní. Skutečnou velikost dokládá receipt (délka a SHA souboru), ne manifest.
- Cíl: před capture pod `automatic.lock` spočítat strop = min(plan.Maximum, plan.Bytes − bajty plánu, 32 GiB − bajty profilu − známé rezervace). Strop uložit do rezervace a vynutit ve writeru i při evidenci. Fyzická rezerva zůstává 2 GiB + strop + metadata.

### Souběh

Plán, retence, mirror, konfigurace, pin a rozhodovací API se serializují přes `automatic.lock`. Druhý proces dostane busy. Restore coordinator drží gate výhradně, writer čeká omezeně. Celý profil blokuje jen nečitelná evidence, rozpracovaná migrace, nejasný `Deleting` s možným živým zapisovatelem (vyloučen zámkem) a stav, kdy nelze prokázat nezávislost. Konkrétní nejasná operace blokuje jen svůj plán a retenci.

### Akceptační scénáře

- B: skutečné ukončení procesu při Reserved, během zápisu, před a po intentu, před a po ready/publishing, po rename, po complete, před evidencí a během explicitního uzavření, vždy dva restarty. Prokázaně neprovedené se uzavře jednou s jedním započtením. Vlastněný staging se odstraní jen s důkazem identity. Nejistý, cizí, hardlink, reparse, zamčený nebo podvržený stav zůstane nedotčen. Plus neplatný receipt, stale rozhodnutí, opakované rozhodnutí a pozitivní kontrola s přesnou kadencí.
- C: kill i výjimka po smazání před důkazem, pád po důkazu, dva restarty, cizí náhrada, pin, chybějící náhrada, zachovaný soubor, stale rozhodnutí. Nezávislý plán v rozpočtu pokračuje, vyčerpaný rozpočet dá NeedsDecision.
- D: Count=2 a 6 kontrol bez coverage, prázdná coverage po restartu, kvalifikovaný rollover, pin, neúplná a legacy položka, externí závazek. Dva plány po 30 GiB pod 32 GiB, checked overflow, těsný writer na hranici přesně a o 1 B, chybějící 2 GiB, změna plánu, souběh, přerušená retence. Dále zrušení v každé fázi a čtyři skutečné chyby. Hodiny ±365 dní, drobná korekce, retry, run-now, stale schválení.
- E: falešný koordinátor, alias, cíl mimo prostor, odmítnutí před ApplyV2, validní workspace, úklid podle identity, zrušení.
- F: dva souběžné běhy, vítěz Verified, poražený Busy bez změny evidence.

## R13-B Obnova přerušené capture (F01)

Nový sidecar `.radimhub-v2-{op}.staged` zapíše `PublishV2Async` hned po `CreateNew` stagingu a před prvním bajtem archivu. Obsahuje identitu kořene, operaci a identitu stagingu (svazek + file index). Jde o záznam publikace vedle receiptů, ne o změnu formátu archivu ani manifestu. Nový bod `V2PublicationPoint.Staged` je přidán na konec výčtu.

Rozhodnutí dělá `BackupFiles.RecoverUnpublishedAsync` pod `automatic.lock`, writer gate a výhradním zámkem operace. Pořadí řádků je závazné, platí první shoda.

| Intent | ready / publishing / complete / closing+closed | Finální jméno | Staging | `.staged` | Výsledek |
| --- | --- | --- | --- | --- | --- |
| ne | cokoli z nich existuje | – | – | – | Uncertain → izolace |
| ne | ne | existuje | – | – | Uncertain → izolace (cizí objekt) |
| ne | ne | ne | ne | – | NotPerformed |
| ne | ne | ne | ano | chybí | Uncertain → izolace, staging zůstává |
| ne | ne | ne | ano | identita nesouhlasí | Uncertain → izolace, staging zůstává |
| ne | ne | ne | ano | identita souhlasí | DeleteOwned podle identity → NotPerformed |
| ano | complete + finální archiv odpovídá receiptu | ano | – | – | Verified → evidence |
| ano | closing+closed ověřené (FIX-C) | ne | ne | – | Unused |
| ano | ready, bez publishing/complete | ne | – | – | `CloseUnusedAsync` (FIX-C) → Unused |
| ano | intent bez ready | – | – | – | Uncertain → izolace (ready se zpětně nevytváří) |
| ano | publishing bez finálního jména | ne | – | – | Uncertain → izolace (absence jména není důkaz) |
| ano | jiný nesoulad (identita, hash, BackupId, receipt) | – | – | – | Uncertain → izolace |

Managed vrstva (`RecoverCaptureAsync`):

- NotPerformed / Unused: `Capture` se smaže, plán dostane jedno započtené selhání (`Failures + 1`, retry 15/30/60 min) a záznam `Interrupted` (operace, důvod `not-performed` nebo `closed-unused`, čas). Vše v jednom `Save`, dvojí započtení nelze.
- Verified: zapíše se běžná evidence (`RecordAsync`).
- Uncertain: operace se přesune z `Capture` do `Unresolved` (druh `capture`, důvod `unproven-publication`, rezervované bajty = limit rezervace, jinak `plan.Maximum`). Blokuje jen svůj plán. Ostatní plány, mirrory a retence pokračují. Žádný soubor se nemaže.
- Zrušení během obnovy nic nemění a vrací Cancelled.

Rozhodovací API `DecideManagedAsync(profil, revize, operace, rozhodnutí)` je vázané na pozorovanou revizi a konkrétní operaci. Neexistuje Clear/Force/Forget.

- `Reconcile` znovu vyhodnotí důkazy. Verified se zapíše jen při stejné revizi a scope plánu. Prokázané neprovedení se uzavře jako výše. Jinak se nic nezmění.
- `Retain` označí operaci `Acknowledged`. Plán smí pokračovat, ale záznam, soubory i rezervované bajty zůstávají. Opakované `Retain` se odmítne.

Kompatibilita evidence:

- `ReservedCapture.Limit`, `PlanProgress.Interrupted` a `ManagedIndex.Unresolved` jsou volitelné a při `null` se nezapisují. Dokumenty bez nich mají nezměněný kanonický digest.
- Starší proces dokument s novými poli odmítne (`UnmappedMemberHandling.Disallow`), tj. fail-closed.
- `Unresolved` má nejvýše 64 položek. Operace jsou unikátní napříč evidencí.

Testy R13-B (skutečné ukončení procesu, vždy dva restarty v nových procesech):

| Bod | Očekávání | Výsledek |
| --- | --- | --- |
| Reserved (před stagingem) | NotPerformed, 1 selhání, retry, bez zbytků | PASS |
| StagingCreated (staging bez `.staged`) | izolace, staging zůstává, plán blokován, Failures 0 | PASS |
| StagingRecorded | DeleteOwned podle identity, 1 selhání | PASS |
| PublicationReady (intent+ready) | CloseUnused, `closed-unused`, 1 selhání | PASS |
| PublicationRenamed, Published, Recording, Recorded | Verified → evidence | PASS |
| Podvržená kopie finálního archivu (jiná identita) | izolace, oba soubory zachovány | PASS |

Rozhodovací testy: stale revize, neznámá operace a opakované `Retain` jsou odmítnuty. `Reconcile` bez nového důkazu nemění revizi ani soubory. Po `Retain` je plán odblokován, nová capture je Verified a izolovaná operace zůstává evidovaná.

Sady: Backup.Tests `--managed` 4/4, plná Backup.Tests 24/24 (Release, `artifacts/spb-v2-fix-r13/B/`).

## R13-C Chybějící objekt během odstranění (F02)

`RecoverRemovalAsync` pod `automatic.lock` a writer gate:

| Soubor položky | Důkaz `.removed` | Výsledek |
| --- | --- | --- |
| existuje | – | beze změny: ověření identity a zrušení záměru (FIX-B), jinak Uncertain |
| chybí | existuje a odpovídá | potvrzení odstranění (beze změny) |
| chybí | existuje, ale neodpovídá | Uncertain, `Deleting` zůstává (neplatná evidence = fail-closed) |
| chybí | chybí | nové: `RetentionStatus.NeedsDecision` |

Při stavu NeedsDecision:

- `Deleting` se přesune do `Unresolved` (druh `removal`, důvod `unproven-{count,bytes,total}`, artefakt, plán, revize plánu, 0 rezervovaných bajtů).
- Položka zůstává v evidenci, započítává se do rozpočtu a není kandidátem ani ponechanou náhradou (`unresolved`).
- Důkaz odstranění se dodatečně nevyrábí a mazání se nepředstírá.
- Receipt položky se před přesunem ověří, jinak Uncertain.
- Retence je jako celek ve stavu NeedsDecision, dokud je některá nerozhodnutá removal operace (`ManagedRetention.Plan` vrací NeedsDecision bez odstranění).
- `CheckManagedAsync` po přesunu pokračuje. Nezávislé plány zálohují, mirrory běží. Plán dotčené položky je blokován do rozhodnutí.

Rozhodnutí přes stejné API jako v R13-B:

- `Reconcile` uzavře záznam jen tehdy, když původní objekt existuje a ověří se proti receiptu (identita, délka, SHA). Výsledkem je Verified a položka zůstává.
- Pokud objekt chybí, `Reconcile` nic nezmění. Cizí objekt pod stejným jménem se odmítne a nic se nezmění.
- `Retain` záznam potvrdí. Položka zůstává evidovaná a chráněná. Retence ostatních položek a plán smějí pokračovat.

Testy (Restore.Tests):

- `RemovalCrash`: skutečné ukončení procesu při Removed a dva restarty. Výsledek je izolovaná removal operace, profil neblokován, 3 položky zachovány. Dále stale revize, `Reconcile` beze změny, `Retain`, retence vrací `unresolved` bez odstranění, nová capture stejného plánu Verified, všechny soubory zachovány.
- `Retention`: přerušení po záměru, objekt přesunut pryč, NeedsDecision a retence NeedsDecision. Cizí soubor pod jménem se odmítne bez změny. Návrat původního objektu → `Reconcile` Verified, `Unresolved` prázdné. Pak původní kvalifikovaná retence Satisfied.

Výsledky: Restore.Tests `Managed`, `Retention` a `RemovalCrash` 3/3, Backup.Tests `--managed` 4/4, RadimHub.Tests `--settings-integration` 15/15 (konzument `CheckManagedAsync`). Vše v Release, `artifacts/spb-v2-fix-r13/C/`.

## Stav předání

- R13-A hotovo: inventura, reprodukce na 2ff18ea a akceptační scénáře.
- R13-B hotovo: obnova přerušené capture, `.staged`, izolace `Unresolved` a rozhodovací API s testy ukončení procesu.
- Budget pro izolované rezervace se vynucuje až v R13-D.
- R13-C hotovo: chybějící objekt bez důkazu je izolované rozhodnutí. `Reconcile` a `Retain` pro removal.
- Další krok R13-D (rozpočty a rollover, klasifikace zrušení, anomálie hodin).
