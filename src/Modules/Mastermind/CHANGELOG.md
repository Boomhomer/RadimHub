# Mastermind

## 0.10.1 – 2027-01-02

Opravy chyb z kontroly verzí 0.9.3 a 0.10.0. Formát map se nemění.

- **Osnova:** přejmenování nabídne jen text tématu. Dříve se do textu uložily i značky, například „Úkol [P1] [Nové]“. Potvrzení beze změny už nespojí víceřádkový text do jednoho řádku. Text delší než 259 znaků se v Osnově neotevře k úpravě, protože by přišel o konec, a stavový řádek odkáže na mapu.
- **Osnova po přejmenování:** nezůstane otevřená další úprava. Dříve se po Enteru nebo kliknutí jinam samo otevřelo další políčko a další psaní přepsalo jiné téma. Dvojklik už zároveň nesbalí větev.
- **Vytvořit novou mapu z větve:** funguje i v Síti a Volném rozložení. Nevadí ani partner zařazený mimo vyčleněnou větev.
- **Rodokmen:** partnera jde zkopírovat nebo vyjmout samotného a dvojice zůstane dvojicí po vložení do stejné i jiné mapy a po duplikaci.
- **Zobrazená jedna větev:** nové téma se vždy založí uvnitř větve, takže je vidět. Platí to pro Enter, volné a hlavní téma, tažení spojnice do prázdna, vložení ze schránky i Osnovu. Šipky a Home už nevybírají skrytý kořen mapy.
- **Tažení ve zobrazené větvi:** během tažení se kreslí jen zobrazená větev, na plátně i v minimapě.

## 0.10.0 – 2027-01-01

Spojené vydání etap **Práce s velkou mapou (0.9.3)** a **Rodokmen, Vennův diagram, Soustředné kruhy a Koláčový graf (0.10.0)**:

- **Rodokmen (`FamilyTree`):** generační řádky shora dolů, partneři vedle sebe spojení vodorovnou spojnicí páru se společnými dětmi pod jejím středem, portrétní fotka na kartě osoby, volitelná data narození a úmrtí (`*` / `†`), akce *Přidat partnera* / *Odpojit partnera* v kontextové sekci inspektoru i kontextovém menu.
- **Vennův diagram (`Venn`):** 2–4 průsvitné barevné překrývající se kruhy, položky v nepřekrytých oblastech a sdílené/průnikové položky v těžišti překryvu (přes vztah na 2+ kruhy nebo označení *Průnik* / *Společné*).
- **Soustředné kruhy (`Concentric`):** kořen jako jádro ve středu, soustředná barevná mezikruží směrem ven (přerovnatelná přes `Alt+šipky`) s podtématy rozloženými uvnitř svého prstence bez překryvů.
- **Koláčový graf (`PieChart`):** barevné výseče podle kladné hodnoty v inspektoru, automatické procentní podíly se součtem přesně `100 %`, vodicí čáry k editovatelným popisům i přímý výběr kliknutím na výseč.
- **Galerie struktur, šablony a minimapa:** 17 voleb ve 4 skupinách galerie struktur s vektorovými miniaturami, 4 nové vestavěné šablony (*Rodokmen*, *Vennův diagram*, *Soustředné kruhy*, *Koláčový graf* — celkem **24**), vykreslování nových diagramů v minimapě a 4×4 mřížka galerie motivů zobrazující všech 16 motivů najednou.
- **Práce s velkou mapou (0.9.3):** živý režim **Osnova** (`Ctrl+Shift+O`, úpravy textu, vkládání podtémat/sourozenců, `Alt+šipky`, mazání i Undo/Redo sdílené s plátnem), **Focus na větev** (`Ctrl+Shift+B`) s horním pásem návratu, **Filtr témat** (`Ctrl+Shift+L` — stav, priorita, štítek, ikona, splněno/nesplněno s režimem *Ztlumit* / *Jen shody*), **přímý proklik na odkaz** (badge na tématu) se zásobníkem **← Zpět** (`Alt+Backspace` / `BrowserBack`) a **Vyčlenit větev do nové mapy…** z kontextového menu.
- **Formát `.mmind` v9 a výměnný JSON v3:** starší mapy `.mmind` v1–v8 a JSON v1–v2 se čtou beze změny; starší verze schématu obsahující nová pole či struktury jsou bezpečně odmítnuty. Ostatní komponenty, Shell (`1.4.0`) ani Backup V2 se nemění.

## 0.9.2 – 2027-01-01

Etapa **Vlastní SVG ikony, SVG ilustrace a vektorové značky**:

- **Bezpečný statický SVG parser a vektorový renderer:** vlastní implementace bez cizích knihoven nad `System.Xml.Linq` (`DtdProcessing.Prohibit`, `XmlResolver = null`) a `SkiaSharp`. Podporuje `svg`, `g`, `path`, `rect`, `circle`, `ellipse`, `line`, `polyline`, `polygon`, transformace (`translate`, `scale`, `rotate`, `matrix`), `currentColor`, barvy a bezpečnou prezentační podmnožinu inline `style`. Přísně odmítá DTD, `<script>`, `on*` atributy, `foreignObject`, `<image>`, `<use>`, `<animate*>`, `<style>`, externí reference (`url()`, `http(s):`, `file:`, `data:`), hloubku > 16, > 512 prvků i nadlimitní velikost bez změny mapy či knihovny.
- **Vlastní SVG ikony:** galerie ikon přijímá `*.png;*.svg`; SVG ikony se ukládají do `library.mmpack` (`icons/<sha>.svg`) i `.mmind` se stejnou SHA-256 deduplikací, limitem 128 ikon, oblíbenými, schránkou, šablonami i Backup V2.
- **Statické SVG ilustrace na uzlech:** vložení obrázku přijímá i `.svg` (do 512 KiB); při přiblížení na plátně, v PDF i v SVG exportu se kreslí skutečně vektorově (bez vkládání rastrového `<image>`).
- **Vektorové značky na tématech:** znaky `Symbol` (hvězda, vlajka, žárovka, srdce, otazník, varování) a odznaky (hotovo/úkol, poznámka, externí i interní odkaz, přílohy, vlastní pole, priorita) se kreslí čistě vektorově přes `SKPath` a katalog ikon místo znaků `Segoe UI Symbol`. Data starých map se nemění.
- **Formát `.mmind` v8:** starší verze v1–v7 se čtou beze změny; v1–v7 archiv obsahující SVG data je bezpečně odmítnut. Ostatní komponenty a Backup V2 se nemění.

## 0.9.1 – 2027-01-01

Etapa **Motivy, palety, editor motivu a šablony**:

- **Osm nových továrních motivů (celkem 16):** Executive, Vintage (`Georgia`), Midnight (tmavé plátno), Pastel (kapsle se spárovanou paletou), Monochrome (ostré obdélníky a lomené spojnice), Bauhaus (ostré obdélníky, silné lomené spojnice a primární barvy), Botanical (`Georgia` a kapsle) a Nordic Pro. Původních 8 motivů zůstává beze změny; výběr motivu z galerie je jedna operace Zpět a zachová lokální výjimky (`LocalStyle`).
- **Osm nových palet větví (celkem 14):** Kancelář, Teplá země, Hluboký oceán, Pastelové spektrum, Odstíny šedi, Primární, Botanická a Arktická bez kolizí názvů se stávajícími paletami.
- **Editor motivů s živým náhledem:** dostupný z galerie motivů i inspektoru plátna. Živý SkiaSharp náhled s přepínačem *Ukázková mapa / Aktuální list*, oddělená úprava plátna, kořene, hlavních témat a podtémat, vytváření, kopírování, přejmenování a mazání vlastních motivů (ochrana továrních názvů, limit 64) a přenos přes `.mmstyle.json` v1 bez ovlivnění dříve uložených map.
- **Čtyři nové tovární šablony (celkem 20):** PESTLE, Projektový plán, Produktová roadmapa a Porovnání variant. Filtr kategorií v galerii šablon doplněn o kategorie Postup a Souvislosti.
- Formát `.mmind` v7, balíček stylů `.mmstyle.json` v1, zálohy Backup V2 ani ostatní komponenty se nemění.

## 0.9.0 – 2026-12-31

Etapa **Nové druhy diagramů**:

- **Šest nových diagramů:** Vývojový diagram (shora dolů), Procesní řada (zleva doprava), Síť (volné uzly bez povinného středu, kořen jako běžný uzel), Matice 2×2 (SWOT a Matice priorit se 4 popisky os a přesouváním položek mezi poli) a Cyklus (kroky v kruhu po směru hodin se směrovými šipkami a podtématy vně kruhu).
- **Nová galerie struktur:** 13 voleb rozdělených do skupin Mapy, Postup a čas, Souvislosti a Rozbor. Přepnutí hotové mapy je jeden krok Zpět a zachová všechna data i ruční pozice.
- **Pět nových tvarů a vizuální výběr:** Rozhodnutí, Data, Příprava, Databáze a Dokument se vybírají z 3×3 obrázkové mřížky v inspektoru a platí ve všech strukturách.
- **Spojnice, kroky a pořadí:** tažení nové spojnice z okrajových bodů vybraného uzlu (puštění do prázdna založí nový uzel), vedení Přímá / Lomená / Oblouk, volba strany začátku a konce, ruční úchyt ohybu a posun popisku, rychlé volby Ano / Ne, jednotný inspektor Spojnice pro vstupní šipky postupu i vztahy, mazání kroku uprostřed postupu se spojením sousedů a řazení sourozenců klávesami `Alt+šipky` napříč všemi strukturami.
- **Zarovnání a mřížka:** plovoucí lišta pro zarovnání (6 směrů), rozložení (vodorovně / svisle) a přichytávání k mřížce (výchozí vypnuto, `Alt` při tažení potlačí) v Síti a Volném rozložení.
- **Osm nových šablon:** Procesní diagram, Rozhodovací strom, Zákaznická cesta, SWOT, Eisenhowerova matice, PDCA, Síť závislostí a Architektura aplikace (celkem 16 továrních šablon).
- **Formát `.mmind` v7 a výměnný JSON v2:** staré mapy v1–v6 se otevírají beze změny vzhledu (ověřena bajtová shoda PNG všech 7 starých struktur proti 0.8.0), v7 soubor verze 0.8.0 neotevře. JSON v2 přenáší nové struktury, směr, popisky os, popisek vstupní šipky a vedení vztahů; JSON v1 se čte dál.
- **Oprava zápisu knihovny:** opakování přesunu souboru při přechodném zámku (`UnauthorizedAccessException` / sdílení souboru).

## 0.8.0 – 2026-12-30

Etapa **Data Exchange & Print (MM-DX)**:

- **Export do SVG:** aktivní list jako vektorový obrázek, který zůstane ostrý i po zvětšení. Vypadá stejně jako PNG a PDF.
- **JSON, Markdown a OPML:** export i import obsahu. JSON přenese celou mapu se všemi listy, Markdown a OPML aktivní list jako osnovu. Před exportem se ukáže, co formát nepřenese. Import nejdřív ukáže náhled a vždy vytvoří novou mapu, otevřená se nezmění.
- **Tisk s náhledem (`Ctrl+P`):** výběr tiskárny, papíru, orientace a okrajů, celá mapa na jednu stranu nebo pevné měřítko na více stran a tisk jen vybraných stran.
- **Nové ikony:** lišta, záložky, panely i 48 ikon galerie se kreslí ze společného katalogu RadimNexusu. V hotových mapách se liší nejvýš vyhlazení okrajů ikon.
- **Opravy vzhledu:** klávesové zkratky v nabídkách jsou u pravého okraje, galerie ikon odpovídá tmavému motivu a při 150 % se zvětší celá, ve vysokém kontrastu mají tlačítka zase své ikony.
- Formát map `.mmind` ani záloh se nemění.

## 0.7.2 – 2026-12-26

- **Rychlejší otevření modulu:** okno se rozmístí až po složení všech prvků, ne po každém z nich. V měření se otevření zkrátilo zhruba z 8 na 3,5 sekundy, vzhled se nemění.

## 0.7.1 – 2026-12-26

- **Oprava nabídek Mapa a Motiv:** nabídky na liště editoru byly prázdné a ukazovaly jen úzký proužek. Teď zobrazí všechny struktury a motivy, rozměry se řídí měřítkem obrazovky a posuvník motivů motivem aplikace.

## 0.7.0 – 2026-12-26

Etapa **Document Management (MM-DM)**:

- **Více otevřených map:** až 8 map v horních záložkách, každá s vlastní historií, výběrem, aktivním listem, zoomem a stavem uložení. `Ctrl+PageUp`/`Ctrl+PageDown` přepíná mapy, `Ctrl+F4` zavírá mapu a `Ctrl+S` ukládá jen aktivní. Už otevřený soubor se jen aktivuje, odkaz do jiné mapy ji otevře vedle té výchozí.
- **Zotavení každé mapy zvlášť:** vlastní zotavovací kopie pro každou neuloženou mapu, po pádu samostatná nabídka obnovy a při zavírání dotaz na všechny neuložené mapy.
- **Knihovna map:** nové okno se skupinami a podskupinami, štítky map, oblíbenými, seznamem i dlaždicemi s miniaturami a hledáním v obsahu map, které otevře nalezený uzel.
- **Archiv, koš a odkazy:** archivace, obnova z koše bez přepsání mapy se stejným názvem, trvalé smazání jen ručně z koše a odkazy na mapy mimo knihovnu, jejichž odebrání soubor nesmaže.
- **Převod knihovny:** katalog přechází na schéma 2, které 0.6.2 neotevře. Původní katalog se předtím uloží do složky `library-before-0.7.0` v datech modulu. Formát `.mmind` zůstává v6 a zálohy z 0.5.0 až 0.6.2 lze obnovit.
- **Inspektor:** pole a texty se při 150 % neřežou, kolečko myši nad poznámkou a seznamy posune i celý inspektor a posuvníky odpovídají tmavému motivu.
- **Oprava psaní poznámky:** uložení zotavovací kopie už během psaní nepřesune kurzor na začátek poznámky.

## 0.6.2 – 2026-12-25

- **Rychlý návrat na kartu Mastermind (`PLAT-F09`):** optimalizace `Workspace.SetVisibleCore` (dočasné pozastavení redundantní kaskády layoutu inspektoru při návratu na již vytvořenou záložku) zrychlila přepnutí zpět na Mastermind z `651 ms` na `22 ms` bez vlivu na stav plátna či změnu velikosti.
- **Bezpečné ukončování Shellu (`PLAT-F01`):** doplněna jednotná integrace pro uložení nebo zahození neuložené mapy při zavírání RadimNexusu.

## 0.6.1 – 2026-12-25

Opravné vydání po nezávislém review etapy **Graphics & Styles (`MM-GS-RF`, `MM-RV-01` až `MM-RV-06`)**:

- **Zachování lokálních stylů při změně motivu (`MM-RV-01`):** `MapTheme.Apply()` nyní standardně zachovává lokální výjimky (`preserveLocalOverrides = true`) i pravidla úrovní, větví a palet ze všech UI vstupů; vyčištění lokálního formátování je vyhrazeno pro explicitní potvrzenou akci `Obnovit styly listu…`.
- **Transakční knihovna ikon/šablon a Backup V2 (`MM-RV-02`, `STORAGE-01` až `STORAGE-05`, `FIX-01`, `FIX-02`):** vlastní ikony a šablony jsou uloženy spolu s `library.json` v jediném atomicky vyměňovaném kontejneru `library.mmpack` v `managed/maps` (plná kapacita 63 map + 128 ikon + 32 šablon současně v 64-souborovém limitu Backup V2), s automatickou idempotentní migrací z 0.6.0, nedestruktivním úklidem ověřeným úplným SHA-256 obsahu, zotavením po přerušení, zpětnou kompatibilitou obnovy záloh 0.5.0/0.6.0 včetně plné křížové validace SHA-256/rozměrů před obnovou a úplnou 1:1 validací obsahu kontejneru.
- **Migrace starších v1–v5 map na dědění (`MM-RV-03`):** při přechodu starších uzlů na dědění (změna motivu, palety, větve nebo úrovně) se jejich původní explicitní odchylky převádějí do `LocalStyle` bez ztráty formátování a bez změny schématu (zůstává v6).
- **Správa vlastních palet a presetů (`MM-RV-04`):** přidány dialogy `PaletteManagerDialog` a `PresetManagerDialog` (vytvoření, odvození kopie, úprava barev a pořadí, přejmenování, odstranění, ochrana továrních položek) a ukládání vlastních presetů vztahů přímo z inspektoru.
- **Smíšený výběr a hromadné formátování (`MM-RV-05`):** ovládací prvky inspektoru aplikují přímo cílený `StyleOverride` na všechny vybrané uzly (i když zvolená hodnota shodná s primárním uzlem) bez zásahu do ostatních vlastností; přidána explicitní indikace smíšených vlastností a rozsah `Celá mapa`.

## 0.6.0 – 2026-12-25

Etapa **Graphics & Styles (MM-GS)**:

- **Knihovna ikon (`IconLibrary`, `IconGalleryDialog`):** 48 vestavěných vektorových `SKPath` ikon v 6 kategoriích (Stav, Priority, Myšlenky, Plánování, Technologie, Organizace) s vyhledáváním a oblíbenými (`★`), plus import vlastních validovaných PNG ikon (max 256 KiB / 512×512 px) deduplikovaných uvnitř `.mmind` pod `icons/{sha256}`; zachována plná zpětná kompatibilita enumu `Symbol`, kopírování/duplikace/schránky a exportu PNG/PDF ve všech režimech zobrazení.
- **Motivy, palety, presety a balíčky stylů:** rozšíření na 8 továrních motivů (Modrý, Lesní, Noční, Břidlice, Písek, Severský, Vínový, Vysoký kontrast), 6 palet obarvování větví, 8 presetů uzlů a 3 presety vztahů; ukládání vlastních motivů/presetů a export/import verzovaného balíčku `.mmstyle.json` s přísnou validací a řešením konfliktů názvů.
- **Dědění stylů a hromadná editace (`StyleResolver`, `StyleOverride`):** jednotná precedence `motiv → paleta větve → pravidlo úrovně → pravidlo větve → lokální override` sdílená napříč geometrií, vykreslováním, minimapou i exportem; rozsah úprav (`Vybraný uzel` / `Celá větev` / `Celá úroveň`), funkce `Obnovit dědění` a `Kopírovat / Vložit styl`, plná podpora Undo/Redo a zachování vzhledu starších map v1–v5.
- **Šablony a plovoucí kontextová paleta:** 8 továrních šablon v kategoriích (`TemplateGalleryDialog`), ukládání vlastních šablon (`SaveTemplateDialog` s bezpečným výchozím vynecháním poznámek/příloh a čištěním neplatných interních odkazů) a nefokusovatelná plovoucí paleta (`FloatingPalette`, `Selectable = false`) nad vybraným uzlem.
- **Formát `.mmind` v6 a Backup V2:** aditivní schéma v6 (čte v1–v5 beze změny, v5 odmítá v6 pole a `icons/*`) a rozšíření modulového adaptéru `MastermindTransfer` o vlastní ikony (`i-<32hex>.png`) a šablony (`t-<guid>.mmtemplate`) při zachování kvóty 63 map.

## 0.5.0 – 2026-12-20

Etapa **Node Content (MM-NC)** včetně oprav po nezávislém review (`MM-NC-REVIEW-FIX`, `NC-R01` až `NC-R04`):

- **Bohatý obsah uzlů:** volitelný podtitulek, barevné štítky uzlu (až 16 na uzel bez duplicit), textový stav (předvolby i vlastní hodnota, odděleno od zaškrtávátka), celočíselný průběh `0–100 %` (odlišen `0 %` od nevyplněno) a vlastní datová pole (`Text`, `Number` se striktním českým i tečkovým parsováním a invariantním uložením, `Date` bez času/pásma, `Boolean`); hromadná editace jednoznačných vlastností bez ztráty smíšených hodnot a rozšířené hledání v dokumentu.
- **Formátované poznámky:** bezpečný strukturovaný JSON model (`RichNote`: odstavce, tučné, kurzíva, podtržení, jednoduché odrážky) a nativní `RichNoteEditor` bez WebView, HTML, RTF či OLE; doslovná zpětná kompatibilita starších prostých poznámek a plain-text projekce pro hledání.
- **Interní odkazy:** stabilní GUID vazby na uzel téhož listu, jiný list/uzel i jiný `.mmind` dokument s rozbalením skryté větve při navigaci, bezpečným chováním při chybějícím cíli a přemapováním při kopii/duplikaci/paste.
- **Vložené přenosné přílohy:** hash-adresované bloby `attachments/{sha256}` uvnitř `.mmind` s deduplikací bajtů bez sdílení metadat, limity (`4 MiB` příloha / `8 MiB` unikátní přílohy / `16 MiB` archiv), ochranou proti rezervovaným jménům Windows (vč. vícenásobných přípon), ADS a path traversal a plnou přenositelností přes Backup V2.
- **Režimy zobrazení listu:** `Kompaktní`, `Standardní` (výchozí) a `Rozšířený` nad jedinou geometrií (`NodeCardLayout` + `Box.Measure`) pro všechny struktury (`Mind`, `Tree`, `Organization`, `Free`, `Timeline`, `Ishikawa`, `Radial`, kombinované větve) i PNG/PDF export.
- **Formát `.mmind` verze 5:** zpětně kompatibilní načítání v1–v4 bez změny vzhledu a bez přepisu při pouhém otevření; bezpečné odmítnutí v5 autentickým Mastermindem `0.4.0` i poškozených/neznámých dokumentů bez úpravy originálu.

## 0.4.0 – 2026-12-19

Etapa **Diagram Structures (MM-DS)** včetně oprav po nezávislém review (`MM-DS-REVIEW`):

- **Nové celolistové struktury (galerie 7 struktur):**
  - **Časová osa (Timeline):** kořen vlevo, vodorovná osa se šipkou, milníky zleva doprava podle pořadí sourozenců střídavě nad a pod osou, stromová podtémata směrem od osy a rozestupy podle skutečné velikosti obsahu.
  - **Ishikawa (rybí kostra):** hlavní problém v hlavě diagramu vpravo, vodorovná páteř k hlavě, šikmé hlavní kosti střídavě nad/pod páteří, vodorovné větve úrovně 2 a stromové větve úrovně 3+ s vodorovným textem bez vynucování 6M.
  - **Radiální diagram:** kořen uprostřed, úhlové sektory podle počtu viditelných listů, soustředné prstence s úplnou kontrolou nepřekrývání všech dvojic na prstenci, jemné vodící kružnice a vnější radiální oblouková závorka pro Summary.
- **Kombinované layouty větví (`Mind` / `Tree` / `Organization`):** v kontextovém inspektoru lze u vybrané větve nastavit explicitní rozložení podstromu (s výchozím děděním a resetem) a přesnou rezervací obálek včetně ručních posunů `Offset`; zachování ručních pozic `Free` i uloženého `BranchLayout` při přepínání celolistových struktur, v historii i ve schránce.
- **Sbalitelná minimapa plátna:** kompaktní minimapa v pravém dolním rohu (zjednodušené obrysy uzlů/hran a živý výřez), kliknutí i tažení pro posun, synchronizace se zoomem/panem/strukturou, automatické sbalení na tlačítko v malém okně, skrytí v režimu soustředění, zkratka `Ctrl+M` a lokální preference `minimapOpen` v `workspace.json` (mimo export a Backup V2).
- **Formát `.mmind` verze 4 a kompatibilita:** zpětně kompatibilní načítání v1–v3, bezpečné odmítnutí v4 starším editorem `0.3.0` i neznámých polí/verzí bez přepsání originálu; plná podpora `Boundary`, `Summary`, `Callout`, vztahů, klávesové navigace, systémové schránky, PNG/PDF exportu a Backup V2.

## 0.3.0 – 2026-12-18

- Grafické objekty nad společnou vrstvou (MM-GO): **Boundary** (ohraničení vybraných uzlů i celých větví včetně vnořených a překrývajících se skupin bez kolize nadpisů), **Summary** (souhrny souvislých sourozenců se závorkou a respektem ke všem čtyřem strukturám) a **Callout** (tažitelné komentáře připojené ke zdrojovému uzlu se zachováním relativní polohy).
- Rozšířené vztahové spojnice: editovatelný textový popisek s nekolizním umístěním a čitelným kontrastem na světlém i tmavém podkladu, nastavitelná barva, tloušťka, tři styly čáry (plná, přerušovaná, tečkovaná) a čtyři varianty šipek (žádná, začátek, konec, obě) se zachováním stylu a textu při obrácení směru.
- Obdélníkový výběr více uzlů (`Shift+tah` přidává, `Ctrl+Shift+tah` odebírá, `Esc` ruší) napříč zoom úrovněmi a strukturami s kontextovými akcemi pro vytváření Boundary a Summary.
- Systémová schránka s vlastním formátem (`Ctrl+C`, `Ctrl+X`, `Ctrl+V`, `Ctrl+D`) pro kopírování, bezpečné vyjmutí, vkládání a duplikování uzlů i větví v rámci listu, mezi listy i mezi dokumenty se zachováním obrázků, stylů, interních vztahů a grafických objektů, `Ctrl+kolečko` pro zoom a aktualizovaný přehled klávesových zkratek (`F1`).
- Schéma nativního formátu `.mmind` zvýšeno na verzi 3 (zpětně kompatibilní načítání v1/v2, ochrana proti přepsání starší verzí 0.2.0 i nepodporovanou budoucí verzí), plná podpora nových objektů v exportech PNG/PDF i v zálohování a selektivní obnově Backup V2.

## 0.2.0 – 2026-12-17

- Modernizace pracovního prostředí inspirovaná Xmindem (RH-081): kompaktní Fluent nástrojová lišta se sjednocenými ikonami, tooltipy a adaptivním rozložením pro menší okna.
- Kontextový inspektor pro plátno, jedno téma, více témat i vztah mezi uzly, s přímou editací poznámek, odkazů, ikon, priorit, zaškrtávátek a obrázků bez modálního dialogu.
- Sbalitelné a šířkově nastavitelné boční panely (knihovna s inline filtrem a skupinami + inspektor) se samostatným posouváním a pamatováním rozložení v `workspace.json`.
- Vizuální galerie čtyř struktur a galerie továrních i vlastních motivů se skutečnými barvami (včetně bezpečného smazání vlastního motivu bez dopadu na existující dokumenty).
- Volitelná jemná bodová mřížka (vyloučená z PNG/PDF exportů), spodní lišta listů, přehledné ovládání zoomu, inline vyhledávání (`Ctrl+F`), klávesová navigace po mapě a soustředěný režim (`F11` / `Esc`).
- Optimalizovaný organizační diagram se zarovnáním úrovní, oddělením podstromů, sdílenou sběrnicí spojnic a kompaktním svislým zavěšením hlubších úrovní u rozsáhlých map.

## 0.1.0 – 2026-12-17

- První vydání offline editoru myšlenkových map se čtyřmi strukturami, více listy, úpravou stylů a historií změn.
- Motivy, vložené obrázky, ikony, priority, zaškrtávátka, poznámky, odkazy a vztahové hrany.
- Knihovna map se skupinami a oblíbenými, dvě šablony, hledání napříč listy a export aktivního listu do PNG a PDF.
- Formát `.mmind` s vloženými obrazovými daty, zotavovací kopie a Backup V2 pro spravované mapy, metadata knihovny a uživatelské motivy.
