# SPB-V2 – nezávislá dynamická kvalifikace 01–06 (Claude Code)

Datum: 12. 12. 2026 · Autor: Claude Code (Opus 5.5) · Závazný snapshot: `63dec8758d5a383bb12faae5fc2a2a5ff5252c27` (konec 06, `feature/backup-v2`)
Výchozí bod statického reportu: `c5beb7891de0acea1f306a7ff0ed6539ee986b6f`

**Stav:** D01 a D02 jsou hotové. D03 a D05 proběhly v rozsahu popsaném níže. Část D06 a D07 pokrylo vlastní harness R13. D04, D06 (R09, R06, R01, ACL) a D08 (velké měření) **neproběhly** a důvod je u každé položky.
**Výsledek:** 7 nových potvrzených nálezů 06 (2× P2, 5× P3), všech 7 dynamicky reprodukováno s pozitivními kontrolami. P0/P1 nejsou. Všechny nezměněné produkční sady prošly.

---

## 0. Mandát, izolace a omezení

- **Izolovaný klon:** `D:\ReviewClaude\spb-v2-dynamic`, `git clone --no-checkout` z `origin` + `checkout --detach 63dec87…`. Ověřeno: `rev-parse HEAD = 63dec8758d5a…`, `status --porcelain` prázdný před testy i po nich. Klon byl povolen až po potvrzení uživatele, první pokus zablokoval klasifikátor automatického režimu.
- **Codexův strom** `D:\Projects\RadimHub` (HEAD `c811ab9`, neuložené změny) jsem jen četl přes Git objekty (`show/diff/grep/log`). Žádný checkout, build, stash ani zápis. `git ls-remote` na konci: vzdálená větev je už na `44a0767` (pokračující opravy Codexu), můj snapshot zůstal 63dec87.
- **Build výstupy, TEMP, TMP a `RADIMHUB_SETTINGS_INTEGRATION_TEST_ROOT`:** `D:\ReviewClaude\spb-v2-dynamic\artifacts\review-spb-v2-dynamic\{<projekt>,work\<sada>,logs}`. `artifacts/` je ignorovaný (`git check-ignore` = 0). Celkem asi 1,1 GB. Klon jsem ponechal kvůli závěrečnému review na novém SHA, lze jej celý smazat.
- **Souběh s Codexem:** Codex během review sestavoval a spouštěl `artifacts/spb-v2-fix` (Restore.Tests, Compat). Všechny buildy jsem spouštěl s `--disable-build-servers` a `-p:RestoreLockedMode=true`, sdílený VBCSCompiler ani lock soubory se proto nepoužily ani nezměnily. Moje buildy Compat, Kalendar a RadimHub.Tests částečně běžely souběžně s Codexovým buildem. **Před každou testovou sadou** se čekalo na nečinný host (žádný cizí `dotnet` mimo uzly MSBuild) a ve všech logech sad je `host=idle`. Nespouštěl jsem žádný produkční ani uživatelský profil, NAS ani `artifacts/current`.
- **Chybějící příloha:** `SPB-V2_REVIEW_01-05_Claude.md` nebyla předána a na disku jsem ji nenašel. Témata 13 nálezů jsem převzal z mapy v Codexově `c811ab9:docs/BACKUP_FORMAT_V2_FIX.md` (po snapshotu) pouze jako rejstřík. Původní závažnosti jednotlivých nálezů neznám (souhrnně 5×P2 + 8×P3).

### Prostředí

| Položka | Hodnota |
|---|---|
| OS | Microsoft Windows NT 10.0.26300.0 (Windows 11 Home), pevný NTFS svazek D: (1,1 TB volno) |
| SDK / runtime | SDK 10.0.405 (instalovány i 10.0.303 a 10.0.402), runtime 10.0.16 |
| Konfigurace | Release, `--artifacts-path` per projekt, `--disable-build-servers`, `RestoreLockedMode=true` |
| SharpZipLib | 1.4.2, contentHash shodný mezi lock souborem a NuGet cache (kap. 6) |

## 1. Urgentní blok pro předání uživateli

Žádný P0/P1. Neexistuje produkční volající 06 cest: `ShellBackupScheduler.CheckManagedAsync` volají jen testy. Codexovi doporučuji před dokončením oprav zohlednit:

- **SPB-R13-F01 (P2, reprodukováno skutečným ukončením procesu):** jeden pád kdykoli během managed capture **natrvalo** zastaví capture, retenci i externí retry celého profilu a z kódu to nejde vyřešit. Codexův vlastní test (`ManagedTests.cs` ř. 178–181) toto chování vyžaduje. Při opravě R05-F02 (blok C) proto rezervaci bez intentu **uzavřít**, ne zpřísnit.
- **SPB-R13-F03 (P2, reprodukováno):** capture nehlídá počet ani bajty plánu a společný limit 32 GiB nevynucuje. Bez in-session coverage (po restartu vždy) retence nemaže, archivy rostou až k 2 GiB rezervě svazku a predikát Shellu hlásí úspěch. Zpřísnění hranice retence ve FIX-A (`c811ab9`) zužuje případy, kdy retence smí mazat, a problém tím zesiluje.

Doporučená blokace: nezapojovat managed plánovač do startupu, timeru ani UI, dokud F01 a F03 nejsou vyřešeny. Dnes je to splněno.

## 2. D02 – nezávislý build a regrese (GAP-01)

Všechny příkazy běžely v klonu na 63dec87 s TEMP/TMP v `work\<sada>`. Logy jsou v `…\logs\`.

| Příkaz / sada | Výsledek | Exit | Čas | SHA-256 logu |
|---|---|---|---|---|
| Build Backup.Tests, Restore.Tests, Compat, Kalendar.Tests, RadimHub.Tests | 0 varování, 0 chyb | 0 | 13–49 s | `build-*.log` |
| Build `src/RadimHub.Shell` Release | 0 varování, 0 chyb (aplikace nespuštěna) | 0 | – | `E1E1AA92…5A14FE9D` |
| `RadimHub.Backup.Tests <work>` (celá) | **23/23 PASS**, mutace 15 přijatých a 753 odmítnutých, „11 managed failpoints, 4 process terminations“ | 0 | 60 s | `7F664DC2…F48211F` |
| `RadimHub.Restore.Tests <work>` (**celá**, ne jen 9 z 06) | **46/46 PASS**, vč. 9 usmrcených V2 claim bodů | 0 | 253 s | `4CFDC23C…98650B34` |
| `RadimHub.Backup.Compatibility.Tests <work>` | **4/4 skupiny PASS** (managed, CAL-R07/R09, transakce + Synapse, 5 adaptérů) | 0 | 14 s | `7E7C5C6E…4188C678` |
| `RadimHub.Kalendar.Tests --restore --only 'Transfer:'` | **15/15 PASS** | 0 | 30 s | `8185D806…FD62F76C` |
| `RadimHub.Tests --settings-integration` | **15/15 PASS** | 0 | 23 s | `044A0D7E…A31E0066` |
| `RadimHub.Tests --settings-shell` | **7/7 PASS** | 0 | 18 s | `2F2B43DB…A1A2CE` |
| `RadimHub.Tests --settings-xml-restore --only 'SPB-07D.3.6\|SPB-07D.4.2'` | **10/10 PASS** | 0 | 21 s | `6C86714B…2C0DF836` |
| `RadimHub.Tests --settings-xml-live-validation --only '…'` (5 vzorů z doc 05) | **5/5 PASS** | 0 | 14 s | `F4058513…87AB22` |

Izolace ověřena před spuštěním: Backup, Restore a Compat berou pracovní kořen z argumentu. Settings sady používají `Path.GetTempPath()` nebo `RADIMHUB_SETTINGS_INTEGRATION_TEST_ROOT`. `RadimNexusTests` jen porovnává hodnotu `HubPaths.Root` a nezapisuje. UNC test v Settings Shell cílí na `\\rh-unreachable-host.invalid` (rezervovaná TLD, bez skutečného sdílení).

**Shoda s tvrzeními Codexu:** Backup 23/23, Settings 15/15 a 7/7 a Compat 4 skupiny jsou nezávisle potvrzeny. Restore je nově ověřen **celý (46/46)**, Codex v 06 uvádí jen 9 cílených případů. **Nespuštěno:** celá `RadimHub.Tests` mimo uvedené přepínače, ostatní testovací projekty (Image*, Xml*, Profiles), `--tx-large`, `--v2-benchmark large` a `--v2-04-qualify`.

## 3. D01 – stav 13 původních nálezů na 63dec87

Kód Restore, Reader a Storage cest je mezi c5beb78 a 63dec87 bajtově beze změny (`git diff --quiet` = 0 pro RestorePlanner.V2, RestoreCoordinator(.V2), DiskRestoreWorkspace, RecoveryArtifacts, CollectionSnapshot, DiskTransaction, RestoreJournal, LocalBackupFile, BackupRegistry, BinaryBackupSnapshot, ZipPreflight, DeflateMember, ManifestValidation, V2ReadRules, BackupContentReader a celé `src/Modules`).

| ID | Téma | Stav na 63dec87 | Důkaz | Závažnost |
|---|---|---|---|---|
| R01-F01 | Omise: planner vs. žurnál, Calendar | Stále dosažitelné | diff = 0 (statický) | beze změny; reprodukce neproběhla |
| R03-F01 | Část chyb převodu projde | Stále dosažitelné. Nový konzument v 06: `VerifyArtifact`, `RecordAsync`. | diff = 0 (statický) | beze změny |
| R04-F01 | Sdílená 30min lhůta přípravy a rozhodnutí | **Reprodukováno (D05):** příprava 29 min + 2 min rozhodnutí → `ApplyV2` vyhodí `InvalidOperationException` („Diskový náhled zanikl nebo vypršel“). Rozhodnutí v +29:59 → Committed, v +30:01 → odmítnuto. Živá data beze změny, bez recovery evidence, staging jen `.v2-preview.lock`. | `d05.log` | beze změny |
| R04-F02 | Staging před trvalým claim bez úklidu | **Částečně:** na JSON cestě (Notes) nezůstal po odmítnutí žádný candidate soubor. Disková cesta (kandidáti `candidate-*`) dynamicky neověřena. 06 tuto cestu používá při každé `ManagedCoverage.Qualify`. | `d05.log`, statický | beze změny |
| R05-F01 | Klasifikace výsledku publikace | **Částečně ošetřeno v 06** (managed nepoužívá `ExportV2InternalAsync`, mapuje stavy sám). **UNC dynamicky:** `new DriveInfo(GetPathRoot(@"\\host\share\…"))` → `ArgumentException` (konstruktor, bez síťového I/O). V managed cestě se stává `NeedsDecision`, v `PublishV2Async` ř. 47 ji nic nezachytí. | `r13.log` | P3 (síť až 08A) |
| R05-F02 | Po intentu a před rename `Cancelled` | Stále dosažitelné v BackupFiles.V2 ř. 98–101. **Zmírněno v 06** (Cancelled s receiptem → Uncertain), ale zmírnění vede do trvalé blokace F01. | statický + F01 | P2 přes F01 |
| R06-F01 | Revize cíle porovnávaná sama se sebou | Stále dosažitelné | diff = 0 (statický) | beze změny |
| R06-F02 | Rezervovaná jména zařízení | Stále dosažitelné v BinaryBackupSnapshot a kolekcích (statický). **Reader V2** odmítá člen `data/NUL` (D03). | diff = 0, `d03.log` | beze změny |
| R07-F01 | Velikost písmen ID | **Na JSON cestě nereprodukováno:** výběr `NOTES` se kanonizuje, Apply skončí Committed a `ManagedCoverage.Qualify` je přijme. `Notes` + `notes` → `ArgumentException` „Duplicitní výběr“. Disková cesta (`fileTargets` OrdinalIgnoreCase ř. 136) neověřena. | `d05.log` | snížit nebo upřesnit po ověření diskové cesty |
| R08-F01 | Inventář bez diskových členů | Stále dosažitelné (statický). 06 `RecoveryArtifacts` nevolá. Po V2 commitu inventář hlásí `completed-…:Completed`, ale také `restore.lock` a `active.write.lock` jako **Unclassified** (OBS). | `d05.log` | beze změny |
| R09-F01 | Blocked bez eskalace | Stále dosažitelné. 06 přidává další trvale blokované stavy (F01, F02). | statický | beze změny |
| R09-F02 | LastError vnořuje Win32Exception | Stále dosažitelné | diff = 0 | beze změny |
| R09-F03 | ACL připravené složky | Stále dosažitelné | diff = 0; reprodukce neproběhla | beze změny |

**Shrnutí:** žádný z 13 nálezů není na 63dec87 opraven. R04-F01 je nově dynamicky potvrzen. R07-F01 se na JSON cestě neprojevil. R05-F01 a R05-F02 jsou v managed cestě částečně ošetřeny. Fyzická retence 06 se **nedotýká** recovery evidence, stagingu, pending, completed ani receiptů: kandidáti pocházejí jen z `automatic-state.json` (Format 2 s plánem), cesta se odvozuje z receiptu a identita se ověřuje na handle (statický rozbor a pozitivní kontrola v R13-F02, kde se smazal jen oprávněný archiv).

### GAP-01–08 a OBS-01–06

| ID | Stav po tomto review |
|---|---|
| GAP-01 | **Uzavřen pro rozsah kap. 2** (nezávislé buildy a sady na 63dec87). Neplatí pro budoucí SHA. |
| GAP-02 | **Otevřený.** Velké měření neproběhlo (kap. 7). |
| GAP-03 | Otevřený (08A). |
| GAP-04 | **Rozšířen** o F01, F02 a migraci po ochranné kopii bez intentu. |
| GAP-05 | **Částečně uzavřen:** 21 nových ZIP fixtures (kap. 5). Deflate předčasný konec a přebytek pokrývají stávající testy. |
| GAP-06 | Částečně: `src/Modules` beze změny. `CheckSelection` vylučuje XmlFeedExplorer (Synapse) ze všech managed plánů bez ohledu na souhlas (Capture.cs ř. 18–26). Compat skupiny s Prism 1–3, Calendar 1–2 a CAL-R07/R09 prošly (kap. 2). Detailní čtení adaptérů neproběhlo. |
| GAP-07 | **Uzavřen kromě online advisory** (kap. 6). |
| GAP-08 | Otevřený (model důvěry beze změny). |
| OBS-01 | Platí a v 06 se zesiluje (každý krok retence hashuje oba archivy pod zámky, `RecordAsync` ověřuje s `CancellationToken.None`). |
| OBS-02 | **Potvrzeno dynamicky:** data descriptor flag bez descriptoru → `Structure`. |
| OBS-03–06 | Kód beze změny, nenověřováno. |

## 4. Nové nálezy etapy 06 (SPB-R13-Fnn)

Harness `artifacts/review-spb-v2-dynamic/harness/R13` je samostatný projekt (assembly name `RadimHub.Restore.Tests` kvůli InternalsVisibleTo) a odkazuje na **nezměněné** produkční projekty. Instrumentace: (a) `Checkpoint` hook (produkční interní API), (b) syntetické adaptéry `Fixture` a `Notes`, (c) `AllCoverage`/`NoCoverage` místo `ManagedCoverage` jen tam, kde je to výslovně uvedeno, (d) řízený `TimeProvider`, (e) `Available` hook pro volné místo. Skutečné `RestoreGate` v privátním kořeni. Log `r13.log` (SHA-256 `6C3AA831…CB339FB9`), runtime 10.0.16, **všechny pozitivní kontroly PASS**.

### SPB-R13-F01 – Pád během capture trvale zablokuje managed profil · **P2** · jistota vysoká · **REPRODUKOVÁNO**

- **Soubory (63dec87):** `AutomaticBackups.Capture.cs` ř. 42–52 (`RecoverCaptureAsync`), ř. 83–85 (uložení `Capture`); `BackupFiles.V2.cs` ř. 113–131, 175–178; `AutomaticBackups.Mirror.cs` ř. 22–25.
- **Call path:** `CheckManagedAsync → RunManagedAsync → RecoverCaptureAsync → ReconcileV2Async → ReadReceipt(intent)` → `FileNotFound` → `Uncertain` → návrat bez retence a externích pokusů.
- **Reprodukce:** podřízený proces se skutečně ukončí (`Process.Kill`) (a) v bodě `ManagedPoint.Reserved` a (b) uvnitř adaptéru během zápisu (staging `.radimhub-v2-{op}.archive` už existuje). Pak 3 restarty po +1, +2 a +3 dnech, poslední s `runNow`.
- **Výsledek:** obě varianty vrátí 3× `Local=[Uncertain] Retention=Blocked External=[] BlockedPlans=0`, `capture=True`, `backups=0`. `ConfigureManaged` jako cesta k vyřešení → `InvalidDataException`. Varianta (b) navíc nechá osiřelý staging. **Kontrola:** bez ukončení 2× `Verified` a 2 zálohy.
- **Očekávání:** rezervaci bez intentu receiptu a bez finálního jména lze prokazatelně uzavřít jako neprovedenou (publisher vytváří finální jméno až přejmenováním po intentu). Výjimky adaptérů F01 nespouštějí (`BackupExportException : IOException` → `Failed`). Spouštěčem je jen ukončení procesu nebo výpadek napájení.
- **Dopad:** po jediném pádu (Správce úloh, BSOD, restart kvůli aktualizacím) tiše skončí veškerá managed automatika profilu včetně retence a externích kopií. Data ohrožena nejsou, ochrana zálohou ano.
- **Doporučení:** při recovery bez intentu ověřit, že neexistuje finální jméno ani jiný artefakt operace. Vlastní staging odstranit jen přes ověřenou identitu handle. Rezervaci uzavřít jako `Failed` a započítat pokus. Kombinaci „intent bez finálního souboru“ (R05-F02) převést na explicitní `NeedsDecision` s rozhodovacím API.
- **Akceptace:** pád v `Reserved` a během zápisu adaptéru → druhý restart pokračuje v plánování, vlastní staging je pryč a cizí soubor se stejným vzorem jména zůstane.

### SPB-R13-F02 – Pád mezi smazáním a důkazem odstranění zastaví všechny capture · **P3** · jistota vysoká · **REPRODUKOVÁNO**

- **Soubory:** `AutomaticBackups.Retention.cs` ř. 75 (`DeleteOwned`) → ř. 79 (`WriteNew(...removed)`), `FinishRemoval` ř. 118, `AutomaticBackups.Mirror.cs` ř. 20–21 (časný návrat před capture).
- **Reprodukce:** výjimka vyvolaná v `ManagedPoint.Removed` simuluje ukončení po smazání a před zápisem důkazu. Odpovídá trvalému stavu po pádu: záměr uložen, soubor pryč, důkaz chybí. Následují 3 restarty po 2 h, plán je splatný (`planDue=True`), poslední s `runNow`.
- **Výsledek:** 3× `Local=[] Retention=Uncertain`, `deleting=True`, `backups=2`. **Žádný capture splatného plánu.** Shell hlásí neúspěch, stav tedy není tichý. **Kontrola:** stejný postup bez chyby → `Satisfied` a další capture `Verified`.
- **Dopad:** okno trvá jen milisekundy, ale výsledek je trvalý a bez cesty k vyřešení. Totéž platí pro migraci po ochranné kopii bez intentu (Evidence.cs ř. 135, staticky a pokryto Codexovými testy).
- **Doporučení:** oddělit blokaci retence od blokace capture. Pro stav „záměr + chybí soubor + chybí důkaz“ zavést `NeedsDecision` s rozhodovacím API. **Akceptace:** po stejném pádu capture splatného plánu pokračuje, retence zůstává blokovaná do rozhodnutí.

### SPB-R13-F03 – Limity plánu a 32 GiB capture nevynucuje, bez session coverage retence nemaže · **P2** · jistota vysoká · **REPRODUKOVÁNO**

- **Soubory:** `AutomaticBackups.Capture.cs` ř. 72–73, `ManagedRetention.cs` ř. 28–49, `ManagedCoverage.cs` (jen v paměti), `AutomaticBackups.Mirror.cs` ř. 27–29, `ShellBackupScheduler.cs` ř. 117–120 (predikát úspěchu), `AutomaticEvidence.cs` ř. 178–190 (`ValidatePlan`).
- **Reprodukce a výsledek:**
  - Plán `Count=2`, `Hours=1`, 6 hodinových kontrol bez coverage (výchozí volající) → **6 záloh**, `Retention=NotRequested`, predikát Shellu `success=True` ve všech 6 bězích.
  - Kontrola s prázdnou coverage (stav po restartu) → `Retention=Blocked`, 7 záloh.
  - **Kontrola (instrumentovaná plná coverage)** → `Satisfied`, zbudou 2 zálohy.
  - Dva plány Complete (2 × 30 GiB) přijaty: součet 60 GiB proti `TotalBudget` 32 GiB.
  - Jediná brána capture je fyzická: volné místo `ArchiveBytes + 24 MiB + 2 GiB − 1 B` → `NeedsDecision`.
- **Dopad:** v interním profilu nízký. Před 07 hrozí zaplnění disku až na 2 GiB volného místa, zatímco úloha hlásí úspěch. Trvalá neúplnost CAL-R07 s `AllowIncomplete` a externí `NeedsDecision` (OBS-R13-03) mají stejný efekt, protože `blocked` je globální.
- **Doporučení:** před capture vyžadovat proveditelný stav limitů (`součet + Maximum ≤ min(plan.Bytes, 32 GiB)` po proveditelné retenci), jinak `NeedsDecision`. `ValidatePlan` a `ConfigureManaged` mají kontrolovat součet napříč plány. `NotRequested`/`Blocked` při překročeném limitu nehlásit jako úspěch. Rozhodnout trvalý důkaz kvalifikace.
- **Akceptace:** bez coverage se capture nad limitem neprovede a stav se ohlásí. S kvalifikací retence proběhne.

### SPB-R13-F04 – Zrušení uživatelem se počítá jako selhání · **P3** · jistota vysoká · **REPRODUKOVÁNO**

- `AutomaticBackups.Capture.cs` ř. 101–105. Čtyřikrát zrušen probíhající capture (token zrušen uvnitř adaptéru) → `Cancelled/F=1 retry+15`, `F=2 +30`, `F=3 +60`, `F=4 NeedsDecision=True`.
- **Dopad:** opakované zavření aplikace během dlouhého capture plán zablokuje. **Doporučení:** `Cancelled` bez receiptu nezapočítávat do `Failures`. **Akceptace:** 4× zrušení → plán zůstane splatný.

### SPB-R13-F05 – Budoucí síťové I/O pod `automatic.lock` a RestoreGate writerem · **P3 (latentní, brána 08A)** · jistota střední

- `TransferManagedAsync` (Mirror.cs ř. 67–131) drží `PrivateBackupDirectory`, `automatic.lock` a RestoreGate writer po celou dobu `CopyV2Async`. **Deadlock nevzniká:** `automatic.lock` je neblokující, writer čeká nejvýš 5 s, exclusive 30 s (RestoreGate). Dlouhý SMB přenos ale po 30 s odmítne každou obnovu, okamžitě odmítne writery jiných procesů a V1 dostane `Busy`.
- UNC: `DriveInfo` → `ArgumentException` (dynamicky ověřeno konstruktorem) → `NeedsDecision`. Dnes je to bezpečné odmítnutí, pro 08A funkční mezera. **Doporučení 08A:** kopírovat z ověřeného čtecího handle bez držení profilu a writeru, s pevným timeoutem.

### SPB-R13-F06 – `ManagedCoverage.Qualify` nevynucuje izolovaný cíl · **P3 (latentní)** · jistota vysoká · statický

- `ManagedCoverage.cs` ř. 11–21 provede `ApplyV2` (Replace) nad libovolným předaným koordinátorem. V D05 jsem jej úspěšně zavolal nad libovolnou syntetickou složkou, `Qualify` cíl nijak nerozlišuje. **Doporučení:** typově vynutit izolovaný cíl (kořen mimo `HubPaths`) nebo kvalifikovat v samostatném procesu. **Akceptace:** koordinátor živého profilu → odmítnutí před `ApplyV2`.

### SPB-R13-F07 – Skok hodin dopředu tiše zastaví plán · **P3** · jistota vysoká · **REPRODUKOVÁNO**

- `Due` (Capture.cs ř. 111–113). Capture s časem +365 dní → `Verified`. Po korekci hodin 4 kontroly během 90 dní (poslední s `runNow`) → `Local=[]`, predikát Shellu `success=True`. Teprve když čas dosáhne uložené hodnoty, proběhne `Verified` (kontrola PASS).
- **Dopad:** tichá ztráta záloh po chybě hodin (CMOS, NTP). **Doporučení:** při uloženém čase > now + tolerance → `NeedsDecision` s viditelným důvodem. **Akceptace:** test +365 d / −365 d s `FakeTimeProvider`.

### Pozorování (nejsou vady)

- **OBS-R13-01 – hranice retence:** na 63dec87 je `keep` poslední *ověřená* úplná položka. Alespoň jedna ověřená kopie vždy zůstane. FIX-A (`c811ab9`, mimo snapshot) pravidlo zpřísňuje: je to bezpečné, ale zesiluje F03.
- **OBS-R13-02 – souběžná kontrola (dynamicky):** druhá `CheckManagedAsync` při běžícím capture **vyhodí** `IOException("Automatic backup profile is busy.")` z `RecoverCaptureAsync` mimo try. V Shellu to skončí chybou úlohy a `Uncertain`, ne stavem „Busy“. První běh doběhne `Verified`.
- **OBS-R13-03 – externí `NeedsDecision`** nemá API k resetu. Položka zůstane trvale chráněná a po delších výpadcích cíle jich přibývá.
- **OBS-R13-04 – receipty, důkazy odstranění a osiřelý staging** se nikdy neuklízejí a nejsou započteny v rozpočtu.
- **OBS-R13-05 – inventář obnovy** klasifikuje `restore.lock` a `active.write.lock` jako `Unclassified` (D05).
- **OBS-R13-06 – předpona před ZIP:** 16 bajtů před prvním členem → reader `Structure`, směrování `UnknownFormat`. Soubor je odmítnut a na V1 se nepřejde, nesedí jen kategorie.
- **Pozitivně ověřeno:** V1 odmítá evidenci v2 (staticky; Codexovy testy PASS v mém běhu). Starý managed proces odmítá zápis (`Save` kontroluje Revision a Self). Migrace nedomýšlí čas ani úplnost. Pin a lease jsou serializovány. Kandidát se maže pod handle s identitou. Externí závazek chrání zdroj. Synapse je z managed plánů vyloučen.

## 5. D03 – ZIP/Deflate a hranice payloadu (GAP-05)

Existující `V2ReaderTests.Structure` pokrývá limity, časové razítko, neplatné UTF-8 manifestu, duplicitní klíč, chybějící položku, SHA a velikost, path traversal, CRC (centrální i lokální), překryv, nepodporovanou metodu, offsety ZIP64 (±max), Deflate −1/+1 bajt, podvržené kratší size, zrušení a 768 náhodných bitflipů. **Doplněno** 24 případů (`d03.log`, SHA-256 `7A42ED25…0FA3351`). Každý byl čten přímo `V2Reader.VerifyAsync` i směrováním `BackupEngine.ReadInternalAsync` (kontrola, že se nepřejde na V1):

| Případ | Reader | Směrování |
|---|---|---|
| 3 pozitivní kontroly (výběr Alpha, Beta, bez výběru) | ACCEPTED | ACCEPTED |
| EOCD počet položek, číslo disku, velikost CD −1, komentář 5 B, bajt za EOCD | Structure | Structure |
| mezera mezi členy | Structure | Structure |
| mezera před prvním členem | Structure | **UnknownFormat** (OBS-R13-06) |
| neznámé lokální a centrální extra pole, descriptor flag bez descriptoru, rozdílné lokální a centrální jméno, velikost 0xFFFFFFFF bez ZIP64 | Structure | Structure |
| neodkazovaný člen, duplicitní jméno, varianta velikosti písmen, zpětné lomítko, koncová tečka, `data/NUL`, neplatné UTF-8 jméno s bitem 11 | Structure | Structure |
| SHA nebo CRC **nevybraného** payloadu | Integrity | Integrity |

Žádné přijetí poškozeného archivu, žádný přechod na V1 a žádná neklasifikovaná výjimka. Nebylo testováno: skutečné ZIP64 s položkou > 4 GiB (D08).

## 6. GAP-07 – SharpZipLib

Lock soubor @63dec87: `SharpZipLib` Direct `[1.4.2, 1.4.2]`, contentHash `yjj+3zgz…JmTLe973A==`. NuGet cache: `.nupkg.metadata` contentHash **shodný**, zdroj nuget.org, `.signature.p7s` přítomen, `.nupkg.sha512` odpovídá SHA-512 souboru. nuspec: 1.4.2, licence MIT, repozitář icsharpcode/SharpZipLib, commit `33f64eb0…5aba553`. Backup používá jen `Zip.Compression.Inflater` a `Checksum.Crc32`, ZIP parser je vlastní. Známé CVE z roku 2021 (Tar/ZipFile, opraveny v 1.3.3) se týkají jiných API. **Aktuální advisory online neověřeny.**

## 7. Neprovedené části a připravené kroky

| Blok | Stav | Důvod a další krok |
|---|---|---|
| D04 R05 (neplatné jméno, prázdné operation ID, nepodporovaný cíl, cancel po intentu, kolize, opakovaná rekonciliace) | Neprovedeno samostatně | Codexova sada „V2 publication: 11 managed failpoints, 4 process terminations…“ v mém běhu prošla. Samostatná reprodukce T-R05 chybí, protože text reportu nebyl k dispozici. UNC ověřeno (kap. 4, F05). |
| D06 T-R09-01/02, T-R06-01, R01-F01, R09-F03 ACL | Neprovedeno | Vyžaduje diskové a kolekční cíle. Codexovy sady Collection, CollectionCrash a Mixed v mém běhu prošly (Restore 46/46), mimo nezávislou reprodukci. |
| D05 disková cesta (R04-F02, R07-F01, R08-F01) | Neprovedeno | Ověřena jen JSON cesta Notes. |
| D07 hardlink, reparse a výměna rodiče při odstranění | Neprovedeno samostatně | Codexovy testy Retention a RemovalCrash prošly v rámci Restore 46/46. |
| D08 velké měření (GAP-02) | **Neprovedeno** | Codex během review aktivně sestavoval a testoval, výhradní měřicí okno nebylo potvrzeno. Odhad špičky pro položku 4,5 GiB: zdroj + archiv + původní stav + staging + kandidát + ochranná kopie + recovery ≈ 31,5 GiB, s rezervou ≈ 42 GiB. Svazek D vyhovuje, C (20,6 GB) ne. Stop podmínka: < 60 GiB volna před startem, < 10 GiB během běhu. Příkazy: `RadimHub.Restore.Tests.dll <work> --tx-large`, `RadimHub.Backup.Tests.dll <work> --v2-benchmark large`, `RadimHub.Restore.Tests.dll <work> --v2-04-qualify`, měřit RSS, wall a CPU a diskovou špičku. |

## 8. Rizika P-01–P-07

| Riziko | Nový nezávislý důkaz |
|---|---|
| P-01 parser | D03: 21 adversariálních fixtures odmítnuto se správnou kategorií, Backup 23/23 |
| P-02 storage/ACL | jen testy Codexu v mém běhu, ACL R09-F03 neověřeno |
| P-03 restore závody | Restore 46/46, zámky bez cyklu, R04-F01 reprodukováno, F06 |
| P-04 CAL-R07 | Compat skupina „CAL-R07 cadence with and without consent“ PASS; úzké povolení (Capture.cs ř. 134–137) |
| P-05 publikace/NAS | UNC → `ArgumentException`/`NeedsDecision`, F05 |
| P-06 interní politika | **F01, F02, F03, F04, F07 reprodukovány** |
| P-07 adaptéry | Compat 4/4, `src/Modules` beze změny |

## 9. Verdikty

- **Interní správnost 01–06:** integrita dat bez vady, fail-closed chování je nezávisle potvrzeno. Dostupnost a provoz ale vady mají: F01 a F03 (P2), F02, F04 a F07 (P3), vše reprodukováno. 11 původních nálezů zůstává dosažitelných, R04-F01 je dynamicky potvrzen.
- **Bezpečnost pokračujících oprav Codexu:** pokračování je bezpečné. Do bloků A a C zahrnout F01 a F03 a pozor, aby FIX-A nezhoršil F03.
- **Připravenost 07:** **CONDITIONAL / NOT READY**, dokud nebudou vyřešeny F01 a F03, rozhodnut trvalý důkaz kvalifikace, doplněna rozhodovací API pro blokované stavy (GAP-04) a proveden D08.
- **Veřejná aktivace:** **NO-GO.**
- **Závěrečné review na novém SHA má ověřit:** sady z kap. 2 (příkazy v kap. 10), harness R13 (F01 až F07 musí přejít do NOT REPRODUCED a kontroly zůstat PASS), D03 fixtures, diskové cesty R04-F02, R07-F01 a R08-F01, D06 transakční reprodukce a D08 velké měření ve výhradním okně.

## 10. Reprodukce

```powershell
$repo='D:\ReviewClaude\spb-v2-dynamic'; Set-Location $repo   # HEAD 63dec87, čistý strom
$base="$repo\artifacts\review-spb-v2-dynamic"
dotnet build tests/<P>/<P>.csproj -c Release --artifacts-path "$base/<P>" --disable-build-servers -p:RestoreLockedMode=true
$env:TEMP="$base\work\<sada>"; $env:TMP=$env:TEMP; $env:RADIMHUB_SETTINGS_INTEGRATION_TEST_ROOT=$env:TEMP
dotnet "$base/<P>/bin/<P>/release/<P>.dll" <work | přepínače z kap. 2>
dotnet build "$base/harness/R13/R13.csproj" -c Release --artifacts-path "$base/R13" --disable-build-servers
dotnet "$base/R13/bin/R13/release/RadimHub.Restore.Tests.dll" <work>          # F01–F07, OBS-02, UNC
dotnet "$base/R13/bin/R13/release/RadimHub.Restore.Tests.dll" <work> --d03    # ZIP fixtures
dotnet "$base/R13/bin/R13/release/RadimHub.Restore.Tests.dll" <work> --d05    # expirace a výběr
```

Produkční kód, schéma, verze, merge, push ani aktivace se neměnily. Sledované soubory klonu zůstaly beze změny (`git status --porcelain` prázdný).
