# Harvester – artwork modulu a grafické podklady

**Motiv E Bedna vybral Radim 30. 12. 2026. Celou sadu s barvou 1 Řepka schválil téhož dne.**

Podklad pro budoucí modul Harvester ([plán](HARVESTER_ROADMAP.md)). Není zadáním etapy, změnou verzí ani souhlasem se zahájením HV-02. Ze sady je v aplikaci jen ikona navigace, jako zástupná kresba neaktivní karty „Připravujeme“.

- Plátno se všemi návrhy: [Harvester – artwork a ikony](https://claude.ai/artifact/46ft8hXrYP7cDZbhM8z6g8) (soukromý artefakt uživatele). Vyřazené motivy: klas, A Drapák, B Web do zásobníku, C Kombajn, D Magnet. Vyřazená barva: 2 Písek (`#D0A570`).
- SVG podklady: [`evidence/harvester-artwork/`](evidence/harvester-artwork/). Jsou vizuální reference; produkční kresba vznikne v kódu.

## 1. Motiv

Bedna, ze které vyčnívá sebraný dokument a produktový obrázek. Přezka je zářící čip, zadní vrstvu tvoří kruh a dva spoje plošného spoje (jen 0/45/90°) s prokovy. Jazyk tahů, gradientů a prokovů je stejný jako u [Singularity](SINGULARITY_ARTWORK.md) a [Cookbooku](COOKBOOK_ARTWORK.md).

## 2. Varianty

| Varianta | Rám | Obsah | Tahy (kontura / detail) |
| --- | --- | --- | --- |
| Hero | 52 × 40 (x −6 až 46) | Compact + zadní kruh a dva zadní spoje | 1,25 / 0,95 |
| Compact | 40 × 40 | dokument, obrázek, bedna se dvěma latěmi, čip | 1,8 / 1,4 |
| Small | 40 × 40, pod 24 device px (`SmallMark`) | rovný dokument a obrázek, bedna bez latí, čip bez kontury | 2,4 / 2,2 |

## 3. Geometrie (jednotky rámu 40 × 40)

Pořadí kreslení odpovídá pořadí v seznamu. Small je samostatná sada tvarů.

- **Zadní vrstva Hero:** kruh střed [20; 20], r 17,2 (Back, obrys BackLine 0,8); spoje `M5 28H.5L-2.5 25V20` a `M35 28H39.5L42.5 25V12` s prokovy r 1,3 na [−2,5; 18,7] a [42,5; 10,7].
- **Dokument:** obdélník [8; 5], 13 × 17, poloměr 1,8, Body1 → Body2, kontura Line; řádky `M11 9.5H18M11 13H18` barvou Line. Celé otočeno o −9° kolem [14; 14].
- **Obrázek:** obdélník [18; 6], 15 × 15, poloměr 1,8, Key1 → Key2, kontura Line; hory `M20.5 17L24 12.5L27 16L28.5 14.5L30.5 17` a slunce r 1,2 na [28,4; 10] barvou OnKey. Celé otočeno o 8° kolem [25; 14].
- **Bedna:** `M5 19.5H35L32.5 35.5H7.5Z`, Body1 → Body2, kontura Line; latě `M6 25H16M24 25H34M7 30.5H16M24 30.5H33`.
- **Čip:** čtverec 7 × 7 na [16,5; 24], poloměr 1,4, Key1 → Key2, kontura Line, v tmavém motivu záře Glow; uvnitř čtverec OnKey 3,36 × 3,36 na [18,32; 25,82], poloměr 0,7, tah 0,8 × detail.
- **Small:** dokument `M6.5 19V7.5A2.4 2.4 0 0 1 8.9 5.1H15V19Z` (Body, kontura); obrázek [15,5; 3], 18,5 × 20, poloměr 2,6 (Key) s horou `M19 16.5L23.5 10.5L30.5 17.5` (OnKey 2,2); bedna `M4 20H36L33.5 36H6.5Z` (Body, kontura); čip [16; 25], 8 × 6,5, poloměr 1,3 (Key).

## 4. Paleta Řepka

| Role | Světlý | Tmavý |
| --- | --- | --- |
| Line | `#5C5305` | `#FFF3A0` |
| Body1 → Body2 | `#FBF6CC` → `#EFE383` | `#A39217` → `#5A5216` |
| Key1 → Key2 | `#F2DF35` → `#C2AE0C` | `#FFF06B` → `#E3CF1F` |
| Back / BackLine | `#FBF7D6` / `#B3AA6B` | `#3F4230` / `#87855A` |
| Recess | `#FFFFFF` | `#2C2F2A` |
| Soft (tento motiv nepoužívá) | `#A39A52` | `#A19D5F` |
| OnKey | `#FFFFFF` | `#302C08` |
| Glow | – | `#E3CF1F` |

Identita modulu: tmavý akcent `#E3CF1F`, kresba `#FFF3A0`; světlý akcent `#756900`, kresba `#5C5305`. Vysoký kontrast používá stávající `ArtworkPalette.Monochrome`.

## 5. Ikona navigace

[`harvester-hubicon.svg`](evidence/harvester-artwork/harvester-hubicon.svg): mřížka 24, tah 1,5, barva textu. V kódu `HubIcon.Harvester`.

## 6. SVG podklady

| Soubor | Obsah |
| --- | --- |
| `harvester-hero-{light,dark}.svg` | Hero 52 × 40 |
| `harvester-compact-{light,dark,mono-light,mono-dark}.svg` | Compact 40 × 40 |
| `harvester-small-{light,dark,mono-light,mono-dark}.svg` | Small 40 × 40 |
| `harvester-hubicon.svg` | ikona navigace 24 × 24, `currentColor` |

## 7. Realizace (až se schválenou etapou modulu)

Nový `HarvesterArtwork.cs` po vzoru `CookbookArtwork.cs`, nový motiv v `ModuleMotif`, `ModuleIdentity`, `ArtworkPalette` a `ModuleArtworkDrawing`. Neaktivní karta do té doby zůstává v neutrální identitě podle [standardu](MODULE_DESIGN_GUIDELINES.md).
