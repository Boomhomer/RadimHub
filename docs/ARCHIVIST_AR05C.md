# Archivist – AR-05C: Statistiky katalogu

Stav 19. 12. 2026 na větvi `feature/archivist-audit` (navazuje na `e8ef087` po dokončení a úspěšném opakovaném statickém review oprav `AR-05B-REVIEW-FIX`: `RV-01`, `RV-02`, `RV-03`).

## 1. Referenční audit (AR-05C-01)

Ověřeno přímo proti připnutému commitu PostcardCollector 1.7.0 (`fd444d55fcd99ce651bce45f0a8c3390479b8642`), soubory `src/features/stats/compute.js`, `src/features/stats/view.js` a `src/core/utils.js` (`getPostcardYearNumber`).

Rozsah funkční parity (`P-31`, `P-32`):
- **Souhrnné KPI:** celkem záznamů, města, země, štítky, typy dokumentů, prošlé poštou, klikatelné dlaždice Wishlist a Nekompletní (chybí město nebo země).
- **Kvalita a úplnost údajů:** podíly z celkového počtu záznamů (vše klikatelné při počtu > 0): Se souřadnicemi GPS, Bez souřadnic GPS, Německý název vyplněn, Chybí německý název, Bez štítků, Bez města, Bez popisu lokality, Bez období.
- **Geografie sbírky:** souhrn unikátních měst, unikátních lokalit (`location.label`) a záznamů s GPS; TOP 5 měst (klikatelné), TOP 5 zemí, ojedinělá místa (long tail) – města s 1 záznamem (klikatelné) a lokality s 1 záznamem.
- **Historie a typy dokumentů (3 záložky):**
  - *Období:* Záznamy podle období (`category`, klikatelné), Dokumenty podle typu (`documentType` / jiný nebo neuvedený, klikatelné).
  - *Roky:* pouze záznamy s přesným 4místným rokem (`^\d{4}$` po ořezu); časová období (`Před 1918`, `1918–1945`, `Po 1945` – klikatelné), TOP 12 let (klikatelné) + `Ostatní roky`, extrémy `Nejstarší` a `Nejmladší`.
  - *Pošta:* Prošlé poštou (`isPosted === true`), Neprošlé poštou (`isPosted === false`), Stav nezadán (chybějící nebo nebooleovská hodnota); při existenci dat také rozdělení podle 4místného roku odeslání (`sentDate`).
- **Štítky (2 záložky):**
  - *Analytika:* Nejčastější štítky (TOP 10, klikatelné), TOP kombinace štítků 2+ (TOP 5 dvojic, klikatelné), Osamělé štítky s 1 záznamem (TOP 10, klikatelné).
  - *Knihovna definic:* počet použitých štítků, použitých se stylem (a %), definic s ikonou a seznam nepoužitých definic stylů (do 30 položek, včetně označení neobvyklého tvaru).

## 2. Datová vrstva a 1:1 shoda s galerií (AR-05C-02)

- `src/Modules/Archivist/Archivist.Data/CatalogStats.cs`: jednoprůchodový výpočet nad `CatalogSearch.Entries` a `NativeCatalog.DescribeTags()`. Výpočet je striktně read-only (nemění katalog ani metadata), bez nového persistentního indexu, databáze či změny formátu.
- `src/Modules/Archivist/Archivist.Data/CatalogSearch.cs`: rozšířen `CatalogQuery` a `CatalogEntry` o explicitní, viditelné a samostatně odstranitelné podmínky filtrů pro všechny prokliky statistik (`GermanName`, `LocationLabel`, `HasTags`, `Tags`, `YearMin`/`YearMax`, `SingleCityOnly`).
- `CatalogIndex.Stats` v `CatalogText.cs`: líná (`Lazy<CatalogStats>`) vlastnost vázaná na konkrétní instanci `CatalogIndex`. Po každém přidání, úpravě, smazání, hromadné změně, přejmenování štítku nebo přepnutí katalogu vzniká nový `CatalogIndex`, takže statistiky jsou vždy aktuální.
- **Zamezení dvojímu započítávání:** štítky na jednom záznamu jsou před počítáním deduplikovány podle normalizovaného klíče (`Trim().ToLowerInvariant()`), města a země sdílejí stejnou normalizaci jako `CatalogSearch`.

## 3. Uživatelské rozhraní a prokliky (AR-05C-03, AR-05C-04)

- `src/Modules/Archivist/Archivist.Module/UI/StatsView.cs`: nativní WinForms stránka v designu RadimNexusu (bez WebView a bez externí grafové knihovny). Podporuje světlý i tmavý motiv, DPI škálování, responzivní 2sloupcové rozložení nad 780 px a 1sloupcové pod touto hranicí, vlastní vykreslování horizontálních pruhových grafů a čitelný stav prázdného katalogu.
- Navigace `Statistiky` (`ArchivistNavStats`) v bočním panelu `ArchivistWorkspace`.
- **Prokliky do galerie (`DrillDownFromStats`):**
  - Před přechodem na statistiky i před proklikem kontroluje `LeaveDraft()` (ochrana neuložených konceptů).
  - Resetuje předchozí filtry (se zachováním zvoleného řazení) a aplikuje odpovídající explicitní `CatalogQuery`.
  - Všechny aktivní podmínky se zobrazují jako viditelné, jednotlivě odstranitelné štítky v `ChipBar` (`FilterStrip.Label`), bez skrytého filtrování.
  - Výsledný počet záznamů v galerii odpovídá statistickému číslu přesně 1:1.

## 4. Odchylky od PostcardCollector 1.7.0

1. **Jednotná normalizace měst a štítků (1:1 shoda):** 1.7.0 v některých případech porovnával text města při seskupování jinak než ve filtru galerie. Nativní `CatalogStats` sdílí přesné normalizované klíče s `CatalogSearch`, takže proklik vždy vrátí stejný počet záznamů jako statistika.
2. **Proklik období (`category`):** Kromě typů dokumentů jsou v záložce *Období* klikatelné i řádky období, protože filtr období už v nativní galerii existuje a je viditelně odstranitelný.
3. **Ochrana proti extrémní kombinatorice štítků:** Viz [AR-05C-REVIEW-FIX (RV-01)](#8-ar-05c-review-fix--nálezy-nezávislého-review) níže – původní tiché omezení na 64 štítků bylo odstraněno a nahrazeno přesným adaptivním výpočtem bez tiché ztráty dat.
4. **Nativní desktopové UI:** Místo webového layoutu použit nativní Fluent design RadimNexusu (KPI dlaždice, karty s pruhovými grafy a přepínače záložek).

## 5. Kvalifikace, výkon a vizuální kontrola (AR-05C-05)

Všechna ověření proběhla v konfiguraci **Release** nad syntetickými daty v izolovaných profilech:

| Sada | Výsledek | Rozsah |
| --- | --- | --- |
| `RadimHub.Archivist.Tests` | **122 PASS, 0 FAIL, 0 SKIP** | Všech 5 nových sad AR-05C-02 (prázdný katalog, 1:1 shoda všech prokliků, nestandardní hodnoty & read-only invariant, aktualizace po add/edit/delete/bulk, čipy filtrů) + kompletní datová regrese AR-03 až AR-05B-REVIEW-FIX |
| `RadimHub.Tests --archivist --only=AR-05C` | **4 PASS, 0 FAIL** | Navigace, 18 prokliků a čipů, přepínání záložek a katalogů, živá aktualizace, ochrana rozpracovaného konceptu (`UnsavedDialog`), rozložení a motivy (Light/Dark, 1280×860 a 840×600), výkon 3k a 10k |
| `RadimHub.Tests --archivist --only=AR-05A-02` | **1 PASS, 0 FAIL** | Regrese vyhledávání, filtrů a čipů galerie |
| `RadimHub.Tests --archivist --only=AR-05B` | **9 PASS, 0 FAIL** | Regrese kolekcí, Wishlistu, hromadných úprav, štítků, míst, součástí a rozvržení |

### Výkon na syntetických katalozích (Release, WinForms UI end-to-end)

| Velikost katalogu | První otevření Statistik | Aktualizace po úpravě záznamu | Proklik do galerie (vč. filtru) | Přírůstek spravované paměti | Working set procesu |
| --- | --- | --- | --- | --- | --- |
| **3 000 záznamů** | 239 ms | 292 ms | 114 ms | ~36 MB | 164 MB |
| **10 000 záznamů** | 208 ms | 263 ms | 134 ms | ~77 MB | 284 MB |

Statistiky neblokují uživatelské rozhraní ani na 10 000 záznamech (celý výpočet + vykreslení trvá ~0,2 s).

### Vizuální kontrola

Z reálného Release sestavení byly pořízeny a prohlédnuty snímky ve světlém i tmavém motivu, v rozměrech `1280×860` (2sloupcové karty) i `840×600` (1sloupcové responzivní rozložení), včetně záložek *Období / Roky* a *Analytika / Knihovna definic*. Nebyly nalezeny ořezy textů, překryvy ani vady kontrastu.

## 6. Izolovaný kandidát a stav předání (AR-05C-06)

- **Spouštěč:** `artifacts/ar05c/run-candidate.cmd` (publikováno do ignorovaného `artifacts/ar05c/candidate/`, data v `artifacts/ar05c/data/`).
- **Izolační ochrana:** `ARCHIVIST_CANDIDATE` s proměnnou `RADIMHUB_AR05C_ROOT`, vlastním GUID sestavení a zámkem `.candidate.lock`. Ověřeno:
  - Spuštění bez `RADIMHUB_AR05C_ROOT`: odmítnuto (`ExitCode = 64`), bez fallbacku do `%LOCALAPPDATA%\RadimHub`.
  - Spuštění přes `RADIMHUB_AR05C_ROOT`: čistý start, restart i ukončení (`ExitCode = 0`, 6 souborů v izolované složce `artifacts/ar05c/data`).
- `artifacts/current`, `main`, produkční verze v `.csproj` ani souběžná větev Mastermindu nebyly dotčeny.

## 7. Zbývající omezení a otevřené body

- Ověřeno výhradně na syntetických datech; skutečný uživatelský katalog není převeden (ostrá migrace mimo rozsah).
- Otevřená rozhodnutí **R1** (licenční/zdrojové potvrzení), **R2** (cílové uložení médií) a **R5** (rozhodnutí k reálnému exportu a 23 nevyřešeným obrázkům) zůstávají beze změny otevřená.
- Obrázkové náhledy, mapy, tisk a Backup V2 patří do následujících neschválených etap (`AR-06A` a další).

**Autorský verdikt pro nezávislé review AR-05C:** **GO** (na syntetických datech v izolovaném kandidátu; ostrá migrace a vydání zůstávají mimo rozsah etapy).

## 8. AR-05C-REVIEW-FIX – nálezy nezávislého review

Navazuje na commit `c3c7d78ee45a9ea2f6eef687491b93798853df4c`.

### RV-01 – Nepřesné počty kombinací štítků

- **Stav:** Potvrzeno a opraveno.
- **Příčina:** Původní implementace v `CatalogStats.cs` zkracovala seznam unikátních štítků jednoho záznamu na prvních 64 položek (`Math.Min(recordTags.Count, 64)`). U záznamů s 65+ štítky mohla tiše vynechat platné dvojice za limitem, čímž mohla vzniknout odchylka od skutečného počtu výsledků galerie a zkreslení pořadí TOP 5.
- **Zvolený algoritmus (`CatalogStats.ComputeTopTagPairs`):**
  1. **Přesné prořezání frekvencí 1:** Do výpočtu dvojic vstupují pouze štítky s celkovým výskytem `>= 2` (osamělé štítky nemohou tvořit dvojici s počtem `>= 2`). Každý záznam má `TagKeys` již deduplikované podle stejné normalizace jako `CatalogSearch` (`Trim().ToLowerInvariant()`), takže každá dvojice je započítána nejvýše jednou za záznam a výsledek je nezávislý na pořadí štítků.
  2. **Strategie A (přímá akumulace s `long` klíčem):** Pro běžné a řídké katalogy (`directOps <= 2 000 000`) sčítá dvojice celočíselných ID (`((long)idA << 32) | (uint)idB`) přes `CollectionsMarshal.GetValueRefOrAddDefault`, bez alokací řetězcových n-tic.
  3. **Strategie B (bitové vektory `ulong[]` + přesný branch-and-bound):** Pro husté katalogy s vysokým počtem štítků na záznamech (`directOps > 2 000 000`) sestaví kompaktní bitsety pro aktivní záznamy, seřadí štítky sestupně podle frekvence a počítá průniky přes `BitOperations.PopCount`. Horní mez `activeFreqs[i] < minTop5` a `activeFreqs[j] < minTop5` (ostré `<`, takže všechny shody na hraně TOP 5 jsou vyhodnoceny pro deterministické české řazení) zaručuje 100% matematickou přesnost.
  4. **Omezení a bezpečnostní pojistka:** Výpočet respektuje `CancellationToken` v každém kroku. Pouze při extrémně patologickém rozdělení překračujícím rozpočet `MaxExactPairWork = 50 000 000` slovních operací nastaví `TagPairsUnavailable = true` a vrátí prázdný seznam (`TopTagPairs = []`) místo neúplných čísel; `StatsView` v takovém případě zobrazí jasné upozornění.
- **Regresní testy (Release):**
  - `RadimHub.Archivist.Tests --only=AR-05C`: **7 PASS, 0 FAIL, 0 SKIP** – včetně nových sad `AR-05C-RV-01` (záznamy s 63, 64, 65 a 80 štítky, dvojice za původním limitem 64, kombinace v běžných i rozsáhlých záznamech, duplicitní/normalizované varianty, nezávislost na pořadí štítků, TOP 5 řazení, 1:1 shoda s galerií, strategie B nad 450 × 100 štítky a `CancellationToken`).
  - `RadimHub.Tests --archivist --only=AR-05C`: **4 PASS, 0 FAIL**.

### Srovnání výkonu po opravě RV-01 (Release, UI end-to-end)

| Scénář | První otevření (před → po) | Aktualizace (před → po) | Proklik do galerie (před → po) | Paměť (managedDelta / WS) |
| --- | --- | --- | --- | --- |
| **3 000 záznamů** | 239 ms → **282 ms** | 292 ms → **337 ms** | 114 ms → **245 ms** | ~32 MB / 165 MB |
| **10 000 záznamů** | 208 ms → **318 ms** | 263 ms → **259 ms** | 134 ms → **225 ms** | ~83 MB / 302 MB |
| **Zátěž 500 záznamů × 100 štítků** *(nový, Strategie B)* | **189 ms** | – | **143 ms** *(proklik TOP dvojice 500/500)* | – |

### Doplňková autorská kontrola AR-05C

Prověřena shoda všech kliknutelných statistik s `CatalogSearch.Run`, normalizace měst/zemí/štítků, hraniční roky (`1917`/`1918`, `1945`/`1946`) a neplatné formáty let, GPS, úplnost údajů, stavy `isPosted`, použité/nepoužité definice štítků, živá aktualizace po změnách katalogu, viditelnost a odstranitelnost čipů filtrů i ochrana rozpracovaných konceptů (`LeaveDraft`). Nebyla nalezena žádná další vada.

### Aktualizovaný kandidát a verdikt pro opakované review

- Izolovaný kandidát `artifacts/ar05c/run-candidate.cmd` znovu publikován v Release win-x64, ověřen guard bez `RADIMHUB_AR05C_ROOT` (`ExitCode = 64`), start i čisté ukončení (`ExitCode = 0`).
- **Autorský verdikt pro opakované nezávislé review AR-05C:** **GO**.
