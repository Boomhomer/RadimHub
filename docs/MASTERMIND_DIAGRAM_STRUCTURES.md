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
| MM-DS-06 | Probíhá | Release kvalifikace, 0.3.0 odmítnutí v4, 200uzlové benchmarky, vizuální kontrola, izolovaný kandidát `artifacts/mm-ds/candidate`. |
