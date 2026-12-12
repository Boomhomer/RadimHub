
# SPB-V2-07B-FIX • interní opravy

Schváleno společným zadáním 21A8BA254723D5B3B8ADC2EA04AB047FCE725D9DA081237392C5B7903B3BD1DE. Výchozí SHA 07A dee51f3c37943342b4cdcf4a9accc466ad73b0ed, ověřený [checkpoint RO](BACKUP_FORMAT_V2_07B_RO.md) a6cb646c860571afb2cfbd7ee74a4dd9e6fced90 se shodným originem a čistým stromem, main 9cb6c0d. Lokální G07 odpovídá hash v 07A. P-06 a CAL-R07/R09 beze změny. Pouze interní enginy, testy a dokumentace, bez aktivace UI, skutečných profilů, síťových cílů, migrace uživatele, vydání, verzí, merge, 08 a current. Brána po 7 blocích je cílené nezávislé review.

## BFX-1 • inventura a předpoklady

| ID a vlastník | Zjištěný kontrakt a požadovaná bezpečná větev | Sonda a brána |
|---|---|---|
| G07-F01 Backup | CaptureManagedAsync → rezervace → PublishV2Async → RecordAsync. RecoverCaptureAsync používá Occupied podle jména, DecideManagedAsync ztrácí bound. Před Save ověřit konkrétní závazek, plán i společný součet, jinak ponechat důkazy. | ReturnProbe, dva plány a hraniční součet před plánováním |
| G07-F02 a OBS02 Backup | RecordAsync vyžaduje now ≥ started. Při rozporu izolovat prokázanou publikaci i sequence, nepřepisovat čas. Zkontrolovat rozsah retry, hold a tolerance. | ClockProbe a nové procesy před recovery |
| Q04-F03, OBS01/03 Backup | DecideManagedAsync vyžaduje stejnou revizi. RecordAsync vždy přepisuje progress. Oddělit historické ověření, nejistotu chránit. Pouze BoundedArchive může doložit rozpočtový limit. | Q04-R3, LateProgress a dvě kategorie limitů před rozhodováním |
| Q05-F01 a G07-F03 Restore | QualificationWorkspace.Create(parent, forbidden) skutečně přijímá dobrovolný seznam, RequireTarget neověřuje link count. Dispose nesmí zasáhnout cizí metadata. Vyžadovat povinné kořeny, při nejistotě zbytek ponechat. | Q05-W1–6, Links a izolovaný roundtrip před kvalifikací |
| Adaptéry Restore + moduly | MemoryPath vyžaduje doložené umístění celého zápisu. Nedoložené nebo víceobjektové cíle nepřipojit. | Audit Pathfinder a Prism, samostatná brána před změnou povolení |
| Integrace | Zachovat V1, automatiku mimo veřejné cesty, neměnit formát archivu ani validaci již přijatých formátů. | BFX-7 a nezávislé review |

Vstup zapisujících cest drží PrivateBackupDirectory, LockIndex nad automatic.lock a engine.EnterLocalBackup. LoadIndex ověřuje migrační intent, commit, identitu a digest. Save pod revizí zapisuje nový soubor a nahrazuje předchozí stav. Číslování vzniká jedině v rezervaci. Vedlejší důkazy intent, complete a staging řeší publikaci mezi zápisy. VerifiedLease znovu váže soubor na důkaz. Retence navíc vyžaduje ochranu, coverage a ověření fyzického objektu, přenos má samostatný stav.

## Stav předání

### BFX-1 • reprodukováno před opravami

Výstup artifacts/spb-v2-07b-fix. V original jsou nezměněné zdroje a logy z artifacts/review-spb-v2-gate07, kontrolní součty v original.csv. V harness se liší pouze výběr scénářů a názvy projektů g1–g4. Zachovaná očekávání. SDK 10.0.405 Windows x64, TEMP/TMP i test root pod tmp. Příkazy v runs.txt, lokální definice v probe.ps1 (host nepovoluje přímé načtení ps1, příkazy spuštěny v relaci PowerShell). SHA-256 soupisu logů baseline.csv E68C2A3A64B2C9AB8BDE82FC256FCC8E1178E4CE4BD230951B1325AA687A6BEC.

Všech pět procesů exit 0 znamená úspěšnou reprodukci chyb. Původní stav není PASS.

- g1.log po návratu hodin třikrát Uncertain, revize 4, pending 1, jeden soubor, žádný záznam. Kontrola při 1 600 B pojme 1 338 B.
- g2.log po přemístění rezervace 1 B místo 669, druhá capture Verified, pozdní přijetí 1 338 B proti 1 050. Při zámku zůstalo 669 B. Links změnil ReadOnly vnějšího syntetického sentinelu na Normal při stejném obsahu.
- g3.log s připnutými syntetickými délkami druhého plánu 34 359 738 656 proti 34 359 738 368 B. Fyzicky pouze malé soubory.
- g4.log po 40 dnech záznam sekvence 1 vymazal čtyři novější chyby a potřebu rozhodnutí, posunul Verified na dobu kontroly.
- Q.log po změně revize dvakrát NeedsDecision a trvale držených 674 B. W1 a W2 přijaly chráněný adresář při prázdném seznamu a aliasu, sentinel zůstal obsahově stejný. W3–W6 ukázaly mimo jiné přijetí hardlinku. Další krok BFX-2.

### BFX-2 po 4bc4af5 • přenos závazku

- UnresolvedOperation doplňuje nepovinné Bound a Intent. Null se neserializuje, staré dokumenty zachovají kanonický digest, starý proces neznámé položky odmítne přes UnmappedMemberHandling.Disallow. Nový archivní formát nevzniká. Staré otevřené capture bez původního limitu nepovolí další capture ani přijetí, důvod unknown-reservation. Historické bajty se nepřepisují. Toto je záměrné zpřísnění, jejich případná náprava vyžaduje samostatný důkaz.
- PublishingIntent páruje intent s původním obsahem ready přejmenovaného na publishing včetně identity adresáře. V prvním izolovaném běhu reserve byla fáze mylně porovnána s názvem po přejmenování. Pozitivní kontrola 1 600 B proto nepovolila druhý archiv. Opraveno v reserve2. Při chybějícím či rozporném důkazu zůstává celý bound. Jde o logický závazek vlastní operace, ne fyzický součet cizích objektů.
- RecordAsync odečítá pouze vlastní závazek, checked CaptureLimit počítá všechny zbylé operace i piny a V1. Současně vyžaduje limit jednotlivého archivu, konkrétní identitu, oba receipty, obsah, jedinečnost a vazby scope, verzí a Sequence. Neprokazatelná situace drží závazek. Retain pouze potvrdí držení, opakování na aktuální revizi nic nezmění. Stale revize jsou nadále odmítnuté. Žádné rozhodnutí o retenci navíc.
- reserve2/g1–g3 zopakovaly originální scénáře. Zámek i chybějící jméno rezervují 669 B. Při 1 050 B druhá capture NeedsDecision, po vrácení originálu 669 B. Při 1 600 B obě Verified, 1 338 B. S piny druhého plánu 34 359 737 987 B pod limitem 34 359 738 368 B. ClockProbe a Links zůstávají v tomto bodě otevřené.
- Nové ManagedReservations a BudgetArithmetic testují i neplatný a chybějící intent, legacy 1 B, rozpočet krátký o bajt, hranici 32 GiB, přetečení, návrat původní identity a stálý digest. Původní b2-managed 6/7 odhalil očekávání, že po StagingCreated bez dokladu délky Retain uvolní místo. Test nyní vyžaduje úplnou rezervaci a žádnou změnu revize. Při doloženém intentu dál vyžaduje pozitivní pokračování. Druhý Retain kontroluje idempotenci místo výjimky v souladu se schválenou smlouvou.

Finální BFX-2 b2fix-managed.log 7/7, b2-retention.log 3/3 (Managed Retention RemovalCrash), b2-integration.log 15/15. Verze beze změny. Pokračuje BFX-3.

### BFX-3 · G07-F02 a OBS02

- Při návratu UTC za začátek, čas manifestu nebo čas kontroly před Save zůstane publikace držená jako clock-during-publication. Společná cesta pro capture, recovery a rozhodnutí zachová receipt, závazek a Sequence. Selže-li samotné uložení, platí dosavadní journal a opakované ověření. ClockProbe v clock/g1.log má pending prázdné a druhý plán Verified. Korekce vyžaduje samostatné rozhodnutí nad aktuální revizí.
- Nepovinné CapturedUtc se kontroluje proti manifestu při VerifiedLease, null chybí v kanonickém JSON jako v BFX-2. PublishedUtc je okamžik ověření, stáří určuje jen Sequence. Plánování používá UTC a rozdíly pro toleranci. Délka I/O se neodvozuje z UTC, pro místní timeout procesu slouží relativní časovač. Žádné sliby okamžitého přerušení I/O. Mimo UTC, u výchozí hodnoty a bez prostoru na maximální hold je výsledek clock-range. Mirror nepočítá neplatný retry.
- b3-managed 7/7 včetně order, hold, retry a cancel. Po doplnění kontroly před Save a obsluhy aktivní operace při krajním UTC prošla znovu skupina b3r-limits 1/1 přes nový filtr --managed-limits. ManagedClock zahrnuje posun o −365 dní, −1 tick s cancel, +365 dní, oba extrémy, neplatný offset, cizí plán, stale revizi, digest a kill po rename se dvěma novými procesy.

Settings Integration b3-integration 15/15. BFX-3 hotovo pro interní review, další BFX-4.

### BFX-4 · Q04-F03, OBS01 a OBS03

- Při Reconcile se PlanProgress nepřepisuje ani při starém neprovedení. Změnu revize lze přijmout jen s původním intentem, pořadím, shodným digestem režimu, komponent a verzí, plným ověřením BFX-2 a místem i v Count. Jinak historical-scope, historical-proof, historical-count, reservation-budget nebo konkrétní chyba důkazu. Držení zachová soubor a rezervaci. Při shodné revizi zůstává řazení a kvalifikace HOTFIX-Q04.
- Nový nepovinný HistoricalRevision se serializuje jen pro přijatou starší revizi. Pro ni nevzniká automatický přenos na dnešní adresu, právo k odstranění, náhradě ani k uvolnění Count. Destruktivní politika vyžaduje samostatné rozhodnutí. Verified u rozhodnutí potvrzuje konkrétní archiv, neposune plán. Žádné UI rozhodování.
- BoundedArchive.Exceeded nastaví pouze odmítnutý zápis. Jiný Limit vede na content-limit s běžným omezeným retry. b4-limits 1/1 zahrnuje skutečný strop, cílenou chybu adaptéru, následný úspěch a ManagedHistorical (změněná verze ve scope, chybějící intent, kvóta, Count, pozitivní revize, restart, ochrana a čtyři novější chyby).
- history/g4 po 40 dnech sequence 1 z 5, Failures 4, NeedsDecision true, Verified prázdné, ihned i zítra nula běhů. V lokální kopii g4 se poslední Single().Outcome změnilo na Count, protože očekáváme nulový počet. history/Q Q04-R3 po přijetí ověřuje stale revizi a odmítnutí Retain již uzavřené operace, neúspěšná větev zůstala. Q05 zde ještě reprodukováno. Originály zachovány.

b4-retention 3/3 včetně přerušení procesu. BFX-4 hotovo pro interní review, další BFX-5.

### BFX-5 · Q05-F01 a G07-F03

- Původní Create bez profilu odstraněno. Jediná interní továrna CreateSynthetic používá skutečný AutomaticBackups, GUID, jeho ověřený index a adresář managed pod datovým kořenem, RestoreGate a přímého rodiče dat. Nový workspace je výhradně náhodný sourozenec dat. Další zákazy jen rozšiřují sadu. ManagedCoverage ověřuje i seal kompletního zdroje proti tomuto profilu. Důvěryhodnou hranicí je testovací kompozice, žádná živá továrna. Neznámá dispozice se odmítá.
- Lokální NTFS, kontrola finálních cest a identit, držení kořenů i dětí, soukromé exclusive vytvoření, přesné recovery/staging. Existující soubor vyžaduje samostatný link i identitu založenou SeedTarget. Settings proto pro každý průchod vytvoří nový prostor. Nevydáváme nahrazený soubor za původní. Bez rekurze a nastavování atributů. Dispose používá jen evidované identity a DeleteOwned přes stejný handle. Zbytky včetně výstupů transakce jsou záměrně ponechány, signalizuje je Residue. Test dříve požadující smazání cizí junction nyní ověřuje zachování i vnějšího obsahu. Samostatně vyžaduje úplné odstranění vlastního jediného souboru.
- b5-isolation 0/1 odhalil, že atributový handle nebrání přejmenování. Nová kvalifikační větev žádá i čtení adresáře, původní HoldDirectory zachován. b5r-isolation 1/1 včetně pokusu o výměnu složky, obou směrů hardlinku, zamčeného a cizího souboru. Sentinel porovnává všechna pole BY_HANDLE_FILE_INFORMATION včetně časů, identity, dvou linků, atributů, dále vlastníka, skupinu, DACL a obsah. b5-retention 3/3 před zesílením handle, b5-integration 15/15. Finální regrese zopakuje obojí.
- Kopie Q a g2 dostaly syntetický profil, gate a kanonickou cestu rodiče. W3 vyžaduje zbytek, Links odmítnutí a zachovaný ReadOnly. První workspace měl chybně zvolený privátní gate a smíšené oddělovače v argumentu. Po opravě fixture workspace2/Q W1–W6 findings=0 broken=0 včetně junction a file symlinku, workspace2/g2 Links před i po ReadOnly a sentinel, oba odkazy zůstaly. Nedoložena fyzická zkouška mountu, offline a 8.3, závody nepřátelského procesu se stejnými právy ani produkční kvalifikace. Důkaz coverage je stále jen v relaci.

BFX-5 dokončeno pro interní review. Následuje audit BFX-6.

### BFX-6 · audit doménových kontraktů

HubComponents registruje RozcestnikTransfer.Backup a Restore a ImageConverterTransfer.Backup a všechny tři Restore cíle. ShellComposition zajišťuje zmrazení Pathfinderu, Prismu a přípravu editorů. MemoryPath a CheckRollbackSpace v RestoreCoordinator.V2 potřebují skutečné umístění i po pádu. StorageIdentity obou problematických cílů je hash, jeho použití jako cesty by bylo chybné.

**Pathfinder – doloženo a opraveno interně pro existující syntetický dokument.** Payload 1 je projekce schématu 4 (skupiny, odkazy, řazení a pohledy). Odkazované programy a soubory se nezapisují. RozcestnikLocation dodává stejný links.json i mutex vnitřnímu Document a cestě LivePath. Testovací Pathfinder implementuje IReadOnlyPreviewCapacity podle DocumentRestoreTarget (existující délka, ochrana, dvojnásobek kandidáta), kontroluje identitu a revizi, drží RozcestnikLease při koordinaci a deleguje plán, preflight, kopii, zápis i návrat na opravdový RozcestnikRestoreTarget. Žádný nový žurnál. Konstrukce jen uvnitř testovacího hostu přes --backup-v2-lab pathfinder. Pevný whitelist výstupů laboratoře navíc připouští vlastní spb-v2-07b-fix. Rozsah UI, produkční registrace ani V1 se nezměnily. Skutečné AppPaths, chybějící cílový dokument a životní cyklus živého editoru vyžadují zvláštní schválení a ověření vlastníkem Pathfinderu a Restore.

**Prism – audit dokončen, blokace zachována.** V1 payload se převádí po jednotlivých profilech a draftu, v2 nesmí obsahovat assets, v3 přidává knihovnu. Workspace a profiles jsou dokumenty. ImageConverterAssetsTarget v PrismAssetTransfer pracuje s manifestem i více blob soubory podle SHA. Oprava poškozeného blobu může proběhnout i bez změny revize manifestu. Preflight započítává obsah, ale očekávaná revize a recovery copy chrání jen manifest a rollback může ponechat nová data jako sirotky. Neexistuje odpovídající kvalifikovaný diskový kontrakt pro celou tuto množinu a návazné odkazy profilů. Prism a Restore musí navrhnout transakční kolekci, ochranu obsahu, opakované ověřování závislostí a restart. Bez odstranění dat z výběru a bez nové omise.

b6-v1path 14/14, b6-v1prism 6/6, b6-asset IC-D7 P2-01 3/3 včetně závislého profilu, poškození a zamčeného cíle. b6-compat 4 PASS včetně pěti adaptérů a historie verzí. V prvních iteracích test držel předchozí staging a očekával CanApply u LegacyProjection. Opraveno uvolněním draftu a testováním PreviewOnly, úplnosti, kapacity a konfliktů přes V2. b6s doložil blokaci restartu přes původní registraci. Negativní větev zůstává.

b6t-path PASS. Merge a Replace zahrnují potvrzení, stale hash, změnu identity při stejném obsahu, revizi, zámek, cizí kořen, commit i rollback. Samostatný proces skončil po Apply s exit 73. Původní resolver zůstal Blocked, s mostem se obnovil původní SHA a další recovery byl Clean. BFX-6 dokončeno v tomto rozsahu. Dále závěrečná regrese BFX-7.

### BFX-7 · závěrečná integrace (Claude Code po převzetí od Codexu)

Převzato na 3c5fe0c67705343c929485ec75d14b20be028a81: čistý strom, origin shodný, žádná další práce po BFX-6. Bloky RO-1 až RO-6 a BFX-1 až BFX-6 se neopakovaly. **Vlastní testy agenta, ne nezávislé review.** Testovaný kód je 3c5fe0c, commit BFX-7 mění jen `docs/`.

**Audit volání (statický, git diff a grep).** `git diff dee51f3 3c5fe0c -- src` mění jen RadimHub.Backup a RadimHub.Restore. Shell, moduly, ShellComposition, startup, plánovač, veřejné Settings a V1 jsou od 07A i RO beze změny. V produkčním kódu nemají volající `QualificationWorkspace.CreateSynthetic`, `ManagedCoverage.Qualify` ani statický `ShellBackupScheduler.CheckManagedAsync`. Nová produkční volání rozhodnutí, retence, kvalifikace ani managed zápisu nevznikla. UI testovacího hostu se od RO-5 změnilo jen whitelistem výstupu laboratoře a testy Pathfinderu.

**Rozsah a důvod.** BFX mění interní smlouvy Backup a Restore (evidence, publikace, uzávěra, `LocalBackupFile`, `BoundedArchive`, kvalifikace). Proto proběhly plné sady Backup a Restore, Compat s pěti adaptéry, všichni konzumenti V2 v nastavení, doménové V1 regrese Pathfinderu a Prismu a laboratoř 07A/RO. Vizuální kontrola nebyla povinná, protože UI se nezměnilo. Pro kontrolu prezentace po změně enginu byl prohlédnut snímek `visual/budget-Light-100` z nového běhu. Velké benchmarky, NAS, napájení a síť patří 08A.

**Výsledky (nově naměřeno, Release, SDK 10.0.405, Windows x64, čistý strom).** Skripty `artifacts/spb-v2-07b-fix/final/run-final.ps1` (kopie skriptu R13/HOTFIX rozšířená o lab a harnessy) a `run-final2.ps1`. Každý běh měl vlastní TEMP, TMP a test root. Použity `--artifacts-path`, `--disable-build-servers` a `RestoreLockedMode`. Souhrny `summary.txt` 5B50190C674D92B2 a `summary2.txt` 804FC044974B406F.

| Sada | Výsledek |
|---|---|
| Build Backup, Restore, Compat, Kalendář a RadimHub.Tests, Shell Release | exit 0 |
| Backup.Tests (plná) | 27/27 |
| Restore.Tests (plná) | 50/50 |
| Compat (pět adaptérů, V1, V2, Prism 1–3, Kalendář 1–2, CAL-R07) | 4/4 PASS |
| Calendar Transfer | 15/15 |
| Settings Integration | 15/15 |
| Settings Shell | 7/7 |
| Synapse XML restore | 10/10 |
| Synapse live validation | 5/5 |
| V1 Pathfinder `--settings-rozcestnik --only SPB-07B` | 14/14 |
| V1 Prism `--settings-imageconverter --only "SPB-07C.3 transfer:"` | 6/6 |
| Prism assets `--prism-icd --only "IC-D7 P2-01"` | 3/3 |
| Laboratoř: boundary, manual, draft, preview, apply, read, recovery, space, diagnostics, matrix, visual, pathfinder | 12× exit 0 |

První běh laboratoře skončil `Neznámé umístění laboratoře`, protože `LabProfile.Output` připouští jen sestavení v `artifacts/spb-v2-07b-fix/build`. Test host byl přestavěn tam a laboratoř zopakována. Kód se kvůli tomu neměnil.

**Reprodukční harnessy.** Originály v `original/` a kopie BFX v `harness/` jsou nedotčené. Kvůli záměrnému odstranění `QualificationWorkspace.Create` v BFX-5 se g3, g4 a R13 proti finálnímu kódu nepřeložily. Proto vznikly kopie v `final/harness` s nejmenšími odchylkami:

- **g3 a g4:** jen tělo nespouštěné funkce `Links` nahrazeno verzí z g2 ověřenou v BFX-5. Vybrané scénáře se nemění.
- **Q:** znovu všechny sekce místo výběru Q04-R3 a Q05-W z BFX-5, aby proběhly i Q04-R1/R2, Q03-K/H a Q08.
- **R13 D05:** případy c7/c8 (`ManagedCoverage` přes odstraněné `Create`) jsou vypsány jako NOT RUN. Stejnou smlouvu pokrývá Restore „R13-E qualification…“ a QualificationIsolation v plné sadě.

| Harness | Výsledek | Shoda s předchozím checkpointem |
|---|---|---|
| g1 (ReturnProbe 1600 B, ClockProbe) | exit 0. Celkem 1 338 B ≤ 1 600 B, druhý plán Verified, pending prázdné, po korekci hodin NeedsDecision | shodné s `clock/g1.log` (bez ID a časů) |
| g2 (ReturnProbe 1050 B, Links) | exit 0. Druhá capture NeedsDecision, 669 B. Hardlink odmítnut, ReadOnly vnějšího sentinelu zachován | shodné s `workspace2/g2.log` |
| g3 (32 GiB, syntetické délky) | exit 0. 34 359 737 987 B ≤ 34 359 738 368 B | odpovídá BFX-2 |
| g4 (LateProgress) | exit 0. Sequence 1 z 5, Failures 4, NeedsDecision true, Verified prázdné, dnes i zítra 0 běhů | odpovídá BFX-4 |
| Q (výběr BFX) | `findings=0 broken=0` | shodné s `workspace2/Q.log` |
| Q (všechny sekce) | **exit 1, `findings=0 broken=2`**. Q04-F01, F02, F03 a Q05-W1 až W6 jsou EXPECTED nebo CONTROL. Q03-K čtyřikrát EXPECTED. **Q03-H hardlink/reconcile a locked/reconcile BROKEN**, viz BFX7-F01. Q08 V1 rename OBS | Na 18bd9e0 (HOTFIX-Q04) tytéž kontroly prošly |
| R13 main | exit 0, `controls failed: 0`. F01 až F04 a F07 se nereprodukují | – |
| R13 d05 | 0 neočekávaných. c7/c8 NOT RUN, viz výše | – |
| R13 d03 | exit 1, **není čistý PASS**. Jediný označený případ `gap-before-first-member` (Structure / UnknownFormat), tedy známé OBS-R13-06. Reader V2 ani směrování se v BFX nezměnily | – |

**BFX7-F01 (nový, P2, Backup, otevřený).** Od BFX-2 (2f802d0) `DecideManagedAsync(Reconcile)` uzavře izolovanou capture jen při `Unused` bez intentu. Jinak vrací NeedsDecision, a to i při `NotPerformed`. `RecoverCaptureAsync` přitom stejný důkaz (`RecoverUnpublishedAsync`: žádný intent, ready, publishing, complete, decision ani finální jméno a staging odpovídající vlastnímu staged záznamu) dál přijímá a operaci uzavírá.

- **Následek:** capture izolovaná kvůli překážce (hardlink nebo zamčený staging) po odstranění překážky při Reconcile smaže vlastní staging, ale otevřená operace a její rezervace celého bound zůstanou. Podle kódu (staticky) vrátí každý další Reconcile znovu `NotPerformed` → NeedsDecision. Retain jen potvrdí držení. Rezervace se tak nikdy neuvolní, opakované případy postupně vyčerpají rozpočet plánu i profilu a strop 64 otevřených operací (OBS-Q03-03).
- **Riziko:** data se neztrácejí, cizí objekty se nemažou. Jde o životnost a nekonzistenci mezi dvěma cestami se stejným důkazem.
- **Proč není opraveno:** zda je `NotPerformed` bez intentu dostatečný důkaz i pro rozhodnutí, je rozhodnutí o pracovní politice BFX-2 („nepřítomnost jména nic nedokazuje“). BFX-7 ji nemění. Očekávání harnessu se nemění a kontrola zůstává BROKEN.
- **Brána:** rozhodnutí uživatele nebo cíleného review před jakýmkoli zpřístupněním Reconcile/Retain (rozhodovací UI 07B) a před managed plánováním.

**Mapa ID po BFX** (stav je vlastní ověření, ne nezávislé review):

| ID | Před | Po (commit) | Důkaz BFX-7 | Zbytkové riziko | Vlastník | Brána |
|---|---|---|---|---|---|---|
| G07-F01 P2 | rezervace 1 B, přijetí 1 338 B nad 1 050 B, 32 GiB překročeno | opraveno interně (2f802d0) | g1, g2, g3, ManagedReservations | historické otevřené capture bez bound blokují (`unknown-reservation`), záměrné zpřísnění; BFX7-F01 | Backup | nezávislé review, pak 07B |
| G07-F02 P2 | profil Uncertain přes restarty | opraveno interně (7eda2c1) | g1 ClockProbe, ManagedClock | korekce vyžaduje explicitní rozhodnutí | Backup | review, 07B scheduler |
| G07-OBS02 | přetečení DateTimeOffset | opraveno (7eda2c1) | ManagedClock (MinValue, MaxValue) | – | Backup | review |
| Q04-F03 P3 | stale revize bez výstupu | opraveno interně (5cb72ca), `HistoricalRevision` | Q04-R3, ManagedHistorical | bez destruktivní politiky pro historické položky | Backup + Shell | rozhodovací UI 07B |
| G07-OBS01 | pozdní záznam přepsal progress | opraveno (5cb72ca) | g4 | – | Backup | review |
| G07-OBS03 | každý Limit = budget | opraveno (5cb72ca), `content-limit` | b4-limits, Backup 27/27 | D03 beze změny | Backup | review |
| Q05-F01 P3 | dobrovolný seznam, lexikální porovnání | opraveno interně (46f0e15), jen syntetická továrna | Q05-W1–W6, QualificationIsolation | mount, offline, 8.3 a nepřátelský proces neověřeny; coverage jen v relaci | Restore | před produkční kvalifikací |
| G07-F03 P2 | Dispose změnil ReadOnly vnějšího souboru | opraveno (46f0e15) | g2 Links, Q05-W5 | best-effort zbytek (`Residue`) | Restore | review |
| Pathfinder MemoryPath | blokováno | most doložen jen v testovacím hostu (3c5fe0c), produkce blokována | lab-pathfinder, V1 14/14 | AppPaths, chybějící dokument a živý editor neověřeny | Restore + Pathfinder | samostatný souhlas po review |
| Prism assets | blokováno | audit dokončen, **blokace zachována** | V1 6/6, IC-D7 3/3, Compat | chybí transakční kolekce | Restore + Prism | samostatný návrh |
| BFX7-F01 P2 | Q03-H 2× BROKEN, trvalá rezervace | opraveno se souhlasem uživatele (autorské ověření, viz níže) | ReconcileNotPerformed, plný Q bez selhání | legacy otevřené capture bez bound se dál neuzavírají (`unknown-reservation`) | Backup | cílené review jako autorská změna |
| RV-BFX-01 P2 | po změně revize nebo scope trvale historical-proof a celé místo plánu držené | opraveno se souhlasem uživatele (autorské ověření, viz níže) | LateDecisions revision, scope, interrupted | – | Backup | cílené review jako autorská změna |
| RV-BFX-02 P3 | krok hodin zpět před manifestem, záznam nikdy | opraveno se souhlasem uživatele (autorské ověření, viz níže) | LateDecisions −1 s, −1 tick, −365 dní | položka nese čas manifestu dřívější než začátek rezervace | Backup | cílené review jako autorská změna |
| RUBY-BFX-01 P2 | pozdní Reconcile při stejné revizi překročil Count (Count=1, 2 položky) | opraveno se souhlasem uživatele (autorské ověření, viz níže) | LateCount pin, count | bez místa zůstává operace otevřená, dokud uživatel místo výslovně neuvolní | Backup | cílené review jako autorská změna |
| R13-F05, V1 rename, OBS-R13-06/D03, externí NeedsDecision, trvalá coverage, sidecary, P-01–P-07, GAP | otevřeno | beze změny | Q08 OBS, d03 | dle ROADMAP | dle ROADMAP | 08A / před vydáním / 07B |

**Rozhodnutí pro 07B.** Interní opravy: **GO pouze k cílenému nezávislému review BFX**, s otevřeným BFX7-F01 k rozhodnutí. Napojení rozhodovacího UI, managed automatiky, kvalifikace a rozšířené obnovy Pathfinderu: NO-GO do review a samostatného souhlasu. Produkční obnova Prismu a Pathfinderu: blokována. Veřejná V2, 08A/08B, merge, vydání, verze a `artifacts/current`: NO-GO. Verze žádné komponenty se nemění, jde o interní práci na pracovní větvi.

### Stav předání po BFX-7

- Hotovo: RO-1 až RO-6, BFX-1 až BFX-7.
- Otevřené: nálezy v mapě výše. BFX7-F01 byl později opraven, viz následující sekce.
- Projekt se sestaví (Release, locked restore). Jiný počítač potřebuje nové sestavení, protože `artifacts/` se nepřenáší.
- Logy, snímky a harnessy zůstávají v `artifacts/spb-v2-07b-fix`. Smazány jsou jen regenerovatelné buildy a pracovní adresáře `final/`.
- Další krok: cílené nezávislé review oprav BFX agentem, který je neimplementoval, a rozhodnutí o BFX7-F01. Další etapa se nezahajuje.

### BFX7-F01 · oprava se souhlasem uživatele (autorská změna Claude Code)

Uživatel schválil cílenou opravu: Reconcile smí uzavřít izolovanou operaci se stavem NotPerformed, pokud existující mechanismus prokáže, že publikace neproběhla a neexistuje rozporný důkaz. Tuto změnu navrhl, implementoval a testoval Claude Code. **Jde o autorské ověření, ne o nezávislé review.**

**Kontrakt** (`DecideManagedAsync`, jedna nová větev, jinak beze změny):

- **Kdy se operace uzavře:** jen když jsou splněny všechny podmínky:
  - `RecoverUnpublishedAsync` vrátí `NotPerformed` (pod zámkem operace: žádný intent, ready, publishing, complete ani decision záznam, nic na finálním jménu, staging chybí nebo byl odstraněn podle vlastní staged identity);
  - evidence operace nemá zaznamenaný intent (`open.Intent == null`);
  - předchozí kontroly prošly: revize indexu, existence operace, známý bound a shoda intentu.
- **Co se změní:** v jednom uložení se odstraní jen tato otevřená operace, tím se uvolní právě její rezervace. Výsledek je `Failed` s důvodem `not-performed`.
- **Co se nezmění:**
  - `PlanProgress` (Verified, Attempt, Retry, Failures, NeedsDecision, Hold), kadence ani novější capture;
  - `LastSequence` a číslo operace zůstává spotřebované;
  - položky, piny ani cizí objekty.
- **Historická revize a scope** se pro uzavření neposuzují, protože se týkají jen přijetí záznamu. Proto větev stojí před nimi. Neprovedená operace staré revize už se tak nezasekne na `historical-proof` nebo `historical-scope`.
- **Při nejistotě zůstane operace, rezervace i soubory beze změny.** Nejistotou se rozumí: překážka, cizí objekt pod jménem stagingu, staging bez staged záznamu, objekt na finálním jménu, intent, `Unused` nebo chyba čtení.
- **Idempotence a zotavení:**
  - Přerušení po odstranění stagingu a před uložením zanechá stav bez stagingu. Další Reconcile se rozhodne stejně.
  - Opakované rozhodnutí se zastaralou i aktuální revizí je odmítnuto a nic nezmění, protože operace už neexistuje.
- **Beze změny zůstávají:** `RecoverCaptureAsync`, `Unused` s intentem, `unknown-reservation` pro staré operace bez bound (záměrné zpřísnění BFX-2) i formát evidence.

**Testy** (Release, výstupy `artifacts/spb-v2-07b-fix/bfx7f01`):

- **Nový `Managed Reconcile closes an isolated capture proven not performed (BFX7-F01)`** (`ManagedNotPerformed.cs`). Skutečné ukončení vlastního potomka v bodě StagingRecorded, pak izolace při obnově.
  - Uzavření: `locked` (zamčený staging, Retain, plán revize 2, novější capture s číslem 2), `hardlink` (rekonfigurace, operace historická) a `interrupted` (staging již odstraněn).
  - V každém z nich: s překážkou Reconcile nic nezmění (index bajtově shodný). Po odstranění překážky `Failed/not-performed`, žádná otevřená operace, staging pryč, revize +1, progress, položky a `LastSequence` beze změny. Opakování (staré i aktuální revize, Retain) je odmítnuto beze změny. Další capture dostane číslo `LastSequence + 1`.
  - Zachování: `unstaged` (StagingCreated), `swapped` (cizí obsah pod jménem stagingu) a `final-name` (objekt na finálním jménu). Dvakrát NeedsDecision, index i všechny soubory bajtově shodné.
- **Negativní kontrola:** s dočasně vypnutou větví nový test selže na kontrole uzavření (`managed-negative-control.log`, 7/8). Oprava byla vrácena a diff ověřen.
- **Backup `--managed`:** 8/8 (`managed.log` 474A869348DFE799).
- **Restore `--only Managed Retention RemovalCrash QualificationIsolation`:** 4/4.
- **Settings Integration:** 15/15.
- **R13 main:** `controls failed: 0`.
- **Plný harness Q:**
  - S očekáváním R13-B (`Failures == 1`) nyní Q03-H hlásí `Failed, failures=0, staging left=False`, tedy stále 2 BROKEN (`harness-Q-before-expectation.log` 75E2DF39B0383B7F).
  - Tento počet odporuje schválené podmínce nepřepisovat progress. Proto kopie `bfx7f01/harness/Q` (Q.cs 1783AA27DFB31F6B) mění jen tuto podmínku na „Failures beze změny“ a přidává kontrolu odmítnutí opakování. Originál a kopie BFX-7 jsou nedotčené.
  - Výsledek: `findings=0 broken=0` (87C5F8952588A017). Q03-H hardlink a locked reconcile CONTROL, swapped CONTROL (cizí objekt zachován). Q03-K čtyřikrát EXPECTED. Q04-F01/F02/F03, Q05-W1 až W6 a Q08 beze změny.
- **Rozsah:** jen nová větev ve sdílené metodě. Plné sady se po této změně neopakovaly. Platí výsledky BFX-7 na 3c5fe0c pro ostatní cesty a cílené testy výše pro dotčenou cestu.

**Zbytkové riziko:**

- Izolovaná operace bez bound (z doby před BFX-2) zůstává zablokovaná i při doložené neprovedenosti.
- Externí smazání stagingu během izolace vede k `NotPerformed`, a tedy k uvolnění. To je bezpečné, protože bez intentu nemohla publikace proběhnout.

### RV-BFX-01 a RV-BFX-02 · opravy nálezů review (autorská změna Claude Code)

Cílené nezávislé review BFX-2 až BFX-6 (Claude Code, mimo repozitář v `artifacts/review-spb-v2-bfx`) našlo dvě vady životnosti. Uživatel schválil jejich cílenou opravu. Opravy navrhl, implementoval a testoval Claude Code. **Jde o autorské ověření, ne o nezávislé review.**

**RV-BFX-01 (P2, regrese BFX-4).**

- **Vada:** operace izolovaná po pádu v PublicationReady má záznam `ready`, ale ne `publishing`. Nemá proto čitelný intent a drží celý bound, tedy veškeré místo plánu. Po změně revize nebo scope ji Reconcile skutečně uzavřel (`closing`, `closed`, staging odstraněn), ale vrátil `historical-proof` nebo `historical-scope`. Operace i rezervace zůstaly trvale a plán po Retain hlásil `budget`. Před BFX-4 se tato větev uzavírala bez ohledu na revizi.
- **Oprava:** existující větev `Unused` bez intentu (`open.Intent == null`) se přesunula vedle větve BFX7-F01, tedy před historické kontroly. Podmínky, výsledek (`Failed` bez důvodu) ani uložení se nemění.
- **Proč je to bezpečné:** `Unused` je uzavření FIX-C z vlastního ready záznamu operace pod jejím zámkem: `closing` a `closed`, nic na finálním jménu, žádný `publishing` ani `complete` a staging odstraněný podle identity z intentu. Historická revize a scope se týkají jen přijetí záznamu.
- **Co se nemění:** `Unused` s intentem, `Verified` u historické operace (kontroly BFX-4 platí dál) a `unknown-reservation`.

**RV-BFX-02 (P3).**

- **Vada:** když se hodiny posunuly zpět po rezervaci a před zápisem manifestu (stačí jeden tick), `archive.CreatedUtc < started` a publikace se izolovala jako `clock-during-publication`. Čas v archivu i začátek jsou neměnné, takže ani pozdější Reconcile po návratu hodin ji nikdy nemohl zaznamenat. Publikovaný ověřený archiv zůstal mimo evidenci a jeho rezervace trvale.
- **Oprava (nejmenší změna):** podmínku `CreatedUtc ≥ started` v RecordAsync vyžaduje dál capture i obnova po restartu (`RecoverCaptureAsync`). Vynechá ji jen výslovný Reconcile izolované operace (`pending != null`).
- **Co dál platí:** `ClockRange(now)`, `now ≥ started`, `now ≥ CreatedUtc`, kontrola před Save, všechny důkazy BFX-2, vazba na intent operace a VerifiedLease (`CapturedUtc == CreatedUtc` manifestu).
- **Čas a pořadí:** položka nese čas manifestu, nic se nepřepisuje. Stáří a retenci určuje jen `Sequence` (HOTFIX-Q04). Evidence nikde nevyžaduje `CapturedUtc ≥` začátek rezervace.
- **Architektonické rozhodnutí:** nebylo potřeba. Jde o „samostatné rozhodnutí nad aktuální revizí“, které BFX-3 pro korekci výslovně předpokládá.

**Testy** (Release, výstupy `artifacts/spb-v2-07b-fix/rvbfx`):

- **Nový `Managed Reconcile settles late unused and clock-held captures (RV-BFX-01/02)`** (`ManagedLateDecisions.cs`):
  - **RV-BFX-01** `revision`, `scope` a `interrupted`:
    - Postup: skutečné ukončení vlastního potomka v PublicationReady, izolace se zamčeným stagingem, změna revize nebo scope, Retain. Po Retain plán hlásí `budget`.
    - `interrupted`: uzavření souborů proběhlo už dříve, uložení ne.
    - Po Reconcile: `Failed`, žádná otevřená operace ani staging, revize +1, progress, položky a `LastSequence` beze změny. Opakování je odmítnuto a index se nezmění. Další capture dostane `Verified` s číslem 2.
  - **RV-BFX-02**, posuny −1 s, −1 tick a −365 dní:
    - Capture je držena. Reconcile, dokud hodiny zaostávají, nic nezmění (index bajtově shodný).
    - Po návratu hodin Reconcile zaznamená položku `Sequence 1` s `CapturedUtc` z manifestu (před začátkem) a `PublishedUtc` = okamžik rozhodnutí. Progress a soubor zůstanou beze změny, opakování je odmítnuto.
- **Reprodukce před opravou:** stejné scénáře na nezměněném produkčním kódu (`repro-before-fix.log`). Všech šest selže přesně na kontrole uzavření nebo záznamu, všechny předchozí kroky včetně `budget` projdou.
- **Po opravě:** `targeted-after-fix.log` 6/6.
- **Backup `--managed`:** 9/9 (`backup-managed.log` F4D86700A0BFC9E8), včetně BFX7-F01, ManagedClock a ManagedHistorical beze změny očekávání.
- **Restore `--only Managed Retention RemovalCrash QualificationIsolation`:** 4/4 (98D26604CDF2AD4A).
- **Settings Integration:** 15/15 (64AC2619CA40194A).
- **Plný harness Q** (kopie `bfx7f01/harness/Q`, beze změny proti BFX7-F01): `findings=0 broken=0` (05610C2932D48BAC).
- **R13 main:** `controls failed: 0` (240897F92CCBB18D).
- **Rozsah:** dvě větve ve sdílených metodách `DecideManagedAsync` a `RecordAsync`. Jejich konzumenti jsou jen managed testy, harnessy a testovací laboratoř, produkční volající neexistuje (audit BFX-7). Plné sady se neopakovaly, pro ostatní cesty platí výsledky BFX-7 na 3c5fe0c.

**Zbytkové riziko:** položka z RV-BFX-02 může nést `CapturedUtc` libovolně dřívější než začátek rezervace (do rozsahu `ClockRange`). Případné budoucí UI musí čas zobrazovat jako čas manifestu, ne jako pořadí. Nezávislé review autorských oprav BFX7-F01, RV-BFX-01 a RV-BFX-02 zůstává otevřené.

### Stav předání po RV-BFX

- Hotovo: BFX-1 až BFX-7, BFX7-F01, cílené nezávislé review BFX-2 až BFX-6 a opravy RV-BFX-01 a RV-BFX-02.
- Otevřené: nezávislé review tří autorských oprav a ostatní nálezy v mapě. Brány 07B, 08, veřejné aktivace, merge a vydání se nemění. Verze žádné komponenty se nemění.
- Projekt se sestaví (Release, locked restore). Jiný počítač potřebuje nové sestavení.
- Další krok: nezávislé review oprav BFX7-F01, RV-BFX-01 a RV-BFX-02 agentem, který je neimplementoval. Další etapa se nezahajuje.

### RUBY-BFX-01 · Count při pozdním přijetí (autorská změna Claude Code)

Cílené statické review Ruby nad 6fb054a: BFX7-F01 a RV-BFX-01 GO, RV-BFX-02 CONDITIONAL GO, nový nález RUBY-BFX-01 (P2). Uživatel schválil cílenou opravu. Opravu navrhl, implementoval a testoval Claude Code. **Jde o autorské ověření, ne o nezávislé review.**

**Vada.** `DecideManagedAsync` kontroloval `CountAllows` jen u historické revize. Capture otevřené operace do Count nezapočítává, takže po Retain mohla další capture stejné revize Count zaplnit a pozdní Reconcile izolované publikace pak Count překročil bez coverage. Vada existovala od BFX-4 (například izolace zamčeným finálním souborem nebo krok hodin po publikaci). RV-BFX-02 ji jen rozšířil o další přijímanou situaci.

**Reprodukce** na nezměněném kódu (`artifacts/spb-v2-07b-fix/ruby`):

- Postup: Count=1, rozpočet 1 GiB, první publikace izolovaná krokem hodin o den zpět po publikaci, Retain, korekce hodin, druhá capture `Verified` se Sequence 2, Reconcile první operace.
- `repro-diag-before-fix.log`: `late=Verified lateSeq=1`, `Count=1 items=2`.
- `repro-before-fix.log`: nový test selže v obou variantách na očekávání `count-limit`.

**Oprava.** Jedna podmínka: kontrola Count před přijetím platí pro historickou revizi (jako dosud, důvod `historical-count`) i pro výsledek `Verified` při aktuální revizi (důvod `count-limit`, stejný jako u capture).

- Reconcile nemá coverage, takže nic nenahrazuje ani nemaže.
- Bez místa vrací NeedsDecision bez uložení: archiv, důkazy, otevřená operace i rezervace zůstanou.
- Uzavření `NotPerformed` a `Unused` bez intentu stojí před touto kontrolou a nemění se.
- Místo uvolní jen výslovná akce: připnutí položky (připnuté se do Count nepočítají), nová revize s vyšším Count nebo odstranění retencí. Pak stejné rozhodnutí operaci přijme.

**Testy:**

- **Nový `Managed Reconcile accepts an isolated publication only within Count (RUBY-BFX-01)`** (`ManagedLateCount.cs`), varianty `pin` a `count`:
  - Negativní: dvakrát `NeedsDecision/count-limit`, index i všechny soubory bajtově shodné, jedna položka, operace i rezervace beze změny.
  - Pozitivní: po připnutí novější položky přijetí při stejné revizi. Po nové revizi s Count=2 přijetí jako `HistoricalRevision 1`. V obou případech `Sequence 1`, dvě položky, `LastSequence 2` a progress beze změny. Opakování je odmítnuto.
- **Po opravě:** `targeted-after-fix.log` 2/2, diagnostika `late=NeedsDecision/count-limit items=1 open=1`.
- **Změna očekávání existujícího testu (výslovná změna kontraktu):** HOTFIX-Q04 `ManagedOrder.LateReconcile` při Count=1 očekával přijetí pozdní operace nad Count a následné odstranění retencí. To je právě chování, které RUBY-BFX-01 označil za vadu. První běh `--managed` po opravě proto skončil 9/10 (`backup-managed-before-order-update.log` 881648E195FE5E6B). Test zachovává svůj účel: pozdě zaznamenaná starší operace drží `Sequence 1` a retence se řídí pořadím, ne časem. Nově používá Count=2 a nahrazení provede až třetí capture s coverage. Retence pak odstraní položku s nejnižším číslem, tedy pozdě zaznamenanou, a ponechá čísla 2 a 3. Negativní větev pro Count=1 pokrývá nový test. Žádný negativní test nebyl odebrán.
- **Backup `--managed`:** 10/10 (`backup-managed.log` 8C3665C3EF71F342).
- **Restore `--only Managed Retention RemovalCrash QualificationIsolation`:** 4/4 (98D26604CDF2AD4A).
- **Settings Integration:** 15/15 (64AC2619CA40194A).
- **Plný harness Q** (kopie `bfx7f01/harness/Q`): `findings=0 broken=0` (DACFA1D3CF504CB3).
- **R13 main:** `controls failed: 0` (4687F6850EBFE4CE).
- Restore, Settings Integration a oba harnessy běžely nad opravou ještě před úpravou testu `ManagedOrder` a nullability v novém testu. Tyto soubory žádnou z těchto sad neovlivňují: harnessy `ManagedOrder` nevolají.
- **Rozsah:** jedna podmínka v `DecideManagedAsync`. Produkční volající neexistuje (audit BFX-7). Plné sady se neopakovaly.

**Zbytkové riziko:** při zaplněném Count zůstává izolovaná publikace otevřená a drží rezervaci, dokud uživatel místo výslovně neuvolní. Automatické nahrazení bez coverage se záměrně nezavádí. Podmínka CONDITIONAL GO u RV-BFX-02 z review Ruby zůstává k samostatnému posouzení.

### Stav předání po RUBY-BFX-01

- Hotovo: BFX-1 až BFX-7, BFX7-F01, RV-BFX-01, RV-BFX-02, statické review Ruby a oprava RUBY-BFX-01.
- Otevřené: nezávislé review opravy RUBY-BFX-01, podmínka CONDITIONAL GO u RV-BFX-02 a ostatní nálezy v mapě. Brány 07B, 08, veřejné aktivace, merge a vydání se nemění. Verze žádné komponenty se nemění.
- Projekt se sestaví (Release, locked restore). Jiný počítač potřebuje nové sestavení.
- Další krok: nezávislé review RUBY-BFX-01 agentem, který ji neimplementoval. Další etapa se nezahajuje.
