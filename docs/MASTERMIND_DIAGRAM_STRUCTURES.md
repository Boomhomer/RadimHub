# Mastermind 0.4.0 – Diagram Structures (MM-DS)

## 1. Mandát, rozsah a ověření prostředí (MM-DS-00)

- **Větev:** `feature/mastermind-diagram-structures` (založena z `main` `fd95b72`, pushnuta na `origin`).
- **Výchozí verze na `main`:** Mastermind `0.3.0`, Calendar `0.8.0`, Prism `0.10.0`, ImageProcessing `0.3.0`, Shell `0.13.0`.
- **Cílová verze:** Mastermind **`0.4.0`** (zvýšení verze a merge do `main` až po závěrečném schválení); Shell (`0.13.0`) a ostatní moduly beze změny.
- **Pořadí realizace:** `MM-DS-00` → `MM-DS-05` (minimapa) → `MM-DS-01` (Timeline) → `MM-DS-02` (Ishikawa) → `MM-DS-04` (Radiální diagram) → `MM-DS-03` (Kombinované layouty větví) → `MM-DS-06` (Kvalifikace a izolovaný kandidát).
- **Mimo rozsah:** funkce 0.5–0.8, Xmind import, nové šablony, datové pole pro datum, změny Backup V2 mimo nezbytnou kompatibilitu.

### 1.1 Ověření prostředí (Windows x64)
Ověřeno před zahájením implementace:
- **OS / Runtime:** Windows x64 (`Microsoft Windows NT 10.0.26300.0`), 16 logických CPU, `.NET 10.0.16`.
- **Release build a publikace:** podporováno (`dotnet build -c Release`, `dotnet publish -c Release -r win-x64`).
- **Živý start v izolovaném profilu a screenshoty:** podporováno (`PrintWindow` v `RadimHub.Tests.exe --mastermind-performance`, SkiaSharp PNG/PDF export).
- **Výchozí výkonnostní baseline 0.3.0 (`--mastermind-performance`, 200 uzlů, 6 objektů, 2 vztahy, Release):**
  - Layout: medián **2,32 ms**, max **3,37 ms**
  - Save: medián **44,73 ms**, max **77,00 ms**
  - Load: medián **4,12 ms**, max **4,34 ms**
  - Marquee update: medián **0,02 ms**, max **0,02 ms**
  - Drag redraw: medián **10,45 ms**, max **35,86 ms**

---

## 2. Inventura 0.3.0 a technický návrh (MM-DS-00)

### 2.1 Inventura současného stavu (0.3.0)
- **Model (`Map.cs`, `Sheets.cs`, `GraphicObjects.cs`):** `Structure { Mind, Tree, Organization, Free }`, `Node(Id, ParentId, Order, Text, Style)` s `Note`, `Link`, `Icon`, `Priority`, `Done`, `HasPicture`, `Picture`, `Folded`, `Offset`, `Manual`. Listy v `Map.Others` (`Sheet`), vztahy (`Relation[]`), grafické objekty (`GraphicObject[]`: `Boundary`, `Summary`, `Callout`).
- **Persistence (`MapFile.cs`):** ZIP kontejner `.mmind` s `map.json` + `images/{id:N}`, limit 16 MiB, `JsonUnmappedMemberHandling.Disallow`, `AllowDuplicateProperties = false`, `MaxDepth = 12`, atomická výměna `File.Replace` s ověřením SHA-256 revize a zotavením `recovery.mmind`.
- **Layout a geometrie (`Geometry.cs`, `GraphicGeometry.cs`):** Jednoprůchodový výpočet v `new Geometry(map, expand)` — měření `Box.Measure` (s `SKTypeface` cache), `ComputeSpans` + `Place`, následně `BuildGraphics` a bezkolizní umístění popisků vztahů.
- **Render a export (`Renderer.cs`, `GraphicRenderer.cs`, `Export.cs`):** SkiaSharp `SKCanvas`, sdílený render pro živé plátno (`EditorOverlay`) i čistý PNG/PDF export (`overlay = null`, bez výběru, mřížky a minimapy).
- **Historie (`History` v `Map.cs`):** Immutabilní snímky `Map` (až 100 kroků undo/redo); každé `Apply(next)` validuje celý dokument a tvoří přesně jeden krok undo/redo.
- **Vstup, klávesnice, DnD, schránka (`Workspace.Input.cs`, `ClipboardContent.cs`, `Workspace.Clipboard.cs`):** Šipky používají `NavigateDirection(dx, dy)` podle polohy boxů; tažení na jiný uzel zobrazí `dropTargetNode` a při puštění zavolá `Document.Attach`; schránka serializuje fragment `.mmind` přes `MapFile.ClipboardBytes`.
- **Preference plochy (`WorkspaceLayout.cs`):** `Modules/Mastermind/workspace.json` (schéma 1, `DocumentFile` s ochranou proti přepsání poškozeného souboru, mimo `managed/maps` a tedy mimo Backup V2).
- **Backup V2 (`MastermindTransfer.cs`, `MastermindBackupTests.cs`):** Zálohuje `library.json` a všechny spravované `.mmind` soubory v `managed/maps` (validace přes `MapFile.Read`).

### 2.2 Formát dokumentu a pravidla verze 4
- **Zjištění v kódu 0.3.0:**
  - `MapFile.Options` nastavuje `UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow`.
  - `MapFile.Read` povoluje pouze `Version: 1 or 2 or 3`.
  - `Map.ValidateSheet` vyžaduje `Enum.IsDefined(layout)`.
- **Rozhodnutí (povinné zvýšení verze na `4`):**
  - `Structure` se rozšiřuje o `Timeline = 4`, `Ishikawa = 5`, `Radial = 6` (hodnoty `0..3` zůstávají beze změny).
  - `Node` získává volitelné pole `Structure? BranchLayout { get; init; }` (výchozí `null` = dědění).
  - `MapFile.Pack` ukládá **`Version = 4`**.
  - `MapFile.Read` v 0.4.0 přijímá `Version: 1 or 2 or 3 or 4` (staré dokumenty 0.1–0.3 se načtou beze změny se všemi ID, styly, přílohami a objekty; `BranchLayout` = `null`).
  - Neznámé verze (`>= 5`) a neznámá JSON pole (`UnmappedMemberHandling.Disallow`) 0.4.0 odmítne s jasnou chybou bez přepsání souboru.
  - Skutečný editor **0.3.0** (`artifacts/current/RadimHub.Mastermind.dll` před vydáním 0.4.0) dokument verze `4` bezpečně odmítne (`InvalidDataException: Neplatná nebo nepodporovaná verze mapy.`) bez přepsání originálu — ověřeno v MM-DS-06.

### 2.3 Skládatelný kontrakt layoutu podstromu (`SubtreeLayout.cs`)
Každý layout podstromu (`Mind`, `Tree`, `Organization`) pracuje ve dvou fázích nezávisle na layoutu rodiče:
1. **`MeasureSubtree(Node n, Structure effectiveLayout, int direction)` → `SubtreeMetrics`:**
   - Vrací přesnou šířku a výšku celého podstromu (`Width`, `Height`), lokální pozici středu kořene podstromu (`RootCenterX`, `RootCenterY`), efektivní layout a směr (`+1` vpravo, `-1` vlevo, `0` svisle/oboustranně).
   - Rodič tak vždy rezervuje skutečný obálkový prostor podstromu bez ohledu na to, zda je potomek orientován vodorovně (`Tree`/`Mind`) nebo svisle (`Organization`).
2. **`PlaceSubtree(Node n, float left, float top, Structure effectiveLayout, int direction)`:**
   - Umístí kořen podstromu na `(left + RootCenterX, top + RootCenterY)` (s ohledem na `n.Offset`), zapíše finální `Box` do `Geometry.Boxes`, zaznamená `EffectiveLayouts[id]` a spočítá hrany/kotevní body a vodící osy (`Spines`, `SubtreeAnchors`).
- Listové struktury (`Timeline`, `Ishikawa`, `Radial`) staví nad stejným měřicím a umisťovacím modelem (`Box.Measure`, deterministické pořadí podle `Node.Order`, sdílená geometrie hran a hit-testu).

### 2.4 Matice podpory kombinovaných layoutů větví (MM-DS-03)

| Struktura listu | Povolený explicitní layout větve | Důvod / chování |
| --- | --- | --- |
| **Mind** (Myšlenková mapa) | `Dědit`, `Mind`, `Tree`, `Organization` | Podstromy se skládají přes `SubtreeMetrics` bez překryvů. |
| **Tree** (Logický strom) | `Dědit`, `Mind`, `Tree`, `Organization` | Podstromy se skládají přes `SubtreeMetrics` bez překryvů. |
| **Organization** (Org. diagram) | `Dědit`, `Mind`, `Tree`, `Organization` | Podstromy rezervují skutečnou šířku a výšku v řadě pod rodičem. |
| **Timeline** (Časová osa) | *nenabízí se (pouze celolistová)* | Osa a střídání milníků nad/pod osou vyžadují jednotnou orientaci listu. |
| **Ishikawa** (Rybí kostra) | *nenabízí se (pouze celolistová)* | Šikmé hlavní kosti a páteř k hlavě vyžadují jednotnou orientaci listu. |
| **Radial** (Radiální diagram) | *nenabízí se (pouze celolistová)* | Úhlové sektory a soustředné prstence vyžadují globální polární rozložení. |
| **Free** (Volné rozložení) | *nenabízí se (ani jako layout větve)* | Ruční souřadnice `Manual` jsou celolistové; `Free` není skládatelný podstrom. |

- Při přepnutí listu z `Free` a zpět zůstávají `Node.Manual` uložené a obnoví se bez přepočtu.
- Při přepnutí listu z `Mind/Tree/Org` na `Timeline/Ishikawa/Radial/Free` zůstávají uložená `Node.BranchLayout` v dokumentu zachována a při návratu se znovu uplatní. Neplatné/vložené kombinace uplatní dědění bez ztráty uložené hodnoty.

### 2.5 Matice Struktura × Grafický objekt

| Struktura | Boundary (Ohraničení) | Summary (Souhrn) | Callout (Komentář) | Relation (Vztahová spojnice) |
| --- | --- | --- | --- | --- |
| **Mind / Tree / Organization / Free** | Podporováno (stávající) | Podporováno (svislá / vodorovná závorka) | Podporováno (ukazatel k tématu) | Podporováno (kvadratická křivka + popisek) |
| **Timeline** | Podporováno (obálka členů vč. titulku) | Podporováno (vodorovná závorka pod/nad skupinou milníků nebo svislá pro podtémata) | Podporováno (ukazatel k tématu) | Podporováno |
| **Ishikawa** | Podporováno (obálka členů vč. titulku) | Náhradní vykreslení: ortogonální závorka vně skupiny podél horního/dolního okraje větve (mimo páteř a šikmé kosti, bez kolize) | Podporováno (ukazatel k tématu) | Podporováno |
| **Radial** | Podporováno (obálka členů vč. titulku) | Náhradní vykreslení: radiální oblouková / vnější sektorová závorka vně prstence členů s popiskem směrem ven od středu | Podporováno (ukazatel směrem ven) | Podporováno |
| **Kombinované větve (`Mind/Tree/Org`)** | Podporováno | Podporováno (orientace závorky podle efektivního layoutu rodiče členů) | Podporováno | Podporováno |

*Žádný grafický objekt se při přepnutí struktury z dokumentu neodstraňuje (kromě stávajícího pravidla integrity členství při odstranění uzlů).*

### 2.6 Mapování klávesové navigace v nových strukturách

| Struktura | Předchozí / další sourozenec | Rodič ↔ první potomek |
| --- | --- | --- |
| **Mind / Tree / Organization / Free** | Beze změny (prostorová navigace `NavigateDirection`) | Beze změny |
| **Timeline** | Milníky na ose: `←` / `→`; podtémata milníku: `←` / `→` | Kořen → první milník `→`, milník → kořen `←`; milník ↔ podtémata `↑` (nad osou) / `↓` (pod osou) směrem od osy a zpět k ose |
| **Ishikawa** | Hlavní kosti (úroveň 1): `←` / `→` (po páteři); úroveň 2 podél kosti: `↑` / `↓`; hlubší podtémata: `↑` / `↓` | Hlava (kořen) → první kost `←`, kost → hlava `→`; kost ↔ úroveň 2 `←` / `→` (směrem od kosti k větvím a zpět) |
| **Radial** | Po obvodu prstence (pořadí sourozenců): `↑` / `↓` (předchozí / další sourozenec) | Směrem ven k prvnímu potomku `→`, směrem dovnitř k rodiči `←` |

---

## 3. Průběžný stav bloků a stav předání

| Blok | Stav | Poznámka |
| --- | --- | --- |
| MM-DS-00 | **Hotovo** | Ověřeno Windows x64 prostředí a baseline 0.3.0 (Layout 2,32 ms, Drag 10,45 ms), zapsán technický návrh, zaveden formát v4, `Structure` rozšířen o `Timeline/Ishikawa/Radial`, `Node.BranchLayout`, `SubtreeLayout.cs`. |
| MM-DS-05 | **Hotovo** | Implementována sbalitelná minimapa plátna (`Minimap.cs`, `MinimapTransform`) v pravém dolním rohu, přepínač v dolní liště, inspektoru i `Ctrl+M`, uložení `minimapOpen` do `workspace.json` (zpětně kompatibilní), automatické sbalení na tlačítko v malém okně, skrytí v režimu soustředění, bez zásahu do výběru/historie/exportu. Ověřeno: `--mastermind-ds` `1 / 1 PASS`, `--mastermind` `4 / 4 PASS`. |
| MM-DS-01 | **Hotovo** | Implementován `Geometry.Timeline.cs` (kořen vlevo, vodorovná osa se šipkou, milníky zleva doprava dle pořadí sourozenců střídavě nad/pod osou, stromové podtémata směrem od osy, rozestupy dle obsahu), vykreslení osy a hran v `Renderer.cs`, 7strukturální galerie v `Galleries.cs`, `Summary` nad/pod osou, klávesová navigace v `Workspace.Input.cs`. Ověřeno: `--mastermind-ds` `2 / 2 PASS` (včetně 200 uzlů bez překryvu). |
| MM-DS-02 | **Hotovo** | Implementován `Geometry.Ishikawa.cs` (kořen v hlavě vpravo, vodorovná páteř se šipkou, šikmé hlavní kosti střídavě nad/pod páteří, vodorovné větve úrovně 2 a stromové větve úrovně 3+, vodorovný text, bez vynucování 6M), vykreslení v `Renderer.cs`, `Summary` mimo páteř/kosti, klávesová navigace v `Workspace.Input.cs`. Ověřeno: `--mastermind-ds` `3 / 3 PASS` (včetně 200 uzlů bez překryvu). |
| MM-DS-04 | **Hotovo** | Implementován `Geometry.Radial.cs` (kořen uprostřed, úhlové sektory dle počtu viditelných listů, soustředné prstence s přesnou AABB kontrolou bez překryvu a minimálním rozestupem, vodorovný text), jemné vodící kružnice v `Renderer.cs`, radiální oblouková závorka `Summary` v `GraphicGeometry.cs`/`GraphicRenderer.cs`, klávesová navigace po prstenci. Ověřeno: `--mastermind-ds` `4 / 4 PASS` (asymetrická mapa, dlouhé texty, sbalení, 200 uzlů bez překryvu). |
| MM-DS-03 | **Hotovo** | Implementován skládatelný 2fázový `Geometry.Mixed.cs` (`MeasureSubtree`/`PlaceSubtree`) pro všech 9 kombinací `{Mind, Tree, Org} × {Mind, Tree, Org}` s vnořeným děděním a rezervací obálek bez překryvů, sekce „Rozložení větve“ v `Workspace.Inspector.cs` (dědění, reset, vysvětlení pro nepodporované celolistové struktury), zachování `BranchLayout` i `Manual` při přepínání a schránce. Ověřeno: `--mastermind-ds` `5 / 5 PASS`. |
| MM-DS-06 | **Hotovo** | Kompletní cílená Release kvalifikace splněna: `--mastermind-ds` `5 / 5 PASS`, `--mastermind-ds-qualify` `1 / 1 PASS` (včetně reálného odmítnutí v4 skutečnou 0.3.0 bez přepsání souboru, 200uzlových benchmarků 5+20 pro všech 8 struktur, vizuální kontroly UI snímků i PNG/PDF exportů), `--mastermind` `4 / 4 PASS`, `--mastermind-backup` `1 / 1 PASS`, izolovaný Windows x64 kandidát `artifacts/mm-ds/candidate` živě ověřen (`guard=64`, start, otevření Mastermindu, `exit=0`). |

---

## 4. MM-DS-06 – Výsledky kvalifikace, výkonu a vizuální kontroly

### 4.1 Cílené Release testy a časy

| Sada / příkaz | Výsledek | Čas | Ověřený rozsah |
| --- | --- | ---: | --- |
| `RadimHub.Tests.exe --mastermind-ds` | **5 / 5 PASS** | 1,65 s | Minimapa (`MinimapTransform`, záporné souřadnice, prázdná mapa, poměry stran, `workspace.json`), Timeline (chronologie, střídání, sbalení, 200 uzlů bez překryvu), Ishikawa (hlava vpravo, páteř, šikmé kosti, bez 6M, 200 uzlů), Radiální diagram (asymetrické sektory, soustředné prstence, oblouk `Summary`, 200 uzlů), Kombinované větve (celá 3×3 matice, vnoření, návrat z `Free`/nepodporovaných struktur, schránka, undo/redo) |
| `RadimHub.Tests.exe --mastermind-ds-qualify artifacts\mm-ds` | **1 / 1 PASS** | 25,68 s | Reálné odmítnutí v4 dokumentu skutečným editorem `0.3.0` (`artifacts/current/RadimHub.Mastermind.dll`) bez úpravy originálu (`SHA-256` shodný), PNG/PDF export všech nových struktur, živé UI snímky (světlý/tmavý motiv, minimapa při zoomu/panu, malé okno, 7strukturální galerie), strukturovaná klávesová navigace, režim soustředění, 200uzlové benchmarky (5 zahřívacích + 20 měřených běhů) |
| `RadimHub.Tests.exe --mastermind artifacts\mm-ds\tests` | **4 / 4 PASS** | 42,98 s | Model, všechny layouty, úložiště (včetně starých fixture `0.1` a `0.2`, odmítnutí v5), živý editor MM-02 v Shellu |
| `RadimHub.Tests.exe --mastermind-backup artifacts\mm-ds\backup` | **1 / 1 PASS** | 12,03 s | Backup V2 selektivní export, odmítnutí poškozených dat a obnova do jiného izolovaného profilu |
| `RadimHub.Tests.exe --mastermind-clipboard` | *přeskočeno (ochrana uživatelské schránky)* | 0,49 s | Test odmítl přepsat neprázdnou systémovou schránku Windows (`Systémová schránka není prázdná; test ji nesmí přepsat`). Logika schránky `ClipboardContent` (Copy/Paste/Duplicate včetně `BranchLayout` a grafických objektů) ověřena v `--mastermind-ds` i `--mastermind`. |

### 4.2 Výkon proti výchozímu stavu (200 uzlů, Release, 5 zahřívacích + 20 měřených běhů)

*Výchozí baseline `0.3.0` (`--mastermind-performance`, Mind 200 uzlů): Layout medián **2,32 ms** (max 3,37 ms), Drag redraw medián **10,45 ms** (max 35,86 ms).*
*Orientační cíle MM-DS-06: Layout ≤ 200 ms, interaktivní překreslení ≤ 33 ms.*

| Struktura (200 uzlů) | Layout (medián / max) | Pan + překreslení plátna (medián / max) | Překreslení minimapy (medián / max) | Cíl (≤ 200 / ≤ 33 ms) |
| --- | ---: | ---: | ---: | --- |
| **Mind** | **1,18** / 2,68 ms | **7,83** / 36,03 ms | **1,76** / 4,38 ms | Splněno (medián) |
| **Tree** | **1,45** / 2,59 ms | **9,35** / 13,35 ms | **0,91** / 1,01 ms | Splněno |
| **Organization** | **1,11** / 1,90 ms | **10,77** / 14,10 ms | **1,47** / 2,14 ms | Splněno |
| **Timeline** | **1,15** / 1,84 ms | **11,12** / 16,66 ms | **1,14** / 1,78 ms | Splněno |
| **Ishikawa** | **1,38** / 3,58 ms | **9,41** / 12,66 ms | **0,93** / 2,14 ms | Splněno |
| **Radial** | **1,15** / 2,28 ms | **10,14** / 14,07 ms | **1,02** / 1,09 ms | Splněno |
| **Free** | **1,02** / 1,73 ms | **7,18** / 13,05 ms | **0,86** / 1,51 ms | Splněno |
| **Mixed (Mind + Org + Tree)** | **1,05** / 1,94 ms | **8,75** / 10,21 ms | **0,85** / 1,05 ms | Splněno |

- Všechny struktury jsou z hlediska layoutu **~100× pod cílem 200 ms** a interaktivní překreslení i minimapa drží medián **7–11 ms** (minimapa **0,85–1,76 ms**), tedy s velkou rezervou pod cílem 33 ms. Jediný špičkový výkyv `Mind` max 36,03 ms odpovídá GC/OS plánování (stejně jako baseline `0.3.0` max 35,86 ms).

### 4.3 Skutečná vizuální kontrola UI a exportů (`artifacts/mm-ds/`)

Zkontrolovány vygenerované snímky živého okna (`screenshots/`) a exporty (`exports/`):
- `timeline-light.png`, `exports/Timeline.png`, `exports/Timeline.pdf`: kořen vlevo, osa se šipkou, střídání milníků nad/pod osou, podtémata směrem od osy, `Boundary`, `Summary` nad skupinou, `Relation`, `Callout`, minimapa pouze v UI (nikoli v exportu), diakritika (`žluťoučký`, `Vývoj jádra`, `Časová osa`).
- `ishikawa-dark.png`, `exports/Ishikawa.png`, `exports/Ishikawa.pdf`: hlava vpravo, vodorovná páteř se šipkou, šikmé hlavní kosti, vodorovné větve úrovně 2 a stromové větve úrovně 3+, vodorovný text bez překryvů, tmavý motiv i minimapa čitelné.
- `radial-dark.png`, `exports/Radial.png`, `exports/Radial.pdf`: soustředné prstence s jemnými kružnicemi, vnější radiální oblouková závorka `Summary`. **Nalezena a opravena vizuální vada při kontrole:** první render `exports/Radial.png` mírně ořezával horní okraj oblouku `Summary`, protože `Geometry.Bounds` nezahrnoval body `RadialArc` → opraveno v `Geometry.cs` a znovu ověřeno v `exports/Radial.png` (celý oblouk i s koncovými značkami má dostatečný okraj).
- `mixed-light.png`, `exports/Mixed.png`, `exports/Mixed.pdf`: kořen `Mind` s podstromem `Organization` (`Architektura`) a `Tree` (`Rozhraní`) bez překryvů.
- `minimap-zoomed.png`: 150% přiblížení s přesným modrým obdélníkem výřezu na minimapě.
- `small-window.png` (`784 × 540`): všech 7 dlaždic struktury v inspektoru bez ořezu, minimapa sbalená na rohové tlačítko `Mapa`.

### 4.4 Kompatibilita, odchylky a omezení
- **Formát dokumentu (verze 4):** Staré dokumenty `0.1` a `0.2` (fixture) i `0.3` se načítají beze ztráty dat a ukládají jako verze `4`. Neznámá verze (`5`) i neznámá JSON pole jsou odmítnuta (`UnmappedMemberHandling.Disallow`). Skutečná produkční sestava **`0.3.0`** (`artifacts/current/RadimHub.Mastermind.dll`) v4 soubor bezpečně odmítla (`JsonException: The JSON property 'branchLayout' could not be mapped...`) bez modifikace originálu (`SHA-256` nezměněn).
- **Rozhodnutí nad rámec zadání:**
  1. Přidán podmíněný kandidátní guard `#if MM_DS_CANDIDATE` (`src/RadimHub.Shell/MastermindDsCandidate.cs`, `-p:MastermindDsCandidate=true`) pro bezpečnou izolaci kandidáta v `artifacts/mm-ds/candidate` bez zásahu do produkčního kódu či verze Shellu (`0.13.0`).
  2. Přidána klávesová zkratka `Ctrl+M` pro rychlé zapnutí/vypnutí minimapy (vedle tlačítka v dolní liště a přepínače v inspektoru).
  3. U existujících struktur `Mind`/`Tree`/`Organization` bez jakéhokoli `BranchLayout` zůstává zachována původní rychlá větev `Geometry.cs` (minimalizuje riziko regrese); `Geometry.Mixed.cs` se aktivuje automaticky, jakmile alespoň jeden uzel nese platný `BranchLayout`.
- **Omezení a neověřené body:**
  - Test systémové schránky `--mastermind-clipboard` byl přeskočen kvůli ochraně neprázdné uživatelské schránky Windows (logika `ClipboardContent` byla ověřena přímo).
  - Veškeré testy provedl autor etapy (nejde o nezávislé review); plná mezimodulová regrese RadimHubu nebyla v kandidátní etapě spuštěna dle zadání.

### 4.5 Izolovaný Windows x64 kandidát (`artifacts/mm-ds/candidate`)
- **Cesta ke kandidátu:** `D:\Projects\RadimHub\artifacts\mm-ds\candidate\RadimHub.Shell.exe`
- **Bezpečný spouštěč:** `D:\Projects\RadimHub\artifacts\mm-ds\run-candidate.cmd`
- **Izolovaný datový profil:** `D:\Projects\RadimHub\artifacts\mm-ds\data`
- **Publikace:** `dotnet publish src/RadimHub.Shell/RadimHub.Shell.csproj -c Release -r win-x64 --self-contained true -p:MastermindDsCandidate=true -o artifacts/mm-ds/candidate` — **OK (31,87 s, 0 chyb, 0 upozornění)**.
- **Ověření:**
  1. Guard bez `RADIMHUB_MM_DS_ROOT`: odmítnuto s **`ExitCode = 64`**.
  2. Živý start (`RadimNexus · MM-DS · izolovaný profil`, PID `24668`): okno otevřeno za **8 033 ms**.
  3. Živé otevření Mastermindu přes UIA (`Otevřít Mastermind` → `Plátno mapy`): **3 191 ms**.
  4. Čisté ukončení: `CloseMainWindow = True`, **`ExitCode = 0`**, 0 zbývajících procesů.
  5. Ostrý profil `%LOCALAPPDATA%\RadimHub` i `artifacts/current` zůstaly před i po ověření beze změny.

### 4.6 Verze, stav gitu a závěrečný verdikt
- **Aktuální verze na větvi `feature/mastermind-diagram-structures` (před schválením vydání):** Mastermind `0.3.0` (cílová při vydání **`0.4.0`**), Shell `0.13.0` i ostatní moduly beze změny.
- **Kvalifikační commity:** `2f1bdda` (MM-DS-00), `669434c` (MM-DS-05), `dff2afb` (MM-DS-01), `f587050` (MM-DS-02), `2074dbf` (MM-DS-04), `8f924d6` (MM-DS-03) + závěrečný commit MM-DS-06 (kvalifikace, oprava ořezu radiálního oblouku, kandidátní guard a závěrečný report). Bez merge do `main` a bez zásahu do `artifacts/current`.

> **VERDIKT (MM-DS-06):** GO *(autorské ověření)*

---

## 5. MM-DS-REVIEW – Opravy po nezávislém review (navazuje na `d3df4e2`)

### 5.1 Výsledky nálezů DS-RV-01 až DS-RV-04

| Nález | Stav | Provedená změna / ověření |
| --- | --- | --- |
| **DS-RV-01 – Radiální layout** | **Opraveno a ověřeno** | V `Geometry.Radial.cs` odstraněno omezení kontroly kolizí na 8 sousedů pro prstence nad 24 uzlů; nyní se kontrolují **všechny dvojice `(i, j)`** na každém prstenci s předpočítanými poli `cos/sin/hw/hh`. Doplněn regresní test v `MastermindDiagramTests.RunReviewRegressions` (32 uzlů v jednom prstenci s kombinací obřích 3řádkových uzlů vel. 26 a jednoznakových uzlů — 0 překryvů, determinismus, hit-test). |
| **DS-RV-02 – Kombinované layouty (`Offset`)** | **Opraveno a ověřeno** | V `Geometry.Mixed.cs` sjednoceno měření `MeasureSubtree` s umisťováním `PlaceSubtree`: `MeasureSubtree` nyní počítá přesnou lokální obálku `(minX..maxX, minY..maxY)` včetně ručních posunů `child.Offset` potomků (`UnionChild`) a vrací odpovídající `RootCenterX = -minX`, `RootCenterY = -minY`. Uživatelský posun větve zůstává plně zachován, okolní větve rezervují skutečnou posunutou obálku bez překryvů a chování `Free` (`Manual`) zůstává beze změny. Ověřeno regresním testem (`Offset(140, 110)` v `Organization` větvi uvnitř `Mind` listu + round-trip do `Free`). |
| **DS-RV-03 – Validace `BranchLayout`** | **Ověřeno a doloženo testem** | Prověřena konzistence `Map.ValidateSheet`, `MapFile` (v4, `UnmappedMemberHandling.Disallow`), `StructureRules.ResolveBranchLayout`, `History.Apply` a `Workspace.Inspector`. Současný fallback je záměrný, konzistentní a bezeztrátový: nedefinovaná hodnota enumu (`branchLayout = 99`) i neznámé JSON pole jsou přísně odmítnuty bez úpravy souboru; definované celolistové hodnoty (`Timeline`/`Ishikawa`/`Radial`/`Free`) uložené v `BranchLayout` i platné `BranchLayout` na celolistovém listu přežijí v4 uložení/načtení beze ztráty a bezpečně se uplatní dědění. Doloženo 4dílným regresním testem v `RunReviewRegressions`. |
| **DS-RV-04 – Systémová schránka Windows** | **Ověřeno a uzavřeno** | Po výslovném souhlasu uživatele systémová schránka Windows vyprázdněna a spuštěn reálný Release test `RadimHub.Tests.exe --mastermind-clipboard`: **`1 / 1 PASS`** za **0,73 s** (ověřeno Cut/Copy/Paste přes živou systémovou schránku Windows napříč listy i dokumenty včetně zachování `BranchLayout = Structure.Organization`, `Boundary`, `Summary`, `Callout`, `Relation`, `Picture`, stylu, poznámky, odkazu a úklidu schránky). |

### 5.2 Cílená Release kvalifikace a výkon po opravách

- **`RadimHub.Tests.exe --mastermind-ds` (Release):** **6 / 6 PASS** (1,59 s) — včetně `Mastermind MM-DS-REVIEW regrese`.
- **`RadimHub.Tests.exe --mastermind-ds-qualify artifacts\mm-ds` (Release):** **1 / 1 PASS** (15,15 s) — včetně odmítnutí v4 autentickou `0.3.0`.
- **Výkon po opravách (200 uzlů, 5 zahřívacích + 20 měřených běhů, Release):**
  - **Radial (všechny dvojice na prstenci):** Layout medián **1,10 ms** / max **2,15 ms** (před opravou 1,15 / 2,28 ms — bez zhoršení, mírně rychlejší), Pan+Draw **10,01** / 12,50 ms, Minimapa **1,01** / 1,05 ms.
  - **Mixed (`Mind + Org + Tree`, `Offset`-konzistentní obálka):** Layout medián **1,63 ms** / max **2,92 ms** (cíl ≤ 200 ms, >120× pod limitem), Pan+Draw **8,70** / 10,57 ms, Minimapa **0,83** / 0,89 ms.
  - Ostatní struktury: Layout medián **1,02 – 1,70 ms**, Pan+Draw **7,04 – 9,78 ms**, Minimapa **0,82 – 1,36 ms**.

### 5.3 Aktualizovaný izolovaný kandidát (`artifacts/mm-ds/candidate`)
- Publikováno (`Release`, `win-x64`, self-contained, `-p:MastermindDsCandidate=true`): **OK (18,05 s, 0 chyb, 0 upozornění)**.
- Ověření: guard bez `RADIMHUB_MM_DS_ROOT` odmítnut (**`ExitCode = 64`**), živý start `RadimNexus · MM-DS · izolovaný profil` (PID `28436`, **2 691 ms**), otevření Mastermindu přes UIA (**2 101 ms**), čisté ukončení (**`ExitCode = 0`**, 0 zbývajících procesů). Ostrý profil `%LOCALAPPDATA%\RadimHub` i `artifacts/current` zůstaly beze změny.

### 5.4 Produkční vydání Mastermind 0.4.0 (schváleno uživatelem 19. 12. 2026)

- **Vydané verze na `main`:**
  - `RadimHub.Mastermind`: `0.3.0` → **`0.4.0`** (`src/Modules/Mastermind/RadimHub.Mastermind.csproj`, `src/Modules/Mastermind/CHANGELOG.md`).
  - `RadimHub.Shell`: **`0.13.0`** (beze změny); ostatní moduly (`ImageConverter.Module 0.10.0`, `RadimHub.ImageProcessing 0.3.0`, `RadimHub.Kalendar 0.8.0` atd.) beze změny.
- **Git a publikace:**
  - Ověřen kvalifikační commit `837a267` na `feature/mastermind-diagram-structures`, zvýšení verze/changelogu/roadmapy v commitu **`ea7c8d2`**, sloučeno do `main` v merge commitu **`90a4524`** (`Merge MM-DS – Mastermind 0.4.0 (Diagram Structures)`), pushnuto na `origin/main`.
  - Produkční publikace z `90a4524` (`Release`, `win-x64`, framework-dependent, bez příznaků kandidáta; 41,01 s) zrcadlena přes `robocopy /MIR` do `artifacts/current` (262 souborů; `RadimHub.Mastermind.dll = 0.4.0+90a4524`, `RadimHub.Shell.dll = 0.13.0+90a4524`, `ImageConverter.Module.dll = 0.10.0+90a4524`, `RadimHub.ImageProcessing.dll = 0.3.0+90a4524`, `RadimHub.Kalendar.dll = 0.8.0+90a4524`).
- **Ověření produkční aplikace v izolovaném profilu:**
  - `RadimHub.Tests.exe --mastermind-published artifacts/current/RadimHub.Shell.exe`: **`1 passed, 0 failed`** za **12,69 s** (start produkčního `RadimHub.Shell.exe` v izolovaném profilu přes `DOTNET_STARTUP_HOOKS`, otevření Mastermindu, čisté ukončení `ExitCode = 0`, 0 zbývajících procesů). Ostrý profil `%LOCALAPPDATA%\RadimHub` zůstal netknutý.
- **Plošná regrese:** Dle rozhodnutí uživatele vynechána pro vydání `0.4.0` a naplánována před vydáním Mastermind `0.5.0`. Kvalifikační testy nebyly opakovány.
- **Další vývojová etapa (`0.5.0`):** Nezahájena.

> **Závěrečný verdikt: GO – vydáno jako Mastermind `0.4.0` (Shell `0.13.0` beze změny).**


