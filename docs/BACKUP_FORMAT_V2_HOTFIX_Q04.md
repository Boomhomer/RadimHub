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
## Stav předání

- Hotovo: QH-A (inventura, baseline), QH-B (F02).
- Zbývá: QH-C (F01), QH-D (plné sady, dokumentace).
- Testy: baseline harness Q na bb7c97f, exit 0, 5 nálezů (F01, F02, F03, Q05-W1, Q05-W2), 0 vad harnessu.
- Build: na jiném počítači je potřeba nové sestavení, `artifacts/` se nepřenáší.
