# Společný katalog ikon – plán

**Stav 26. 12. 2026: Radim schválil plán i 116 kreseb první dávky (IK-A). Kresby druhé dávky (35 ikon pro vaření, IK-D) čekají na schválení, kód nezahájen.**
**Rozhodl Radim 25. 12. 2026:** katalog je samostatná etapa a využijí ho všechny moduly. Přijde před Memoirem 0.3.0 a Cookbookem. Memoir 0.2.0, Mastermind 0.7.0 ani Scribe na něj nečekají.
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
| IK-B – katalog | tabulka a kreslicí funkce ve sdílených Controls, vygenerované SVG, testy | schválené kresby a samostatný souhlas s kódem |
| IK-C – Mastermind | nová kresba lišty podle návrhu, 48 ikon z katalogu | po sloučení Mastermindu 0.7.0, aby se úpravy nekřížily |
| IK-D – vaření | druhá dávka: kresby ke schválení, pak doplnění do katalogu | seznam z plánu Cookbooku |

Memoir 0.3.0 čeká na IK-A a IK-B, Cookbook navíc na IK-D. IK-C neblokuje nikoho. Ostatní moduly převezmou ikony až ve svých schválených etapách.

IK-B mění sdílenou část, proto dostane vlastní větev a sloučí se do `main` samostatně. Navržená verze Controls je 0.7.0 (MINOR). Verze modulů se zvyšuje až s vydáním, které ikony použije.

## 7. Ověření a akceptace

- Automaticky: jedinečná ID, zachovaných původních 48 ID, každá ikona se vykreslí neprázdná a uvnitř své plochy ve WinForms i Skia, shoda 48 ikon s dnešním vykreslením v dohodnuté toleranci.
- Vizuálně: přehled katalogu ve světle a tmě při 100 a 150 % DPI, bez ořezu a slitých tahů v 16 px.
- Mastermind (IK-C): otevření existující mapy, export do PNG a PDF beze změny ikon; cílené testy ikon a stylů.
- Testy ostatních modulů se nespouštějí, dokud jejich kód nic z katalogu nepoužívá.

## 8. K rozhodnutí

1. ~~Schválit rozsah první dávky (116 ikon) a zahájit IK-A.~~ Schváleno 26. 12. 2026.
2. ~~Schválit kresby první dávky.~~ Schváleno 26. 12. 2026.
3. Schválit kresby druhé dávky, případně určit ikony k překreslení.
4. Potom samostatně rozhodnout o kódu IK-B a o tom, kde vznikne.

## Stav předání

- Hotovo: inventura návrhu a kódu, tento plán, kresby 116 ikon první a 35 ikon druhé dávky v mřížce 16 × 16. Přehled ve světlém a tmavém motivu ve 32, 20 a 16 px: https://claude.ai/artifact/DZtubg2vhK3BiiFfUwQSwW (soukromý artefakt). SVG soubory a data `icons.json` jsou ve složce `ikony` projektu RadimHUB.
- Ověřeno v prohlížeči: žádná ikona nepřesahuje svou plochu, ID jsou jedinečná. Tvary 48 stávajících ikon jsou převedené výpočtem z `IconLibrary.cs`; shoda se skutečným vykreslením v aplikaci ověřena není, patří do IK-B.
- Nezahájeno: IK-B, IK-C a doplnění druhé dávky do kódu (IK-D). Sestavení ani testy nebyly spuštěny.
- Další krok: Radimovo schválení druhé dávky kreseb.
