# Designový standard modulů RadimHubu

## Společné ovládací prvky

Shell a každý nový modul používá WinForms komponenty z projektu
`src/Shared/Controls/RadimHub.Controls.csproj`. Přidejte na něj `ProjectReference`
a použijte namespace `RadimHub.Controls`. K dispozici jsou `FluentButton`,
`FluentComboBox`, `FluentTextBox`, `FluentSlider`, `FluentCheckBox`,
`FluentToggle` (přepínač pro binární volby) a `FluentRadioButton`. Pro horní záložky použijte `FluentTabControl` s běžnými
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

Každý modul odvozuje velkou ilustraci, dekorativní pozadí a kompaktní značku z jednoho
vlastního tematického motivu. Vychází ze sdíleného rendereru a komponent Shellu.
Od SET-R17 (varianta B) mají motivy plné, neprůhledné plochy s gradientem těla
a nejjasnějšího prvku, výrazné kulaté kontury a pevné barvy pro motiv a téma
(`ArtworkPalette`); nekreslí se průsvitné vrstvy přes sebe.
Domovská karta i hlavička sidebaru vykreslují Hero ve vyhrazené ploše.
Compact redukuje motiv na symbol pro malé povrchy. Background je od RN-05 povinný
tlumený motiv ve volném pravém dolním rohu pracovní plochy každého modulu.

Před dokončením každého modulu musí review potvrdit shodu s tímto standardem.
Porovnej všechny tři reprezentace s existujícími moduly v Dark i Light,
zkontroluj čitelnost názvu a podtitulku, kontrast funkčních prvků, škálování
a ořez při různých DPI a šířkách. Přilož snímky podle části 9.

## 1. Dvě úrovně identity

**RadimNexus** (technicky RadimHub) používá oficiální logo a ikonu pro Shell, jeho
hlavičku, EXE, hlavní panel Windows a dialog O aplikaci. Oficiální podklady se
nepřekreslují ani nepřebarvují; jedinou výjimkou je uživatelem schválená světlá
varianta loga. Podklady a jejich odvození popisuje [seznam podkladů](../assets/branding/README.md).

Schválený budoucí modul bez implementace se na domovské obrazovce zobrazuje jako
neaktivní placeholder z katalogu `PlannedModules` v Shellu (název, popis, štítek
„Připravujeme“, neutrální fallback identita, dočasný glyf). Nemá profil ve
`ModuleIdentity` ani vlastní motiv; ty vzniknou až se skutečným modulem, viz
[RadimNexus](RADIMNEXUS.md).

**Modul** má vlastní akcent, grafický motiv a kompaktní značku. Používá je na
domovské kartě i ve své pracovní ploše. Logo RH neslouží jako univerzální
náhrada modulových značek. Systémové ikony mají vlastní rozsah. Ikona okna a tray
Pathfinderu (Rozcestníku) je od RN-05 kompas na tmavé dlaždici, odvozený nástrojem
`tools/RadimHub.BrandingAssets` ze stejného modelu jako kresba v aplikaci.

## 2. Povinný vizuální profil

| Součást | Požadavek |
| --- | --- |
| Akcent | Hlavní rozpoznávací barva a vhodná varianta pro světlý povrch |
| Velká ilustrace | Motiv domovské karty vyjadřující účel modulu |
| Sidebar | Vlastní oblast pro Hero nad názvem modulu |
| Background | Povinná tlumená kresba téhož motivu v prázdném rohu pracovní plochy (`WorkspaceBackdrop`) |
| Kompaktní značka | Zjednodušená verze téhož motivu pro malé rozměry |
| Tmavá varianta | Čitelné obrysy, výplně a akcenty na tmavém povrchu |
| Světlá varianta | Tmavší kresba s dostatečným kontrastem na světlém povrchu |
| Fallback | Neutrální pracovní motiv při neznámém ID nebo chybějícím profilu |

Profily a vlastní kresby mají jediný zdroj v `src/Shared/VisualIdentity/`.
`ModuleIdentity.For(moduleId)` obsahuje současné profily a fallback.
`ArtworkPalette` drží pevné barvy každého motivu pro tmavé a světlé téma i vysoký kontrast.
`ModuleArtworkDrawing` rozlišuje režimy Hero, Background a Compact. Shell nad tímto
zdrojem ponechává dosavadní adaptér `ModuleVisualProfile`, `ModuleIllustration`
a komponentu `ModuleCard`.

## 3. Jediná geometrie a tři režimy

**Hero** je ilustrace domovské karty a hlavičky sidebaru v rámu 52 × 40 jednotek. Za hlavním
předmětem smí mít neprůhledné zadní plochy a spojnice s tečkou, vše plnou barvou. Kreslí se
při plném krytí; snižuje ho jen volba průhlednosti karty (Watermark má základ 0,55).
Musí zůstat oddělená od textů, čísel verze a akcí karty. Nepřidává ovládací prvky ani
vlastní časovače. Hover a fokus vyjadřuje povrch a okraj karty, ne kresba.

**Background** je jemná dekorativní kresba v pracovní ploše. Je to tentýž neprůhledný Hero
vykreslený do dočasné bitmapy v pixelech zařízení a vložený s celkovou opacitou 0,16, aby
vrstvy neprosvítaly. Nenahrazuje se samostatnou druhou ikonou
ani bitmapovým pozadím. Od RN-05 ji každý modul zobrazuje jedinou sdílenou komponentou
`WorkspaceBackdrop` z `RadimHub.Controls` (viz část 6).

**Compact** zachovává základní geometrii a charakter stejné ilustrace.
Není samostatně navrženou volnou variací ani prostým zmenšením celé ilustrace.
V malé velikosti se vynechávají dekorace a drobné vnitřní čáry. Spojnice musí
být zřetelné, důležité uzly rozlišitelné a hlavní uzel dominantní.

Pathfinder (ID `Rozcestnik`) má jediný model `CompassGeometry.Default`
v `CompassArtwork.cs` v souřadnicích společných rámu Hero a čtverci Compact
(`CompactFrame`): ciferník se středem a poloměrem, zapuštěný vnitřek, jehlu (délka,
šířka, úhel; severní polovina v gradientu nejjasnějšího prvku), hub a cesty s ploškami.
Hlavní cesta (`Primary`) pokračuje z ciferníku ve směru jehly – nalezená cesta.

`CompassArtwork.Draw` promítá model do všech tří režimů. Hero přidá mapu s vrstevnicemi,
osm rysek a zadní spojnici (`HeroOnly`); Background je tentýž Hero. Compact ponechá
ciferník, jehlu, hub a hlavní cestu s koncem nejvýše na x = 35. Pod 24 px zařízení
(`ModuleArtworkDrawing.SmallMark`, společně pro všechny motivy) použije malou variantu
se silnějšími čarami bez zapuštění a hubu.
`CompassArtwork.DrawTile` kreslí Compact na tmavé dlaždici. Nástroj
`tools/RadimHub.BrandingAssets pathfinder` z něj vykresluje každý rámec ICO zvlášť.

Při budoucí úpravě měnit střed, poloměr, jehlu nebo cesty pouze v modelu a ICO
znovu vygenerovat nástrojem. Nepřekreslovat motiv ručně do další třídy ani PNG.
Regrese ověřují změnu středu, poloměru, úhlu jehly a hlavní cesty na kopii modelu,
její promítnutí do všech tří režimů a shodu každého rámce ICO s modelem.

## 4. Akcenty a současné příklady

| Modul | Motiv | Tmavý akcent / světlá kresba | Světlý akcent / tmavší kresba |
| --- | --- | --- | --- |
| Rozcestník (Pathfinder) | Kompas a nalezená cesta po plošném spoji | `#21B7AA` / `#70DDD0` | `#087F77` / `#086D65` |
| Image Converter | Fotografie, vrstvy a transformace | `#8B8CF8` / `#BEBEFF` | `#524BAE` |
| XML Feed Explorer | Dokument, XML tag a lupa | `#F59E0B` / `#FCD34D` | `#B45309` / `#92400E` |
| Kalendář | Stolní kalendář se spirálou | `#EE6AC8` / `#F9C6EA` | `#A81B86` / `#87156C` |
| Heritage (ID `Archivist`) | Pohlednice se známkou a razítkem | `#E9795D` / `#FFC2AE` | `#B0452A` / `#8F3520` |
| Scribe (ID `PdfConverter`) | Stránka, pero a obrázek | `#B57CF2` / `#E3C8FF` | `#7A35C2` / `#5B2596` |
| Nastavení (`ShellSettings`, `#Settings`) | Ozubené kolo s nábojem | `#38A6D0` / `#8FDDF5` | `#17739A` / `#125C7C` |
| Neznámý modul | Neutrální pracovní plocha | `#6EA5C3` / `#B3D1E2` | `#365E77` |

Akcent se používá účelně, nikoli na každý obrys nebo celý povrch. Barvy nesmějí
být jediným prostředkem rozlišení: modul má také název, popis a vlastní motiv.
Texty a funkční ikony si ponechávají význam i bez rozpoznání barvy.

Image Converter používá vrstvy fotografií na kartě i v brand panelu.

## 5. Tmavý a světlý motiv

Sidebar používá neutrální `ControlTokens.Panel` a pro zvýraznění
`ControlTokens.Raised` v obou motivech. Sdílená hlavička vybírá odstíny
z `ModuleIdentity` podle povrchu. Název používá `Text`, podtitul `Muted`.
Modulový akcent zvýrazňuje ilustraci, výběr a focus. Barvy úspěchu,
varování a chyby patří příslušnému stavu.

Změna motivu aktualizuje barvy a invaliduje kresbu. Nesmí vytvářet novou
pracovní plochu, resetovat hledání, skupiny nebo scroll, restartovat metadata
ani vyvolávat uložení dat. Vzhled si každý modul nadále spravuje svým
`ApplyTheme`; Shell nesmí přebarvovat jeho interní ovládací prvky.

## 6. Umístění a rozložení

Modul se sidebarem použije `ModuleSidebar` a `ModuleBrandHeader` z
`RadimHub.Controls`. Brand má samostatný řádek pro proporcionálně vykreslenou
ilustraci a oddělené řádky pro název a případný podtitul. Artwork má roli Graphic
a nepatří do pořadí Tab. Modul bez sidebaru může využít společnou hlavičku nebo
Compact podle velikosti vlastní pracovní plochy.

| Token při 96 DPI | Hodnota |
| --- | --- |
| Šířka sidebaru | 232 px |
| Vodorovné a dolní odsazení | 14 px |
| Branding | 186 px celkem, artwork 112 px, mezera pod artworkem 8 px |
| Název a podtitul | 26 a 20 px, Segoe UI 13 pt tučně a 9 pt |
| Navigační položka | 42 px, mezera 4 px, ikona 19 px, Segoe UI 10 pt |
| Odsazení uvnitř položky | 12 px po stranách, 10 px mezi ikonou a textem |

Šířku sloupce a rozteče bere modul z `ModuleLayoutTokens`. `ModuleSidebarStack`
se přizpůsobí šířce svého výřezu a při nedostatku výšky použije svislý posuv.
`ModuleNavigationItem` přebírá klávesové chování `FluentButton`. Výchozí stav
používá neutrální podklad, hover zvýšený podklad s akcentním rámem a výběr
svislou značku a přístupný popis. Focus má samostatný obrys. Zakázaná položka
používá tlumený text a ikonu. Delší názvy se zalomí do dvou řádků. Nad tento
rozsah se použije výpustka a celý text poskytne přístupný název. Skupiny
Rozcestníku zpřístupňují celé názvy i v tooltipu.

**Samostatně posuvné sidebary (RH-080, implementováno v SET-F 15. 12. 2026).** Levé navigační a pravé informační či nastavovací panely se
posouvají svisle nezávisle na hlavní ploše i na ostatních panelech. Kolečko myši
posouvá panel, nad kterým je ukazatel. Při nedostatku místa se zobrazí posuvník.
Záhlaví panelu a jeho ovládací prvky zůstávají pevné a dostupné. Pozice posunu se
zachová při přepínání záložek. Platí pro relevantní rozvržení Domů, InfoCenter,
Nastavení a moduly. Přednost má společné řešení ve sdílených ovládacích prvcích
před úpravami jednotlivých modulů: posuvný panel se napojí přes `PanelScroll.Attach`
(Controls); `ModuleSidebar` to dělá sám, motiv posuvníku nastaví `PanelScroll.ApplyTheme`.

Obsah sidebaru určuje modul. Rozcestník kombinuje skupiny, jejich správu a
Nastavení. Image Converter používá místo navigace nastavení výstupu a akci
Rozšířená nastavení. XML Feed Explorer vkládá sedm přepínatelných sekcí.

### Nastavovací formuláře (SET-01)

Schválený designový požadavek z 14. 12. 2026. V Nastavení Shellu realizován v SET-A
([etapa](SETTINGS_MODERNIZATION.md)); nastavovací panely modulů se převádějí jen v rámci
schválené práce na daném modulu, nikoli plošně.
Platí pro celé Nastavení i nastavovací panely jednotlivých modulů.

- Související volby seskupovat do tematických sekcí.
- Popisek umístit vlevo, ovládací prvek vpravo; prvky jednotně zarovnat.
- Šířka ovládacího prvku odpovídá jeho účelu a obsahu, nikoli celé dostupné
  šířce okna. Běžné rozbalovací seznamy orientačně 250–350 px při 96 DPI.
- Binární volby Ano/Ne řešit přepínači, průhlednost artworku posuvníkem
  s čitelnou procentuální hodnotou.
- Používat přiměřenou maximální šířku formuláře a adaptivní rozložení;
  v širokém okně lze využít dva sloupce tematických sekcí.
- Zachovat čitelnost, dostupnost a funkčnost při změně velikosti okna a DPI.
  Samostatné posouvání panelů řeší RH-080.

**Nápověda a texty (SET-01).** Na ploše je co nejméně trvalého textu.

- Krátké dovysvětlení volby patří do tooltipu popisku i prvku. Tooltip nesmí nést
  jedinou informaci potřebnou k bezpečnému rozhodnutí.
- Informace důležité pro rozhodnutí (bezpečnost dat, nešifrovaný obsah, stejný disk,
  nahrazení dat, skutečné ukončení aplikace) jsou ve viditelném infoboxu. Upozornění
  má jantarovou značku, informace akcentní.
- Technické detaily (formát, identifikátory, časy manifestu, pravidla enginu) jsou
  ve sbalených Podrobnostech, které se ovládají i klávesnicí.
- Tlumený text (Hint) jen pro krátké stavové nebo kontextové věty.

**Stavební prvky Shellu.** `SettingsPage.Section` (karta s ikonou a nadpisem),
`Row` (popisek vlevo, prvek u pravého okraje, rozbalovací seznamy a pole 300
logických px), `Hint`, `Info`, `BeginDetails`/`EndDetails`. Maximální šířka
formuláře je 880 logických px, šířka navigace 236 px (v úzkém okně 196 px).
Binární volby používají sdílený `FluentToggle` z Controls (jde o `CheckBox`,
zachovává `Checked`, `Click`, klávesnici i přístupnost).
Dva sloupce sekcí zatím nejsou použity, jeden sloupec s omezenou šířkou je čitelnější.

Evidence: [SET-01 v roadmapě](ROADMAP.md#praktické-testování--nastavení-a-domů-14-12-2026).

### Motiv pracovní plochy (`WorkspaceBackdrop`)

Každý modul zobrazuje Background svého motivu jednou sdílenou komponentou
`WorkspaceBackdrop(surface, moduleId, occupied?, paintSurface, horizontalScrollRepaints)`.
Komponenta řídí umístění i vykreslení; modul jí určí plochu a případně obsazená místa.

- Kresba je ukotvená vpravo dole a o 10 % přesahuje okraj plochy, který ji ořízne.
  Šířka je 42 % plochy, nejvýše 560 px a nejméně 200 px při 96 DPI.
- Kreslí se jen do volného místa. Viditelná část se nesmí dotknout žádné obsazené
  oblasti zvětšené o 12 px. Jinak se kresba postupně zmenšuje a pod minimem skryje.
  Obsazené jsou všechny viditelné potomky plochy, pokud modul nedodá vlastní oblasti
  (texty, řádky). Kresba tedy nikdy neleží pod textem.
- Vypíná se v úzké ploše (pod 560 × 300 px při 96 DPI), v ploše s posuvníkem
  a v režimu vysokého kontrastu. Svislý posuv se nepovoluje nikdy, vodorovný jen
  u plochy, která se po něm celá překreslí (`horizontalScrollRepaints`).
- Vykreslená bitmapa je v mezipaměti podle velikosti v pixelech zařízení (tedy i DPI)
  a motivu. Při kreslení se pouze kopíruje.
- Potomci plochy, kteří kreslí vlastní pozadí, volají `Paint(graphics, this)` hned po
  vymazání pozadí, aby kresba pokračovala přes ně. Nativní seznam ji kreslí ve svém
  dokreslení pod řádky.

| Modul | Plocha | Obsazené |
| --- | --- | --- |
| Pathfinder | panel karet | karty a řádky |
| Prism | seznam obrázků (prázdné místo pod řádky) | záhlaví a řádky |
| Synapse | sekce bez roztaženého obsahu (Přehled) | obsah sekce |
| Calendar | seznam dnů; řádky dnů kreslí svůj výřez | záhlaví dnů, poznámky, editor, nápověda přidání |
| Heritage | prázdný stav bez katalogu, detail a diagnostika | text a tlačítka |

Nový modul použije tutéž komponentu na hlavní ploše a skutečným screenshotem doloží
umístění v obou motivech, v malém okně i při plném obsahu.

### Rozdělení panelů (`RatioSplitContainer`)

Dva panely vedle sebe s pamatovaným poměrem zajišťuje sdílená komponenta
`RatioSplitContainer` z `RadimHub.Controls` (RH-077 CAL-S2, zatím jen Calendar;
Prism a Synapse používají dosavadní děliče a nemigrují se).

- `Ratio` je uživatelská preference (0–1, omezená `MinimumRatio`–`MaximumRatio`).
  Mění ji jen přetažení, klávesnice nebo dvojklik a každou takovou změnu ohlásí
  `RatioCommitted`. Modul ukládá preferenci jen v této události.
- `FirstMinimum`, `SecondMinimum` a `SplitterSize` jsou v logických pixelech a převádějí se
  podle DPI. Omezení minimy při zmenšení okna mění jen skutečnou šířku (`EffectiveRatio`),
  nikdy preferenci. Když se minima nevejdou (`Fits` je false), plocha se rozdělí v poměru
  minim; modul má přepnout na jeden panel přes `Panels` (`First`, `Second`).
- Klávesnice na děliči: šipky po 1 %, se Shiftem po 10 %, Home a End krajní polohy,
  Esc během tažení vrátí původní poměr. Dvojklik obnoví `DefaultRatio`.
- Vzhled: v klidu linka v barvě okraje, pod myší v akcentu, při fokusu a tažení širší pruh
  s úchytem, tedy tvarem, ne jen barvou. Ve vysokém kontrastu systémové barvy.
  Barvy dodá modul přes `ApplyTheme(tokens, accent)`.
- Přístupnost: dělič je samostatně fokusovatelný prvek s rolí Grip, názvem
  `SplitterName`, popisem ovládání a hodnotou „35 %“.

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

Renderer a identity jsou sdílené zdrojově přes `Compile Include` / `Link`.
Instanci sidebaru a brandingu poskytuje existující knihovna `RadimHub.Controls`.
Existuje jediná udržovaná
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
4. Do sloupce o šířce `ModuleLayoutTokens.SidebarWidth` vložit
   `ModuleSidebar` s `ModuleBrandHeader` a vlastním obsahem. Navigační
   položky realizovat přes `ModuleNavigationItem`. Modul bez sidebaru
   použije vhodnou variantu identity přímo ve své pracovní ploše.
5. Ověřit oba motivy, malou velikost, DPI, kontrast, klávesnici, navigaci,
   zachování stavu i bezpečné ukončení. Používat izolovaná dočasná data.
6. Přiložit skutečné screenshoty sidebaru a pracovní plochy pro přímé srovnání.
   Vlastní verzování modulu řešit při code review, nezvyšovat automaticky Shell.

Možnými budoucími motivy jsou struktury a datové toky pro XML, datové vztahy
pro analytiku nebo operace se soubory. Jde pouze o návrhové příklady; nevytvářejí
se kvůli nim profily ani produkční moduly před jejich skutečným zadáním.

## 10. Ověřený příklad Rozcestníku

Konkrétní implementaci, výsledky testů a screenshoty této etapy popisuje
[sjednocení identity Rozcestníku](MODULE_VISUAL_IDENTITY.md).

## Navazující plán společných grafických podkladů

[RadimNexus Design Kit](RADIMNEXUS_DESIGN_KIT.md) rozpracovává společný kanonický zdroj SVG ikon a vizuálních tokenů pro Mastermind a Memoir, další moduly při jejich schválených etapách. Jde o budoucí plán, nikoli plošnou povinnost upravit stávající moduly nebo jejich artwork. Do schválení konkrétního rozšíření platí dosavadní standardy a existující Contracts/Controls/VisualIdentity.
