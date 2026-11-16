# Designový standard modulů RadimHubu

Tento dokument je závazný standard pro současné i budoucí moduly. Cílem je jeden
designový jazyk a rozpoznatelné vlastní identity; nikoli identické obrazovky.

## 1. Dvě úrovně identity

**RadimHub** používá oficiální značku RH pro Shell, jeho hlavičku, EXE, hlavní
panel Windows a dialog O aplikaci. Oficiální podklady se nepřekreslují ani
nepřebarvují. Jejich použití popisuje [branding aplikace](RADIMHUB_BRANDING.md).

**Modul** má vlastní akcent, grafický motiv a kompaktní značku. Používá je na
domovské kartě i ve své pracovní ploše. Logo RH neslouží jako univerzální
náhrada modulových značek. Systémové ikony mají vlastní rozsah: například
původní tray ikona Rozcestníku se touto změnou sidebaru nenahrazuje.

## 2. Povinný vizuální profil

| Součást | Požadavek |
| --- | --- |
| Akcent | Hlavní rozpoznávací barva a vhodná varianta pro světlý povrch |
| Velká ilustrace | Motiv domovské karty vyjadřující účel modulu |
| Kompaktní značka | Zjednodušená verze téhož motivu pro pracovní prostředí |
| Tmavá varianta | Čitelné obrysy, výplně a akcenty na tmavém povrchu |
| Světlá varianta | Tmavší kresba s dostatečným kontrastem na světlém povrchu |
| Fallback | Neutrální pracovní motiv při neznámém ID nebo chybějícím profilu |

Profily a vlastní kresby mají jediný zdroj v `src/Shared/VisualIdentity/`.
`ModuleIdentity.For(moduleId)` obsahuje současné profily a fallback.
`ModuleArtworkDrawing` obsahuje velkou i kompaktní kresbu. Shell nad tímto
zdrojem ponechává dosavadní adaptér `ModuleVisualProfile`, `ModuleIllustration`
a komponentu `ModuleCard`.

## 3. Velká ilustrace a kompaktní značka

Velká ilustrace může obsahovat prostorovou kompozici, další spojnice, jemné
dekorace, průsvitné vrstvy nebo detaily uzlů. Musí zůstat oddělená od textů,
čísel verze a akcí karty. Nepřidává ovládací prvky ani vlastní časovače.

Kompaktní značka zachovává základní geometrii a charakter stejné ilustrace.
Není samostatně navrženou volnou variací ani prostým zmenšením celé ilustrace.
V malé velikosti se vynechávají dekorace a drobné vnitřní čáry. Spojnice musí
být zřetelné, důležité uzly rozlišitelné a hlavní uzel dominantní.

Rozcestník používá stejné polohy centrálního a čtyř okolních uzlů jako velká
ilustrace, vyvážené do čtverce. Kompaktní kresbu sdílí malý znak na jeho kartě
i sidebar. Velká ilustrace si ponechává původní kompozici a dekorace.

## 4. Akcenty a současné příklady

| Modul | Motiv | Tmavý akcent / světlá kresba | Světlý akcent / tmavší kresba |
| --- | --- | --- | --- |
| Rozcestník | Síť propojených pracovních uzlů | `#21B7AA` / `#70DDD0` | `#087F77` / `#08746C` |
| Image Converter | Fotografie, vrstvy a transformace | `#8B8CF8` / `#BEBEFF` | `#524BAE` |
| Neznámý modul | Neutrální pracovní plocha | `#6EA5C3` / `#B3D1E2` | `#365E77` |

Akcent se používá účelně, nikoli na každý obrys nebo celý povrch. Barvy nesmějí
být jediným prostředkem rozlišení: modul má také název, popis a vlastní motiv.
Texty a funkční ikony si ponechávají význam i bez rozpoznání barvy.

Image Converter zůstává zástupným modulem. Profil má připravenou kompaktní
variantu vrstvených obrazů, ale tato etapa nepřidává jeho pracovní UI ani
konverzní funkce. Až vznikne skutečná pracovní plocha, použije tuto identitu.

## 5. Tmavý a světlý motiv

Volba barev se řídí skutečným podkladem, nikoli pouze globálním přepínačem.
Rozcestník si ponechává tmavý sidebar `#172A3B` v obou motivech. Jeho značka
proto v obou případech používá světlé tyrkysové obrysy a tyrkysovou výplň.
Na světlém povrchu se používá tmavší varianta profilu. Pozadí pracovní plochy
zůstává `#101D2B` / `#F4F7FA` podle motivu.

Změna motivu aktualizuje barvy a invaliduje kresbu. Nesmí vytvářet novou
pracovní plochu, resetovat hledání, skupiny nebo scroll, restartovat metadata
ani vyvolávat uložení dat. Vzhled si každý modul nadále spravuje svým
`ApplyTheme`; Shell nesmí přebarvovat jeho interní ovládací prvky.

## 6. Umístění a rozložení

Modul se sidebarem umístí kompaktní značku do jeho hlavičky nebo úvodní části.
Modul bez sidebaru ji může umístit do přirozené hlavičky pracovní plochy.
Nevytváří se globální sidebar RadimHubu ani povinný jednotný layout modulů.

U Rozcestníku zůstává stávající šířka sloupce sidebaru 236 logických px,
rozložení skupin i texty **ROZCESTNÍK** a **Vše důležité po ruce**. Symbol
zabírá 36 logických px uvnitř původního prostoru 42 × 42 px. Značka není novou
navigační akcí a nevstupuje do pořadí klávesy Tab.

## 7. Kontrast, DPI, malé velikosti a přístupnost

- Používat vektorovou kresbu, jednotnou tloušťku čar a zaoblená zakončení.
- Kompaktní značky škálovat rovnoměrně, bez ořezu, s bezpečným okrajem.
- Prohlédnout výsledky při 100 %, 125 %, 150 % a 200 % DPI. Testovat alespoň
  32–40 logických px; při zmenšování zachovat rozpoznatelné hlavní prvky.
- Cílit na kontrast důležitých grafických částí nejméně 3 : 1; významové texty
  a malé důležité obrysy mají cílový kontrast nejméně 4,5 : 1.
- Ověřit minimální velikost hlavního okna, změny rozměrů, dlouhé názvy a to,
  že značka nezasahuje do navigace ani textu.
- Statické značce dát přístupný název a roli Graphic; nezavádět falešný focus
  nebo akci. Klikací karta zůstává pojmenovaným tlačítkem ovladatelným klávesnicí.
- Automatické vykreslení při čtyřech měřítkách doplnit ručním přesunem mezi
  fyzickými monitory s různým DPI, pokud jsou dostupné. Tyto kontroly nezaměňovat.

## 8. Architektonické hranice

Modul nikdy neodkazuje na projekt Shell. `IModule`, `ModuleInfo` a verze API
se kvůli grafice nemění. Vizuální profil neobsahuje provozní ani datovou logiku.
Kvůli značce nevzniká nová systémová služba, runtime registr nebo designový
framework a nepřidávají se externí balíčky.

Současný kompromis je sdílený zdrojový kód přes `Compile Include` / `Link`.
Stejné interní typy se přeloží do obou spotřebitelů. Existuje jediná udržovaná
definice barev a geometrie; nevzniká nová runtime knihovna ani závislost modulu
na Shellu. Typy z těchto dvou assembly se mezi nimi nepředávají. Duplikace
malého množství IL je přijatelná pro nynější rozsah. Samostatný projekt pro
grafiku má smysl až při skutečné potřebě, po samostatném schválení architektury.

## 9. Přidání nového modulu

1. Určit účel, stabilní ID, vlastní akcent a snadno rozpoznatelný motiv.
2. Rozšířit jediný sdílený profil a kresbu obou úrovní. Je-li potřeba nový motiv,
   doplnit i jeho mapování v prezentačním adaptéru Shellu. Nevytvářet další registr.
3. Zachovat neutrální fallback pro neznámé ID. Nevkládat designové příklady
   do seznamu skutečných modulů aplikace.
4. V projektu modulu připojit sdílené zdroje a použít kompaktní kresbu v místě,
   které odpovídá jeho vlastnímu rozložení a motivu.
5. Ověřit oba motivy, malou velikost, DPI, kontrast, klávesnici, navigaci,
   zachování stavu i bezpečné ukončení. Používat izolovaná dočasná data.
6. Přiložit skutečné screenshoty karty a pracovní plochy pro přímé srovnání.
   Vlastní verzování modulu řešit při code review, nezvyšovat automaticky Shell.

Možnými budoucími motivy jsou struktury a datové toky pro XML, datové vztahy
pro analytiku nebo operace se soubory. Jde pouze o návrhové příklady; nevytvářejí
se kvůli nim profily ani produkční moduly před jejich skutečným zadáním.

## 10. Ověřený příklad Rozcestníku

Konkrétní implementaci, výsledky testů a screenshoty této etapy popisuje
[sjednocení identity Rozcestníku](MODULE_VISUAL_IDENTITY.md).
