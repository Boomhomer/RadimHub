# Společný katalog ikon – plán

**Stav 26. 12. 2026: Radim schválil plán i všech 151 kreseb. Kód (IK-B) prošel kontrolou na Windows a po Radimově souhlasu je sloučený jako Controls 0.7.0 ([PR 7](https://github.com/Boomhomer/RadimHub/pull/7)); vznikl podle [zadání v § 9](#9-zadání-ik-b).** IK-C vydáno 30. 12. 2026 v Mastermindu 0.8.0.
**Rozhodl Radim 25. 12. 2026:** katalog je samostatná etapa a využijí ho všechny moduly. Přijde před Memoirem 0.4.0 a Cookbookem. Memoir 0.2.0, Mastermind 0.7.0 ani Scribe na něj nečekají.
**Zdroje:** [Design Kit](RADIMNEXUS_DESIGN_KIT.md), [Mastermind 0.9.0 § 3](MASTERMIND_0_9_0_PLAN.md), `src/Modules/Mastermind/IconLibrary.cs`, `src/Modules/Mastermind/UiChrome.cs` a Radimův návrh [Mastermind – nové ikony a značky](https://claude.ai/artifact/3Xjg6iTUZRyUXUv4qvdtqt) (soukromý artefakt, 19. 12. 2026, části „Značky uzlů“ a „Ikony nástrojové lišty“).

## 1. Cíl

Jedna sada ikon se stálými ID, ze které kreslí všechny moduly. Každá ikona se kreslí jednou a vypadá stejně ve světlém i tmavém motivu a v každé velikosti.

Mimo etapu:

- artwork a ikony identity modulů, včetně Cookbooku; ty mají vlastní návrhy,
- import vlastních SVG, který zůstává v Mastermindu 0.9.0,
- plošné překreslení stávajících modulů.

## 2. Co už v aplikaci je

Porovnání návrhu z 19. 12. s kódem v `main` 26. 12. 2026:

| Část návrhu | Stav v aplikaci |
|---|---|
| 6 symbolů (Hvězda, Vlajka, Nápad, Srdce, Otázka, Varování) | Jsou mezi 48 ikonami galerie, s jinou kresbou. Starší hodnota `Symbol` se na uzlu stále píše znakem písma. |
| Cíl, Termín, Osoba, Komentář | Jsou: `idea-target`, `plan-calendar`, `org-user`, `idea-chat`. |
| Rozhodnutí, Riziko | Chybí. Nejbližší `prio-shield` znamená Ochranu, ne riziko. |
| Vlajky v 7 barvách | Je jedna vlajka v pevné barvě. |
| Priorita 1–5 | Funkce je, kreslí se jako text „P1“ až „P5“. |
| Průběh po čtvrtinách | Průběh 0–100 % je, kreslí se jako pruh s číslem. Kruhová značka chybí. |
| 5 stavů | Stav je volný text. Barevné značky stavů chybí. |
| Poznámka, Odkaz, Příloha, Interní odkaz | Funkce jsou, kreslí se znaky ✎ ↗ 📎 ↳. |
| 27 ikon nástrojové lišty | Všech 27 v aplikaci je, ve starší kresbě přímo v kódu. |

Další ikony v kódu, každá sada zvlášť: `HubIcon` v Shellu, `UiIcon` v Pathfinderu (mimo jiné Záložka, Web, E-mail, Kopírovat, Řazení, Nákupy), značky detailu v Heritage a typy souborů ve sdílených Controls. Singularity má navržené kresby ikon v [`evidence/singularity-artwork/icons/`](evidence/singularity-artwork/icons/), v UI modulu použité nejsou.

## 3. Obsah katalogu

| Skupina | Počet | Původ |
|---|---|---|
| Stávající ikony Mastermindu | 48 | převzít beze změny ID, názvu, kategorie i kresby |
| Nástroje a ovládání | 22 | z návrhu lišty: Panel, Soubor, Uložit, Zpět, Znovu, Motiv, Hledat, Mřížka, Soustředění, Inspektor, List, Oddálit, Přiblížit, Přizpůsobit, Zavřít, Prohodit, Smazat, Otevřít odkaz, Obrázek, Přidat, Nahoru, Dolů |
| Značky | 20 | z návrhu: Rozhodnutí, Riziko, Poznámka, Příloha, Interní odkaz, priorita 1–5, průběh 0–100 % po čtvrtinách, 5 stavů |
| Běžné doplnit | 12 | nakreslit: Záložka, Štítek, Archiv, Tabulka, Kopírovat, Upravit, Export, Import, Tisk, Filtr, Řazení, Více |
| Text a poznámky | 14 | nakreslit: Nadpis, Tučné, Kurzíva, Podtržení, Barva textu, Zvýraznění, Odrážky, Číslování, zarovnání vlevo, na střed a vpravo, Citace, Pero, Guma |
| **První dávka celkem** | **116** | 48 hotových, 42 z návrhu, 26 k nakreslení |
| Vaření a potraviny | 35 | druhá dávka podle [plánu Cookbooku, § 5](COOKBOOK_0_1_0_PLAN.md) |

- Seznam a ID druhé dávky určuje plán Cookbooku. Dávka musí být hotová před UI Cookbooku a první dávku nezdržuje.
- Barevné vlajky jsou jedna kresba s volbou barvy, ne sedm ikon.
- Téma, Podtéma, Vztah, Struktura a Minimapa z návrhu lišty zůstanou ikonami Mastermindu. Jinde nemají význam.
- Kde má návrh jinou kresbu téže věci než 48 stávajících ikon, platí stávající. Kresba pod existujícím ID se nemění.
- Pathfinder, Shell, Heritage a typy souborů zůstanou, jak jsou. Jejich tvary mohou posloužit jako předloha chybějících ikon.
- Další ikony se přidávají jen podle skutečné potřeby modulu.

## 4. Pravidla kresby a ID

- Mřížka 16 × 16, tah 1,5, kulaté konce, barva textu. Stejně jsou nakreslené návrh lišty i ikony Singularity. Nahrazuje to předběžných 24 × 24 z Design Kitu.
- 48 stávajících ikon si v mapě ponechá svůj silnější tah. Tloušťku určuje místo použití, kresba je jedna.
- Barva nikdy není jediný nositel významu: priorita má číslo, stav symbol, průběh výseč.
- ID je stálé a nerecykluje se. Stávající předpony (`status-`, `prio-`, `idea-`, `plan-`, `tech-`, `org-`) zůstávají; nové skupiny dostanou `ui-`, `mark-`, `text-` a `food-`.
- Jen vlastní kresby, žádné převzaté sady ani loga.

## 5. Jak ho moduly použijí

- Katalog bude ve sdílené knihovně `src/Shared/Controls`, na kterou už odkazují Shell i všechny moduly. Nový projekt ani závislost nevzniká.
- Položka má ID, český název, kategorii, klíčová slova a kresbu zapsanou jako SVG path data.
- Moduly ve WinForms zavolají jednu společnou kreslicí funkci s ID, velikostí a barvou. Mastermind načte tatáž data do SkiaSharp (`SKPath.ParseSvgPathData`), takže PNG, PDF i budoucí SVG export zůstanou vektorové.
- Jediným zdrojem je tabulka v kódu. SVG soubory a přehled v dokumentaci se z ní generují. Design Kit původně počítal s opačným směrem; tento je jednodušší a dvě verze se nemohou rozejít.
- Modul ukládá do svých dat jen ID. Neznámé ID musí nový konzument zobrazit náhradní ikonou, ne odmítnout data.

### Staré mapy Mastermindu

- Žádná změna formátu `.mmind`, ID ani vzhledu.
- Mastermind převezme kresbu 48 ikon z katalogu až po porovnání s dnešním vykreslením ve světlém i tmavém motivu. Ikona, která by se viditelně lišila, si ponechá dnešní kód.
- Znaky na uzlech (★, P3, ✎, ↗) zůstanou. Jejich výměna za nové značky by změnila vzhled hotových map, proto se rozhodne samostatně v plánu Mastermindu 0.9.0.
- Nové ikony se **nezobrazí v galerii Mastermindu automaticky**. Dnešní verze totiž mapu s neznámým ID ikony odmítne celou otevřít (`Map.cs`, kontrola `GraphicIcon.Valid`). Rozšíření galerie patří do vydání Mastermindu s poznámkou o kompatibilitě, navrženo 0.9.0.

## 6. Postup

| Blok | Výsledek | Podmínka |
|---|---|---|
| IK-A – kresby | přehled 116 ikon ve světlém a tmavém motivu ve velikostech 16, 20 a 32 px; bez kódu | schválení tohoto plánu |
| IK-B – katalog | tabulka všech 151 ikon a kreslicí funkce ve sdílených Controls, vygenerované SVG, testy | schváleno 26. 12. 2026, § 9 |
| IK-C – Mastermind | nová kresba lišty podle návrhu, 48 ikon z katalogu | po sloučení Mastermindu 0.7.0, aby se úpravy nekřížily |
| IK-D – vaření | kresby druhé dávky; do kódu jdou společně s IK-B | kresby schváleny 26. 12. 2026 |

Memoir 0.4.0 i obrazovky Cookbooku čekají na IK-B. IK-C neblokuje nikoho. Ostatní moduly převezmou ikony až ve svých schválených etapách.

IK-B mění sdílenou část, proto dostane vlastní větev a sloučí se do `main` samostatně. Navržená verze Controls je 0.7.0 (MINOR). Verze modulů se zvyšuje až s vydáním, které ikony použije.

## 7. Ověření a akceptace

- Automaticky: jedinečná ID, zachovaných původních 48 ID, každá ikona se vykreslí neprázdná a uvnitř své plochy ve WinForms i Skia, shoda 48 ikon s dnešním vykreslením v dohodnuté toleranci.
- Vizuálně: přehled katalogu ve světle a tmě při 100 a 150 % DPI, bez ořezu a slitých tahů v 16 px.
- Mastermind (IK-C): otevření existující mapy, export do PNG a PDF beze změny ikon; cílené testy ikon a stylů.
- Testy ostatních modulů se nespouštějí, dokud jejich kód nic z katalogu nepoužívá.

## 8. K rozhodnutí

1. ~~Schválit rozsah první dávky (116 ikon) a zahájit IK-A.~~ Schváleno 26. 12. 2026.
2. ~~Schválit kresby první dávky.~~ Schváleno 26. 12. 2026.
3. ~~Schválit kresby druhé dávky.~~ Schváleno 26. 12. 2026.
4. ~~Kód IK-B a kde vznikne.~~ Schváleno 26. 12. 2026: podle § 9, od 26. 12. 2026 v cloudovém vlákně.
5. ~~Sloučení větve s katalogem do `main` a verze Controls.~~ Schváleno a sloučeno 26. 12. 2026 jako Controls 0.7.0.

## 9. Zadání IK-B

**Změna 26. 12. 2026:** Radim rozhodl, že katalog vznikne v cloudu souběžně s Memoirem 0.2.0 na PC. Agent na PC ho nezačíná. Větev je `claude/project-thread-60rt3q` místo `feature/icon-catalog`; bod 2 v části Než začneš proto neplatí.

Schváleno: katalog se všemi 151 ikonami ve sdílené knihovně, na vlastní větvi. Průběžný commit a push na tuto větev jsou povolené, sloučení do `main` schvaluje Radim zvlášť.

### Než začneš

1. Přečti `AGENTS.md`, tento plán a [data kreseb](ICON_CATALOG_DATA.md).
2. Na PC smí běžet jen jeden úkol. Pokud je rozdělaný Mastermind 0.7.0 nebo Memoir 0.2.0, nejdřív ho dokonči nebo bezpečně ulož commitem a pushem na jeho větev. Katalog nespěchá, čeká na něj až Memoir 0.4.0 a obrazovky Cookbooku.
3. Zkontroluj `git status` a stav vzdáleného `main` a z aktuálního `main` založ větev `feature/icon-catalog`.

### Co udělat

1. **Tabulka** `IconCatalog` v `src/Shared/Controls`: všech 151 ikon z dat beze změny ID, názvů, pořadí vrstev, barev a path data. Položka má ID, název, skupinu, klíčová slova a vrstvy. Přístup: celý seznam a hledání podle ID, které u neznámého ID vrátí `null`. Tabulka je v kódu; aplikace za běhu nečte nic z `docs`.
2. **Čtení path data pro GDI+**: malý vlastní převod na `GraphicsPath`. Stačí příkazy uvedené v datech, včetně opakování souřadnic bez písmene, úseček po `M`, zkrácených čísel jako `.7.7` a `0-1.4` a eliptických oblouků. Neplatná data vyvolají chybu, nic se tiše nevynechá. Převedené cesty se smějí ukládat do paměti; přístup musí být bezpečný z více vláken a objekty GDI+ se nesmějí hromadit.
3. **Kreslicí funkce** pro WinForms: ID, obdélník, barva textu, barva podkladu, světlý nebo tmavý motiv, volitelná tloušťka tahu (výchozí 1,5 na mřížce 16). Ikona zůstane čtvercová a vystředěná a stav `Graphics` se po kreslení vrátí. Neznámé ID nakreslí neutrální náhradní ikonu.
4. **Vysoký kontrast**: jednobarevný režim. Barevné vrstvy mají barvu textu, `paper` i `on` barvu podkladu, takže číslo priority i symbol stavu zůstanou čitelné.
5. **Volitelná barva** pro ikony bez pevné barvy vrstev, aby šla vlajka kreslit v sedmi barvách z návrhu: `#D93025`, `#E8710A`, `#E0A100`, `#1E8E3E`, `#1A73E8`, `#7B4FD6`, `#8A919C`.
6. **Přehled a SVG** se generují z tabulky testovacím přepínačem: přehled PNG (světlo, tma, vysoký kontrast; 16, 20 a 32 px při 100 a 150 %) do `artifacts/`, SVG soubory do `docs/evidence/icon-catalog/`.

### Co nedělat

- Neměnit žádný modul, Shell ani VisualIdentity. Mastermind převezme ikony až v IK-C, po sloučení 0.7.0.
- Nepřekreslovat ikony. Když se kresba vykreslí špatně, zapiš to do Stavu předání a zeptej se Radima.
- Nepřidávat závislosti; Controls zůstanou bez SkiaSharp.
- Neměnit formáty dat, neimportovat SVG a nevytvářet výběr ikon v UI.
- Verzi Controls (navržená 0.7.0) a `CHANGELOG.md` změnit až po schválení sloučení.

### Testy

Nový přepínač `--icon-catalog` v `tests/RadimHub.Tests`:

- 151 jedinečných ID; 48 ID, názvů a klíčových slov se shoduje s `IconLibrary.BuiltIn`.
- Tabulka se shoduje s bloky JSON v `ICON_CATALOG_DATA.md`.
- Každá ikona se v GDI+ vykreslí neprázdná v 16, 20 a 32 px a nepřesáhne svou plochu.
- Převod path data: každý používaný příkaz, relativní i absolutní oblouky, zkrácená čísla, neplatný vstup.
- Neznámé ID a jednobarevný režim; u všech priorit a stavů zůstane symbol odlišný od podkladu značky.
- **Shoda 48 ikon s Mastermindem:** v testu vykresli přes SkiaSharp `IconLibrary.DrawBuiltIn` a tutéž ikonu z katalogu (`SKPath.ParseSvgPathData`, tah `max(1,4; 0,11 × velikost)`, stejná barva) ve velikostech 18, 28 a 64 px, se světlým i tmavým písmem. Tolerance: nejvýš 0,5 % pixelů s rozdílem kanálu nad 32. *Upřesnění při realizaci:* tvar se porovnává z šestnáctkrát většího vykreslení zprůměrovaného na uvedené velikosti; rozdíl ve skutečné velikosti se jen vypíše (důvod ve Stavu předání).

Potom sestav celé řešení, protože Controls používají všechny moduly. Testy modulů nespouštěj, jejich cesty se nemění. Přehled PNG prohlédni a porovnej se [schváleným přehledem](https://claude.ai/artifact/DZtubg2vhK3BiiFfUwQSwW).

### Hotovo, když

- testy `--icon-catalog` procházejí a celé řešení se sestaví,
- diff obsahuje jen nové soubory v Controls, testy a jejich registraci, vygenerovaná SVG a tento dokument,
- přehled PNG je připravený pro Radima ke kontrole,
- Stav předání uvádí výsledky, odchylky a neověřené věci a větev je odeslaná.

## Stav předání

- Hotovo a schváleno 26. 12. 2026: plán, kresby 116 ikon první a 35 ikon druhé dávky, zadání IK-B. Přehled: https://claude.ai/artifact/DZtubg2vhK3BiiFfUwQSwW (soukromý artefakt). Data pro kód: [ICON_CATALOG_DATA](ICON_CATALOG_DATA.md).
- **IK-B naprogramováno 26. 12. 2026** na větvi `claude/project-thread-60rt3q`, sloučeno týž den: `IconCatalog.cs` (tabulka 151 ikon), `CatalogIcon.cs`, `CatalogIconRenderer.cs` v `src/Shared/Controls`, testy `IconCatalogTests.cs` a přepínače `--icon-catalog` a `--icon-catalog-review <složka přehledů> <složka SVG>`. Vygenerovaná SVG jsou v [`evidence/icon-catalog/`](evidence/icon-catalog/). Žádný stávající soubor aplikace se nezměnil a žádný modul katalog zatím nepoužívá.
- Celé řešení se sestaví bez chyb a varování.
- Testy v Linuxu pod Wine: **6 ze 7 prošlo**. Neprošlo srovnání GDI+ se Skia (19 ikon, nejvýš 1,61 % pixelů). Wine kreslí spoje čar zkoseně místo kulatě a bez vyhlazení; po stejném zkosení ve Skia zbyly jen `ui-grid` a `mark-priority-2`. Rozhodující je proto běh na Windows.
- Běh na Radimově PC s Windows 26. 12. 2026: srovnání GDI+ se Skia prošlo (0,00 %), stejně jako shoda s Mastermindem; celkem 6 ze 7. Test vykreslení se zastavil na kontrole, že se vrací stav `Graphics`. Kontrola porovnávala nastavenou konstantu místo hodnoty, kterou GDI+ skutečně hlásí; opraveno na porovnání před kreslením a po něm. Kreslení se neměnilo. Opakovaný běh na Radimově PC s opraveným testem týž den: **7 passed, 0 failed**.
- Oprava dat: první převod 48 ikon zaokrouhloval na setiny, což u kruhů a oblouků posouvalo tvar (nejvíc `idea-target` a `idea-compass`). Data jsou převedená znovu na tisíciny a po jednotlivých tazích původního kódu. Tvar všech 48 ikon teď odpovídá Mastermindu (0,00 % odlišných pixelů).
- Ve skutečné malé velikosti se liší odstín jednotlivých okrajových pixelů, protože Skia zaokrouhluje vyhlazení na několik stupňů: nejvíc `tech-gear` v 18 px, 1,54 %, tedy 5 pixelů z 324. V 64 px se žádná ikona neliší nad toleranci. Zda to v mapách stačí, rozhodne IK-C.
- Vzhled na Windows potvrdil Radim 26. 12. 2026 nad přehledem z kontrolního balíčku. Ve skutečném modulu ani na více monitorech ikony ověřené nejsou, protože je zatím žádný modul nekreslí.
- IK-C: 30. 12. 2026 hotové, zkontrolované na Windows a vydané v Mastermindu 0.8.0, viz [Stav předání 0.8.0](MASTERMIND_0_8_0_PLAN.md#stav-předání).
- Další krok: žádný povinný, ostatní moduly převezmou ikony ve svých etapách.
