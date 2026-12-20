# Singularity – artwork modulu a grafické podklady

**Schválený vizuální návrh · 20. 12. 2026 · implementováno 20. 12. 2026 (`SingularityArtwork.cs`, `ArtworkPalette.cs`, `HubDrawing.cs`, `PlannedModules.cs`)**

Motiv „Horizont událostí“ (koncept A) vybral uživatel 20. 12. 2026. Dokument je podklad pro pozdější realizaci. Není zadáním etapy, změnou verzí ani souhlasem s implementací. Ty se schvalují samostatně podle AGENTS.md.

- Pracovní plátno s koncepty a ukázkami použití: [Singularity – artwork a ikony](https://claude.ai/artifact/XzmQTUYiimzytdSUXMJfrF) (soukromý artefakt uživatele). Koncepty jsou v artboardu „Artwork modulu – koncepty“, specifikace v artboardu „Horizont událostí – specifikace“, sada ikon v artboardu „Ikony modulu“.
- Samostatné SVG podklady: [`evidence/singularity-artwork/`](evidence/singularity-artwork/). Slouží jako vizuální reference; produkční kresba vzniká v kódu (viz § 7).

## 1. Proč

Singularity 1.0.0 kreslí v `SingularityArtwork.cs` soustředné kruhy s jádrem. Kresba nemá jazyk plošných spojů, který od MM-ART používá Mastermind. V navigaci Singularity sdílí ikonu `HubIcon.Archive` se zálohováním a s nastavením „Zálohování a údržba“. UI modulu nemá žádné ikony: stránky, akce i stavy jsou jen text.

## 2. Motiv

Akreční disk s tmavým horizontem událostí a zářícím čipem v jádru. Čtyři spoje plošného spoje (jen 0/45/90°) vedou z prokovů mimo disk a stáčejí se stejným smyslem do čipu: data padají do singularity. Rotační symetrie po 90° dává dojem otáčení bez křivek.

- Paleta zůstává červená podle `ArtworkPalette.Singularity` (identita modulu se nemění). Nová je jen role Glow pro tmavý motiv, kterou zavedl MM-ART.
- Vyřazené koncepty: B Zip spoj, C Lis, D Gravitační studna, E Trychtýř (viz plátno).

## 3. Varianty a konstrukce

| Varianta | Rám | Obsah | Tahy (kontura / spoje) |
| --- | --- | --- | --- |
| Hero | 52 × 40 (x −6 až 46) | Compact + zadní vrstva: halo r 17,2 (Back, BackLine 0,8) a dva zadní spoje do zadních prokovů | 1,25 / 0,95 |
| Compact | 40 × 40 | Disk, horizont, čtyři stočené spoje, čtyři prokovy, čip | 1,7 / 1,35 |
| Small | 40 × 40, pod 24 device px (`SmallMark`) | Jen disk, horizont a čip bez vnitřního obdélníku | 2,4 / 2,0 |

Geometrie Compact (jednotky rámu 40 × 40, střed [20; 20]):

- **Disk:** kruh r 13,2 (Small 15,2), Body1 → Body2 pod 65°, kontura Line.
- **Horizont:** kruh r 8,4 (Small 9,6), výplň Recess, obrys Soft tahem spojů.
- **Spoje:** `M6.6 4.4H10.6L17.4 11.2V16` a jeho otočení o 90°, 180° a 270° kolem středu (bod [x; y] → [40 − y; x]). Spoje se kreslí přes disk a horizont, pod čipem.
- **Prokovy:** r 1,7 (tělo Body, kontura Line) s otvorem Recess r 0,6 na [4,9; 4,4], [35,6; 4,9], [35,1; 35,6], [4,4; 35,1].
- **Čip:** čtverec 8 × 8 na [16; 16], poloměr 1,6, Key1 → Key2, v tmavém motivu záře Glow. Uvnitř obdélník OnKey 3,84 × 4 na [18,08; 18], poloměr 0,8, tahem spojů. Small: čtverec 9,6 × 9,6 bez obdélníku.
- **Zadní vrstva Hero:** halo r 17,2 pod diskem; zadní spoje `M3.2 4.4H.5L-2.5 7.4V12` a jeho otočení o 180°; zadní prokovy r 1,3 na [−2,5; 13,3] a [42,5; 26,7].

Přesné souřadnice všech variant obsahují SVG soubory v § 8.

## 4. Paleta Singularity

Hodnoty `ArtworkPalette.Singularity` zůstávají beze změny, přibývá jen Glow v tmavém motivu.

| Role | Světlý | Tmavý | Použití |
| --- | --- | --- | --- |
| Line | `#8F1D1D` | `#FFA8A8` | kontury, spoje |
| Body1 → Body2 | `#FCDADA` → `#F4A8A8` | `#B83B3B` → `#6E1F27` | disk, prokovy |
| Key1 → Key2 | `#E85D5D` → `#B82E2E` | `#FF8585` → `#E85D5D` | čip |
| Back | `#FDE4E4` | `#4A262E` | zadní halo a prokovy (Hero) |
| BackLine | `#C47E7E` | `#8F535C` | zadní spoje (Hero) |
| Recess | `#FFFFFF` | `#2F1B22` | horizont, otvory prokovů |
| Soft | `#B86E6E` | `#A86870` | obrys horizontu |
| OnKey | `#FFFFFF` | `#FFF2F2` | obdélník v čipu |
| Glow (nová) | – | `#FF6B6B` | záře čipu, jen tmavý motiv |

**Mono (vysoký kontrast):** stávající `ArtworkPalette.Monochrome` – kontury a čip v popředí, plochy v pozadí, bez záře.

## 5. Ikona navigace

Nová hodnota `HubIcon.Singularity` místo sdílené `HubIcon.Archive`: obrys disku, čip a čtyři stočené spoje na mřížce 24, tah 1,5, barva textu jako ostatní HubIcon. Horizont a prokovy se vynechávají, v 16 px by splynuly. Zdroj: [`singularity-hubicon.svg`](evidence/singularity-artwork/singularity-hubicon.svg). `HubIcon.Archive` dál zůstává zálohování.

## 6. Sada ikon modulu (návrh)

Kresba jako ikony nástrojové lišty Mastermindu: mřížka 16, tah 1,5, kulaté konce, barva textu. Návrh na plátně v artboardu „Ikony modulu“, podklady v [`evidence/singularity-artwork/icons/`](evidence/singularity-artwork/icons/).

- **Stránky (4):** Komprimovat (stlačení k ose), Rozbalit (výstup z krabice), Prohlížet (seznam s lupou), Ověřit (štít s fajfkou).
- **Akce (12):** Přidat soubory, Přidat složku, Přidat archivy, Odebrat, Vyčistit, Otevřít složku, Zrušit úlohu, Zotavit, Profil, Kódování názvů, Zachovat kořen, Výstup vedle vstupu. U textových tlačítek ikona popisek doplňuje, nenahrazuje.
- **Stavy (8):** Hotovo, Částečné, Selhalo, Zrušeno, Neověřeno, Nejasné kódování, Šifrováno, Čeká zotavení. Každý má vlastní symbol, barvy se liší i světlostí.
- **Úroveň komprese (4):** Bez komprese, Rychlá, Normální, Vysoká jako tři sloupce plněné podle úrovně.

Rozsah použití ikon v UI se stanoví s realizací.

## 7. Návrh realizace (ke schválení)

- `src/Shared/VisualIdentity/SingularityArtwork.cs`: přepsat kresbu podle § 3 po vzoru `MastermindArtwork.cs` (`Shape`, `ArtworkInk`), včetně Hero, Small a Mono.
- `ArtworkPalette`: tmavá Singularity `with { Glow = Rgb(0xFF6B6B) }`; ostatní hodnoty beze změny. Záře stejně jako u Mastermindu, jen při `Dark` a ne `Mono`.
- `HubDrawing`: nová hodnota `HubIcon.Singularity`; `PlannedModules` (ArchiveTool) ji použije místo `HubIcon.Archive`.
- Ikony UI modulu (§ 6): kreslené z path dat, bez rastrových podkladů; rozsah podle schválení.
- Beze změny formátů ZIP, profilů, Backup V2 a ostatních modulů.
- Ověření: vizuální kontrola Domů (4 rozložení), sidebaru a brand panelu, O aplikaci, Light/Dark, 100/150 % DPI a high contrast; existující testy artworků.

## 8. SVG podklady

V [`evidence/singularity-artwork/`](evidence/singularity-artwork/), vygenerované ze stejné geometrie jako plátno:

| Soubor | Obsah |
| --- | --- |
| `singularity-hero-{light,dark}.svg` | Hero 52 × 40 |
| `singularity-compact-{light,dark,mono-light,mono-dark}.svg` | Compact 40 × 40 |
| `singularity-small-{light,dark,mono-light,mono-dark}.svg` | Small 40 × 40 |
| `singularity-hubicon.svg` | Ikona navigace 24 × 24, `currentColor` |
| `icons/*.svg` | Stránky a akce 16 × 16 (`currentColor`), stavy `state-*.svg`, úrovně `level-*.svg` |
