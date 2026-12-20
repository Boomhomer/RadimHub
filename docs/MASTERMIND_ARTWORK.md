# Mastermind – artwork modulu a grafické podklady

**Schválený vizuální návrh · 19. 12. 2026 · implementováno 20. 12. 2026 (`MastermindArtwork.cs`, `ArtworkPalette.cs`, `ModuleArtworkDrawing.cs`, `ModuleIdentity.cs`, `HubDrawing.cs`)**

Motiv „mozek s obvody“ vybral uživatel 19. 12. 2026. Dokument je podklad pro pozdější realizaci. Není zadáním etapy, změnou verzí ani souhlasem s implementací. Ty se schvalují samostatně podle AGENTS.md. Podle schváleného pořadí ([ROADMAP](ROADMAP.md)) je realizace nejdříve možná s Mastermindem 0.5.0, tedy po vydání Archivistu 1.0.0.

- Pracovní plátno s koncepty a ukázkami použití: [Mastermind – nové ikony a značky](https://claude.ai/artifact/3Xjg6iTUZRyUXUv4qvdtqt) (soukromý artefakt uživatele). Vybraný motiv je v artboardu „Mozek s obvody (vybráno)“, specifikace v artboardu „Mozek s obvody – specifikace“.
- Samostatné SVG podklady: [`evidence/mastermind-artwork/`](evidence/mastermind-artwork/). Slouží jako vizuální reference; produkční kresba vzniká v kódu (viz § 6).

## 1. Proč

Mastermind dnes kreslí motiv `MindMap` přímo v `ModuleArtworkDrawing.cs` (kruh a čtyři tečky, asi 15 řádků). Má jedinou kresbu pro všechny velikosti, bez zadní vrstvy a bez vlastního Hero. Ostatní moduly (Memoir, Prism, Calendar, Pathfinder) mají vlastní soubor s variantami Hero, Compact a Small v systému SET-R17.

## 2. Motiv

Mozek ze dvou hemisfér. Uprostřed je zářící čip jako hlavní prvek, z něj vedou spoje plošného spoje (jen 0/45/90°) do pěti prokovů. Barvy vycházejí z loga RadimNexusu: námořnická modř, elektrická modř a azurová záře.

- **Bez** písmene „N“ v čipu a **bez** desky či rámečku kolem (rozhodnutí uživatele).
- Herní deskovka Mastermind (kolíčky, deska) se nepoužívá – cizí ochranná známka.

## 3. Varianty a konstrukce

| Varianta | Rám | Obsah | Tahy (kontura / spoje) |
| --- | --- | --- | --- |
| Hero | 52 × 40 (x −6 až 46) | Compact + zadní vrstva: vnější spoje pokračují ven do šesti zadních prokovů (Back, BackLine, tah 0,8) | 1,25 / 0,95 |
| Compact | 40 × 40 | Hemisféry, čip, spoje, pět prokovů | 1,9 / 1,5 |
| Small | 40 × 40, pod 24 device px (`SmallMark`) | Jen hemisféry a čip, bez spojů a prokovů | 2,3 |

Geometrie Compact (jednotky rámu 40 × 40):

- **Hemisféry:** zrcadlově podle x = 20, mezera 2,4. Levá: `M18.8 5.5C14 3.6 8.6 5.6 7.6 10.6C3.4 11.6 2.2 17.8 5 20.8C2.8 25.2 5.8 31 10.8 31.2C12.6 35.4 17.6 35.8 18.8 32.4Z`. Tělo Body1 → Body2 pod 65°.
- **Čip:** obdélník 9 × 10 na [15,5; 15,5], poloměr 1,8, Key1 → Key2. Vývody nahoře a dole (x 18 a 22, délka 1,5), uvnitř obdélník OnKey 4,4 × 5 na [17,8; 18], poloměr 0,8.
- **Spoje:** `M15.5 18H12.5L10 15.5V12.5`, `M15.5 23H11.5L9 25.5`, zrcadlově vpravo, a `M20 15.5V9.5`.
- **Prokovy:** r 1,7 (tělo) s otvorem Recess r 0,6 na [10; 11,2], [30; 11,2], [8,2; 26,3], [31,8; 26,3], [20; 8,2].
- **Zadní vrstva Hero:** `M8.3 11.2H3.5L.5 8.2V5.5`, `M6.5 26.3H2.5L-.5 29.3V32` zrcadlově, `M21.7 8.2H25.5L28 5.7V3.5` zrcadlově. Zadní prokovy r 1,4 na [0,5; 4,2], [39,5; 4,2], [−0,5; 33,3], [40,5; 33,3] a r 1,2 na [12; 2,3], [28; 2,3].

Přesné souřadnice všech variant obsahují SVG soubory v § 7.

## 4. Paleta MindMap – nové hodnoty

Role zůstávají podle `ArtworkPalette`, mění se hodnoty (posun k azurové z loga). Nová je volitelná role záře.

| Role | Světlý | Tmavý | Použití |
| --- | --- | --- | --- |
| Line | `#0B3D91` | `#7CC8FF` | kontury, spoje |
| Body1 → Body2 | `#E3F1FF` → `#9CCBFF` | `#1E6FE0` → `#0B2F7A` | hemisféry, prokovy |
| Key1 → Key2 | `#36B6FF` → `#1C5FE0` | `#2EC5FF` → `#1B6BFF` | čip |
| Back | `#DCEBFF` | `#14244A` | zadní prokovy (Hero) |
| BackLine | `#8FB3E6` | `#3A62A8` | zadní spoje (Hero) |
| Recess | `#FFFFFF` | `#060B1E` | otvory prokovů |
| OnKey | `#FFFFFF` | `#E8F6FF` | obdélník uvnitř čipu |
| Glow (nová) | – | `#2EC5FF` | záře čipu, jen tmavý motiv |

**Mono (vysoký kontrast):** stávající `ArtworkPalette.Monochrome` – kontury a čip v popředí, plochy v pozadí, bez záře.

## 5. Ikona navigace `HubIcon.MindMap`

Obrys dvou hemisfér s rýhami laloků na mřížce 24, tah 1,5, barva textu jako ostatní HubIcon. Bez čipu a spojů, které se v 16 px slévaly do znaku ⊕. Zdroj: [`mastermind-hubicon.svg`](evidence/mastermind-artwork/mastermind-hubicon.svg).

## 6. Návrh realizace (ke schválení)

- Nový `src/Shared/VisualIdentity/MastermindArtwork.cs` po vzoru `MemoirArtwork.cs`, kreslený přes `Shape` a `ArtworkInk`.
- `ModuleArtworkDrawing`: větev `MindMap` jen volá `MastermindArtwork.Paint`.
- `ArtworkPalette`: nové hodnoty MindMap pro oba motivy a volitelná vlastnost `Glow` (výchozí prázdná, ostatní motivy beze změny).
- Záře v GDI+: rozmazaná kopie čipu v barvě Glow s nízkou alfou pod čipem, jen při `Dark` a ne `Mono`.
- `HubDrawing`: překreslit `HubIcon.MindMap`.
- `ModuleIdentity`: akcenty Mastermindu sjednotit s novou paletou.
- Beze změny formátu `.mmind`, Backup V2 a ostatních modulů.
- Ověření: vizuální kontrola Domů (4 rozložení), sidebaru a brand panelu, O aplikaci, Light/Dark, 100/150 % DPI a high contrast; existující testy artworků.

## 7. SVG podklady

V [`evidence/mastermind-artwork/`](evidence/mastermind-artwork/), vygenerované ze stejné geometrie jako plátno:

| Soubor | Obsah |
| --- | --- |
| `mastermind-hero-light.svg`, `mastermind-hero-dark.svg` | Hero 52 × 40 |
| `mastermind-compact-{light,dark,mono-light,mono-dark}.svg` | Compact 40 × 40 |
| `mastermind-small-{light,dark,mono-light,mono-dark}.svg` | Small 40 × 40 |
| `mastermind-hubicon.svg` | Ikona navigace 24 × 24, `currentColor` |

## 8. Další koncepty na plátně (přijaté jako podklad, neschválené k realizaci)

- **Značky uzlů:** vektorové značky místo znaků Segoe UI Symbol – priorita s číslem, průběh po čtvrtinách, stav se symbolem, přebarvené stávající symboly a návrh rozšíření, barevné vlajky, informační ikony. Souvisí s etapami 0.5.0 (stav, průběh) a 0.6.0 (knihovna ikon).
- **Ikony nástrojové lišty:** všech 27 hodnot `UiIcon` ve sjednocené kresbě (mřížka 16, tah 1,5).
- **Vyřazené motivy artworku:** A centrální téma, B logická mapa, C myšlenková mapa jako plošný spoj, E šachový král, F monogram M.

Rozsah těchto konceptů se stanoví před příslušnou etapou Mastermindu.
