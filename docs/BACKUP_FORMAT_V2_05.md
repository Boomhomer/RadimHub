# Backup Format V2 – 05A a 05B

## Schválené zadání

Na feature/backup-v2 od 0fa326316d82da9684b9c21e1031fb9cb2633d5f (čistý strom, ověřen origin) rozšířit [04](BACKUP_FORMAT_V2_04.md). 05A má integrovat interní potvrzený V2 náhled do jediného RestoreCoordinator, koordinaci před RestoreGate, revalidaci, kapacitu, trvalé předání, ochranu originálů, verzi RestoreJournal a rollback jednoduchého diskového i paměťových cílů. Zachovat čtení historické evidence, V1 a startup RecoveryLifecycle. Před 05B doložit bezpečné převzetí a rollback.

05B má kvalifikovat syntetickou spravovanou kolekci, řízené výměny bez přepsání, návrat po pádu, CAL-R07/R09 se Synapse, kapacitní meze, skutečný průchod nad 4 GiB a širší regrese. Udržovat důkazy a předání včetně podmínek 06. Pouze izolovaná syntetická data na privátním pevném NTFS a vlastní procesy. Nejasný stav blokuje zápisy. Žádné skutečné obnovy, aktivace V2, UI, změny formátu, limitů, balíčků, verzí, merge, vydání nebo práce na 06–08. P-01 odloženo.

## Reprodukce a první checkpoint 05A.1

Výlučný BeginClaim nad stejným semaforem jako čtení a Dispose, společná kontrola registru a revizí, schéma žurnálu 2 s původní mezí 128 cílů a 1 MiB. V1 nepíše nová pole. V tomto mezikroku coordinator odmítal nový žurnál.

Release Shell a Restore.Tests prošly. Po doplnění omezení API na Windows kvůli CA1416 prošlo 4/4 scénářů. Lokální log artifacts/spb-v2-05/contract.log. Řízené předání přidal druhý checkpoint 05A.

```powershell
$base = 'artifacts/spb-v2-05'
New-Item -ItemType Directory -Force "$base/work" | Out-Null
dotnet build src/RadimHub.Shell/RadimHub.Shell.csproj -c Release --artifacts-path "$base/shell"
dotnet build tests/RadimHub.Restore.Tests/RadimHub.Restore.Tests.csproj -c Release --artifacts-path "$base/restore"
$restore = "$base/restore/bin/RadimHub.Restore.Tests/release/RadimHub.Restore.Tests.dll"
dotnet $restore "$base/work" --only ClaimContract DiskPreview SharedPlan JournalFailure
```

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

## 05B – kolekce a doménová integrace

05A uzavřel 58fece1. [CollectionSnapshot](../src/RadimHub.Restore/CollectionSnapshot.cs) rozšiřuje [DiskTransaction](../src/RadimHub.Restore/DiskTransaction.cs) o opt-in plochý adresář nejvýše 64 souborů. Jeden žurnálový krok. Doména přiděluje názvy a ověřuje sadu. Revize váže ID adresáře a seřazené názvy, identity, délky a SHA každého členu. Zkušební doména připouští samostatný lokální soubor a nerozdělitelnou trojici dokument, detail, prázdný soubor. Logické odkazy musí odpovídat deklaraci v JSON. Replace nahrazuje celek. Merge kopíruje ověřený originál a přidá disjunktní vstupy do nové kompletní sady. Kolize znamená odmítnutí. Adresář musí být na stejném svazku jako recovery. Není dovoleno kopírování místo rename. Reparse se detekuje přes atributy i otevření bez následování odkazu, hardlink přes počet odkazů z handle. Výchozí profil spoléhá na spolupracující zapisovatele pod gate a soukromé ACL. Dvojice přesunů netvoří atomickou operaci.

[TransactionTests](../tests/RadimHub.Restore.Tests/TransactionTests.cs) kontrolují fyzické stavy podle původní revize, nové revize, identity rodiče a nedotčeného sentinelu. Při rozporu identity, verze, markeru či obsahu nenastane pokus odhadnout stav podle času. První běh CollectionEvidence odhalil odmítnutí archivace adresáře pending po obnovení simulované kapacity. Výsledek byl Blocked po trvalém návratu. V2 nyní archivuje přes ověřený handle s opakováním omezeným TransientFileSystem a kontrolou identity při každém pokusu. Pin adresáře chrání důkazy i bez paměťových kopií. Opravený běh 3/3 v evidence2.log.

[CalendarTransaction](../tests/RadimHub.Backup.Compatibility.Tests/CalendarTransaction.cs) sestavuje skutečné Calendar a Synapse cíle a komponentový validátor, soukromé testovací poznámky a workspace, prázdný katalog. Změna závislosti po náhledu odmítnuta. Merge i Replace bez volby selhaly na zamčeném workspace. S volbou se uplatní tři cíle, žádný krok rozložení. Ověřen rollback po třetím kroku, potvrzené poznámky, CAL-R07 calendar.layout.unreadable a výslovná neúplnost výsledku. Po ukončení vlastního procesu po třetím zápisu následovalo RecoveryStartup.Start přes RecoveryLifecycle ve dvou samostatných procesech s výsledky RolledBack a Clean. Rodič držel layout výlučně, po testu ověřil identitu i hash. Kontrolní harness všech pěti adaptérů prošel. V2 nemá veřejný vstup ani implicitní fallback.

```powershell
dotnet $restore "$base/work" --only Collection CollectionCrash CollectionEvidence
dotnet build tests/RadimHub.Backup.Compatibility.Tests/RadimHub.Backup.Compatibility.Tests.csproj -c Release --artifacts-path "$base/compat"
dotnet "$base/compat/bin/RadimHub.Backup.Compatibility.Tests/release/RadimHub.Backup.Compatibility.Tests.dll" "$base/work"
```

## Kontrolní podklady pro review

Checkpoint 9cd31e6 obsahuje kolekce a Calendar. Na něj navazuje kontrola původu plánu, kořene zotavení, identit adresářů i jednotlivých výstupů, mezí a opakovaného načtení právě publikovaného žurnálu. [RestoreJournal](../src/RadimHub.Restore/RestoreJournal.cs) ověřuje verzi a počet kroků streamingovým průchodem před vytvořením objektů kroků. Historická v1 zachovává volitelný stav. Nová v2 vyžaduje stav každého kroku a validní kombinace fází. Nejasný marker, výměna důkazů nebo ztráta claim po zahájení nesmí vrátit Clean. Aktivní archivy mají při startup ověřené skutečné revize. [RestorePlanner.V2](../src/RadimHub.Restore/RestorePlanner.V2.cs) znovu váže plán ke stejnému registru, původnímu zdroji a projekcím. Sdílený validátor dostává původní mapy a volby.

Kapacita před přípravou a po ní zohledňuje současně existující náhled a další materializaci, plánované datové nároky, ochrannou kopii dokumentů, 2 MiB na žurnál a rezervu 2 GiB na fyzickém svazku. Původní diskový soubor nebo adresář se přejmenovává na témže svazku. Již alokovaný prostor se znovu neodečítá. Při návratu dokumentů se kontroluje dvojnásobek délky kopie a dalších 16 MiB na cílovém svazku. Budoucí moduly musí doložit vlastní skutečné špičky a transakční kontrakt. Testovací režimy zahrnují přesnou hranici, chybějící bajt, přetečení Int64, neznámý svazek, hypotetické různé svazky, pokles před převzetím i při návratu a ochranu při souběhu. Skutečně se použil pouze jeden fyzický svazek.

Při samostatném testu EvidenceGuards jsou po claim před prvním krokem poškozeny nebo odstraněny vlastní kopie, nahrazeny identickými bajty či symlinkem. V každém případě se kontroluje Blocked a zachování ostatních dat. Vnější změna publikovaného výsledku zastaví návrat a zachová ověřený originál v pending. Další případy ověřují ztrátu soukromého ACL, duplicitní apply a writer pod gate. Nepoužívají se skutečná uživatelská data.

### Další reprodukce z kořene repozitáře

Nejprve inicializovat proměnné a znovu sestavit podle 05A.1 výše. Spouštět v samostatném PowerShellu. Skripty používají vlastní executable harness.

```powershell
dotnet build tests/RadimHub.Kalendar.Tests/RadimHub.Kalendar.Tests.csproj -c Release --artifacts-path "$base/calendar"
dotnet build tests/RadimHub.Tests/RadimHub.Tests.csproj -c Release --artifacts-path "$base/synapse"
$env:TEMP = (Resolve-Path "$base/work").Path
$env:TMP = $env:TEMP
dotnet "$base/calendar/bin/RadimHub.Kalendar.Tests/release/RadimHub.Kalendar.Tests.dll" --restore --only 'Transfer:'
$xml = "$base/synapse/bin/RadimHub.Tests/release/RadimHub.Tests.dll"
dotnet $xml --settings-xml-restore --only 'SPB-07D.3.6|SPB-07D.4.2'
dotnet $xml --settings-xml-live-validation --only 'strict candidate|paired verification|changes to workspace|validates confirmed|subsequent restore'
```

| Otevřené riziko | Důkaz a odpovědnost před další branou |
|---|---|
| P-01 | Nezávislé posouzení parseru a formátu zůstává u vlastníka formátu před stabilizací. [Kit 02](BACKUP_FORMAT_V2_02_REVIEW_KIT.md) platí pro historický prototyp. |
| P-02 | Privátní pevný NTFS, spolupracující zapisovatelé a procesové pády. Vlastník storage musí před širší aktivací doložit ACL a chování při ztrátě napájení. |
| P-03 | Restore prokázal interní převzetí a obnovu z mezistavů. Před veřejným použitím vyžaduje samostatné nezávislé posouzení, včetně závodů a upgradu s pending. |
| P-04 | Calendar prokázal nezávislost při testovaných transakcích. V 07A schválit politiku, UI, zobrazení neúplnosti a nezávislé posouzení. |
| P-05 | Externí publikace, NAS, jiné svazky a přenosná média zůstávají pro kvalifikaci vlastníkem publikace v 08A. |
| P-06 | Před 06A schválit migraci evidence, ochranu poslední kopie a pin. Před 06B navíc režimy, frekvence a limity retence. |
| P-07 | Skutečné staré adaptéry a předávání verzí znovu ověřeny, při změně payloadu opakuje matici vlastník adaptéru. |

Technickým předpokladem 06A jsou také [receipty 03](BACKUP_FORMAT_V2_03.md). Doporučení pro 06A je prověřit smíšenou V1/V2 evidenci s long, identitou, hashem, záložní kopií a restartem. 06B až po 06A a ověření obnovitelnosti každého podporovaného profilu. Žádné automatické čištění nejasných složek a žádná implementace 06 v tomto kroku.

## Fyzická kvalifikace 05

[TransactionQualification](../tests/RadimHub.Restore.Tests/TransactionQualification.cs) na 58fece1, Release, Windows x64 10.0.26300.0, SDK 10.0.405, .NET 10.0.16, pevný místní NTFS. Běh --tx-large v odděleném výstupu physical se překrýval s dalšími sestaveními a cílenými testy. Časy ovlivňuje souběh i cache. Jeden capture, dva nezávislé náhledy a transakce. Zdroj 4 362 076 160 B (4,0625 GiB) generován za 72,278 s, V2 archiv 4 362 078 267 B zapsán přes interní writer s flush za 208,432 s. Test nepokrývá externí publikaci. Původní cíl byl tříbajtový soubor. Při rollbacku se odsouval celý velký soubor a ověřoval návrat malého originálu.

| Fáze v sekundách | Vynucený rollback | Commit |
|---|---:|---:|
| Náhled včetně materializace 04 | 1 006,679 | 474,852 |
| Revalidace od vstupu do ApplyV2 | 55,365 | 46,166 |
| Příprava a kontrola ochrany, přírůstek | 165,837 | 111,153 |
| Od BeforeClaimFlush do AfterClaim | 0,149 | 0,176 |
| Od BeforeApply do AfterApplied, včetně ověření | 196,198 | 18,400 |
| Od AfterApplied do trvalého výsledku, včetně žurnálu | 134,452 | 6,945 |
| Celkem ApplyV2 se závěrečným ověřením a kontrolou recovery, bez náhledu | 614,688 | 194,144 |

Úseky obsahují i opakované čtení a dílčí zápisy žurnálu. Nejsou samostatnými měřeními latence disku. V rollbacku se výjimka vyvolá na AfterApplied. Kontrola žurnálu, přemístěného kandidáta a původní revize musí projít před úklidem. Po obou operacích kontrolní recovery Clean. Souborové identity jsou místní a generují se při každé reprodukci.

Před startem 1 211 615 039 488 B volných, požadováno 30 467 424 256 B (šest velkých kopií a 4 GiB navíc), kooperativní časový limit 150 minut. Doloženy čtyři souběžné velké soubory bez sparse či komprese (zdroj, archiv, staging, transakční kandidát), původní soubor se přesouvá. Nejvyšší pozorovaný součet délek v bodě převzetí 17 448 342 227 B včetně doprovodných souborů. Nejde o měření alokačních jednotek a dočasných zápisů mezi vzorky. Maximum RSS procesu 62 263 296 B, přírůstek proti stavu po přípravě zdrojů 26 234 880 B (25,02 MiB při cíli 256 MiB). Private bytes vzorkované po 20 ms dosáhly 24 821 760 B, přírůstek 14 016 512 B. Ověřený závěrečný úklid trval 1,644 s.

Běh zachycuje transakční implementaci 58fece1. Pozdější 9cd31e6 a 801be26 doplnily kolekce, bezpečnější archivaci, vazby identit, další kontroly kapacity a průběžné rušení. Jejich konečný průchod byl ověřen pomocí --tx-small (2 MiB) a fault scénářů. Na konečném SHA se neopakoval velký benchmark. Naměřené časy se nepřenášejí na upravené fáze ani na velký adresář nebo velký původní stav. Před nasazením skutečného modulu vyžadovat jeho vlastní ověření výkonu, 30minutové platnosti náhledu a špiček obou stavů.

Lokální logy jsou v ignorovaném artifacts/spb-v2-05. SHA-256 physical.log EAA3FAC81BE3E708FFA293CACF3B7A7A7CED4E8702F80616FBCD9A7D4168F3AB, restore-final.log A395A9465206A8768C426ECC818D3CE097F3514704518BE85AF63613EEE0257B a compat-verified.log 4E9E69CDEA76C6C2759FBA86CDD937FFC440FB52DA57D1B5D9BB0326B6ABB198.

```powershell
dotnet build tests/RadimHub.Restore.Tests/RadimHub.Restore.Tests.csproj -c Release --artifacts-path "$base/physical"
dotnet "$base/physical/bin/RadimHub.Restore.Tests/release/RadimHub.Restore.Tests.dll" "$base/work" --tx-large
```

## Stav předání

Dokončeno od výchozího 0fa3263 přes b25ff79, 58fece1, 9cd31e6 a 801be26. Závěrečný checkpoint obsahuje pouze kvalifikační záznam. Žádné otevřené editace 05. Vlastní sestavení vyčištěna přes dotnet clean, testovací work je prázdný, na jiném počítači znovu sestavit. Verze Backup, Restore, Calendaru i Shellu zůstávají beze změny, protože jde o interní kvalifikaci bez vydání. V src nemá ApplyV2 žádného volajícího. Scheduler, veřejný V1 formát a UI se nemění. Testovala se celá Restore sada a cílené sady ovlivněných konzumentů, nikoli celý RadimHub nebo UI.

05B GO v interním rozsahu uvedených syntetických domén a skutečného Calendaru se Synapse na lokálním NTFS. 06A/06B technicky CONDITIONAL GO podle P-06 a schválení samostatného zadání. Zastaveno před 06. Veřejná aktivace, merge a vydání mají NO-GO. Nezávislé review se neprovádělo.

05A má interní GO pro jednoduchý Replace a kombinaci s dokumenty. Kolekce, recovery a Calendar se Synapse jsou implementovány. Na verzi po zpřísnění kontrol prošlo 43/43 Restore.Tests (restore-final.log), Release Shell bez chyb a upozornění a znovu všechny tři skupiny kompatibility (compat-verified.log). V tomto běhu ukončeno 9 pomocných procesů souboru, 12 kolekce a jeden Calendar v kompatibilitním harnessu, navíc původní testy pádu ve V1 a 04. Menší fyzický běh --tx-small přes kontrolu, rollback, další náhled, commit a ověřený úklid prošel (small-final.log). Fyzický běh --tx-large na 58fece1 úspěšně dokončen včetně obou výsledků a vlastněného úklidu.

Collection, CollectionCrash, CollectionEvidence prošly 3/3 po rozšíření o hardlink a druhý cíl. V collection-mixed.log je 12 skutečných ukončení procesů, vedle devíti bodů 05A také mezi cíli, po druhém zápisu a při společném rollbacku. Všech osm navazujících stavů SwapPhase po Ready má samostatnou řízenou výjimku. Zamčený důkaz vedl k Deferred, nedostatek místa při návratu k Blocked, po odstranění překážky oba RolledBack. Chybějící originál, soubor navíc, změněný rodič, náhrada členu stejnými bajty, cizí živý adresář, chybějící marker, poškozený žurnál a verze 99 s platným hashem vedly opakovaně k Blocked. Vždy ověřena ochrana originálu a sentinelu a zákaz zápisů. Calendar Transfer 15/15, Synapse plánování 10/10 a párová validace 5/5.
