# IC-A – Prism Architecture & Feature Audit

Datum: 7. 12. 2026 · Výchozí stav: `main` = `feature/radimnexus` = `34698ec` (RH-066 uzavřené), Shell 0.6.0, Prism 0.6.0,
ImageProcessing 0.1.1, Core 0.3.0, Contracts 0.2.0, Profiles 1.0.0. Etapa je analytická: produkční kód, verze ani roadmapa
se nemění; commit ani push neproběhl.

**Značení spolehlivosti.** Každé tvrzení v auditu patří do jedné ze tří kategorií:

- **[O] Ověřeno** – zjištěno přímo ze zdrojového kódu, testů nebo nově pořízeného snímku obrazovky (odkaz uveden).
- **[P] Předpoklad** – odvozeno z kódu, ale nereprodukováno během auditu; vyžaduje ověření testem nebo měřením.
- **[N] Návrh** – doporučená změna nebo rozhodnutí; nic z toho není implementované ani schválené.

Odkazy na kód míří na stav `34698ec`. Čísla řádků se mohou dalšími změnami posunout.

---

## 1. Aktuální stav Prismu

Prism (technické ID `ImageConverter`) je funkční dávkový konvertor statických 8bitových SDR obrázků mezi sedmi formáty
(JPEG, PNG, WebP, AVIF, TIFF, BMP, GIF) s bezpečným dekódováním, omezenými zdroji, sedmi režimy změny rozměrů,
automatickým ořezem bílých a průhledných okrajů, správou metadat, třemi režimy umístění výstupu, třemi kolizními
politikami, pojmenovanými profily a integrací do globální zálohy a obnovy (RH-050). [O]

Celkové hodnocení:

| Oblast | Stav | Komentář |
| --- | --- | --- |
| Obrazový engine (`RadimHub.ImageProcessing`) | Zralý, bezpečnostně silný | Vlastní preflight kontejnerů, limity, sRGB, atomická publikace, ochrana originálů, TxF overwrite |
| Dávkové zpracování | Zralé | Ohraničená fronta, 2 pracovníci, skutečně awaitované rušení, retry, CSV |
| Profily a záloha (RH-050) | Hotové | Profily, výchozí/poslední, centrální správa, import/export, záloha/obnova bez otevření UI |
| Uživatelské funkce úprav | Úzké | Pevné pořadí operací, žádný ruční ořez, plátno jen přes „Doplnit“, žádné vodoznaky, cílová velikost ani přejmenování |
| Náhledy | Základní | Pouze zdroj, max. 640 × 420 px, bez výsledku, zoomu a porovnání |
| UI a ergonomie | Funkční, místy přetížené | Čtyři stavové zóny, technický žargon, skryté parametry enginu |
| Připravenost na RH-041 | Částečná | Engine je bez UI; dávková služba, mapování profilu a bezpečné výchozí hodnoty jsou ale vázané na modul a jeho obrazovku |

Velikost kódu: modul Prism ~3 700 řádků (z toho třída `ConverterWorkspace` ve čtyřech partial souborech 1 679 řádků),
ImageProcessing ~3 700 řádků, ImageDownloading ~1 600 řádků, FileNaming 160 řádků. [O]

---

## 2. Přehled existující funkcionality

### 2.1 Vstupy a import

| Funkce | Stav | Doklad / poznámka |
| --- | --- | --- |
| Import jednotlivých souborů | Ano [O] | Nabídka Přidat › Přidat obrázky… (`OpenFileDialog`, multiselect) – [ConverterWorkspace.cs:124](../src/Modules/ImageConverter/ImageConverter.Module/ConverterWorkspace.cs#L124) |
| Hromadný import | Ano [O] | Multiselect i složky; limit 20 000 vstupů – [ImageSourceCatalog.cs:16](../src/RadimHub.ImageProcessing/ImageSourceCatalog.cs#L16) |
| Složky a podsložky | Ano [O] | Volba „Včetně podsložek“ platí pro přidávané i přetažené složky; cykly junction/symlink ošetřené identitou – [BatchPlan.cs](../src/RadimHub.ImageProcessing/BatchPlan.cs) `Enumerate` |
| Drag & Drop | Ano [O] | Rekurzivně na všech potomcích plochy – `EnableDrop`, [ConverterWorkspace.cs:151](../src/Modules/ImageConverter/ImageConverter.Module/ConverterWorkspace.cs#L151) |
| Import z URL / stahování | Ne [O] | Prism nemá. Stahování existuje v `RadimHub.ImageDownloading`, používá ho jen Synapse |
| Podporované vstupy | 7 formátů [O] | Podle přípony `.jpg .jpeg .png .webp .avif .tif .tiff .bmp .gif` – [ImageFormats.cs:20](../src/RadimHub.ImageProcessing/ImageFormats.cs#L20); obsah se pak ověřuje podle signatury |
| HEIC/HEIF | Ne [O] | Přípona `.heic` se při importu složky tiše ignoruje; HEIF existuje jen jako kontejnerová validace bez dekodéru pro Synapse – [OriginalImageInspection.cs:6](../src/RadimHub.ImageProcessing/OriginalImageInspection.cs#L6) |
| Animované formáty | Odmítnuty [O] | APNG, animovaný WebP, animovaný GIF, AVIS sekvence, MPO – preflight `UnsupportedAnimation` |
| Vícestránkový TIFF | Ano [O] | TIFF → TIFF zachová stránky; jiný výstup rozdělí na `název-p001.ext` – [ImageBatchEngine.cs:176](../src/RadimHub.ImageProcessing/ImageBatchEngine.cs#L176) |
| Validace vstupů | Silná [O] | Vlastní ohraničený preflight PNG/JPEG/WebP/AVIF/TIFF/BMP/GIF před nativním dekódováním (CRC, délky, chunky, bitová hloubka, metadata, ICC) – [Preflight.cs](../src/RadimHub.ImageProcessing/Preflight.cs), [AvifPreflight.cs](../src/RadimHub.ImageProcessing/AvifPreflight.cs), [RasterPreflight.cs](../src/RadimHub.ImageProcessing/RasterPreflight.cs) |
| Ochrana proti duplicitnímu importu | Fyzická identita [O] | 128bitové Windows file ID + doména úložiště; hardlinky, aliasy velikosti písmen, symlinky a junction se slučují – [BatchPlan.cs:87](../src/RadimHub.ImageProcessing/BatchPlan.cs#L87). Obsahová (SHA-256) ani pixelová shoda neexistuje |
| Poškozené soubory | Zůstávají viditelné [O] | Řádek „Chyba: …“, stav s důvodem, z dávky vyřazen; snímek [§5](#5-audit-uživatelského-rozhraní) |
| Bezpečnostní a velikostní limity | Ano [O] | Vstup 64 MiB, výstup 128 MiB, 32 MP, 16 384 px/strana, ICC 4 MiB, metadata 8 MiB, 4 096 položek kontejneru – [Models.cs:62](../src/RadimHub.ImageProcessing/Models.cs#L62); limity lze jen zpřísnit; ImageMagick policy povoluje jen 8 kodérů – [EngineRuntime.cs:32](../src/RadimHub.ImageProcessing/EngineRuntime.cs#L32) |
| Síťové cesty (SMB) | Odmítnuty [O] | Čtení i zápis na vzdálené úložiště čeká na kvalifikaci C4d – [StorageFacts.cs:13](../src/RadimHub.ImageProcessing/StorageFacts.cs#L13) |

### 2.2 Správa souborů

| Funkce | Stav | Doklad / poznámka |
| --- | --- | --- |
| Seznam | Virtuální `ListView` [O] | Sloupce Název, Stav, Formát, Rozměry, Velikost, Cesta, Skutečný výstup |
| Výběr a multivýběr | Ano [O] | Ctrl+A, Shift/Ctrl klik, výběr přežije řazení |
| Odebrání ze seznamu | Ano [O] | Delete, Další › Odebrat výběr / Vymazat seznam; originál se nemaže |
| Řazení | Ano [O] | Klik na sloupec, sekundárně podle cesty |
| Filtrování a vyhledávání | Ne [O] | Odstraněno ve verzi 0.3.0 (CHANGELOG) |
| Vlastnosti souboru | Ano [O] | Panel pod náhledem, tooltip řádku, dialog Úplný detail (dvojklik) |
| Otevřít soubor / umístění originálu | Ne [O] | Existuje jen „Otevřít výstup“ = složka výsledku – [ConverterWorkspace.Batch.cs:327](../src/Modules/ImageConverter/ImageConverter.Module/ConverterWorkspace.Batch.cs#L327) |
| Pojmenování výstupů | Pevné [O] | `původní název bez přípony + přípona formátu`; číslování ` (n)`; stránky `-p001` – [BatchPlan.cs:103](../src/RadimHub.ImageProcessing/BatchPlan.cs#L103) |
| Ochrana originálů | Silná [O] | Všechny položky seznamu jsou `ProtectedSources` i při retry; cíl totožný se zdrojem (i přes alias) se nikdy nepřepíše |
| Konflikty a přepis | Skip / Number / Overwrite [O] | Overwrite jen na místním NTFS přes TxF, s dotazem a volbou „pro další shody“ – [BatchPublication.cs](../src/RadimHub.ImageProcessing/BatchPublication.cs) |
| Bezpečná publikace | Ano [O] | Temp v cílové složce → flush → rename no-replace; vzdálený neurčitý výsledek = `PublicationUncertain`, bez retry |
| Zachování seznamu | Ne [O] | Seznam se ztratí při zavření záložky i aplikace (zdokumentováno v RADIMNEXUS.md) |

### 2.3 Dávkové zpracování

| Funkce | Stav | Doklad / poznámka |
| --- | --- | --- |
| Paralelismus | 2 pracovníci, fronta 8 [O] | [BatchModels.cs:35](../src/RadimHub.ImageProcessing/BatchModels.cs#L35); globální `Admission` = 2 nativní operace na proces – [EngineRuntime.cs:11](../src/RadimHub.ImageProcessing/EngineRuntime.cs#L11) |
| Paměť | Ohraničená [O] | ImageMagick 192 MiB cache, 512 MiB disk, `Thread = 1`; kodeky mohou alokovat mimo cache (dokumentováno) |
| Průběh | Ano [O] | Inline pruh + stavové texty + dialog Podrobný průběh |
| Zrušení | Ano [O] | Čeká na skutečný konec nativní práce i úklidu |
| Chyba jednotlivého souboru | Ano [O] | Dávka pokračuje; stav položky Failed/Skipped/Canceled s kódem a detailem |
| Retry | Ano [O] | Jen vybrané chyby, s původní mapou kořenů; neurčitá publikace se neopakuje |
| Přehled výsledků | Ano [O] | Sloupce Stav a Skutečný výstup, CSV export (UTF-8, středník, odmítá buňky s rizikem formula injection) |
| TaskService | Ano [O] | Import, náhled, dávka, CSV i otevření složky jsou sledované úlohy – [WorkspaceJobs.cs:38](../src/Modules/ImageConverter/ImageConverter.Module/WorkspaceJobs.cs#L38), [ImageBatchTaskService.cs:40](../src/Modules/ImageConverter/ImageConverter.Module/ImageBatchTaskService.cs#L40) |
| Bezpečné ukončení | Ano [O] | Zavření záložky odmítne při běžící dávce/CSV/otevřeném dialogu, jinak uloží koncept; ukončení aplikace čeká na úklid |

---

## 3. Přehled obrazové pipeline

### 3.1 Skutečné pořadí operací [O]

Pipeline je pevně zakódovaná v `ImageProcessor.ConvertCore` – [ImageProcessor.Conversion.cs:87](../src/RadimHub.ImageProcessing/ImageProcessor.Conversion.cs#L87):

| # | Operace | Konfigurovatelné parametry | Implementace | Omezení |
| --- | --- | --- | --- | --- |
| 0 | Preflight kontejneru | limity (jen zpřísnit) | `Preflight.Inspect` | Striktní: JPEG s daty za EOI se odmítne (viz F-09) |
| 1 | Dekódování | – (TIFF stránka interně) | `MagickImage.Read` + kontrola varování | Q8, max. 8 bitů, varování = chyba (kromě XMP parseru) |
| 2 | Automatická orientace | žádné (vždy) | `AutoOrient` – [řádek 122](../src/RadimHub.ImageProcessing/ImageProcessor.Conversion.cs#L122) | Nelze vypnout ani ručně otočit/převrátit |
| 3 | Barvy → sRGB | žádné (vždy) | `NormalizeColors` – [ImageTransforms.cs:13](../src/RadimHub.ImageProcessing/ImageTransforms.cs#L13) | CMYK bez ICC odmítnut; relativní rendering intent |
| 4 | Automatický ořez okrajů | zapnuto, práh 1–255, okraj px | `Trim` – [ImageTransforms.cs:39](../src/RadimHub.ImageProcessing/ImageTransforms.cs#L39) | Jen světlé/plně průhledné okraje; barvu okraje nelze zvolit |
| 5 | Změna rozměrů | 7 režimů, šířka, výška, %, upscale | `Resize` – [ImageTransforms.cs:108](../src/RadimHub.ImageProcessing/ImageTransforms.cs#L108) | Filtr pevně Lanczos ([řádek 115](../src/RadimHub.ImageProcessing/ImageTransforms.cs#L115)) |
| 5a | Plátno (režim Doplnit) | barva výplně (RGBA v enginu, 3 volby v UI) | `Extent` – [řádek 125](../src/RadimHub.ImageProcessing/ImageTransforms.cs#L125) | Vždy na střed (`Gravity.Center`), kotva se ignoruje |
| 5b | Ořez (režim Vyplnit a oříznout) | kotva Střed / Vlevo nahoře / Vpravo dole | `Crop` | Jen tři kotvy, žádný ruční výřez |
| 6 | Metadata | Odstranit / Zachovat, GPS | `Metadata` – [ImageTransforms.cs:137](../src/RadimHub.ImageProcessing/ImageTransforms.cs#L137) | Zachování bez GPS zahodí i XMP a IPTC; ICC sRGB se vždy zapíše |
| 7 | Nastavení kódování | formátové parametry (§4) | `ConfigureEncoding` – [ImageTransforms.cs:188](../src/RadimHub.ImageProcessing/ImageTransforms.cs#L188) | JPEG: alfa se skládá na `JpegBackground` |
| 8 | Kódování | – | `Write` přes `LimitedOutput` | Výstup max. 128 MiB |
| 9 | Publikace | výstupní režim, kolize | `BatchPublication.PublishAsync` | SMB nepodporováno; Overwrite vyžaduje TxF |

Neexistují: barevné transformace (jas, kontrast, sytost, odstíny šedi), doostření, ruční rotace/převrácení, ruční ořez,
okraje/padding nezávislé na resize, vodoznaky, text, cílová velikost souboru. [O]

### 3.2 Závislosti mezi operacemi [O]

- Orientace musí předcházet všem geometrickým výpočtům (rozměry `PredictSize` počítají s `OrientedWidth/Height`).
- `NormalizeColors` musí předcházet ořezu (práh se vyhodnocuje v sRGB) i kódování (výstup je vždy sRGB s ICC).
- Ořez okrajů předchází resize, proto `PredictSize` vrací `null`, je-li ořez zapnutý.
- Plátno a ořez s kotvou jsou dnes součástí jedné resize operace (Pad, FillCrop); oddělit je je nutná podmínka RH-028.
- Metadata se upravují až po geometrii, protože odstraňují rozměrové a orientační tagy.
- Kódování musí být poslední; JPEG skládání alfy je vázané na formát.

### 3.3 Testy pipeline [O]

| Sada | Počet případů | Pokrytí |
| --- | --- | --- |
| `tests/RadimHub.ImageProcessing.Tests` | ~69 | Preflight, rastrové formáty, přesné rozměry, upscale, alfa/kompozice, EXIF orientace, ICC AdobeRGB a CMYK, ořez, metadata/GPS, XMP varování, limity, streamy, souborové API, distribuce |
| `tests/RadimHub.ImageBatch.Tests` | ~74 | Fyzická deduplikace, aliasy, kolize a souběh 12 dávek, TxF overwrite, ACL, disk full, cancel, retry/RootMap, CSV, SMB lab |
| `tests/RadimHub.ImageDownloading.Tests` | 13 (zpracování) | Konverze stažených originálů, SVG, ICO, TIFF stránky |
| `tests/RadimHub.Tests` (Image*) | ~108 | UI pracovní plocha, dávka v UI, nastavení, profily, centrální správa, záloha/obnova, redesign, seznam |

### 3.4 Lze bezpečně rozšířit o konfigurovatelné pořadí (RH-004)? [O]/[N]

Ano, s omezeným rozsahem. Engine je čistý, bez UI a s jediným vstupním bodem `ConvertCore`; operace jsou
samostatné statické metody `ImageTransforms`. Rizika a podmínky:

1. `ImageConversionOptions` je plochý record; profil je explicitní allowlist polí (`ConverterRules.Classified`,
   [ConverterProfile.cs](../src/Modules/ImageConverter/ImageConverter.Module/ConverterProfile.cs)). Seznam operací
   vyžaduje **payload profilu v2** a migraci v1 → v2 se zachováním výsledku (výchozí posloupnost = dnešní pořadí). [N]
2. Pevná část musí zůstat pevná: preflight → dekódování → orientace → sRGB na začátku; metadata a kódování na konci;
   publikace mimo pipeline. Uživatelsky řaditelné jen „editační“ operace (ořez, resize, plátno, okraje, později vodoznak). [N]
3. `PredictSize`, validace a souhrny (`ImageConverterServices.Summary`, `ImageConverterTransfer.Describe`) dnes znají
   pevné pořadí; po zavedení posloupnosti je nutné je přepsat na průchod seznamem. [O]
4. Starší sestavení profil v2 nepřečtou (`UnmappedMemberHandling.Disallow`), což se týká i záloh – vyžaduje rozhodnutí (Q4). [O]

---

## 4. Podporované formáty a parametry

### 4.1 Výstupní formáty [O]

| Formát | Parametry v enginu | Parametry v UI Prismu | Průhlednost | Metadata | Poznámka |
| --- | --- | --- | --- | --- | --- |
| JPEG | kvalita 1–100, progresivní, barva pozadí (neprůhledná) | kvalita | Ne – skládá se na pozadí (UI vždy bílé) | EXIF/IPTC/XMP, ICC | Progresivní a pozadí **nemají ovládací prvek** – jen se přenášejí ze souboru ([ConverterSettingsPanel.cs:50](../src/Modules/ImageConverter/ImageConverter.Module/ConverterSettingsPanel.cs#L50)) |
| PNG | komprese 0–9 | komprese | Ano (alfa) | ICC [O]; zápis EXIF/XMP podle kodéru [P] | Chunky `date,tIME` se nezapisují |
| WebP | kvalita, bezztrátový | kvalita, bezztrátový | Ano | ICC [O]; EXIF/XMP podle kodéru [P] | `exact = true`, `thread-level = false` |
| AVIF | kvalita, rychlost 0–9 | kvalita | Ano | ICC [O]; EXIF/XMP podle kodéru [P] | Rychlost **bez UI** (výchozí 8); kódování přes libheif/aom |
| TIFF | komprese None/LZW/ZIP | komprese | Ano | ICC [O]; EXIF/IPTC/XMP podle kodéru [P] | Vícestránkový výstup jen z vícestránkového TIFF vstupu |
| BMP | – | – | Omezeně (ImageMagick) [P] | ICC [P] | Bez parametrů |
| GIF | počet barev 2–256 | – | 1bitová | omezeně | Počet barev **bez UI**; kvantizace jen pro < 256 ([ImageTransforms.cs:218](../src/RadimHub.ImageProcessing/ImageTransforms.cs#L218)); animace nepodporována |
| ICO | – | – | – | – | **Prism nepodporuje.** Zapisovač ICO (PNG v ICO, 16–256 px) existuje v ImageDownloading pro Synapse – [DownloadImageProcessing.cs:119](../src/RadimHub.ImageDownloading/DownloadImageProcessing.cs#L119) |

### 4.2 Skutečná podpora vs. možnosti knihovny [O]

- Magick.NET-Q8-x64 15.1.0 umí desítky dalších formátů (HEIC, JXL, ICO, PSD, RAW přes delegáty…), ale **policy je
  záměrně zakazuje** – povoleny jsou jen JPEG, PNG, WEBP, HEIC (nutné pro AVIF přes libheif), AVIF, TIFF, BMP, GIF a XC.
  Rozšíření formátů je proto bezpečnostní rozhodnutí, ne pouhé „zapnutí“ v UI.
- HEIC čtení by vyžadovalo HEVC dekodér (libde265) – patentová a licenční otázka; dokument
  [IMAGE_CONVERTER_NATIVE_DISTRIBUTION_DECISION.md](IMAGE_CONVERTER_NATIVE_DISTRIBUTION_DECISION.md) řeší LGPL distribuci
  libheif. HEIC je mimo schválenou roadmapu (kandidát K-01).
- 16bitové a HDR vstupy odmítá engine Q8 záměrně, ne náhodou. Výjimka od 31. 12. 2026: 16bitové PNG se převede na 8 bitů.
- Licence: LGPL nativní knihovny vyžadují doprovod a možnost náhrady knihovny (E1b ověřilo relink libheif);
  podmínky veřejné distribuce zůstávají otevřené (ROADMAP – Technický dluh).

---

## 5. Audit uživatelského rozhraní

Podklady: kód UI a **nově pořízené snímky** aktuální verze 0.6.0 v obou motivech (1280 × 820, 100 % DPI) testem
`RadimHub.Tests --converter-workspace-release` (PASS 1/1), uložené mimo Git v `artifacts/ica-audit/workspace/`.
Vyšší DPI, malé okno a 4K nebyly v této etapě znovu snímány; vycházím z kódu a dřívějších důkazů D3b.

### 5.1 Rozložení pracovního prostoru [O]

- Sidebar 232 px: brand Prismu, pracovní profil + stav + „Uložit do profilu/Uložit jako nový“, výstupní formát,
  kvalita (posuvník), ukládání výsledků, vysvětlující text, Procházet…, dole Rozšířená nastavení.
- Hlavní plocha: nadpis „Vaše obrázky“ + Skrýt náhled; akce Přidat ▾ / Spustit konverzi / Další ⋯; seznam vlevo,
  náhled s detailem vpravo (nad 850 logických px), pod seznamem souhrn, pak **tři textové stavové řádky** a pruh průběhu.
- Rozšířená nastavení jsou modální dialog 620 × 560 se záložkami Formát a kvalita / Rozměry a ořez / Metadata / Výstup.

### 5.2 Zjištění podle závažnosti

| ID | Závažnost | Zjištění | Doklad |
| --- | --- | --- | --- |
| U-01 | Střední | **Čtyři stavové zóny** pod sebou: souhrn seznamu, `_status`, `_phase`, `_batchStatus` + stavová lišta Shellu. Na snímku: „Přidejte obrázky… Síťová podpora C4d zůstává uzavřená.“ / „Připraveno“ / „Přidejte obrázky a spusťte konverzi.“ / „Připraveno · Vše je připraveno k práci“ | snímek; [ConverterWorkspace.Layout.cs:75](../src/Modules/ImageConverter/ImageConverter.Module/ConverterWorkspace.Layout.cs#L75) |
| U-02 | Střední | Technický žargon v UI („Síťová podpora C4d zůstává uzavřená“, „fyzické duplicity“, „TxF“) | [ConverterWorkspace.cs:138](../src/Modules/ImageConverter/ImageConverter.Module/ConverterWorkspace.cs#L138), [ConverterSettingsPanel.cs](../src/Modules/ImageConverter/ImageConverter.Module/ConverterSettingsPanel.cs) `_warning` |
| U-03 | Střední | Náhled jen zdroje, max. 640 × 420 px, roztažený na celý panel (na velkém monitoru rozmazaný), bez zoomu, posunu a výsledku; tooltip to přiznává | [ImageSourceCatalog.cs:69](../src/RadimHub.ImageProcessing/ImageSourceCatalog.cs#L69), [ConverterArtwork.cs:34](../src/Modules/ImageConverter/ImageConverter.Module/ConverterArtwork.cs#L34) |
| U-04 | Střední | Parametry enginu bez ovládání: progresivní JPEG, barva pozadí JPEG, rychlost AVIF, počet barev GIF; barva výplně jen bílá/černá/průhledná | [ConverterSettingsPanel.cs:40](../src/Modules/ImageConverter/ImageConverter.Module/ConverterSettingsPanel.cs#L40), [řádek 50](../src/Modules/ImageConverter/ImageConverter.Module/ConverterSettingsPanel.cs#L50) |
| U-05 | Střední | Rozšířená nastavení jsou modální a skrývají pracovní plochu; při změně nelze současně sledovat náhled (budoucí RH-023 si vyžádá nemodální panel) | [ConverterWorkspace.Layout.cs:160](../src/Modules/ImageConverter/ImageConverter.Module/ConverterWorkspace.Layout.cs#L160) |
| U-06 | Nízká | Nekonzistentní označení formátu: výběr „JPG“, souhrn „→ JPEG“ (enum `ToString`) | snímek; [ConverterWorkspace.cs:334](../src/Modules/ImageConverter/ImageConverter.Module/ConverterWorkspace.cs#L334) |
| U-07 | Nízká | Výchozí sloupce Cesta, Velikost a Skutečný výstup jsou při 1280 px mimo viditelnou šířku (vodorovný posuv); šířky sloupců se neukládají | snímek |
| U-08 | Nízká | Duplicitní označení chyby: prefix „Chyba:“ v názvu i červený stav | snímek |
| U-09 | Nízká | Kvalita jen posuvníkem (bez číselného pole); hodnota v popisku „Kvalita · 90“ | snímek |
| U-10 | Nízká | Klávesnice: Ctrl+A, Delete, Escape v dialogu, dvojklik = detail; chybí zkratky pro Přidat, Spustit, Zrušit a otevření umístění | [ConverterWorkspace.cs:107–117](../src/Modules/ImageConverter/ImageConverter.Module/ConverterWorkspace.cs#L107) |
| U-11 | Nízká | Složka s nepodporovanými soubory (např. `.heic`, `.jfif`) se načte bez upozornění, kolik souborů bylo vynecháno | [BatchPlan.cs:144](../src/RadimHub.ImageProcessing/BatchPlan.cs#L144) |
| U-12 | Nízká | Při běžící dávce náhled stojí: obě místa globální `Admission` drží pracovníci dávky | [EngineRuntime.cs:11](../src/RadimHub.ImageProcessing/EngineRuntime.cs#L11) [P] |
| U-13 | Info | Uživatelský návod je zastaralý: uvádí verzi 0.2.0, vyhledávání a filtry (odstraněny v 0.3.0) a volbu „Nahradit“ (v UI „Dotázat se na přepis“) | [IMAGE_CONVERTER_USER_GUIDE.md](IMAGE_CONVERTER_USER_GUIDE.md) |

Pozitivní: oba motivy jsou konzistentní se sdílenými prvky `RadimHub.Controls` (`ModuleSidebar`, `Fluent*`,
`WorkspaceBackdrop`), DPI se řeší `AutoScaleMode.Dpi` a vlastním `LayoutScale`, pod 850 logických px se náhled
přesune pod seznam, přístupná jména a popisy jsou všude vyplněná. [O]

### 5.3 Běžná konverze – počet kroků [O]

Při uloženém profilu: Přidat ▾ → Přidat obrázky… → výběr → Spustit konverzi = **4 akce** (drag & drop: 2). To je
dobré. Změna rozměrů nebo metadat vyžaduje navíc modální dialog (Rozšířená nastavení → záložka → OK).

### 5.4 Velké monitory, malé okno, ADX [O]/[N]

- Na velkém monitoru zůstává sidebar 232 px a dialog nastavení 620 × 560; volný prostor nevyužije ani náhled
  (bitmapa 640 × 420). Návrh: nemodální panel nastavení vpravo nebo dokovaný pod náhledem, náhled podle skutečné velikosti. [N]
- ADX (RH-072) zavede tokeny, hustotu a InfoCenter. Prism si **nemá** budovat vlastní tokeny ani stavový panel; má
  (a) přestat překreslovat v nečinnosti (F-04), (b) nabídnout bezpečné čtecí rozhraní stavu (běžící dávka, poslední
  výsledek, budoucí sledované složky) pro InfoCenter a (c) přebírat hustotu přes `RadimHub.Controls`. [N]

---

## 6. Audit architektury

### 6.1 Komponenty a závislosti [O]

```
Shell ── ShellComposition: ImageConverterServices (profily, brána zápisu) ── ImageConverterModule
                                                                             ├─ ImageBatchTaskService (vznikne až při Initialize)
                                                                             └─ ConverterWorkspace (UI, 1 679 řádků)
ImageConverter.Module → Contracts, Controls, ImageProcessing, Storage, Profiles, Restore, VisualIdentity (zdroj)
ImageDownloading → ImageProcessing (včetně internals: BatchPlan, BatchPublication, TemporaryFile), FileNaming
Synapse → ImageDownloading, ImageProcessing (přímo ImageProcessor pro náhled výsledku)
```

| Komponenta | Role pro Prism | Hodnocení |
| --- | --- | --- |
| `RadimHub.ImageProcessing` 0.1.1 | Engine, preflight, dávka, publikace, CSV | Dobře oddělený od UI (`net10.0`, bez WinForms); veřejné API popsané v [README](../src/RadimHub.ImageProcessing/README.md) |
| `RadimHub.ImageDownloading` (bez verze) | Stahování, SVG, ICO, HEIF validace pro Synapse | Prism nepoužívá; ICO a SVG jsou kandidáti na sdílení |
| `RadimHub.FileNaming` (bez verze) | Šablony produktových názvů (EAN, SKU, galerie) | Prism nepoužívá; pro RH-025/045 je potřeba obecný model proměnných |
| `RadimHub.Core` `TaskService` | Sledování úloh | Historie omezená na ~100 položek – [TaskService.cs:56](../src/RadimHub.Core/TaskService.cs#L56) |
| Storage / Profiles / Backup / Restore | Koncept, profily, záloha | Hotové a robustní (revize, brána zápisu, zmrazení při obnově) |
| `ImageConverterServices` | Sdílená knihovna profilů na úrovni Shellu | Existuje nezávisle na otevření modulu – [ShellComposition.cs:35](../src/RadimHub.Shell/ShellComposition.cs#L35) – dobrý základ pro RH-041 |

### 6.2 Zjištění

| ID | Typ | Zjištění | Doklad |
| --- | --- | --- | --- |
| A-01 | Příliš rozsáhlá třída | `ConverterWorkspace` (1 679 řádků) míchá UI, orchestraci úloh, model výsledků dávky (`_outcomes`, retry, RootMap), správu profilů a dialogy | [ConverterWorkspace*.cs](../src/Modules/ImageConverter/ImageConverter.Module/) |
| A-02 | Těsné provázání UI a zpracování | Sestavení `ImageBatchRequest`, ochrana originálů, retry a mapování výsledků žijí v UI; bez obrazovky je nelze použít | [ConverterWorkspace.Batch.cs:63–103](../src/Modules/ImageConverter/ImageConverter.Module/ConverterWorkspace.Batch.cs#L63), [řádek 215](../src/Modules/ImageConverter/ImageConverter.Module/ConverterWorkspace.Batch.cs#L215) |
| A-03 | Životní cyklus | `ImageBatchTaskService` vzniká až v `Initialize` (tj. při prvním otevření záložky) | [ImageConverterModule.cs:33](../src/Modules/ImageConverter/ImageConverter.Module/ImageConverterModule.cs#L33), [ModuleHost.cs:71](../src/RadimHub.Core/ModuleHost.cs#L71) |
| A-04 | Zapouzdření profilu | `ConverterProfile`, `ToSettings`, `ConverterRules` jsou `internal`; mimo modul nelze z profilu sestavit `ImageBatchSettings` | [ConverterProfile.cs:40](../src/Modules/ImageConverter/ImageConverter.Module/ConverterProfile.cs#L40), [řádek 55](../src/Modules/ImageConverter/ImageConverter.Module/ConverterProfile.cs#L55) |
| A-05 | Nevhodná závislost | ImageDownloading používá `internal` typy ImageProcessing přes `InternalsVisibleTo` – změny „interních“ tříd publikace jsou ve skutečnosti změny kontraktu | [RadimHub.ImageProcessing.csproj:18](../src/RadimHub.ImageProcessing/RadimHub.ImageProcessing.csproj#L18), [DownloadPublication.cs:88](../src/RadimHub.ImageDownloading/DownloadPublication.cs#L88) |
| A-06 | Souběh | Procesově globální `BatchPublication.Gate (1,1)` se drží i během čekání na modální dotaz na přepis (viz F-02) | [BatchPublication.cs:47](../src/RadimHub.ImageProcessing/BatchPublication.cs#L47), [55](../src/RadimHub.ImageProcessing/BatchPublication.cs#L55), [98](../src/RadimHub.ImageProcessing/BatchPublication.cs#L98) |
| A-07 | Grafické prostředky | Náhled: bitmapa se předává vlastnicky (`TakeBitmap`, `SetImage` uvolní starou), nevyzvednuté výsledky ruší `WorkspaceJobs.Discard`; únik jsem nenašel | [ConverterWorkspace.cs:228–245](../src/Modules/ImageConverter/ImageConverter.Module/ConverterWorkspace.cs#L228) [O] |
| A-08 | Výkon UI | Časovač 60 ms běží nepřetržitě a každý tik invaliduje pruh průběhu (F-04) | [ConverterWorkspace.cs:135](../src/Modules/ImageConverter/ImageConverter.Module/ConverterWorkspace.cs#L135), [Layout.cs:235](../src/Modules/ImageConverter/ImageConverter.Module/ConverterWorkspace.Layout.cs#L235) |
| A-09 | Duplicita | Dvě implementace rezervovaných jmen Windows (`ValidSubfolder` povoluje COM0 jinak než `SafeFiles.FullPath`) | [BatchModels.cs:31](../src/RadimHub.ImageProcessing/BatchModels.cs#L31), [SafeFiles.cs:22](../src/RadimHub.ImageProcessing/SafeFiles.cs#L22) |
| A-10 | Duplicita (vědomá) | `ConverterRules.Effective` zrcadlí logiku panelu; drženo testem | [ConverterProfile.cs:180](../src/Modules/ImageConverter/ImageConverter.Module/ConverterProfile.cs#L180) |
| A-11 | Platformní riziko | Overwrite stojí na TxF (KtmW32), které Microsoft označuje za zastaralé; nedostupnost = bezpečné odmítnutí, ne fallback | [PublicationTransaction.cs:14](../src/RadimHub.ImageProcessing/PublicationTransaction.cs#L14) |
| A-12 | Kompatibilita | Profil i `workspace.json` mají payload v1 s `UnmappedMemberHandling.Disallow`; každé nové pole je nekompatibilní se staršími sestaveními a zálohami | [ConverterProfile.cs:97](../src/Modules/ImageConverter/ImageConverter.Module/ConverterProfile.cs#L97) |
| A-13 | Verzování | ImageDownloading a FileNaming nemají `<Version>` ani CHANGELOG (evidováno v roadmapě) | csproj |

Nenavrhuji přepis enginu ani publikace – jsou dobře testované a bezpečnostně cenné. Návrhy (§11) cílí na vyjmutí
orchestrace z UI (A-01–A-04), opravu globální brány (A-06) a nečinného překreslování (A-08).

### 6.3 Sdílení se Synapse a použitelnost pro Scribe [O]/[P]

- Synapse sdílí engine přes ImageDownloading (validace originálu, konverze, SVG rasterizace, ICO, SHA-256 deduplikace
  obsahu) a společnou publikaci. Duplicitní obrazový engine nevzniká. Prism by mohl převzít ICO výstup a SHA-256
  deduplikaci místo nové implementace. [O]
- Scribe (PDF → obrázky): engine přijímá bitmapový stream a má preset `EnergyLabel` ([Models.cs:93](../src/RadimHub.ImageProcessing/Models.cs#L93)),
  progresivní JPEG i kvalitu. Dávkový engine ale pracuje jen se **soubory** (`ImageBatchInput.Path`), takže Scribe bude
  potřebovat buď mezisoubory, nebo nové streamové dávkové API. Zda se po `Strip()` zachová DPI (200 DPI z Python
  workflow), jsem neověřoval. [P]

---

## 7. Stav jednotlivých RH požadavků

| ID | Požadavek | Skutečný stav | Doklad |
| --- | --- | --- | --- |
| RH-003 | Rozšířená nastavení – audit a reorganizace | **Existuje základ** | 4 záložky, kontextové skrývání polí ([ConverterSettingsPanel.cs:65](../src/Modules/ImageConverter/ImageConverter.Module/ConverterSettingsPanel.cs#L65)); 4 parametry bez UI (U-04), modální dialog (U-05) |
| RH-004 | Konfigurovatelná posloupnost operací | **Neimplementováno** | Pevné pořadí v `ConvertCore` ([§3.1](#31-skutečné-pořadí-operací-o)) |
| RH-005 | Změna rozměrů | **Částečně** | 7 režimů + upscale + předpověď rozměru. Nejdelší strana = Vměstnat N × N. Chybí nejkratší strana, roztažení bez zachování poměru, cílový poměr stran |
| RH-006 | Ořez a automatický ořez | **Částečně** | Automatický ořez bílých/průhledných okrajů (práh, okraj); ořez kotvou jen v režimu Vyplnit. Chybí ruční ořez a samostatné záložky |
| RH-009 | Konverzní profily | **Kompletně** | Profily 0.5.0: výchozí/poslední, neuložené změny, Uložit jako, centrální správa, import/export ([SettingsProfiles.cs:46](../src/RadimHub.Shell/UI/SettingsProfiles.cs#L46)), záloha; testy `ImageConverterProfileTests` (13), `ImageConverterCentralTests` (3) |
| RH-023 | Interaktivní porovnání před/po | **Neimplementováno** | Náhled jen zdroje (U-03); engine nemá API náhledu výsledku s aktuálním nastavením |
| RH-024 | Cílová velikost souboru | **Neimplementováno** | Kvalita je jediná hodnota; žádná iterace |
| RH-025 | Hromadné přejmenování | **Neimplementováno** v Prismu | Název = původní + přípona; FileNaming je produktově specifický ([ImageNaming.cs:15](../src/RadimHub.FileNaming/ImageNaming.cs#L15)) |
| RH-026 | Vodoznaky, loga, štítky | **Neimplementováno** | Policy povoluje jen rastrové kodéry; textové kreslení by potřebovalo font a schválení policy |
| RH-027 | Pokročilá detekce duplicit | **Existuje základ** | Fyzická identita v Prismu; SHA-256 obsahu jen ve stahování (Synapse). Pixelová a perceptuální shoda chybí |
| RH-028 | Plátno, okraje, výplň, pozadí, kotvy | **Existuje základ** | Režim Doplnit (jen střed, 3 barvy v UI), pozadí JPEG pevně bílé v UI; engine umí libovolnou RGBA |
| RH-051 | Algoritmy převzorkování | **Neimplementováno** | `FilterType.Lanczos` napevno ([ImageTransforms.cs:115](../src/RadimHub.ImageProcessing/ImageTransforms.cs#L115)) |
| RH-011 | TaskService / přehled úloh | **Částečně** | Prism vše sleduje přes TaskService; nepoužívá `StartTracked` s detailem; náhledy zaplavují přehled (F-06) |
| RH-014 | Předávání dat mezi moduly | **Neimplementováno** | Žádné předání Synapse → Prism ani kontrakt |
| RH-039 | Historie zpracování | **Neimplementováno** | Výsledky jen v paměti obrazovky; zavřením záložky zmizí; CSV jen ručně |
| RH-041 | Sledované složky | **Neimplementováno** | Připravenost viz [§10](#10-připravenost-na-rh-041) |
| RH-042 | Dry run | **Existuje základ** | `ValidateBeforeProcessing` kontroluje zdroje a cílové složky bez zápisu; `PredictSize`. Chybí přehled plánovaných cílů a kolizí před spuštěním |
| RH-043 | Sdílené stahování | **Částečně** (globálně) | ImageDownloading v Synapse; Prism URL import nemá |
| RH-045 | Šablony názvů | **Částečně** (globálně) | FileNaming jen pro produkty; Prism nemá |
| RH-050 | Settings, Profiles & Backup | **Kompletně** pro Prism | `workspace.json` v1, migrace, profily, `ImageConverterTransfer` bez UI ([ImageConverterTransfer.cs:32](../src/Modules/ImageConverter/ImageConverter.Module/ImageConverterTransfer.cs#L32)), zmrazení při obnově; testy `ImageConverterTransferTests` (8), `ImageConverterSettingsTests` (10) |
| RH-071 | System Tray | **Neimplementováno** | Dopad na Prism: nečinný časovač (F-04), služba konverze nezávislá na obrazovce |
| RH-072 | ADX | **Neimplementováno** | Prism už používá sdílené prvky a `WorkspaceBackdrop`; chybí čtecí rozhraní stavu pro InfoCenter |

Rozdíly proti roadmapě: RH-003 je dál než „Plán“ (existuje základ), RH-042 má základ, RH-027 je správně „Částečný
základ“, RH-005 „Částečně“ sedí. Žádný požadavek označený jako hotový jsem nenašel neimplementovaný.

---

## 8. Technický dluh

| ID | Dluh | Dopad |
| --- | --- | --- |
| D-01 | Orchestrace dávky v UI (A-01, A-02) | Brání RH-041, RH-039 a testování bez obrazovky |
| D-02 | Pevná pipeline a plochý `ImageConversionOptions` | Brání RH-004, RH-028, RH-026 |
| D-03 | Payload profilu v1 bez tolerance neznámých polí (A-12) | Každé rozšíření profilu = migrace a dopad na zálohy |
| D-04 | Zastaralý uživatelský návod (U-13) | Uživatel dostává nepravdivé informace |
| D-05 | TxF (A-11) | Dlouhodobé platformní riziko overwrite |
| D-06 | Kvalifikace SMB (C4d) neuzavřena | Žádné síťové zdroje ani cíle, včetně sledovaných složek |
| D-07 | Distribuční a LGPL podmínky veřejného vydání | Jen lokální testovací distribuce |
| D-08 | Chybějící verze ImageDownloading a FileNaming (A-13) | Nelze evidovat změny sdílených knihoven |
| D-09 | Známá regrese: pixelový baseline artworku Image Converteru (ROADMAP) | Neověřeno v této etapě |
| D-10 | CSV politika formula injection (odmítnutí celého reportu) | Rozhodnutí z E1a zůstává; uživatelsky tvrdé |

---

## 9. Nalezené chyby a rizika

Prioritizováno podle závažnosti. Originály nejsou v žádném nalezeném scénáři ohroženy; kritickou chybu jsem nenašel.

| ID | Závažnost | Popis | Scénář | Doklad | Spolehlivost |
| --- | --- | --- | --- | --- | --- |
| F-01 | **Vysoká** | Výstupní kolize uvnitř jedné dávky se neplánují. Dva zdroje se stejným jménem bez přípony (`a.jpg`, `a.png`) do společné složky míří na stejný cíl. Při politice Overwrite (výchozí v Prismu) druhý zdroj nabídne přepis **výsledku téže dávky**; s volbou „pro další shody“ ho přepíše bez dotazu. Který výsledek vyhraje, závisí na pracovnících. Oba řádky pak hlásí Dokončeno se stejným výstupem | Import složky s `logo.png` a `logo.jpg`, výstup JPG do vybrané složky | Plán bez rezervace cílů [BatchPlan.cs:103](../src/RadimHub.ImageProcessing/BatchPlan.cs#L103); `reserved` používá jen stahování [BatchPublication.cs:64](../src/RadimHub.ImageProcessing/BatchPublication.cs#L64); test C2 přepis výslovně připouští | [O] kód, [P] nereprodukováno |
| F-02 | **Vysoká** (pro RH-041) / Střední (dnes) | Globální brána publikace se drží během modálního dotazu na přepis. Dokud je dialog otevřený, nemůže v celém procesu nic publikovat: jiné dávky, stahování Synapse ani export CSV | Prism čeká na odpověď; Synapse stahuje obrázky → jejich publikace stojí | [BatchPublication.cs:55](../src/RadimHub.ImageProcessing/BatchPublication.cs#L55), [98](../src/RadimHub.ImageProcessing/BatchPublication.cs#L98); [DownloadPublication.cs:88](../src/RadimHub.ImageDownloading/DownloadPublication.cs#L88) | [O] |
| F-03 | Střední | Přepis bez potvrzení přes veřejné API: `ImageBatchTaskService.Start(request)` předá `confirmOverwrite = null` a engine pak Overwrite provede bez dotazu. Výchozí profil Prismu má Overwrite. Budoucí automatizace s profilem by tiše přepisovala | Programové spuštění s výchozím profilem | [ImageBatchTaskService.cs:30](../src/Modules/ImageConverter/ImageConverter.Module/ImageBatchTaskService.cs#L30); [ConverterProfile.cs:104](../src/Modules/ImageConverter/ImageConverter.Module/ConverterProfile.cs#L104); [ConverterSettingsPanel.cs:86](../src/Modules/ImageConverter/ImageConverter.Module/ConverterSettingsPanel.cs#L86); [BatchPublication.cs:107](../src/RadimHub.ImageProcessing/BatchPublication.cs#L107) | [O] |
| F-04 | Střední | Nepřetržité překreslování: časovač 60 ms běží i v nečinnosti a ve skryté záložce, každý tik volá `_progress.Pulse()` → `Invalidate()`. Zbytečná zátěž CPU a v rozporu s principy ADX a RH-071 | Prism otevřený na pozadí | [ConverterWorkspace.cs:135](../src/Modules/ImageConverter/ImageConverter.Module/ConverterWorkspace.cs#L135); [Layout.cs:235](../src/Modules/ImageConverter/ImageConverter.Module/ConverterWorkspace.Layout.cs#L235) | [O] |
| F-05 | Střední | Každý další import znovu prohledá a nativně zkontroluje **celý** stávající seznam (fyzická deduplikace); u tisíců položek se každé přidání prodlužuje | 5 000 položek + přetažení jednoho souboru | [ConverterWorkspace.cs:167](../src/Modules/ImageConverter/ImageConverter.Module/ConverterWorkspace.cs#L167) | [O] kód, [P] dopad neměřen |
| F-06 | Střední | Každý náhled a import je samostatná úloha TaskService. Přehled úloh zaplaví „Náhled · soubor“; historie (~100) vytlačí výsledky dávek; běžící náhled krátce blokuje zavření záložky (Busy) | Procházení seznamu šipkami | [ConverterWorkspace.cs:224](../src/Modules/ImageConverter/ImageConverter.Module/ConverterWorkspace.cs#L224); [TaskService.cs:56](../src/RadimHub.Core/TaskService.cs#L56); [ModuleHost.cs:102](../src/RadimHub.Core/ModuleHost.cs#L102) | [O] |
| F-07 | Střední | Dávka i import drží otevřený stream a uzel každého zdroje po celou dobu (FileShare.Read): originály nelze mezitím měnit, přejmenovat ani smazat; 20 000 zdrojů ≈ 40 000 handle | Dlouhá dávka; jiná aplikace chce zapsat do originálu | [BatchPlan.cs:72](../src/RadimHub.ImageProcessing/BatchPlan.cs#L72) | [O] kód, [P] limity handle neměřeny |
| F-08 | Nízká | O(n²) kontrola domén identit při plánování (`Identities.All` pro každý soubor) | 20 000 souborů | [BatchPlan.cs:87](../src/RadimHub.ImageProcessing/BatchPlan.cs#L87) | [P] neměřeno (test 2 000 souborů prošel) |
| F-09 | Střední (kompatibilita) | JPEG s daty za značkou EOI (běžné u některých fotoaparátů a telefonů) se odmítne jako neplatný; také aritmetické a 12bitové JPEG | Fotografie z telefonu s přívěskem | [Preflight.cs:49](../src/RadimHub.ImageProcessing/Preflight.cs#L49), [68](../src/RadimHub.ImageProcessing/Preflight.cs#L68) | [O] pravidlo, [P] četnost v praxi |
| F-10 | Nízká | Režim Doplnit ignoruje kotvu (vždy střed) | Doplnění do rámečku s kotvou dole | [ImageTransforms.cs:125](../src/RadimHub.ImageProcessing/ImageTransforms.cs#L125) | [O] |
| F-11 | Nízká | Tichý přeskok nepodporovaných souborů ve složce (U-11) | Složka s HEIC | [BatchPlan.cs:144](../src/RadimHub.ImageProcessing/BatchPlan.cs#L144) | [O] |
| F-12 | Nízká | Zavření záložky zahodí seznam i výsledky dávky (bez CSV nevratně) | Omylem zavřená záložka po dávce | RADIMNEXUS.md (RN-02.1) | [O] |
| F-13 | Info | Overwrite nefunguje bez TxF; budoucí Windows bez KTM by ho tiše vypnuly (bezpečně) | – | A-11 | [P] |

---

## 10. Připravenost na RH-041

| Kritérium | Stav | Zjištění |
| --- | --- | --- |
| Oddělení enginu od UI | **Ano** [O] | `ImageBatchEngine.RunAsync(request, progress, token, confirm)` nemá závislost na UI |
| Programové spuštění konverze | **Částečně** [O] | Engine ano; `ImageBatchTaskService` (TaskService integrace) vzniká až s obrazovkou (A-03) |
| Profily bez otevření modulu | **Částečně** [O] | `ImageConverterServices` žije v Shellu, ale převod profil → nastavení je `internal` (A-04) |
| Životní cyklus služby | **Nevyhovuje** [O] | Žádná služba nezávislá na obrazovce; `IModule` nemá „headless“ režim |
| TaskService | **Částečně** [O] | Funguje; ale úloha s `ModuleId = "ImageConverter"` blokuje zavření záložky Prismu ([ModuleHost.cs:102](../src/RadimHub.Core/ModuleHost.cs#L102)) a historie má jen ~100 položek |
| Ochrana před duplicitním zpracováním | **Nevyhovuje** [O] | Deduplikace jen v rámci jedné dávky; žádná trvalá evidence zpracovaných souborů (RH-039) |
| Ochrana originálů | **Ano** [O] | Protected sources, identita, no-replace |
| Bezpečné výstupy | **Částečně** [O] | Publikace je bezpečná, ale F-01 (kolize v dávce), F-03 (tichý Overwrite) a smyčka vstup–výstup u režimu „Přímo vedle originálů“ nejsou ošetřené pro automatizaci |
| Soubory s probíhajícím zápisem | **Částečně** [P] | Otevření s FileShare.Read selže sdílením → položka Failed (Io); chybí čekání na stabilitu a opakování |
| Síťové složky | **Nevyhovuje** [O] | SMB čtení i zápis zakázány do C4d (D-06) |
| Souběh s UI | **Riziko** [O] | F-02: modální dialog Prismu zastaví publikaci automatizace |
| Zálohy/obnova | **Částečně** [O] | `TaskService.PauseModules` pozastaví úlohy podle ID modulu; automatizace musí být do obnovy zahrnuta |
| Tray, InfoCenter, oznámení | **Neexistuje** [O] | Závisí na RH-071, RH-069, RH-012 |

**Architektonické zábrany, kterým se má modernizace vyhnout** [N]:

1. Nepřidávat další logiku dávky do `ConverterWorkspace`; nové funkce (pipeline, názvy, cílová velikost) stavět
   v ImageProcessing nebo v nové UI-nezávislé vrstvě modulu.
2. Profil musí zůstat **úplným a samostatným popisem konverze** (bez závislosti na stavu obrazovky), s veřejným převodem
   na `ImageBatchSettings`.
3. Rozhodování o přepisu nesmí vyžadovat UI; politika pro automatizaci = Skip/Number, Overwrite jen interaktivně.
4. Brána publikace nesmí čekat na uživatele (F-02).
5. Plánovač musí umět rezervovat cíle v rámci dávky (F-01) – nutné i pro šablony názvů RH-025.
6. Úlohy automatizace potřebují vlastní identitu v TaskService (jiné `ModuleId` nebo příznak), aby neblokovaly záložku.

---

## 11. Návrh zbývajících vývojových etap

### 11.1 Posouzení současného rozdělení

Roadmapa: IC-A audit, IC-B pipeline, IC-C geometrie a RH-051, IC-D velikost/grafika, IC-E náhledy/profily/názvy,
IC-F experimentální duplicity (8–12 bloků). Rozdělení v zásadě odpovídá, navrhuji tři úpravy:

1. **IC-B rozšířit o stabilizaci a vyjmutí orchestrace z UI** (F-01–F-04, F-06, A-01–A-04). Bez toho by každá další
   etapa zvětšovala `ConverterWorkspace` a RH-041 by později vyžadoval přepis. Pipeline RH-004 je přirozeně tatáž práce.
2. **RH-003 (reorganizace nastavení) přesunout do IC-C**, kde vzniknou samostatné záložky RH-006 a RH-028; nastavení
   se reorganizuje jednou, nad novým modelem operací, ne dvakrát.
3. **RH-009 vyjmout z IC-E** (hotovo v RH-050); IC-E zúžit na náhledy (RH-023) a názvy (RH-025/045) + aktualizaci návodu.
   Kvalifikaci celé kapitoly zařadit jako poslední blok IC-F.

### 11.2 Etapy

Náročnost: body z deseti (roadmapa pro Image Converter celkem 6,5); bloky = předávací bloky podle AGENTS.md.

#### IC-B – Stabilizace a pipeline core
- **Cíl:** Opravit nalezené chyby, vyjmout orchestraci z UI a zavést model posloupnosti operací se zachováním výsledků.
- **Rozsah:** B1 opravy F-01 (rezervace cílů v plánu), F-02 (dotaz mimo bránu), F-03 (Overwrite bez callbacku odmítnout
  nebo vyžadovat výslovný příznak), F-04 (časovač jen při práci a viditelnosti), F-06 (náhledy mimo historii TaskService
  nebo sloučené). B2 UI-nezávislá vrstva „konverzní úloha“ v modulu (sestavení requestu, ochrana originálů, retry,
  výsledky) a veřejný převod profil → `ImageBatchSettings`. B3 RH-004 v ImageProcessing: seznam operací s pevnou kostrou,
  validace, výchozí posloupnost = dnešní pořadí; profil v2 s migrací; UI editor pořadí (seznam s přesunem a vypnutím).
- **Komponenty:** ImageProcessing (MINOR), Prism (MINOR), případně Core (pokud se mění TaskService), ImageDownloading (kvůli
  A-05 jen rebuild a testy).
- **RH:** RH-004, část RH-011; připravuje RH-041, RH-039, RH-042.
- **Závislosti:** žádné mimo IC-A; rozhodnutí Q1, Q3, Q4.
- **Rizika:** migrace profilů a záloh (A-12); regrese bezpečné publikace; dopad změny `BatchPublication` na Synapse.
- **Náročnost:** 2,5 / 10, 3 bloky.
- **Kritéria dokončení:** F-01–F-04, F-06 opraveny s novými testy; stávající sady ImageProcessing, ImageBatch,
  ImageDownloading a Prism zelené; profil v1 se načte a dá bitově shodný výstup jako dnes; dávku lze spustit bez obrazovky
  (test); vizuální kontrola editoru pořadí v obou motivech.

#### IC-C – Geometrie a reorganizace nastavení
- **Cíl:** Úplná geometrie a srozumitelná nastavení.
- **Rozsah:** RH-005 (nejkratší strana, přesné rozměry s volbou zachování poměru, cílový poměr stran); RH-006 (číselný
  ruční ořez, rozšířený automatický ořez – barva/tolerance); RH-028 (plátno, okraje, výplň libovolnou barvou, pozadí
  JPEG, 9 kotev, oprava F-10); RH-051 (filtry převzorkování); RH-003 (nemodální panel, záložky Rozměry / Ořez /
  Automatický ořez / Plátno / Formát / Metadata / Výstup, zpřístupnění parametrů z U-04).
- **Komponenty:** ImageProcessing, Prism; Synapse jen pokud RH-051 dostane volbu i tam (roadmapa to uvádí).
- **RH:** RH-003, RH-005, RH-006, RH-028, RH-051.
- **Závislosti:** IC-B (model operací); pro vzhled vhodně ADX-01 (Q2).
- **Rizika:** rozsah UI; kompatibilita profilů; RH-051 v Synapse = dopad na druhý modul.
- **Náročnost:** 2 / 10, 2–3 bloky.
- **Kritéria:** testy rozměrů a kotev pro všechny režimy; výchozí profil dává stejný výsledek; vizuální kontrola
  panelů v obou motivech, 100–200 % DPI a v malém okně.

#### IC-D – Velikost výstupu a grafika
- **Cíl:** Cílová velikost souboru a grafické vrstvy.
- **Rozsah:** RH-024 (iterativní hledání kvality/rozměru s horním limitem pokusů a definovaným chováním při nedosažení);
  RH-026 (obrázkový vodoznak/logo s kotvou, průhledností a měřítkem; textový štítek až po schválení policy a fontu).
- **Komponenty:** ImageProcessing, Prism; Backup (pokud logo patří do profilu, Q6).
- **RH:** RH-024, RH-026.
- **Závislosti:** IC-B (operace vodoznaku v posloupnosti), IC-C (kotvy).
- **Rizika:** výkon RH-024 (násobné kódování); bezpečnost vkládaných souborů log (musí projít stejným preflightem);
  záloha binárních příloh profilu.
- **Náročnost:** 1,5 / 10, 2 bloky.
- **Kritéria:** deterministický výsledek RH-024 s testy hranic; logo prochází preflightem; vizuální kontrola výsledků.

#### IC-E – Náhledy a názvy
- **Cíl:** Vidět výsledek před spuštěním a řídit názvy.
- **Rozsah:** RH-023 (náhled výsledku s aktuálním nastavením přes engine, velikost podle panelu a DPI, zoom 1:1, posun,
  porovnání posuvníkem/vedle sebe, odhad velikosti souboru); RH-025 + RH-045 (šablony názvů s proměnnými – název,
  počítadlo, datum, rozměry, formát – nad zobecněným FileNaming, s náhledem a rezervací z IC-B); RH-042 lehký přehled
  plánovaných cílů a kolizí; aktualizace uživatelského návodu (U-13).
- **Komponenty:** ImageProcessing, FileNaming (první verze a CHANGELOG), Prism; Synapse jen rebuild/test, pokud se
  FileNaming mění kompatibilně.
- **RH:** RH-023, RH-025, RH-045, RH-042 (část).
- **Závislosti:** IC-B (rezervace cílů), IC-C (nemodální panel).
- **Rizika:** výkon a paměť náhledů (Admission 2, U-12); zpětná kompatibilita FileNaming pro Synapse.
- **Náročnost:** 2 / 10, 2 bloky.
- **Kritéria:** náhled výsledku odpovídá skutečnému výstupu (pixelový test); šablony bez kolizí; Synapse beze změny chování.

#### IC-F – Duplicity (experimentální) a kvalifikace
- **Cíl:** Rozšířená detekce duplicit a uzavření kapitoly.
- **Rozsah:** RH-027 – SHA-256 (převzít z ImageDownloading), shoda dekódovaných pixelů, experimentální perceptuální
  podobnost s testovací sadou, přehled a potvrzení, bez automatického mazání. Závěrečná kvalifikace: kompletní regrese,
  DPI, motivy, výkon velkých dávek (F-05, F-07, F-08), dokumentace a příprava vydání.
- **Komponenty:** ImageProcessing, Prism.
- **RH:** RH-027.
- **Závislosti:** IC-B až IC-E.
- **Rizika:** falešné shody perceptuálního hashe; výkon na velkých sadách.
- **Náročnost:** 1,5 / 10, 1–2 bloky.
- **Kritéria:** přesné metody bez falešných shod na testovací sadě; experiment jasně označen; kompletní regrese zelená.

**Celkem:** 10–12 bloků, odhad 9–10 bodů proti 6,5 v roadmapě (navýšení o stabilizaci, oddělení orchestrace a
kvalifikaci). RH-041 zůstává v etapě 8 (W) a po IC-B bude mít připravené rozhraní.

### 11.3 Rozlišení typů práce

| Typ | Položky |
| --- | --- |
| Nezbytné architektonické úpravy | IC-B2 (orchestrace mimo UI, veřejný převod profilu), IC-B3 model operací + profil v2, oprava globální brány (F-02) |
| Opravy chyb | F-01, F-02, F-03, F-04, F-06, F-10; zvážit F-05, F-09 (Q7) |
| Funkční rozšíření | RH-004, RH-005, RH-006, RH-028, RH-051, RH-024, RH-026, RH-023, RH-025/045 |
| Ergonomická vylepšení | RH-003, U-01, U-02, U-04–U-10, aktualizace návodu |
| Volitelné experimentální | RH-027 perceptuální podobnost |

### 11.4 Kandidáti k diskusi (mimo schválenou roadmapu)

Nejsou zařazeni do etap; vyžadují rozhodnutí uživatele.

| ID | Kandidát | Poznámka |
| --- | --- | --- |
| K-01 | Čtení HEIC/HEIF | Licence HEVC (libde265), policy, distribuce |
| K-02 | Výstup ICO v Prismu | Převzít zapisovač z ImageDownloading |
| K-03 | Import z URL v Prismu | Využít ImageDownloading (RH-043), bez druhého správce obrázků |
| K-04 | Vestavěné předvolby (Produktová fotografie, Energetický štítek) | `ImageConversionPresets` už existují v enginu |
| K-05 | Zachování seznamu a výsledků po zavření záložky/restartu | Souvisí s RH-039 |
| K-06 | Návrat filtru „jen chyby“ a vyhledávání | Odstraněno v 0.3.0; u velkých seznamů užitečné |
| K-07 | Otevřít originál / zobrazit v Průzkumníku s označením souboru | Navazuje na RH-001 v Pathfinderu |
| K-08 | Ruční otočení/převrácení, doostření po zmenšení | Nové operace pipeline |
| K-09 | Tolerantní čtení JPEG s daty za EOI | Bezpečnostní posouzení nutné (F-09) |
| K-10 | Volitelný počet pracovníků | Dnes 2, globální Admission 2 |

---

## 12. Otázky a rozhodnutí vyžadující souhlas uživatele

| # | Otázka | Doporučení |
| --- | --- | --- |
| Q1 | Výchozí kolizní politika Prismu je „Dotázat se na přepis“ (Overwrite), engine má Skip. Ponechat? Smí automatizace (RH-041) vůbec použít Overwrite? | Ponechat pro interaktivní práci; automatizace jen Skip/Number |
| Q2 | Pořadí kapitoly IC vůči ADX (2b) a System Tray (2c), které roadmapa řadí dříve | IC-B (bez UI redesignu) lze kdykoli; IC-C/IC-E s většími UI změnami až po ADX-01 |
| Q3 | Rozsah RH-004: plně volné pořadí, nebo pevná kostra (dekódování/orientace/sRGB na začátku, metadata/kódování na konci) a řaditelné jen editační operace? | Pevná kostra |
| Q4 | Profil v2: jednosměrná migrace s ochrannou kopií (jako katalog XML) a akceptace, že starší sestavení nové profily a zálohy nepřečtou? | Ano, jednosměrně s kopií a dokumentací návratu |
| Q5 | Má RH-051 zasáhnout i Synapse v rámci IC-C, nebo nejdřív jen Prism? | Engine + Prism; Synapse samostatně |
| Q6 | Vodoznak/logo: ukládat soubor loga do profilu (a tedy do zálohy), nebo jen cestu? | Cesta + kontrola dostupnosti; binární přílohy až po rozhodnutí o zálohách |
| Q7 | Řešit v IC-B také výkon importu (F-05) a toleranci JPEG (F-09)? | F-05 ano (měření), F-09 jako kandidát K-09 |
| Q8 | RH-024 při nedosažitelné cílové velikosti: chyba, nebo nejlepší dosažený výsledek s varováním? | Nejlepší výsledek s varováním a volbou „odmítnout“ v profilu |
| Q9 | Smazat pomocné snímky `artifacts/ica-audit/` po převzetí auditu? | Ano, jsou regenerovatelné |
| Q10 | Zařadit některé kandidáty K-01 až K-10? | Nejdřív K-04 a K-05 (malé, užitečné) |

### 12.1 Rozhodnutí uživatele (7. 12. 2026)

Uživatel schválil všechna rozhodnutí Q1–Q10 se zpřesněním; závazné znění je v [PRISM_IC_B.md](PRISM_IC_B.md#11-schválená-rozhodnutí-q1q10).

| # | Rozhodnutí |
| --- | --- |
| Q1 | Interaktivně výchozí Dotázat se (přeskočit, přečíslovat, přepsat; kolize uvnitř dávky před zpracováním; hromadné rozhodnutí). Automatizace výchozí Přečíslovat, volitelně Přeskočit, přepis jen po explicitním povolení. Převod profilu přepis neautorizuje. Originály chráněny vždy. |
| Q2 | Dokončit Prism (IC-B až IC-F) před ADX a System Tray, potom Scribe. IC-C ani IC-E nejsou blokovány ADX-01. |
| Q3 | Pevná kostra s volně řaditelnými editačními operacemi (Drag & Drop, opakování, parametry instance). |
| Q4 | Jednosměrná migrace profilů na v2 s ochrannou kopií, ověřením, importem v1 a obnovou starších záloh. |
| Q5 | RH-051 v IC-C ve společném enginu a v Prismu; Synapse funkčně beze změny. |
| Q6 | Interní knihovna grafických podkladů Prismu (IC-D) místo pouhé cesty k souboru. |
| Q7 | F-05 v IC-B podle měření; F-09/K-09 v backlogu. |
| Q8 | RH-024 v IC-D s nižší prioritou; nejlepší výsledek s varováním nebo nepublikovat podle profilu. |
| Q9 | Snímky `artifacts/ica-audit/` odstranit. |
| Q10 | K-03 až K-07 do IC-E (RH-070, RH-073 až RH-076); K-01, K-02, K-08 až K-10 v backlogu. |

### 12.2 Stav nálezů během IC-B

| Nález | Stav |
| --- | --- |
| F-01 | Vyřešeno v IC-B B1 – reprodukováno na původním kódu, deterministické plánování a rezervace výstupů ([důkaz](evidence/prism-ic-b/f01-repro.log)) |
| F-02 | Vyřešeno v IC-B B1 – rozhodnutí mimo publikační bránu, nové ověření identity cíle |
| F-03 | Vyřešeno v IC-B B1 – `Ask` vs. autorizovaný `Overwrite`; `Ask` bez řešitele je odmítnut; doplní B2 (neinteraktivní režim) |
| F-04 | Vyřešeno v IC-B B1 – časovač jen při práci, pozastaven ve skryté záložce a minimalizaci |
| F-05 | Zlepšeno v IC-B B1 podle měření, viz [PRISM_IC_B.md](PRISM_IC_B.md#6-stav-předání) |
| F-06 | Vyřešeno v IC-B B1 – náhledy jako interní sledovaná práce mimo historii TaskService |
| A-xx orchestrace v UI | Řeší IC-B B2 |
| RH-004 / pipeline | Řeší IC-B B3 |
| F-10 | IC-C |
| F-09 / K-09 | Backlog |

---

## 13. Doporučený další postup

1. Uživatel posoudí audit a rozhodne Q1–Q4 (blokují zadání IC-B).
2. Připravit zadání `docs/PRISM_IC_B.md` (schválené zadání + Stav předání) se třemi bloky B1–B3 podle §11.2.
3. Začít blokem **B1 Stabilizace** – malý, nízkorizikový, s okamžitým přínosem (F-01–F-04, F-06) a bez změny formátu dat.
4. Teprve po B2 (orchestrace mimo UI) rozšiřovat funkce; RH-041 neimplementovat, jen udržovat rozhraní z §10.
5. Aktualizaci roadmapy (stavy RH-003, RH-042, rozdělení IC-B až IC-F, kandidáti) provést až po schválení auditu.

---

## Provedené ověření

- **Kód:** úplné čtení modulu Prism, ImageProcessing (kromě detailů AVIF/HEIF preflightu a Win32 pomocníků, které
  jsem procházel výběrově), relevantních částí ImageDownloading, FileNaming, Core (`TaskService`, `ModuleHost`),
  Contracts, Profiles a kompozice Shellu.
- **Dokumentace:** ROADMAP, RADIMNEXUS (části Prism), ADAPTIVE_DESKTOP_EXPERIENCE, MODULE_DESIGN_GUIDELINES,
  IMAGE_PROCESSING_ARCHITECTURE, uživatelský návod, changelogy Prism, ImageProcessing, Core, Contracts, Profiles, Integration.
- **Nově spuštěno:** `RadimHub.Tests --converter-workspace-release` nad existujícím sestavením testů ze 7. 12. 2026 09:32
  (od posledního commitu s kódem se měnila jen dokumentace) – **PASS 1/1**, snímky Dark/Light v `artifacts/ica-audit/workspace/`.
- **Nespuštěno (záměrně):** sady ImageProcessing, ImageBatch, ImageDownloading a kompletní regrese – audit nemění kód;
  počty testů jsou spočítány ze zdrojů, nikoli z běhu. Reprodukce F-01, měření F-05/F-07/F-08, snímky při vyšším DPI,
  v malém okně a na 4K a kontrola baseline artworku (D-09) nebyly provedeny.

---

## Doplnění po IC-C (8. 12. 2026)

Audit zůstává záznamem stavu ze 7. 12. 2026; změny po IC-C shrnuje tato tabulka (podrobnosti
[PRISM_IC_C.md](PRISM_IC_C.md)). Na větvi `feature/prism-modernization`, bez merge do `main` a bez vydání verzí.

| ID | Stav po IC-C |
| --- | --- |
| RH-003 | Nemodální panel ve workspace s konceptem, Použít/Zrušit a stavem vůči profilu; editory podle vybrané instance kroku; sekce Formát / Úpravy obrazu / Metadata / Výstup |
| RH-005 | Doplněno: nejkratší strana (Pokrýt rámeček), přesně W × H s deformací jen výslovně, cílový poměr stran se strategiemi zachovat / oříznout / doplnit / deformovat |
| RH-006 | Doplněno: ruční ořez (okraje, obdélník, poměr; px a %) a automatický ořez (barva rohu, zadaná barva, průhlednost; tolerance, odsazení); legacy bílý ořez beze změny. Místo samostatných záložek editor vybraného kroku |
| RH-028 | Doplněno: plátno (přesně, relativně, %, poměr; menší plátno ořízne jen výslovně), okraje px/%, 9 kotev s voličem 3 × 3, výplň s alfou, pozadí JPEG |
| RH-051 | Hotovo: Lanczos (výchozí, bitově beze změny), Mitchell, bikubický, bilineární, nejbližší soused – parametr kroku; Synapse beze změny |
| F-10 | Opraveno pro kroky pipeline (`PadAnchor`, test 9 kotev); pevné volby zůstaly beze změny |
| U-04 | Opraveno: progresivní JPEG, pozadí JPEG, rychlost AVIF, počet barev GIF jen pro relevantní formát; výplň libovolnou barvou s krytím |
| U-05 | Opraveno: modální dialog nahrazen nemodálním panelem |

## Doplnění po IC-D (8. 12. 2026)

Stav po implementaci IC-D před nezávislým review (podrobnosti [PRISM_IC_D.md](PRISM_IC_D.md)). Na větvi
`feature/prism-modernization`, bez merge do `main` a bez vydání verzí.

| ID | Stav po IC-D |
| --- | --- |
| RH-026 | Implementováno pro rastrovou grafiku: interní knihovna podkladů Prismu (spravované kopie adresované SHA-256, stabilní ID, kategorie, náhled, deduplikace, limity, kontrola použití před odstraněním), krok pipeline „Vložit grafiku“ (velikost se zachovaným poměrem, 9 kotev, odsazení px/%, krytí, filtr, přesah odmítnout/oříznout), balíček profilu s podklady, záloha Prismu v3 s knihovnou a třetí cíl obnovy. Text, fonty, rotace a režimy prolnutí mimo rozsah |
| RH-024 | Implementováno: cílová velikost v pevném závěru (JPEG, ztrátový WebP, AVIF), hledání nejvyšší vyhovující kvality s omezeným počtem pokusů, volitelné zmenšení, politika uložit nejmenší s varováním / neukládat, diagnostika ve výsledku a v CSV, profil a UI |

Nezávislé review IC-D (opravy IC-D7, 8. 12. 2026, [PRISM_IC_D.md](PRISM_IC_D.md) kap. 6): potvrzeno a opraveno –
integrita kopií podkladů při obnově, opakovaném importu a importu balíčku (oprava ze zdravé kopie bez změny identity,
změna mezi náhledem a provedením), souhrnný limit dekódovaných podkladů 32 Mpx na konverzi, pokus cílové komprese nad
limitem výstupu, doplňkové kvality při nemonotónním kodeku (měřeno), náhledy všech formátů knihovny přes engine,
import obyčejného profilu s chybějícími podklady. Vyvráceno: export profilu a záloha poškozenou kopii nepřenesou
(odmítnou ji). Zbývá: cílová komprese u WebP/AVIF nemusí najít nejvyšší vyhovující kvalitu (zdokumentováno).


## Doplnění po IC-E (9. 12. 2026)

Stav po závěrečné kvalifikaci IC-E8 před nezávislým review (podrobnosti [PRISM_IC_E.md](PRISM_IC_E.md)). Na větvi
`feature/prism-modernization`, bez merge do `main` a bez vydání verzí.

| ID | Stav po IC-E |
| --- | --- |
| RH-023 | Implementováno (E1): náhled skutečného výsledku zakódovaného enginem stejnou cestou jako dávka (`ImagePreviewRenderer`), režimy originál, výsledek, vedle sebe a dělicí čára, zoom kolem kurzoru, 1:1, posun, přesný výpočet cílové velikosti na žádost; U-03 vyřešeno |
| RH-006 | Doplněno (E2): grafický editor ručního ořezu nad náhledem (tah, posun, 8 úchytů, klávesnice, poměr stran, px a %), zapisuje existující krok `crop` |
| RH-045 | Implementováno (E3): obecná šablona `FileNameTemplate` ve FileNaming (`{Name}`, `{Extension}`, `{Format}`, `{Counter}`, `{Date}`, `{Width}`, `{Height}`), profil, plán dávky, stabilní číslo při retry; `ImageNamePlanner` (Synapse) beze změny |
| RH-025 | Implementováno v Prismu (E3): přejmenování zdrojů bez konverze (`FileRenameRule`, plán, kontrola identity, kolize, výměny a cykly, zrušení); bez návratu (Undo) |
| RH-042 | Implementováno pro Prism (E4): plán dávky bez zápisu a rezervací (cíle, kolize, rozměry, chyby), dávka z plánu; obecný dry run pro další moduly a automatizaci zůstává |
| RH-070 (K-03) | Implementováno (E5): import z adres URL přes ImageDownloading s jeho limity, spravované úložiště `downloads\`, zobrazitelná adresa bez citlivé části |
| RH-073 (K-04) | Implementováno (E5): vestavěné předvolby Produktová fotografie a Energetický štítek odlišené od profilů |
| RH-074 (K-05) | Implementováno (E6, opravy IC-E6.1 a IC-E6.2): pracovní seznam `worklist.json` (formát 3, revize, ochrana cizích, nečitelných a novějších dokumentů), poslední výsledky, přerušené dávky se záznamem startu, evidence vlastních stažených souborů se SHA-256 a mazání ověřeným handlem |
| RH-075 (K-06) | Implementováno (E7, IC-E7.1): vyhledávání, filtry stavu a formátu, rozsah dávky (celý seznam, vybrané, zobrazené), výběr podle identity, synchronizace čekajícího hledání před akcemi |
| RH-076 (K-07) | Implementováno pro Prism (E7, IC-E7.1): kontextové akce položky nad sdílenou `RadimHub.Controls.ShellLocations`, ověřeno i skutečným shellem Windows; Pathfinder nemigrován |
| RH-039 | Beze změny, mimo rozsah IC-E: pracovní seznam uchovává jen poslední výsledek každé položky, ne trvalou historii zpracování |
| §6.1 | `RadimHub.ImageProcessing` nově odkazuje na `RadimHub.FileNaming` (bez UI a bez vlastních závislostí); pravidlo „engine neodkazuje na Contracts, Core, Shell ani moduly“ platí dál (test B3 upřesněn v IC-E8) |

Kandidáti K-03 až K-07 jsou tím realizováni; K-01, K-02 a K-08 až K-10 zůstávají v backlogu. Otevřené body pro IC-F
(paměť souběžných dávek s grafikou, snapshoty v `PrismConversionSession`, závěrečná kvalifikace a známá omezení IC-E)
eviduje [PRISM_IC_E.md](PRISM_IC_E.md) kap. 5.4 a 5.5.

## Doplnění po IC-F (9. 12. 2026)

IC-E uzavřeno po review IC-E8 (GO). IC-F provedlo závěrečnou stabilizaci a kvalifikaci bez nových funkcí
([PRISM_IC_F.md](PRISM_IC_F.md)); bez merge a vydání verzí.

| Oblast | Stav po IC-F |
| --- | --- |
| Paměť a životní cyklus | Snímky podkladů v `PrismConversionSession` drží jen volající relace; po dokončení, zrušení i selhání uvolněny. Souběžné programové dávky s grafikou: ~122 MiB spravované paměti na dávku bez souhrnného stropu (riziko pro RH-041, ne vada) |
| Výkon | Velké zdroje, dlouhé dávky, 5000 položek a opakované otevírání bez úniku; PF-01: otevření záložky blokuje UI 1,3–2,7 s (konstrukce panelu nastavení), doporučeno do backlogu |
| Bezpečnost | Junction, hardlink a přesměrování ověřeny na skutečném NTFS; symlinky neověřitelné (oprávnění); síťové cesty mimo deklarovanou podporu enginu – bezpečně odmítnuty |
| Opravy | F-01: politika Přeskočit při souběžné rezervaci názvu očíslovala výstup místo přeskočení (engine, od IC-B5); opraveno s testem |
| RH-027 | Přesunuto do backlogu (rozhodnutí při zahájení IC-F); stav „Částečný základ“ beze změny |

## Uzavření modernizace (IC-RELEASE, 9. 12. 2026)

Modernizace Prismu IC-A až IC-F je uzavřená. Review IC-F skončilo podmíněným GO, podmínky splnila etapa
[IC-RELEASE](PRISM_IC_RELEASE.md): ověření zbývajících selhání na `main` (nesouvisející s Prismem), kvalifikace na druhém
počítači včetně symbolických odkazů, vydání verzí (Prism 0.7.0, ImageProcessing 0.2.0, FileNaming 1.1.0, Controls 0.3.0,
Backup 1.2.0, Profiles 1.1.0) a integrace do `main` s ROADMAP 3.0.

| Nález nebo požadavek auditu | Stav po uzavření |
| --- | --- |
| RH-003 až RH-006, RH-023 až RH-026, RH-028, RH-051, RH-070, RH-073 až RH-075 | Hotovo, v `main` od Prism 0.7.0 |
| RH-042, RH-045, RH-076 | Hotovo jen pro Prism; obecné požadavky zůstávají otevřené |
| RH-027 (duplicity) | Backlog, částečný základ |
| K-01, K-02, K-08 až K-10 | Kandidáti v backlogu bez implementace |
| Připravenost na RH-041 (kap. 10) | Orchestrace bez UI hotova (IC-B); před automatizací zavést souhrnný paměťový limit nebo řízení souběhu dávek s grafikou (IC-F kap. 3) |
| Technický dluh | PF-01 (otevření záložky 1,3–2,7 s), SMB/NAS neověřeno, volitelná self-contained distribuce – v ROADMAP „Technický dluh“ |
