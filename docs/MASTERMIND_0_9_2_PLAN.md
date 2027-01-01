# Mastermind 0.9.2: vlastní SVG ikony, SVG ilustrace a vektorové značky

**Stav: dokončeno, sloučeno do `main` a vydáno 1. 1. 2027 jako Mastermind `0.9.2`.** Návrh rozsahu, bezpečnostních limitů, testování a akceptace schválil Radim 1. 1. 2027. Navazuje na vydaný Mastermind `0.9.1` (`main` `c2bdc25`) a [plán 0.9.0](MASTERMIND_0_9_0_PLAN.md#p2-rozdělení-na-tři-vydání).

## 1. Záměr

- Importovat vlastní statické `.svg` ikony do knihovny ikon (stejně jako PNG) a vkládat statické `.svg` ilustrace do témat se zachováním skutečné vektorové ostrosti při zoomu i v exportu do SVG a PDF.
- Nahradit kreslení znaků na tématech ze systémového písma `Segoe UI Symbol` jednotnými vektorovými `SKPath` značkami, bez ztráty kompatibility starších map.
- Jeden uživatel, Windows 11; bezpečné čtení cizích SVG souborů bez cizích knihoven a bez změny společných částí aplikace.

## 2. Schválený rozsah

Všechny změny zůstávají uvnitř `src/Modules/Mastermind` (žádné nové NuGet balíčky ani změny v `Shell`, `Core`, `Contracts`, `Controls`, `Backup`, `Restore`).

1. **Bezpečný statický SVG parser a SkiaSharp vektorový renderer (`SafeSvg.cs`):**
   - `System.Xml.Linq` (`DtdProcessing.Prohibit`, `XmlResolver = null`) + `SKPath.ParseSvgPathData` + nativní SkiaSharp kreslení bez rastrové náhrady.
   - Podporované prvky: `svg`, `g`, `title`, `desc`, `path`, `rect`, `circle`, `ellipse`, `line`, `polyline`, `polygon`; transformace `translate`, `scale`, `rotate`, `matrix`; barvy (`#RGB`, `#RRGGBB`, `#RRGGBBAA`, `rgb()`, základní CSS názvy, `currentColor`, `none`), `stroke-*`, `opacity`/`fill-opacity`/`stroke-opacity`, `fill-rule` (včetně bezpečné prezentační podmnožiny inline `style`).
   - Přísné odmítnutí: DTD/`DOCTYPE`, `script`, `foreignObject`, `image`, `use`, `animate*`, `style` element, `on*` atributy, `href`/`xlink:href`, `url(...)`, `http(s):`, `file:`, `data:`, `javascript:`, hloubka > 16, > 512 prvků, > 256 KiB (ikona) / > 512 KiB (ilustrace).
2. **Vlastní SVG ikony v knihovně a na uzlech:**
   - Import v `IconGalleryDialog` přijímá `*.png;*.svg`; `library.mmpack` ukládá PNG pod `icons/<sha>.png` a SVG pod `icons/<sha>.svg` se stejnou SHA-256 deduplikací, limitem 128 ikon, oblíbenými, schránkou, šablonami i Backup V2.
3. **Statické SVG ilustrace na uzlech (přes `Picture`):**
   - Vložení obrázku přijímá `*.png;*.jpg;*.jpeg;*.svg`; `Picture` uchová původní validované SVG (a vygeneruje náhled PNG pro inspektor), při kreslení na plátno, do PDF i do SVG exportu kreslí přímo vektorově.
4. **Vektorové značky na tématech (`NodeCardLayout.cs` + `Renderer.cs`):**
   - Znaky `Symbol` (hvězda, vlajka, žárovka, srdce, otazník, varování) a indikátory (hotovo/nehotovo, poznámka, externí odkaz, interní odkaz, přílohy, vlastní pole) se kreslí čistě vektorově přes `SKPath` / `IconLibrary.DrawBuiltIn` místo znaků `Segoe UI Symbol`. Data starých map se nemění.
5. **Formát `.mmind` verze 8 (`MapFile.cs`):**
   - Zvýšení `CurrentVersion` na **8** se striktním zákazem SVG dat v souborech verze ≤ 7. Staré mapy v1–v7 se otevírají beze změny.

## 3. Testy a akceptace

- **Nová cílená sada `--mastermind-092`:** validní SVG ikony i ilustrace (všechny tvary, transformace, `currentColor`, zoom, save/load v8, schránka, šablony, Backup V2 round-trip, kontrola skutečných vektorových `<path>` prvků v SVG exportu), odmítnutí nebezpečných/vadných SVG (DTD, `<script>`, `onclick`, `foreignObject`, `http://`, `data:`, hloubka > 16, > 512 prvků, nadlimitní velikost) beze změny mapy ani knihovny, zákaz SVG ve falešném v7 archivu, vektorové značky na tématech a načtení starých map.
- **Relevantní existující sady:** `--mastermind-gs`, `--mastermind-gs-rf`, `--mastermind-gs-storage`, `--mastermind-090`, `--mastermind-091`, `--mastermind-dx`, `--mastermind-backup` + vizuální kontrola skutečného okna (galerie ikon s SVG, uzel s SVG ilustrací při zvětšení, vektorové značky, světlo/tma).

## Stav předání

- **1. 1. 2027:** implementace dokončena a ověřena na větvi `feature/mastermind-0.9.2` (připraveno ke schválení sloučení a vydání `0.9.2`).
- **Dokončeno:**
  - **Bezpečný statický SVG parser a vektorový renderer** (`SafeSvg.cs`): bez nových NuGet balíčků, `DtdProcessing.Prohibit`, `XmlResolver = null`, podpora `svg`, `g`, `title`, `desc`, `path`, `rect`, `circle`, `ellipse`, `line`, `polyline`, `polygon`, transformací (`translate`, `scale`, `rotate`, `matrix`), `currentColor`, barev a bezpečné prezentační podmnožiny inline `style`; přísné odmítnutí DTD, `<script>`, `on*`, `foreignObject`, `<image>`, `<use>`, `<animate*>`, `<style>`, `url(`/`http:`/`https:`/`file:`/`data:`/`javascript:`, hloubky > 16, > 512 prvků a nadlimitní velikosti.
  - **Vlastní SVG ikony v knihovně i uzlech** (`IconLibrary.cs`, `ManagedMaps.cs`, `IconGalleryDialog.cs`): import `*.png;*.svg`, ukládání `icons/<sha>.svg` vedle `icons/<sha>.png` v `library.mmpack`, SHA-256 deduplikace, validace v `ValidateLibraryPackStream`, přenos přes schránku, šablony i čisté obnovení profilu.
  - **Statické SVG ilustrace na uzlech** (`Sheets.cs`, `Renderer.cs`, `Workspace.Inspector.cs`, `Workspace.Documents.cs`): `Picture.Load` přijímá i bezpečné SVG (do 512 KiB), vygeneruje PNG náhled pro inspektor a v plátně, PDF i SVG exportu kreslí přímo vektorově (ověřeno v SVG exportu: žádné vložené rastrové `<image>`).
  - **Vektorové značky na tématech** (`NodeCardLayout.cs`, `Renderer.cs`): `Symbol` (hvězda, vlajka, žárovka, srdce, otazník, varování) a odznaky (`Done`, `Note`, `Link`, `InternalLink`, `Attachments`, `Fields`, `Priority`, `CompactMore`) se kreslí čistě vektorově přes `SKPath` a `IconLibrary.DrawBuiltIn` bez použití `Segoe UI Symbol`.
  - **Formát `.mmind` verze 8** (`MapFile.cs`): striktní odmítnutí SVG dat v souborech v1–v7, zpětné načtení v1–v7 beze změny.
  - **Žádné změny společných částí** (`Shell`, `Core`, `Contracts`, `Controls`, `Backup`, `Restore`).
- **Výsledky testů (Release, 0 varování, 0 chyb):**
  - `--mastermind-092`: **3/3 PASS**
  - `--mastermind-091`: **3/3 PASS**
  - `--mastermind-090`: **4/4 PASS**
  - `--mastermind-gs`: **5/5 PASS**
  - `--mastermind-gs-rf`: **4/4 PASS**
  - `--mastermind-gs-storage`: **1/1 PASS**
  - `--mastermind-dx`: **8/8 PASS**
  - `--mastermind-backup`: **1/1 PASS** (celkem 81/81 v běhu)
  - **Vizuální kontrola:** vlastní SVG ikona (včetně `currentColor` ve světlém i tmavém režimu galerie ikon), SVG ilustrace na uzlu a všechny vektorové značky na ukázkové mapě. Zjištěná vada resetu `SKPaint.Style` za značkou externího odkazu (dutý obrys nadpisu) byla opravena a znovu vizuálně ověřena.
- **1. 1. 2027 (vydání):** verze `RadimHub.Mastermind` zvýšena na `0.9.2`, doplněny `CHANGELOG.md`, `INDEX.md`, `ROADMAP.md` a `MODULE_VERSIONING.md`, ověřeno `--settings-modernization`, sloučeno do `main`, odesláno na `origin/main` a publikováno Release `win-x64` sestavení.
