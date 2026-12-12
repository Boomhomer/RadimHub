# Backup V2 – HOTFIX-Q04: pořadí retence nezávislé na hodinách a omezené opakování po dosažení stropu

## Zadání

Zadání `SPB-V2-HOTFIX-Q04_Codex.md` schválil uživatel 12. 12. 2026. Platí stejně pro kteréhokoli implementačního agenta. Provádí ho Claude Code, který je autorem FIX-F/G, R13 i review `SPB-V2_REVIEW_FIX_R13_FINAL.md`. Vlastní testy proto nejsou nezávislým review.

Výchozí stav:

- Snapshot je `bb7c97fa03c4f220da0510282a1be94c21b2e2d2` na `feature/backup-v2`.
- Opravují se jen SPB-Q04-F02 (P1) a SPB-Q04-F01 (P2). Ostatní nálezy se pouze evidují s branami.

Zakázáno:

- veřejná aktivace, etapy 07 a 08, main, verze, vydání a `artifacts/current`;
- změna formátu archivu a manifestu;
- změna V1;
- subagenti.

Commity a push jdou jen na `feature/backup-v2` po blocích QH-A až QH-D. Výsledek je nejvýše GO k nezávislému review. To musí provést agent, který posuzované změny neimplementoval.

## QH-A – inventura a reprodukce (bb7c97f)

### Konzumenti pořadí

| Místo | Účel | Pořadí na bb7c97f | Destruktivní |
|---|---|---|---|
| `ManagedRetention.Plan` | návrh odstranění, `keep`, kandidáti Count/Bytes, globální `total` | `OrderBy(PublishedUtc).ThenBy(Id)`, `keep = LastOrDefault` | ano |
| `AutomaticBackups.RetainManagedAsync` | skutečné mazání | `Rows.First(Remove)`. Náhradu znovu vybírá `Rows.Last(...)` podle téhož pořadí | ano |
| `AutomaticBackups.CountAllows` | Count rollover při capture | jakákoli kvalifikovaná položka, bez pořadí | nepřímo (povoluje přechodnou položku) |
| `AutomaticBackups.RecordAsync` | záznam capture (běžná, recovery, cancel po intentu, Reconcile) | `PublishedUtc = now` v okamžiku záznamu, ne vzniku | — |
| `CheckManagedAsync` (mirror) | výběr až 16 přenosů | `OrderBy(PublishedUtc)` | ne (jen plánování přenosu) |
| `ManagedTests.BudgetsAndScale` | fixture retence | pořadí z `PublishedUtc` | test |

Cesty capture jsou tyto:

- `CaptureManagedAsync`: `clockDecision`, `CountAllows`, `CaptureLimit`, rezervace pod `automatic.lock` a `PublishV2Async`, potom `RecordAsync`.
- `RecoverCaptureAsync`: přerušená rezervace.
- `DecideManagedAsync(Reconcile)`: izolovaná operace se zaznamená až později, s časem rekonciliace.

Pořadí vzniku tedy nikde trvale uložené není. Čas záznamu je nástěnný čas, který se může vrátit, a u pozdní rekonciliace neodpovídá vzniku.

### Baseline reprodukce

Harness Q z review je zkopírován beze změny do `artifacts/spb-v2-hotfix-q04/harness/Q` (SHA-256 prefix `Q.cs` je `12D95BEF`, shodný s originálem). Sestaven a spuštěn na bb7c97f. Log je v `logs/qh-a-baseline-bb7c97f.log`, SHA-256 `1E497A53…F3FD`.

- **F02:** Count=2, A a B úplné a kvalifikované. Hodiny se vrátí o 365 dní, schválí se `clockDecision` a vzniknou C a další 3 kadence s pokrytím. Retence ponechá A a B a odstraní **4 ze 4 nových záloh**, každá úloha přitom hlásí `Verified`. Kontrola bez anomálie dá 0 ze 4.
- **F01:** archiv 693 B, strop plánu 346 B, 16 tiků po 15 min bez run-now. **16 skutečných volání adaptéru** a 16 plných zápisů až do stropu. `Failures=0`, `Retry=null`, NeedsDecision nepersistován. Kontrola se skutečnou chybou dá 4 volání.
- **Rozlišení:** předběžný `budget` nebo `count-limit` (limit ≤ 0 nebo Count) nedělá žádné I/O. F01 se týká jen stropu dosaženého až při zápisu (`BoundedArchive`, `exceeded`).
- **Klasifikace:** F02 je P1. Jde o porušení garance čerstvé zálohy, nikoli o ztrátu živých dat.

### Plán oprav

- **QH-B (F02):** jediná trvalá autorita pořadí, globální monotónní čítač přidělený při rezervaci capture pod `automatic.lock`. Hodnota projde rezervací, recovery, Unresolved a Reconcile beze změny. Položka bez čísla má neprokazatelné pořadí a je chráněna. Retence, výběr náhrady, mazání i `CountAllows` použijí stejné pravidlo.
- **QH-C (F01):** trvalá a omezená podmínka opakování po skutečném dosažení stropu při zápisu. Ruší ji změna plánu, větší logický prostor nebo výslovné run-now. Hard limit a rezerva 2 GiB platí dál.

## QH-B – SPB-Q04-F02: pořadí nezávislé na hodinách

### Přijatý kontrakt pořadí

- **Rozhodnutí k potvrzení uživatelem:** nástěnný čas (`PublishedUtc`, `Attempt`, `Verified`) slouží jen UI, plánování a diagnostice. O stáří při mazání nerozhoduje.
- **Jediná autorita stáří:** `Sequence`, tedy pořadí rezervace capture. Přiděluje se v `CaptureManagedAsync` pod `automatic.lock` a pod gate writeru, a to ve stejném uložení evidence, které zapisuje `ReservedCapture`. Hodnota je `LastSequence + 1`. Index si pamatuje nejvyšší přidělené číslo `LastSequence`.
  - Číslo se přidělí jen jednou a znovu se nepoužije: neprovedená, zrušená nebo izolovaná capture ho spotřebuje.
  - Číslo nikdy neklesne. Při `LastSequence = long.MaxValue` se capture odmítne ještě před rezervací (`InvalidDataException`, v běhu jako `Uncertain`).
- **Číslo se nemění na žádné cestě.** Projde `ReservedCapture` a každým `RecordAsync`:
  - běžná capture;
  - recovery přerušené rezervace;
  - zrušení po intentu, kdy rozhoduje evidence;
  - izolace do `UnresolvedOperation` (druh capture);
  - `DecideManagedAsync(Reconcile)`.

  Pozdě rekoncilovaná starší operace si tak ponechá své nižší číslo, i když ji hodiny zaznamenají později.
- **Monotónní revize evidence nestačí.** Mezi rezervací a záznamem se mění, takže pozdní záznam by dostal vyšší revizi než novější capture. Proto existuje samostatný čítač.
- **Jedna autorita pro plán i mazání** (`ManagedRetention`):
  - `Ordered` řadí podle čísla, `Held` vrací položky nevyřešených removal operací.
  - `Keep` je nejnovější úplná položka v rozsahu podle čísla. Neuplatní se jen proto, že starší položka má kvalifikační důkaz. Bez vlastního důkazu se z plánu nemaže nic.
  - `Replaceable` určuje, co smí retence odstranit.

  Tuto autoritu používají:
  - `ManagedRetention.Plan`: kandidáti Count/Bytes a globální `total` se seřazením napříč plány;
  - `RetainManagedAsync`: znovu vybírá náhradu přes `Keep`. Před mazáním pod zámkem vyžaduje, aby cíl byl `Replaceable` a měl číslo prokazatelně nižší než náhrada. Následují původní kontroly receiptu, rozsahu, identity, hashe, kvalifikace a revize indexu;
  - `CountAllows`, kde přechodná položka nad Count vznikne jen tehdy, když existuje `Replaceable` položka s pokrytím.

  Položka, která není starší než náhrada, dostane důvod `newer` a není kandidátem ani pro `total`.
- **Beze změny:** `clockDecision`, časové údaje, formát archivu, manifest, ochrany V1, pinů, lease, neúplnosti, neprokázaných a nevyřešených položek, externích závazků, rozsahu, rozpočtu a poslední ověřené náhrady. Mirror dál řadí přenosy podle času, protože jde jen o plánování přenosu, ne o mazání.

### Kompatibilita evidence

- Nová pole jsou nepovinná a při hodnotě null se vynechávají (`JsonIgnore WhenWritingNull`): `ManagedArtifact.Sequence`, `ReservedCapture.Sequence`, `UnresolvedOperation.Sequence` a `ManagedIndex.LastSequence`. Dokument bez nich má beze změny kanonický digest. Test ověřuje, že serializace neobsahuje žádné „…equence“.
- Proces před HOTFIX-Q04 má `UnmappedMemberHandling.Disallow`, takže novou evidenci odmítne. Neznámé pole testuje nová kontrola dekódování. Při odmítnutí nic nepřepisuje (SPB-09).
- **Validace čísel:**
  - každé číslo je `> 0`, nejvýše `LastSequence` a jedinečné napříč položkami, rezervovanou capture a izolovanými capture;
  - V1 položka ani removal operace číslo nemá;
  - rezervovaná capture má číslo přesně `LastSequence`, nebo nemá číslo a pak ho nemá ani index (rezervace z doby před číslováním);
  - `LastSequence` je null nebo `> 0`.

### Neznámé pořadí (konzervativní režim)

- **Které položky:** V2 položka bez čísla vznikla z rezervace před prvním očíslováním. Patří sem i starší rezervace nebo izolovaná operace dokončená až po upgradu.
- **Co platí:**
  - Taková položka je prokazatelně starší než každá očíslovaná. Mezi sebou se ale tyto položky neřadí: z času ani z pozice v poli se pořadí nedopočítává.
  - Retence ji označí důvodem `unordered` a nikdy ji neodstraní. Nebude ani náhradou ani zdrojem Count rolloveru.
  - Do Count, Bytes i celkového rozpočtu se dál počítá.
- **Kdy to znemožní rollover:** když neočíslované položky samy vyplní Count nebo rozpočet plánu.
  - Capture pak vrátí `NeedsDecision` s důvodem `count-limit` nebo `budget`.
  - Retence vrátí `Blocked` a řádky mají důvod `unordered`, takže to UI uvidí. Za úspěšnou retenci se to nehlásí.
- **Jak z toho ven:** zvýšit Count nebo rozpočet, popřípadě položku ručně připnout či odstranit mimo automatiku. Nové rozhodovací API pro mazání neočíslovaných položek se nezavádí.
- **Co se nemění:** očíslované položky se mezi sebou dál normálně rotují.
- **Dopad na uživatele:** V2 managed evidence zatím existuje jen interně a v testech. Veřejná automatika není aktivní, takže skuteční uživatelé zasaženi nejsou.

### Testy QH-B

- **Nový `Managed retention follows reservation order, not the clock (HOTFIX-Q04)`** (Backup.Tests, `ManagedOrder.cs`) se skutečnými soubory:
  - Scénář F02: Count=2, A a B. Hodiny −365 dní, schválení, C, tři kadence, druhý návrat −30 dní, schválení, dvě kadence, restart, +365 dní, dvě kadence.
  - Po každém kroku se kontroluje:
    - zůstávají přesně dvě poslední skutečné capture;
    - jejich soubory existují a SHA-256 souboru odpovídá evidenci;
    - starší soubory jsou smazané;
    - úloha vrací `Verified` a retence `Satisfied`;
    - čísla jdou souvisle 1 až N.
  - Pozdní Reconcile: starší izolovaná operace zaznamenaná až po novější capture si ponechá číslo 1. Retence s Count=1 smaže ji, ne novější capture, přestože má pozdější čas. Opakovaná recovery ani druhý Reconcile nepřidají položku ani číslo.
  - Neočíslovaná evidence: index se přepíše na místě jako dokument z doby před HOTFIX-Q04. Výsledkem je `count-limit`, `unordered`, nic se nesmaže. Po zvýšení Count se začne číslovat, očíslované položky rotují a neočíslované zůstanou.
  - Přetečení čítače: capture odmítnuta, nevznikla rezervace ani soubor.
- **`BudgetsAndScale` (čistý plán):**
  - čas a pořadí obráceně (±365 dní) i shodný čas;
  - neúplná novější položka, náhrada bez důkazu;
  - neočíslované položky, `CountAllows`;
  - celkový rozpočet napříč plány;
  - validace: duplicita, 0, záporné číslo, nad `LastSequence`, chybějící `LastSequence`, V1 a removal s číslem, nesoulad rezervace, `long.MaxValue`;
  - digest dokumentu bez čísel a odmítnutí neznámého pole.
- **Skutečné ukončení procesu** (`Managed evidence and migration restart`, body Reserved až Recorded, dva restarty): přidány kontroly čísel. Neprovedená capture spotřebuje číslo 1 bez položky. Izolovaná operace nese číslo 1. Zaznamenaná položka nese číslo 1 a nic se nepřečísluje. Po rozhodnutí `Retain` dostane další capture číslo o jedna vyšší.
- **Změněná očekávání:**
  - Fixture `BudgetsAndScale` nově nese čísla 1…N a index `LastSequence = 4096`.
    - Původní kontrakt: pořadí z `PublishedUtc`.
    - Nový kontrakt: pořadí z rezervace. Bez čísel by byly fixture správně `unordered` a nic by se nemazalo.
  - Všechna původní pozitivní i negativní tvrzení zůstávají.
- **Regrese:** nový produkční test používá nové API, a na bb7c97f se proto nepřeloží. Stejný scénář bez nového API je harness Q `Q04-R2`. Na bb7c97f dává FINDING (4/4 odstraněny), po QH-B EXPECTED se shodným výsledkem jako kontrola bez anomálie (log `qh-b-harnessQ.log`).
- **Výsledky:**

  | Sada | Výsledek |
  |---|---|
  | Backup `--managed` | 6/6 |
  | Restore `--only Managed Retention RemovalCrash QualificationIsolation` | 4/4 |
  | Settings Integration | 15/15 |
  | Harness Q | F02 EXPECTED, F01 a F03 beze změny |

## QH-C – SPB-Q04-F01: omezené čekání po dosažení stropu

### Kontrakt

- **Kdy vzniká:** jen když writer skutečně narazí na strop při zápisu (`BoundedArchive` → `exceeded`). Předběžné odmítnutí bez I/O (`limit ≤ 0` → `budget`, `count-limit`, rezerva místa) zůstává nesticky a čekání nezakládá.
- **Trvalá evidence:** `PlanProgress.Hold = BudgetHold(Until, Limit, Count)`, nepovinné pole (`JsonIgnore WhenWritingNull`). Ukládá se ve stejném uložení, které uzavírá přerušenou rezervaci (`Interrupted.Reason = "budget"`), takže přežije restart.
  - `Limit` je počet bajtů, který capture směla zapsat (`CaptureLimit` při rezervaci).
  - `Count` je počet po sobě jdoucích dosažení stropu (1–6).
- **Délka čekání:** první dosažení 60 min (doporučený pracovní kontrakt). Každé další dosažení u nezměněného plánu dobu zdvojnásobí: 120, 240, 480, 960 min, nejvýše 24 h.
  - **Zdůvodnění bezpečnější varianty:** pevných 60 min by u trvale nedostatečného rozpočtu znamenalo 24 plných zápisů denně, které nikdy neuspějí. Zdvojování omezí opakované I/O na jednotky denně a první opakování zůstává po 60 min. Strop 24 h zabraňuje nekonečnému zablokování.
- **Co se během čekání děje:** automatický běh plánu (`RunManagedAsync` bez run-now) neprovede I/O ani nezmění evidenci. Vrátí `NeedsDecision` s důvodem `budget`, tedy nikdy zelený výsledek. `Failures`, `Retry` ani příznak `NeedsDecision` v evidenci se nemění.
- **Co čekání ukončí:**
  - uplynutí `Until` (hrana: `now < Until` čeká, `now == Until` už zapisuje);
  - změna plánu (`ConfigureManaged` vytváří nový `PlanProgress` bez `Hold`);
  - více logického prostoru: `CaptureLimit` je větší než `Hold.Limit` (uvolněná rezervace, odstraněná položka, rollover);
  - výslovné run-now nebo schválené `clockDecision`;
  - zaznamenaná capture (`RecordAsync` čekání smaže).
- **Co nic neobchází:** run-now ani `clockDecision` neobchází strop writeru ani rezervu volného místa. Kontroly `CountAllows`, `CaptureLimit` a `Capacity` probíhají beze změny před každou rezervací.
- **Beze změny:**
  - zrušení (`Cancelled`) nezvyšuje `Failures` a nemá back-off; existující čekání ponechá;
  - skutečné chyby mají dál 15/30/60 min a po čtyřech `NeedsDecision`;
  - pravidla `NeedsDecision` i revizní kontrola (`policyRevision`, `clockDecision` vázané na revizi indexu);
  - formát archivu, manifest, V1.
- **Anomálie hodin:** `Hold.Until > now + 24 h + 5 min` je `ClockAnomaly`. Plán se hlásí jako `NeedsDecision/clock`, nikdy tiché zablokování. Menší návrat hodin prodlouží čekání nejvýše na tuto mez. Schválená capture založí nové čekání od opraveného času.
- **Bez automatické destruktivní retence kvůli místu** a bez zvyšování limitů.
- **Kompatibilita:** proces před HOTFIX-Q04 evidenci s `hold` odmítne (`UnmappedMemberHandling.Disallow`) a nic nepřepíše. Bez čekání se pole nezapisuje a digest se nemění.
- **Validace:** `Until` v UTC, `0 < Limit ≤ ArchiveBytes`, `1 ≤ Count ≤ 6`.

### Testy QH-C

- **Nový `Managed budget ceiling waits instead of rewriting every tick (HOTFIX-Q04)`** (Backup.Tests, `ManagedHold.cs`), simulované hodiny, počítaná volání adaptéru, malé fixture na privátním NTFS:
  - **Čistá pravidla:** eskalace 60…1440 min a strop počtu 6; hrana `Until − 1 tick` / `Until`; prostor přesně `Limit` čeká, o 1 B víc nečeká; uvolněná rezervace ukončí čekání; mez anomálie hodin přesně / +1 tick; serializace bez `hold`, kulatá cesta a odmítnutí neplatných hodnot (Limit 0 a −1, Count 0 a 7, ne-UTC, nad `ArchiveBytes`).
  - **Scénář F01:** 16 ticků po 15 min, restart (nový vlastník evidence) v 5. ticku. Zápisy jen v ticích 0, 4 a 12 (tedy 3 místo 16). V ostatních tiscích jsou evidence a výpis souborů bajtově shodné. Každý tick vrací `NeedsDecision/budget`, `Failures 0`, `Retry null`. Výsledné čekání `(start+420 min, Limit, 3)`.
  - **Hrana po restartu:** tick před `Until` bez volání, v `Until` zápis a čekání 480 min.
  - **Run-now:** zapisuje i během čekání, strop platí (žádný `.rhbackup`), `Count` roste. S nulovým volným místem je odmítnut bez volání adaptéru a beze změny evidence.
  - **Hodiny −2 dny:** `NeedsDecision/clock`, schválená capture založí čekání 24 h od opraveného času, další tick bez zápisu.
  - **Jiný plán** pokračuje podle vlastního rozvrhu. **Změna plánu** čekání zruší a další tick zapíše `Verified`.
  - **Tři zrušení po sobě:** `Failures 0`, `Retry null`, bez čekání, pak `Verified`.
  - **Čtyři skutečné chyby po čekání:** `RetryAt` 15/30/60, po čtvrté `NeedsDecision`, čekání beze změny. Další běh bez volání.
  - **Nulový rozpočet** (Bytes = velikost položky): run-now i automatický běh vrací `budget` bez volání a beze změny evidence (nesticky). **Rozpočet o 1 B:** skutečný zápis, strop, čekání `(now+60 min, 1, 1)`.
- **Existující `Ceilings`** (opakované run-now po hodině) prochází beze změny.
- **Harness Q beze změny na kódu QH-C:** F01 EXPECTED (3 volání adaptéru za 16 ticků, kontrola skutečných chyb 4 volání a `NeedsDecision`), F02 EXPECTED, F03 FINDING (mimo rozsah), 0 vad harnessu (log `qh-c-harnessQ.log`).
- **Výsledky:**

  | Sada | Výsledek |
  |---|---|
  | Backup `--managed` | 7/7 |
  | Restore `--only Managed Retention RemovalCrash QualificationIsolation` | 4/4 |
  | Settings Integration | 15/15 |
  | Harness Q | F01 a F02 EXPECTED, F03 FINDING |
## QH-D – finální ověření a report

Toto je vlastní ověření autora oprav (Claude Code), **ne nezávislé review**.

### Commity a prostředí

| Blok | Commit | Obsah |
|---|---|---|
| baseline | `bb7c97f` | FIX-R13 (R13-G) |
| QH-A | `a66afdd` | inventura, reprodukce F01/F02 |
| QH-B | `95f50fc` | F02: pořadí rezervace |
| QH-C | `18bd9e0` | F01: omezené čekání po stropu |
| QH-D | commit s touto sekcí | jen dokumentace (`docs/`), kód beze změny proti `18bd9e0` |

- Finální SHA kódu: `18bd9e0df993cbe5352219727dd28f2daa304395`. Všechny sady a harnessy níže běžely na něm a na čistém stromu (`dirty=0`). Commit QH-D mění jen dokumenty, a proto se sady po něm neopakují.
- Prostředí: Windows 11 (10.0.26300), .NET SDK 10.0.405, runtime 10.0.16, lokální NTFS, syntetické izolované profily v ignorovaném `artifacts/spb-v2-hotfix-q04/`. Žádná skutečná data ani zálohy uživatele.

### Stav nálezů

| Nález | Před (bb7c97f) | Po (18bd9e0) |
|---|---|---|
| SPB-Q04-F02 (P1) | FINDING: po schválení vrácených hodin retence odstranila 4/4 nové capture | EXPECTED: ponechány dvě poslední skutečné capture, 0/4 odstraněno, shodně s kontrolou bez anomálie |
| SPB-Q04-F01 (P2) | FINDING: 16 plných zápisů za 16 ticků po 15 min | EXPECTED: 3 zápisy (0, 60, 180 min), mezi nimi bez I/O, nikdy zelený výsledek |
| SPB-Q04-F03 (P3) | FINDING | FINDING, mimo rozsah |
| SPB-Q05-F01 (P3) | FINDING (W1, W2) | FINDING, mimo rozsah |

### Finální sady (nově naměřeno, Release)

Skript `artifacts/spb-v2-hotfix-q04/D-18bd9e0/run-final.ps1` je kopií skriptu R13-G beze změn. Používá `--artifacts-path`, `--disable-build-servers` a `RestoreLockedMode`, každá sada má vlastní TEMP, TMP a `RADIMHUB_SETTINGS_INTEGRATION_TEST_ROOT`. Souhrn `logs/summary.txt` má SHA-256 s prefixem 5ED6AAEDA17E1074.

| Sada | Výsledek | Doba |
|---|---|---|
| Backup.Tests (plná) | 27/27 | 111 s |
| Restore.Tests (plná) | 50/50 | 282 s |
| Compat | 4/4 | 13 s |
| Calendar Transfer | 15/15 | 28 s |
| Settings Integration | 15/15 | 16 s |
| Settings Shell | 7/7 | 12 s |
| Synapse XML restore | 10/10 | 21 s |
| Synapse live validation | 5/5 | 13 s |
| Shell Release build | exit 0 | – |

Backup.Tests má o dva testy víc než v R13-G, a to nové testy HOTFIX-Q04.

### Reprodukce (nově naměřeno)

- **Harness Q** (nezměněná kopie z review, `Q.cs` prefix 12D95BEF): exit 0, `findings=3 broken=0`. F01 a F02 EXPECTED, zbývají F03, Q05-W1 a Q05-W2. Log `qh-d-harnessQ-18bd9e0.log` má prefix A756A31D103D965D.
- **Harness R13-G** (kopie `artifacts/spb-v2-fix-r13/harness-G` beze změny, hash zdrojů shodný):
  - `main`: exit 0, `controls failed: 0`, F01 (reserved i write), F02, F03, F04 a F07 se nereprodukují. Prefix 3FCBB965D8043A08.
  - `d05`: 0 neočekávaných, živý koordinátor odmítnut, živý soubor zůstal `old`. Prefix 19964D57D55B51E6.
  - `d03`: exit 1, **není čistý PASS**. Jeden označený případ `gap-before-first-member` (reader Structure, směrování UnknownFormat), tedy známá odchylka OBS-R13-06. Log je bajtově shodný s R13-G (prefix 7A42ED259850761C). HOTFIX-Q04 nemění reader V2 ani směrování (`git diff bb7c97f 18bd9e0` mění jen managed evidenci, plánování a retenci).

### Nespuštěno a zbývající rizika

- Nezávislé review neproběhlo. Autor oprav ho provést nemůže.
- Nespuštěny: vizuální kontrola (žádná změna UI), testy ostatních modulů (nezávisí na managed evidenci), 08A (NAS, napájení, velké běhy) a dlouhodobý provoz automatiky.
- Starý proces s novou evidencí je ověřen jen nepřímo: test odmítnutí neznámého pole při dekódování a kontrola, že bez nových hodnot se nová pole nezapisují. Binárka před HOTFIX-Q04 proti nové evidenci spuštěna nebyla.
- Neočíslované V2 položky (z doby před QH-B) mohou zablokovat rollover, dokud uživatel nezvýší Count nebo rozpočet (viz konzervativní režim). Interní evidence V2 zatím nemá skutečné uživatele.
- Při čekání po stropu hlásí každý tick `NeedsDecision/budget`. Shell to ukazuje jako nezdařenou úlohu, stejně jako dříve, jen bez I/O.

### Brány

| Položka | Brána |
|---|---|
| HOTFIX-Q04 (F01, F02) | GO pouze k nezávislému review |
| SPB-Q04-F03 | před rozhodovacím UI 07B |
| SPB-Q05-F01 | před produkční kvalifikací |
| R13-F05 | 08A |
| SPB-V1-RENAME-TRANSIENT | před vydáním |
| D03 / OBS-R13-06 | známá odchylka, evidována |
| Veřejná aktivace V2, etapa 07 a 08, merge do `main`, verze, vydání, `artifacts/current` | NO-GO |

Verze: žádná komponenta se nevydává. Změny jsou interní na pracovní větvi a zadání vydání zakazuje.

## Stav předání

- Hotovo: QH-A (inventura, baseline), QH-B (F02), QH-C (F01) a QH-D (finální sady, harnessy, dokumentace).
- Testy: viz QH-D. Vše prošlo, D03 se známou odchylkou OBS-R13-06.
- Build: na jiném počítači je potřeba nové sestavení, `artifacts/` se nepřenáší. Výsledky jsou zapsané výše.
- **Blokace pro uživatele:** nezávislé review HOTFIX-Q04 musí provést agent, který posuzované změny neimplementoval. Claude Code je autorem FIX-F/G, R13 i HOTFIX-Q04. Do té doby nezahajovat etapu 07, neaktivovat V2 a neslučovat do `main`.