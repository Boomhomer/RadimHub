# Heritage 1.1.0 – UX Modernization

**Stav:** Radim schválil návrhy, architekturu a testovací rozpočet nad `426bcd4`. Probíhá implementace.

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

Návrhový blok níže konkretizuje původní plán po review `80199c1`. Schválení implementace, merge ani vydání z něj nevyplývá.

## 10. Návrhový blok HER-UX-01/02

Schváleno pouze srovnání, dokumentační grafika a jeden checkpoint. Pro osobní sbírku asi 500 záznamů ve čtyřech kolekcích doporučuji **otevřít kartu do profilu uvnitř modulu**. Příklad práce začíná dvěma vybranými záznamy ve filtrovaném katalogu. Zvětším karty, otevřu Vzorov, přečtu razítko na rubu a vrátím se ke stejnému výběru. Z kolekce se týmž postupem vracím přímo do její galerie.

### Co se změnilo

Referenci `fd444d55fcd99ce651bce45f0a8c3390479b8642` jsem ověřil přes GitHub a použil rozbalený archiv mimo RadimHub jen ke čtení. [ui-baseline.js](../migration/archivist/tools/ui-baseline.js) s [typical.json](../migration/archivist/fixtures/typical.json), novým dočasným profilem a portem 8017 pořídil **14 snímků**. Lokálně v `artifacts/heritage-ux/ref/` jsou mj. `gallery.png`, `detail-postcard-P000001.png`, `edit-letter.png` a `wishlist.png`. Kolekce dokládá zdroj reference, nástroj je nefotí.

**Nové snímky 1.0.0 — NOT RUN.** Izolace v [ArchivistCandidate.cs](../src/RadimHub.Shell/ArchivistCandidate.cs) je podmíněná sestavením a pevnými cestami AR-09. Oba profily už existují. Vydaný Shell jsem nespouštěl. Srovnání vychází z kódu nad `1043061`. Starší syntetický výřez rozhraní AR-09 (`ar05b-selected-1280-100-light.png`) posloužil jen pro orientaci v rozložení.

Cesty v tabulce vycházejí z [Archivist.Module/UI](../src/Modules/Archivist/Archivist.Module/UI/) a [Archivist.Data](../src/Modules/Archivist/Archivist.Data/). Zkratka AW označuje soubory `ArchivistWorkspace.*.cs`.

| ID | Koncept 1.7.0 | Zachováno v 1.0.0 | Konkrétní ztráta | Zdroj 1.0.0 | Nutná změna |
|---|---|---|---|---|---|
| UX-01 | Přehled, strany a zvlášť editace | Čtecí detail, pás snímků, editor i zoom existují | Detail a editor střídají stejný postranní prostor. Dvě strany se špatně čtou | AW.Gallery, AW.Editing, RecordImageStrip.cs | Nový profil přes pracovní plochu, editor na vyžádání |
| UX-02 | Odznaky podle názvu a stylu | Definice, počty, úpravy | Karta spojuje názvy v tlumený text | GalleryView.cs, CatalogTags.cs, CatalogText.cs | Jeden způsob malování štítků ve všech pohledech |
| UX-03 | Měřítko a galerie s výběrem | Filtry, stránkování, 80–140 % | Základ šířky 186, pás 84 px, i při 140 % pás jen asi 118 px | GalleryView.cs, LocalSettings.cs | Uvolnit šířku detailu, škálovat obraz i mřížku |
| UX-04 | Obálky a vlastní pohled na sbírku (`src/features/collections/view.js`) | Members, Cover, pořadí a změny členství | ManagerView nabízí seznam a zprávu místo obrazového celku | AW.Managing, CatalogCollections.cs | Portfolio a detail nad týmž modelem |
| UX-05 | Vlastní přehled „Hledám“, v galerii také vodoznak WANTED (`src/features/gallery/render.js:245`) | Zdroj, poznámka, jednotlivé i hromadné získání | Rámeček a text Wishlist snadno splynou s katalogem | GalleryView.cs, AW.Managing | Pruh WANTED mimo obraz, získání přímo na kartě |
| UX-06 | Prohlížení a akce podle kontextu | Navigace a příkazy jsou dostupné | Současné lišty detailu, výběru a katalogu ubírají místo obsahu | ArchivistWorkspace.cs, AW.Gallery | Jedna hlavní akce režimu, ostatní do nabídky nebo k výběru |

### Doporučená podoba a ovládání

Osm samostatných SVG ukazuje jednu variantu ve dvou motivech. Jde o návrhy klientské plochy 1280 × 860 při 96 DPI. Ilustrace, rozšířená syntetická data, počty i stav výběru jsou ukázkové. Spodní popis návrhu je pouze součást grafiky.

#### Katalog při 100 a 140 % velikosti karet

![Katalog ve světlém motivu se dvěma vybranými kartami](evidence/heritage-ux/katalog.svg)

![Stejný výběr ve větším měřítku v tmavém motivu](evidence/heritage-ux/zvetseni.svg)

Kliknutí na obraz nebo Enter otevře profil. Zaškrtávací plocha nebo mezerník ovládá výběr. Zachovat přes Shift/Ctrl stávající výběrové postupy, režim seznamu a hromadné akce napříč stránkami. Nabídka ••• sdružuje dosavadní příkazy katalogu. Lišta výběru se objeví při výběru. Posuv v druhém obrázku pokračuje dalším řádkem, uvnitř každého rámu se vždy ukáže celý dokument.

#### Profil a editor

![Profil s oběma stranami, přílohou, místem, poštou a poznámkami](evidence/heritage-ux/profil.svg)

**Doporučuji stránku.** AW.Gallery ponechá zdrojový pohled a jeho GallerySelection naživu. Při vstupu uchová druh pohledu a ID kolekce, dotaz včetně filtrů, řazení, režim, měřítko, množinu vybraných ID, aktuální ID, stránku, první viditelné ID s offsetem a fokus. Šipky v záhlaví profilu procházejí výsledky bez přepsání výběru. Zpět, Alt+← nebo Esc vrací fokus původní kartě a přesný posuv, při změně geometrie zajistí viditelnost ID. Po úpravě mimo filtr nebo získání položky použít nejbližší zbývající kartu, případně prázdný pohled. Motiv ani pouhé čtení nezapisují záznam.

**Alternativa k rozhodnutí** je samostatné okno pro porovnání více záznamů vedle sebe. Zdroj zůstane vidět, ale každé okno potřebuje vlastní fokus, zkratky, životnost obrázků a sladění po změně dat. Stránka používá jeden sled Tab a jeden koncept. Pro detail snímku už existuje `ImageViewerForm` se zoomem, posunem, přizpůsobením a přechodem mezi stranami. Esc nejdřív zavře prohlížeč a vrátí fokus ke snímku.

Líc a rub mají každý 467 × 280. Výběr přílohy přepne obrazovou část na pojmenovanou stranu a ponechá přímý návrat k dvojici. Chybějící soubor má stav „Soubor není dostupný“ jako v katalogu, nepřiřazená strana „Bez snímku“ jako v Hledám. Dokument bez médií dostane jediný nízký blok „Dokument bez snímku“ a hned pod ním dostupné údaje. Zoom je dostupný jen pro načtenou stranu. V ••• zůstanou podle dostupnosti obrázky a vazby, mapa, tisk i další současné akce.

![Explicitní úprava s oddíly a jedním konceptem](evidence/heritage-ux/editor.svg)

Přesunout stávající `RecordEditor` do samostatné plochy. Ponechat typová pole, našeptávání míst a štítků, validaci, přidávání součástí a náhledy pouze ke čtení. Připojování souborů zůstane v detailu uloženého záznamu. Uložit (Ctrl+S) se vrací po úspěšném zápisu a opětovném načtení. Zrušit, Esc po uzavření seznamu i odchod z modulu zachovají existující ochrany CancelEdit, LeaveDraft a ochranu při nejistém výsledku uložení. Chyba neodstraní koncept.

#### Kolekce a otevření člena

![Portfolio se dvěma obálkami, chybějící obálkou a prázdnou kolekcí](evidence/heritage-ux/kolekce.svg)

![Vlastní detail s popisem a nabídkou člena](evidence/heritage-ux/detail.svg)

Nová mřížka obálek čte potvrzený Cover. Nevybranou, nedostupnou nebo nerozhodnutou obálku rozlišit textem, bez automatického přepsání. Prázdný detail nabídne Členství. Pod hlavičkou zobrazit členy v uloženém pořadí stejným GalleryView s vlastním výběrem. Profil člena nabídne „Do kolekce“, další návrat obnoví portfolio. Členství zpřístupní stávající přidání z výběru katalogu a odebrání z kolekce. Kontext jednoho člena použije SetCover, nabídka kolekce úpravu názvu a popisu. Zachovat potvrzení, hlášení ztráty obálky a ochranu nerozhodnutých vazeb.

#### Wishlist v české navigaci „Hledám“

![Hledané exempláře se zdrojem, poznámkou a akcí získání](evidence/heritage-ux/wishlist.svg)

Varianta karty nad IsWishlist. WANTED zůstane jako samostatný stav i v katalogu, kolekci a profilu hledaného exempláře. Zkrácený zdroj a poznámku zpřístupnit celé v profilu. Po potvrzeném získání obnovit všechny pohledy, ponechat zdroj a poznámku. Zachovat hromadnou akci.

#### Existující správa štítků

![Vzhled jedné definice a její použití vedle neutrálních štítků](evidence/heritage-ux/stitky.svg)

ManagerView ponechat pro Štítky. Sdílet v rámci modulu kresbu a měření podle `CatalogIndex.Tags` z `DescribeTags()`. `CatalogItem.TagsOf` čte texty pole beze změny, starý řetězec rozdělí čárkami a ořízne. Styl párovat přesně Ordinal, bez převodu velikosti písmen nebo odstranění diakritiky. Normalizace mezer a oddělovačů v `RecordDraft.SplitTags` patří až vstupu v editoru. Při změně definice obnovit index i vykreslení. Přejmenování včetně sloučení a Vzhled dál používají existující dialogy a kontroly.

„náměstí“ používá skutečný klíč fixture, ⛪, #1b7f79 a #ffffff. „kostel“ a „Litografie“ jsou bez definice. „★ Hory“ ilustruje další syntetickou definici. Použít TagStyle včetně dostupného okraje a stínu, ikona nejvýše dvě runy. Chybějící či neplatný styl má neutrální Raised/Text, při slabém kontrastu zachovat barvu ve vzorku a čitelný název vedle. Karta měří jednu řádku s rezervou pro +N, profil zalomí všechny názvy. Výchozí zobrazení zapnuto. **Mimo doporučený rozsah** zůstává klikací filtr, přepínač viditelnosti a další režimy. HER-UX-05 nemá doloženou další obrazovku.

### Podklady pro nativní provedení

Rozměry níže jsou logické px. Stávající hodnoty a navrženou geometrii rozlišuji. SVG schematicky překreslují logo, artwork, ikony a ovládací prvky. V aplikaci použít originální komponenty.

| Zdroj pod `src/` | Převzaté hodnoty |
|---|---|
| `RadimHub.Shell/MainForm.cs`, `UI/HubHeader.cs` | Horní řádek 52, položka 34, logo 24 od x=18, Domů a aktivní záložka, stavový řádek 34 |
| `Shared/Controls/ModuleSidebar.cs` (ModuleLayoutTokens), `ModuleNavigationItem.cs`, ArchivistWorkspace.cs | Sidebar 232, okraj 14, hlavička 186 včetně ilustrace 112, mezera 8, navigace 42 + 4, ikona 19, vnitřní odstup 12 + 10. Segoe UI 13 pt tučně, základ 10 pt, podtitul 9 pt. Záhlaví obsahu 16/12/16/8 |
| `Shared/Controls/ControlTokens.cs`, `FluentControls.cs`, `FluentSlider.cs` | FluentButton 112 × 36 výchozí, šířka dle textu, pole výšky 36, odsazení 12, rádius 6, fokus 2. Slider výšky 38, dráha 6, poloměr 12 |
| ControlTokens.For v pořadí Canvas / Panel / Raised / Border / Text / Muted | Light `#F4F6FC #FFFFFF #ECF0FA #BDC8DC #18243A #52617C` · Dark `#0B1220 #111B2E #17243D #2A3B5C #F3F5FF #AFBBD3` |
| `Shared/VisualIdentity/ModuleIdentity.cs`, `PostcardArtwork.cs`, UI/ArchivistDialog.cs | Archivist, motiv Postcard, akcent a text Light `#B0452A / #FFFFFF`, Dark `#E9795D / #180C0A`. Barvy ilustrací a uživatelských štítků jsou nezávislé |

**Navržená mřížka.** Z 1048 po odečtení sidebaru rezervovat místo na posuv a okraje (GalleryView Edge 12, Gap 10). Na ukázkové šířce mřížky 992 vyjdou tři karty 324 nebo dvě 491. Pro výběr počtu sloupců použít jako cílové minimum 300 × CardPercent / 100, zaokrouhlit počet dolů, nejméně jeden. Zbytek rovnoměrně rozdělit. Snímek odsazený 12, šířka nejvýš 512, výška 60 % šířky zaokrouhlená na px. Při širší buňce centrovat. V detailu kolekce při výšce 860 zkrátit běžný rám ze 180 na 170 kvůli hlavičce. Vždy proporcionálně vměstnat, žádný ořez. Text s výpustkou má plný přístupný název, Enter, viditelný fokus a oddělené oznámení výběru.

| Návrh | Karta | Rám 100 % DPI | Rám 150 % DPI (zaokrouhlení nahoru) | Hrana cache 100 / 150 |
|---|---|---|---|---|
| Katalog 100 % | 324 × 280 | 300 × 180 | 450 × 270 | 320 / 768 |
| Katalog 140 % | 491 × 380 | 467 × 280 | 701 × 420 | 768 / 768 |
| Obálka | 491 × 338 | 467 × 246 | 701 × 369 | 768 / 768 |
| Detail kolekce 100 % | 324 × 270 | 300 × 170 | 450 × 255 | 320 / 768 |

Při 840 × 600 zůstane vedle sidebaru 608 px. Lišty zalomit, vedlejší příkazy přesunout do dostupné nabídky. Jedna karta na řádek při 100 a 140 %, u běžné omezit obraz na šířku 360, u velké na 512. V profilu pod 760 px dostupné šířky skládat strany a informace pod sebe, editor do jednoho sloupce se stále dostupným uložením. Navigace a obsah se posouvají nezávisle.

**Náhledy.** Podle delší hrany rámu v pixelech zařízení volit stávajících 320 nebo nových 768 (512 × 1,5). Přidat volbu pouze pro obrazové karty. MapView ponechat 320, RecordImageStrip 640. `ThumbnailCache.ComputeKey` už obsahuje v1, katalog, složku, cestu, délku, čas zápisu a maxEdge. `ThumbnailManager.KeyFor` rozlišuje i podpis vloženého média a maxEdge. Neměnit formát, zachovat revalidaci 1500 ms, invalidaci při změně vazeb a zdroje, regeneraci vadných položek a diskový limit 256 MiB.

Zachovat virtualizaci s PageSize 300, poptávat jen viditelné položky a stávající omezené okolí, rušit staré požadavky při změně stránky, filtru, velikosti a DPI. Bitmapa 768² × 4 zabere až 2,25 MiB, 240 takových až 540 MiB. Doporučuji LRU omezit současně 240 položkami a **96 MiB** podle skutečných rozměrů a stride, tedy asi 42 největších čtverců. Při vyřazení uvolnit bitmapu. Limit nezahrnuje dočasné buffery dekodéru.

**Profil.** Dvě vlastní obrazové plochy, samostatný asynchronní požadavek přes `ArchivistImageService.DecodeFileAsync/DecodeEmbeddedAsync` pro každou zobrazenou stranu v cílové hraně 467/701 px, při změně velikosti přepočítat, strop návrhu 1536 px. Nejvýše dvě aktivní dekódování profilu pod stávajícím omezením služby. Dvě držené 32bitové bitmapy do 18 MiB. Detail otevřít až na vyžádání ve stávajícím prohlížeči (limit 4096). Ponechat limity zdrojů a kontrolu cest. Žádné diskové čtení v Paint ani hromadné načítání originálů.

Při přepnutí ihned vyčistit starou stranu, zrušit token a zvýšit generaci. Na vlákně UI převzít výsledek jen při shodě generace, katalogu, ID, strany, zdroje a velikosti a živém pohledu. Opožděný výsledek, nahrazený obraz i zdroje zavřeného profilu deterministicky uvolnit, včetně neúspěšného předání na UI. Nesdílet vlastnictví s LRU.

### Uzavřený rozpočet k odsouhlasení

1. **Funkce a vzhled.** Jedna izolovaná sada 30 záznamů, 4 kolekce včetně prázdné a nedostupné obálky, dva hledané exempláře. Všechny scénáře § 7 včetně více stran, neexistujícího souboru, dokumentu bez snímku, různých tvarů a dlouhých štítků. Navíc ověřit návrat po změně rozměru, přejmenování/sloučení, nezměněný JSON při čtení, neznámé vlastnosti při uložení a chování při chybě zápisu. Dvě série po 20 rychlých změnách během načítání, žádný cizí snímek, po zavření žádná držená profilová bitmapa. Skutečný izolovaný kandidát, sedm obrazovek § 7 v obou motivech při 1280 × 860 a 840 × 600, navíc větší karty a detail snímku. Klávesnice, fokus, čitelnost, chybové stavy, dostupné další DPI. Emulaci evidovat odděleně.
2. **Galerie po změně dekódování.** Jedna shodná sada 3 000 syntetických záznamů s různými skeny pro katalog a kolekci. Na stejném stroji, disku, okně 1280 × 860, Release a 100 % DPI nejprve 1.0.0, pak kandidát. Pro každou velikost 100/140 % a verzi tři dvojice běhů. Studený běh s novou prázdnou testovací cache, teplý opakuje trasu ve stejném procesu. Systémovou cache nečistit. V každém běhu otevřít katalog, projet deset obrazovek, změnit stránku, filtrovat, otevřít záznam a vrátit se, totéž nad kolekcí. Zapsat čas do prvních viditelných snímků, p95 odezvy posuvu, filtr, přechod tam/zpět, diskové bajty, počet a bajty bitmap a špičku privátní paměti nad stavem před otevřením. Návrat a výběr přes hranici 300 ověřit i věcně. U 1.0.0 evidovat panel a filtrovaný katalog jako náhradní cestu, samostatný profil ani galerii kolekce jí nepřisuzovat. Ostrost obou velikostí při 100 % a dostupných 150 % ověřit na stejném vzorku.
3. **Navržená pravidla před měřením.** Zafixovat mediány tří hodnot B pro každou srovnatelnou kombinaci. Kandidát nejvýše 1,5 × B + 250 ms pro otevření a filtr, 1,25 × B + 16 ms pro p95 posuvu. Pro novou galerii kolekce použít jako rozpočet stejnou trasu katalogu 1.0.0 se stejnými členy. Pro nový profil do obou stran použít jako základ otevření stejných dvou stran postupně v prohlížeči 1.0.0, limit 1,5 × B + 250 ms. Návrat do zachované galerie do času teplého filtru B + 100 ms. Medián přírůstku špičky nejvýš B + 128 MiB (96 + 18 MiB a rezerva), samostatně dodržet limity cache po dokončení úklidu. Jde o návrh tolerance na vyšší rozlišení, nikoliv naměřené výsledky. Překročení rozebrat a opravit, změnu limitů znovu schválit.
4. **Hranice.** Jen cílené regrese dotčených cest. 10 000 pouze při doloženém problému škálování a novém souhlasu. Žádná skutečná migrace, NAS, fyzický tisk ani opakování nedotčených kvalifikací. Finální regrese dle AGENTS.md patří do zvlášť schváleného rozpočtu vydání.

**Odhad zbývající čisté práce** je 8–10 h HER-UX-03, 5–7 h HER-UX-04 a 3–4 h HER-UX-06, celkem **16–21 h** bez čekání, mimořádných oprav a vydání. Největší rizika jsou návrat po změně výsledků, opožděné dekódování a paměť. Přijetí vyžaduje prakticky použitelný nativní kandidát podle schválených vizuálů, splněné scénáře a limity, integritu podle § 6, nezávislé review a Radimovo vyzkoušení. Zachovat JSON, Archivist ID, neznámá pole, vazby, názvy a umístění originálů, R1–R5, Backup V2 a obnovu. Bez změn ostatních modulů, sdíleného UI, schématu či technologického základu.

## 11. Stav předání

Radim po nezávislém review schválil stránku profilu, osm vizuálů a rozsah § 4, 6, 7 a 10 pro HER-UX-03, 04 a 06. Samostatné checkpointy a push jen na feature větev. HER-UX-05, klikací filtr a skrývání štítků mimo rozsah. Zastavit u izolovaného kandidáta před nezávislým review, praktickým vyzkoušením, merge a vydáním. Bez zvýšení verzí.

Upřesnění review jsou závazná. (1) Lišta výběru a stránek má vlastní prostor mimo posuvný obsah. (2) Hledám sdílí měřítko galerie i u kompaktních karet. (3) Ověřit běžné i dvourunové ikony a náhradu nedostupných znaků v nativním UI. (4) Ověřit přeskládání skutečného profilu, editoru a lišt při 840 × 600.

HER-UX-01/02 dokončeno v `426bcd4`. **HER-UX-03** — katalog s vlastní lištou pod viewportem, stránka profilu, režim editoru, náhledy 320/768 a rozpočet LRU. Původní Release modulu z čistých zdrojů 426bcd4 uložen lokálně v `artifacts/heritage-ux/base` pro srovnání. Beze změny datových kontraktů.

- PASS Release testovacího hostitele (7,96 s, bez varování), HER-UX-03 na syntetické sadě 30 exemplářů (obě velikosti, výběr, návrat, poslední karta, další strana, zrušení editoru). PASS cíleně AR-05A-02 filtry, AR-05A-03 pět typů, validace a ukládání, AR-05A-03 selhání zápisu včetně konfliktu. Test typů původně klikal na neviditelné Upravit. Doplněn skutečný vstup Enter a návrat, datové kontroly zachovány. Kontrola návratu nejprve porovnávala výšku včetně dočasné zprávy o importu, kterou otevření editoru odstranilo. Zprávu nyní před měřením zavíráme, kontrola celé kotvy zachována.
- Vizuálně zkontrolovány nativní snímky `artifacts/heritage-ux/native/her-{gallery,large,profile,editor}-{1280,840}.png`, světlé běžné a tmavé malé okno. Opraven duplicitní pás a malé okno editoru. Oproti SVG je výběr stran v rozbalovacím poli, kompletní čtecí výpis pod souhrnem a pevné Uložit/Zrušit dole.
- Checkpoint HER-UX-03 `b76c11582e12976ddb018611af0123c8807d6167` ověřen na originu.

**HER-UX-04** — portfolio využívá vyhledávání správce a vlastní obálky. Detail používá pořadí Members, vlastní hlavičku, Členství a nabídku člena pravým tlačítkem či Shift+F10. V hlavičce je místo opakovaného obrázku ID titulního záznamu. Hledám sdílí obě velikosti, zdroj, poznámku i získání. Štítky používají Ordinal, systémové vykreslení textu, čitelný kontrast a neutrální náhradu pro privátní, nepřiřazené a řídicí znaky. Dostupnost ostatních glyfů závisí na instalovaných fontech.

- PASS Release 7,11 s. HER-UX-04 ve skutečném Shellu při 1280 × 860 Light a 840 × 600 Dark, viz `native/her-{portfolio,members,wanted,compact,styles}-*.png`. Vizuálně ověřeny obálky, členové, návrat, kompaktní i velké WANTED, ⛪ a ★✿. Opraveno překreslení ostatních řádků definic při malování jedné položky.
- PASS cíleně AR-05B kolekce a titulní člen, nerozhodnuté vazby, Wishlist včetně zdroje, hromadné změny, přejmenování/sloučení a vzhled. AR-05A-04 odmítnutí i potvrzení smazání PASS. Staré ovládání skrytých tlačítek ve scénářích odstranění a kolekcí bylo po změně navigace nedostupné. Ověření nyní používá Delete, vstup do profilu a nabídku obálky, kontroluje uložené pořadí i datové dopady.
- Checkpoint HER-UX-04 `2d76f09055b953539ae984f3458ad60d201e4527` ověřen na originu.

**HER-UX-06 (kvalifikace, 3 000 záznamů vs. 1.0.0 a izolovaný kandidát) — HOTOVO.**

#### 1. Splnění čtyř připomínek review
1. **Spodní lišta mimo viewport:** V `GalleryView` má stránkovací a výběrová lišta vlastní prostor mimo posuvný obsah; ověřeno v katalogu, detailu kolekce i Hledám pro 100 % a 140 % v obou velikostech okna (poslední kartu lze celou odsunout nad lištu).
2. **Hledám (Wishlist) sdílí měřítko galerie:** Ověřeno jak při 140 % (`her-wanted-*.png`), tak v kompaktnějším režimu 100 % (`her-compact-*.png`) včetně `WANTED` mimo snímek, zdroje a poznámky.
3. **Nativní vykreslení ikon štítků ve WinForms:** Ověřeny běžné (`⛪`), dvourunové (`★✿`) i nedefinované/fallback (`• Vzorov`, `kostel`, `Litografie`) znaky v `her-gallery-*`, `her-profile-*` a `her-styles-*` s čitelným kontrastem.
4. **Adaptivní rozložení 840 × 600:** Ověřeno na skutečných nativních snímcích kandidáta (`her-*-840-{Light,Dark}.png`): jedna karta na řádek, profil skládá líc a rub pod sebe (`her-reverse-840-*`), editor jednosloupcový se stále viditelným `Uložit`/`Zrušit` (`her-editor-840-*`).

#### 2. Funkční, vizuální a kandidátní ověření (Release `win-x64`)
- **Build `RadimHub.Tests` (Release):** **PASS** (0 varování, 0 chyb).
- **Cílené regrese `HER-UX-03`, `HER-UX-04`, `AR-05A/05B`:** **PASS** (viz výše + opakované ověření nad finálním stavem HER-UX-06).
- **Skutečný izolovaný kandidát (`artifacts/heritage-ux/candidate/RadimHub.Shell.exe`, spouštěč `artifacts/heritage-ux/run-candidate.cmd`):**
  - Odmítnutí bez `RADIMHUB_AR09_ROOT`: **`ExitCode = 64`** (**PASS**).
  - Běh 1 (`published/turn-6.txt`): **PASS** — všech 7 hlavních obrazovek v Light i Dark při `1280 × 860` a `840 × 600` (36 nativních snímků v `artifacts/heritage-ux/published/`), větší karty (`322 × 279` @ 100 %, `488 × 378` @ 140 %), detail snímku `ImageViewerForm` (`her-viewer.png`), chybějící/nepřiřazená média (`her-missing-P000006.png`, `her-missing-P000007.png`), 2 × 20 rychlých přepnutí během načítání profilu bez cizího snímku a s `0` drženými profilovými bitmapami po zavření, nezměněný `catalog.json` při čtení, zachování neznámého pole `extraField` po uložení.
  - Běh 2 / restart (`published/turn-7.txt`): **PASS** — restart kandidáta ověřil trvalé uložení i zachování neznámého pole a `.candidate.lock` v `artifacts/heritage-ux/data`.
  - Vizuální kontrola reprezentativních snímků provedena přímo nad skutečnými PNG kandidáta (`her-gallery-1280-Light`, `her-large-1280-Dark`, `her-profile-1280-Dark`, `her-editor-840-Light`, `her-portfolio-1280-Light`, `her-members-1280-Light`, `her-wanted-840-Dark`, `her-styles-1280-Dark`).

#### 3. Reprezentativní výkon (3 000 syntetických záznamů, Release `win-x64`, `1280 × 860`, 100 % DPI, medián 3 běhů)

Základ 1.0.0 měřen na čisté sestavě `426bcd4` (`artifacts/heritage-ux/base`); u 1.0.0 odpovídá `profile` postupnému otevření obou stran v `ImageViewerForm` a `collection` otevření téže kolekce ve filtrovaném katalogu.

| Scénář | Metrika | Základ 1.0.0 (B) | Limit § 10 | Kandidát | Stav |
|---|---|---:|---:|---:|---|
| **100 % studená** | Otevření / filtr (ms) | 443,31 / 300,97 | 914,97 / 701,46 | **209,35 / 184,10** | **PASS** |
| | Posuv p95 / kolekce p95 (ms) | 19,18 / 16,30 | 39,98 / 36,38 | **18,45 / 23,23** | **PASS** |
| | Profil obě strany / kolekce (ms) | 236,47 / 158,82 | 604,71 / 488,23 | **141,96 / 264,63** | **PASS** |
| | Špička priv. paměti (MiB) / LRU | 44,02 / 71 bm (21,5 MiB) | ≤ 172,02 / ≤ 240 bm, 96 MiB | **53,68 / 146 bm (36,2 MiB)** | **PASS** |
| **100 % teplá** | Otevření / filtr / návrat (ms) | 100,41 / 108,98 / — | 400,62 / 413,47 / 208,98 | **84,51 / 125,43 / 152,86** | **PASS** |
| | Posuv p95 / kolekce p95 (ms) | 17,27 / 11,80 | 37,59 / 30,75 | **24,67 / 24,30** | **PASS** |
| | Profil / kolekce (ms) | 229,44 / 153,47 | 594,16 / 480,21 | **147,61 / 146,93** | **PASS** |
| | Špička priv. paměti (MiB) | 5,61 | ≤ 133,61 | **1,18** | **PASS** |
| **140 % studená** | Otevření / filtr (ms) | 368,66 / 295,34 | 802,99 / 693,01 | **347,98 / 216,11** | **PASS** |
| | Posuv p95 / kolekce p95 (ms) | 16,48 / 11,17 | 36,60 / 29,96 | **12,61 / 12,56** | **PASS** |
| | Profil obě strany / kolekce (ms) | 222,29 / 155,45 | 583,44 / 483,18 | **148,89 / 394,89** | **PASS** |
| | Špička priv. paměti (MiB) / LRU | 41,68 / 63 bm (19,5 MiB) | ≤ 169,68 / ≤ 240 bm, 96 MiB | **157,01 / 66 bm (94,3 MiB)** | **PASS** |
| **140 % teplá** | Otevření / filtr / návrat (ms) | 99,07 / 105,21 / — | 398,61 / 407,82 / 205,21 | **78,28 / 104,15 / 121,70** | **PASS** |
| | Posuv p95 / kolekce p95 (ms) | 11,82 / 11,23 | 30,78 / 30,04 | **21,42 / 18,66** | **PASS** |
| | Profil / kolekce (ms) | 220,76 / 148,50 | 581,14 / 472,75 | **133,01 / 142,02** | **PASS** |
| | Špička priv. paměti (MiB) | 7,59 | ≤ 135,59 | **5,54** | **PASS** |

Disková cache: `1,11 MiB` (100 %) a `1,55 MiB` (140 %) z limitu `256 MiB`. Výběr přes hranici 300 položek ověřen v každém běhu (`selection across page boundary`).

#### 4. Neprovedené, převzaté a mimo rozsah
- **HER-UX-05**, klikací filtr štítků, skrývání štítků, redesign statistik/mapy/tisku/nastavení: **MIMO ROZSAH**.
- **Fyzické 150 % DPI** (zařízení běželo na 96 DPI / 100 %): **NOT RUN** (100 % DPI a 768 px hrana pro 140 % ověřeny nativně).
- **10 000 záznamů**, ostrý katalog, skutečný NAS, fyzický tisk a plošná regrese celého RadimHubu: **NOT RUN** (dle § 10 / AGENTS.md až před samostatně schváleným vydáním 1.1.0; nedotčené části Backup V2/Mapy/Tisku/Statistik převzaty z 1.0.0).
- **Známé odchylky od SVG maket:** Výběr příloh/stran v profilu je v rozbalovacím poli místo řady tlačítek; pod souhrnem profilu je zachován úplný čtecí výpis; tlačítka `Uložit`/`Zrušit` v editoru jsou pevně ukotvena dole; v hlavičce detailu kolekce je ID titulního záznamu místo opakovaného náhledu.
- **Reprodukovatelnost důkazů (mimo Git):** `artifacts/heritage-ux/published/*.png` (36 snímků), `artifacts/heritage-ux/perf/{base,modern,large}.json` a `her-{before,after}-{100,140}.png`, spouštěč kandidáta `artifacts/heritage-ux/run-candidate.cmd`.

#### 5. Autorský verdikt
**GO pro nezávislé review a Radimovo praktické vyzkoušení izolovaného kandidáta `artifacts/heritage-ux/run-candidate.cmd`.** Práce je zastavena před merge do `main`, zvýšením verze na `1.1.0` a produkční publikací.

---

### HER-UX-REVIEW-FIX (cílené opravy po statickém review a autorská kontrola diffu)

Výchozí stav: větev `feature/heritage-modernization`, checkpoint `0f37d6021519cfc0bd091189c581d53d3ad3b768`, základ `main` `1043061`.

#### 1. Stav nálezů RV-01 až RV-03

| Nález | Stav | Příčina | Oprava | Dotčené soubory a testy |
|---|---|---|---|---|
| **RV-01 – Kontext profilu po editaci** | **CONFIRMED / FIXED** | V `ShowResults()` bylo `_aside` nastaveno jen při `!_paneOpen`; při uložení z otevřeného profilu záznamu, který přestal odpovídat filtru, spadlo `_aside` na `null` a profil tiše přepnul na jiný záznam (`_selection.Current`), navíc se nezobrazilo upozornění o skrytí filtrem (`if (_aside != null)`). V `CloseEditor()` přepsalo zrušení nového konceptu (`id == null`) platné `_aside` na `null`. V `Ask()` nulovalo `_aside` i při otevřeném profilu. | V `ShowResults()` při `_paneOpen` zachováváme `goTo ?? _aside`, pokud záznam stále existuje v `_index`, a při `ShownEntry == null` profil čistě zavřeme. V `SaveDraft()` zobrazujeme upozornění dle `_selection.IndexOf(done.Id) < 0`. V `CloseEditor()` zachováváme platné `_aside` při zrušení nového konceptu. V `Ask()` nulujeme `_aside` jen při `!_paneOpen`. | `ArchivistWorkspace.Gallery.cs`, `ArchivistWorkspace.Editing.cs`; test `HER-UX-RV-01` (**PASS**). |
| **RV-02 – Navigace mimo výsledky** | **CONFIRMED / FIXED** *(obranná kontrola)* | V `Browse(int delta)` se počítalo `int next = _selection.IndexOf(ShownEntry?.Id) + delta;` bez kontroly `at < 0`. Při `at == -1` by přímé volání `Browse(+1)` skočilo na `Results[0]`. Tlačítka `ProfilePrevious` a `ProfileNext` jsou už v `RefreshProfile()` při `at < 0` zakázaná, takže přes UI tlačítka nebyla cesta dosažitelná; šlo o chybějící obrannou kontrolu pro přímé/budoucí volající. | Doplněna explicitní kontrola `int at = _selection.IndexOf(ShownEntry?.Id); if (at < 0) return;` před výpočtem `next`. | `ArchivistWorkspace.Gallery.cs`; test `HER-UX-RV-02` (**PASS**). |
| **RV-03 – Kontext kolekce** | **CONFIRMED / FIXED** | `LeaveCollection()` předávalo do `ShowResults()` uložené `_catalogResults` bez přepočtu vůči aktuálnímu `_index` a `_query`, nečistilo `_catalogCurrent` a mohlo předat smazané `_catalogCurrent` jako `goTo` (únik neexistujícího ID do `_aside`). Při přepnutí katalogu (`!same` v `ShowCatalog()`) se navíc nečistily `_catalogCurrent`, `_aside` a `_origin`. Chyběl úklid `_collectionId`, pokud otevřená kolekce přestala existovat. | `LeaveCollection()` přepočítává čerstvé výsledky přes `_index.Search.Run(_query)`, ověřuje existenci `_catalogCurrent` v čerstvých výsledcích a vždy nuluje `_catalogCurrent = null`. `ShowResults()` uklízí neexistující `_collectionId`. `ShowCatalog(!same)` nuluje `_catalogCurrent`, `_aside` a `_origin`. `PickCollection()` předvybírá otevřenou `Collection?.Id`. | `ArchivistWorkspace.Collections.cs`, `ArchivistWorkspace.Gallery.cs`, `ArchivistWorkspace.cs`, `ArchivistWorkspace.Managing.cs`; test `HER-UX-RV-03` (**PASS**). |

#### 2. Doplňková autorská kontrola celého diffu (`1043061..HEAD`)

*(Autorská kontrola, nenahrazuje nezávislé review.)*

- **Životní cyklus bitmap a rušení asynchronních požadavků:** `RecordProfile` (generační čítač, zrušení `_pending`, deterministický `Dispose` v `Release()` i `finally` v `LoadSide`), `ThumbnailManager` (LRU 240 / 96 MiB dle skutečných rozměrů, `Dispose` vyřazených/zrušených bitmap, dekódování mimo `Paint`), `GalleryView._redraw.Dispose()` — bez zjištěných vad.
- **Přepínání katalogů:** nalezen a opraven chybějící reset `_catalogCurrent`, `_aside` a `_origin` v `ShowCatalog(!same)` (`ArchivistWorkspace.cs`), pokryto testem `HER-UX-RV-03`.
- **Zastaralé aserce v dřívějších testech po HER-UX-03/04:** `ArchivistWorkflowTests.WorkflowLayout()` kontroloval výšku skrytého `ManagerView.Detail` na stránce Kolekce (nahrazeno `CollectionPortfolio`) a `ArchivistImageTests.ImageGalleryViewerAndWorkflow()` předpokládal viditelný boční `_imageStrip` v režimu galerie; obě aserce aktualizovány na schválené chování HER-UX-03/04 bez oslabení datových či funkčních kontrol.

#### 3. Výsledky cíleného ověření (Release `win-x64`)

- **Build `RadimHub.Tests` (Release):** **PASS** (0 varování, 0 chyb).
- **`--archivist --only=HER-UX`:** **6/6 PASS** (`HER-UX-RV-01`, `HER-UX-RV-02`, `HER-UX-RV-03`, `HER-UX-06-DPI`, `HER-UX-04`, `HER-UX-03`).
- **`--archivist --only=AR-05A-03` (editor, koncepty, neobvyklé záznamy, selhání zápisu):** **5/5 PASS**.
- **`--archivist --only=AR-05A-04` (mazání):** **1/1 PASS**.
- **`--archivist --only=AR-05B` (kolekce, Wishlist, hromadné úpravy, koncepty, štítky, místa, součásti/strany, rozvržení):** **9/9 PASS**.
- **`--archivist --only=AR-06A: gallery thumbnails` (náhledy, líc/rub, prohlížeč, zakládání z obrázků, diagnostika, R3, ochrana konceptu):** **1/1 PASS**.
- **Výkon 3 000 záznamů a 36 vizuálních snímků:** **PŘEVZATO z HER-UX-06 (`0f37d60`)** — opravy nemění obrazovou vrstvu, dekódování, cache, vykreslování ani rozložení obrazovek.
- **Fyzické 150 % DPI, 10 000 záznamů, plošná regrese, ostrý katalog / NAS:** **NOT RUN** (mimo rozpočet opravné etapy).

#### 4. Izolovaný kandidát (`artifacts/heritage-ux/candidate/RadimHub.Shell.exe`)

- Přestaven v Release `win-x64` s `-p:ArchivistCandidate=true -p:ArchivistCandidateRoot=D:\Projects\RadimHub\artifacts\heritage-ux\data`, spouštěč `artifacts/heritage-ux/run-candidate.cmd` zachován.
- Odmítnutí bez `RADIMHUB_AR09_ROOT`: **`ExitCode = 64`** (**PASS**).
- Start #1 s izolovaným profilem: okno `RadimNexus · Heritage AR-09 · izolovaný profil`, `.candidate.lock` ověřen, čisté ukončení **`ExitCode = 0`** (**PASS**).
- Restart #2 s izolovaným profilem: `.candidate.lock` ověřen, čisté ukončení **`ExitCode = 0`** (**PASS**).

#### 5. Vydání Heritage 1.1.0 (21. 12. 2026)
- Schváleno uživatelem k plnému vydání `1.1.0` do `main` a publikaci do `artifacts/current/`.
- Zvýšena pouze verze dotčené komponenty `RadimHub.Archivist` (`1.0.0` → `1.1.0`, `Shell 0.15.0` a `Archivist.Data` beze změny), aktualizován `src/Modules/Archivist/CHANGELOG.md`, `docs/INDEX.md` a `docs/ROADMAP.md`.
