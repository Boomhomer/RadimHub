# RH-066 – RadimNexus

Pracovní větev `feature/radimnexus`, založená z `origin/main` `66cf0b1` (RH-050 uzavřená, RH-067 evidována jako kandidát).
Commit a push této větve jsou pro etapu schválené. Merge do `main` schválil uživatel 7. 12. 2026 po RN-05.

## Schválené zadání (6. 12. 2026)

Cílem je nová vizuální identita, nové zobrazované názvy a postupná modernizace Shellu. Zachovává se stávající
architektura, funkčnost a kompatibilita uživatelských dat.

### Předávací bloky

| Blok | Náplň | Stav |
| --- | --- | --- |
| RN-01 | Rebranding, grafické podklady a placeholdery budoucích modulů | Implementováno (`b2b4b0c`) |
| RN-02 | Modernizace headeru a navigace | Implementováno (`aac7ca4`, předání `33a73c9`) |
| RN-02.1 | Dynamické záložky otevřených modulů | Implementováno 6. 12. 2026 |
| RN-03 | Modernizace domovské obrazovky včetně velkých aktuálních hodin a data (Command Center) | Implementováno 6. 12. 2026 |
| RN-03.1 | Adaptive Workspace & Dashboard: čtyři režimy Domů, dashboard, hodiny vpravo dole, volba v Nastavení (rozšířené zadání; základ adaptivního rozložení `be4eb6c`) | Implementováno 6. 12. 2026, čeká na vizuální převzetí |
| RN-04 | Release Qualification: nálezy review, R2, verzování, dokumentace, regrese a finální sestavení | Implementováno 7. 12. 2026, čeká na nezávislé review a schválení vydání |
| RN-05 | Kompas Pathfinderu a jednotné pozadí pracovních ploch modulů | Hotovo 7. 12. 2026, v `main` (`0ee7cda`) |
| RN-06 | Final Closure: verze aktivního modulu ve stavové liště, závěrečné review, roadmapa ADX, kvalifikace a merge | Hotovo 7. 12. 2026, RH-066 uzavřeno |

Po dokončení RN-01 se práce zastaví a předloží se výsledky. Další blok se nezahajuje automaticky.

### Schválené zobrazované názvy

| Dosavadní název | Nový zobrazovaný název | Technické ID (beze změny) |
| --- | --- | --- |
| RadimHub | RadimNexus | `RadimHub.*` assemblies, `RadimHub.Shell.exe`, `%LOCALAPPDATA%\RadimHub` |
| Rozcestník | Pathfinder | `Rozcestnik` |
| Image Converter | Prism | `ImageConverter` |
| XML Feed Explorer | Synapse | `XmlFeedExplorer` |
| Kalendář / Calendar | Calendar | `Kalendar` |
| PDF Converter | Scribe | budoucí modul, předběžné ID `PdfConverter` |
| Archive Tool | Singularity | budoucí modul, předběžné ID `ArchiveTool` |
| Kontakty | AddressBook | budoucí modul, předběžné ID `AddressBook` |
| Myšlenkové mapy | Mastermind | budoucí modul, předběžné ID `Mastermind` |

### Požadavky RN-01

1. **Grafické podklady.** Dodané podklady jsou autoritativní. Originály se ukládají beze změny. Produkční prostředky
   využívají existující umístění `assets/branding` a mechanismus vložených prostředků Shellu, bez paralelní infrastruktury.
   Geometrie, typografie, proporce a barevnost se zachovávají; grafika se nepřekresluje ani nepřegenerovává.
   Pro Windows a WinForms se použije PNG a vícevelikostní ICO s ověřenou průhledností, kvalitou a škálováním.
   Prostředky musí být dostupné v portable distribuci.
   Referenční obrázek nové podoby Shellu se ukládá jako podklad pro RN-02 a RN-03, nikoli jako pokyn k redesignu.
2. **Rebranding.** Konzistentní zobrazované názvy v titulku okna, headeru, domovské obrazovce, kartách, nadpisech modulů,
   nastavení, dialozích a hlášeních, v informacích o aplikaci a o verzích. Rozlišovat zobrazované názvy od technických
   identifikátorů, žádná slepá globální náhrada.
3. **Ikona a logo.** Ikona RadimNexus v EXE, hlavním okně, hlavním panelu, Alt+Tab a Průzkumníku. Horizontální logo ve
   stávajícím headeru, varianta pro světlý a tmavý motiv, bez deformace, ořezu a náhrady textem jiného fontu, se správnou
   správou životního cyklu. Rozsáhlejší změna rozložení headeru patří do RN-02.
4. **Existující moduly.** Pathfinder, Prism, Synapse a Calendar zůstávají plně funkční včetně artworku, nastavení, profilů,
   dat a společných služeb. Mění se jen nezbytné zobrazované názvy.
5. **Placeholdery budoucích modulů.** Scribe (PDF dokumenty), Singularity (archivy), AddressBook (kontakty, osoby,
   organizace) a Mastermind (myšlenkové mapy) na domovské obrazovce. Standard modulových karet, schválený název, stručný
   český popis, decentní označení „Připravujeme“, vizuální odlišení bez plošného zašednutí, oba motivy, DPI. Nelze je
   spustit, nevyvolávají chyby ani úlohy, nenarušují navigaci, klávesnici ani registraci a jsou snadno nahraditelné.
   Bez samostatných projektů, falešných modulů, úložišť, profilů, zálohovacích kontraktů a závislostí. Chybějící artwork
   nahrazuje decentní dočasná grafika podle designového standardu, která není finálním artworkem. Disk Explorer (RH-067)
   se nepřidává.
6. **Technická identita a kompatibilita.** Beze změny zůstávají název repozitáře, solution, projekty, assemblies,
   namespaces, ID modulů a registrací, datové adresáře, konfigurační soubory, schémata, SQLite databáze a katalogy,
   rodiny a ID profilů, formáty a kontrakty záloh a obnovy. Žádný nový prázdný datový adresář, žádné migrace kvůli
   názvům. Portable provoz bez administrátorských oprávnění.
7. **Hranice RN-01.** Bez redesignu Shellu, nového rozložení domovské obrazovky, hodin a data, centra oznámení,
   příkazové palety, nových funkcí přehledu úloh, živého obsahu karet, funkčních budoucích modulů, nesouvisejícího
   refaktoringu a změn architektury bez odůvodnění.
8. **Dokončení.** Aktualizovat tento dokument, roadmapu a dokumentaci vizuální identity, posoudit verzování, zapsat
   změny, testy, vizuální důkazy, omezení a dluh, připravit `artifacts/current`, commit a push `feature/radimnexus`.

### Akceptační kritéria RN-01

| Kritérium | Stav |
| --- | --- |
| Aplikace se prezentuje jako RadimNexus | Splněno: okno, header, O aplikaci, nastavení, dialogy, metadata EXE |
| Zobrazované názvy jsou konzistentní | Splněno, viz „Rebranding“ a výjimky níže |
| Logo a ikona odpovídají dodaným podkladům | Splněno; světlá varianta loga je schváleným odvozením |
| Prostředky jsou v portable sestavení | Splněno: vložené prostředky a nativní ikona EXE, test balíčku bez `assets` |
| Světlý a tmavý motiv | Splněno, snímky obou motivů |
| Grafika při relevantních DPI | Automaticky 100/125/150/200 % pro logo a ICO 16–256 px; fyzický monitor s jiným DPI neověřen |
| Čtyři existující moduly jsou funkční | Splněno podle regresních sad, viz „Testy“ |
| Čtyři neaktivní placeholdery | Splněno |
| Placeholdery nenarušují registraci, navigaci a služby | Splněno, cílený UI test |
| Kompatibilita nastavení, profilů, dat, záloh a obnovy | Splněno: ID, cesty a kontrakty beze změny, testy záloh a obnovy |
| Bez neodůvodněných regresí | Splněno; jedno evidované nesouvisející selhání |
| Změny jsou zdokumentované | Tento dokument, roadmapa, branding, architektura |

### Zadání RN-02 – header a navigace (schváleno 6. 12. 2026)

Navazuje na RN-01 (`b2b4b0c`) ve stejné větvi. Autoritativní vizuální reference je
[shell-reference.svg](evidence/radimnexus/shell-reference.svg); používá se pro proporce, hierarchii a charakter, ne pro
pixelové souřadnice. Symbol a wordmark v referenci nenahrazují schválené logo z RN-01.

1. **Vizuální směr.** Moderní, čistá desktopová aplikace pro Windows: kompaktní horizontální header, jasná hierarchie,
   střídmé barvy, decentní oddělení ploch, konzistentní odstupy, přiměřeně zaoblené prvky. Bez nadměrného zaoblení,
   mobilní estetiky, neonu, skla a dekorativních gradientů.
2. **Header – vlevo.** Schválené horizontální logo ve variantě motivu, beze změny poměru a geometrie. Kompaktní tlačítko
   Domů s jasnou indikací aktivního stavu.
3. **Header – střed.** Prostor pro kontextovou navigaci a budoucí příkazovou paletu RH-017 tak, aby ji šlo doplnit bez
   zásadního přepracování. Žádné nefunkční vyhledávací pole ani falešné ovládací prvky.
4. **Header – vpravo.** Existující systémové akce (přehled úloh, nastavení, informace o aplikaci a další existující) v
   jednotné kompaktní skupině podle skutečné dostupnosti. Jednotné velikosti ikon, aktivní plochy, zarovnání, odstupy,
   tooltipy a stavy hover, pressed, focus a disabled. Žádné nové centrum oznámení ani příkazová paleta; přístup ke všem
   stávajícím systémovým funkcím zůstává.
5. **Navigace.** Domů a funkční moduly Pathfinder, Prism, Synapse a Calendar: jasná indikace aktivního modulu,
   konzistentní vzhled, rychlé přepínání, zachovaný životní cyklus modulů, rozpracovaná práce, kontext a ochrana
   neuložených změn, klávesnice, přiměřené chování při zmenšení okna. Bez paralelní navigační infrastruktury. Budoucí
   moduly zůstávají jen jako neaktivní placeholdery na domovské obrazovce.
6. **Motivy a DPI.** Světlý i tmavý motiv přes existující barvy a sdílené prvky, bez duplicitních implementací motivů.
   Kontrast textu, ikon a stavů; změna motivu za běhu; DPI a změna velikosti okna bez překryvů, ořezů a deformací;
   správný životní cyklus bitmap, ikon a fontů. Nekompatibilní prvky reference se zdokumentují jako odchylka.
7. **Hranice.** Mimo RN-02: nová domovská obrazovka, hodiny a datum (RN-03), rozložení karet, artwork modulů, RH-012,
   RH-017, nové funkce RH-011, RH-061, funkční budoucí moduly a nesouvisející refaktoring. Technická identita, data,
   schémata, profily a kontrakty záloh a obnovy beze změny.
8. **Akceptace.** Header odpovídá směru; logo beze změny; systémové akce dostupné a funkční; navigace mezi všemi moduly;
   jednoznačný aktivní modul; oba motivy bez regresí; konzistentní stavy; klávesnice a fokus; relevantní rozměry a DPI;
   moduly, data a společné služby nenarušené. Vizuální důkazy pro oba motivy, domovskou obrazovku a aktivní modul.
   Známé riziko R2 se nepovažuje automaticky za regresi.
9. **Dokončení.** Aktualizace tohoto dokumentu, roadmapy a relevantní dokumentace, důkazy v `docs/evidence/radimnexus/`,
   ověřovací sestavení v `artifacts/current`, commit a push `feature/radimnexus` (schváleno). Verze se nemění (vydání v
   RN-04). Bez merge do `main`. Po RN-02 zastavit a předložit doporučení pro RN-03.

### Zadání RN-02.1 – dynamické záložky modulů (schváleno 6. 12. 2026)

Na základě uživatelského ověření RN-02 se statické záložky všech modulů mění na dynamické záložky skutečně otevřených
modulů podle vzoru prohlížečů. Navazuje na `33a73c9` ve stejné větvi, využívá stávající infrastrukturu bez druhého
navigačního systému.

1. **Koncepce.** Po spuštění je v navigaci jen Domů. Záložka modulu vzniká jeho otevřením (karta i každá další
   existující cesta, jednotný mechanismus). Platí pro všechny registrované moduly, i budoucí; identitou je ID modulu.
   Jedna záložka na modul, bez duplicit; nová záložka za poslední modulovou.
2. **Domů.** Vždy první, nelze zavřít ani přesunout, bez křížku; návrat domů nezavírá moduly ani neruší práci.
   Placeholdery budoucích modulů nelze otevřít jako záložku.
3. **Přepínání.** Rychlé, bez opakované inicializace; zachovává formuláře, koncepty, výběr, filtry, vyhledávání, pozici,
   probíhající operace a ochranu neuložených změn. Vždy právě jedna aktivní záložka; přepnutí není zavření.
4. **Vzhled.** Stávající header RN-02; záložka má glyf, název a zavírací křížek (i u neaktivních), aktivní je podbarvená,
   s výraznějším textem a akcentem modulu. Samostatné stavy záložky a křížku; klik na křížek modul neaktivuje.
5. **Zavírání.** Každou záložku lze zavřít; zavření neaktivní nemění aktivní. Po zavření aktivní se aktivuje nejbližší
   vlevo, jinak vpravo, jinak Domů. Zavření je skutečná operace životního cyklu otevřeného modulu, ne kosmetické skrytí;
   rozlišuje se skrytí, zavření pracovního kontextu, uvolnění UI, životní cyklus registrovaného modulu a ukončení
   aplikace. Sdílené služby se kvůli záložce nelikvidují. Opětovné otevření je bezpečné.
6. **Neuložené změny a úlohy (kritické).** Využít existující mechanismy modulů (uložit, potvrdit, zahodit); žádný
   univerzální dialog nabízející uložení tam, kde ho modul nepodporuje. Zrušené zavření ponechá záložku i kontext bez
   ztráty dat. Zavření záložky automaticky neukončuje úlohy: může-li úloha bezpečně pokračovat, pokračuje a je vidět
   v přehledu úloh, jinak se zavření zablokuje nebo se nabídne existující způsob dokončení či zrušení. Žádné skryté
   rušení, ztráta výsledků ani přístup k uvolněným objektům.
7. **Drag & Drop.** Přesun modulových záložek, Domů pevně první, jasná indikace cíle, bez zavření či reinicializace,
   aktivní zůstává aktivní, odlišení kliknutí, přetažení a křížku, zrušení přetažení. Pořadí se mezi spuštěními neukládá.
8. **Kontextová nabídka.** Zavřít záložku, Zavřít ostatní záložky, Zavřít všechny modulové záložky; nedostupné akce
   zakázané, Domů nikdy nezavřít. Hromadné zavírání respektuje změny a úlohy, při zrušení se zastaví, zavřené se
   neobnovují.
9. **Klávesnice.** Ctrl+Tab a Ctrl+Shift+Tab cyklicky, Ctrl+W zavře aktivní modulovou záložku (na Domů nic neukončí),
   Ctrl+1 až Ctrl+9 podle pořadí (Domů je první). Zachovat ovládání z RN-02, prověřit konflikty s moduly, dialogy
   a editovatelnými prvky, bez slepého globálního zachytávání. Přístupnost záložek, křížků, nabídky a viditelný fokus.
10. **Rozložení.** Velikosti okna a DPI; logo, systémové akce a prostor pro paletu zůstávají. Nejdřív zmenšit odstupy
    a šířky v bezpečných mezích, aktivní zůstává rozpoznatelná, křížky použitelné; kompaktní overflow (nabídka dalších
    záložek) místo druhého řádku; bez překryvu s obsahem; připraveno na více modulů.
11. **Relace.** Otevřené záložky jsou jen stavem relace: po restartu Domů, bez obnovy a bez nového úložiště; zálohy
    a obnova beze změny. Při ukončení aplikace zůstávají všechny ochrany.
12. **Motivy, DPI, výkon.** Oba motivy, vysoký kontrast, DPI, změna motivu/velikosti/DPI za běhu, všechny stavy, správa
    grafických prostředků, opakované otevírání/přepínání/přesouvání/zavírání bez úniků událostí, časovačů, prostředků
    a instancí. Navigace nesmí zpomalovat.
13. **Hranice.** Mimo: RN-03 (domovská obrazovka, hodiny), vzhled karet, více instancí modulu, obnova záložek po
    restartu, připínání, oddělování do oken, rozdělené zobrazení, RH-017, RH-012, nové funkce TaskService nad nezbytný
    bezpečný životní cyklus, funkční budoucí moduly, nesouvisející refaktoring. Technická identita, data, schémata,
    profily a kontrakty záloh beze změny.
14. **Akceptace a důkazy.** Kritéria podle zadání (dynamický vznik, bez duplicit, zachování práce, zavírání a výběr
    souseda, Domů nezavíratelné, zrušené zavření bez ztráty, úlohy, opětovné otevření, D&D, nabídka a hromadné zavírání,
    zkratky, motivy, DPI, standardní a minimální okno, bez úniků, placeholdery neaktivní). Snímky: jen Domů, jeden modul,
    několik modulů, všechny moduly, kontextová nabídka, kompaktní rozložení, oba motivy.
15. **Dokončení.** Tento dokument, roadmapa, dokumentace životního cyklu záložek a vazby na moduly a TaskService,
    důkazy, testy, omezení, `artifacts/current`, commit a push `feature/radimnexus` (schváleno). Verze beze změny, bez
    merge do `main`; po RN-02.1 zastavit a doporučit postup pro RN-03.

### Zadání RN-03 – Command Center (schváleno 6. 12. 2026)

Modernizace domovské obrazovky podle koncepční reference [shell-reference.svg](evidence/radimnexus/shell-reference.svg)
(ne pixelová předloha). Navazuje na `df041ff`, využívá stávající komponenty a nezavádí paralelní infrastrukturu. Logo,
artworky, header a záložky RN-02.1 zůstávají.

1. **Struktura.** Úvod bez rámu („NÁSTROJE PRO KAŽDÝ DEN“, „Váš pracovní prostor“, „Všechny vaše nástroje na jednom
   místě.“), vpravo velké hodiny s datem, jemný vodorovný oddělovač, sekce „Vaše aplikace“ a pod ní „Připravujeme“.
   Moderní desktopová aplikace Windows: bez mobilního vzhledu, přehnaného zaoblení, neonů, dekorativních přechodů
   a velkých prázdných ploch.
2. **Hodiny.** 24h `HH:mm` bez sekund podle místního času systému, elegantní čitelná typografie bez posunů rozložení.
   Pod nimi datum („Neděle, 6. prosince 2026“) a řádek ISO 8601 týdne a jmenin („49. týden · Svátek má Mikuláš“),
   správně i na přelomu roku. Jmeniny ze stávajících dat a pravidel Calendaru (dny bez jména, přestupný rok), bez
   duplicitního seznamu; pokud Shell nemůže bezpečně záviset na modulu, minimální sdílená komponenta podle
   architektonických pravidel. Chování Calendaru beze změny, bez otevření či inicializace jeho kontextu, bez internetu.
3. **Životní cyklus hodin.** Samostatný ovládací prvek, neblokující UI timer, aktualizace jen při viditelné domovské
   obrazovce a neminimalizovaném okně, okamžité obnovení po návratu. Půlnoc, změna systémového času a časového pásma,
   probuzení ze spánku. Bez zbytečného překreslování a bez úloh TaskService. Uvolnění timeru a odběrů systémových
   událostí. Deterministicky testovatelné (stávající časová abstrakce, je-li vhodná).
4. **Karty modulů.** Kompaktní rodina karet: stávající artwork, název, krátký popis, verze z autoritativního zdroje,
   jemný indikátor otevření (šipka). Popisy: Pathfinder „Pracovní odkazy a cesty.“, Prism „Konverze a úpravy
   obrázků.“, Synapse „XML feedy a produktová data.“, Calendar „Poznámky a plánování.“. Barevné identity beze změny,
   žádné nové ani zjednodušené artworky, schémata z SVG se nekopírují. Celá karta otevírá modul stávající navigací;
   klávesnice, fokus, hover, pressed a přístupnost zůstávají; budoucí moduly automaticky.
5. **Záložky.** Karta otevře novou záložku nebo aktivuje existující, bez duplicit, se stávajícím životním cyklem;
   Domů záložky nezavírá. Všechny funkce a ochrany RN-02.1 zůstávají (zavírání, přetažení, nabídka, overflow, zkratky,
   neuložené změny, běžící práce, souběžné zavření, faulted stav, odmítnutí znovuotevření, pojistka obnovy). Bez přímé
   inicializace modulů a bez druhého registru otevřených modulů.
6. **Připravujeme.** Placeholdery RN-01 (Scribe, Singularity, AddressBook, Mastermind) v samostatné sekci, mohou být
   kompaktnější. Nespustitelné, bez falešných interaktivních prvků, mimo pořadí fokusu, bez záložek. Automatické
   nahrazení registrovaným modulem zůstává. Bez nových projektů, úložišť, profilů a kontraktů záloh; bez Disk Exploreru.
7. **Rozložení.** Čtyři karty v řadě na široké ploše, při menší šířce méně sloupců. Úvod a hodiny se nesmí srazit;
   při úzké ploše kompaktní nebo svislé uspořádání bez překryvu a ořezu. Jen svislé posouvání. Header a stavový řádek
   beze změny funkce a polohy. Žádné pevné souřadnice z SVG; minimum 840×600, DPI, více modulů.
8. **Motivy a prostředky.** Světlý, tmavý, vysoký kontrast, stávající systém motivů a VisualIdentity, změna motivu za
   běhu, zachovaný poměr stran artworků, správa bitmap, písem a timerů, minimum překreslování a alokací, bez nových
   externích závislostí. Logo se nepřekresluje, negeneruje ani nenahrazuje.
9. **Hranice.** Mimo: přizpůsobení rozložení ani odkaz „Upravit rozložení“ bez funkce, RH-012, RH-017, RH-011, živý
   obsah RH-061, funkční budoucí moduly, nové identity modulů, obnova záložek a další rozšíření záložek, RH-068,
   nesouvisející refaktoring. Navigace a životní cyklus RN-02.1 beze změny, pokud to není nezbytné. Technická identita,
   data, schémata, profily a kontrakty záloh a obnovy beze změny.
10. **Testy a důkazy.** Rozsah podle AGENTS.md; akceptace podle zadání (hodiny, timer mimo Domů, otevření a aktivace
    záložky z karty, bez úniků, autoritativní verze, neaktivní placeholdery, motivy, velikosti a DPI, klávesnice,
    ochrany RN-02.1). Snímky: světlý a tmavý motiv, standardní a minimální velikost, relevantní DPI, bez otevřených
    modulů, s několika otevřenými záložkami. Snímky zachycují výhradně aplikaci, nikoli okolní plochu nebo jiné
    aplikace. Odchylky od reference se dokumentují; R2 podle AGENTS.md, nesouvisející dluh se neopravuje.
11. **Dokončení.** Tento dokument, roadmapa a související dokumentace, důkazy v `docs/evidence/radimnexus/`, testy,
    omezení a dluh, `artifacts/current`, commit a push `feature/radimnexus` (schváleno). Čísla verzí se nemění
    (verzování včetně Contracts a Core v RN-04), bez merge do `main`. Po RN-03 zastavit, předložit výsledky
    a doporučení pro RN-04; kvalifikace a vydání nepokračují automaticky.

### Zadání RN-03.1 – Adaptive Workspace & Dashboard (schváleno 6. 12. 2026)

Nahrazuje předchozí zadání RN-03.1 „Adaptive Home Layout“. Jeho implementace (`be4eb6c`: adaptivní pravidla
`LayoutFor`, oprava P3-01, plný název 17. 11.) je kompatibilní a slouží jako základ (RN-03.1A/B). Cílem je moderní,
elegantní a adaptivní desktopové pracovní prostředí, které kombinuje přístup k modulům s užitečnými informacemi
dashboardu: pohodlí uživatele, efektivní využití plochy, uživatelská volba rozložení, konzistentní identita, sdílená
architektura, nízká spotřeba prostředků, zachovaná bezpečnost a stabilita.

1. **Čtyři volitelné režimy Domů.** Classic Grid (výchozí), Dashboard Workspace, Application Dock, Editorial Workspace.
   Všechny používají stejnou autoritativní vrstvu dat (moduly, názvy, popisy, verze, artworky, placeholdery, hodiny
   a kalendářní data, data dashboardu, navigační akce, motivy, přístupnost, bezpečnostní mechanismy) a existující
   navigaci. Liší se prezentací a uspořádáním, ne vlastní logikou. Žádné čtyři časovače hodin ani čtyři mechanismy
   načítání stejných dat; žádná druhá infrastruktura nastavení, navigace nebo životního cyklu modulů.
2. **Vizuální směr.** Profesionální desktopové prostředí pro Windows: čisté linie, moderní typografie, decentní akcenty,
   negativní prostor, přirozená hierarchie, jemné oddělovače, konzistentní odstupy, dostatečná informační hustota. Bez
   mobilního vzhledu, nadbytku rámečků, přehnaného zaoblení, obřích dlaždic, neonu, zbytečných gradientů a umělého
   zaplňování. Režimy musí být skutečně vizuálně odlišné. Logo a artworky modulů zůstávají.
3. **Hodiny v pravém dolním rohu** ve všech režimech: `HH:mm`, české datum s dnem, ISO týden, jmeniny a název státního
   nebo jiného svátku (oba údaje současně, dlouhý název smí mít vlastní řádek). Orientačně čas 80–110, datum 18–24,
   doplňky 14–18 logických px; lehký řez pro čas. Zarovnání doprava, konzistentní odstupy od okraje a stavové lišty,
   bez překryvu obsahu a stavové lišty, bez dekorativní karty; součást adaptivního rozložení, ne překryvný panel. Při
   nedostatku místa smí hodiny následovat za obsahem. Zachovat `HubClock` a `TimeProvider`, běh jen na viditelném Domů
   v neminimalizovaném okně, žádné duplicitní časovače při přepnutí režimu, obnovení po návratu na Domů, změna času,
   pásma, půlnoc a probuzení; běžná minuta nepřepočítá rozložení, změna data, jmenin nebo svátku podle potřeby ano
   (P3-01).
4. **Classic Grid.** Výchozí pro nové i stávající uživatele: úvod nahoře, adaptivní mřížka funkčních modulů (artwork,
   název, popis, verze, barevná identita, indikace otevření), méně výrazná sekce Připravujeme, hodiny vpravo dole. Bez
   `MaxWidth = 1160`; adaptivní šířka, výška, artworky, typografie, mezery a sloupce; čtyři moduly v jedné řadě, pokud to
   jde; zalamování pro více modulů; žádné přerostlé dlaždice. Nemusí zobrazovat panely dashboardu.
5. **Dashboard Workspace.** Vlevo svislý aplikační panel (vodorovné položky s ikonou nebo zmenšeným artworkem, názvem,
   popisem, akcentem a indikací otevření; Připravujeme pod nimi); je součástí Domů, ne trvalou navigací v modulech.
   Vpravo dominantní dashboard s otevřenými sekcemi, jemnými oddělovači a kompaktními řádky (stav aplikace, úlohy,
   kalendář, stav XML feedů, zálohování, další schválené informace); hodiny vpravo dole. Při malé šířce kompaktní
   uspořádání.
6. **Application Dock.** Dominantní dashboard s větší typografií a otevřeným prostorem (ne mřížka karet) a kompaktní
   vodorovný pás aplikací vlevo nebo uprostřed dole (ikona nebo zmenšený artwork, název, akcent, tooltip s popisem
   a verzí). Placeholdery oddělené a neinteraktivní. Dock zvládá více modulů, klávesnici, otevře všechny moduly,
   přizpůsobí se oknu, názvy zůstávají čitelné; místo pro hodiny vpravo dole, jinak víceřádkové rozložení bez
   překryvu. Žádná kopie macOS docku se zvětšováním.
7. **Editorial Workspace.** Maximálně minimalistický, typografický: výrazný nadpis, otevřený prostor, minimum karet,
   tenké oddělovače, jemné akcenty. Aplikace jako elegantní seznam (název, popis, decentní glyf nebo akcent, verze,
   šipka); identita existujícími prostředky, bez nových ikon. Přehled v otevřených typografických sekcích. Dva sloupce
   (aplikace vlevo, přehled vpravo), hodiny vpravo dole. Nejméně závislý na kartách a dlaždicích.
8. **Sdílená infrastruktura dashboardu** se skutečnými daty z existujících služeb; režimy sdílejí data. Stav aplikace
   (stav Shellu, počet modulů, otevřené moduly, úlohy, chyby úloh) bez druhé evidence `TaskService`. Úlohy (počet,
   probíhající úloha, průběh, poslední stav nebo chyba) s přechodem do existujícího přehledu úloh. Calendar (dnešní
   a nejbližší poznámky, omezený počet) přes existující bezpečné čtení bez otevření kontextu modulu a bez záložky.
   Synapse (počet feedů, poslední stav aktualizací, chyby) jen přes existující bezpečné rozhraní, bez otevření
   katalogu, velkých feedů, síťových požadavků a aktualizací. Pathfinder (oblíbené odkazy) jen pokud lze číst bez
   inicializace kontextu; `links.json` beze změny, bez RH-068. Zálohování (stav automatického zálohování, poslední
   ověřená záloha, chyba) bez druhého plánovače a bez spouštění záloh. Žádná fiktivní data; rozlišit prázdný stav,
   načítání, nedostupný zdroj, chybu a neaktuální data. Co nejde bezpečně získat, se vynechá a zdokumentuje s návrhem
   budoucí integrace. Zásadní změny enginů nejsou součástí RN-03.1.
9. **Výkon.** Události a snapshoty místo agresivního pollingu, žádná inicializace nespuštěných modulů, čtení mimo UI
   vlákno, aktualizace jen zobrazených údajů, zastavení při skrytí Domů a omezení při minimalizaci, žádné duplicitní
   odběry při změně režimu, uvolňování prostředků, respektování bran zápisu, zámků a životního cyklu služeb; bezpečné
   chování při záloze, obnově, ukončení a nedostupnosti dat; pravidla RH-050 a RN-02.1 beze změny.
10. **Nastavení.** Volba v existujícím Nastavení Shellu (Vzhled › Domovská obrazovka): čtyři režimy s názvem, českým
    popisem, malým náhledem a jednoznačnou indikací výběru; náhledy skutečně ukazují rozdíly, bez živých instancí Domů.
    Bez restartu, podle existujícího mechanismu aplikování; zachovat pravidla ukládání a konceptů; přepnutí nezavře
    záložky, neukončí úlohy a neztratí práci modulů.
11. **Persistence.** Součást nastavení Shellu se stabilním technickým ID (`classic-grid`, `dashboard-workspace`,
    `application-dock`, `editorial-workspace`), výchozí Classic Grid, kompatibilita se staršími soubory, bezpečný
    výchozí režim u chybějícího nebo neznámého ID, zachování ostatních nastavení, zálohování a obnova podle RH-050,
    ochrana při selhání uložení. Bez samostatného souboru a bez nekompatibilní migrace; změnu schématu nebo kontraktu
    nejprve posoudit a zdůvodnit.
12. **Adaptivita** všech režimů: šířka, výška, DPI, poměr stran, počet modulů, délka českých textů, hodiny, sekce
    dashboardu; okraje 3–5 % šířky s mezemi; žádné mechanické zvětšování; ultrawide bez roztažení; zalamování,
    kompaktní varianty, přeskládání sloupců a svislé posouvání; bez vodorovného posouvání; header a stavová lišta beze
    změny.
13. **Kalendářní údaje.** Název 17. 11. v `CzechCalendar` (hotovo v `be4eb6c`), ověřit i v domovských hodinách. Bez
    změny výpočtu svátků a jmenin a bez duplicitních dat.
14. **Budoucí moduly.** Scribe, Singularity, AddressBook a Mastermind v každém režimu: neinteraktivní, odlišené, mimo
    Tab, bez záložky, automatické nahrazení registrovaným modulem. Disk Explorer nepřidávat.
15. **Záložky RN-02.1** beze změny: jednotné otevírání (nová záložka nebo aktivace existující, bez duplicit, návrat na
    Domů zachová moduly), zavírání, D&D, kontextové nabídky, přetečení, zkratky, ochrany práce a úloh, souběžné
    zavírání, faulted stav, zákaz znovuotevření a pojistka obnovy.
16. **Motivy a přístupnost** ve všech režimech: světlý, tmavý, vysoký kontrast, změna za běhu, DPI, klávesnice, viditelný
    fokus, přístupné názvy, stavy hover, pressed a disabled; uvolňování bitmap, písem, časovačů a událostí; přepínání
    bez úniků a hromadění skrytých prvků.
17. **Hranice.** Bez D&D widgetů, změny velikosti widgetů, vlastních widgetů, editoru dashboardu, RH-017, RH-012,
    RH-011, připomínek, nových modulů, RH-068, obnovy záložek po restartu, nesouvisejícího refaktoringu a R2.
18. **Organizace.** Interní bloky RN-03.1A Foundation, B Classic Grid, C Dashboard Data, D Dashboard Workspace,
    E Application Dock, F Editorial Workspace, G Settings Integration, H Integration & Qualification; bez samostatného
    schvalování bloků, pokud nenastane zásadní konflikt, riziko pro data nebo potřeba rozšíření rozsahu. Logicky
    oddělené commity.
19. **Testy** podle AGENTS.md: všechny režimy a jejich odlišnost, přepínání bez restartu, uložení a načtení, starší
    nastavení, neznámý režim, záloha a obnova volby, záložky, rozpracovaná práce, faulted moduly, skutečná data
    dashboardu, prázdné a nedostupné stavy, běžící úlohy, žádná nechtěná inicializace modulů, změna data, jmenin
    a svátku, umístění hodin, půlnoc, časovač, motivy, DPI, klávesnice, více modulů, opakované přepínání, úniky.
20. **Vizuální akceptace.** Skutečné snímky všech režimů ve světlém i tmavém motivu; 840 × 600, 1280 × 720,
    1920 × 1080, 2560 × 1440, 3440 × 1440, 3840 × 2160 s rozlišením fyzické a logické plochy, kombinace podle rizika.
    Nejméně: každý režim v běžném, minimálním a velkém maximalizovaném okně, ultrawide, 150 % a 200 %, Nastavení
    s výběrem, Domů se záložkami, hodiny s dlouhým svátkem. Jen aplikace; testovací data smí být syntetická
    a označená, produkce nesmí obsahovat fiktivní údaje. Hlavní kritérium je elegantní, praktické a prostorově
    efektivní prostředí.
21. **Dokončení.** RADIMNEXUS, ROADMAP, ARCHITECTURE, SHELL_UI_UX a dokumentace nastavení, záloh a obnovy podle dopadu;
    režimy, architektura dashboardu, zdroje dat, pravidla aktualizace a životního cyklu, dostupné a nedostupné
    integrace; důkazy `rn031-`; testy, omezení a dluh; `artifacts/current`; commit a push do `feature/radimnexus`
    (schváleno). Verze beze změny, bez merge do `main`; po celém RN-03.1 zastavit, předložit výsledky a vyžádat
    vizuální převzetí; RN-04 nezahajovat.

#### Interní plán RN-03.1 a závislosti

| Blok | Obsah | Závisí na |
| --- | --- | --- |
| A Foundation | Model režimů a ID (`HomeLayoutKind`), pole `homeLayout` v nastavení a záloze Shellu, hodiny vpravo dole se svátkem, sdílené adaptivní míry | — |
| B Classic Grid | Mřížka z `be4eb6c` s hodinami vpravo dole a Připravujeme vedle nich | A |
| C Dashboard Data | `HomeDashboardData`: stav a úlohy ze snímku `MainForm.RefreshStatus`, Calendar přes `CalendarTransfer.Read`, zálohy přes `BackupScheduleStore` a evidenci automatických záloh; stavy dat | A |
| D, E, F | Tři další režimy nad stejnými prvky (jedna sada položek modulů s různou prezentací, jeden dashboard, jedny hodiny) | A, C |
| G Settings | Vzhled › Domovská obrazovka s náhledy, použití bez restartu, uložení a obnova | A |
| H Qualification | Testy, snímky, dokumentace, sestavení | vše |

#### Rozhodnutí o kompatibilitě nastavení (posouzení podle bodu 11)

- `settings.json` zůstává ve schématu 1. Přibývá volitelný klíč `homeLayout` (stabilní ID). Zapisuje se jen pro jiný
  než výchozí režim, takže soubor uživatele s Classic Grid je bajtově stejný jako dosud a přečte ho i starší sestavení.
  Chybějící klíč znamená Classic Grid. Neznámé, ale formálně platné ID (například z novější verze) se při čtení
  zachová a zobrazí se Classic Grid; uložení ho nezahodí, dokud uživatel režim nezmění. Formálně neplatná hodnota se
  odmítne stejně jako jiné neplatné hodnoty schématu 1.
- Payload zálohy Shellu zůstává ve verzi 1 s volitelným polem `homeLayout` (zapisuje se jen pro jiný než výchozí
  režim). Zvýšení verze payloadu by podle `BackupFormat` znemožnilo obnovu nastavení Shellu ze všech dosavadních
  záloh, proto se nepoužije. Obnova přenáší režim ve skupině Vzhled spolu s motivem.
- Důsledek pro návrat ke staršímu sestavení: starší verze nezná `homeLayout`. Soubor nebo zálohu s jiným než
  výchozím režimem odmítne jako nepodporovanou (zápis nastavení zablokuje s upozorněním, data nemění). Uživatel
  s výchozím režimem dopad nemá.

### Zadání RN-04 – Release Qualification (schváleno 6. 12. 2026)

Závěrečná kvalifikační etapa RH-066 nad předávacím commitem `e9c3c1c`: odstranit zbývající nálezy nezávislého review,
vyřešit známé regresní problémy, stanovit verze komponent a připravit stabilní vydání. Nejde o funkční ani vizuální
rozšiřování. Praktické a vizuální testování provádí uživatel samostatně a připomínky dává průběžně.

1. **Příprava.** AGENTS.md, aktuální dokumentace, stav větve, origin a rozdíl proti `main`, změny od `e9c3c1c`,
   pracovní strom, interní plán kvalifikace podle skutečného rozsahu.
2. **Nálezy review RN-03.1** (nejdřív ověřit proti kódu, neopravovat duplicitně):
   - P2-01: smyčky opakovaného čtení přehledu nekontrolují `Active`. Neaktivní přehled nezahájí další čtení, běžící
     smí doběhnout, nic se nepublikuje po zastavení, po návratu Domů obnova dat, rychlé skrytí a zobrazení neztratí
     požadavek, žádná paralelní čtení, ochrana prostředků a shutdown zachované; deterministické testy s řízeným
     dokončováním čtení.
   - P3-01: počet dnešních poznámek z celého výsledku před omezením na pět, včetně vícedenních; omezený seznam
     a informace o dalších zůstávají; české skloňování; scénáře 0, 1, několik a více než 5.
   - P3-02: neaktuální snímek po změně dne nesmí zavádějícím „Dnes“ a „Zítra“; absolutní data nebo bezpečný
     přepočet, informace o neaktuálnosti zůstává, po úspěšném načtení standardní prezentace; deterministický test
     přechodu přes půlnoc se selháním a obnovou zdroje.
   - C1: ověřit a zdokumentovat kompatibilitu `homeLayout` v nastavení a payloadu zálohy při aktualizaci a downgradu
     (chybějící, známé, neznámé, neplatné ID), neoslabovat striktní validaci, nevynucovat změnu schématu bez důvodu.
3. **Další rizika dashboardu:** životní cyklus čtení, invalidace rozložení, změna velikosti a délky textu, očekávané
   chyby zdrojů, pozdní výsledky, konzistence při zálohování a obnově, uvolnění časovačů, odběrů a grafiky, jediný
   autoritativní model, uložení a obnova layoutu. Opravit potvrzené regrese RN-01 až RN-03.1 bez preventivního
   refaktoringu.
4. **R2** (`RozcestnikCardTests.Clicks`, „Tile: body click must open once“): diagnostikovat a opravit v odpovídající
   vrstvě s regresním pokrytím. Zakázáno odstranit test, bez důvodu oslabit aserce, maskovat opakováním nebo náhodným
   čekáním. Nelze-li opravit, zdokumentovat diagnostiku, důkazy a riziko; přijetí omezení náleží uživateli.
5. **Kontrola celého RH-066:** branding, navigace a záložky, čtyři režimy Domů, bezpečnost dat (Settings, Profiles
   & Backup, writer gates, Blocked, restore, rollback, koncepty, faulted moduly, shutdown, kompatibilita dat). Název
   svátku 17. 11. ověřit v Calendaru i hodinách; seznam jmenin ani pohyblivé svátky neměnit bez potvrzeného důvodu.
6. **Verzování** podle pravidel a rozdílu proti poslednímu vydání v `main` (předběžně Shell 0.5.0 → 0.6.0). Posoudit
   každou dotčenou komponentu (Shell, Core, Contracts, Integration, Backup, Restore, Pathfinder, Prism, Synapse,
   Calendar), nezvyšovat mechanicky, konzistence projektových souborů, metadat, UI, dokumentace, CHANGELOG
   a publikovaného sestavení; tabulka původních a nových verzí s odůvodněním.
7. **Dokumentace** (ROADMAP, RADIMNEXUS, ARCHITECTURE, SHELL_UI_UX, Settings/Profiles/Backup, moduly, CHANGELOG):
   rebranding, záložky, režimy Domů, volba layoutu, dashboard a jeho zdroje, hodiny, bezpečnost, kompatibilita
   a omezení downgradu, výsledky kvalifikace, omezení, odložené funkce. Výslovně zachovat, že souhrn Synapse
   a oblíbené odkazy Pathfinderu nejsou v dashboardu. RH-066 označit jako implementačně dokončené a připravené
   k vydání jen při splnění podmínek; ne jako vydané nebo mergnuté.
8. **Kompletní regresní kvalifikace** nad finálním stavem všemi relevantními sadami (Shell, Core, Contracts
   a životní cyklus modulů, RadimNexus, záložky, UI, nastavení, profily, zálohy, obnova, integrace modulů, Pathfinder,
   Prism, Synapse, Calendar, publikované sestavení); UI testy s fokusem a vstupem izolovaně; nepřebírat výsledky
   změněného kódu; nespustitelné sady uvést s důvodem a rizikem.
9. **Vizuální a platformní kvalifikace** v rozsahu prostředí (motivy, čtyři layouty, volba v Nastavení, minimum
   a maximum, široké a ultrawide, DPI, klávesnice, fokus, přístupnost, vysoký kontrast, dlouhé kalendářní texty,
   záložky). Platné důkazy RN-01 až RN-03.1 znovu využít, nové snímky hlavně pro změněné oblasti s prefixem `rn04-`;
   odlišit fyzické ověření od simulovaného DPI a izolovaného renderu.
10. **Čisté Release sestavení** celé solution, kontrola závislostí, verzí, prostředků a metadat, publikace win-x64
    do `artifacts/current` a ověření publikovaného sestavení. Zamčený soubor neuvolňovat násilným ukončením aplikace.
    `RadimHub.Shell.exe`, assembly, namespace, ID modulů a datové adresáře beze změny.
11. **Závěrečné self-review** celého rozdílu proti `main` (regrese, rozsah, data, asynchronní operace, životní cyklus
    modulů a UI, kompatibilita, úniky, verze, dokumentace, nechtěné a citlivé soubory).
12. **Hranice:** bez RH-068, Disk Exploreru, nových modulů, widgetů, příkazové palety, centra oznámení a úloh, nových
    integrací Synapse a Pathfinderu, obnovy záložek, dalšího rebrandingu a nesouvisejícího refaktoringu.
13. **Git:** `feature/radimnexus`, oddělené commity (opravy review, R2, další regrese, verzování a CHANGELOG,
    dokumentace a kvalifikace). Commit a push schváleny. Bez merge do `main`, force push, přepisu historie, release
    tagu a GitHub Release.
14. **Akceptace:** P2-01, P3-01, P3-02 odstraněny nebo vyvráceny; C1 ověřeno a zdokumentováno; R2 opraven nebo
    doložen; žádné nevyřešené kritické regrese; konzistentní a odůvodněné verze; regrese nad finálním stavem; úspěšný
    Release build a ověřené publikované sestavení; dokumentace odpovídá; větev pushnutá; `main` beze změny. Blokující
    problémy předat jako blokující. Po dokončení práci zastavit, bez merge a publikace vydání.

## Rozhodnutí uživatele během RN-01

- Podklady byly předány jako přílohy zadání (tři PNG a SVG reference), ne jako soubor `RadimNexus_Assets_v1.zip`.
  Tyto přílohy jsou autoritativním zdrojem.
- Dodané průhledné logo má bílé „Radim“ a je čitelné jen na tmavém povrchu. Pro světlý motiv uživatel schválil
  strojově odvozenou variantu: pouze neutrální světlé pixely písma „Radim“ se přebarví na tmavě modrou `#0B1626`.
  Alfa kanál, geometrie, symbol i modré „Nexus“ zůstávají bitově shodné. Podklad dodaného `1.png` je přibližně `#010518`.
- Zdrojem ikony Windows je samostatný symbol (`2.png`), nikoli N z horizontálního loga.

## Implementace RN-01

### Grafické podklady

Originály jsou beze změny v `assets/branding/source/`, produkční odvozeniny v `assets/branding/`. Podrobnosti,
SHA-256 a reprodukovatelný postup jsou v [seznamu podkladů](../assets/branding/README.md). Odvození provádí rozšířený
existující nástroj `tools/RadimHub.BrandingAssets` (režim `radimnexus`); nepřibyl nový nástroj ani runtime závislost.

- `radimnexus-logo-dark.png` je přesný výřez průhledného loga: odstraní se jen průhledný okraj, zůstává jednotný
  bezpečný okraj 2 % výšky. Test ověřuje, že výřez obsahuje všechny viditelné pixely originálu.
- `radimnexus-logo-light.png` je stejný výřez se schváleným přebarvením písma „Radim“.
- `radimnexus-icon.png` je čtverec 941 × 941 px vystředěný na tvar symbolu. Odstraněna je jen průhledná plocha.
- `radimnexus.ico` obsahuje 16, 24, 32, 48, 64, 128 a 256 px jako 32bitové PNG snímky.
- Původní `radimhub-*` prostředky byly z produkce odstraněny; zůstávají v historii Gitu.
- Referenční obrázek pro RN-02 a RN-03: [shell-reference.svg](evidence/radimnexus/shell-reference.svg).

### Shell

- `BrandingAssets.ProductName` je jediný zdroj zobrazovaného názvu aplikace v Shellu.
- Titulek okna, header (přístupný název), O aplikaci, Nastavení, stavový dialog a hlášení používají RadimNexus.
- Projekt Shell nastavuje `Product` a `AssemblyTitle` na RadimNexus. Průzkumník a seskupení na hlavním panelu tak
  zobrazují RadimNexus, přitom název assembly, EXE a datové cesty zůstávají. Shell nepoužívá `Application.ProductName`
  ani `UserAppDataPath`, proto metadata neovlivňují umístění dat.
- Header na domovské obrazovce místo symbolu a textového popisku vykresluje horizontální logo (28 logických px výšky)
  v variantě podle motivu. `LogoCache` drží variantu motivu a jednu kopii předškálovanou na aktuální DPI; při změně
  motivu nebo DPI starou kopii uvolní. Logo se nikdy nekreslí pod tlačítka nastavení a informací. Uvnitř modulu se
  header nemění.
- O aplikaci zobrazuje logo podle motivu na povrchu motivu (dosavadní bílá plocha byla nutná jen pro tmavé písmo
  starého loga) a verze „RadimNexus Shell“ a modulů podle jejich nových názvů.

### Rebranding modulů

Mění se jen zobrazované řetězce: `ModuleInfo.Name`, hlavička sidebaru, přístupné názvy, názvy úloh a uživatelská
hlášení. Synapse se v češtině neskloňuje a v hlášeních používá spojení „modul Synapse“. Pathfinder, Prism a RadimNexus
se skloňují (Pathfinderu, Prismu, RadimNexusu). Ikonka skupiny „Kalendář“ v Pathfinderu je typ ikony, ne název modulu,
a zůstává. Tray Pathfinderu má text „Pathfinder“ a zachovává svou původní ikonu.

Úmyslně beze změny zůstávají technické řetězce: datová složka `RadimHub`, mutexy a události Pathfinderu, názvy
vložených prostředků, `RadimHub.XmlWorker.exe`, User-Agent `RadimHub-ImageDownloading/1.0`, popis KTM transakce,
interní značky analytiky a kvality, název listu v XML schránce Synapse a historické CHANGELOGy.

### Placeholdery budoucích modulů

`src/RadimHub.Shell/UI/PlannedModules.cs` obsahuje jediný katalog `PlannedModules.All` a kartu `PlannedModuleCard`.
Domovská obrazovka je zobrazuje pod funkčními moduly v sekci „Připravujeme“ se stejnou mřížkou a metrikou karet.

- Karta není tlačítko: nemá focus, není v pořadí Tab, nemá akci, úlohu ani dialog; čtečka ji čte jako statický text
  „Scribe, připravujeme“ s popisem „Modul se připravuje a zatím ho nelze otevřít“.
- Vizuální odlišení: čárkovaný obrys, štítek „Připravujeme“ místo verze a „Zatím nelze otevřít“ místo akce. Typografie,
  povrch a rozměry odpovídají funkčním kartám.
- Barvy přebírá z neutrálního fallbacku `ModuleIdentity`; nevznikly nové profily ani motivy. Dočasné glyfy
  (`HubIcon.Document`, `Archive`, `Contacts`, `MindMap`) nejsou finálním artworkem modulů.
- Nahrazení: jakmile Shell zaregistruje modul se stejným ID, placeholder zmizí automaticky (`PlannedModules.Except`).
  Položku katalogu pak stačí smazat. Placeholdery nejsou v `ModuleHost`, registru záloh, profilech ani O aplikaci.

## Implementace RN-02

### Header

`HubHeader` je jediný header Shellu; RN-02 ho přestavuje, žádná paralelní komponenta nevzniká. Výška řádku je 52
logických px (dříve 56), všechny ovládací prvky mají jednotnou výšku 34 px a zaoblení 6 px.

| Část | Obsah |
| --- | --- |
| Vlevo | Schválené horizontální logo (výška 24 px, varianta motivu, `LogoCache` z RN-01), tenký oddělovač, `Domů` a záložky modulů |
| Střed | Kontext: verze aktivního modulu (`v1.14.0`) nebo nadpis „Nastavení“. Zbytek je volná plocha `CommandArea` pro RH-017; nic se v ní nevykresluje |
| Vpravo | Skupina akcí Přehled úloh (`ShellTasks`), Nastavení (`ShellSettings`), O aplikaci (`ShellAbout`), 34 × 34 px, mezera 2 px |

Logo zůstává viditelné i v modulu a v nastavení (v RN-01 se v modulu skrývalo). Grafika loga se nemění.

### Ovládací prvky a stavy

`HubButton` dostal plochý režim `Chrome` pro header a stavovou lištu; původní vzhled ostatních tlačítek (karty, dialogy,
nastavení) se nemění. Stavy:

- klid: bez výplně, text v tlumené barvě (`Muted` smíchaná 35 % s `Text`, kontrast ≥ 4,5 : 1 v obou motivech);
- hover 7 %, pressed 16 % a vybraný stav 11 % příměsi barvy textu do povrchu headeru;
- aktivní položka: výplň, tučný text a podtržení 2,5 px v barvě modulu (`ModuleVisualProfile.Ink`), u Domů a Nastavení
  v akcentu Shellu; kontrast indikátoru ≥ 3 : 1;
- fokus: obrys 1,5 px v `AccentLight` (jen při klávesnicových pomůckách Windows);
- disabled: tlumená ikona i text; režim vysokého kontrastu používá systémové barvy.

Záložky modulů používají malý identitní glyf modulu (`ModuleIllustration.DrawGlyph`), tedy stejný jako dlaždice
domovské karty; vykreslování karty se tím nezměnilo. Nové ikony `HubIcon.Home` a `HubIcon.Tasks` jsou kreslené ve
stejné 24jednotkové mřížce jako ostatní.

### Navigace

- (RN-02; v RN-02.1 nahrazeno dynamickými záložkami.) `HubHeader.SetModules` vytvoří jednu záložku pro každý modul v `ModuleHost.Available` v pořadí registrace. Kliknutí
  vyvolá `ModuleRequested`, které `MainForm` napojí na stávající `OpenModule`. Životní cyklus (`ModuleHost.Open`,
  instance a UserControl modulu zůstávají, Domů a přepnutí jen skryjí obrazovku) se nemění, rozpracovaná práce zůstává.
- Z nastavení vede záložka přes `LeaveSettings`, tedy přes stávající kontrolu neuložených změn nastavení. Tlačítko
  Domů se v nastavení mění na „Zpět“ a vrací do předchozího kontextu jako dosud; Esc funguje beze změny.
- Aktivní je vždy právě jedna položka; přístupný popis záložky obsahuje verzi a „aktivní“.
- Klávesnice: Tab prochází Domů → záložky → povolené akce → obsah. Šipky vlevo/vpravo, Home a End přesouvají fokus mezi
  položkami navigace (s přechodem přes okraj), Enter a mezerník aktivují.
- Placeholdery budoucích modulů v navigaci nejsou.
- Selhalo-li řízené ukončení, záložky se zakážou stejně jako dosud tlačítko Domů.

### Přehled úloh

Akce otevírá existující dialog „Stav a úlohy RadimNexusu“ stavové lišty (žádná nová funkce RH-011). Je zakázaná, dokud
neexistuje žádná úloha; běžící úlohu ohlásí akcentovou tečkou, selhání tečkou v barvě chyby a obojí i v tooltipu
a přístupném popisu. Tlačítko podrobností ve stavové liště zůstává.

### Zmenšení okna a DPI

Rozměry se počítají z logických px podle `DeviceDpi` při každém rozložení i změně DPI. Při nedostatku místa nejdřív
zmizí verze, potom neaktivní záložky ztratí text (zůstane glyf, název je v tooltipu i přístupném názvu), nakonec se skryje
logo. Aktivní položka text nikdy neztrácí. Při minimální šířce okna 840 px se při 100–200 % nic nezhušťuje; zhuštění
nastává jen u užšího headeru (ověřeno testem).

### Odchylky od reference

| Reference | RN-02 | Důvod |
| --- | --- | --- |
| Symbol a text „RadimNexus“ v headeru | Schválené horizontální logo z RN-01 | Zadání: logo se nenahrazuje |
| Pole „Příkazy Ctrl+K“ | Volná plocha `CommandArea` bez ovládacích prvků | Paleta RH-017 není součástí RN-02; zadání zakazuje falešné prvky |
| Ikona hodin a zvonku | Nejsou | Centrum oznámení RH-012 ani hodiny v headeru nejsou v rozsahu; ikonu Přehledu úloh má existující funkce |
| Tlačítko Domů bez navigace modulů | Domů + záložky čtyř funkčních modulů | Zadání RN-02 vyžaduje navigaci mezi moduly s indikací aktivního |
| Titulková lišta s textem „RadimNexus“ | Systémová titulková lišta Windows | Vlastní titulková lišta by měnila chování okna; název je v titulku okna |
| Hodiny, datum, karty | Beze změny | RN-03 |

## Implementace RN-02.1

### Záložky v headeru

- `HubHeader.SetModules` (statické záložky RN-02) bylo odstraněno. Po startu header obsahuje jen Domů. `MainForm.OpenModule`
  je jediná cesta otevření (karta, záložka, klávesová zkratka, aktivace Pathfinderu ze samostatného spouštěče, nastavení)
  a volá `HubHeader.ShowModule(ModuleInfo)`: chybí-li záložka, vznikne za poslední záložkou modulu, jinak se jen vybere.
  Identitou záložky je `ModuleInfo.Id`; záložka modulu existuje nejvýše jednou. Funguje to pro každý registrovaný modul
  bez dalšího kódu.
- `HubTab` (nový, odvozený od `HubButton` v režimu `Chrome`) má glyf modulu, název a vlastní tlačítko zavření 18 × 18 px
  v rezervované ploše vpravo (`HubButton.TrailingWidth`, `PaintTrailing`). Křížek má i neaktivní záložka. Hover a stisk
  křížku mají vlastní výplň a jsou oddělené od stavů záložky. Stisk na křížku záložku neaktivuje, nefokusuje a nespustí
  přetažení. Aktivní záložka má výplň, tučný text a podtržení v barvě modulu jako v RN-02.
- Domů je vždy první, nemá křížek, nelze ho zavřít ani přesunout a přechod na Domů žádný modul nezavírá.
- Zavření: levý klik na křížek, prostřední tlačítko myši, Delete na fokusované záložce, Ctrl+W nebo kontextová nabídka.
  Během zavírání je záložka zakázaná a druhý požadavek na stejný modul se odmítne.
- Přetažení: pohyb za systémovou vzdálenost (`SystemInformation.DragSize`) od stisku přepne stisk na přesun a klik se
  potlačí. Svislá čára v barvě akcentu ukazuje cílovou pozici. Domů se nepřesouvá a nic se nedá vložit před něj. Esc
  nebo ztráta zachycení myši přesun zruší. Aktivní záložka zůstává aktivní. Pořadí platí jen v relaci.
- Kontextová nabídka (pravé tlačítko, Shift+F10, klávesa nabídky): „Zavřít záložku“, „Zavřít ostatní záložky“, „Zavřít
  všechny modulové záložky“. Nedostupné položky jsou zakázané, Domů se nikdy nezavírá. Hromadné zavření postupuje
  zleva, zastaví se na prvním odmítnutí a už zavřené záložky se znovu neotevírají.
- Klávesnice: Ctrl+Tab a Ctrl+Shift+Tab cyklicky přepínají Domů a záložky v zobrazeném pořadí. Má-li fokus prvek uvnitř
  `TabControl` modulu, zkratku dostane ten ovládací prvek a Shell ji nezachytí. Ctrl+W zavře aktivní záložku modulu, na
  Domů a v nastavení nedělá nic. Ctrl+1 až Ctrl+9 (i na numerické klávesnici) vybírá podle pořadí s Domů na pozici 1,
  neexistující pozice se ignoruje. Zkratky RN-02 (šipky, Home, End, Enter, mezerník, Esc v nastavení) zůstávají.
  Zkratky se zpracují v `MainForm.ProcessCmdKey` až po fokusovaném prvku. Moduly Ctrl+W, Ctrl+Tab ani Ctrl+číslo
  nepoužívají (ověřeno vyhledáním v kódu modulů).
- Přístupnost: záložka má přístupný název modulu, popis s verzí, stavem „aktivní“ a návodem (Delete nebo Ctrl+W,
  Shift+F10, přetažení myší). Fokus je vidět stejně jako v RN-02. Tooltip křížku je „Zavřít {modul} (Ctrl+W)“.
- Rozložení: akce vpravo a logo mají přednost. Záložky se nejdřív zúží na společnou šířku, nejvýše na krátký čitelný
  začátek názvu (`ChromeMinimumWidth`). Teprve když ani to nestačí, nevejdou-li se ostatní, přesunou se do nabídky
  přetečení (tlačítko se šipkou za poslední viditelnou záložkou). Aktivní záložka zůstává vždy viditelná. Druhý řádek
  nevzniká. Kontext (verze, „Nastavení“) a `CommandArea` dostanou jen zbývající místo. Logo se skryje až tehdy, když by
  se nevešlo ani Domů s aktivní záložkou a přetečením.

### Životní cyklus záložky vůči modulu

Otevřená záložka odpovídá otevřenému pracovnímu kontextu modulu v `ModuleHost`. Zavření záložky je skutečná operace
životního cyklu, ne skrytí.

| Vrstva | Kdy vzniká | Kdy končí |
| --- | --- | --- |
| Instance modulu (`IModule`) | Při startu aplikace (registrace) | Při ukončení aplikace (`ShutdownAsync` a `Dispose`) |
| Pracovní kontext (obrazovka a její práce) | `ModuleHost.Open` → `Initialize` | Zavřením záložky (`ModuleHost.CloseAsync`) nebo při ukončení aplikace |
| Záložka | S otevřením kontextu | S úspěšným zavřením kontextu |
| Sdílené služby (`TaskService`, úložiště, tray a hotkey Pathfinderu) | Při startu | Při ukončení aplikace; zavření záložky je nikdy neuvolňuje |

Nový volitelný kontrakt `IModuleWorkspaceClose` (Contracts, aditivní změna) má dvě fáze:

1. `PrepareCloseAsync` vrací `null` (lze zavřít) nebo důvod odmítnutí. Modul v ní použije svůj existující mechanismus
   neuložených změn. Odmítnutí nic nemění: záložka i data zůstávají.
2. `CloseAsync` zastaví práci vázanou na obrazovku a uvolní obrazovku. Příští `Initialize` otevře nový kontext.

Postup `ModuleHost.CloseAsync(id)`:

1. Odmítne zavření, když se aplikace ukončuje nebo se modul už zavírá.
2. Má-li modul v `TaskService` běžící úlohu (`WorkInfo.ModuleId`), zavření odmítne s výčtem úloh. Úlohy se kvůli
   zavření záložky nikdy neruší. Shell nabídne přehled úloh, kde lze úlohu dokončit nebo zrušit existující cestou.
3. Modul bez kontraktu si ponechá instanci i obrazovku, záložka se jen odebere (bezpečný výchozí stav pro budoucí moduly).
4. Jinak zavolá `PrepareCloseAsync`. Po souhlasu znovu ověří běžící úlohy, Shell přepne na sousední záložku (vlevo,
   jinak vpravo, jinak Domů) a teprve potom proběhne `CloseAsync` a odebrání záložky.
5. Selže-li příprava, nic se nemění. Selže-li uvolnění po souhlasu modulu, záložka zmizí, modul se do restartu
   neotevře a jeho úklid dokončí ukončení aplikace (opravy po review, P2-02).
6. Ukončení aplikace nejdřív počká na rozpracovaná zavření. `ShutdownAsync` dostanou všechny moduly, které byly
   v relaci aspoň jednou otevřené, tedy i ty se zavřenou záložkou.

| Modul | Příprava zavření (existující mechanismus) | Zavření |
| --- | --- | --- |
| Calendar | Uloží rozepsanou poznámku jako při přepnutí (`TryCommit`). Selže-li uložení, zavření odmítne s hlášením modulu a text zůstane v editoru | `StopAsync` obrazovky, uvolnění; nové otevření načte data znovu |
| Prism | Odmítne během konverze, CSV úlohy nebo nedoběhlé dávky a při otevřených rozšířených nastaveních. Jinak uloží koncept nastavení jako při ukončení | `ShutdownAsync` obrazovky, uvolnění; seznam importovaných souborů se nezachovává stejně jako při ukončení aplikace |
| Synapse | Odmítne při otevřeném modálním okně modulu. Jinak dokončí uložení nastavení (`FlushForRestoreAsync`) | `StopAsync` obrazovky (čtení, katalog, plánovač, sledování), uvolnění; nové otevření vytvoří novou instanci obrazovky |
| Pathfinder | Úpravy běží v modálních dialozích, neuložená práce nevzniká | Obnoví výchozí pracovní kontext (skupina Vše, prázdné hledání, posun nahoru). Obrazovka zůstává, protože hostí tray ikonu, globální klávesovou zkratku, aktivaci ze samostatného spouštěče a zámek jedné instance; ty nesmí skončit se záložkou |

Důsledek: automatická aktualizace feedů Synapse běží jen při otevřeném modulu (jako před RN-02.1 až po prvním
otevření). Přepínání záložek a Domů zachovávají koncepty, filtry, výběr, posun, běžící operace i kontrolu neuložených
změn nastavení, protože obrazovka modulu se jen skrývá.

### Co se nemění

Karty a domovská obrazovka (RN-03), modulové API (`ModuleApi.Version` 1), úložiště a zálohy (pořadí záložek se
neukládá a po restartu se záložky neobnovují), `TaskService` (nové funkce nevznikly; čte se jen existující
`WorkInfo.ModuleId`), čísla verzí.

## Implementace RN-03

### Rozložení domovské obrazovky

- `HubHome` skládá úvod (stávající tři popisky, bez rámu) vlevo, hodiny `HubClock` vpravo, tenký oddělovač
  `HomeDivider` v barvě `Border`, sekci „Vaše aplikace“ a pod ní „Připravujeme“. Obsah má nejvýše 1160 logických px
  a je centrovaný; okraje 40 px (24 px na ploše užší než 680 px).
- Mřížka: počet sloupců je `min(4, (šířka + 16) / (160 + 16))`, mezera 16 px. Čtyři sloupce se vejdou i do minimálního
  okna 840 × 600 při 100 %; na užší ploše 3, 2 a 1 sloupec. Výška řádku odpovídá nejvyšší kartě. Šířka svislého
  posuvníku je vždy rezervovaná, takže jeho zobrazení mřížku nepřeskládá; vodorovné posouvání nevzniká.
- Úvod a hodiny jsou vedle sebe, pokud se vejde naměřená šířka úvodu, mezera 32 px a šířka hodin. Jinak jsou hodiny
  pod úvodem a zarovnané vlevo (`ClockStacked`). V okně Shellu (od 840 px) jsou při 100–200 % vždy vedle sebe.
- Všechny rozměry jsou logické px × měřítko podle `DeviceDpi`; souřadnice reference se nepoužívají. Testovací háček
  `ScaleOverride` (stejný vzor jako u headeru) vykreslí domovskou obrazovku v zadaném měřítku.

### Hodiny

- `HubClock` (`src/RadimHub.Shell/UI/HubClock.cs`) je samostatný ovládací prvek bez fokusu (role `StaticText`,
  přístupný název například „Aktuální čas 21:53, Neděle, 6. prosince 2026, 49. týden, Svátek má Mikuláš“).
- Text skládá `ClockFace.For(místní čas)`: `HH:mm`; datum z kultury `cs-CZ` (den s velkým počátečním písmenem, měsíc
  v genitivu stejně jako `DateText.LongDate` v Calendaru); týden `IsoWeek.Of` a jmeniny `CzechNameDays.Names`/`Join`.
  Více jmen: „Svátek mají Adam a Eva“. Den bez jména zobrazí jen týden („52. týden“); státní svátky se nedoplňují.
- **Jmeniny bez duplicity.** Shell na projekt Kalendáře odkazoval už dřív (registrace modulu, `HubComponents`
  používá `RadimHub.Modules.Kalendar.Data`). `CzechNameDays` a `IsoWeek` jsou čisté statické typy bez I/O a bez
  `ModuleContext`. Hodiny modul neotevírají ani neinicializují, proto nevznikla nová sdílená komponenta. Pravidla
  Calendaru (prázdné dny, 29. 2. jen v přestupném roce) platí beze změny; v Calendaru se změnil jen text popisu modulu.
- **Čas.** `TimeProvider` (stejná abstrakce jako Calendar a `BackupEngine`), v aplikaci `TimeProvider.System`.
- **Timer.** `System.Windows.Forms.Timer` na UI vlákně se nastaví na nejbližší hranici minuty + 50 ms; tik obnoví text
  a naplánuje další hranici (minuta, půlnoc, nový týden a jmeniny se mění společně). Běží jen při viditelném Domů
  a neminimalizovaném okně. Skrytí domovské obrazovky při otevření modulu nebo Nastavení ho zastaví. WinForms
  potomkům skrytí rodiče neoznamuje, proto ho zastavuje `HubHome.OnVisibleChanged`. Minimalizaci sleduje `Form.Resize`.
  Každé spuštění nejdřív okamžitě obnoví text.
- **Systémové události.** `SystemEvents.TimeChanged` (změna času i časového pásma; vyprázdní `TimeZoneInfo`
  cache) a `PowerModeChanged` s `Resume` obnoví text a naplánování. Když hodiny neběží, obnoví je návrat na Domů.
  Odběr trvá od vytvoření handle do jeho zrušení. Timer, odběry, vazba na formulář a písma se uvolní v `Dispose`.
- **Výkon.** Překresluje se jen při změně textu a jen plocha hodin. Písma (Segoe UI Light 64 px, Segoe UI 15
  a 13 px) vznikají jednou pro dané měřítko. Šířka hodin vychází z „00:00“ (tabulkové číslice) a dlouhých vzorových
  řádků, takže se rozložení během dne neposouvá. Žádné úlohy `TaskService`.

### Karty modulů

- `ModuleCard` je kompaktní karta:
  - nahoře rámeček artworku (výška 0,62 × vnitřní šířky, 86–150 px, jemný nádech akcentu modulu);
  - název 17 px a popis 13 px (nejvýše dva řádky);
  - dole verze `v{ModuleInfo.Version}` a šipka v barvě modulu;
  - zaoblení 8 px, vnitřní okraj 12 px.
- Artwork je stávající Hero ze sdíleného `ModuleArtworkDrawing` přes nový adaptér `ModuleIllustration.DrawFitted`.
  Kresby ani sdílený renderer se nezměnily. Motivy s vlastním plátnem (Pathfinder, Synapse, Calendar) se škálují
  rovnoměrně jako dosud. Obecná velká kresba (Prism, fallback) dostane rámeček 224 : 144, takže se už nedeformuje.
- Stavy:
  - hover: povrch, zesílená kresba a posun šipky;
  - pressed;
  - fokus: obrys 2 px v barvě modulu;
  - vysoký kontrast: systémové barvy.

  Karta zůstává `HubButton` (Enter, mezerník, Tab, UI Automation, přístupný název „Otevřít …“, popis s verzí).
- Popisy mají jediný zdroj, `ModuleInfo.Description` v každém modulu: Pathfinder „Pracovní odkazy a cesty.“, Prism
  „Konverze a úpravy obrázků.“, Synapse „XML feedy a produktová data.“ a Calendar „Poznámky a plánování.“. Stejné
  texty zobrazuje i seznam modulů v Nastavení. Verze se čte z `ModuleInfo.Version` (`ComponentVersion` assembly
  modulu). Budoucí modul dostane kartu automaticky.
- Kliknutí volá stávající `MainForm.OpenModule`, tedy `ModuleHost.Open` a `HubHeader.ShowModule`. Vznikne nová
  záložka, nebo se aktivuje existující. Navigace a životní cyklus RN-02.1 se nezměnily.

### Připravujeme

- `PlannedModuleCard` je kompaktní dlaždice ve stejných sloupcích (výška podle textu, asi 70 px):
  - podložka s dočasným glyfem, název a popis;
  - přerušovaný obrys.
- Štítek „Připravujeme“ na dlaždici odpadl. Nese ho nadpis sekce a přístupný název.
- Dlaždice dál nepřijímá fokus, je mimo pořadí Tab a nemá žádnou akci. Registrovaný modul se stejným ID ji nahradí
  jako dosud.

### Motivy a prostředky

- Světlý a tmavý motiv: `ShellPalette` a akcenty `ModuleIdentity`. Změna za běhu jde přes `ApplyPalette`.
- Vysoký kontrast: domovská obrazovka, karty, dlaždice a hodiny používají systémové barvy. `HubHome.OnSystemColorsChanged`
  je přepne za běhu.
- Logo, header a stavový řádek se nezměnily. Nové externí závislosti nejsou.

### Odchylky od reference

| Reference | RN-03 | Důvod |
| --- | --- | --- |
| Odkaz „Upravit rozložení“ | Není | Zadání: bez funkce se nepřidává (přizpůsobení rozložení je mimo rozsah) |
| Pevné karty 171 × 198 px, vždy čtyři | Šířka podle sloupců (4 až 1), výška podle textu | Responzivní rozložení bez pevných souřadnic |
| Popisy bez tečky | Popisy s tečkou | Texty ze zadání |
| Placeholdery nejsou | Kompaktní sekce Připravujeme | Zadání RN-01 a RN-03 |
| Titulek 27 px | Titulek 28 pt z RN-01 | Schválená typografie úvodu se nemění; hodiny 64 px s ní ladí |
| Schematické kresby karet | Stávající Hero artworky | Zadání: artworky se nekopírují ani nezjednodušují |
| Header a stavový řádek reference | Stav RN-02 a RN-02.1 | Mimo rozsah RN-03 |

### Co se nemění

Modulové API (`ModuleApi.Version` 1), `ModuleHost`, `TaskService`, navigace a záložky RN-02.1, úložiště, schémata,
profily, zálohy a obnova, technická identita a čísla verzí.

## Implementace RN-03.1 – adaptivní základ (`be4eb6c`)

První zadání RN-03.1. Hodiny vedle úvodu (64–100 px) a Připravujeme pod mřížkou nahradilo rozšířené zadání níže.

### Pravidla adaptivního rozložení

Pevné `MaxWidth = 1160` zmizelo. Rozložení počítá čistá funkce `HubHome.LayoutFor(šířka, výška, posuvník, počet)`
z logické plochy domovské obrazovky (fyzické px / měřítko DPI). Výsledek je `HomeLayout`, test ho čte přes `HubHome.Adaptive`.

| Veličina | Pravidlo |
| --- | --- |
| Stupeň `t` (0–1) | `min((š − 1000) / 800, (v − 560) / 320)`, oříznuto na 0–1, krok 0,05. Rozhoduje šířka i výška, takže nízké široké okno nezvětší písmo nad svou výšku. |
| Velká plocha `e` (0–1) | `min((š − 1900) / 1000, (v − 1000) / 600)`. Uplatní se jen na ploše nad cca 1900 × 1000 logických px (maximalizované okno 2560 × 1440 při 100 %, 4K). |
| Boční okraj | 4 % šířky, 24–112 px. |
| Šířka obsahu | Šířka bez okrajů a posuvníku, nejvýše `min(3000, max(1200, 2 × výška))`. Ultrawide (3440 × 1440) se tedy neroztáhne do šířky a blok je vystředěný. |
| Karta | Preferovaná šířka `170 + 230t + 200e`, minimum `160 + 100t`, maximum `360 + 160t + 200e` px. Počet sloupců je zaokrouhlený podíl obsahu a preferované šířky, nejvýše počet modulů a 8; při šířce pod minimem se sloupec ubere. |
| Blok | Dokud karta nedosáhne maxima, má blok celou šířku obsahu (karty plochu vyplní). Po dosažení maxima se blok zúží na mřížku (nejméně 960 px) a vystředí. |
| Mezera mřížky | `16 + 8t` px. |

Hierarchie se neškáluje jedním koeficientem:

| Prvek | Velikost |
| --- | --- |
| Titulek | `28 + 14t + 4e` pt |
| Podtitulek | `11 + 2,5t` |
| Eyebrow | `9 + 1,5t` |
| Nadpisy sekcí | `11 + 2t` |
| Hodiny | `64 + 36t` px (64–100) |
| Datum | `15 + 5t` |
| Řádek týdne a jmenin | `13 + 3t` |
| Karta | metriky `CardMetrics.For(t + 0,4e)`: okraj `12 + 4·`, název `17 + 5·`, popis `13 + 3·`, verze `12 + 2·`, šipka `18 + 4·`, výška kresby `0,62 × vnitřní šířka`, 86 až `150 + 130·` px |
| Dlaždice Připravujeme | podložka `40 + 6t`, název `15 + 2,5t`, popis `12,5 + 2t` |

Text, okraje a kresba tedy rostou pomaleji než karta.

Výsledné rozložení (ověřené testy a snímky):

| Logická plocha Domů | `t` / `e` | Sloupce × karta | Poznámka |
| --- | --- | --- | --- |
| 807 × 475 (okno 840 × 600, 100 %) | 0 / 0 | 4 × 173 px | kompaktní, jako RN-03 |
| 1247 × 595 (1280 × 720) | 0,1 / 0 | 4 × 274 px | |
| 1904 × 955 (1920 × 1080) | 1 / 0 | 4 × 415 px | |
| 1522 × 785 (1920 × 1080 při 125 %) | 0,65 / 0 | 4 × 334 px | |
| 2560 × 1283 (maximalizované 2560 × 1440) | 1 / 0,45 | 4 × 566 px | blok 2338 px přes celou šířku |
| 1707 × 881 (2560 × 1440 při 150 %) | 0,9 / 0 | 4 × 372 px | |
| 3440 × 1275 (3440 × 1440) | 1 / 0,45 | 4 × 610 px | blok 2512 px vystředěný, okraje 455 px |
| 2560 × 1361 (3840 × 2160 při 150 %) | 1 / 0,6 | 4 × 567 px | |
| 1920 × 1001 (3840 × 2160 při 200 %) | 1 / 0 | 4 × 421 px | |
| 3840 × 1995 (3840 × 2160 při 100 %) | 1 / 1 | 4 × 720 px | blok 2952 px |
| 520 × 640 | 0 / 0 | 2 sloupce | zalamování; 360 px = 1 sloupec |

Při 9 modulech zůstává karta v rozmezí minima a maxima a moduly se zalamují do dalších řádků (ověřeno testem).
Svislý posuvník se rezervuje jen tehdy, když není vidět, takže se jeho šířka neodečítá dvakrát; vodorovný posuv nevzniká.

### Úvod a hodiny

- Úvod vlevo, hodiny vpravo; titulek roste se stupněm i s velkou plochou. Pokud se úvod, mezera 32 px a hodiny nevejdou
  vedle sebe, hodiny přejdou pod úvod (`ClockStacked`, jako v RN-03).
- `HubClock.SetSizes(čas, datum, detail)` nastaví velikosti z rozložení; formát `HH:mm`, timer, plánování na hranici
  minuty, systémové události a životní cyklus se nezměnily.
- **P3-01 z review RN-03 potvrzeno a opraveno.** Šířka hodin se dřív počítala z dlouhých vzorových řádků. Nyní se měří
  skutečné řádky data a jmenin a výsledek je v mezipaměti podle klíče (měřítko, velikost, datum, detail). Běžná minuta
  mění jen čas, který má pevnou šířku („00:00“, tabulkové číslice). Nic se proto neměří a domovská obrazovka se
  nepřeskládává. Při změně dne se řádky porovnají. Jen když se šířka změní, `ContentWidthChanged` vyvolá jedno
  přeskládání `HubHome`. Test prošel každý den roku 2028: přeskládání bylo potřeba ve 34 změnách dne a v žádné
  běžné minutě.

### Karty modulů a Připravujeme

- Karty i artworky mají stejné prvky, barvy, texty a funkce jako v RN-03; nových kreseb není. Kresba drží poměr
  1 : 0,62 až do maxima výšky. Obsah kreslí stávající `ModuleIllustration.DrawFitted` se zachovaným poměrem.
- Současné čtyři moduly jsou od okna 840 × 600 až po 4K v jedné řadě. Při úzké ploše se zalamují do 3, 2 a 1 sloupce.
- Dlaždice Připravujeme sdílí sloupce s kartami, zůstávají méně výrazné, kompaktní a neinteraktivní. Registrovaný
  modul je dál automaticky nahradí.

### Calendar – 17. listopadu

`CzechCalendar` nese název „Den boje za svobodu a demokracii a Mezinárodní den studentstva“. Výpočet svátků a jmeniny
se nezměnily. Hlavička dne v Calendaru název zalomí na tři řádky a jmeniny pod ním zůstanou celé (test výšky hlavičky,
[snímek](evidence/radimnexus/rn031-calendar-17-11-dark.png)).

### Odchylky a omezení snímků

- Obrazovka testovacího počítače má 2560 × 1440 při 100 %. Windows ani WinForms nedovolí okno větší než
  cca 2580 × 1460, proto snímky 3440 × 1440 a 3840 × 2160 skládají skutečné ovládací prvky (`HubHeader`, `HubHome`,
  `HubStatusBar`) do plochy dané velikosti a vykreslují je přes `DrawToBitmap`. Pracovní plocha ani jiná okna v nich
  nejsou. Menší velikosti (840 × 600 až 2560 × 1440) jsou skutečné okno Shellu.
- Snímky při 125, 150 a 200 % vykreslují jen domovskou obrazovku přes `ScaleOverride` (header při různém DPI pokrývají
  testy RN-02). Logické a fyzické rozměry uvádí `rn031-sizes.txt`.

### Co se nemění

Navigace, záložky, ochrany zavírání, evidence selhaných modulů a pojistky obnovy, životní cyklus modulů, úložiště,
sdílená data kalendáře, offline provoz, motivy a vysoký kontrast, klávesové ovládání a čísla verzí.

## Implementace RN-03.1 – Adaptive Workspace & Dashboard

Staví na adaptivním základu výše (`LayoutFor`, stupeň `t`, velká plocha `e`, okraje a strop pro ultrawide). Hodiny
a sekce Připravujeme v Classic Grid se oproti základu přesunuly (viz Hodiny).

### Architektura

- **Jedna sada prvků.** `HubHome` vlastní úvod (eyebrow, titulek, podtitulek), jedny hodiny `HubClock`, jednu
  `ModuleCard` na modul, jednu `PlannedModuleCard` na placeholder, jeden `HomeDashboard` nad jedním
  `HomeDashboardData` a jeden `ToolTip`. Vlastnost `HubHome.Mode` (`HomeLayoutKind`) mění jen prezentaci prvků
  (`CardPresentation` Card, Row, Dock, Line; `OverviewPresentation` Panel, Hero, Editorial), texty úvodu a jejich
  umístění. Přepnutí nic nevytváří, neodebírá, nepřihlašuje ani neuvolňuje. Test ověřuje stejné instance prvků po
  100 přepnutích a GDI/USER bez nárůstu.
- **Katalog režimů.** `HomeLayouts` (Core) drží stabilní ID, `Resolve` (neznámé nebo chybějící ID → Classic Grid)
  a `Stored` (výchozí režim se nezapisuje). `HomeLayoutCatalog` (Shell) k nim přidává název a český popis; z něj čte
  Shell i Nastavení.
- **Navigace a životní cyklus beze změny.** Položky ve všech režimech volají stejné `MainForm.OpenModule` jako dříve
  (nová záložka nebo aktivace existující). Placeholdery nejsou nikde interaktivní ani v pořadí Tab.

### Režimy

| Režim | Úvod | Aplikace | Přehled | Malá plocha |
| --- | --- | --- | --- | --- |
| Classic Grid (výchozí) | „Váš pracovní prostor“ | adaptivní mřížka karet z RN-03.1 základu | žádný, nic nečte (bod 4) | Připravujeme přes celou šířku, hodiny pod nimi |
| Dashboard Workspace | „Pracovní přehled“ | svislý panel vlevo s vlastní plochou (`Chrome`) a svislou linkou: řádky se zmenšenou kresbou, názvem, popisem a šipkou, pod nimi Připravujeme s čárkovaným rámečkem glyfu; šířka `0,26 × š` v mezích 300 až `360 + 60t + 160e` px | otevřené sekce ve dvou sloupcích s jemnými linkami, šířka nejvýše `1800 + 900e` px | pod 1000 logických px řádky ve 2/1 sloupcích nad přehledem |
| Application Dock | „Přehled dne“ | vodorovný pás vlevo dole: dlaždice s glyfem a názvem, aktivní linka u otevřeného modulu, tooltip s popisem a verzí; Připravujeme oddělené mezerou a čárkovaným obrysem | dominantní, až čtyři sloupce se svislými linkami, větší lehké písmo | dock se zalomí do více řad; pod 320 px zbývajícího místa hodiny pod dockem |
| Editorial Workspace | „Váš pracovní prostor“ v lehkém řezu `36 + 20t + 6e` pt | typografický seznam vlevo (42 % rámce): glyf, název, popis, verze, šipka, tenké linky; Připravujeme stejně tlumeně | vpravo od úrovně seznamu, od 860 px ve dvou sloupcích | pod 1000 px jeden sloupec |

Dock, Editorial a přehled používají rámec z `LayoutFor` (strop `min(3000, max(1200, 2 × výška))` pro Dock, 2600 px
pro Editorial). Na velké ploše (`e > 0`) rostou položky i přehled se stupněm `t + 0,4e` jako karty Classic Grid.

### Hodiny

- Ve všech režimech vpravo dole: pravý okraj obsahu, spodní okraj `24 + 12t` px nad stavovou lištou. Když je obsah nad
  hodinami delší než okno, hodiny následují za ním (svislý posun), nikdy přes něj. Bez dekorativní karty.
- Velikosti `80 + 30t` (čas, lehký řez), `18 + 6t` (datum) a `14 + 4t` (týden a jmeniny) logických px, tedy 80–110,
  18–24 a 14–18 px. Zmenšení pod 80 px ze základu (64 px) zrušeno.
- Když se hodiny pod obsahem nevejdou do výšky okna (např. dvouřádkový svátek na 1920 × 1080), stupeň hodin se
  snižuje po 0,25 až k 80 / 18 / 14 px; teprve potom hodiny následují za obsahem.
- Název svátku (`CzechCalendar.HolidayName`) má vlastní řádek pod jmeninami, zalamuje se a je v přístupném názvu.
  Šířku hodin neurčuje (dlouhý název 17. 11. se zalomí), výšku ano.
- P3-01: `ContentSizeChanged` vyvolá přeskládání jen při změně šířky nebo výšky řádků, běžná minuta nikdy. Nová
  událost `DayChanged` obnoví přehled pro nový den. Časovač, plánování na minutu a systémové události se nezměnily.

### Přehled – zdroje dat a pravidla aktualizace

| Sekce | Zdroj | Aktualizace |
| --- | --- | --- |
| Stav aplikace | snímek, který `MainForm.RefreshStatus` už skládá pro stavovou lištu: stav, počet modulů, otevřené záložky (`HubHeader.TabOrder`), moduly s chybou uvolnění (`ModuleHost.FaultedModules`) | stávající časovač stavové lišty (150 ms); `HomeDashboardData.SetShell` propustí jen skutečnou změnu |
| Úlohy | `TaskService.Snapshot` ze stejného snímku: počet běžících, první úloha a průběh, poslední chyba; odkaz „Přehled úloh“ otevře stávající dialog stavové lišty | dtto, bez druhého časovače a dotazu |
| Calendar | `CalendarTransfer.Read` nad složkou Calendaru (stejné čisté čtení jako záloha: kontrola místního úložiště, žádná složka ani zámek se nevytváří), `CalendarQueries.Upcoming` na 14 dní, nejvýše 5 poznámek a počet dalších; odkaz „Otevřít Calendar“ běžnou navigací | při zobrazení a při novém dni |
| Zálohování | `BackupScheduleStore.Load()` (zapnutí, interval), nové `AutomaticBackups.LastSuccess()` (čte `automatic-state.json`, nic nevytváří), upozornění `ShellBackupScheduler.Notice` | při zobrazení a při události `ShellBackupScheduler.Changed` |

- Čte se jen při viditelném Domů v režimu s přehledem a neminimalizovaném okně: přechod z Classic Grid, návrat
  z modulu nebo Nastavení, obnovení okna, nový den, změna stavu plánovače. Přepnutí mezi dvěma režimy s přehledem
  nečte. Classic Grid, skrytý Domů a minimalizované okno nečtou nic, ani při události plánovače.
- Čtení běží mimo UI vlákno (`Task.Run`); probíhající čtení se nezdvojí, nejvýš na něj naváže jedno další. Po zavření
  okna se pozdní výsledky zahodí. Zobrazení přehledu nespouští zálohu, síťový požadavek ani inicializaci modulu.
- Stavy: načítání, připraveno, prázdné (nic v příštích 14 dnech), nedostupné (zdroj v hostiteli není, např. izolovaný
  test), chyba (s českým vysvětlením; novější schéma Calendaru zvlášť) a neaktuální (čtení selhalo po úspěšném,
  zůstanou poslední data s upozorněním). Syntetické zdroje testů jsou v sekci Stav aplikace viditelně označené.

### Integrace, které nejsou bezpečně dostupné

- **Synapse (počet feedů, poslední aktualizace, chyby):** údaje drží katalog SQLite modulu, ke kterému přistupuje jen
  modul přes svůj worker, migraci a zámky. Čtecí rozhraní bez otevření katalogu neexistuje, proto sekce není.
  Návrh: modul při každé změně zapíše malý souhrn (počet feedů, čas a výsledek poslední aktualizace) do vlastního
  souboru nebo zveřejní kontrakt souhrnu, který Shell čte bez inicializace; samostatné zadání.
- **Pathfinder (oblíbené odkazy):** `links.json` pojem oblíbených nemá a jeho schéma se měnit nesmí; sekce není.
  Návrh: po migraci RH-068 doplnit do schématu příznak oblíbenosti a čtecí API.

### Nastavení a persistence

- Vzhled › Domovská obrazovka (`HomeLayoutPicker`): čtyři volby s náhledem kresleným kódem v barvách motivu (schéma,
  ne živá instance Domů), názvem, popisem a indikátorem (kruh s tečkou a akcentní rámeček). Volby tvoří skupinu
  přepínačů: Tab jen na vybranou volbu, šipky, Home, End, mezerník a myš; role RadioButton se stavem Checked.
- Výběr nic nemění. „Použít rozložení“ zavolá `MainForm.ChangeSettingsLayout`: nastaví `HubHome.Mode` a uloží
  nastavení Shellu stejně jako motiv. Záložky, moduly, koncepty a úlohy zůstávají. Řádek „Používáte: …“ ukazuje
  použitý režim.
- `settings.json` a payload zálohy Shellu viz Rozhodnutí o kompatibilitě. `MainForm` drží uložené ID, takže neznámé
  ID novější verze přežije uložení jiných hodnot. Ve sloučení obnovy patří režim do skupiny Vzhled (rozdílný režim je
  konflikt Vzhledu, převzetí převezme motiv i režim).

### Přístupnost, motivy a prostředky

- Pořadí Tab: moduly, potom odkazy přehledu; hodiny, placeholdery a popisky mimo. Fokus je viditelný ve všech
  prezentacích, přehled má přístupný popis všech sekcí.
- Světlý, tmavý a vysoký kontrast (systémové barvy) ve všech prezentacích; změna motivu nemění režim.
- Písma popisků se vyměňují jen při změně velikosti nebo rodiny a staré se uvolní. Přehled nemá časovač ani odběr
  kromě události svých dat; odběr plánovače se odpojí při ukončení.

### Odchylky a omezení

- Classic Grid nezobrazuje přehled (zadání to dovoluje), aby zůstal čistým spouštěčem a nic nečetl.
- Popisek „Připravujeme“ v docku je jen nad první řadou; zalomené placeholdery pozná uživatel podle čárkovaného obrysu.
- Snímky větší než obrazovka (3440 × 1440, 3840 × 2160) a měřítka 150 a 200 % kreslí jen plochu Domů přes
  `DrawToBitmap` (header a stavová lišta se tak dřív kreslily prázdné). Rozměry plochy uvádí `rn031-sizes.txt`.
- Na 4K při 100 % zůstává písmo malé vůči ploše, stejně jako v základu; běžné 4K měřítko 150–200 % je ověřené.

## RN-04 – Release Qualification

Kvalifikace nad předávacím commitem `e9c3c1c`. Od něj do začátku RN-04 nevznikly žádné další změny (větev, origin
i pracovní strom souhlasily); `origin/main` (`66cf0b1`) je předkem větve a zůstává beze změny.

### Nálezy nezávislého review RN-03.1

| Nález | Ověření proti kódu | Řešení | Soubory | Regresní testy |
| --- | --- | --- | --- | --- |
| P2-01 – čtení po deaktivaci | Potvrzeno: smyčky `RefreshCalendarAsync` a `RefreshBackupsAsync` kontrolovaly jen `_stopped` | Navazující čtení jen při `Active`. Běžící čtení smí doběhnout a publikovat; požadavek z doby skrytí obslouží obnova, kterou provádí každá aktivace (`HubHome.UpdateActivity`), a za běžícím čtením se nikdy nespustí paralelní. Po `Stop` se nic nepublikuje ani nevyvolá | `HomeDashboard.cs` | `UI RN-04 P2-01: a deactivated overview …` (řízené dokončování čtení: deaktivace s čekajícím požadavkem, návrat Domů, rychlé skrytí a zobrazení, nejvýš jedno čtení najednou, `Stop` během čtení), `UI RN-04 P2-01: closing the home …` (zavření okna během čtení). Test s původní podmínkou smyčky selže (ověřeno) |
| P3-01 – počet dnešních poznámek | Potvrzeno: nadpis počítal jen z pěti zobrazených | `CalendarOverview.TodayCount` z celého výsledku `CalendarQueries.Upcoming` včetně vícedenních poznámek, před omezením; seznam pět položek a řádek „a N dalších“ zůstávají; skloňování 1 / 2–4 / 5+ | `HomeDashboard.cs` | `RN-04 P3-01/P3-02: Calendar headline …` (0, 1, 3, 5, 7), `UI RN-04 P3-01: today's count …` (0, 1 vícedenní, 3, 7 se dvěma dalšími a skončenou poznámkou) |
| P3-02 – relativní data neaktuálních dat | Potvrzeno: „Dnes“ a „Zítra“ se odvozovaly od `Today` zachovaného snímku | Neaktuální snímek používá jen absolutní data (`ne 6. 12.`, `so 5. 12. – 8. 12.`) a nadpis „Poznámky načtené 6. 12.“; upozornění na neaktuálnost zůstává; úspěšné čtení vrátí relativní popisky | `HomeDashboard.cs` | `UI RN-04 P3-02: a failed read after midnight …` (FakeTime 23:59 → 0:00, selhání zdroje, obnova) |
| C1 – kompatibilita při downgradu | Potvrzeno chování starších verzí, viz níže | Bez změny schématu a bez oslabení validace; zdokumentované omezení a bezpečný postup | dokumentace | stávající `RN-03.1: homeLayout in settings.json …`, `RN-03.1 Shell: the home layout travels in payload v1 …` |

Při kontrole přehledu se navíc našla drobná chyba z RN-03.1: probíhající vícedenní poznámka měla popisek „do Zítra“
nebo „do Dnes“. Nově končí datem jako v Calendaru („do 8. 12.“). Test `Settle` čeká i na čtení spuštěné ze stavu
připraveno (`HomeDashboardData.Busy`), aby testy přehledu nezávisely na časování.

### C1 – kompatibilita nastavení a záloh

- **Aktualizace (starší data v nové verzi):** `settings.json` bez `homeLayout` i payload Shellu bez pole se čtou beze
  změny jako Classic Grid. Známé ID se použije. Neznámé formálně platné ID (z novější verze) se zachová a zobrazí se
  Classic Grid; uložení jiných hodnot ho nezahodí. Formálně neplatné ID se odmítne stejně jako jiné neplatné hodnoty
  schématu 1 (zápis se zablokuje, data se nemění). Pokrývají to testy `LayoutSettingsFile` a `ShellComponentTests.HomeLayout`.
- **Downgrade (nová data ve starší verzi):** Shell 0.5.0 a starší čtou `settings.json` s pevným seznamem klíčů
  a payload Shellu s `UnmappedMemberHandling.Disallow` (ověřeno v kódu `main`). Soubor s `homeLayout` proto starší
  verze načte jako neplatný: použije výchozí hodnoty, zobrazí upozornění a zablokuje zápis, takže soubor nepřepíše.
  Obnovu nastavení Shellu ze zálohy s tímto polem odmítne už při přípravě. Ostatní data to neovlivní.
- **Kdo je dotčen:** jen uživatel, který zvolil jiné rozložení než Classic Grid. Výchozí rozložení se nezapisuje, takže
  soubor i záloha jsou bajtově ve formátu starší verze.
- **Bezpečný postup před návratem ke starší verzi:** v Nastavení › Vzhled › Domovská obrazovka použít Classic Grid
  (klíč zmizí), teprve potom spustit starší verzi; zálohu určenou pro starší verzi vytvořit až po přepnutí.
- Změna schématu ani migrace nejsou potřeba; oslabení striktní validace by snížilo ochranu proti poškozeným datům.

### Další rizika dashboardu

| Oblast | Posouzení |
| --- | --- |
| Životní cyklus čtení | Čtení se spouští jen z `Refresh` (aktivní Domů) a z události plánovače (jen při `Active`); příznaky běhu se nastavují synchronně na UI vlákně, pokračování běží na něm. Opraveno P2-01 |
| Invalidace a přepočet rozložení | `OnDataChanged` porovná výšku pro aktuální šířku; změna výšky vyvolá `HeightChanged` a přeskládání Domů, jinak jen překreslení a umístění odkazů. Ověřeno testy RN-03.1 (geometrie, dlouhý svátek) a RN-04 (sedm poznámek) |
| Velikost a délka textu | Řádky se zalamují podle šířky sloupce, hodiny se zmenší jen do 80 px; testy geometrie bez překryvu a ořezu |
| Očekávané chyby zdrojů | `IOException`, `UnauthorizedAccessException`, `InvalidDataException`, `JsonException`, `NotSupportedException`, `ArgumentException`, `SecurityException`, `UnknownSchemaException` → chyba nebo neaktuální data; jiné výjimky se neskrývají |
| Pozdní výsledky | Po `Stop` (zavření Domů, ukončení) se zahodí; test zavření okna během čtení |
| Zálohování a obnova | Čtení jsou bez zámku a nic nezapisují. Čtení během zápisu evidence záloh nebo obnovy může selhat; výsledkem je chyba nebo neaktuální data, ne zápis. Obnova probíhá v Nastavení, po návratu Domů se data načtou znovu |
| Uvolnění prostředků | Přehled nemá časovač; odběr plánovače se odpojí v `Stop`, odběr dat v `Dispose`; písma se uvolňují. Test 100 přepnutí bez nárůstu GDI/USER |
| Jediný model | Všechny režimy čtou jeden `HomeDashboardData`; přepnutí mezi režimy s přehledem nečte znovu |
| Uložení a obnova layoutu | `MainForm.CaptureSettings` vždy přenese uložené ID; test restartu Shellu a zálohy Shellu |

### R2 – nestabilní test Pathfinderu

- **Příčina (testová infrastruktura, ne produkční kód):** WinForms vyvolá `Click` jen tehdy, když `WindowFromPoint`
  v bodě uvolnění vrátí ovládací prvek. Testovací okno se vytvářelo s `TopMost = true` ještě před zobrazením. Na tomto
  počítači (Windows 11, build 26300, testový proces na pozadí) zobrazené okno příznak `WS_EX_TOPMOST` nemělo (ověřeno
  `GetWindowLong`), takže v bodě kliknutí leželo okno jiné aplikace. Při kontrole to bylo maximalizované okno Edge
  (`Chrome_RenderWidgetHostHWND`). Kliknutí na tělo dlaždice proto nic neotevřelo, kdežto Kopírovat a Nabídka
  (zpracované v `OnMouseUp`) fungovaly. Proto selhávala vždy první aserce („Tile: body click must open once“)
  a selhání záviselo na tom, co bylo zrovna na obrazovce.
- **Důkazy:** izolovaná reprodukce 40 z 40 běhů selhala s diagnostikou okna v bodě kliknutí; samostatný pokus mimo
  testy potvrdil, že `SetWindowPos(HWND_TOPMOST)` po zobrazení příznak nastaví a bod pak patří testovacímu oknu.
- **Oprava:** `TopMost` se nastaví až po zobrazení (WinForms tím volá `SetWindowPos`). Před kliknutím na tělo test
  ověří předpoklad, že v bodě kliknutí je karta, a jinak selže se jménem třídy a procesu zakrývajícího okna místo
  zavádějící aserce. Aserce, opakování ani čekání se neměnily. `ItemCard` se nemění.
- **Ověření:** po opravě 40 z 40 izolovaných běhů prošlo za stejného zakrývajícího okna; výsledky celé sady `--ui`
  v Testech RN-04.
- **Zbývající riziko:** okno ve vyšší vrstvě Windows (například systémová oznámení nebo jiné okno TopMost v daném
  bodě) může bod stále zakrýt; test pak selže s explicitní hláškou o prostředí. Stejný vzor (`TopMost` před zobrazením)
  má `FluentComboBoxTests`; ten na `WindowFromPoint` nezávisí a ve sadě `--fluent-combo` prošel 2/2.

### Dialogy, které musel odkliknout uživatel

- **Projev:** během regrese RN-04 zůstal v sadě `--radimnexus` otevřený dialog „Testovací modul 2 – zavření se
  nepodařilo dokončit“ (test `UI RN-02.1: a failed release removes the tab …`) a uživatel ho musel zavřít ručně.
  Test přesto prošel, protože dialog našel; sada ale čekala 1 407 s a výsledek závisel na zásahu uživatele.
- **Příčina (testová infrastruktura):** pomocník `Answer` v `RadimNexusTabsTests` posílal `WM_COMMAND` s ID
  požadovaného tlačítka. MessageBox, který má jen OK, dává tomuto tlačítku na tomto systému ID 2 (`IDCANCEL`)
  a po stisku vrací OK. Zpráva s ID 1 nepatřila žádnému prvku a dialog ji ignoroval. Ověřeno sondou: OK → ID 2,
  OK/Zrušit → 1/2, Ano/Ne → 6/7. Dialogy s volbou proto fungovaly a selhávaly jen informační dialogy.
- **Oprava:** pomocník najde skutečné tlačítko (`GetDlgItem`), pro OK bez Zrušit použije ID 2 (stejně jako už
  `UpstreamUiRegressionTests` a průchody F2). Dialog bez očekávaného tlačítka zavře a test selže, místo aby čekal.
  Aserce se neměnily, produkční kód se nemění.
- **Ověření:** tři testy s dialogy RN-02.1 samostatně za 2,7 s bez zásahu; celé sady v Testech RN-04.

### Průchody Synapse v publikovaném kandidátovi

Průchody `tests/RadimHub.XmlFeedExplorer.F2` běží uvnitř publikovaného `RadimHub.Shell.exe` přes startup hook
s izolovaným datovým kořenem (`RADIMHUB_ISOLATED_ROOT`); skutečná data uživatele se nepoužijí. Spouštěč vychází
z `artifacts/spb-08/journeys.py`, ale při překročení limitu ukončí jen vlastní podproces (původní `taskkill /IM`
by ukončil i spuštěnou aplikaci uživatele). Důkazy jsou v `artifacts/rn04/journeys/` (mimo Git).

| Průchod | Výsledek | Rozbor |
| --- | --- | --- |
| F21, F4 + H2, F41, H21, H21L, H3, F5, F51, F61, F62, G1, G2, G3, G45, G4151, G62, H1, UX005, UX5B, V6A, V6B, V6C, V6C_FINAL | Prošlo | 22 průchodů napoprvé |
| G31 | Prošlo po opravě průchodu | Emulace restartu modulu mazala jen `_initialized`; od RN-02.1 hostitel eviduje otevřené kontexty v `_open` a modul s otevřeným kontextem znovu neinicializuje. Otevření proto selhalo a dialog „Modul nelze otevřít“ držel průchod až do limitu 1 200 s. Průchod nyní maže i `_open` jako zavřená záložka (`5f7a458`). Produkční zavření záložky `_open` čistí (`ModuleHost.CloseAsync`) |
| F2, F3, F31 | Selhává, zastaralé (RH-050 J4) | F3 a F31 končí stejně jako v SPB-08 („manual singleton selection“, „XML follows selected row“). F2 čeká na dialog „Politika feedu“, který `main` odstranil; dnes ho drží validační dialog „Semantic vyžaduje potvrzenou revizi mapování“. Sestavení SPB-08 (`main`) se zasekne na stejném dialogu. F31 jednou selhal na `CLIPBRD_E_CANT_OPEN` (schránku držel jiný proces); dvě opakování skončila na kroku J4 |
| F6 | Selhává, nesouvisí s RH-066 | Otevření Prismu odmítne „Sdílené služby Prismu patří k jiné datové složce“: průchod podstrčí `ModuleHost` jinou datovou složku až po složení Shellu, služby Prismu zůstanou navázané na původní. Sestavení SPB-08 (`main`) nyní selže stejně („… Image Converteru …“). Složení služeb Prismu (`ShellComposition`) a jejich kontrola datové složky (`ConverterWorkspace`) jsou proti `main` beze změny; první otevření modulu v `ModuleHost.Open` se chová stejně. Podle AGENTS.md se dál nezkoumá |

### Kontrola celého rozsahu RH-066

| Oblast | Ověření |
| --- | --- |
| Branding | Zobrazované označení RadimNexus, logo obou motivů, ikona EXE, O aplikaci, názvy modulů, technická identita: `--radimnexus` (RN-01), `--branding`. Při kontrole textů se našla a opravila dvě hlášení nastavení Shellu se starým názvem (`ShellSettingsStore`). `RadimHub.XmlWorker.exe`, assembly, namespace, ID modulů a datová složka zůstávají |
| Navigace a záložky | Domů, jedna záložka na modul, aktivace, zavírání a výběr sousední, přetažení, nabídky, přetečení, zkratky, ochrana konceptů a úloh, souběžné zavírání: `--radimnexus` (RN-02, RN-02.1) |
| Domovská obrazovka | Čtyři režimy, okamžité použití, persistence a restart, zachování záložek, adaptivita, hodiny, česká data, neinteraktivní placeholdery, skutečná data přehledu: `--radimnexus` (RN-03, RN-03.1, RN-04), `--shell-ui`, `--settings-ui` |
| Bezpečnost dat | Writer gates, Blocked, restore lifecycle, rollback, koncepty, faulted moduly a odmítnutí obnovy, shutdown, kompatibilita dat: `--settings-*`, `RadimHub.Restore.Tests`, `RadimHub.Backup.Tests`, `--settings-published` |
| Kalendářní údaje | Úplný název 17. 11. „Den boje za svobodu a demokracii a Mezinárodní den studentstva“ v `CzechCalendar`; pokrytí: Calendar `DataTests`, `UiTests` (hlavička dne), `RN-03.1: clock shows the holiday …`, `UI RN-03.1: clock holds … long holiday name`. Jmeniny ani pohyblivé svátky se neměnily |

## RN-05 – Kompas Pathfinderu a pozadí pracovních ploch

### Schválené zadání (7. 12. 2026)

Uživatel vybral návrh B a jeho dopracování z náhledů v `artifacts/pathfinder-logo/` (`preview-pcb.png`,
`preview-b3.png`) a schválil zapracování do této větve. Sloučení do `main` proběhne později společně se zbytkem
RadimNexus.

- **Kompas Pathfinderu.** Motiv sítě uzlů nahradí kompas v jazyce ostatních modulů:
  - obrysová kresba v akcentu Pathfinderu s průsvitnou výplní a posunutou tlumenou kopií ciferníku;
  - rysky světových stran a jehla k severovýchodu s vyplněnou severní polovinou;
  - středový uzel převzatý z dosavadního motivu;
  - spoje tištěných obvodů s ploškami. Hlavní spoj pokračuje ze směru jehly ven z ciferníku jako „nalezená cesta“.
- **Jeden model.** Karta Domů, hlavička postranního panelu, pozadí a kompaktní značka vznikají z jednoho modelu podle
  designového standardu. Kompaktní značka zachová ciferník, jehlu a hlavní spoj; pro 16–20 px má silnější tahy
  a vynechá středový uzel.
- **Tray ikona a ikona okna Pathfinderu.** Kompaktní značka na tmavém zaobleném podkladu. ICO a PNG se odvozují
  ze sdíleného modelu deterministickým nástrojem, nekreslí se ručně.
- **Pozadí pracovní plochy jako standard všech modulů.** Pozadí (režim Background) se stane povinnou součástí
  vizuálního profilu. Pracovní plochy Pathfinderu, Prism, Synapse a Calendaru ho budou kreslit jednou sdílenou
  komponentou:
  - pravý dolní roh, částečně oříznutý, nízká jednotná sytost a akcent modulu podle motivu;
  - jen v prázdných místech, nikdy pod textem;
  - vypnuté v úzkém okně a ve vysokém kontrastu;
  - kresba uložená v mezipaměti podle velikosti, motivu a DPI.
- **Ověření.** Cílené testy modelu a režimů, povinná vizuální kontrola dotčených obrazovek v obou motivech, malém okně
  a DPI 100–200 %, aktualizace standardu, CHANGELOG dotčených komponent a sestavení `artifacts/current`.
- **Upřesnění uživatele (7. 12. 2026):** pozadí má vypadat jako ve schváleném náhledu – velký tlumený motiv
  modulu v pracovní ploše vpravo dole (režim Background, ne Hero).

### Implementace

- **Model kompasu:** `src/Shared/VisualIdentity/CompassArtwork.cs` (`CompassGeometry.Default`, `CompassArtwork.Draw`,
  `DrawTile`) nahradil `ConnectionArtwork.cs`. Motiv `ModuleMotif.Connections` se jmenuje `Compass`, také v adaptéru
  Shellu (`ModuleArtwork.Compass`). Kresba: ciferník s výplní a tlumeným duchem (jen Hero), rysky, jehla 45° se
  severní polovinou v akcentu, neprůhledný hub, tři spoje s otevřenými ploškami. Hlavní spoj pokračuje ve směru jehly.
  Compact je výřez `CompactFrame` téhož plátna; pod 22 px zařízení má silnější tahy a nemá hub.
- **Ikona:** `tools/RadimHub.BrandingAssets pathfinder <ico> <png> [náhled]` vykreslí každý rámec ICO
  (16, 20, 24, 32, 40, 48, 64, 128, 256 px) a PNG 512 px přímo z `DrawTile`. Nástroj kompiluje sdílené zdroje
  `VisualIdentity`. Cesta RadimNexus nástroje se nezměnila. `Rozcestnik.ico` a `.png` jsou přegenerované.
- **Pozadí pracovních ploch:** nová veřejná komponenta `WorkspaceBackdrop` v `RadimHub.Controls`. Pravidla
  (umístění, obsazená místa, vypnutí, mezipaměť) popisuje [designový standard](MODULE_DESIGN_GUIDELINES.md), část 6.
  Napojení:
  - Pathfinder: panel karet (`Form1`);
  - Prism: `ConverterFileList` v dokreslení pod řádky, s celým překreslením po vodorovném posunu;
  - Synapse: `ExplorerSectionView` pro sekce bez roztaženého obsahu (Přehled);
  - Calendar: `DaysPanel` a `DayRow` (obsazené jsou záhlaví dne, poznámky, editor a místo nápovědy pro přidání).

### Testy RN-05 (7. 12. 2026, nově naměřené)

Release build solution se zamčenými závislostmi: 0 chyb, 0 upozornění.

| Sada | Výsledek | Poznámka |
| --- | --- | --- |
| `RadimHub.Tests --module-design` | 15/15 | Nové: změny modelu kompasu ve všech režimech, rámce ICO = `DrawTile`, čitelnost jehly, ciferníku a spoje při 100–200 %, 5 testů `WorkspaceBackdrop` |
| `--branding` | 6/6 | Tray a ikona okna Pathfinderu = vložené ICO |
| `--shell-ui` | 13/13 | Včetně `ModuleIdentityTests` (karta, záložka) |
| `--rozcestnik-theme` | 10/10 | Přepnutí motivu Pathfinderu |
| `--rozcestnik-perf` | 6/6 | Vykreslení karet s pozadím panelu |
| `--xml-feed-explorer-f1` | 5/5 | Sekce Synapse |
| `--file-list`, `--image-workspace` | 1/1, 28/28 | Seznam a pracovní plocha Prism |
| `RadimHub.Kalendar.Tests --ui` | 40/40 | Řádky dnů, editor, přehled, artwork |

Rozsah: změna se týká sdílené kresby, nové komponenty a malování ploch čtyř modulů. Data, úložiště, zálohy
a Shell mimo kresbu se nemění, proto neproběhly datové, obnovovací ani distribuční sady.

Úprava testu: hierarchie krytí režimů se měří 90. percentilem alfy místo maxima. Maximum měří jen místo, kde se
překrývá několik průsvitných vrstev (hub kompasu), a v Hero se saturuje. Hierarchie Background < Hero < Compact platí
nadále při všech čtyřech DPI.

### Vizuální kontrola

Snímky byly pořízené do `artifacts/rn05/` (mimo Git) a po kontrole na žádost uživatele smazané spolu s návrhy
v `artifacts/pathfinder-logo/`. Znovu je vytvoří `RadimHub.Tests --module-design --screenshots <složka>`,
`--converter-workspace-release <složka>` a `RadimHub.Kalendar.Tests --ui --screenshots <složka>`, náhled rámců ICO
třetí argument nástroje `pathfinder`. Kontrolované snímky:
- Pathfinder: `artwork-workspace-dark|light.png`, `module-cards-*.png`, `artwork-hero-*.png`, `artwork-background-*.png`;
- Calendar: `kalendar/block3/overview-*.png`, `narrow-*.png`;
- Prism: `prism/Dark|Light.png`;
- Synapse: `backdrop-synapse-dark|light.png`;
- náhledy kresby a rámců ICO (`app-artwork.png`, `icon-frames.png`).

Ověřeno: motiv je v obou motivech v pravém dolním rohu, ořízne se okrajem a nezasahuje do karet, řádků, textů ani
„Přehled změn“. V úzkém okně Calendaru (784 × 521) se nezobrazí. Ikona je čitelná od 16 px. Měřítka 100–200 %
pokrývá automatické vykreslení kresby (`ArtworkRegression` Modes, `Dpi`).

### Známá omezení RN-05

- Pozadí se zobrazí jen tam, kde je volné místo: v plné pracovní ploše (mnoho karet, plný týden, dlouhý seznam,
  Synapse sekce s roztaženým obsahem) se záměrně nezobrazí.
- Umístění při skutečném DPI monitoru nad 100 %, přesun mezi monitory a vysoký kontrast nebyly ručně ověřeny.
  Velikost se násobí `DeviceDpi / 96` a ve vysokém kontrastu se kresba nevykreslí; obojí plyne z kódu, ne z měření.
- Název UI testu „the network has a separate area…“ v `ModuleDesignTests` zůstal z původní sítě; testuje oddělení
  kresby od textu a platí i pro kompas.

## RN-06 – Final Closure (7. 12. 2026)

### Schválené zadání

Uživatel 7. 12. 2026 zadal uzavření RH-066 a aktualizaci plánu dalšího vývoje:

- **Poslední funkční úprava:** odstranit samostatnou verzi aktivního modulu z horní lišty vedle záložek a zobrazit
  ji ve stavové liště. Název a verze odpovídají aktivnímu modulu a mění se s přepnutím záložek; na Domů se verze
  modulu nezobrazuje; verze RadimNexusu zůstává dostupná; dynamické záložky beze změny; do horní navigace nic
  nepřibývá; vzhled stavové lišty zůstává konzistentní.
- **Závěrečné review celého rozsahu RH-066:** životní cyklus modulů a záložek, bezpečné zavírání, rozpracovaná práce,
  nastavení, profily, zálohování a obnova, Domů a čtyři layouty, dashboard a jeho poskytovatelé, hodiny a kalendářové
  údaje, grafické prostředky, DPI, resize a motivy, regrese modulů, konzistence rebrandingu, kompatibilita dat,
  ukončení aplikace a chybové stavy. Opravit relevantní problémy, neprovádět nesouvisející refaktoring, odlišit
  dřívější chyby od regresí RH-066; zásadní problémy zdokumentovat a nemergovat.
- **Roadmapa:** nová kapitola RH-072 Adaptive Desktop Experience (ADX) s etapami ADX-00 až ADX-09, pod ní RH-061
  Live Module Cards a RH-069 InfoCenter; samostatná kapitola RH-071 System Tray Integration; rozšíření RH-041
  o automatickou konverzi ve sledovaných složkách Prismu; provázání RH-011, RH-012, RH-014, RH-015, RH-017, RH-039,
  RH-040, RH-067, RH-068; kandidáti (Keyboard Shortcuts Manager, Multi-Monitor Workspace) a zamítnuté návrhy;
  podrobná specifikace [ADAPTIVE_DESKTOP_EXPERIENCE.md](ADAPTIVE_DESKTOP_EXPERIENCE.md). ADX, InfoCenter, Theme
  Studio, System Tray Integration ani sledované složky se neimplementují.
- **Kvalifikace, commit, push a merge `feature/radimnexus` do `main`** jsou schválené (fast-forward preferován), finální
  publikace z `main` do `artifacts/current`; bez force push, bez tagu a GitHub Release, pracovní větev se nemaže.

### Implementace

- `HubHeader`: štítek `HeaderVersion` odstraněn; v horní liště zůstává jen titulek Nastavení. Přístupný název
  headeru dál uvádí aktivní modul a jeho verzi (bez vizuálního prvku).
- `HubStatusBar.SetModule(ModuleInfo?)`: štítek `StatusModule` „Název · vX.Y.Z“ vpravo před počtem běžících úloh,
  šířka podle textu (nejvýše 260 px při 96 DPI), při nedostatku místa ustupuje nejdřív text úlohy. Barvy přebírá
  z palety stavové lišty jako ostatní štítky.
- `MainForm`: `ShowHome` a vstup do Nastavení údaj vyprázdní, `OpenModule` ho nastaví. Přepnutí záložkou, klávesovou
  zkratkou, kartou, návratem z Nastavení i aktivace sousední záložky po zavření vedou přes tyto cesty.

### Závěrečné review RH-066

Prošlo kód s nejvyšším rizikem a navázalo na review a regresi RN-04, která pokryla celý rozsah:

| Oblast | Zjištění |
| --- | --- |
| Hodiny (`HubClock`) | Časovač běží jen na viditelném Domů v neminimalizovaném okně; `SystemEvents` se odhlašují při zničení handle i `Dispose`; fonty se uvolňují. Bez nálezu |
| Dashboard (`HomeDashboardData`) | Čtení mimo UI vlákno, po `Stop` a deaktivaci se výsledky nezveřejní ani nespustí další čtení (P2-01 z RN-04); `BackupsChanged` přichází z plánovače na UI vlákně. Bez nálezu |
| Domovská obrazovka a karty | Vlastněné fonty štítků se při změně měřítka i `Dispose` uvolňují; měřicí `Graphics` jsou statické na dobu procesu (záměrně). Bez nálezu |
| Záložky, zavírání a ukončení | Kód beze změny od RN-04 kromě přepínání údaje ve stavové liště; testy záložek RN-02.1, RN-04 a nový RN-06 prošly (jedno časově nestabilní selhání RN-02.1 viz Testy) |
| `WorkspaceBackdrop` (RN-05) | Odhlášení událostí v `Dispose`, přepočet při změně DPI a motivu, vysoký kontrast a posuvník kresbu vypnou. Bez nálezu |
| Rebranding | Uživatelské texty Shellu uvádějí RadimNexus; „RadimHub“ zůstává jen v technických identifikátorech (resource, datový kořen), jak RH-066 stanoví |
| Kompatibilita dat | Schémata, datové cesty a kontrakty záloh se v RN-05 a RN-06 nezměnily; `homeLayout` dle RN-04 (C1) |

Nebyl nalezen blokující ani relevantní neblokující problém, opravy nebyly potřeba. Pozorování bez opravy: neočekávaná
výjimka čtení mimo vyjmenované typy by nechala sekci přehledu ve stavu Načítám (nikdy nepozorováno; čtení zachytávají
I/O, oprávnění, formát i schéma).

### Testy RN-06 (7. 12. 2026, nově naměřené)

| Sada | Výsledek | Poznámka |
| --- | --- | --- |
| `--radimnexus` | 46/48 | včetně nového `UI RN-06: the active module's name and version are in the status bar, not in the header` |
| `--shell-ui` | 13/13 | |
| `--settings-ui` | 5/5 | |
| Release build `RadimHub.slnx` | bez chyb | `-p:RestoreLockedMode=true` |

Známá nesouvisející selhání:

- `UI RN-02.1: … drag can be cancelled` („Click after a cancelled drag did not activate“) selhalo jen v plné sadě;
  samostatně dvakrát prošlo. Jde o časově citlivý test simulace myši, RN-06 kód tažení záložek nemění.
- `UI RN-03.1: home grows with the area …` („Grid leaves the area unused at Dark 4 100 % 2544×1271“) selhává stabilně
  kvůli prostředí: test předpokládá obrazovku 2560 × 1440, tento počítač má dva monitory 1920 × 1080 a Windows omezí
  výšku okna na `MaxWindowTrackSize` 1100 px. Test pracuje jen s `HubHome`, který RN-05 ani RN-06 nezměnily
  (diff `365d7c4..HEAD` se ho nedotýká). Na obrazovce 2560 × 1440 prošel v RN-03.1 a RN-04.

Rozsah: změněné jsou header, stavová lišta a navigace `MainForm`; proto celá sada RadimNexus (záložky, Domů, layouty,
dashboard, zavírání), Shell UI a Nastavení. Moduly, data, úložiště a zálohy se nezměnily, jejich sady se neopakovaly;
platí výsledky RN-04 a RN-05.

### Vizuální kontrola

`rn021-*` snímky sady záložek v obou motivech (`artifacts/rn06/shots`, mimo Git): stavová lišta ukazuje vpravo
„Prism · v0.6.0“ před počtem úloh, horní lišta verzi nemá, kompaktní šířka záložek je beze změny.

## Verzování

Číslo verze se v RN-01 až RN-03.1 neměnilo; podle AGENTS.md se zvyšuje až při schváleném vydání. RN-04 (Release
Qualification) verze stanovilo podle skutečného rozdílu proti `main` (`66cf0b1`, vydání RH-050). Návrh z RN-01 počítal
u modulů s PATCH a odložil posouzení kontraktu zavírání záložek; všechny čtyři moduly ho implementují jako nové chování,
proto MINOR.

| Komponenta | Původní verze | Nová verze | Důvod |
| --- | --- | --- | --- |
| Shell | 0.5.0 | 0.6.0 | Nová identita RadimNexus, header a dynamické záložky, Command Center se čtyřmi režimy, hodiny, přehled a volba rozložení; data a technická identita kompatibilní (MINOR) |
| RadimHub.Core | 0.2.0 | 0.3.0 | Nové veřejné API `ModuleHost` pro zavírání záložek (`CloseAsync`, `ModuleCloseResult`, `IsOpen`, `IsClosing`, `IsFaulted`, `FaultedModules`) a `ShellSettings.HomeLayout` / `HomeLayouts`; aditivní (MINOR) |
| RadimHub.Contracts | 0.1.0 | 0.2.0 | Nové volitelné rozhraní `IModuleWorkspaceClose`; `ModuleApi.Version` zůstává 1, moduly bez rozhraní fungují (MINOR) |
| RadimHub.Integration | 1.0.0 | 1.1.0 | Payload Shellu v1 rozšířený o volitelné `HomeLayout` ve skupině Vzhled; dosavadní zálohy platí (MINOR) |
| RadimHub.Backup | 1.0.0 | 1.1.0 | Nové veřejné read-only API `AutomaticBackups.LastSuccess` (MINOR) |
| RadimHub.Restore | 1.0.0 | 1.0.1 | Jediné hlášení brány obnovy uvádí RadimNexus (PATCH) |
| Rozcestník → Pathfinder | 1.14.0 | 1.15.0 | Zobrazovaný název a popis, zavírání záložky s návratem výchozího pohledu (MINOR); schéma 4 beze změny |
| Image Converter → Prism | 0.5.0 | 0.6.0 | Zobrazovaný název a popis, zavírání záložky s uložením konceptu nebo odmítnutím (MINOR) |
| XML Feed Explorer → Synapse | 0.6.0 | 0.7.0 | Zobrazovaný název a popis, zavírání záložky s ukončením instance (MINOR); katalog v15 beze změny |
| Kalendář → Calendar | 0.3.0 | 0.4.0 | Zobrazovaný název a popis, zavírání záložky s uložením rozepsané poznámky (MINOR), úplný název svátku 17. 11. |
| RadimHub.Controls | 0.1.1 | 0.2.0 | Nová veřejná komponenta `WorkspaceBackdrop` (RN-05, schváleno uživatelem 7. 12. 2026) (MINOR) |
| Storage, Profiles, ImageProcessing, XmlFeeds, XmlProcessing, XmlWorker | beze změny | beze změny | Kód se proti `main` nezměnil |

Verze se mění jen ve vlastnosti `<Version>` projektů; AssemblyVersion, FileVersion a InformationalVersion (s commitem)
odvozuje SDK, karty modulů a O aplikaci je čtou přes `ComponentVersion`. Každá vydávaná komponenta má záznam
v CHANGELOG (Contracts dostal CHANGELOG poprvé). Test `Versions` připíná Shell 0.6.0, Core 0.3.0 a Contracts 0.2.0.
Verze jsou připravené ve větvi `feature/radimnexus`; vydané budou až schváleným merge do `main`.

## Testy RN-01

Release build celé solution: 0 chyb, 0 upozornění (TreatWarningsAsErrors). Všechny výsledky jsou nově naměřené
na této větvi 6. 12. 2026, Windows 11, .NET SDK 10. Data jsou dočasná a izolovaná; uživatelská data se nečetla.

Rozsah: změna zasáhla Shell (header, domovskou obrazovku, O aplikaci, branding) a zobrazované řetězce všech čtyř modulů
a knihovny Restore. Proto běžely cílené sady RN-01 a brandingu, servisní a UI sada hlavního projektu, testy Kalendáře
a sady, jejichž očekávání se kvůli přejmenování měnila. Ostatní testovací projekty (ImageProcessing, XmlFeeds,
XmlProcessing, Backup, Profiles, ImageDownloading, ImageBatch) změny nezasáhly a nespouštěly se.

| Sada | Výsledek |
| --- | --- |
| `--radimnexus` (nová, 4 servisní + 3 UI) | 7/7 |
| `--branding` (včetně balíčku bez `assets` a nativních ikon EXE) | 6/6 |
| Servisní sada `RadimHub.Tests` (obsahuje 4 servisní testy RN-01) | 66/66 (po úpravě testu ICO, viz níže) |
| `--ui` (obsahuje 2 UI testy RN-01) | 56/57, selhání R2 viz níže |
| `RadimHub.Kalendar.Tests` | 44/44 |
| `RadimHub.Restore.Tests` (změněné hlášení brány obnovy) | 33/33 |
| `--settings-composition` (obnova, hlášení modulů při zmrazení) | 21/21 |
| `--settings-imageconverter` (Prism v centrální správě profilů) | 34/34 |
| `--settings-ui`, `--settings-backup-ui` (názvy komponent v zálohách) | 5/5, 1/1 |
| `--converter-workspace-release` (verze v O aplikaci) | 1/1 |
| `--settings-published` nad `artifacts/current/RadimHub.Shell.exe` (titulky dialogů zotavení a restartu) | 7/7 |

Ikona: `--branding` čte nativní `RT_GROUP_ICON`/`RT_ICON` z EXE (zdroj ikony Průzkumníka) a `WM_GETICON` okna
(hlavní panel a Alt+Tab) a porovnává je s ICO. Metadata EXE (`ProductName`, `FileDescription`) ověřuje `--radimnexus`.

Nové testy `RadimNexusTests` ověřují SHA-256 originálů, že produkční PNG jsou přesným výřezem originálů a světlá
varianta mění jen pixely písma na `#0B1626` se stejným alfa kanálem, bajtovou shodu vložených prostředků, nové názvy
při nezměněných ID, datových cestách, ID záloh a názvu EXE, metadata EXE, katalog placeholderů a jejich nahrazení
registrovaným modulem, logo při 100–200 % bez deformace, variantu loga v headeru obou motivů, neaktivní placeholdery
(klik myší i programový klik nic neotevře ani nespustí, Tab je přeskočí, kontrast textů ≥ 4,5 : 1).

Upravená očekávání existujících testů: nové názvy v textech, `BrandingTests` ověřují nové SHA-256, povrch motivu
za logem v O aplikaci a variantu písma. Kontrola středového pixelu ICO byla nahrazena podílem plně krytých pixelů,
protože symbol RadimNexus má středem diagonální mezeru (při 16 px tam padne antialiasovaný okraj).

Známé nesouvisející selhání: `UI: item card clicks open, buttons copy and show the menu` („Tile: body click must open
once“) selhalo v `--ui` i samostatně. Test pracuje jen s nezměněným `ItemCard` v samostatném okně TopMost a vyžaduje,
aby okno bylo nahoře v daném bodě obrazovky. Diff Pathfinderu mění pouze texty; `ItemCard.cs` ani test změněny nejsou.
Selhání je evidované jako R2 v [kvalifikaci RH-050](RH-050_QUALIFICATION.md).

## Testy RN-02 (6. 12. 2026, nově naměřené)

| Sada | Výsledek | Poznámka |
| --- | --- | --- |
| `dotnet build RadimHub.slnx -c Release` | 0 varování, 0 chyb | |
| `--radimnexus` | 12/12 | 4 servisní + 8 UI; nové testy RN-02 níže |
| `--ui` | 62/62 | Celá UI sada včetně `ShellUiTests`, `BrandingTests`, `ModuleDesignTests`; R2 tentokrát prošlo |
| servisní sada (bez přepínače) | 66/66 | |
| `--settings-ui` | 5/5 | Nastavení, Zpět, zachování modulu a úloh |
| `--settings-backup-ui` | 1/1 | |
| `--settings-composition` | 21/21 | Skládání `MainForm` |
| `--settings-imageconverter` | 34/34 | Klikání na Domů/Zpět mezi Prism a nastavením |

Nové testy RN-02: záložky jen pro registrované moduly, přepínání tab → tab se zachováním konceptu Pathfinderu, právě
jedna aktivní položka, odchod z nastavení záložkou, Zpět a Domů; šipky, Home, End, Enter a pořadí Tab; společná metrika
a rozestupy akcí, dostupnost Přehledu úloh podle úloh, otevření existujícího dialogu; rozložení bez překryvů a ořezů při
1600–840 px v obou motivech a stavech Domů, Pathfinder a Prism, kontrast textů a indikátorů; rozložení při 100, 125,
150 a 200 % pro minimální šířku a dvě užší šířky (zhuštění, skrytí loga).

Upravená očekávání: test loga RN-01 nyní požaduje logo i v modulu; fixture `RadimNexusTests` registruje i Synapse
(neotevírá ho, protože by spustil pracovní proces).

Neprovedeno a zdůvodnění: `Kalendar.Tests` a `RadimHub.Restore.Tests` (projekty RN-02 nemění, jen Shell a testy);
XML lifecycle a kvalifikační sady (Synapse se nemění); `--settings-published` proběhl nad novým `artifacts/current`
(viz Stav předání). Fyzický přesun mezi monitory s různým DPI a čtečka obrazovky ověřeny nebyly; DPI ověřuje test
přes měřítko rozložení `ScaleOverride`, vykreslení tlačítek při jiném DPI jen kódem (`DeviceDpi`).

## Testy RN-02.1 (6. 12. 2026, nově naměřené)

Rozsah: změna zasáhla Shell (header, záložky, zkratky, zavírání), `ModuleHost` (Core), aditivně Contracts a všechny čtyři
moduly (implementace kontraktu zavření). Proto běžely nová sada, celé servisní a UI sady hlavního projektu, sady
nastavení a obnovy, které skládají `MainForm` a moduly, testy Kalendáře a obnovy a životní cyklus Synapse. Výsledky
RN-02 se nepřebíraly.

| Sada | Výsledek | Poznámka |
| --- | --- | --- |
| `dotnet build RadimHub.slnx -c Release` | 0 varování, 0 chyb | |
| `--radimnexus` | 20/20 | 6 servisních (4 RN-01, 2 hostitel RN-02.1) a 14 UI (3 RN-01/RN-02, 11 RN-02.1 včetně snímků) |
| `--radimnexus --only "UI RN-02.1: capture"` opakovaně | 5/5 | Po opravě přípravku (viz níže); dříve selhávalo přibližně v každém druhém běhu |
| `--ui` | 67/68 | Selhání R2 viz níže |
| servisní sada (bez přepínače) | 68/68 | Včetně životního cyklu `ModuleHost` |
| `--shell-ui` | 13/13 | |
| `--settings-ui`, `--settings-backup-ui` | 5/5, 1/1 | |
| `--settings-composition` | 21/21 | Skládání `MainForm`, zmrazení modulů při obnově |
| `--settings-imageconverter` | 34/34 | Prism v centrální správě profilů |
| `--settings-rozcestnik`, `--settings-shell` | 14/14, 6/6 | |
| `--settings-xml-lifecycle`, `--settings-xml-restore` | 12/12, 62/62 | Změněný modul Synapse |
| `RadimHub.Kalendar.Tests` | 44/44 | |
| `RadimHub.Restore.Tests` | 33/33 | Pracovní složka v `artifacts/rn021` |

Nové testy RN-02.1:

- Hostitel: zavření uvolní kontext a nové otevření vytvoří nový. Odmítnutí modulu ani běžící úloha nic nezmění a modul
  se při běžící úloze nežádá o přípravu. Modul bez kontraktu si ponechá obrazovku. Druhé souběžné zavření se odmítne.
  Ukončení počká na rozpracované zavření a `ShutdownAsync` dostane i modul se zavřenou záložkou.
- UI: start jen s Domů; jedna záložka na modul za poslední záložkou a bez duplicit; přepínání zachová koncept; zavření
  vybere souseda vlevo, vpravo nebo Domů a zavření neaktivní záložky aktivní nemění; odmítnutí a běžící úloha
  ponechají záložku i data a hromadné zavření se na nich zastaví; Calendar uloží rozepsanou poznámku a při selhání
  uložení ji ponechá; křížek, prostřední tlačítko, klik a přetažení se rozliší a přetažení lze zrušit Esc; kontextová
  nabídka a stav jejích položek; Ctrl+Tab, Ctrl+Shift+Tab, Ctrl+W, Ctrl+1–9, šipky a Delete a přednost `TabControl`
  modulu; zúžení a přetečení při 1264–824 px a při 100, 125, 150 a 200 %; opakované otevírání, přepínání, přesun
  a zavírání bez úniku ovládacích prvků, GDI/USER handle a kontextů modulů.

Odstraněné testy: statické záložky RN-02 (navigace, klávesnice, rozložení, měřítka, snímky RN-02) nahradily testy
RN-02.1; test akcí RN-02 zůstal.

Oprava přípravku testů: testy pumpují zprávy přes `DoEvents`, ne přes `Application.Run`. Každá vnější smyčka WinForms
po skončení vrací vláknu prostý `SynchronizationContext`. Časovač Synapse pak zachytil kontext bez UI a jeho
pokračování sahalo na ovládací prvky z vlákna fondu, takže hromadné zavření občas čekalo na obnovu přehledu, která
nedoběhla. V aplikaci běží smyčka `Application.Run` po celou dobu a kontext WinForms zůstává. Přípravky záložek proto
nastavují kontext WinForms pevně (`UiContext`) a kontrolují ho. Snímky nabídek se dříve braly z obrazovky a mohly
zachytit cizí okna; nyní se skládají jen z vykreslení aplikace.

Známé nesouvisející selhání: R2 `UI: item card clicks open, buttons copy and show the menu` („Tile: body click must open
once“) jako v RN-01. Diff Pathfinderu jen přidává `ResetWorkingContext` a implementaci kontraktu zavření; `ItemCard`
ani jeho test se nezměnily.

Neprovedeno a zdůvodnění: ostatní testovací projekty (ImageProcessing, ImageBatch, XmlFeeds, XmlProcessing, Backup,
Profiles, ImageDownloading) změna nezasáhla. Kvalifikační a „kill“ sady XML se netýkají životního cyklu obrazovky.
Ruční ověření skutečnou myší, čtečkou obrazovky a na monitorech s různým DPI neproběhlo; DPI ověřuje test přes
`ScaleOverride`.

## RN-02.1 – opravy po review (6. 12. 2026)

Nálezy nezávislého statického review byly ověřeny proti kódu `2bd4084`. Všechny čtyři se potvrdily.

| Nález | Ověření v kódu | Oprava |
| --- | --- | --- |
| P2-01 Souběžné zavírání | `LeaveClosingTab` vybíral souseda bez ohledu na to, zda se sám zavírá. `OpenModule` takovou záložku tiše odmítl a zobrazilo se Domů, ačkoli existovala volná záložka. Hromadné zavření vracelo `false` u záložky, která se už zavírala jinou cestou, a zastavilo se, takže další záložky zůstaly otevřené. Ctrl+Tab se zastavil na zavírané záložce. | `MainForm` eviduje rozpracovaná zavření (`_tabCloses`): další požadavek na stejný modul počká na běžící zavření a převezme jeho výsledek; neexistující záložka se počítá jako zavřená. Výběr souseda bere nejbližší nezavíranou záložku vlevo, jinak vpravo, jinak Domů. Ctrl+Tab a Ctrl+Shift+Tab zavírané záložky přeskakují. |
| P2-02 Selhání uvolnění | Výjimka z `IModuleWorkspaceClose.CloseAsync` prošla z `ModuleHost.CloseAsync` ven, modul zůstal v `_open` a Shell záložku znovu povolil. Klik na ni vrátil obrazovku, kterou modul už částečně zastavil nebo uvolnil. | Hostitel rozlišuje dvě fáze. Selhání přípravy nic nemění, kontext zůstává otevřený a použitelný (Shell ohlásí chybu, záložka zůstane). Selhání uvolnění po souhlasu modulu vrátí `ModuleCloseResult.Faulted`: kontext se označí jako nedostupný, záložka zmizí, uživatel dostane vysvětlení a `ModuleHost.Open` modul až do restartu odmítne. Modul zůstává inicializovaný, takže ukončení aplikace zavolá jeho `ShutdownAsync`. Když ani ten úklid nedokončí, platí stávající ochrana: aplikace se neukončí potichu a ponechá prostředky. Hromadné zavření se na selhání zastaví. |
| P3-01 Přetečení | Položka nabídky přetečení uměla záložku jen aktivovat. | Řešení je malé, proto implementováno: prostřední tlačítko myši nebo Delete na zvýrazněné položce zavře skrytou záložku bez aktivace; aktivní modul se nemění. Položky mají tooltip a přístupný popis s návodem. |
| P3-02 Tooltip | Tooltip křížku i přístupný popis uváděly Ctrl+W u každé záložky, zkratka ale zavírá jen aktivní záložku mimo nastavení. | Ctrl+W se v tooltipu křížku a v přístupném popisu uvádí jen u aktivní záložky mimo nastavení. |

Implementace modulů po selhání uvolnění: Calendar, Prism a Synapse si při selhání `StopAsync`/`ShutdownAsync` obrazovky
ponechají odkaz na obrazovku a jejich `ShutdownAsync` dostane tentýž neúspěšný úklid. Hostitel to zapíše jako chybu
ukončení a aplikace zůstane otevřená s vysvětlením (stávající chování SPB). Selže-li až `Dispose` obrazovky, modul už
odkaz nemá a ukončení proběhne. Pathfinder obrazovku nikdy neuvolňuje; po selhání `ResetWorkingContext` zůstanou jeho
služby relace (tray, klávesová zkratka, zámek) beze změny a modul je do restartu nedostupný.

Testy oprav (nově naměřené 6. 12. 2026):

| Sada | Výsledek | Poznámka |
| --- | --- | --- |
| `dotnet build RadimHub.slnx -c Release` | 0 varování, 0 chyb | |
| `--radimnexus` | 24/24 | 7 servisních a 17 UI; nové testy níže |
| `--radimnexus --only "UI RN-02.1: capture" --screenshots` | 1/1 | Všech 18 snímků pixelově shodných s uloženými důkazy |
| servisní sada (bez přepínače) | 69/69 | Změněný `ModuleHost.Open` a `CloseAsync`; obsahuje nový test hostitele |

Nové testy: řízené selhání přípravy a uvolnění na úrovni hostitele (kontext, odmítnutí opětovného otevření, úklid při
ukončení); řízené asynchronní zavírání v UI (aktivní záložka se zavírá, zatímco se zavírá její levý soused; Ctrl+Tab
přes zavíranou záložku; druhý požadavek se připojí k běžícímu zavření; hromadné zavření počká na zavírané záložce
a pokračuje); selhání uvolnění v UI (hlášení, zmizení záložky, odmítnuté opětovné otevření); nápověda Ctrl+W jen
u aktivní záložky; zavření skryté záložky z nabídky přetečení prostředním tlačítkem a klávesou Delete.

Rozsah testů podle AGENTS.md: změněné cesty jsou zavírání záložek v `MainForm`, `ModuleHost.Open`/`CloseAsync` a texty
a nabídka přetečení v `HubHeader`. Implementace modulů, `TaskService`, obnova, zálohy a nastavení se nezměnily, proto
se `--ui`, sady nastavení a obnovy, testy Kalendáře a obnovy ani sady Synapse znovu nespouštěly; jejich výsledky
z RN-02.1 výše platí pro nezměněný kód. Vizuální kontrola: vykreslené UI je beze změny (shodné snímky); nové texty
jsou v systémovém tooltipu a dialogu a ověřují je testy, snímky z nich nevznikly.

## RN-02.1 – pojistka obnovy po selhání uvolnění (6. 12. 2026)

Řeší riziko evidované u oprav po review: obnova dat zmrazuje moduly přímo a o modulu, jehož uvolnění při zavření
záložky selhalo, nevěděla. Takový modul může být částečně zastavený a jeho zmrazení ani restart do obnovených dat nejsou
důvěryhodné.

- `ModuleHost.FaultedModules` vrací názvy modulů z existující evidence `_faulted` (stav platí do restartu).
- Autoritativní brána je `ShellRestoreEditors.TryFreeze`, kterou `RecoveryLifecycle.ApplyAsync` volá před pozastavením
  úloh, zámky a jakýmkoli zápisem. Je-li některý modul ve stavu po selhání, brána obnovu odmítne dřív, než se zmrazí
  jakýkoli modul. Lifecycle ji ukončí stávající cestou RH-050 „Obnova se nezahájila, data zůstala beze změny“, zámky se
  nezískají a zapisovače i úlohy zůstanou volné. Ochrana tedy platí pro každé volání obnovy, nejen pro tlačítko.
- Stejnou podmínku kontroluje příprava obnovy (`SettingsRestoreRunner.PrepareAsync`) před náhledem i před provedením,
  takže se k poškozenému modulu neuloží žádný koncept a uživatel se dozví důvod hned.
- Hlášení: „Modul Calendar se při zavření záložky nepodařilo bezpečně ukončit. Restartujte RadimNexus a obnovu spusťte
  znovu.“ Po restartu stav zmizí a obnova funguje beze změny.
- Pravidla RH-050 se nemění: pořadí zmrazení, zámků, bodu návratu a restartu po commitu je stejné; nová podmínka jen
  přidává důvod odmítnutí před první z nich. Automatické zotavení poškozeného kontextu se neimplementuje.

Testy (nově naměřené):

| Sada | Výsledek | Poznámka |
| --- | --- | --- |
| `dotnet build RadimHub.slnx -c Release` | 0 varování, 0 chyb | |
| `--settings-composition` | 22/22 | Produkční skládání Shellu a obnovy přes změněnou kompozici; obsahuje nový test |

Nový test `RN-02.1 a module whose release failed refuses every restore…` nad izolovaným produkčním Shellem: náhled
připravený za zdravého stavu, potom modul ve stavu po selhání. Průvodce obnovu odmítne s požadavkem na restart; přímé
volání `RecoveryLifecycle.ApplyAsync` s potvrzeným plánem obnovu také odmítne; data, stav Shellu a dostupnost obnovy se
nezmění; žádný modul se nezmrazí a zapisovač vstoupí hned; brána se ptá dřív, než se zmrazí jakákoli část.

Rozsah testů podle AGENTS.md: změna jen přidává větev před existující cesty (`ShellRestoreEditors`, příprava v
`ShellComposition`) a vlastnost `ModuleHost`; bez poškozeného modulu se cesty nemění. Proto proběhl build všech
konzumentů a celá sada `--settings-composition`, která produkční obnovu skládá. Záložky, moduly, `RadimHub.Restore`
a engine se nezměnily, ostatní sady se neopakovaly. Vizuální kontrola: hlášení v průvodci obnovou
([snímek](evidence/radimnexus/rn021-restore-faulted.png)) je celé čitelné; jiné UI se nemění.

## Testy RN-03 (6. 12. 2026, nově naměřené)

Debug build testovacího projektu: 0 chyb, 0 upozornění (TreatWarningsAsErrors). Data jsou dočasná a izolovaná.

Nové testy (`tests/RadimHub.Tests/RadimNexusHomeTests.cs`):

| Test | Ověřuje |
| --- | --- |
| `RN-03: clock text …` | Datum, `HH:mm`, ISO týden na přelomu let 2024/25 a 2026/27 (53. týden), více jmen, dny bez jména, 29. 2. 2028 a 28. 2. 2027; každý den prosince 2027 až ledna 2029 proti datům Calendaru |
| `UI RN-03: clock wakes …` | Falešný `TimeProvider`: první hodnota a plánování na hranici minuty, skutečný tik WinForms timeru, žádné překreslení ve stejné minutě, půlnoc, změna času a pásma, probuzení po 30 h, zastavení na skrytém Domů a v minimalizovaném okně s okamžitým obnovením, uvolnění timeru a odběrů |
| `UI RN-03: clock runs only …` | Skutečný Shell: hodiny běží na Domů, stojí za modulem, v Nastavení a při minimalizaci; 20 cyklů navigace bez růstu GDI/USER handle; žádné úlohy; po zavření okna jsou hodiny uvolněné a bez odběrů |
| `UI RN-03: cards show …` | Nové popisy a verze z `ComponentVersion`, role tlačítka; karta vytvoří záložku, Domů záložky nezavře, Enter na kartě aktivuje existující záložku bez nového kontextu, znovuotevření po zavření, placeholdery bez záložky |
| `UI RN-03: intro, clock and the card grid …` | Oba motivy, 100/125/150/200 % a šířky 1904/1264/824/520 px: bez vodorovného posuvu a ořezu, úvod a hodiny bez překryvu, svislé uspořádání jen pod šířkou okna Shellu, oddělovač mezi úvodem a kartami, 4 sloupce (2 při 520 px), placeholdery ve stejné mřížce, škálovaná písma a mezery, poslední dlaždice dosažitelná posunem |
| `UI RN-03: capture …` | Snímky (jen okno aplikace) |

Upravené testy: `ShellUiTests.Responsive` (čtyři sloupce, méně při 520 px, jeden při 360 px místo dřívějších 1–3) a
`ModuleIdentityTests.TwoCards` (dvě karty drží šířku sloupce místo roztažených „plakátů“). Oba odpovídají novému
schválenému rozložení.

| Sada | Výsledek | Poznámka |
| --- | --- | --- |
| výchozí (bez přepínače) | 70/70 | včetně nového testu textu hodin |
| `--radimnexus --screenshots` | 31/31 | RN-01, RN-02, RN-02.1 (záložky, zavírání, ochrany, zkratky, přetečení, D&D, úniky) a RN-03 |
| `--ui` | 74/76 | `Responsive` – očekávaná změna pravidel, test upraven a cíleně znovu spuštěn (4/4 v `--shell-ui --only`); „Tile: body click must open once“ – známé nesouvisející selhání R2 |
| `--module-layout-f11` | 4/4 | karty v sezení Shellu |
| `--xml-feed-explorer-f1` | 5/5 | pořadí a verze karet, navigace |
| `--settings-ui`, `--settings-backup-ui` | 5/5, 1/1 | `MainForm` s novou domovskou obrazovkou |

**R2 „Tile: body click must open once“** (`RozcestnikCardTests.Clicks`): stejné selhání jako před RN-03 (sada `--ui`
v RN-02.1). Test pracuje s dlaždicemi odkazů uvnitř Pathfinderu (`Legacy/ItemCard`). Diff RN-03 v Pathfinderu mění jen
text `ModuleInfo.Description`, kód dlaždic ani Shell, přes který test neprochází, se nezměnil.

**Zdůvodnění rozsahu.** Změněné cesty jsou domovská obrazovka, karty, placeholdery a nové hodiny v Shellu a texty
popisů ve čtyřech modulech. `HubDrawing.Text` a `HubButton` dostaly jen volitelné parametry nebo háček s výchozí
hodnotou, takže stávající volání se nemění. Proto proběhly sady, které skládají `MainForm` nebo kreslí karty.
Neproběhly sady modulů (Calendar, Restore, XML, Prism, Pathfinder `--settings-*`), protože jejich kód se kromě textu
popisu nezměnil a texty popisů žádný z těchto testů nečte. `RadimHub.Kalendar.Tests` neproběhl: `CzechNameDays`
ani `IsoWeek` se nezměnily, Shell je jen čte. Ruční kontrola: všechny snímky RN-03 prohlédnuté, viz níže.

## Testy RN-03.1 – adaptivní základ (6. 12. 2026, nově naměřené)

Debug build testovacích projektů: 0 chyb, 0 upozornění. Release build solution viz Stav předání.

Nové testy (`tests/RadimHub.Tests/RadimNexusAdaptiveTests.cs`):

| Test | Ověřuje |
| --- | --- |
| `RN-03.1: adaptive rules – …` | Čistá pravidla `LayoutFor`: okraje 24–112 px, stupeň podle šířky i výšky, jedna řada pro 4 moduly od 840 px, maximalizované 2560 × 1440 využije šířku, maximum karty s jedním modulem, ultrawide bez roztažení (`šířka ≤ 2 × výška`, vystředění), 4K s velkou plochou, 9 modulů v řádcích, 520 px = 2 sloupce, 360 px = 1 sloupec |
| `UI RN-03.1: home grows with the area …` | 4 a 9 modulů, oba motivy, měřítka 100–200 % a logické plochy 824 × 506 až 3424 × 1271 (větší než obrazovka se přeskočí) a 520 × 640: bez překryvu a ořezu, bez vodorovného posuvu, hodiny `64 + 36t`, poměr kresby, výška karet, vyplnění mřížky, poslední dlaždice dosažitelná svislým posunem |
| `UI RN-03.1: a new day re-lays out the clock …` | Každý den roku 2028 s falešným časem: běžná minuta nikdy nepřeskládá Domů; půlnoc přeskládá jen při změně šířky (34 dnů) |
| `UI RN-03.1: maximized Shell keeps tabs …` | Skutečný maximalizovaný Shell: stupeň > 0, jedna řada, záložky a otevření karet beze změny; minimální okno = stupeň 0 a 4 sloupce |
| `UI RN-03.1: capture …` | Snímky a `rn031-sizes.txt` |

Upravené testy: `ShellUiTests.Responsive`, `ModuleIdentityTests.TwoCards` a mezery v `RadimNexusHomeTests` čtou mezeru
a šířku karty z `HubHome.Adaptive` místo zrušených konstant; Calendar `DataTests.WeekText` a `UiTests` očekávají plný
název 17. 11. a UI test ověřuje, že hlavička dne s dlouhým názvem je vyšší než u běžného dne a nic se neořízne.

| Sada | Výsledek | Poznámka |
| --- | --- | --- |
| `--radimnexus --screenshots` | 36/36 | RN-01 až RN-03.1 včetně záložek, ochran zavírání, pojistek a hodin |
| výchozí (bez přepínače) | 71/71 | |
| `--ui` | 79/79 | Celá UI sada; R2 „Tile: body click must open once“ tentokrát prošlo (dřívější běh téhož dne 74/76 před úpravou `Responsive`, R2 viz níže) |
| `--module-layout-f11`, `--xml-feed-explorer-f1` | 4/4, 5/5 | Karty v sezení Shellu (běh před posledním doladěním pravidel velké plochy, které tyto plochy nemění) |
| `--settings-ui`, `--settings-backup-ui` | 5/5, 1/1 | `MainForm` s adaptivní domovskou obrazovkou (dtto) |
| `RadimHub.Kalendar.Tests` | 44/44 | V prvním běhu 43/44: `Storage: a foreign change while publication waits is detected` (časově závislý test publikace; diff Kalendáře mění jen text svátku). Dva další běhy 44/44 |

**R2** v Pathfinderu (`RozcestnikCardTests.Clicks`) občas selže i bez změn (viz RN-01 až RN-03), diff RN-03.1 se
Pathfinderu ani `ItemCard` netýká; podle zadání se neřeší (RN-04).

**Zdůvodnění rozsahu.** Změněné cesty jsou rozložení `HubHome`, metriky `ModuleCard` a `PlannedModuleCard`, velikosti
a měření `HubClock` v Shellu a jeden text v `CzechCalendar`. Proto proběhly všechny sady, které skládají `MainForm` nebo
kreslí domovskou obrazovku, a testy Kalendáře. Sady XML, Prism, Restore a nastavení modulů změna nezasáhla.

## Testy RN-03.1 – Adaptive Workspace & Dashboard (6. 12. 2026, nově naměřené)

Release build solution (`dotnet build RadimHub.slnx -c Release`): 0 chyb, 0 upozornění.

Nové testy (`tests/RadimHub.Tests/RadimNexusLayoutsTests.cs`, `ShellComponentTests.HomeLayout`, `RadimHub.Backup.Tests`):

| Test | Ověřuje |
| --- | --- |
| `RN-03.1: layout catalog – …` | Čtyři stabilní ID, názvy a české popisy; chybějící, prázdné a neznámé ID → Classic Grid |
| `RN-03.1: homeLayout in settings.json – …` | Výchozí režim se nezapisuje, ostatní i neznámé ID se zachovají, poškozená hodnota se odmítne, starý soubor bez pole se načte |
| `RN-03.1: clock shows the holiday …` | Řádek svátku 17. 11. a dalších svátků, dny bez svátku, přístupný název |
| `UI RN-03.1: four layouts at 100–200 % and all sizes – …` | Všechny režimy, 4 moduly v obou motivech a 9 modulů v tmavém, měřítka 100, 125, 150 a 200 %, plochy Domů 824 × 506 (minimální okno) až 3424 × 1271 a úzká 520 × 640: bez překryvu, ořezu a vodorovného posuvu, hodiny vpravo dole a dosažitelné, panel jen od 1000 px, stupeň hodin v mezích |
| `UI RN-03.1: switching layouts reuses the same controls …` | 100 přepnutí: stejné instance prvků, hodiny dál běží s jedním odběrem, GDI/USER bez nárůstu, Classic Grid nečte, každý odchod z něj čte jednou; po zavření se hodiny zastaví a písma uvolní |
| `UI RN-03.1: overview states – …` | Načítání, připraveno, prázdné, nedostupné, chyba, neaktuální; čte jen při zobrazení (Classic Grid, skrytý Domů a minimalizované okno nečtou), přepnutí mezi přehledy nečte, souběžná čtení se nezdvojí, pozdní výsledek po zavření se zahodí |
| `UI RN-03.1: overview takes the Shell status snapshot …` | Stav aplikace a úlohy ze snímku stavové lišty, odkaz Přehled úloh a Otevřít Calendar, žádná inicializace modulu |
| `UI RN-03.1: Settings choice – …` | Čtyři volby bez překryvu jako skupina přepínačů (jediná zarážka Tab, šipky s přetočením, End, stav Checked), výběr nic nepoužije, „Použít rozložení“ bez restartu, záložky a kontext modulů zachované, uložení, změna motivu režim nemění, výchozí režim se nezapisuje, načtení po restartu Shellu |
| `UI RN-03.1: clock holds 80–110 / 18–24 / 14–18 px …` | Dlouhý název svátku 17. 11. ve všech režimech na minimálním okně a 1920 × 1080: vlastní řádek, vyšší hodiny, přístupný název; největší velikosti 110 / 24 / 18 px |
| `UI RN-03.1: capture …` | Snímky `rn031-*` a `rn031-sizes.txt` |
| `RN-03.1 Shell: the home layout travels in payload v1 …` | Režim v zálohovacím payloadu v1, obnova nahrazením, konflikt Vzhledu při sloučení, ponechání místního režimu, výchozí režim se neexportuje, staré payloady platné |
| `RadimHub.Backup.Tests` `Scheduling` (rozšířený) | `AutomaticBackups.LastSuccess` je bez zálohy `null`, nic nevytváří a po zálohách vrátí čas poslední úspěšné |

Upravené testy: `RadimNexusAdaptiveTests` (hodiny 80–110 px místo 64–100, kontrola stupně hodin, snímky přesunuty do nového
testu), `RadimNexusHomeTests` a `RadimNexusTests` (hodiny vpravo dole za kartami, Připravujeme od okraje mřížky).

| Sada | Výsledek | Poznámka |
| --- | --- | --- |
| `--radimnexus --screenshots` | 45/45 | RN-01 až RN-03.1 včetně 10 nových testů a snímků, sestavení s posledními úpravami |
| `--radimnexus` | 42/42 | předchozí sestavení stejného dne (bez posledního doladění hodin a textu Nastavení) |
| výchozí (bez přepínače) | 74/74 | předchozí sestavení; poslední úpravy se jeho cest netýkají (jen `HubHome` a text Nastavení) |
| `--ui` | 84/85 | Jediné selhání R2 „Tile: body click must open once“ (`RozcestnikCardTests.Clicks`, Pathfinder); předchozí sestavení stejného dne 85/85 |
| `--shell-ui` | 13/13 | |
| `--settings-ui`, `--settings-backup-ui` | 5/5, 1/1 | `--settings-backup-ui` v prvním běhu 0/1 (Tab fokus na stránce Zálohování při 200 %), protože souběžně běžely neokenní sady a sebraly fokus; samostatné opakování 1/1. Stránku Zálohování diff nemění |
| `--settings-composition` | 22/22 | |
| `--module-layout-f11`, `--xml-feed-explorer-f1` | 4/4, 5/5 | moduly v sezení Shellu |
| `--settings-shell` | 7/7 | |
| `RadimHub.Backup.Tests` | 13/13 | |

**Zdůvodnění rozsahu.** Změněné cesty: rozložení a prezentace `HubHome`, `ModuleCard`, `PlannedModuleCard`,
`HubClock`, nový přehled a volba v Nastavení, skládání `MainForm` a `ShellComposition`, pole `homeLayout`
v `ShellSettingsStore`, payload Shellu v `ShellComponent` a nové čtení `AutomaticBackups.LastSuccess`. Proto proběhly
všechny sady, které skládají `MainForm`, kreslí Domů nebo Nastavení, testy nastavení a zálohy Shellu a testy záloh.
Calendar se nezměnil (přehled jen volá existující `CalendarTransfer.Read` a `CalendarQueries`), jeho sada se proto
neopakovala. Sady XML, Prism, Restore modulů a Pathfinderu změna nezasáhla. R2 v Pathfinderu se podle zadání neřeší.

**R2** v Pathfinderu (`RozcestnikCardTests.Clicks`) občas selže i bez změn (viz RN-01 až RN-03.1 základ); diff se
Pathfinderu ani `ItemCard` netýká, podle zadání se neřeší.

## Testy RN-04 – kompletní regrese (6.–7. 12. 2026, nově naměřené)

Všechny výsledky jsou nově naměřené na finálním produkčním kódu (`f310bf0`, beze změny až do `cb18a3e`; další
commity mění jen testy a dokumentaci). Release build solution: 0 chyb, 0 upozornění. Sady běžely postupně, bez
souběžné zátěže; UI sady s fokusem a vstupem každá ve vlastním procesu. Ze starších etap se nepřebírá nic kromě
výslovně uvedeného.

**Cílené testy během RN-04**

| Test | Výsledek |
| --- | --- |
| `RN-04 P3-01/P3-02: Calendar headline …` a čtyři UI testy RN-04 (P2-01 ×2, P3-01, P3-02) | 5/5; s vrácenou podmínkou smyčky P2-01 test selže (ověřená citlivost) |
| R2 `RozcestnikCardTests` (`--ui --only "item card"`) | 40 z 40 izolovaných běhů 2/2 po opravě (před opravou 40 z 40 selhalo) |
| Testy s dialogy RN-02.1 (`--radimnexus --only …`) | 3/3 za 2,7 s bez zásahu uživatele (před opravou čekaly na ruční zavření) |
| `Versions` (výchozí sada) | Shell 0.6.0, Core 0.3.0, Contracts 0.2.0 |

**`RadimHub.Tests`**

| Sada | Výsledek | Sada | Výsledek |
| --- | --- | --- | --- |
| výchozí | 75/75 | `--radimnexus` | 47/47 |
| `--radimnexus --screenshots` | 51/51 | `--ui` | 89/89 (včetně R2) |
| `--shell-ui` | 13/13 | `--review-ui` | 6/6 |
| `--branding` | 6/6 | `--module-design` | 9/9 |
| `--image-redesign` | 18/18 | `--rozcestnik-theme` | 10/10 |
| `--fluent-controls <dir>` | 3/3 | `--fluent-combo` | 2/2 |
| `--fluent-tabs <dir>` | 1/1 | `--xml-feed-explorer-f1` | 5/5 |
| `--settings-ui` | 5/5 | `--settings-backup-ui` | 1/1 |
| `--settings-rozcestnik` | 14/14 | `--settings-rozcestnik-b31` | 5/5 |
| `--rozcestnik-group-spacing` | 1/1 | `--module-layout-f11` | 4/4 |
| `--preview-panel` | 1/1 | `--image-batch-layout` | 1/1 |
| `--image-batch-ui` | 23/23 | `--image-batch-retry` | 5/5 |
| `--image-workspace` | 28/28 | `--settings-imageconverter` | 34/34 |
| `--settings-shell` | 7/7 | `--settings-integration` | 13/13 |
| `--settings-composition` | 22/22 | `--settings-xml-lifecycle` | 12/12 |
| `--settings-xml-export` | 12/12 | `--settings-xml-restore` | 62/62 |
| `--settings-xml-catalog-apply` | 9/9 | `--settings-xml-catalog-rollback` | 8/8 |
| `--settings-xml-file-rollback` | 12/12 | `--settings-xml-catalog-publish` | 6/6 |
| `--settings-xml-workspace-apply` | 7/7 | `--settings-xml-live-validation` | 7/7 |
| `--converter-workspace-release <dir>` | 1/1 | `--file-list <dir>` | 1/1 |

**Ostatní testovací projekty**

| Sada | Výsledek |
| --- | --- |
| `RadimHub.Backup.Tests`, `RadimHub.Profiles.Tests`, `RadimHub.Restore.Tests` | 13/13, 13/13, 33/33 |
| `RadimHub.Kalendar.Tests` data, `--restore`, `--ui` | 44/44, 11/11, 40/40 |
| `RadimHub.ImageProcessing.Tests` | 40/40 |
| `RadimHub.ImageDownloading.Tests` | 8 kroků PASS, bez selhání |
| `RadimHub.XmlProcessing.Tests` | 10 kroků PASS, bez selhání |
| `RadimHub.ImageBatch.Tests` výchozí | 38/39 – jediné selhání C3 „Registrace DragDrop se nezdařila“ je známá vada harnessu (RH-050, nález 9: asynchronní `Main` bez `[STAThread]`, selhává i na `main`); ImageBatch diff nemění |
| ImageBatch `--csv-safety`, `--d2`, `--d2d`, `--e1`, `--c4` | 12/12, 18/18, 8/8, 1/1, 21/21 |
| `RadimHub.XmlFeeds.Tests` – 43 funkčních režimů (`check`, `b1`, `c1`, `d1`, `d42`, `d441`, `index`, `index-search`, `updates`, `update-recovery`, `e1`, `mapping`, `f4`, `f41`, `f5`, `f61`, `f62`, `g1`, `g11`, `g2`, `g21`, `g3-hardening`, `g31`, `g31h`, `g32`, `g33`, `g4`, `g41`, `g5`, `g51`, `g5-faults`, `h1-sources`, `h1-dimensions`, `h2`, `h3-index`, `h3-mapping`, `search-omissions`, `v6a`, `v6b-policy`, `v6b-worker`, `v6b-index`, `v6c`, `workflow-mapping`) | Všechny prošly. `d42` s `RADIMHUB_OLDER_BUILD` na sestavení katalogu v14 (`artifacts/spb-07d47/legacy-bin`) 16/16; bez této proměnné bere jako „starší sestavení“ `artifacts/current`, které už v15 zná, a krok OlderBuild proto selže. `d1` vypisuje SKIP rezervy 1 TiB (disk má víc volného místa), stejně jako v RH-050 |
| `--settings-published` nad `artifacts/current` | 7/7 (replace, merge, restart-failure, startup-recovery, startup-blocked, nečitelný záznam automatických záloh, zkopírovaný kořen obnovy) |
| UI průchody Synapse (`RadimHub.XmlFeedExplorer.F2`) v publikovaném kandidátovi | 23 z 27 prochází (G31 po opravě průchodu). F2, F3, F31 a F6 selhávají stejně i nad sestavením `main` (SPB-08), viz [Průchody Synapse v publikovaném kandidátovi](#průchody-synapse-v-publikovaném-kandidátovi) |

**Neprovedené sady a důvod.** Benchmarky a měření (`rozcestnik-perf`, `--settings-xml-qualification`, XmlFeeds `bench`,
`*-perf`, `*-bench`) se neopakovaly: algoritmy migrace, indexace, kopie a vyhledávání se od RH-050 nezměnily
(XmlFeeds, XmlProcessing, XmlWorker a Storage jsou proti `main` beze změny), RH-066 mění jen UI Shellu, texty modulů
a verze. Dětské režimy (`*-child`, `--hold-rozcestnik-lease`, `--cleanup-failure`) spouštějí rodičovské sady.
`csv-excel-probe` vyžaduje Microsoft Excel a `image-final-captures` jen pořizuje snímky. Riziko: žádné nové, výkon
dotčených částí se nemění.

**Zdůvodnění rozsahu.** RH-066 mění Shell, Core, Contracts, Integration, Backup, Restore a zobrazované názvy všech
modulů. Zadání RN-04 požaduje kompletní regresi před vydáním, proto proběhly všechny funkční a UI sady všech
testovacích projektů včetně publikovaného sestavení.

**Průběh a opravy spouštění.** První běh měl chybu ve spouštěči (jednoprvkové pole argumentů se nepředalo a funkce
`Dir` kolidovala s aliasem PowerShellu), jeho výsledky se proto zahodily. Druhý běh ukázal dialog, který zavřel
uživatel (viz [Dialogy, které musel odkliknout uživatel](#dialogy-které-musel-odkliknout-uživatel)); byl zastaven,
pomocník opraven a celý běh zopakován. Výsledky výše pocházejí výhradně z běhů po opravě, bez zásahu uživatele.

## Vizuální důkazy

Skutečné snímky otevřené aplikace (PrintWindow), [přehled](evidence/radimnexus/README.md).

![Domů – tmavý motiv](evidence/radimnexus/rn01-home-dark.png)
![Připravované moduly – světlý motiv](evidence/radimnexus/rn01-home-planned-light.png)

RN-02:

![Domů – tmavý motiv](evidence/radimnexus/rn02-home-dark.png)
![Aktivní modul – světlý motiv](evidence/radimnexus/rn02-module-light.png)

RN-02.1:

![Všechny moduly – tmavý motiv](evidence/radimnexus/rn021-all-dark.png)
![Kontextová nabídka – tmavý motiv](evidence/radimnexus/rn021-menu-dark.png)
![Minimální šířka – tmavý motiv](evidence/radimnexus/rn021-compact-dark.png)
![Přetečení – světlý motiv](evidence/radimnexus/rn021-overflow-light.png)

RN-03:

![Command Center – tmavý motiv](evidence/radimnexus/rn03-home-dark.png)
![Command Center se záložkami – světlý motiv](evidence/radimnexus/rn03-home-tabs-light.png)
![Minimální velikost – tmavý motiv](evidence/radimnexus/rn03-home-minimum-dark.png)
![150 % – tmavý motiv](evidence/radimnexus/rn03-home-150-dark.png)

RN-03.1 – Adaptive Workspace & Dashboard (snímky RN-03 výše jsou historické; úplný seznam včetně 3440 × 1440,
3840 × 2160, 150 % a 200 % v [přehledu](evidence/radimnexus/README.md#rn-031--adaptive-workspace--dashboard)):

![Classic Grid 1920 × 1080 – tmavý motiv](evidence/radimnexus/rn031-classic-grid-1920x1080-dark.png)
![Dashboard Workspace 1920 × 1080 – tmavý motiv](evidence/radimnexus/rn031-dashboard-workspace-1920x1080-dark.png)
![Application Dock 1920 × 1080 – světlý motiv](evidence/radimnexus/rn031-application-dock-1920x1080-light.png)
![Editorial Workspace 1920 × 1080 – světlý motiv](evidence/radimnexus/rn031-editorial-workspace-1920x1080-light.png)
![Dashboard Workspace se záložkami – světlý motiv](evidence/radimnexus/rn031-dashboard-workspace-tabs-light.png)
![Nastavení › Domovská obrazovka – tmavý motiv](evidence/radimnexus/rn031-settings-home-layout-dark.png)
![Hodiny se svátkem 17. 11. – Dashboard Workspace](evidence/radimnexus/rn031-dashboard-workspace-home-holiday-17-11-dark.png)
![Calendar 17. 11. – světlý motiv](evidence/radimnexus/rn031-calendar-17-11-light.png)

RN-04 – opravený přehled a verze vydání (skutečná okna 1920 × 1080, syntetická označená data;
[přehled](evidence/radimnexus/README.md#rn-04--release-qualification)):

![Přehled – počet dnešních poznámek, tmavý motiv](evidence/radimnexus/rn04-dashboard-today-count-dark.png)
![Přehled – neaktuální data, světlý motiv](evidence/radimnexus/rn04-dashboard-stale-light.png)
![Classic Grid s verzemi vydání, světlý motiv](evidence/radimnexus/rn04-classic-grid-versions-light.png)

Fyzicky ověřeno: okna 1920 × 1080 a 2560 × 1440 při 96 DPI na testovacím monitoru 2560 × 1440. Simulovaně
(`ScaleOverride`, složené ovládací prvky): měřítka 125–200 %, 3440 × 1440 a 3840 × 2160 (snímky RN-03.1).
Neověřeno: fyzické monitory s vyšším DPI, přesun mezi monitory, vysoký kontrast, čtečka obrazovky.

## Známá omezení a technický dluh

- Tmavé boční plochy symbolu mají na tmavém hlavním panelu Windows nízký kontrast. Jde o vlastnost dodaného návrhu,
  ikona se neupravovala.
- Záře viditelná v náhledu `2.png` není součástí alfa kanálu originálu; ikona je proto bez záře.
- Ikony již připnutých zástupců mohou do obnovy cache Průzkumníka ukazovat starou ikonu.
- Fyzický přesun mezi monitory s různým DPI a skutečná čtečka obrazovky nebyly ověřeny.
- Dočasné glyfy placeholderů nejsou finálním artworkem; finální motiv vznikne s každým modulem.
- RN-03: změna systémového času, časového pásma a probuzení ze spánku jsou ověřené přes obslužnou cestu hodin
  s falešným časem (`TimeProvider`). Skutečná změna nastavení Windows ani uspání počítače se v testech neprovádí.
- RN-03: měřítka 125–200 % jsou ověřená testovacím měřítkem domovské obrazovky, ne přesunem mezi fyzickými monitory.
  Vysoký kontrast je ověřený jen kódem (systémové barvy), snímek nevznikl.
- RN-03: den bez jmenin zobrazí jen číslo týdne; název státního svátku se nedoplňuje (mimo zadání).
- RN-03: písmo hodin a karet je v pixelech škálovaných podle DPI; nastavení velikosti textu Windows se na něj
  nevztahuje (stejně jako u headeru RN-02).
- RN-03.1: obrazovka testovacího počítače má 2560 × 1440. Velikosti 3440 × 1440 a 3840 × 2160 jsou ověřené složenými
  ovládacími prvky aplikace, ne skutečným oknem na takovém monitoru. Měřítka nad 100 % jsou ověřená přes `ScaleOverride`.
- RN-03.1: na 4K při 100 % (logicky 3840 × 1995) karty dosáhnou maxima 720 px a obsah zabere asi horní polovinu
  výšky. Při běžném 4K měřítku 150–200 % je plocha využitá jako u 2560 × 1440. Další zvětšování by zvětšilo karty
  nad rozumnou velikost; pro více modulů je výška k dispozici.
- RN-03.1: maximalizované okno 2560 × 1440 se čtyřmi moduly ponechává pod sekcí Připravujeme asi pětinu výšky volnou,
  aby karty nebyly přerostlé.
- RN-03.1 (rozšířené): Synapse a Pathfinder nemají bezpečné čtecí rozhraní, přehled jejich sekce nemá (viz Integrace,
  které nejsou bezpečně dostupné).
- RN-03.1 (rozšířené): snímky větší než obrazovka a měřítka 150 a 200 % zachycují jen plochu Domů; header a stavová
  lišta jsou ověřené skutečným oknem do 2560 × 1440. Vysoký kontrast je ověřený kódem, snímek nevznikl.
- RN-03.1 (rozšířené): při nedostatku výšky (dlouhý svátek, nízké okno) se hodiny zmenší až na 80 px; na minimálním
  okně následují za obsahem a jsou dostupné svislým posunem.
- RN-03.1 (rozšířené): Classic Grid přehled nezobrazuje; v docku je popisek „Připravujeme“ jen nad první řadou.
- RN-03.1 (rozšířené): data Calendaru a záloh ve snímcích jsou syntetická a viditelně označená; přehled se skutečnými
  daty uživatele ověří až ruční převzetí.
- RN-04: starší sestavení (`main`, Shell 0.5.0) neznají pole `homeLayout`. Pokud ho `settings.json` obsahuje, načte
  starší Shell výchozí nastavení, zobrazí varování a zápis nastavení zablokuje; obnovu zálohy Shellu s tímto polem
  odmítne už při přípravě. Data se nepoškodí, ale před návratem ke starší verzi je třeba přepnout Domů na Classic
  Grid (viz [C1](#c1--kompatibilita-nastavení-a-záloh)).
- RN-04: přehled nezobrazuje souhrn Synapse ani oblíbené odkazy Pathfinderu; oba moduly nemají bezpečné čtecí
  rozhraní a jejich integrace není součástí RH-066.
- RN-04: test kliknutí na dlaždici Pathfinderu (R2) může stále selhat, pokud bod kliknutí zakryje okno ve vyšší vrstvě
  Windows (systémové oznámení, jiné okno TopMost). Selhání pak jmenuje zakrývající okno a netýká se produkčního kódu.
- RN-04: fyzický přesun mezi monitory s různým DPI, vysoký kontrast, skutečná čtečka obrazovky a dotykové ovládání
  ověřené nejsou; měřítka a velikosti nad rozlišení testovacího monitoru jsou simulované (`ScaleOverride`, složené
  ovládací prvky).
- RN-02: stavy hover, pressed a fokus jsou ověřené kódem a testy, ve snímcích je zachycen klidový a aktivní stav.
- RN-02: písmo headeru je v pixelech škálovaných podle DPI jako u ostatních `HubButton`; nastavení velikosti textu
  Windows (Usnadnění) se na něj nevztahuje.
- RN-02: `CommandArea` je jen vyhrazená plocha; její minimální šířku zatím nic nevynucuje, RH-017 ji při návrhu palety
  stanoví (rozložení už nyní nejdřív zhušťuje navigaci).
- RN-02.1: zavření záložky Prismu nezachová seznam importovaných souborů (stejně jako ukončení aplikace). Nastavení
  a koncept profilu se uloží.
- RN-02.1: automatická aktualizace feedů Synapse běží jen při otevřeném modulu; po zavření záložky se zastaví do
  dalšího otevření.
- RN-02.1: Pathfinder po zavření záložky ponechává obrazovku kvůli tray ikoně, klávesové zkratce, aktivaci ze
  spouštěče a zámku jedné instance; zavření obnoví jen výchozí pohled.
- RN-02.1: zavření odmítnuté kvůli běžící úloze nabízí přehled úloh; úlohu je nutné dokončit nebo zrušit v modulu.
  Automatické zavření po dokončení úlohy není.
- RN-02.1: přetažení se ve snímcích zachycuje simulovanými zprávami myši; skutečnou myší ani dotykem ověřeno nebylo.
- RN-02.1: modul, jehož uvolnění při zavření záložky selhalo, lze znovu otevřít až po restartu. Do restartu se také
  odmítá každá obnova dat; automatické zotavení není.
- RN-02.1: zavření skryté záložky z nabídky přetečení je jen prostředním tlačítkem a klávesou Delete; vlastní křížek
  ani kontextovou nabídku položky přetečení nemají.

## Stav předání

### Stav k 7. 12. 2026 – RN-06 Final Closure

- **Hotovo:** verze aktivního modulu přesunutá z horní lišty do stavové lišty (`HubStatusBar.SetModule`, test
  `UI RN-06`), závěrečné review RH-066 bez blokujícího nálezu, roadmapa (RH-072 ADX s etapami ADX-00 až ADX-09,
  RH-071 System Tray Integration, rozšíření RH-041, RH-069 InfoCenter, kandidáti a zamítnuté návrhy) a specifikace
  [ADAPTIVE_DESKTOP_EXPERIENCE.md](ADAPTIVE_DESKTOP_EXPERIENCE.md). RH-066 je uzavřené.
- **Neimplementováno (záměrně):** ADX, InfoCenter, Theme Studio, System Tray Integration ani automatická konverze
  ve sledovaných složkách Prismu; jsou jen v plánu.
- **Testy:** viz [Testy RN-06](#testy-rn-06-7-12-2026-nově-naměřené). Dvě známá nesouvisející selhání (RN-02.1
  časově nestabilní, RN-03.1 závislé na rozlišení obrazovky testovacího počítače).
- **Verze:** RN-06 je součástí nevydané Shell 0.6.0 (záznam v CHANGELOG); nová verze nevzniká, roadmapa verzi nemění.
- **Sestavení a main:** merge `feature/radimnexus` do `main` fast-forwardem a publikace `artifacts/current` z `main`
  jsou schválené; Git `artifacts/` nepřenáší, na jiném počítači je potřeba nové sestavení. Tag a GitHub Release nevznikly.
- **Neověřeno:** fyzický monitor s vyšším DPI, vysoký kontrast, čtečka obrazovky; test RN-03.1 na obrazovce 2560 × 1440.
- **Doporučený další krok:** ruční převzetí sestavení; další práce podle roadmapy (ADX-00 až po schválení zadání).

### Stav k 7. 12. 2026 – RN-05 Kompas Pathfinderu a pozadí pracovních ploch

- **Hotovo:** kompas Pathfinderu ze sdíleného modelu (karta, sidebar, záložka, pozadí), ICO a PNG generované
  nástrojem, sdílená komponenta `WorkspaceBackdrop` ve čtyřech modulech, testy, standard, CHANGELOG.
- **Testy:** viz [Testy RN-05](#testy-rn-05-7-12-2026-nově-naměřené), 124/124 v devíti cílených sadách.
- **Verze:** RN-05 je součástí nevydaného RadimNexus. Záznamy jsou doplněné do stávajících nevydaných verzí
  (Pathfinder 1.15.0, Prism 0.6.0, Synapse 0.7.0, Calendar 0.4.0, Shell 0.6.0). `RadimHub.Controls` získal veřejnou
  komponentu `WorkspaceBackdrop`; uživatel schválil verzi 0.2.0 (0.1.1 → 0.2.0, záznam v CHANGELOG).
- **Sestavení:** `artifacts/current` je Release win-x64 framework-dependent z pracovního stavu RN-05 (235 souborů),
  publikované stejným příkazem jako u RN-04. Na jiném počítači je potřeba nové sestavení.
- **Neověřeno:** fyzický monitor s vyšším DPI, vysoký kontrast, čtečka obrazovky.
- **Main:** uživatel 7. 12. 2026 schválil commit a push do `main`; RadimNexus včetně RN-05 je sloučený do `main`.
  Tag a GitHub Release nevznikly.
- **Úklid:** návrhy `artifacts/pathfinder-logo/`, snímky `artifacts/rn05/` a dočasný náhledový program smazány
  se souhlasem uživatele.
- **Doporučený další krok:** ruční převzetí `artifacts/current/RadimHub.Shell.exe`; o tagu a vydání rozhodne uživatel.

### Stav k 7. 12. 2026 – RN-04 Release Qualification

- **Výsledek:** RH-066 je implementačně dokončené a připravené k vydání. Čeká na nezávislé review a schválení
  vydání. Není vydané ani sloučené do `main`; finální tag a GitHub Release nevznikly.
- **Hotovo:** nálezy review P2-01, P3-01, P3-02 opravené s deterministickými testy; C1 rozebrané a zdokumentované
  bez změny schématu; další rizika dashboardu prověřená; R2 opravené v testové infrastruktuře (`ItemCard` beze
  změny); kontrola celého rozsahu RH-066 včetně dvou hlášení se starým názvem; verze a CHANGELOG (Shell 0.6.0 a dalších
  devět komponent, viz Verzování); dokumentace; kompletní regrese; snímky `rn04-*`; finální sestavení.
- **Opravy testů při regresi:** pomocník `Answer` pro MessageBox jen s OK (`3e006f8`), průchod G31 po RN-02.1
  (`5f7a458`). Produkční kód se po `f310bf0` neměnil.
- **Testy:** viz [Testy RN-04](#testy-rn-04--kompletní-regrese-67-12-2026-nově-naměřené). Známá nesouvisející
  selhání: ImageBatch C3 (RH-050 nález 9), průchody F2, F3, F31 (J4) a F6 (stejně na `main`).
- **Sestavení:** `artifacts/current` je Release win-x64 framework-dependent z `cb18a3e` (produkční kód totožný
  s `f310bf0`; další commity mění jen testy a dokumentaci). `RadimHub.Shell.exe` 0.6.0+cb18a3e, 235 souborů,
  113 MiB, bez symbolů, stejný seznam souborů jako předchozí sestavení. SHA-256: `RadimHub.Shell.exe`
  `ac74bba1…ec7a2e`, `RadimHub.Shell.dll` `67199ffc…0e76ad`, `XmlWorker/RadimHub.XmlWorker.exe` `3e3105d8…dcf922`.
  `--settings-published` 7/7. Git `artifacts/` nepřenáší; na jiném počítači je potřeba nové sestavení stejným
  příkazem: `dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false -p:RestoreLockedMode=true
  -p:DebugSymbols=false -p:DebugType=None -p:CopyOutputSymbolsToPublishDirectory=false -o artifacts/current`.
- **Neověřeno:** fyzické monitory s vyšším DPI a přesun mezi nimi, vysoký kontrast, čtečka obrazovky, dotyk; skutečná
  data uživatele v přehledu (snímky mají syntetická data); návrat ke starší verzi s nastaveným jiným režimem Domů než
  Classic Grid je bezpečný, ale vyžaduje ruční krok (C1).
- **Doporučený další krok:** nezávislé review větve `feature/radimnexus` proti `main` a ruční převzetí sestavení
  `artifacts/current/RadimHub.Shell.exe`; po schválení merge do `main`, tag a vydání podle rozhodnutí uživatele.
  RH-068 a další požadavky se nezahajují.

### Stav k 6. 12. 2026 – RN-03.1 Adaptive Workspace & Dashboard

- **Hotovo:**
  - čtyři režimy Domů (Classic Grid výchozí, Dashboard Workspace, Application Dock, Editorial Workspace) nad jednou
    sadou prvků a stávající navigací, přepnutí bez restartu se zachováním záložek;
  - hodiny vpravo dole ve všech režimech (80–110 / 18–24 / 14–18 px), řádek státního svátku, přizpůsobení výšce;
  - přehled se skutečnými daty (stav aplikace a úlohy ze snímku stavové lišty, Calendar jen čtením, stav automatických
    záloh), stavy načítání, prázdné, nedostupné, chyba a neaktuální, čtení mimo UI vlákno jen při zobrazení;
  - volba v Nastavení › Vzhled › Domovská obrazovka, uložení v `settings.json` (`homeLayout`) a v záloze Shellu v1;
  - testy, snímky `rn031-*` a dokumentace (RADIMNEXUS, ROADMAP, ARCHITECTURE, SHELL_UI_UX, SETTINGS_PROFILES_BACKUP).
- **Nezahrnuto podle zadání a dostupnosti:** souhrn Synapse a oblíbené odkazy Pathfinderu (bez bezpečného čtecího
  rozhraní, návrhy v sekci Integrace), RH-068, R2 v Pathfinderu, editor dashboardu.
- **Rozpracováno:** nic.
- **Zbývá:** vizuální převzetí uživatelem. RN-04 a RH-068 nejsou schválené k zahájení.
- **Testy:** viz [Testy RN-03.1 – Adaptive Workspace & Dashboard](#testy-rn-031--adaptive-workspace--dashboard-6-12-2026-nově-naměřené).
- **Neověřeno:** skutečné monitory 3440 × 1440 a 3840 × 2160 (jen plocha Domů přes `DrawToBitmap`), fyzické monitory
  s různým DPI, vysoký kontrast ve snímku, čtečka obrazovky, skutečná data Calendaru a záloh ve snímcích (syntetické).
- **Sestavení:** `artifacts/current` obsahuje Release win-x64 z commitu `fbe739d` (pracovní složka `artifacts/rn031`
  po ověření smazána): 235 souborů bez symbolů, seznam shodný s předchozím sestavením, metadata
  `RadimNexus 0.5.0+fbe739d`, `--settings-published` nad tímto sestavením 7/7. Release build solution 0 chyb,
  0 upozornění. Na jiném počítači je nutné nové sestavení.
- **Verze:** beze změny (zadání verze zatím neměnit).
- **Doporučený další krok:** ruční převzetí všech čtyř režimů v obou motivech (přepnutí v Nastavení s otevřenými
  záložkami, maximalizace a zmenšení okna, Calendar s poznámkami, zapnuté automatické zálohy), potom schválení RN-04.

### Stav k 6. 12. 2026 – RN-03.1 adaptivní základ

- **Hotovo:**
  - adaptivní rozložení z logické plochy (okraje, stupeň, velká plocha, karty s minimem a maximem, strop šířky pro
    ultrawide), adaptivní hodiny 64–100 px a typografie úvodu, karty a dlaždice Připravujeme;
  - oprava P3-01 (přeskládání jen při změně šířky řádků o půlnoci);
  - plný název 17. 11. v Calendaru;
  - testy, snímky `rn031-*` a dokumentace.
- **Rozpracováno:** nic.
- **Zbývá:** vizuální převzetí uživatelem. RN-04 a RH-068 nejsou schválené k zahájení.
- **Testy:** viz [Testy RN-03.1 – adaptivní základ](#testy-rn-031--adaptivní-základ-6-12-2026-nově-naměřené); všechny sady prošly, jednorázové časové
  selhání testu úložiště Kalendáře je popsané tamtéž.
- **Neověřeno:** skutečné monitory 3440 × 1440 a 3840 × 2160, fyzické monitory s různým DPI, vysoký kontrast ve
  snímku, čtečka obrazovky.
- **Sestavení:** `artifacts/current` obsahuje Release win-x64 z commitu `be4eb6c` (pracovní složka `artifacts/rn031`
  po ověření smazána): 235 souborů bez symbolů, seznam shodný s RN-03, metadata `RadimNexus 0.5.0+be4eb6c`,
  `--settings-published` nad tímto sestavením 7/7. Release build solution 0 chyb, 0 upozornění. Na jiném počítači je
  nutné nové sestavení.
- **Verze:** beze změny.
- **Doporučený další krok:** ruční převzetí (maximalizace a zmenšování okna, ultrawide nebo 4K monitor, oba motivy,
  Calendar týden 47 roku 2026), potom schválení RN-04.

### Stav k 6. 12. 2026 – RN-03 Command Center

- **Hotovo:**
  - domovská obrazovka s úvodem, velkými hodinami (datum, ISO týden, jmeniny z dat Calendaru), oddělovačem,
    kompaktními kartami ve 4–1 sloupcích a kompaktní sekcí Připravujeme;
  - nové popisy modulů v `ModuleInfo`; motivy, vysoký kontrast a měřítka;
  - testy, snímky a dokumentace.
- **Rozpracováno:** nic.
- **Zbývá:** převzetí uživatelem. RN-04 (kvalifikace, verzování včetně Contracts a Core, finální sestavení) a RH-068
  nejsou schválené k zahájení.
- **Testy:** viz [Testy RN-03](#testy-rn-03-6-12-2026-nově-naměřené). Jediné selhání je známé nesouvisející R2
  „Tile: body click must open once“.
- **Neověřeno:** skutečná změna času a pásma ve Windows, uspání, fyzické monitory s různým DPI, vysoký kontrast
  ve snímku, čtečka obrazovky.
- **Sestavení:** `artifacts/current` obsahuje Release win-x64 z commitu `bba929b` (pracovní složka `artifacts/rn03`
  po ověření smazána): 235 souborů bez symbolů, seznam shodný s RN-02.1, metadata `RadimNexus 0.5.0+bba929b`,
  `--settings-published` nad tímto sestavením 7/7. Na jiném počítači je nutné nové sestavení.
- **Verze:** beze změny (návrh v sekci Verzování, rozhodnutí v RN-04).
- **Doporučený další krok:** ruční převzetí RN-03 (hodiny přes půlnoc nebo po probuzení, otevírání karet při
  otevřených záložkách, zmenšení okna, oba motivy), potom schválení RN-04.

### Stav k 6. 12. 2026 – RN-02.1, pojistka obnovy

- **Hotovo:** blokace obnovy dat při modulu ve stavu po selhání uvolnění (příprava i autoritativní brána zmrazení),
  hlášení s požadavkem na restart, cílený test, dokumentace. Tím je RN-02.1 uzavřené z pohledu vývoje.
- **Rozpracováno:** nic.
- **Zbývá:** převzetí uživatelem; RN-03, RN-04 a RH-068 nejsou schválené k zahájení.
- **Sestavení:** `artifacts/current` obsahuje Release win-x64 z commitu `01a678b` (pracovní složka `artifacts/rn021`
  po ověření smazána): 235 souborů bez symbolů, seznam shodný s RN-02.1, metadata `RadimNexus 0.5.0+01a678b`,
  `--settings-published` nad tímto sestavením 7/7. Na jiném počítači je nutné nové sestavení.
- **Verze:** beze změny.
- **Doporučený další krok:** schválení RN-03.

### Stav k 6. 12. 2026 – RN-02.1, opravy po review

- **Hotovo:** P2-01 (souběžné zavírání), P2-02 (selhání uvolnění kontextu), P3-01 (zavření z nabídky přetečení),
  P3-02 (nápověda Ctrl+W); regresní testy, dokumentace.
- **Rozpracováno:** nic.
- **Zbývá:** převzetí uživatelem; RN-03, RN-04 a RH-068 nejsou schválené k zahájení.
- **Sestavení:** `artifacts/current` obsahuje Release win-x64 z commitu `4c3a584` (pracovní složka `artifacts/rn021`
  po ověření smazána): 235 souborů bez symbolů, seznam shodný s RN-02.1, metadata `RadimNexus 0.5.0+4c3a584`,
  `--settings-published` nad tímto sestavením 7/7. Na jiném počítači je nutné nové sestavení.
- **Verze:** beze změny.
- **Doporučený další krok:** ruční kontrola zavírání více záložek rychle po sobě a nabídky přetečení v úzkém okně,
  poté schválení RN-03.

### Stav k 6. 12. 2026 – RN-02.1

- **Hotovo:** zadání RN-02.1 v tomto dokumentu, dynamické záložky (`HubTab`, nový `HubHeader`), zavírání přes
  `ModuleHost.CloseAsync` a kontrakt `IModuleWorkspaceClose` ve všech čtyřech modulech, kontextová nabídka, přetažení,
  klávesové zkratky, zúžení a přetečení, testy, snímky, dokumentace (tento dokument, architektura, roadmapa, důkazy).
- **Rozpracováno:** nic.
- **Zbývá:** převzetí RN-02.1 uživatelem; RN-03 a RN-04 nejsou schválené k zahájení.
- **Sestavení:** `artifacts/current` obsahuje Release win-x64 z commitu `27a8082`, jehož kód je shodný s `e576458`
  (mezi nimi jen dokumentace). Postup jako v RN-02, pracovní složka `artifacts/rn021` po ověření smazána: 235 souborů
  bez symbolů, seznam shodný s RN-02, metadata `RadimNexus 0.5.0+27a8082`. `--settings-published` nad tímto sestavením:
  7/7. Předchozí běh nad sestavením z `e576458` měl 5/7, protože uživatel měl současně otevřenou aplikaci, která držela
  zámek jedné instance; po jejím zavření prošly všechny scénáře. Na jiném počítači je nutné nové sestavení.
- **Zjištění při ručním testu:** Pathfinder se na počítači uživatele neotevře, protože jeho `links.json` má schéma 3.
  Jde o záměrné odmítnutí starších schémat z integrace, ne o důsledek RN-02.1; řešení navrhuje
  [RH-068](RH-068_PATHFINDER_SCHEMA_MIGRATION.md).
- **Verze:** beze změny. Při vydání (RN-04) navíc zvážit Contracts a Core (nový kontrakt a `ModuleHost.CloseAsync`,
  aditivní změny, MINOR) a moduly (implementace kontraktu zavření, MINOR nebo PATCH podle rozsahu).
- **Doporučený další krok:** ruční kontrola `artifacts/current/RadimHub.Shell.exe` (otevírání a zavírání záložek,
  rozepsaná poznámka v Calendaru, přetažení myší, Ctrl+Tab/Ctrl+W, zúžení okna), poté schválení RN-03.

### Stav k 6. 12. 2026 – RN-02

- **Hotovo:** zadání RN-02 v tomto dokumentu, nový header (logo, Domů, záložky modulů, kontext, `CommandArea`, skupina
  akcí), plochý režim `HubButton`, napojení Přehledu úloh, klávesnice, zhuštění, testy, snímky, dokumentace, roadmapa.
- **Rozpracováno:** nic.
- **Zbývá:** převzetí RN-02 uživatelem; RN-03 a RN-04 nejsou schválené k zahájení.
- **Sestavení:** `artifacts/current` obsahuje Release win-x64 z commitu RN-02 této větve, postup stejný jako u RN-01
  (pracovní složka `artifacts/rn02`, po ověření smazána): 235 souborů bez symbolů, seznam shodný s RN-01, metadata
  `RadimNexus 0.5.0+aac7ca4`, `--settings-published` nad tímto sestavením 7/7. Na jiném počítači je nutné nové sestavení.
- **Verze:** beze změny; vydání řeší RN-04. Návrh z RN-01 (Shell 0.6.0) pokrývá i RN-02.
- **Doporučený další krok:** ruční kontrola `artifacts/current/RadimHub.Shell.exe` (přepínání záložkami, klávesnice,
  zmenšení okna, vyšší DPI), poté schválení RN-03.

### Stav k 6. 12. 2026 – RN-01

- **Hotovo:** příprava větve, dokument etapy, roadmapa, podklady, rebranding, ikona, logo, placeholdery, testy, snímky.
- **Rozpracováno:** nic.
- **Zbývá:** převzetí RN-01 uživatelem; RN-02 až RN-04 nejsou schválené k zahájení.
- **Sestavení:** `artifacts/current` obsahuje Release win-x64 (235 souborů, framework-dependent, bez symbolů) z commitu
  RN-01 této větve; seznam souborů je shodný s předchozím sestavením RH-050. Git obsah `artifacts/` nepřenáší; na jiném
  počítači je nutné nové sestavení stejným postupem jako v RH-050:
  `dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false --artifacts-path artifacts/rn01/publish-build
  -p:RestoreLockedMode=true -p:DebugSymbols=false -p:DebugType=None -p:CopyOutputSymbolsToPublishDirectory=false -o artifacts/current`.
- **Úklid:** pracovní výstupy RN-01 v `artifacts/rn01` (kandidát, oddělený build, data testů) byly po ověření smazány.
  Starší složky jiných etap v `artifacts/` zůstaly beze změny.
- **Doporučený další krok:** ruční kontrola `artifacts/current/RadimHub.Shell.exe` (hlavní panel, Alt+Tab, Průzkumník,
  vyšší DPI), poté schválení RN-02.

## Rozšíření sekce Připravujeme – 11. 12. 2026

V main od commitu [`0c0da6a`](https://github.com/Boomhomer/RadimHub/commit/0c0da6aa54f53890c6178f519fd42f8d13123015). Katalog `PlannedModules.All` obsahuje šest neaktivních položek: Scribe, Singularity, AddressBook, Mastermind, Archivist a MyCookbook. Nové ID `Archivist` a `MyCookbook`, dočasné glyfy `Postcard` a `Cookbook`, popisy „Katalogizace historických pohlednic a dokumentů.“ a „Správa receptů a plánování vaření.“ Karty jsou prezentační, bez registrace IModule, dat, profilů, zálohovacího kontraktu, navigace a fokusu. Automatické nahrazení registrovaným modulem stejného ID zůstává. Disk Explorer je plánovaný RH-067, nikoli položka skutečného katalogu k tomuto commitu.

**Předání:** změněny HubDrawing, HubHome, PlannedModules a RadimNexusTests. Podle zprávy commitu Codex: cílené testy 4/4, screenshot test 1/1, oba motivy a všechna čtyři rozložení vizuálně zkontrolovány. Merge fast-forward; verze nezměněny (samostatné vydání nebylo zadáno). Lokální artefakty nebyly při dokumentačním doplnění přístupné, nové testy ani build neproběhly. Na jiném PC se sestavení nepřenáší Gitem. Další kroky: [Archivist](ARCHIVIST_ROADMAP.md) a [MyCookbook](COOKBOOK_0_1_0_PLAN.md) pouze plánování; implementace vyžaduje samostatný souhlas. Backup V2 má nadále přednost.
