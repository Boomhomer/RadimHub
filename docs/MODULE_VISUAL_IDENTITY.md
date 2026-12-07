# Artwork Rozcestníku a pozadí brand panelu

Následující části dokumentují původní vizuální etapy. Aktuální sidebar a
vyhrazené oblasti artworku všech tří modulů popisuje [F1.1](XML_FEED_EXPLORER_PHASE_F1_1.md).

Pracovní větev: `feature/module-visual-identity`. Tato etapa pokračuje z commitu
`3a10099201e5787254d322321a7b446572004a7d`, který již sjednotil malou značku.
Předmětem této změny je velký artwork a skutečné pozadí sidebaru.
Implementace byla schválena v commitu `98be1dc4cb9a17b25247d6c1705b9454f3f88842`
a následně finalizována jako integrovaný Rozcestník **1.11.0**. Finalizace mění
pouze verzi, changelog, dokumentaci a očekávání testů; schválená kresba se nemění.

## Výsledek

Hero na domovské kartě tvoří symetrická síť s dominantním středovým hubem,
čtyřmi stejnými okolními uzly a logicky zakřivenými spojnicemi. Jemné svislé
vazby propojují sousední nástroje. Zmizely náhodné křížky, oběžné oblouky,
drobné čárky uvnitř uzlů i další ikonka uvnitř centrálního uzlu.

`ModuleBrandPanel` používá stejný velký artwork jako vlastní vykreslované
pozadí. Větší kompozice zabírá šířku horní části sidebaru; není uzavřená
v poli malé značky. Používá nižší opacitu, povolený částečný ořez a prolnutí
do podkladu. Název a podtitul chrání samostatná zóna a jemné prolnutí.
Přechod do navigace je rovněž prolnutý. Brand řádek má 164 místo 94 logických
px; šířka sidebaru 236 px, skupiny, jejich chování a scrollování zůstávají.

Malá značka zůstala na stejném místě a ve stejné tyrkysové identitě. Její
topologie se odvozuje z aktualizované společné geometrie, aby nešlo o třetí
nezávislou kresbu. Nejde o další výměnu ikon ani novou navigační akci.

## Jediný zdroj a režimy

> **Nahrazeno v RN-05 (7. 12. 2026):** síť uzlů `ConnectionGeometry` nahradil kompas
> `CompassGeometry` v `CompassArtwork.cs` a Background se zobrazuje v pracovní ploše
> přes `WorkspaceBackdrop`. Platný popis je v [designovém standardu](MODULE_DESIGN_GUIDELINES.md)
> a v [RadimNexus](RADIMNEXUS.md), sekce RN-05. Níže je záznam původní etapy.

`src/Shared/VisualIdentity/ConnectionArtwork.cs` obsahuje model
`ConnectionGeometry.Default`: plátno, uzly, jejich rozměry a rohy, vazby
a parametr zakřivení. Všechny varianty procházejí stejný model a kreslicí kód:

| Režim | Použití | Zpracování |
| --- | --- | --- |
| Hero | Domovská karta | Celá kompozice, rovnoměrné měřítko, detail hubu a sekundární vazby |
| Background | Horní brand panel | Vyplnění prostoru s clippingem, nižší opacita, chráněné texty |
| Compact | Dosavadní malá značka | Čtvercová projekce téže sítě, pouze hlavní vazby, bez drobných detailů |

Změna polohy, počtu nebo tvaru uzlů a zakřivení se provádí pouze v modelu;
případné vazby nového uzlu se definují tamtéž. Není nutné synchronizovat tři
sady souřadnic. Režimy mohou měnit projekci, intenzitu a úroveň detailu,
nikoli udržovat vlastní kopii sítě. Renderer obnovuje stav Graphics a dodržuje
svůj i nadřazený clip. Panel se překresluje při změně rozměrů, DPI a motivu,
bez časovačů a animací.

Zůstává zdrojové sdílení přes Compile/Link. Malé interní typy se překládají
do Shellu i modulu; nevznikla nová runtime knihovna ani závislost modulu na
Shellu. Jedná se o stejný kompromis jako v předchozí etapě. Modulové API,
životní cyklus, datové cesty, schéma 4 a ukládání se nemění.
Trvalý postup popisuje [designový standard](MODULE_DESIGN_GUIDELINES.md).

## Ověření

```cmd
dotnet build RadimHub.slnx --configuration Release --no-restore
dotnet run --project tests/RadimHub.Tests --configuration Release --no-build
dotnet run --project tests/RadimHub.Tests --configuration Release --no-build -- --ui
dotnet run --project tests/RadimHub.Tests --configuration Release --no-build -- --module-design --screenshots docs/screenshots
```

Skutečné výsledky finálního ověření na Windows / .NET 10:
Celá sada byla zopakována také po finalizaci verze 1.11.0 se stejnými výsledky.
UI regrese navíc ověřují aktuální verzi z assembly na kartě, v hlavičce pracovní
plochy a v dialogu O aplikaci, v obou motivech.

| Ověření | Výsledek |
| --- | --- |
| Release build celé solution | 0 chyb, 0 upozornění |
| Všechny servisní regrese | 61 úspěšných, 0 chyb |
| Všechny UI regrese | 47 úspěšných, 0 chyb |
| Cílený běh včetně snímků | 10 úspěšných, 0 chyb |
| Porovnání nezměněných motivů s výchozím commitem | 36 shodných vykreslení |

Cílené regrese jsou součástí úplných sad; zvláštní běh navíc pořizuje snímky.

Nové testy ověřují změnu pozice hubu, přidání uzlu, zakřivení a velikosti/rohů
na kopii modelu. Každá změna se musí projevit ve všech třech režimech. Dále
ověřují shodu geometrie mezi assembly, čtyři měřítka 100/125/150/200 %, alfa
hierarchii režimů, vlastní i nadřazený clipping a obnovení transformace.

UI test vyžaduje skutečně velkou a rozpoznatelnou dekorativní síť pod zónou
malé značky, ne pouze několik obarvených pixelů. Přes celé pozadí pod každým
textem kontroluje kontrast nejméně 4,5 : 1. Stávající testy dále ověřují oba
motivy, zachování instance pracovního prostředí, navigaci, minimum okna,
původní tray ikonu, bezpečné ukončení a nezměněné bajty dat.

Jednorázové porovnání kódu proti `3a10099` potvrdilo 36 pixelově shodných
vykreslení **Image Converteru a fallbacku** (24 Hero a 12 Compact). Osm jejich
schválených pixelových digestů je navíc součástí trvalé regrese. Historický
pixelový vzhled Rozcestníku se nevyžaduje, protože právě ten je záměrně změněn.

Všechna data testů jsou izolovaná v dočasných adresářích. Skutečný osobní
`links.json` se nepoužívá. Geometrie se testuje ve čtyřech měřítkách; fyzický
přesun mezi monitory s různým DPI nebyl simulován a vyžaduje ruční kontrolu.

## Skutečné screenshoty

Jde o otevřenou WinForms aplikaci zachycenou přes PrintWindow. Hero a brand
panel jsou přesné výřezy její klientské plochy. Porovnání pouze vedle sebe
skládá tyto skutečné snímky v původní velikosti, nikoli makety nebo návrhy.
Snímky zachycují schválený review build s verzí 1.10.0; finální verze 1.11.0
zachovává jeho grafickou implementaci.

| Motiv | Hero – karta | Background – brand panel | Celá pracovní plocha | Přímé porovnání |
| --- | --- | --- | --- | --- |
| Tmavý | [Snímek](screenshots/artwork-hero-dark.png) | [Snímek](screenshots/artwork-background-dark.png) | [Snímek](screenshots/artwork-workspace-dark.png) | [Hero / Background](screenshots/artwork-comparison-dark.png) |
| Světlý | [Snímek](screenshots/artwork-hero-light.png) | [Snímek](screenshots/artwork-background-light.png) | [Snímek](screenshots/artwork-workspace-light.png) | [Hero / Background](screenshots/artwork-comparison-light.png) |

![Hero a Background – tmavý motiv](screenshots/artwork-comparison-dark.png)
![Hero a Background – světlý motiv](screenshots/artwork-comparison-light.png)

Sidebar je nadále tmavý v obou motivech. Značka i pozadí proto používají
barvy pro skutečný tmavý podklad. Texty **ROZCESTNÍK** a **Vše důležité po ruce**
zůstávají dominantní; na snímku je zároveň jednoznačně vidět velká síť v pozadí.

## Zachovaný rozsah a verze

Oficiální RH, EXE a ikony hlavního okna se nemění. Původní `AppIcon`, vložené
PNG/ICO Rozcestníku a tray zůstávají. Image Converter ani fallback nedostaly
redesign a nepřibyl nový modul. Samostatný repozitář Rozcestníku je nedotčený.
Aktuální verze: Shell 0.2.0, Rozcestník 1.11.0, Core/Contracts/Image Converter
0.1.0. Modulový CHANGELOG obsahuje záznam 1.11.0; historie samostatného
Rozcestníku a ostatní komponenty zůstávají beze změny.

## Navazující modul XML Feed Explorer

Sdílený motiv dokumentu, XML tagu a lupy se vykresluje jako Hero na domovské
kartě, Background v záhlaví navigace a Compact u názvu modulu. Se světlou a
tmavou variantou se mění dostupné odstíny jantarové, panel navigace používá
neutrální ControlTokens a výsledek aktualizace používá barvy odpovídající jeho stavu.
[Náhledy obou motivů](evidence/xml-feed-explorer-phase-f1/README.md)

## Navazující modul Kalendář

Motiv stolního kalendáře se spirálou (`CalendarArtwork`) má jednu geometrii
pro Hero na domovské kartě, Background a Compact. Akcent je růžový (`#EE6AC8`,
ve světlém motivu `#A81B86`) a zvýrazňuje jen vybraný den motivu, dnešek
a fokus. Barevné značky druhů poznámek mají vlastní schválené odstíny a tvary.
[Zadání a stav](KALENDAR.md)

## Společný sidebar F1.1

`ModuleBrandHeader` zobrazuje jedinou ilustraci nad názvem modulu.
Všechny tři hlavičky používají sdílené motivy a odvození barev podle motivu Shellu.
Moduly mají společný prostor a typografii, přičemž oblast pod brandingem přijímá
navigaci, skupiny nebo formulářové komponenty podle použití.
[Šest snímků publikované aplikace](evidence/xml-feed-explorer-phase-f1-1/README.md)
