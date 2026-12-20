# Heritage 1.1.0 – UX Modernization

**Stav:** návrh vývojového plánu ke schválení  
**Projekt:** RadimHub / RadimNexus  
**Výchozí stav:** vydané Heritage 1.0.0 (dříve Archivist)  
**Cílová verze:** Heritage 1.1.0, až po kvalifikaci a schválení vydání  
**Navržená větev:** `feature/heritage-modernization`  
**Navržený worktree:** `D:\Projects\RadimHub-HeritageUX`  
**Reference původního řešení:** uživatelův PostcardCollector 1.7.0; referenční revize `fd444d55fcd99ce651bce45f0a8c3390479b8642` v původním repozitáři Boomhomer/Archivist. Ověřit při auditu.

## 1. Cíl a důvod změny

Heritage má implementované rozsáhlé datové a bezpečnostní jádro, ale funkční parita s původním PostcardCollectorem sama o sobě nezaručuje stejnou použitelnost. Praktické testování uživatelem po vydání odhalilo, že některé původní vizuální a pracovní koncepty nebyly při přechodu na nativní desktopové rozhraní zachovány.

Cílem je vytvořit profesionální nativní aplikaci pro správu historických pohlednic a dalších sbírkových dokumentů, v níž jsou hlavním obsahem sbírkové předměty, jejich obrazová dokumentace a vzájemné souvislosti. Správa záznamů a technické příkazy jim mají sloužit, ne dominovat pracovní ploše.

Původní aplikace je referencí vlastních dřívějších návrhů uživatele. Nepřebírat ji mechanicky 1:1: zachovat dobré koncepty, odstranit jejich slabiny a využít možnosti desktopového prostředí RadimNexusu.

## 2. Výchozí zjištění z uživatelského testování

| ID | Oblast | Pozorování | Priorita |
|---|---|---|---|
| UX-01 | Profil záznamu | Namísto plnohodnotného profilu se zobrazí editační sidebar s množstvím ovládacích prvků. | Kritická |
| UX-02 | Štítky | Databáze štítků existuje, uživatel je však v katalogových kartách nevidí očekávaným způsobem; nevidí ani příslušné nastavení. | Vysoká |
| UX-03 | Katalog | Obrazové karty jsou malé i při nejvyšším nastaveném měřítku. | Vysoká |
| UX-04 | Kolekce | Aktuální obrazovka je převážně administrativním seznamem; chybí vizuální přehled s obálkami a vlastní galerie kolekce. | Kritická |
| UX-05 | Wishlist | Vizuálně připomíná běžný katalog, odlišuje se rámečkem a štítkem Wishlist; chybí výrazné označení WANTED. | Vysoká |
| UX-06 | Celkový design | Původní promyšlené pracovní prostředí bylo nahrazeno řadou tlačítek a administrativních kontrol. | Vysoká |

Tato zjištění vycházejí z uživatelových zkušeností a snímků obrazovky. Nejde o nový ověřený audit aktuálního zdrojového kódu. Přesné příčiny, existující implementaci a případné další nedostatky určí HER-UX-01.

## 3. Zásady návrhu

- Obrazový obsah má přednost před administrativními ovládacími prvky.
- Jasná hierarchie informací, přiměřeně velké snímky a účelné využití plochy.
- Samostatný režim prohlížení záznamu a režim editace.
- Kontextové akce v logických skupinách; sekundární příkazy v nabídce, nikoli všechny jako rovnocenná tlačítka.
- Zachovat jednotný vizuální jazyk RadimNexusu, světlý a tmavý motiv, klávesnicové ovládání a vhodné chování při různém rozměru okna.
- Při menším okně měnit rozložení místo zmenšování obsahu až k nečitelnosti.
- Bez zbytečných dekorací, duplicitních popisků a informačních panelů bez skutečné funkce.
- Typ dokumentu, chybějící strana, stav Wishlistu a další podstatné informace nesmějí být sdělovány pouze barvou.
- Historické skeny nezkrášlovat ani ořezávat tak, aby zmizela část předmětu. Náhledy nesmějí měnit originály.

## 4. Cílové obrazovky

### 4.1 Katalog a obrazové karty

- Čitelný obrazový náhled líce s přirozeným poměrem stran; portrétní, panoramatické a nestandardní dokumenty podporovat bez deformace.
- Název, ID, podstatné údaje a skutečně přiřazené štítky přímo na kartě.
- Rozumné odstupňování velikosti a hustoty galerie; výchozí režim přehledný, větší režim musí viditelně zvětšit také snímky.
- Při změně velikosti okna využít dostupnou šířku, zachovat komfortní velikost karet a nenarušit jejich obsah.
- Zachovat existující filtry, řazení, výběr napříč stránkami, hromadné akce a rychlé načítání náhledů.
- Otevření záznamu vede do jeho profilu; výběr položek pro hromadné operace zůstává samostatnou akcí.
- Návrat z profilu zachovává kontext galerie (filtr, řazení, výběr a přiměřeně i pozici posuvu).

### 4.2 Profil pohlednice / dokumentu

Vytvořit samostatnou detailní pracovní plochu, nikoli další úzký sidebar nebo soubor formulářových dialogů.

Na běžně velkém desktopovém okně zobrazit líc a rub současně v dostatečné velikosti. U menšího okna použít vhodné adaptivní rozložení. Umožnit otevření detailního snímku, přiblížení a procházení případných dalších stran.

Obsah profilu členit podle skutečně dostupných údajů:

- Identita záznamu: název, ID, typ, období a stav.
- Obrazová dokumentace: líc, rub, další součásti a jejich strany.
- Lokalita: město, historické názvy, země, popis místa a GPS, jsou-li vyplněny.
- Sběratelské a poštovní údaje, poznámky, přiřazené štítky a kolekce.
- Kontextové akce: úprava, prohlížení originálu, případně tisk a zobrazení na mapě podle dostupných funkcí.

Neexistující nebo nepřipojený obrázek zobrazit korektním prázdným stavem; nikdy jej nezaměňovat za snímek jiné strany. Doplnit variantu pro záznam bez obrázků nebo s více součástmi. Přesné rozložení a pořadí sekcí schválit v HER-UX-02. Profil má být použitelný též pro jiné typy dokumentů než pohlednice.

### 4.3 Editor záznamu

Editace je explicitní režim se srozumitelným uložením a zrušením změn. Logicky seskupit pole, skrýt nepodstatné nebo kontextově nedostupné ovládací prvky. Zachovat ochranu rozpracovaného konceptu, validaci, obrazové vazby, našeptávání míst a ostatní již implementované funkce. Prohlížení záznamu samo o sobě nesmí měnit data ani jejich stav.

### 4.4 Kolekce

Obnovit princip tematických obrazových sbírek:

- Vizuální přehled kolekcí: titulní snímek, název, kód, počet záznamů a případně stručný popis.
- Samostatný detail kolekce s její identitou, popisem a vlastní obrazovou galerií.
- Galerie kolekce umožní představit si sbírku jako celek a využít větší náhledy, nikoli jen zobrazit textový seznam ID.
- Otevření člena kolekce vede do profilu záznamu s možností návratu do kolekce.
- Nastavení titulního snímku, přidávání a odebrání členství, úprava názvu a popisu patří do kontextových akcí.
- Správně řešit prázdnou kolekci, chybějící obálku a obrazově nedostupný záznam.
- Zachovat stabilní identitu, členství, existující pořadí, výběr titulního záznamu a data původních kolekcí. Nepřepisovat model kolekcí pouze kvůli vizuální změně.

Preferovat sdílení bezpečných a výkonných galerijních komponent s katalogem, ale nepoužívat přesměrování do generického filtrovaného katalogu jako náhradu vlastního detailu kolekce.

### 4.5 Wishlist

- Vlastní přehled hledaných položek s jasnou identitou.
- Výrazné, čitelné označení **WANTED** na kartách hledaných exemplářů, nikoli pouze barevný rámeček nebo malý obecný štítek.
- Zachovat dostupné snímky, poznámky a údaje o zdroji, jsou-li vedeny.
- Srozumitelná akce označení exempláře jako získaného. Nepřidávat nové obchodní nebo akviziční funkce mimo stávající datový rozsah.
- Stav zachovat konzistentně i v jiných pohledech, kde se hledaný záznam může objevit.
- Rozlišovat Wishlist a běžné uživatelské štítky.

### 4.6 Štítky

- Auditovat skutečné napojení definic štítků na záznamy, včetně barev, ikon a normalizace.
- Zobrazovat štítky přiřazených záznamů v katalogu, profilu, kolekcích a Wishlistu. Používat uložené styly, nikoli zvláštní duplicitní konfiguraci.
- Výchozí návrh: zobrazení automaticky zapnuté, neutrální vykreslení nedefinovaných stylů, možnost skrýt štítky pro kompaktní prohlížení.
- Při větším počtu štítků zvolit přehledné zalamování nebo indikátor dalších štítků; všechny musí být dostupné v profilu.
- Prověřit přímé filtrování kliknutím na štítek a sjednocení se stávajícím filtrováním. Konkrétní interakci schválit v návrhové etapě.
- Zachovat správu definic, slučování, přejmenování a jejich bezpečné datové operace.

### 4.7 Ostatní obrazovky

Audit se týká navigace, statistik, mapy, tisku, správy katalogů, slovníku míst, nastavení, médií a záloh. U každé obrazovky určit, co funguje dobře a co vyžaduje změnu. Nepředpokládat automaticky potřebu přepsat vše.

Zachovat funkční mapové, tiskové a zálohovací workflow. Upravovat prokazatelně problematické rozložení, hierarchii ovládání a konzistenci s ostatními obrazovkami; technické chování neměnit.

## 5. Etapy vývoje a schvalovací brány

| Etapa | Práce | Výstup / podmínka dokončení |
|---|---|---|
| HER-UX-01 | Audit obou aplikací, UX parita, zdrojový kód, dokumentace a uživatelské snímky. | Matice původního konceptu, současného stavu, problému a cílové změny. Výčet zachovávaných funkcí. |
| HER-UX-02 | Vizuální systém, návrhy klíčových obrazovek v desktopových proporcích, navigace a pracovní postupy. | Srozumitelné vizuální návrhy katalogu, profilu, editoru, kolekcí, Wishlistu a štítků. **Samostatné schválení uživatelem před implementací.** |
| HER-UX-03 | Katalog, obrazové karty, profil záznamu, prohlížeč snímků, editor. | Funkční izolovaný stav a cílené regrese. |
| HER-UX-04 | Kolekce, Wishlist, vizualizace a správa štítků. | Funkční vizuální prohlížení a zachování datových operací. |
| HER-UX-05 | Sjednocení dalších obrazovek podle auditu. | Opravené prokázané UX nedostatky bez změny technických kontraktů. |
| HER-UX-06 | Kvalifikace, dokumentace, izolovaný Release kandidát, předání. | Nezávislé review a praktická akceptace uživatelem. **Samostatné schválení merge a vydání 1.1.0.** |

Po schválení návrhů lze HER-UX-03 až HER-UX-06 řešit jako jeden souvislý implementační běh s průběžnými commity. Není nutné zastavovat po každé drobné změně. Odchylku od schváleného layoutu nebo rozšíření datového rozsahu oznámit a neprovádět bez souhlasu.

## 6. Technické hranice

- Zachovat katalogový formát JSON, existující schema, stabilní identifikátory a neznámé vlastnosti dat.
- Zachovat strojově lokální nastavení, původní cesty a rozdělení originálů od katalogu.
- Zachovat R3 – pravidla názvů souborů založených na stabilním ID a označení strany/součásti; žádné nové automatické přejmenování nebo přesuny originálů kvůli UX.
- Zachovat R4 – režimy záloh B/C, párování, manifesty, žurnály, zámky, integritu a Backup V2.
- R1–R5 řešit podle již schválených rozhodnutí a dokumentace; neměnit je v této etapě. Ostrá migrace je samostatná operace.
- Zachovat interní identifikátory Archivistu tam, kde zajišťují kompatibilitu. Nepřejmenovávat datové cesty, schémata ani klíče kvůli uživatelskému názvu Heritage.
- Zachovat virtualizaci a asynchronní načítání obrázků; nezavádět synchronní náročné I/O při vykreslování.
- Preferovat stávající nativní UI architekturu; žádný nový frontendový stack, WebView či další rozsáhlé závislosti bez schválení.
- Ostatní moduly (zejména Singularity, Mastermind, Synapse), jejich názvy, artwork a funkce nejsou předmětem změny. Sdílené UI komponenty měnit jen v odůvodněném a regresně ověřeném rozsahu.
- Na této etapě se neprovádí produkční migrace ani oprava ostrých médií, fyzické testy NAS nebo tiskové kvalifikace odložené z dřívějšího vývoje.

Pokud nezbytné řešení vyžaduje změnu schématu katalogu, Backup V2, identifikátorů nebo architektury sdílených komponent, zastavit dotčenou práci a předložit návrh ke schválení.

## 7. Ověření a akceptace

Testování má ověřovat požadovanou změnu, nikoli bezdůvodně opakovat celé dřívější kvalifikace. Respektovat aktuální AGENTS.md.

### Povinné scénáře

- Otevření skutečného nativního modulu a prohlížení záznamu s lícem, rubem a další součástí; varianty s chybějícími médii.
- Změna velikosti katalogových karet viditelně mění velikost obrazové plochy.
- Viditelné stylované i nedefinované štítky, větší počet štítků, změna motivu.
- Kolekce s titulním snímkem, vlastní detail a galerie, otevření člena a návrat; prázdná kolekce.
- Wishlist s WANTED, akce získání exempláře a korektní aktualizace pohledu.
- Editor, uložení a zrušení změn, navigace s rozpracovaným konceptem.
- Zachování filtrování, hromadného výběru a změn, původních dat, vazeb a nastavení.
- Cílené regrese datových a UI funkcí dotčených změnami; žádné svévolné snižování požadavků testů.
- Zkouška běžné galerie s tisíci syntetických záznamů: plynulá obsluha, rozumná paměť, absence nových blokací při načítání náhledů. Převzít platné dřívější výkonnostní důkazy, pokud příslušný kód zůstal nezměněn.

### Vizuální kvalifikace

Zhotovit skutečné snímky kandidáta (ne pouze makety) alespoň pro katalog, profil, editor, kolekce, detail kolekce, Wishlist a správu štítků; zahrnout i další skutečně upravené obrazovky. Ověřit Light/Dark, běžné desktopové okno 1280 × 860, menší 840 × 600 a podle dostupného prostředí další DPI. Emulované DPI nelze vydávat za zkoušku fyzického displeje.

Porovnat s návrhy schválenými v HER-UX-02 a s pozorovanými nedostatky verze 1.0.0. Zkontrolovat hierarchii, čitelnost, využití prostoru, poměry stran, překryvy a ořezy. Uživatel musí mít možnost kandidáta sám vyzkoušet před vydáním.

### Výsledky

Oddělovat PASS, FAIL, SKIP, NOT RUN a převzaté důkazy. Automatické funkční testy nenahrazují vizuální akceptaci. Neověřený dřívější NAS či fyzický tisk nesmí být označen jako nově ověřený.

## 8. Git, izolace a předání

- Před zahájením načíst aktuální AGENTS.md, ověřit čistotu worktree a přesnou revizi `origin/main` s vydaným Heritage. Nevycházet mechanicky ze starších SHA uvedených v reportech.
- Založit samostatnou větev a worktree bez zásahu do cizí rozpracované práce.
- Checkpoint commity podle výše uvedených etap. Odeslání na feature větev je možné po dokončení ucelených bloků.
- Kandidát pod samostatným `artifacts/heritage-ux/` s izolovanými syntetickými daty, guardem podle existujícího vzoru a jednoznačnou identifikací testovacího profilu.
- Nepřepisovat `artifacts/current`, nemanipulovat s produkčním procesem a neupravovat vydané verze před schválením.
- Velká testovací data, náhledové cache a binární kandidáty neukládat do Gitu.
- Závěrečný report má obsahovat změny podle etap, porovnání před/po, screenshoty, testovací výsledky, omezení, přesný commit, ověření vzdálené větve, cestu ke kandidátovi a autorský verdikt.
- Merge, zvýšení verze a produkční publikace až po nezávislém review a výslovném souhlasu uživatele.

## 9. Výsledný stav

Heritage 1.1.0 má především obnovit a modernizovat kvalitu sběratelského pracovního prostředí: při otevření pohlednice je vidět pohlednice i její příběh; při otevření kolekce je vidět sbírka; štítky a Wishlist nesou rozpoznatelnou vizuální informaci.

Modernizace je splněna teprve tehdy, když lze nejen potvrdit funkční operace, ale i prakticky ověřit, že uživatelsky hlášené nedostatky zmizely bez narušení dosavadní integrity a kompatibility dat.

Tento dokument stanoví plán a návrhové mantinely. Nejde o provedený audit ani o schválení implementace, merge nebo vydání. Konkrétní proporce karet, vizuální styl, umístění a pořadí ovládacích prvků se rozhodnou v HER-UX-02 na základě skutečných návrhů.
