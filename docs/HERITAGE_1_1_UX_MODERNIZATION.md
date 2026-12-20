# Heritage 1.1.0 – UX Modernization

**Stav:** návrh upravený po review commitu `80199c1`; změny plánu odsouhlaseny, implementace zatím neschválena  
**Projekt:** RadimHub / RadimNexus  
**Výchozí stav:** vydané Heritage 1.0.0 (dříve Archivist)  
**Cílová verze:** Heritage 1.1.0, až po kvalifikaci a schválení vydání  
**Existující pracovní větev:** `feature/heritage-modernization`  
**Volitelný worktree (dosud neschválený):** `D:\Projects\RadimHub-HeritageUX`  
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

Tato zjištění vycházejí z uživatelových zkušeností a snímků obrazovky. Nezávislé review commitu `80199c1` potvrdilo ze zdrojového kódu UX-02 až UX-05: `GalleryView` vykresluje štítky jako šedý text bez uložených stylů, základní karta má 186 px a měřítko 80–140 %, `CollectionInfo.Cover` již existuje, kolekce používají obecný `ManagerView` a Wishlist má existující akce získání exempláře. V rámci společného bloku HER-UX-01/02 ověřit aktuálnost zjištění a doplnit jen informace potřebné k návrhu.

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

### 3.1 Povinný rozsah a volitelné návrhy (AGENTS.md § 0)

Skutečný scénář: osobní desktopový katalog přibližně 500 pohlednic ve čtyřech kolekcích, později rostoucí sbírka. Nejde o víceuživatelský ani enterprise produkt.

| Kategorie | Obsah a zdůvodnění |
|---|---|
| Povinné | UX-01 až UX-06: plnohodnotný profil s lícem, rubem a dalšími stranami/součástmi; oddělený editor; větší a ostré karty; skutečně stylované štítky; vlastní obrazové kolekce; Wishlist s WANTED; zjednodušené ovládání dotčených hlavních obrazovek. Jde o přímo pozorované nedostatky nebo nezbytné části jejich řešení. |
| Povinné | Zachování kontextu galerie při návratu (filtr, řazení, výběr, stránka, pozice posuvu nebo obnovení viditelnosti stejného záznamu při změně geometrie); přiměřeně velké náhledy a asynchronní profilové snímky; integrita a kompatibilita dat. Bez toho se narušují základní sběratelské postupy. |
| Užitečná rozšíření | Přímý filtr kliknutím na štítek, samostatný přepínač viditelnosti štítků, úpravy jiných obrazovek pouze na základě konkrétních zjištění a schváleného seznamu z HER-UX-01/02. |
| Volitelné nápady | Další nové režimy zobrazení, dekorativní úpravy nebo pokročilé funkce navržené během práce. Evidovat stručně, neimplementovat bez souhlasu. |

Povinný rozsah je základem návrhu; užitečná rozšíření a volitelné nápady nejsou součástí implementačního zadání bez výslovného schválení. Nepřepisovat funkční komponenty tam, kde postačí malé cílené změny.

Převod skutečné sbírky lze díky zachovanému formátu provést samostatně již nad 1.0.0, ale není součástí ani podmínkou této modernizace. Návrhy i testy používat na syntetických datech; vlastní pohlednice lze použít k vizuálnímu posouzení až po samostatně schváleném postupu, bez změn originálů.

## 4. Cílové obrazovky

### 4.1 Katalog a obrazové karty

- Čitelný obrazový náhled líce s přirozeným poměrem stran; portrétní, panoramatické a nestandardní dokumenty podporovat bez deformace.
- Název, ID, podstatné údaje a skutečně přiřazené štítky přímo na kartě.
- Rozumné odstupňování velikosti a hustoty galerie; výchozí režim přehledný, větší režim musí viditelně zvětšit také snímky.
- Při změně velikosti okna využít dostupnou šířku, zachovat komfortní velikost karet a nenarušit jejich obsah.
- Zachovat existující filtry, řazení, výběr napříč stránkami, hromadné akce a rychlé načítání náhledů.
- Otevření záznamu vede do jeho profilu; výběr položek pro hromadné operace zůstává samostatnou akcí.
- Návrat z profilu zachovává kontext galerie (filtr, řazení, výběr, stránku a pozici posuvu; při změně geometrie alespoň obnovit viditelnost téhož záznamu). To je povinné.

**Kvalita náhledů:** review identifikovalo limit `ThumbnailCache.GalleryEdge = 320` px, nedostačující pro větší karty a vyšší DPI. Při návrhu vypočítat potřebnou hranu podle skutečné velikosti obrazové plochy v device pixelech. Použít větší hranu nebo nejvýše dvě vhodné úrovně galerie podle potřeby; zvolit nejjednodušší řešení, které zachová ostrost bez nepřiměřené spotřeby paměti. Rozlišit rozměr/verzi v klíči cache, staré náhledy nezaměňovat za větší, zachovat invalidaci zdrojů, LRU a virtualizaci. Disková cache je regenerovatelná, originály neměnit. Konkrétní hrany a rozpočet cache stanovit v návrhovém bloku na základě rozměrů a DPI.

### 4.2 Profil pohlednice / dokumentu

Vytvořit samostatnou detailní pracovní plochu, nikoli další úzký sidebar nebo soubor formulářových dialogů.

Na běžně velkém desktopovém okně zobrazit líc a rub současně v dostatečné velikosti. U menšího okna použít vhodné adaptivní rozložení. Umožnit otevření detailního snímku, přiblížení a procházení případných dalších stran (povinné). Profil má samostatné asynchronní načtení/dekódování v rozlišení odpovídajícím zobrazované ploše, nikoli roztažený galerijní náhled. Při změně záznamu, strany nebo zavření profilu zrušit již nepotřebnou úlohu, nepřipojovat zastaralé výsledky a deterministicky uvolnit obrazové prostředky. Omezit počet souběžných dekódování a paměť; nevytvářet neomezené bitmapy plného rozlišení pro celý katalog. Zachovat stávající ochrany čtení médií.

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
- Výrazné, čitelné označení **WANTED** na kartách hledaných exemplářů, nikoli pouze barevný rámeček nebo malý obecný štítek. Anglické WANTED je záměrný sběratelský vizuální prvek z původní aplikace; ostatní rozhraní zůstává české.
- Zachovat dostupné snímky, poznámky a údaje o zdroji, jsou-li vedeny.
- Srozumitelná akce označení exempláře jako získaného. Nepřidávat nové obchodní nebo akviziční funkce mimo stávající datový rozsah.
- Stav zachovat konzistentně i v jiných pohledech, kde se hledaný záznam může objevit.
- Rozlišovat Wishlist a běžné uživatelské štítky.

### 4.6 Štítky

- Auditovat skutečné napojení definic štítků na záznamy, včetně barev, ikon a normalizace.
- Zobrazovat štítky přiřazených záznamů v katalogu, profilu, kolekcích a Wishlistu. Používat uložené styly, nikoli zvláštní duplicitní konfiguraci.
- Výchozí návrh: zobrazení automaticky zapnuté, neutrální vykreslení nedefinovaných stylů, volitelná možnost skrýt štítky pro kompaktní prohlížení pouze po schválení.
- Při větším počtu štítků zvolit přehledné zalamování nebo indikátor dalších štítků; všechny musí být dostupné v profilu.
- Přímé filtrování kliknutím na štítek je užitečné rozšíření, nikoliv povinná implementace. Případnou interakci schválit v návrhové etapě.
- Zachovat správu definic, slučování, přejmenování a jejich bezpečné datové operace.

### 4.7 Ostatní obrazovky

Navigace související s hlavními obrazovkami patří do povinného rozsahu. Statistiky, mapa, tisk, správa katalogů, slovník míst, nastavení, média a zálohy jsou ostatní obrazovky: pouze stručná kontrola konkrétních problémů, které se projeví v dotčených pracovních postupech. Žádný povinný plošný audit nebo redesign všech obrazovek.

HER-UX-05 má obsah pouze tehdy, pokud HER-UX-01/02 doloží konkrétní nedostatek, navrhne minimální opravu a uživatel schválí uzavřený seznam obrazovek a změn. Jinak se etapa označí mimo rozsah; nevytvářet z ní novou podmínku vydání. Zachovat funkční mapové, tiskové a zálohovací workflow a neměnit jejich technické chování.

## 5. Etapy vývoje a schvalovací brány

| Etapa | Práce | Výstup / podmínka dokončení |
|---|---|---|
| HER-UX-01 + HER-UX-02 | Jeden návrhový blok: krátká matice původního konceptu, dnešního stavu a cílové změny, návrhy klíčových obrazovek, navigace a potřebného řešení náhledů. | Jeden ucelený návrh s vizuály katalogu, profilu, editoru, kolekcí, Wishlistu a štítků, seznamem povinných změn, případnými volitelnými položkami a schváleným testovacím rozpočtem. **Samostatný souhlas před implementací.** |
| HER-UX-03 | Katalog, obrazové karty, profil záznamu, prohlížeč snímků, editor. | Funkční izolovaný stav a cílené regrese. |
| HER-UX-04 | Kolekce, Wishlist, vizualizace a správa štítků. | Funkční vizuální prohlížení a zachování datových operací. |
| HER-UX-05 | Pouze konkrétní další obrazovky ze schváleného uzavřeného seznamu dle § 4.7. | Cílené opravy bez změny technických kontraktů, nebo mimo rozsah, pokud žádná změna nebyla schválena. |
| HER-UX-06 | Kvalifikace, dokumentace, izolovaný Release kandidát, předání. | Nezávislé review a praktická akceptace uživatelem. **Samostatné schválení merge a vydání 1.1.0.** |

### Orientační odhad náročnosti

| Blok | Odhad čisté práce |
|---|---:|
| HER-UX-01/02 – audit a vizuální návrhy | 2–4 hodiny |
| HER-UX-03 – profil, editor, galerie, náhledy | 6–10 hodin |
| HER-UX-04 – kolekce, Wishlist, štítky | 4–7 hodin |
| HER-UX-05 – případné schválené další obrazovky | 0–3 hodiny |
| HER-UX-06 – cílené ověření, vizuální kontrola a kandidát | 2–4 hodiny |

Celkem orientačně 14–28 hodin čisté práce; jde o plánovací odhad, nikoli garantovaný čas agenta. Nezahrnuje čekání na schválení, limity relace ani nečekané větší vady. Povinná závěrečná regrese dle AGENTS.md musí být součástí schváleného rozpočtu vydání; její konkrétní čas ověřit podle aktuální testovací sady. Náročnost upřesnit po návrhovém bloku, neprodlužovat práci svévolně.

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
- Povinný nový reprezentativní výkonnostní test s 3 000 syntetickými záznamy a různorodými skeny (sdílená sada pro katalog a kolekce), včetně výchozího a většího režimu karet, studené a teplé cache, měření otevření galerie, posuvu, filtru, velikosti cache, špičkové paměti a přechodu do/z profilu. Ověřit ostrost při 100 % a dostupném 150 % DPI. Při změně rozlišení náhledů nebo dekódování nelze dřívější výsledky dotčené cesty převzít. Porovnat se stejnou reprezentativní zkouškou 1.0.0 za srovnatelných podmínek; případnou regresi vysvětlit a odstranit, pokud brání akceptaci. Test 10 000 záznamů pouze při doloženém problému škálování a po odsouhlasení rozšíření testovacího rozpočtu. Žádné nové rozsáhlé benchmarky formátů ani plošné opakování starých kvalifikací.
- Malá funkční sada: přibližně 30 syntetických záznamů, 4 kolekce (včetně prázdné a bez dostupné obálky), nejméně jeden záznam s lícem a rubem, jeden s další součástí/stranou, jeden bez médií, více stylovaných a nedefinovaných štítků a položky Wishlistu. Rychlé opakované přepínání záznamů během načítání profilu nesmí zobrazit cizí snímek ani vést k nekontrolovanému růstu paměti.
- Akceptace návrhu určí konkrétní cílové rozměry obrazové plochy a přiměřené limity času a paměti na reprezentativním stroji, s ohledem na výchozí výsledky a vyšší kvalitu náhledu. Nevymýšlet limity bez měření a neměnit je po neúspěšném testu bez zdůvodnění a souhlasu.

### Vizuální kvalifikace

Zhotovit skutečné snímky kandidáta (ne pouze makety) alespoň pro katalog, profil, editor, kolekce, detail kolekce, Wishlist a správu štítků; zahrnout i další skutečně upravené obrazovky. Ověřit Light/Dark, běžné desktopové okno 1280 × 860, menší 840 × 600 a podle dostupného prostředí další DPI. Emulované DPI nelze vydávat za zkoušku fyzického displeje.

Porovnat s návrhy schválenými v HER-UX-02 a s pozorovanými nedostatky verze 1.0.0. Zkontrolovat hierarchii, čitelnost, využití prostoru, poměry stran, překryvy a ořezy. Uživatel musí mít možnost kandidáta sám vyzkoušet před vydáním.

### Výsledky

Oddělovat PASS, FAIL, SKIP, NOT RUN a převzaté důkazy. Automatické funkční testy nenahrazují vizuální akceptaci. Neověřený dřívější NAS či fyzický tisk nesmí být označen jako nově ověřený.

## 8. Git, izolace a předání

- Před zahájením načíst aktuální AGENTS.md, ověřit čistotu worktree a přesnou revizi `origin/main` s vydaným Heritage. Nevycházet mechanicky ze starších SHA uvedených v reportech.
- Použít existující větev `feature/heritage-modernization` (plán založen commitem `80199c1` nad `main` `1043061`). Nový worktree `D:\Projects\RadimHub-HeritageUX` pouze po samostatném výslovném souhlasu; jinak pracovat v existujícím repozitáři podle AGENTS.md. Nezasahovat do cizí rozpracované práce.
- Checkpoint commity podle výše uvedených etap. Odeslání na feature větev je možné po dokončení ucelených bloků.
- Kandidát pod samostatným `artifacts/heritage-ux/` s izolovanými syntetickými daty, guardem podle existujícího vzoru a jednoznačnou identifikací testovacího profilu.
- Nepřepisovat `artifacts/current`, nemanipulovat s produkčním procesem a neupravovat vydané verze před schválením.
- Velká testovací data, náhledové cache a binární kandidáty neukládat do Gitu.
- Závěrečný report má obsahovat změny podle etap, porovnání před/po, screenshoty, testovací výsledky, omezení, přesný commit, ověření vzdálené větve, cestu ke kandidátovi a autorský verdikt.
- Po schválení dokumentace přidat odkaz u Heritage v `docs/INDEX.md`. Neprovádět tím merge celé větve.
- Merge, zvýšení verze a produkční publikace až po nezávislém review a výslovném souhlasu uživatele.

## 9. Výsledný stav

Heritage 1.1.0 má především obnovit a modernizovat kvalitu sběratelského pracovního prostředí: při otevření pohlednice je vidět pohlednice i její příběh; při otevření kolekce je vidět sbírka; štítky a Wishlist nesou rozpoznatelnou vizuální informaci.

Modernizace je splněna teprve tehdy, když lze nejen potvrdit funkční operace, ale i prakticky ověřit, že uživatelsky hlášené nedostatky zmizely bez narušení dosavadní integrity a kompatibility dat.

Tento dokument stanoví plán a návrhové mantinely. Nejde o dokončený audit ani o schválení implementace, merge nebo vydání. Konkrétní proporce karet, vizuální styl, umístění a pořadí ovládacích prvků se rozhodnou v HER-UX-02 na základě skutečných návrhů.

## 10. Stav předání

- Dokument upraven podle nezávislého review `80199c1` a následného souhlasu uživatele s opravami plánu.
- Vývojový kód a verze nezměněny; žádné buildy ani testy pro dokumentační commit nejsou potřeba.
- Následuje společný návrhový blok HER-UX-01/02 po samostatném zadání; vizuální implementace až po schválení návrhů, rozsahu a testování.
- Ostrá migrace a nový worktree nejsou schválením tohoto dokumentu autorizovány.
