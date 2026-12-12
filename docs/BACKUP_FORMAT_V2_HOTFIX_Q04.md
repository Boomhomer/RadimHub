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

## Stav předání

- Hotovo: QH-A (inventura, baseline).
- Zbývá: QH-B, QH-C, QH-D.
- Testy: baseline harness Q na bb7c97f, exit 0, 5 nálezů (F01, F02, F03, Q05-W1, Q05-W2), 0 vad harnessu.
- Build: na jiném počítači je potřeba nové sestavení, `artifacts/` se nepřenáší.
