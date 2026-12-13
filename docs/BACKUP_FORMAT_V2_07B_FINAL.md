# SPB-V2-07B-FINAL · dokončení interní integrace, politik a transakčních kontraktů

Pracovní větev `feature/backup-v2`. Etapa navazuje na [07B-INT](BACKUP_FORMAT_V2_07B_INT.md) a odstraňuje překážky, kvůli kterým INT-5 a INT-6 skončily částečně. Výsledky jsou **autorské ověření**. Claude Code dokončil FIN-1 a začal model FIN-2. Codex převzal necommitovanou změnu se souhlasem uživatele na 01da3a9. Nejde o nezávislé review. Kontrola kompozice INT, kterou napsal tentýž autor, je rovněž autorská.

## Stav předání

| Blok | Stav |
|---|---|
| FIN-1 kontrola integrační hranice | hotovo, kontrola autora INT |
| FIN-2 externí NeedsDecision | hotovo pro lokální simulaci |
| FIN-3 trvalý důkaz obnovitelnosti | hotovo pro samotný Shell |
| FIN-4 sidecary a fyzická režie | hotovo, inventura bez bezpečného kandidáta |
| FIN-5 Pathfinder | hotovo v syntetické kompozici |
| FIN-6 Prism | částečně, izolovaný Replace v3 a restart PASS, UI PreviewOnly |
| FIN-7 managed integrace v interní kompozici | částečně, funkční správa, neúplná matice UI |
| FIN-8 publikační kandidát a kvalifikace | hotovo s výhradami D03 a fyzického DPI |
| FIN-9 uzavření | hotovo, předání s otevřenými branami |

- **Sestavení:** projekt jde sestavit. `RadimHub.Tests` v Release má 0 chyb a 0 varování.
- **Artefakty:** `artifacts/spb-v2-07b-final/` je založený podle postupu 07A: nový prázdný adresář, chráněné ACL (aktuální uživatel a SYSTEM). Bez toho grant laboratoře správně odmítne rodiče. Na jiném počítači je nutné založit adresář stejným postupem a znovu sestavit, protože Git obsah `artifacts/` nepřenáší.
- **Další krok** Cíleně nezávisle posoudit protokoly a integrační hranice níže. Bez spuštění 08A.

## Schválené zadání

**Zdroj:** zadání `SPB-V2-07B-FINAL_Codex.md` (SHA-256 `95CF6B7D7B2907D227142396B164F6409B90F59687560F473023BF3A39501D40`). Uživatel ho výslovně schválil 12. 12. 2026, včetně produktových a bezpečnostních rozhodnutí v něm.

**Výchozí stav:**
- vzdálený commit `cebeb944af59792bfe77902b611c8d41a888045f`, `main` `9cb6c0d6546b25cfcc0610292e58e4f2df390cd2` (ověřeno `git ls-remote`);
- pracovní strom čistý, bez stashe, žádný jiný běžící build.

**Rozsah bloků:**

| Blok | Obsah |
|---|---|
| FIN-1 | Cílená kontrola hranice INT (grant, `Resume`, značka identit, located Pathfinder, IVT). Allowlist zapisujících volání místo plošného zákazu. |
| FIN-2 | Externí NeedsDecision: `Retry`, `KeepLocalOnly`, `Acknowledge` v enginu, durable a vázané na revizi, operaci a důkaz. Bez síťového provozu. |
| FIN-3 | Trvalý doklad obnovitelnosti, který vznikne jen po skutečné úplné obnově do izolovaného workspace. Adaptér pro retenci. |
| FIN-4 | Inventura sidecarů, fyzická režie a explicitní revizně vázaný úklid jen v syntetickém profilu. Bez periodického GC. |
| FIN-5 | Pathfinder jako produkčně použitelný kontrakt bez aktivace. |
| FIN-6 | Prism: transakční kolekce obrazových podkladů s apply, ochranou a restartem. |
| FIN-7 | Managed integrace v interní kompozici a jejím UI, jen hotové politiky. |
| FIN-8 | Reprodukovatelný `win-x64` publish (odstranění NU1004), audit, regrese a vizuální kvalifikace. |
| FIN-9 | Uzavření 07B a předpoklady 08A bez spuštění. |

**Zakázáno:**
- veřejná aktivace V2 a jakýkoli veřejný přepínač, `main`, merge/PR, force push;
- vydání, verze, changelogy a `artifacts/current`;
- 08A/08B, skutečný NAS/SMB, živá migrace, skutečná retence a GC živých dat;
- živý profil, a to ani jako fixture;
- subagenti, další klon nebo worktree.

### Registr rozhodnutí (schváleno zadáním)

| ID | Rozhodnutí |
|---|---|
| D-FIN-01 | Externí NeedsDecision má tři explicitní volby: `Retry`, `KeepLocalOnly` a `Acknowledge`. Žádná z nich nepublikuje ani nemaže vzdálený objekt. |
| D-FIN-02 | Coverage vzniká jen po skutečné úplné obnově přes RestorePlanner/Coordinator do čerstvého vlastněného workspace a po ověření obnovených dat. Samotné čtení, ZIP/SHA ani validace payloadů nestačí. |
| D-FIN-03 | Sidecary: inventura a konzervativní politika důkazů, explicitní úklid jen v syntetickém profilu, žádný periodický GC. Logický strop 32 GiB se nemění. |
| D-FIN-04 | Prism dostane implementovaný doménový kontrakt transakční kolekce. Povolené je jen úzké aditivní rozšíření žurnálu. |
| D-FIN-05 | NU1004 se odstraní legitimní úpravou RID a regenerací dotčených lock souborů, bez upgradu balíků a bez vypnutí locked mode. |
| D-FIN-06 | Politiky P-06 (předvolby, limity, Count, piny), CAL-R07/R09, Sequence jako jediná autorita stáří a ochrana historických položek zůstávají beze změny. |

## FIN-1 · kontrola integrační hranice

**Rozsah kontroly:**
- diff `d1f1187..cebeb94` a úzký call graph;
- `V2Grant`, `V2Context` (`Create`, `Resume`, značka identit, `RequireOwned`, `InspectTree`, `Check`, drain);
- `RozcestnikLocatedRestoreTarget`, `RozcestnikTransfer.LocatedRestore` a nové `InternalsVisibleTo`.

**Model hrozeb:**
- spolupracující procesy téhož uživatele, lokální NTFS a soukromá data;
- ochrana proti útočníkovi se stejnými právy se netvrdí;
- IVT není bezpečnostní hranice.

### Rizika a verdikt po hranicích

| Hranice | Mechanismus | Nález | Verdikt |
|---|---|---|---|
| Vstup do kompozice | `V2Grant.ForSyntheticParent`: přesná místní cesta, ne UNC ani alias, nepřekrývá živé kořeny, `PrivateBackupDirectory` (pevné NTFS, kotvy předků, vlastník, chráněné ACL) | žádný nový. 14 negativních vstupů odmítnuto bez zápisu | drží |
| Restart (`Resume`) | název `v2int-<32 hex>`, značka identit, kontrola každého adresáře před zotavením | **FIN1-F02 (P3):** značka nevázala kořen na rodiče, takže kořen přesunutý pod jiný platný soukromý rodič s vlastním grantem šlo obnovit | opraveno |
| Located Pathfinder: vazba plán/identita | identita souboru z náhledu se vyžaduje při apply | **FIN1-F01 (P2):** vazba byla klíčovaná hodnotou revize. Druhý náhled nad vyměněným souborem se stejným obsahem ji přepsal a starší potvrzený plán se pak commitnul nad jiným souborem | opraveno |
| Located Pathfinder: chybějící dokument | `InvalidDataException(Missing)` v náhledu i apply | beze změny, fail closed | drží |
| Koordinace Pathfinderu | `RozcestnikLease` (mutex umístění, nezmrazená relace) | beze změny | drží |
| Veřejný Shell | IL audit: mimo `BackupV2` žádný odkaz na interní namespace ani zapisující V2 vstup. `CheckManagedAsync` bez volajícího | beze změny | drží |
| Zapisující managed volání uvnitř `BackupV2` | dříve plošný zákaz (0 volání) | změna podle zadání: přesný allowlist, viz níže | připraveno pro FIN-7 |
| IVT (`Rozcestnik.Module`, `RadimHub.Shell`) | výslovné položky, žádné univerzální otevření | beze změny | drží (není hranice) |
| Neznámý soubor v kořeni | `InspectTree` odmítne reparse a offline, ostatní soubory jen identifikuje | neznámý běžný soubor kompozici neblokuje. Neumožňuje zápis mimo kořen | ponecháno, zdokumentováno |

### FIN1-F01 · plán Pathfinderu převzal identitu pozdějšího náhledu (P2)

**Reprodukce** (nový test `PathfinderPlans` v laboratorním scénáři `pathfinder`):
1. Plán A vznikne nad souborem s identitou I1.
2. Soubor se vymění za jiný se stejným obsahem (identita I2, stejná revize).
3. Plán B vznikne nad I2.
4. Apply plánu A se se starým kódem commitnul (`earlier plan re-bound Committed`, log `fin1-negative-pathfinder.log`).

**Příčina:** `RozcestnikLocatedRestoreTarget` ukládal vazbu do slovníku `revize → identita` a `Plan()` ji přepisoval.

**Oprava:**
- `Plan()` vrací novou instanci revize a identitu váže na ni (`ConditionalWeakTable`, referenční identita). Apply ověří identitu jen přes tuto instanci.
- Rovná kopie revize plánem není a je odmítnuta.
- `ReadRevision` nic neváže.
- Revize, kontrakt `IRestoreTarget` ani návrat a zotavení po restartu se nemění.
- Plán existuje jen v procesu, který náhled vytvořil. Po restartu se identita z náhledu nepotřebuje, protože se vrací ověřená ochranná kopie.

**Laboratoř:** v kompozici `V2Context` vadu nešlo vyvolat, protože druhý náhled narazí na zámek stagingu. Vada ale byla v doménovém typu, který FIN-5 připravuje k produkční registraci.

### FIN1-F02 · kořen přesunutý pod jiný rodič (P3)

**Oprava:**
- Značka `v2int.identity.json` má verzi 2 s položkou `Parent` (svazek a index souboru rodiče grantu).
- `Resume` odmítne kořen, jehož rodič má jinou identitu, ještě před zotavením.
- Značka verze 1 (bez vazby na rodiče) je odmítnuta. Takové kořeny vznikaly jen v testech INT.

**Test** (`lifecycle` → `ResumeRefusals`):
- značka verze 1 je odmítnuta;
- kořen přesunutý pod nový soukromý rodič s platným grantem je odmítnut a obsah `recovery` zůstal beze změny;
- po vrácení zpět je start `Clean`.

### Allowlist zapisujících volání

`BoundaryAudit.Allowed` je výslovný seznam dvojic „normalizovaný volající → přesný cíl“. Async stavové automaty a lambdy patří metodě, která je deklaruje.

**Pravidla:**
- `CheckInternal` porovnává nalezená volání se seznamem v obou směrech.
- Volání, které v seznamu není, selže. Položka seznamu bez skutečného volání také selže (zastaralý seznam).
- Nic se nepovoluje podle názvu složky, viditelnosti `internal` ani existence značky.
- Při FIN-1 byl seznam prázdný. Rozšíření jsou uvedena ve FIN-3 a FIN-7a.

**Negativní kontroly** (`boundary`):
- managed tok testů (`ManagedFlowTests → AutomaticBackups::CaptureManagedAsync`) je bez položky neočekávaný;
- s přesnou položkou je přijat;
- položka bez volání je hlášena jako zastaralá.

**Kandidát:** `audit-candidate` používá stejné pravidlo.

### FIN-1 · ověření (autorské, Release, HEAD `cebeb94` + změny FIN-1)

| Scénář | Výsledek |
|---|---|
| `boundary` | PASS. `AUDIT PASS methods=2015 internal-types=60`, `AUDIT MANAGED PASS internal writing calls=0 allowlisted=0`, kontrola allowlistu, `GUARD PASS refused=14` |
| `pathfinder` | PASS, včetně `PATHFINDER PLANS PASS stale=RolledBack second=Committed` a restartu |
| `lifecycle` | PASS (crash, drain, blocked, resume refusals včetně FIN1-F02) |
| `recovery`, `apply`, `preview`, `manual`, `read`, `managed` | PASS |
| V1 Pathfinder `--settings-rozcestnik --only SPB-07B` | 14/14 |

**Negativní kontrola:** obě opravy dočasně vráceny na `cebeb94`, scénáře selhaly:
- `pathfinder`: `earlier plan re-bound Committed`;
- `lifecycle`: `marker version 2`.

Opravy byly obnoveny a build proběhl znovu bez inkrementace.

**Rozsah:** změna se týká jen located targetu, který používá výhradně `V2Context`, a značky interní kompozice. Proto proběhly cílené scénáře a V1 Pathfinder, ne plná regrese (ta je ve FIN-8).

## FIN-2 · rozhodnutí nad externí operací

Pouze simulace na privátním lokálním NTFS. DecideExternalAsync vyžaduje koordinaci zápisu, automatic.lock, revizi, profil, ID archivu, operaci, identitu cílového adresáře, ověřený zdroj i receipt. Při zkoumání důkazu drží také zámek operace. Nikdy nepublikuje ani nemaže cílový objekt nebo staging.

| Rozhodnutí v NeedsDecision | Důkaz | Výsledek |
|---|---|---|
| Acknowledge | shodné ID a počet pokusů | potlačí notifikaci, ruční inventura zobrazuje problém |
| Retry nebo KeepLocalOnly | ověřený publikovaný objekt | Verified s konkrétním receiptem, bez druhé kopie |
| Retry | NotPerformed nebo prokázané Unused | Pending s novou operací, stará ID v Prior, nejvýš 16 uzavření |
| KeepLocalOnly | stejné uzavření | LocalOnly, stále platí všechny ostatní požadavky retence |
| Retry nebo KeepLocalOnly | nejasnost, cizí soubor nebo staging | NeedsDecision, ochrana trvá, KeepLocalOnly zapíše unproven |

Nová volitelná Decision a Prior chybějí v původním kanonickém zápisu, LocalOnly je přidaná poslední hodnota. Starší čtenář odmítne neznámé položky a stav. Zkontrolováno v kódu, bez spuštění starého binárního souboru. Dočasný neúspěch kompilace f2 kvůli platformě testu opraven. f2s Release bez varování, --managed-decisions 1/1 zahrnuje sedm scénářů, zamčený zdroj, chybný cíl a revizi, opakování, konkurenční Busy, simulovanou chybu před a po Save s novým vlastníkem, retenci i ztracené potvrzení. Skutečný kill u těchto dvou bodů a porucha disku nejsou tímto doloženy. Síť a R13-F05 čekají na 08A.

## FIN-3a · doklad obnovitelnosti

Volitelná Qualification v ManagedArtifact, metoda isolated-replace-readback-v1. Původní index bez pole zůstává bajtově stejný. Starší čtenář odmítá nový dokument přes UnmappedMemberHandling.Disallow. Revize před zápisem, profil, kořen, verze politiky, operace, UTC, prostředí a výsledek jsou součástí jednoho digestu indexu. Binding váže ID, identitu, velikost, SHA, formát, plán, scope včetně režimu, payloady a verze, receipt, pořadí a časy. Pin a přenos zůstávají nezávislé. Digest není podpis. Změna politiky nebo prostředí, čas před ověřením či odvolání doklad zneplatní, bez automatické expirace. Neplatná struktura odmítne index. Tento checkpoint ještě nevydává doklady.

f3ar --managed-proof 1/1 po opravě kolize jmen, Release bez varování. Starý kanonický zápis, poškozené vazby, revize, verze, UTC a odvolání.

## FIN-3b · skutečná obnova Shellu

Pouze úplný Shell v1 bez omise, warningu, historického přijetí či jiné komponenty. V2Context.QualifyShellAsync používá vlastní profil, rodiče grantu, povinné kořeny včetně recovery a privátní nový workspace. Registruje skutečný ShellComponentProvider. Vyžaduje oba dokumenty, známou kapacitu, Replace a Committed přes ManagedCoverage.Qualify. Po kontrole žurnálu čte revize obou dokumentů, porovnává je s kandidáty a znovu načte a validuje doménovou projekci. Zdroj drží po celou dobu, pod zámkem znovu vyžaduje odpovídající revizi, receipt, obsah, identitu, čas a rozsah. Otisk prostředí zahrnuje MVID modulů, proces, OS a runtime. Zbytky workspace se hlásí, výstupy transakce se automaticky nemažou.

Přesné tři položky allowlistu pro V2Context.QualifyShellAsync jsou QualificationWorkspace.CreateSynthetic, ManagedCoverage.Qualify, AutomaticBackups.RecordQualificationAsync. Bez UI vstupu. f3b Release čistý, boundary 2037 metod, 3/3 volání, 14 odmítnutí grantu. coverage PASS po skutečném kill před Save bez dokladu a po Save s platným dokladem v novém procesu. Pouhé otevření ani cancel doklad nezaložily. Opraven zápis řádku FIN-3 v tabulce předání.

## FIN-3c · použití dokladu

PersistedCoverage čte aktuální index a porovnává uložený doklad s požadovaným včetně odvolání. Kontroluje registr, policy, prostředí, UTC, oba receipty a skutečný obsah. Při výmazu CheckQualified pro kandidáta a náhradu používá již držené handly a Matches. Po uložení záměru znovu kontroluje platnost. RevokeQualification vyžaduje operaci dokladu a aktuální revizi. Stávající testovací IManagedCoverage zůstává pro původní testy, pro nový syntetický tok je povolen jen persisted adaptér.

f3c Release, boundary a coverage PASS. Po restartu potvrzeny neplatné prostředí, výměna za stejné bajty, změna délky, opětovné uznání vráceného objektu. Rollover Count 1 s dokladem. Bez kvalifikace náhrady a po odvolání Blocked, po nové obnově odstraněna pouze Sequence 1. Načten zbylý doklad. Znovupoužití po výměně MVID úmyslně vyžaduje novou obnovu. Náklady opětovného čtení dokladů a archivů ve velkém profilu zbývají pro 08A. Kill uvnitř NTFS výměny ani výpadek napájení neověřen.

## FIN-4 · fyzická inventura

InventoryManaged je pozorování vázané na profil, revizi a identitu indexu před a po čtení. Eviduje identitu a délku přes stabilní handly, rozlišuje index a ověřené receipty, archiv, aktivní a držené operace, neklasifikovaný staging, migraci, lock, dočasné zápisy, odstranění a další měřené stromy. Samotné jméno udává nejvýš roli, Proven zůstává false bez kontroly protokolu. Recovery a staging bez doložené vazby zůstávají chráněné. Jde o délky souborů, skutečnou volnou kapacitu určuje svazek. FitsCapture neodečítá obsazené místo dvakrát, k budoucímu limitu přidává tři maximální zápisy indexu a 64 KiB na publikační záznamy, zachovává 2 GiB rezervu a blokuje neúplné měření. Zobrazení a připojení v FIN-7.

Žádná rodina nemá terminal proof nepotřebnosti konkrétní identity. Receipty, migration, tombstone i lock chrání čtení, restart nebo koordinaci. Neznámé položky a dočasná jména nemají důkaz vlastnictví. Proto žádný Apply, GC ani test kill při výmazu. Pro produkci je třeba samostatná politika uchování a doklad uvolnění vazeb včetně starších readerů. f4s --managed-inventory 1/1 po doplnění importu testu. Skutečné soubory a aktivní rezervace, přesný součet, simulovaná mez, cizí soubor, zámek, chybějící complete, jiná identita, hardlink a symlink adresáře, stale revize. Junction je navíc v Restore QualificationIsolation.

## FIN-5 · Pathfinder

AppPaths.LinksFilePath a globální mutex instance patří k sobě. Předání pouhé explicitní cesty by odvodilo testovací mutex. Interní LocatedTarget modulu proto předává skutečnou dvojici cesty a mutexu do téhož RozcestnikLocatedRestoreTarget. Registrace LocatedPathfinderProvider přijímá přímo V2Context a odvozuje links.json z ověřeného cíle. Původní HubComponents, ShellComposition a V1 zůstávají beze změny. Resolver po restartu pracuje s totožným umístěním a journalem, pro rollback používá ověřenou kopii. StorageIdentity je hash, cestou je LivePath.

f5 Release bez varování. pathfinder PASS včetně skutečného modulu na STA a ShellRestoreEditors, odmítnutí bez freeze, potvrzení při freeze, uvolnění a zachování externího sentinelového souboru. Obě metody, cizí mutex, zámek, chybějící cíl, nová identita, druhý plán, rollback a přerušení procesu s opakovaným startem. boundary PASS, V1 14/14 včetně stale editoru. Před aktivací zbývá kvalifikace skutečného lokálního profilu a instance, koordinace všech otevřených editorů a restartu. Žádné automatické vytvoření chybějícího dokumentu.

### FIN-6a – smlouva Prismu

ImageConverterAssetsTarget a PrismAssetTransfer ponechávají V1 import i Merge beze změny. Nová PrismRestoreSet přijímá pouze kompletní Replace v3 s assets. V1/2 nedokládají kompletní sadu podkladů, proto se do této projekce nesmějí normalizovat. Vstupem je vlastní již zřízený profil. Pod library.lock se kontroluje assets/library.json, plochá assets/blobs (nejvýše 64 souborů podle CollectionSnapshot), skutečná cesta ProfilesPath a WorkspacePath. Mimo jsou cache, originály externích obrázků a výstupní adresáře. Kontrola zahrnuje vazby všech profilů a konceptu, doménové dekódování, identitu a SHA obsahu každého členu. Chybějící, přebytečný nebo poškozený obsah se neopravuje. Kandidáty dokumentů vytvářejí stávající plánovače. Kapacita musí zahrnout staging a druhou materializaci celé projekce, původní objekty zůstanou přidělené při přesunu pod recovery.

Vlastní f6a2, locked Release bez varování, prism-set PASS včetně druhé identity, locku, starých verzí a poškození. První běh f6a zachytil platný library.json.write.lock, nyní omezen na konkrétní prázdný vedlejší soubor. V1 SPB-07C.3 transfer 6/6. UI zatím bez zápisu.

### FIN-6b – čtyři kroky jedné transakce

PrismProjection propojuje JSON s DiskRestoreWorkspace. Plán váže kandidáty podle cíle, identity, SHA a zdroje, odmítá smíšený výběr, Merge, omise i remap. Vlastní kvalifikační kompozice používá RestoreGate a library.lock. Existující claim a SwapPhase chrání i vracejí originály přesunem na stejném svazku. Nová sada se připraví celá, včetně shodných blobů. Staré objekty zůstávají v recovery, žádný GC. Přesuny ochrany a karantény ponechají původní alokace. CheckV2Space znovu účtuje celou druhou sadu včetně dokumentů a 2 MiB režie nad rezervou, CheckRollbackSpace ověřuje rezervu i před terminálním zápisem. Pořadí je kolekce, manifest, profily, workspace. Každý krok má své intent a ověření, nejde o atomický přesun čtveřice. Před terminálním stavem probíhá kontrola vazeb. Tvar žurnálu beze změny, stará registrace nezná 0blobs ani nové StorageIdentity.

f6b2 odhalil rozdílnou velikost písmen hexadecimálního SHA, staging teď dodržuje malá písmena diskového kontraktu. f6b3 locked Release a prism PASS pro zámek, cancel, nedostatek prostoru, rollback s původními revizemi, commit a čistý další start. IC-D7 P2-01 V1 z f6a2 3/3. Bez vazby na veřejný profil nebo editory.

### FIN-6c – restart a kvalifikace

f6c prism-crash PASS. Rodič ukončil 13 skutečných potomků v AfterProtection, ClaimPublished, ProtectedOriginal a PublishedCandidate pro každý ze čtyř cílů, BeforeCommit, BeforeUndo(2) a AfterTerminal. Znovu vytvořený plánovač nad samostatným gate ve stage obnovil původní revize nebo celý commit a při druhém otevření hlásil Clean. Porovnán SHA serializovaných čtyř revizí včetně identit, ověřeny vazby. f6c2 prism PASS včetně cizího sentinelového souboru po náhledu. prism-qualification PASS pro skutečný managed archiv v3 do prázdného QualificationWorkspace se zřízenými rodiči a lockem. ManagedCoverage vznikla po celé obnově a readbacku byla ověřena. Samotný náhled ani nový vlastník takový doklad nemá.

Rozsah je testovací kompozice bez otevřeného editoru. V2Context obnovuje při startu vlastní hlavní žurnál, test samostatně sestavuje čtyři účastníky a otevírá jejich vyhrazený gate před použitím dat. Běžný interní editor dosud nedokládá společné zmrazení profilu, pracovní plochy a knihovny ani tuto registraci při startu. Library.lock sám na editory nestačí. Proto Prism v okně zůstává PreviewOnly, žádný persistentní doklad ani retenční oprávnění. Před povolením vyžaduje společnou registraci, freeze a test změny v editoru, shodného blobu, konfliktů a úplnou matici starších vstupů. Staré recovery důkazy nejsou uklízeny.

### FIN-7a – příkazy vlastního profilu

V2Context.ChangeManaged smí volat výhradně AutomaticBackups.MigrateManaged, RecoverCaptureAsync, RecoverRemovalAsync, ConfigureManaged, CaptureManagedAsync, RunManagedAsync, PinManaged, DecideManagedAsync, RevokeQualification, RetainManagedAsync, TransferManagedAsync, DecideExternalAsync. S trojicí z FIN-3 je to 15 přesných dvojic v BoundaryAudit. ExecuteManaged odmítá souběh, opět kontroluje grant, kořeny, recovery, stav a revizi. Pro založení vyžaduje otisk vstupní inventury a pro migraci neprázdné složky příznak fixtures. Cílem simulované kopie je pouze vlastní Archives. Žádné cesty z ovládacích prvků. Retence porovnává otisk návrhu a pod zámkem omezuje každý krok na schválené ID. Cyklus používá RunManagedAsync bez automatického mazání. Čas lze v nové syntetické instanci řídit pomocí TimeProvider.

f7a2 locked build, commands PASS přes SettingsWork od inicializace po Count, pin, další zachycení, odmítnutí bez dokladu, dvě kvalifikace Shellu, odebrání staršího, odvolání dokladu, změnu plánu, posun času, místní NeedsDecision, Acknowledge, LocalOnly a Blocked. Boundary 15/15 včetně negativní kontroly a 14 odmítnutí. Výsledek LocalOnly zatím používá obecný text, upravit ve FIN-7b. Doklady skutečné obnovy a adresáře se zbytky se uchovávají.

### FIN-7b – interní WinForms

Stránka odděluje návrh, uložené plány, inventář a příkazy. Žádné automatické zapnutí. Čtení i provedení běží přes SettingsWork, ovládací prvky sdílejí existující zákaz souběhu a zavření, zrušení je žádost. Akce vyžaduje načtení, výběr a potvrzení dopadu. Odchod, úprava návrhu i provedení výběr ruší. SampleEvidence má i značku pro restart a nenabízí správu. U kopie se odděluje potvrzení upozornění od výsledku publikace. Odmítnuté či nejisté pořízení není úspěch. Trvalé doklady jen Shell, žádný GC sidecarů. Prism v náhledu vysvětluje chybějící společnou koordinaci.

f7b3 locked Release, managed-ui, commands, boundary PASS. Skutečné okno přes inicializaci, nový i změněný plán, run-now, Count, pin/unpin, nepřítomnost odstranění bez dokladu, dvě kvalifikace, potvrzené odstranění starší, lokální simulaci a rozhodnutí. Posun hodin při publikaci vložil testovacím vlastníkem izolovanou položku. V okně Retain, plný Count, odmítnutí Reconcile, zvýšení Count, přijetí a stale výběr po cizí revizi. Prohlédnuto deset snímků f7b3-mui (Light minimum i Dark běžná velikost, 96 DPI) a vybrané f7b2-ui. Po prvním průchodu posun při potvrzení odhalí i tlačítko. Rozpočet až do limitu, migrace neprázdné V1 a všechny varianty přerušení nebyly procházeny jednotlivě v okně. Diagnostické kódy jsou místy technické. Bez důkazu fyzického vyššího DPI.

### FIN-8a – reprodukovatelný publish

SDK 10.0.405. Nad 1e9b916 zamčený restore -r win-x64 selhal NU1004 jen v Backup (rid-before.log). Vzor ImageProcessing a XmlFeeds, RuntimeIdentifiers win-x64 bez vynucení výchozího RID. Jednorázově dotnet restore src/RadimHub.Backup --force-evaluate --artifacts-path "$r/rid" --disable-build-servers. Jediný rozdíl zámku je prázdná větev net10.0/win-x64. SharpZipLib 1.4.2, jeho rozsah, contentHash i vazba na Storage jsou identické, žádná změna tranzitivního grafu ani ostatních zámků. Normální locked Release bez RID prošel (normal.log).

Pro $r = artifacts/spb-v2-07b-final v kořeni repozitáře, přesná změna tohoto commitu, výstup oddělený od runneru

```powershell
dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false --artifacts-path "$r/rid" -o "$r/candidate" -p:RestoreLockedMode=true --disable-build-servers
```

Framework-dependent Shell, samostatný XmlWorker beze změny. 253 souborů, bez test hostu a fixtures. SHA-256 manifestu candidate.sha256 045DA890C2D0CA6503C697B9DB638075F3071C1C8E1B12E6CBF3CC89656F085F, EXE 81F9C2C8D4EFEE424F8770EBC901E5E62A915A4B7A6763B3AF58CD39D05E80A3, DLL F6B5427BD17DCBC7F78C9EFE5B625F6F18522A6CF1A4A4CBB157A4B76CCBFBA3. locks.sha256 4A15847D96A0D538B13DB83034CB8C1B596AC5F7F5B2896CE1985FDE412108E1, Backup lock 0D148B9FE79695B65781626B1006D5162AE4BB76661B8E2C8DAB2D3A2D0FD72E. audit-candidate 2045 metod, 80 interních typů, 16 volání pro 15 povolených dvojic (dvě větve DecideManagedAsync), žádná nečekaná vazba. ShellBackupScheduler.CheckManagedAsync zůstává bez volajícího.

### FIN-8b – společná kvalifikace 12.–13. 12. 2026

Autorský běh nad d0a36fb2759dee678bce8403be4f105f87de5c31 bez změn produkčních zdrojů po sestavení. Během regrese přibyly jen dva cílené testovací zásahy níže, žádný se nepromítl do testovaných binárek hlavní sady. Veškeré cesty jsou relativní k artifacts/spb-v2-07b-final. Zdejší run-fin8.ps1 (SHA-256 5952B1B2052DAD8E680C4ABD245CFA1EC9E4429B953B12079C8F55F5AE68D2D9) obsahuje příkazy a filtry. Skupiny build, backup, restore, domain, lab a probe spuštěny po blocích PowerShellu, samostatné work a TEMP/TMP pro každou sadu. Pro reprodukci použít nový prázdný výstup v kvalifikovaném adresáři, nepřepisovat důkazy. Nejprve build a publish, pak testy. Přehledy logs/<skupina>/summary.txt, hash soupisu logs.sha256 32736468C96C1D9CCF4F0508C2B497767018022B53F34DD6AC83A98DD5961B90. Runtime WindowsDesktop a NETCore 10.0, nejvyšší instalovaný patch 10.0.16. Kandidát z FIN-8a vytvořen s přesným zdrojovým diffem před uložením d0a36fb, kontrola finálních DLL nad stejným výstupem.

| Rozsah | Nový výsledek |
|---|---|
| Locked Release testovacích projektů | 5 bez chyb a varování |
| Plný Backup / Restore | 32/32 a 50/50. Včetně LateCount, NotPerformed/Unused, historické revize, stropu, přerušení procesu, izolace a obnovy. |
| Compatibility | 4 skupiny PASS, pět adaptérů, Prism 1–3, Calendar 1–2, Synapse a CAL-R07/09 |
| V1 přes RadimHub.Tests.exe | --settings-composition 22/22, --settings-integration 15/15, --settings-shell 7/7 |
| Domény | Calendar Transfer 15/15, Synapse restore 10/10 a validation 5/5, Pathfinder SPB-07B 14/14, Prism SPB-07C.3 6/6 a IC-D7 P2-01 3/3 |
| --backup-v2-lab | audit-candidate, boundary, manual, draft, preview, apply, read, recovery, lifecycle, commands, managed-ui, coverage, prism-set, prism, prism-qualification, prism-crash, managed, pathfinder, ui-plain, diagnostics, visual, matrix exit 0. Space viz níže. Záporná kontrola IL i 14 odmítnutí PASS. |
| BFX7-F01 kopie Q | bfx7f01/harness/Q, findings=0 broken=0. Q08 Directory.Move se třemi variantami sdílení vrací IOException 0x80070005, IsTransient=False. Po zavření projde. UnauthorizedAccessException se stejným kódem je transient. Retry V1 beze změny. |
| R13 z final/harness/R13 | main controls failed=0, D05 0 neočekávaných. D05 R07/ManagedCoverage a R13-F06 workspace NOT RUN kvůli odebrané Create. Samostatný současný Restore QualificationIsolation prošel. F05 pouze konstruktor DriveInfo, žádná síť. |
| R13 D03 | **FAIL, exit 1**. gap-before-first-member odmítnut, reader Structure, routed UnknownFormat. Jedna odchylka OBS-R13-06. |
| Publikovaná V1 | RadimHub.Tests.exe --settings-published "$r/candidate/RadimHub.Shell.exe" "$r/work/published" 7/7 (published.log SHA-256 6CAA583C2BB829D56A8B27AF7F1E511987698EDDDFDE204EDA7B09D79490D040). Existující startup hook nastavuje izolované HubPaths před Main včetně nástupce. Replace, Merge, restart-failure, startup-recovery, startup-blocked, backup-record, startup-acl. Po průchodu shodných všech 253 souborů kandidáta. |

**Doplnění důkazů a negativní kontroly**

- logs/lab/lab-space.log exit 1 na presentation. Test předpokládal osm popisů i po zavedení devátého stavu LocalOnly. Vyžaduje teď unikátní popis každé hodnoty, žádnou záměnu za neznámou a přesné znění LocalOnly. Stejná produkční DLL, přestavěn jen test host. f8b-space a f8b-boundary PASS. Původní neúspěch zůstal uložený.
- Extra sestavení RadimHub.Backup.Tests s --managed-decisions nad stejným kódem přidává kill v BeforeMirrorDecision a MirrorDecided a pro každý dva nové čtenáře, kontrolu plánu, identity, SHA, revize a absence publikace. extra-decisions.log PASS, nepočítáno znovu do 32.
- Downgrade v paměti přes lokální downgrade/Program.cs a staré AutomaticEvidence.Unpack z INT 8ae2b65, SHA-256 DLL A6504584CF3FE13AA5AE34DB11A843C7126ADEFEDE34BD59453C18415FC102D6. První generický přepočet JSON porušil kanonický digest a odmítl jej už současný reader. Opraven pouze generátor vstupu na skutečné Pack. downgrade3.log potvrzuje, že nový reader přijal čtyři varianty a starý pouze kontrolu bez rozšíření. Samotné rozhodnutí, samotný doklad i obě pole dohromady starý odmítl. Test čtení, nikoliv spuštění starého Shellu.

**Vizuální kvalifikace** Všech 91 PNG ověřeno podle rozměrů a SHA, visual-manifest.csv SHA-256 9832847F68A206A2DAA7CF3C47BAB1B709BCD74CF31F55341817B2EC7C0D4BB2. Ve sloupci reviewed je 24 skutečně prohlédnutých výstupů nad společnou verzí, včetně všech deseti nových stavů správy. PrintWindow, Light/Dark, 690×540 i běžné okno, fyzických 96 DPI, 125/150/200 % pouze synteticky na vybraných stránkách. Fokus, scroll, dlouhý konflikt, potvrzení, stale, busy, požadavek na zrušení, rollback a blokace. Tlačítka mají při syntetickém zvětšení relativně menší text. Bez závěru o fyzickém DPI. Správa prověřena na 100 %, nikoliv každá kombinace. Více monitorů, high contrast, screen reader, fyzické vyšší DPI, hardwarové výpadky a velké/síťové testy neprovedeny. Běžná V1 navigace a ostatní moduly nebyly měněny, úplná předvydávací regrese patří 08B.

## FIN-9 – rozhodovací předání 13. 12. 2026

**Verdikt pro 07B je částečné dokončení.** Ověřené schopnosti jsou připravené k cílenému nezávislému review. V okně nelze potvrdit obnovu Prismu. Nepřipojovat k živému profilu. O dalším rozsahu rozhoduje uživatel po výsledku review.

### Revize a reprodukce

Základ [INT](BACKUP_FORMAT_V2_07B_INT.md) cebeb94. FIN-1 01da3a9, FIN-2 b65a390, FIN-3a/b/c bce5e22, aec885b, f01cf41, FIN-4 845617d, FIN-5 bd8a1e7, FIN-6a/b/c f77af86, 865e492, bbf173f, FIN-7a/b cf4fa2d, 1e9b916, FIN-8a/b d0a36fb, 96fb82a. Poslední ověřený vzdálený commit s testy je 96fb82a05845e06551eb45bbaf6a53602cb22682. FIN-9 mění pouze dokumentaci. Vlastní SHA nelze vložit do stejného commitu. Identifikuje jej první následník 96fb82a na této větvi s názvem „07B FIN-9: Record qualification boundaries and remaining release gates“. Přesný odeslaný SHA je ve výstupním reportu a lokálně v remote-final.txt, ověření přes git ls-remote origin refs/heads/feature/backup-v2 refs/heads/main.

Proti cebeb94 přibylo nebo se změnilo 29 souborů src (+1181/−55), 17 testovacích (+890/−19) a tři dokumenty. Kontrola přes git diff --stat cebeb94..HEAD. Program, ShellComposition, veřejná Settings navigace a timer beze změny. Rozšíření IVT Restore pro ImageConverter.Module je kvůli interním transakčním kontraktům, nevytváří veřejnou registraci. Rizikový rozsah zahrnuje sdílený koordinátor i novou logiku evidence. Formát archivu se neměnil. Stará značka interního kořene se neupgraduje automaticky. Při neznámé evidenci se nesmí obnovovat stará aplikace přepsáním indexu ani zahodit pending.

Na tomto stroji byly dostupné logs/fin1-* včetně obou negativních kontrol, INT logs/int7, kopie Q z bfx7f01, R13 z final a adresáře rvbfx, ruby, review-spb-v2-bfx a review-spb-v2-gate07. Žádný chybějící historický log nebyl použit jako PASS. Úplnost archivů jiných počítačů neověřena. Historická tvrzení a review Ruby platí pouze v rozsahu [FIX](BACKUP_FORMAT_V2_07B_FIX.md). Nová dynamická kontrola je autorská. Na jiném stroji nutný nový privátní kořen a sestavení. Git nepřenáší runner, binárky, snímky ani důkazy. Odstraněn jen vlastní dočasný náhledový obrázek po kontrole identity, vlastníka, cesty a jediného odkazu. Zachovat recovery, pracovní kořeny scénářů, kandidáta, runner i diagnostiku.

### Matice skutečné dosažitelnosti

Všechny kladné závěry v tabulce platí pro místní privátní syntetický profil, ověřený grant a kooperující procesy. Nezakládají ochranu proti svévolnému zápisu stejným účtem. Kombinace neuvedené jako doložené zůstávají nekvalifikované.

| Oblast | Doložený rozsah | Mez |
|---|---|---|
| Ruční export a preview | Pět adaptérů, explicitní komponenty, Synapse jen se souhlasem nad přesným snapshotem. Neschválené změny zneplatní náhled. | Úplnost jen v rozsahu adaptérů, bez externích odkazů, cache a konceptů. |
| Shell v1 | Interní Replace, oba dokumenty při kvalifikaci, restart a ověření výsledku. | Merge bez samostatného dokladu kvalifikace. |
| Pathfinder v1 | Interní Replace a Merge s konkrétním úložištěm, mutexem, stale kontrolou a testem freeze. | Bez dokumentu odmítnutí. Skutečná otevřená instance mimo rozsah. |
| Calendar v1/v2 | Kompatibilita čtení obou, aktuální v2 Merge/Replace včetně Synapse, rollback a explicitní CAL-R09. | CAL-R07 je warning. Nekvalifikuje neúplnou zálohu. Starší v1 nemá novou plnou matici UI. |
| Synapse v1 | Interní ruční Merge/Replace s vazbami katalogu a workspace, potvrzením a kontrolou změn. | Bez rozšíření managed rozsahu. |
| Prism v1/v2/v3 | Čtení podle Compat, okno pouze preview. Transakční Replace v3 o samotě se zřízenými rodiči a lockem pouze v testovacím hostu. | V1/2 a Merge v nové transakci odmítnuty. Nový kód neopravuje poškozený lokální blob. |
| Lifecycle, diagnostika | Startup recovery před editací, gate, drain, dvojí otevření, sanitizované čtení a zobrazení Blocked/Deferred. | Žádné vynucení průchodu, čtení není oprávnění k zápisu. |
| Správa, migrace | Návrh, inicializace, plán a jeho revize, ruční run-now/cyklus, přesné operace, pin, Retain/Reconcile. V1 fixtures pouze pod testovacím grantem. | V1 plán beze změny, bez produkčního plánovače. Neprázdná migrace prošla v enginu, nikoli novým průchodem celého okna. |
| Kopie | Vlastní lokální simulace. Retry, LocalOnly a Acknowledge mají oddělené důkazy. | Nejasná operace zůstane chráněná. Žádná síť. |
| Coverage a retence | Celý Shell v1 po skutečném Replace, kontrole výsledku, trvalém zápisu a opětovné validaci. Ručně potvrzený návrh nad ID a revizí. | Prism pouze v relaci. Pro další kombinace žádná persistentní autorita. Sidecary pouze inventarizovat. |
| Kandidát | Release win-x64, ověřený locked publish a izolovaný veřejný V1. | Bez distribuce, bez povolení V2. |

### Blokátory a vlastníci

1. **Prism + Restore + Shell** mají před Apply v okně prokázat jedinou registraci čtyř cílů pro plánování a startup recovery před editory. Musí zachovat izolaci i při neúplném stavu knihovny, zmrazit všechny vlastníky po celou operaci a ověřit konflikty a shodný blob. Samostatná registrace testu dnes nenahrazuje tento kontrakt. Jinak hrozí souběžná změna odkazů nebo čtení mezistavu. Minimální další změna je společná továrna účastníků v syntetické kompozici a koordinace editorů nad existujícím žurnálem. Bez nové architektury či změny archivu.
2. **Shell + Backup QA** doplní před úplným uzavřením FIN-7 průchod přes skutečný budget hold, neprázdnou migraci V1, zrušení a timeout při dlouhém I/O i opětovné otevření rozhodnutí z okna. Engine a samostatné lifecycle testy nelze zaměnit za tuto matici. Před veřejnou retencí rozhodnout dobu uchování důkazů, odvolání při změně prostředí a kvalifikaci jednotlivých dalších domén.
3. **Nezávislý kvalifikátor** posoudí novou logiku rozhodnutí, coverage a retence, inventář, hranice grantu a volání, Pathfinder a Prism včetně restartu. Nepožaduje se opakování starého BFX. **Backup a Storage** rozhodnou D03 (jednotná diagnostika) a Q08 (ohraničená klasifikace chyby). Odmítnutí vadného vstupu je zachováno.
4. **Uživatel a správce prostředí** musí samostatně schválit a vyhradit prostředí 08A. Veřejná aktivace, reálné profily, živé rozhodování či retence, 08A/08B, merge a vydání jsou samostatně NO-GO. Bez změny verzí a changelogů. Při pozdějším vydání funkcí doporučen MINOR Shellu, Backup, Restore a Prismu, pro samostatnou opravu vazby identity Pathfinderu PATCH. Při současné aktivaci nové funkce obnovy Pathfinderu MINOR. Calendar a Synapse bez změny zdrojů.

### Brány 08A a 08B – jen příprava

Navazuje [registr 06](BACKUP_FORMAT_V2_06.md), [GAP a runbook](BACKUP_FORMAT_V2_FIX.md), [R13](BACKUP_FORMAT_V2_FIX_R13.md), [Q04](BACKUP_FORMAT_V2_HOTFIX_Q04.md), [07A](BACKUP_FORMAT_V2_07A.md) a [RO](BACKUP_FORMAT_V2_07B_RO.md).

| Brána | Nový doklad a co zbývá |
|---|---|
| P-01, GAP-01/05/07 | Locked graph beze změny a autorské regrese. Nezávisle posoudit nové hranice. Původní profil parseru a podpis závislosti dle FIX. Před stabilizací uzavřít parser a limity, při změně runtime zopakovat mutace. |
| P-02/05, GAP-02/03/08 | Lokální NTFS a process kill. V 08A ověřit další svazky, velkou kolekci, síťové locky R13-F05, odpojení, kapacitu a odolnost média. Žádná generalizace z lokální simulace na SMB. |
| P-03, GAP-04 | Ověřeny konkrétní restarty a odmítnutí starým readerem. Před aktivací nezávisle ověřit závody, pending během upgrade a použití runbooku bez ztráty důkazů. |
| P-04/06 | CAL-R07/R09 a P-06 podle schválené politiky. Před veřejným použitím validace s reálným UI, opt-in a schválený bezpečný postup přechodu V1. |
| P-07, GAP-06 | Aktuální Compat a vybrané domény. Před 08B úplná matice historických payloadů a režimů po změnách adaptérů. |

Pro 08A oddělit výsledky podle sestavení, prostředí, svazku, spojení, velikosti a počtu objektů, domény/payloadu, Merge/Replace a bodu přerušení. Každá buňka vyžaduje vlastní výsledek.

- Použít znovu ověřený kandidát, vyhrazený profil a účet bez osobních dat. Místní pevný NTFS na stejném a jiném svazku, samostatné přenosné médium a zvlášť vyhrazený NAS se SMB/UNC. Známé vlastnictví, ACL, mount, 8.3, offline a stav zámků před zápisem.
- Měřit skutečný 10 GiB ZIP64 a velkou kolekci včetně restore, špičku paměti, dobu, I/O, pracovní prostor a velikosti ochranných důkazů. Předem rozpočítat zdroj, staging, cíle, ochranu, karanténu, publikaci a recovery po svazcích. Zastavit před dalším zápisem, pokud nezbývá tento rozpočet plus 2 GiB, při neznámém vlastníkovi, ztrátě identity nebo neověřeném locku. Při nejasném výsledku uchovat důkazy a nepokračovat násilím.
- Na vyhrazeném prostředí zvlášť měřit ztrátu spojení před a po potvrzení, odpojení média a řízené přerušení s dvojím restartem. Výpadek napájení vyžaduje samostatně bezpečný testovací stroj. Fyzicky ověřit DPI 100–200 %, přesuny mezi monitory, přístupnost a české texty. Před 08B schválená akceptace odchylek, úplná předvydávací regrese a samostatné rozhodnutí o verzích. Nic z těchto zkoušek 08A nebylo spuštěno.
