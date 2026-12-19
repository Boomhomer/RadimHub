# Archivist – AR-06B: Mapová vrstva (P-33 až P-36)

Stav: **19. 12. 2026** · Větev: `feature/archivist-audit` · Výchozí commit: `277baa2f266ce8d0bb5a422481666b7bf129274c` (AR-06A včetně REVIEW-FIX-02 uzavřena nezávislým verdiktem **GO**).

## 1. Rozsah a referenční audit (AR-06B-01)

Referenční aplikace: `Boomhomer/Archivist` @ `fd444d55fcd99ce651bce45f0a8c3390479b8642` (`src/features/map/view.js`, `src/ui/location-picker.js`, `src/features/detail/view-heading.js`, `src/core/state.js`).

Ověřené referenční konstanty a sémantika:
- `DEFAULT_VIEW_FOV = 60°` (rozsah `30°–120°`), `DEFAULT_VIEW_RANGE = 800 m` (rozsah `0–5 000 m`), azimut `[0°, 360°)` (vstup `360°` se normalizuje na `0°`).
- Souřadnice WGS-84 v `location.latitude` / `location.longitude`: plný rozsah `[-90, 90]` × `[-180, 180]`, včetně nulových (`0, 0`) a záporných hodnot. Projekce Web Mercator ořezává zeměpisnou šířku na `±85,05112878°` **pouze pro zobrazení na obrazovce**, nikdy nemění uložené geografické hodnoty.
- Záznamy bez platných GPS souřadnic se na mapě nezobrazují a nedostávají náhradní souřadnice.
- Editace GPS ani směru pohledu nemaže `location.label`, ostatní pole ani neznámé importované vlastnosti.

## 2. Implementovaná architektura (AR-06B-02 až AR-06B-07)

| Komponenta | Soubor | Účel |
| --- | --- | --- |
| Geodetická a projekční vrstva | `src/Modules/Archivist/Archivist.Data/CatalogGeo.cs` | `GeoMath` (Web Mercator, geodetický cílový bod, azimut, vzdálenost, `FlipHeading`, striktní parsování čárky i tečky), `GeoEdit`, `NativeCatalog.SetLocationAndHeading`. |
| Dlaždicový klient OSM | `src/Modules/Archivist/Archivist.Data/MapTileService.cs` | `IMapTileProvider` (testovatelné rozhraní) + `OsmMapTileService` v souladu s OSM Tile Usage Policy: pevný `User-Agent: RadimNexus-Archivist/0.0.0 (+https://github.com/Boomhomer/RadimHub)`, bez `Referer`, max. 2 souběžné požadavky, profilově izolovaná LRU disková cache 64 MiB (`cache/tiles/`), žádný hromadný prefetch, korektní offline degradace (`null`). Žádná data katalogu se na server neodesílají. |
| Model a koncept | `CatalogItem.cs`, `RecordDraft.cs` | Přidány `ViewFov`, `ViewRange` a editace polohy/směru v `RecordDraft` (`SetLocation`, `SetViewHeading`, napojeno na `IsDirty` a `UnsavedDialog`). |
| Nativní mapové plátno | `src/Modules/Archivist/Archivist.Module/UI/MapCanvas.cs` | Čistý WinForms prvek (bez WebView2 a bez nových NuGet závislostí), LRU cache max. 128 bitmap dlaždic, asynchronní načítání se zrušením při posunu/zoomu/zavření, offline souřadnicová mřížka, vždy viditelná atribuce `© OpenStreetMap contributors`, 8px seskupování kolokovaných značek s číselným odznakem, geodetická výseč směru pohledu (P-34), režimy `Browse` / `PickLocation` / `EditHeading`. |
| Stránka Mapa (P-33, P-34) | `src/Modules/Archivist/Archivist.Module/UI/MapView.cs` | Položka **Mapa** (`ArchivistNavMap`) v navigaci Archivistu, přepínač `Celý katalog` / `Jen filtrované`, `Přizpůsobit vše`, `+`/`−`, boční karta vybraného záznamu se seznamem kolokovaných záznamů se stejnými GPS, náhledem sdílejícím AR-06A `ThumbnailManager` (žádná duplicitní cache), a akcemi *Otevřít v galerii*, *Zobrazit obrázek*, *Poloha a směr…*. |
| Editor polohy a směru (P-35, P-36) | `src/Modules/Archivist/Archivist.Module/UI/LocationPickerDialog.cs` | Dialog s interaktivním klikem na mapu (P-35), tažením směru pohledu (P-36), ručním zadáním šířky/délky (čárka i tečka, použitelné offline), azimutu/úhlu/dosahu, tlačítky *Otočit o 180°*, *Odebrat GPS* a *Vymazat směr*, živou validací a potvrzením bez automatického zápisu během tažení. |
| Integrace do workspace a editoru | `ArchivistWorkspace.Map.cs`, `RecordEditor.cs` | Napojení stránky Mapa, ochrana neuložených konceptů (`NavigateGuarded`/`LeaveDraft`), tlačítka *Vybrat na mapě…*, *Směr pohledu…* a *Odebrat GPS* přímo v `RecordEditoru` a *Poloha…* v detailu záznamu. |

## 3. Ověření a testy (AR-06B-08, Release win-x64)

### Datové testy (`RadimHub.Archivist.Tests.exe --only=AR-06B`)
- **6 passed, 0 failed, 0 skipped**:
  - Parsování desetinné čárky a tečky, nulových (`0, 0`) a záporných souřadnic, odmítnutí neplatných / `NaN` / `Infinity` / mimo rozsah.
  - Web Mercator round-trip a geodetické výpočty azimutu/vzdálenosti přes `0°/360°`, vysoké zeměpisné šířky i jižní polokouli.
  - Hraniční hodnoty azimutu (`0–360°`), FOV (`30–120°`), dosahu (`0–5 000 m`) a otočení o 180°.
  - `NativeCatalog.SetLocationAndHeading`: zachování polárních souřadnic bez Web Mercator ořezu, `(0, 0)`, `location.label`, neznámých vlastností a persistence po restartu.
  - `RecordDraft`: editace, vrácení do čistého stavu, zrušení beze změny katalogu, uložení.
  - `OsmMapTileService`: kontrola platnosti souřadnic dlaždic, atribuce a čtení z lokální diskové cache.

### UI, výkonnostní a vizuální testy (`RadimHub.Tests.exe --archivist --only=AR-06B`)
Všechny automatizované mapové testy používají lokální in-memory syntetický `IMapTileProvider` (nulový provoz na veřejný server), kromě jednoho dedikovaného 1-dlaždicového online smoke testu.
- **6 passed, 0 failed**:
  - Navigace Galerie → Mapa → Detail, klik na značku, náhled, kolokované záznamy na totožných GPS.
  - Editace GPS a směru přes `RecordEditor` a `LocationPickerDialog`, otočení o 180°, vymazání směru i GPS, zrušení vs. uložení, ochrana rozpracovaného konceptu (`UnsavedDialog`).
  - Offline fallback (souřadnicová mřížka bez sítě), prázdný katalog, bezpečné zavření/přepnutí mapy během probíhajícího načítání dlaždic.
  - **Výkon (3 000 záznamů / 1 000 GPS značek):** otevření mapy **140 ms**, 10× pan + zoom + překreslení **170 ms** (**17,0 ms/snímek**), `cachedTiles = 15` (limit 128).
  - **Vizuální kontrola (Light i Dark, `1280×860` a `840×600`, plus `LocationPickerDialog`):** screenshoty vygenerovány do `artifacts/ar06b/screenshots/` a vizuálně zkontrolovány; při kontrole byl opraven `DockStyle.Top` nadpisu kolokovaných záznamů a doplněn `AutoScroll` pro nízké okno `840×600`.
  - **Praktické online ověření (1 dlaždice `z=7, x=69, y=43`):** úspěšné stažení **55 221 B PNG** z OSM a následný hit z lokální diskové cache za **4 ms**.

### Cílená regrese dotčených částí (`RadimHub.Tests.exe --archivist --only=AR-05A-03`)
- **5 passed, 0 failed** (při prvním běhu odhalila a následně ověřila opravu rozvržení tlačítek polohy v `RecordEditor.Arrange()` před zobrazením formuláře).

## 4. Izolovaný kandidát (AR-06B-09)

- Spouštěč: `artifacts/ar06b/run-candidate.cmd`
- Publikace: `artifacts/ar06b/candidate` (Release `win-x64`, self-contained, `-p:ArchivistCandidate=true`)
- Profilová izolace: `RADIMHUB_AR06B_ROOT` → `artifacts/ar06b/data` (`.candidate.lock`)
- Ověření:
  - Spuštění bez `RADIMHUB_AR06B_ROOT`: odmítnuto (`ExitCode = 64`).
  - Živý start #1 s `RADIMHUB_AR06B_ROOT`: okno otevřeno, čisté ukončení (`ExitCode = 0`).
  - Restart #2 s `RADIMHUB_AR06B_ROOT`: okno otevřeno, čisté ukončení (`ExitCode = 0`), přítomnost `artifacts/ar06b/data/.candidate.lock` potvrzena.

## 5. Známá omezení a hranice etapy

- Mimo rozsah zůstávají: geokódování/hledání adres, čtení GPS z EXIF, historické mapové vrstvy, pokročilé shlukování, trasy/GIS, offline mapové balíčky, tisk (AR-06C), Backup V2 (AR-07) a ostrá migrace uživatelských dat.
- Otevřená projektová rozhodnutí R1, R2, R4 a R5 zůstávají beze změny; R3 z AR-06A zůstává zachováno.
- V titulku okna kandidáta Shellu se dosud zobrazuje obecný vývojový popisek kandidáta Archivistu (kosmetická položka společného `MainForm`, nezasahováno mimo AR-06B).

## 6. Autorský verdikt

**GO** pro nezávislé review AR-06B. Etapa AR-06C nebyla zahájena.
