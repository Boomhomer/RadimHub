# Designový standard modulů RadimHubu

## Společné ovládací prvky

Shell a každý nový modul používá WinForms komponenty z projektu
`src/Shared/Controls/RadimHub.Controls.csproj`. Přidejte na něj `ProjectReference`
a použijte namespace `RadimHub.Controls`. K dispozici jsou `FluentButton`,
`FluentComboBox`, `FluentTextBox`, `FluentSlider`, `FluentCheckBox` a
`FluentRadioButton`. Pro horní záložky použijte `FluentTabControl` s běžnými
`TabPage`, přístupným názvem a akcentem modulu. Pruh záložek, zvýraznění
výběru a indikátor zaměření vykresluje sdílená komponenta.
Hodnoty, výběr, klávesové události, pořadí Tab a
výchozí akce dialogů se nastavují přes obvyklé vlastnosti WinForms.

Pro neutrální barvy použijte `ControlTokens.For(dark)`. `Canvas` patří pozadí
pracovní plochy, `Panel` běžnému povrchu a `Raised` zvýšenému povrchu.
Pro popisky a zástupný text slouží `Text` a `Muted`. Základní výška pole
je 36 logických pixelů, vodorovné odsazení textového pole 12 a poloměr
rohů rámečku 6. Sdílené prvky přepočítávají tyto rozměry podle DPI.
Neplatnou hodnotu označte přes `FluentTextBox.InvalidInput` a ponechte
uživateli dostupný text s vysvětlením chyby.

Při aplikaci motivu nastavte podklad a text podle palety plochy a
`IAccentControl.Accent` podle identity modulu. Primární akci zvýrazněte
akcentním povrchem a kontrastním textem. Pro tlačítko s vlastní ikonou lze
odvodit typ z `FluentButton` a použít `PaintSurface` před vykreslením obsahu.
Výjimku z použití společného prvku zdůvodněte v kódu nebo dokumentaci
konkrétní technickou potřebou (například galerie barev nebo navigační karta).

Tento dokument je závazný standard pro současné i budoucí moduly. Cílem je jeden
designový jazyk a rozpoznatelné vlastní identity; nikoli identické obrazovky.

**Jeden modul = jedna společná grafická identita = tři způsoby vykreslení:**
Hero, Background a Compact. Referencí vizuální výraznosti je Image Converter.

## Modulový artwork – jednotný vizuální jazyk

Každý modul povinně odvozuje hero, sidebar (Background) a compact z jednoho
vlastního tematického motivu. Vychází ze sdíleného rendereru a komponent Shellu.
Lehký styl Fluent / Microsoft 365 využívá vzdušnou geometrii, jemné konzistentní
linky, průsvitné vrstvy a střídmý akcent sladěný s aktuálním tématem Shellu.
Hero má největší prostor pro detail. V sidebaru míříme přibližně na 20–35 %
optické výraznosti hero; hodnotí se celková kompozice, velikost a kontrast.
Compact redukuje motiv na okamžitě rozpoznatelný symbol.

Před dokončením každého modulu musí review potvrdit shodu s tímto standardem.
Porovnej všechny tři reprezentace s existujícími moduly v Dark i Light,
zkontroluj čitelnost názvu a podtitulku, kontrast funkčních prvků, škálování
a ořez při různých DPI a šířkách. Přilož snímky podle části 9.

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
| Background | Subtilní kresba téhož motivu v brand panelu |
| Kompaktní značka | Zjednodušená verze téhož motivu pro malé rozměry |
| Tmavá varianta | Čitelné obrysy, výplně a akcenty na tmavém povrchu |
| Světlá varianta | Tmavší kresba s dostatečným kontrastem na světlém povrchu |
| Fallback | Neutrální pracovní motiv při neznámém ID nebo chybějícím profilu |

Profily a vlastní kresby mají jediný zdroj v `src/Shared/VisualIdentity/`.
`ModuleIdentity.For(moduleId)` obsahuje současné profily a fallback.
`ModuleArtworkDrawing` rozlišuje režimy Hero, Background a Compact. Shell nad tímto
zdrojem ponechává dosavadní adaptér `ModuleVisualProfile`, `ModuleIllustration`
a komponentu `ModuleCard`.

## 3. Jediná geometrie a tři režimy

**Hero** je velká ilustrace domovské karty. Může obsahovat prostorovou kompozici, další spojnice, jemné
dekorace, průsvitné vrstvy nebo detaily uzlů. Musí zůstat oddělená od textů,
čísel verze a akcí karty. Nepřidává ovládací prvky ani vlastní časovače.

**Background** je jemná dekorativní kresba za obsahem brand panelu nebo vhodné
části pracovní plochy. Používá stejnou síť, jinou velikost a nižší opacitu.
Může použít vyplnění plochy s částečným ořezem; vždy musí respektovat clip
panelu. Texty chrání umístění kresby a prolnutí do podkladu. Nenahrazuje se
samostatnou druhou ikonou ani bitmapovým pozadím.

**Compact** zachovává základní geometrii a charakter stejné ilustrace.
Není samostatně navrženou volnou variací ani prostým zmenšením celé ilustrace.
V malé velikosti se vynechávají dekorace a drobné vnitřní čáry. Spojnice musí
být zřetelné, důležité uzly rozlišitelné a hlavní uzel dominantní.

Rozcestník má jediný model `ConnectionGeometry.Default` v `ConnectionArtwork.cs`:
plátno 224 × 144 jednotek, dominantní středový hub, čtyři symetrické okolní uzly,
primární spojení a dvě účelné sekundární vazby. Model obsahuje polohy, velikosti,
poloměry rohů, topologii i parametr zakřivení. Neobsahuje náhodné křížky, oběžné
oblouky ani miniatury dalších ikon.

`ConnectionArtwork.Draw` promítá tento model do všech tří režimů. Hero zachovává
poměr stran a přidává detail středu i sekundární vazby. Background vměstná
zeslabenou síť do pravé části panelu. Compact promítne stejné uzly
do čtverce 40 jednotek, zachová primární vazby a vynechá dekorativní detaily.
Velikosti a rohy uzlů se stále odvozují z modelu; neexistují další souřadnice
nebo samostatné sady geometrie pro kartu, sidebar a malou značku.

Při budoucí úpravě změnit uzly, jejich rozměry/rohy nebo zakřivení pouze
v modelu; při přidání uzlu definovat jeho vazby v témže modelu. Vykreslení
všech režimů změnu automaticky převezme. Nepřekreslovat motiv ručně do další
třídy ani PNG. Regrese ověřují i změnu pozice, počtu uzlů, tvaru a spojnic
na kopii modelu a její promítnutí do všech tří režimů.

## 4. Akcenty a současné příklady

| Modul | Motiv | Tmavý akcent / světlá kresba | Světlý akcent / tmavší kresba |
| --- | --- | --- | --- |
| Rozcestník | Síť propojených pracovních uzlů | `#21B7AA` / `#70DDD0` | `#087F77` / `#08746C` |
| Image Converter | Fotografie, vrstvy a transformace | `#8B8CF8` / `#BEBEFF` | `#524BAE` |
| XML Feed Explorer | Dokument, XML tag a lupa | `#F59E0B` / `#FCD34D` | `#B45309` / `#92400E` |
| Neznámý modul | Neutrální pracovní plocha | `#6EA5C3` / `#B3D1E2` | `#365E77` |

Akcent se používá účelně, nikoli na každý obrys nebo celý povrch. Barvy nesmějí
být jediným prostředkem rozlišení: modul má také název, popis a vlastní motiv.
Texty a funkční ikony si ponechávají význam i bez rozpoznání barvy.

Image Converter používá vrstvy fotografií na kartě i v brand panelu.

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

U Rozcestníku zůstávají stávající šířka sloupce sidebaru 236 logických px
a texty **ROZCESTNÍK** a **Vše důležité po ruce**. V brand řádku se síť
kreslí napravo na barvu sidebaru v `ModuleBrandPanel.OnPaintBackground`.
Malý symbol je nadále samostatný doplněk; jeho
topologie se odvozuje z téhož aktualizovaného modelu.
Symbol zabírá 36 logických px uvnitř původního prostoru 42 × 42 px. Značka není novou
navigační akcí a nevstupuje do pořadí klávesy Tab.

## 7. Kontrast, DPI, malé velikosti a přístupnost

- Používat vektorovou kresbu, jednotnou tloušťku čar a zaoblená zakončení.
- Kompaktní značky škálovat rovnoměrně, bez ořezu, s bezpečným okrajem.
- Prohlédnout výsledky při 100 %, 125 %, 150 % a 200 % DPI. Testovat alespoň
  32–40 logických px; při zmenšování zachovat rozpoznatelné hlavní prvky.
- Cílit na kontrast důležitých grafických částí nejméně 3 : 1; významové texty
  a malé důležité obrysy mají cílový kontrast nejméně 4,5 : 1.
- Background je dekorativní a záměrně méně kontrastní. Přesto musí být v pozadí
  rozpoznatelný. Text má mít přes skutečně vykreslený
  podklad nejméně 4,5 : 1. Pokud dekorace mizí nebo ruší text, upravit kompozici
  a intenzitu a znovu pořídit skutečný screenshot.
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
2. Rozšířit jediný sdílený profil a geometrický model pro tři režimy. Je-li potřeba nový motiv,
   doplnit i jeho mapování v prezentačním adaptéru Shellu. Nevytvářet další registr.
3. Zachovat neutrální fallback pro neznámé ID. Nevkládat designové příklady
   do seznamu skutečných modulů aplikace.
4. V projektu modulu připojit sdílené zdroje, použít kompaktní značku a
   subtilní Background. Se sidebarem patří do jeho brand oblasti;
   bez sidebaru může být v hlavičce pracovní plochy. Nenutit modulům sidebar.
5. Ověřit oba motivy, malou velikost, DPI, kontrast, klávesnici, navigaci,
   zachování stavu i bezpečné ukončení. Používat izolovaná dočasná data.
6. Přiložit skutečné screenshoty karty, background oblasti a pracovní plochy pro přímé srovnání.
   Vlastní verzování modulu řešit při code review, nezvyšovat automaticky Shell.

Možnými budoucími motivy jsou struktury a datové toky pro XML, datové vztahy
pro analytiku nebo operace se soubory. Jde pouze o návrhové příklady; nevytvářejí
se kvůli nim profily ani produkční moduly před jejich skutečným zadáním.

## 10. Ověřený příklad Rozcestníku

Konkrétní implementaci, výsledky testů a screenshoty této etapy popisuje
[sjednocení identity Rozcestníku](MODULE_VISUAL_IDENTITY.md).
