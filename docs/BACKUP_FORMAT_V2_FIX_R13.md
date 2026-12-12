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

## R13-D Rozpočty, zrušení a hodiny (F03, F04, F07)

### D1 Sdílený rozpočet a Count

`CaptureLimit` se počítá pod `automatic.lock` před rezervací:

`min(plan.Maximum, plan.Bytes − bajty položek plánu − rezervace nejasných capture plánu, 32 GiB − bajty všech položek profilu včetně pinů a V1 − rezervace všech nejasných capture)`

- Limit se uloží do `ReservedCapture.Limit` a předá writeru (`BoundedArchive`). Evidence odmítne receipt delší než limit.
- Fyzická kontrola je 2 GiB + limit + metadata.
- Limit ≤ 0 nebo jeho dosažení během zápisu vrací nesticky `NeedsDecision` s důvodem `budget`. Staging se odstraní (původní cesta Failed před intentem), bez započtení selhání a bez back-off. Plán dostane `Interrupted = budget`. Žádná stará záloha se kvůli místu nemaže.
- `Plan.Bytes` jsou stropy, ne rezervace. Konfigurace dvou plánů po 30 GiB je přijata, společně je ale drží skutečný limit 32 GiB. API nikde netvrdí, že maxima jsou rezervace, proto není co odmítat.
- Rezervace izolované capture (R13-B) se nově rovná tomu, co její vlastní objekty skutečně zabírají (staging + finální jméno, min. 1 B, max. limit). Writer je mrtvý, protože zámek drží recovery. Při chybě čtení se rezervuje celý limit.
- Count: pokud má plán ≥ Count nepinnutých položek, capture je povolena jen při počtu přesně Count a s coverage, která už dnes kvalifikuje nepinnutou, úplnou, aktuální, nedrženou položku s ověřeným nebo žádným mirrorem. Jde nejvýše o jednu přechodnou položku. Jinak nesticky `NeedsDecision` s důvodem `count-limit`.
- Bez coverage se rollover nepovolí. `AlwaysCoverage`/`NoCoverage` v produkci nejsou. RunNow kvóty neobchází.
- Omezení: plán s položkami blízko `Plan.Bytes` nemá přechodnou rezervu v bajtech. Přechodná položka se musí vejít do stropu plánu. Například Complete 3 × 10 GiB > 30 GiB tedy pro čtvrtou kopii vyžaduje menší archivy. Jde o vědomě konzervativní volbu.

### D2 Zrušení

| Fáze zrušení | Výsledek |
| --- | --- |
| před rezervací | Cancelled, beze změny evidence |
| před intentem | staging odstraněn, Cancelled, `Interrupted = cancelled`, bez započtení a back-off |
| po intentu, před rename | okamžité FIX-C uzavření (`RecoverUnpublishedAsync` bez tokenu), Cancelled, bez započtení |
| po rename | rozhodne evidence: Verified a zápis |
| nejasný výsledek uzavření | Uncertain, `Capture` zůstává pro recovery (R13-B) |

Skutečné chyby se dál počítají 1–4 s retry 15/30/60 min a NeedsDecision.

### D3 Hodiny

- Anomálie nastane, když je `Verified` nebo `Attempt` > now + 5 min, nebo když je `Retry` > now + 60 min + 5 min. Pak runs hlásí `NeedsDecision` s důvodem `clock` (i pro run-now) a plán je v `BlockedPlans`.
- Drobná korekce do 5 minut se jen nespustí.
- Časové značky ani `LastSuccessUtc` se nepřepisují.
- Rozhodnutí `CaptureManagedAsync(..., clockDecision: pozorovaná revize)` povolí jednu řízenou capture, jen při trvající anomálii a stejné revizi. Kvóty a budget platí dál.

### Změny chování existujících testů

- `SettingsIntegrationTests.ManagedSchedule`: posun hodin o −2 dny dříve dával tiché 0 běhů. Nově dává 2× `NeedsDecision`/`clock`. To je oprava F07.
- `SettingsIntegrationTests.ManagedFlow` a Restore `Prepare`: druhá kopie nad Count=1 se nově předává s coverage, která kvalifikuje první. To je oprava F03.
- Restore `Undecided`: plán s drženou položkou je nad Count (`count-limit`). Nezávislý konfigurační plán zálohuje Verified.

### Testy

Nový test `Managed budgets, rollover, cancellation and clock anomalies` (Backup.Tests):

- aritmetika dvou plánů po 30 GiB, rezervace a nula;
- přesná hranice writeru (10 B projde, 11. B je Limit);
- Count=2 a 6 kontrol bez coverage (2× Verified, 4× `count-limit` beze změny revize);
- coverage bez důkazu, jedna přechodná položka, pin;
- strop plánu na polovinu archivu 5× `budget` bez započtení a bez zbytků, pak strop na 1,5 archivu (1× Verified, pak `budget`) a chybějící fyzická rezerva;
- zrušení po stagingu, po ready a po rename;
- hodiny −3 min, −365 dní (run, run-now, přímá capture, `CheckManagedAsync`), stale a neoprávněné rozhodnutí, řízená capture a +365 dní.

Výsledky (Release, `artifacts/spb-v2-fix-r13/D/`): Backup.Tests `--managed` 5/5, plná Backup.Tests 25/25, Restore.Tests `Managed`, `Retention` a `RemovalCrash` 3/3, RadimHub.Tests `--settings-integration` 15/15.

## R13-E Izolovaná kvalifikace (F06)

Nová interní třída `QualificationWorkspace` (RadimHub.Restore):

- `Create(rodič, chráněná umístění)` vytvoří nový adresář `rh-qualification-{guid}`. Musí ještě neexistovat. Dostane ACL jen pro vlastníka a SYSTEM, ověřený `EnsurePrivateRoot`. Pak vzniknou podadresáře `recovery`, `staging` a `targets`, se stejnou kontrolou.
- Workspace drží handle na kořen a jeho identitu (svazek + file index, finální cesta) po celou dobu života.
- Kořen se nesmí překrývat (předek, potomek ani shoda) s žádným chráněným umístěním, například živým kořenem HubPaths nebo managed profilem.
- `RequireRoot` vyžaduje přesnou shodu s podadresářem workspace.
- `RequireTarget` vyžaduje cestu striktně uvnitř `targets`. Nejhlubší existující předek musí mít finální cestu rovnou své cestě (`HoldDirectory` + `Identify`), takže na cestě není junction, symlink ani mount point. Cíl nesmí být reparse/offline.
- Před každou kontrolou se ověří, že kořen má stále tutéž identitu.
- `Dispose` maže jen vlastní workspace a jen po ověření identity. Postupuje odspodu a reparse body odstraňuje jako odkazy, nikdy do nich nevstupuje. Kořen se maže přes `DeleteOwned` podle identity.
- Úklid je best-effort: při zásahu jiného procesu (např. skeneru) může zůstat prázdný privátní adresář. Na správnost to nemá vliv.

`ManagedCoverage.Qualify(coordinator, preview, workspace)` (jediná varianta, původní bez workspace zrušena):

- Ještě před claimem a `ApplyV2` ověří:
  - že preview patří plánovači koordinátoru;
  - kořen obnovy koordinátoru a preview (`RequireRoot` na `recovery`);
  - staging preview (`RequireRoot` na `staging`);
  - každý cíl.
- Přípustné cíle jsou jen `DocumentRestoreTarget.FilePath` a `IDiskTransactionTarget.LivePath`. Jiný typ cíle se odmítne.
- Koordinátor nově zpřístupňuje `RecoveryRoot` a `Planner` jen ke čtení.
- Žádný příznak testu, řetězec ani název adresáře nic nedokazuje. Testy nepracují nad skutečným HubPaths.

Testy:

- Restore `QualificationIsolation`:
  - workspace uvnitř chráněného umístění i chráněné umístění jako předek se odmítnou;
  - cíl mimo workspace (živý soubor), cíl v kořeni workspace, cizí kořen obnovy a cizí staging se odmítnou bez zápisu, živý soubor zůstane;
  - junction pod `targets` se odmítne přímo workspace (preview ho odmítá nezávisle přes `LocalStoragePath`);
  - stejně se odmítne cesta s `..`, samotný `targets`, vnořený kořen a cizí plánovač;
  - nová coverage nic nepokrývá;
  - úklid odstraní workspace a cíl junction zůstane nedotčen.
- `Managed`, `Retention` a `RemovalCrash` kvalifikují přes workspace.
- Settings `ManagedFlow` kvalifikuje ve workspace vedle test HubPaths, s jeho kořenem a managed profilem jako chráněnými umístěními.
- Neověřeno: zrušení tokenem během kvalifikace. `Qualify` token nepřijímá a `ApplyV2` běží s výchozím tokenem, beze změny proti FIX-G.

Výsledky (Release, `artifacts/spb-v2-fix-r13/E/`): Restore.Tests `Managed`, `Retention`, `RemovalCrash` a `QualificationIsolation` 4/4, RadimHub.Tests `--settings-integration` 15/15.

## R13-F Souběh, diagnostika, F05 a V1 transient

### Busy (OBS-R13-02)

- `LockIndex` při obsazeném `automatic.lock` vyhodí `ManagedBusyException` (podtyp `IOException` se stejnou zprávou, takže stávající odmítnutí zůstávají).
- `RunManagedAsync` (i při recovery) a `CheckManagedAsync` (i při recovery odstranění a retenci) vrátí `LocalOutcome.Busy`, nově na konci výčtu.
- Poražený nemění evidenci, nespouští retenci ani mirror a vrací retenci `NotRequested`.
- Shell predikát úspěchu Busy nepovažuje za úspěch. Úloha je Failed se zprávou „Busy“, protože Shell nemá stav „přeskočeno“. Managed cesta v Shellu je dál jen interní.

### Diagnostika (OBS-R13-03/04)

`DescribeManaged(profil)` je jen pro čtení a nic neuklízí, neresetuje ani nepřeklasifikuje. Vrací:

- evidované bajty, rezervace nejasných capture a zbývající prostor do 32 GiB;
- počet a bajty publikačních sidecarů (`.radimhub-v2-*`) a důkazů odstranění;
- stagingy, na které neodkazuje `Capture` ani `Unresolved`;
- položky s externím `NeedsDecision`;
- otevřená rozhodnutí.

Zbývá:

- Externí `NeedsDecision` dál nemá rozhodovací API (OBS-R13-03).
- Sidecary se do rozpočtu nezapočítávají a neuklízejí. Jsou malé (≤ 4 KiB/záznam) a nyní viditelné (OBS-R13-04).
- GC je vědomě mimo rozsah.

### R13-F05 (beze změny kódu, 08A)

- `TransferManagedAsync` drží `automatic.lock` a RestoreGate writer po celou dobu kopie. Pro pevné lokální disky je to v pořádku.
- UNC odmítá `SupportedDestination` lexikálně. `DriveInfo` pro UNC navíc vyhazuje `ArgumentException`.
- Skutečné síťové I/O, timeouty a životní cyklus zámků během dlouhého přenosu ověří 08A. Tato etapa externí prostředí nepovoluje.

### SPB-V1-RENAME-TRANSIENT (jen nález, V1 beze změny)

Reprodukce (izolovaná, deterministická): `artifacts/spb-v2-fix-r13/F/v1-rename-repro` (net10.0, mimo repozitář). V adresáři `staging-op` je otevřený soubor (s `FileShare.ReadWrite` i s `FileShare.Delete`). `Directory.Move` pak vyhodí `System.IO.IOException` s HResult `0x80070005`. Po uvolnění handle přesun projde.

- Příčina selhání Calendar Transfer z FIX-G: `RestoreCoordinator.cs` volá `TransientFileSystem.Run(() => Directory.Move(staging, gate.Pending))`. `TransientFileSystem.IsTransient` ale považuje access denied za přechodný jen jako `UnauthorizedAccessException`. .NET hlásí odepření u přesunu adresáře jako `IOException` s E_ACCESSDENIED, takže krátké držení souboru skenerem není opakováno.
- Doporučení pro vlastníka V1, mimo tuto etapu: úzce rozšířit opakování jen pro `Directory.Move` vlastního stagingu o `IOException { HResult: 0x80070005 }`, s dosavadním omezeným počtem pokusů. Žádné plošné opakování pro všechna access denied.
- Jedno úspěšné opakování testu flaky test neodstraňuje. Stav: známé, reprodukované, neopravené.

Výsledky (Release, `artifacts/spb-v2-fix-r13/F/`):

- Backup.Tests `--managed` 5/5, včetně Busy a footprintu: vítěz Verified, poražený `RunManagedAsync` i `CheckManagedAsync` vrací Busy a evidence je bajtově shodná; cizí staging je hlášen a zachován.
- Plná Backup.Tests 25/25.
- RadimHub.Tests `--settings-integration` 15/15.
- Repro V1 transientu: výše.

## R13-G Závěr

### 1. Rozsah a commity

Všechny bloky jsou na `feature/backup-v2`, každý s pushem a ověřeným SHA na origin.

| Blok | Commit | Obsah |
| --- | --- | --- |
| A | 69f86f3 | inventura a reprodukce na 2ff18ea |
| B | 11c1691 | F01: obnova přerušené capture |
| C | 4379b0a | F02: chybějící objekt během odstranění |
| D | 5310933 | F03, F04, F07: rozpočty, zrušení, hodiny |
| E | 88cdfe5 | F06: izolovaná kvalifikace |
| F | 5052d03 | Busy, diagnostika, F05, V1 transient (finální kód) |
| G | tento commit | jen dokumentace |

Beze změny zůstaly:

- formát V2 a manifest, limity parseru a závislosti;
- verze a changelogy;
- veřejný V1 timer, nastavení, startup a UI;
- `main` a `artifacts/current`.

Nové funkce jsou interní. Evidence má jen volitelná pole, která se při `null` nezapisují.

### 2. Stav nálezů

| ID | Stav |
| --- | --- |
| R13-F01 | opraveno (B) |
| R13-F02 | opraveno (C) |
| R13-F03 | opraveno (D1) |
| R13-F04 | opraveno (D2) |
| R13-F05 | 08A, dokumentováno |
| R13-F06 | opraveno (E) |
| R13-F07 | opraveno (D3) |
| OBS-R13-02 | opraveno (Busy) |
| OBS-R13-03/04 | jen diagnostika `DescribeManaged` |
| OBS-R13-06 | beze změny, viz bod 4 |
| SPB-V1-RENAME-TRANSIENT | reprodukováno, neopraveno |

Stav „opraveno“ je vlastní ověření, ne nezávislé review.

### 3. Finální sady na 5052d03 (nově naměřeno)

Release build s `--artifacts-path artifacts/spb-v2-fix-r13/G-5052d03/build`, `--disable-build-servers` a `RestoreLockedMode`. Každá sada měla vlastní TEMP, TMP a `RADIMHUB_SETTINGS_INTEGRATION_TEST_ROOT`. Strom byl čistý (dirty=0). Souhrn `logs/summary.txt` má SHA-256 s prefixem 4621FD586C8D4E44.

| Sada | Výsledek | Doba |
| --- | --- | --- |
| Backup.Tests (plná) | 25/25 | 96 s |
| Restore.Tests (plná) | 50/50 | 325 s |
| Compat | 4/4 | 15 s |
| Calendar Transfer | 15/15 | 19 s |
| Settings Integration | 15/15 | 19 s |
| Settings Shell | 7/7 | 22 s |
| Synapse XML restore | 10/10 | 22 s |
| Synapse live validation | 5/5 | 14 s |
| Shell Release build | exit 0 | – |

Calendar Transfer tentokrát prošel napoprvé. SPB-V1-RENAME-TRANSIENT tím odstraněn není.

### 4. Harness R13 (kopie `artifacts/spb-v2-fix-r13/harness-G`, review klon nedotčen)

Úpravy kopie proti `harness-A` jsou všechny označené v kódu „R13-G“:

- Nález, který se stále reprodukuje, se počítá jako selhání.
- Přibyly kontroly nového chování F01, F02, F03 (count a plans), F04, F07 a OBS-02.
- Druhá kopie nad Count=1 v nastavení F02 dostává coverage, kvůli R13-D1.
- Kontrola F01 proběhne před rekonfigurací, která přepisuje progress plánu.
- Kapacitní log počítá s limitem capture.
- D05 kvalifikuje ve workspace a přidává případ živého koordinátoru, který musí být odmítnut.

První běh `main` měl 4 neúspěšné kontroly. Všechny byly očekávání harnessu, která neodpovídala opravenému chování (nastavení bez coverage, kontrola po rekonfiguraci). Kód se kvůli nim neměnil.

Výsledky:

- `main`: exit 0, 0 neúspěšných kontrol. F01 (reserved i write), F02, F03, F04 a F07 se nereprodukují. OBS-02 vrací Busy. Log `main.log` má prefix 5E26A8C918FB5C4C.
- `d05`: 0 neočekávaných (prefix E1B4521810662CB7). Kvalifikace ve workspace projde, živý koordinátor je odmítnut a živý soubor zůstane `old`.
- `d03`: 1 označený případ, `gap-before-first-member` (prefix 7A42ED259850761C). Soubor je odmítnut readerem (Structure) i směrováním (UnknownFormat), liší se jen kategorie. Jde o známé OBS-R13-06. Výsledek je identický na 2ff18ea (R13-A) a `git diff 2ff18ea 5052d03` nad readerem V2 a směrováním je prázdný. Nejde o regresi, ale D03 tím formálně není bez výhrad.

### 5. Omezení a zbývající rizika

- Plán blízko `Plan.Bytes` nemá přechodnou rezervu v bajtech.
- Úklid `QualificationWorkspace` je best-effort.
- Externí `NeedsDecision` nemá rozhodovací API. Sidecary se nepočítají do rozpočtu.
- Shell hlásí Busy jako Failed úlohy.
- `Qualify` nepřijímá token zrušení.
- Kill testy pokrývají body Reserved, StagingCreated, StagingRecorded, PublicationReady a PublicationRenamed s dvěma restarty. Nejsou pokryty: ukončení přesně uvnitř `CloseUnusedAsync` během recovery (existující testy FIX-C pokrývají closure samostatně) a hardlink nebo zamčený staging při recovery.
- SPB-V1-RENAME-TRANSIENT zůstává možnou příčinou občasného selhání Calendar Transfer.
- Vše je vlastní testování autora oprav.

### 6. Brány

- FIX-R13: GO pouze k nezávislému review.
- Veřejná aktivace V2: NO-GO.
- Etapa 07: NO-GO do nezávislého review FIX A–G a R13.
- 08A: F05, síť a zámky během přenosu.
- Žádný merge, vydání ani změna verze. Vydání se netýká žádné komponenty, protože jde o interní změny na pracovní větvi.

### 7. Navazující review a HOTFIX-Q04

Review SPB-V2-REVIEW-FIX-R13 (vlastní ověření autora, ne nezávislé review) našlo nálezy řady Q. P1 a P2 opravuje [HOTFIX-Q04](BACKUP_FORMAT_V2_HOTFIX_Q04.md), ostatní čekají na své brány. Stav v [ROADMAP](ROADMAP.md).

| Nález | Priorita | Týká se | Stav | Brána |
|---|---|---|---|---|
| SPB-Q04-F02 | P1 | R13-D3 a retence: po schválení vrácených hodin retence řadila podle PublishedUtc a mazala nové capture | opraveno v QH-B (pořadí rezervace), čeká na nezávislé review | nezávislé review HOTFIX-Q04 |
| SPB-Q04-F01 | P2 | R13-D1: po dosažení stropu při zápisu plný zápis každých 15 min | opraveno v QH-C (omezené čekání), čeká na nezávislé review | nezávislé review HOTFIX-Q04 |
| SPB-Q04-F03 | P3 | R13-B: ověřená izolovaná capture staré revize plánu nemá výstup | otevřeno | před rozhodovacím UI 07B |
| SPB-Q05-F01 | P3 | R13-E: zakázané cesty QualificationWorkspace dodává volající, porovnání je lexikální | otevřeno | před produkční kvalifikací |
| SPB-V1-RENAME-TRANSIENT | – | V1 RestoreCoordinator: odepřený přesun adresáře jako IOException se neopakuje | potvrzeno jen pro V1, neopraveno | před vydáním |
| OBS-R13-06 (D03) | – | gap-before-first-member: jiná kategorie odmítnutí | známá odchylka, nejde o čistý PASS | zůstává evidována |
| R13-F05 | – | síť a zámky během přenosu | otevřeno | 08A |
| OBS-Q02-01, OBS-Q03-01 až 03, OBS-Q05-01 a 02 | – | pozorování bez opravy | evidováno v reportu review | podle reportu |
## Stav předání

- R13-A hotovo: inventura, reprodukce na 2ff18ea a akceptační scénáře.
- R13-B hotovo: obnova přerušené capture, `.staged`, izolace `Unresolved` a rozhodovací API s testy ukončení procesu.
- Budget pro izolované rezervace se vynucuje až v R13-D.
- R13-C hotovo: chybějící objekt bez důkazu je izolované rozhodnutí. `Reconcile` a `Retain` pro removal.
- R13-D hotovo: sdílený budget a limit writeru, Count rollover s důkazem, klasifikace zrušení a anomálie hodin.
- R13-E hotovo: `QualificationWorkspace` a vázaná kvalifikace.
- R13-F hotovo: Busy, `DescribeManaged`, F05 dokumentace a reprodukce SPB-V1-RENAME-TRANSIENT (neopraveno).
- R13-G hotovo: finální sady na 5052d03 bez selhání, harness bez neúspěšných kontrol, D03 se známým OBS-R13-06, dokumentace a ROADMAP.
- Jiný počítač potřebuje pro navázání nové sestavení. `artifacts/` se nepřenáší a výsledky jsou zapsané výše.
- Další krok: nezávislé review FIX A–G a R13. Etapu 07 nezahajovat.
