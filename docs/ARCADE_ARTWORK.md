# Arcade – artwork modulu, ikony her a grafické podklady

**Motiv B Ovladač a barvu 1 Malina vybral Radim 2. 1. 2027.** Ikony čtyř her jsou součástí téhož návrhu a nikdo je zatím samostatně nepřipomínkoval.

Podklad pro budoucí úpravu modulu Arcade. Není zadáním etapy, změnou verzí ani souhlasem se zahájením programování. V aplikaci je do té doby původní oranžová kresba (`ArcadeArtwork.cs`).

- Plátno se všemi návrhy: [Arcade – artwork a ikony](https://claude.ai/artifact/TkE9hL37HpfLVb1afAS4Mp) (soukromý artefakt uživatele). Nevybrané motivy: A Automat, C Joystick, D Kapesní konzole. Nevybraná barva: 2 dnešní oranžová (`#FF7043`), příliš blízká Heritage.
- SVG podklady: složka `docs/evidence/arcade-artwork/` na větvi `claude/project-thread-5njjht`, do `main` přijdou až s etapou. Jsou vizuální reference; produkční kresba vznikne v kódu.

## 1. Motiv

Herní ovladač se směrovým křížem, čtyřmi tlačítky a zářícím čipem uprostřed. Zadní vrstvu tvoří kruh a dva spoje plošného spoje s prokovy. Jazyk tahů, gradientů a prokovů je stejný jako u [Harvesteru](HARVESTER_ARTWORK.md) a [Cookbooku](COOKBOOK_ARTWORK.md). Oproti dnešní kresbě odpadá mřížka nad ovladačem a malá varianta drží stejný obrys jako velká.

## 2. Varianty

| Varianta | Rám | Obsah | Tahy (kontura / detail) |
| --- | --- | --- | --- |
| Hero | 52 × 40 (x −6 až 46) | Compact + zadní kruh a dva zadní spoje | 1,25 / 0,95 |
| Compact | 40 × 40 | horní tlačítka, tělo, kříž, čtyři tlačítka, čip | 1,8 / 1,4 |
| Small | 40 × 40, pod 24 device px (`SmallMark`) | tělo, kříž čarou, jedno velké tlačítko | 2,4 / 2,6 |

Ikony her mají jen Compact a Small (bez zadní vrstvy).

## 3. Geometrie ovladače (jednotky rámu 40 × 40)

Pořadí kreslení odpovídá pořadí v seznamu. L = kontura, D = detail dané varianty.

- **Zadní vrstva Hero:** kruh střed [20; 20], r 17,2 (Back, obrys BackLine 0,8); spoje `M5 28H.5L-2.5 25V20` a `M35 28H39.5L42.5 25V12` s prokovy r 1,3 na [−2,5; 18,7] a [42,5; 10,7].
- **Horní tlačítka:** `M9 11V9.4A1.8 1.8 0 0 1 10.8 7.6H14.2A1.8 1.8 0 0 1 16 9.4V11` a totéž posunuté o +15 v ose x, Key1 → Key2 (jeden společný gradient), kontura Line.
- **Tělo:** `M12 10H28C32.6 10 34.6 13.2 35.5 18.5L37 27.8C37.8 33 32.2 35 29.2 31L26 27H14L10.8 31C7.8 35 2.2 33 3 27.8L4.5 18.5C5.4 13.2 7.4 10 12 10Z`, Body1 → Body2, kontura Line.
- **Kříž:** `M9.2 16.4H11.2V14.4H14V16.4H16V19.2H14V21.2H11.2V19.2H9.2Z`, výplň Recess, tah Line D.
- **Tlačítka:** kruhy r 1,55 na [27,6; 14,4], [31; 17,8], [27,6; 21,2] a [24,2; 17,8], Key1 → Key2, tah Line 0,7 D.
- **Čip:** čtverec 5,2 × 5,2 na [17,4; 19,8], poloměr 1,1, Key1 → Key2, tah Line 0,8 L, v tmavém motivu záře Glow; uvnitř čtverec OnKey 2,5 × 2,5 na [18,75; 21,15], poloměr 0,7, tah 0,7 D.
- **Small:** tělo `M12 9.5H28C33 9.5 35 13 36 19L37.4 27.5C38 32.5 32.5 34.5 29.6 30.5L26.5 26.5H13.5L10.4 30.5C7.5 34.5 2 32.5 2.6 27.5L4 19C5 13 7 9.5 12 9.5Z` (Body, kontura); kříž `M9.5 18H16.5M13 14.5V21.5` (Line 2,6); tlačítko r 3,6 na [27; 18] (Key, bez kontury).

## 4. Ikony her

| Hra | Compact | Small |
| --- | --- | --- |
| Sudoku | deska [4; 4], 32 × 32, r 4,5 (Body); mřížka 3 × 3 po 10,67; střední pole Key se zářícím okrajem a číslicí 9 (OnKey); v rozích 5, 3, 7, 1 (Line) | deska s mřížkou, střední pole Key, bez číslic |
| Hledání min | osm trnů od okraje 3,6; koule r 11,6 (Body) s odleskem; čip 8 × 8 na [16; 16] | trny, koule r 10,8, čtverec Key 9,2 |
| 2048 | čtyři dlaždice 15,2 × 15,2, r 3, na 3,6 a 21,2; číslice 2, 0, 4 (Body) a 8 (Key, záře) | tři dlaždice Body a jedna větší Key, bez číslic |
| Pexeso | zadní karta 17 × 24,4 otočená o −10° (Body, kosočtverec); přední 17 × 24,4 otočená o 8° (Key, záře) s hvězdou OnKey | dvě neotočené karty, hvězda na přední |

Přesné křivky včetně číslic jsou v SVG podkladech.

## 5. Paleta Malina

| Role | Světlý | Tmavý |
| --- | --- | --- |
| Line | `#94103F` | `#FFB3CE` |
| Body1 → Body2 | `#FFE3EC` → `#FBB3CA` | `#BE2C62` → `#6A1B40` |
| Key1 → Key2 | `#FF5C91` → `#CC1F5C` | `#FF8DB3` → `#FF4F87` |
| Back / BackLine | `#FFEBF2` / `#CF8BA4` | `#452439` / `#8F5570` |
| Recess | `#FFFFFF` | `#2D1A2E` |
| Soft (tento motiv nepoužívá) | `#C47590` | `#B06A88` |
| OnKey | `#FFFFFF` | `#3A0A1E` |
| Glow | – | `#FF4F87` |

Identita modulu: tmavý akcent `#FF4F87`, kresba `#FFB3CE`; světlý akcent `#CC1F5C`, kresba `#94103F`. Kontrast bílé na světlém akcentu je 5,4 : 1 (dnešní oranžová má 4,4 : 1). Na tmavém akcentu se používá tmavý text. Vysoký kontrast používá stávající `ArtworkPalette.Monochrome`.

## 6. Ikona navigace

Mřížka 24, tah 1,5, barva textu, nahradí kresbu `HubIcon.Arcade`:
`M7.5 6H16.5C19 6 20.2 7.8 20.7 11L21.5 16.2C22 19.3 18.7 20.4 17 18.2L15.2 16H8.8L7 18.2C5.3 20.4 2 19.3 2.5 16.2L3.3 11C3.8 7.8 5 6 7.5 6ZM6.5 11H10.5M8.5 9V13M14.9 11H15.1M17.4 11H17.6`

## 7. Realizace (až se schválenou etapou)

- `ArcadeArtwork.cs` a `HubIcon.Arcade`: nová kresba podle bodů 3 a 6; `ArtworkPalette` a `ModuleIdentity`: paleta Malina. Soubory sdílené identity (VisualIdentity, Shell) jsou společné části, změna proto potřebuje souhlas a novou verzi Shellu i Arcade.
- `ArcadeHomeView.cs`: kresba Sudoku místo `DrawMiniSudokuArt` a kresby na kartách připravovaných her.
- Návrh neřeší vzhled samotné hry Sudoku (témata desky, lišta).
