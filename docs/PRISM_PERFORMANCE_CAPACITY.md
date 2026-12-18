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
| PC-05 | **Hotovo** | Kompletní cílená Release kvalifikace splněna (celkem ~4 min 10 s čistého času testů mimo sestavení): `ImageProcessing.Tests` **180 / 180**, `--prism-pc` **9 / 9** (běžný, ~15 MB, 45,4 Mpx + náhled, 100,8 Mpx, syntetické 2 GiB/1 GiB hranice, simulovaný nedostatek RAM/disku, souběh, úklid), `ImageDownloading.Tests` (Synapse smoke) **8 / 8**, `ImageBatch.Tests` **91 / 91**, `RadimHub.Tests --prism-pipeline` (profily v2, Backup V2) **9 / 9**, `--image-redesign` (motivy, malé okno, klávesnice, screenshoty) **9 / 9**, `--prism-pc-bench` **−61,2 % až −71,9 %** otevření Prismu. |
| PC-06 | **Hotovo** | Publikován izolovaný Windows x64 kandidát do `artifacts/prism-pc/candidate` (`-p:PrismCandidate=true`, profil `artifacts/prism-pc/data`, spouštěč `artifacts/prism-pc/run-candidate.cmd`), ověřena ochrana ostrého profilu (`exit=64` bez `RADIMHUB_PRISM_PC_ROOT`), živý start (2 739 ms), živé otevření Prismu (843 ms) a čisté ukončení (`exit=0`); ostrý profil ani `artifacts/current` nebyly dotčeny. |

---

## 4. PC-05 – Cílená Release kvalifikace a měření před / po

### 4.1 Srovnání startu Prismu před / po (`--prism-pc-bench`, Release, n = 5)

| Scénář | Před (`PC-00`, medián / max) | Po (`PC-05`, medián / max) | Změna mediánu | Prvky / Handle (před → po) |
| --- | ---: | ---: | ---: | ---: |
| `new ConverterSettingsPanel()` | 1 549,6 / 1 870,2 ms | **52,6** / 344,9 ms | **−96,6 %** | 335 / 32 → **10 / 2** |
| Načtení dat (0 položek) | 2,0 / 7,4 ms | **2,1** / 5,7 ms | +5,0 % | — |
| Načtení dat (200 položek) | 5,0 / 24,0 ms | **5,3** / 23,8 ms | +6,0 % | — |
| **První otevření (0 položek)** | 2 156,6 / 2 252,0 ms | **649,2** / 864,1 ms | **−69,9 %** | 409 / 90 → **76 / 60** |
| **Opakované otevření (0 položek)** | 2 042,9 / 2 337,9 ms | **793,6** / 1 022,4 ms | **−61,2 %** | 409 / 90 → **76 / 60** |
| **První otevření (200 položek)** | 2 190,0 / 2 280,5 ms | **614,8** / 1 261,3 ms | **−71,9 %** | 409 / 90 → **76 / 60** |
| **Opakované otevření (200 položek)** | 2 055,0 / 2 115,3 ms | **595,2** / 740,4 ms | **−71,0 %** | 409 / 90 → **76 / 60** |
| První otevření *Rozšířených nastavení* (0 / 200) | 466,1 / 502,5 ms | **794,4 / 654,8 ms** | +152 až +328 ms | líná stavba 4 záložek |
| První přepnutí na záložku *Úpravy obrazu* (0 / 200) | 167,6 / 157,0 ms | **120,3 / 99,2 ms** | **−28,2 % až −36,8 %** | 5 těžkých editorů + `Grafika` až při výběru |

- **Vyhodnocení cíle PC-01:** Cíl *první použitelná plocha do 500 ms nebo alespoň 60% zlepšení proti výchozímu mediánu* je **splněn** ve všech 4 scénářích otevření (**−61,2 % až −71,9 %**; `Init+Theme` klesl z ~1 736–1 812 ms na ~222–310 ms, zbytek tvoří samotný WinForms první layout/paint `MainForm` + `VirtualListView` + prázdný náhled ~367–464 ms). Zpoždění se nepřesunulo do nepoužitelného editoru: první otevření *Rozšířených nastavení* přibralo pouze ~152–328 ms oproti ~1 500 ms ušetřeným při každém startu Prismu a přepnutí na záložku *Úpravy obrazu* se zrychlilo.

### 4.2 Reálné konverze, špička paměti a disková cache (`--prism-pc` & `--prism-pc-bench`, Release)

| Vzorek | Vstup | JPEG výstup | PNG výstup (alfa zachována) | Náhled (`PreviewDefault`) | Špička `WorkingSet` | Zbylé temp / cache soubory | Originál (SHA-256) |
| --- | --- | ---: | ---: | ---: | ---: | ---: | --- |
| Běžný PNG (`800 × 600` RGBA) | 0,48 Mpx | 86 ms | 41 ms (průhlednost ověřena) | — | 52 MiB | 0 | neporušen |
| ~15 MB PNG (`2500 × 2100`, 5,25 Mpx) | 15,03–15,04 MiB | 320–400 ms | 811–825 ms | — | 110 MiB | 0 | neporušen |
| 45,4 Mpx PNG (`8256 × 5504` RGBA) | 74,27 MiB (bench) / alfa RGBA (`--prism-pc`) | 1 679–2 710 ms | 2 155–2 439 ms (průhlednost ověřena) | `8256×5504 → 2448×1632` (≤ 4 Mpx) za **4 142 ms** | 687 MiB | 0 | neporušen |
| Široký PNG (`17000 × 1000`, 17,0 Mpx) | 37,98 MiB | 688 ms | 1 033 ms | — | — | 0 | neporušen |
| Velký 100,8 Mpx PNG (`12000 × 8400`) | 100,8 Mpx | 2 849 ms | 4 608 ms | — | 1 139 MiB | 0 | neporušen |

### 4.3 Přehled cílených Release testů (`PC-05`)

| Sada / příkaz | Výsledek | Čas | Ověřený rozsah |
| --- | --- | ---: | --- |
| `RadimHub.ImageProcessing.Tests.exe` | **180 / 180 PASS** | 7,08 s | Preflight, 7×7 konverzní matice, TIFF multi-page, XMP, atomická publikace, hardlink/ACL, zrušení, PC-02/03/04 jednotkové a hraniční testy |
| `RadimHub.ImageProcessing.Tests.exe --prism-pc` | **9 / 9 PASS** | 26,60 s | Reálné konverze (běžný, ~15 MB, 45,4 Mpx + náhled, 100,8 Mpx), syntetické 2 GiB/1 GiB hranice bez fyzických 2GiB souborů, WebP 16 383 px, BMP `int.MinValue`, adaptivní souběh/serializace, simulovaný nedostatek RAM/disku, úklid osiřelých cache složek |
| `RadimHub.ImageDownloading.Tests.exe --checks-only` | **8 / 8 PASS** | 8,55 s | **Synapse smoke:** formáty, SVG, síťová politika a přísnější `DownloadLimits` (64 MiB / 32 MiB / 16 384 px / 32 Mpx), G6.1/G6.2 konverze |
| `RadimHub.ImageBatch.Tests.exe` (default) | **42 / 42 PASS** | 33,82 s | C1/C2/C3 dávkový engine, NTFS piny, kolize, transakční rollback, zrušení, stress 2000 souborů |
| `RadimHub.ImageBatch.Tests.exe --icb-pipeline` | **3 / 3 PASS** | 1,62 s | Pipeline úprav, determinismus, odmítnutí nadlimitního mezivýsledku (aktualizováno na 36 000 × 24 000 px) |
| `RadimHub.ImageBatch.Tests.exe --icc` | **19 / 19 PASS** | 4,87 s | Geometrie, filtry, ruční/auto ořez, plátno, okraje, odmítnutí nadlimitního rozměru (aktualizováno nad 32 768 px) |
| `RadimHub.ImageBatch.Tests.exe --icd` | **23 / 23 PASS** | 10,57 s | Grafické překryvy (overlay), cílová velikost (binary search), sdílené assety (aktualizován strop 32 768 px) |
| `RadimHub.ImageBatch.Tests.exe --ice-preview` | **4 / 4 PASS** | 3,55 s | Přesný/rychlý náhled, shoda s dávkou, sdílený rozpočet souběžných náhledů a dávky |
| `RadimHub.Tests.exe --prism-pc-bench` | **PASS** | 40,19 s | Finální měření startu po PC-01 (0 a 200 položek, 1. a opakované otevření) + reprodukce ~15 MB / 45,4 Mpx / 17 000 px |
| `RadimHub.Tests.exe --prism-pipeline` | **9 / 9 PASS** | 3,14 s | Profily v2, upgrade v1→v2, **Backup V2** payload v2 + obnova v1 záloh, editor kroků, dávka s vlastním pořadím |
| `RadimHub.Tests.exe --image-redesign` (cílená + screenshoty) | **9 / 9 PASS** | 93,42 s + 16,18 s | Základní/rozšířená nastavení, formáty, klávesnice, oba motivy při 100–200 % měřítku, malé/minimální okno, živé screenshoty |

- **Vizuální kontrola UI (`artifacts/prism-pc/screenshots/`):** Zkontrolovány vygenerované snímky `basic-dark.png`, `basic-light.png`, `advanced-1-dark.png`, `advanced-2-dark.png`, `advanced-4-light.png`, `advanced-5-light.png` a `minimum.png` — oba motivy, všechny líně stavěné záložky (*Formát a kvalita*, *Úpravy obrazu*, *Výstup*, *Grafika*) i minimální okno jsou čitelné, bez ořezů a s korektním kontrastem.
- **Úpravy stávajících testů při zvýšení limitů / líné inicializaci (4 testy v `ImageBatch.Tests`, 2 v `ImageRedesignTests`):** `IcbPipelineTests.cs` (`Percent = 4000` bylo 96 Mpx < 250 Mpx → `12000`), `IccGeometryTests.cs` (`200 × 100 = 20 000 px` < 32 768 px → `400 × 100`), `IccOperationTests.cs` (`20_000` → `DefaultMaxDimension + 1`), `IcdOverlayTests.cs` (`16_385` → `DefaultMaxDimension + 1`), `ImageRedesignTests.cs` (`OutputRestart` a `Screenshots` upravovaly skryté pokročilé prvky před otevřením *Rozšířených nastavení* → přesunuto do `Edit(s, ...)`). Žádná produkční regrese nebyla nalezena.

---

## 5. Skutečné limity, rozpočet prostředků a odchylky od zadání

### 5.1 Porovnání limitů

| Parametr | Dosavadní strop (`0.2.0`) | Cíl zadání | Skutečně implementováno (`PRISM-PC`) | Poznámka / omezení |
| --- | --- | --- | --- | --- |
| Vstup (`MaxInputBytes`) | 64 MiB | 1 GiB | **1 GiB** (`1 073 741 824 B`) | Kontrolovaná 64bitová aritmetika, streaming preflight před alokací |
| Výstup (`MaxOutputBytes`) | 128 MiB | 2 GiB | **2 GiB** (`2 147 483 648 B`) | `TemporaryFile` spooling bez RAM kopií, `LimitedOutput` (`long`) |
| Pixely (`MaxPixels`) | 32 000 000 | 250 000 000 | **250 000 000 px** (250 Mpx) | Platí i pro mezivýsledky pipeline a součet stránek/snímků |
| Jedna strana (`MaxDimension`) | 16 384 px | 32 768 px | **32 768 px** (obecně) / **16 383 px** pro **WebP** | Kodekový limit VP8/libwebp (14bitový rozměr) vynucen před kódováním s explicitní českou diagnostikou |
| Nativní paměť / alokace | 192 MiB | bezpečný dynamický rozpočet | **256 MiB – 4 GiB** (`min(50 % dostupné RAM, 40 % fyzické RAM, 4 GiB)`) | Nastaveno jednou při startu (`ResourceLimits` + XML policy), bez souběžných závodů; `map = 0` a bezpečnostní politika zachovány |
| Disková cache | 512 MiB | až 8 GiB dle volného místa | **256 MiB – 8 GiB** s **2 GiB rezervou** volného místa | Vlastní dočasný kořen pod `%TEMP%`, `.owner.lock` + úklid osiřelých složek mrtvých PID |
| Souběh | pevný `SemaphoreSlim(2)` | adaptivní | **Malé operace (≤ 16 Mpx a ≤ 64 MiB): `2–4`** (`Clamp(CPU/2, 2, 4)`); **Velké operace (> 16 Mpx nebo > 64 MiB): výlučně serializovány (1)** | Atomická FIFO rezervace RAM + disk napříč všemi konzumenty (Prism, náhledy, `SvgRasterizer`, Synapse) |
| Nativní vlákna ImageMagick | 1 | měnit jen dle měření | **1** (beze změny) | Reálné konverze 45,4 Mpx (~1,7–2,4 s) a 100,8 Mpx (~2,8–4,6 s) jsou rychlé bez navyšování špičky paměti |
| Limity náhledu (`PreviewDefault`) | shodné s plnou konverzí | oddělené | **512 MiB vstup / 256 MiB výstup / 100 Mpx / 32 768 px**, zobrazení ≤ 4 Mpx | `TemporaryFile` spooling místo `MemoryStream` |
| Limity Synapse (`ImageDownloading`) | 64 MiB / 32 MiB / 16 384 px / 32 Mpx | zachovat přísnější | **Zachováno beze změny** (`DownloadLimits` v `DownloadImageProcessing.cs`) | Ověřeno sadou `RadimHub.ImageDownloading.Tests --checks-only` |

### 5.2 Odchylky a poznámky nad rámec zadání
- **Kandidátní izolace v `RadimHub.Shell` (`PrismCandidate.cs`):** Přidán izolovaný podmíněný guard `#if PRISM_PC_CANDIDATE` (stejný vzor jako `CalendarCandidate.cs`), který je při běžném produkčním sestavení zcela vyloučen z kompilace a nemění chování ani verzi Shellu (`0.13.0`).
- **Strop cílové velikosti v UI Prismu:** Horní mez `NumericUpDown` pro cílovou velikost zvýšena na `2 147 483,648 kB` (2 GiB) a strop rozměrů v `ConverterProfile.cs` a editorech na `32 768 px` v souladu s `ImageProcessingLimits`.
- **Ochrana proti dekompresním bombám, metadatům, profilům, počtu snímků a formátům:** Zachováno beze změny (`MaxProfileBytes = 4 MiB`, `MaxMetadataBytes = 8 MiB`, `MaxContainerEntries = 4096`, `ListLength = 32`, `map = 0`, zakázané delegáty/filtry/`@*`, BMP `int.MinValue` ochrana).

---

## 6. PC-06 – Izolovaný Windows x64 kandidát a ověření

- **Cesta ke kandidátu:** `D:\Projects\RadimHub\artifacts\prism-pc\candidate\RadimHub.Shell.exe`
- **Bezpečný spouštěč:** `D:\Projects\RadimHub\artifacts\prism-pc\run-candidate.cmd`
- **Izolovaný datový profil:** `D:\Projects\RadimHub\artifacts\prism-pc\data`
- **Publikace:** `dotnet publish src/RadimHub.Shell/RadimHub.Shell.csproj -c Release -r win-x64 --self-contained true -p:PrismCandidate=true -o artifacts/prism-pc/candidate` — **OK (38,29 s, 0 chyb, 0 upozornění)**.
- **Ověření kandidáta:**
  1. **Ochrana ostrého profilu bez proměnné `RADIMHUB_PRISM_PC_ROOT`:** Spuštění `RadimHub.Shell.exe` přímo bez proměnné prostředí okamžitě odmítnuto s **`ExitCode = 64`**.
  2. **Živý start s izolovaným profilem:** Okno `RadimNexus · PRISM-PC · izolovaný profil` (PID `22244`) zobrazeno za **2 739 ms**.
  3. **Živé otevření modulu Prism (UI Automation):** Kliknutí na dlaždici `Otevřít Prism` (`CardImageConverter`) zobrazilo pracovní plochu Prismu (`Spustit konverzi`) v studeném self-contained procesu za **843 ms**.
  4. **Čisté ukončení:** `CloseMainWindow = True`, **`ExitCode = 0`**, 0 zbývajících procesů.
  5. **Integrita izolace:** V `artifacts/prism-pc/data` zapsány výhradně soubory kandidáta (`.candidate.lock`, `Recovery\restore.lock`, `Shell\settings.json`, `Shell\settings.json.write.lock`). Ostrý profil `%LOCALAPPDATA%\RadimHub` (`count=3, maxUtc=2026-12-13T16:21:29.9760160Z`) i `artifacts/current\RadimHub.Shell.exe` (`2026-12-18T19:27:13.5767065Z`) zůstaly před i po ověření beze změny.

---

## 7. Rizika, verze a závěrečný verdikt

### 7.1 Rizika a omezení
1. **Původní uživatelský ~15 MB PNG soubor nebyl k dispozici:** Reprezentativní ~15 MB PNG (5,25 Mpx), 45,4 Mpx PNG (`8256 × 5504`, 74,27 MiB) i 100,8 Mpx PNG (`12000 × 8400`) byly úspěšně ověřeny na syntetických vzorcích; konkrétní příčina dřívějšího selhání původního uživatelského souboru není prohlašována za prokázanou.
2. **Paměťová špička u extrémně velkých snímků:** Konverze 100,8 Mpx PNG dosáhla špičky ~1 139 MiB `WorkingSet`; na strojích s nižší dostupnou RAM operaci bezpečně omezí nebo odmítne dynamický `ResourceBudget` s jasnou českou diagnostikou místo pádu procesu.
3. **Nezávislé review a plná regrese:** Veškeré testy provedl autor etapy (nejde o nezávislé review). Plná mezimodulová regrese RadimHubu nebyla v této kandidátní etapě spuštěna dle zadání; o jejím provedení či výjimce rozhodne uživatel při schválení produkčního vydání.

### 7.2 Verze a stav gitu (produkční vydání 18. 12. 2026)
- **Vydané verze na `main`:**
  - `ImageConverter.Module` (Prism): `0.9.0` → **`0.10.0`** (`ImageConverter.Module.csproj`, `ImageConverter.Module/CHANGELOG.md`)
  - `RadimHub.ImageProcessing`: `0.2.0` → **`0.3.0`** (`RadimHub.ImageProcessing.csproj`, `RadimHub.ImageProcessing/CHANGELOG.md`)
  - `RadimHub.Shell`: **`0.13.0`** (beze změny); ostatní moduly (`Calendar 0.8.0`, `Mastermind 0.3.0`, Synapse atd.) beze změny.
- **Git a publikace:**
  - Ověřen kvalifikační commit `b994c42` i čistota pracovní větve `feature/prism-performance-capacity`.
  - Zvýšení verzí, changelogů a `docs/ROADMAP.md` v commitu **`53bbd75`**, sloučeno do `main` v merge commitu **`7754dfd`** (`Merge PRISM-PC – Prism 0.10.0 & ImageProcessing 0.3.0`), pushnuto na `origin/main`.
  - Produkční publikace z `7754dfd` (`Release`, `win-x64`, framework-dependent, bez příznaků kandidáta; 35,26 s) zrcadlena přes `robocopy /MIR` do `artifacts/current` (262 souborů; `ImageConverter.Module.dll = 0.10.0+7754dfd`, `RadimHub.ImageProcessing.dll = 0.3.0+7754dfd`, `RadimHub.Shell.dll = 0.13.0+7754dfd`).
- **Ověření produkční aplikace v izolovaném profilu:**
  - `RadimHub.Tests.exe --prism-published artifacts/current/RadimHub.Shell.exe` (spuštění produkčního `RadimHub.Shell.exe` v izolovaném profilu přes `DOTNET_STARTUP_HOOKS`, otevření modulu Prism a čisté ukončení přes tray): **`1 passed, 0 failed`** za **6,87 s**, `ExitCode = 0`, `0` zbývajících procesů `RadimHub.Shell`.
  - Ostrý profil `%LOCALAPPDATA%\RadimHub` zůstal beze změny (`count=3, maxUtc=2026-12-13T16:21:29.9760160Z`).
- **Plošná regrese:** Výslovně vynechána dle schválení uživatele; převzaty úspěšně dokončené cílené kvalifikační testy PRISM-PC bez opakování.
- **Evidovaná zbývající kapacitní omezení:**
  - Horní limity (`1 GiB / 2 GiB / 250 Mpx / 32 768 px`) jsou maxima, nikoli garance úspěchu každé kombinace na hardwaru s omezenou RAM či volným diskem (platí dynamický `ResourceBudget` a 2 GiB rezerva volného disku).
  - Formát **WebP** má pevný kodekový strop **16 383 × 16 383 px** (VP8/libwebp).
  - Nativní vlákna ImageMagicku zůstávají na `Thread = 1` a mapování cache na `map = 0` se zachovanou bezpečnostní politikou.
  - Původní uživatelský ~15 MB PNG soubor nebyl k dispozici; konkrétní příčina jeho dřívějšího selhání zůstává neprokázána.
- **Další vývojová etapa:** Nezahájena.

### 7.3 Závěrečný verdikt

> **VERDIKT: GO – vydáno jako Prism `0.10.0` + `RadimHub.ImageProcessing` `0.3.0` (Shell `0.13.0` beze změny).**

