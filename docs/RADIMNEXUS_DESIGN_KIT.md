# RadimNexus — Shared Design Kit (SVG a vizuální prostředky)

**Stav:** směr společných grafických podkladů schválen 25. 12. 2026, návrh kontraktu a plán; sdílený [katalog ikon](ICON_CATALOG_PLAN.md) je od 26. 12. 2026 v Controls 0.7.0, moduly ho zatím nepoužívají; ostatní části (palety, typografie, miniatury) nezahájeny.  
**Zdroje:** [standard UI](MODULE_DESIGN_GUIDELINES.md), [Mastermind 0.6.1](MASTERMIND_0_6_1_REVIEW_FIX.md), [Mastermind 0.9.0](MASTERMIND_0_9_0_PLAN.md), [Memoir 0.2.0](MEMOIR_0_2_0_PLAN.md), [Memoir 0.3.0](MEMOIR_0_3_0_PLAN.md), [AGENTS.md](../AGENTS.md).

> **Rozhodnutí 25. 12. 2026:** katalog ikon je samostatná etapa pro všechny moduly a přijde před Memoirem 0.3.0 a Cookbookem. Platí [plán katalogu](ICON_CATALOG_PLAN.md). Kde se s ním tento dokument rozchází (mřížka, zdroj kreseb, pořadí), má u ikon po schválení přednost plán katalogu.

## 1. Záměr a hranice

Jeden původní vizuální zdroj pro opakovaně používané ikony, symboly, palety, typografii, miniatury a návrhové podklady RadimNexusu. Prvním praktickým společným využitím jsou Mastermind a Memoir. Další konzumenti Heritage a Calendar postupně při schválených úpravách, ne povinný redesign všech modulů.

- Sdílené tovární prostředky: běžné ikony akcí, stavů, priorit, organizace a plánování, grafické označení a tokeny.
- Modulové prostředky: vlastní artwork, vizuální identita, specifické tvary a diagramy Mastermindu, archivní symboly Heritage apod. Nenutit všechny moduly ke stejnému vzhledu obsahu.
- Uživatelské prostředky: importované ikony, obrázky, přílohy, šablony a vlastní palety zůstávají v příslušném modulovém úložišti, s existujícími bezpečnostními a zálohovacími kontrakty; nejde o vytvoření sdíleného uživatelského katalogu ani služby.
- Design Kit je zdrojová knihovna a návrhová dokumentace, nikoliv nový modul Shellu nebo automaticky sdílený nově vyvinutý runtime framework. Nezvyšovat verze modulů jen kvůli dokumentaci.

## 2. Výchozí stav (ověřit při první implementaci)

V Mastermind `IconLibrary.cs` je 48 původních vestavěných vektorových SKPath ikon v kategoriích Status, Priority, Ideas, Planning, Technology, Organization; BuiltInIcon má stabilní ID, název, kategorii a klíčová slova. Dokumenty mohou na tato ID odkazovat a jejich vizuální význam se nesmí změnit migrací. Část ikon má přímý význam i v Memoiru. Vlastní PNG/SVG ikony Mastermindu nadále spravuje jeho vlastní knihovna. SVG import 0.9 je budoucí funkce, nikoli výchozí stav.

Stávající Shared/Controls a Shared/VisualIdentity jsou zdroj společných ovládacích prvků a artworku (viz MODULE_DESIGN_GUIDELINES); Memoir je používá. Nezakládat druhou paralelní knihovnu totožných UI ikon. Před vytvořením sady inventarizovat již použité grafické podklady, jejich vykreslovací backend, ID a původ/licenci. Kde lze stávající ikonku bezpečně sdílet, neduplikovat ji. Pokud existující symboly nemají SVG zdroj, převeď ověřenou vlastní geometrii do SVG nebo z ní generuj vektorový zdroj po porovnání — ne nahrazovat stávající symbol jiným pod stejným ID.

## 3. Navržený katalog a vizuální pravidla

| Rodina | Příklady společného významu | První využití |
|---|---|---|
| Organizace | složka, dokument, poznámka, záložka, štítek, archiv, koš, hledat, špendlík | Memoir, Mastermind |
| Plánování | kalendář, hodiny, vlajka, milník, cíl, seznam, checklist, schůzka | oba; později Calendar |
| Znalosti | nápad, kniha, odkaz, učení, otázka, síť, rozhodnutí | oba |
| Stavy a priority | hotovo, informace, varování, chyba, hvězda, priorita, čeká | oba |
| Grafické nástroje | výběr, přesun, zarovnání, text, barevná paleta, vektor, spojnice | dle podporované funkce |
| Média | obrázek, příloha, odkaz, tabulka, náhled | Memoir; později ostatní |

Výchozí rozsah: existujících 48 ikon po inventuře, sdílet z nich pouze vhodné položky a přidávat nové na základě skutečné potřeby. Přesný počet nových ikon schválit v prvním bloku, nikoliv masová výroba tisíců placeholderů. Tovární ID nesmí recyklovat. Veřejný interní klíč například `status-check` či `note`, přesné mapování a namespace zvolit po auditu; existující Mastermind klíče a custom namespace zůstávají funkční, aliasy jsou explicitní a ověřené.

- Jednotný základní viewBox (navržený 24×24 pro funkční piktogramy), konzistentní tahy, zaoblení, vizuální optické vyvážení, čitelnost v malém rozměru i DPI. Podporovat outline a vyplněnou variantu pouze tam, kde to má smysl. Role pozadí a foreground mapovat na skutečné theme tokeny; význam nesmí záviset pouze na barvě.
- Palety: společné referenční vzorníky (ne globální diktát barev map/poznámek), kontrast s popředím, světlo/tma, stavové role, tematický akcent modulu. Spotřebitel může bezpečně uložit vlastní konkrétní hodnoty. Změna továrního vzorníku nesmí měnit již uložený obsah.
- Typografie a rozměry: vycházet z MODULE_DESIGN_GUIDELINES, nepotřebujeme nový font ani plošný rebranding; nevkládat chráněné fonty. Minimum textu dekorativní povahy, dominantní pracovní plocha, čitelné skutečné akce.
- Původní návrhy, bez cizích log, licenčně nejasných ikon či kopírování proprietárních vizuálů. Evidovat původ, licenci a atribuci u každého dodaného cizího prostředku. Ověřit existující podklady před převzetím; neprohlašovat jejich licenci bez dokladu.

## 4. SVG návrhové podklady a struktura zdrojů

Navržený autoritativní návrhový adresář `docs/design/radimnexus/`:
- `README.md`: inventář, vizuální tokeny, pravidla a odkazy na modulové návrhy.
- `icons/`: původní zdrojové SVG po rodinách, identifikátory a metadata v manifestu; jeden kanonický zdroj na ikonu.
- `palettes/`: referenční SVG vzorníky a případná strojově čitelná definice hodnot, žádné runtime nastavení uživatele.
- `previews/`: náhledy rodin a porovnání ve světle/tmě pro schválení.

Modulové makety, specifické tvary a šablony zůstanou v `docs/design/mastermind-090/`, `docs/design/memoir-020/` a dalších odpovídajících adresářích etap; budou odkazovat na kanonická SVG a manifest. Nemnožit identické SVG v několika složkách jen kvůli jinému screenshotu. SVG náhledy UI mohou obsahovat vykreslené instance ikon, ale nejsou druhou autoritativní definicí.

Zdroj SVG je návrhový podklad i kandidát pro generování runtime vektorů. Ověřit statické SVG: viewBox, path/tvary, tahy, výplně, transformace a další schválené prvky; zakázat skripty, externí entity/URL, aktivní HTML, vazby na disk/síť. Tovární assety jsou lokální a verifikované, runtime uživatelský import zůstává další rizikovou cestou s vlastní validací. Nezavádět univerzální SVG runtime pro všechna UI, pokud stačí stávající path/geometrie.

## 5. Integrace bez zbytečného frameworku

- Společnou sadu nepřipravuje první konzument, ale samostatná etapa podle [plánu katalogu](ICON_CATALOG_PLAN.md). Memoir 0.2.0 a Mastermind 0.7.0 na ni nečekají.
- Runtime cesta: preferovat stávající sdílené zdrojové `Compile Include`/Controls/VisualIdentity nebo deterministický generátor vektorové geometrie, pokud prokazatelně stačí. Rozhodnout až po prototypu s WinForms a SkiaSharp; různé backends mohou konzumovat jeden zdroj bez závislosti Memoiru na Mastermindu. Nová kompilovaná sdílená komponenta jen při doložené potřebě a schválení. Nevyhledávat assety ve vývojovém docs adresáři v produkčním běhu; self-contained publikace obsahuje potřebné zdroje.
- Zachovat existující ID Mastermind, kompatibilní vzhled starých map, vektorovou kvalitu exportu a volbu barev dle kontextu. Nové ikony a palety nesmí měnit datové formáty už jen tím, že jsou k dispozici. Uživatelské knihovny, deduplikace a zálohy jsou oddělené. Tovární prostředky z buildů se nemusí zálohovat jako uživatelská data, pokud je lze deterministicky obnovit a stará ID zachovat.
- Další moduly adoptují relevantní ikony až v rámci vlastních schválených funkčních změn; nepřepisovat plošně toolbar, artwork nebo již ověřené UI. Statické návrhy nesmějí nahradit skutečný renderer map nebo poznámek.

## 6. Postup a akceptace

| Blok | Výsledek |
|---|---|
| DK-A – inventura | existující assety a ID, licence, návrh manifestu a role tokenů |
| DK-B – podklady | původní SVG, barvy a náhledy pro skutečný sdílený rozsah, odsouhlasený vizuální směr |
| DK-C – integrace | první/ druhý reálný konzument podle pořadí etap, kompatibilní ID a minimální runtime řešení |
| DK-D – kvalifikace | dokumentace, vizuální kontrola a cílené regresní ověření skutečných konzumentů |

U ikon tyto bloky nahrazují IK-A až IK-D z [plánu katalogu](ICON_CATALOG_PLAN.md). Palety a ostatní podklady zůstávají součástí etap Mastermindu a Memoiru. Navržená akceptace: několik společných ikon z alespoň tří rodin vykreslených v obou modulech, světlo/tma, 100/150 % DPI, bez ořezu a nečitelných tahů; stejný zdroj/ID, správný kontextový odstín; všechny dosavadní Mastermind ikony zůstanou dostupné a výstup staré mapy stejný. Ověřit bez přístupu k síti v produkčním self-contained sestavení. Testy jen těch konzumentů, jejichž kód či prostředky se skutečně změnily, podle AGENTS.md. Změny sdíleného enginu musí mít schválený rozsah.

## Stav předání

- Produktový směr a dokumentace připraveny 25. 12. 2026.
- Vlastní SVG soubory, inventura a vizuální podklady: NOT STARTED; součást prvního příslušného checkpointu.
- Sdílený runtime, testy a vydání: NOT STARTED / NOT RUN.
- Inventura ikon: hotova 26. 12. 2026 v [plánu katalogu](ICON_CATALOG_PLAN.md).
- Další krok: schválit plán katalogu. Nezahajovat jiný modul kvůli tomuto dokumentu.
