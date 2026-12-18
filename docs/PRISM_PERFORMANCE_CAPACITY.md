# Prism – Performance & Capacity (PRISM-PC)

## 1. Schválený rozsah a cíle

- **Větev:** `feature/prism-performance-capacity` (založena z `main` `76e3f22`, čistý pracovní strom).
- **Cílové verze (k vydání po závěrečném schválení):**
  - `ImageConverter.Module` (Prism): `0.9.0` → **`0.10.0`** (další minor verze dle skutečného stavu `main`).
  - Sdílené komponenty (`RadimHub.ImageProcessing`, aktuálně `0.2.0`): verzování dle `AGENTS.md` až při schváleném vydání (předpoklad `0.3.0`).
- **Bloky:** `PC-00` (výchozí měření a diagnostika), `PC-01` (rychlý start – PF-01), `PC-02` (sjednocení kapacitních limitů), `PC-03` (rozpočet prostředků, nativní konfigurace, cache a souběh), `PC-04` (diagnostika a UX), `PC-05` (cílená kvalifikace), `PC-06` (izolovaný Windows x64 kandidát a předání).
- **Mimo rozsah:** detekce duplicit, trvalá historie konverzí, nové formáty, plošný redesign, nesouvisející refaktoring; merge do `main` a aktualizace `artifacts/current` až po závěrečném souhlasu.

---

## 2. PC-00 – Výchozí měření a diagnostika (Release)

**Hostitelské prostředí:** Windows x64, 16 logických CPU, 15,93 GiB RAM (~6,85 GiB volné), disk `C:` 19,66 GiB volných (`%TEMP%`), disk `D:` 1 117,69 GiB volných.

### 2.1 Výchozí měření startu Prismu (`--prism-pc-bench`, Release, n = 5)

| Scénář | Init + Theme (medián / max) | První vykreslení (medián / max) | Celkem otevření (medián / max) | Prvky / Handle | Otevření Rozšířených / záložka Úpravy |
| --- | ---: | ---: | ---: | ---: | ---: |
| Samotný `new ConverterSettingsPanel()` | **1 549,6 ms** / 1 870,2 ms | — | — | **335 / 32** | — |
| Načtení dat (0 položek) | **2,0 ms** / 7,4 ms | — | — | — | — |
| Načtení dat (200 položek `worklist.json`) | **5,0 ms** / 24,0 ms | — | — | — | — |
| **První otevření Prismu (0 položek)** | 1 811,6 / 1 847,8 ms | 328,1 / 440,5 ms | **2 156,6 ms** / 2 252,0 ms | **409 / 90** | 466,1 ms / 167,6 ms |
| **Opakované otevření Prismu (0 položek)** | 1 700,6 / 1 978,2 ms | 357,1 / 378,6 ms | **2 042,9 ms** / 2 337,9 ms | 409 / 90 | — |
| **První otevření Prismu (200 položek)** | 1 735,8 / 1 831,2 ms | 422,3 / 458,3 ms | **2 190,0 ms** / 2 280,5 ms | **409 / 90** | 502,5 ms / 157,0 ms |
| **Opakované otevření Prismu (200 položek)** | 1 641,4 / 1 692,4 ms | 411,7 / 430,7 ms | **2 055,0 ms** / 2 115,3 ms | 409 / 90 | — |

**Zjištěné příčiny pomalého startu (PF-01):**
1. **`ConverterSettingsPanel` (~1 550 ms, ~72 % času otevření):** Při startu Prismu jsou viditelné jen 4 prvky v sidebaru (`Basic`: formát, kvalita, umístění, složka). Konstruktor však okamžitě vytváří všech 5 záložek rozšířených nastavení a všechny editory všech 7 typů kroků najednou (**335 ovládacích prvků** z 409 v celém pracovním prostoru a **32 nativních Win32 handle**).
2. **Eager připojení `_advancedHost` a rekurzivní průchody (~260 ms v `Init+Theme` + ~330–420 ms ve `FirstPaint`):** `ConverterWorkspace.InitializeLayout()` volá `WireAdvanced()` už při startu, takže `ApplyTheme()`, `EnableDrop(this)` i počáteční WinForms layout procházejí a škálují všech 335 skrytých prvků.
3. **Načítání dat (`ConverterSettingsStore` + `PrismWorklistStore`) není bottleneck:** 2,0 ms (prázdný seznam) a 5,0 ms (200 položek).

**Návrh PC-01:**
- Oddělit čistý datový stav nastavení (`ImageBatchSettings`, seznam kroků `_steps`, `_carried`) od odložených WinForms ovládacích prvků.
- Při startu vytvořit pouze 4 viditelné prvky `Basic`; `_advancedHost` (`WireAdvanced`) a záložky `ConverterSettingsPanel` stavět až při prvním `OpenAdvanced()`.
- Navíc stavět **každou záložku i každý editor typu kroku líně až při prvním zobrazení/výběru** (aby se zpoždění pouze nepřesunulo na tlačítko *Rozšířená nastavení*!).

### 2.2 Mapa stávajících limitů a rizik v `ImageProcessing` a konzumentech

| Vrstva / soubor | Současné limity a zjištění |
| --- | --- |
| `Models.cs` (`ImageProcessingLimits`) | `MaxInputBytes = 64 MiB`, `MaxOutputBytes = 128 MiB`, `MaxPixels = 32 000 000`, `MaxDimension = 16 384`, `MaxProfileBytes = 4 MiB`, `MaxMetadataBytes = 8 MiB`, `MaxContainerEntries = 4096`. |
| `Validation.cs` | `Validation.Limits` tvrdě zakazuje překročení `64 MiB / 128 MiB / 32 Mpx / 16 384 px`. `Validation.Options` má tvrdý limit `WhiteBorderTrim.Padding <= 16_384`. `Validation.Dimensions` neuvádí v chybové zprávě konkrétní rozměry ani limit. |
| `EngineRuntime.cs` | Statický `Admission = new SemaphoreSlim(2, 2)`; Magick XML policy + `ResourceLimits`: `memory = 192 MiB`, `disk = 512 MiB`, `map = 0`, `area = 32_000_000`, `width = 16_384`, `height = 16_384`, `MaxMemoryRequest = 192 MiB`, `Thread = 1`, `ListLength = 32`. Temp složka v `%TEMP%\RadimHub.ImageProcessing-*` bez kontroly volného místa na disku a bez úklidu osiřelých složek po pádu. |
| `Preflight.cs`, `RasterPreflight.cs`, `AvifPreflight.cs` | Streamované čtení a CRC bez načtení pixelů do RAM (dobré). `Preflight` kontroluje `Dimensions`, `MaxMetadataBytes`, `MaxProfileBytes`, `MaxContainerEntries`, `32` stránek/snímků. Pozor na `uint` / `int` přetečení při větších rozměrech (`32 768 × 32 768 = 1 073 741 824` > `250 Mpx`, `checked` 64bitová aritmetika pro stride, multi-frame součty a `BMP` délky `uint` na hranici 2 GiB). |
| `OwnedStreams.cs` | `WindowStream` a `LimitedOutput` používají `long` (`checked` seek), `TemporaryFile` s `FileOptions.DeleteOnClose`. `InputLease` nekóduje celý vstup do RAM (při `CanSeek` obaluje přímo stream). |
| `ImageProcessor.Conversion.cs` | `ConvertPageAsync` zapisuje výstup do `TemporaryFile`, pak kopíruje do caller streamu (bez plné kopie v RAM). Multi-frame `totalPixels` používá `long`. `EncodeToTarget` a `ImagePreviewRenderer` používají `MemoryStream` — pro velké obrazy (`ImagePreviewRenderer`) zbytečná alokace celého zakódovaného souboru v RAM! |
| `ImageEditPipeline.cs` & `ImageEditOperations.cs` | Tvrdé konstanty `16_384` v `WhiteBorderTrimOperation`, `CropOperation`, `AutoCropOperation`, `BorderOperation`, `OverlayOperation`. `BatchPlan.cs` konstruuje `new ImageProcessingLimits()` místo použití limitů procesoru. |
| `ImagePreviewRenderer.cs` | Používá stejný `_limits` jako plná konverze, `MaxDisplayPixels <= 64_000_000` (výchozí `4_000_000`), ale `ResultAsync` a `StepInputAsync` kódují celý výsledek do `MemoryStream` v RAM a poté `ToArray()`! |
| `Prism` (`ConverterProfile.cs`, `ConverterSettingsPanel*.cs`) | Tvrdé rozsahy `16_384` v validaci profilů (`ConverterProfile.cs`) i `NumericUpDown` editorech. |
| **Ostatní konzumenti (`RadimHub.ImageDownloading` / Synapse)** | `ImageDownloading` a `ImagePreview` explicitně nastavují vlastní přísnější limity (`DownloadImageProcessing.MaximumOutputBytes`, `ImagePreview`: `<= 8 MiB`, `<= 8 192 px`, `<= 16 Mpx`, `DownloadLimits`: `<= 32 MiB / 16 384 px / 32 Mpx`). Zvýšením procesového stropu v `ImageProcessing` nesmí být tyto vlastní přísnější limity nijak uvolněny! |

### 2.3 Reprodukce reprezentativních PNG (`PC-00`, Release)

*(Skutečný uživatelský soubor není k dispozici; neprohlašujeme konkrétní příčinu jeho dřívějšího selhání za prokázanou.)*

| Vzorek | Velikost souboru | Rozměry / Mpx | Výsledek před změnou (`0.2.0`) |
| --- | ---: | ---: | --- |
| Syntetický ~15 MB šumový PNG | 15,04 MiB | `2500 × 2100` (5,25 Mpx) | `Inspect` OK (750 ms), `JPEG` OK (454 ms), `PNG` OK (806 ms) |
| Syntetický 45,4 Mpx PNG | 74,27 MiB | `8256 × 5504` (45,44 Mpx) | **FAIL (4 ms)** `ResourceLimit`: *Vstupní soubor překračuje velikostní limit.* (nad 64 MiB; i při menší velikosti pod 64 MiB odmítá preflight nad 32 Mpx) |
| Široký PNG | 37,98 MiB | `17000 × 1000` (17,0 Mpx) | **FAIL (5 ms)** `ResourceLimit`: *Rozměry obrázku překračují povolený limit.* (šířka > 16 384 px) |

---

## 3. Průběžný stav bloků

| Blok | Stav | Poznámka |
| --- | --- | --- |
| PC-00 | **Hotovo** | Větev založena z `76e3f22`, naměřen Release baseline (`TotalOpen` 2 156,6 ms / 2 190,0 ms, `ConverterSettingsPanel` 1 549,6 ms / 335 prvků), zmapovány všechny limity i konzumenti, reprodukovány vzorky ~15 MB / 45,4 Mpx / 17 000 px. |
| PC-01 | **Hotovo** | `ConverterSettingsPanel` přepsán na čistý doménový stav + línou stavbu rozšířených záložek a editorů kroků (`Crop`/`AutoCrop`/`Canvas`/`Border`/`Overlay` a záložka `Grafika` až při skutečném použití) + odložené `WireAdvanced()` až při `OpenAdvanced()` + `SuspendLayout` v konstruktoru `ConverterWorkspace`. Výsledek (Release, n = 5): `new ConverterSettingsPanel()` **1 549,6 ms → 32,4 ms (−97,9 %)**, `First open (0)` **2 156,6 → 669,0 ms (−69,0 %)**, `First open (200)` **2 190,0 → 644,4 ms (−70,6 %)**, `Repeated open (0/200)` **2 042,9/2 055,0 → 611,0/625,5 ms (−70 %)**, prvky **409 → 76**, handle **90 → 60** (cíl ≥ 60 % zlepšení splněn). Cílené UI testy: `--image-redesign` `7 / 7 PASS`, `--prism-pipeline` editor `1 / 1 PASS`. |
| PC-02 | **Hotovo** | Sjednoceny konstanty `ImageProcessingLimits` (`1 GiB` vstup, `2 GiB` výstup, `250 Mpx`, `32 768 px`), `checked` 64bitová aritmetika ve validaci, preflightu i editaci, explicitní limit kodeku WebP (`16 383 px`), spooling `TemporaryFile` v `EncodeToTarget` a `ImagePreviewRenderer` (bez kopií celého souboru v RAM), oddělené limity náhledu (`ImageProcessingLimits.PreviewDefault`), zachovány přísnější limity `ImageDownloading` (Synapse). Debug `RadimHub.ImageProcessing.Tests`: **175 / 175 PASS**. |
| PC-03 | **Hotovo** | Implementován sdílený adaptivní `ResourceBudget.cs` (čtení fyzické RAM přes `GlobalMemoryStatusEx` a volného disku přes `DriveInfo`, dynamické nativní stropy `Memory` 256 MiB–4 GiB a `Disk` 256 MiB–8 GiB s 2 GiB rezervou nastavené jednou při startu bez souběžných závodů, `map=0` a bezpečnostní politika zachovány; malé operace souběžně až 2–4×, velké operace > 16 Mpx / > 64 MiB výlučně serializovány; sdíleno napříč Prism, ImageDownloading/Synapse, náhledy i `SvgRasterizer`), bezpečný úklid osiřelých cache složek s `.owner.lock`. |
| PC-04 | **Hotovo** | Přesná česká diagnostika rozlišuje limit vstupu (`1 GiB`), výstupu (`2 GiB`), jedné strany (`32 768 px`), pixelů (`250 Mpx`), limit kodeku (`WebP 16 383 px`), nedostatek RAM, nedostatek diskové cache (s 2 GiB rezervou), poškozený vstup, chybu kodeku a plný disk (`IOException`), vždy s konkrétní hodnotou, limitem a doporučením. Release `--prism-pc`: **9 / 9 PASS** (26,60 s, včetně reálných konverzí ~15 MB, 45,4 Mpx + náhled a 100,8 Mpx). |
| PC-05 | Čeká | Release kvalifikace, reálné konverze (běžný, ~15 MB, 45,4 Mpx, ~100 Mpx), syntetické 2 GiB testy, srovnání startu před/po, Synapse smoke a Backup V2 kompatibilita. |
| PC-06 | Čeká | Izolovaný Windows x64 kandidát v `artifacts/prism-pc/candidate` (`artifacts/prism-pc/data`), živý start, otevření Prismu, závěrečný report a verdikt. |
