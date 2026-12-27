# Cookbook – artwork modulu a grafické podklady

**Motiv A Hrnec vybral Radim 26. 12. 2026 · realizováno v Cookbooku 0.1.0 (27. 12. 2026)**

Podklad pro blok CB-B [plánu Cookbook 0.1.0](COOKBOOK_0_1_0_PLAN.md). Není souhlasem s implementací ani změnou verzí. Karta s výběrem počítala s barvou Bazalka; do realizace ji lze změnit bez zásahu do geometrie.

- Plátno se všemi návrhy: [Cookbook – artwork a ikony](https://claude.ai/artifact/D6urx3vqdYoALBNNvgQzEt) (soukromý artefakt uživatele). Vyřazené motivy: B Kuchařka, C Poklop.
- SVG podklady: [`evidence/cookbook-artwork/`](evidence/cookbook-artwork/). Jsou vizuální reference; produkční kresba vznikne v kódu.

## 1. Motiv

Hrnec s pokličkou. Pára jsou tři spoje plošného spoje (jen 0/45/90°) s prokovy na konci, zdrojem tepla je zářící čip v těle hrnce. Jazyk tahů, gradientů a prokovů je stejný jako u [Singularity](SINGULARITY_ARTWORK.md) a Mastermindu.

## 2. Varianty

| Varianta | Rám | Obsah | Tahy (kontura / spoje) |
| --- | --- | --- | --- |
| Hero | 52 × 40 (x −6 až 46) | Compact + zadní kruh a dva zadní spoje | 1,25 / 0,95 |
| Compact | 40 × 40 | hrnec, okraj, ucha, tři spoje páry, čip | 1,8 / 1,4 |
| Small | 40 × 40, pod 24 device px (`SmallMark`) | hrnec, okraj, ucha, dva proužky páry, čip bez vnitřního obdélníku | 2,4 / 2,4 |

## 3. Geometrie (jednotky rámu 40 × 40)

Pořadí kreslení odpovídá pořadí v seznamu.

- **Zadní vrstva Hero:** kruh střed [20; 20], r 17,2 (Back, obrys BackLine 0,8); spoje `M4.5 25H.5L-2.5 22V17` a `M35.5 25H39.5L42.5 28V33` s prokovy r 1,3 na [−2,5; 15,7] a [42,5; 34,3].
- **Ucha:** `M7.5 24H4.5M32.5 24H35.5` barvou Line, tah 1,7 × kontura. Small: `M7.5 24.5H4M32.5 24.5H36`.
- **Tělo:** `M7.5 19H32.5V29.5A5.5 5.5 0 0 1 27 35H13A5.5 5.5 0 0 1 7.5 29.5Z`, Body1 → Body2, kontura Line.
- **Pára:** `M11.5 16V13.5L8.5 10.5V7.5`, `M20 16V6.2`, `M28.5 16V13.5L31.5 10.5V7.5`; prokovy r 1,7 s otvorem Recess r 0,6 na [8,5; 6], [20; 4,6], [31,5; 6]. Small: `M14 11V9L17 6V4M23 11V9L26 6V4` bez prokovů.
- **Okraj:** obdélník [5,5; 15,6], 29 × 4,4, poloměr 2, Body1 → Body2, kontura Line. Small: [5,5; 15], 29 × 5, poloměr 2,2.
- **Přívody čipu:** `M18 31.2V35M22 31.2V35`. Small je nemá.
- **Čip:** čtverec 8 × 8 na [16; 23,2], poloměr 1,6, Key1 → Key2, kontura Line, v tmavém motivu záře Glow; uvnitř obdélník OnKey 3,84 × 4 na [18,08; 25,2], poloměr 0,8. Small: [15,4; 23,2], 9,2 × 7,6, poloměr 1,4, bez kontury.

## 4. Paleta Bazalka

| Role | Světlý | Tmavý |
| --- | --- | --- |
| Line | `#14602B` | `#A8F0BC` |
| Body1 → Body2 | `#D9F6DF` → `#9FE0AE` | `#2E9A53` → `#195735` |
| Key1 → Key2 | `#46CF74` → `#1F8A3B` | `#82EB9F` → `#46CF74` |
| Back / BackLine | `#E2F8E7` / `#8AB996` | `#1E4A3C` / `#528D70` |
| Recess | `#FFFFFF` | `#173B34` |
| Soft (tento motiv nepoužívá) | `#70AE80` | `#519A73` |
| OnKey | `#FFFFFF` | `#10331C` |
| Glow | – | `#46CF74` |

Identita modulu: tmavý akcent `#46CF74`, kresba `#A8F0BC`; světlý akcent `#1B7F36`, kresba `#14602B`. Vysoký kontrast používá stávající `ArtworkPalette.Monochrome`.

## 5. Ikona navigace

[`cookbook-hubicon.svg`](evidence/cookbook-artwork/cookbook-hubicon.svg): mřížka 24, tah 1,5, barva textu. Nahradí dočasnou kresbu `HubIcon.Cookbook` (kniha).

## 6. SVG podklady

| Soubor | Obsah |
| --- | --- |
| `cookbook-hero-{light,dark}.svg` | Hero 52 × 40 |
| `cookbook-compact-{light,dark,mono-light,mono-dark}.svg` | Compact 40 × 40 |
| `cookbook-small-{light,dark,mono-light,mono-dark}.svg` | Small 40 × 40 |
| `cookbook-hubicon.svg` | ikona navigace 24 × 24, `currentColor` |

## 7. Realizace (až se schváleným blokem CB-B)

Nový `CookbookArtwork.cs` po vzoru `SingularityArtwork.cs`, nový motiv v `ModuleMotif`, `ModuleIdentity`, `ArtworkPalette` a `ModuleArtworkDrawing`, nová kresba `HubIcon.Cookbook`. Ověření: Domů ve čtyřech rozloženích, postranní panel, záložka, světlý a tmavý motiv, 100 a 150 % DPI, vysoký kontrast.
