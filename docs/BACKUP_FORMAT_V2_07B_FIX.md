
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
