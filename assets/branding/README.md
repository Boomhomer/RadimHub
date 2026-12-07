# Oficiální identita RadimNexus

Zobrazovaná identita aplikace je od RH-066 (RN-01) **RadimNexus**. Technické názvy projektu, assemblies, EXE a datových
adresářů zůstávají `RadimHub`. Zadání a rozhodnutí popisuje [dokument etapy](../../docs/RADIMNEXUS.md).

## Originály (`source/`)

Přesné, nezměněné kopie podkladů dodaných uživatelem 6. 12. 2026. Neupravují se; každá produkční odvozenina vzniká z nich.

| Soubor | Dodáno jako | Obsah | SHA-256 |
| --- | --- | --- | --- |
| `radimnexus-logo-horizontal-on-dark.png` | `1.png` | Horizontální logo na neprůhledném tmavém podkladu, 2172 × 724 px, RGBA (podklad ≈ `#010518`) | `713de850863b29c40abc352d45d08e044ea6b851ff9a2c0ddb95e010ae807704` |
| `radimnexus-symbol.png` | `2.png` | Samostatný symbol, 1536 × 1024 px, RGBA, průhledné pozadí, tvar 865 × 749 px | `eccb2655165fdb048fefdc04f7b3dac922b23e479b01aef4bc27c0338fc86ea8` |
| `radimnexus-logo-horizontal-transparent.png` | `3.png` | Horizontální logo, průhledné pozadí, bílé „Radim“, modré „Nexus“, 2172 × 724 px, RGBA | `91ff353acb22747f6d31c85c4f4778994a97df1a759c5deab3661f7b52f2d21a` |

Referenční návrh budoucí podoby Shellu (SVG) je dokumentace, ne produkční prostředek:
[docs/evidence/radimnexus/shell-reference.svg](../../docs/evidence/radimnexus/shell-reference.svg).

## Produkční prostředky

| Soubor | Použití | Odvození | SHA-256 |
| --- | --- | --- | --- |
| `radimnexus-logo-dark.png` | Header a O aplikaci, tmavý motiv | Výřez průhledného loga na viditelný obsah (alfa ≥ 16) s okrajem 2 % výšky, 1987 × 412 px | `c7da91ff4099128ea01a1e52ccc57e8690012acf45eac57e6c253bc2297b53ad` |
| `radimnexus-logo-light.png` | Header a O aplikaci, světlý motiv | Stejný výřez; neutrální světlé pixely písma „Radim“ přebarvené na `#0B1626`, alfa beze změny | `b3a3f1d71e16e9b5418b77e76497cc4a15a20dba8255387d19d51b2a259b66d0` |
| `radimnexus-icon.png` | Zdroj ICO | Čtverec 941 × 941 px vystředěný na tvar symbolu, odstraněna jen průhledná plocha | `accfa51e2700fd13f0e9b686e9b4520276da819027ae5d2801793b3b6ea99fa1` |
| `radimnexus.ico` | EXE, okno, hlavní panel, Alt+Tab, Průzkumník | 16, 24, 32, 48, 64, 128 a 256 px, 32bitové PNG snímky, bikubické zmenšení celého čtverce | `ee2c9e4fdf987954c2aaa3b81c802cd45662ca43e4ac47c4a50ac50a5f399233` |

Světlá varianta loga je schválené odvození (uživatel, RN-01): dodané průhledné logo má bílé písmo a na světlém povrchu
by nebylo čitelné. Geometrie, alfa kanál, symbol i modré „Nexus“ jsou bitově shodné s tmavou variantou. Nic se
nepřekresluje, nedeformuje ani neořezává; výřezy odstraňují pouze průhledné okraje.

Všechny produkční soubory lze znovu vytvořit z kořene repozitáře bez dalších balíčků:

```cmd
dotnet run --project tools/RadimHub.BrandingAssets --configuration Release -- radimnexus assets/branding docs/evidence/radimnexus/rn01-icon-sizes.png
```

Výsledek je deterministický pro stejnou verzi .NET/GDI+. Kontrolu odvození (přesný výřez, rozsah přebarvení, shoda
vložených prostředků) provádí `RadimNexusTests` v `tests/RadimHub.Tests`.

## Použití v aplikaci

`RadimHub.Shell.csproj` vkládá ICO jako `ApplicationIcon` do nativních prostředků EXE a ICO i obě varianty loga jako
vložené prostředky assembly (`RadimHub.Branding.ApplicationIcon`, `.LogoDark`, `.LogoLight`). Aplikace při spuštění
nepotřebuje složku `assets`. Logo se vykresluje se zachováním poměru stran; malé povrchy používají kopii předškálovanou
na aktuální DPI.

Shell nemá vlastní tray ikonu. Tray Pathfinderu (dříve Rozcestník) má text „Pathfinder“. Jeho ikona (okno i tray) je od RN-05 kompas na tmavé
dlaždici: `src/Modules/Rozcestnik/Rozcestnik.Module/Legacy/Resources/Rozcestnik.ico` a `.png` se generují příkazem
`dotnet run --project tools/RadimHub.BrandingAssets -c Release -- pathfinder <ico> <png> [náhled.png]` ze sdíleného
modelu `CompassGeometry`; ručně se nekreslí.
Moduly mají vlastní artwork podle [designového standardu](../../docs/MODULE_DESIGN_GUIDELINES.md).

Předchozí podklady RadimHubu (`radimhub-icon.png`, `radimhub-logo-horizontal.png`, `radimhub.ico`) jsou dostupné
v historii Gitu do commitu `66cf0b1`.
